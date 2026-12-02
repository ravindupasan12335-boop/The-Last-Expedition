"""Easy Texture: point it at a folder of textures and it wires them into your materials.

Sidebar (N) > Easy Texture in the 3D Viewport:
  1. Pick the texture folder, click Scan Folder.
  2. Each material of the selected objects gets a texture set matched by name (change it if needed).
  3. Click Apply Textures.

Understands file names like Jacket_BaseColor.jpg, Jacket_Normal.jpg, HairBrown_Alpha.jpg, TeethBaseColor.png,
Body_BaseColor_1001.png (tile number kept as part of the set name), packed maps such as
Jacket_OcclusionRoughnessMetallic.jpg / Teeth_ORM.png (R = AO, G = roughness, B = metallic),
DirectX normal maps (..._Normal_DX / NormalDX), glossiness (inverted to roughness), height, emission.

Resize Textures: makes 256 / 512 / 1K / 2K / 4K / 8K copies (longest side, aspect kept) of a whole folder or of the
selected objects' textures, in a subfolder named after the size. Originals are never changed; materials can be
switched to the resized copies (and back to another size later, always resized from the original).
"""

import difflib
import os
import re
import shutil
from math import radians

import bpy
from bpy.props import BoolProperty, CollectionProperty, EnumProperty, FloatProperty, StringProperty
from bpy.types import Operator, Panel, PropertyGroup
from bpy_extras.io_utils import ExportHelper

TAG = "easytex"  # nodes created by this add-on carry this key, so re-applying replaces them cleanly

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".tga", ".tif", ".tiff", ".exr", ".bmp", ".webp", ".hdr"}

# Map type -> keywords. A keyword may be several name parts joined (Base+Color -> "basecolor").
MAP_KEYWORDS = {
    "orm": ["occlusionroughnessmetallic", "occlusionroughnessmetalness", "aoroughnessmetallic", "orm"],
    "rm": ["roughnessmetallic", "roughnessmetalness"],
    "opacity": ["opacity", "alpha", "transparency", "transparent", "mask"],
    "normal": ["normalgl", "normaldx", "normalopengl", "normaldirectx", "normal", "nrm", "nor", "norm"],
    "basecolor": ["basecolor", "basecolour", "albedo", "diffuse", "diff", "color", "colour", "col"],
    "roughness": ["roughness", "rough", "rgh"],
    "gloss": ["glossiness", "gloss"],
    "metallic": ["metallic", "metalness", "metal"],
    "ao": ["ambientocclusion", "occlusion", "ao"],
    "height": ["height", "displacement", "disp", "bump"],
    "emission": ["emissive", "emission", "emit"],
}
KEYWORD_TO_MAP = {kw: m for m, kws in MAP_KEYWORDS.items() for kw in kws}
NOISE_TOKENS = {"copy", "tex", "texture", "map", "gl", "opengl", "dx", "directx"}
SIZE_LABELS = {256: "256", 512: "512", 1024: "1K", 2048: "2K", 4096: "4K", 8192: "8K"}
FORMAT_BY_EXT = {".png": "PNG", ".jpg": "JPEG", ".jpeg": "JPEG", ".tga": "TARGA", ".tif": "TIFF", ".tiff": "TIFF",
                 ".exr": "OPEN_EXR", ".bmp": "BMP", ".webp": "WEBP", ".hdr": "HDR"}
MAP_LABELS = {
    "basecolor": "Color", "normal": "Normal", "roughness": "Rough", "gloss": "Gloss", "metallic": "Metal",
    "ao": "AO", "orm": "ORM", "rm": "Rough+Metal", "opacity": "Alpha", "height": "Height", "emission": "Emit",
}


# --------------------------------------------------------------------------------------------------
# File name parsing
# --------------------------------------------------------------------------------------------------

def _tokens(stem):
    stem = re.sub(r"(?i)\s*-\s*copy(\s*\(\d+\))?$", "", stem)        # "Foo - Copy" duplicates
    stem = re.sub(r"(?i)(^|[_\-\s.])\d+k(?=$|[_\-\s.])", " ", stem)   # resolution tags: 2k, 4K
    parts = re.findall(r"[A-Z]?[a-z]+|[A-Z]+(?![a-z])|\d+", stem)
    return [p for p in parts]


