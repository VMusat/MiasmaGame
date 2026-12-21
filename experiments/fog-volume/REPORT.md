# Fog volume experiment (Milestone 3, risks S4 and S10)

**Question:** can Godot 4.8's volumetric fog draw the miasma grid every frame, at what cost, and does a thin mist (0.3 m) still read?
**Date:** 2026-12-21. **Machine:** Ryzen 7 5800X, RTX 4070, Windows 11. Godot 4.8 .NET, Forward+, game built in Debug (as the editor runs it).

## Setup

- Code: `game/scripts/debug/FogSpikeView.cs` (debug only), `game/shaders/miasma_fog.gdshader`; scenes `game/scenes/debug/FogViewpoints.tscn` (8 views at eye level), `FogCycle.tscn` (one view during the wind cycle), and `PerfRun.tscn` (the Milestone 1 route, sprinting through the densest forest while the camera turns).
- The real forest (1172 trunks, shadows) with the real miasma: three pockets, wind nodes, ambient wind, sources.
- One `FogVolume` box over the whole map (128 × 30 × 128 m). Global fog density 0: only the miasma adds fog.
- Switch by environment variables (`MIASMA_FOG`, `MIASMA_FOG_SIZE`, `MIASMA_FOG_DEPTH`, `MIASMA_FOG_LENGTH`, `MIASMA_FOG_MIST`); `scripts/perf.ps1 -Variant A|B|C`.

| Variant | How |
|---|---|
| A | No volumetric fog (reference) |
| B | `FogMaterial.DensityTexture` = `ImageTexture3D` 128 × 32 × 128 (R8), filled in C# from ground, thickness and high layer, uploaded every 2 steps |
| C | Fog shader (`shader_type fog`) reading three 2D float textures (ground, thickness, high-layer top) and computing the density at `WORLD_POSITION`: exact height whatever the froxel size |

The high layer (S10) is computed in C# per step (20 Hz): base top + (3 m in the open … 10 m in deep forest) × how much miasma there is, box-blurred (radius 4) and lagged (3 % per step), never below the base.

## Cost

`perf.ps1`, ~30 000 frames per run, vsync off. GPU = `RenderingServer.ViewportGetMeasuredRenderTimeGpu`; upload = CPU time per simulation step of the fog code (Debug build).

| Variant | Froxels (size/depth) | Length | Resolution | Frame p95 | Frame p99 | GPU p50 | GPU p95 | CPU upload per step (p50) |
|---|---|---|---|---|---|---|---|---|
| A | — | — | 720p | 1.24 ms | 2.54 ms | 0.42 ms | 0.43 ms | 0 |
| A | — | — | 1080p | 1.60 ms | 2.74 ms | 0.58 ms | 0.60 ms | 0 |
| B | 64/64 | 64 m | 720p | 1.38 ms | 4.32 ms | 0.48 ms | 0.50 ms | **6.8 ms** |
| B | 64/64 | 64 m | 1080p | 1.62 ms | **9.60 ms** | 0.64 ms | 0.67 ms | **6.8 ms** |
| C | 64/64 | 64 m | 720p | 1.35 ms | 4.29 ms | 0.47 ms | 0.49 ms | 1.43 ms |
| C | 64/64 | 64 m | 1080p | 1.65 ms | 4.43 ms | 0.64 ms | 0.67 ms | 1.43 ms |
| C | 128/64 | 64 m | 1080p | 1.73 ms | 4.57 ms | 0.71 ms | 0.74 ms | 1.43 ms |
| C | 64/128 | 64 m | 1080p | 1.72 ms | 4.20 ms | 0.69 ms | 0.71 ms | 1.42 ms |
| C | **128/128** | 64 m | 1080p | 1.91 ms | 4.37 ms | 0.84 ms | 0.89 ms | 1.44 ms |
| C | 64/64 | 40 m | 1080p | 1.68 ms | 4.16 ms | 0.65 ms | 0.67 ms | 1.43 ms |

- **The volumetric fog itself is cheap on this GPU:** +0.07 ms at 64/64, +0.29 ms at 128/128 (1080p, p95). Budget was ≤ 3 ms.
- **B's cost is the CPU fill of the 3D texture** (6.8 ms per update, p99 9.6 ms): too expensive, and a 30 m tall box with 32 layers has ~1 m texels, so a 0.3 m mist cannot be drawn. Discarded.
- **C's 1.43 ms per step is the C# side** (high-layer blur and lag, plus two 64 KB uploads; the uploads alone were measured at ~0.09 ms in Milestone 2, so most of it is the high layer, not measured separately). Every 3rd frame, it raises p99 from 2.7 to ~4.4 ms. To fix when it becomes game code: sliding-window blur (O(n²) instead of O(n²·r)), or compute it in the core library (Release-optimized), or a lower rate (10 Hz) since it is lagged anyway.

## Look

Contact sheets in `images/`:
- `views-c-64.png` (C, 64/64; 1 s after each camera jump): inside a pocket (a grey wall: oppressive), its edge, from the clearing, against the light (fog glows), a 0.3 m mist at 5, 20 and 40 m, the hollow from shoulder height.
- `quality-64-vs-128.png` (left 64/64, right 128/128; 2 s after each jump): **128/128 is visibly sharper**: the mist's top edge at 20 m is defined, the pocket edge less smeared.
- `wind-cycle-c-128.png` (one view at frames 2, 2.03, 5 and 8 s, miasma ×4): the pocket breathes visibly; consecutive frames differ by 0.06/255 on average (max 0.12): **no flicker or stepping**.

Findings:
- **A 0.3 m mist reads** as a low band at 20 and 40 m; at 5 m, looking down at a grazing angle, it veils the ground.
- **Temporal reprojection smears after a camera cut** (1 s after a jump the previous view still shows); invisible with a continuous camera. Watch for it if the game ever cuts the camera (teleports, cutscenes).
- **The high layer is barely visible** at density 0.06: tuning, not technique. Its cost is in the CPU line above.
- **Not checked yet:** iridescent edges and frost (S5); the camera inside the fog while moving; the character's silhouette.

## Recommendation

**Variant C, froxels 128/128, length 64 m** (GPU +0.3 ms at 1080p). Rewrite the high layer efficiently before it becomes game code. Variant D (own ray-marching) is not needed: C is sharp enough.
