using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Emit;

namespace ParagonStats.Analyzers.Tests;

/// <summary>Compiles a snippet against the running platform and runs the analyzer over it.</summary>
internal static class AnalyzerCompilation
{
    private static readonly CSharpCompilationOptions Options = new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);

    public static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source, params MetadataReference[] libraries) =>
        AnalyzeFilesAsync([("Sample.cs", source)], libraries);

    /// <summary>Several files, named so a `.g.cs` one counts as generated code.</summary>
    public static async Task<ImmutableArray<Diagnostic>> AnalyzeFilesAsync(IEnumerable<(string Path, string Text)> files, params MetadataReference[] libraries) =>
        await Create("AnalyzerTests", files, libraries)
            .WithAnalyzers([new ShortIdentifierAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken)
            .ConfigureAwait(false);

    /// <summary>A separate assembly, so its members reach the analyzed code as metadata.</summary>
    public static MetadataReference Compile(string source)
    {
        using MemoryStream image = new();
        EmitResult result = Create("Library", [("Library.cs", source)], []).Emit(image, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    private static CSharpCompilation Create(string assemblyName, IEnumerable<(string Path, string Text)> files, IEnumerable<MetadataReference> libraries)
    {
        string platform = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        IEnumerable<MetadataReference> references = platform
            .Split(Path.PathSeparator)
            .Where(path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path));

        return CSharpCompilation.Create(
            assemblyName,
            files.Select(file => CSharpSyntaxTree.ParseText(file.Text, path: file.Path, cancellationToken: TestContext.Current.CancellationToken)),
            references.Concat(libraries),
            Options);
    }
}