def parse_texture_name(stem):
    """Returns (set_display_name, map_type, is_directx) or None if no map keyword is found."""
    toks = _tokens(stem)
    low = [t.lower() for t in toks]
    best = None  # (length, position, map, span)
    for i in range(len(low)):
        for span in (4, 3, 2, 1):
            if i + span > len(low):
                continue
            joined = "".join(low[i:i + span])
            m = KEYWORD_TO_MAP.get(joined)
            if m and (best is None or (len(joined), i) > (best[0], best[1])):
                best = (len(joined), i, m, span)
    if best is None:
        return None
    _, i, map_type, span = best
    keyword = "".join(low[i:i + span])
    directx = "dx" in keyword or "directx" in keyword or any(t in ("dx", "directx") for t in low)

    rest = toks[:i] + toks[i + span:]
    rest = [t for t in rest if t.lower() not in NOISE_TOKENS and not (t.isdigit() and len(t) <= 2)]
    name = "_".join(rest) if rest else "Default"
    return name, map_type, directx


def norm_key(name):
    name = re.sub(r"\.\d{3}$", "", name)  # Blender duplicate suffix: Jacket.001
    return re.sub(r"[^a-z0-9]", "", name.lower())


def scan_folder(folder, recursive):
    """Returns {set_name: {map_type: (path, directx)}}."""
    sets = {}
    if not folder or not os.path.isdir(folder):
        return sets
    walker = os.walk(folder) if recursive else [(folder, [], os.listdir(folder))]
    for root, dirs, files in walker:
        dirs[:] = [d for d in dirs if d not in SIZE_LABELS.values()]  # skip resized copies (1K/, 2K/, ...)
        for f in sorted(files):
            stem, ext = os.path.splitext(f)
            if ext.lower() not in IMAGE_EXTS:
                continue
            is_copy = bool(re.search(r"(?i)-\s*copy", stem))
            parsed = parse_texture_name(stem)
            if not parsed:
                continue
            set_name, map_type, directx = parsed
            maps = sets.setdefault(set_name, {})
            if map_type in maps and is_copy:
                continue  # keep the original over "- Copy" duplicates
            if map_type not in maps or len(f) < len(os.path.basename(maps[map_type][0])):
                maps[map_type] = (os.path.join(root, f), directx)

    # Merge near-identical names that don't clash (e.g. "Teet" normal + "Teeth" color).
    names = sorted(sets, key=len, reverse=True)
    for a in names:
        if a not in sets:
            continue
        for b in names:
            if b == a or b not in sets or a not in sets:
                continue
            ka, kb = norm_key(a), norm_key(b)
            if difflib.SequenceMatcher(None, ka, kb).ratio() >= 0.85 and not (set(sets[a]) & set(sets[b])):
                sets[a].update(sets.pop(b))
    return sets


def best_set_for(material_name, set_names):
    """Pick the texture set whose name best matches the material name ('' if nothing fits)."""
    mk = norm_key(material_name)
    if not mk:
        return ""
    best, best_score = "", 0.0
    for s in set_names:
        sk = norm_key(s)
        if not sk:
            continue
        if sk == mk:
            score = 3.0
        elif sk.startswith(mk) or mk.startswith(sk):
            score = 2.0 + min(len(sk), len(mk)) / max(len(sk), len(mk))
        elif sk in mk or mk in sk:
            score = 1.5
        else:
            score = difflib.SequenceMatcher(None, sk, mk).ratio()
            if score < 0.75:
                continue
        if score > best_score:
            best, best_score = s, score
    return best


# --------------------------------------------------------------------------------------------------
# Data
# --------------------------------------------------------------------------------------------------

class EASYTEX_TextureSet(PropertyGroup):
    # name (built in) = set name
    maps: StringProperty()  # "map_type|path|dx;..." (kept simple so it survives saving the .blend)


def set_maps(item):
    out = {}
    for chunk in item.maps.split(";"):
        if chunk:
            m, path, dx = chunk.split("|")
            out[m] = (path, dx == "1")
    return out


