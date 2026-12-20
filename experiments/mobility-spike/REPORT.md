# Mobility spike (risk G4): slopes, jump, step-up and ledge climbing on Godot 4.8 + Jolt

Spike for `docs/risks.md` G4, done on 2026-12-20 before Milestone 1. Throwaway Godot C# project in this folder;
the controller in `Character/` is written to be copied into `game/`.

| | |
|---|---|
| Engine | Godot 4.8.stable.mono (`$env:GODOT`), `Godot.NET.Sdk/4.8.0`, `net10.0` |
| Physics | Jolt (`3d/physics_engine="Jolt Physics"`), 60 Hz, `physics_interpolation=true` |
| Character | `CharacterBody3D`, capsule 1.8 m high, 0.35 m radius, origin at the feet |
| Result | **38/38 headless tests pass**, deterministic, 0 bytes allocated per tick, ~20–25 µs per tick (Debug) |

## How to run

| Task | Command (from this folder) | Notes |
|---|---|---|
| Tests (headless) | `.\run-tests.ps1` | Builds, imports on first run, runs `res://Runner/TestRunner.tscn` with `--headless --fixed-fps 60`. Exit 0 = pass, 1 = fail. ~2 s total |
| One test / group | `.\run-tests.ps1 -Filter Ledge` | Substring of `Class.Method`. No match → exit 1 ("No tests found") |
| Captures | `.\capture.ps1` or `.\capture.ps1 -Routes step40,ledge130 -Keep 6` | Movie Maker with a window, 30 fps, keeps every Nth frame in `captures/<route>/` (git-ignored) |
| Play it | open the project in the editor and run (`res://Demo/Play.tscn`, main scene) | WASD, Space, mouse look, Esc frees the mouse. Every lane of the course side by side |

`--fixed-fps 60` makes headless runs go as fast as possible with exactly one 1/60 s physics tick per frame
(verified: 4.5 m/s moves exactly 0.075 m per tick). 240 ticks take ~25 ms.

## Approach chosen

One `CharacterBody3D` (`MobilityCharacter`) using `move_and_slide`, plus three small allocation-free helpers.
Per physics tick:

1. **Locomotion**: acceleration towards the commanded direction, gravity, jump with coyote time and buffer.
   Jump speed is `sqrt(2·g·h) − g·dt/2` so the discrete apex matches `JumpHeight` (without the half-step it overshot 1.2 m by 5 cm).
2. **Step-up** (`StepUpSolver`, before moving, only when physically on the floor and not jumping): sweeps of the
   body's own capsule with `PhysicsServer3D.BodyTestMotion`:
   forward (hit something steeper than `floor_max_angle`?) → up by `MaxStepHeight` (headroom) →
   forward at the raised height by `max(remainder, MinForward)` (must be completely free) → down (must land) →
   **ray down just past the step edge** to measure the true step height and slope. Then the body is placed on the
   step and `move_and_slide` only moves the rest of the tick's distance, so speed is kept.
3. `move_and_slide` with `floor_snap_length = MaxStepHeight + 0.05`.
4. **Step-down / edge roll** ("ground stick"): if the body was grounded, is not jumping, lost the floor, and a ray
   from its centre finds walkable ground within one step height, it stays *logically grounded* and is pushed down at
   `StepDownSpeed` in the same tick (second `move_and_slide`, vertical only).
5. **Ledge climb** (`LedgeClimber`, after moving): **only while airborne after a jump** (design decision 2026-12-20;
   walking into a ledge never climbs), if the body touches a wall (`IsOnWall`) and the command points into it (≤ 50°):
   ray down just past the wall face within `[MinLedgeHeight, MaxLedgeHeight]` measured from **the floor last stood on**
   → walkable top? → three capsule sweeps check the whole path (up beside the wall, forward over the edge with the full
   1.8 m capsule, down onto the top). If all pass, the body is moved along that path by interpolation
   (60 % of `ClimbDuration` up, 40 % forward, smoothstep), with no collision during the 0.5 s.
6. **Visual smoothing**: step-ups and snapped drops add an offset to `SmoothedVisual` (the mesh / camera pivot) that
   decays exponentially (`StepSmoothingRate` 14/s). The body itself moves instantly; only the visual is eased.

### Why this approach

