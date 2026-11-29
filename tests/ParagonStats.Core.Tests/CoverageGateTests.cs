using System.Globalization;

namespace ParagonStats.Core.Tests;

/// <summary>
/// The build workflow gates line coverage with ReportGenerator's own threshold, which
/// exits non-zero below it. The tool passes a report with no coverable lines, so the
/// workflow refuses that case itself (docs/style-guides/security.md, rule 5).
/// </summary>
public sealed class CoverageGateTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ps-gate-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void The_report_step_passes_the_threshold_and_the_tool_fails_a_report_below_it()
    {
        // The tool ignores the dash-prefixed spelling, so only the bare argument counts.
        string threshold = Assert.Single([.. ReportArguments().Where(static argument => argument.StartsWith("minimumCoverageThresholds:", StringComparison.Ordinal))]);
        Assert.Equal("minimumCoverageThresholds:lineCoverage=100", threshold);
        string report = Path.Join(_root, "coverage.xml");
        File.WriteAllText(report, Cobertura(covered: 999, total: 1000));

        (int exit, string output, string error) = DevScripts.Run(
            DevScripts.RepositoryRoot,
            "dotnet",
            input: null,
            environment: null,
            "tool",
            "run",
            "reportgenerator",
            "-reports:" + report,
            "-targetdir:" + Path.Join(_root, "report"),
            "-reporttypes:JsonSummary",
            threshold);

        Assert.NotEqual(0, exit);
        Assert.Contains("below the minimum threshold", output + error, StringComparison.Ordinal);
    }

    [Fact]
    public void The_build_workflow_refuses_a_report_with_no_coverable_lines()
    {
        Assert.Contains(Workflow(), static line => !IsComment(line) && line.Contains(".summary.coverablelines)", StringComparison.Ordinal));
    }

    private static string[] Workflow() =>
        File.ReadAllLines(Path.Join(DevScripts.RepositoryRoot, ".github", "workflows", "build.yml"));

    /// <summary>The folded lines that follow the reportgenerator command at its own indent, comments excluded.</summary>
    private static string[] ReportArguments()
    {
        string[] workflow = Workflow();
        int command = Array.FindIndex(workflow, static line => line.TrimStart().StartsWith("dotnet tool run reportgenerator ", StringComparison.Ordinal));
        Assert.True(command >= 0, "build.yml runs no reportgenerator command");
        int indent = Indent(workflow[command]);
        return [.. workflow.Skip(command + 1).TakeWhile(line => Indent(line) == indent && !IsComment(line)).Select(static line => line.Trim())];
    }

    private static int Indent(string line) => line.Length - line.TrimStart().Length;

    private static bool IsComment(string line) => line.TrimStart().StartsWith('#');

    private static string Cobertura(int covered, int total) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><coverage version=\"1\" timestamp=\"1\"><packages><package name=\"Demo\"><classes>"
        + "<class name=\"Demo.Covered\" filename=\"Covered.cs\"><methods/><lines>"
        + string.Concat(Enumerable.Range(1, total).Select(line => string.Create(CultureInfo.InvariantCulture, $"<line number=\"{line}\" hits=\"{(line <= covered ? 1 : 0)}\" branch=\"False\"/>")))
        + "</lines></class></classes></package></packages></coverage>";
}