def selected_materials(context):
    mats = []
    for obj in context.selected_objects:
        if obj.type != "MESH":
            continue
        for slot in obj.material_slots:
            if slot.material and slot.material not in mats:
                mats.append(slot.material)
    return mats


def auto_match(context, overwrite):
    names = [s.name for s in context.scene.easytex_sets]
    changed = 0
    for mat in selected_materials(context):
        if mat.easytex_set and not overwrite and mat.easytex_set in names:
            continue
        guess = best_set_for(mat.name, names)
        if guess and guess != mat.easytex_set:
            mat.easytex_set = guess
            changed += 1
    return changed


# --------------------------------------------------------------------------------------------------
# Node building
# --------------------------------------------------------------------------------------------------

def _input(node, *names):
    for n in names:
        if n in node.inputs:
            return node.inputs[n]
    return None


def _mix_sockets(mix):
    """ShaderNodeMix in RGBA mode: (factor, A, B, result) sockets."""
    fac = mix.inputs[0]
    a = next(s for s in mix.inputs if s.name == "A" and s.type == "RGBA")
    b = next(s for s in mix.inputs if s.name == "B" and s.type == "RGBA")
    res = next(s for s in mix.outputs if s.name == "Result" and s.type == "RGBA")
    return fac, a, b, res


