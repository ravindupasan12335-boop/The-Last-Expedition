"""Exports the Poly Haven nature .blend files (G:/Gmora-game Assets/New folder (2)) as game-ready FBX + PNG + manifest.
Re-run per asset: see the config examples in Assets/Editor/NatureScanSetup.cs. Then Tools > The Last Expedition > Nature > Set Up Nature Scans.
"""

import bpy, bmesh, sys, json, math, os
import numpy as np
from mathutils import Vector, Matrix

cfg = json.loads(sys.argv[sys.argv.index('--') + 1])
ASSET = cfg['name']
OUT = cfg['out']                      # absolute output folder (inside Unity Assets)
TEX = os.path.join(OUT, 'Textures')
os.makedirs(TEX, exist_ok=True)
manifest = {'name': ASSET, 'kind': cfg['kind'], 'parts': [], 'materials': {}}
dg = bpy.context.evaluated_depsgraph_get()

# ------------------------------------------------------------------ images

def upstream_image(sock, seen=None):
    """First image texture feeding this socket (walks back through any nodes)."""
    if seen is None: seen = set()
    for l in sock.links:
        n = l.from_node
        if n.name in seen: continue
        seen.add(n.name)
        if n.type == 'TEX_IMAGE' and n.image: return n.image
        for s in n.inputs:
            im = upstream_image(s, seen)
            if im: return im
    return None

def principled(mat):
    for n in mat.node_tree.nodes:
        if n.type == 'BSDF_PRINCIPLED': return n
    return None

def mat_images(mat):
    p = principled(mat)
    r = {'base': None, 'alpha': None, 'normal': None, 'rough': None}
    # Poly Haven names first (<asset>_diff / _alpha / _nor_gl / _rough), wiring as fallback
    stem = mat.name
    imgs = [n.image for n in mat.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image]
    def named(tag):
        own = [i for i in imgs if i.name.startswith(stem + '_' + tag)]
        anyn = [i for i in imgs if ('_' + tag) in i.name]
        return (own or anyn or [None])[0]
    r['base'] = named('diff'); r['alpha'] = named('alpha'); r['normal'] = named('nor'); r['rough'] = named('rough')
    if r['alpha'] is None: r['alpha'] = named('mask') if p is not None and p.inputs['Alpha'].links else None
    if p is not None:
        for k, inp in (('base', 'Base Color'), ('alpha', 'Alpha'), ('normal', 'Normal'), ('rough', 'Roughness')):
            if r[k] is None: r[k] = upstream_image(p.inputs[inp])
    return r

def px(img):
    img.reload() if img.source == 'FILE' and not img.has_data else None
    w, h = img.size
    a = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    a = a.reshape(h, w, 4)
    if img.is_float and img.colorspace_settings.name not in ('Non-Color', 'Linear Rec.709', 'Raw'):
        c = np.clip(a[..., :3], 0, 1)   # 16-bit / float colour images load linear: back to sRGB for an 8-bit PNG
        a[..., :3] = np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)
    return a

def save_png(arr, name, noncolor=False, size=None):
    h, w = arr.shape[:2]
    im = bpy.data.images.new(name, w, h, alpha=True, float_buffer=False)
    if noncolor: im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(np.clip(arr, 0, 1).astype(np.float32).ravel())
    if size and size < w: im.scale(size, size)
    path = os.path.join(TEX, name + '.png')
    im.filepath_raw = path
    im.file_format = 'PNG'
    im.save()
    bpy.data.images.remove(im)
    return os.path.relpath(path, OUT).replace('\\', '/')

