# .NET SDK and testing

## Version

- .NET SDK 10.0.405 (installed with `winget install Microsoft.DotNet.SDK.10`). `global.json` pins `10.0.100` with `rollForward: latestFeature`. SDKs 6 and 8 are also installed and unused.
- C# `latest` (C# 14), `Nullable` and `ImplicitUsings` enabled for every project (`Directory.Build.props`).

## How we use it

- `MiasmaGame.sln` (classic `.sln`, which the Godot editor uses) with `src/`, `tests/` and `game/`.
- `src/` and `tests/`: `TreatWarningsAsErrors`; `game/`: not.
- Core tests: xUnit v3 (`xunit.v3` 4.0.4) on **VSTest** (`xunit.runner.visualstudio` 4.0.2, `Microsoft.NET.Test.Sdk` 18.13.0), so that a single `dotnet test` also runs GdUnit4Net.
- Filter by trait: `dotnet test MiasmaGame.sln --filter "Category=Performance"`.
- Performance measurements: `dotnet test -c Release` (Debug is unoptimized).

## Known pitfalls

| Symptom | Cause | Fix |
|---|---|---|
| *Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK* | xUnit v3 marks the project as a Microsoft.Testing.Platform app | `<IsTestingPlatformApplication>false</IsTestingPlatformApplication>` in the test project (set). `UseMicrosoftTestingPlatformRunner=false` does **not** help |
| *SourceRoot.RevisionId … is not a valid commit hash* | SHA-256 git repository | `EnableSourceLink=false` (set), see `docs/tech/git.md` |
| PowerShell 5.1 shows `Ã±` instead of `ñ` | Console encoding, not the file | Read files with `-Encoding utf8` |

## Sources

- https://aka.ms/dotnet-test-mtp-error
- https://xunit.net/docs/getting-started/v3/getting-started
