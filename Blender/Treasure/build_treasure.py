"""
Builds the temple treasure models from the downloaded assets in G:/Gmora-game Assets/temple prop.

Run headless:
  "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe" -b --factory-startup --python Blender/Treasure/build_treasure.py

Writes to Assets/Environment/Treasure/Models:
  SM_TreasureHoard.fbx  closed chest + open chest full of gold + spilled coins, real layout kept.
                        Children: Chest_Closed, Chest_Open, Gold_Scatter, FRONT (empty, the side the chests face)
  SM_CoinPile.fbx       a small mound of Roman coins (3 stacked, decimated copies of roman_coins.glb) - the pickup
  SM_WallSconce.fbx     iron wall torch basket; pivot = back of the wall plate, FRONT empty = away from the wall
and the coin pile's embedded glTF textures to Blender/Treasure/tex_coin (Base/MetalRough/Normal) for
make_treasure_textures.py.

Material slot names match the URP materials Unity's Treasure setup makes: M_TreasureChest, M_TreasureGold,
M_CoinPile, M_WallSconce.
"""
import bpy, bmesh, math, os
from mathutils import Vector

SRC = "G:/Gmora-game Assets/temple prop"
HERE = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(PROJ, "Assets", "Environment", "Treasure", "Models")
TEX = os.path.join(HERE, "tex_coin")
os.makedirs(OUT, exist_ok=True)
os.makedirs(TEX, exist_ok=True)

HOARD_SCALE = 0.7     # the source chest is 1.56 m wide; 0.7 -> ~1.1 m
PILE_SCALE = 1.2      # source coin spill is 0.39 m wide
PILE_DECIMATE = 0.25  # ~5k tris per layer


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def select_only(objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]


def apply_all(o):
    select_only([o])
    mw = o.matrix_world.copy()
    o.parent = None
    o.matrix_world = mw
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)


def bounds(objs):
    for o in objs:
        if o.type == 'MESH':
            o.data.update()
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in objs if o.type == 'MESH' for c in o.bound_box]
    mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return mn, mx


def set_origin(o, point):
    """Moves the object's origin to a world point without moving the mesh."""
    o.data.transform(__import__("mathutils").Matrix.Translation(-(point - o.location)))
    o.location = point


def one_material(o, name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    o.data.materials.clear()
    o.data.materials.append(m)


def empty(name, loc, parent):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.1
    bpy.context.scene.collection.objects.link(e)
    e.location = loc
    e.parent = parent
    return e


def export(path, objs):
    select_only(objs)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                             mesh_smooth_type='FACE', use_mesh_modifiers=True, add_leaf_bones=False)
    print("WROTE", path)


# ---------------------------------------------------------------- treasure hoard
reset()
bpy.ops.import_scene.fbx(filepath=f"{SRC}/treasure+chest.fbx")
parts = {"chest1": "Chest_Closed", "halkalar": "Chest_Open", "gold": "Gold_Scatter"}
objs = []
for src, dst in parts.items():
    o = bpy.data.objects[src]
    apply_all(o)
    o.name = o.data.name = dst
    one_material(o, "M_TreasureGold" if src == "gold" else "M_TreasureChest")
    objs.append(o)
for o in objs:
    o.data.transform(__import__("mathutils").Matrix.Scale(HOARD_SCALE, 4))
mn, mx = bounds(objs)
centre = Vector(((mn.x + mx.x) / 2, (mn.y + mx.y) / 2, mn.z))
root = bpy.data.objects.new("SM_TreasureHoard", None)
bpy.context.scene.collection.objects.link(root)
for o in objs:
    o.data.transform(__import__("mathutils").Matrix.Translation(-centre))
    bmn, bmx = bounds([o])
    set_origin(o, Vector(((bmn.x + bmx.x) / 2, (bmn.y + bmx.y) / 2, bmn.z)))
    o.parent = root
