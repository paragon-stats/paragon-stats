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
/// override, an interface implementation, a partial member's implementation,
/// and the parameters, type parameters and tuple element names of those - is
/// exempt by construction, and generated code is not analysed.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ShortIdentifierAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "PS0001";

    public const string FillerDiagnosticId = "PS0002";

    /// <summary>Measured after leading underscores are stripped, so `_id` violates and `_` does not.</summary>
    private const int MinimumLength = 3;

    /// <summary>The reason <see cref="Verdict"/> gives for a filler name, which PS0002 reports.</summary>
    private const string FillerReason = "names nothing";

    /// <summary>The longest word on the filler list; a longer name cannot be one.</summary>
    private const int LongestFiller = 5;

    /// <summary>
    /// The short names allowed besides the discard: the game's own word `xp`.
    /// `inf`, the other one, is three characters and passes on its length.
    /// `ex` is deliberately absent - a caught exception is named `exception`.
    /// </summary>
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase) { "xp" };

    /// <summary>Abbreviations that name nothing when they are the whole name.</summary>
    private static readonly HashSet<string> Filler = new(
        ["tmp", "temp", "buf", "buff", "ctx", "cfg", "conf", "res", "val", "obj", "str", "arr", "idx", "num", "ptr", "ret", "cnt", "len", "lst", "dict", "mgr", "msg", "req", "resp", "prm", "var", "tbl", "cur", "ele", "elem", "fn", "func", "proc", "param", "dto", "rv"],
        StringComparer.OrdinalIgnoreCase);

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Identifier is too short",
        "'{0}' {1} - name it for what it holds",
        "Naming",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A name shorter than three characters after its leading underscores, or one letter repeated, forces the reader to reconstruct meaning from context. Allowed: _, xp, inf.");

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

        // Members and types are symbols, so whether the code chose a name -
        // the member's own, or its parameters' and type parameters' - is
        // decided once per member, not once per parameter.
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
            SyntaxKind.ForEachStatement,
            SyntaxKind.CatchDeclaration,
            SyntaxKind.SingleVariableDesignation,
            SyntaxKind.LocalFunctionStatement,
            SyntaxKind.SimpleLambdaExpression,
            SyntaxKind.ParenthesizedLambdaExpression,
            SyntaxKind.AnonymousMethodExpression,
            SyntaxKind.TupleElement,
            SyntaxKind.TupleExpression,
            SyntaxKind.FromClause,
            SyntaxKind.LetClause,
            SyntaxKind.JoinClause,
            SyntaxKind.JoinIntoClause,
            SyntaxKind.QueryContinuation,
            SyntaxKind.AnonymousObjectMemberDeclarator,
            SyntaxKind.LabeledStatement,
            SyntaxKind.UsingDirective,
            SyntaxKind.ExternAliasDirective);
    }

    private static void AnalyzeSymbol(SymbolAnalysisContext context)
    {
        // A compiler-generated symbol, such as an event field's backing
        // field, reaches no symbol action, so it needs no test here.
        ISymbol symbol = context.Symbol;
        if (IsChosenElsewhere(symbol))
        {
            return;
        }

        if (!IsNamedByItsParameter(symbol))
        {
            Report(context, symbol);
        }

        foreach (ISymbol declared in DeclaredWith(symbol))
        {
            Report(context, declared);
        }
    }

    /// <summary>
    /// The parameters and type parameters a member declares. An accessor's
    /// belong to its property or are the implicit `value`; a delegate's are
    /// its Invoke method's, which reaches no symbol action of its own.
    /// </summary>
    private static IEnumerable<ISymbol> DeclaredWith(ISymbol symbol) => symbol switch
    {
        INamedTypeSymbol type => type.TypeParameters.Concat<ISymbol>(type.DelegateInvokeMethod?.Parameters ?? []),
        IMethodSymbol { AssociatedSymbol: null } method => method.TypeParameters.Concat<ISymbol>(method.Parameters.Where(parameter => !IsPropertyChosenElsewhere(parameter))),
        IPropertySymbol property => property.Parameters,
        _ => [],
    };

    /// <summary>A positional record's property is named by its parameter, checked there.</summary>
    private static bool IsNamedByItsParameter(ISymbol symbol) =>
        symbol is IPropertySymbol property && property.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax() is ParameterSyntax);

    /// <summary>A positional record's parameter declares a property, which may implement an interface's.</summary>
    private static bool IsPropertyChosenElsewhere(IParameterSymbol parameter) =>
        parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor
        && constructor.ContainingType.GetMembers(parameter.Name)
            .Any(member => IsNamedByItsParameter(member) && IsChosenElsewhere(member));

    /// <summary>
    /// An override, an interface implementation or a partial member's
    /// implementation takes its names from the declaration it fulfils. Where
    /// that declaration is in this compilation it is checked there; where it
    /// is in another assembly or in generated code the name is not this
    /// code's to change.
    /// </summary>
    private static bool IsChosenElsewhere(ISymbol symbol)
    {
        if (symbol.IsOverride || HasExplicitImplementationOrDefinition(symbol))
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

    private static bool HasExplicitImplementationOrDefinition(ISymbol symbol) => symbol switch
    {
        IMethodSymbol method => !method.ExplicitInterfaceImplementations.IsEmpty || method.PartialDefinitionPart is not null,
        IPropertySymbol property => !property.ExplicitInterfaceImplementations.IsEmpty || property.PartialDefinitionPart is not null,
        IEventSymbol eventSymbol => !eventSymbol.ExplicitInterfaceImplementations.IsEmpty,
        _ => false,
    };

    private static void AnalyzeDeclaration(SyntaxNodeAnalysisContext context)
    {
        SyntaxNode node = context.Node;

        // Tuple element names in a signature must match the declaration an
        // override or an implementation fulfils (CS8139, CS8141).
        if (node is TupleElementSyntax
            && SignatureOwner(node) is { } member
            && context.SemanticModel.GetDeclaredSymbol(member, context.CancellationToken) is { } symbol
            && IsChosenElsewhere(symbol))
        {
            return;
        }

        foreach (Diagnostic diagnostic in DeclaredIdentifiers(node).Select(Diagnose).OfType<Diagnostic>())
        {
            context.ReportDiagnostic(diagnostic);
        }
    }

    /// <summary>The diagnostic for a declared identifier, or null when its name breaks no rule.</summary>
    private static Diagnostic? Diagnose(SyntaxToken identifier) =>
        Verdict(identifier.ValueText) is { } reason ? Create(reason, identifier.GetLocation(), identifier.ValueText) : null;

    /// <summary>The member whose signature holds the node, or null when the node is inside a body.</summary>
    private static MemberDeclarationSyntax? SignatureOwner(SyntaxNode node)
    {
        foreach (SyntaxNode ancestor in node.Ancestors())
        {
            switch (ancestor)
            {
                case BlockSyntax or ArrowExpressionClauseSyntax:
                    return null;
                case MemberDeclarationSyntax member:
                    return member;
            }
        }

        return null;
    }

    private static IEnumerable<SyntaxToken> DeclaredIdentifiers(SyntaxNode node) => node switch
    {
        // A field or an event field is a symbol, checked once by AnalyzeSymbol.
        VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } => [],
        VariableDeclaratorSyntax declarator => [declarator.Identifier],
        ForEachStatementSyntax loop => [loop.Identifier],
        CatchDeclarationSyntax caught => [caught.Identifier],
        SingleVariableDesignationSyntax designation => [designation.Identifier],
        LocalFunctionStatementSyntax function =>
        [
            function.Identifier,
            .. function.TypeParameterList?.Parameters.Select(typeParameter => typeParameter.Identifier) ?? [],
            .. function.ParameterList.Parameters.Select(parameter => parameter.Identifier),
        ],
        SimpleLambdaExpressionSyntax lambda => [lambda.Parameter.Identifier],
        ParenthesizedLambdaExpressionSyntax lambda => lambda.ParameterList.Parameters.Select(parameter => parameter.Identifier),
        AnonymousMethodExpressionSyntax method => method.ParameterList?.Parameters.Select(parameter => parameter.Identifier) ?? [],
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
        ExternAliasDirectiveSyntax externAlias => [externAlias.Identifier],
        _ => [],
    };

    /// <summary>
    /// Reports a symbol at its first source location: a partial type's other
    /// parts repeat the name rather than choose it again.
    /// </summary>
    private static void Report(SymbolAnalysisContext context, ISymbol symbol)
    {
        if (Verdict(symbol.Name) is { } reason && symbol.Locations.FirstOrDefault(location => location.IsInSource) is { } location)
        {
            context.ReportDiagnostic(Create(reason, location, symbol.Name));
        }
    }

    private static Diagnostic Create(string reason, Location location, string name) =>
        string.Equals(reason, FillerReason, StringComparison.Ordinal)
            ? Diagnostic.Create(FillerRule, location, name)
            : Diagnostic.Create(Rule, location, name, reason);

    /// <summary>Why a name breaks a rule, or null when it breaks none.</summary>
    private static string? Verdict(string name)
    {
        // No name (an unnamed tuple element, the global namespace), or the discard.
        if (name.Length == 0 || string.Equals(name, "_", StringComparison.Ordinal))
        {
            return null;
        }

        // Leading underscores are decoration, not meaning: a private field
        // named _id is as opaque as one named id, and `_camelCase` is this
        // repo's field convention, so `_xp` passes as `xp` does.
        string bare = name.TrimStart('_');
        if (bare.Length <= LongestFiller && Filler.Contains(bare))
        {
            return FillerReason;
        }

        if (bare.Length < MinimumLength)
        {
            if (Allowed.Contains(bare))
            {
                return null;
            }

            return bare.Length == name.Length ? "is shorter than 3 characters" : "is shorter than 3 characters after its leading underscores";
        }

        return IsOneLetterRepeated(bare) ? "is one letter repeated" : null;
    }

    private static bool IsOneLetterRepeated(string bare)
    {
        char first = char.ToUpperInvariant(bare[0]);
        for (int position = 1; position < bare.Length; position++)
        {
            if (char.ToUpperInvariant(bare[position]) != first)
            {
                return false;
            }
        }

        return true;
    }
}
