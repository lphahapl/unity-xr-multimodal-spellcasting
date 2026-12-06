import bpy
import mathutils
import os
import shutil
from math import radians

WORK = r"D:\UnityProjects\NarutoVR-PICO\SharedWorkSpace\Models\TaiyiFuhengOu"
MIXAMO_FBX = r"C:\Users\鲁迅\Downloads\Double Dagger Stab.fbx"
LOW_BLEND = os.path.join(WORK, "Taiyi_LowPoly_Baked.blend")
TEX_DIR = os.path.join(WORK, "textures")
UNITY_DIR = r"D:\UnityProjects\NarutoVR-PICO\Assets\Art\Models\Monsters\TaiyiFuhengOu"
UNITY_TEX_DIR = os.path.join(UNITY_DIR, "Textures")
os.makedirs(UNITY_TEX_DIR, exist_ok=True)

# Copy Mixamo FBX into workspace archive
shutil.copy2(MIXAMO_FBX, os.path.join(WORK, "export", "Taiyi_Rigged_Mixamo_Source.fbx"))

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=MIXAMO_FBX, automatic_bone_orientation=False)

arm = next((o for o in bpy.data.objects if o.type == 'ARMATURE'), None)
body = next((o for o in bpy.data.objects if o.type == 'MESH'), None)
assert arm is not None and body is not None, f"Missing arm={arm} or body={body}"
print(f"Imported Mixamo: arm={arm.name} bones={len(arm.data.bones)} body={body.name} polys={len(body.data.polygons)}", flush=True)

# Remove animation action and reset all pose bones to exact Rest/Bind Pose!
if arm.animation_data:
    arm.animation_data_clear()
for act in list(bpy.data.actions):
    bpy.data.actions.remove(act)
for pb in arm.pose.bones:
    pb.location = (0, 0, 0)
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.rotation_euler = (0, 0, 0)
    pb.scale = (1, 1, 1)
bpy.context.view_layer.update()

# Measure rigged body world bounds to align attachments with 100% precision
def world_bounds(obj):
    deps = bpy.context.evaluated_depsgraph_get()
    eo = obj.evaluated_get(deps)
    me = eo.to_mesh()
    pts = [eo.matrix_world @ v.co for v in me.vertices]
    eo.to_mesh_clear()
    return (
        (min(p.x for p in pts), max(p.x for p in pts)),
        (min(p.y for p in pts), max(p.y for p in pts)),
        (min(p.z for p in pts), max(p.z for p in pts)),
    )

bx, by, bz = world_bounds(body)
rig_h = bz[1] - bz[0]
print(f"Rigged body world bounds: X={bx} Y={by} Z={bz} H={rig_h:.4f}", flush=True)

body.name = "Taiyi_Body_Rigged"
# Append BalanceBeam_Low, ScalePan_Left_Low, ScalePan_Right_Low + Taiyi_Body_Low (reference) from Taiyi_LowPoly_Baked.blend
with bpy.data.libraries.load(LOW_BLEND, link=False) as (data_from, data_to):
    data_to.objects = ["Taiyi_Body_Low", "BalanceBeam_Low", "ScalePan_Left_Low", "ScalePan_Right_Low"]

ref_body = bpy.data.objects["Taiyi_Body_Low"]
beam = bpy.data.objects["BalanceBeam_Low"]
pan_l = bpy.data.objects["ScalePan_Left_Low"]
pan_r = bpy.data.objects["ScalePan_Right_Low"]
for o in (ref_body, beam, pan_l, pan_r):
    bpy.context.collection.objects.link(o)
bpy.context.view_layer.update()

# Compute exact scale & offset between ref_body and rigged body
rx, ry, rz = world_bounds(ref_body)
ref_h = rz[1] - rz[0]
s = rig_h / ref_h
dx = 0.5 * (bx[0] + bx[1]) - 0.5 * (rx[0] + rx[1]) * s
dy = 0.5 * (by[0] + by[1]) - 0.5 * (ry[0] + ry[1]) * s
dz = bz[0] - rz[0] * s
print(f"Attachment alignment: scale={s:.4f} offset=({dx:.4f},{dy:.4f},{dz:.4f})", flush=True)

