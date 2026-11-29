namespace ParagonStats.Core.Tests;

/// <summary>
/// The build workflow finds the file-based scripts by the name <c>Program.cs</c>
/// and builds each with the analyzers on (docs/style-guides/csharp.md,
/// "Conventions"). A C# file under <c>scripts/</c> or <c>tools/</c> with any other
/// name would never be built that way, so it fails here.
/// </summary>
public sealed class ScriptLayoutTests
{
    private static readonly string[] ScriptFolders = ["scripts", "tools"];

    [Fact]
    public void Every_script_is_a_Program_cs_in_its_own_folder()
    {
        string root = DevScripts.RepositoryRoot;
        string[] sources =
        [
            .. ScriptFolders
                .SelectMany(folder => Directory.EnumerateFiles(Path.Join(root, folder), "*.cs", SearchOption.AllDirectories))
                .Where(path => !DevScripts.IsBuildOutput(path)),
        ];

        Assert.NotEmpty(sources);
        Assert.DoesNotContain(sources, path => !string.Equals(Path.GetFileName(path), "Program.cs", StringComparison.Ordinal));
    }
}
