// pr-summary — regenerate a PR body's auto-summary block from the PR's commits.
//
// Run:  dotnet run tools/pr-summary/Program.cs -- --pr <N> [--dry-run]
//       dotnet run tools/pr-summary/Program.cs -- --selftest
//
// Reads the PR's own commit list from the GitHub API — never the local checkout,
// which may be on a different branch than the PR being summarized. Parses the
// conventional commits, groups them by type, and for each linked issue
// (Closes/Refs #N) pulls the first paragraph of the issue's Objective.
// Multi-issue PRs get per-issue blocks ("**Issue #N — Title:**"), the shape
// homecoming-build-companion's tools/pr-summary.cs writes; the result is written
// between the <!-- auto-summary:start/end --> markers in the PR body via `gh`.
// It is not part of ParagonStats.slnx, so the solution's build and format never see it.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Commit = (string Sha, string Type, string? Scope, string Summary, System.Collections.Generic.IReadOnlyList<int> Issues);
using IssueInfo = (int Number, string Title, string Objective);

const string Start = "<!-- auto-summary:start -->";
const string End = "<!-- auto-summary:end -->";

if (args.Contains("--selftest", StringComparer.Ordinal))
{
    return SelfTest();
}

return Summarize(args);

static int Summarize(string[] args)
{
    (string? prNumber, bool dryRun) = ParseArguments(args);
    if (prNumber is null)
    {
        Console.Error.WriteLine("usage: --pr <N> [--dry-run] | --selftest");
        return 2;
    }

    string? repo = Repository();
    if (repo is null)
    {
        Console.Error.WriteLine("cannot determine the repository: set GITHUB_REPOSITORY or run inside a repo clone");
        return 2;
    }

    List<Commit> commits = GetCommits(repo, prNumber);
    Dictionary<int, IssueInfo> issues = commits
        .SelectMany(commit => commit.Issues)
        .Distinct()
        .Order()
        .ToDictionary(number => number, number => FetchIssue(repo, number));

    string summary = BuildSummary(commits, issues);
    string body = Run("gh", "api", $"repos/{repo}/pulls/{prNumber}", "--jq", ".body");
    string updated = ReplaceMarkers(body, summary);
    if (dryRun)
    {
        Console.WriteLine(updated);
        return 0;
    }

    if (string.Equals(updated, body, StringComparison.Ordinal))
    {
        Console.WriteLine("No auto-summary markers found (or no change); PR body left untouched.");
        return 0;
    }

    EditBody(prNumber, updated);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Updated PR #{prNumber} auto-summary ({commits.Count} commits, {issues.Count} issue(s))."));
    return 0;
}

// CI sets GITHUB_REPOSITORY; locally fall back to the checkout's remote. Null
// when neither is available, so the caller fails with usage, not a stack trace.
static string? Repository()
{
    string? repo = Environment.GetEnvironmentVariable("GITHUB_REPOSITORY");
    if (!string.IsNullOrEmpty(repo))
    {
        return repo;
    }

    try
    {
        return Run("gh", "repo", "view", "--json", "nameWithOwner", "--jq", ".nameWithOwner").Trim();
    }
    catch (InvalidOperationException)
    {
        return null;
    }
}

static void EditBody(string prNumber, string updated)
{
    // A folder of this run's own, created atomically, so no other user of the temp folder can claim the name first.
    DirectoryInfo folder = Directory.CreateTempSubdirectory("pr-summary-");
    string bodyFile = Path.Join(folder.FullName, "body.md");
    try
    {
        File.WriteAllText(bodyFile, updated);
        RunShown("gh", $"pr edit {prNumber} --body-file \"{bodyFile}\"", "pr", "edit", prNumber, "--body-file", bodyFile);
    }
    finally
    {
        // Best-effort cleanup: a delete failure must not mask the real exception
        // from the gh edit above.
        try
        {
            folder.Delete(recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"could not delete {folder.FullName}: {exception.Message}");
        }
    }
}

// --pr takes the next argument as an opaque value, and the last --pr wins.
static (string? PrNumber, bool DryRun) ParseArguments(string[] args)
{
    string? prNumber = null;
    bool dryRun = false;
    int index = 0;
    while (index < args.Length)
    {
        if (string.Equals(args[index], "--pr", StringComparison.Ordinal) && index + 1 < args.Length)
        {
            prNumber = args[index + 1];
            index += 2;
            continue;
        }

        dryRun |= string.Equals(args[index], "--dry-run", StringComparison.Ordinal);
        index++;
    }

    return (prNumber, dryRun);
}

