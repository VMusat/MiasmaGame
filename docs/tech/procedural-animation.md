# Bodies posed by code

**Version:** Godot 4.8 .NET · **Used for:** the provisional characters (Milestone 6, block B) · **Since:** 2026-12-22

## How it works
- **Core, pure C#** (`src/MiasmaGame.Simulation/Bodies/`): `BodyShape` (measures), `TwoBoneSolver` (elbows and knees), `Stride` (steps), `BodyAnimator` (poses). Tests: `BodyTests`.
- **Godot** (`game/scripts/characters/`): `BodyRig` (a `Skeleton3D` that feeds the animator and moves the bones), `BodyMesh` (builds the low poly body as one mesh).
- **The capsule still moves and collides.** The body only shows it.
- **Steps:** a planted foot does not move until it is lifted. The next landing place = where the body will be when the foot lands + half of what the foot then stays behind; a ray finds the ground there.
- **Changes of action:** the difference between what was on screen and the new pose fades out (about 0.07 s), so any action can follow any other.

## Decisions
| Option | Verdict |
|---|---|
| Clips (AnimationPlayer) | No: every new movement would need drawing, and hands and feet would not match the terrain |
| Godot's `TwoBoneIK3D` (4.6+) | Not needed: deterministic, but needs target and pole nodes per limb, and cannot be tested without the engine. Still an option for the final model (risk A2) |
| Separate meshes per piece | No: outlines, frost and scars are passes over **one** mesh |
| **One skinned mesh, bones set by code** | **Chosen.** All bones hang from the skeleton's root, so a pose is set directly (no parent maths) |

## Verified
- Cost: 0.035 ms per frame and character, unoptimised. 1080p p95 1.76 → 1.82 ms with three bodies.
- No sliding of planted feet, no allocations (tests).

## Known pitfalls
| Symptom | Cause | Fix |
|---|---|---|
| The body is grey: its material is ignored | `surface_material_override` in a scene is lost if the `MeshInstance3D` has no mesh yet | `BodyRig.Material`, set after building the mesh |
| The silhouette seen through trees is drawn over the body's own arms | It compared depths with a 0.25 m gap, right for a capsule only | Stencil: `body.gdshader` writes 1 (`stencil_mode write, 1`), the silhouette is not drawn there (`stencil_mode read, compare_not_equal, 1`) |
| Scars swim over a moving arm | The marks shader used the posed `VERTEX` | The standing position travels in UV and UV2.x |
| A limb disappears at the edge of the screen | The mesh's box is that of the standing body | `CustomAabb` |

- **Standing on a log is not standing at its edge.** Its side is about 0.3 m lower than its top: a place to stand worked out from the edge is inside the wood and every sweep from it fails. Take the place from the top and the edge only for the hands (`CompanionHelp`, 2026-12-22).

## Capturing
`BodyStage.tscn` plays one action after another, seen close from the side; the variable `BODY_SCENES="4,9"` plays only those (1.6 s each).

## Sources
- Steps: van den Heuvel et al., *The Right Foot in the Wrong Place*, SIGGRAPH 2021 (Half-Life: Alyx): <https://doi.org/10.1145/3450623.3469664>
- Godot IK: <https://godotengine.org/article/inverse-kinematics-returns-to-godot-4-6/>
- Balance controls in Death Stranding (lean against it, or hold both triggers): <https://www.gamerevolution.com/guides/613818-death-stranding-how-to-balance-and-stop-falling-over>. No talk by its makers about it was found.
