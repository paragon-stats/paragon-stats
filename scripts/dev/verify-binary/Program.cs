// verify-binary - run a built paragon-stats binary and check it against golden output.
//
//   dotnet run scripts/dev/verify-binary/Program.cs -- <path-to-binary>
//   dotnet run scripts/dev/verify-binary/Program.cs -- <path-to-binary> --update   (regenerate goldens)
//
// Why this exists (#236): every other test in this repo runs in-process against
// CliRunner.Run. Native AOT trimming failures and CLI surface regressions only
// appear in the *published* artifact, so a fully green suite says nothing about
// what users download. Four releases shipped with no --help before anyone noticed.
//
// Two tiers, and the first one is a hard gate:
//
//   SMOKE   - does the artifact function at all? Launches, exit codes, a version
//             that looks like a version, help that is not empty.
//   GOLDEN  - does its output still match the recorded proof of function?
//
// If SMOKE fails the run stops there and GOLDEN never executes. A golden diff
// taken from a binary that does not launch correctly reports a downstream
// symptom of the upstream break, and the fix goes in against an imagined
// problem. Fix the tier that failed, then the next tier's result means
// something.
//
// The version and the resolved root are machine-specific, so those two banner
// lines are normalised before the diff.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Harness = (string Binary, string Config, string LiveRoot, string Fixtures, string GoldenDir, bool Update, System.Collections.Generic.List<string> Failures);
using Result = (int Code, string Out, string Err);
using Smoked = ((int Code, string Out, string Err) Replay, (int Code, string Out, string Err) HelpFlag, (int Code, string Out, string Err) Menu, (int Code, string Out, string Err) Live, (int Code, string Out, string Err) Help);

if (args.Length < 1)
{
    return Refuse("usage: verify-binary <path-to-binary> [--update]");
}

// Every invocation is pointed at the harness config, so no case can reach the real
// profile. CliRunner persists an explicit path argument as the new saved default, so
// an un-isolated run silently redefines where the developer's own copy looks - and
// it did: a local run left a deleted temp directory as the saved game location,
// and the shipped binary then reported no live sessions on a machine that was
// mid-session (#248). CI never noticed because a runner has no profile to harm.
string binary = Path.GetFullPath(args[0]);
if (!File.Exists(binary))
{
    return Refuse($"binary not found: {binary}");
}

// The config and the live logs go in a folder of this run's own, never a fixed name in the shared temp folder.
DirectoryInfo scratch = Directory.CreateTempSubdirectory("paragon-stats-verify-");
try
{
    Harness harness = (
        binary,
        Path.Join(scratch.FullName, "config.json"),
        Path.Join(scratch.FullName, "live"),
        Path.Combine("tests", "fixtures", "game"),
        Path.Combine("tests", "fixtures", "golden"),
        args.Contains("--update", StringComparer.Ordinal),
        []);

    Directory.CreateDirectory(harness.GoldenDir);

    Smoked smoke = Smoke(harness);
    if (!EndTier(harness, "SMOKE"))
    {
        return 1;
    }

    GoldenTier(harness, smoke);
    if (!EndTier(harness, "GOLDEN"))
    {
        return 1;
    }

    LiveTier(harness);
    if (!EndTier(harness, "LIVE"))
    {
        return 1;
    }

    Console.WriteLine(harness.Update ? "goldens updated." : "binary verified: smoke, goldens, live.");
    return 0;
}
finally
{
    try
    {
        scratch.Delete(recursive: true);
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"could not delete {scratch.FullName}: {exception.Message}");
    }
}

static int Refuse(string message)
{
    Console.Error.WriteLine(message);
    return 2;
}