static List<Commit> GetCommits(string repo, string prNumber)
{
    // The PR's own commit list, so the summary can never describe a different
    // branch than the PR it is written to. --paginate covers >30-commit PRs;
    // the parents filter drops merge commits (the old `git log --no-merges`).
    // Fields split by US (\x1f), records by RS (\x1e), same framing as before.
    // The jq program is one argv element (never shell-parsed), so its inner
    // quotes need no escaping layer.
    const string program = ".[] | select((.parents|length) < 2) | .sha[0:7] + \"\\u001f\" + .commit.message + \"\\u001e\"";
    string raw = Run("gh", "api", "--paginate", $"repos/{repo}/pulls/{prNumber}/commits", "--jq", program);
    return
    [
        .. raw.Split('\x1e', StringSplitOptions.RemoveEmptyEntries)
            .Select(record => record.Trim('\n', '\r').Split('\x1f'))
            .Where(parts => parts.Length >= 2)
            .Select(parts => ParseRecord(parts[0], parts[1])),
    ];
}

static Commit ParseRecord(string sha, string message)
{
    (string subject, string body) = SplitMessage(message);
    return ParseCommit(sha.Trim(), subject, body);
}

// A raw commit message -> (subject, body): the subject is the first line, the
// body everything after the first blank line (or after the subject when the
// blank separator is missing).
static (string Subject, string Body) SplitMessage(string message)
{
    string normalized = message.Replace("\r\n", "\n", StringComparison.Ordinal).Trim('\n');
    int newline = normalized.IndexOf('\n', StringComparison.Ordinal);
    return newline < 0
        ? (normalized.Trim(), string.Empty)
        : (normalized[..newline].Trim(), normalized[(newline + 1)..].TrimStart('\n'));
}

static Commit ParseCommit(string sha, string subject, string body)
{
    Match match = CommitSubject.Match(subject);
    string type = match.Success ? match.Groups["type"].Value.ToLowerInvariant() : "other";
    string? scope = match.Success && match.Groups["scope"].Success ? match.Groups["scope"].Value : null;
    string summary = match.Success ? match.Groups["summary"].Value : subject;
    return (sha, type, scope, summary, ExtractIssues(subject + "\n" + body));
}

static IReadOnlyList<int> ExtractIssues(string text) =>
    [
        .. IssueReference.Matches(text)
            .Select(match => int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture))
            .Distinct()
            .Order(),
    ];

static IssueInfo FetchIssue(string repo, int number)
{
    string title = Run("gh", "api", string.Create(CultureInfo.InvariantCulture, $"repos/{repo}/issues/{number}"), "--jq", ".title").Trim();
    string body = Run("gh", "api", string.Create(CultureInfo.InvariantCulture, $"repos/{repo}/issues/{number}"), "--jq", ".body");
    return ParseIssue(number, title, body);
}

static IssueInfo ParseIssue(int number, string title, string body) => (number, title, Section(body, "Objective"));

// A full issue-form body with acceptance checkboxes yields a summary that copies none of them.
static bool CopiesNoCriteria()
{
    const string body = "### Objective\n\nParse combat damage lines.\n\n### Acceptance criteria\n\n- [ ] the parser passes\n- [x] the build passes\n";
    string written = BuildSummary([ParseCommit("aaa1111", "feat(core): parse damage events", "Closes #21")], new() { [21] = ParseIssue(21, "Damage parsing", body) });
    return written.Contains("Parse combat damage lines.", StringComparison.Ordinal)
        && !written.Contains("Acceptance", StringComparison.OrdinalIgnoreCase)
        && !written.Contains("[ ]", StringComparison.Ordinal)
        && !written.Contains("[x]", StringComparison.OrdinalIgnoreCase);
}

// Pull a GitHub issue-form section: a heading (## or ###) whose text matches
// `label`, up to the next heading. Returns "" if absent.
static string Section(string body, string label)
{
    Match match = Regex.Match(
        body,
        @"^#{2,3}\s*" + Regex.Escape(label) + @"\s*$(?<content>.*?)(?=^#{1,3}\s|\z)",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Singleline,
        TimeSpan.FromSeconds(1));
    return match.Success ? match.Groups["content"].Value.Trim() : string.Empty;
}

static string BuildSummary(List<Commit> commits, Dictionary<int, IssueInfo> issues)
{
    if (issues.Count >= 2)
    {
        return MultiIssueSummary(commits, issues).Trim();
    }

    IssueInfo? single = issues.Count == 0 ? null : issues.Values.First();
    return SingleIssueSummary(commits, single).Trim();
}

