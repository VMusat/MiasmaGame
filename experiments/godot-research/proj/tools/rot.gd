extends SceneTree
func _init():
	var n: Node3D = (load("res://scenes/Rot.tscn") as PackedScene).instantiate()
	print(var_to_str(n.get_node("Sun").transform))
	print(n.get_node("Sun").scale, n.get_node("Sun").position)
	# Save and look at what Godot serializes
	var ps := PackedScene.new(); ps.pack(n)
	ResourceSaver.save(ps, "res://scenes/Rot_saved.tscn")
	quit()
