using System.Text.RegularExpressions;
using System.Xml.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ParagonStats.Core.Tests;

/// <summary>
/// No code, project, script, workflow or hook configuration suppresses a finding
/// (docs/style-guides/csharp.md, "Suppressions"), so the rule is not review only.
/// C# files are read through the compiler's parser, so text inside a string that
/// only names a form never counts: a <c>#pragma warning disable</c> or
/// <c>#nullable disable</c> directive, a <c>SuppressMessage</c> or
/// <c>UnconditionalSuppressMessage</c> attribute in any form and on any target,
/// and a comment holding Sonar's no-issue marker or a CodeQL or LGTM suppression
/// marker. Text under an inactive <c>#if</c> is parsed again as C#, recursively,
/// so these are found under any preprocessor symbols. A file-based script's
/// <c>#:property</c> lines may not set <c>NoWarn</c> or <c>WarningsNotAsErrors</c>,
/// or turn <c>RunAnalyzers</c>, <c>TreatWarningsAsErrors</c>,
/// <c>EnforceCodeStyleInBuild</c>, <c>EnableNETAnalyzers</c> or <c>AnalysisMode</c>
/// off, or set <c>Nullable</c> to <c>disable</c>. Project, props and
/// targets files are read as XML and held to the same properties, as elements or
/// attributes in any letter case. Workflows, composite actions (<c>.yml</c> and
/// <c>.yaml</c> under <c>.github/</c>) and hook configuration may not pass the
/// same properties with <c>-p:</c>, <c>--property:</c> or <c>/p:</c>, or the
/// <c>-noWarn</c> and <c>-warnNotAsError</c> switches, or set them in the
/// environment (a <c>Name: value</c> line, <c>Name=value</c> or <c>$env:Name = value</c>);
/// they are read as text, so a
/// comment that quotes such an argument counts too. <c>[ExcludeFromCodeCoverage]</c>
/// and <c>.editorconfig</c> severities are not scanned here: the coverage gate and
/// <c>check-coverage-exclusions</c> govern what is left out of coverage, and the
/// guide's table lists every configuration entry still to be removed.
/// </summary>
public sealed partial class SuppressionTests
{
    private static readonly string[] SourceFolders = ["src", "tests", "scripts", "tools"];

    private static readonly string[] ProjectExtensions = [".csproj", ".props", ".targets"];

    private static readonly string[] SuppressionAttributes =
        ["SuppressMessage", "SuppressMessageAttribute", "UnconditionalSuppressMessage", "UnconditionalSuppressMessageAttribute"];

    private static readonly string[] CommentMarkers = ["NO" + "SONAR", "code" + "ql[", "lg" + "tm["];

    private static readonly string[] YamlExtensions = [".yml", ".yaml"];

    private static readonly string[] AnyValue = ["NoWarn", "WarningsNotAsErrors"];

    private static readonly string[] OffWhenFalse = ["RunAnalyzers", "TreatWarningsAsErrors", "EnforceCodeStyleInBuild", "EnableNETAnalyzers"];

    private static readonly SyntaxKind[] CommentKinds =
    [
        SyntaxKind.SingleLineCommentTrivia,
        SyntaxKind.MultiLineCommentTrivia,
        SyntaxKind.SingleLineDocumentationCommentTrivia,
        SyntaxKind.MultiLineDocumentationCommentTrivia,
    ];

    private static readonly CSharpParseOptions Parsing = new(LanguageVersion.Preview, DocumentationMode.Parse);

