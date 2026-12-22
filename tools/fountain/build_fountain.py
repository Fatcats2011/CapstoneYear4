"""Builds the ghost fountain (a big ghost holding a baby ghost out and up) in Blender, and exports it to the game.

Usage: blender -b --factory-startup --python tools/fountain/build_fountain.py -- [preview folder [view ...]]
Writes Assets/Models/City Center Models/Source~/Ghost_Fountain.blend and the game's "Ghost Fountain/Ghost_Fountain.fbx"
(meshes Fountain and Fountain Water; Foutain.prefab uses both). With a folder, also renders previews into it.

Same space as Fountain.fbx, the model it replaces: 1 unit = 7.93 m in the city, the statue faces +X, the origin is the
centre at ground level and the foot is sunk a little below it. The statue is made from the player ghost's own model.

Textures sit beside the .fbx: the stone sheet is painted by stone_sheet.py (run that first),
and the gold is baked here. Every block is real geometry with its own bevels, and each of its faces is fitted to one of
the sheet's 24 painted faces, picked by where it stands: damp and a little green low down and at the pool, dry above.
"""
import math
import os
import random
import sys
from collections import Counter

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import stone_sheet  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
MODELS = os.path.join(ROOT, "Assets", "Models")
OLD = os.path.join(MODELS, "City Center Models", "Fountain.fbx")
GHOST = os.path.join(MODELS, "Ghost Models", "GHOST_FINAL.fbx")
OLD_STONE = os.path.join(ROOT, "Assets", "Materials", "Textures & Meshes", "Fountain", "Fountain_Stone_BaseColor.png")
OUT = os.path.join(MODELS, "City Center Models", "Source~", "Ghost_Fountain.blend")
FBX = os.path.join(stone_sheet.FOLDER, "Ghost_Fountain.fbx")
GOLD_BASE = os.path.join(stone_sheet.FOLDER, "Fountain_Gold_BaseColor.png")
GOLD_NORMAL = os.path.join(stone_sheet.FOLDER, "Fountain_Gold_Normal.png")
GOLD_SIZE = 1024

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW = ARGS[0] if ARGS else None
ONLY = ARGS[1:]

RNG = random.Random(7)

# Heights and corner radii, in model units
FOOT = -0.0225          # the old model's lowest point
TOP = 1.402             # ...and its highest
STEP1_R, STEP1_Z = 1.19, 0.06
STEP2_R, STEP2_Z = 1.075, 0.135
WALL_R, WALL_Z = 0.965, 0.325
RIM_OUT, RIM_IN, RIM_Z = 1.035, 0.80, 0.405
WATER_Z = 0.358
FLOOR_Z = 0.12
PED_R = 0.30
PED_Z = [0.25, 0.347, 0.495]     # the lower course stops just under the water
CAP_R, CAP_Z = 0.345, 0.545
PLINTH_R, PLINTH_Z = 0.205, 0.568
STATUE_Z = 0.565
SPOUTS = [45, 135, 225, 315]
SPOUT_OUT = 0.045       # how far the spouts' heads stand out from the pedestal, so their horns clear the cap
SINK = 0.004            # how deep their horns are set into the heads
GAP = 0.007             # half a joint

# ---------------------------------------------------------------------------------------------------------- materials


def material(name, colour, metallic=0.0, rough=0.6, emission=None, alpha=1.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*colour, 1)
    b.inputs["Metallic"].default_value = metallic
    b.inputs["Roughness"].default_value = rough
    b.inputs["Alpha"].default_value = alpha
    if emission:
        b.inputs["Emission Color"].default_value = (*emission, 1)
        b.inputs["Emission Strength"].default_value = 1
    m.diffuse_color = (*colour, alpha)
    if alpha < 1:
        m.surface_render_method = "BLENDED"
    return m


def add_image(nt, path, data=False):
    node = nt.nodes.new("ShaderNodeTexImage")
    node.image = bpy.data.images.load(path, check_existing=True)
    if data:
        node.image.colorspace_settings.name = "Non-Color"
    return node


def textured(m, base, normal, strength=1.0):
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    nt.links.new(add_image(nt, base).outputs["Color"], b.inputs["Base Color"])
    bump = nt.nodes.new("ShaderNodeNormalMap")
    bump.inputs["Strength"].default_value = strength
    nt.links.new(add_image(nt, normal, data=True).outputs["Color"], bump.inputs["Color"])
    nt.links.new(bump.outputs["Normal"], b.inputs["Normal"])
    return m


def old_stone_material():
    """The fountain's stone in the game today, for the old fountain beside it."""
    m = material("Old Stone", (0.45, 0.42, 0.37), rough=0.75)
    nt = m.node_tree
    tex = add_image(nt, OLD_STONE)
    mapping = nt.nodes.new("ShaderNodeMapping")
    mapping.inputs["Scale"].default_value = (10, 10, 1)
    coord = nt.nodes.new("ShaderNodeTexCoord")
    nt.links.new(coord.outputs["UV"], mapping.inputs["Vector"])
    nt.links.new(mapping.outputs["Vector"], tex.inputs["Vector"])
    nt.links.new(tex.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"])
    return m


def stream_material():
    """Pale streaks that run down the stream when the timeline plays."""
    m = material("Water Stream", (0.45, 0.85, 0.72), rough=0.15, alpha=0.85)
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    coord = nt.nodes.new("ShaderNodeTexCoord")
    mapping = nt.nodes.new("ShaderNodeMapping")
    mapping.inputs["Scale"].default_value = (7, 1.6, 1)
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 1.6
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.interpolation = "CONSTANT"
    ramp.color_ramp.elements[0].color = (0.16, 0.50, 0.40, 1)
    ramp.color_ramp.elements[1].position = 0.52
    ramp.color_ramp.elements[1].color = (0.75, 1.0, 0.92, 1)
    nt.links.new(coord.outputs["UV"], mapping.inputs["Vector"])
    nt.links.new(mapping.outputs["Vector"], noise.inputs["Vector"])
    nt.links.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], b.inputs["Base Color"])
    nt.links.new(ramp.outputs["Color"], b.inputs["Emission Color"])
    b.inputs["Emission Strength"].default_value = 0.25
    loc = mapping.inputs["Location"]
    loc.default_value = (0, 0, 0)
    loc.keyframe_insert("default_value", index=1, frame=1)
    loc.default_value = (0, -20, 0)
    loc.keyframe_insert("default_value", index=1, frame=241)
    for curve in fcurves(nt):
        for key in curve.keyframe_points:
            key.interpolation = "LINEAR"
    return m


def fcurves(owner):
    action = owner.animation_data.action
    if hasattr(action, "fcurves"):
        return list(action.fcurves)
    return [c for layer in action.layers for strip in layer.strips for bag in strip.channelbags for c in bag.fcurves]


# ------------------------------------------------------------------------------------------------------------- blocks

def middle_of(kind):
    left, low, w, h = stone_sheet.cells(kind, False)[0]
    return left + w / 2, low + h / 2


MORTAR = middle_of("mortar")
INSET = 3 / stone_sheet.SIZE        # keeps a face's edge off its neighbour on the sheet


DECKS = {}


def pick(kinds):
    return kinds if isinstance(kinds, str) else RNG.choice(kinds)


def deal(kind, wide):
    """The next painted face of a kind, dealt from a shuffled deck: every one is used before any comes round again."""
    deck = DECKS.setdefault((kind, wide), [])
    if not deck:
        deck += stone_sheet.cells(kind, wide)
        RNG.shuffle(deck)
    return deck.pop()


