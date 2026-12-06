"""
Radio repair quest models (7 stages) for the MAP_Udula facility.

Builds every part at real size (metres) and exports one FBX per part to
Assets/Building/FacilityProps/Quest/Models. Each part has an empty child "FRONT" one unit in front of it
(the side that faces the player); the Unity setup (Tools > The Last Expedition > Radio Quest > ...) reads it to
turn the part the right way and then deletes it.

Run:  blender -b --factory-startup --python build_radio_quest.py
Also saves Blender/ResearchBuilding/SM_RadioQuest.blend with everything laid out side by side.

Stage -> parts
 1 inspect radio      SM_RQ_MaintenancePanel, SM_RQ_PanelScrew, SM_RQ_ServiceFrame (rim the panel screws onto)
 2 wiring             SM_RQ_TerminalBlock, SM_RQ_Wires_Broken, SM_RQ_Wires_Fixed
 3 fuse               SM_RQ_FuseHolder, SM_RQ_Fuse (pickup), SM_RQ_Fuse_Burnt
 4 generator          SM_RQ_GenFuelCap, SM_RQ_GenTerminalBox, SM_RQ_GenBolt, SM_RQ_GenStartSwitch, SM_RQ_GenLever,
                      SM_RQ_StatusLamp_Off / _On (station "lights on" indicator)
 5 radio battery      SM_RQ_BatteryBay
 6 antenna            SM_RQ_AntennaMast_Bent, SM_RQ_AntennaMast_Straight, SM_RQ_AntennaBolt,
                      SM_RQ_AntennaCable_Loose, SM_RQ_AntennaCable_Connected
 7 tuning             SM_RQ_FrequencyDial, SM_RQ_DialNeedle
"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Building", "FacilityProps", "Quest", "Models")
BLEND = os.path.join(ROOT, "Blender", "ResearchBuilding", "SM_RadioQuest.blend")
os.makedirs(OUT, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'

# ------------------------------------------------------------------ materials
MATS = {}
def mat(name, rgb, metal=0.0, rough=0.6, alpha=1.0, emit=None):
    if name in MATS: return MATS[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    if alpha < 1:
        b.inputs["Alpha"].default_value = alpha
        m.blend_method = 'BLEND' if hasattr(m, "blend_method") else None
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = 4.0
    MATS[name] = m
    return m

M = dict(
    radio=mat("RQ_RadioPaint", (0.16, 0.17, 0.14), 0.3, 0.55),          # dark olive-grey like the MR300
    steel=mat("RQ_Steel", (0.55, 0.56, 0.57), 1.0, 0.35),
    darksteel=mat("RQ_DarkSteel", (0.12, 0.12, 0.13), 1.0, 0.45),
    rust=mat("RQ_Rust", (0.33, 0.17, 0.08), 0.4, 0.85),
    brass=mat("RQ_Brass", (0.78, 0.6, 0.25), 1.0, 0.3),
    copper=mat("RQ_Copper", (0.85, 0.45, 0.25), 1.0, 0.3),
    bakelite=mat("RQ_Bakelite", (0.05, 0.045, 0.04), 0.0, 0.4),
    rubber=mat("RQ_Rubber", (0.03, 0.03, 0.03), 0.0, 0.8),
    red=mat("RQ_WireRed", (0.55, 0.05, 0.04), 0.0, 0.45),
    blue=mat("RQ_WireBlue", (0.05, 0.15, 0.55), 0.0, 0.45),
    yellow=mat("RQ_WireYellow", (0.75, 0.6, 0.05), 0.0, 0.45),
    tape=mat("RQ_DuctTape", (0.42, 0.43, 0.44), 0.2, 0.55),
    glass=mat("RQ_Glass", (0.85, 0.9, 0.92), 0.0, 0.05, alpha=0.35),
    burnt=mat("RQ_GlassBurnt", (0.08, 0.07, 0.06), 0.0, 0.3, alpha=0.85),
    dialface=mat("RQ_DialFace", (0.85, 0.8, 0.65), 0.0, 0.6),
    ink=mat("RQ_Ink", (0.04, 0.04, 0.04), 0.0, 0.7),
    needle=mat("RQ_NeedleRed", (0.7, 0.06, 0.04), 0.2, 0.4),
    yellowpaint=mat("RQ_YellowPaint", (0.75, 0.55, 0.05), 0.2, 0.6),
    redpaint=mat("RQ_RedPaint", (0.5, 0.05, 0.03), 0.2, 0.5),
    galv=mat("RQ_Galvanized", (0.5, 0.52, 0.5), 1.0, 0.55),
    lampoff=mat("RQ_LampOff", (0.25, 0.2, 0.1), 0.0, 0.2),
    lampon=mat("RQ_LampOn", (1.0, 0.75, 0.3), 0.0, 0.2, emit=(1.0, 0.7, 0.25)),
    concrete=mat("RQ_Concrete", (0.35, 0.34, 0.32), 0.0, 0.9),
)

# ------------------------------------------------------------------ helpers
def link(o):
    scene.collection.objects.link(o)
    return o

def new_obj(name, bm, m):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    me.materials.append(m)
    return link(bpy.data.objects.new(name, me))

def box(name, size, loc=(0, 0, 0), m=None, bevel=0.0, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=2, affect='EDGES')
    o = new_obj(name, bm, m)
    o.location = loc; o.rotation_euler = rot
    return o

def cyl(name, r, depth, loc=(0, 0, 0), m=None, rot=(0, 0, 0), verts=20, r2=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=verts, radius1=r, radius2=r if r2 is None else r2, depth=depth)
    o = new_obj(name, bm, m)
    o.location = loc; o.rotation_euler = rot
    return o

def hexnut(name, r, h, loc=(0, 0, 0), m=None, rot=(0, 0, 0)):
    return cyl(name, r, h, loc, m, rot, verts=6)

def sphere(name, r, loc=(0, 0, 0), m=None, scale=(1, 1, 1)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=r)
    o = new_obj(name, bm, m); o.location = loc; o.scale = scale
    return o

def tube(name, pts, r, m, res=10):
    """A wire / cable along a smooth path."""
    cu = bpy.data.curves.new(name, 'CURVE'); cu.dimensions = '3D'
    cu.bevel_depth = r; cu.bevel_resolution = 3; cu.resolution_u = res; cu.use_fill_caps = True
    sp = cu.splines.new('BEZIER'); sp.bezier_points.add(len(pts) - 1)
    for p, q in zip(sp.bezier_points, pts):
        p.co = q; p.handle_left_type = p.handle_right_type = 'AUTO'
    o = link(bpy.data.objects.new(name, cu)); o.data.materials.append(m)
    bpy.context.view_layer.objects.active = o
    for x in scene.objects: x.select_set(False)
    o.select_set(True)
    bpy.ops.object.convert(target='MESH')
    return bpy.context.view_layer.objects.active

def join(name, objs):
    for x in scene.objects: x.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name; o.data.name = name
    # merge duplicate material slots
    bpy.ops.object.material_slot_remove_unused()
    return o

PARTS = []
def finish(o, front=(0, -1, 0)):
    """front = the side facing the player, in Blender axes (default -Y, the Blender front view)."""
    # direction markers (Blender axes -> whatever Unity makes of them): FRONT = player side, UP = +Z, RIGHT = +X
    for nm, v in (("FRONT", front), ("UP", (0, 0, 1)), ("RIGHT", (1, 0, 0))):
        e = bpy.data.objects.new(nm, None); link(e)
        e.parent = o; e.location = Vector(v)
    PARTS.append(o)
    return o

def frayed_end(name, at, direction, m, r):
    """Copper strands sticking out of a cut wire."""
    out = []
    d = Vector(direction).normalized()
    side = d.cross(Vector((0, 0, 1)))
    if side.length < 0.1: side = d.cross(Vector((1, 0, 0)))
    side.normalize(); up = d.cross(side)
    for i in range(5):
        a = i / 5 * math.tau
        off = (side * math.cos(a) + up * math.sin(a)) * r * 0.5
        spread = (side * math.cos(a) + up * math.sin(a)) * 0.004
        out.append(tube(f"{name}_s{i}", [Vector(at) + off, Vector(at) + off + d * 0.006 + spread * 0.5,
                                         Vector(at) + off + d * 0.012 + spread], r * 0.18, m, res=4))
    return out

# =================================================================== STAGE 1 - maintenance panel
def maintenance_panel():
    # cover plate for the radio's back/side service opening: 0.30 x 0.10, front = -Y
    parts = [box("p", (0.30, 0.006, 0.10), (0, 0, 0), M["radio"], bevel=0.0015)]
    for i in range(6):   # vent slots (raised louvres)
        parts.append(box(f"v{i}", (0.045, 0.004, 0.006), (-0.08 + i * 0.032, -0.004, 0.022), M["darksteel"], bevel=0.001))
    parts.append(box("plate", (0.07, 0.002, 0.025), (0.08, -0.004, -0.025), M["steel"]))          # "SERVICE" plate
    parts.append(box("pull", (0.04, 0.012, 0.008), (-0.09, -0.009, -0.03), M["darksteel"], bevel=0.002))
    for i, (x, z) in enumerate([(-0.135, 0.038), (0.135, 0.038), (-0.135, -0.038), (0.135, -0.038)]):
        parts.append(cyl(f"hole{i}", 0.0055, 0.002, (x, -0.0035, z), M["darksteel"], rot=(math.pi / 2, 0, 0)))
    for i in range(5):   # scratches / dust streaks as thin raised lines
        parts.append(box(f"scr{i}", (0.03 + i * 0.006, 0.0005, 0.0012), (-0.05 + i * 0.02, -0.0033, -0.01 - i * 0.008),
                         M["rust"], rot=(0, 0.3 - i * 0.12, 0)))
    o = join("SM_RQ_MaintenancePanel", parts)
    return finish(o)

def panel_screw():
    head = cyl("h", 0.005, 0.0025, (0, -0.00125, 0), M["steel"], rot=(math.pi / 2, 0, 0))
    slot = box("s", (0.0075, 0.0012, 0.0012), (0, -0.0026, 0), M["darksteel"])
    shaft = cyl("t", 0.0022, 0.012, (0, 0.006, 0), M["steel"], rot=(math.pi / 2, 0, 0), verts=10)
    return finish(join("SM_RQ_PanelScrew", [head, slot, shaft]))

def service_frame():
    """Open-topped rim that sits on top of the radio: the maintenance panel screws onto it and the terminal block,
    wires and fuse holder sit inside. Front (-Y here) faces UP when mounted; Blender Z then runs along the radio's depth.
    Outer 0.31 x 0.11, 0.045 deep (along -Y, out of the radio)."""
    W, H, Dp, t = 0.31, 0.11, 0.045, 0.006
    parts = [box("floor", (W, 0.004, H), (0, 0.002, 0), M["darksteel"]),
             box("top", (W, Dp, t), (0, -Dp / 2, H / 2 - t / 2), M["radio"]),
             box("bot", (W, Dp, t), (0, -Dp / 2, -H / 2 + t / 2), M["radio"]),
             box("l", (t, Dp, H), (-W / 2 + t / 2, -Dp / 2, 0), M["radio"]),
             box("r", (t, Dp, H), (W / 2 - t / 2, -Dp / 2, 0), M["radio"])]
    for i, (x, z) in enumerate([(-0.135, 0.038), (0.135, 0.038), (-0.135, -0.038), (0.135, -0.038)]):
        parts.append(cyl(f"boss{i}", 0.008, Dp, (x, -Dp / 2, z), M["radio"], rot=(math.pi / 2, 0, 0), verts=12))
        parts.append(cyl(f"thr{i}", 0.0025, 0.002, (x, -Dp - 0.0005, z), M["darksteel"], rot=(math.pi / 2, 0, 0), verts=8))
    return finish(join("SM_RQ_ServiceFrame", parts))

# =================================================================== STAGE 2 - wiring
POSTS_X = (-0.04, 0.0, 0.04)
WIRE_M = ("red", "blue", "yellow")

def terminal_block():
    parts = [box("base", (0.13, 0.03, 0.045), (0, 0, 0), M["bakelite"], bevel=0.002)]
    for i, x in enumerate(POSTS_X):
        for z in (0.011, -0.011):
            parts.append(cyl(f"post{i}{z}", 0.0035, 0.012, (x, -0.021, z), M["brass"], rot=(math.pi / 2, 0, 0), verts=12))
            parts.append(hexnut(f"nut{i}{z}", 0.005, 0.003, (x, -0.018, z), M["brass"], rot=(math.pi / 2, 0, 0)))
        parts.append(box(f"tag{i}", (0.012, 0.001, 0.006), (x, -0.0155, 0.0), M[WIRE_M[i]]))   # colour code dot
    for x in (-0.06, 0.06):
        parts.append(cyl(f"mount{x}", 0.003, 0.002, (x, -0.0155, 0.0), M["steel"], rot=(math.pi / 2, 0, 0)))
    return finish(join("SM_RQ_TerminalBlock", parts))

def wires_broken():
    """Three wires coming from the left into the block: top posts empty, the cut ends hang down, frayed."""
    parts = []
    for i, x in enumerate(POSTS_X):
        m = M[WIRE_M[i]]
        start = Vector((-0.16, -0.01, 0.03 - i * 0.004))
        end = Vector((x - 0.012, -0.05, -0.045 - i * 0.012))   # dangling below the block
        pts = [start, Vector((-0.11, -0.03, 0.025)), Vector((x - 0.03, -0.045, -0.01)), end]
        parts.append(tube(f"w{i}", pts, 0.0022, m))
        parts += frayed_end(f"f{i}", end, end - pts[2], M["copper"], 0.0022)
        # the other half still on the bottom post, cut short
        b0 = Vector((x, -0.026, -0.011)); b1 = Vector((x + 0.006, -0.04, -0.022))
        parts.append(tube(f"stub{i}", [b0, (b0 + b1) / 2 + Vector((0, -0.004, 0)), b1], 0.0022, m))
        parts += frayed_end(f"sf{i}", b1, b1 - b0, M["copper"], 0.0022)
    return finish(join("SM_RQ_Wires_Broken", parts))

def wires_fixed():
    """Same wires, now on the top posts, joined to the stubs, the splice wrapped in duct tape."""
    parts = []
    for i, x in enumerate(POSTS_X):
        m = M[WIRE_M[i]]
        start = Vector((-0.16, -0.01, 0.03 - i * 0.004))
        top = Vector((x, -0.027, 0.011))
        parts.append(tube(f"w{i}", [start, Vector((-0.11, -0.03, 0.028)), Vector((x - 0.02, -0.035, 0.018)), top], 0.0022, m))
        parts.append(cyl(f"lug{i}", 0.0045, 0.0015, (x, -0.024, 0.011), M["copper"], rot=(math.pi / 2, 0, 0), verts=12))
        # bottom: the stub joined to a new piece, splice under tape
        b0 = Vector((x, -0.026, -0.011)); b1 = Vector((x + 0.004, -0.045, -0.03)); b2 = Vector((x + 0.01, -0.05, -0.07))
        parts.append(tube(f"j{i}", [b0, b1, b2], 0.0022, m))
        mid = b1 + (b2 - b1) * 0.3
        d = (b2 - b1).normalized()
        t = cyl(f"tape{i}", 0.0042, 0.018, mid, M["tape"], verts=12)
        t.rotation_mode = 'QUATERNION'; t.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(d)
        parts.append(t)
    return finish(join("SM_RQ_Wires_Fixed", parts))

# =================================================================== STAGE 3 - fuse
def fuse_holder():
    parts = [box("plate", (0.05, 0.004, 0.05), (0, 0, 0), M["darksteel"], bevel=0.001),
             cyl("body", 0.009, 0.03, (0, -0.017, 0), M["bakelite"], rot=(math.pi / 2, 0, 0), verts=20),
             hexnut("ring", 0.012, 0.004, (0, -0.004, 0), M["steel"], rot=(math.pi / 2, 0, 0)),
             cyl("cap", 0.0095, 0.012, (0, -0.036, 0), M["bakelite"], rot=(math.pi / 2, 0, 0), verts=12),   # knurled cap
             box("slot", (0.012, 0.0015, 0.0018), (0, -0.0425, 0), M["darksteel"])]
    for x in (-0.018, 0.018):
        parts.append(cyl(f"scr{x}", 0.003, 0.002, (x, -0.003, 0.018), M["steel"], rot=(math.pi / 2, 0, 0)))
    parts.append(box("label", (0.03, 0.001, 0.008), (0, -0.0025, -0.018), M["dialface"]))
    return finish(join("SM_RQ_FuseHolder", parts))

def fuse(burnt):
    name = "SM_RQ_Fuse_Burnt" if burnt else "SM_RQ_Fuse"
    parts = [cyl("glass", 0.0032, 0.022, (0, 0, 0), M["burnt" if burnt else "glass"], rot=(0, math.pi / 2, 0), verts=16)]
    for x in (-0.0125, 0.0125):
        parts.append(cyl(f"cap{x}", 0.0034, 0.0055, (x, 0, 0), M["steel"], rot=(0, math.pi / 2, 0), verts=16))
    if burnt:   # broken filament, two bits
        parts.append(cyl("f1", 0.0003, 0.008, (-0.006, 0, 0.0005), M["darksteel"], rot=(0, math.pi / 2 + 0.3, 0), verts=4))
        parts.append(cyl("f2", 0.0003, 0.007, (0.0065, 0, -0.0006), M["darksteel"], rot=(0, math.pi / 2 - 0.4, 0), verts=4))
    else:
        parts.append(cyl("f", 0.0003, 0.02, (0, 0, 0), M["copper"], rot=(0, math.pi / 2, 0), verts=4))
    return finish(join(name, parts))

# =================================================================== STAGE 4 - generator
def gen_fuel_cap():
    parts = [cyl("neck", 0.03, 0.02, (0, 0, 0.01), M["darksteel"], verts=24),
             cyl("cap", 0.036, 0.016, (0, 0, 0.028), M["redpaint"], verts=24)]
    for i in range(12):   # grip ridges
        a = i / 12 * math.tau
        parts.append(box(f"g{i}", (0.006, 0.004, 0.014), (math.cos(a) * 0.036, math.sin(a) * 0.036, 0.028),
                         M["redpaint"], rot=(0, 0, a)))
    parts.append(box("tab", (0.04, 0.008, 0.01), (0, 0, 0.04), M["redpaint"], bevel=0.002))
    return finish(join("SM_RQ_GenFuelCap", parts))

def gen_terminal_box():
    parts = [box("box", (0.2, 0.05, 0.14), (0, 0, 0), M["darksteel"], bevel=0.004),
             box("lid", (0.19, 0.006, 0.13), (0, -0.026, 0), M["yellowpaint"], bevel=0.002),
             box("warn", (0.05, 0.001, 0.045), (0.05, -0.0295, 0.035), M["ink"])]
    for i, x in enumerate((-0.06, 0.0, 0.06)):
        parts.append(cyl(f"stud{i}", 0.005, 0.03, (x, -0.04, -0.02), M["brass"], rot=(math.pi / 2, 0, 0), verts=12))
        parts.append(cyl(f"wash{i}", 0.009, 0.002, (x, -0.03, -0.02), M["steel"], rot=(math.pi / 2, 0, 0)))
        cm = M[("red", "blue", "rubber")[i]]
        parts.append(cyl(f"ring{i}", 0.008, 0.003, (x, -0.0325, -0.02), M["copper"], rot=(math.pi / 2, 0, 0), verts=12))
        parts.append(tube(f"cab{i}", [Vector((x, -0.033, -0.03)), Vector((x, -0.05, -0.08)), Vector((x * 1.3, -0.04, -0.16))],
                          0.005, cm))
    return finish(join("SM_RQ_GenTerminalBox", parts))

def gen_bolt():
    """Hex nut on a short stud end: placed on each terminal stud; 'loose' = moved out along the stud."""
    return finish(join("SM_RQ_GenBolt", [hexnut("n", 0.009, 0.007, (0, -0.0035, 0), M["steel"], rot=(math.pi / 2, 0, 0)),
                                         cyl("t", 0.0045, 0.004, (0, -0.009, 0), M["brass"], rot=(math.pi / 2, 0, 0), verts=10)]))

def gen_start_switch():
    parts = [box("box", (0.12, 0.05, 0.16), (0, 0, 0), M["darksteel"], bevel=0.004),
             box("face", (0.11, 0.004, 0.15), (0, -0.026, 0), M["yellowpaint"]),
             box("on", (0.03, 0.001, 0.012), (0, -0.0285, 0.05), M["ink"]),
             box("off", (0.03, 0.001, 0.012), (0, -0.0285, -0.05), M["ink"]),
             cyl("pivot", 0.018, 0.02, (0, -0.035, 0), M["steel"], rot=(math.pi / 2, 0, 0), verts=20),
             cyl("pull", 0.006, 0.012, (0.035, -0.032, -0.06), M["redpaint"], rot=(math.pi / 2, 0, 0)),   # choke knob
             box("hook", (0.02, 0.01, 0.01), (0, -0.03, 0.075), M["steel"])]
    return finish(join("SM_RQ_GenStartSwitch", parts))

def gen_lever():
    """The start lever: origin at its pivot, points down (OFF). Rotate it ~+120 deg about X to ON."""
    parts = [box("arm", (0.012, 0.01, 0.075), (0, -0.05, -0.035), M["steel"], bevel=0.002),
             cyl("grip", 0.009, 0.03, (0, -0.05, -0.075), M["rubber"], rot=(0, math.pi / 2, 0), verts=12),
             cyl("hub", 0.012, 0.012, (0, -0.048, 0), M["steel"], rot=(math.pi / 2, 0, 0), verts=16)]
    return finish(join("SM_RQ_GenLever", parts))

def status_lamp(on):
    name = "SM_RQ_StatusLamp_On" if on else "SM_RQ_StatusLamp_Off"
    parts = [box("base", (0.08, 0.03, 0.08), (0, 0, 0), M["darksteel"], bevel=0.003),
             cyl("bulb", 0.022, 0.03, (0, -0.03, 0), M["lampon" if on else "lampoff"], rot=(math.pi / 2, 0, 0), verts=20)]
    for a in range(4):   # wire cage
        parts.append(box(f"c{a}", (0.004, 0.04, 0.004),
                         (math.cos(a * math.pi / 2) * 0.026, -0.03, math.sin(a * math.pi / 2) * 0.026), M["steel"]))
    return finish(join(name, parts))

# =================================================================== STAGE 5 - battery bay
def battery_bay():
    """Tray for the 12V military battery (SM_RadioBattery is 0.349 x 0.125 x 0.143), with clamp bar and lead."""
    W, D = 0.37, 0.15
    parts = [box("floor", (W, D, 0.008), (0, 0, 0.004), M["darksteel"], bevel=0.002),
             box("back", (W, 0.008, 0.06), (0, D / 2, 0.03), M["darksteel"]),
             box("l", (0.008, D, 0.06), (-W / 2, 0, 0.03), M["darksteel"]),
             box("r", (0.008, D, 0.06), (W / 2, 0, 0.03), M["darksteel"])]
    for x in (-W / 2 + 0.03, W / 2 - 0.03):   # clamp bar posts + wing nuts
        parts.append(cyl(f"rod{x}", 0.004, 0.17, (x, -D / 2 - 0.006, 0.085), M["steel"], verts=10))
        parts.append(hexnut(f"wn{x}", 0.009, 0.008, (x, -D / 2 - 0.006, 0.168), M["steel"]))
    parts.append(box("bar", (W - 0.02, 0.016, 0.01), (0, -D / 2 - 0.006, 0.158), M["steel"]))
    # lead with a two-pin connector on the end (plugs into the battery's front socket)
    parts.append(tube("lead", [Vector((W / 2 + 0.01, D / 2, 0.05)), Vector((W / 2 + 0.06, 0.0, 0.03)),
                               Vector((W / 2 + 0.05, -D / 2 - 0.04, 0.02)), Vector((0.12, -D / 2 - 0.06, 0.03))], 0.004, M["rubber"]))
    parts.append(box("plug", (0.03, 0.025, 0.02), (0.105, -D / 2 - 0.06, 0.03), M["bakelite"], bevel=0.002))
    parts.append(box("label", (0.08, 0.001, 0.025), (0, D / 2 - 0.005, 0.035), M["dialface"]))
    return finish(join("SM_RQ_BatteryBay", parts))

# =================================================================== STAGE 6 - antenna
def antenna_mast(bent):
    name = "SM_RQ_AntennaMast_Bent" if bent else "SM_RQ_AntennaMast_Straight"
    parts = [box("pad", (0.6, 0.6, 0.15), (0, 0, 0.075), M["concrete"], bevel=0.01),
             box("plate", (0.3, 0.3, 0.012), (0, 0, 0.156), M["galv"], bevel=0.003),
             box("gusset1", (0.012, 0.16, 0.12), (0, 0, 0.22), M["galv"]),
             box("gusset2", (0.16, 0.012, 0.12), (0, 0, 0.22), M["galv"])]
    # pole: lower section up to the kink, upper section bent over (or straight)
    H1, H2 = 1.3, 2.2
    parts.append(cyl("low", 0.03, H1, (0, 0, 0.16 + H1 / 2), M["galv"], verts=16))
    kink = Vector((0, 0, 0.16 + H1))
    ang = math.radians(38) if bent else 0.0
    d = Vector((0, -math.sin(ang), math.cos(ang)))   # bent toward the front (-Y)
    up = cyl("up", 0.025, H2, kink + d * H2 / 2, M["galv"], verts=16)
    up.rotation_euler = (ang, 0, 0)
    parts.append(up)
    parts.append(cyl("collar", 0.035, 0.06, kink, M["darksteel"], verts=16))
    top = kink + d * H2
    # dipole cross arms + elements
    arm_rot = Vector((1, 0, 0))
    for i, h in enumerate((0.0, -0.35)):
        c = top + d * h
        bar = cyl(f"arm{i}", 0.01, 0.9 - i * 0.25, c, M["galv"], verts=10)
        bar.rotation_euler = (0, math.pi / 2, 0)
        if bent: bar.rotation_euler = (0, math.pi / 2, 0.15 * (1 if i else -1))   # twisted a bit
        parts.append(bar)
    parts.append(cyl("tip", 0.008, 0.4, top + d * 0.2, M["galv"], verts=8, r2=0.003))
    parts[-1].rotation_euler = (ang, 0, 0)
    if bent:   # crushed / creased look at the kink
        parts.append(cyl("crease", 0.033, 0.05, kink + d * 0.03, M["rust"], verts=8))
        parts[-1].rotation_euler = (ang * 0.5, 0, 0)
    # cable socket box on the pole + guy anchors on the pad
    parts.append(box("sock", (0.08, 0.05, 0.1), (0, -0.05, 0.6), M["darksteel"], bevel=0.003))
    parts.append(cyl("sockN", 0.012, 0.02, (0, -0.08, 0.58), M["brass"], rot=(math.pi / 2, 0, 0), verts=12))
    for sx, sy in ((1, 1), (-1, 1), (1, -1), (-1, -1)):
        parts.append(cyl(f"eye{sx}{sy}", 0.012, 0.04, (sx * 0.25, sy * 0.25, 0.17), M["galv"], verts=8))
    return finish(join(name, parts))

def antenna_bolt():
    return finish(join("SM_RQ_AntennaBolt", [hexnut("n", 0.014, 0.012, (0, 0, 0.006), M["galv"]),
                                             cyl("t", 0.007, 0.03, (0, 0, 0.02), M["galv"], verts=10),
                                             cyl("w", 0.02, 0.003, (0, 0, 0.0015), M["galv"])]), front=(0, -1, 0))

def antenna_cable(connected):
    """Coax from the radio room wall down to the mast socket. Local origin = the socket end."""
    name = "SM_RQ_AntennaCable_Connected" if connected else "SM_RQ_AntennaCable_Loose"
    if connected:
        pts = [Vector((0, -0.02, 0)), Vector((0, -0.1, -0.15)), Vector((0.2, -0.3, -0.5)), Vector((0.8, -0.6, -0.55)),
               Vector((1.6, -0.9, -0.2)), Vector((2.0, -1.0, 0.6))]
    else:   # plug lying in the grass beside the mast
        pts = [Vector((0.05, -0.15, -0.58)), Vector((0.25, -0.3, -0.58)), Vector((0.8, -0.6, -0.57)),
               Vector((1.6, -0.9, -0.2)), Vector((2.0, -1.0, 0.6))]
    parts = [tube("c", pts, 0.005, M["rubber"], res=14)]
    p0 = pts[0]
    plug = cyl("plug", 0.011, 0.03, p0 + Vector((0, 0.012, 0)), M["brass"], verts=12)
    plug.rotation_euler = (math.pi / 2, 0, 0)
    parts.append(plug)
    if connected:   # tape wraps along the cable at the socket
        for i, t in enumerate((0.04, 0.09)):
            w = cyl(f"tape{i}", 0.009, 0.025, (0, -0.02 - t * 0.6, -t * 1.2), M["tape"], verts=12)
            w.rotation_euler = (math.radians(35), 0, 0)
            parts.append(w)
    return finish(join(name, parts))

# =================================================================== STAGE 7 - tuning
def frequency_dial():
    parts = [cyl("bezel", 0.045, 0.008, (0, 0, 0), M["darksteel"], rot=(math.pi / 2, 0, 0), verts=40),
             cyl("face", 0.04, 0.002, (0, -0.005, 0), M["dialface"], rot=(math.pi / 2, 0, 0), verts=40),
             cyl("glass", 0.041, 0.002, (0, -0.0075, 0), M["glass"], rot=(math.pi / 2, 0, 0), verts=40)]
    for i in range(31):   # tick marks over 270 degrees, long every 5
        a = math.radians(-135 + i * 9)
        long = i % 5 == 0
        L = 0.008 if long else 0.004
        r = 0.034
        t = box(f"t{i}", (0.0012, 0.0008, L), (math.sin(a) * (r - L / 2), -0.0062, math.cos(a) * (r - L / 2)), M["ink"])
        t.rotation_euler = (0, a, 0)
        parts.append(t)
    parts.append(box("band", (0.03, 0.0008, 0.004), (0, -0.0062, -0.016), M["needle"]))   # the "correct" band
    return finish(join("SM_RQ_FrequencyDial", parts))

def dial_needle():
    """Origin at the dial centre; rotate about its local forward axis to tune."""
    return finish(join("SM_RQ_DialNeedle", [box("n", (0.0015, 0.001, 0.034), (0, -0.0068, 0.014), M["needle"]),
                                           cyl("hub", 0.004, 0.003, (0, -0.0068, 0), M["darksteel"], rot=(math.pi / 2, 0, 0))]))

# ------------------------------------------------------------------ build all
maintenance_panel(); panel_screw(); service_frame()
terminal_block(); wires_broken(); wires_fixed()
fuse_holder(); fuse(False); fuse(True)
gen_fuel_cap(); gen_terminal_box(); gen_bolt(); gen_start_switch(); gen_lever(); status_lamp(False); status_lamp(True)
battery_bay()
antenna_mast(True); antenna_mast(False); antenna_bolt(); antenna_cable(False); antenna_cable(True)
frequency_dial(); dial_needle()

# smooth shading on round things, flat on boxes (auto smooth by angle)
for o in PARTS:
    for x in scene.objects: x.select_set(False)
    o.select_set(True); bpy.context.view_layer.objects.active = o
    try:
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(35), keep_sharp_edges=True)   # Blender 4.1+
    except Exception:
        # older Blender: split sharp edges by hand
        bm = bmesh.new(); bm.from_mesh(o.data)
        for f in bm.faces: f.smooth = True
        sharp = [e for e in bm.edges if e.is_manifold and e.calc_face_angle(0) > math.radians(35)]
        bmesh.ops.split_edges(bm, edges=sharp)
        bm.to_mesh(o.data); bm.free()

def export(o):
    for x in scene.objects: x.select_set(False)
    o.select_set(True)
    for c in o.children: c.select_set(True)
    loc = o.location.copy(); o.location = (0, 0, 0)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, o.name + ".fbx"), use_selection=True,
                             object_types={'MESH', 'EMPTY'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True, mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, add_leaf_bones=False)
    o.location = loc

# lay them out in a row for the .blend, export each at the origin
x = 0.0
for o in PARTS:
    dims = o.dimensions
    o.location = (x + dims.x / 2, 0, 0)
    x += dims.x + 0.1
for o in PARTS: export(o)
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
print("RADIOQUEST_DONE", len(PARTS), [o.name for o in PARTS])
