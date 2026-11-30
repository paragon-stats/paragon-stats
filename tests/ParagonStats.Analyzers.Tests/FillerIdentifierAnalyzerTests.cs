using System.Globalization;

using Microsoft.CodeAnalysis;

namespace ParagonStats.Analyzers.Tests;

/// <summary>
/// PS0002 - a filler abbreviation is reported only when it is the whole name,
/// after leading underscores and in any case, for every kind PS0001 checks.
/// </summary>
public sealed class FillerIdentifierAnalyzerTests
{
    [Theory]
    [InlineData("class Sample { void Run() { int res = 1; } }", "res")]
    [InlineData("class Sample { void Run() { string tmp = string.Empty; } }", "tmp")]
    [InlineData("class Sample { void Run(object ctx) { } }", "ctx")]
    [InlineData("class Sample { private int _cnt; }", "_cnt")]
    [InlineData("class Sample { void Run() { int TMP = 1; } }", "TMP")]
    [InlineData("class Sample { void Proc() { } }", "Proc")]
    [InlineData("class Dict { }", "Dict")]
    [InlineData("class Sample { void Run(System.Collections.Generic.List<int> items) { foreach (int elem in items) { } } }", "elem")]

    // Short and filler both: the more specific rule is the one reported.
    [InlineData("using System; class Sample { void Run() { Func<int> fn = () => 1; } }", "fn")]
    [InlineData("class Sample { void Run() { var rv = 1; } }", "rv")]
    public async Task A_filler_name_is_reported(string source, string expected)
    {
        Diagnostic diagnostic = Assert.Single(await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true));
        Assert.Equal(ShortIdentifierAnalyzer.FillerDiagnosticId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal($"'{expected}' names nothing - name it for what it holds", diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Theory]

    // Part of a longer name says something.
    [InlineData("class Sample { void Run() { int resultCount = 1; } }")]
    [InlineData("class Sample { void Run() { string tempPath = string.Empty; } }")]
    [InlineData("class Sample { void StartProcess() { } }")]

    // Generic words are legitimate too often to refuse; review judges them.
    [InlineData("class Sample { void Run(int value, int item, int result, int data, int output) { } }")]
    public async Task A_filler_word_inside_a_longer_name_is_left_alone(string source) =>
        Assert.Empty(await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true));
}