def polar(r, degrees):
    a = math.radians(degrees)
    return Vector((r * math.cos(a), r * math.sin(a)))


def add_block(out, poly, z0, z1, along, bevel=0.012, chip=0.0, segments=1, front="dry", top="dry", back=True):
    """One bevelled stone: a flat polygon raised from z0 to z1. `along` is its long direction. The bottom is left open,
    and so is the back (the side facing the fountain's middle) unless it shows. front and top say what is painted on it."""
    bm = bmesh.new()
    low = [bm.verts.new((p.x, p.y, z0)) for p in poly]
    high = [bm.verts.new((p.x, p.y, z1)) for p in poly]
    n = len(poly)
    bm.faces.new(high)
    bm.faces.new(list(reversed(low)))
    for i in range(n):
        bm.faces.new((low[i], low[(i + 1) % n], high[(i + 1) % n], high[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if chip:
        # knock off one of the outer top corners
        corner = max(high, key=lambda v: v.co.to_2d().length + RNG.random() * 0.02).co.copy()
        middle = Vector((sum(p.x for p in poly) / n, sum(p.y for p in poly) / n, (z0 + z1) / 2))
        normal = (corner - middle).normalized()
        normal = (normal + Vector([RNG.uniform(-.25, .25) for _ in range(3)])).normalized()
        cut = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=corner - normal * chip,
                                     plane_no=normal, clear_outer=True)
        edges = [e for e in cut["geom_cut"] if isinstance(e, bmesh.types.BMEdge)]
        bmesh.ops.holes_fill(bm, edges=edges)
    edges = [e for e in bm.edges if not all(v.co.z < z0 + 1e-6 for v in e.verts)]
    bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=segments, profile=0.6, affect="EDGES", clamp_overlap=True)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -0.9], context="FACES")

    along = along.to_3d().normalized()
    across = Vector((-along.y, along.x, 0))
    middle = Vector((sum(p.x for p in poly) / n, sum(p.y for p in poly) / n, (z0 + z1) / 2))
    if not back:
        inward = -Vector((middle.x, middle.y, 0)).normalized()
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.dot(inward) > 0.6], context="FACES")
    axes = (along, across, Vector((0, 0, 1)))
    low = [min((v.co - middle).dot(a) for v in bm.verts) for a in axes]
    span = [max((v.co - middle).dot(a) for v in bm.verts) - lo for a, lo in zip(axes, low)]

    def painted(kind, u, v):
        """A painted face fitted to the block's side: which one, and whether it is turned round."""
        wide = span[u] / span[v] > 1.5 or not stone_sheet.cells(kind, False)
        return deal(kind, wide), RNG.random() < 0.5, u, v
    on_top, on_front = painted(pick(top), 0, 1), painted(pick(front), 0, 2)
    on_end = (on_front[0], on_front[1], 1, 2)
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        f.smooth = True
        a, c, z = abs(f.normal.dot(along)), abs(f.normal.dot(across)), abs(f.normal.z)
        (left, foot, w, h), mirrored, u, v = on_top if z >= max(a, c) else on_front if c >= a else on_end
        for loop in f.loops:
            d = loop.vert.co - middle
            s, t = (d.dot(axes[u]) - low[u]) / span[u], (d.dot(axes[v]) - low[v]) / span[v]
            if mirrored:
                s = 1 - s
            if v == 1:      # on top, the painted foot (dirt, moss) goes to the inner edge
                t = 1 - t
            loop[uv].uv = (left + INSET + s * (w - 2 * INSET), foot + INSET + t * (h - 2 * INSET))
    me = bpy.data.meshes.new("block")
    bm.to_mesh(me)
    bm.free()
    out.from_mesh(me)
    bpy.data.meshes.remove(me)


def side(i):
    """The i-th side of the octagon: the directions of its middle, along it, and its two corners' angles."""
    mid = 45 * i
    return polar(1, mid), polar(1, mid + 90), mid - 22.5, mid + 22.5


APOTHEM = math.cos(math.radians(22.5))
HALF = math.sin(math.radians(22.5))


def ring(out, r_out, r_in, z0, z1, counts, shift=0.0, corner=0.0, bevel=0.012, chips=(), segments=1, jitter=0.0,
         **paint):
    """A course of blocks round the octagon. Each side runs corner to corner, less `corner` at each end."""
    made = 0
    for i in range(8):
        normal, tangent, _, _ = side(i)

        def point(t, r, cut):
            """t from -1 to 1 along the side at corner radius r, `cut` in from the mitre."""
            half = r * HALF - cut
            return normal * (r * APOTHEM) + tangent * (t * half)
        edges = [-1 + 2 * k / counts for k in range(counts + 1)]
        if shift:
            edges = [-1] + [e + shift * 2 / counts for e in edges[:-1]] + [1]
        for a, b in zip(edges, edges[1:]):
            push = RNG.uniform(-jitter, jitter)
            poly = [point(a, r_in, corner), point(b, r_in, corner), point(b, r_out + push, corner),
                    point(a, r_out + push, corner)]
            # open the joints
            poly[0] += tangent * GAP
            poly[3] += tangent * GAP
            poly[1] -= tangent * GAP
            poly[2] -= tangent * GAP
            poly = poly[::-1]
            add_block(out, poly, z0, z1 + RNG.uniform(-jitter, jitter) * 0.4, tangent, bevel,
                      chip=0.035 if made in chips else 0.0, segments=segments, **paint)
            made += 1


def corner_blocks(out, r_out, r_in, reach, z0, z1, bevel, chips=(), segments=1, **paint):
    """Eight blocks wrapped round the corners, reaching `reach` down each side."""
    for i in range(8):
        a = 45 * i + 22.5
        before, after = polar(1, a - 22.5 - 90), polar(1, a + 22.5 + 90)
        outer, inner = polar(r_out, a), polar(r_in, a)
        poly = [inner + before * reach, outer + before * reach, outer, outer + after * reach, inner + after * reach, inner]
        add_block(out, poly, z0, z1, polar(1, a + 90), bevel, chip=0.04 if i in chips else 0.0, segments=segments,
                  **paint)


def add_core(out, r, z0, z1, top=True, inward=False):
    """The dark mortar behind the blocks: an eight-sided drum."""
    uv = out.loops.layers.uv.verify()
    low = [out.verts.new((*polar(r, 45 * i + 22.5), z0)) for i in range(8)]
    high = [out.verts.new((*polar(r, 45 * i + 22.5), z1)) for i in range(8)]
    faces = [out.faces.new((low[i], low[(i + 1) % 8], high[(i + 1) % 8], high[i])) for i in range(8)]
    if inward:
        for f in faces:
            f.normal_flip()
    if top:
        faces.append(out.faces.new(low if inward else high))
    for f in faces:
        for loop in f.loops:
            loop[uv].uv = MORTAR
    return faces


def add_rim_core(out, r_out, r_in, z0, z1):
    """The mortar inside the rim, closed all round. Without it the lamps over the pool shine down through the rim's
    joints, and the light bake spreads that light over the edges of the wall's blocks as bright slivers."""
    uv = out.loops.layers.uv.verify()
    rows = [[out.verts.new((*polar(r, 45 * i + 22.5), z)) for i in range(8)]
            for r, z in ((r_out, z0), (r_out, z1), (r_in, z1), (r_in, z0))]
    for lo, hi in zip(rows, rows[1:] + rows[:1]):
        for i in range(8):
            f = out.faces.new((lo[i], lo[(i + 1) % 8], hi[(i + 1) % 8], hi[i]))
            for loop in f.loops:
                loop[uv].uv = MORTAR