- It is the technique used by every working Godot 4 community controller (sweeps with `body_test_motion`), and it is
  engine-agnostic: no separation-ray shapes (reported broken on Jolt) and no extra colliders.
- Godot 4.8 has no built-in step-up; `move_and_slide` treats a step as a wall (`docs/tech/godot-4.8.md` §6).
- The extra checks found in this spike are what make it robust with a **capsule** (see pitfalls): the ray for the
  real step top, the minimum forward distance, and the ground stick on the way down.

### Alternatives considered

| Alternative | Why not (now) |
|---|---|
| Cylinder collider (flat bottom), as the forum script recommends | Simplifies step detection, but a cylinder "stands" on its rim over edges and catches on small bumps. The capsule works with the fixes below; switching is possible because the helpers read the radius from either shape |
| Separation ray shape under the capsule | Reported unreliable on Godot Physics and not working on Jolt (Godot-Stair-Step-Demo notes) |
| Splitting horizontal and vertical `move_and_slide` every tick (dresswithpockets) | Doubles the cost of every tick; not needed: our step-up runs before the move and the fall-through it fixes did not happen in our tests |
| Only Godot's floor snap for going down | Fails with a capsule: on a step corner the contact normal tilts past 45°, Godot stops treating it as floor and the snap is skipped. The character flew down the whole staircase in one ballistic arc (measured: airborne from tick 31 to 55) |
| Physics-driven climbing (forces, hanging state) | Much more complex; a scripted interpolation is enough for a provisional animation and is what the design asked for |

## Recommended parameters

All are `[Export]` on `MobilityCharacter` (groups Parts, Locomotion, Jump, Step Up, Ledge Climb, Input, Diagnostics).

| Parameter | Value | Note |
|---|---|---|
| `MoveSpeed` | 4.5 m/s | Ground acceleration 30, deceleration 40, air 10 m/s² (was 8; more air control, 2026-12-20) |
| `Gravity` | 15 m/s² | Own value, not the project default 9.8 (snappier). Feel to be tuned |
| `JumpHeight` | 1.2 m | Was 1.0; raised 2026-12-20 ("a bit more impulse"). Apex within ±4 cm of the setting |
| `TurnRate` | 12 /s | The visual (not the body) turns towards the movement direction; faces the wall while climbing |
| `CoyoteTime` / `JumpBufferTime` | 0.1 s / 0.1 s | |
| `floor_max_angle` | 45° (Godot default) | 45° is walkable (Godot adds a 0.01 rad tolerance); 55° is not |
| `MaxStepHeight` | 0.42 m | 0.40 passes, 0.50 does not |
| `StepMinForward` | 0.15 m | Raised to `r·(1 − sin(floor_max_angle)) + 0.03` if larger, so the capsule ends on a walkable contact |
| `StepDownSpeed` | 6 m/s | Edge roll when walking down |
| `floor_snap_length` | `MaxStepHeight + 0.05` (set in `_Ready` when `SnapDownSteps`) | |
| `MinLedgeHeight` / `MaxLedgeHeight` | 0.6 m / 1.9 m | Measured from the floor the jump started on: 1.8 m is reached with a jump, 2.0 m is not (was 1.55 m, raised 2026-12-20 for more reach) |
| `ClimbDuration` / `ClimbUpFraction` | 0.5 s / 0.6 | |
| `safe_margin` | 0.001 (default) | Used as the sweep margin |

## Test results

Latest: `[TestRunner] 49 passed, 0 failed, 49 total`, after adding the oblique step approaches (see Known pitfalls).
Before that: `.\run-tests.ps1` → `[TestRunner] 42 passed, 0 failed, 42 total (1397 ms)`, exit 0 (2026-12-20, after the design
changes: climb only after a jump, jump 1.2 m, reach 1.9 m, facing; ledge tests now check that walking never climbs,
that 1.3–1.8 m are climbed with a running or standing jump and that 2.0 m is not). The original run had 38 tests. The character is
driven by `CharacterCommand` values set every tick by a `ScriptedDriver` node (no keyboard), on a course built from code
(`Course/TestCourse.cs`), one lane per test, at a fixed 60 Hz tick.

