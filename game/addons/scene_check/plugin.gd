@tool
extends EditorPlugin
## Headless scene linter. Run:
##   godot --headless --editor --path game --language en --quit-after 600 -- --check-scenes [res://scenes/A.tscn ...]
## Prints one "WARN <scene> <node>: <text>" line per editor configuration warning
## and "RESULT scenes=N warnings=M" at the end. Exit code 1 if any warning or load failure.

func _enter_tree() -> void:
	if "--check-scenes" in OS.get_cmdline_user_args():
		_run.call_deferred()

func _collect(dir: String, out: Array[String]) -> void:
	var d := DirAccess.open(dir)
	if d == null: return
	for f in d.get_files():
		if f.ends_with(".tscn"): out.append(dir.path_join(f))
	for sub in d.get_directories():
		if sub.begins_with(".") or sub in ["addons", "tests"]: continue
		_collect(dir.path_join(sub), out)

func _find_scene_tree(n: Node) -> Tree:
	if n.get_class() == "SceneTreeEditor":
		for c in n.get_children():
			if c is Tree: return c
	for c in n.get_children():
		var r := _find_scene_tree(c)
		if r: return r
	return null

func _run() -> void:
	var ei := get_editor_interface()
	var scenes: Array[String] = []
	for a in OS.get_cmdline_user_args():
		if a.begins_with("res://"): scenes.append(a)
	if scenes.is_empty(): _collect("res://", scenes)
	var warnings := 0
	for path in scenes:
		ei.open_scene_from_path(path)
		# The first one can take a while: the editor is still starting (seen 2026-12-22 with C# tool scripts).
		for i in 5: await get_tree().process_frame
		var root := ei.get_edited_scene_root()
		var waited := 0
		while (root == null or root.scene_file_path != path) and waited < 300:
			if waited % 60 == 59: ei.open_scene_from_path(path)
			await get_tree().process_frame
			waited += 1
			root = ei.get_edited_scene_root()
		if root == null or root.scene_file_path != path:
			print("FAIL %s: could not open scene" % path); warnings += 1; continue
		var tree := _find_scene_tree(ei.get_base_control())
		if tree and tree.get_root():
			warnings += _walk(tree.get_root(), path, "")
		if root.get("ShowLand") != null: warnings += await _check_pieces(root, path)
		ei.close_scene()
		for i in 2: await get_tree().process_frame
	print("RESULT scenes=%d warnings=%d" % [scenes.size(), warnings])
	get_tree().quit(1 if warnings > 0 else 0)

# A level's pieces are C# tool scripts: in the editor each must draw its outline, and the land must show when asked for.
func _check_pieces(root: Node, path: String) -> int:
	await get_tree().create_timer(0.5).timeout
	var pieces := 0
	var drawn := 0
	for group in root.get_children():
		for piece in group.get_children():
			pieces += 1
			if piece.get_child_count(true) > piece.get_child_count(): drawn += 1
	var before := root.get_child_count(true)
	root.set("ShowLand", true)
	await get_tree().process_frame
	var land := root.get_child_count(true) > before
	root.set("ShowLand", false)
	print("PIECES %s: %d of %d drawn, land %s" % [path, drawn, pieces, "shown" if land else "MISSING"])
	if drawn == pieces and land: return 0
	print("FAIL %s: the level's pieces do not work in the editor" % path)
	return 1

func _walk(item: TreeItem, path: String, prefix: String) -> int:
	var count := 0
	var name_path := item.get_text(0) if prefix == "" else prefix + "/" + item.get_text(0)
	for b in item.get_button_count(0):
		var tip := item.get_button_tooltip_text(0, b)
		if tip.begins_with("Node configuration warning"):
			for line in tip.split("\n").slice(1):
				var t := line.strip_edges().trim_prefix("•").strip_edges()
				if t != "":
					print("WARN %s %s: %s" % [path, name_path, t]); count += 1
	for c in item.get_children(): count += _walk(c, path, name_path)
	return count