// The banner names the version and the resolved root; both differ per machine
// and per build, and neither is what this check is guarding.
static string Normalise(string text)
{
    TimeSpan limit = TimeSpan.FromSeconds(1);

    // Batch banner: version and resolved root differ per machine and per build.
    text = Regex.Replace(text, @"(?m)^paragon-stats .+ - Homecoming", "paragon-stats <version> - Homecoming", RegexOptions.None, limit);
    text = Regex.Replace(text, @"(?m)^reading .+ \(read-only", "reading <root> (read-only", RegexOptions.None, limit);

    // Text UI chrome: same two facts, different layout. The version is padded
    // against the frame width, so the whole header line is rewritten rather
    // than patched, or a longer pre-release version shifts every column.
    text = Regex.Replace(
        text,
        @"(?m)^ paragon-stats \S+(?<gap>\s+)(?<screen>\w+)\s+read-only \*$",
        " paragon-stats <version>${gap}${screen}   <read-only>",
        RegexOptions.None,
        limit);

    // The unattributed VALUE is kept, not normalised - it is content, and
    // pinning it is the point. Only the root is machine-specific. The optional
    // group matters: without it the anchored match failed the moment the value
    // appeared, and regenerating would have written this machine's own accounts
    // path into the golden for every other machine to fail against.
    text = Regex.Replace(
        text,
        @"(?m)^ .*?   (?<live>no live sessions|\d+ live)   unattributed (?<count>\d+)(?<value> \(xp [^)]*\))?$",
        " <root>   ${live}   unattributed ${count}${value}",
        RegexOptions.None,
        limit);
    return text;
}

static Result Run(Harness harness, params string[] arguments) => RunPiped(harness, stdin: null, environment: null, arguments);

static Result RunPiped(Harness harness, string? stdin, (string Name, string Value)[]? environment, params string[] arguments)
{
    ProcessStartInfo info = new()
    {
        FileName = harness.Binary,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        RedirectStandardInput = stdin is not null,
        UseShellExecute = false,
    };
    foreach (string argument in arguments)
    {
        info.ArgumentList.Add(argument);
    }

    // Set before the per-case environment, so a case may still override it but
    // none has to remember to. Isolation belongs at the one place every call
    // passes through, not repeated at each call site where the next case added
    // will forget it.
    info.Environment["PARAGON_STATS_CONFIG"] = harness.Config;

    foreach ((string name, string value) in environment ?? [])
    {
        info.Environment[name] = value;
    }

    using Process process = Process.Start(info)!;
    if (stdin is not null)
    {
        process.StandardInput.Write(stdin);
        process.StandardInput.Close();
    }

    string standardOut = process.StandardOutput.ReadToEnd();
    string standardError = process.StandardError.ReadToEnd();
    process.WaitForExit();
    return (process.ExitCode, standardOut.ReplaceLineEndings("\n"), standardError.ReplaceLineEndings("\n"));
}

static void Golden(Harness harness, string name, string actual)
{
    string path = Path.Combine(harness.GoldenDir, name);
    if (harness.Update)
    {
        File.WriteAllText(path, actual);
        Console.WriteLine($"[UPDATED] {path}");
        return;
    }

    if (!File.Exists(path))
    {
        harness.Failures.Add($"{name}: no golden file - run with --update");
        return;
    }

    string recorded = File.ReadAllText(path).ReplaceLineEndings("\n");
    if (string.Equals(recorded, actual, StringComparison.Ordinal))
    {
        Console.WriteLine($"[OK] {name}");
        return;
    }

    harness.Failures.Add($"{name}: output differs from {path}");
    harness.Failures.AddRange(LineDifferences(recorded, actual));
}

static IEnumerable<string> LineDifferences(string recorded, string actual)
{
    string[] want = recorded.Split('\n');
    string[] got = actual.Split('\n');
    for (int lineIndex = 0; lineIndex < Math.Max(want.Length, got.Length); lineIndex++)
    {
        string left = lineIndex < want.Length ? want[lineIndex] : "<missing>";
        string right = lineIndex < got.Length ? got[lineIndex] : "<missing>";
        if (!string.Equals(left, right, StringComparison.Ordinal))
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"    line {lineIndex + 1}:  expected: {left}");
            yield return string.Create(CultureInfo.InvariantCulture, $"    line {lineIndex + 1}:  actual:   {right}");
        }
    }
}

static void Expect(Harness harness, string what, bool condition, string detail)
{
    if (condition)
    {
        Console.WriteLine($"[OK] {what}");
    }
    else
    {
        harness.Failures.Add($"{what}: {detail}");
    }
}

// Ends a tier. Anything failed here means every later tier would be measuring
// the consequences of this break, so stop rather than produce findings nobody
// should act on.
static bool EndTier(Harness harness, string tier)
{
    if (harness.Failures.Count == 0)
    {
        Console.WriteLine($"--- {tier} tier passed ---");
        Console.WriteLine();
        return true;
    }

    Console.Error.WriteLine();
    Console.Error.WriteLine($"{tier} tier FAILED ({harness.Failures.Count} problem(s)); later tiers not run:");
    foreach (string failure in harness.Failures)
    {
        Console.Error.WriteLine($"  {failure}");
    }

    if (string.Equals(tier, "GOLDEN", StringComparison.Ordinal))
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine("If the change is intended, regenerate with:");
        Console.Error.WriteLine("  dotnet run scripts/dev/verify-binary/Program.cs -- <path-to-binary> --update");
    }

    return false;
}

