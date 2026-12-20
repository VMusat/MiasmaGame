extends SceneTree
func _init():
	for d in [1, 2, 4]:
		var imgs: Array[Image] = []
		for i in d: imgs.append(Image.create_empty(64, 64, false, Image.FORMAT_R8))
		var t := ImageTexture3D.new()
		print("RESULT depth=", d, " create=", t.create(Image.FORMAT_R8, 64, 64, d, false, imgs), " ", t.get_depth())
	var imgs2: Array[Image] = [Image.create_empty(64, 64, false, Image.FORMAT_RF)]
	var t2 := ImageTexture3D.new()
	print("RESULT RF create=", t2.create(Image.FORMAT_RF, 64, 64, 1, false, imgs2))
	quit()
