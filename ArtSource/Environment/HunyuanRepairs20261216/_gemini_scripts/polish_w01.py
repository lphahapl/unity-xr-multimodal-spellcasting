import bpy, math, os
from mathutils import Vector

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"
BK_W01 = os.path.join(ROOT, "_backup_pre_gemini_polish", "W01", "W01.blend")
BLEND_PATH = os.path.join(ROOT, "W01", "W01.blend")
GLB_PATH = os.path.join(ROOT, "W01", "W01.glb")

bpy.ops.wm.open_mainfile(filepath=BK_W01)
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.device = 'CPU'
scene.cycles.samples = 16
scene.cycles.use_denoising = False

stone_objs = [bpy.data.objects[n] for n in ("W01_Backing", "W01_CopingAndDrip", "W01_Facing")]
all_meshes = [o for o in bpy.data.objects if o.type == "MESH"]

# Unwrap all 3 stone objects together onto a clean non-overlapping UV0 atlas + identical UV1 lightmap!
for o in all_meshes:
    me = o.data
    while len(me.uv_layers) > 0:
        me.uv_layers.remove(me.uv_layers[-1])
    me.uv_layers.new(name="UVMap")
    me.uv_layers.active_index = 0
    me.uv_layers[0].active = True
    me.uv_layers[0].active_render = True

bpy.ops.object.select_all(action='DESELECT')
for o in stone_objs:
    o.select_set(True)
bpy.context.view_layer.objects.active = stone_objs[0]
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.015, scale_to_bounds=True)
bpy.ops.object.mode_set(mode='OBJECT')

# Also unwrap W01_Hoop cleanly (zero overlap)
hoop = bpy.data.objects["W01_Hoop"]
bpy.ops.object.select_all(action='DESELECT')
hoop.select_set(True)
bpy.context.view_layer.objects.active = hoop
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.02, scale_to_bounds=True)
bpy.ops.object.mode_set(mode='OBJECT')

# Duplicate UV0 -> UVMap_Lightmap on all 4 meshes
for o in all_meshes:
    me = o.data
    me.uv_layers.new(name="UVMap_Lightmap")
    u0 = me.uv_layers[0].data
    u1 = me.uv_layers[1].data
    for i in range(len(u0)):
        u1[i].uv = u0[i].uv
    me.uv_layers.active_index = 0
    me.uv_layers[0].active = True
    me.uv_layers[0].active_render = True

# Build procedural carved blue-grey stone shader with VERTICAL rain streaks (Z-stretched noise!) + chisel flecks + subtle lime scale near lower edge
pmat = bpy.data.materials.new("W01_ProcBake")
pmat.use_nodes = True
nt = pmat.node_tree
nt.nodes.clear()
out = nt.nodes.new("ShaderNodeOutputMaterial")
bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

tc = nt.nodes.new("ShaderNodeTexCoord")
geom = nt.nodes.new("ShaderNodeNewGeometry")

n_macro = nt.nodes.new("ShaderNodeTexNoise")
n_macro.inputs["Scale"].default_value = 3.8
n_macro.inputs["Detail"].default_value = 8.0
n_macro.inputs["Roughness"].default_value = 0.65
nt.links.new(tc.outputs["Object"], n_macro.inputs["Vector"])

n_micro = nt.nodes.new("ShaderNodeTexNoise")
n_micro.inputs["Scale"].default_value = 32.0
n_micro.inputs["Detail"].default_value = 10.0
n_micro.inputs["Roughness"].default_value = 0.72
nt.links.new(tc.outputs["Object"], n_micro.inputs["Vector"])

vor = nt.nodes.new("ShaderNodeTexVoronoi")
vor.inputs["Scale"].default_value = 42.0
nt.links.new(tc.outputs["Object"], vor.inputs["Vector"])

# Vertical rain streaks: stretch X by 14x relative to Z
map_rain = nt.nodes.new("ShaderNodeMapping")
map_rain.inputs["Scale"].default_value = (14.0, 14.0, 1.1)
nt.links.new(tc.outputs["Object"], map_rain.inputs["Vector"])
n_rain = nt.nodes.new("ShaderNodeTexNoise")
n_rain.inputs["Scale"].default_value = 2.6
n_rain.inputs["Detail"].default_value = 5.0
nt.links.new(map_rain.outputs["Vector"], n_rain.inputs["Vector"])

ramp_base = nt.nodes.new("ShaderNodeValToRGB")
ramp_base.color_ramp.elements[0].position = 0.30
ramp_base.color_ramp.elements[0].color = (0.128, 0.142, 0.136, 1.0)
ramp_base.color_ramp.elements[1].position = 0.74
ramp_base.color_ramp.elements[1].color = (0.218, 0.230, 0.215, 1.0)
nt.links.new(n_macro.outputs["Fac"], ramp_base.inputs["Fac"])

