extends SceneTree
var frames := 0
func _init():
	var body := StaticBody3D.new()
	var cs := CollisionShape3D.new()
	cs.shape = PlaneMesh.new().create_trimesh_shape()
	body.add_child(cs)
	root.add_child(body)
func _physics_process(_d):
	frames += 1
	if frames < 3: return false
	var q := PhysicsRayQueryParameters3D.create(Vector3(0.3, 2, 0.1), Vector3(0.3, -2, 0.1))
	q.hit_from_inside = true
	var r := root.get_world_3d().direct_space_state.intersect_ray(q)
	print("RESULT hit=", r.has("collider"), " face_index=", r.get("face_index", "n/a"))
	quit()
	return true
