# C# tool scripts in the Godot 4.8 editor

Godot 4.8 .NET. Used for the pieces of a level (`game/scripts/levels/*Piece.cs`, `LevelScene.cs`): nodes with exported
values that draw their outline on the map while editing. Written 2026-12-22, after checking it in a headless editor.

## Verified
- `[Tool]` on **every** class of the chain (the abstract `LevelPiece` too). `[GlobalClass]` puts them in the "add node" dialog.
- `_Process` runs in the editor: guard it with `Engine.IsEditorHint()`, and `SetProcess(false)` in the game.
- Helper nodes made by code: `AddChild(node, false, InternalMode.Back)` and **no `Owner`**: they do not show in the scene
  tree and are never saved. `get_child_count(true)` counts them.
- Lines: `ImmediateMesh` on a `MeshInstance3D`, unshaded, `NoDepthTest`. Redrawn only when the outline changes (checked 5 times a second).
- A boolean export with a setter works as a button (`ShowLand` builds the land). The setter also runs while the scene loads: check `IsInsideTree()`.
- Scenes made by code: `PackedScene.Pack(root)`, with `Owner = root` on every node to be saved, then `ResourceSaver.Save`. An imported level exported again gives exactly the same data.
- A method whose return type Godot does not know (`ToData`) is not visible from GDScript (`has_method` is false). Exported properties are.

## How it is checked
`scripts/check-scenes.ps1` opens every level in a real (headless) editor and fails unless **all** its pieces draw themselves and
the land appears ("PIECES ... 28 of 28 drawn, land shown").

## Known pitfalls
- After building C# with the editor open, only `[Export]` values survive the reload; private fields start again (the pieces just redraw). Not tried by hand in an open editor yet.
- "Failed to unload assemblies": reported upstream (godot#78513) for tools that keep static events or threads alive. The pieces keep neither.
- `WorldBuilder` keeps its frost material in a static field: the land preview in the editor holds on to it until the editor closes. Harmless.

## Sources
- https://docs.godotengine.org/en/stable/tutorials/plugins/running_code_in_the_editor.html
- https://github.com/godotengine/godot/issues/78513