def add_disc(out, r, z0, z1, bevel, seg=32):
    """A round slab. The paint runs round its edge there and back, so it has no seam, and lies flat on its top."""
    uv = out.loops.layers.uv.verify()
    profile = [(r, z0), (r, z1 - bevel), (r - bevel * 0.3, z1 - bevel * 0.3), (r - bevel, z1)]
    rows = [[out.verts.new((*polar(q, 360 * i / seg), z)) for i in range(seg)] for q, z in profile]
    left, foot, w, h = deal("dry", True)
    for k, (lo, hi) in enumerate(zip(rows, rows[1:])):
        for i in range(seg):
            f = out.faces.new((lo[i], lo[(i + 1) % seg], hi[(i + 1) % seg], hi[i]))
            f.smooth = True
            for loop, (a, b) in zip(f.loops, ((i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1))):
                s = abs((a / seg * 4) % 2 - 1)
                loop[uv].uv = (left + w * (0.1 + 0.8 * s), foot + h * (0.15 + 0.75 * b / 3))
    f = out.faces.new(rows[-1])
    f.smooth = True
    left, foot, w, h = deal("dry", False)
    for loop in f.loops:
        c = loop.vert.co / r * 0.38
        loop[uv].uv = (left + w * (0.5 + c.x), foot + h * (0.5 + c.y))


def finish(bm, name, mats, sharp=None):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    for m in mats:
        me.materials.append(m)
    if sharp is not None:
        for f in me.polygons:
            f.use_smooth = True
        me.set_sharp_from_angle(angle=math.radians(sharp))
    return ob


def weighted(ob):
    mod = ob.modifiers.new("Weighted Normal", "WEIGHTED_NORMAL")
    mod.weight = 80
    mod.keep_sharp = True
    apply_all(ob)


def apply_all(ob):
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    for mod in list(ob.modifiers):
        bpy.ops.object.modifier_apply(modifier=mod.name)


def build_basin(stone):
    bm = bmesh.new()
    bm.loops.layers.uv.new("UVMap")
    ring(bm, STEP1_R, STEP2_R - 0.10, FOOT, STEP1_Z, 3, bevel=0.016, chips=(4, 11, 20), jitter=0.004,
         front=["moss", "moss", "dry"], top=["dry", "dry", "moss"], back=False)
    ring(bm, STEP2_R, WALL_R - 0.10, STEP1_Z - 0.03, STEP2_Z, 3, shift=0.5, bevel=0.014, chips=(9, 25), jitter=0.004,
         front=["moss", "dry", "dry"], top=["dry", "moss"], back=False)
    middle = (STEP2_Z + WALL_Z) / 2
    ring(bm, WALL_R, WALL_R - 0.08, STEP2_Z - 0.02, middle, 3, corner=0.040, bevel=0.012, jitter=0.003,
         front=["moss", "dry"], back=False)
    ring(bm, WALL_R, WALL_R - 0.08, middle + GAP, WALL_Z + 0.008, 3, shift=0.5, corner=0.040, bevel=0.012,
         jitter=0.003, front=["streak", "streak", "dry"], back=False)
    # the posts at the corners, and the rim with its own corner stones
    corner_blocks(bm, WALL_R + 0.045, WALL_R - 0.08, 0.075, STEP2_Z - 0.02, WALL_Z, 0.014, chips=(3,),
                  front=["moss", "dry"], back=False)
    reach = 0.15
    corner_blocks(bm, RIM_OUT, RIM_IN, reach, WALL_Z, RIM_Z + 0.012, 0.02, chips=(1, 6), segments=2,
                  front=["dry", "streak"])
    for i in range(8):
        normal, tangent, _, _ = side(i)
        h_out, h_in = RIM_OUT * HALF - reach - GAP * 2, RIM_IN * HALF - reach - GAP * 2
        split = RNG.uniform(-0.05, 0.05)
        for a, b in ((-1, 0), (0, 1)):
            t = [split + GAP if a == 0 else None, split - GAP if b == 0 else None]
            left = lambda h: t[0] if t[0] is not None else -h
            right = lambda h: t[1] if t[1] is not None else h
            poly = [normal * RIM_OUT * APOTHEM + tangent * left(h_out), normal * RIM_OUT * APOTHEM + tangent * right(h_out),
                    normal * RIM_IN * APOTHEM + tangent * right(h_in), normal * RIM_IN * APOTHEM + tangent * left(h_in)]
            add_block(bm, poly, WALL_Z, RIM_Z + RNG.uniform(-0.003, 0.003), tangent, 0.018,
                      chip=0.03 if (i, a) in ((2, 0), (5, -1)) else 0.0, segments=2, front=["dry", "streak"])
    # mortar behind it all, and the inside of the bowl
    add_core(bm, STEP1_R - 0.02, FOOT, STEP1_Z - 0.012)
    add_core(bm, STEP2_R - 0.02, STEP1_Z - 0.02, STEP2_Z - 0.012)
    # nearly flush with the wall, like the town's own stonework, so no lamplight shows on the blocks' ends
    add_core(bm, WALL_R - 0.008, STEP2_Z - 0.02, WALL_Z + 0.02, top=False)
    add_rim_core(bm, RIM_OUT - 0.03, RIM_IN + 0.012, WALL_Z + 0.002, RIM_Z - 0.03)
    # the bowl shows through the water: slabs on its floor and a course round its wall
    add_core(bm, RIM_IN + 0.02, FLOOR_Z - 0.012, WALL_Z + 0.03, inward=True)
    ring(bm, RIM_IN + 0.01, PED_R + 0.22, FLOOR_Z - 0.03, FLOOR_Z, 2, bevel=0.010)
    ring(bm, PED_R + 0.21, PED_R - 0.05, FLOOR_Z - 0.03, FLOOR_Z, 1, bevel=0.010)
    ob = finish(bm, "Basin", [stone])
    weighted(ob)
    return ob


def build_pedestal(stone):
    bm = bmesh.new()
    bm.loops.layers.uv.new("UVMap")
    ring(bm, PED_R, PED_R - 0.07, PED_Z[0], PED_Z[1], 2, bevel=0.009, jitter=0.003, front="wet", back=False)
    ring(bm, PED_R, PED_R - 0.07, PED_Z[1] + GAP, PED_Z[2], 1, bevel=0.009, jitter=0.003, front="wet",
         back=False)
    ring(bm, CAP_R, 0.06, PED_Z[2], CAP_Z, 1, bevel=0.014, chips=(3,), segments=2,
         front=["dry", "streak"])
    add_disc(bm, PLINTH_R, CAP_Z - 0.012, PLINTH_Z, 0.008)
    add_core(bm, PED_R - 0.012, FLOOR_Z, PED_Z[2] + 0.01, top=False)
    add_core(bm, CAP_R - 0.02, PED_Z[2], CAP_Z - 0.010)
    ob = finish(bm, "Pedestal", [stone])
    weighted(ob)
    return ob


# ------------------------------------------------------------------------------------------------------------- ghosts


