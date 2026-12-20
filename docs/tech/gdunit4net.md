# GdUnit4Net

Godot integration tests in C#, run headless through `dotnet test`.

## Version

| Package | Version | Note |
|---|---|---|
| `gdUnit4.api` | 5.1.0-rc7 | Release candidate. Official compatibility table only lists up to Godot 4.7; verified working with 4.8 / .NET 10 on 2026-12-20 |
| `gdUnit4.test.adapter` | 3.2.0 | VSTest adapter |
| `Microsoft.NET.Test.Sdk` | 18.13.0 | |

Referenced only in the `Debug` configuration of `game/MiasmaGame.csproj`, so exported builds do not contain them.

## How we use it

- Tests live in `game/tests/` inside the game assembly (the adapter needs them there).
- `game/tests/godot.runsettings` passes `--headless` to Godot. Godot is found through the `GODOT_BIN` environment variable.
- `dotnet test MiasmaGame.sln` (or `.\scripts\test.ps1`) runs them together with the core tests.
- A test that needs the engine is marked `[RequireGodotRuntime]`. Scenes: `ResourceLoader.Load<PackedScene>` + `Instantiate`, or `ISceneRunner.Load(path, true)` + `await runner.SimulateFrames(n)` when `_Ready` must run.
- Assertions: `using static GdUnit4.Assertions;` → `AssertThat(x).IsEqual(y)`, `.IsNotNull()`, `.Contains(...)`, `.OverrideFailureMessage("...")`.

## Verified behaviour

- A failing assertion makes `dotnet test` exit with code 1 and prints the message and line.
- Runs without a window (`--headless`). ~7 s for the whole solution, tests themselves ~150 ms.
- Generates `game/gdunit4_testadapter_v5/` at test time (git-ignored).

## Known pitfalls

| Symptom | Cause | Fix |
|---|---|---|
| `dotnet test` refuses the project | Microsoft.Testing.Platform enabled in `global.json` (`"test": {"runner": ...}`); the adapter is VSTest only | Do not enable MTP in `global.json` |
| A filtered run fails with "no tests" | `TreatNoTestsAsError` and the filter matches nothing in the game project | Not set in `godot.runsettings` |
| All Godot tests "not executed"; log says *Rebuilding Godot Project ends with exit code: -1073741819* | The adapter's project rebuild crashed (seen once, right after deleting a scene and its script) | Run `& $env:GODOT --headless --path game --import` once and test again (2026-12-20) |
| A simulated action never reaches `_UnhandledInput` | `Input.ParseInputEvent(new InputEventAction{...})` is not delivered in the test run | Use the scene runner: `runner.SimulateKeyPressed(Key.F1)` (works with physical-keycode actions) |
| Expression-bodied test rejected: *You must return a &lt;Task&gt;…* | `public Task X() => Foo()` without `async` | `public async Task X() => await Foo()` |
| `[RequireGodotRuntime]` tests are skipped | Godot binary without C# support | `GODOT_BIN` must point to the .NET (mono) build |

## Fallback

If a Godot update breaks it: own minimal runner, already written and tested in `experiments/godot-integration-tests/own-runner/` (~120 lines, 0.6 s per run). See `docs/risks.md` T2.

## Sources

- https://github.com/godot-gdunit-labs/gdUnit4Net
- https://www.nuget.org/packages/gdUnit4.api
- Comparison report: `experiments/godot-integration-tests/`
