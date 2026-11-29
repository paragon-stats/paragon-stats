namespace ParagonStats.Core.Tests;

/// <summary>
/// Code scanning matches an upload to the alerts already on main by its category, which defaults to the
/// workflow path and job name. A <c>category</c> on the analyze or upload step changes it, so code
/// scanning cannot compare the pull request with main and the existing alerts are never closed.
/// </summary>
public sealed class CodeqlWorkflowTests
{
    [Fact]
    public void The_codeql_workflow_names_no_category_so_uploads_land_in_the_configuration_main_has()
    {
        string[] workflow = File.ReadAllLines(Path.Join(DevScripts.RepositoryRoot, ".github", "workflows", "codeql.yml"));

        Assert.Contains(workflow, static line => line.Contains("github/codeql-action/analyze@", StringComparison.Ordinal));
        Assert.Contains(workflow, static line => line.Contains("github/codeql-action/upload-sarif@", StringComparison.Ordinal));
        Assert.DoesNotContain(workflow, static line => line.TrimStart().StartsWith("category:", StringComparison.Ordinal));
        Assert.Contains(workflow, static line => string.Equals(line, "  analyze:", StringComparison.Ordinal));
    }
}
