extends SceneTree
func _init():
	print("engine setting: ", ProjectSettings.get_setting("physics/3d/physics_engine"))
	print("server class: ", Engine.get_singleton("PhysicsServer3D").get_class())
	print("tick: ", Engine.physics_ticks_per_second, " max_phys_steps_per_frame: ", Engine.max_physics_steps_per_frame, " jitter fix: ", ProjectSettings.get_setting("physics/common/physics_jitter_fix"))
	var cb := CharacterBody3D.new()
	for p in ["floor_max_angle","floor_snap_length","floor_stop_on_slope","floor_constant_speed","floor_block_on_wall","safe_margin","max_slides","slide_on_ceiling","motion_mode","wall_min_slide_angle","platform_on_leave"]:
		print("CharacterBody3D.", p, " = ", cb.get(p))
	var sa := SpringArm3D.new()
	print("SpringArm3D spring_length=", sa.spring_length, " margin=", sa.margin, " collision_mask=", sa.collision_mask, " shape=", sa.shape)
	var f = ProjectSettings.get_setting("physics/3d/default_gravity") ; print("gravity ", f)
	print("jolt settings: ", ProjectSettings.get_property_list().filter(func(p): return p.name.begins_with("physics/jolt_physics_3d")).map(func(p): return p.name).slice(0,60))
	quit()
