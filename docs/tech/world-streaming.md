# A continuous world, loaded in pieces (Godot 4.8)

For Milestone 8: a region of some 320 × 384 m, walked without loading screens.

## What we do
- **All the data at once, objects in pieces.** Heights, trees and obstacles of the whole region take 15-130 ms to work out; walking maps and paths use them and know nothing of pieces.
- **The ground to stand on is one `HeightMapShape3D` for the whole region** (11 ms for 384 m). No seams to trip over, and nobody can fall through a piece that is not there yet.
- **Meshes, trees and trunk colliders come in pieces of 64 m**: worked out in another thread (`Task.Run`, plain C# arrays), added in the main one from a queue with a budget of 2 ms a frame.
- **The miasma lives only in the pass that is near** (0.25-0.28 ms a step; one over the whole region would be 1.6-5.5). Waking it costs 120 ms: another thread.
- **From afar the miasma is its innermost veil**, closed (`far_body` in `miasma_veils.gdshader`), from where the volumetric fog ends.

## What Godot says
| Matter | Rule |
|---|---|
| Scene tree | Not thread-safe: `add_child` only in the main thread. Building nodes outside the tree in a thread is allowed |
| Resources | Can be made in a thread if only one touches them. Avoid what touches the graphics card (textures, images) unless the rendering thread model is Separate, which has known bugs: we leave it alone |
| Jolt in its own thread | Experimental: we leave it alone |
| Seams | Jolt's removal of inner edges does **not** work between two bodies: hence the single ground |
| Volumetric fog | Finite: it ends at its Length (64 m here), and a longer one is coarser. Meant to go together with the ordinary fog |

Not verified: whether pieces of terrain with a body each do trip one up (not needed).

## Measured (RTX 4070, 1080p, `StreamStage`)
See `experiments/streaming/REPORT.md` and `experiments/far-miasma/REPORT.md`.

## Known pitfalls
- **A measurer that prints makes the slow frames it reports.** `GD.Print` to a redirected output takes some 14 ms: telling of a slow frame made the next one slow, for ever. Keep the lines and print them at the end.
- `20000 * size * size` overflows an `int` from 328 m: no tree at all at 384 m, and wrong numbers at 512.
- `MultiMesh.Buffer` with the 12 numbers of each tree (rows of the transform) is one call, against one per tree.
- One frame of 16-25 ms every 12-15 s also with everything loaded: our scripts 0.0, processor 0.1, card 1.5 ms. It is outside the game (the window or the system), not the loading.

## Sources
- https://docs.godotengine.org/en/4.8/tutorials/performance/thread_safe_apis.html
- https://docs.godotengine.org/en/4.8/tutorials/3d/volumetric_fog.html
- https://docs.godotengine.org/en/4.8/classes/class_heightmapshape3d.html
- https://docs.godotengine.org/en/4.8/tutorials/physics/using_jolt_physics.html
