# Aiming strokes at the visible miasma (risk S9) — 2026-12-22

Question: a player in front of a wall of miasma draws a stroke across its **middle**. Where should the Cut land?

## How it was tried
- `dotnet run -c Release --project experiments/stroke-aim` (39 s): 240 situations on the real map, the player outside the
  miasma and 3–14 m from a wall (8 m on average), camera 4 m behind at 1.75 m. Pure C#, no Godot.
- "Opens the way": 80 % of a 2 m wide path, from the wall's front to 6 m in, under 0.15 m of miasma 2 s after.
- `res://scenes/debug/CutStage.tscn` films a forward Cut from the game's camera (`CUT_STAGE`, `CUT_HALF`, `CUT_SPEED`).
- Trunks are ignored (a ray goes through them). The horizontal stroke is measured with the same forward path, which it
  is not meant to open: its figures only tell whether it lands on the wall.

## Results
| Vertical stroke through the middle, where it lands | Opens the way | Path clear at 2 s |
|---|---|---|
| Ground under the cursor (the game today) | 26 % | 36 % |
| Surface of the base layer | 44 % | 64 % |
| **Where the eye stops** (both layers, half the light gone), then forward from there | 56 % | 78 % |
| The same, 3.5 m half width, speed 14 instead of 9 | 91 % | 89 % |
| The same, 4.5 m half width, speed 14 | 95 % | 91 % |

- **92 % of the rays through the middle of the wall never touch the harmful layer**: what is seen as a wall is mostly the
  high haze (its top 9.5 m over the ground on average; the base at most 1.5 m thick on average). So the high layer must catch strokes,
  against the vault's first idea; what is cut is the column under the point.
- Pushing for 4 s instead of 2 does not open more, but keeps it open: 92-95 % clear at 8 s instead of 78-88 %.
- **On screen today's Cut hardly shows** (`captures/cut_now.jpg`): the high haze does not react, nothing marks the blow,
  and the ground that clears is hidden behind what piles up. Stronger numbers alone do not fix it.

## Recommendation
Aim with the extinction the fog shader uses; vertical = forward, horizontal = across; stronger Cut; the high layer opens
too (only to the eye); the blow itself has to be seen. Still open: how it feels, and strokes across trunks.

# Tall walls and how long a Cut lasts (step 0 of Milestone 4) — 2026-12-22

`dotnet run -c Release --project experiments/stroke-aim -- walls` (19 s): 18 walls 18 m long at random places of the map.

- **More miasma alone does not make a wall:** laid 3.5 m thick it is 1.6 m after 10 s and 0.9 m after a minute.
- **Negative determination does:** a strip where determination is −thickness / `DeterminationHeight` keeps it at 3.6 m for
  the 3 minutes tried, 6 m wide. No new rule: the miasma is drawn to the undetermined, as in the vault.
- **How long the way stays open** (mean of 18; the way across under 0.3 m), half width 3.5 m:

| Wall | speed 9, held 2 s (today) | speed 14, held 2 s | speed 14, held 7 s |
|---|---|---|---|
| 2.6 m | 5.0 s | 6.9 s | 13.0 s |
| 3.6 m | 3.4 s | 5.4 s | 11.2 s |
| 4.7 m | 2.1 s | 4.4 s | 10.1 s |

- So the way lasts what the push is held plus 3–6 s, less the thicker the wall: thickness needs no rule of its own. About
  3.8–4.5 s of hold give the 8 s Valentin asked for at 3.6 m. Mass is conserved.
- At speed 9 some walls never open (1–3 of 18 with a short push); at 14 only one, of 4.7 m with a short push.
