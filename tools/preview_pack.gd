## Rasterizes an art pack into contact sheets so artists can check alignment.
##
## Usage (run from the project root):
##   godot --headless --path . --script res://tools/preview_pack.gd -- --pack=res://assets/packs/default --out=C:/out/preview.png --scale=0.5
##   ... -- --filter=hairFront,hairBack        only those slots (plus the starter look)
##
## Tile 0 is the starter look, followed by every part drawn on top of the starter look
## (so you see exactly how each piece sits), then expressions, emotes and props.
## The legend (tile index -> part name) is printed to stdout.
extends SceneTree

const GROUP_ORDER := ["back", "body", "armL", "armR", "head", "front"]

const SLOT_GROUP := {
	"tail": "back", "wings": "back", "hairBack": "back",
	"body": "body", "tops": "body", "bottoms": "body", "shoes": "body",
	"armL": "armL", "sleeves": "armL", "armR": "armR",
	"face": "head", "eyes": "head", "brows": "head", "mouth": "head", "blush": "head",
	"hairFront": "head", "sidelocks": "head", "ahoge": "head", "ears": "head", "hat": "head",
	"glasses": "head", "hairAccessory": "head",
	"halo": "front", "custom": "front",
}

const FACE_SLOTS := ["eyes", "brows", "mouth"]
const CHANNELS := ["skin", "hair", "eye", "accent"]

var _pack_dir := ""
var _colors := {}
var _cache := {}


func _init() -> void:
	var pack_dir := "res://assets/packs/default"
	var out := "user://pack_preview.png"
	var tile_scale := 0.5
	var cols := 10
	var filter: PackedStringArray = []
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--pack="):
			pack_dir = a.trim_prefix("--pack=")
		elif a.begins_with("--out="):
			out = a.trim_prefix("--out=")
		elif a.begins_with("--scale="):
			tile_scale = float(a.trim_prefix("--scale="))
		elif a.begins_with("--cols="):
			cols = int(a.trim_prefix("--cols="))
		elif a.begins_with("--filter="):
			filter = a.trim_prefix("--filter=").split(",", false)
	var code := _run(pack_dir, out, tile_scale, cols, filter)
	if code != 0:
		push_error("preview_pack failed (%d)" % code)
	quit(code)


func _run(pack_dir: String, out: String, tile_scale: float, cols: int, filter: PackedStringArray) -> int:
	_pack_dir = pack_dir
	var manifest_text := FileAccess.get_file_as_string(pack_dir.path_join("pack.json"))
	if manifest_text.is_empty():
		push_error("Cannot read pack.json in %s" % pack_dir)
		return 1
	var pack = JSON.parse_string(manifest_text)
	if pack == null or not (pack is Dictionary) or not pack.has("parts"):
		push_error("pack.json is malformed")
		return 2

	var side := int(round(float(pack.get("width", 256)) * tile_scale))
	_colors = _make_colors(pack)

	var starter := {}
	for p in pack.parts:
		if p.get("starter", false):
			starter[p.slot] = p
	for required in ["body", "face", "eyes", "mouth"]:
		if not starter.has(required):
			push_error("Pack has no starter part for required slot '%s'" % required)
			return 3

	var tiles: Array[Image] = []
	var legend: PackedStringArray = []

	tiles.append(_render(pack, starter, side, tile_scale, ""))
	legend.append("starter look")

	for p in pack.parts:
		if filter.size() > 0 and not filter.has(p.slot):
			continue
		var look := starter.duplicate()
		look[p.slot] = p
		tiles.append(_render(pack, look, side, tile_scale, ""))
		legend.append("%s  [%s]  %s" % [p.name, p.slot, p.get("rarity", "N")])

	var expressions: Dictionary = pack.get("expressions", {})
	for id in expressions:
		if filter.size() > 0 and not filter.has("expression"):
			continue
		tiles.append(_render(pack, starter, side, tile_scale, str(id)))
		legend.append("expression: %s" % id)

	# Emotes and props are standalone sprites on a light background so transparency is visible.
	var extras := []
	var emotes: Dictionary = pack.get("emotes", {})
	for id in emotes:
		extras.append([str(id), str(emotes[id])])
	var props: Dictionary = pack.get("props", {})
	for id in props:
		extras.append([str(id), str(props[id])])
	for pair in extras:
		if filter.size() > 0 and not (filter.has("emote") or filter.has("prop")):
			continue
		var im := _load_svg(str(pair[1]), "none", tile_scale * 2.0)
		if im == null:
			continue
		var tile := Image.create(side, side, false, Image.FORMAT_RGBA8)
		tile.fill(Color(0.85, 0.85, 0.88, 1))
		tile.blend_rect(im, Rect2i(0, 0, im.get_width(), im.get_height()), Vector2i.ZERO)
		tiles.append(tile)
		legend.append("sprite: %s" % pair[0])

	var rows := int(ceil(float(tiles.size()) / cols))
	var sheet := Image.create(cols * side, rows * side, false, Image.FORMAT_RGBA8)
	sheet.fill(Color(0.93, 0.9, 0.97, 1))
	var origin: Dictionary = pack.get("origin", {"x": 128, "y": 240})
	var oy := int(round(float(origin.y) * tile_scale))
	for i in tiles.size():
		var x := (i % cols) * side
		var y := int(i / cols) * side
		sheet.fill_rect(Rect2i(x, y + oy, side, 1), Color(0.6, 0.55, 0.7, 0.5))
		sheet.blend_rect(tiles[i], Rect2i(0, 0, side, side), Vector2i(x, y))

	var err := sheet.save_png(out)
	if err != OK:
		push_error("Could not save %s (%d)" % [out, err])
		return 4
	print("preview_pack: %d tiles, %dx%d -> %s" % [tiles.size(), sheet.get_width(), sheet.get_height(), out])
	for i in legend.size():
		print("  %3d  %s" % [i, legend[i]])
	return 0


