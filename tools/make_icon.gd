## Rasterizes the SVG icon at the sizes a Windows .ico needs.
##
## Usage (run from the project root):
##   godot --headless --path . --script res://tools/make_icon.gd -- <output folder>
##
## tools/make_icon.py drives this and then packs the PNGs into assets/icons/icon.ico.
extends SceneTree

const SIZES := [256, 128, 64, 48, 32, 16]
const SVG_SIDE := 128.0


func _init() -> void:
	var args := OS.get_cmdline_user_args()
	var out_dir: String = args[0] if args.size() > 0 else "res://assets/icons"
	var bytes := FileAccess.get_file_as_bytes("res://assets/icons/icon.svg")
	if bytes.is_empty():
		push_error("could not read res://assets/icons/icon.svg")
		quit(1)
		return
	for size in SIZES:
		var img := Image.new()
		var err := img.load_svg_from_buffer(bytes, float(size) / SVG_SIDE)
		if err != OK:
			push_error("could not rasterize the icon at %d px (%s)" % [size, err])
			quit(1)
			return
		img.save_png(out_dir.path_join("icon_%d.png" % size))
		print("icon_%d.png %dx%d" % [size, img.get_width(), img.get_height()])
	quit()
