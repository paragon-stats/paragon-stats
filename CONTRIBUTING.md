# Contributing

## Setup

Requires the .NET 10 SDK on **Windows x64** — the only platform CI verifies and the only RID
the product ships. The code is portable enough to build elsewhere, but nothing checks that any
more, so treat another dev host as unsupported. The tests and `verify-binary.cs` also need
PowerShell 7 (`pwsh`) on the `PATH`: the coverage gate's tests run the gate's own script with
it, and skip, saying why, where it is missing. After cloning, run the bootstrap script — it
restores the .NET local tools, installs the Husky.Net hooks, and verifies the toolchain (signed
commits are required):

```text
dotnet run scripts/dev/bootstrap.cs            # add -- --verify to just check the environment
```

## Build and test

```text
dotnet build
dotnet test
```

Husky.Net hooks run `dotnet format` and the commit-message + encoding + coverage-exclusion
checks **on commit**, and the build, the test suite and the full Super-Linter image **on push**
(Super-Linter needs Docker; skipped without it).

Husky stops at the first failing check, so each group runs its quickest check first, and both
hooks pass `--quiet`: a passing run prints only the checks' own lines. Run the group by hand
without it (`dotnet husky run --group pre-commit`) to see Husky's banner and each check's time.
At commit, the encoding and coverage-exclusion checks read the staged content; `dotnet format`
reads the working tree. A push that only deletes remote branches skips the push checks, and
the local Super-Linter runs from a linked worktree too. Super-Linter logs at `NOTICE`, set in
`.github/super-linter.env`: one line per passing linter, full output for a failing one, and a
yamllint warning fails the YAML check. Set `SUPER_LINTER_LOG_LEVEL=INFO` for a full local log;
in CI, re-run the job with debug logging.

Build and test sit at push, not commit, so a commit stays fast while a broken build cannot
reach the remote. They were absent from both until a dependency bump broke the build on the
pinned SDK and nothing local objected ([#270](https://github.com/paragon-stats/paragon-stats/issues/270)).

The .NET 10 SDK covers the coverage path too: `dotnet-coverage` targets an older framework and
rolls forward, so a host carrying that runtime collects on it instead.
`scripts/dev/check-coverage-runtime.cs` reports which runtime resolves and names the two ways to
move it — drop the older runtime, or set `DOTNET_ROLL_FORWARD=LatestMajor` for the collector.
Collecting on .NET 8 is accepted until runner images stop shipping it, although its support
ended on 2026-11-10.

`dotnet run scripts/dev/check-mutations.cs` is not wired into either hook — it rebuilds per
mutation, which is too slow for both. Run it by hand when touching `CliEnvironment`, `TuiHost`,
or a test that asserts on them; it breaks the production code on purpose and fails if a test
does not notice.

Super-Linter runs at push rather than at commit for a reason worth knowing: with `RUN_LOCAL`
it diffs against `origin/main` using *committed* history, so in a pre-commit hook it never
saw the staged files — it linted the previous commit and reported a pass on code nobody had
checked. At push time `HEAD` contains the commits and the range matches the CI workflow's
exactly. Both read the same [`.github/super-linter.env`](.github/super-linter.env), so the
linter set and the config cannot drift either.

## Code style

Enforced by `.editorconfig` and analyzers (StyleCop, Meziantou, SonarAnalyzer.CSharp). Warnings
are errors — fix at the source; nothing is suppressed (see the
[C# guide](docs/style-guides/csharp.md#suppressions)).

## Guides

- [C#](docs/style-guides/csharp.md)
- [Testing and TDD](docs/style-guides/tdd.md)
- [Console output encoding](docs/style-guides/encoding.md)
- [Security baseline](docs/style-guides/security.md)
- [UI design and grading matrix](docs/style-guides/ui-design.md)
- [Commits and pull requests](docs/style-guides/commits.md)
- [Review workflow](docs/style-guides/review-workflow.md)
- [AI assistance](docs/style-guides/ai-assistance-policy.md)
- [Markdown](docs/style-guides/markdown.md)
- [YAML](docs/style-guides/yaml.md)
- [GitHub Actions](docs/style-guides/github-actions.md)
- [GitHub rulesets](docs/ci/github-rulesets/README.md)

## Commits and pull requests

- Branch from `main`; open PRs against `main`.
- **Signed commits are required.**
- Use [Conventional Commits](https://www.conventionalcommits.org) (`feat:`, `fix:`, `chore:`,
  `docs:`, ...) — they drive the version; see [versioning](docs/ROADMAP.md#versioning).
- All status checks must pass before merge. Those are machine-enforced and cannot be waived.
- PRs get two reviews — correctness and over-engineering; see the
  [review workflow](docs/style-guides/review-workflow.md). While the project has a single
  maintainer that is a working practice rather than a branch rule: `main` requires no approving
  reviews, so nothing mechanically stops a PR merging unreviewed. Stated plainly because a
  documented gate that cannot fail a build reads as covered when it is not.

## Code quality (SonarQube)

CI scans every push/PR via SonarQube Cloud. The local build runs the same C# rules first:
`Directory.Build.props` adds `SonarAnalyzer.CSharp` to every project and the root
`.editorconfig` sets the profile's rules to warning, so a Sonar finding fails `dotnet build`.
Optional local tooling:

- **MCP servers** — two are useful here and both run as pinned Docker images:
  [`mcp/sonarqube`](https://hub.docker.com/r/mcp/sonarqube) and
  [`ghcr.io/github/github-mcp-server`](https://github.com/github/github-mcp-server).
  Wire them in whichever client you use; the config is yours and stays out of git
  (see [AI assistance](docs/style-guides/ai-assistance-policy.md)). Give each server its
  own env file so neither sees the other's token, and keep values unquoted —
  `--env-file` treats quotes literally.
- **SonarLint connected mode** — `.vscode/settings.json` binds the project; create an IDE
  connection with id `paragon-stats`.

## House rules

**Talk to us first** before building anything that touches CI, the release path, repository
configuration, the quality gates in `scripts/dev/`, or the collection policy. Open an issue and
wait for a maintainer's reply; if nobody has answered in a couple of days, nudge it — we may have
missed it. Before v1 the product code is expected to move fast; the machinery that builds, gates
and ships it is not, and that machinery is what this rule protects.

Everything else: a pull request is a fine opening move, and an unfinished one is welcome if you
want early feedback on direction.

An issue you opened yourself is not agreement — what counts is a maintainer's reply. This applies
to every contributor, and to any tooling acting on their behalf. A pull request against those
paths that arrives without that conversation will be closed with a pointer to this rule.

**Clean-room.** Do not paste code from the original HeroStats source or the
`herostats-svn-archive`. That archive is for understanding *concepts* (log formats, which stats
were computed) only.

**Dependencies.** Apache-2.0-compatible licenses only (MIT, BSD, ISC, Apache-2.0, CC0, …). No
GPL, AGPL, MPL, or source-available non-OSI licenses. Verify the SPDX identifier against the
package's actual `LICENSE`.

**AI assistance.** Welcome — but AI meta-docs aren't committed; see the
[AI-assistance policy](docs/style-guides/ai-assistance-policy.md). Its one exception,
[AGENTS.md](AGENTS.md), lists the build, test and check commands to run before a change is
called done.