static string MultiIssueSummary(List<Commit> commits, Dictionary<int, IssueInfo> issues)
{
    List<string> blocks = [.. issues.Values.OrderBy(issue => issue.Number).Select(issue => IssueBlock(commits, issue))];
    List<Commit> orphans = [.. commits.Where(commit => commit.Issues.Count == 0)];
    if (orphans.Count > 0)
    {
        blocks.Add("**Other changes:**\n\n" + GroupCommits(orphans).TrimEnd());
    }

    return string.Join("\n\n", blocks);
}

static string IssueBlock(List<Commit> commits, IssueInfo issue)
{
    List<Commit> owned = [.. commits.Where(commit => commit.Issues.Contains(issue.Number))];
    StringBuilder block = new();
    block.AppendLine(CultureInfo.InvariantCulture, $"**Issue #{issue.Number} — {issue.Title}:**");
    if (issue.Objective.Length > 0)
    {
        block.AppendLine(FirstParagraph(issue.Objective));
    }

    // An issue is listed only because a commit references it, so its group is never empty.
    block.AppendLine().Append(GroupCommits(owned));
    return block.ToString().TrimEnd();
}

static string SingleIssueSummary(List<Commit> commits, IssueInfo? single)
{
    StringBuilder summary = new();
    if (single is { Objective.Length: > 0 })
    {
        summary.AppendLine(FirstParagraph(single.Value.Objective)).AppendLine();
    }

    summary.Append(GroupCommits(commits).TrimEnd());
    return summary.ToString();
}

// An issue body saved from the web editor can carry CRLF line endings.
static string FirstParagraph(string text) => text.ReplaceLineEndings("\n").Split("\n\n", 2)[0].Trim();

static string GroupCommits(List<Commit> commits)
{
    // The headings of the owner's GitLab tool; every other type is Miscellaneous,
    // so no commit is ever left out of the summary.
    (string Type, string Heading)[] order =
    [
        ("feat", "🚀 Features"), ("fix", "🐛 Bug Fixes"), ("security", "🔒 Security"), ("perf", "⚡ Performance"),
        ("refactor", "🚜 Refactor"), ("docs", "📖 Documentation"), ("test", "🧪 Testing"),
    ];
    const string Miscellaneous = "⚙️ Miscellaneous";
    StringBuilder grouped = new();
    foreach ((string heading, List<Commit> group) in order
        .Select(entry => entry.Heading)
        .Append(Miscellaneous)
        .Select(heading => (heading, Group: commits.Where(commit => string.Equals(HeadingOf(order, commit, Miscellaneous), heading, StringComparison.Ordinal)).ToList()))
        .Where(entry => entry.Group.Count > 0))
    {
        grouped.AppendLine(CultureInfo.InvariantCulture, $"#### {heading}");
        foreach (Commit commit in group)
        {
            string scope = commit.Scope is null ? string.Empty : $"**{commit.Scope}:** ";
            grouped.AppendLine(CultureInfo.InvariantCulture, $"- {scope}{commit.Summary} ({commit.Sha})");
        }

        grouped.AppendLine();
    }

    return grouped.ToString();
}

static string HeadingOf((string Type, string Heading)[] order, Commit commit, string fallback) =>
    order.FirstOrDefault(entry => string.Equals(entry.Type, commit.Type, StringComparison.Ordinal)).Heading ?? fallback;

static string ReplaceMarkers(string body, string summary)
{
    Regex markers = new(Regex.Escape(Start) + ".*?" + Regex.Escape(End), RegexOptions.Singleline, TimeSpan.FromSeconds(1));
    string replacement = $"{Start}\n{summary}\n{End}";
    return markers.IsMatch(body) ? markers.Replace(body, replacement) : body;
}

// Each argument is its own element, so content with quotes or spaces (the jq
// program) is passed verbatim with no string-parsing layer.
static string Run(string file, params string[] arguments) => RunShown(file, string.Join(' ', arguments), arguments);

// As Run, with the command line a failure names given as it was always printed.
static string RunShown(string file, string shown, params string[] arguments)
{
    ProcessStartInfo info = new(file)
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    };
    foreach (string argument in arguments)
    {
        info.ArgumentList.Add(argument);
    }

    using Process process = Process.Start(info) ?? throw new InvalidOperationException($"failed to start {file}");
    string stdout = process.StandardOutput.ReadToEnd();
    string stderr = process.StandardError.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode == 0
        ? stdout
        : throw new InvalidOperationException(Failure(file, shown, process.ExitCode, stderr));
}

static string Failure(string file, string shown, int exitCode, string stderr) =>
    string.Create(CultureInfo.InvariantCulture, $"{file} {shown} exited {exitCode}: {stderr}");

