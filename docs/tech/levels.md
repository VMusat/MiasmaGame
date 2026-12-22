# Levels: data, workshop and scoring

A level is a JSON file in `levels/` (`LevelData`, core). The land, the solids, the miasma, the winds and the determination are
data, so a level is simulated, scored and drawn as a map before it exists in 3D.

## Workflow
- `.\scripts\levels.ps1` (all six in under a minute), `-Levels ford,eye`, `-Trips 0` for maps only. Maps: `captures/levels/<id>.png`
  (big map plus 8 moments of the cycle). Exit code 1 if a level breaks a rule.
- `LevelFilesTests` checks the fair window and the refuges of every file in the normal test run.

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
- **At least two ways** that work (≥ 60 % success) and use their own means; none best at everything; ≤ 35 % of the time waiting; the patient player always succeeds.

## Lessons
- What makes a good level is miasma in **waves with bare ground between them**: a pulsing spring, something that moves it, and a sink. A steady pool has no windows; too much mass closes them all.
- Springs and sinks at the same place in opposite phase make a hollow breathe; a ring of them, each a sixth of a cycle later, makes a wheel with gaps.
- A current that is too fast leaves the river always open; at 4-4.5 m/s the wave lingers at the ford.
- A refuge in the way of a wave needs height **and** something in front of it (a breakwater), plus a little determination.

## Limits
- The five simulated players see at most 8 s ahead (Read) or know the cycle by heart; they never misjudge a jump. Marks compare levels with each other; they do not say whether one is fun.
- Results depend on the random moment of arrival: with 8 trips, differences under about 0.4 points mean nothing.
