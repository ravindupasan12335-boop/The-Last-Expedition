# Builds the Unity export meshes from the Poly Haven props imported into
# G:\Gmora-game Assets\facility\polyhaven_facility.blend (one collection per downloaded asset).
# Makes the "abandoned / broken" variants, then writes one FBX per SM_* object.
# Run inside Blender:  exec(open(r"...\build_polyhaven_props.py").read()); build(); export()
import bpy, bmesh, math
from mathutils import Vector, Matrix

OUT = r"G:\G_Mora\The Last Expedition\Assets\Building\FacilityProps\Models"


def src(name):
    return bpy.data.objects[name]


def export_col():
    c = bpy.data.collections.get("Export")
    if c is None:
        c = bpy.data.collections.new("Export")
        bpy.context.scene.collection.children.link(c)
    return c


def dup(o, offset=Matrix()):
    """Copy an object with its mesh, baking its world transform (plus an extra one) into the vertices."""
    n = o.copy(); n.data = o.data.copy(); n.parent = None
    n.data.transform(offset @ o.matrix_world)
    n.matrix_world = Matrix()
    export_col().objects.link(n)
    return n


def join(objs, name):
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name; o.data.name = name
    # centre on X/Y, bottom at Z = 0
    vs = [v.co for v in o.data.vertices]
    mn = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
    mx = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    o.data.transform(Matrix.Translation(-Vector(((mn.x + mx.x) / 2, (mn.y + mx.y) / 2, mn.z))))
    return o


def recentre(o):
    """Move the mesh so it is centred on X/Y with its bottom at Z = 0."""
    mn, mx = bbox([v.co for v in o.data.vertices])
    o.data.transform(Matrix.Translation(-Vector(((mn.x + mx.x) / 2, (mn.y + mx.y) / 2, mn.z))))
    return o


def islands(o):
    bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
    seen = set(); out = []
    for v in bm.verts:
        if v.index in seen:
            continue
        st = [v]; seen.add(v.index); ids = []
        while st:
            c = st.pop(); ids.append(c.index)
            for e in c.link_edges:
                n = e.other_vert(c)
                if n.index not in seen:
                    seen.add(n.index); st.append(n)
        out.append(ids)
    bm.free()
    return out


def edit_islands(o, fn):
    """fn(island_vert_coords, island_material_indices) -> 'delete' | Matrix | None"""
    isl = islands(o)
    bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
    kill = []
    for ids in isl:
        vs = [bm.verts[i] for i in ids]
        mats = {f.material_index for v in vs for f in v.link_faces}
        r = fn([v.co.copy() for v in vs], mats)
        if r == 'delete':
            kill += vs
        elif r is not None:
            for v in vs:
                v.co = r @ v.co
    bmesh.ops.delete(bm, geom=list(set(kill)), context='VERTS')
    bm.to_mesh(o.data); bm.free(); o.data.update()


def off_material(o, slot_name, new_name, kill_emission=True):
    """Give the object a copy of a material with emission removed (dead light)."""
    for s in o.material_slots:
        if s.material and s.material.name == slot_name:
            m = bpy.data.materials.get(new_name) or s.material.copy()
            m.name = new_name
            if kill_emission and m.node_tree:
                for n in m.node_tree.nodes:
                    if n.type == 'BSDF_PRINCIPLED':
                        n.inputs['Emission Strength'].default_value = 0.0
            s.material = m


def bbox(coords):
    return (Vector((min(c.x for c in coords), min(c.y for c in coords), min(c.z for c in coords))),
            Vector((max(c.x for c in coords), max(c.y for c in coords), max(c.z for c in coords))))


