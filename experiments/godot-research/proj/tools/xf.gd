extends SceneTree
func _init():
	var t := Transform3D(Basis(Vector3(1,0,0), Vector3(0,0.6428,-0.766), Vector3(0,0.766,0.6428)), Vector3(0,10,0))
	print("scale of git-sun (4 digits): ", t.basis.get_scale(), " eq1: ", t.basis.get_scale().is_equal_approx(Vector3.ONE))
	var b := Basis(Vector3.RIGHT, deg_to_rad(-50))
	var t2 := Transform3D(b, Vector3(0,10,0))
	print("exact -50deg X: ", t2, " scale ", b.get_scale())
	print("as str: ", var_to_str(t2))
	print("looking_at: ", var_to_str(Transform3D(Basis.looking_at(Vector3(0,-1,-1).normalized()), Vector3.ZERO)))
	# Test: string order. Transform3D(xx,xy,xz,yx,yy,yz,zx,zy,zz,ox,oy,oz)
	var s: Transform3D = str_to_var("Transform3D(0,1,0, 0,0,1, 1,0,0, 5,6,7)")
	print("X axis (col0)=", s.basis.x, " Y=", s.basis.y, " Z=", s.basis.z, " row0=", s.basis[0], " origin=", s.origin)
	quit()