// ---------------------------------------------------------------- SMOKE tier
static Smoked Smoke(Harness harness)
{
    Console.WriteLine("=== SMOKE ===");

    Result replay = Run(harness, harness.Fixtures);
    Expect(harness, "batch replay exits 0", replay.Code == 0, string.Create(CultureInfo.InvariantCulture, $"exit {replay.Code}, stderr: {replay.Err.Trim()}"));
    Expect(harness, "batch replay produces output", replay.Out.Trim().Length > 0, "no stdout");

    Result helpFlag = Run(harness, "--help");
    Expect(harness, "--help exits 0", helpFlag.Code == 0, string.Create(CultureInfo.InvariantCulture, $"exit {helpFlag.Code}"));
    Expect(harness, "--help is not empty", helpFlag.Out.Trim().Length > 0, "no stdout");

    Result version = Run(harness, "--version");
    Expect(harness, "--version exits 0", version.Code == 0, string.Create(CultureInfo.InvariantCulture, $"exit {version.Code}"));
    Expect(
        harness,
        "--version prints a version",
        VersionNumber.IsMatch(version.Out.Trim()),
        $"got: {version.Out.Trim()}");

    Result unknown = Run(harness, "--nonsense");
    Expect(harness, "unknown option exits 2", unknown.Code == 2, string.Create(CultureInfo.InvariantCulture, $"exit {unknown.Code}"));
    Expect(
        harness,
        "unknown option is named, not treated as a path",
        unknown.Err.Contains("unknown option: --nonsense", StringComparison.Ordinal),
        $"stderr: {unknown.Err.Trim()}");

    Result missing = Run(harness, Path.Combine("no", "such", "directory"));
    Expect(harness, "missing path exits 1", missing.Code == 1, string.Create(CultureInfo.InvariantCulture, $"exit {missing.Code}"));

    Result watchFile = Run(harness, "--watch", Directory.EnumerateFiles(harness.Fixtures, "chatlog*.txt", SearchOption.AllDirectories).First());
    Expect(harness, "--watch with a file exits 2", watchFile.Code == 2, string.Create(CultureInfo.InvariantCulture, $"exit {watchFile.Code}, stderr: {watchFile.Err.Trim()}"));

    (Result menu, Result live, Result help) = TextUi(harness);
    return (replay, helpFlag, menu, live, help);
}

// The text UI, driven through the published binary. Without the force switch
// this is unprovable: redirected output falls back to the batch summary, which
// is the path that was already covered while the interactive one shipped
// broken. End-of-input quits, so piping nothing renders one frame and exits.
static (Result Menu, Result Live, Result Help) TextUi(Harness harness)
{
    // Written to temp, never into the repo: a generated file under tests/fixtures
    // is one `git add -A` away from being committed.
    // Seeds the harness config the runner already points every invocation at, so
    // the no-argument launch resolves the fixtures rather than prompting.
    File.WriteAllText(harness.Config, new JsonObject { ["GameRoot"] = harness.Fixtures }.ToJsonString());
    (string, string)[] tuiEnvironment = [("PARAGON_STATS_TUI", "1")];

    // The watcher is a LIVE monitor: LogWatcher.Discover only attaches to files
    // written within the attach window, so the fixture must look freshly written
    // or no tailer attaches and every frame renders an empty readout. That is not
    // a hypothetical - it is why these goldens passed on a developer machine and
    // failed in CI, where checkout had just stamped the files. Touch them here so
    // both environments read the same thing, and so the frames prove ingestion
    // rather than proving the fixture was too old to open.
    foreach (string log in Directory.EnumerateFiles(harness.Fixtures, "*.txt", SearchOption.AllDirectories))
    {
        File.SetLastWriteTimeUtc(log, DateTime.UtcNow);
    }

    Result menu = RunPiped(harness, string.Empty, tuiEnvironment);
    Expect(harness, "the text UI launches and exits", menu.Code == 0, string.Create(CultureInfo.InvariantCulture, $"exit {menu.Code}, stderr: {menu.Err.Trim()}"));
    bool everyDestination = menu.Out.Contains("[1]  Live stats", StringComparison.Ordinal)
        && menu.Out.Contains("[q]  Quit", StringComparison.Ordinal);
    Expect(harness, "the menu offers every destination", everyDestination, "menu entries missing");

    Result live = RunPiped(harness, "1q", tuiEnvironment);
    Expect(harness, "the live readout is reachable", live.Code == 0, string.Create(CultureInfo.InvariantCulture, $"exit {live.Code}"));
    Expect(
        harness,
        "the live readout paints its columns",
        live.Out.Contains("CHARACTER", StringComparison.Ordinal) && live.Out.Contains("XP/hr", StringComparison.Ordinal),
        "live columns missing");

    Result help = RunPiped(harness, "2q", tuiEnvironment);
    bool promisesKept = help.Out.Contains("never collected", StringComparison.Ordinal)
        && help.Out.Contains("0 success", StringComparison.Ordinal);
    Expect(harness, "help inside the frame keeps its promises", promisesKept, "help promises missing");
    return (menu, live, help);
}