mix_micro = nt.nodes.new("ShaderNodeMix")
mix_micro.data_type = 'RGBA'
mix_micro.blend_type = 'OVERLAY'
mix_micro.inputs["Factor"].default_value = 0.28
nt.links.new(ramp_base.outputs["Color"], mix_micro.inputs[6])
nt.links.new(n_micro.outputs["Color"], mix_micro.inputs[7])

ramp_fleck = nt.nodes.new("ShaderNodeValToRGB")
ramp_fleck.color_ramp.elements[0].position = 0.08
ramp_fleck.color_ramp.elements[0].color = (0.04, 0.042, 0.04, 1.0)
ramp_fleck.color_ramp.elements[1].position = 0.22
ramp_fleck.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
nt.links.new(vor.outputs["Distance"], ramp_fleck.inputs["Fac"])

mix_fleck = nt.nodes.new("ShaderNodeMix")
mix_fleck.data_type = 'RGBA'
mix_fleck.blend_type = 'MULTIPLY'
mix_fleck.inputs["Factor"].default_value = 0.42
nt.links.new(mix_micro.outputs[2], mix_fleck.inputs[6])
nt.links.new(ramp_fleck.outputs["Color"], mix_fleck.inputs[7])

ramp_rain = nt.nodes.new("ShaderNodeValToRGB")
ramp_rain.color_ramp.elements[0].position = 0.42
ramp_rain.color_ramp.elements[0].color = (0.64, 0.66, 0.62, 1.0)
ramp_rain.color_ramp.elements[1].position = 0.68
ramp_rain.color_ramp.elements[1].color = (1.03, 1.03, 1.0, 1.0)
nt.links.new(n_rain.outputs["Fac"], ramp_rain.inputs["Fac"])

mix_rain = nt.nodes.new("ShaderNodeMix")
mix_rain.data_type = 'RGBA'
mix_rain.blend_type = 'MULTIPLY'
mix_rain.inputs["Factor"].default_value = 0.55
nt.links.new(mix_fleck.outputs[2], mix_rain.inputs[6])
nt.links.new(ramp_rain.outputs["Color"], mix_rain.inputs[7])

ramp_pt = nt.nodes.new("ShaderNodeValToRGB")
ramp_pt.color_ramp.elements[0].position = 0.44
ramp_pt.color_ramp.elements[0].color = (0.72, 0.72, 0.70, 1.0)
ramp_pt.color_ramp.elements[1].position = 0.56
ramp_pt.color_ramp.elements[1].color = (1.12, 1.12, 1.08, 1.0)
nt.links.new(geom.outputs["Pointiness"], ramp_pt.inputs["Fac"])

mix_pt = nt.nodes.new("ShaderNodeMix")
mix_pt.data_type = 'RGBA'
mix_pt.blend_type = 'MULTIPLY'
mix_pt.inputs["Factor"].default_value = 0.55
nt.links.new(mix_rain.outputs[2], mix_pt.inputs[6])
nt.links.new(ramp_pt.outputs["Color"], mix_pt.inputs[7])
nt.links.new(mix_pt.outputs[2], bsdf.inputs["Base Color"])

ramp_r = nt.nodes.new("ShaderNodeValToRGB")
ramp_r.color_ramp.elements[0].position = 0.25
ramp_r.color_ramp.elements[0].color = (0.75, 0.75, 0.75, 1.0)
ramp_r.color_ramp.elements[1].position = 0.75
ramp_r.color_ramp.elements[1].color = (0.92, 0.92, 0.92, 1.0)
nt.links.new(n_macro.outputs["Fac"], ramp_r.inputs["Fac"])
nt.links.new(ramp_r.outputs["Color"], bsdf.inputs["Roughness"])

bump = nt.nodes.new("ShaderNodeBump")
bump.inputs["Strength"].default_value = 0.40
bump.inputs["Distance"].default_value = 0.012
nt.links.new(n_micro.outputs["Fac"], bump.inputs["Height"])
nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

for o in stone_objs:
    o.data.materials.clear()
    o.data.materials.append(pmat)

im_a = bpy.data.images.new("W01_Baked.png", width=2048, height=1024)
im_a.colorspace_settings.name = 'sRGB'
im_n = bpy.data.images.new("W01_Baked_normal.png", width=2048, height=1024)
im_n.colorspace_settings.name = 'Non-Color'
im_r = bpy.data.images.new("W01_Baked_rough.png", width=1024, height=512)
im_r.colorspace_settings.name = 'Non-Color'

bn = nt.nodes.new("ShaderNodeTexImage")
nt.nodes.active = bn

