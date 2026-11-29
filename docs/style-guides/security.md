# Security baseline

Every change to the command-line tool, its terminal UI and the repository's scripts follows these rules.
Each rule names its source and the check that enforces it here, or says "review only" when nothing checks it.
To report a vulnerability, see [SECURITY.md](../../SECURITY.md).

## Rules

| # | Rule | Source | Enforced by |
| --- | --- | --- | --- |
| 1 | A path from a command line or a tool argument is made absolute and checked against an allowed root before anything is read or written under it. | CWE-22, rank 6 in the 2025 CWE Top 25; OWASP Top 10:2025 A01 Broken Access Control | Partly. Under a game location, discovery reads only `chatlog*.txt` files in a `Logs` folder, skips reparse points, hidden and system entries, and stops at depth 8 (`ChatLogTree.SafeRecurse`; the shape and depth bounds are tested in `WatcherSafetyTests`). The tool writes only its configuration file, never under the game location. The game location is made absolute when it is saved (`CliConfigTests`). The path argument and the location typed at the first-launch prompt are not checked against a root, and the `PARAGON_STATS_CONFIG` override is used as given: review only, a known gap. |
| 2 | JSON is read and written only through source-generated types that name every member, and a type for untrusted input refuses members it does not have. | OWASP .NET Security Cheat Sheet ("deserialize into application-defined types"); Microsoft "Secure coding guidelines for .NET" ("Do not use binary formatters"); CWE-502, rank 15 | Source generation: the configuration file is read and written only through `AppConfigContext`. `IsAotCompatible` in `ParagonStats.Core` and `PublishAot` in `ParagonStats.Cli` turn on the trim and AOT analyzers, so `IL2026` and `IL3050` fail the build for a reflection-based `JsonSerializer` call. A malformed configuration file reads as a first launch (`CliConfigTests`). Refusing unknown members: nothing; `AppConfig` accepts them. Review only, a known gap. |
| 3 | No secret, absolute user path or personal name goes into a log, a result file, a tool result or a model prompt. | CWE-200, rank 20; OWASP .NET Security Cheat Sheet ("keep stack traces, credentials, and request details out of responses") | The tool writes no log, no result file and no tool result, and sends no model prompt; its only file is the configuration file. Gitleaks, run by Super-Linter in the required `lint` check and, where Docker is available, the `pre-push` hook, refuses a committed secret. An exception that escapes the command prints one line naming its type, never its message or stack trace, and exits 3 (`UnexpectedErrorTests`); that `Program.cs` wires it to the unhandled-exception event is review only. Nothing else checks committed files or run-time output for an absolute user path or a personal name: review only. |
| 4 | A secret is read from an environment variable or the operating system's secret store, never from a command-line argument or a committed file. | OWASP .NET Security Cheat Sheet ("Keep secrets out of source code and checked-in configuration") | The tool reads no secret. The one secret CI uses, `SONAR_TOKEN`, reaches the scanner as an environment variable in the `sonar` workflow, not on a command line. Gitleaks refuses a committed secret (rule 3). GitHub secret scanning and push protection are not enabled for the repository. Arguments: review only. |
| 5 | A gate that cannot read, parse or hash its input refuses; it never passes by default. | OWASP Top 10:2025 A10 Mishandling of Exceptional Conditions | `check-encoding.cs` and `check-coverage-exclusions.cs` exit 2 when git cannot read the index, and `check-encoding.cs` when git cannot return a staged file (`StagedCheckTests`). `check-coverage-exclusions.cs` fails when a workflow lacks the setting it compares. `check-mutations.cs` fails on a mutation it cannot apply or one that breaks the build. The `build` workflow's coverage gate fails when the report has no line-coverage figure or no coverable lines (`CoverageGateTests`). `scripts/ci/filter-sarif/Program.cs` exits 3 and filters nothing when the list of tracked files is missing or empty (its `--selftest`). A new gate: review only. |
| 6 | A child process is started with an argument list and `UseShellExecute = false`, never through a shell. | CWE-78, rank 9; CWE-77, rank 23; OWASP Top 10:2025 A05 Injection | The tool starts no process; it only lists running game clients by name. In the scripts and the test helper `DevScripts`, `check-encoding.cs`, `check-coverage-exclusions.cs`, `run-super-linter.cs` and `verify-binary.cs` use an argument list; `bootstrap.cs`, `check-coverage-runtime.cs` and `check-mutations.cs` pass one argument string, without a shell. Nothing reports either form, and the scripts run with analyzers off: review only. |
| 7 | Content is hashed with SHA-256, and no other algorithm. | OWASP Top 10:2025 A04 Cryptographic Failures | Nothing hashes content today. `CA5350` (SHA-1 and other weak algorithms) and `CA5351` (MD5 and other broken algorithms) fail the build in every project under `src/` and `tests/`, through `AnalysisMode` `AllEnabledByDefault` and warnings as errors in `Directory.Build.props`. The scripts under `scripts/dev/` turn analyzers off, and SHA-384 and SHA-512 are not reported: review only. |
| 8 | Only the chat-log lines needed for game-data parsing and reporting are held in memory, and no text from a communication channel is ever held. | Maintainer decision on #329; CWE-359 Exposure of Private Personal Information to an Unauthorized Actor; the [collection policy](../../README.md#collection-policy) | `CollectionPolicy` refuses bracketed channel lines, the global chat handle, channel join and leave lines, and lines without a timestamp, and refuses a line it cannot classify. The tailer applies it before a line becomes a string, and `LineParser` and `MessageLog` apply it again (`CollectionPolicyTests`, `MaliciousLogTests`, `ReplayTests`). After parsing, no full line and no communication text is held: the per-session message cache (`MessageLog`) keeps a count, `SessionTracker` holds the lines that arrive before a character is identified as parsed events and their times, an uncategorized line as its category alone, and the tailer overwrites its line buffer whenever a line leaves it. Parsed events keep the game data extracted from a line (power, target and character names, amounts), which the statistics need. `CollectionPolicyTests` walks every object the tracker and the tailer reference, through fields and delegate targets, reading strings, char arrays, string builders, char memory, and byte arrays as UTF-8 or UTF-16, with a control that proves the walk finds a held line in each of those forms; statics, stacks and unreferenced memory are outside it. |

