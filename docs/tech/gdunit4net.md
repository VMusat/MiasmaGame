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
- Several `dotnet test --no-build` runs of the game project with different filters work side by side, each with its own Godot (each takes a pipe name of its own; three at once checked 2026-12-22). `test.ps1` relies on it.
- Generates `game/gdunit4_testadapter_v5/` at test time (git-ignored).

## Known pitfalls

| Symptom | Cause | Fix |
|---|---|---|
| `dotnet test` refuses the project | Microsoft.Testing.Platform enabled in `global.json` (`"test": {"runner": ...}`); the adapter is VSTest only | Do not enable MTP in `global.json` |
| A filtered run fails with "no tests" | `TreatNoTestsAsError` and the filter matches nothing in the game project | Not set in `godot.runsettings` |
| All Godot tests "not executed"; log says *Rebuilding Godot Project ends with exit code: -1073741819* | The adapter's project rebuild crashed (seen once, right after deleting a scene and its script) | Run `& $env:GODOT --headless --path game --import` once and test again (2026-12-20) |
| Crashes (0xC0000005) in a different place each time, or a test that fails once and never again | Faulty memory in the computer (2026-12-25): four crashes in 5 min, one of them in `testhost` before loading our tests | `python scripts/memcheck.py` **before** looking in the code |
| A simulated action never reaches `_UnhandledInput` | `Input.ParseInputEvent(new InputEventAction{...})` is not delivered in the test run | Use the scene runner: `runner.SimulateKeyPressed(Key.F1)` (works with physical-keycode actions) |
| Expression-bodied test rejected: *You must return a &lt;Task&gt;…* | `public Task X() => Foo()` without `async` | `public async Task X() => await Foo()` |
| The run hangs with Godot at 100 % CPU and no result | An exception thrown in a test before its first `await` (seen with LINQ `First` finding nothing, 2026-12-20) | Avoid throwing helpers in test setup (`MaxBy` on a non-empty set, explicit checks); kill only that Godot process |
| A run stops reporting after a Godot test and never ends (seen several times, 2026-12-20/22; once 18 min) | At least one cause found 2026-12-22: **Godot had crashed** (`FATAL: Condition "gchandle.is_released()" is true`, then `Fatal error. 0xC000001D` in `GodotObject.Finalize`) and GdUnit4Net keeps waiting for the dead process until `TestSessionTimeout` (3 min). See `godot-4.8.md` → C# resources and the garbage collector | The cause is avoided by keeping the level scene loaded (`Forest._keptLoaded`). `scripts/test.ps1` also looks for a crash in the log every 3 s and stops at once (checked with a provoked `OS.Crash`: 0.2 min instead of 3), besides its time limit |
| The summary says 0 failed but a test FAILED | In a failing Godot run the Spanish VSTest block says `Incorrecto: N` (not `Con error`), followed by *No se pudo ejecutar la serie de pruebas* | `test.ps1` accepts both words (2026-12-21) |
| Godot exits with code -1073741795 after all results were reported (seen once, 2026-12-21) | Unknown (illegal instruction at exit) | GdUnit4Net can tolerate it with `TolerateExitCodeAfterCompletion` in `.runsettings`; not set yet: first see whether it repeats |
| A new test run waits forever | A Godot from an earlier run is still alive: Git Bash `timeout` kills `powershell` but not the Godot it started | Look for leftover `Godot_v4.8*` processes started by the earlier run and stop them |
| `[RequireGodotRuntime]` tests are skipped | Godot binary without C# support | `GODOT_BIN` must point to the .NET (mono) build |

## Fallback

If a Godot update breaks it: own minimal runner, already written and tested in `experiments/godot-integration-tests/own-runner/` (~120 lines, 0.6 s per run). See `docs/risks.md` T2.

## Sources

- https://github.com/godot-gdunit-labs/gdUnit4Net
- https://www.nuget.org/packages/gdUnit4.api
- Comparison report: `experiments/godot-integration-tests/`
