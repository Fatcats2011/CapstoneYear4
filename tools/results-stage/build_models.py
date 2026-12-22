"""Builds the results stage's models in Blender and exports them for Unity.

Usage: blender -b --factory-startup --python tools/results-stage/build_models.py -- [preview.png]
Writes Assets/Models/Results Stage/Podium.fbx, Banner.fbx and Beam.fbx (1 unit = 1 Unity metre), and the podium's two
textures, Textures/Results Wood.png and Textures/Results Carpet.png (made here from seeded noise, so every run makes the
same ones). With a path, also renders a preview of the podium and banner (the preview's camera and light are not
exported).

The sizes must match ResultsStageSetup (Assets/Scripts/Editor/ResultsStageSetup.cs): ResultsStageTests checks each
step's mesh against the step the stage stands players on.

Laid out as the audience sees it in Unity: the front faces -Z, the second place's step is on the left (-X), the first
place's to its right, then third and fourth. Blender's front is -Y and Unity turns an export round 180 degrees about
the up axis (Blender X, Y -> Unity -X, -Z), so everything is built facing -Y with second on the left and turned half
round about Z just before export.

Materials: each object is named for the material ResultsStageSetup gives it (Step and Base = polished wood, Carpet =
the steps' purple carpet, Plaque, Trim and Base Trim = gold, Digit = dark, Cloth, Posts); the FBXs carry no materials
of their own. The wood's and the carpet's UVs are box-projected in metres, so the grain runs along each face and one
repeat of each texture covers WOOD_METRES and CARPET_METRES.
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix

ROOT = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Models", "Results Stage")
TEXTURES = os.path.join(OUT, "Textures")

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW = ARGS[0] if ARGS else None

# The podium, in metres, by place (first, second, third, fourth); keep in step with ResultsStageSetup. Each step's top
# is measured from the ground: the steps stand on the base
STEP_TOPS = [2.85, 2.15, 1.6, 1.25]
STEP_WIDTHS = [4.4, 2.8, 2.8, 2.8]
DEPTH = 3.2
COLUMNS = [1, 0, 2, 3]  # places left to right: second, first, third, fourth
CAP = 0.1               # the top slab's thickness
CAP_OVER = 0.06         # how far it overhangs the step
PLINTH = 0.12           # the foot's height
PLINTH_OVER = 0.05

# The base: one wide, low wooden deck under all four steps and the banner's posts, with a lip round its top
BASE_H = 0.45
BASE_SIDE = 1.0         # past the outer steps' sides
BASE_FRONT = 1.4        # in front of the steps
BASE_BACK = 1.6         # behind the steps (the banner's posts stand on it)
BASE_LIP = 0.1          # the lip's thickness
BASE_LIP_OVER = 0.08    # how far it overhangs the course

# The awards stage's dressing: a gold band round every step's top edge (over the top slab's edge and a little onto its
# top) and round the base's lip, and a carpet on each step's top inside its band
TRIM_W = 0.08           # how far the band reaches in over the top
TRIM_OUT = 0.012        # how far it stands proud of the wood's faces
TRIM_RISE = 0.02        # how far it rises over the top
TRIM_DROP = 0.08        # how far it runs down the faces under the top slab, so it reads from the back of the courtyard
CARPET_THICK = 0.012    # the carpet's pile over the step's top
CARPET_GAP = 0.02       # between the carpet's edge and the band

# The textures: one repeat of the wood's grain covers WOOD_METRES (its rings run along U, so along every face's run),
# one of the carpet's pile CARPET_METRES
WOOD_METRES = 2.0
CARPET_METRES = 0.5
WOOD_SIZE = 1024
CARPET_SIZE = 256
WOOD_SEED = 20261221
CARPET_SEED = 20261222

# The plaques: as wide as a share of the step, never taller than a share of it
PLAQUE_W = 1.1
PLAQUE_H = 0.75
PLAQUE_MIN_W = 0.75
PLAQUE_SHARE_H = 0.86   # of the face between the base and the top slab
PLAQUE_THICK = 0.05
DIGIT_SHARE = 0.82      # the digit's height as a share of the plaque's
DIGIT_THICK = 0.03

# The banner: a cloth between two posts, its bottom BANNER_BOTTOM above what it stands on (the base's top)
CLOTH_W = 10.0
CLOTH_H = 2.5
BANNER_BOTTOM = 6.4
CLOTH_THICK = 0.04
CLOTH_BULGE = 0.06      # the cloth bows towards the audience by this at its middle
POST_R = 0.16
POST_GAP = 0.2          # between the cloth's edge and a post
POST_ABOVE = 0.6        # the posts rise this far over the cloth
POST_FOOT = 0.45        # each post stands in a block this wide
FINIAL_R = 0.26
BAR_R = 0.05
TRIM_H = 0.12

# The beam: an open cone, apex at the origin, one metre long and one metre across at its end (scaled per light)
BEAM_SEGMENTS = 32
BEAM_RINGS = 8


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def new_object(name, bm):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def add_box(bm, x0, x1, y0, y1, z0, z1):
    verts = [bm.verts.new(v) for v in [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0),
                                         (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]]
    for f in [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]:
        bm.faces.new([verts[i] for i in f])


def add_band(bm, x0, x1, y0, y1, z0, z1):
    """A gold band round a slab's edge (x0..x1, y0..y1, z0..z1): over its four edge faces and TRIM_DROP below them,
    standing TRIM_OUT proud of them, and TRIM_W in over its top, rising TRIM_RISE above it"""
    o, w, top = TRIM_OUT, TRIM_W, z1 + TRIM_RISE
    add_box(bm, x0 - o, x1 + o, y0 - o, y0 + w, z0 - TRIM_DROP, top)      # front
    add_box(bm, x0 - o, x1 + o, y1 - w, y1 + o, z0 - TRIM_DROP, top)      # back
    add_box(bm, x0 - o, x0 + w, y0 + w, y1 - w, z0 - TRIM_DROP, top)      # left
    add_box(bm, x1 - w, x1 + o, y0 + w, y1 - w, z0 - TRIM_DROP, top)      # right


def tiling_waves(rng, shape, axis, waves, low, high):
    """A sum of sines along one axis of an image that tiles: whole cycles across it, random phases, the k-th of
    weight 1/k. Scaled to 0..1"""
    n = shape[axis]
    t = np.arange(n) / n
    total = np.zeros(n)
    for k in range(waves):
        cycles = rng.integers(low, high + 1)
        total += np.sin(2 * np.pi * (cycles * t + rng.random())) / (k + 1)
    total = (total - total.min()) / (total.max() - total.min())
    return total.reshape((n, 1) if axis == 0 else (1, n))


def save_texture(name, rgb):
    """Writes an image (rows top down, 0..1) as a PNG in TEXTURES through Blender"""
    h, w, _ = rgb.shape
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :3] = np.clip(rgb, 0, 1)
    image = bpy.data.images.new(name, w, h, alpha=False)
    image.pixels.foreach_set(rgba[::-1].ravel())  # Blender's rows run bottom up
    os.makedirs(TEXTURES, exist_ok=True)
    image.filepath_raw = os.path.join(TEXTURES, name + ".png")
    image.file_format = "PNG"
    image.save()
    print("WROTE", image.filepath_raw)


def make_textures():
    """The wood's grain and the carpet's pile: near white, so the materials' own colours (ResultsStageSetup) set the
    brown and the purple, and these only shade them. Both tile"""
    # Wood: four planks, their seams across the rows; in each, long rings of late wood along U, gently waved, and fine
    # streaks along them
    rng = np.random.default_rng(WOOD_SEED)
    size = WOOD_SIZE
    y = np.arange(size).reshape(size, 1) / size
    x = np.arange(size).reshape(1, size) / size
    planks = 4
    plank = np.floor(y * planks).astype(int)                       # which plank each row is in
    phase = rng.random(planks)[plank]                               # each plank cut from its own place in the log
    shade = (rng.random(planks) - 0.5)[plank] * 0.1                 # and a little lighter or darker
    wave = 0.006 * np.sin(2 * np.pi * (2 * x + rng.random())) + 0.003 * np.sin(2 * np.pi * (5 * x + rng.random()))
    rings = 0.5 + 0.5 * np.sin(2 * np.pi * (36 * (y + wave) + phase + 0.8 * tiling_waves(rng, (size, size), 0, 4, 2, 9)))
    rings = rings ** 4  # thin dark late-wood lines on a lighter ground
    streaks = rng.random((size, 1)) * 0.6 + rng.random((size, size)) * 0.4
    for _ in range(3):  # drawn out along the rows into fine streaks
        streaks = (streaks + np.roll(streaks, 7, axis=1) + np.roll(streaks, -7, axis=1)) / 3
    seams = (np.abs(((y * planks) % 1) - 0.5) > 0.495).astype(float)
    tone = 0.92 + shade - 0.3 * rings - 0.2 * (streaks - 0.5) - 0.4 * seams
    warm = np.array([1.0, 0.95, 0.9])
    save_texture("Results Wood", np.clip(tone, 0, 1)[:, :, None] * warm)

    # Carpet: a fine, even pile of tiny tufts, a little lighter and darker
    rng = np.random.default_rng(CARPET_SEED)
    size = CARPET_SIZE
    pile = rng.random((size, size))
    pile = (pile + np.roll(pile, 1, 0) + np.roll(pile, 1, 1) + np.roll(pile, (1, 1), (0, 1))) / 4
    tone = 0.86 + 0.14 * pile
    save_texture("Results Carpet", np.repeat(tone[:, :, None], 3, axis=2))


def box_uvs(bm, per_metre):
    """Box projection in metres: walls by their run and height (courses follow the ground), tops flat from above"""
    uv = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for loop in face.loops:
            co = loop.vert.co
            if ax == 0:
                u, v = co.y * (1 if n.x > 0 else -1), co.z
            elif ax == 1:
                u, v = co.x * (-1 if n.y > 0 else 1), co.z
            else:
                u, v = co.x, co.y
            loop[uv].uv = (u * per_metre, v * per_metre)


def column_edges():
    """Each place's step: left and right edge, the podium centred on x = 0"""
    total = sum(STEP_WIDTHS)
    edges = {}
    x = -total / 2
    for place in COLUMNS:
        edges[place] = (x, x + STEP_WIDTHS[place])
        x += STEP_WIDTHS[place]
    return edges