def build():
    ex = export_col()
    for o in list(ex.objects):
        bpy.data.objects.remove(o)
    made = {}
    T = Matrix.Translation

    # --- metal office desk: two drawers pulled out, one missing (lies on the floor as its own prop)
    parts = [dup(src('metal_office_desk')), dup(src('metal_office_desk_tray_01')), dup(src('metal_office_desk_tray_02'))]
    pulls = {'metal_office_desk_drawer_01': 0.28, 'metal_office_desk_drawer_02': 0.0, 'metal_office_desk_drawer_03': 0.0,
             'metal_office_desk_drawer_04': 0.12, 'metal_office_desk_drawer_05': 0.0}
    for n, d in pulls.items():
        parts.append(dup(src(n), T((0, -d, 0))))
    made['SM_MetalDesk'] = join(parts, 'SM_MetalDesk')
    made['SM_DeskDrawer'] = join([dup(src('metal_office_desk_drawer_06'))], 'SM_DeskDrawer')

    # --- worn wooden cabinet: drawers part-open
    parts = [dup(src('WoodenTable_03_body')), dup(src('WoodenTable_03_door'))]
    for n, d in (('WoodenTable_03_drawer01', 0.2), ('WoodenTable_03_drawer02', 0.0),
                 ('WoodenTable_03_drawer03', 0.08), ('WoodenTable_03_drawer04', 0.0)):
        parts.append(dup(src(n), T((0, -d, 0))))
    made['SM_WoodenCabinet'] = join(parts, 'SM_WoodenCabinet')

    made['SM_ToolCart'] = join([dup(src('tool_cart'))], 'SM_ToolCart')
    made['SM_MetalRack'] = join([dup(src('worn_metal_rack'))], 'SM_MetalRack')
    made['SM_DrillPress'] = join([dup(src('old_drill_press')), dup(src('old_drill_press_cable'))], 'SM_DrillPress')

    # --- broken machines: gauge / screen glass smashed out
    comp = join([dup(src('old_military_compressor'))], 'SM_Compressor_Broken')
    gi = [i for i, s in enumerate(comp.material_slots) if s.material.name.endswith('glass')]
    edit_islands(comp, lambda c, m: 'delete' if m & set(gi) else None)
    made['SM_Compressor_Broken'] = comp
    made['SM_ControlPanel'] = join([dup(src('vintage_spacecraft_instrument'))], 'SM_ControlPanel')
    cp = join([dup(src('vintage_spacecraft_instrument'))], 'SM_ControlPanel_Broken')
    gi = [i for i, s in enumerate(cp.material_slots) if s.material.name.endswith('glass')]
    edit_islands(cp, lambda c, m: 'delete' if m & set(gi) else None)
    made['SM_ControlPanel_Broken'] = cp

    # --- power box with its door hanging open
    box = dup(src('power_box_01_box')); door = dup(src('power_box_01_door'))
    mn, mx = bbox([v.co for v in door.data.vertices])
    hinge = Vector((mn.x, mn.y, 0))
    door.data.transform(T(hinge) @ Matrix.Rotation(math.radians(-105), 4, 'Z') @ T(-hinge))
    made['SM_PowerBox_Open'] = join([box, door], 'SM_PowerBox_Open')

    # --- hanging twin-tube light: intact, and one dropped off its left chain
    made['SM_TubeLight_Hanging'] = join([dup(src('caged_hanging_light'))], 'SM_TubeLight_Hanging')
    hb = recentre(dup(src('caged_hanging_light')))
    body_top = 0.75 - 0.555  # (after recentre the fixture's bottom is z 0) body sits below this height
    chains_r = []
    def is_chain(c):
        return min(p.z for p in c) > body_top
    for ids in islands(hb):
        c = [hb.data.vertices[i].co for i in ids]
        if is_chain(c) and sum(p.x for p in c) / len(c) > 0:
            chains_r += c
    pivot = Vector((sum(p.x for p in chains_r) / len(chains_r), 0, min(p.z for p in chains_r)))
    rot = T(pivot) @ Matrix.Rotation(math.radians(-38), 4, 'Y') @ T(-pivot)
    edit_islands(hb, lambda c, m: ('delete' if sum(p.x for p in c) < 0 else None) if is_chain(c) else rot)
    off_material(hb, 'caged_hanging_light', 'caged_hanging_light_off')
    made['SM_TubeLight_Hanging_Broken'] = join([hb], 'SM_TubeLight_Hanging_Broken')

    # --- ceiling batten (four-tube strip): intact, and one with tubes missing
    made['SM_TubeLight_Batten'] = join([dup(src('mounted_fluorescent_lights_b'))], 'SM_TubeLight_Batten')
    bb = recentre(dup(src('mounted_fluorescent_lights_b')))
    gi = {i for i, s in enumerate(bb.material_slots) if s.material.name.endswith('glass')}
    cnt = [0]
    def drop_some(c, m):
        if not (m & gi):
            return None
        cnt[0] += 1
        x = sum(p.x for p in c) / len(c)
        return 'delete' if (x > 0.05 or cnt[0] % 3 == 0) else None
    edit_islands(bb, drop_some)
    off_material(bb, 'mounted_fluorescent_lights_glass', 'mounted_fluorescent_lights_glass_off')
    made['SM_TubeLight_Batten_Broken'] = join([bb], 'SM_TubeLight_Batten_Broken')

    # --- industrial dome lamp: intact, and one with the glass gone and the bulb dead
    made['SM_IndustrialLamp'] = join([dup(src('hanging_industrial_lamp'))], 'SM_IndustrialLamp')
    lb = dup(src('hanging_industrial_lamp'))
    gi = {i for i, s in enumerate(lb.material_slots) if s.material.name.endswith('glass')}
    edit_islands(lb, lambda c, m: 'delete' if m & gi else None)
    off_material(lb, 'hanging_industrial_lamp', 'hanging_industrial_lamp_off')
    made['SM_IndustrialLamp_Broken'] = join([lb], 'SM_IndustrialLamp_Broken')

    # row them up for a check render
    x = 0.0
    for n in sorted(made):
        o = made[n]
        o.location = (x + o.dimensions.x / 2, 6.0, 0)
        x += o.dimensions.x + 0.25
    return {n: [round(v, 2) for v in o.dimensions] for n, o in made.items()}


def export():
    import os
    os.makedirs(OUT, exist_ok=True)
    done = []
    for o in export_col().objects:
        if o.type != 'MESH':
            continue
        loc = o.location.copy(); o.location = (0, 0, 0)
        for p in bpy.context.view_layer.objects:
            p.select_set(False)
        o.hide_set(False); o.select_set(True); bpy.context.view_layer.objects.active = o
        bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, o.name + ".fbx"), use_selection=True, object_types={'MESH'},
                                 axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                                 apply_scale_options='FBX_SCALE_UNITS', path_mode='STRIP', mesh_smooth_type='FACE')
        o.location = loc
        done.append(o.name)
    return done
