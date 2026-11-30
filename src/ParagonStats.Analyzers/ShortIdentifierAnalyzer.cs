using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace ParagonStats.Analyzers;

/// <summary>
/// PS0001 - a declared name shorter than three characters, or one letter
/// repeated, says nothing about what it holds. PS0002 - a name that is a
/// filler abbreviation as a whole says nothing either. The rule, the allowed
/// names, the filler list and why nothing off the shelf can express them are
/// documented once in docs/style-guides/csharp.md (#234, #354).
/// Scope: every name the code declares. A name the code does not choose - an
/// override, an interface implementation, the parameters and type parameters
/// of those, operators, accessors, compiler-generated symbols - is exempt by
/// construction, and generated code is not analysed.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ShortIdentifierAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "PS0001";

    public const string FillerDiagnosticId = "PS0002";

    /// <summary>Measured after leading underscores are stripped, so `_id` violates and `_` does not.</summary>
    private const int MinimumLength = 3;

    /// <summary>
    /// The exemptions, and only these: the game's own words (which already
    /// appear as xpRate/infRate). The discard needs no entry - it is empty
    /// once its underscore is stripped. `ex` is deliberately absent - a
    /// caught exception is named `exception`.
    /// </summary>
    private static readonly ImmutableHashSet<string> Allowed =
        ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "xp", "inf");

    /// <summary>Abbreviations that name nothing when they are the whole name.</summary>
    private static readonly ImmutableHashSet<string> Filler = ImmutableHashSet.Create(
        StringComparer.OrdinalIgnoreCase,
        ["tmp", "temp", "buf", "buff", "ctx", "cfg", "conf", "res", "val", "obj", "str", "arr", "idx", "num", "ptr", "ret", "cnt", "len", "lst", "dict", "mgr", "msg", "req", "resp", "prm", "var", "tbl", "cur", "ele", "elem", "fn", "func", "proc", "param", "dto", "rv"]);

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Identifier is too short",
        "'{0}' {1} - name it for what it holds",
        "Naming",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Short identifiers force the reader to reconstruct meaning from context. Allowed: _, xp, inf.");

    private static readonly DiagnosticDescriptor FillerRule = new(
        FillerDiagnosticId,
        "Identifier names nothing",
        "'{0}' names nothing - name it for what it holds",
        "Naming",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A filler abbreviation such as tmp, ctx or proc tells the reader nothing about what the name holds.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rule, FillerRule];

    public override void Initialize(AnalysisContext context)
    {
        // The house guard is throw-on-null (ArgumentNullException.ThrowIfNull
        // everywhere in Core); netstandard2.0 lacks the helper, not the rule.
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        // Members and types are symbols, so whether the code chose the name
        // is a question about the symbol, not its syntax.
        context.RegisterSymbolAction(
            AnalyzeSymbol,
            SymbolKind.NamedType,
            SymbolKind.Method,
            SymbolKind.Property,
            SymbolKind.Event,
            SymbolKind.Field,
            SymbolKind.Namespace);

        // Everything declared inside a body has no symbol action.
        context.RegisterSyntaxNodeAction(
            AnalyzeDeclaration,
            SyntaxKind.VariableDeclarator,
            SyntaxKind.Parameter,
            SyntaxKind.TypeParameter,
            SyntaxKind.ForEachStatement,
            SyntaxKind.CatchDeclaration,
            SyntaxKind.SingleVariableDesignation,
            SyntaxKind.LocalFunctionStatement,
            SyntaxKind.TupleElement,
            SyntaxKind.TupleExpression,
            SyntaxKind.FromClause,
            SyntaxKind.LetClause,
            SyntaxKind.JoinClause,
            SyntaxKind.JoinIntoClause,
            SyntaxKind.QueryContinuation,
            SyntaxKind.AnonymousObjectMemberDeclarator,
            SyntaxKind.LabeledStatement,
            SyntaxKind.UsingDirective);
    }

    private static void AnalyzeSymbol(SymbolAnalysisContext context)
    {
        // A compiler-generated symbol, such as an event field's backing
        // field, reaches no symbol action, so it needs no test here.
        ISymbol symbol = context.Symbol;
        if (IsChosenElsewhere(symbol) || !IsNamedByTheCode(symbol))
        {
            return;
        }

        foreach (Location location in symbol.Locations.Where(location => location.IsInSource))
        {
            Report(context.ReportDiagnostic, symbol.Name, location);
        }
    }

    /// <summary>
    /// Operators, conversions, constructors, accessors and explicit interface
    /// implementations carry a name the language fixes; an indexer is `this`.
    /// A positional record's property is named by its parameter, checked there.
    /// </summary>
    private static bool IsNamedByTheCode(ISymbol symbol) => symbol switch
    {
        IMethodSymbol method => method.MethodKind == MethodKind.Ordinary,
        IPropertySymbol property => !property.IsIndexer && !property.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax() is ParameterSyntax),
        INamespaceSymbol namespaceSymbol => !namespaceSymbol.IsGlobalNamespace,
        _ => true,
    };

    /// <summary>
    /// An override or an interface implementation takes its name from the
    /// declaration it fulfils. Where that declaration is in this compilation
    /// it is checked there; where it is in another assembly the name is not
    /// this code's to change.
    /// </summary>
    private static bool IsChosenElsewhere(ISymbol symbol)
    {
        if (symbol.IsOverride || HasExplicitImplementation(symbol))
        {
            return true;
        }

        INamedTypeSymbol? owner = symbol.ContainingType;
        return owner is not null
            && symbol is IMethodSymbol or IPropertySymbol or IEventSymbol
            && owner.AllInterfaces
                .SelectMany(contract => contract.GetMembers(symbol.Name))
                .Any(member => SymbolEqualityComparer.Default.Equals(owner.FindImplementationForInterfaceMember(member), symbol));
    }

    private static bool HasExplicitImplementation(ISymbol symbol) => symbol switch
    {
        IMethodSymbol method => !method.ExplicitInterfaceImplementations.IsEmpty,
        IPropertySymbol property => !property.ExplicitInterfaceImplementations.IsEmpty,
        IEventSymbol eventSymbol => !eventSymbol.ExplicitInterfaceImplementations.IsEmpty,
        _ => false,
    };

    private static void AnalyzeDeclaration(SyntaxNodeAnalysisContext context)
    {
        SyntaxNode node = context.Node;

        // A parameter or type parameter of an override or an implementation
        // matches the declaration it fulfils (CA1725 holds parameters to it).
        if (node is ParameterSyntax or TypeParameterSyntax
            && context.SemanticModel.GetDeclaredSymbol(node, context.CancellationToken)?.ContainingSymbol is { } owner
            && IsChosenElsewhere(owner))
        {
            return;
        }

        foreach (SyntaxToken identifier in DeclaredIdentifiers(node))
        {
            Report(context.ReportDiagnostic, identifier.ValueText, identifier.GetLocation());
        }
    }

    private static IEnumerable<SyntaxToken> DeclaredIdentifiers(SyntaxNode node) => node switch
    {
        // A field or an event field is a symbol, checked once by AnalyzeSymbol.
        VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } => [],
        VariableDeclaratorSyntax declarator => [declarator.Identifier],
        ParameterSyntax parameter => [parameter.Identifier],
        TypeParameterSyntax typeParameter => [typeParameter.Identifier],
        ForEachStatementSyntax loop => [loop.Identifier],
        CatchDeclarationSyntax caught => [caught.Identifier],
        SingleVariableDesignationSyntax designation => [designation.Identifier],
        LocalFunctionStatementSyntax function => [function.Identifier],
        TupleElementSyntax element => [element.Identifier],
        TupleExpressionSyntax tuple => tuple.Arguments.Where(argument => argument.NameColon is not null).Select(argument => argument.NameColon!.Name.Identifier),
        FromClauseSyntax fromClause => [fromClause.Identifier],
        LetClauseSyntax letClause => [letClause.Identifier],
        JoinClauseSyntax joinClause => [joinClause.Identifier],
        JoinIntoClauseSyntax intoClause => [intoClause.Identifier],
        QueryContinuationSyntax continuation => [continuation.Identifier],
        AnonymousObjectMemberDeclaratorSyntax { NameEquals: { } member } => [member.Name.Identifier],
        LabeledStatementSyntax label => [label.Identifier],
        UsingDirectiveSyntax { Alias: { } alias } => [alias.Name.Identifier],
        _ => [],
    };

    private static void Report(Action<Diagnostic> report, string name, Location location)
    {
        // Leading underscores are decoration, not meaning: a private field
        // named _id is as opaque as one named id. Strip them before every
        // test, or `_xp` would fail a rule that clears `xp` - and
        // `_camelCase` is this repo's field convention.
        string bare = name.TrimStart('_');
        if (bare.Length == 0 || Allowed.Contains(bare))
        {
            return;
        }

        if (Filler.Contains(bare))
        {
            report(Diagnostic.Create(FillerRule, location, name));
        }
        else if (bare.Length < MinimumLength)
        {
            report(Diagnostic.Create(Rule, location, name, $"is shorter than {MinimumLength} characters"));
        }
        else if (bare.All(letter => char.ToUpperInvariant(letter) == char.ToUpperInvariant(bare[0])))
        {
            report(Diagnostic.Create(Rule, location, name, "is one letter repeated"));
        }
    }
}
