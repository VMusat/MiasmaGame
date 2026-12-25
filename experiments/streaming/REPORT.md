# Can the world be loaded in pieces without a slow frame? (2026-12-25)

**Yes.** `game/scenes/debug/StreamStage.tscn`: 384 × 384 m, 8 622 trees with branches and colliders, pieces of 64 m within 110 m, dropped beyond 150. The camera goes at 14 m/s, twice as fast as the player runs. 1080p, no vsync.

| Way | Median | p99 | Dearest frame | Over 8 ms |
|---|---|---|---|---|
| Everything at the start | 1.88 | 2.29 | not known * | not known * |
| A whole piece in one frame | 1.42 | 1.55 | 5.1 | 0 |
| **2 ms a frame at most** (52 s, there and back) | **1.44** | **1.66** | **2.5** | **0** |

Cost of a frame in ms without waiting for the screen (the dearer of processor and card). 524 works, the dearest 2.0 ms; never anything missing within 70 m; 159 MB at the end, 167 half way.

\* The measurer itself spoilt 9 frames of that run (see Known pitfalls in `docs/tech/world-streaming.md`), and it was not measured again: its median is already worse. The first two rows are runs of 18 s.

Real frame times: two of 16-18 ms in 29 128, both with nothing being loaded and nothing to do in the game; they also come with everything loaded.

**Not in it yet:** ruins, dressing, miasma, people. It is measured again in step 2 with all of it.