def build_podium():
    edges = column_edges()
    half = DEPTH / 2
    total = sum(STEP_WIDTHS)

    # The base under everything: a deck with a lip, and a gold band round the lip
    bm = bmesh.new()
    bx0, bx1 = -total / 2 - BASE_SIDE, total / 2 + BASE_SIDE
    by0, by1 = -half - BASE_FRONT, half + BASE_BACK
    add_box(bm, bx0, bx1, by0, by1, 0, BASE_H - BASE_LIP)
    add_box(bm, bx0 - BASE_LIP_OVER, bx1 + BASE_LIP_OVER, by0 - BASE_LIP_OVER, by1 + BASE_LIP_OVER, BASE_H - BASE_LIP, BASE_H)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_uvs(bm, 1.0 / WOOD_METRES)
    new_object("Base", bm)
    bm = bmesh.new()
    add_band(bm, bx0 - BASE_LIP_OVER, bx1 + BASE_LIP_OVER, by0 - BASE_LIP_OVER, by1 + BASE_LIP_OVER, BASE_H - BASE_LIP, BASE_H)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_uvs(bm, 1.0)
    new_object("Base Trim", bm)

    for place in range(4):
        x0, x1 = edges[place]
        top = STEP_TOPS[place]
        bm = bmesh.new()
        add_box(bm, x0, x1, -half, half, 0, top - CAP)
        add_box(bm, x0 - CAP_OVER, x1 + CAP_OVER, -half - CAP_OVER, half + CAP_OVER, top - CAP, top)
        add_box(bm, x0 - PLINTH_OVER, x1 + PLINTH_OVER, -half - PLINTH_OVER, half + PLINTH_OVER, BASE_H, min(BASE_H + PLINTH, top - CAP))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        box_uvs(bm, 1.0 / WOOD_METRES)
        new_object("Step %d" % (place + 1), bm)

        # The gold band round the top slab's edge, and the carpet inside it
        cx0, cx1, cy0, cy1 = x0 - CAP_OVER, x1 + CAP_OVER, -half - CAP_OVER, half + CAP_OVER
        bm = bmesh.new()
        add_band(bm, cx0, cx1, cy0, cy1, top - CAP, top)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        box_uvs(bm, 1.0)
        new_object("Trim %d" % (place + 1), bm)
        bm = bmesh.new()
        inset = TRIM_W + CARPET_GAP
        add_box(bm, cx0 + inset, cx1 - inset, cy0 + inset, cy1 - inset, top, top + CARPET_THICK)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        box_uvs(bm, 1.0 / CARPET_METRES)
        new_object("Carpet %d" % (place + 1), bm)

        # The plaque on the front, and its number standing proud of it
        low, high = min(BASE_H + PLINTH, top - CAP), top - CAP
        h = min(PLAQUE_H, (high - low) * PLAQUE_SHARE_H)
        w = min(PLAQUE_W, max(h * 1.35, PLAQUE_MIN_W))
        cx = (x0 + x1) / 2
        cz = (low + high) / 2
        front = -half
        bm = bmesh.new()
        add_box(bm, cx - w / 2, cx + w / 2, front - PLAQUE_THICK, front, cz - h / 2, cz + h / 2)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        box_uvs(bm, 1.0)
        new_object("Plaque %d" % (place + 1), bm)

        curve = bpy.data.curves.new("Digit %d" % (place + 1), type="FONT")
        curve.body = str(place + 1)
        curve.align_x = "CENTER"
        curve.align_y = "CENTER"
        curve.size = h * DIGIT_SHARE
        curve.extrude = DIGIT_THICK / 2
        digit = bpy.data.objects.new("Digit %d" % (place + 1), curve)
        bpy.context.scene.collection.objects.link(digit)
        digit.rotation_euler = (math.radians(90), 0, 0)  # stood up, facing -Y
        digit.location = (cx, front - PLAQUE_THICK - DIGIT_THICK / 2, cz)
        bpy.context.view_layer.objects.active = digit
        for o in bpy.context.scene.objects:
            o.select_set(o == digit)
        bpy.ops.object.convert(target="MESH")
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)


