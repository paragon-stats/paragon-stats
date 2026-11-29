# C# style guide

The enforced source of truth is [`.editorconfig`](../../.editorconfig) plus the
StyleCop and Meziantou analyzers, with **warnings treated as errors**. Run
`dotnet format` before committing. This page documents only what isn't obvious from
the config.

## Conventions

- **Nullable reference types** are enabled everywhere; don't disable them locally.
- Fix analyzer findings **at the source**; no suppression is added and none exists
  in code. See [Suppressions](#suppressions).
- File-scoped namespaces; `using` directives outside the namespace.
- Private fields `_camelCase`; everything public PascalCase (see `.editorconfig`).
- A file-based script is `Program.cs` in a folder named for the tool, such as
  `scripts/dev/check-encoding/Program.cs`: `MA0048` needs a file named after its type,
  and top-level statements declare `Program`. The `build` workflow builds each script
  with the analyzers on and warnings as errors, and fails on a C# file under `scripts/`
  or `tools/` with any other name.

## Naming: identifiers are at least three characters

Locals, parameters (lambdas included), `foreach`/`for` variables, `catch`
declarations, `out var`, pattern designations **and fields** (including consts
and event fields) must be at least three characters, measured after leading
underscores: `_id` violates, `_` does not. Types, methods and properties are out
of scope.

Allowed short names, and only these: `_`, `xp`, `inf`, `i`, `j`, `k` — with or
without a leading underscore, so `_xp` is fine. `xp` and `inf` are the game's own
vocabulary and already appear as `xpRate`/`infRate`; `ex` is deliberately **not**
on the list, so a caught exception is named `exception`. The list is code, not
config: extending it means a PR against `ShortIdentifierAnalyzer` and its
`AnalyzerReleases` files.

Enforcement is **`PS0001`**, the analyzer in `src/ParagonStats.Analyzers`. It
fails `dotnet build` like every other rule here, so it bites locally rather than
after a push, and Sonar sees the same violations via `external_roslyn:*` import.

The rule is written rather than configured because nothing off the shelf can
express a name length: StyleCop's SA13xx family, Meziantou's rules and
`dotnet_naming_style` are casing and affixes only, and **SonarCloud has no C#
rule for it either** — `S117` takes a `format` parameter in other languages but
does not exist for C#. Don't go looking for a quality-profile setting. It mirrors
the Python checker the homelab repos enforce
(`scripts/linting/check_short_identifier_names.py`). Tracking: **#234**.

## AOT safety (Core + Cli)

`ParagonStats.Cli` publishes with **native AOT**. The only runtime built and
released today is `win-x64` (`RuntimeIdentifiers` in the csproj, and the single
publish step in `release.yml`). Keep
`ParagonStats.Core` AOT-compatible:

- No unbounded reflection, `dynamic`, or runtime code generation.
- Prefer source generators / explicit code over reflection-based serialization.
- Anything that trims poorly belongs behind a clearly documented boundary.

## Patterns code scanning rejects

CodeQL runs `security-and-quality` on every pull request, and the ruleset blocks a
pull request that adds an alert. No analyzer in the local build reports these
patterns, so they are review only until CI. Write the second form.

- **Filtering inside a loop** (`cs/linq/missed-where`, `cs/linq/missed-select`):
  a `foreach` whose body is an `if` that selects or skips elements, or starts with
  `if (...) continue;`. Put the condition in `Where`, a type test in `OfType<T>()`
  and a projection in `Select`, and keep the loop body for the work. `Where` is
  lazy, so the evaluation order does not change.

  ```csharp
  // before
  foreach (string leftover in Directory.EnumerateFiles(folder, pattern))
  {
      if (IsOwnTemporary(target, Path.GetFileName(leftover))) { TryDelete(leftover); }
  }

  // after
  foreach (string leftover in Directory.EnumerateFiles(folder, pattern)
      .Where(leftover => IsOwnTemporary(target, Path.GetFileName(leftover))))
  {
      TryDelete(leftover);
  }
  ```

- **Joining paths** (`cs/path-combine`): use `Path.Join`. `Path.Combine` silently
  drops everything before a rooted later argument.
- **Disposal** (`cs/local-not-disposed`): declare every `IDisposable` local - a
  stream, a reader, a `JsonDocument`, a `CancellationTokenSource` - with `using`,
  so a throw cannot skip the dispose.
- **Casts to a value's own type** (`cs/useless-cast-to-self`): delete the cast.
- **Float equality** (`cs/equality-on-floats`): never `==` or `!=` on a `float` or
  `double`; write the comparison the code means, such as `> 0` for a quantity that
  cannot be negative.
- **Others**: delete a useless assignment to a local
  (`cs/useless-assignment-to-local`); remove an empty block or write the statement
  it stands for (`cs/empty-block`); use `string.Join` or `StringBuilder` instead of
  concatenating in a loop (`cs/string-concatenation-in-loop`); combine an `if`
  whose whole body is another `if` (`cs/nested-if-statements`).

### Generated code

Findings in generated files under `obj/`, such as the `[GeneratedRegex]` source, are
not ours to edit. CodeQL ignores `paths-ignore` for a language analysed with a build,
so the `codeql` workflow writes its results to disk and
`scripts/ci/filter-sarif/Program.cs` removes each result whose path has an `obj`
folder and is not a file git tracks, before the upload. A result in a committed file
is always kept. The script's `--selftest` runs in the `build` workflow. Neither the
analyze nor the upload step names a `category`: the upload must land in the
configuration main already has (`.github/workflows/codeql.yml:analyze/`, the workflow
path and job name), or code scanning cannot compare a pull request with main and the
existing alerts never close. The script leaves `automationDetails` as written, and
`CodeqlWorkflowTests` fails if a `category` is added.

## Suppressions

No suppression is added, and none exists in code: a finding is fixed in code. The
configuration that still switches rules off, lowers them or leaves code out of a
measurement is the [table below](#configuration-still-to-be-removed), and nothing is
added to it. Every way of hiding a finding counts as a suppression:

- In C# under `src/`, `tests/`, `scripts/` or `tools/`: a `#pragma warning disable`
  or `#nullable disable` directive, a `SuppressMessage` or
  `UnconditionalSuppressMessage` attribute in any form and on any target, or a
  comment holding Sonar's `NOSONAR` marker or a CodeQL `codeql[` or `lgtm[` marker,
  including any of these under an `#if` that is off (the text of every inactive
  region is parsed again, whatever the symbol). In a file-based script, a
  `#:property` that sets `NoWarn` or `WarningsNotAsErrors`, sets `Nullable` to
  `disable`, or turns `RunAnalyzers`, `TreatWarningsAsErrors`,
  `EnforceCodeStyleInBuild`, `EnableNETAnalyzers` or `AnalysisMode` off. The same
  properties in a project, props or targets file, and in a workflow, a composite
  action (`.yml` or `.yaml` anywhere under `.github/`) or the hook configuration,
  passed with `-p:`, `--property:` or `/p:`, with the `-noWarn` and `-warnNotAsError`
  switches, or set in the environment as a `Name: value` line, `Name=value` or
  `$env:Name = value`. `SuppressionTests` fails on each, and `UnsafeCodeTests`
  does the same for `unsafe`, `fixed` and `stackalloc`. Not caught: `Nullable` set
  to `annotations` or `warnings`; a property set in a YAML flow mapping
  (`env: { NoWarn: x }`), through `[Environment]::SetEnvironmentVariable` or in a
  `.env` file. `[ExcludeFromCodeCoverage]` and `.editorconfig` severities are left
  to the coverage gate, `check-coverage-exclusions` and the table below.
- A rule switched off for a folder or a file in an `.editorconfig`, or its severity
  lowered there.
- A coverage exclusion, a Sonar exclusion or ignore, or a filter on analysis
  results, beyond the [generated-code filter](#generated-code) and the entries in
  the table below.
- A code-scanning alert dismissed on the Security tab, or a Sonar issue accepted on
  the server.

When two enforced rules conflict at one site, the code is restructured, by
extracting a method or writing a switch expression, until both pass. Neither rule
is dropped or weakened.

### Sonar findings

The Sonar rules run only in the SonarQube Cloud analysis of a pull request; the
local build has no Sonar analyzer, because its package is under a source-available
license ([CONTRIBUTING](../../CONTRIBUTING.md) allows none). A Sonar finding is
fixed in code on that pull request, never accepted on the server. Write to these
rules:

- No `foreach` whose body only filters or only maps (`S3267`): use `Where`,
  `OfType<T>()` or `Select`.
- Combine an `if` whose whole body is another `if` (`S1066`).
- An `if`/`else` that assigns one variable becomes a conditional expression
  (`S3240`).
- No useless assignment or unused local (`S1854`, `S1481`).
- Catch the exception the call throws, never `Exception` (`S2221`).
- Dispose every disposable (`S2930`); no cast to a type the value already has
  (`S1905`).
- No condition that is always true or always false (`S2589`, `S2583`).
- No `==` or `!=` on a `float` or `double` (`S1244`).
- Keep the overloads of a method together (`S4136`), and move a private method
  that only a nested type calls into that type (`S3398`).
- Give every `DateTime` its `DateTimeKind` (`S6562`).
- No condition mixing more than three `&&` or `||` operators (`S1067`).

### The one exception

The Windows console calls that switch on escape-sequence support,
`GetStdHandle`, `GetConsoleMode` and `SetConsoleMode` in
`src/ParagonStats.Core/Tui/Kernel32Console.cs`. There is no managed alternative,
the classic console that `cmd.exe` still gets has the support off by default, and
nothing detects reliably whether a console interprets escapes without asking the
operating system. They are the only native calls in the repository.

The calls use the source-generated `LibraryImport` form, so no `#pragma` is
needed. The generator writes unsafe code, which is why
`src/ParagonStats.Core/ParagonStats.Core.csproj` sets `AllowUnsafeBlocks`; no
authored code is unsafe, and `UnsafeCodeTests` fails on an `unsafe`, `fixed` or
`stackalloc` keyword in any authored C# file. `VirtualTerminal` reaches them through `IConsoleMode`, so
`VirtualTerminalTests` drives every outcome, escape sequences enabled and each
failure falling back to plain text, and the coverage gate and Sonar measure both
classes.

### Configuration still to be removed

These entries switch rules off or leave code out of a measurement. They are not
yet removed; each row is later work, and no entry is added to them.

| Entry | Where | Reason recorded | What removes it |
| --- | --- | --- | --- |
| `SA1633`, `SA0001`, `SA1600` | root `.editorconfig` | File headers and XML documentation are off before v1.0 (#11) | Turning on `GenerateDocumentationFile`, documenting the public members and deciding the header at v1.0 (#11) |
| `SA1309` | root `.editorconfig` | `_camelCase` private fields are the house convention | Renaming the private fields without the underscore, with the `_camelcase` naming rule |
| `SA1101` | root `.editorconfig` | No `this.` qualification | Qualifying member access with `this.` |
| `IDE0290` | root `.editorconfig` | Explicit constructors, not primary constructors | Converting the classes it reports to primary constructors |
| `IDE0046` | root `.editorconfig` | It pushes returns into ternaries that `S3358` refuses | Restructuring each return it reports until both rules pass |
| `CA1707`, `SA1202` | `tests/.editorconfig` | `Snake_case` test names; helpers placed where they read best | Renaming the test methods; ordering the test members |
| The 19 `dotnet_naming_rule.*.severity = suggestion` lines and the code-style options at `:silent` or `:suggestion` | root `.editorconfig` | Not recorded; at those severities the build reports nothing | Raising each to `warning` and fixing what it reports, or deleting the options that contradict the house rules |
| `-classfilters` `System.Text.RegularExpressions.Generated.*` and `ParagonStats.Core.Config.AppConfigContext`; `sonar.coverage.exclusions` `**/AppConfigContext.cs` | `build.yml`, `sonar.yml` | Generated code | A file filter on generated `*.g.cs` files in place of the class filters |
| `sonar.coverage.exclusions` `**/Program.cs` | `sonar.yml` | Every `Program.cs` is outside the coverage report: the CLI entry point, each script under `scripts/` (also under `scripts/**`) and `tools/pr-summary/Program.cs`, which before the move to `Program.cs` was measured as uncovered | A test that runs the entry point under coverage, and coverage for the scripts |
| `sonar.coverage.exclusions` `scripts/**` | `sonar.yml` | The scripts run outside the solution and have no coverage report | Coverage for the scripts, or moving their logic into tested code |