// One commit of every type, listed in reverse, comes out under each heading in the fixed order.
static bool HeadingsInOrder()
{
    List<Commit> everyType =
    [
        ParseCommit("ttt0001", "test: cover it", string.Empty), ParseCommit("ddd0001", "docs: say it", string.Empty),
        ParseCommit("rrr0001", "refactor: name it", string.Empty), ParseCommit("ppp0001", "perf: speed it", string.Empty),
        ParseCommit("sss0001", "security: guard it", string.Empty), ParseCommit("fff0001", "fix: mend it", string.Empty),
        ParseCommit("nnn0001", "feat: add it", string.Empty), ParseCommit("ccc0001", "ci: run it", string.Empty),
    ];
    string[] headings = ["🚀 Features", "🐛 Bug Fixes", "🔒 Security", "⚡ Performance", "🚜 Refactor", "📖 Documentation", "🧪 Testing", "⚙️ Miscellaneous"];
    string ordered = BuildSummary(everyType, []);
    int[] positions = [.. headings.Select(heading => ordered.IndexOf("#### " + heading, StringComparison.Ordinal))];
    return positions.All(position => position >= 0) && positions.SequenceEqual(positions.Order());
}

static int SelfTest()
{
    List<Commit> commits =
    [
        ParseCommit("aaa1111", "feat(core): parse damage events", "Closes #21"),
        ParseCommit("bbb2222", "fix(cli): handle empty log", "Refs #22"),
        ParseCommit("ccc3333", "chore: tidy", string.Empty),
    ];
    Dictionary<int, IssueInfo> issues = new()
    {
        [21] = (21, "Damage parsing", "Parse combat damage lines.\n\nA second paragraph."),
        [22] = (22, "CLI robustness", "Handle malformed input."),
    };
    string written = BuildSummary(commits, issues).ReplaceLineEndings("\n");
    const string expected =
        "**Issue #21 — Damage parsing:**\nParse combat damage lines.\n\n#### 🚀 Features\n- **core:** parse damage events (aaa1111)\n\n"
        + "**Issue #22 — CLI robustness:**\nHandle malformed input.\n\n#### 🐛 Bug Fixes\n- **cli:** handle empty log (bbb2222)\n\n"
        + "**Other changes:**\n\n#### ⚙️ Miscellaneous\n- tidy (ccc3333)";
    List<string> missing = string.Equals(written, expected, StringComparison.Ordinal) ? [] : ["summary-shape"];

    missing.AddRange(HeadingsInOrder() ? [] : ["heading-order"]);
    missing.AddRange(CopiesNoCriteria() ? [] : ["no-criteria-copy"]);
    missing.AddRange(FirstParagraph("First line.\r\n\r\nSecond paragraph.") is "First line." ? [] : ["first-paragraph-crlf"]);

    string roundtrip = ReplaceMarkers($"x\n{Start}\nOLD\n{End}\ny", "NEW");
    if (!roundtrip.Contains("NEW", StringComparison.Ordinal) || roundtrip.Contains("OLD", StringComparison.Ordinal))
    {
        missing.Add("marker-replacement");
    }

    (string withBodySubject, string withBodyBody) = SplitMessage("feat(core): add parser\n\nLong body.\nCloses #5\n");
    if (!string.Equals(withBodySubject, "feat(core): add parser", StringComparison.Ordinal) || !withBodyBody.Contains("Closes #5", StringComparison.Ordinal) || withBodyBody.StartsWith('\n'))
    {
        missing.Add("split-with-body");
    }

    (string onlySubject, string onlyBody) = SplitMessage("chore: subject only");
    if (!string.Equals(onlySubject, "chore: subject only", StringComparison.Ordinal) || onlyBody.Length != 0)
    {
        missing.Add("split-subject-only");
    }

    // A failed edit names the body file in quotes, as the command line always read.
    string editFailure = Failure("gh", "pr edit 7 --body-file \"C:\\temp\\body.md\"", 1, "denied");
    if (!string.Equals(editFailure, "gh pr edit 7 --body-file \"C:\\temp\\body.md\" exited 1: denied", StringComparison.Ordinal))
    {
        missing.Add("failure-text");
    }

    if (missing.Count > 0)
    {
        Console.Error.WriteLine("SELFTEST FAILED, missing: " + string.Join(" | ", missing));
        Console.Error.WriteLine("--- output ---\n" + written);
        return 1;
    }

    Console.WriteLine("selftest ok");
    return 0;
}

// The patterns, generated at build time; the top-level statements above declare the rest of Program.
internal static partial class Program
{
    [GeneratedRegex(@"^(?<type>\w+)(?:\((?<scope>[^)]+)\))?!?:\s*(?<summary>.+)$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CommitSubject { get; }

    [GeneratedRegex(@"(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?|refs?)\s*:?\s+#(?<number>\d+)", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IssueReference { get; }
}
