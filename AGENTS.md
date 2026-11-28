# Commands to run before a change is done

The rules live in [CONTRIBUTING.md](CONTRIBUTING.md) and the style guides it lists.
This file lists only the commands that check them, as [the AI-assistance policy](docs/style-guides/ai-assistance-policy.md) allows.
Run every command from the repository root.

## Once per clone or worktree

```text
dotnet run scripts/dev/bootstrap.cs
dotnet run scripts/dev/bootstrap.cs -- --verify
```

## Build and test

```text
dotnet build
dotnet test
dotnet format --verify-no-changes --severity error
```

The build treats every warning as an error.

## Checks the hooks run

```text
dotnet run scripts/dev/check-encoding.cs -- --staged
dotnet run scripts/dev/check-coverage-exclusions.cs -- --staged
```

Run a whole hook group by hand:

```text
dotnet husky run --group pre-commit
dotnet husky run --group pre-push
```

The `pre-push` group runs Super-Linter, which needs Docker:

```text
dotnet run scripts/dev/run-super-linter.cs
```

## Mutation check

Run it when a change touches `CliEnvironment`, `TuiHost`, or a test that asserts on them:

```text
dotnet run scripts/dev/check-mutations.cs
```

## The published binary

```text
dotnet publish src/ParagonStats.Cli -c Release -r win-x64
dotnet run scripts/dev/verify-binary.cs -- src/ParagonStats.Cli/bin/Release/net10.0/win-x64/publish/ParagonStats.Cli.exe
```

`verify-binary.cs` needs PowerShell 7 (`pwsh`) for its live-log step.
