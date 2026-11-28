using System.Globalization;

using ParagonStats.Core.Logging;
using ParagonStats.Core.Parsing;
using ParagonStats.Core.Sessions;
using ParagonStats.Core.Stats;

namespace ParagonStats.Core.Tests;

public sealed class ReplayTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ps-replay-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Fixture(string name) => Path.Join(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>
    /// The fixture files are byte-exact mid-session excerpts; a session needs a
    /// banner to attribute them (lines outside a banner-anchored session are
    /// unattributed by design). The harness supplies that context: a banner one
    /// minute before the excerpt's first line, followed by the untouched bytes.
    /// </summary>
    private string WithBanner(string name)
    {
        byte[] raw = File.ReadAllBytes(Fixture(name));
        string first = File.ReadLines(Fixture(name)).First();
        DateTime open = DateTime.ParseExact(first[..19], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture).AddMinutes(-1);
        string banner = string.Create(CultureInfo.InvariantCulture, $"{open:yyyy-MM-dd HH:mm:ss} Welcome to City of Heroes, Nova - PRIME!\n");
        string path = Path.Join(_root, name);
        using FileStream output = File.Create(path);
        output.Write(System.Text.Encoding.UTF8.GetBytes(banner));
        output.Write(raw);
        return path;
    }

    [Fact]
    public void Session_banner_fixture_attributes_lines_and_counts_preamble()
    {
        ReplayResult result = LogReplayer.Replay([Fixture("real-session-banner.txt")]);
        CharacterSession session = Assert.Single(result.Sessions);
        Assert.Equal("Nova - PRIME", session.Character);

        // The pre-banner MOTD is a communication line: dumped by policy, so
        // nothing is unattributed here.
        Assert.Equal(0, result.UnattributedCount);

        // The banner itself is counted and captured in the session it opens:
        // every captured line is one event in the stats, and one of them is
        // the session banner.
        Assert.Equal(1, session.Stats.CategoryCounts.GetValueOrDefault(EventCategory.Session));
        Assert.Equal(session.Messages.TotalCaptured, session.Stats.CategoryCounts.Values.Sum());

        // Zero collection: the continuation line, the bracketed lines, the
        // markup-opening gmotd line, the global-handle line, and the three
        // channel-membership lines are all refused before materialization -
        // 12 fixture lines, 8 refused, 4 captured.
        string[] lines = File.ReadAllLines(Fixture("real-session-banner.txt"));
        Assert.Equal(
            [0, 1, 4, 5, 6, 7, 8, 11], // supergroup MOTD, its continuation, gmotd markup, global handle, three joins, LFG
            Enumerable.Range(0, lines.Length).Where(index => CollectionPolicy.Refuses(lines[index])));
        Assert.StartsWith("| ", lines[1], StringComparison.Ordinal); // the continuation line, by its shape
        Assert.Equal(4, session.Messages.TotalCaptured);
    }

    [Fact]
    public void Attack_chain_fixture_folds_damage_and_activations()
    {
        ReplayResult result = LogReplayer.Replay([WithBanner("real-attack-chain.txt")]);
        CharacterSession session = Assert.Single(result.Sessions);
        Assert.Equal("Nova - PRIME", session.Character);
        Assert.Equal(1, session.Stats.Activations);
        Assert.True(session.Stats.TotalDamage > 0);
        Assert.Contains("Irradiated Ground: Irradiated Ground", (IDictionary<string, decimal>)session.Stats.DamageByPower);
    }

    [Fact]
    public void Same_second_storm_lines_all_count_no_dedupe()
    {
        ReplayResult result = LogReplayer.Replay([WithBanner("real-same-second-storm.txt")]);
        CharacterSession session = Assert.Single(result.Sessions);

        // The banner plus all 45 storm lines: exact count, because ANY dedupe
        // of the byte-identical same-second lines (AoE + DoT ticks + proc
        // rolls) must fail this.
        Assert.Equal(46, session.Messages.TotalCaptured);
    }

    [Fact]
    public void Crlf_fixture_parses_identically_to_lf()
    {
        string crlf = WithBanner("real-crlf-storm.txt");
        Assert.Contains("\r\n", File.ReadAllText(crlf), StringComparison.Ordinal); // the fixture really is CRLF
        string unix = Path.Join(_root, "lf-storm.txt");
        File.WriteAllText(unix, File.ReadAllText(crlf).Replace("\r\n", "\n", StringComparison.Ordinal));

        // The payloads the session is fed carry no carriage return...
        using (ChatLogTailer tailer = new(crlf))
        {
            Assert.All(tailer.Poll(), static raw =>
            {
                Assert.True(LogLineReader.TryParse(raw, out LogLine line));
                Assert.False(line.Payload.EndsWith('\r'));
            });
        }

        // ...so the CRLF log reports exactly what its LF copy reports.
        CharacterSession fromCrlf = Assert.Single(LogReplayer.Replay([crlf]).Sessions);
        CharacterSession fromLf = Assert.Single(LogReplayer.Replay([unix]).Sessions);
        Assert.Equal(fromLf.Messages.TotalCaptured, fromCrlf.Messages.TotalCaptured);
        Assert.Equal(fromLf.Stats.CategoryCounts.OrderBy(static entry => entry.Key), fromCrlf.Stats.CategoryCounts.OrderBy(static entry => entry.Key));
        Assert.Equal(fromLf.Stats.DamageByPower.OrderBy(static entry => entry.Key, StringComparer.Ordinal), fromCrlf.Stats.DamageByPower.OrderBy(static entry => entry.Key, StringComparer.Ordinal));
        Assert.Equal(fromLf.Stats.TotalDamage, fromCrlf.Stats.TotalDamage);
    }

    [Fact]
    public void Rewards_fixture_sums_experience_and_infamy()
    {
        ReplayResult result = LogReplayer.Replay([WithBanner("real-rewards.txt")]);
        CharacterSession session = Assert.Single(result.Sessions);
        Assert.True(session.Stats.Experience > 0);
        Assert.True(session.Stats.Influence > 0);
    }

    [Fact]
    public void Communication_lines_are_never_collected()
    {
        // The fixture is four real tell lines. Zero collection (operator
        // ruling): only the harness banner is captured; no bracketed payload,
        // no channel, no content survives anywhere in the session.
        Assert.All(File.ReadLines(Fixture("real-chat-channels.txt")), static line => Assert.True(CollectionPolicy.Refuses(line)));
        ReplayResult result = LogReplayer.Replay([WithBanner("real-chat-channels.txt")]);
        CharacterSession session = Assert.Single(result.Sessions);
        Assert.Equal(1, session.Messages.TotalCaptured);
        Assert.Equal([new KeyValuePair<EventCategory, long>(EventCategory.Session, 1)], session.Stats.CategoryCounts);
        Assert.Empty(session.Stats.DamageByPower);
        Assert.Equal(0, result.UnattributedCount);
    }

    [Fact]
    public void Formatter_renders_ascii_summary()
    {
        ReplayResult result = LogReplayer.Replay([WithBanner("real-attack-chain.txt")]);
        string text = SummaryFormatter.Format(result);
        Assert.Contains("Nova - PRIME", text, StringComparison.Ordinal);
        Assert.Contains("sessions 1", text, StringComparison.Ordinal);
        Assert.Contains("Damage", text, StringComparison.Ordinal); // per-category counts surface (#128 AC)
        Assert.Contains("rates/hr:", text, StringComparison.Ordinal); // uniform rate model surfaces (#123/#124)
        Assert.Contains("tickets", text, StringComparison.Ordinal); // farm economy is first-class
        Assert.All(text, symbol => Assert.True(symbol is '\r' or '\n' || (symbol >= ' ' && symbol <= '~'), string.Create(CultureInfo.InvariantCulture, $"non-ASCII char: {(int)symbol}")));
    }

    [Fact]
    public void Source_smoke_reports_uncategorized_ratio_when_configured()
    {
        string? source = Environment.GetEnvironmentVariable("PARAGON_SOURCE_DIR");
        Assert.SkipWhen(string.IsNullOrEmpty(source), "PARAGON_SOURCE_DIR not set");

        string[] files = Directory.GetFiles(source!, "chatlog*.txt", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);
        ReplayResult result = LogReplayer.Replay(files);
        long total = result.Sessions.Sum(session => session.Messages.TotalCaptured);
        long uncategorized = result.Sessions.Sum(session => session.Stats.CategoryCounts.GetValueOrDefault(EventCategory.Uncategorized));
        Assert.True(total > 0);

        // The drift canary: if the grammar rots, everything degrades into
        // Uncategorized. A majority-uncategorized source means the parser no
        // longer recognizes the game's output.
        double ratio = (double)uncategorized / total;
        Assert.True(ratio < 0.75, string.Create(CultureInfo.InvariantCulture, $"uncategorized ratio {ratio:P1} ({uncategorized}/{total}) - grammar drift?"));
    }
}