for att in (beam, pan_l, pan_r):
    att.location = (att.location.x * s + dx, att.location.y * s + dy, att.location.z * s + dz)
    att.scale = (att.scale.x * s, att.scale.y * s, att.scale.z * s)
bpy.data.objects.remove(ref_body, do_unlink=True)
bpy.context.view_layer.update()

# Parent BalanceBeam -> Spine2 bone, and ScalePan_Left / ScalePan_Right -> BalanceBeam!
spine2 = None
for b in arm.data.bones:
    if b.name.endswith("Spine2"):
        spine2 = b.name
        break
if not spine2:
    for b in arm.data.bones:
        if "Spine" in b.name:
            spine2 = b.name
print(f"Attaching BalanceBeam to bone: {spine2}", flush=True)

# Clean bone parenting keeping exact world transform
def parent_keep_world(child, parent, bone_name=None):
    wm = child.matrix_world.copy()
    child.parent = parent
    if bone_name:
        child.parent_type = 'BONE'
        child.parent_bone = bone_name
    else:
        child.parent_type = 'OBJECT'
    bpy.context.view_layer.update()
    child.matrix_world = wm

parent_keep_world(beam, arm, spine2)
parent_keep_world(pan_l, beam)
parent_keep_world(pan_r, beam)

# Clean material setup (1 unified PBR material referencing 2K BaseColor, MetallicRoughness, BakedNormal)
base_src = os.path.join(TEX_DIR, "Taiyi_BaseColor_2K.png")
mr_src = os.path.join(TEX_DIR, "Taiyi_MetallicRoughness_2K.png")
urp_mr_src = os.path.join(TEX_DIR, "Taiyi_URP_MetallicSmoothness_2K.png")
norm_src = os.path.join(TEX_DIR, "Taiyi_BakedNormal_2K.png")

for src_p in (base_src, urp_mr_src, norm_src):
    shutil.copy2(src_p, os.path.join(UNITY_TEX_DIR, os.path.basename(src_p)))

mat = bpy.data.materials.new("Mat_TaiyiFuhengOu")
mat.use_nodes = True
nodes = mat.node_tree.nodes
links = mat.node_tree.links
bsdf = nodes.get("Principled BSDF")

n_base = nodes.new('ShaderNodeTexImage')
n_base.image = bpy.data.images.load(base_src)
links.new(n_base.outputs['Color'], bsdf.inputs['Base Color'])

n_mr = nodes.new('ShaderNodeTexImage')
n_mr.image = bpy.data.images.load(mr_src)
n_mr.image.colorspace_settings.name = 'Non-Color'
n_sep = nodes.new('ShaderNodeSeparateColor')
links.new(n_mr.outputs['Color'], n_sep.inputs['Color'])
links.new(n_sep.outputs['Blue'], bsdf.inputs['Metallic'])
links.new(n_sep.outputs['Green'], bsdf.inputs['Roughness'])

n_norm = nodes.new('ShaderNodeTexImage')
n_norm.image = bpy.data.images.load(norm_src)
n_norm.image.colorspace_settings.name = 'Non-Color'
n_nmap = nodes.new('ShaderNodeNormalMap')
n_nmap.inputs['Strength'].default_value = 1.0
links.new(n_norm.outputs['Color'], n_nmap.inputs['Color'])
links.new(n_nmap.outputs['Normal'], bsdf.inputs['Normal'])

body.name = "Taiyi_Body"
beam.name = "Taiyi_BalanceBeam"
pan_l.name = "Taiyi_ScalePan_L"
pan_r.name = "Taiyi_ScalePan_R"
arm.name = "Taiyi_Armature"

for m_obj in (body, beam, pan_l, pan_r):
    m_obj.data.materials.clear()
    m_obj.data.materials.append(mat)

# Save assembled master blend
master_blend = os.path.join(WORK, "TaiyiFuhengOu_Rigged_Master.blend")
bpy.ops.wm.save_as_mainfile(filepath=master_blend)
print(f"SAVED_MASTER_BLEND: {master_blend}", flush=True)