## Known gaps

- Rule 1: the tool accepts any game location and any `PARAGON_STATS_CONFIG` path.
- Rule 2: `AppConfig` accepts unknown members.
  `scripts/dev/verify-binary.cs` builds the same configuration JSON by joining strings, so a path holding a quote produces invalid JSON.
  `check-coverage-runtime.cs` and `HookWiringTests` read repository JSON files untyped through `JsonDocument`.
- File writes, outside the rules above:
  - `check-mutations.cs` rewrites tracked files under `src/` in place and restores them when each mutation finishes; a run killed mid-mutation leaves the mutated source in the working tree.
- Suppression: the scripts in `scripts/dev/` and `tools/pr-summary.cs` still turn their analyzers off.
  [The C# guide](csharp.md#configuration-still-to-be-removed) lists the findings that need a decision first.

## Checklists

CIS Control 16 and the EU Cyber Resilience Act are used as checklists only: they shape this baseline and [SECURITY.md](../../SECURITY.md), and no claim of conformance is made.

| Item | Where this repository meets it |
| --- | --- |
| CIS 16.2, CRA Annex I Part II (5) and (6): a process and a contact for vulnerability reports | [SECURITY.md](../../SECURITY.md), through GitHub private vulnerability reporting |
| CIS 16.4 and 16.5, CRA Annex I Part II (1): an inventory of third-party components, kept current | `Directory.Packages.props` and `.config/dotnet-tools.json`; Dependabot. No lock file and no SBOM: partly met |
| CIS 16.11: vetted modules for security components | Nothing uses cryptography today (rule 7) |
| CIS 16.12, CRA Annex I Part II (3): code-level security checks and regular tests | CodeQL `security-and-quality` on every pull request and weekly, and the ruleset's code scanning rule that blocks a pull request introducing an alert ([rulesets](../ci/github-rulesets/README.md)); SonarQube Cloud; the analyzers in [the C# guide](csharp.md) |
| CRA Annex I Part II (7): updates distributed securely | Each release is a tag and a GitHub release cut by the `release` workflow |

## Sources

- OWASP Cheat Sheet Series, "DotNet Security Cheat Sheet": <https://cheatsheetseries.owasp.org/cheatsheets/DotNet_Security_Cheat_Sheet.html>
- OWASP Top 10:2025: <https://top10.owasp.org/2025>
- MITRE, "2025 CWE Top 25 Most Dangerous Software Weaknesses": <https://cwe.mitre.org/top25/archive/2025/2025_cwe_top25.html>
- MITRE, "CWE-359: Exposure of Private Personal Information to an Unauthorized Actor": <https://cwe.mitre.org/data/definitions/359.html>
- Microsoft Learn, "Secure coding guidelines for .NET": <https://learn.microsoft.com/en-us/dotnet/standard/security/secure-coding-guidelines>
- Center for Internet Security, "CIS Critical Security Control 16: Application Software Security": <https://www.cisecurity.org/controls/application-software-security>
- CIS Controls Assessment Specification, Control 16 safeguard list: <https://controls-assessment-specification.readthedocs.io/en/latest/control-16/>
- Regulation (EU) 2024/2847 (Cyber Resilience Act), Annex I Part II, vulnerability handling requirements: <https://eur-lex.europa.eu/eli/reg/2024/2847/oj/eng>
