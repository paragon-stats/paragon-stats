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
        """;

    [Theory]

    // Locals, in every shape a method body produces them.
    [InlineData("class Sample { void Run() { int ab = 1; } }", "ab")]
    [InlineData("class Sample { void Run() { for (int qq = 0; qq < 1; qq++) { } } }", "qq")]
    [InlineData("class Sample { void Run(System.Collections.Generic.List<int> items) { foreach (var it in items) { } } }", "it")]
    [InlineData("class Sample { void Run() { try { } catch (System.Exception e) { } } }", "e")]
    [InlineData("class Sample { bool Run(string text) => int.TryParse(text, out var vv); }", "vv")]
    [InlineData("class Sample { void Run(object value) { if (value is string st) { } } }", "st")]

    // The loop counters are no longer exempt.
    [InlineData("class Sample { void Run() { for (int i = 0; i < 1; i++) { } } }", "i")]
    [InlineData("class Sample { void Run() { for (int j = 0; j < 1; j++) { } } }", "j")]
    [InlineData("class Sample { void Run() { for (int k = 0; k < 1; k++) { } } }", "k")]
    [InlineData("class Sample { private int _i; }", "_i")]

    // Parameters, including lambdas.
    [InlineData("class Sample { void Run(int ab) { } }", "ab")]
    [InlineData("using System; class Sample { void Run() { Func<int, int> mapper = a => a; } }", "a")]

    // Leading underscores are decoration, not meaning.
    [InlineData("class Sample { private int _id; }", "_id")]
    [InlineData("class Sample { private int __ab; }", "__ab")]

    // Type parameters.
    [InlineData("class Sample<T> { }", "T")]
    [InlineData("class Sample { void Run<T>() { } }", "T")]

    // Tuple element names, declared and in an expression.
    [InlineData("class Sample { (int ab, int count) Run() => default; }", "ab")]
    [InlineData("class Sample { void Run() { var pair = (ab: 1, count: 2); } }", "ab")]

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
    [InlineData("enum Colour { Ab, Red }", "Ab")]
    [InlineData("namespace Ab.Inner { class Sample { } }", "Ab")]
    [InlineData("namespace Outer.Ab;", "Ab")]

    // The other names a declaration chooses.
    [InlineData("class Sample { object Run() => new { Ab = 1 }; }", "Ab")]
    [InlineData("class Sample { void Run() { ab: return; } }", "ab")]
    [InlineData("using Ab = System.Text.StringBuilder; class Sample { }", "Ab")]
    public async Task Short_identifiers_are_reported(string source, string expected)
    {
        Diagnostic diagnostic = Assert.Single(await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true));
        Assert.Equal(ShortIdentifierAnalyzer.DiagnosticId, diagnostic.Id);
        Assert.Equal($"'{expected}' is shorter than 3 characters - name it for what it holds", diagnostic.GetMessage(CultureInfo.InvariantCulture));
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

    // Names the language fixes: constructors, operators, conversions,
    // accessors, indexers, Main, and an anonymous member named by its value.
    [InlineData("class Sample { Sample() { } public static Sample operator +(Sample left, Sample right) => left; public static implicit operator int(Sample sample) => 0; int this[int index] => index; static void Main() { } }")]
    [InlineData("class Sample { object Run(int count) => new { count }; }")]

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
    public async Task Names_fixed_by_another_assembly_are_left_alone(string source)
    {
        MetadataReference library = AnalyzerCompilation.Compile(Library);

        Assert.Empty(await AnalyzerCompilation.AnalyzeAsync(source, library).ConfigureAwait(true));
    }

    [Theory]

    // A base declaration in this compilation is reported where it is
    // declared, once, and not again at each member that fulfils it.
    [InlineData("class Base { public virtual void Ab() { } } class Derived : Base { public override void Ab() { } }")]
    [InlineData("interface IPlot { int Ab { get; } } class Plot : IPlot { public int Ab => 1; }")]
    [InlineData("interface IPlot { void Run(int ab); } class Plot : IPlot { public void Run(int ab) { } }")]

    // A positional record declares a parameter and a property from one name.
    [InlineData("record Point(int Ab);")]
    public async Task A_name_chosen_once_is_reported_once(string source) =>
        Assert.Single(await AnalyzerCompilation.AnalyzeAsync(source).ConfigureAwait(true));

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
}
