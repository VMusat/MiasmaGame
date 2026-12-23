# Stalkers: how the two-headed dog works

**Since:** Milestone 7 · Body and gaits: [quadruped-animation.md](quadruped-animation.md).

## Parts
| Where | What |
|---|---|
| `World/SightLines` | Lines of sight over the level's data (trunks, rocks, ramps, logs, ground). A game test checks it against Godot's rays |
| `Simulation/Stalkers/StalkerSenses` | How much of somebody is exposed (three points of the body, solid things, fog), cones, how clear a sound is |
| `StalkerMind` | Suspicion per person, alarm by ear, where each head looks, mood: Patrol, Wary, Sure, Search |
| `StalkerPatrol` | Next place of its rounds: determined places draw it more, not where it has just been |
| `StalkerWalk` | Path (`CompanionPathfinder`, wider map, no logs, miasma ignored) and steering: it moves the way it faces, and turns worse the faster it goes |
| `StalkerHunt` | Sure of somebody: Announce, Chase, Gather (the warning), Leap, Recover, Below |
| `PreyChoice` | Whom it goes for: the most alone; near and noisy count less; it keeps the one it has |
| `Stalker` | All of it together, no engine: tests add up its velocity |
| Game: `StalkerBody`, `StalkerPack`, `StalkerView` | Moves the body; tells it who is about and what sounds there are; draws what it perceives (F3). F12 brings one, at least 15 m away |

All numbers: `StalkerTuning`. Reach of each sound: constants of `StalkerPack`.

## Rules worth knowing
- Heads turn in the mind, not in the rig: sight is decided at the physics rate and always repeats; the rig only follows.
- A sound never makes it sure of anybody: it gives a direction with an error, and enough of it makes it go and look.
- Once sure, only time out of sight (`LosesAfter`) makes it doubt.
- Out of the fog's reach means thin fog: about 1.3 m of it hide a little over half of what is behind.

- Once it has growled it leaps, unless they get up on something or behind it. A warning that means nothing teaches one to ignore it.
- The leap goes to where the prey was going to be when it took off, lasts at least `LeapsFor`, and only bites where it lands. That is what makes it possible to dodge.
- On the hunt the free head goes to whoever else shows at the corner of its eye: that is how it finds who is alone.
- All the time under somebody raised counts towards leaving them (`WaitsBelow`), also while it does not see them.
- Companions: `CompanionBrain.Alarmed` (close to the player) and `Fleeing` (the timid). Go there wins over both. They do not dodge.
- When the player comes back after the end, dogs go back too, never within 15 m.

## Checking
- `HuntGame` (test project): the hunt without the engine, against simulated people with the player's speeds, breath and 0.28 s of reflexes. 20 games take half a second. `StalkerHuntTests` prints a GAMES line per style: read them after touching any number.
- `test.ps1 --filter "FullyQualifiedName~StalkerTests"` (core and game, 15 s).
- Film: `$env:MIASMA_LEVEL='clearing'; .\scripts\film.ps1 -Scene StalkerStage -Seconds 68 -Tiles 5x7`. `STALKER_SCENES="2,3"` plays only those (5 to 8 are the hunt, 66 s); prints every change of mood.
- After changing `clearing.tscn`: `levels.ps1 -Levels clearing -Trips 0 -Export`.

## Known pitfalls
- Biting all along the flight, or leaps under half a second, make dodging useless whatever the other numbers are. Print the distance from mouth to prey step by step before turning knobs.
- Who runs away needs the dog on their heels before the leap (`From`): braking to a fixed distance leaves it short for ever.
- In game tests count time with `Engine.GetPhysicsFrames()`: a simulated frame is not a physics step.
- A look costs 3 lines of sight; going over every trunk of the test forest took 0.5 ms. The trunks are in squares of 6 m.
- Actors that stop at every corner make no running noise: to film hearing, make them run in circles.