// --------------------------------------------------------------- GOLDEN tier
static void GoldenTier(Harness harness, Smoked smoke)
{
    Console.WriteLine("=== GOLDEN ===");

    Golden(harness, "replay.txt", Normalise(smoke.Replay.Out));
    Golden(harness, "help.txt", smoke.HelpFlag.Out);
    Golden(harness, "tui-menu.txt", Normalise(smoke.Menu.Out));
    Golden(harness, "tui-live.txt", Normalise(smoke.Live.Out));
    Golden(harness, "tui-help.txt", Normalise(smoke.Help.Out));

    Result shortHelp = Run(harness, "-h");
    Expect(harness, "-h matches --help", string.Equals(shortHelp.Out, smoke.HelpFlag.Out, StringComparison.Ordinal), "-h and --help disagree");

    // The fixture carries two synthetic chat lines. They must not reach the output,
    // and the captured-line counts must not include them (zero collection).
    Expect(
        harness,
        "chat channels are not collected",
        !smoke.Replay.Out.Contains("must never be collected", StringComparison.Ordinal),
        "fixture chat text appeared in the output");
}

// ----------------------------------------------------------------- LIVE tier
// The tiers above read a file that never changes. That cannot exercise the
// live path at all: LogWatcher only attaches to files written inside the
// attach window, and a file that never grows never proves incremental
// tailing. Worse, the committed fixtures are LF because .gitattributes
// normalises them, while the game writes CRLF - so the one line ending real
// players produce was the one nothing here had ever run against. The generated
// log is never committed, so it writes CRLF at test time and the live path is
// finally exercised like for like.
//
// So a generator writes real-shaped, anonymised events - stamped now, in
// waves, CRLF - while the binary watches. The generator states the totals it
// wrote; the binary has to agree with them.
static void LiveTier(Harness harness)
{
    Console.WriteLine("=== LIVE ===");

    string liveRoot = harness.LiveRoot;

    string liveLogs = Path.Combine(liveRoot, "accounts", "livebox", "Logs");
    Directory.CreateDirectory(liveLogs);
    string liveLog = Path.Combine(liveLogs, "chatlog live.txt");

    ProcessStartInfo watchInfo = new()
    {
        FileName = harness.Binary,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    };
    watchInfo.ArgumentList.Add("--watch");
    watchInfo.ArgumentList.Add(liveRoot);

    StringBuilder watched = new();
    using Process watcher = Process.Start(watchInfo)!;
    watcher.OutputDataReceived += (_, line) =>
    {
        if (line.Data is not null)
        {
            lock (watched)
            {
                watched.AppendLine(line.Data);
            }
        }
    };
    watcher.BeginOutputReadLine();

    // The generator is deliberately started AFTER the watcher, so the log does not
    // exist when watching begins - the slow-client case, where the game takes
    // longer to reach its first written line than this tool takes to launch.
    Dictionary<string, string> expected = WriteEvents(harness, liveLog);
    string seen = WaitForReadout(watched, expected);

    try
    {
        watcher.Kill(entireProcessTree: true);
        watcher.WaitForExit(5000);
    }
    catch (InvalidOperationException)
    {
        // Already gone; the captured output is what matters.
    }

    LiveChecks(harness, liveRoot, seen, expected);
}

