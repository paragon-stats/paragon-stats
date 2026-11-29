namespace ParagonStats.Core.Tests;

/// <summary>
/// The build workflow gates line coverage with ReportGenerator's own threshold, which
/// exits non-zero below it. The tool passes a report with no coverable lines, so the
/// workflow refuses that case itself (docs/style-guides/security.md, rule 5).
/// </summary>
public sealed class CoverageGateTests
{
    [Fact]
    public void The_build_workflow_gates_full_line_coverage_and_refuses_a_report_that_measured_nothing()
    {
        string workflow = File.ReadAllText(Path.Join(DevScripts.RepositoryRoot, ".github", "workflows", "build.yml")).ReplaceLineEndings("\n");

        Assert.Contains("minimumCoverageThresholds:lineCoverage=100\n", workflow, StringComparison.Ordinal);
        Assert.Contains(".summary.coverablelines)", workflow, StringComparison.Ordinal);
    }
}