| Area | Test | Checks | Result |
|---|---|---|---|
| Slopes | `Slope20/35/45_WalksUp` | Reaches the 2 m platform | pass |
| | `Slope55_IsNotClimbable` | Highest point < 0.35 m, no step or climb | pass |
| | `Slope20/35/45_WalksDownWithoutLeavingGround` | 0 airborne ticks, no upward bounce (> 0.05 m/s) | pass |
| Steps | `Step20/30/40_StepsUp` | Ends at the step height ±1 cm, exactly 1 step-up, no climb | pass |
| | `Step40_StepsUpWhenApproachingDiagonally` | 27° off the normal | pass |
| | `Step50_BlocksAndDoesNotJitter` | Stays at 0 m; Y and Z range < 2 mm while pushing for 1 s | pass |
| | `Step50_CanBeJumpedOnto` | Jump lands on top, no climb | pass |
| | `Step30_UnderLowCeiling_IsNotStepped` | 1.6 m headroom: no step | pass |
| | `Step40_StandingOnEdge_DoesNotJitter` | Released right after stepping: Y range < 1 mm, drift < 1 cm over 2 s, on floor | pass |
| | `NoStepUpWhileAirborne` | Walk off 1 m onto a 0.4 m step face: no step-up started in the air | pass |
| Stairs | `Stairs_WalksUpAtSteadyPace` | 8 × 0.2/0.3 m stairs: 8 step-ups, top reached at tick 62 (flat estimate 67) | pass |
| | `Stairs_WalksDownStayingGrounded` | 0 ticks not grounded | pass |
| | `TrimeshStairs_UpAndDown` | Same stairs as one `ConcavePolygonShape3D` (like an imported mesh) | pass |
| Terrain | `HeightmapHill_UpAndDownStayingGrounded` | Bumpy `HeightMapShape3D` (~14° + bumps): 0 airborne ticks up and down, no climbs | pass |
| Jump | `Jump_ReachesConfiguredHeight` | Apex 1.2 m ±4 cm | pass |
| Ledges | `Ledge100/130/150_ClimbsWhenWalking` | Ends on top ±1 cm, 1 climb, on floor | pass |
| | `Ledge130/150_ClimbsWhenJumping` | Jump 1 m before the wall | pass |
| | `Ledge180_NotClimbedWalking/Jumping` | No climb, highest point ≤ jump height | pass |
| | `LowCeiling_NotClimbedWalking/Jumping` | 1.3 m ledge with 1.0 m headroom: no climb | pass |
| | `Wall_NotClimbedWalking/Jumping` | 4 m smooth wall: no climb, no wall-walking | pass |
| Walls | `VCorner_NoJitterAndCanLeave` | 60° V: Y range < 2 mm, Z range < 5 mm while pushing; walks back > 3 m in 1 s | pass |
| | `Wall_SlidesAlongWhenWalkingDiagonally` | Slides > 2.5 m along the wall in 1 s | pass |
| Engineering | `Deterministic_SameInputsSameResult` | Two runs bit-identical; also identical across 3 separate processes (`2.7145011 0.00090986537 13.665091`) | pass |
| | `NoAllocationsPerTick` | `GC.GetAllocatedBytesForCurrentThread` around the tick: **0 bytes** over 181 ticks | pass |
| | `Cost_ComparedWithPlainMoveAndSlide`, `Ledge_ClimbCost` | Prints cost (below) | pass |

### Measured cost (Debug build, as the editor runs it; one character)

| Run | Average per tick | Max per tick |
|---|---|---|
| Stairs, full controller | 22–25 µs | 38–111 µs (spikes on first ticks / JIT) |
| Stairs, step-up and ledge disabled (plain `move_and_slide`) | 23 µs | — |
| Ledge climb run | 17–19 µs | 51–68 µs |

The extra logic costs ~1–2 µs per tick on average: the sweeps run only when something is in the way. `move_and_slide`
itself dominates. One character is ~0.15 % of a 16.7 ms frame.

### Visual review (Movie Maker, `captures/`)

