using System.Collections.Immutable;
using System.Globalization;

using Microsoft.CodeAnalysis;

namespace ParagonStats.Analyzers.Tests;

/// <summary>
/// PS0001 drives a real compilation rather than a string match, so what is
/// asserted is what the compiler will report at build time.
/// </summary>
public sealed class ShortIdentifierAnalyzerTests
{
    /// <summary>
    /// A library compiled on its own, so the members below come from another
    /// assembly, as the base class library's do. Its names are short on purpose.
    /// </summary>
    private const string Library = """
        public abstract class Shape
        {
            public abstract int Ab(int xy);

            public virtual void Go<T>() { }
        }

        public interface IPlot
        {
            int Ab { get; }

            event System.EventHandler On;

            void Do(int xy);
        }

        public interface IShortProperty
        {
            int Ab { get; }
        }

        public interface IShortEvent
        {
            event System.EventHandler On;
        }

        public abstract class Paired
        {
            public abstract (int ab, int cd) Pair();

            public abstract void Take((int ab, int cd) pair);
        }

        public interface ITupled
        {
            (string ab, int cd) Get();
        }
        """;

    [Theory]

    // Locals, in every shape a method body produces them.
    [InlineData("class Sample { void Run() { int ab = 1; } }", "ab")]
    [InlineData("class Sample { void Run() { for (int qq = 0; qq < 1; qq++) { } } }", "qq")]
    [InlineData("class Sample { void Run(System.Collections.Generic.List<int> items) { foreach (var it in items) { } } }", "it")]
    [InlineData("class Sample { void Run() { try { } catch (System.Exception e) { } } }", "e")]
    [InlineData("class Sample { bool Run(string text) => int.TryParse(text, out var vv); }", "vv")]
    [InlineData("class Sample { void Run(object value) { if (value is string st) { } } }", "st")]

    // The loop counters are not exempt.
    [InlineData("class Sample { void Run() { for (int i = 0; i < 1; i++) { } } }", "i")]
    [InlineData("class Sample { void Run() { for (int j = 0; j < 1; j++) { } } }", "j")]
    [InlineData("class Sample { void Run() { for (int k = 0; k < 1; k++) { } } }", "k")]

    // Parameters, in every declaration that has them.
    [InlineData("class Sample { void Run(int ab) { } }", "ab")]
    [InlineData("class Sample { Sample(int ab) { } }", "ab")]
    [InlineData("class Sample(int ab) { }", "ab")]
    [InlineData("class Sample { int this[int ab] => ab; }", "ab")]
    [InlineData("class Sample { public static Sample operator +(Sample ab, Sample right) => ab; }", "ab")]
    [InlineData("delegate void Run(int ab);", "ab")]
    [InlineData("using System; class Sample { void Run() { Func<int, int> mapper = a => a; } }", "a")]
    [InlineData("using System; class Sample { void Run() { Func<int, int> mapper = (int ab) => ab; } }", "ab")]
    [InlineData("using System; class Sample { void Run() { Func<int, int> mapper = delegate (int ab) { return ab; }; } }", "ab")]
    [InlineData("class Sample { void Run() { int Local(int ab) => ab; } }", "ab")]

    // Type parameters.
    [InlineData("class Sample<T> { }", "T")]
    [InlineData("class Sample { void Run<T>() { } }", "T")]
    [InlineData("class Sample { void Run() { void Local<T>() { } } }", "T")]
    [InlineData("delegate void Run<T>();", "T")]

    // Tuple element names, declared and in an expression.
    [InlineData("class Sample { (int ab, int count) Run() => default; }", "ab")]
    [InlineData("class Sample { void Run() { (int ab, int count) pair = default; } }", "ab")]
    [InlineData("class Sample { void Run() { var pair = (ab: 1, count: 2); } }", "ab")]
    [InlineData("using Pair = (int ab, int count); class Sample { }", "ab")]

    // Query range variables.
    [InlineData("using System.Linq; class Sample { object Run(int[] items) => from ab in items select ab; }", "ab")]
    [InlineData("using System.Linq; class Sample { object Run(int[] items) => from item in items let ab = item select ab; }", "ab")]
    [InlineData("using System.Linq; class Sample { object Run(int[] items) => from item in items join ab in items on item equals ab select item; }", "ab")]
    [InlineData("using System.Linq; class Sample { object Run(int[] items) => from item in items join other in items on item equals other into ab select ab; }", "ab")]
    [InlineData("using System.Linq; class Sample { object Run(int[] items) => from item in items select item into ab select ab; }", "ab")]