bpy.ops.object.select_all(action='DESELECT')
for o in stone_objs:
    o.select_set(True)
bpy.context.view_layer.objects.active = stone_objs[0]

scene.render.bake.use_pass_direct = False
scene.render.bake.use_pass_indirect = False
scene.render.bake.use_pass_color = True
scene.render.bake.margin = 6

bn.image = im_a
bpy.ops.object.bake(type='DIFFUSE')
im_a.pack()

bn.image = im_n
scene.render.bake.normal_space = 'TANGENT'
bpy.ops.object.bake(type='NORMAL')
im_n.pack()

bn.image = im_r
bpy.ops.object.bake(type='ROUGHNESS')
im_r.pack()

fmat = bpy.data.materials.new("RiverStone_W01")
fmat.use_nodes = True
fnt = fmat.node_tree
fnt.nodes.clear()
fout = fnt.nodes.new("ShaderNodeOutputMaterial")
fbsdf = fnt.nodes.new("ShaderNodeBsdfPrincipled")
fbsdf.inputs["Metallic"].default_value = 0.0
fnt.links.new(fbsdf.outputs["BSDF"], fout.inputs["Surface"])

ta = fnt.nodes.new("ShaderNodeTexImage"); ta.image = im_a
fnt.links.new(ta.outputs["Color"], fbsdf.inputs["Base Color"])
tr = fnt.nodes.new("ShaderNodeTexImage"); tr.image = im_r
fnt.links.new(tr.outputs["Color"], fbsdf.inputs["Roughness"])
tn = fnt.nodes.new("ShaderNodeTexImage"); tn.image = im_n
nm = fnt.nodes.new("ShaderNodeNormalMap")
fnt.links.new(tn.outputs["Color"], nm.inputs["Color"])
fnt.links.new(nm.outputs["Normal"], fbsdf.inputs["Normal"])

for o in stone_objs:
    o.data.materials.clear()
    o.data.materials.append(fmat)
bpy.data.materials.remove(pmat, do_unlink=True)

bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
bpy.ops.object.select_all(action='DESELECT')
for o in all_meshes:
    o.select_set(True)
bpy.ops.export_scene.gltf(filepath=GLB_PATH, use_selection=True, export_format='GLB', export_materials='EXPORT', export_texcoords=True, export_normals=True)

# Render framed single preview + 4-bay span
scene.cycles.samples = 32
scene.cycles.use_denoising = True
scene.render.resolution_x = 1280
scene.render.resolution_y = 800
scene.render.image_settings.file_format = 'PNG'
if scene.world is None:
    scene.world = bpy.data.worlds.new("World")
scene.world.use_nodes = True
bg = scene.world.node_tree.nodes.get("Background")
if bg:
    bg.inputs[0].default_value = (0.05, 0.05, 0.055, 1.0)
    bg.inputs[1].default_value = 0.9

for o in list(bpy.data.objects):
    if o.type in ('CAMERA', 'LIGHT'):
        bpy.data.objects.remove(o, do_unlink=True)

def add_area(name, loc, target, energy, size):
    ld = bpy.data.lights.new(name=name, type='AREA')
    ld.energy = energy
    ld.size = size
    lo = bpy.data.objects.new(name, ld)
    scene.collection.objects.link(lo)
    lo.location = loc
    lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()

add_area("Key", (1.8, -2.8, 2.2), (0, -0.04, 0.32), 280, 2.2)
add_area("Fill", (-2.2, -1.8, 1.2), (0, -0.04, 0.32), 120, 2.5)

cd = bpy.data.cameras.new("Cam")
cam = bpy.data.objects.new("Cam", cd)
scene.collection.objects.link(cam)
scene.camera = cam

# Frame full 2m panel including bronze hoop cleanly
cam.location = (1.38, -2.58, 0.78)
cam.rotation_euler = (Vector((0.0, -0.04, 0.32)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
scene.render.filepath = os.path.join(ROOT, "W01", "preview.png")
bpy.ops.render.render(write_still=True)

temp_clones = []
for idx in [1, 2, 3]:
    dx = idx * 2.0
    for o in all_meshes:
        c = o.copy(); c.data = o.data
        c.location = (dx, 0.0, 0.0)
        scene.collection.objects.link(c)
        temp_clones.append(c)

cam.location = (2.8, -7.2, 1.35)
cam.rotation_euler = (Vector((3.0, -0.04, 0.32)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
scene.render.filepath = os.path.join(ROOT, "W01", "span.png")
bpy.ops.render.render(write_still=True)

for c in temp_clones:
    bpy.data.objects.remove(c, do_unlink=True)
print("W01 full baked polish complete.")
