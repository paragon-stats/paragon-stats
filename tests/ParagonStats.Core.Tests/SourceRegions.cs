using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ParagonStats.Core.Tests;

/// <summary>
/// Parses C# with no preprocessor symbols, so text under an <c>#if</c> that is
/// off is skipped text to the parser. The build's symbols are not guessed: the
/// text of every inactive region is parsed again as C#, recursively, and each
/// parse is returned, so a check sees code under any combination of symbols.
/// </summary>
internal static class SourceRegions
{
    internal static IEnumerable<SyntaxNode> ParseAll(string text, CSharpParseOptions options, CancellationToken cancellationToken)
    {
        SyntaxNode root = CSharpSyntaxTree.ParseText(text, options, cancellationToken: cancellationToken).GetRoot(cancellationToken);
        IEnumerable<SyntaxNode> inactive = root.DescendantTrivia(descendIntoTrivia: true)
            .Where(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia))
            .SelectMany(trivia => ParseAll(trivia.ToString(), options, cancellationToken));
        return inactive.Prepend(root);
    }
}