    [GeneratedRegex(@"^\s*#:property\s+(?<name>\w+)\s*=\s*(?<value>\S*)", RegexOptions.Multiline | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ScriptProperty { get; }

    [GeneratedRegex(@"(?<![\w/:-])(--?|/)((p|property):(?<name>\w+)=(?<value>[^\s""',;\]]*)|nowarn\b|warnNotAsError\b)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CommandLineSwitch { get; }

    // MSBuild reads properties from the environment: a YAML or JSON key, a shell assignment or a PowerShell $env: assignment.
    [GeneratedRegex(@"(?<![\w.$/-])(?<name>NoWarn|WarningsNotAsErrors|RunAnalyzers|TreatWarningsAsErrors|EnforceCodeStyleInBuild|EnableNETAnalyzers|AnalysisMode|Nullable)[""']?\s*[:=]\s*[""']?(?<value>\w*)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EnvironmentSetting { get; }

    [Fact]
    public void No_source_file_project_or_workflow_suppresses_a_finding()
    {
        string root = DevScripts.RepositoryRoot;
        IEnumerable<string> sources = SourceFolders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Join(root, folder), "*.cs", SearchOption.AllDirectories))
            .Where(path => !DevScripts.IsBuildOutput(path) && SourceSuppresses(File.ReadAllText(path)));
        IEnumerable<string> projects = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(path => ProjectExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
                && !DevScripts.IsBuildOutput(path)
                && ProjectSuppresses(File.ReadAllText(path)));
        IEnumerable<string> workflows = ConfigurationFiles(root)
            .Where(path => CommandLineSuppresses(File.ReadAllText(path)));

        Assert.NotEmpty(Directory.EnumerateFiles(Path.Join(root, "src"), "*.cs", SearchOption.AllDirectories));
        Assert.NotEmpty(Directory.EnumerateFiles(Path.Join(root, "scripts"), "Program.cs", SearchOption.AllDirectories));
        Assert.NotEmpty(Directory.EnumerateFiles(Path.Join(root, ".github", "workflows"), "*.yml"));
        Assert.Empty(sources);
        Assert.Empty(projects);
        Assert.Empty(workflows);
    }

    [Theory]
    [InlineData("#pragma warning disable CA1031")]
    [InlineData("    #pragma warning disable SYSLIB1054 // reason")]
    [InlineData("# pragma warning disable CA1031")]
    [InlineData("#nullable disable")]
    [InlineData("#nullable disable warnings")]
    [InlineData("[SuppressMessage(\"Design\", \"CA1031\")] class C { }")]
    [InlineData("[SuppressMessageAttribute(\"Design\", \"CA1031\")] class C { }")]
    [InlineData("[UnconditionalSuppressMessage(\"Trimming\", \"IL2026\")] class C { }")]
    [InlineData("[UnconditionalSuppressMessageAttribute(\"Trimming\", \"IL2026\")] class C { }")]
    [InlineData("class C { [Fact, SuppressMessage(\"Design\", \"CA1031\")] void M() { } }")]
    [InlineData("[global::System.Diagnostics.CodeAnalysis.SuppressMessage(\"x\", \"y\")] class C { }")]
    [InlineData("[assembly: System.Diagnostics.CodeAnalysis.SuppressMessage(\"x\", \"y\")]")]
    [InlineData("class C { [method: SuppressMessage(\"x\", \"y\")] void M() { } }")]
    [InlineData("class C { [return: SuppressMessage(\"x\", \"y\")] int M() => 0; }")]
    [InlineData("class C { void M([SuppressMessage(\"x\", \"y\")] int value) { } }")]
    [InlineData("class C { void M() { } // NO" + "SONAR\n}")]
    [InlineData("class C { /* NO" + "SONAR */ }")]
    [InlineData("/// <summary>NO" + "SONAR</summary>\nclass C { }")]
    [InlineData("class C { void M() { } // code" + "ql[cs/useless-assignment-to-local]\n}")]
    [InlineData("class C { void M() { } // lg" + "tm[cs/empty-block]\n}")]
    [InlineData("#:property RunAnalyzers=false")]
    [InlineData("#:property TreatWarningsAsErrors=false")]
    [InlineData("#:property EnforceCodeStyleInBuild=False")]
    [InlineData("#:property EnableNETAnalyzers=false")]
    [InlineData("#:property AnalysisMode=None")]
    [InlineData("#:property NoWarn=CS1591")]
    [InlineData("#:property WarningsNotAsErrors=CA1031")]
    [InlineData("#:property Nullable=disable")]
    [InlineData("#if SOME_SYMBOL\n[SuppressMessage(\"x\", \"y\")] class C { }\n#endif")]
    [InlineData("#if SOME_SYMBOL\n#pragma warning disable CA1031\n#endif")]
    [InlineData("#if SOME_SYMBOL\n#nullable disable\n#endif")]
    [InlineData("#if SOME_SYMBOL\nclass C { } // NO" + "SONAR\n#endif")]
    [InlineData("#if !SOME_SYMBOL\nclass C { }\n#else\n[SuppressMessage(\"x\", \"y\")] class C { }\n#endif")]
    [InlineData("#if !SOME_SYMBOL\nclass C { }\n#else\n#pragma warning disable CA1031\n#endif")]
    [InlineData("#if ONE\n#if TWO\n[SuppressMessage(\"x\", \"y\")] class C { }\n#endif\n#endif")]
    [InlineData("#if ONE\n#if TWO\n#if THREE\n#pragma warning disable CA1031\n#endif\n#endif\n#endif")]
    public void A_seeded_source_suppression_is_found(string text)
    {
        Assert.True(SourceSuppresses(text), text);
    }

    [Theory]
    [InlineData("#pragma warning restore CA1031")]
    [InlineData("#nullable enable")]
    [InlineData("class C { string text = \"#pragma warning disable\"; }")]
    [InlineData("class C { string text = \"[SuppressMessage(\\\"x\\\", \\\"y\\\")]\"; }")]
    [InlineData("// no SuppressMessage here")]
    [InlineData("[Obsolete] class SuppressMessageFactory { }")]
    [InlineData("class C { string text = \"NO" + "SONAR\"; }")]
    [InlineData("class C { string text = \"// code" + "ql[cs/x]\"; }")]
    [InlineData("#:property RunAnalyzers=true")]
    [InlineData("#:property AnalysisMode=All")]
    [InlineData("// #:property RunAnalyzers=false")]
    [InlineData("#:property Nullable=enable")]
    [InlineData("#if SOME_SYMBOL\nclass C { int value; }\n#endif")]
    [InlineData("#if SOME_SYMBOL\nclass C { string text = \"[SuppressMessage(\\\"x\\\", \\\"y\\\")] #pragma warning disable\"; }\n#endif")]
    [InlineData("#if ONE\n#if TWO\nclass C { string text = \"#nullable disable\"; }\n#endif\n#endif")]
    public void Source_text_that_only_names_a_suppression_is_not_one(string text)
    {
        Assert.False(SourceSuppresses(text), text);
    }

    [Theory]
    [InlineData("<Project><PropertyGroup><NoWarn>CS1591</NoWarn></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><nowarn>CS1591</nowarn></PropertyGroup></Project>")]
    [InlineData("<Project><ItemGroup><PackageReference Include=\"A\" NoWarn=\"NU1701\" /></ItemGroup></Project>")]
    [InlineData("<Project><PropertyGroup><RunAnalyzers>false</RunAnalyzers></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><TreatWarningsAsErrors> False </TreatWarningsAsErrors></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><EnableNETAnalyzers>false</EnableNETAnalyzers></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><AnalysisMode>None</AnalysisMode></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><WarningsNotAsErrors>CA1031</WarningsNotAsErrors></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><Nullable>disable</Nullable></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><nullable> Disable </nullable></PropertyGroup></Project>")]
    [InlineData("<Project><ItemGroup><Compile Include=\"A.cs\" Nullable=\"disable\" /></ItemGroup></Project>")]
    public void A_seeded_project_suppression_is_found(string text)
    {
        Assert.True(ProjectSuppresses(text), text);
    }

    [Theory]
    [InlineData("<Project><PropertyGroup><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><AnalysisMode>AllEnabledByDefault</AnalysisMode></PropertyGroup></Project>")]
    [InlineData("<Project><!-- <NoWarn>CS1591</NoWarn> is never added --></Project>")]
    [InlineData("<Project><PropertyGroup><Nullable>enable</Nullable></PropertyGroup></Project>")]
    [InlineData("<Project><!-- <Nullable>disable</Nullable> is never added --></Project>")]
    public void Project_text_that_only_names_a_suppression_is_not_one(string text)
    {
        Assert.False(ProjectSuppresses(text), text);
    }

    [Theory]
    [InlineData("      - run: dotnet build -p:NoWarn=CS1591")]
    [InlineData("      - run: dotnet build /p:NoWarn=CS1591")]
    [InlineData("      - run: dotnet build --property:NoWarn=CS1591")]
    [InlineData("      - run: dotnet build -property:WarningsNotAsErrors=CA1031")]
    [InlineData("      - run: dotnet build -p:TreatWarningsAsErrors=false")]
    [InlineData("      - run: dotnet build -p:RunAnalyzers=false")]
    [InlineData("      - run: dotnet build -p:AnalysisMode=None")]
    [InlineData("      - run: dotnet build -noWarn:CS1591")]
    [InlineData("      - run: dotnet build -warnNotAsError:CA1031")]
    [InlineData("      \"args\": [\"build\", \"-p:NoWarn=CS1591\"]")]
    [InlineData("      - run: dotnet build -p:Nullable=disable")]
    [InlineData("        NoWarn: CS1591")]
    [InlineData("          WarningsNotAsErrors: CA1031")]
    [InlineData("          RunAnalyzers: false")]
    [InlineData("          TreatWarningsAsErrors: 'false'")]
    [InlineData("          EnforceCodeStyleInBuild: False")]
    [InlineData("          EnableNETAnalyzers: false")]
    [InlineData("          AnalysisMode: None")]
    [InlineData("          Nullable: disable")]
    [InlineData("      \"NoWarn\": \"CS1591\"")]
    [InlineData("      - run: NoWarn=CS1591 dotnet build")]
    [InlineData("      - run: WarningsNotAsErrors=CA1031 dotnet build")]
    [InlineData("      - run: export NoWarn=CS1591")]
    [InlineData("      - run: export RunAnalyzers=false")]
    [InlineData("      - run: export TreatWarningsAsErrors=\"false\"")]
    [InlineData("      - run: set EnableNETAnalyzers=false")]
    [InlineData("        run: $env:NoWarn = 'CS1591'")]
    [InlineData("        run: $env:WarningsNotAsErrors=\"CA1031\"")]
    [InlineData("        run: $env:RunAnalyzers = 'false'")]
    [InlineData("        run: $env:AnalysisMode = \"None\"")]
    [InlineData("        run: $env:Nullable = 'disable'")]
    public void A_seeded_command_line_suppression_is_found(string text)
    {
        Assert.True(CommandLineSuppresses(text), text);
    }

    [Theory]
    [InlineData("      - run: dotnet build -p:TreatWarningsAsErrors=true")]
    [InlineData("      - run: dotnet build -p:ErrorLog=obj/analyzers.sarif")]
    [InlineData("      - run: dotnet build -warnaserror")]
    [InlineData("      # never pass NoWarn to the build")]
    [InlineData("      - run: dotnet build -p:Nullable=enable")]
    [InlineData("        NoWarnings: CS1591")]
    [InlineData("        MY_NOWARN_NOTE: CS1591")]
    [InlineData("        RunAnalyzers: true")]
    [InlineData("        AnalysisMode: All")]
    [InlineData("        Nullable: enable")]
    [InlineData("      - run: MY_NOWARN_NOTE=1 dotnet build")]
    [InlineData("      - run: export MY_NOWARN_NOTE=1")]
    [InlineData("      - run: SkipNoWarn=1 dotnet build")]
    [InlineData("      - run: export RunAnalyzers=true")]
    [InlineData("        run: $env:MY_NOWARN_NOTE = 'x'")]
    [InlineData("        run: $env:NoWarnNote = 'x'")]
    [InlineData("        run: $env:RunAnalyzers = 'true'")]
    public void Command_line_text_that_only_names_a_suppression_is_not_one(string text)
    {
        Assert.False(CommandLineSuppresses(text), text);
    }

    [Fact]
    public void Workflow_and_action_files_in_either_yaml_extension_are_read()
    {
        string root = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            foreach (string file in new[] { ".github/workflows/a.yml", ".github/workflows/b.yaml", ".github/actions/setup/action.yaml", ".github/actions/setup/action.yml", ".husky/pre-commit" })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Join(root, file))!);
                File.WriteAllText(Path.Join(root, file), string.Empty);
            }

            File.WriteAllText(Path.Join(root, ".github", "CODEOWNERS"), string.Empty);

            string[] found = [.. ConfigurationFiles(root).Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))];

