using System.Text.RegularExpressions;

namespace ParagonStats.Core.Tests;

/// <summary>
/// Nothing in the product or its tests is suppressed (docs/style-guides/csharp.md,
/// "Suppressions"): a pragma, a suppression attribute or a NoWarn in a project
/// file fails here, so the rule is not review only.
/// </summary>
public sealed partial class SuppressionTests
{
    private static readonly string[] SourceFolders = ["src", "tests"];

    private static readonly string[] ProjectExtensions = [".csproj", ".props", ".targets"];

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    [GeneratedRegex(@"^\s*(#pragma\s+warning\s+disable\b|\[(assembly:\s*|module:\s*)?(System\.Diagnostics\.CodeAnalysis\.)?(Unconditional)?SuppressMessage\b)", RegexOptions.Multiline | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SourceSuppression { get; }

    [GeneratedRegex(@"<NoWarn\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ProjectSuppression { get; }

    [Fact]
    public void No_source_file_or_project_suppresses_a_finding()
    {
        string root = DevScripts.RepositoryRoot;
        IEnumerable<string> sources = SourceFolders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Join(root, folder), "*.cs", SearchOption.AllDirectories))
            .Where(path => !IsBuildOutput(root, path) && SourceSuppression.IsMatch(File.ReadAllText(path)));
        IEnumerable<string> projects = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(path => ProjectExtensions.Contains(Path.GetExtension(path), StringComparer.Ordinal)
                && !IsBuildOutput(root, path)
                && ProjectSuppression.IsMatch(File.ReadAllText(path)));

        Assert.NotEmpty(Directory.EnumerateFiles(Path.Join(root, "src"), "*.cs", SearchOption.AllDirectories));
        Assert.Empty(sources);
        Assert.Empty(projects);
    }

    [Theory]
    [InlineData("#pragma warning disable CA1031")]
    [InlineData("    #pragma warning disable SYSLIB1054 // reason")]
    [InlineData("[SuppressMessage(\"Design\", \"CA1031\")]")]
    [InlineData("[assembly: System.Diagnostics.CodeAnalysis.SuppressMessage(\"x\", \"y\")]")]
    [InlineData("    [UnconditionalSuppressMessage(\"Trimming\", \"IL2026\")]")]
    public void A_seeded_suppression_is_found(string line)
    {
        Assert.Matches(SourceSuppression, "namespace Sample;\n" + line + "\n");
    }

    [Fact]
    public void A_seeded_project_suppression_is_found()
    {
        Assert.Matches(ProjectSuppression, "<PropertyGroup><NoWarn>CS1591</NoWarn></PropertyGroup>");
    }

    [Theory]
    [InlineData("#pragma warning restore CA1031")]
    [InlineData("string text = \"#pragma warning disable\";")]
    [InlineData("// no SuppressMessage here")]
    public void Text_that_only_names_a_suppression_is_not_one(string line)
    {
        Assert.DoesNotMatch(SourceSuppression, line);
    }

    // obj/ holds generated code, which is not authored; bin/ holds copies.
    private static bool IsBuildOutput(string root, string path) =>
        Path.GetRelativePath(root, path).Split(Separators)
            .Any(segment => segment is "obj" or "bin" or ".git" or ".claude");
}
