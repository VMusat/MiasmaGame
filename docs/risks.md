# Uncertainty register

Everything we don't know yet that could sink a milestone or the project. Each entry says how we will find out and by when.

- **Impact:** High (could force a redesign or block a milestone), Medium (costly rework), Low (annoyance).
- **Status:** Open, Investigating, Resolved (link to the answer: a `docs/tech/` note, an experiment or a decision).
- **Rule:** no milestone starts with an open High entry that affects it.
- Milestones refer to `Juego - Prototipo 1` in the design vault. "Later" means after Prototype 1 (asset pipeline, full game).

## Tooling and engine

| ID | Uncertainty | Impact | How to resolve | Before | Status |
|---|---|---|---|---|---|
| T1 | Godot 4.8 .NET: CLI, headless import, logs, Movie Maker and C#/.NET 10 behaviour are understood and written down | High | Research → `docs/tech/godot-4.8.md` (CLI, headless checks, scene writing, C# rules, physics, terrain, fog API written down and partly verified 2026-12-20) | Milestone 1 | Resolved → `docs/tech/godot-4.8.md` |
| T2 | GdUnit4Net is a release candidate (`5.1.0-rc7`), officially listed only up to Godot 4.7 | Medium | Keep the test suite small; re-check on every update; fallback: own runner in `experiments/godot-integration-tests/own-runner` | Milestone 3 | Open |
| T3 | The design vault path contains `ñ` (`CamapañaDyD`): some tools may fail with non-ASCII paths | Low | Watch for path errors; note any in `docs/tech/` | — | Open |
| T4 | Godot editor open while Claude Code edits scenes or `project.godot`, or runs headless checks: the editor can overwrite changes on save, and both write `game/.godot/` | Medium | Agree the workflow with Valentin and write it in `docs/tech/godot-4.8.md` §2 | Milestone 1 | Resolved → editor stays open, reload after Claude's changes (`docs/tech/godot-4.8.md` §2) |
| T5 | The git repository uses SHA-256 object IDs (GitHub repo created that way): tools that only understand SHA-1 may break (SourceLink already did) | Low | Note every tool that breaks in `docs/tech/git.md`; fallback: recreate the GitHub repo as SHA-1 | — | Open |
| T7 | Deterministic character-movement tests under GdUnit4Net (the spike used its own runner) | Medium | Port the spike tests, run Godot with `--fixed-fps 60` (`game/tests/godot.runsettings`), compare two runs | Milestone 1 | Resolved 2026-12-20: 50 movement tests pass in GdUnit4Net; the determinism test gives bit-identical positions in two separate processes |
| T6 | Export pipeline never tried: export templates not installed, test exclusion only checked by building `ExportRelease`, not by exporting | Medium | Install 4.8 templates, create a Windows preset, export once and run it | First build shared with anyone | Open |
| T8 | GdUnit4Net run stops reporting after a failing Godot test and never ends (seen several times with camera tests, 2026-12-20; the same tests alone finish) | Medium | Until understood, run Godot tests under a watchdog (`Start-Job` + `Wait-Job -Timeout`, stop only the Godot processes that run started); try a minimal repro and report upstream | Milestone 3 | Open |

## Simulation and rendering (the core of the game)

| ID | Uncertainty | Impact | How to resolve | Before | Status |
|---|---|---|---|---|---|
| S1 | Which simulation model gives believable, stable, conservative, deterministic miasma (virtual pipes on a heightmap, advection–diffusion, cellular automaton…) | High | `explorer` comparison with small prototypes in `experiments/` | Milestone 2 | Open |
| S2 | Cost per step of the grid on CPU in C# at ~1 cell/m around the player (size? update rate?) and whether a GPU compute shader is needed | High | Benchmark in the core with the Performance test category, always in Release (`dotnet test -c Release`: the editor runs Debug, unoptimized) | Milestone 2 | Open |
| S3 | Determinism with floats: same results run to run on the same machine (and whether cross-machine matters later) | Medium | Determinism tests; decide float vs fixed-point if they fail | Milestone 2 | Open |
| S4 | Feeding Godot's volumetric fog from the grid every frame: upload a 3D texture from C#, `FogVolume`/`FogMaterial` density texture, cost and look | High | Spike in `experiments/`: animated density texture into a FogVolume, measure frame time | Milestone 3 | Investigating (API verified; CPU upload cost 64×64×16 ~0.15 ms; look and GPU cost not checked yet; see `docs/tech/godot-4.8.md` §9) |
| S5 | Iridescent edges and frost on leaf/grass edges: achievable with fog shaders and material shaders in Godot 4.8 | Medium | Shader spike once S4 works | Milestone 3 | Open |
| S6 | Running the simulation ahead in time for the **Read** ability (clone state, simulate N seconds fast) | Medium | Measure clone + fast-forward cost once S2 is known | Milestone 4 | Open |
| S7 | Terrain as data shared by Godot (mesh, collision) and the simulation (height, porosity): generation and collision cost | Medium | Built in Milestone 1; measure | Milestone 1 | Resolved 2026-12-20: terrain, trunks and obstacles are plain data in `src/MiasmaGame.World` (deterministic, 52 ms to generate the 128 × 128 m forest); `WorldBuilder` turns them into Godot meshes and collision; a test checks the collision matches the data within 5 cm |

