using System.Text.RegularExpressions;

namespace ParagonStats.Core.Tests;

/// <summary>
/// Nothing in the product, its tests or its scripts is suppressed
/// (docs/style-guides/csharp.md, "Suppressions"): a pragma, a suppression attribute,
/// a NoWarn in a project file or a script property that turns analysis off fails
/// here, so the rule is not review only.
/// </summary>
public sealed partial class SuppressionTests
{
    private static readonly string[] SourceFolders = ["src", "tests", "scripts", "tools"];

    private static readonly string[] ProjectExtensions = [".csproj", ".props", ".targets"];

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    [GeneratedRegex(@"^\s*(#pragma\s+warning\s+disable\b|\[(assembly:\s*|module:\s*)?(System\.Diagnostics\.CodeAnalysis\.)?(Unconditional)?SuppressMessage\b)", RegexOptions.Multiline | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SourceSuppression { get; }

    // A file-based script's own properties, which would turn its analyzers or their verdict off.
    [GeneratedRegex(@"^\s*#:property\s+(RunAnalyzers|TreatWarningsAsErrors|EnforceCodeStyleInBuild)\s*=\s*false\b", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ScriptSuppression { get; }

    [GeneratedRegex(@"<NoWarn\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ProjectSuppression { get; }

    [Fact]
    public void No_source_file_or_project_suppresses_a_finding()
    {
        string root = DevScripts.RepositoryRoot;
        IEnumerable<string> sources = SourceFolders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Join(root, folder), "*.cs", SearchOption.AllDirectories))
            .Where(path => !IsBuildOutput(root, path) && Suppresses(File.ReadAllText(path)));
        IEnumerable<string> projects = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(path => ProjectExtensions.Contains(Path.GetExtension(path), StringComparer.Ordinal)
                && !IsBuildOutput(root, path)
                && ProjectSuppression.IsMatch(File.ReadAllText(path)));

        Assert.NotEmpty(Directory.EnumerateFiles(Path.Join(root, "src"), "*.cs", SearchOption.AllDirectories));
        Assert.NotEmpty(Directory.EnumerateFiles(Path.Join(root, "scripts"), "Program.cs", SearchOption.AllDirectories));
        Assert.Empty(sources);
        Assert.Empty(projects);
    }

    [Theory]
    [InlineData("#pragma warning disable CA1031")]
    [InlineData("    #pragma warning disable SYSLIB1054 // reason")]
    [InlineData("[SuppressMessage(\"Design\", \"CA1031\")]")]
    [InlineData("[assembly: System.Diagnostics.CodeAnalysis.SuppressMessage(\"x\", \"y\")]")]
    [InlineData("    [UnconditionalSuppressMessage(\"Trimming\", \"IL2026\")]")]
    [InlineData("#:property RunAnalyzers=false")]
    [InlineData("#:property TreatWarningsAsErrors=false")]
    [InlineData("#:property EnforceCodeStyleInBuild=False")]
    public void A_seeded_suppression_is_found(string line)
    {
        Assert.True(Suppresses("namespace Sample;\n" + line + "\n"), line);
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
    [InlineData("#:property RunAnalyzers=true")]
    [InlineData("// #:property RunAnalyzers=false")]
    public void Text_that_only_names_a_suppression_is_not_one(string line)
    {
        Assert.False(Suppresses(line), line);
    }

    private static bool Suppresses(string text) => SourceSuppression.IsMatch(text) || ScriptSuppression.IsMatch(text);

    // obj/ holds generated code, which is not authored; bin/ holds copies.
    private static bool IsBuildOutput(string root, string path) =>
        Path.GetRelativePath(root, path).Split(Separators)
            .Any(segment => segment is "obj" or "bin" or ".git" or ".claude");
}