class Ghost:
    """The player ghost's model: its body with the horns on, one of its floating hands, and its horns alone. Faces +X."""

    def __init__(self):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=GHOST)
        ob = [o for o in bpy.data.objects if o not in before and o.type == "MESH"][0]
        me = ob.data
        me.transform(Matrix.Diagonal((*ob.scale, 1)))
        names = [m.name.split(".")[0] for m in me.materials]
        self.crease_horns(me, names)
        seam = {i for e in me.edges if e.use_edge_sharp for i in e.vertices}
        self.horn_seam = [me.vertices[i].co.copy() for i in seam]       # round the base of both horns
        half = [c for c in self.horn_seam if c.y > 0]
        self.horn_base = sum(half, Vector()) / len(half)                # the middle of the +Y one's
        self.body = self.part(me, lambda p: names[p.material_index] in ("Body", "Horn"), biggest=True)
        self.horns = self.part(me, lambda p: names[p.material_index] == "Horn")
        hand = [v.index for v in me.vertices if v.co.x > 0.4 and v.co.y > 0.45]
        keep = set(hand)
        self.hand = self.part(me, lambda p: all(i in keep for i in p.vertices))
        middle = sum((me.vertices[i].co for i in hand), Vector()) / len(hand)
        self.hand.transform(Matrix.Translation(-middle))
        bpy.data.objects.remove(ob)
        co = [v.co for v in self.body.vertices]
        self.low, self.high = min(c.z for c in co), max(c.z for c in co if abs(c.y) < 0.4)
        self.height = self.high - self.low
        band = [c.x for c in co if abs(c.z - (self.low + self.height * 0.7)) < 0.25]
        self.x = (min(band) + max(band)) / 2

    @staticmethod
    def crease_horns(me, names):
        """Marks the line where each horn meets the head as hard, so smoothing keeps the horns' shape."""
        bm = bmesh.new()
        bm.from_mesh(me)
        crease = bm.edges.layers.float.get("crease_edge") or bm.edges.layers.float.new("crease_edge")
        for e in bm.edges:
            hard = {names[f.material_index] for f in e.link_faces} == {"Body", "Horn"}
            e.smooth = not hard
            e[crease] = 1.0 if hard else 0.0
        bm.to_mesh(me)
        bm.free()

    @staticmethod
    def part(me, keep, biggest=False):
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        drop = [f for f, p in zip(bm.faces, me.polygons) if not keep(p)]
        bmesh.ops.delete(bm, geom=drop, context="FACES")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        if biggest:     # the hands are bodies too: keep the ghost itself
            left, groups = set(bm.verts), []
            while left:
                stack, group = [left.pop()], []
                while stack:
                    v = stack.pop()
                    group.append(v)
                    for e in v.link_edges:
                        o = e.other_vert(v)
                        if o in left:
                            left.discard(o)
                            stack.append(o)
                groups.append(group)
            groups.sort(key=len)
            bmesh.ops.delete(bm, geom=[v for g in groups[:-1] for v in g], context="VERTS")
        bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        out = bpy.data.meshes.new("part")
        bm.to_mesh(out)
        bm.free()
        return out

    def lean(self, p, angle):
        """Bends a point back by up to `angle` (radians) at the top of the head: the foot and the tail stay put."""
        if not angle:
            return Vector(p)
        k = angle / self.height
        h = max(p.z - self.low, 0)
        dx = p.x - self.x
        return Vector((self.x - (1 - math.cos(k * h)) / k + dx * math.cos(k * h), p.y,
                       self.low + math.sin(k * h) / k + dx * math.sin(k * h) + min(p.z - self.low, 0)))


def smooth_part(me, tris):
    """A finer copy of one of the ghost's low-poly parts, at about this many triangles."""
    ob = bpy.data.objects.new("part", me.copy())
    bpy.context.scene.collection.objects.link(ob)
    ob.modifiers.new("Subdivision", "SUBSURF").levels = 1
    apply_all(ob)
    ob.data.calc_loop_triangles()
    ob.modifiers.new("Decimate", "DECIMATE").ratio = min(1, tris / len(ob.data.loop_triangles))
    apply_all(ob)
    out = ob.data
    bpy.data.objects.remove(ob)
    return out


def ghost_statue(ghost, name, mats, place, lean, hand, look, tris, hand_tris):
    """The ghost's own body, horns and floating hands. hand is (where, where the fingers point, where the palm faces,
    size) for the hand on +Y, in the ghost's space after the lean; the other one mirrors it."""
    bm = bmesh.new()
    bm.from_mesh(smooth_part(ghost.body, tris))
    for v in bm.verts:
        v.co = ghost.lean(v.co, lean)
    where, fingers, palm, size = hand
    f = fingers.normalized()
    up = -(palm - f * palm.dot(f)).normalized()     # the back of the hand; the model's palm faces down
    turn = Matrix((f, up.cross(f), up)).transposed().to_4x4()
    mitt = smooth_part(ghost.hand, hand_tris)
    for sign in (1, -1):
        one = mitt.copy()
        one.transform(Matrix.Diagonal((1, sign, 1, 1)) @ Matrix.Translation(where) @ turn @ Matrix.Scale(size, 4))
        if sign < 0:
            one.flip_normals()
        bm.from_mesh(one)
    for f in bm.faces:
        f.smooth = True
        f.material_index = 0
    for sign in (-1, 1):
        eye(bm, Vector((0.0, sign * 0.40, 0.034)), Vector((0.25, 0.325, 0.547)), look, lambda p: ghost.lean(p, lean))
    bm.transform(place)
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for loop in f.loops:
            loop[uv].uv = (0.5, 0.5)
    return finish(bm, name, mats)


def cap(bm, centre, radii, direction, size, lift, index, warp, seg=20, rings=4):
    """A round patch lying on an ellipsoid: a pupil or a glint."""
    d = direction.normalized()
    side_ = d.cross(Vector((0, 0, 1))).normalized()
    up = side_.cross(d)

    def vert(k, s):
        a, turn = size * k / rings, 2 * math.pi * s / seg
        q = d * math.cos(a) + (side_ * math.cos(turn) + up * math.sin(turn)) * math.sin(a)
        rise = lift if k < rings else 1 + (lift - 1) * 0.55
        return bm.verts.new(warp(centre + Vector((q.x * radii.x, q.y * radii.y, q.z * radii.z)) * rise))
    hub = vert(0, 0)
    loops = [[vert(k, s) for s in range(seg)] for k in range(1, rings + 1)]
    faces = [bm.faces.new((hub, loops[0][s], loops[0][(s + 1) % seg])) for s in range(seg)]
    for lo, hi in zip(loops, loops[1:]):
        faces += [bm.faces.new((lo[s], hi[s], hi[(s + 1) % seg], lo[(s + 1) % seg])) for s in range(seg)]
    out = warp(centre + d * 5) - warp(centre)
    for f in faces:
        f.normal_update()
        if f.normal.dot(out) < 0:
            f.normal_flip()
        f.smooth = True
        f.material_index = index


def eye(bm, centre, radii, look, warp):
    made = bmesh.ops.create_uvsphere(bm, u_segments=18, v_segments=11, radius=1)["verts"]
    for f in {f for v in made for f in v.link_faces}:
        f.smooth = True
        f.material_index = 1
    for v in made:
        v.co = warp(centre + Vector((v.co.x * radii.x, v.co.y * radii.y, v.co.z * radii.z)))
    cap(bm, centre, radii, look, 0.66, 1.035, 2, warp)
    cap(bm, centre, radii, look + Vector((0, 0.24, 0.30)), 0.17, 1.075, 1, warp, seg=10, rings=2)


