using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ParagonStats.Core.Tests;

/// <summary>
/// <c>AllowUnsafeBlocks</c> is on for ParagonStats.Core only because the
/// <c>LibraryImport</c> generator writes unsafe code for the console calls
/// (docs/style-guides/csharp.md, "The one exception"). Nothing stops authored
/// code from using it too, so this fails on an <c>unsafe</c>, <c>fixed</c> or
/// <c>stackalloc</c> keyword in any authored C# file. Files are read through the
/// compiler's parser, so the words in a comment or a string do not count;
/// generated files under <c>obj/</c> are not authored and are left out.
/// </summary>
public sealed class UnsafeCodeTests
{
    private static readonly string[] SourceFolders = ["src", "tests", "scripts", "tools"];

    private static readonly SyntaxKind[] UnsafeKeywords = [SyntaxKind.UnsafeKeyword, SyntaxKind.FixedKeyword, SyntaxKind.StackAllocKeyword];

    private static readonly CSharpParseOptions Parsing = new(LanguageVersion.Preview);

    [Fact]
    public void No_authored_file_uses_unsafe_code()
    {
        string root = DevScripts.RepositoryRoot;
        IEnumerable<string> unsafeFiles = SourceFolders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Join(root, folder), "*.cs", SearchOption.AllDirectories))
            .Where(path => !DevScripts.IsBuildOutput(path) && UsesUnsafeCode(File.ReadAllText(path)));

        Assert.NotEmpty(Directory.EnumerateFiles(Path.Join(root, "src"), "*.cs", SearchOption.AllDirectories));
        Assert.Empty(unsafeFiles);
    }

    [Theory]
    [InlineData("unsafe class C { }")]
    [InlineData("class C { unsafe void M() { } }")]
    [InlineData("class C { void M() { unsafe { } } }")]
    [InlineData("class C { void M(byte[] bytes) { fixed (byte* first = bytes) { } } }")]
    [InlineData("unsafe struct S { fixed byte buffer[4]; }")]
    [InlineData("class C { void M() { System.Span<int> values = stackalloc int[4]; } }")]
    public void Seeded_unsafe_code_is_found(string text)
    {
        Assert.True(UsesUnsafeCode(text), text);
    }

    [Theory]
    [InlineData("// a field, not a stackalloc")]
    [InlineData("class C { string text = \"unsafe fixed (stackalloc\"; }")]
    [InlineData("class C { bool unsafeName; int fixedCount; }")]
    public void Text_that_only_names_unsafe_code_is_not_unsafe(string text)
    {
        Assert.False(UsesUnsafeCode(text), text);
    }

    private static bool UsesUnsafeCode(string text) =>
        CSharpSyntaxTree.ParseText(text, Parsing, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken)
            .DescendantTokens()
            .Any(token => UnsafeKeywords.Contains(token.Kind()));
}
