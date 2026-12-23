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

# The rules on top (step 2, 2026-12-23)

`-- people` (somebody who stays 2.4 m from a still edge, one tongue), `-- linger` (somebody who hangs about 2 m from the edge wherever it goes, 6 min per case), `-- why` (what stops tongues in each level).

- With the first numbers one tongue dissolved 90 %: a wave. Now the pull eases off by how thick the miasma already is **where the prey stands**; measured along the whole tongue it saw the pocket itself and fell short in 3 of 20.
- Forest, River and Eye, 31 still edges: it reached them all 1.4-2 s after the warning, median 12-41 % dissolved, worst 62 %.
- Hanging about the edge: 1.8 (Lung), 3.2 (River) and 3.3 (Eye) lunges a minute at eagerness 1; leaving at the warning, 1.2-1.3. Ends in 6 minutes without tongues / with: Lung 54 / 59, River 10 / 11, Eye 3 / 3. The levels' own tide is what kills.
- **Whole games in the Lung (20 with, 20 without): identical, not one tongue.** Those players wait in refuges, so they say nothing about how tongues feel; only that care is never punished.

## Pitfall
"No tongue ever came" looked like a level that was too fast, then like a bug. It was the test: the lingerer started in the entrance's refuge, by an edge it was protected from. Zero events is a question about the test before it is a result.
