# Godot 4.8 (.NET)

How we use Godot in MiasmaGame without looking at the editor: editing scenes as text, checking them from the command line, and writing C# that performs. Based on the Godot 4.8 docs and on probes run with the installed Godot (`experiments/godot-research/`). Items marked *(verified)* were tested on this machine; the rest comes from the docs.

Read this before touching `game/`. Installation: `docs/setup.md`.

## Version and paths

| | |
|---|---|
| Version | 4.8.stable.mono.official.6b1d9928d (released 2026-12-10), .NET 10 required |
| Executable | `$env:GODOT` → `E:\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe` (console build: prints to the terminal) |
| Editor (GUI) | same folder, `Godot_v4.8-stable_mono_win64.exe` |
| Project | `game/project.godot` |
| Logs | `%APPDATA%\Godot\app_userdata\MiasmaGame\logs\godot.log` (one file per run, the latest is `godot.log`) |
| Editor settings | `%APPDATA%\Godot\editor_settings-4.8.tres` (editor language is Spanish: pass `--language en` on the command line) |
| Export templates | `%APPDATA%\Godot\export_templates\4.8.stable.mono\` (not installed yet) |
| Build output of the game | `game/.godot/mono/temp/bin/<Configuration>/` |

## What we use it for

Engine for the game in `game/`: rendering (Forward+, volumetric fog), physics (Jolt), input, scenes. The miasma simulation is **not** in Godot: it lives in `src/` as plain C#.

## Verified commands

All verified on 2026-12-20. Run from the repository root; `$env:GODOT` is the console executable.

| Task | Command |
|---|---|
| Version | `& $env:GODOT --version` → `4.8.stable.mono.official.6b1d9928d` |
| Import the project (first run, fresh clone) | `& $env:GODOT --headless --path game --import` |
| Build the C# assembly | `dotnet build game\MiasmaGame.csproj` (Godot does not build it on headless runs) |
| Run the game headless for N frames | `& $env:GODOT --headless --path game --quit-after 30` |
| Run one scene headless | `& $env:GODOT --headless --path game --quit-after 60 res://scenes/X.tscn` |
| Run a tool script | `& $env:GODOT --headless --path game --script res://tools/x.gd` (script `extends SceneTree`, must call `quit()`; use a timeout) |
| Integration tests | `dotnet test game\MiasmaGame.csproj` (GdUnit4Net, see `docs/tech/gdunit4net.md`) |
| All tests + scene check | `.\scripts\test.ps1` |
| Scene warnings | `.\scripts\check-scenes.ps1` (headless editor: `--headless --editor --path game --language en -- --check-scenes`) |
| Movie Maker capture | `& $env:GODOT --path game res://scenes/X.tscn --resolution 1280x720 --write-movie captures\X\frame.png --fixed-fps 30 --quit-after 90` → numbered PNGs (+ a `.wav`). Needs a window, not `--headless`. Wrapped by `.\scripts\capture.ps1` |
| Read a PNG capture | Read the file directly (Claude can see images) |

## 1. Checking work without the editor

| What | Command | Catches |
|---|---|---|
| Everything | `.\scripts\test.ps1` | Core tests, Godot integration tests, scene warnings |
| Scene warnings | `.\scripts\check-scenes.ps1` | The editor's yellow triangles (node configuration warnings), scene parse errors, broken resources *(verified)* |
| Runtime errors of a scene | `& $env:GODOT --headless --path game --quit-after 60 res://scenes/X.tscn` and look for `ERROR` / `SCRIPT ERROR` | Script exceptions, missing nodes |
| How it looks | `.\scripts\capture.ps1 -Scene res://scenes/X.tscn` then read the PNGs | Visual result (Movie Maker, fixed frame rate) |

- `check-scenes.ps1` runs a headless editor with the `game/addons/scene_check` plugin. Avoid running it while the project is open in the Godot editor (both write `game/.godot/`).
- `Node.get_configuration_warnings()` is **not** callable from scripts in 4.8, so the plugin reads the editor's scene dock instead. *(verified)*
- A `--script` whose `_init` fails to parse or throws **hangs forever**. Always run Godot with a timeout and call `quit()` on every path. *(verified)*
- Pass `--language en` to get English messages (the editor is set to Spanish).