Routes `step40`, `step50`, `steps` (0.2–0.5 side by side), `stairs-up`, `stairs-down`, `ledge130`, `ledge150-jump`,
`ledge180`, `lowceiling`, `slopes` (20/35/45/55), `vcorner`. Contact sheets `captures/sheet-<route>.png` were reviewed:
steps of 0.2–0.4 are climbed and 0.5 is not; the 55° capsule stays at the foot of the ramp; stairs up and down
follow the treads; ledges of 1.3 (walking) and 1.5 (jumping) are climbed with a smooth up-then-over motion; the 1.8 m
ledge, the low-ceiling ledge and the wall are not; the V corner is entered and left cleanly. The visual offset after a
step is visible as the capsule sinking slightly into the step and rising over ~0.2 s.

## Limitations

- **Climb ignores collisions while it plays** (0.5 s). The path is checked when it starts; a moving obstacle could
  intrude. Fine for static terrain; revisit with moving platforms or creatures in the way.
- **Walking down stairs is slightly uneven**: rolling over each edge drops 1.5–9 cm per tick. Only step-ups and snapped
  drops feed the visual smoothing. If the camera bobs on stairs, smooth the camera's height in general.
- **Stairs are climbed ~10 % faster than flat walking**: `MinForward` (0.15 m) is longer than one tick of motion
  (0.075 m) and the excess is not paid back.
- The visual turns to face the movement direction (`TurnRate`, test `Facing_TurnsTowardsMovement`); no animation
  states yet; the climb is a position interpolation only.
- **Ledges must be touched to be found** (`IsOnWall`). A grab does not reach out to a ledge the capsule is not touching,
  and thin walls (< 0.15 m deep) are not climbable (the ray misses their top).
- **Ledge height is measured from the floor the jump started on**, so reach is set by `MaxLedgeHeight` (1.9 m), not by
  how high the jump actually got. Since climbing needs a jump, this is the jump's reach.
- Not tested: moving platforms, rigid bodies to push, physics rates other than 60 Hz, several characters touching
  each other, very steep or overhanging terrain, ceilings that slope.
- Jumping into a 0.42–0.6 m obstacle is the only way up it (no step, no walk-climb).

## Known pitfalls

| Symptom | Cause | Fix |
|---|---|---|
| Character flies down a staircase in one arc instead of following the treads | Capsule on a step corner: contact normal > `floor_max_angle`, so Godot drops "on floor" and skips floor snap (only applied when the contact counts as floor) | Ground stick: ray under the centre; if ground within one step, stay grounded and push down in the same tick (`MobilityCharacter.GroundWithinStepBelow`) |
| Walking into a step at a shallow angle (≤ 30° to its face): the character does not get up, retries every few ticks (up to 11 step-ups) and **the model is drawn up to 36 cm below the floor** (found by Valentin in play, 2026-12-20) | `MinForward` was measured along the walk direction, so at 10–30° it moved only a few cm *into* the step: the capsule rested on the corner and dropped back. Each step-up also lowers the visual for smoothing, and the drop back was not notified, so the visual offset piled up below the floor | Measure `MinForward` along the wall's inward normal (`StepUpSolver` step 3). Tests `Step40_Oblique10…45`, `Step20_Oblique10/20`: one step-up, ends on top, model never below the floor. A "land exactly on the top" check is wrong: a normal landing is 3–6 cm low (round bottom on the edge) and settles while walking |
| Step-up "succeeds" on a 0.5 m step with `MaxStepHeight` 0.42 | The raised capsule lands on the step's *corner*; the sweep says ~0.40 m with a ~45° normal | Validate with a ray just past the edge: true top height and normal. A ray that starts inside the block does not hit it (`HitFromInside=false`, `HitBackFaces=false`), so taller blocks are rejected |
| After stepping up, the body falls back down the next tick | Only Y was changed: the capsule's round bottom sits on the edge with a > 45° contact | Move onto the step by at least `r·(1 − sin(max angle))` + 3 cm, keep that forward offset |
| Speed drops to zero at every stair | The previous tick's `move_and_slide` killed the velocity against the riser | Step-up runs *before* `move_and_slide` with the commanded motion, and the move after it uses only the remaining fraction |
| Jump apex 5 cm too high | Explicit integration: the first tick moves with the full take-off speed | Take-off speed `sqrt(2gh) − g·dt/2` |
| `WARNING: Jolt Physics job system exceeded the maximum number of jobs ... Waiting for jobs to become available` | Seen once in ~10 headless test runs that create and free many bodies at `--fixed-fps` speed. Comes from Godot's `jolt_job_system.cpp`; it waits and continues; results were unaffected | Ignore in tests; report upstream if it appears in the game |
| `GetSlideCollision(i)` in the hot path | Returns a new `KinematicCollision3D` wrapper each call (allocates) | Use `IsOnWall()`, `GetWallNormal()`, `GetFloorNormal()`; we never call `GetSlideCollision` |
| `IntersectRay` / `IntersectShape` in the hot path | Return `Godot.Collections.Dictionary` / arrays (allocate) | One child `RayCast3D` (top level, disabled, `ForceRaycastUpdate`) and reused `PhysicsTestMotionParameters3D` / `Result3D` (`MotionProbe`) |
| Signals for "stepped" would allocate | `EmitSignal` takes a `Variant[]` | C# `event Action<float> Stepped` |
| Tests walked off the end of 3 m test blocks and "failed" | Test geometry, not the controller | Blocks are 12 m deep; tests stop before the far edge |

