# Miasma simulation model: comparison (risks S1, S2, partly S3 and S6)

Date: 2026-12-20. Machine: AMD Ryzen 7 5800X (8 cores / 16 threads), Windows 11, .NET 10.0.16 (SDK pinned by
`global.json`), Release build, no debugger. All numbers come from `results-*.txt` in this folder; rerun with the
commands in [README.md](README.md).

## 1. Question and short answer

- **S1 (which model):** **virtual pipes** — a 2D heightfield flow where each cell edge carries a flux with momentum
  (O'Brien & Hodgins 1995; Mei, Decaudin & Hu 2007), adapted to a heavy gas: the miasma's "surface" is
  terrain + its own thickness + a determination hill, drag is stronger in the forest, and player abilities write a
  fading wind field. It was the only option that did everything in the design list cleanly at 20 Hz: it is
  conservative by construction, never negative, bit-for-bit deterministic (also multithreaded), and stable up to
  `dt = 0.1 s`.
- **S2 (cost, GPU):** **no GPU needed.** One step costs **0.27 ms at 128²**, 0.78 ms at 256², 3.05 ms at 512² on one
  core (0.12 / 0.29 / 0.80 ms on 16 threads), with **0 bytes allocated** per step single-threaded. At 20 Hz the
  128² prototype map uses ~0.5 % of one core. Read (clone + 10 s ahead) costs 38 ms at 128² single-threaded.

## 2. Literature check (why these three)

| Family | Source | Conservation | Notes for us |
|---|---|---|---|
| Virtual pipes / shallow-water-like heightfield flow | O'Brien & Hodgins, *Dynamic simulation of splashing fluids* (1995); Mei, Decaudin & Hu, *Fast Hydraulic Erosion Simulation and Visualization on GPU*, PG 2007 ([HAL inria-00402079](https://inria.hal.science/inria-00402079)); Šťava et al. 2008 ([PDF](https://www.cs.purdue.edu/cgvlab/www/resources/papers/Stava-2008-Interactive_Terrain_Modeling_Using_Hydraulic_Erosion.pdf)) | Yes, flux per edge | Flows downhill, pools, has inertia; GPU-friendly but each pass is a pure gather, so it is also multithread-friendly on CPU |
| Flux-form advection–diffusion (finite volume, upwind) with Darcy velocity | Standard finite-volume donor-cell scheme; Darcy's law is the textbook model for flow through a porous medium | Yes, flux per edge | No momentum. The thickness term makes it a nonlinear diffusion, with an explicit stability limit |
| Rule-based cellular automaton | Falling-sand games, Noita's "Falling Everything" engine (Purho, GDC 2019, [talk](https://gdcvault.com/play/1025695/Exploring-the-Tech-and-Design)) | Yes if every rule is a transfer | Cheap rules, but sequential in-place updates and grid-aligned artefacts |
| Stable fluids (Stam 1999, [PDF](https://pages.cs.wisc.edu/~chaol/data/cs777/stam-stable_fluids.pdf)) | Semi-Lagrangian advection + pressure projection | **No** (semi-Lagrangian advection does not conserve mass; see Lentine, Aanjaneya & Fedkiw, *Mass and momentum conservation for fluid simulation*, SCA 2011) | Not prototyped, see §6 |

## 3. Common setup (identical for all models)

- Grid 1 cell = 1 m, closed borders. Density = **thickness of the miasma layer in metres** (bruma ~0.3, niebla ~1,
  corazón 3+). That is also, directly, the height of the fog volume Milestone 3 has to draw.
- From `WorldData`: terrain height at the cell centre; **forest density** (trunks splatted with a 3 m cone, 0..1);
  **mobility** `K = 1 − 0.85 × forest` (1 open, 0.15 deep forest, 0.05 inside a trunk), harmonic mean per edge;
  **determination** = a dome over the clearing (1 near the centre, ~0.25 at its edge, 0 six metres into the forest).
  A flat plateau was tried first: a thin film sat on top and never drained.
- The miasma flows down the gradient of `terrain + Pressure × thickness + 3 m × determination`: determination is an
  invisible 3 m hill. Thin mist cannot climb into the clearing; a thick enough wall could overflow its rim (a tuning
  and design knob).
- **Growth** (the only rule that creates mass): logistic, `rate × forest × (1 − D)² × h × (1 − h / 1.5 m)`, only where
  miasma already is. Accounted for separately, so the transport error is still measured.
- **Player forces**: Push, Cut, Whirl and Spin write a velocity ("wind") into cells, which fades with a 0.35 s time
  constant. Each model turns it into motion its own way. Forces never add or remove miasma.
- Fixed step `dt = 0.05 s` (20 Hz), `Gravity = 4`, `Drag = 1.2` (open-ground terminal speed 3.3 m/s per unit slope).
  Darcy uses `Pressure = 0.3` because 1.0 is unstable at 20 Hz (§4.2).

## 4. Measurements

### 4.1 Behaviour (contact sheets: rows = models, columns = time)

| Sheet | What it shows |
|---|---|
| [`images/settle.png`](images/settle.png) | 0.5 m of mist everywhere, 60 s: drains off the hill and the clearing, pools in the hollow |
| [`images/release.png`](images/release.png) | 2.5 m blob on the hill's flank, 120 s: runs downhill towards the hollow |
| [`images/porosity.png`](images/porosity.png) | Flat ground (control): the same blob in the open course (top) and in deep forest (right) |
| [`images/growth.png`](images/growth.png) | Growth on: the deep-forest blob grows; the blob at the clearing's edge is pushed away and barely grows |
| [`images/abilities.png`](images/abilities.png) | Settled 1 m layer on the open course: Cut (left), Whirl (middle), Spin (right), held 1.5 s |
| [`images/walk.png`](images/walk.png) | The player walks across the course at 1.4 m/s pushing the mist aside |

| Metric | Pipes (A) | Darcy (B) | Automaton (C) |
|---|---|---|---|
| Settle 60 s: clearing mean thickness | 0.018 m | 0.037 m | 0.000 m |
| Settle 60 s: hollow centre mean / max anywhere | 1.76 m / 2.56 m | 2.09 m / 4.70 m (puddles, low pressure) | 2.24 m / 3.04 m |
| Release: share of mass in the hollow at 30 / 60 / 120 s | 14 / 23 / 36 % | 7 / 14 / 25 % | 36 / 56 / 69 % |
| Porosity: RMS radius at 20 s, open vs forest (start 4.2 m) | 7.7 vs 6.5 m | 6.2 vs 5.4 m | 17.0 vs 13.4 m (square shape) |
| Growth: mass ×, 120 s (rate 0.02/s) | 2.23× | 1.99× | 2.23× |
| Cut: thickness on the line at 1 / 4 / 8 / 15 s | 0 / 52 / 92 / 97 % | 0 / 25 / 71 / 89 % | 26 / 88 / 97 / 99 % |
| Whirl: centre at 1 / 2 / 4 s (layer 1 m) | 5.0 / 4.8 / 1.2 m | 9.9 / 0.0 (checkerboard) / 2.2 m | 5.6 / 3.8 / 1.3 m |
| Walk: mean thickness within 1 m of the player (layer 1 m) | 0.75 m | 0.54 m | 0.73 m |

Observations:

- **Pipes** look the most like a heavy fog: smooth fronts, pooling, a clean Cut corridor that refills from the sides
  in ~4–8 s, a Whirl pile that collapses outwards in a ring (inertia), a Spin hole that refills. In the forest it
  spreads ~35 % less than in the open in the same time (5 → 6.5 m versus 7.7 m); how much stronger that should be is
  a tuning question.
- **Darcy** gives the same picture when it is stable, but no inertia (the Whirl pile does not overshoot) and, with
  thick piles, a **checkerboard oscillation** (visible in `settle.png`, `walk.png` in the hollow, `abilities.png` at the
  Whirl centre at 2 s). The low pressure it needs also makes deeper, blobby puddles.
- **Automaton**: fastest and cleanest clearing, but its speed is not a physical parameter (it moves "a share per
  visit"; in-place sweeps let miasma travel several cells in one step), it spreads in **squares** (porosity sheet),
  and it shoots **streaks and detached droplets** downhill (release sheet). Every speed change means re-tuning rules.

### 4.2 Stability: 1.5 m of mist everywhere, 60 s (thick worst case)

| Model | 0.0125 s | 0.025 s | 0.05 s | 0.1 s | 0.2 s |
|---|---|---|---|---|---|
| Pipes | ok | ok | **ok** | **ok** | oscillates |
| Darcy, pressure 0.3 | ok | ok | oscillates (max 20 m) | oscillates | oscillates |
| Darcy, pressure 1.0 | ok | oscillates | oscillates | oscillates | oscillates |
| Automaton | ok | ok | ok | ok | ok |

"ok" = no negative density, no NaN, roughness < 0.05 m and jitter < 1e-3 m/step at the end. Min density was ≥ 0 in
every run (the outflow limiter guarantees it); "oscillates" means checkerboard noise and runaway piles.

What limits the step:
- **Pipes**: a wave-speed CFL, `dt × sqrt(Gravity × h) / dx ≲ 0.5`. With h = 4 m that is ~0.1 s. Drag is implicit
  (unconditionally stable). Fastest edge speed in `settle` 11.4 m/s on the escarpment face (CFL 0.57 there, held
  by the limiter).
- **Darcy**: a diffusion limit, `dt ≤ dx² / (4 × Gravity/Drag × Pressure × h)`. It depends on the thickest pile, so
  Whirl (which builds piles) is exactly what breaks it. Needs ~4 substeps at 20 Hz with full pressure.
- **Automaton**: unconditionally bounded (it moves a fraction of what is there), at the price of speeds that are not
  physical.

### 4.3 Conservation (no growth)

| | Pipes | Darcy | Automaton |
|---|---|---|---|
| Any scenario (≤ 2400 steps) | ≤ 1e-7 relative | ≤ 1e-7 | ≤ 4e-8 |
| One simulated hour, Cut and Whirl every 5 s (72 000 steps) | +4.9e-6 | −4.1e-6 | +4.3e-7 |

Every model moves miasma only as "subtract here, add there", so the only error is float rounding. A conservation
test should use a relative tolerance (1e-5 per simulated hour is safe). If exact counting is ever needed, density
can be stored as fixed-point integers (fluxes rounded to integer units): exact by construction, same algorithm.

### 4.4 Determinism

- Two runs of 600 steps with growth, Cut, Whirl and Spin: **bit-identical** for all three models (hash of the whole
  state, fluxes included).
- Pipes and Darcy multithreaded (Parallel.For over bands of 16 rows): **same bits as single-threaded**. Every pass
  is a pure gather (each value is computed from the previous pass only, summed in a fixed order), so thread
  scheduling cannot change the result. The automaton is sequential by design; parallelising it would need a
  checkerboard/Margolus scheme, which changes its behaviour.
- **Read**: a clone fast-forwarded 10 s matches the original simulated for the same 10 s, bit for bit.

### 4.5 Cost (Release, 5800X, uniform 0.5 m mist after 5 s, timed over 2000 / 500 / 150 steps)

| Model | Grid | Threads | ms/step | Steps/s | Alloc B/step | Clone ms | Clone + 10 s ahead ms |
|---|---|---|---|---|---|---|---|
| pipes | 128² | 1 | **0.269** | 3722 | **0** | 0.006 | 37.8 |
| pipes | 128² | 16 | 0.120 | 8366 | 13 774 | 0.007 | 24.3 |
| darcy | 128² | 1 | 0.240 | 4174 | 0 | 0.007 | 37.1 |
| darcy | 128² | 16 | 0.117 | 8542 | 13 743 | 0.006 | 24.5 |
| automaton | 128² | 1 | 0.360 | 2780 | 0 | 0.005 | 62.7 |
| pipes | 256² | 1 | **0.778** | 1286 | 0 | 0.041 | 155.0 |
| pipes | 256² | 16 | 0.294 | 3401 | 20 530 | 0.028 | 61.0 |
| darcy | 256² | 1 | 0.819 | 1220 | 0 | 0.048 | 158.0 |
| darcy | 256² | 16 | 0.268 | 3737 | 20 573 | 0.026 | 54.9 |
| automaton | 256² | 1 | 1.372 | 729 | 0 | 0.028 | 274.3 |
| pipes | 512² | 1 | **3.053** | 328 | 0 | 0.241 | 616.5 |
| pipes | 512² | 16 | 0.800 | 1251 | 24 362 | 0.242 | 159.8 |
| darcy | 512² | 1 | 3.233 | 309 | 0 | 0.472 | 643.5 |
| darcy | 512² | 16 | 0.790 | 1265 | 24 297 | 0.255 | 162.7 |
| automaton | 512² | 1 | 5.557 | 180 | 0 | 0.147 | 1089.2 |

- Allocations: single-threaded measured with `GC.GetAllocatedBytesForCurrentThread` (0). Multithreaded measured with
  `GC.GetTotalAllocatedBytes(true)`: the 14–24 KB per step are `Parallel.For`'s own bookkeeping (4 calls per step).
  At 20 Hz that is ~0.5 MB/s of short-lived garbage; a small persistent worker pool would remove it if we go
  multithreaded.
- The code is plain scalar loops in four passes; it is memory-bound. Fusing passes or SIMD would be a later
  optimisation, not a need.
- The cost is the same with or without miasma in a cell (no sparse tricks), so these are worst-case numbers.
- Darcy needs ~4 substeps when thick (§4.2), so its real cost is ~4× the table.

## 5. How natural it is to add what the design asks

| Need | Pipes | Darcy | Automaton |
|---|---|---|---|
| Heavy, downhill, pools | Built in (surface gradient) | Built in | Rule 1 |
| Porosity (forest slows and holds) | Drag ÷ mobility per edge — one field | Mobility per edge — one field | Multiplies the share — one field |
| Determination repels | An invisible hill in the surface — one term | Same | Same |
| Growth | Separate explicit pass, counted | Same | Same |
| Push / Cut / Whirl / Spin | Wind as an acceleration on the edge flux; **momentum keeps it moving after release** (Whirl overshoots, Spin rings) | Wind as a velocity; stops instantly; Whirl piles break the step limit | Directional transfer rule; 4-direction artefacts (squares, diagonals weaker) |
| "What is pushed ends somewhere else" | Yes (flux) | Yes | Yes |
| Read (clone + run ahead) | Copy 4 float arrays (density, wind ×2, 2 fluxes) | Same | 3 arrays |
| Multithreading, deterministic | Yes (verified) | Yes (verified) | No (sequential) |
| Speed in physical units, independent of the step | Yes (up to the CFL) | Yes (up to the diffusion limit) | No |

## 6. Options not prototyped

- **Stable fluids (Stam).** Unconditionally stable and good at swirls, but semi-Lagrangian advection is not
  conservative, and the pressure projection makes the flow incompressible, which is the wrong physics for a heavy
  layer that must pile up and thin out (the pipes model already carries the "thickness" as pressure). It also needs
  20–40 Jacobi iterations per step (10–40× the cost of a pipes step). Swirls for Whirl/Spin can be had in the pipes
  model (momentum), and purely visual eddies can be added in the fog shader (curl noise) without touching gameplay.
- **GPU compute.** Not needed (§4.5). It would also complicate determinism (float behaviour across drivers/GPUs),
  Read (GPU→CPU readback) and headless tests.

## 7. Recommendation

**Use the virtual pipes model (A)** for Milestone 2, with the setup of §3:

1. It is the only one that is at the same time physically readable (speeds in m/s, a heavy layer that pools), stable
   at 20 Hz with a 2× margin, conservative, never negative, deterministic single- and multithreaded, and cheap.
2. Its momentum is what makes Whirl and Spin look alive, and it is what Read needs to "show the future".
3. Darcy (B) is the same scheme minus momentum: keep it as a fallback (one function differs) if the inertia ever
   looks too much like water. Its stability limit with thick piles is the reason it is not the first choice.
4. The automaton (C) is not recommended: grid artefacts, step-dependent speed and no parallelism.

### Proposed per-step budget (to enforce in the Performance test category)

| Grid | Single-thread budget | Measured | Notes |
|---|---|---|---|
| 128² (prototype map) | **≤ 1.0 ms/step** | 0.27 | 20 Hz → ~5 ms per second of CPU; can run on the main thread |
| 256² (window, later) | ≤ 2.0 ms/step | 0.78 | |
| 512² (window, later) | ≤ 6.0 ms/step | 3.05 (0.80 multithreaded) | Run on a worker thread or multithread |
| Read, 10 s ahead at 128² | ≤ 100 ms total | 38 | Spread over several frames or a worker thread |
| Allocations | 0 B/step single-threaded | 0 | |

Assumptions: simulation at a fixed 20 Hz, decoupled from rendering (Godot interpolates or just reads the latest
grid; upload measured at ~0.15 ms in S4); prototype machine is the 5800X above.

## 8. Risks left

| Risk | Impact | Suggested handling |
|---|---|---|
| Looks too much like water (ring waves after Whirl) | Medium | Raise drag, or blend towards Darcy; tune with Valentin by eye |
| Forest only slows it ~35 % with the current mobility (0.15 in deep forest) | Low | Tuning: lower minimum mobility, or add a "retention" term (a fraction that settles and is released slowly) |
| Moving window around the player in a big world: borders, data in/out of the window, far field ("advances N metres per day") | Medium | Before the bigger world (after Prototype 1): open-border rule that keeps mass accounting explicit |
| Float rounding drift (5e-6 per simulated hour) | Low | Test tolerance 1e-5; fixed-point if exact totals are ever gameplay |
| Cross-machine determinism of floats (S3) | Medium (only if replays/multiplayer) | Only same-machine verified here; avoid `MathF` transcendental functions in the step (the step uses only + − × ÷ and `Exp` for the wind fade, which can be precomputed) |
| Thin films at 1 m resolution can look blocky near trunks | Low | The fog renderer smooths it; trunk cores could use partial mobility instead of 0.05 |
| `Parallel.For` allocates per call | Low | Only if multithreading is needed: persistent worker pool |
| Obstacles (rocks, logs) are not in the porosity field yet | Low | Add their footprints as low-mobility cells when building the grid |

## 9. APIs and tools relied on (verified here)

- `System.Threading.Tasks.Parallel.For(int, int, Action<int>)`: used with pure-gather passes; verified same bits as
  sequential on 600 steps (§4.4). Allocates per call (measured, §4.5).
- `GC.GetAllocatedBytesForCurrentThread()` (single-thread) and `GC.GetTotalAllocatedBytes(true)` (all threads):
  used for the allocation columns; the first does not see other threads' allocations, hence the second for
  multithreaded runs.
- `Stopwatch` timing after a 100-step warm-up (tiered JIT). `TieredPGO` on.
- Python 3 + Pillow 10.4 for the contact sheets (`sheets.py`, run with `python -I`).