def build_statue(gold, white, black):
    """The big ghost holds the baby out in front of it and above its head; the two look at each other."""
    ghost = Ghost()
    lean = 0.36
    ratio = 0.60
    H, low, cx = ghost.height, ghost.low, ghost.x
    crown = ghost.lean(Vector((cx, 0, ghost.high)), lean)
    # the baby's middle, in the big ghost's space; it is turned round to face its parent and tips its head down to it
    held = Vector((cx + 1.48, 0, crown.z + 0.16 + ratio * H / 2))
    nod = math.radians(20)
    hold = (Matrix.Translation(held) @ Matrix.Rotation(math.pi, 4, "Z") @ Matrix.Rotation(nod, 4, "Y")
            @ Matrix.Scale(ratio, 4) @ Matrix.Translation((-cx, 0, -(low + H / 2))))
    # the big ghost's hands hold its sides from below, reaching out and up; the baby's own reach for its parent
    grip = (Vector((held.x - 0.06, ratio * 0.98 + 0.13, held.z - ratio * H * 0.27)),
            Vector((0.80, 0.16, 1)), Vector((0, -1, 0.38)), 1.15)
    wave = (Vector((cx + 1.62, 1.46, low + H * 0.37)), Vector((1, 0.22, 0.46)), Vector((0.42, -0.25, -1)), 1.12)

    # everything is in the big ghost's units, then scaled so the baby's horns end at TOP
    total = max((hold @ v.co).z for v in ghost.horns.vertices) - low
    s = (TOP - STATUE_Z) / total
    centre = cx - 0.10
    base = Matrix.Translation((0, 0, STATUE_Z)) @ Matrix.Scale(s, 4) @ Matrix.Translation((-centre, 0, -low))
    baby = base @ hold
    mats = [gold, white, black]
    big = ghost_statue(ghost, "Big Ghost", mats, base, lean, grip, Vector((1, 0, 0.70)), 3600, 560)
    small = ghost_statue(ghost, "Baby Ghost", mats, baby, 0.0, wave, Vector((1, 0, 0.02)), 2200, 320)
    return ghost, big, small


# ------------------------------------------------------------------------------------------------------ spouts, water


def build_spouts(ghost, stone, gold, black):
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    left, foot, wide, high = stone_sheet.cells("wet", False)[0]
    for angle in SPOUTS:
        part = bmesh.new()
        centre, radii = Vector((0, 0, 0)), Vector((0.070, 0.074, 0.076))
        for v in bmesh.ops.create_uvsphere(part, u_segments=16, v_segments=10, radius=1)["verts"]:
            v.co = Vector((v.co.x * radii.x, v.co.y * radii.y, v.co.z * radii.z))
        for f in part.faces:
            f.smooth = True
        same = lambda p: Vector(p)
        for sign in (-1, 1):
            cap(part, centre, radii, Vector((1, sign * 0.42, 0.34)), 0.27, 1.02, 2, same, seg=14, rings=3)
        # the open mouth and its lip
        cap(part, centre, radii, Vector((1, 0, -0.38)), 0.36, 1.02, 2, same, seg=16, rings=3)
        d = Vector((1, 0, -0.38)).normalized()
        side_, up = Vector((0, 1, 0)), d.cross(Vector((0, 1, 0)))
        seg, tube, rings = 16, 6, []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            q = d * math.cos(0.40) + (side_ * math.cos(a) + up * math.sin(a)) * math.sin(0.40)
            p = Vector((q.x * radii.x, q.y * radii.y, q.z * radii.z))
            outward = (side_ * math.cos(a) + up * math.sin(a))
            rings.append([part.verts.new(p + (outward * math.cos(b) + d * math.sin(b)) * 0.0085)
                          for b in (2 * math.pi * j / tube for j in range(tube))])
        lip = [part.faces.new((rings[i][j], rings[(i + 1) % seg][j], rings[(i + 1) % seg][(j + 1) % tube],
                               rings[i][(j + 1) % tube])) for i in range(seg) for j in range(tube)]
        bmesh.ops.recalc_face_normals(part, faces=lip)
        for f in lip:
            f.smooth = True
        # the player ghost's horns, in gold, each with its base sunk into the head
        for sign in (-1, 1):
            horn = bmesh.new()
            horn.from_mesh(ghost.horns)
            bmesh.ops.delete(horn, geom=[v for v in horn.verts if v.co.y * sign < 0], context="VERTS")
            q = Vector((0.30, sign * 0.62, 0.72)).normalized()
            seat = Vector((q.x * radii.x, q.y * radii.y, q.z * radii.z))
            normal = Vector((q.x / radii.x, q.y / radii.y, q.z / radii.z)).normalized()
            rim = [v for v in horn.verts if any((v.co - c).length < 1e-4 for c in ghost.horn_seam)]
            base = Vector((ghost.horn_base.x, ghost.horn_base.y * sign, ghost.horn_base.z))
            horn.transform(Matrix.Translation(seat - normal * SINK) @ Matrix.Scale(0.070, 4) @ Matrix.Translation(-base))
            # fit the base to the head: every corner of it just under the surface
            for v in rim:
                deep = math.sqrt(sum((v.co[i] / radii[i]) ** 2 for i in range(3)))
                v.co *= 0.96 / deep
            print("HORN", len(rim), "base corners set into the head")
            for f in horn.faces:
                f.smooth = True
                f.material_index = 1
            tmp = bpy.data.meshes.new("horn")
            horn.to_mesh(tmp)
            horn.free()
            part.from_mesh(tmp)
        # the wet line runs round the head at the height it does on the pedestal
        layer = part.loops.layers.uv.verify()
        for f in part.faces:
            for loop in f.loops:
                c = loop.vert.co
                turn = 0.5 + math.atan2(c.y, max(c.x, 0.012)) / math.pi * (1 if angle in SPOUTS[::2] else -1) * 0.9
                loop[layer].uv = (left + wide * (0.08 + 0.84 * turn), foot + high * (0.03 + 0.80 * (c.z / radii.z + 1) / 2))
        out = polar(PED_R * APOTHEM + SPOUT_OUT, angle)
        part.transform(Matrix.Translation((out.x, out.y, 0.418)) @ Matrix.Rotation(math.radians(angle), 4, "Z"))
        me = bpy.data.meshes.new("spout")
        part.to_mesh(me)
        part.free()
        bm.from_mesh(me)
    return finish(bm, "Spouts", [stone, gold, black])


