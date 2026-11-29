using System.Reflection;
using System.Text;

using ParagonStats.Core.Logging;
using ParagonStats.Core.Parsing;
using ParagonStats.Core.Sessions;
using ParagonStats.Core.Stats;

namespace ParagonStats.Core.Tests;

/// <summary>
/// The zero-collection ruling, attacked the way the delta review attacked it:
/// every shape below was a verified bypass of the 45-char window or the
/// untrimmed parser gate, reaching event, capture, and count.
/// </summary>
public sealed class CollectionPolicyTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ps-policy-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]

    // Leading-whitespace bypasses: one space defeated the old 45-char window,
    // and the parser's metadata checks were not trimmed at all.
    [InlineData("2026-09-01 12:00:00  Using global chat handle @Handle")]
    [InlineData("2026-09-01 12:00:00           Joined channel 'ChannelA'")]
    [InlineData("2026-09-01 12:00:00 \tLeft channel 'ChannelA'")]
    [InlineData("2026-09-01 12:00:00 \t[Tell] Someone: private words")]
    [InlineData("2026-09-01 12:00:00  [Tell] Someone: private words")]
    [InlineData("2026-09-01 12:00:00                            [Tell] Someone: private words")]

    // The plain shapes, still refused.
    [InlineData("2026-09-01 12:00:00 [Tell] Someone: private words")]
    [InlineData("2026-09-01 12:00:00 Using global chat handle @Handle")]

    // No timestamp: a continuation line, communication content by definition.
    [InlineData("| a continuation line of the message of the day")]

    // Undecidable to the end (all whitespace, or a truncated refused literal)
    // fails closed rather than collecting.
    [InlineData("2026-09-01 12:00:00                                        ")]
    [InlineData("2026-09-01 12:00:00 Joined channel")]
    public void Refused_shapes_never_reach_a_session(string raw)
    {
        Assert.True(CollectionPolicy.Refuses(raw));

        SessionTracker tracker = new();
        tracker.Accept("acct", "2026-09-01 11:00:00 Welcome to City of Heroes, Nova!");
        Assert.False(tracker.Accept("acct", raw)); // no event

        CharacterSession session = Assert.Single(tracker.Sessions);
        Assert.Equal(1, session.Messages.TotalCaptured); // the banner alone: no capture, no count
        Assert.Equal(1, session.Stats.CategoryCounts.Values.Sum()); // and no event reached the stats
    }

    [Fact]
    public void Reading_communication_and_ordinary_lines_holds_no_line_text_and_counts_only_the_ordinary()
    {
        string path = Path.Join(_root, "chatlog 2026-09-05.txt");
        File.WriteAllLines(path, [
            "2026-09-01 12:00:00 Welcome to City of Heroes, Nova!",
            "2026-09-01 12:00:01 [Tell] Someone: private words",
            "2026-09-01 12:00:02 You gain 10 experience.",
            "2026-09-01 12:00:03 Using global chat handle @Handle",
            "2026-09-01 12:00:04 Joined channel 'ChannelA'",
            "| a continuation line of the message of the day",
            "2026-09-01 12:00:05 Entering Atlas Park.",
        ]);

        CharacterSession session = Assert.Single(LogReplayer.Replay([path]).Sessions);

        // The three ordinary lines are counted, exactly as before the cache
        // stopped holding their text; the four communication lines are not.
        Assert.Equal(3, session.Messages.TotalCaptured);

        // Nothing in the message cache can hold a line: its state is numbers.
        Assert.All(
            typeof(MessageLog).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic),
            static field => Assert.True(field.FieldType.IsPrimitive, $"{field.Name} is {field.FieldType}"));
    }

    [Theory]

    // Confusable and markup openers: TrimStart/StartsWith are ASCII-only, so
    // anything that is not a letter or digit opens a refused line.
    [InlineData("2026-09-01 12:00:00 ［Tell］ Someone: private words")]
    [InlineData("2026-09-01 12:00:00 <Tell> Someone: private words")]
    [InlineData("2026-09-01 12:00:00 (Tell) Someone: private words")]
    [InlineData("2026-09-01 12:00:00 <a href='cmd:gmotd'><b>Click Here</b></a> or type /gmotd")]
    public void Non_alphanumeric_openers_are_refused(string raw)
    {
        Assert.True(CollectionPolicy.Refuses(raw));
    }

    [Theory]
    [InlineData("2026-09-01 12:00:00 You gain 10 experience.")]
    [InlineData("2026-09-01 12:00:00 Welcome to City of Heroes, Nova!")]
    [InlineData("2026-09-01 12:00:00 Left the mission map.")] // shares a prefix start with "Left channel "
    [InlineData("2026-09-01 12:00:00 Joined a team.")]
    [InlineData("2026-09-01 12:00:00 Using Hasten now.")]
    [InlineData("2026-09-01 12:00:00 Ñova HITS you! Health power was autohit.")] // non-ASCII name, still data
    [InlineData("2026-09-01 12:00:00 42nd Street Thug has defeated Nova")]
    public void Data_lines_are_still_collected(string raw)
    {
        Assert.False(CollectionPolicy.Refuses(raw));
    }

    [Fact]
    public void A_refused_line_is_refused_before_its_sender_arrives()
    {
        // The reader decides at the bracket - character 21 - so an in-progress
        // chat line never buffers the channel, sender, or any message text.
        string path = Path.Join(_root, "chatlog 2026-09-01.txt");
        using FileStream writer = new(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        using ChatLogTailer tailer = new(path);

        writer.Write(System.Text.Encoding.UTF8.GetBytes("2026-09-01 12:00:00 [Tell] Bob->Alice: meet "));
        writer.Flush();
        Assert.Empty(tailer.Poll());

        writer.Write(System.Text.Encoding.UTF8.GetBytes("me at the base\n2026-09-01 12:00:05 You gain 10 experience.\n"));
        writer.Flush();
        Assert.Equal(["2026-09-01 12:00:05 You gain 10 experience."], tailer.Poll());
    }

    [Fact]
    public void The_message_log_refuses_communication_payloads_even_if_handed_one()
    {
        // Defense in depth: the per-session count gates too, so a
        // communication line handed to it past the upstream gates never counts.
        MessageLog log = new();
        log.Add("[Tell] Someone: private words");
        log.Add(" Using global chat handle @Handle");
        Assert.Equal(0, log.TotalCaptured);

        log.Add("You gain 10 experience.");
        Assert.Equal(1, log.TotalCaptured);
    }

    [Fact]
    public void A_line_without_an_end_is_dropped_rather_than_grown_forever()
    {
        // A data-shaped line with no newline must not grow the buffer without
        // bound; past the cap the remainder is discarded.
        string path = Path.Join(_root, "chatlog 2026-09-02.txt");
        File.WriteAllText(path, "2026-09-01 12:00:00 " + new string('x', 200_000) + "\n2026-09-01 12:00:05 You gain 10 experience.\n");

        using ChatLogTailer tailer = new(path);
        Assert.Equal(["2026-09-01 12:00:05 You gain 10 experience."], tailer.Poll());
    }

    [Fact]
    public void A_byte_order_mark_does_not_swallow_the_first_line()
    {
        // The StreamReader that used to consume the BOM is gone; without
        // explicit handling the mark shifted every offset and refused line 1.
        string path = Path.Join(_root, "chatlog 2026-09-03.txt");
        File.WriteAllText(path, "2026-09-01 12:00:00 Welcome to City of Heroes, Nova!\n2026-09-01 12:00:05 You gain 10 experience.\n", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        ReplayResult result = LogReplayer.Replay([path]);
        CharacterSession session = Assert.Single(result.Sessions);
        Assert.Equal("Nova", session.Character);
        Assert.Equal(10, session.Stats.Experience);
    }

    [Fact]
    public void Lines_held_before_the_identity_keep_no_text_and_fold_as_if_the_identity_came_first()
    {
        string[] beforeIdentity =
        [
            "2026-09-01 12:00:00 You gain 10 experience.",
            "2026-09-01 12:00:01 [Tell] Someone: private words",
            "2026-09-01 12:00:02 You activated the Hasten power.",
            "2026-09-01 12:00:03 Something no grammar recognises, held all the same.",
            "2026-09-01 12:00:04 Using global chat handle @Handle",
        ];
        string[] payloads = [.. beforeIdentity.Select(static line => line[20..])];

        // Identity last: every line before it waits in the tracker's buffer.
        SessionTracker held = new();
        foreach (string line in beforeIdentity)
        {
            held.Accept("acct", line);
        }

        Assert.Empty(HeldText.Find(held, payloads));
        held.Accept("acct", "2026-09-01 12:00:05 Nova HITS you! Health power was autohit.");
        Assert.Empty(HeldText.Find(held, payloads));

        // Identity first: the same lines fold straight into an open session.
        SessionTracker known = new();
        known.Accept("acct", "2026-09-01 12:00:00 Nova HITS you! Health power was autohit.");
        foreach (string line in beforeIdentity)
        {
            known.Accept("acct", line);
        }

        CharacterSession adopted = Assert.Single(held.Sessions);
        CharacterSession direct = Assert.Single(known.Sessions);
        Assert.Equal(0, held.UnattributedCount);
        Assert.Equal(direct.Start, adopted.Start);
        Assert.Equal(direct.Messages.TotalCaptured, adopted.Messages.TotalCaptured);
        Assert.Equal(direct.Stats.CategoryCounts.OrderBy(static entry => entry.Key), adopted.Stats.CategoryCounts.OrderBy(static entry => entry.Key));
        Assert.Equal(direct.Stats.Experience, adopted.Stats.Experience);
        Assert.Equal(direct.Stats.Activations, adopted.Stats.Activations);
        Assert.Equal(4, adopted.Messages.TotalCaptured); // reward, activation, uncategorized, pulse

        // The buffer's element holds only numbers, flags and parsed events.
        Type buffer = typeof(SessionTracker).GetNestedType("Held", BindingFlags.NonPublic)!
            .GetProperty("Events")!.PropertyType.GetGenericArguments()[0];
        Assert.All(
            buffer.GetGenericArguments(),
            static part => Assert.True(part.IsPrimitive || part == typeof(DateTime) || typeof(LogEvent).IsAssignableFrom(part), part.ToString()));
    }

    [Fact]
    public void The_held_text_walk_finds_a_payload_in_every_form_it_claims_to_check()
    {
        // The control for the proofs above and below: a walk that could not
        // find text would pass them all. Each holder names the form the walk
        // must report, so deleting one branch of the recognition fails here even
        // where the same text is also reachable through the holder's fields.
        const string payload = "You gain 10 experience.";
        string captured = "prefix " + payload;
        StringBuilder cleared = new(payload);
        cleared.Clear(); // length zero, characters still in its buffer: the tailer's old residue

        // A multicast delegate reports only its LAST target as Target, so the
        // payload sits with the first: only a walk of the invocation list finds it.
        Func<int> capturing = () => captured.Length;
        Func<int> multicast = capturing + (static () => 0);
        (object Holder, string Form)[] holders =
        [
            (new List<object> { "prefix " + payload }, "String"),
            (new Tuple<char[]>(payload.ToCharArray()), "Char[]"),
            (new StringBuilder(payload), "StringBuilder"),
            (new Tuple<ReadOnlyMemory<char>>(payload.AsMemory()), "ReadOnlyMemory`1"),
            (new Tuple<Memory<char>>(payload.ToCharArray().AsMemory()), "Memory`1"),
            (new Tuple<byte[]>(Encoding.UTF8.GetBytes(payload)), "Byte[]"),
            (new Tuple<byte[]>(Encoding.Unicode.GetBytes(payload)), "Byte[]"),
            (new Tuple<Func<string>>(() => captured), "String"), // text captured by a closure
            (cleared, "Char[]"),
            (new Tuple<Func<int>>(multicast), "String"),
        ];

        Assert.All(holders, entry => Assert.Contains($"{entry.Form} holds \"{payload}\"", HeldText.Find(entry.Holder, [payload]), StringComparer.Ordinal));
        Assert.Empty(HeldText.Find(new Tuple<string>("You gain 20 experience."), [payload]));
    }

    [Fact]
    public void The_tailer_keeps_no_text_of_a_line_it_has_handed_on()
    {
        const string first = "You gain 10 experience.";
        const string last = "You gain 20 influence.";
        string path = Path.Join(_root, "chatlog 2026-09-06.txt");

        // The first line grows the line buffer to its working size; from then
        // on a line is written into the same storage, which a plain clear leaves
        // intact. After a collected line, nothing of it remains.
        File.WriteAllText(path, "2026-09-01 11:59:59 Entering Atlas Park.\n2026-09-01 12:00:00 " + first + "\n");
        using ChatLogTailer tailer = new(path);
        Assert.Equal(2, tailer.Poll().Count);
        Assert.Empty(HeldText.Find(tailer, [first]));

        // A final line without its newline is drained; nothing of it remains.
        File.AppendAllText(path, "2026-09-01 12:00:01 " + last);
        Assert.Empty(tailer.Poll());
        Assert.NotNull(tailer.Drain());
        Assert.Empty(HeldText.Find(tailer, [first, last]));
    }
}