# Export final rigged FBX directly into Unity project!
unity_fbx = os.path.join(UNITY_DIR, "TaiyiFuhengOu_Rigged.fbx")
bpy.ops.object.select_all(action='DESELECT')
for o in (arm, body, beam, pan_l, pan_r):
    o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(
    filepath=unity_fbx,
    use_selection=True,
    object_types={'ARMATURE', 'MESH'},
    add_leaf_bones=False,
    bake_anim=False,
    path_mode='AUTO',
    mesh_smooth_type='FACE',
    apply_scale_options='FBX_SCALE_UNITS'
)
print(f"EXPORTED_UNITY_FBX: {unity_fbx} bytes={os.path.getsize(unity_fbx)}", flush=True)

# Render FULL PBR Cycles verification renders (Front + Back + Imbalance Tilt 3/4)
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.device = 'CPU'
scene.cycles.samples = 32
scene.cycles.use_denoising = True
scene.render.resolution_x = 960
scene.render.resolution_y = 960

# Studio 3-point + soft world lighting
world = bpy.data.worlds.new("StudioWorld")
scene.world = world
world.use_nodes = True
bg = world.node_tree.nodes.get("Background")
bg.inputs['Color'].default_value = (0.18, 0.20, 0.23, 1.0)
bg.inputs['Strength'].default_value = 0.85

def add_area_light(name, loc, rot_deg, energy, size, color=(1,1,1)):
    ld = bpy.data.lights.new(name, type='AREA')
    ld.energy = energy
    ld.size = size
    ld.color = color
    lo = bpy.data.objects.new(name, ld)
    bpy.context.collection.objects.link(lo)
    lo.location = loc
    lo.rotation_euler = tuple(radians(a) for a in rot_deg)
    return lo

add_area_light("KeyLight", (2.4, -2.6, 2.8), (58, 0, 42), 280, 2.2, (1.0, 0.96, 0.90))
add_area_light("FillLight", (-2.6, -2.0, 1.6), (72, 0, -48), 110, 2.5, (0.78, 0.88, 1.0))
add_area_light("RimLight", (0.2, 2.8, 2.4), (65, 0, 180), 220, 2.0, (0.95, 0.90, 0.82))

cam_data = bpy.data.cameras.new("Cam")
cam_data.lens = 50
cam = bpy.data.objects.new("Cam", cam_data)
bpy.context.collection.objects.link(cam)
scene.camera = cam

def aim_cam(loc, target):
    cam.location = mathutils.Vector(loc)
    direction = mathutils.Vector(target) - cam.location
    cam.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()

center_z = 0.5 * (bz[0] + bz[1])
dist = rig_h * 1.55

# 1. Front PBR Render
aim_cam((0.0, -dist, center_z + 0.05), (0.0, 0.0, center_z))
p_front = os.path.join(WORK, "export", "preview_pbr_front.png")
scene.render.filepath = p_front
bpy.ops.render.render(write_still=True)

# 2. Back PBR Render
aim_cam((0.0, dist, center_z + 0.05), (0.0, 0.0, center_z))
p_back = os.path.join(WORK, "export", "preview_pbr_back.png")
scene.render.filepath = p_back
bpy.ops.render.render(write_still=True)

# 3. 3/4 Imbalance Tilt Test (tilt BalanceBeam 28 deg & counter-rotate pans so they hang vertically!)
beam.rotation_euler.y += radians(28)
pan_l.rotation_euler.y -= radians(28)
pan_r.rotation_euler.y -= radians(28)
bpy.context.view_layer.update()
aim_cam((dist * 0.55, -dist * 0.85, center_z + 0.15), (0.0, 0.0, center_z))
p_tilt = os.path.join(WORK, "export", "preview_pbr_imbalance_test.png")
scene.render.filepath = p_tilt
bpy.ops.render.render(write_still=True)

print("ALL_PBR_PREVIEWS_DONE", flush=True)
