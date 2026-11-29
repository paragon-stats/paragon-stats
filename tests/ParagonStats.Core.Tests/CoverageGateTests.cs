using System.Globalization;

namespace ParagonStats.Core.Tests;

/// <summary>
/// The build workflow's coverage gate, run as the workflow runs it: its
/// PowerShell and its threshold are read out of <c>build.yml</c> and executed
/// against a report summary, so the test exercises the gate itself rather than
/// a copy of it.
/// </summary>
public sealed class CoverageGateTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ps-gate-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("""{"summary":{}}""", false)] // no coverage figure
    [InlineData("""{"summary":{"coverablelines":0}}""", false)] // no figure, nothing to cover
    [InlineData("""{"summary":{"linecoverage":100,"coverablelines":0}}""", false)] // nothing to cover
    [InlineData("""{"summary":{"linecoverage":99.9,"coverablelines":1000}}""", false)]
    [InlineData("""{"summary":{"linecoverage":100,"coverablelines":1000}}""", true)]
    public void The_gate_passes_only_a_report_that_measured_full_line_coverage(string summary, bool passes)
    {
        bool found = PowerShellInstalled();
        Assert.SkipUnless(RunsTheGate(found, Environment.GetEnvironmentVariable("CI")), "pwsh (PowerShell 7) is not on the PATH, and the gate's script needs it");
        Assert.True(found, "pwsh (PowerShell 7) is not on the PATH; in CI the gate's tests must run, not skip");
        string[] workflow = File.ReadAllLines(Path.Join(DevScripts.RepositoryRoot, ".github", "workflows", "build.yml"));
        int step = Array.FindIndex(workflow, static line => string.Equals(line.Trim(), "- name: Coverage gate", StringComparison.Ordinal));
        string minimum = workflow.Skip(step).First(static line => line.TrimStart().StartsWith("MIN_COVERAGE:", StringComparison.Ordinal)).Split('\'')[1];
        string script = Path.Join(_root, "gate.ps1");
        File.WriteAllText(script, RunBlock(workflow, step));
        Directory.CreateDirectory(Path.Join(_root, "coveragereport"));
        File.WriteAllText(Path.Join(_root, "coveragereport", "Summary.json"), summary);
        Dictionary<string, string> environment = new(StringComparer.Ordinal) { ["MIN_COVERAGE"] = minimum };

        (int exit, string output, string error) = DevScripts.Run(_root, "pwsh", input: null, environment, "-NoProfile", "-NonInteractive", "-File", script);

        Assert.True(passes == (exit == 0), string.Create(CultureInfo.InvariantCulture, $"exit {exit}: {output}{error}"));
    }

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(false, null, false)] // a developer host without pwsh skips, saying why
    [InlineData(false, "true", true)] // CI runs the gate's tests, so a missing pwsh fails
    [InlineData(true, "true", true)]
    [InlineData(false, "TRUE", true)]
    [InlineData(false, "1", true)]
    [InlineData(false, "false", false)] // set, but saying no
    [InlineData(false, "0", false)]
    [InlineData(false, "", false)]
    public void The_gate_tests_skip_only_off_ci_and_only_without_pwsh(bool powerShellFound, string? continuousIntegration, bool runs)
    {
        Assert.Equal(runs, RunsTheGate(powerShellFound, continuousIntegration));
    }

    /// <summary>Security rule 5 cites these tests as the gate's proof, so CI may not skip them.</summary>
    private static bool RunsTheGate(bool powerShellFound, string? continuousIntegration) =>
        powerShellFound
        || string.Equals(continuousIntegration, "true", StringComparison.OrdinalIgnoreCase)
        || string.Equals(continuousIntegration, "1", StringComparison.Ordinal);

    private static bool PowerShellInstalled() =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(static folder => File.Exists(Path.Join(folder, OperatingSystem.IsWindows() ? "pwsh.exe" : "pwsh")));

    /// <summary>The body of a step's <c>run: |</c> block, dedented.</summary>
    private static string RunBlock(string[] workflow, int step)
    {
        int start = Array.FindIndex(workflow, step, static line => string.Equals(line.Trim(), "run: |", StringComparison.Ordinal)) + 1;
        int indent = workflow[start].Length - workflow[start].TrimStart().Length;
        IEnumerable<string> body = workflow.Skip(start).TakeWhile(line => line.Length == 0 || line.Length - line.TrimStart().Length >= indent);
        return string.Join('\n', body.Select(line => line.Length == 0 ? line : line[indent..]));
    }
}