def build_water(stream, foam, pool):
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    start, reach = PED_R * APOTHEM + SPOUT_OUT + 0.054, 0.20
    mouth_z = 0.394
    for angle in SPOUTS:
        out, across = polar(1, angle).to_3d(), polar(1, angle + 90).to_3d()
        rows, count, seg = [], 12, 10
        for i in range(count + 1):
            t = i / count
            p = out * (start + reach * t) + Vector((0, 0, mouth_z + 0.035 * t - (mouth_z + 0.035 - WATER_Z + 0.01) * t * t))
            wide, thick = 0.017 + 0.016 * t, 0.012 + 0.006 * t
            slope = 0.035 - 2 * (mouth_z + 0.035 - WATER_Z + 0.01) * t
            forward = (out * reach + Vector((0, 0, slope))).normalized()
            up = forward.cross(across)
            rows.append([bm.verts.new(p + across * math.cos(a) * wide + up * math.sin(a) * thick)
                         for a in (2 * math.pi * j / seg for j in range(seg))])
        for i in range(count):
            for j in range(seg):
                f = bm.faces.new((rows[i][j], rows[i][(j + 1) % seg], rows[i + 1][(j + 1) % seg], rows[i + 1][j]))
                f.smooth = True
                for loop, (a, b) in zip(f.loops, ((i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j))):
                    loop[uv].uv = (b / seg, a / count)
        # ripples where it lands
        land = out * (start + reach)
        for radius, width, z in ((0.050, 0.014, 0.006), (0.095, 0.008, 0.003)):
            seg2 = 24
            inner, outer = [], []
            for j in range(seg2):
                a = 2 * math.pi * j / seg2
                wob = 1 + 0.06 * math.sin(3 * a + angle)
                e = Vector((math.cos(a), math.sin(a), 0))
                inner.append(bm.verts.new(land + e * radius * wob + Vector((0, 0, WATER_Z + z))))
                outer.append(bm.verts.new(land + e * (radius * wob + width) + Vector((0, 0, WATER_Z + 0.001))))
            for j in range(seg2):
                f = bm.faces.new((inner[j], outer[j], outer[(j + 1) % seg2], inner[(j + 1) % seg2]))
                f.material_index = 1
                for loop, across_ in zip(f.loops, (0, 1, 1, 0)):
                    loop[uv].uv = (radius * 10, across_)
    # a thin line of foam where the pool meets the rim and the pedestal
    for radius, sign in ((RIM_IN + 0.004, -1), (PED_R + 0.004, 1)):
        loops, count = ([], []), 12
        for i in range(8):
            a, b = polar(radius, 45 * i + 22.5), polar(radius, 45 * i + 67.5)
            for k in range(count):
                p = a.lerp(b, k / count)
                n = i * count + k
                wide = 0.010 + 0.005 * math.sin(n * 0.9) + 0.004 * math.sin(n * 2.3 + 1)
                loops[0].append(bm.verts.new((*p, WATER_Z + 0.0015)))
                loops[1].append(bm.verts.new((*(p + p.normalized() * sign * wide), WATER_Z + 0.0015)))
        n = len(loops[0])
        for k in range(n):
            f = bm.faces.new((loops[0][k], loops[0][(k + 1) % n], loops[1][(k + 1) % n], loops[1][k]))
            f.material_index = 1
            for loop, (along, across_) in zip(f.loops, ((k, 0), (k + 1, 0), (k + 1, 1), (k, 1))):
                loop[uv].uv = (along / n * 8, across_)
            f.normal_update()
            if f.normal.z < 0:
                f.normal_flip()
    bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if f.material_index == 0])
    streams = finish(bm, "Water Streams", [stream, foam])
    bm = bmesh.new()
    bm.faces.new([bm.verts.new((*polar(RIM_IN + 0.015, 45 * i + 22.5), WATER_Z)) for i in range(8)])
    return streams, finish(bm, "Water Pool", [pool])


# ------------------------------------------------------------------------------------------------------ small details


def add_torus(bm, major, minor, place, seg, tube, index):
    rows = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        e = Vector((math.cos(a), math.sin(a), 0))
        rows.append([bm.verts.new(place @ (e * (major + minor * math.cos(b)) + Vector((0, 0, minor * math.sin(b)))))
                     for b in (2 * math.pi * j / tube for j in range(tube))])
    faces = [bm.faces.new((rows[i][j], rows[(i + 1) % seg][j], rows[(i + 1) % seg][(j + 1) % tube],
                           rows[i][(j + 1) % tube])) for i in range(seg) for j in range(tube)]
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    for f in faces:
        f.smooth = True
        f.material_index = index


def build_details(gold):
    """A gold band round the statue's plinth, and the coins people have thrown in for luck."""
    bm = bmesh.new()
    bm.loops.layers.uv.new("UVMap")
    add_torus(bm, PLINTH_R + 0.001, 0.0065, Matrix.Translation((0, 0, CAP_Z + 0.007)), 32, 6, 0)
    rng = random.Random(21)

    def coin(x, y, z, lean):
        r, thick = rng.uniform(0.016, 0.019), 0.006
        turn = Matrix.Rotation(rng.uniform(0, 6.28), 4, "Z") @ Matrix.Rotation(lean, 4, "X")
        place = Matrix.Translation((x, y, z + thick / 2 + abs(math.sin(lean)) * r)) @ turn
        edge = [Vector((math.cos(a), math.sin(a), 0)) for a in (2 * math.pi * i / 12 for i in range(12))]
        rings = [[bm.verts.new(place @ (e * q + Vector((0, 0, h)))) for e in edge]
                 for q, h in ((r, -thick / 2), (r, thick / 2), (r * 0.80, thick / 2), (r * 0.74, thick / 2 - 0.0015))]
        for lo, hi in zip(rings, rings[1:]):
            for i in range(12):
                bm.faces.new((lo[i], lo[(i + 1) % 12], hi[(i + 1) % 12], hi[i]))
        bm.faces.new(rings[-1])
    placed = []
    while len(placed) < 22:
        p = polar(math.sqrt(rng.uniform(0.40 ** 2, 0.70 ** 2)), rng.uniform(0, 360))
        if all((p - q).length > 0.045 for q in placed):
            placed.append(p)
            coin(p.x, p.y, FLOOR_Z + 0.001, rng.choice((0, 0, 0.12, 0.2)))
    for r, a, lean in ((0.845, 8, 0), (0.872, 11.2, 0), (0.862, -27, 0), (0.85, 163, 0)):     # left on the rim
        p = polar(r, a)
        coin(p.x, p.y, RIM_Z + (0.012 if a == -27 else 0.002), lean)
    return finish(bm, "Gold Details", [gold])


# --------------------------------------------------------------------------------------------------------------- gold


def split_faces(obs, keep):
    """One mesh of only the faces for which keep(material name) holds, in object and face order."""
    bm = bmesh.new()
    for ob in obs:
        part = bmesh.new()
        part.from_mesh(ob.data)
        names = [m.name for m in ob.data.materials]
        bmesh.ops.delete(part, geom=[f for f in part.faces if not keep(names[f.material_index])], context="FACES")
        for f in part.faces:
            f.material_index = 0
        me = bpy.data.meshes.new("part")
        part.to_mesh(me)
        part.free()
        bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    return bm


