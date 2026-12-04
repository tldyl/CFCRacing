extends SceneTree
var failed = false

func check(ok):
    if not ok:
        failed = true
        push_error("Production asset packing failed")

# Build an isolated resource pack with the same engine as the tested game.
func _initialize():
    var args = OS.get_cmdline_user_args()
    var spec = JSON.parse_string(FileAccess.get_file_as_string(args[0]))
    var pack = PCKPacker.new()
    check(pack.pck_start(spec.output) == OK)
    for relative in spec.files:
        var source = spec.root + "/" + relative
        if relative.ends_with(".png"):
            var image = Image.load_from_file(source)
            if image == null:
                check(false)
                continue
            var texture = ImageTexture.create_from_image(image)
            var name = relative.replace("/", "_") + ".res"
            var temp = spec.temp + "/" + name
            check(ResourceSaver.save(texture, temp) == OK)
            var packed = "res://CFCRacingMod/packed/" + name
            check(pack.add_file(packed, temp) == OK)
            var remap = temp + ".remap"
            var stream = FileAccess.open(remap, FileAccess.WRITE)
            stream.store_string("[remap]\npath=\"" + packed + "\"\n")
            stream.close()
            check(pack.add_file("res://" + relative + ".remap", remap) == OK)
        else:
            check(pack.add_file("res://" + relative, source) == OK)
    check(pack.flush() == OK)
    if not failed:
        print("PRODUCTION_ASSETS_PACKED")
    quit(1 if failed else 0)