func _render(pack: Dictionary, look: Dictionary, side: int, tile_scale: float, expression: String) -> Image:
	var img := Image.create(side, side, false, Image.FORMAT_RGBA8)
	for group in GROUP_ORDER:
		var items := []
		for slot in look:
			if SLOT_GROUP.get(slot, "") != group:
				continue
			if expression != "" and FACE_SLOTS.has(slot):
				continue
			items.append({"part": look[slot], "flip": false})
		# The right arm mirrors the left one when the pack gives no dedicated part.
		if group == "armR":
			if not look.has("armR") and look.has("armL"):
				items.append({"part": look.armL, "flip": true})
			if look.has("sleeves"):
				items.append({"part": look.sleeves, "flip": true})
		items.sort_custom(func(a, b): return int(a.part.get("layer", 0)) < int(b.part.get("layer", 0)))
		for it in items:
			var im := _load_part(it.part, tile_scale, it.flip)
			if im != null:
				img.blend_rect(im, Rect2i(0, 0, im.get_width(), im.get_height()), Vector2i.ZERO)
	var expressions: Dictionary = pack.get("expressions", {})
	if expression != "" and expressions.has(expression):
		var ex := _load_svg(str(expressions[expression]), "eye", tile_scale)
		if ex != null:
			img.blend_rect(ex, Rect2i(0, 0, ex.get_width(), ex.get_height()), Vector2i.ZERO)
	return img


## Palette colour 0 of each channel plus its darkened outline variant, as "#rrggbb" strings.
func _make_colors(pack: Dictionary) -> Dictionary:
	var pal: Dictionary = pack.get("palettes", {})
	var out := {}
	for ch in CHANNELS:
		var list: Array = pal.get(ch, ["#ffffff"])
		var c := Color(str(list[0]))
		out[ch] = "#" + c.to_html(false)
		out[ch + "Dark"] = "#" + c.darkened(0.28).to_html(false)
	return out


func _load_part(p: Dictionary, tile_scale: float, flip: bool) -> Image:
	var rel := str(p.file)
	var im: Image
	if rel.get_extension().to_lower() == "svg":
		im = _load_svg(rel, str(p.get("tint", "none")), tile_scale)
	else:
		var bytes := FileAccess.get_file_as_bytes(_pack_dir.path_join(rel))
		im = Image.new()
		if im.load_png_from_buffer(bytes) != OK:
			push_error("Cannot load %s" % rel)
			return null
		if not is_equal_approx(tile_scale, 1.0):
			im.resize(int(round(im.get_width() * tile_scale)), int(round(im.get_height() * tile_scale)), Image.INTERPOLATE_LANCZOS)
	if im == null:
		return null
	if flip:
		im.flip_x()
	return im


## Loads an SVG after resolving its colour tokens:
##   {{tint}} / {{tintDark}}  -> the part's own tint channel
##   {{skin}} {{hair}} {{eye}} {{accent}} and their ...Dark variants -> that palette channel
func _load_svg(rel: String, tint_channel: String, tile_scale: float) -> Image:
	var key := "%s|%s|%s" % [rel, tint_channel, tile_scale]
	if _cache.has(key):
		return _cache[key]
	var text := FileAccess.get_file_as_string(_pack_dir.path_join(rel))
	if text.is_empty():
		push_error("Cannot read %s" % _pack_dir.path_join(rel))
		return null
	for ch in CHANNELS:
		text = text.replace("{{%sDark}}" % ch, str(_colors[ch + "Dark"]))
		text = text.replace("{{%s}}" % ch, str(_colors[ch]))
	var tint_hex := "#8a8a8a" if tint_channel == "none" else str(_colors.get(tint_channel, "#8a8a8a"))
	var tint_dark := "#5e5e5e" if tint_channel == "none" else str(_colors.get(tint_channel + "Dark", "#5e5e5e"))
	text = text.replace("{{tintDark}}", tint_dark)
	text = text.replace("{{tint}}", tint_hex)
	var im := Image.new()
	if im.load_svg_from_buffer(text.to_utf8_buffer(), tile_scale) != OK:
		push_error("Cannot rasterize %s" % rel)
		return null
	_cache[key] = im
	return im