    // Types, members and namespace segments.
    [InlineData("class Ab { }", "Ab")]
    [InlineData("struct Ab { }", "Ab")]
    [InlineData("interface IA { }", "IA")]
    [InlineData("record Ab;", "Ab")]
    [InlineData("enum Ab { None }", "Ab")]
    [InlineData("delegate void Ab(int count);", "Ab")]
    [InlineData("class Sample { void Ab() { } }", "Ab")]
    [InlineData("class Sample { void Run() { void Ab() { } } }", "Ab")]
    [InlineData("class Sample { int Ab { get; set; } }", "Ab")]
    [InlineData("class Sample { event System.Action Ab; }", "Ab")]
    [InlineData("class Sample { event System.Action Ab { add { } remove { } } }", "Ab")]
    [InlineData("class Sample { private int id; }", "id")]
    [InlineData("enum Colour { Ab, Red }", "Ab")]
    [InlineData("namespace Ab.Inner { class Sample { } }", "Ab")]
    [InlineData("namespace Outer.Ab;", "Ab")]

    // The other names a declaration chooses.
    [InlineData("class Sample { object Run() => new { Ab = 1 }; }", "Ab")]
    [InlineData("class Sample { void Run() { ab: return; } }", "ab")]
    [InlineData("using Ab = System.Text.StringBuilder; class Sample { }", "Ab")]
    [InlineData("extern alias Lb; class Sample { }", "Lb")]
    public async Task Short_identifiers_are_reported(string source, string expected)
    {
        Diagnostic diagnostic = Assert.Single(await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true));
        Assert.Equal(ShortIdentifierAnalyzer.DiagnosticId, diagnostic.Id);
        Assert.Equal($"'{expected}' is shorter than 3 characters - name it for what it holds", diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Theory]

    // Leading underscores are decoration, not meaning, and a name made only of
    // underscores is not the discard.
    [InlineData("class Sample { private int _id; }", "_id")]
    [InlineData("class Sample { private int __ab; }", "__ab")]
    [InlineData("class Sample { private int _i; }", "_i")]
    [InlineData("class Sample { private int __; }", "__")]
    [InlineData("class Sample { void Run(int __) { } }", "__")]
    public async Task Names_short_after_their_underscores_are_reported(string source, string expected)
    {
        Diagnostic diagnostic = Assert.Single(await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true));
        Assert.Equal(ShortIdentifierAnalyzer.DiagnosticId, diagnostic.Id);
        Assert.Equal($"'{expected}' is shorter than 3 characters after its leading underscores - name it for what it holds", diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Every_underscore_only_lambda_parameter_but_the_discard_is_reported()
    {
        const string source = "using System; class Sample { void Run() { Func<int, int, int> pick = (__, ___) => 0; Func<int, int, int> skip = (_, _) => 0; } }";

        ImmutableArray<Diagnostic> diagnostics = await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true);

        Assert.Equal(["__", "___"], diagnostics.Select(diagnostic => Spelling(source, diagnostic)), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("class Sample { void Run() { int iii = 1; } }", "iii")]
    [InlineData("class Xxx { }", "Xxx")]
    [InlineData("class Sample { private int _zzzz; }", "_zzzz")]
    public async Task One_letter_repeated_is_reported(string source, string expected)
    {
        Diagnostic diagnostic = Assert.Single(await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true));
        Assert.Equal(ShortIdentifierAnalyzer.DiagnosticId, diagnostic.Id);
        Assert.Equal($"'{expected}' is one letter repeated - name it for what it holds", diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Theory]

    // The discard, and the game's own words, with or without the
    // underscore of the repo's _camelCase field convention.
    [InlineData("class Sample { void Run() { var (_, second) = (1, 2); } }")]
    [InlineData("using System; class Sample { void Run() { Func<int, int> mapper = _ => 1; } }")]
    [InlineData("class Sample { private int _; }")]
    [InlineData("class Sample { void Run() { long xp = 1; long inf = 2; } }")]
    [InlineData("class Sample { private long _xp; private long _inf; }")]
    [InlineData("class Sample { long Xp => 1; long Inf => 2; }")]

    // Names long enough to say something, including ones built on a short word.
    [InlineData("class Sample { void Run(int count) { } }")]
    [InlineData("class Sample { void Run() { try { } catch (System.Exception exception) { } } }")]
    [InlineData("class Sample<TItem> { }")]
    [InlineData("class Sample { void Run() { for (int lineIndex = 0; lineIndex < 1; lineIndex++) { } } }")]
    [InlineData("class Sample { void Run() { int iiiv = 1; } }")]

    // Declarations the code gives no name of their own, one kind per case:
    // a constructor, an operator, a conversion, accessors with their `value`,
    // and an indexer.
    [InlineData("class Sample { Sample() { } }")]
    [InlineData("class Sample { public static Sample operator +(Sample left, Sample right) => left; }")]
    [InlineData("class Sample { public static implicit operator int(Sample sample) => 0; }")]
    [InlineData("class Sample { int Count { get => 0; set { } } }")]
    [InlineData("class Sample { int this[int index] => index; }")]

    // A tuple element without a name, and generated code.
    [InlineData("class Sample { (int, int) Run() => default; }")]
    [InlineData("// <auto-generated/>\nclass Ab { void Cd(int ef) { } }")]

    // Members whose names the base class library fixes: Equals(object? obj)
    // and IComparer<T>.Compare(T? x, T? y).
    [InlineData("class Sample { public override bool Equals(object? obj) => false; public override int GetHashCode() => 0; }")]
    [InlineData("class Sample : System.Collections.Generic.IComparer<string> { public int Compare(string? x, string? y) => 0; }")]
    [InlineData("class Sample : System.Collections.Generic.IComparer<string> { int System.Collections.Generic.IComparer<string>.Compare(string? x, string? y) => 0; }")]
    public async Task Acceptable_identifiers_are_left_alone(string source) => Assert.Empty(await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true));