def export_material(mat, outname, alpha_cutout=False):
    if outname in manifest['materials']: return
    imgs = mat_images(mat)
    entry = {'alpha': False}
    base = px(imgs['base']) if imgs['base'] else None
    if base is not None:
        b = base.copy()
        if imgs['alpha'] is not None:
            al = px(imgs['alpha'])
            if al.shape[:2] == b.shape[:2]:
                b[..., 3] = al[..., 0]
                entry['alpha'] = True
        elif alpha_cutout:
            entry['alpha'] = True
        else:
            b[..., 3] = 1.0
        if entry['alpha']:
            if cfg.get('leaf_recolor'): b = recolor_leaves(b, cfg['leaf_recolor'])
            b = dilate(b)   # leaf colour under the cut-out edges: no white fringe / silvery look in the distance
        entry['base'] = save_png(b, outname + '_albedo')
    if imgs['normal'] is not None:
        n = px(imgs['normal']).copy(); n[..., 3] = 1
        entry['normal'] = save_png(n, outname + '_normal', noncolor=True)
    if imgs['rough'] is not None:
        r = px(imgs['rough'])
        m = np.zeros_like(r); m[..., 3] = 1.0 - r[..., 0]
        entry['mask'] = save_png(m, outname + '_mask', noncolor=True)
    manifest['materials'][outname] = entry

# ------------------------------------------------------------------ mesh helpers

def mesh_tris(me):
    return sum(len(p.vertices) - 2 for p in me.polygons)

def evaluated_copy(obj, name):
    d = bpy.context.evaluated_depsgraph_get(); d.update()
    me = bpy.data.meshes.new_from_object(obj.evaluated_get(d), preserve_all_data_layers=True, depsgraph=d)
    me.name = name
    return me

def decimated(me, target, name):
    """Copy of mesh me collapsed to about `target` triangles."""
    t = mesh_tris(me)
    tmp = bpy.data.objects.new('_dec', me.copy())
    bpy.context.scene.collection.objects.link(tmp)
    if target < t:
        m = tmp.modifiers.new('dec', 'DECIMATE'); m.ratio = max(0.002, target / t); m.use_collapse_triangulate = True
    out = evaluated_copy(tmp, name)
    bpy.data.objects.remove(tmp)
    return out

def bm_append(dst, me):
    dst.from_mesh(me)  # appends

def split_by_materials(me, keep_idx):
    """Copy of me with only faces whose material index is in keep_idx."""
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index not in keep_idx], context='FACES')
    out = me.copy(); bm.to_mesh(out); bm.free()
    return out

def dedupe(me):
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    seen = set(); kill = []
    for f in bm.faces:
        k = frozenset(v.index for v in f.verts)
        if k in seen: kill.append(f)
        else: seen.add(k)
    if kill: bmesh.ops.delete(bm, geom=kill, context='FACES')
    bm.to_mesh(me); bm.free()
    return len(kill)

def join(meshes, name, mats):
    bm = bmesh.new()
    for m in meshes: bm_append(bm, m)
    out = bpy.data.meshes.new(name); bm.to_mesh(out); bm.free()
    for m in mats: out.materials.append(m)
    return out

def recenter(meshes, wood_mesh):
    """Moves everything so the trunk base / object centre is at x=z=0 (Blender x,y). Keeps authored height."""
    co = np.array([v.co[:] for v in wood_mesh.vertices]) if wood_mesh and len(wood_mesh.vertices) else None
    if co is None: return Vector()
    zmin = co[:, 2].min()
    low = co[co[:, 2] < zmin + 1.0]
    if len(low) < 8: low = co
    c = Vector(((low[:, 0].min() + low[:, 0].max()) / 2, (low[:, 1].min() + low[:, 1].max()) / 2, 0))
    for m in meshes:
        m.transform(Matrix.Translation(-c))
    return c

def trunk_info(wood_mesh):
    co = np.array([v.co[:] for v in wood_mesh.vertices])
    zmin, zmax = co[:, 2].min(), co[:, 2].max()
    sl = co[(co[:, 2] > zmin + 0.25) & (co[:, 2] < zmin + 1.2)]
    if len(sl) < 8: sl = co
    rx = (sl[:, 0].max() - sl[:, 0].min()) / 2; ry = (sl[:, 1].max() - sl[:, 1].min()) / 2
    full = co
    return {'radius': float(max(0.08, 0.85 * (rx + ry) / 2)),
            'bottom': float(zmin), 'top': float(zmax),
            'size': [float(full[:, 0].max() - full[:, 0].min()), float(zmax - zmin), float(full[:, 1].max() - full[:, 1].min())]}

