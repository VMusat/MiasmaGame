# Levels: data, workshop and scoring

A level is a JSON file in `levels/` (`LevelData`, core). The land, the solids, the miasma, the winds and the determination are
data, so a level is simulated, scored and drawn as a map before it exists in 3D.

**Levels that are played have a scene, `game/scenes/levels/<id>.tscn`, and the scene is the original** (river, lung, eye). Edit its
pieces in Godot (see `godot-tool-scripts.md`), then `.\scripts\levels.ps1 -Export` writes the JSON and scores it. `LevelTests` fails
if they differ. The other three (vale, ford, gorge) only have a file; `LEVELS_DO=import` in `LevelFiles.tscn` makes their scene.

## Workflow
- `.\scripts\levels.ps1` (all six in under a minute), `-Levels ford,eye`, `-Trips 0` for maps only. Maps: `captures/levels/<id>.png`
  (big map plus 8 moments of the cycle). Exit code 1 if a level breaks a rule.
- `LevelFilesTests` checks the fair window and the refuges of every file in the normal test run.

## In the game
- `Forest.tscn` is where any level is played: `LevelId`, `MIASMA_LEVEL=lung` (scripts) or **F10** (next level). Empty = the test forest, left as it was.
- `LevelRun` = objective, errand, whoever waits, arrival and result. `LevelDressing` = looks only. `WindSigns` = leaves, branches and whistle, 2 s ahead of the wind. F3 has a fifth map: wind, springs and sinks. With a stalker about, F3 starts with what it perceives.
- `StalkerPiece` puts a two-headed dog in a level (docs/tech/stalkers.md). `clearing` is the test clearing for them, not a level to beat.
- `scripts/playsim.ps1 -Scene LevelSim -Level lung`: 12 simulated games in the whole game (about 40 s). `PLAY_LOGS=1` lets it use logs. Film one: `MIASMA_LEVEL=lung PLAY_NOW=1 PLAY_STAY=1`, `film.ps1 -Scene LevelSim`. Fixed views: `LevelStage`. Frame times: `perf.ps1 -Level lung -Seconds 15`.

### Map against game (2026-12-22, after the levels were made harder; 60 games, 4 per cell)
Share that arrives without being assimilated once (map / game):

| | patient (reads, knows the cycle) | cutter (reads) | newcomer | slasher (cuts blindly) | hurried |
|---|---|---|---|---|---|
| River | 100 / 100 % | 75 / 75 % | 25 / 50 % | 88 / 50 % | 25 / 50 % |
| Lung | 100 / 100 % | 88 / 100 % | 38 / 50 % | 25 / 50 % | 0 / 0 % |
| Eye | 88 / 100 % | 75 / 100 % | 0 / 0 % | 12 / 50 % | 50 / 75 % |

Those who read: 23 of 24. Those who only see the present: 13 of 36. Before the change the patient, cutter and hurried arrived in 36 of 36 (the other two were not tried). Small samples.

## Pieces
| Piece | Use | Notes |
|---|---|---|
| `LandForm` | hollows, beds, ridges, knolls | painted in order; height ÷ slope over 1 is a cliff nobody walks |
| `TreeStand` | density of trees | |
| `RockBlock` | solid block | top is walkable; climbed up to 1.9 m |
| `RuinWall` | broken masonry | holds miasma, breaks wind (`Sheltered` winds only), splits the map; falls the same way every time |
| `RuinSteps` | way up to a tower or wall | walked by everybody, companions included |
| `FallenLog` | bridge | from the ground it is only climbed if its underside is within a step: put an abutment at each end otherwise |
| `Refuge` | compulsory stop, in order | `Lookout = true`: optional high place; the workshop measures how much danger is seen from it |
| Springs, sinks, winds, `Determined` | see `MiasmaSource`, `WindNode`, `DeterminationMap` | |

## Rules (measured)
- **Fair window (G10):** per compulsory stretch, at least 3 s per cycle to set out, never over 45 s of waiting, walking, ≤ 10 % dissolution, last of the group 1.5 s behind.
- **Refuges:** three people waiting a whole cycle dissolve ≤ 4 %.
- **One must read (Valentin, 2026-12-22):** of those who only see the present (newcomer, hurried, careless) at most 25 % get through; cutting blindly may work, but costs at least 45 of aspect.
- **One must use the land:** with no walls, rocks, steps, logs, cairns or lanterns, at most 35 % of those who read get through.
- **At least two ways** that work (≥ 60 % success) and use their own means; none best at everything; ≤ 45 % of the time waiting; the patient player succeeds ≥ 85 %.

## How a level forces one to read and to take shelter
- **False calm:** two (or three) short waves from the same crack, unevenly apart (`Share`, `Phase`). One calm is long enough to cross, the others are not, and they look the same. `Share` ≈ 0.16-0.24, second wave a quarter to a third of a cycle later.
- **Each stretch opens after the last:** next band about a third of a cycle later, so nobody goes straight through.
- **Cracks under the shelters**, held shut by the cairn or lantern: without them there is nowhere to stand. Their sink keeps the shelter dry.
- **`Pace`** (1.9-2 in these levels; the test forest stays at 1) speeds up flow, wind, springs and how soon a Cut closes, all at once.
- Deadlier miasma alone did not make them harder: 62-100 % still got through without reading. The rhythm did.

## Lessons
- What makes a good level is miasma in **waves with bare ground between them**: a pulsing spring, something that moves it, and a sink. A steady pool has no windows; too much mass closes them all.
- Springs and sinks at the same place in opposite phase make a hollow breathe; a ring of them, each a sixth of a cycle later, makes a wheel with gaps.
- A current that is too fast leaves the river always open; at 4-4.5 m/s the wave lingers at the ford.
- A refuge in the way of a wave needs height **and** something in front of it (a breakwater), plus a little determination.

## Limits
- The five simulated players see at most 8 s ahead (Read) or know the cycle by heart; they never misjudge a jump. Marks compare levels with each other; they do not say whether one is fun.
- Results depend on the random moment of arrival: with 8 trips, differences under about 0.4 points mean nothing.

## Regions (Milestone 8)
- A region is a wood with levels set in it. `game/scenes/regions/twisted_wood.tscn` is the original (`RegionScene`; pieces: `PassPiece`, `CliffPiece`, `RegionPlacePiece`, and those of the levels for the wood). `scripts/levels.ps1 -Export` writes `levels/regions/*.json`; `-Region` draws the map to `captures/levels/twisted_wood.png`.
- `RegionLand` builds one world: each pass is copied cell by cell, in whole metres, and is never changed by the region. The wood's ground meets its edges over 12 m, outside. Passes need 12 m between them.
- **Cliffs** (`CliffPiece`) are painted last and right up to the passes. Without them one could walk round every pass; `RegionTests.ThereIsNoWayRoundThePasses` watches over it. They also close the sides where the miasma reaches the edge of its grid.
- The miasma of a pass runs on the level's own world, in its own coordinates: moved far from 0,0 floats lose decimals, so a grid cut out of the region is only nearly equal (0.04 mm after 400 steps).