# the chests' locks face -Y (towards the spilled coins)
empty("FRONT", Vector((0, -1, 0)), root)
export(os.path.join(OUT, "SM_TreasureHoard.fbx"), [root] + list(root.children))
mn, mx = bounds(objs)
print("HOARD size", tuple(round(v, 3) for v in (mx - mn)))

# ---------------------------------------------------------------- coin pile
reset()
bpy.ops.import_scene.gltf(filepath=f"{SRC}/roman_coins.glb")
coin = next(o for o in bpy.data.objects if o.type == 'MESH')

# save the embedded textures by the socket they feed
mat = coin.data.materials[0]
nt = mat.node_tree


def feeds(node, depth=0):
    out = set()
    for s in node.outputs:
        for l in s.links:
            n = l.to_node
            if n.type == 'BSDF_PRINCIPLED':
                out.add(l.to_socket.name)
            elif depth < 4:
                if n.type == 'NORMAL_MAP':
                    out.add("Normal")
                out |= feeds(n, depth + 1)
    return out


for n in nt.nodes:
    if n.type == 'TEX_IMAGE' and n.image:
        f = feeds(n)
        role = "Base" if "Base Color" in f else "Normal" if "Normal" in f else "MetalRough" if ({"Metallic", "Roughness"} & f) else None
        if role is None:
            continue
        img = n.image
        img.filepath_raw = os.path.join(TEX, f"coin_{role}.png")
        img.file_format = 'PNG'
        img.save()
        print("TEX", role, img.name, tuple(img.size))

apply_all(coin)
coin.name = coin.data.name = "SM_CoinPile"
dec = coin.modifiers.new("dec", 'DECIMATE')
dec.ratio = PILE_DECIMATE
select_only([coin])
bpy.ops.object.modifier_apply(modifier="dec")
one_material(coin, "M_CoinPile")
mn, mx = bounds([coin])
coin.data.transform(__import__("mathutils").Matrix.Translation(-Vector(((mn.x + mx.x) / 2, (mn.y + mx.y) / 2, mn.z))))

layers = [coin]
for scale, rot, z in ((0.68, 70, 0.016), (0.42, 155, 0.030)):
    d = coin.copy()
    d.data = coin.data.copy()
    bpy.context.scene.collection.objects.link(d)
    d.scale = (scale, scale, 1.0)
    d.rotation_euler = (0, 0, math.radians(rot))
    d.location = (0.01, -0.008, z)
    apply_all(d)
    layers.append(d)
select_only(layers)
bpy.context.view_layer.objects.active = coin
bpy.ops.object.join()
coin.data.transform(__import__("mathutils").Matrix.Scale(PILE_SCALE, 4))
mn, mx = bounds([coin])
set_origin(coin, Vector(((mn.x + mx.x) / 2, (mn.y + mx.y) / 2, mn.z)))
coin.location = (0, 0, 0)
export(os.path.join(OUT, "SM_CoinPile.fbx"), [coin])
print("PILE size", tuple(round(v, 3) for v in (mx - mn)), "tris", sum(len(p.vertices) - 2 for p in coin.data.polygons))

# ---------------------------------------------------------------- wall sconce
reset()
bpy.ops.import_scene.fbx(filepath=f"{SRC}/Wall_Sconce_FBX.fbx")
sc = bpy.data.objects["Wall_Sconce"]
apply_all(sc)
sc.name = sc.data.name = "SM_WallSconce"
one_material(sc, "M_WallSconce")
mn, mx = bounds([sc])
# the wall plate is on the -X side: pivot on the back of the plate, half way up
set_origin(sc, Vector((mn.x, (mn.y + mx.y) / 2, (mn.z + mx.z) / 2)))
sc.location = (0, 0, 0)
empty("FRONT", Vector((1, 0, 0)), sc)
# where the flame sits (top of the basket)
empty("FLAME", Vector((mx.x - mn.x - 0.12, 0, (mx.z - mn.z) / 2 - 0.08)), sc)
export(os.path.join(OUT, "SM_WallSconce.fbx"), [sc] + list(sc.children))
print("SCONCE size", tuple(round(v, 3) for v in (mx - mn)))
