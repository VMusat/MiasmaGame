# Can the simulated miasma reach out in a thin tongue?

**Milestone 7, step 0 · 2026-12-23 · Answer: yes, with `MiasmaSimulation.Draw`.**

## Method
`dotnet run -c Release --project experiments/tongues` (10 s). In River, Lung and Eye, at the game's pace (`TimeRate` 0.35), 22-24 edges per level with 7 m of clear ground ahead. The force follows a head that advances at 5.5 m/s for 4 s, then draws back for 1.5 s. Everything is measured **as the difference with a twin simulation without the tongue**.

## Results
| Level | Wind | Reach (median) | Time | Thickness | Width | Left after 3 s |
|---|---|---|---|---|---|---|
| Eye | 12 m/s | 6.0 m | 2.3 s | 1.4 m | 1.5 m | 0.15 m |
| Lung | 12 m/s | 8.0 m | 2.6 s | 1.2 m | 3.0 m | 0.05 m |
| River | 12 m/s | 7.0 m | 2.5 s | 1.0 m | 2.5 m | 0.29 m |

- With 6 m/s it falls short (4.5 m in River); with 20 m/s it is a wall 2 m tall. **12 m/s chosen.**
- Mass error under 0.0004 m³: moving, not creating.
- The worst cases reach 0.5-3 m: thin pockets with nothing to give. It is right that they do not.

## Pitfall
The first version measured plain thickness and reported tongues 10 m wide: it was the level's own tide coming in. **In these levels nothing can be measured without a twin that does not get the force.**