    [Theory]

    // An override, its parameter matching the base declaration, and the type
    // parameter of an overriding generic method.
    [InlineData("class Square : Shape { public override int Ab(int xy) => xy; public override void Go<T>() { } }")]

    // An implicit interface implementation: a property, a field-like event
    // (whose compiler-made backing field is not reported) and a method with
    // its parameter.
    [InlineData("class Plot : IPlot { public int Ab => 1; public event System.EventHandler? On; public void Do(int xy) { } }")]

    // An explicit interface implementation of each.
    [InlineData("class Plot : IPlot { int IPlot.Ab => 1; event System.EventHandler IPlot.On { add { } remove { } } void IPlot.Do(int xy) { } }")]

    // Tuple element names in the signature of an override or an
    // implementation must match the base (CS8139, CS8141).
    [InlineData("class Pairs : Paired { public override (int ab, int cd) Pair() => default; public override void Take((int ab, int cd) pair) { } }")]
    [InlineData("class Tuples : ITupled { public (string ab, int cd) Get() => default; }")]
    [InlineData("class Tuples : ITupled { (string ab, int cd) ITupled.Get() => default; }")]

    // A positional record parameter that declares an interface's property.
    [InlineData("record Point(int Ab) : IShortProperty;")]
    public async Task Names_fixed_by_another_assembly_are_left_alone(string source)
    {
        MetadataReference library = AnalyzerCompilation.Compile(Library);

        Assert.Empty(await AnalyzerCompilation.AnalyzeAsync(source, library).ConfigureAwait(true));
    }

    [Theory]

    // Inside an override's body the names are the code's own again.
    [InlineData("class Square : Shape { public override int Ab(int xy) { (int ab, int count) pair = default; return xy; } }")]
    [InlineData("class Square : Shape { public override int Ab(int xy) => default((int ab, int count)).count; }")]
    public async Task A_tuple_in_an_overriding_body_is_reported(string source)
    {
        MetadataReference library = AnalyzerCompilation.Compile(Library);

        Diagnostic diagnostic = Assert.Single(await AnalyzerCompilation.AnalyzeAsync(source, library).ConfigureAwait(true));
        Assert.Equal(source.IndexOf("ab,", StringComparison.Ordinal), diagnostic.Location.SourceSpan.Start);
    }

    [Theory]

    // Names each rule would report, so only the exemption keeps them silent.
    [InlineData("Ab", "ab")]
    [InlineData("Proc", "tmp")]
    public async Task A_partial_method_whose_definition_is_generated_is_left_alone(string method, string parameter)
    {
        // The definition fixes the names (CS8826 refuses an implementation
        // whose parameter names differ), and generated code is not analysed.
        (string Path, string Text)[] files =
        [
            ("Partner.g.cs", $"partial class Partner {{ partial void {method}(int {parameter}); }}"),
            ("Partner.cs", $"partial class Partner {{ partial void {method}(int {parameter}) {{ }} }}"),
        ];

        Assert.Empty(await AnalyzerCompilation.AnalyzeFilesAsync(files).ConfigureAwait(true));
    }

    [Theory]

    // Symbols the compiler makes, one kind per case: an event field's backing
    // field, an auto-property's backing field, a positional record's
    // Deconstruct and other synthesized members, and a lambda's closure.
    [InlineData("class Sample : IShortEvent { public event System.EventHandler? On; }")]
    [InlineData("class Sample : IShortProperty { public int Ab { get; } }")]
    [InlineData("record struct Point(int Ab) : IShortProperty;")]
    [InlineData("class Sample { System.Func<int> Run(int count) => () => count; }")]
    public async Task Compiler_generated_symbols_are_not_reported(string source)
    {
        MetadataReference library = AnalyzerCompilation.Compile(Library);

        Assert.Empty(await AnalyzerCompilation.AnalyzeAsync(source, library).ConfigureAwait(true));
    }