            Assert.Equal(
                [".github/actions/setup/action.yaml", ".github/actions/setup/action.yml", ".github/workflows/a.yml", ".github/workflows/b.yaml", ".husky/pre-commit"],
                found.Order(StringComparer.Ordinal),
                StringComparer.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static IEnumerable<string> ConfigurationFiles(string root) =>
        Directory.EnumerateFiles(Path.Join(root, ".github"), "*.*", SearchOption.AllDirectories)
            .Where(path => YamlExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .Concat(Directory.EnumerateFiles(Path.Join(root, ".husky"), "*", SearchOption.AllDirectories));

    private static bool SourceSuppresses(string text)
    {
        IReadOnlyList<SyntaxNode> roots = [.. SourceRegions.ParseAll(text, Parsing, TestContext.Current.CancellationToken)];
        bool directive = roots.SelectMany(root => root.DescendantNodes(descendIntoTrivia: true)).Any(node => node switch
        {
            PragmaWarningDirectiveTriviaSyntax pragma => pragma.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword),
            NullableDirectiveTriviaSyntax nullable => nullable.SettingToken.IsKind(SyntaxKind.DisableKeyword),
            AttributeSyntax attribute => SuppressionAttributes.Contains(SimpleName(attribute.Name), StringComparer.Ordinal),
            _ => false,
        });
        bool comment = roots.SelectMany(root => root.DescendantTrivia(descendIntoTrivia: true))
            .Any(trivia => CommentKinds.Contains(trivia.Kind()) && CommentMarkers.Any(marker => trivia.ToString().Contains(marker, StringComparison.OrdinalIgnoreCase)));
        bool property = ScriptProperty.Matches(text)
            .Any(match => TurnsOff(match.Groups["name"].Value, match.Groups["value"].Value));
        return directive || comment || property;
    }

    private static bool ProjectSuppresses(string text) =>
        XDocument.Parse(text).Descendants()
            .SelectMany(element => element.Attributes()
                .Select(attribute => (Name: attribute.Name.LocalName, attribute.Value))
                .Append((Name: element.Name.LocalName, Value: element.HasElements ? string.Empty : element.Value)))
            .Any(setting => TurnsOff(setting.Name, setting.Value));

    private static bool CommandLineSuppresses(string text) =>
        CommandLineSwitch.Matches(text).Concat(EnvironmentSetting.Matches(text))
            .Any(match => !match.Groups["name"].Success || TurnsOff(match.Groups["name"].Value, match.Groups["value"].Value));

    // MSBuild compares property names and these values without regard to letter case.
    private static bool TurnsOff(string name, string value)
    {
        string setting = value.Trim();
        bool off = OffWhenFalse.Contains(name, StringComparer.OrdinalIgnoreCase) && setting.Equals("false", StringComparison.OrdinalIgnoreCase);
        bool none = name.Equals("AnalysisMode", StringComparison.OrdinalIgnoreCase) && setting.Equals("None", StringComparison.OrdinalIgnoreCase);
        bool nullable = name.Equals("Nullable", StringComparison.OrdinalIgnoreCase) && setting.Equals("disable", StringComparison.OrdinalIgnoreCase);
        return AnyValue.Contains(name, StringComparer.OrdinalIgnoreCase) || off || none || nullable;
    }

    private static string SimpleName(NameSyntax name) => name switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => string.Empty,
    };
}