def foliage_normals(me, fol_idx):
    """Foliage cards get soft normals pointing out of the crown (no flat-card look); wood keeps its own."""
    me.update()
    cn = [Vector(n.vector) for n in me.corner_normals]
    fol_pts = [me.vertices[v].co for p in me.polygons if p.material_index in fol_idx for v in p.vertices]
    if not fol_pts: return
    lo = Vector((min(p.x for p in fol_pts), min(p.y for p in fol_pts), min(p.z for p in fol_pts)))
    hi = Vector((max(p.x for p in fol_pts), max(p.y for p in fol_pts), max(p.z for p in fol_pts)))
    ctr = (lo + hi) / 2; ctr.z = lo.z + (hi.z - lo.z) * 0.4
    for p in me.polygons:
        if p.material_index not in fol_idx: continue
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            d = (co - ctr); d.z *= 0.7
            n = d.normalized() if d.length > 1e-4 else Vector((0, 0, 1))
            cn[li] = (n * 0.85 + Vector((0, 0, 0.35))).normalized()
    me.normals_split_custom_set([n[:] for n in cn])

# ------------------------------------------------------------------ export

def export_fbx(objs, path):
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'}, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True, mesh_smooth_type='OFF',
                             use_mesh_modifiers=False, path_mode='STRIP', embed_textures=False, add_leaf_bones=False,
                             use_custom_props=False)

def emit_part(part, lod_meshes, wood_for_info, extra=None):
    """Creates <part>_LOD0.. objects at the origin, exports <part>.fbx, records it in the manifest."""
    objs = []
    for i, me in enumerate(lod_meshes):
        old = bpy.data.objects.get(f'{part}_LOD{i}')
        if old is not None: old.name = old.name + '_source'   # keep the exported name exact (no .001)
        o = bpy.data.objects.new(f'{part}_LOD{i}', me)
        bpy.context.scene.collection.objects.link(o)
        objs.append(o)
    path = os.path.join(OUT, part + '.fbx')
    export_fbx(objs, path)
    info = {'name': part, 'fbx': part + '.fbx', 'lods': [mesh_tris(m) for m in lod_meshes]}
    if wood_for_info is not None: info['trunk'] = trunk_info(wood_for_info)
    if extra: info.update(extra)
    manifest['parts'].append(info)
    print('##PART', part, info['lods'], info.get('trunk'))
    for o in objs: bpy.data.objects.remove(o)

def mat_out_name(m):
    return m.name


# ------------------------------------------------------------------ rose bush (othonna -> rose bush)

def rgb_to_hsv(c):
    r, g, b = c[..., 0], c[..., 1], c[..., 2]
    mx = np.max(c[..., :3], -1); mn = np.min(c[..., :3], -1); d = mx - mn + 1e-6
    h = np.where(mx == r, ((g - b) / d) % 6, np.where(mx == g, (b - r) / d + 2, (r - g) / d + 4)) * 60.0
    s_ = np.where(mx > 0, (mx - mn) / (mx + 1e-6), 0)
    return h, s_, mx