def bake_gold(obs, gold):
    """Bakes the gold's aged colour and its hand-beaten dents over every gold face, then puts them on the gold."""
    work = material("Bake", (1, 1, 1), metallic=0.0, rough=0.5)
    skin = finish(split_faces(obs, lambda n: n == "Gold"), "Bake Gold", [work])
    rest = finish(split_faces(obs, lambda n: n != "Gold"), "Bake Rest", [work])
    for ob in obs:
        ob.hide_render = True

    bpy.ops.object.select_all(action="DESELECT")
    skin.select_set(True)
    bpy.context.view_layer.objects.active = skin
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(70), island_margin=0.004)
    bpy.ops.object.mode_set(mode="OBJECT")

    nt = work.node_tree
    new, link = nt.nodes.new, nt.links.new
    bsdf, out = nt.nodes["Principled BSDF"], nt.nodes["Material Output"]
    coord = new("ShaderNodeTexCoord")

    def noise(scale, stretch=(1, 1, 1), detail=2.0):
        m = new("ShaderNodeMapping")
        m.inputs["Scale"].default_value = stretch
        n = new("ShaderNodeTexNoise")
        n.inputs["Scale"].default_value, n.inputs["Detail"].default_value = scale, detail
        link(coord.outputs["Object"], m.inputs["Vector"])
        link(m.outputs["Vector"], n.inputs["Vector"])
        return n.outputs["Fac"]

    def ramp(value, lo, hi, a=0.0, b=1.0):
        n = new("ShaderNodeMapRange")
        n.interpolation_type = "SMOOTHSTEP"
        for key, v in (("From Min", lo), ("From Max", hi), ("To Min", a), ("To Max", b)):
            n.inputs[key].default_value = v
        link(value, n.inputs["Value"])
        return n.outputs["Result"]

    def maths(op, a, b):
        n = new("ShaderNodeMath")
        n.operation, n.use_clamp = op, True
        for i, v in enumerate((a, b)):
            if isinstance(v, (int, float)):
                n.inputs[i].default_value = v
            else:
                link(v, n.inputs[i])
        return n.outputs["Value"]

    def mix(factor, a, b):
        n = new("ShaderNodeMix")
        n.data_type = "RGBA"
        link(factor, n.inputs["Factor"])
        for key, v in ((6, a), (7, b)):
            if isinstance(v, tuple):
                n.inputs[key].default_value = (*v, 1)
            else:
                link(v, n.inputs[key])
        return n.outputs[2]
    hollow = new("ShaderNodeAmbientOcclusion")
    hollow.samples = 16
    hollow.inputs["Distance"].default_value = 0.06
    creases = ramp(hollow.outputs["AO"], 0.92, 0.35)
    patches = ramp(noise(7), 0.44, 0.66, 0, 0.30)
    runs = ramp(noise(16, (1, 1, 0.12)), 0.54, 0.74, 0, 0.34)       # where the rain has run down it
    tarnish = maths("ADD", maths("MULTIPLY", creases, 0.85), maths("MAXIMUM", patches, runs))
    colour = mix(tarnish, (1.0, 0.53, 0.07), (0.36, 0.135, 0.020))
    geometry = new("ShaderNodeNewGeometry")
    rubbed = maths("MULTIPLY", ramp(geometry.outputs["Pointiness"], 0.515, 0.60), ramp(noise(30), 0.35, 0.6, 0.3, 0.8))
    colour = mix(rubbed, colour, (1.0, 0.70, 0.24))
    glow = new("ShaderNodeEmission")
    link(colour, glow.inputs["Color"])

    dents = new("ShaderNodeTexVoronoi")
    dents.feature = "SMOOTH_F1"
    dents.inputs["Scale"].default_value = 36
    dents.inputs["Smoothness"].default_value = 0.7
    link(coord.outputs["Object"], dents.inputs["Vector"])
    bump = new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.17
    bump.inputs["Distance"].default_value = 0.010
    link(dents.outputs["Distance"], bump.inputs["Height"])
    link(bump.outputs["Normal"], bsdf.inputs["Normal"])

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 12
    scene.render.bake.margin = 6
    bpy.ops.object.select_all(action="DESELECT")
    skin.select_set(True)
    bpy.context.view_layer.objects.active = skin
    for path, kind, shader in ((GOLD_BASE, "EMIT", glow.outputs[0]), (GOLD_NORMAL, "NORMAL", bsdf.outputs[0])):
        link(shader, out.inputs["Surface"])
        image = bpy.data.images.new(os.path.basename(path), GOLD_SIZE, GOLD_SIZE)
        if kind == "NORMAL":
            image.colorspace_settings.name = "Non-Color"
        node = new("ShaderNodeTexImage")
        node.image = image
        nt.nodes.active = node
        bpy.ops.object.bake(type=kind)
        image.filepath_raw, image.file_format = path, "PNG"
        image.save()
        nt.nodes.remove(node)
        bpy.data.images.remove(image)

    # hand the unwrap back to the real gold faces
    laid = iter([d.uv.copy() for d in skin.data.uv_layers.active.data])
    for ob in obs:
        ob.hide_render = False
        names = [m.name for m in ob.data.materials]
        uv = ob.data.uv_layers.active.data
        for p in ob.data.polygons:
            if names[p.material_index] == "Gold":
                for i in p.loop_indices:
                    uv[i].uv = next(laid)
    assert next(laid, None) is None, "every baked corner is used once"
    for ob in (skin, rest):
        bpy.data.objects.remove(ob)
    bpy.data.materials.remove(work)
    textured(gold, GOLD_BASE, GOLD_NORMAL)


# -------------------------------------------------------------------------------------------------------------- scene


def aim(ob, target):
    ob.rotation_euler = (Vector(target) - ob.location).to_track_quat("-Z", "Y").to_euler()


def light(name, kind, energy, colour, location, target, size=1.0):
    data = bpy.data.lights.new(name, kind)
    data.energy, data.color = energy, colour
    if kind == "AREA":
        data.size = size
    ob = bpy.data.objects.new(name, data)
    ob.location = location
    aim(ob, target)
    return ob


def dress_scene():
    """Lights, ground and a camera for looking at it, in their own collection: none of this goes to the game."""
    scene = bpy.context.scene
    show = bpy.data.collections.new("Viewing only (not exported)")
    scene.collection.children.link(show)
    world = bpy.data.worlds.new("Dusk")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.16, 0.18, 0.34, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.9
    scene.world = world
    sun = light("Moon", "SUN", 2.6, (0.86, 0.88, 1.0), (3, -3, 5), (0, 0, 0.4))
    sun.data.angle = 0.05
    for ob in (sun, light("Warm Fill", "AREA", 45, (1.0, 0.72, 0.42), (3.2, 2.6, 1.8), (0, 0, 0.7), 2.0),
               light("Rim Light", "AREA", 60, (0.55, 0.45, 1.0), (-3.2, 1.0, 3.0), (0, 0, 0.8), 2.0)):
        show.objects.link(ob)
    me = bpy.data.meshes.new("Ground")
    me.from_pydata([(-30, -30, 0), (30, -30, 0), (30, 30, 0), (-30, 30, 0)], [], [(0, 1, 2, 3)])
    me.materials.append(material("Ground", (0.13, 0.11, 0.17), rough=0.9))
    show.objects.link(bpy.data.objects.new("Ground", me))
    cam = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    cam.data.lens = 50
    cam.location = (4.0, -2.3, 1.75)
    aim(cam, (0, 0, 0.60))
    show.objects.link(cam)
    scene.camera = cam
    scene.frame_start, scene.frame_end = 1, 240
    scene.render.engine = "BLENDER_EEVEE"
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = 1100, 900
    return show, cam


def old_fountain(looks):
    """The fountain it replaces, hidden, beside the new one for a size check."""
    group = bpy.data.collections.new("Old fountain (size check)")
    bpy.context.scene.collection.children.link(group)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=OLD)
    ob = [o for o in bpy.data.objects if o not in before][0]
    for c in list(ob.users_collection):
        c.objects.unlink(ob)
    group.objects.link(ob)
    ob.name = "Old Fountain"
    for i, m in enumerate(ob.data.materials):
        ob.data.materials[i] = looks[m.name.split(".")[0]]
    ob.location = (0, 2.7, 0)
    return group, ob


def open_ready():
    """The file opens on the fountain, lit, through the camera."""
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == "VIEW_3D":
                space = area.spaces.active
                # Blender drops RENDERED to plain grey on load; this keeps, and looks the same
                space.shading.type = "MATERIAL"
                space.shading.use_scene_lights = space.shading.use_scene_world = True
                space.overlay.show_overlays = False
                space.region_3d.view_perspective = "PERSP"
                space.region_3d.view_location = (0, 0, 0.62)
                space.region_3d.view_distance = 4.2
                space.region_3d.view_rotation = bpy.context.scene.camera.rotation_euler.to_quaternion()


