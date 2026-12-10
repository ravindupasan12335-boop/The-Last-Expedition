# Reduces the 200k-triangle coconut scan to ~2k triangles for the game (original kept in Coconut_original_200k.fbx).
# blender -b --factory-startup --python decimate_coconut.py -- <in.fbx> <out.fbx> <ratio>
import bpy, sys
src, dst, ratio = sys.argv[-3], sys.argv[-2], float(sys.argv[-1])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
o = [x for x in bpy.data.objects if x.type == 'MESH'][0]
bpy.context.view_layer.objects.active = o
o.select_set(True)
m = o.modifiers.new("Decimate", 'DECIMATE')
m.decimate_type = 'COLLAPSE'
m.ratio = ratio
m.use_collapse_triangulate = True
bpy.ops.object.modifier_apply(modifier=m.name)
bpy.ops.object.shade_smooth()
o.data.calc_loop_triangles()
print("RESULT tris", len(o.data.loop_triangles), "dims", tuple(round(d, 4) for d in o.dimensions), "scale", tuple(o.scale))
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'MESH'}, mesh_smooth_type='FACE',
                         apply_unit_scale=True, apply_scale_options='FBX_SCALE_NONE', bake_space_transform=False,
                         add_leaf_bones=False, path_mode='STRIP')
