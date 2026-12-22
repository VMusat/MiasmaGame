# Development setup

How to get MiasmaGame building and tested on a Windows machine. Last verified: 2026-12-20.

## Installed tools

| Tool | Version | Location / how it was installed |
|---|---|---|
| .NET SDK | 10.0.405 | `winget install Microsoft.DotNet.SDK.10` (SDKs 6 and 8 are also present; `global.json` selects 10) |
| Godot .NET | 4.8.stable.mono.official.6b1d9928d | Official zip `Godot_v4.8-stable_mono_win64.zip`, unpacked to `E:\Godot_v4.8-stable_mono_win64\` |
| Git | 2.56.1.windows.2 | `winget upgrade Git.Git` |
| VS Code | with C# Dev Kit + C# extensions | Editor for C#. Visual Studio 2022 does **not** support .NET 10 |

The Godot zip was checked against the official `SHA512-SUMS.txt` of the 4.8-stable release on GitHub (match).

## Environment variables (user scope)

| Variable | Value | Used by |
|---|---|---|
| `GODOT` | `E:\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe` | `scripts/*.ps1` |
| `GODOT_BIN` | same as `GODOT` | GdUnit4Net test adapter (`dotnet test`) |

Use the `_console.exe` build: it prints to the terminal. If Godot moves, update both variables and restart terminals and VS Code.

Check:
```powershell
dotnet --list-sdks          # must list 10.0.x
& $env:GODOT --version      # 4.8.stable.mono...
git --version
```

## Repository layout

```
MiasmaGame.sln                     single solution (classic .sln, used by the Godot editor too)
global.json                        pins the .NET 10 SDK
Directory.Build.props              shared settings (Nullable, latest C#), also inherited by game/
src/MiasmaGame.Simulation/         miasma simulation core, pure C#, no Godot (warnings as errors)
src/MiasmaGame.World/              world data: terrain, trunks, obstacles, walkability (pure C#, shared with the simulation)
tests/MiasmaGame.*.Tests/          xUnit v3 tests of the pure C# libraries (warnings as errors)
game/                              Godot 4.8 project (project.godot, MiasmaGame.csproj)
game/scenes/world/Forest.tscn      main scene: the Milestone 1 test forest
game/scenes/debug/                 CameraTour, PerfRun, ForestViewpoints, CourseTopDown (visual checks, measurements)
game/tests/                        Godot integration tests (mobility, world, camera, HUD), GdUnit4Net, run headless
scripts/test.ps1                   runs every test + scene warnings check
scripts/capture.ps1                runs a scene and saves screenshots (Movie Maker)
scripts/check-scenes.ps1           lists the editor's node warnings for every scene, headless
scripts/perf.ps1                   frame-time percentiles of the forest in a window (vsync off)
scripts/playsim.ps1                simulated players cross the forest and the log, headless; one line per game (30 s for 30 games)
captures/                          screenshots output (git-ignored)
experiments/                       throwaway comparisons (e.g. integration test frameworks)
```

Why `game/` is a subfolder: the Godot C# SDK compiles every `.cs` file under its folder and Godot imports every file under it. Keeping it apart stops it from picking up `src/`, `tests/` and their `bin/obj` folders. `project.godot` sets `dotnet/project/solution_directory="../"` so the editor uses the root solution.

## Running the tests (no screen needed)

```powershell
.\scripts\test.ps1
```
It imports the Godot project if needed (first run), builds once, then runs these in five parts side by side (1.0 min instead of 1.9, 2026-12-22):
- the core tests (xUnit v3, on VSTest);
- the Godot integration tests (GdUnit4Net): the adapter starts Godot with `--headless` (see `game/tests/godot.runsettings`).

On full runs it then checks every scene for editor warnings with `scripts/check-scenes.ps1` (headless editor + `game/addons/scene_check`). Close the Godot editor first if possible: both write `game/.godot/`.

Filter by trait: `.\scripts\test.ps1 --filter "Category=Performance"` (categories in `tests/MiasmaGame.Simulation.Tests/TestCategories.cs`).

How we run tests (risk T8):
- **While iterating:** only what is being changed (`--filter "FullyQualifiedName~ConcentrationTests"`) or `.\scripts\test.ps1 -Quick`, which leaves out the tests that simulate minutes of miasma (category `Slow`) and the scene check.
- **Before every commit:** the full `.\scripts\test.ps1`.
- **At a milestone's close:** the full run, the Performance category in Release, captures and the `tester` agent.
- **Parts:** the two core projects and three Godots (movement, companions, and everything the other two do not name, so a new suite is never left out). A part that reports nothing is a failure. xUnit runs classes side by side but the tests of one class one after another: a slow core test goes in a class of its own.
- `test.ps1` stops itself after `-TimeoutMinutes` (default 5) and counts it as a failure: a hang is never "still running". It prints only a summary; the full output stays in `%TEMP%\miasma-tests.log`.

Notes:
- Both suites use **VSTest**, because the GdUnit4Net adapter only supports VSTest. The xUnit project sets `IsTestingPlatformApplication=false` so .NET 10's `dotnet test` accepts it. Do not add `"test": { "runner": "Microsoft.Testing.Platform" }` to `global.json`: it breaks GdUnit4Net.
- `gdUnit4.api` is `5.1.0-rc7` (release candidate). It was verified with Godot 4.8 / .NET 10; the official compatibility table only lists up to Godot 4.7. Re-check when updating Godot.
- Integration test code compiles into the game assembly for now. Exclude `game/tests/` from export builds before shipping anything.

## Visual captures

```powershell
.\scripts\capture.ps1                                   # the forest, 3 s
.\scripts\capture.ps1 -Scene res://scenes/debug/CameraTour.tscn -Seconds 40 -Fps 30 -Keep 120
```
Runs the scene **in a window** with Godot's Movie Maker (`--write-movie`, fixed frame rate, so results are reproducible) and keeps one frame out of every `-Keep` in `captures/<scene>-<timestamp>/`.

## Opening the project in Godot

Run `E:\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe`, choose **Import**, and select `E:\MiasmaGame\game\project.godot`. Press F5 (Play) to run the forest. Or without the editor:

```powershell
& $env:GODOT --path E:\MiasmaGame\game
```

Controls: WASD move, mouse look, Space jump (jump at a ledge to climb it), Shift run, Q switch shoulder, mouse wheel zoom (out up to 30 % farther, in close to the character), F1 debug overlay, F2 next camera candidate, Esc frees the mouse (click to capture it again).

Optional, VS Code as external editor: *Editor → Editor Settings → Dotnet → Editor → External Editor = Visual Studio Code*.

## Claude Code

- `.claude/settings.json` adds the design vault (`C:\Users\Valentin\Documents\CamapañaDyD\Campaign`) as an additional directory, so no `--add-dir` is needed. It only takes effect once the project folder is trusted.
- Permissions: routine commands (build, test, capture, `git status/diff/log`) are allowed without asking; everything else follows Claude Code's default confirmation.
- Remote: `origin` = https://github.com/VMusat/MiasmaGame (the repository uses **SHA-256** object format, so local clones must too; `git clone` handles it).
- Subagents live in `.claude/agents/`.
