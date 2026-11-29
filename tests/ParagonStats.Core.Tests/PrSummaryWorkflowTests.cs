namespace ParagonStats.Core.Tests;

/// <summary>
/// SonarCloud rule githubactions:S131 wants every shell <c>case</c> to end in <c>*)</c>. The PR number a
/// dispatch supplies is echoed in the error line, so a newline in it must not start a log line of its own.
/// </summary>
public sealed class PrSummaryWorkflowTests
{
    [Fact]
    public void The_pr_number_check_has_a_default_branch_and_strips_control_characters_from_its_error()
    {
        string[] workflow = File.ReadAllLines(Path.Join(DevScripts.RepositoryRoot, ".github", "workflows", "pr-summary.yml"));

        Assert.Contains(workflow, static line => string.Equals(line.Trim(), "*)", StringComparison.Ordinal));
        Assert.Contains(workflow, static line => line.Contains("${PR_NUMBER//[[:cntrl:]]/ }", StringComparison.Ordinal));
    }
}