## 2. Writing scenes (.tscn) by hand

- Header: `[gd_scene format=3]`. `uid` is optional; **do not write `load_steps`** (obsolete since 4.6). Order: header, `ext_resource`, `sub_resource`, `node`, `connection`. A `sub_resource` must appear before whoever uses it. *(verified)*
- **Transforms of lights and cameras: use `position` and `rotation_degrees`, not a hand-written `Transform3D`.** Godot builds an orthonormal basis from them. *(verified)*
  ```
  [node name="Sun" type="DirectionalLight3D" parent="."]
  position = Vector3(0, 10, 0)
  rotation_degrees = Vector3(-50, 30, 0)
  ```
  Euler order is YXZ. If a `Transform3D` is needed: its 12 numbers are the basis **rows** then the origin, written with at least 8 significant digits. Rounded values give a scale like 0.99997, which the editor flags (that is what caused the `Sun` warning on 2026-12-20).
- `[Export]` node references: `node_paths=PackedStringArray("Target")` on the node line and `Target = NodePath("Thing")`. *(verified)*
- Big or repetitive scenes: generate them with a headless `extends SceneTree` script, `PackedScene.pack()` and `ResourceSaver.save()` (children need `owner = root`). *(verified)*
- Commit the `*.uid` files that Godot creates next to `.cs`, `.gd` and shaders: other scenes reference them by uid.
- Do not hand-edit a scene that is open in the editor: the editor will offer to reload, or overwrite it on save.
- `project.godot`: if the editor is open, it keeps its own copy and **overwrites external edits** when it saves project settings. After editing it by hand, reload the project in the editor (*Project → Reload Current Project*).
- **Agreed workflow (2026-12-20, risk T4):** Valentin keeps the editor open. After Claude changes scenes or `project.godot`, Claude tells him to reload the project (*Proyecto → Recargar proyecto actual*), and he does not save scenes Claude is editing until then. Headless checks (`check-scenes.ps1`, tests) may run with the editor open; if `.godot/` gets into a bad state, close the editor and delete `game/.godot/` (it is a regenerable cache).

## 3. Project settings already decided

- Physics: **Jolt** (`[physics] 3d/physics_engine="Jolt Physics"`). Existing projects do not switch to Jolt on their own. *(verified)*
- Renderer: Forward+ (required by volumetric fog).
- Input map, format verified (use `physical_keycode` so WASD works on any keyboard layout; W=87, A=65, S=83, D=68, Space=32, Shift=4194325, Esc=4194305):
  ```
  [input]

  move_forward={
  "deadzone": 0.2,
  "events": [Object(InputEventKey,"resource_local_to_scene":false,"resource_name":"","device":-1,"window_id":0,"alt_pressed":false,"shift_pressed":false,"ctrl_pressed":false,"meta_pressed":false,"pressed":false,"keycode":0,"physical_keycode":87,"key_label":0,"unicode":0,"location":0,"echo":false,"script":null)
  ]
  }
  ```
  Mouse buttons: `Object(InputEventMouseButton,"device":-1,"button_index":1,"pressed":false)` (1 left, 2 right, 3 middle).
- Named layers in `[layer_names]` (`3d_physics/layer_1="world"`…) and matching constants in C# (`const uint LayerWorld = 1u << 0;`), never magic numbers.

## 4. C# rules