def build_banner():
    half_w = CLOTH_W / 2
    bottom, top = BANNER_BOTTOM, BANNER_BOTTOM + CLOTH_H

    # The cloth: a gently bowed sheet with some thickness, so it reads from behind as well
    bm = bmesh.new()
    cols, rows = 32, 6
    grid = []
    for r in range(rows + 1):
        row = []
        for c in range(cols + 1):
            u = c / cols
            x = -half_w + u * CLOTH_W
            y = -CLOTH_BULGE * math.sin(math.pi * u)
            z = bottom + r / rows * CLOTH_H
            row.append(bm.verts.new((x, y, z)))
        grid.append(row)
    for r in range(rows):
        for c in range(cols):
            bm.faces.new([grid[r][c], grid[r][c + 1], grid[r + 1][c + 1], grid[r + 1][c]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:  # the face towards the audience (-Y)
        if f.normal.y > 0:
            f.normal_flip()
    bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=CLOTH_THICK)
    box_uvs(bm, 1.0 / CLOTH_W)
    new_object("Cloth", bm)

    # Gold strips along the cloth's top and bottom edges, and the finials
    bm = bmesh.new()
    for z in (bottom, top - TRIM_H):
        add_box(bm, -half_w, half_w, -CLOTH_BULGE - CLOTH_THICK, CLOTH_THICK, z, z + TRIM_H)
    post_x = half_w + POST_GAP + POST_R
    post_top = top + POST_ABOVE
    for side in (-1, 1):
        bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=8, radius=FINIAL_R,
                                  matrix=Matrix.Translation((side * post_x, 0, post_top + FINIAL_R * 0.8)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_uvs(bm, 1.0)
    new_object("Trim", bm)

    # The posts, each in a foot block, and the bar the cloth hangs from
    bm = bmesh.new()
    for side in (-1, 1):
        bmesh.ops.create_cone(bm, cap_ends=True, segments=12, radius1=POST_R, radius2=POST_R * 0.75, depth=post_top,
                              matrix=Matrix.Translation((side * post_x, 0, post_top / 2)))
        add_box(bm, side * post_x - POST_FOOT / 2, side * post_x + POST_FOOT / 2, -POST_FOOT / 2, POST_FOOT / 2, 0, POST_FOOT * 1.2)
    bar = Matrix.Translation((0, 0, top + BAR_R)) @ Matrix.Rotation(math.radians(90), 4, "Y")
    bmesh.ops.create_cone(bm, cap_ends=True, segments=10, radius1=BAR_R, radius2=BAR_R, depth=post_x * 2, matrix=bar)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_uvs(bm, 1.0)
    new_object("Posts", bm)


def build_beam():
    """An open cone from its apex at the origin down to a one metre circle at z = -1. U runs round it, V from the apex
    (0) to the open end (1); the beam's shader fades by V and by how square-on each face is"""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()
    rings = []
    for r in range(BEAM_RINGS + 1):
        t = r / BEAM_RINGS
        ring = []
        for s in range(BEAM_SEGMENTS + 1):
            a = 2 * math.pi * s / BEAM_SEGMENTS
            ring.append(bm.verts.new((math.cos(a) * 0.5 * t, math.sin(a) * 0.5 * t, -t)))
        rings.append(ring)
    for r in range(BEAM_RINGS):
        for s in range(BEAM_SEGMENTS):
            quad = [rings[r][s], rings[r + 1][s], rings[r + 1][s + 1], rings[r][s + 1]]
            if r == 0:
                quad = [rings[0][s], rings[1][s], rings[1][s + 1]]  # the apex: a fan
            face = bm.faces.new(quad)
            for loop in face.loops:
                ri = next(i for i in range(BEAM_RINGS + 1) if loop.vert in rings[i])
                si = rings[ri].index(loop.vert)
                loop[uv].uv = (si / BEAM_SEGMENTS, ri / BEAM_RINGS)
    bmesh.ops.remove_doubles(bm, verts=rings[0], dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:  # outwards
        c = f.calc_center_median()
        if f.normal.x * c.x + f.normal.y * c.y < 0:
            f.normal_flip()
    new_object("Beam", bm)


def export(name):
    """Turns everything half round (see the header), applies it, and writes the FBX"""
    for o in bpy.context.scene.objects:
        o.select_set(True)
        o.rotation_euler.z += math.pi
    bpy.context.view_layer.objects.active = bpy.context.scene.objects[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for o in bpy.context.scene.objects:  # flat shading for the boxes (steps, bands, carpets, plaques), smooth for the round parts
        for poly in o.data.polygons:
            poly.use_smooth = o.name in ("Beam", "Cloth")
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=False, object_types={"MESH"},
                             apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, mesh_smooth_type="FACE", add_leaf_bones=False,
                             bake_anim=False, use_mesh_modifiers=True)
    print("WROTE", name, [o.name for o in bpy.context.scene.objects])


def preview(path):
    clear()
    build_podium()
    build_banner()
    for o in bpy.context.scene.objects:
        m = bpy.data.materials.new(o.name)
        m.diffuse_color = (0.85, 0.65, 0.2, 1) if o.name.startswith(("Plaque", "Trim", "Base Trim")) else \
            (0.5, 0.05, 0.08, 1) if o.name == "Cloth" else (0.05, 0.05, 0.05, 1) if o.name.startswith(("Digit", "Posts")) \
            else (0.3, 0.08, 0.42, 1) if o.name.startswith("Carpet") else (0.36, 0.2, 0.11, 1)
        o.data.materials.append(m)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    bpy.context.scene.collection.objects.link(cam)
    cam.location = (0, -18, 4.5)
    cam.rotation_euler = (math.radians(84), 0, 0)
    cam.data.lens_unit = "FOV"
    cam.data.angle = math.radians(70)
    bpy.context.scene.camera = cam
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    bpy.context.scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(50), 0, math.radians(20))
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "MATERIAL"
    scene.render.resolution_x, scene.render.resolution_y = 1280, 720
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


clear()
make_textures()
clear()
build_podium()
export("Podium")
clear()
build_banner()
export("Banner")
clear()
build_beam()
export("Beam")
if PREVIEW:
    preview(PREVIEW)
