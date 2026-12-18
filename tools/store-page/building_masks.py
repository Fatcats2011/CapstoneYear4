"""Front-on silhouettes of the game's own Necropolis buildings, for the Steam header capsule's skyline.

    blender -b --factory-startup --python tools/store-page/building_masks.py -- <out folder>

Writes one white-on-clear PNG per prefab, all at the same scale (PX pixels per metre), standing on the bottom edge.
"""
import bpy, os, sys
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "keyart"))
import unity_prefab as up

OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
FOLDER = "Assets/Prefabs/Buildings/Buildings New/"
NAMES = ["Large Generic House 1", "Large Generic House 2", "Medium Generic House 1", "Medium Generic House 2",
         "Small Generic House 1", "Small Generic House 2", "Multistory Building 1", "Overhang Building 1",
         "Tilted Tower Building 1", "Clock Tower"]

os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.world = bpy.data.worlds.new("w")
scene.render.engine = "BLENDER_WORKBENCH"
scene.display.shading.light = "FLAT"
scene.display.shading.color_type = "SINGLE"
scene.display.shading.single_color = (1, 1, 1)
scene.render.film_transparent = True
scene.view_settings.view_transform = "Standard"
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
cam.data.type = "ORTHO"
cam.data.clip_end = 1000
scene.collection.objects.link(cam)
scene.camera = cam

boxes = {}
for name in NAMES:
    before = set(bpy.data.objects)
    try:
        up.import_prefab(FOLDER + name + ".prefab", name)
    except Exception as e:
        print("MASK FAIL", name, e)
        continue
    bpy.context.view_layer.update()
    new = [o for o in bpy.data.objects if o not in before]
    new = [o for o in new if o.name in bpy.context.view_layer.objects]
    pts = [o.matrix_world @ Vector(c) for o in new if o.type == "MESH" and o.visible_get() for c in o.bound_box]
    if not pts:
        print("MASK EMPTY", name)
        continue
    lo = Vector(min(p[i] for p in pts) for i in range(3))
    hi = Vector(max(p[i] for p in pts) for i in range(3))
    for side, axis in (("front", 0), ("side", 1)):          # front is local +X, side is local -Y
        w = (hi[1] - lo[1]) if axis == 0 else (hi[0] - lo[0])
        h = hi[2] - lo[2]
        mid = (lo + hi) / 2
        if axis == 0:
            cam.location = (hi[0] + 50, mid[1], mid[2])
            cam.rotation_euler = (1.5707963, 0, 1.5707963)
        else:
            cam.location = (mid[0], lo[1] - 50, mid[2])
            cam.rotation_euler = (1.5707963, 0, 0)
        px = 900 / max(w, h)
        scene.render.resolution_x = max(4, round(w * px))
        scene.render.resolution_y = max(4, round(h * px))
        cam.data.ortho_scale = max(w, h)
        scene.render.filepath = os.path.join(OUT, f"{name}_{side}.png")
        bpy.ops.render.render(write_still=True)
        print("MASK", name, side, "w %.2f h %.2f" % (w, h))
    for o in new:              # hidden, not removed: the importer reuses its loaded models
        o.hide_render = True