// Runs the event generator and returns the totals it says it wrote.
static Dictionary<string, string> WriteEvents(Harness harness, string liveLog)
{
    ProcessStartInfo writeInfo = new()
    {
        FileName = "pwsh",
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    };
    foreach (string argument in new[]
        {
            "-NoProfile",
            "-File",
            Path.Combine("scripts", "dev", "write-log-events.ps1"),
            "-Path",
            liveLog,
            "-DelaySeconds",
            "6",
        })
    {
        writeInfo.ArgumentList.Add(argument);
    }

    using Process writing = Process.Start(writeInfo)!;
    string wrote = writing.StandardOutput.ReadToEnd();
    string wroteError = writing.StandardError.ReadToEnd();
    writing.WaitForExit();

    Dictionary<string, string> expected = new(StringComparer.Ordinal);
    foreach (string[] pair in wrote.ReplaceLineEndings("\n").Split('\n')
        .Where(line => line.StartsWith("EXPECT ", StringComparison.Ordinal))
        .Select(line => line["EXPECT ".Length..].Split('=', 2))
        .Where(pair => pair.Length == 2))
    {
        expected[pair[0]] = pair[1].Trim();
    }

    Expect(
        harness,
        "the event generator ran",
        writing.ExitCode == 0 && expected.Count > 0,
        string.Create(CultureInfo.InvariantCulture, $"exit {writing.ExitCode}, stderr: {wroteError.Trim()}"));
    return expected;
}

// Wait for the readout rather than sleeping a guessed interval: discovery runs
// every 20 polls at 500ms, so the deadline covers a full rediscovery plus the
// ticks needed to drain the final wave.
static string WaitForReadout(StringBuilder watched, Dictionary<string, string> expected)
{
    string character = expected.GetValueOrDefault("character", "Fixture Brute");
    DateTime deadline = DateTime.UtcNow.AddSeconds(30);
    string seen = string.Empty;
    while (DateTime.UtcNow < deadline)
    {
        lock (watched)
        {
            seen = watched.ToString();
        }

        if (seen.Contains(expected.GetValueOrDefault("xp", "0"), StringComparison.Ordinal)
            && seen.Contains(character, StringComparison.Ordinal))
        {
            break;
        }

        Thread.Sleep(500);
    }

    return seen;
}

static void LiveChecks(Harness harness, string liveRoot, string seen, Dictionary<string, string> expected)
{
    string character = expected.GetValueOrDefault("character", "Fixture Brute");
    Expect(
        harness,
        "a log created after launch is discovered and followed",
        seen.Contains(character, StringComparison.Ordinal),
        "the live readout never named the character");

    Expect(
        harness,
        "the live readout reports what the generator wrote",
        seen.Contains(expected.GetValueOrDefault("xp", "?"), StringComparison.Ordinal),
        "the live readout never reached the written experience total");

    Expect(
        harness,
        "communication lines are refused on the live path",
        !seen.Contains("dropme", StringComparison.Ordinal),
        "refused content reached the live output");

    // Replay the very same generated file. The live readout carries xp, influence
    // and tickets; the batch summary carries the whole fold, so the remaining
    // counters are checked there rather than left unasserted.
    Result replayed = Run(harness, liveRoot);
    string fold = $"damage {expected.GetValueOrDefault("damage", "?")}"
        + $" | defeats {expected.GetValueOrDefault("defeats", "?")}"
        + $" | xp {expected.GetValueOrDefault("xp", "?")}"
        + $" | inf {expected.GetValueOrDefault("inf", "?")}"
        + $" | activations {expected.GetValueOrDefault("activations", "?")}"
        + $" | tickets {expected.GetValueOrDefault("tickets", "?")}"
        + $" | market {expected.GetValueOrDefault("market", "?")}";

    Expect(
        harness,
        "every counter the generator wrote is folded",
        replayed.Out.Contains(fold, StringComparison.Ordinal),
        $"wanted: {fold}");

    Expect(
        harness,
        "the line before the banner is unattributed, not counted",
        replayed.Out.Contains(
            $"unattributed lines {expected.GetValueOrDefault("unattributed", "?")}",
            StringComparison.Ordinal),
        "unattributed count disagrees with the generator");

    Expect(
        harness,
        "communication lines are refused on the batch path",
        !replayed.Out.Contains("dropme", StringComparison.Ordinal),
        "refused content reached the batch output");
}

// The patterns, generated at build time; the top-level statements above declare the rest of Program.
internal static partial class Program
{
    [GeneratedRegex(@"^\d+\.\d+\.\d+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionNumber { get; }
}