## Gameplay

| ID | Uncertainty | Impact | How to resolve | Before | Status |
|---|---|---|---|---|---|
| G1 | Over-the-shoulder camera among dense, erratic trees without clipping or losing the character | Medium | Milestone 1 test scene with dense columns | Milestone 1 | Resolved 2026-12-20 (`game/tests/camera/CameraTests.cs`): forest route with the camera turning, both shoulders: 0 frames inside geometry or under the terrain. After Valentin's play rounds the chosen camera (Mix) keeps the head visible ~82 % of frames on purpose (steadier camera; a grey silhouette shows the hidden character), 1 pop per route, largest kink turning among trunks 6 cm. Valentin: "practically fluid" (2026-12-20) |
| G4 | Mobility: Godot 4.8 has no built-in step-up (`move_and_slide` treats a step as a wall). Valentin decided (2026-12-20) that Milestone 1 needs all three: slopes + jump, automatic step-up of low ledges (~40 cm) and grabbing and climbing onto ledges (~1–1.5 m) | High | Spike in `experiments/` before Milestone 1: step-up with `BodyTestMotion` and ledge detection with ray/shape casts on Jolt, on stepped test geometry; measure robustness (no jitter, no getting stuck, no climbing walls) | Milestone 1 | Resolved (technically) → `experiments/mobility-spike/REPORT.md`: 38 headless tests pass, deterministic, 0 allocations, +1–2 µs per tick. Feel/design points decided by Valentin 2026-12-20 (climb only after a jump, jump 1.2 m, reach 1.9 m, face movement; 42 tests). Still open: no collision during the 0.5 s climb; uneven stair descent may need camera height smoothing |
| G5 | Forest performance: hundreds to a few thousand trunks with collision and shadows on 128 × 128 m | Medium | Measure frame time in a window on scripted forest routes; budget p95 < 12 ms (≥ 60 fps with margin); tune shadows/distances, then collision of far trunks | Milestone 1 | Resolved 2026-12-20 (`scripts/perf.ps1`, RTX 4070, 1172 trunks, shadows on): 1920×1080 p95 1.70 ms, p99 2.19 ms; re-measured at the Milestone 1 close with the final camera: p95 1.07–1.12 ms, p99 1.33 ms. Re-measure when fog and simulation arrive (Milestones 2–3) |
| G6 | Mobility on natural shapes: the controller was built and tested against boxes; round fallen logs and sloped rocks give different contact normals, so step-up and ledge climbing may fail on them | Medium | Test one log and one sloped rock first (Milestone 1, step 3), then the full obstacle course with scripted tests | Milestone 1 | Resolved 2026-12-20 without changing the controller: 23 scripted tests on the real forest pass (logs 0.3/0.6/1.4 m, leaning log, bridge, ledges 0.4–2.2 m, tilted rocks, ramps 20–55°, drops 0.5–3 m, oblique approaches). The failures came from the obstacle shapes (tilted boxes need seating; a leaning log's low end must be buried) and from the tests themselves; see `docs/tech/godot-4.8.md` §6 |
| G7 | Camera and movement edge cases left after Milestone 1: (a) against a flat wall met head-on the camera cuts in front after 0.3 s — works, looks a bit odd (Valentin: fix later); likely the same at wall corners, gaps narrower than the camera, overhangs (logs, later caves and buildings) and moving obstacles; (b) the camera is only tested walking on the ground, not during jumps, climbs, drops or stair descents; (c) no collision during the 0.5 s ledge climb (a moving obstacle could pass through) | Medium | (a) eased fast move or fading the obstacle instead of the cut, with the wall test as a gauge; (b) camera tests on the obstacle course; (c) a moving-obstacle test when NPCs exist | Milestone 5 (escort: NPCs, more geometry) | Open |
| G2 | Companion NPC pathfinding through changing miasma (navigation that reacts to density) | Medium | Spike with Godot navigation + density cost | Milestone 5 | Open |
| G3 | Dynamic paths (wear map) and grass bending at scale | Medium | Spike after Prototype 1 core works | Later | Open |

## Art and asset pipeline

| ID | Uncertainty | Impact | How to resolve | Before | Status |
|---|---|---|---|---|---|
| A1 | Which tools make low poly assets with AI (text/image to 3D, retopology, palette texture) and how they reach Godot (glTF) | High | Pipeline research + one test asset end to end | Later | Open |
| A2 | Character model, rigging and animations (walk, run, climb, injured, cold…) without modelling skills | High | Research (auto-rigging, animation libraries) + test with a placeholder character | Later | Open |
| A3 | Dense, varied forest with erratic trees: generation or variation of tree models, and instancing performance with volumetric fog | High | Spike: hundreds of tree instances + fog, measure | Later | Open |
| A4 | Licences of AI generators and asset sources for a commercial game | Medium | Check terms of each tool chosen in A1 | Later | Open |
| A5 | Blender automation from Claude (Blender MCP or scripts) | Medium | Research + small test | Later | Open |