- Classes deriving from `GodotObject` are `partial`, and the class name matches the file name exactly.
- Generator errors to recognise: `GD0001` missing `partial`; `GD0102` type not exportable (use `Godot.Collections.Array<T>` or `T[]`, not `List<T>`); `GD0103` `[Export]` on read-only member; `GD0201` signal delegate must end in `EventHandler`. *(verified)*
- Use the generated `SignalName.X`, `PropertyName.X`, `MethodName.X` instead of strings.
- Tuning values: `[Export]` properties, or a `[GlobalClass]` `Resource` with `[Export]` fields saved as `.tres` (loads fine when written by hand). *(verified)*
- **Hot paths (`_Process`, `_PhysicsProcess`, simulation step):**
  - cache nodes in `_Ready`; no `GetNode`, `GetChildren()`, `Call("…")` per frame;
  - cache `StringName` and `NodePath` as `static readonly` (implicit conversion from `string` allocates every time);
  - no LINQ, lambdas, string formatting or `Variant` boxing;
  - every C#↔engine call crosses a bridge: move bulk data in one call (`Image.SetData`, `HeightMapShape3D.MapData`) instead of per element.
- Avoid static state in Godot scripts: hot reload does not reset it.
- The miasma simulation stays in `src/` with no Godot types. Godot code adapts it (reads its arrays, sends forces).

## 5. Build configurations

- Godot builds `Debug` (editor, tests), `ExportDebug` and `ExportRelease` (exported game). `TOOLS` is defined only in `Debug`; `DEBUG` in `Debug` and `ExportDebug`. *(verified)*
- `src/` libraries get `Optimize=true` in `ExportRelease` (otherwise they would ship unoptimized). In the editor everything runs **unoptimized**: measure simulation performance with `dotnet test -c Release`, never in the editor.
- Tests and GdUnit4Net packages exist only in `Debug`; export builds compile without `game/tests/`. *(verified)*
- When the first export preset is created: add `exclude_filter="tests/*, gdunit4_testadapter_v5/*, addons/scene_check/*"`, remove `export_presets.cfg` from `.gitignore` (it can be versioned; `.godot/export_credentials.cfg` cannot), and install the 4.8 export templates.
- SourceLink is disabled in `Directory.Build.props`: the repository uses SHA-256 object IDs and SourceLink fails the build with them.

## 6. Third-person character and camera (Milestone 1)

- `CharacterBody3D` defaults: `floor_max_angle` 45°, `floor_snap_length` 0.1, `floor_stop_on_slope` true, `max_slides` 6. For uneven ground raise `floor_snap_length` to 0.3–0.5. *(verified)*
- **There is no built-in step-up** in 4.8: `move_and_slide` treats a step as a wall. Our solution (verified, `experiments/mobility-spike/REPORT.md`, code in `Character/`): capsule sweeps with `PhysicsServer3D.BodyTestMotion` in four phases (forward, up, forward, down) plus a ray just past the edge to measure the real step height; step-down keeps the body grounded while there is floor within one step below; ledge grab with a downward ray to find the edge and three capsule sweeps to check the path, then a 0.5 s interpolation.
- Pitfalls found there *(verified)*: Godot's own floor snap fails going down stairs (the body flies over the whole staircase in one arc); without the edge ray a 0.5 m step "passes" because the capsule rests on the corner; the minimum distance moved onto a step must be measured along the wall's inward normal, not the walk direction, or shallow-angle approaches retry endlessly and the smoothed visual sinks below the floor (found in play 2026-12-20); Jolt occasionally logs *job system exceeded the maximum number of jobs* (it waits and continues, results unchanged).
- Natural shapes *(verified, Milestone 1)*:
  - a **round log** of 1.4 m is crossed by a jump without the ledge climb: its curved front is walkable, so the character lands on it and rolls over the top. Do not expect a "climb" on round tops;
  - a **tilted box** lifts one bottom edge and leaves an overhang; seat it so its higher bottom edge touches the ground (`Obstacle.Rock` does this) and tilt slabs so the front face leans back if they must be climbable;
  - a **leaning log** must have its low end half buried, or its end is a 0.6 m wall instead of a 0.3 m step;
  - SurfaceTool meshes of sharp shapes (wedges) need `SetSmoothGroup(uint.MaxValue)` for flat shading, or they look rounded.
