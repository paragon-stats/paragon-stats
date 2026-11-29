// check-coverage-exclusions - keep the two coverage exclusion lists in step.
//
//   dotnet run scripts/dev/check-coverage-exclusions/Program.cs               (by hand: working tree)
//   dotnet run scripts/dev/check-coverage-exclusions/Program.cs -- --staged   (commit hook: staged content)
//
// Why this exists: coverage is excluded in two places, in two vocabularies, and
// nothing kept them in step.
//
//   build.yml  reportgenerator -classfilters:"-Namespace.Type;..."   (type names)
//   sonar.yml  /d:sonar.coverage.exclusions="**/File.cs,..."          (path globs)
//
// They drifted. VirtualTerminal was once filtered out of the local gate - its
// failure paths needed a host that refuses the P/Invoke, until #343 put the calls
// behind a seam and dropped the filter - but the Sonar list never learned about
// it, so Sonar counted all 20 of its lines as uncovered new code and reported
// 93.6% while the local gate read 100%. Two tools telling different stories about
// the same decision.
//
// The check is deliberately narrow: it maps a class filter to the file the type
// must live in and asserts the glob is present, and vice versa. It does NOT
// judge whether an exclusion is justified - that argument belongs in review.
//
// The mapping holds because StyleCop's SA1649 already requires a file to be
// named after the type it declares. One type, one file, one glob.

using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;

return Check(args.Contains("--staged", StringComparer.Ordinal));

static int Check(bool staged)
{
    string buildWorkflow = Path.Combine(".github", "workflows", "build.yml");
    string sonarWorkflow = Path.Combine(".github", "workflows", "sonar.yml");

    List<string> problems = [];
    string build = Read(buildWorkflow, staged, problems);
    string sonar = Read(sonarWorkflow, staged, problems);
    if (problems.Count > 0)
    {
        foreach (string missing in problems)
        {
            Console.Error.WriteLine($"[FAIL] {missing}");
        }

        return 2;
    }

    Match classFilters = ClassFilters.Match(build);
    Match coverageExclusions = CoverageExclusions.Match(sonar);

    if (!classFilters.Success)
    {
        Console.Error.WriteLine($"[FAIL] {buildWorkflow}: no -classfilters: setting found.");
        return 2;
    }

    if (!coverageExclusions.Success)
    {
        Console.Error.WriteLine($"[FAIL] {sonarWorkflow}: no sonar.coverage.exclusions setting found.");
        return 2;
    }

    // A class filter is "-Some.Namespace.Type"; the leading '-' means exclude.
    string[] filtered =
    [
        .. classFilters.Groups["list"].Value
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(entry => entry.StartsWith('-'))
            .Select(entry => entry[1..]),
    ];

    string[] excluded = coverageExclusions.Groups["list"].Value
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    problems.AddRange(UnmatchedFilters(filtered, excluded, buildWorkflow, sonarWorkflow));
    problems.AddRange(UnmatchedGlobs(filtered, excluded, buildWorkflow));
    return Report(problems, filtered.Length, excluded.Length);
}

// Every class filter needs the glob for the file its type lives in.
static IEnumerable<string> UnmatchedFilters(string[] filtered, string[] excluded, string buildWorkflow, string sonarWorkflow)
{
    // Entries that legitimately live on one side only. Each needs a reason, so the
    // list cannot quietly become the place drift goes to hide.
    Dictionary<string, string> classFilterOnly = new(StringComparer.Ordinal)
    {
        ["System.Text.RegularExpressions.Generated.*"] = "generated regex internals: no source file to glob",
    };

    return filtered
        .Where(type => !classFilterOnly.ContainsKey(type))
        .Select(type => (Type: type, Expected: $"**/{type[(type.LastIndexOf('.') + 1)..]}.cs"))
        .Where(entry => !excluded.Contains(entry.Expected, StringComparer.Ordinal))
        .Select(entry =>
            $"{entry.Type} is filtered out of the local coverage gate but not out of Sonar's."
            + $" Add {entry.Expected} to sonar.coverage.exclusions in {sonarWorkflow},"
            + $" or drop the class filter in {buildWorkflow}.");
}

// Every Sonar glob needs a class filter for the type its file declares.
static IEnumerable<string> UnmatchedGlobs(string[] filtered, string[] excluded, string buildWorkflow)
{
    Dictionary<string, string> sonarOnly = new(StringComparer.Ordinal)
    {
        ["scripts/**"] = "tooling scripts are not in the coverage report at all",
        ["**/Program.cs"] = "every Program.cs: the CLI entry point and the file-based scripts, none in the coverage report",
    };

    foreach (string glob in excluded.Where(glob => !sonarOnly.ContainsKey(glob)))
    {
        Match file = TypeGlob.Match(glob);
        if (!file.Success)
        {
            yield return $"{glob}: not a **/Type.cs glob and not in the sonar-only list. Add a reason there if it belongs.";
            continue;
        }

        string type = file.Groups["type"].Value;
        if (!filtered.Any(entry => entry.EndsWith('.' + type, StringComparison.Ordinal) || string.Equals(entry, type, StringComparison.Ordinal)))
        {
            yield return $"{glob} is excluded from Sonar's coverage but the type is still measured by the local gate."
                + $" Add a -{type} class filter in {buildWorkflow}, or drop the Sonar exclusion.";
        }
    }
}

static int Report(List<string> problems, int filterCount, int globCount)
{
    if (problems.Count > 0)
    {
        Console.Error.WriteLine("[FAIL] the two coverage exclusion lists disagree:");
        foreach (string problem in problems)
        {
            Console.Error.WriteLine($"  {problem}");
        }

        Console.Error.WriteLine();
        Console.Error.WriteLine("Both tools must tell the same story about what is not measured.");
        return 1;
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[OK] coverage exclusions agree ({filterCount} class filter(s), {globCount} Sonar glob(s))."));
    return 0;
}

static string Read(string path, bool staged, List<string> problems)
{
    if (staged)
    {
        return ReadStaged(path, problems);
    }

    if (!File.Exists(path))
    {
        problems.Add($"{path}: not found");
        return string.Empty;
    }

    return File.ReadAllText(path);
}

// The file as staged; git reads ":<path>" from the top of the tree whatever the folder.
// Arguments as a list, so the path stays one argument.
static string ReadStaged(string path, List<string> problems)
{
    System.Diagnostics.ProcessStartInfo info = new("git")
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        StandardOutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
    };
    info.ArgumentList.Add("show");
    info.ArgumentList.Add($":{path.Replace('\\', '/')}");
    try
    {
        using System.Diagnostics.Process git = System.Diagnostics.Process.Start(info)!;
        Task<string> error = git.StandardError.ReadToEndAsync();
        string text = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        if (git.ExitCode == 0)
        {
            return text;
        }

        problems.Add($"{path}: not in the index, or git cannot read it ({error.GetAwaiter().GetResult().Trim()})");
    }
    catch (Win32Exception exception)
    {
        problems.Add($"{path}: git could not start ({exception.Message})");
    }

    return string.Empty;
}

// The patterns, generated at build time; the top-level statements above declare the rest of Program.
internal static partial class Program
{
    [GeneratedRegex(@"-classfilters:""(?<list>[^""]*)""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ClassFilters { get; }

    [GeneratedRegex(@"sonar\.coverage\.exclusions=""(?<list>[^""]*)""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CoverageExclusions { get; }

    [GeneratedRegex(@"^\*\*/(?<type>[A-Za-z0-9_]+)\.cs$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TypeGlob { get; }
}
