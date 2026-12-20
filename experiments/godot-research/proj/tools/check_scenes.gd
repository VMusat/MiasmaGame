extends SceneTree
# Usage: godot --headless --path <proj> --language en --script res://tools/check_scenes.gd [-- res://dir]
func _init() -> void:
	var root_dir := "res://"
	var args := OS.get_cmdline_user_args()
	if args.size() > 0: root_dir = args[0]
	var scenes: Array[String] = []
	_collect(root_dir, scenes)
	var problems := 0
	for path in scenes:
		var res := ResourceLoader.load(path, "", ResourceLoader.CACHE_MODE_IGNORE)
		if res == null or not (res is PackedScene):
			print("ERROR  %s: failed to load" % path); problems += 1; continue
		var inst: Node = (res as PackedScene).instantiate()
		if inst == null:
			print("ERROR  %s: instantiate failed" % path); problems += 1; continue
		var stack: Array[Node] = [inst]
		while stack.size() > 0:
			var n: Node = stack.pop_back()
			for w in n.get_configuration_warnings():
				print("WARN   %s: %s (%s): %s" % [path, inst.get_path_to(n) if n != inst else ".", n.get_class(), w]); problems += 1
			for c in n.get_children(): stack.append(c)
		inst.free()
	print("checked %d scenes, %d problems" % [scenes.size(), problems])
	quit(1 if problems > 0 else 0)

func _collect(dir: String, out: Array[String]) -> void:
	var d := DirAccess.open(dir)
	if d == null: return
	for f in d.get_files():
		if f.ends_with(".tscn") or f.ends_with(".scn"): out.append(dir.path_join(f))
	for sub in d.get_directories():
		if sub.begins_with(".") or sub in ["addons", "tests"]: continue
		_collect(dir.path_join(sub), out)
