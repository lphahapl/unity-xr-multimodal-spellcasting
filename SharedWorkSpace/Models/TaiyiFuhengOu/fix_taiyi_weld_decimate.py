import bpy
import bmesh
import mathutils
import os
from math import radians

WORK = r"D:\UnityProjects\NarutoVR-PICO\SharedWorkSpace\Models\TaiyiFuhengOu"
RAW_GLB = os.path.join(WORK, "raw", "taiyi_parts_4k_high.glb")
TEX_DIR = os.path.join(WORK, "textures")
OUT_DIR = os.path.join(WORK, "export")
ATTACHMENT_NAMES = {"part_13", "part_9", "part_14", "part_8"}
TARGET_HEIGHT = 2.0

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=RAW_GLB)

all_meshes = [o for o in bpy.data.objects if o.type == 'MESH']
min_z = min((o.matrix_world @ mathutils.Vector(c)).z for o in all_meshes for c in o.bound_box)
max_z = max((o.matrix_world @ mathutils.Vector(c)).z for o in all_meshes for c in o.bound_box)
scale_f = TARGET_HEIGHT / (max_z - min_z)

for o in all_meshes:
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    o.location.z -= min_z
    bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)
    o.scale = (scale_f, scale_f, scale_f)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)

def join_objects(objs, new_name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    res = bpy.context.active_object
    res.name = new_name
    return res

body_high_parts = [o for o in all_meshes if o.name not in ATTACHMENT_NAMES]
beam_high = bpy.data.objects["part_13"]
pan_l_high = bpy.data.objects["part_9"]
pan_r_high = join_objects([bpy.data.objects["part_14"], bpy.data.objects["part_8"]], "ScalePan_Right_High")
body_high = join_objects(body_high_parts, "Taiyi_Body_High")
beam_high.name = "BalanceBeam_High"
pan_l_high.name = "ScalePan_Left_High"

def make_clean_lowpoly(high_obj, target_tris, low_name):
    low = high_obj.copy()
    low.data = high_obj.data.copy()
    low.name = low_name
    bpy.context.collection.objects.link(low)
    bpy.ops.object.select_all(action='DESELECT')
    low.select_set(True)
    bpy.context.view_layer.objects.active = low

    # CRITICAL FIX: Weld split UV-seam vertices BEFORE Decimate so collapse never tears holes!
    bm = bmesh.new()
    bm.from_mesh(low.data)
    before_v = len(bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(low.data)
    bm.free()
    low.data.update()
    print(f"WELDED {low_name}: verts {before_v} -> {len(low.data.vertices)}", flush=True)

    cur_polys = len(low.data.polygons)
    ratio = min(1.0, max(0.004, target_tris / max(1, cur_polys)))
    mod = low.modifiers.new(name="Decimate", type='DECIMATE')
    mod.decimate_type = 'COLLAPSE'
    mod.ratio = ratio
    mod.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=mod.name)

    # Recalc normals cleanly after decimate
    bm = bmesh.new()
    bm.from_mesh(low.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(low.data)
    bm.free()
    low.data.update()
    bpy.ops.object.shade_smooth()
    print(f"DECIMATED_CLEAN {low_name}: {cur_polys} -> {len(low.data.polygons)} tris", flush=True)
    return low

body_low = make_clean_lowpoly(body_high, 24000, "Taiyi_Body_Low")
beam_low = make_clean_lowpoly(beam_high, 3000, "BalanceBeam_Low")
pan_l_low = make_clean_lowpoly(pan_l_high, 3000, "ScalePan_Left_Low")
pan_r_low = make_clean_lowpoly(pan_r_high, 3000, "ScalePan_Right_Low")

# Re-bake 2K normal map from high -> welded clean low
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.device = 'CPU'
scene.cycles.samples = 4
scene.cycles.use_denoising = False

baked_norm = bpy.data.images.new("Taiyi_BakedNormal_2K", width=2048, height=2048, alpha=False)
baked_norm.colorspace_settings.name = 'Non-Color'
bake_mat = bpy.data.materials.new("Taiyi_BakeTarget")
bake_mat.use_nodes = True
bnodes = bake_mat.node_tree.nodes
img_node = bnodes.new('ShaderNodeTexImage')
img_node.image = baked_norm
img_node.select = True
bnodes.active = img_node

low_list = [body_low, beam_low, pan_l_low, pan_r_low]
high_list = [body_high, beam_high, pan_l_high, pan_r_high]
for l_obj in low_list:
    l_obj.data.materials.clear()
    l_obj.data.materials.append(bake_mat)

for idx, (h_obj, l_obj) in enumerate(zip(high_list, low_list)):
    bpy.ops.object.select_all(action='DESELECT')
    h_obj.select_set(True)
    l_obj.select_set(True)
    bpy.context.view_layer.objects.active = l_obj
    bpy.ops.object.bake(
        type='NORMAL',
        use_selected_to_active=True,
        cage_extrusion=0.025,
        max_ray_distance=0.05,
        margin=8,
        use_clear=(idx == 0)
    )
    print(f"REBAKED_NORMAL {idx+1}/4: {l_obj.name}", flush=True)

baked_norm_path = os.path.join(TEX_DIR, "Taiyi_BakedNormal_2K.png")
baked_norm.filepath_raw = baked_norm_path
baked_norm.file_format = 'PNG'
baked_norm.save()

# Assign final clean material
base_path = os.path.join(TEX_DIR, "Taiyi_BaseColor_2K.png")
mr_path = os.path.join(TEX_DIR, "Taiyi_MetallicRoughness_2K.png")
final_mat = bpy.data.materials.new("Mat_TaiyiFuhengOu")
final_mat.use_nodes = True
fnodes = final_mat.node_tree.nodes
flinks = final_mat.node_tree.links
fbsdf = fnodes.get("Principled BSDF")

n_base = fnodes.new('ShaderNodeTexImage')
n_base.image = bpy.data.images.load(base_path)
flinks.new(n_base.outputs['Color'], fbsdf.inputs['Base Color'])

n_mr = fnodes.new('ShaderNodeTexImage')
n_mr.image = bpy.data.images.load(mr_path)
n_mr.image.colorspace_settings.name = 'Non-Color'
n_sep = fnodes.new('ShaderNodeSeparateColor')
flinks.new(n_mr.outputs['Color'], n_sep.inputs['Color'])
flinks.new(n_sep.outputs['Blue'], fbsdf.inputs['Metallic'])
flinks.new(n_sep.outputs['Green'], fbsdf.inputs['Roughness'])

n_norm_tex = fnodes.new('ShaderNodeTexImage')
n_norm_tex.image = bpy.data.images.load(baked_norm_path)
n_norm_tex.image.colorspace_settings.name = 'Non-Color'
n_norm_map = fnodes.new('ShaderNodeNormalMap')
flinks.new(n_norm_tex.outputs['Color'], n_norm_map.inputs['Color'])
flinks.new(n_norm_map.outputs['Normal'], fbsdf.inputs['Normal'])

for l_obj in low_list:
    l_obj.data.materials.clear()
    l_obj.data.materials.append(final_mat)

def set_pivot(obj, world_pt):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.context.scene.cursor.location = mathutils.Vector(world_pt)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')

def bbox_world(obj):
    pts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    return (
        (min(p.x for p in pts), max(p.x for p in pts)),
        (min(p.y for p in pts), max(p.y for p in pts)),
        (min(p.z for p in pts), max(p.z for p in pts)),
    )

bx, by, bz = bbox_world(beam_low)
set_pivot(beam_low, (0.0, 0.5*(by[0]+by[1]), 0.5*(bz[0]+bz[1])))
lx, ly, lz = bbox_world(pan_l_low)
set_pivot(pan_l_low, (0.5*(lx[0]+lx[1]), 0.5*(ly[0]+ly[1]), lz[1] - 0.04))
rx, ry, rz = bbox_world(pan_r_low)
set_pivot(pan_r_low, (0.5*(rx[0]+rx[1]), 0.5*(ry[0]+ry[1]), rz[1] - 0.04))

for h_obj in high_list:
    bpy.data.objects.remove(h_obj, do_unlink=True)

low_blend = os.path.join(WORK, "Taiyi_LowPoly_Baked.blend")
bpy.ops.wm.save_as_mainfile(filepath=low_blend)

# Export clean welded Taiyi_Body_ForMixamo.fbx
bpy.ops.object.select_all(action='DESELECT')
body_low.select_set(True)
bpy.context.view_layer.objects.active = body_low
mixamo_fbx = os.path.join(OUT_DIR, "Taiyi_Body_ForMixamo.fbx")
bpy.ops.export_scene.fbx(
    filepath=mixamo_fbx,
    use_selection=True,
    path_mode='COPY',
    embed_textures=True,
    mesh_smooth_type='FACE',
    apply_scale_options='FBX_SCALE_ALL'
)
print(f"EXPORTED_CLEAN_MIXAMO_FBX: {mixamo_fbx} bytes={os.path.getsize(mixamo_fbx)}", flush=True)

# Render quick Workbench preview of Taiyi_Body_Low to visually confirm zero holes!
for a in (beam_low, pan_l_low, pan_r_low):
    a.hide_render = True
cam_data = bpy.data.cameras.new("Cam")
cam = bpy.data.objects.new("Cam", cam_data)
bpy.context.collection.objects.link(cam)
cam.location = (0.0, -3.2, 1.05)
cam.rotation_euler = (radians(90), 0, 0)
scene.camera = cam
scene.render.engine = 'BLENDER_WORKBENCH'
scene.display.shading.light = 'STUDIO'
scene.display.shading.color_type = 'TEXTURE'
scene.render.resolution_x = 900
scene.render.resolution_y = 900
preview_path = os.path.join(OUT_DIR, "Taiyi_Body_Low_Preview.png")
scene.render.filepath = preview_path
bpy.ops.render.render(write_still=True)
print(f"PREVIEW_RENDERED: {preview_path}", flush=True)