    [Fact]
    public async Task Known_gap_a_name_first_declared_in_generated_code_is_not_reported()
    {
        // Accepted limit, docs/style-guides/csharp.md "Known gaps": a symbol is reported at its first source location only.
        (string Path, string Text)[] files =
        [
            ("Names.g.cs", "namespace Ab { partial class Generated { } }"),
            ("Names.cs", "namespace Ab { class Written { } }"),
        ];

        Assert.Empty(await AnalyzerCompilation.AnalyzeFilesAsync(files).ConfigureAwait(true));
    }

    [Theory]

    // A base declaration in this compilation is reported where it is
    // declared, once, and not again at each member that fulfils it.
    [InlineData("class Base { public virtual void Ab() { } } class Derived : Base { public override void Ab() { } }", "Ab")]
    [InlineData("interface IPlot { int Ab { get; } } class Plot : IPlot { public int Ab => 1; }", "Ab")]
    [InlineData("interface IPlot { void Run(int ab); } class Plot : IPlot { public void Run(int ab) { } }", "ab")]

    // A positional record declares a parameter and a property from one name.
    [InlineData("record Point(int Ab);", "Ab")]

    // An anonymous member named by its value takes the name chosen there.
    [InlineData("class Sample { object Run(int ab) => new { ab }; }", "ab")]

    // A partial type is reported at its first declaration, a partial member at
    // its defining declaration.
    [InlineData("partial class Ab { } partial class Ab { }", "Ab")]
    [InlineData("partial class Sample { partial void Ab(); partial void Ab() { } }", "Ab")]
    [InlineData("partial class Sample { partial void Run(int ab); partial void Run(int ab) { } }", "ab")]
    [InlineData("partial class Sample { partial int Ab { get; } partial int Ab => 1; }", "Ab")]
    public async Task A_name_chosen_once_is_reported_once_where_it_is_chosen(string source, string name)
    {
        Diagnostic diagnostic = Assert.Single(await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true));
        Assert.Equal(source.IndexOf(name, StringComparison.Ordinal), diagnostic.Location.SourceSpan.Start);
    }

    [Theory]

    // The implementation comes first in source order; the definition still fixes the name.
    [InlineData("partial class Sample { partial void Ab() { } partial void Ab(); }", "Ab")]
    [InlineData("partial class Sample { partial void Run(int ab) { } partial void Run(int ab); }", "ab")]
    [InlineData("partial class Sample { partial int Ab => 1; partial int Ab { get; } }", "Ab")]
    public async Task A_partial_member_is_reported_at_its_definition_when_the_implementation_comes_first(string source, string name)
    {
        Diagnostic diagnostic = Assert.Single(await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true));
        Assert.Equal(source.LastIndexOf(name, StringComparison.Ordinal), diagnostic.Location.SourceSpan.Start);
    }

    [Theory]

    // Tuple element names fulfilled by an implementation, implicit or explicit.
    [InlineData("interface ITupled { (string ab, int cd) Get(); } class Tuples : ITupled { public (string ab, int cd) Get() => default; }")]
    [InlineData("interface ITupled { (string ab, int cd) Get(); } class Tuples : ITupled { (string ab, int cd) ITupled.Get() => default; }")]
    public async Task Tuple_names_are_reported_where_the_interface_declares_them(string source)
    {
        ImmutableArray<Diagnostic> diagnostics = await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true);

        Assert.Equal(
            [source.IndexOf("ab", StringComparison.Ordinal), source.IndexOf("cd", StringComparison.Ordinal)],
            diagnostics.Select(diagnostic => diagnostic.Location.SourceSpan.Start).Order());
    }

    [Fact]
    public async Task Every_short_identifier_in_a_file_is_reported()
    {
        const string source = "class Sample { void Run(int ab) { int cd = ab; System.Func<int, int> mapper = e => e; } }";

        ImmutableArray<Diagnostic> diagnostics = await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true);

        Assert.Equal(3, diagnostics.Length);
        Assert.All(diagnostics, diagnostic => Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity));
    }

    [Fact]
    public void Initialize_rejects_a_null_context()
    {
        // The house guard is throw-on-null; Roslyn never passes null, so this does.
        ShortIdentifierAnalyzer analyzer = new();

        ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() => analyzer.Initialize(null!));
        Assert.Equal("context", thrown.ParamName);
        Assert.Equal(
            [ShortIdentifierAnalyzer.DiagnosticId, ShortIdentifierAnalyzer.FillerDiagnosticId],
            analyzer.SupportedDiagnostics.Select(descriptor => descriptor.Id),
            StringComparer.Ordinal);
    }

    private static string Spelling(string source, Diagnostic diagnostic) =>
        source.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length);
}