def bounds(obs):
    cs = [ob.matrix_world @ v.co for ob in obs for v in ob.data.vertices]
    return [min(c[i] for c in cs) for i in range(3)], [max(c[i] for c in cs) for i in range(3)]


def tri_count(obs):
    total = 0
    for ob in obs:
        ob.data.calc_loop_triangles()
        total += len(ob.data.loop_triangles)
    return total


def export(solid, water):
    """The game's model: two meshes, with their materials in the order Foutain.prefab lists them. Gold comes first: the
    retired tutorial scene puts its own gold on the fountain's first material."""
    made = []
    for name, obs, order in (("Fountain", solid, ("Gold", "Stone", "Eye White", "Eye Black")),
                             ("Fountain Water", water, ("Water Pool", "Foam", "Water Stream"))):
        whole = bpy.data.objects.new(name, bpy.data.meshes.new(name))
        bpy.context.scene.collection.objects.link(whole)
        whole.data.uv_layers.new(name="UVMap")
        for m in order:
            whole.data.materials.append(bpy.data.materials[m])
        bpy.ops.object.select_all(action="DESELECT")
        for ob in obs:
            copy = ob.copy()
            copy.data = ob.data.copy()
            bpy.context.scene.collection.objects.link(copy)
            copy.select_set(True)
        whole.select_set(True)
        bpy.context.view_layer.objects.active = whole
        bpy.ops.object.join()
        assert [m.name for m in whole.data.materials] == list(order), [m.name for m in whole.data.materials]
        assert len(whole.data.uv_layers) == 1
        # Unity numbers the materials in the order the faces first use them, so the faces go in the materials' order
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.sort_elements(type="MATERIAL", elements={"FACE"})
        bpy.ops.object.mode_set(mode="OBJECT")
        used = [f.material_index for f in whole.data.polygons]
        assert used == sorted(used) and set(used) == set(range(len(order)))
        whole.data.calc_loop_triangles()
        counts = Counter(tri.material_index for tri in whole.data.loop_triangles)
        print("SLOTS", name, [(m, counts[i]) for i, m in enumerate(order)])
        made.append(whole)
    for ob in made:
        ob.select_set(True)
    bpy.ops.export_scene.fbx(filepath=FBX, use_selection=True, object_types={"MESH"}, mesh_smooth_type="OFF",
                             bake_anim=False, path_mode="STRIP")
    print("EXPORT", [(ob.name, tri_count([ob])) for ob in made])
    for ob in made:
        bpy.data.objects.remove(ob)


def main():
    """Builds, saves, and renders the previews named on the command line (all of them if none are)."""
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob)
    for c in list(bpy.data.collections):
        bpy.data.collections.remove(c)
    stone = textured(material("Stone", (0.45, 0.42, 0.37), rough=0.78), stone_sheet.BASE, stone_sheet.NORMAL)
    gold = material("Gold", (1.0, 0.53, 0.07), metallic=0.9, rough=0.32, emission=(0.022, 0.010, 0.001))
    white = material("Eye White", (0.9, 0.9, 0.9), rough=0.35)
    black = material("Eye Black", (0.008, 0.008, 0.010), rough=0.3)
    foam = material("Foam", (0.75, 1.0, 0.92), rough=0.5, alpha=0.8)
    pool = material("Water Pool", (0.10, 0.36, 0.27), rough=0.12, alpha=0.64)

    ghost, big, small = build_statue(gold, white, black)
    parts = [build_basin(stone), build_pedestal(stone), build_spouts(ghost, stone, gold, black), big, small,
             build_details(gold)]
    bake_gold([ob for ob in parts if gold.name in ob.data.materials], gold)
    water = build_water(stream_material(), foam, pool)
    everything = parts + list(water)
    group = bpy.data.collections.new("Ghost Fountain")
    bpy.context.scene.collection.children.link(group)
    for ob in everything:
        for c in list(ob.users_collection):
            c.objects.unlink(ob)
        group.objects.link(ob)
    plain = material("Old Gold", (1.0, 0.53, 0.07), metallic=0.9, rough=0.28, emission=(0.022, 0.010, 0.001))
    old_group, old = old_fountain({"Fountain": old_stone_material(), "Body": plain, "Horns": plain, "Eye": white, "EyeGlint": white,
                                    "Pupil": black})
    show, cam = dress_scene()
    bpy.context.view_layer.update()

    lo, hi = bounds(everything)
    olo, ohi = bounds([old])
    size = lambda a, b: [round(b[i] - a[i], 3) for i in range(3)]
    print("SIZE new", size(lo, hi), "old", size(olo, ohi), "new z", round(lo[2], 4), round(hi[2], 4))
    for ob in everything:
        print("TRIS", ob.name, tri_count([ob]))
    print("TRIS total", tri_count(everything), "old", tri_count([old]))

    def set_old(visible):
        old_group.hide_viewport = old_group.hide_render = not visible

    set_old(False)
    open_ready()
    bpy.ops.object.select_all(action="DESELECT")
    bpy.data.orphans_purge(do_recursive=True)
    bpy.ops.wm.save_as_mainfile(filepath=OUT, relative_remap=True)
    export(parts, water)
    if not PREVIEW:
        return
    scene = bpy.context.scene
    home = cam.location.copy()

    def shot(name, location, target, lens=50):
        if ONLY and name not in ONLY:
            return
        cam.location, cam.data.lens = location, lens
        aim(cam, target)
        scene.render.filepath = os.path.join(PREVIEW, name + ".png")
        bpy.ops.render.render(write_still=True)
    shot("hero", home, (0, 0, 0.60))
    shot("front", (4.7, 0, 1.0), (0, 0, 0.64))
    shot("side", (0, -4.7, 1.0), (0, 0, 0.64))
    shot("back", (-4.0, 2.3, 1.75), (0, 0, 0.60))
    shot("statue", (2.5, -1.3, 1.15), (0, 0, 0.98), 60)
    shot("spout_close", (1.0, 0.72, 0.62), (0.25, 0.25, 0.43), 70)
    shot("spout_side", (0.95, -0.35, 0.60), (0.24, 0.24, 0.43), 70)
    shot("top", (1.6, -0.6, 2.4), (0, 0, 0.35), 45)
    shot("base", (2.3, -1.5, 0.62), (0.75, -0.35, 0.20), 60)
    shot("pool", (1.15, -0.55, 1.15), (0.42, -0.10, 0.30), 45)
    shot("face", (1.3, 0.45, 1.02), (0, 0, 0.86), 70)
    shot("spouts", (1.9, 0.5, 0.85), (0.1, 0, 0.40), 50)
    shot("statue_back", (-2.3, 1.3, 1.15), (0, 0, 0.98), 60)
    shot("baby", (-0.9, -1.25, 1.35), (0.12, 0, 1.12), 60)
    shot("statue_side", (0.1, -2.5, 1.05), (0.1, 0, 0.98), 60)
    shot("statue_front", (2.6, 0, 0.95), (0, 0, 0.98), 60)
    # a rider's view: the chase camera is about 4 m up and 18 m off
    shot("rider", (3.2, -1.6, 0.52), (0, 0, 0.62), 35)
    set_old(True)
    shot("compare", (6.4, 1.35, 1.9), (0, 1.35, 0.55), 50)


main()