## What to copy into `game/` (Milestone 1)

- `Character/CharacterCommand.cs`, `MotionProbe.cs`, `StepUpSolver.cs`, `LedgeClimber.cs`, `MobilityCharacter.cs`
  (namespace `MiasmaGame.Characters`) and `Character/Character.tscn` (capsule, `Visual` node).
- The test approach: `Tests/MobilityRig.cs` + `Course/TestCourse.cs` port to GdUnit4Net tests in `game/tests/`, or the
  small runner here. Note GdUnit4Net's `ISceneRunner.SimulateFrames` would need the same fixed tick (`--fixed-fps 60`
  in `godot.runsettings`), which has not been tried.
- Physics layers: character on layer 2 (`characters`), mask 1 (`world`); `WorldMask` for the rays.
- The camera should follow `SmoothedVisual`, not the body (done in `Demo/FollowCamera.cs`).

## What still has to be checked by playing (feel)

- Speed, acceleration, gravity 15 and jump 1.2 m: do they feel right in third person?
- Decided by Valentin after playing (2026-12-20): 0.42–0.6 m ledges are only jumped (kept); ledges are climbed only
  after a jump; a bit more jump impulse and reach (1.2 m jump, ledges up to 1.9 m); the character faces where it moves.
- The 0.5 s climb: too slow or too fast? Does the up-then-over path read well with a real model?
- Step smoothing rate (14/s) and the slight unevenness going down stairs, with the real camera.
- Whether stairs ~10 % faster than flat is noticeable.

Try it: run `res://Demo/Play.tscn` in the editor (the course lanes are side by side; start is in front of the 0.4 m step).

## Sources

- `PhysicsTestMotionParameters3D` (4.8): https://docs.godotengine.org/en/4.8/classes/class_physicstestmotionparameters3d.html
- `PhysicsServer3D.body_test_motion`: https://docs.godotengine.org/en/stable/classes/class_physicsserver3d.html
- `CharacterBody3D` (floor snap, floor max angle, wall normal): https://docs.godotengine.org/en/stable/classes/class_characterbody3d.html
- `RayCast3D` (`force_raycast_update`, `hit_from_inside`): https://docs.godotengine.org/en/stable/classes/class_raycast3d.html
- Using Jolt Physics (margins, settings, limitations): https://docs.godotengine.org/en/stable/tutorials/physics/using_jolt_physics.html
- Stair stepping with sweeps on Jolt (forward/up/forward/down, step-down, camera smoothing): https://dresswithpockets.github.io/2025/03/19/godot-stair-stepping.html
- C# stair-stepping base class (BodyTestMotion phases, low margins): https://gist.github.com/Andicraft/004cdff7d79947d946887859bac50382
- Godot-Stair-Step-Demo (separation rays broken on Jolt; repository returned 404 on 2026-12-20, cited from search summaries): https://github.com/JheKWall/Godot-Stair-Step-Demo
- Forum script, capsules vs cylinders for stepping: https://forum.godotengine.org/t/a-stair-climb-up-climb-down-script-you-can-throw-on-your-characterbody3d-for-cylinder-or-box-colliders-that-works-really-well/138277
- Jolt job system warning source: `modules/jolt_physics/spaces/jolt_job_system.cpp` in the Godot repository