def build_material(mat, maps, props):
    mat.use_nodes = True
    nt = mat.node_tree
    nodes, links = nt.nodes, nt.links

    for n in [n for n in nodes if n.get(TAG)]:
        nodes.remove(n)

    bsdf = next((n for n in nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        bsdf = nodes.new("ShaderNodeBsdfPrincipled")
        bsdf[TAG] = True
        bsdf.location = (0, 300)
    out = next((n for n in nodes if n.type == "OUTPUT_MATERIAL" and n.is_active_output), None)
    if out is None:
        out = nodes.new("ShaderNodeOutputMaterial")
        out.location = (bsdf.location.x + 400, bsdf.location.y)
    if not out.inputs["Surface"].is_linked:
        links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    x0, y = bsdf.location.x - 700, bsdf.location.y + 200

    def new(kind, x, yy, label=None):
        n = nodes.new(kind)
        n[TAG] = True
        n.location = (x, yy)
        if label:
            n.label = label
        return n

    def image(map_type, non_color):
        nonlocal y
        path, _dx = maps[map_type]
        img = bpy.data.images.load(path, check_existing=True)
        img.colorspace_settings.name = "Non-Color" if non_color else "sRGB"
        n = new("ShaderNodeTexImage", x0, y, MAP_LABELS.get(map_type, map_type))
        n.image = img
        y -= 300
        return n

    used = []
    base_in = _input(bsdf, "Base Color")
    rough_in = _input(bsdf, "Roughness")
    metal_in = _input(bsdf, "Metallic")
    alpha_in = _input(bsdf, "Alpha")
    normal_in = _input(bsdf, "Normal")
    emis_in = _input(bsdf, "Emission Color", "Emission")

    ao_socket = None
    if "orm" in maps or "rm" in maps:
        key = "orm" if "orm" in maps else "rm"
        packed = image(key, True)
        sep = new("ShaderNodeSeparateColor", x0 + 300, packed.location.y, "Split " + MAP_LABELS[key])
        links.new(packed.outputs["Color"], sep.inputs["Color"])
        if key == "orm":
            ao_socket = sep.outputs[0]  # Red = AO
        if rough_in and "roughness" not in maps and "gloss" not in maps:
            links.new(sep.outputs[1], rough_in)  # Green = roughness
        if metal_in and "metallic" not in maps:
            links.new(sep.outputs[2], metal_in)  # Blue = metallic
        used.append(key)

    if "basecolor" in maps and base_in:
        col = image("basecolor", False)
        color_out = col.outputs["Color"]
        if "ao" in maps and not ao_socket:
            ao_socket = image("ao", True).outputs["Color"]
            used.append("ao")
        if ao_socket is not None and props.use_ao:
            mix = new("ShaderNodeMix", x0 + 300, col.location.y + 120, "AO multiply")
            mix.data_type = "RGBA"
            mix.blend_type = "MULTIPLY"
            fac, a, b, res = _mix_sockets(mix)
            fac.default_value = props.ao_strength
            links.new(color_out, a)
            links.new(ao_socket, b)
            color_out = res
        links.new(color_out, base_in)
        used.append("basecolor")

    if "roughness" in maps and rough_in:
        links.new(image("roughness", True).outputs["Color"], rough_in)
        used.append("roughness")
    elif "gloss" in maps and rough_in:
        g = image("gloss", True)
        inv = new("ShaderNodeInvert", x0 + 300, g.location.y, "Gloss to Rough")
        links.new(g.outputs["Color"], inv.inputs["Color"])
        links.new(inv.outputs["Color"], rough_in)
        used.append("gloss")

    if "metallic" in maps and metal_in:
        links.new(image("metallic", True).outputs["Color"], metal_in)
        used.append("metallic")

    if "opacity" in maps and alpha_in:
        links.new(image("opacity", True).outputs["Color"], alpha_in)
        if hasattr(mat, "surface_render_method"):
            mat.surface_render_method = "DITHERED"
        if hasattr(mat, "blend_method"):
            try:
                mat.blend_method = "HASHED"
            except TypeError:
                pass
        used.append("opacity")

    normal_out = None
    if "normal" in maps and normal_in:
        n_img = image("normal", True)
        nmap = new("ShaderNodeNormalMap", x0 + 550, n_img.location.y, "Normal Map")
        nmap.inputs["Strength"].default_value = props.normal_strength
        color = n_img.outputs["Color"]
        directx = maps["normal"][1] or props.force_directx
        if directx:
            # DirectX normal maps have green flipped compared to Blender (OpenGL).
            sep = new("ShaderNodeSeparateColor", x0 + 250, n_img.location.y + 80, "DirectX to OpenGL")
            inv = new("ShaderNodeMath", x0 + 400, n_img.location.y + 80)
            inv[TAG] = True
            inv.operation = "SUBTRACT"
            inv.inputs[0].default_value = 1.0
            comb = new("ShaderNodeCombineColor", x0 + 400, n_img.location.y - 80)
            links.new(color, sep.inputs["Color"])
            links.new(sep.outputs[0], comb.inputs[0])
            links.new(sep.outputs[1], inv.inputs[1])
            links.new(inv.outputs[0], comb.inputs[1])
            links.new(sep.outputs[2], comb.inputs[2])
            color = comb.outputs["Color"]
        links.new(color, nmap.inputs["Color"])
        normal_out = nmap.outputs["Normal"]
        used.append("normal")

    if "height" in maps and normal_in:
        h = image("height", True)
        bump = new("ShaderNodeBump", x0 + 550, h.location.y, "Height Bump")
        bump.inputs["Strength"].default_value = props.bump_strength
        links.new(h.outputs["Color"], bump.inputs["Height"])
        if normal_out is not None:
            links.new(normal_out, bump.inputs["Normal"])
        normal_out = bump.outputs["Normal"]
        used.append("height")

    if normal_out is not None:
        links.new(normal_out, normal_in)

    if "emission" in maps and emis_in:
        links.new(image("emission", False).outputs["Color"], emis_in)
        strength = _input(bsdf, "Emission Strength")
        if strength and strength.default_value == 0.0:
            strength.default_value = 1.0
        used.append("emission")

    return used


# --------------------------------------------------------------------------------------------------
# Resizing
# --------------------------------------------------------------------------------------------------

def original_of(path):
    """If path is one of our resized copies (.../2K/name.png) whose original still exists, return the original."""
    path = os.path.abspath(path)
    folder, name = os.path.split(path)
    if os.path.basename(folder) in SIZE_LABELS.values():
        candidate = os.path.join(os.path.dirname(folder), name)
        if os.path.isfile(candidate):
            return original_of(candidate)
    return path


def _key(path):
    return os.path.normcase(os.path.abspath(path))


def resized_path(src, size):
    folder, name = os.path.split(src)
    return os.path.join(folder, SIZE_LABELS[size], name)


def resize_image_file(src, dst, size, only_downscale, jpeg_quality):
    """Writes a copy of src to dst whose longest side is `size` (aspect ratio kept).
    Returns (status, (old_w, old_h), (new_w, new_h)) where status is 'resized', 'copied' or 'failed'."""
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    img = bpy.data.images.load(src, check_existing=False)
    try:
        # Treat pixels as raw data so nothing is colour-converted on the way through (normal maps etc.).
        img.colorspace_settings.name = "Non-Color"
        w, h = img.size
        if w == 0 or h == 0:
            return "failed", (w, h), (w, h)
        longest = max(w, h)
        if longest == size or (only_downscale and longest < size):
            shutil.copy2(src, dst)
            return "copied", (w, h), (w, h)

        k = size / longest
        nw, nh = max(1, round(w * k)), max(1, round(h * k))
        img.scale(nw, nh)

        ext = os.path.splitext(dst)[1].lower()
        img.file_format = FORMAT_BY_EXT.get(ext, "PNG")
        img.filepath_raw = dst
        try:
            img.save(filepath=dst, quality=jpeg_quality)
        except TypeError:  # older Blender without the quality argument
            img.save()
        return "resized", (w, h), (nw, nh)
    finally:
        bpy.data.images.remove(img)


def images_of_materials(mats):
    imgs = []
    for mat in mats:
        if not mat.use_nodes or not mat.node_tree:
            continue
        for node in mat.node_tree.nodes:
            if node.type == "TEX_IMAGE" and node.image and node.image.source == "FILE" and node.image not in imgs:
                imgs.append(node.image)
    return imgs


def relink_images(mapping):
    """Point Blender images at the resized files. mapping: {_key(original path): new path}.
    Images already using another resized copy of the same original are switched too."""
    n = 0
    for img in bpy.data.images:
        if img.source != "FILE" or not img.filepath:
            continue
        src = _key(original_of(bpy.path.abspath(img.filepath)))
        if src in mapping and _key(bpy.path.abspath(img.filepath)) != _key(mapping[src]):
            img.filepath = mapping[src]
            img.reload()
            n += 1
    return n


# --------------------------------------------------------------------------------------------------
# Operators
# --------------------------------------------------------------------------------------------------

class EASYTEX_OT_scan(Operator):
    bl_idname = "easytex.scan"
    bl_label = "Scan Folder"
    bl_description = "Find texture sets in the folder and match them to the selected objects' materials"
    bl_options = {"REGISTER", "UNDO"}

    def execute(self, context):
        props = context.scene.easytex
        folder = bpy.path.abspath(props.folder)
        if not os.path.isdir(folder):
            self.report({"ERROR"}, "Pick a texture folder first")
            return {"CANCELLED"}

        found = scan_folder(folder, props.recursive)
        coll = context.scene.easytex_sets
        coll.clear()
        for name in sorted(found):
            item = coll.add()
            item.name = name
            item.maps = ";".join(f"{m}|{p}|{int(dx)}" for m, (p, dx) in found[name].items())

        matched = auto_match(context, overwrite=False)
        self.report({"INFO"}, f"Found {len(found)} texture sets, matched {matched} materials")
        return {"FINISHED"}


class EASYTEX_OT_rematch(Operator):
    bl_idname = "easytex.rematch"
    bl_label = "Auto-Match"
    bl_description = "Guess the texture set for every material again from its name"
    bl_options = {"REGISTER", "UNDO"}

    def execute(self, context):
        n = auto_match(context, overwrite=True)
        self.report({"INFO"}, f"Matched {n} materials")
        return {"FINISHED"}


class EASYTEX_OT_apply(Operator):
    bl_idname = "easytex.apply"
    bl_label = "Apply Textures"
    bl_description = "Build the texture nodes for every material of the selected objects"
    bl_options = {"REGISTER", "UNDO"}

    def execute(self, context):
        props = context.scene.easytex
        sets = {s.name: set_maps(s) for s in context.scene.easytex_sets}
        done, skipped = 0, []
        for mat in selected_materials(context):
            maps = sets.get(mat.easytex_set)
            if not maps:
                skipped.append(mat.name)
                continue
            missing = [m for m, (p, _dx) in maps.items() if not os.path.isfile(p)]
            for m in missing:
                maps.pop(m)
            build_material(mat, maps, props)
            done += 1

        no_uv = [o.name for o in context.selected_objects if o.type == "MESH" and not o.data.uv_layers]
        msg = f"Textured {done} materials"
        if skipped:
            msg += f"; no texture set chosen for: {', '.join(skipped)}"
        if no_uv:
            msg += f". WARNING: no UV map on {', '.join(no_uv)} (use Auto UV)"
            self.report({"WARNING"}, msg)
        else:
            self.report({"INFO"}, msg)
        return {"FINISHED"}


class EASYTEX_OT_clear(Operator):
    bl_idname = "easytex.clear"
    bl_label = "Remove Textures"
    bl_description = "Remove the texture nodes this add-on created on the selected objects' materials"
    bl_options = {"REGISTER", "UNDO"}

    def execute(self, context):
        n = 0
        for mat in selected_materials(context):
            if mat.node_tree:
                for node in [x for x in mat.node_tree.nodes if x.get(TAG) and x.type != "BSDF_PRINCIPLED"]:
                    mat.node_tree.nodes.remove(node)
                    n += 1
        self.report({"INFO"}, f"Removed {n} nodes")
        return {"FINISHED"}


class EASYTEX_OT_auto_uv(Operator):
    bl_idname = "easytex.auto_uv"
    bl_label = "Auto UV (objects without UVs)"
    bl_description = "Smart UV Project every selected mesh that has no UV map yet"
    bl_options = {"REGISTER", "UNDO"}

    def execute(self, context):
        targets = [o for o in context.selected_objects if o.type == "MESH" and not o.data.uv_layers]
        if not targets:
            self.report({"INFO"}, "All selected meshes already have UVs")
            return {"FINISHED"}
        if context.mode != "OBJECT":
            bpy.ops.object.mode_set(mode="OBJECT")
        prev_active, prev_sel = context.view_layer.objects.active, list(context.selected_objects)
        for obj in targets:
            bpy.ops.object.select_all(action="DESELECT")
            obj.select_set(True)
            context.view_layer.objects.active = obj
            bpy.ops.object.mode_set(mode="EDIT")
            bpy.ops.mesh.select_all(action="SELECT")
            bpy.ops.uv.smart_project(angle_limit=radians(66), island_margin=0.02)
            bpy.ops.object.mode_set(mode="OBJECT")
        for o in prev_sel:
            o.select_set(True)
        context.view_layer.objects.active = prev_active
        self.report({"INFO"}, f"Unwrapped {len(targets)} objects")
        return {"FINISHED"}


class EASYTEX_OT_export_unity(Operator, ExportHelper):
    bl_idname = "easytex.export_unity"
    bl_label = "Export FBX for Unity"
    bl_description = "Export the selected objects as an FBX that imports into Unity at the right scale, textures embedded"
    filename_ext = ".fbx"
    filter_glob: StringProperty(default="*.fbx", options={"HIDDEN"})

    def execute(self, context):
        bpy.ops.export_scene.fbx(
            filepath=self.filepath,
            use_selection=True,
            apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_ALL",
            axis_forward="-Z",
            axis_up="Y",
            path_mode="COPY",
            embed_textures=True,
            mesh_smooth_type="FACE",
            add_leaf_bones=False,
        )
        self.report({"INFO"}, f"Exported {os.path.basename(self.filepath)}")
        return {"FINISHED"}


class _ResizeBase:
    bl_options = {"REGISTER", "UNDO"}

    def run(self, context, sources):
        props = context.scene.easytex
        size = int(props.resize_size)
        mapping, counts, failed = {}, {"resized": 0, "copied": 0}, []
        wm = context.window_manager
        wm.progress_begin(0, max(1, len(sources)))
        for i, src in enumerate(sources):
            dst = resized_path(src, size)
            try:
                status, _old, _new = resize_image_file(src, dst, size, props.only_downscale, props.jpeg_quality)
            except Exception as exc:  # unreadable/corrupt file: report and carry on
                print(f"Easy Texture: could not resize {src}: {exc}")
                status = "failed"
            if status == "failed":
                failed.append(os.path.basename(src))
            else:
                counts[status] += 1
                mapping[_key(src)] = dst
            wm.progress_update(i + 1)
        wm.progress_end()

        relinked = relink_images(mapping) if props.use_resized else 0
        label = SIZE_LABELS[size]
        msg = f"{label}: resized {counts['resized']}, already small enough (copied) {counts['copied']}"
        if props.use_resized:
            msg += f", materials now use {relinked} resized images"
        if failed:
            msg += f". Failed: {', '.join(failed)}"
            self.report({"WARNING"}, msg)
        else:
            self.report({"INFO"}, msg)
        return {"FINISHED"}


class EASYTEX_OT_resize_folder(_ResizeBase, Operator):
    bl_idname = "easytex.resize_folder"
    bl_label = "Resize Folder"
    bl_description = "Make resized copies of every image in the texture folder, in a subfolder named after the size (e.g. 2K)"

    def execute(self, context):
        folder = bpy.path.abspath(context.scene.easytex.folder)
        if not os.path.isdir(folder):
            self.report({"ERROR"}, "Pick a texture folder first (section 1)")
            return {"CANCELLED"}
        sources = [os.path.join(folder, f) for f in sorted(os.listdir(folder))
                   if os.path.splitext(f)[1].lower() in IMAGE_EXTS and os.path.isfile(os.path.join(folder, f))]
        if not sources:
            self.report({"WARNING"}, "No images in that folder")
            return {"CANCELLED"}
        return self.run(context, sources)


class EASYTEX_OT_resize_selected(_ResizeBase, Operator):
    bl_idname = "easytex.resize_selected"
    bl_label = "Resize Selected Objects' Textures"
    bl_description = "Make resized copies of the images used by the selected objects' materials (next to each image, in a size subfolder)"

    def execute(self, context):
        imgs = images_of_materials(selected_materials(context))
        sources = []
        for img in imgs:
            # Always resize from the original, even if the material already uses a resized copy.
            p = original_of(bpy.path.abspath(img.filepath))
            if os.path.isfile(p) and p not in sources:
                sources.append(p)
        if not sources:
            self.report({"WARNING"}, "The selected objects' materials use no image files")
            return {"CANCELLED"}
        return self.run(context, sources)


# --------------------------------------------------------------------------------------------------
# UI
# --------------------------------------------------------------------------------------------------

class EASYTEX_Props(PropertyGroup):
    folder: StringProperty(name="Folder", subtype="DIR_PATH", description="Folder that holds the texture images")
    recursive: BoolProperty(name="Include Subfolders", default=False)
    use_ao: BoolProperty(name="Multiply AO into Color", default=True,
                         description="Darken the base color with the ambient occlusion map (preview only; Unity uses AO separately)")
    ao_strength: FloatProperty(name="AO Strength", default=1.0, min=0.0, max=1.0)
    normal_strength: FloatProperty(name="Normal Strength", default=1.0, min=0.0, max=10.0)
    bump_strength: FloatProperty(name="Height Strength", default=0.2, min=0.0, max=1.0)
    force_directx: BoolProperty(name="Normals are DirectX", default=False,
                                description="Flip the green channel of every normal map (for DirectX-style maps without DX in the name)")

    resize_size: EnumProperty(
        name="Size",
        description="Longest side of the resized textures (aspect ratio is kept)",
        items=[(str(px), label, f"{px} px on the longest side") for px, label in SIZE_LABELS.items()],
        default="2048",
    )
    only_downscale: BoolProperty(name="Never Upscale", default=True,
                                 description="Images already smaller than the size are copied as they are (upscaling adds no detail)")
    use_resized: BoolProperty(name="Switch Materials to Resized", default=True,
                              description="After resizing, make materials in this file use the resized copies")
    jpeg_quality: bpy.props.IntProperty(name="JPEG Quality", default=92, min=10, max=100)


class EASYTEX_PT_panel(Panel):
    bl_label = "Easy Texture"
    bl_idname = "EASYTEX_PT_panel"
    bl_space_type = "VIEW_3D"
    bl_region_type = "UI"
    bl_category = "Easy Texture"

    def draw(self, context):
        layout = self.layout
        props = context.scene.easytex
        sets = context.scene.easytex_sets

        box = layout.box()
        box.label(text="1. Texture folder", icon="FILE_FOLDER")
        box.prop(props, "folder", text="")
        row = box.row(align=True)
        row.prop(props, "recursive")
        box.operator(EASYTEX_OT_scan.bl_idname, icon="VIEWZOOM")
        if sets:
            box.label(text=f"{len(sets)} texture sets found")

        box = layout.box()
        box.label(text="2. Materials (selected objects)", icon="MATERIAL")
        mats = selected_materials(context)
        if not mats:
            box.label(text="Select objects that have materials", icon="INFO")
        set_lookup = {s.name: s for s in sets}
        for mat in mats:
            col = box.column(align=True)
            row = col.row(align=True)
            item = set_lookup.get(mat.easytex_set)
            row.label(text=mat.name, icon="CHECKMARK" if item else "ERROR")
            row.prop_search(mat, "easytex_set", context.scene, "easytex_sets", text="")
            if item:
                labels = [MAP_LABELS.get(m, m) for m in set_maps(item)]
                col.label(text="   " + ", ".join(labels))
        if mats and sets:
            box.operator(EASYTEX_OT_rematch.bl_idname, icon="FILE_REFRESH")

        box = layout.box()
        box.label(text="3. Apply", icon="SHADING_TEXTURE")
        col = box.column(align=True)
        col.prop(props, "use_ao")
        if props.use_ao:
            col.prop(props, "ao_strength")
        col.prop(props, "normal_strength")
        col.prop(props, "bump_strength")
        col.prop(props, "force_directx")
        row = box.row()
        row.scale_y = 1.4
        row.operator(EASYTEX_OT_apply.bl_idname, icon="CHECKMARK")
        box.operator(EASYTEX_OT_clear.bl_idname, icon="X")

        box = layout.box()
        box.label(text="Resize Textures", icon="FULLSCREEN_EXIT")
        box.row().prop(props, "resize_size", expand=True)
        col = box.column(align=True)
        col.prop(props, "only_downscale")
        col.prop(props, "use_resized")
        col.prop(props, "jpeg_quality")
        col = box.column(align=True)
        col.operator(EASYTEX_OT_resize_folder.bl_idname, icon="FILE_FOLDER")
        col.operator(EASYTEX_OT_resize_selected.bl_idname, icon="OBJECT_DATA")
        box.label(text=f"Copies go in a '{SIZE_LABELS[int(props.resize_size)]}' subfolder; originals untouched")

        box = layout.box()
        box.label(text="Extras", icon="TOOL_SETTINGS")
        box.operator(EASYTEX_OT_auto_uv.bl_idname, icon="UV")
        box.operator(EASYTEX_OT_export_unity.bl_idname, icon="EXPORT")


classes = (
    EASYTEX_TextureSet,
    EASYTEX_Props,
    EASYTEX_OT_scan,
    EASYTEX_OT_rematch,
    EASYTEX_OT_apply,
    EASYTEX_OT_clear,
    EASYTEX_OT_auto_uv,
    EASYTEX_OT_export_unity,
    EASYTEX_OT_resize_folder,
    EASYTEX_OT_resize_selected,
    EASYTEX_PT_panel,
)


def register():
    for c in classes:
        bpy.utils.register_class(c)
    bpy.types.Scene.easytex = bpy.props.PointerProperty(type=EASYTEX_Props)
    bpy.types.Scene.easytex_sets = CollectionProperty(type=EASYTEX_TextureSet)
    bpy.types.Material.easytex_set = StringProperty(
        name="Texture Set", description="Texture set used for this material")


def unregister():
    del bpy.types.Material.easytex_set
    del bpy.types.Scene.easytex_sets
    del bpy.types.Scene.easytex
    for c in reversed(classes):
        bpy.utils.unregister_class(c)


if __name__ == "__main__":
    register()
