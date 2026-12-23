# How the miasma is drawn

Since 2026-12-23. Before, everything was volumetric fog and looked like smoke: its cells are half a metre or more, so it can only draw soft lumps.

## Layers
| Layer | What it gives | Where |
|---|---|---|
| **Body** | Volumetric fog: opacity, light shafts, what one sees from inside. Starts `VeilDepth` under the veils | `miasma_fog.gdshader`, `MiasmaFogView` |
| **Veils** | `VeilSheets` thin sheets, one inside another, lifted to the surface by the graphics card. Each has its own opacity, tone and holes (shell technique); inner ones stand back from the edge | `miasma_veils.gdshader`, `MiasmaVeils` (one MultiMesh) |
| **Tongues** | Up to `Tongues` ribbons that lick out of fronts, low, and curl over crests, moving with the flow | `miasma_tongues.gdshader`, `MiasmaTongues` |
| **High haze** | Thin fog in drifting banks (`HighBanks`), harmless | `miasma_fog.gdshader` |

`miasma_flow.gdshaderinc` holds what they share: thickness and velocity per cell (last two steps, blended), noise carried by the flow (two copies half a cycle apart, so its restart is not seen), the swell and the lobes of the fronts. All values are in `MiasmaLook`. Only visual: the simulation does not know about any of it, except that strokes aim at the haze's `HighDensity` (`ToSight`).

## Checking a change of look
Film the same views before and after with `LevelStage` (`STAGE_VIEWS`, `STAGE_EACH`), and one played game per level (`film.ps1 -Scene LevelSim`): steep fronts seen from a refuge are where defects show. After touching `HighDensity`, `HighFade` or `HighGap`, play the simulated games again (`playsim.ps1`).

## Cost (RTX 4070, 1080p, 2026-12-23, alone)
| | median | p95 | p99 |
|---|---|---|---|
| Lung before | 2.2 ms | 3.0 ms | 4.9 ms |
| Lung now (4 sheets) | 3.5 ms | 5.9 ms | 7.4 ms |
| River / Eye now | 3.0 / 3.0 ms | 5.0 / 5.0 ms | 6.0 / 5.9 ms |

The p95 jumps more than the median because the frames in which the simulation steps (20 a second) are the slow ones: at 435 fps they are under 5 % of all frames, at 275 over it. Compare medians and p99. Uploading the state: 0.14 ms per step.

## Known pitfalls
| Symptom | Cause | Fix |
|---|---|---|
| Frame times suddenly good after a shader change | The shader did not compile, so nothing was drawn. `return` is not allowed in `fog()` (nor in `vertex()`) | Wrap in `if`. `perf.ps1` now fails on a shader error; headless runs and `check-scenes.ps1` do **not** see them |
| Sheets hang over walls like cloth | The cell of a wall is as high as the wall | `foot()`: beside a sharp step use the ground at its foot; `on_stone` fades them there |
| Steep fronts look like crumpled paper | Short waves in the sheet's shape; not the tongues nor the size of the triangles (checked by hiding each) | Only long waves move the sheet; short detail goes in its texture |
| The veils are not seen | The haze between the camera and them covers them | Thin haze (`HighDensity` 0.07, was 0.17) |
| `MultiMesh.GetInstanceTransform` gives nothing useful headless | The dummy renderer keeps no instance data | Tests ask the class (`MiasmaTongues.Roots`) |

## Sources
- Shells, 20 stacked quads: https://80.lv/articles/check-out-this-custom-fog-shader-made-with-only-20-stacked-quads
- Ground fog as a mesh in Godot: https://80.lv/articles/free-ocarina-of-time-remake-style-ground-fog-in-godot
- Two-phase flow mapping: https://gamedev.net/shaderlab/53-foam-with-flow-mapping/
- Spatial shaders: https://docs.godotengine.org/en/4.5/tutorials/shaders/shader_reference/spatial_shader.html