def hsv_to_rgb(h, s_, v):
    c = v * s_; x = c * (1 - np.abs((h / 60.0) % 2 - 1)); m = v - c
    z = np.zeros_like(h); k = (h // 60).astype(int) % 6
    r = np.choose(k, [c, x, z, z, x, c]); g = np.choose(k, [x, c, c, x, z, z]); b = np.choose(k, [z, z, x, c, c, x])
    return np.stack([r + m, g + m, b + m], -1)

def recolor_leaves(img, opt):
    """Grey-green succulent leaves -> fresh rose-leaf green. Brown stems (other hues) stay as they are."""
    h, s_, v = rgb_to_hsv(img)
    leafy = (h > 55) & (h < 190) & (img[..., 3] > 0.5)
    nh = np.full_like(h, opt.get('hue', 100.0)) + (h - 100.0) * 0.15
    ns = np.clip(np.maximum(s_ * 1.8, opt.get('min_sat', 0.45)), 0, 0.85)
    nv = np.clip(v * opt.get('value', 0.8), 0, 1)
    out = img.copy()
    out[..., :3] = np.where(leafy[..., None], hsv_to_rgb(nh, ns, nv), img[..., :3])
    return out

def rose_texture(name, inner, outer):
    """Petal colour: dark at the heart of the flower (v=0) to light at the petal tips (v=1)."""
    n = 128
    v = np.linspace(0, 1, n)[:, None, None]
    col = np.array(inner)[None, None, :] * (1 - v) + np.array(outer)[None, None, :] * v
    noise = np.random.RandomState(7).rand(n, n, 1) * 0.04
    img = np.ones((n, n, 4), np.float32); img[..., :3] = np.clip(np.repeat(col, n, 1) - noise, 0, 1)
    return save_png(img, name + '_albedo')

def rose_mesh(bm, uvl, c, up, side, size, detail, mi, rnd):
    """One low-poly rose at c facing `up`: a bud and rings of cupped petals (detail 2 / 1 / 0 = ~50 / ~25 / ~12 tris)."""
    fwd = up.cross(side).normalized(); side = fwd.cross(up).normalized()
    def P(r, ang, h):
        return c + (side * math.cos(ang) + fwd * math.sin(ang)) * r * size + up * h * size
    def face(vs, uvs):
        f = bm.faces.new([bm.verts.new(v) for v in vs]); f.material_index = mi
        for l, uv in zip(f.loops, uvs): l[uvl].uv = uv
    spin = rnd.uniform(0, math.tau)
    # bud: a little cone
    nb = 5 if detail else 4
    tip = c + up * size * 0.55
    for i in range(nb):
        a0 = spin + i / nb * math.tau; a1 = spin + (i + 1) / nb * math.tau
        face([P(0.18, a0, 0.1), P(0.18, a1, 0.1), tip], [(0.2, 0.0), (0.8, 0.0), (0.5, 0.25)])
    rings = [(5, 0.42, 0.45, 0.30), (6, 0.75, 0.25, 0.65)] if detail else [(5, 0.7, 0.3, 0.5)]
    for (count, rad, lift, vmid) in rings:
        for i in range(count):
            a = spin + (i + 0.5 * (rad > 0.5)) / count * math.tau
            w = math.pi / count * 1.25
            base_l, base_r = P(rad * 0.25, a - w * 0.6, 0.0), P(rad * 0.25, a + w * 0.6, 0.0)
            mid_l, mid_r = P(rad * 0.7, a - w, lift * 0.6), P(rad * 0.7, a + w, lift * 0.6)
            tip_l, tip_r = P(rad, a - w * 0.7, lift), P(rad, a + w * 0.7, lift)
            if detail >= 2:
                face([base_l, base_r, mid_r, mid_l], [(0.3, 0.1), (0.7, 0.1), (0.9, vmid), (0.1, vmid)])
                face([mid_l, mid_r, tip_r, tip_l], [(0.1, vmid), (0.9, vmid), (0.8, 1.0), (0.2, 1.0)])
            else:
                face([base_l, base_r, tip_r, tip_l], [(0.3, 0.1), (0.7, 0.1), (0.8, 1.0), (0.2, 1.0)])

def add_roses(part, src, lod_meshes, mats, part_index):
    """Puts roses on the outer, upper leaves of the bush (same spots in every LOD, fewer/simpler further away)."""
    import random
    opt = cfg['roses']
    colours = opt['colours']
    cname, inner, outer = colours[part_index % len(colours)]
    mname = f'{ASSET}_rose_{cname}'
    rmat = bpy.data.materials.get(mname) or bpy.data.materials.new(mname)
    if mname not in manifest['materials']:
        manifest['materials'][mname] = {'alpha': False, 'base': rose_texture(mname, inner, outer), 'petals': True}
    leaf_idx = {i for i, m in enumerate(mats) if m and 'leaves' in m.name}
    co = np.array([v.co[:] for v in src.vertices])
    zmin, zmax = co[:, 2].min(), co[:, 2].max(); h = zmax - zmin
    cx, cy = (co[:, 0].min() + co[:, 0].max()) / 2, (co[:, 1].min() + co[:, 1].max()) / 2
    rmax = max(1e-3, np.hypot(co[:, 0] - cx, co[:, 1] - cy).max())
    cands = []
    for p in src.polygons:
        if leaf_idx and p.material_index not in leaf_idx: continue
        c = p.center
        hz = (c.z - zmin) / h; rr = math.hypot(c.x - cx, c.y - cy) / rmax
        if hz < 0.35: continue
        score = hz * 0.6 + rr * 0.5
        if score > 0.55: cands.append((score, Vector(c)))
    rnd = random.Random(11 + part_index)
    rnd.shuffle(cands); cands.sort(key=lambda t: -t[0] + rnd.random() * 0.35)
    want = int(np.clip(round(h * opt.get('per_metre', 14)), 4, 30))
    size_k = opt.get('size', 0.09) * max(0.7, min(1.3, (h / 1.4) ** 0.4))
    spots = []
    for _, c in cands:
        if all((c - s).length > size_k * 2.2 for s in spots): spots.append(c)
        if len(spots) >= want: break
    centre = Vector((cx, cy, zmin + h * 0.35))
    for li, me in enumerate(lod_meshes):
        detail = 2 if li == 0 else (1 if li == 1 else 0)
        use = spots if li < 2 else spots[::2]
        me.materials.append(rmat); mi = len(me.materials) - 1
        bm = bmesh.new(); bm.from_mesh(me)
        uvl = bm.loops.layers.uv.active or bm.loops.layers.uv.new('UVMap')
        r2 = random.Random(5 + part_index)
        for c in use:
            out = (c - centre); out.z = 0
            out = out.normalized() if out.length > 1e-4 else Vector((1, 0, 0))
            up = (Vector((0, 0, 1)) * 0.75 + out * 0.45).normalized()
            side = up.cross(Vector((0, 0, 1))).normalized() if abs(up.z) < 0.999 else Vector((1, 0, 0))
            rose_mesh(bm, uvl, c + up * size_k * 0.15, up, side, size_k * r2.uniform(0.85, 1.2), detail, mi, r2)
        bm.to_mesh(me); bm.free()
    print('##ROSES', part, len(spots), 'size', round(size_k, 3))

# ------------------------------------------------------------------ LOD-based assets (rocks, logs, small trees, plants)

def lod_asset():
    groups = {}
    for o in bpy.data.objects:
        if o.type != 'MESH': continue
        n = o.name
        base = n.rsplit('_LOD', 1)[0] if '_LOD' in n else n
        lod = int(n.rsplit('_LOD', 1)[1]) if '_LOD' in n else 0
        groups.setdefault(base, {})[lod] = o
    src_lod = cfg.get('source_lod', 'lowest')
    targets = cfg['targets']
    for base, lods in sorted(groups.items()):
        if cfg.get('parts') and base not in cfg['parts']: continue
        if src_lod == 'lowest': src = lods[max(lods)]
        else: src = lods.get(src_lod, lods[max(lods)])
        me0 = evaluated_copy(src, base + '_src')
        me0.transform(src.matrix_world)
        mats = list(src.data.materials)
        for m in mats: export_material(m, mat_out_name(m))
        lod_meshes = [decimated(me0, t, f'{base}_LOD{i}') for i, t in enumerate(targets)]
        for m in lod_meshes:
            m.materials.clear()
            for mm in mats: m.materials.append(mm)
        if cfg.get('roses'):
            add_roses(base, me0, lod_meshes, mats, sorted(groups).index(base))
        recenter(lod_meshes + [me0], me0)
        emit_part(base, lod_meshes, me0)

# ------------------------------------------------------------------ geometry-nodes trees (foliage cards)

CELL = 512

def render_cluster_views(obj, bake_scene, cam):
    """Renders the cluster (unlit albedo, transparent bg) from 2 sides. Returns [(rgba, centre, u, v, size)]."""
    me = obj.data
    co = np.array([v.co[:] for v in me.vertices])
    lo, hi = co.min(0), co.max(0)
    c = Vector(((lo + hi) / 2).tolist()); ext = hi - lo
    order = np.argsort(ext)   # smallest .. largest
    views = []
    for normal_axis in (order[0], order[1]):
        n = Vector([1.0 if i == normal_axis else 0.0 for i in range(3)])
        others = [i for i in range(3) if i != normal_axis]
        # v = the most vertical of the other two (z if possible), u = v x n
        vax = 2 if 2 in others else others[1]
        v = Vector([1.0 if i == vax else 0.0 for i in range(3)])
        u = v.cross(n)
        s = float(max(ext[others[0]], ext[others[1]])) * 1.04
        tmp = bpy.data.objects.new('_bake', me)
        bake_scene.collection.objects.link(tmp)
        cam.data.ortho_scale = s
        cam.location = c + n * (s * 2 + 1)
        cam.rotation_euler = Matrix((u, v, n)).transposed().to_euler()
        cam.data.clip_end = s * 6 + 5
        path = os.path.join(bpy.app.tempdir, f'_card_{obj.name}_{normal_axis}.png')
        bake_scene.render.filepath = path
        bpy.ops.render.render(write_still=True, scene=bake_scene.name)
        bake_scene.collection.objects.unlink(tmp); bpy.data.objects.remove(tmp)
        im = bpy.data.images.load(path)
        arr = px(im).copy(); bpy.data.images.remove(im)
        views.append((arr, c, u, v, s))
    return views

def unlit_material(src):
    """Emission copy of a material: albedo colour, alpha from its alpha map (for the card bake)."""
    m = bpy.data.materials.new('_unlit_' + src.name)
    m.use_nodes = True
    nt = m.node_tree; nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    em = nt.nodes.new('ShaderNodeEmission')
    tr = nt.nodes.new('ShaderNodeBsdfTransparent')
    mix = nt.nodes.new('ShaderNodeMixShader')
    imgs = mat_images(src)
    uv = nt.nodes.new('ShaderNodeUVMap')
    if imgs['base']:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = imgs['base']
        nt.links.new(uv.outputs[0], t.inputs[0]); nt.links.new(t.outputs['Color'], em.inputs['Color'])
    if imgs['alpha']:
        a = nt.nodes.new('ShaderNodeTexImage'); a.image = imgs['alpha']; a.interpolation = 'Closest'
        nt.links.new(uv.outputs[0], a.inputs[0])
        g = nt.nodes.new('ShaderNodeMath'); g.operation = 'GREATER_THAN'; g.inputs[1].default_value = 0.5
        nt.links.new(a.outputs['Color'], g.inputs[0]); nt.links.new(g.outputs[0], mix.inputs[0])
    else:
        mix.inputs[0].default_value = 1.0
    nt.links.new(tr.outputs[0], mix.inputs[1]); nt.links.new(em.outputs[0], mix.inputs[2])
    nt.links.new(mix.outputs[0], out.inputs[0])
    return m

def dilate(atlas, it=24):
    rgb = atlas[..., :3].copy(); a = atlas[..., 3] > 0.5
    filled = a.copy()
    for _ in range(it):
        acc = np.zeros_like(rgb); cnt = np.zeros(a.shape, np.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            sh = np.roll(filled, (dy, dx), (0, 1)); shc = np.roll(rgb, (dy, dx), (0, 1))
            acc += shc * sh[..., None]; cnt += sh
        new = (~filled) & (cnt > 0)
        rgb[new] = acc[new] / cnt[new][:, None]
        filled |= new
    rgb[~filled] = rgb[filled].mean(0) if filled.any() else 0
    out = atlas.copy(); out[..., :3] = rgb
    return out


def thin_cards(me, keep, seed):
    """Keeps a random `keep` share of the foliage cards and enlarges the rest a bit so the crown stays full."""
    import random
    rnd = random.Random(1234 + seed)
    grow = min(2.0, (1.0 / keep) ** 0.25)
    bm = bmesh.new(); bm.from_mesh(me)
    kill = []
    for f in bm.faces:
        if rnd.random() > keep: kill.append(f); continue
        c = f.calc_center_median()
        for v in f.verts: v.co = c + (v.co - c) * grow
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    bm.to_mesh(me); bm.free()

def drop_thin_twigs(me, min_r, mat_name):
    """Deletes twig faces thinner than min_r (uses the tree's 'radius' attribute), only on the twig material."""
    if 'radius' not in me.attributes: print('##NO_RADIUS'); return
    r = np.zeros(len(me.vertices), np.float32); me.attributes['radius'].data.foreach_get('value', r)
    bm = bmesh.new(); bm.from_mesh(me)
    idx = {j for j, m in enumerate(me.materials) if m and m.name == mat_name}
    bm.verts.ensure_lookup_table()
    kill = [f for f in bm.faces if f.material_index in idx and min(r[v.index] for v in f.verts) < min_r]
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bm.to_mesh(me); bm.free()

def decimate_per_material(me, target, mats):
    """Caps open ends (so collapse can work), then decimates each wood material on its own share of the target."""
    parts = []
    counts = {}
    for p in me.polygons: counts[p.material_index] = counts.get(p.material_index, 0) + len(p.vertices) - 2
    total = max(1, sum(counts.values()))
    for mi, n in counts.items():
        sub = split_by_materials(me, {mi})
        bm = bmesh.new(); bm.from_mesh(sub)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        res = bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=10)
        for f in res.get('faces', []): f.material_index = mi
        bm.to_mesh(sub); bm.free()
        parts.append(decimated(sub, max(200, int(target * n / total)), 'wd'))
    return join(parts, 'wood', mats)

def gn_tree():
    gn = [o for o in bpy.data.objects if o.name.endswith('_geometry_nodes')][0]
    mods = [m for m in gn.modifiers if m.type == 'NODES']
    groups = {m.node_group for m in mods}
    coll_nodes = [n for g in groups for n in g.nodes if n.type == 'COLLECTION_INFO' and n.inputs[0].default_value]
    colls = []
    for n in coll_nodes:
        if n.inputs[0].default_value not in colls: colls.append(n.inputs[0].default_value)
    clusters = [o for c in colls for o in c.objects if o.type == 'MESH']
    print('##CLUSTERS', [o.name for o in clusters])

    # ---- bake scene
    sc = bpy.data.scenes.new('_bake')
    eng = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items]
    sc.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in eng else 'BLENDER_EEVEE_NEXT'
    sc.render.resolution_x = sc.render.resolution_y = CELL
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_mode = 'RGBA'
    sc.view_settings.view_transform = 'Standard'; sc.view_settings.look = 'None'
    try: sc.eevee.taa_render_samples = 16
    except Exception: pass
    sc.world = bpy.data.worlds.new('_w')
    cam = bpy.data.objects.new('_cam', bpy.data.cameras.new('_cam')); cam.data.type = 'ORTHO'
    sc.collection.objects.link(cam); sc.camera = cam

    # swap materials on the cluster meshes for the bake (restored after)
    saved = {}
    for o in clusters:
        saved[o.name] = list(o.data.materials)
        for i, m in enumerate(o.data.materials):
            if m: o.data.materials[i] = unlit_material(m)
    cells = []
    for o in clusters:
        for view in render_cluster_views(o, sc, cam): cells.append((o, view))
    for o in clusters:
        for i, m in enumerate(saved[o.name]): o.data.materials[i] = m

    ncol = int(math.ceil(math.sqrt(len(cells))))
    nrow = int(math.ceil(len(cells) / ncol))
    atlas = np.zeros((nrow * CELL, ncol * CELL, 4), np.float32)
    W, H = ncol * CELL, nrow * CELL
    # square atlas size for Unity (power of two)
    side = 1 << int(math.ceil(math.log2(max(W, H))))
    atlas = np.zeros((side, side, 4), np.float32)
    fol = bpy.data.materials.new(f'{ASSET}_foliage')
    card_data = {}
    for k, (o, (arr, c, u, v, s)) in enumerate(cells):
        r, col = divmod(k, ncol)
        y0 = r * CELL; x0 = col * CELL
        atlas[y0:y0 + CELL, x0:x0 + CELL] = arr
        card_data.setdefault(o.name, []).append((c, u, v, s, (x0 / side, y0 / side, (x0 + CELL) / side, (y0 + CELL) / side)))
    atlas = dilate(atlas)
    albedo = save_png(atlas, f'{ASSET}_foliage_albedo')
    manifest['materials'][fol.name] = {'alpha': True, 'base': albedo, 'foliage': True}

    # ---- card meshes replace the cluster meshes (same objects, same transforms)
    uvname = gn.data.uv_layers.active.name if gn.data.uv_layers.active else 'UVMap'
    for o in clusters:
        bm = bmesh.new(); uvl = bm.loops.layers.uv.new(uvname)
        for (c, u, v, s, (ua, va, ub, vb)) in card_data[o.name]:
            h = s / 2
            corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
            vs = [bm.verts.new(c + u * (a * h) + v * (b * h)) for a, b in corners]
            f = bm.faces.new(vs)
            for loop, (a, b) in zip(f.loops, corners):
                loop[uvl].uv = (ua + (ub - ua) * (a + 1) / 2, va + (vb - va) * (b + 1) / 2)
        me = bpy.data.meshes.new(o.name + '_card'); bm.to_mesh(me); bm.free()
        me.materials.append(fol)
        o.data = me

    # ---- wood materials
    wood_mats = []
    lods_cfg = cfg['lods']   # [{density, wood}]
    ins_density = cfg['density_inputs']; ins_scale = cfg['scale_inputs']
    base_vals = {}
    for md in mods:
        for k in ins_density + ins_scale:
            if hasattr(md.properties.inputs, k): base_vals[(md.name, k)] = getattr(md.properties.inputs, k).value

    lod_meshes = []; wood0 = None
    for i, L in enumerate(lods_cfg):
        f = L.get('density', 1.0)
        for md in mods:
            for k in ins_density:
                if (md.name, k) in base_vals: getattr(md.properties.inputs, k).value = base_vals[(md.name, k)] * f
            for k in ins_scale:
                if (md.name, k) in base_vals: getattr(md.properties.inputs, k).value = base_vals[(md.name, k)] / math.sqrt(f) ** cfg.get('scale_power', 1.0)
        full = evaluated_copy(gn, f'{ASSET}_full{i}')
        mats = list(full.materials)
        for m in mats:
            if m and m != fol and m not in wood_mats: wood_mats.append(m)
        fol_idx = {j for j, m in enumerate(mats) if m == fol}
        wood_idx = set(range(len(mats))) - fol_idx
        from collections import Counter
        cc = Counter(mats[p.material_index].name if mats[p.material_index] else '?' for p in full.polygons)
        print('##FULL', i, dict(cc), 'tris', mesh_tris(full))
        wood = split_by_materials(full, wood_idx)
        print('##WOOD_BEFORE', mesh_tris(wood))
        if i == 0: print('##DEDUPED', dedupe(wood))
        else: dedupe(wood)
        foliage = split_by_materials(full, fol_idx)
        if L.get('keep', 1.0) < 1.0: thin_cards(foliage, L['keep'], i)
        if L.get('min_radius'): drop_thin_twigs(wood, L['min_radius'], cfg.get('twig_material', ''))
        wood_d = decimate_per_material(wood, L['wood'], mats)
        joined = join([wood_d, foliage], f'{ASSET}_LOD{i}', mats)
        lod_meshes.append(joined)
        if i == 0: wood0 = wood_d
        print('##LOD', i, 'wood', mesh_tris(wood_d), 'foliage', mesh_tris(foliage))
    recenter(lod_meshes + [wood0], wood0)
    for m in lod_meshes:
        fol_idx = {j for j, mm in enumerate(m.materials) if mm == fol}
        foliage_normals(m, fol_idx)
    for m in wood_mats: export_material(m, mat_out_name(m))
    emit_part(ASSET, lod_meshes, wood0)

# ------------------------------------------------------------------ run

if cfg['kind'] in ('tree_gn',):
    gn_tree()
else:
    lod_asset()
# material names as they appear in the FBX
for p in manifest['parts']: pass
manifest['materials'] = [dict(name=k, **v) for k, v in manifest['materials'].items()]   # a list: Unity's JsonUtility reads it
with open(os.path.join(OUT, ASSET + '_manifest.json'), 'w') as f:
    json.dump(manifest, f, indent=1)
print('##DONE', ASSET)