- Deterministic tests of character movement: run Godot with `--fixed-fps 60` so each rendered frame is exactly one physics tick, and drive the character with simulated commands, not real input.
- Shoulder camera *(verified, `game/scripts/camera/ThirdPersonCamera.cs`)*: **do not rely on `SpringArm3D`**. It checks collision in the physics step, before the camera is turned in `_Process`, so a turning camera ends inside trunks (measured: up to 70 frames per run). Instead, in `_Process`, right after placing the pivot: sweep a sphere (`PhysicsDirectSpaceState3D.CastMotion`) from the pivot to the shoulder point and from the shoulder point back along the arm, and put the camera at the safe fraction. For occlusion, check the line of sight with a thin swept sphere (12 cm), not a ray: with a ray the camera moved back out as soon as a trunk merely grazed the line and lost the character again. Snap in at once when hidden (no delay) and ease back out slowly. Result: 0 frames inside geometry and 100 % visibility on the forest route.
- **Camera tunings** (Milestone 1, `CameraTuning.cs`; benchmark in `game/tests/camera/CameraTests.cs`, which prints one line per preset). Valentin's proposals (lag, stay behind a trunk, swing, minimum head distance) are switches of one camera; he chose **Mix** and then asked for more smoothing and for the camera to stop fighting the mouse (2026-12-20). What works *(verified on the forest route and the orbit tests)*:
  - smoothing alone is not enough: add a **delay before moving back out** and a **speed limit**, or trunks passing quickly make the distance pump in and out (distance change on the route: 2.0 m/s → 0.5–0.7 m/s);
  - **build the arm as one straight line from the pivot** to the over-the-shoulder point. A separate sideways shoulder point checked against trunks beside the character jumps by the whole offset when passing a trunk (Valentin's video 1);
  - **move the camera like a character controller** (`SlideFollow`): each frame move it from where it was towards the wanted point, at most as far as that point moved plus a catch-up speed (3 m/s), sliding along whatever it touches (`CastMotion`, then `GetRestInfo` for the normal, remove the normal component, up to 4 times). It never teleports, so it cannot jerk; going round a trunk is just the slide; it works for logs, rocks and the ground too. **Flat walls met head-on** give nothing to slide along (Valentin's video: walking past the vertical end of a ramp, the camera stayed 10 m behind for ~3 s): when the hold is > 0.8 m, still growing and the character hidden for 0.3 s, it cuts to the free point of the arm in front of the obstacle (the classic camera cut). The timer must also run while the mouse moves. Round trunks must not trigger it: require also that the camera nearly stopped (moved < 30 % of what the wanted point moved) — without that, turning with a trunk on the arm cut the camera by 1.7 m. Other shapes likely to need the same: wall corners, gaps narrower than the camera between trunks, overhangs (logs, ledges, later caves and buildings), moving obstacles. Measured: largest kink turning among trunks 5–6 cm, pops on the forest route 1 (was 8–12). What did **not** work first (2026-12-20, three rounds of Valentin's videos): placing the camera anew every frame and pushing it out of trunks by a computed rule. A push along a direction fixed at entry jumped when the path was curved; recomputing the direction from the per-frame motion turned small mouse moves (noise, 120 fps) into side-to-side jumps of up to 1.15 m beside a trunk; smoothing that motion and blending directions moved the jumps elsewhere. Lesson: for anything that must look continuous, integrate from the previous state instead of recomputing a position;
  - **wheel zoom**: scale the current arm length by the zoom change each frame (`_length *= zoom / previousZoom`), so zooming answers at once and is not caught by the occlusion smoothing (push-out delay); obstacles are then handled as for any length (sweep, slide). Limits: in to 1.4 m, out to 1.3 × the normal distance;
  - the tests run at 60 fps with steady inputs: add irregular inputs (`tremble`) when testing camera feel, and remember a person plays at 120 fps or more;
  - **while the player turns the mouse** (and 1 s after), no swing and no occlusion pull-in; a swing already applied is added to the player's yaw at the first mouse movement. Before this the camera swung up to 20° against the mouse behind a trunk. The hidden time must not build up meanwhile, or the camera lunges in as soon as the mouse stops (Valentin's video 2);
  - judging a camera from video: per-frame tracking of the character on screen was too noisy (lit trunks have similar colours); consecutive-frame strips plus a "kink" metric in the tests (change of the camera's movement relative to the head between frames, > 10 cm = a visible jerk) worked;
  - the price is visibility (≈ 86 % of frames on the route instead of 96 %), accepted by Valentin with a silhouette.
- **X-ray silhouette of an occluded character** *(verified in captures)*: `game/shaders/occluded_silhouette.gdshader` as `next_pass` of the character's material. Unshaded, `depth_test_disabled`, reads `hint_depth_texture` and draws grey only where the opaque scene is at least 0.25 m nearer than the fragment (so the character's own visor does not trigger it). `depth_test_inverted` also exists (newer than 4.5) but would show the body through the visor.
- Physics tick 60 Hz by default. Enable `physics/common/physics_interpolation=true` and move bodies in `_PhysicsProcess` for smooth rendering.
- **Physics interpolation and nodes moved in `_Process`** (Valentin saw the character vibrate when running, 120 Hz monitor, 2026-12-20). Follow the Godot 4.8 docs recipe (https://docs.godotengine.org/en/stable/tutorials/physics/interpolation/advanced_physics_interpolation.html):
  - the camera rig: `PhysicsInterpolationMode = Off`, placed in `_Process` from the target's `GetGlobalTransformInterpolated()` (only valid in `_Process`), and processed after the character (`ProcessPriority`);
  - a child of an interpolated body whose local transform changes every frame (the character's `Visual`: step smoothing, facing): `PhysicsInterpolationMode = Off` and set its **local** transform. With "Off" it still inherits the body's interpolated movement; only its own local transform is not interpolated. Setting its *global* transform instead breaks this (measured: 75 mm steps every other frame).
  - Measuring it: node transforms read in scripts cannot show render-side interpolation errors, and screen capture of the Vulkan window fails (GDI: grey; ddagrab: black). The final check is a person playing.

### Measured performance (Milestone 1)
`.\scripts\perf.ps1` (window, vsync off, player sprinting through the densest forest, camera turning): 128 × 128 m terrain, 1172 trunks (one MultiMesh + one static body with 1172 cylinder shapes), directional shadows. RTX 4070: 1920×1080 p95 **1.70 ms**, p99 2.19 ms, ~1060 fps; 1280×720 p95 1.45 ms; 79 draw calls max. Isolated spikes of ~17 ms (one per run). Budget: p95 < 12 ms.

## 7. Terrain from a heightmap

- Mesh: build `ArrayMesh` directly from arrays (`Mesh.ArrayType.Vertex/Normal/TexUV/Index`, normals by central differences). `SurfaceTool` is 10–12× slower. *(verified)*
- Collision: `HeightMapShape3D { MapWidth, MapDepth, MapData = float[] }`, 1 unit per cell, centred on the origin.
- Measured cost (one-off): 257×257 → mesh ~10 ms, collision ~1 ms; 513×513 → ~37 ms and ~4 ms. *(verified)*
- The terrain data (heights, trees) is plain data shared with the simulation core, so both read exactly the same world.

## 8. Simulation clock

- The miasma steps at its own fixed rate, driven by an accumulator in `_PhysicsProcess` (an exact multiple of the 60 Hz tick), never by the variable `_Process` delta.
- It reads player positions on the physics tick and applies forces on the next one, so physics and simulation never disagree within a step.
- Measure the step with `Stopwatch` and expose it with `Performance.AddCustomMonitor("miasma/step_ms", …)`.

## 9. Drawing the grid

- Debug view (top-down, 256×256): one `ImageTexture` created once; per update fill a `byte[]`, `Image.SetData`, `ImageTexture.Update`. ~0.09 ms per update. *(verified)* Show it on a flat `QuadMesh` with a shader that maps the value to a colour ramp; use `RGB8` to pack density, flow and determination in one texture.
- Volumetric fog (Milestone 3): `Environment.volumetric_fog_enabled` + `FogVolume` with a `FogMaterial` whose `density_texture` is an `ImageTexture3D` (only the red channel is used). Keep it small (≤ 64×64×16; the docs advise against high detail), update every 2–4 frames from a double-buffered `byte[]` (`ImageTexture3D.Update`). Measured CPU cost: 64×64×16 ~0.15 ms, 128×128×32 ~1.3 ms per update. *(verified)* A 2D grid can use depth 1–4 and let `height_falloff` shape the vertical profile (to be checked visually in Milestone 3).

### Volumetric fog API (verified in the 4.8 docs and the C# API XML, 2026-12-21)

- **Forward+ only.** Visible only with `Environment.VolumetricFogEnabled`. Fog is computed in *froxels* (frustum voxels) up to `VolumetricFogLength` metres from the camera: shorter length = more detail.
- **Environment** (C#): `VolumetricFogEnabled`, `VolumetricFogDensity`, `VolumetricFogAlbedo`, `VolumetricFogEmission`, `VolumetricFogEmissionEnergy`, `VolumetricFogAnisotropy`, `VolumetricFogLength`, `VolumetricFogDetailSpread`, `VolumetricFogGIInject`, `VolumetricFogAmbientInject`, `VolumetricFogSkyAffect`, `VolumetricFogTemporalReprojectionEnabled`, `VolumetricFogTemporalReprojectionAmount`.
- **Froxel resolution:** project settings `rendering/environment/volumetric_fog/volume_size` (X/Y base, scaled by aspect ratio), `volume_depth` (slices), `use_filter` (blur before integration; off for detail). At run time: `RenderingServer.EnvironmentSetVolumetricFogVolumeSize(int size, int depth)` and `RenderingServer.EnvironmentSetVolumetricFogFilterActive(bool)`.
- **FogVolume:** `Size` (Vector3), `Shape` (`RenderingServer.FogVolumeShape`: Ellipsoid, Cone, Cylinder, Box, World), `Material`. Its density **adds** to the Environment's; negative densities subtract. `FogMaterial`: `Density`, `Albedo`, `Emission`, `HeightFalloff`, `EdgeFade`, `DensityTexture` (3D; docs advise ≤ 64×64×64).
- **Fog shaders** (`shader_type fog;`, function `fog()`, runs once per froxel inside the volume's AABB): inputs `WORLD_POSITION` (froxel cell in world space), `OBJECT_POSITION`, `UVW`, `SIZE`, `SDF` (vec3); outputs `DENSITY` (must be written; may be negative), `ALBEDO`, `EMISSION`; globals `TIME`. Uniform `sampler2D`s with `texture()` work (verified 2026-12-21, `game/shaders/miasma_fog.gdshader`).
- **Measured (2026-12-21, `experiments/fog-volume/REPORT.md`):** map-wide box, fog shader with 2D textures: GPU +0.07 ms (froxels 64/64) to +0.29 ms (128/128) at 1080p on an RTX 4070; no frame-to-frame flicker. Filling a 128×32×128 `ImageTexture3D` from C# costs ~5–7 ms per update: avoid. Temporal reprojection smears for ~1 s after a camera cut.
- **Known issues (docs):** thin fog flickers on camera movement (raise `volume_depth`, lower length, or a thicker volume with lower density); banding at high density; temporal reprojection ghosts moving volumes and lights; cost scales with screen size and fog material complexity.
- **GPU timing:** `RenderingServer.ViewportSetMeasureRenderTime(viewportRid, true)`, then `ViewportGetMeasuredRenderTimeGpu(rid)` / `...Cpu(rid)` in ms for the last frame (`GetViewport().GetViewportRid()`).

## Known pitfalls

| Symptom | Cause | Fix |
|---|---|---|
| Editor warning on a light: *A light's scale does not affect the visual size of the light* | Hand-written `Transform3D` with rounded rotation values (scale 0.99997) | `position` + `rotation_degrees`, or ≥ 8 significant digits. Caught by `check-scenes.ps1` and `SceneSanityTests` (2026-12-20) |
| A `--script` run never ends | Parse error or exception in `_init`, so `quit()` is never called | Always use a timeout; `quit()` on every path |
| `Nonexistent function 'get_configuration_warnings'` | Not exposed to scripts in 4.8 | Use `scripts/check-scenes.ps1` |
| Edits to `project.godot` disappear | The open editor saved its own copy of the project settings | Reload the project in the editor after external edits; better, close it |
| Physics behaves like GodotPhysics | `physics_engine` unset in projects created by hand | `3d/physics_engine="Jolt Physics"` (set) |
| Simulation slow in export builds | `src/` libraries not optimized in `ExportRelease` | `Optimize=true` in `src/Directory.Build.props` (set) |
| `dotnet build` fails: *SourceRoot.RevisionId … is not a valid commit hash* | SHA-256 git repository + SourceLink | SourceLink disabled in `Directory.Build.props` (see `docs/tech/git.md`) |
| Messages in Spanish | Editor language | `--language en` |
| `Parse Error: Expected '['` at line 1 of a `.tscn` | File saved with a UTF-8 BOM (Windows PowerShell 5.1 `Set-Content -Encoding utf8` adds one) | Write Godot files with the Write tool or `[IO.File]::WriteAllText` (UTF-8 without BOM). Caught by `check-scenes.ps1` (2026-12-20) |
| A test reads a speed of 3.83 instead of 4.5 m/s after `rig.Ticks(...)` | When `Ticks` returns, the driver has already sent a stop command and one braking tick ran | Read values inside the run with the `observe` callback |
| Movie Maker capture ignores `camera=N` after `--` | With `--write-movie` the user arguments did not reach `OS.GetCmdlineUserArgs()` | Pass options through an environment variable (`MIASMA_CAMERA`) |
| Camera ends under the terrain | A point under a surface (heightmap) touches nothing, so a sphere test says "free" | Also cast a ray down from 30 m above; the first world hit must be below the point |
| Test run fails at exit with thousands of *Leaked unsafe reference PhysicsRayQueryParameters3D* | A new query object created every frame | Create query objects once and reuse them |
| *WARNING: 2 ObjectDB instances were leaked at exit* (capture.ps1 then fails) | A Godot resource kept in a C# `static` field (a `ShaderMaterial` and its `Shader`) is never released | Clear the static field in `_ExitTree`, or keep resources in instance fields (2026-12-21) |
| Same warning only in Movie Maker: *Leaked instance: AudioStreamGenerator / AudioStreamGeneratorPlayback* (`--verbose`) | Movie Maker's audio driver keeps the generator's playback even after `Stop()` and disposing it; a normal run exits clean | Don't start generated audio when `Engine.GetWriteMoviePath()` is not empty (captures record no sound) (2026-12-21) |
| A short flash of light inside the volumetric fog is not seen | Temporal reprojection (0.9) blends each frame with the ones before | Draw what must be sharp as a mesh; lower `VolumetricFogTemporalReprojectionAmount` for a moment when the fog changes at once |
| *WARNING: [Physics interpolation] MultiMesh interpolation is being triggered from outside physics process*, and the instances lag | A `MultiMesh` moved every frame in `_Process` with physics interpolation on | `PhysicsInterpolationMode = Off` on its node, before giving it the `Multimesh` |
| In headless runs strokes and cursor positions make no sense | The headless viewport is tiny (about 64 px), and `--resolution` does not change it | Give every screen distance as a share of `GetViewport().GetVisibleRect().Size`, never in pixels |
| GdUnit4Net: *You must return a &lt;Task&gt; for an asynchronously specified method* | Expression-bodied test `public Task X() => Foo()` without `async` | `public async Task X() => await Foo()` |

### Working pitfalls (how not to waste Valentin's time)

| What went wrong (2026-12-20) | What to do instead |
|---|---|
| Asked Valentin to hover over a warning icon in the editor to read it | Run `.\scripts\check-scenes.ps1`: it prints the same warnings |
| Asked Valentin to open the project in the editor and press Play to check it loads | `--headless --quit-after` + `check-scenes.ps1` + `capture.ps1` and read the PNGs. Ask only for how it *feels* to play |
| Asked for permission to write the approved decisions in the vault, and tried to make another Claude session read the vault | The vault is an additional directory: read and write it directly (in `Juego/`, once Valentin agrees with the content) |
| Tried a GDScript probe without a timeout; Godot hung | Always a timeout; probes go in `experiments/` |
| Wrote transforms with 4 decimals | See the first row of *Known pitfalls* |

## Sources

- File format: https://docs.godotengine.org/en/4.8/engine_details/file_formats/tscn.html
- C#: https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html, https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_global_classes.html
- Physics: https://docs.godotengine.org/en/stable/tutorials/physics/using_jolt_physics.html, https://docs.godotengine.org/en/stable/classes/class_characterbody3d.html
- Fog: https://docs.godotengine.org/en/stable/tutorials/3d/volumetric_fog.html, https://docs.godotengine.org/en/stable/tutorials/shaders/shader_reference/fog_shader.html, https://docs.godotengine.org/en/stable/classes/class_fogvolume.html, https://docs.godotengine.org/en/stable/classes/class_imagetexture3d.html
- Export: https://docs.godotengine.org/en/stable/tutorials/export/exporting_projects.html
- Godot 4.6 release notes (Jolt default, `load_steps`): https://godotengine.org/releases/4.6/

## C# resources and the garbage collector (2026-12-22)
- **Symptom:** Godot dies with `FATAL: Condition "gchandle.is_released()" is true` at `mono_object_disposed_baseref`, from `GodotObject.Finalize`, while a scene is being freed or loaded.
- **Reading of it (hypothesis, no upstream report found):** a race between the finaliser thread and the main thread over a resource **with a C# script** (tuning, profiles) that is losing its last reference. More such resources per scene, more chances: it became repeatable when the companions' profiles were added.
- **What avoids it (verified):** the scene stays loaded in a static field (`Forest._keptLoaded`), so its resources are never freed. The same run that crashed at the same point twice then passed. 60 reloads with only the usual resources did not reproduce it.
- **Rule:** a scene with C# resources that is loaded more than once is kept loaded. Do not create and drop C# resources during play.
- Side effect: a warning about 2 leaked `ObjectDB` instances at exit.
- **A different one, when Godot closes:** `FATAL: Condition "csharp_lang && !csharp_lang->script_bindings.is_empty()"` with a list of *Leaked unsafe reference to object: CylinderShape3D*. Over a thousand resources made in C# (one shape per trunk) still had their C# reference when the engine shut down, in a run too short for the garbage collector to have passed. Fix: `using var shape = ...` when a resource is handed to a node: the node keeps it alive, the C# side lets go at once (`WorldBuilder`). After it, 1 crash in 14 short runs whose log was lost (cause unknown), then 12 clean; `test.ps1` now keeps the log of every crash (`%TEMP%\miasma-crash-*.log`).

## Engine wrappers and memory pauses (2026-12-22, risk G19)
- **Symptom:** every ~15 s one frame of 10-19 ms and a few slow ones after it. **Cause:** each `Dictionary`, `Array`, `StringName` or `Variant` holding a list or a string that C# receives or builds is an object with a finalizer, plus a weak reference in Godot's own table. At a few per frame they pile up by tens of thousands and the collector stops the game to go through them.
- **Measured** (`scripts/perf.ps1 -Memory`, class `MemoryWatch`: .NET events, types that fill the memory, objects waiting for the finalizer): 64 118 waiting before; 507 after disposing of them at once (`using`), but the pause stayed at 8.6 ms because the weak references remain; 446 and 2.8-4.1 ms after **not creating them**.
- **Rules for code that runs every frame:**
  - ask physics with `RayCast3D` / `ShapeCast3D` nodes (`TopLevel`, `Enabled = false`, `Force…Update()`), not `IntersectRay`, `IntersectShape` or `GetRestInfo`. `CastMotion` only returns a `float[]`: fine;
  - keep names and dictionary keys in `static readonly StringName` / `Variant`;
  - lists for shaders: `using Variant v = list;` and no more often than needed (60 Hz for the fog);
  - for the rare query, `using var hit = ...`. `Array<T>` is not `IDisposable`: cast it to `Godot.Collections.Array`.
