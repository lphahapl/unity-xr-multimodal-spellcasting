import bpy, bmesh, math, os
from mathutils import Vector

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"

def rebuild_clean_uvs(obj):
    me = obj.data
    while len(me.uv_layers) > 0:
        me.uv_layers.remove(me.uv_layers[-1])
    me.uv_layers.new(name="UVMap")
    me.uv_layers.active_index = 0
    me.uv_layers[0].active = True
    me.uv_layers[0].active_render = True
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(55), island_margin=0.015, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode='OBJECT')

    me.uv_layers.new(name="UVMap_Lightmap")
    uv0_data = me.uv_layers[0].data
    uv1_data = me.uv_layers[1].data
    for i in range(len(uv0_data)):
        uv1_data[i].uv = uv0_data[i].uv
    me.uv_layers.active_index = 0
    me.uv_layers[0].active = True
    me.uv_layers[0].active_render = True

def build_kaogong_granite_bake(obj, prefix, channel_axis='X', drip_x=None):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 12
    scene.cycles.use_denoising = False

    pmat = bpy.data.materials.new(name=f"{prefix}_ProcBake")
    pmat.use_nodes = True
    nt = pmat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    geom = nt.nodes.new("ShaderNodeNewGeometry")
    sep_obj = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep_obj.inputs["Vector"])
    sep_n = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Normal"], sep_n.inputs["Vector"])

    # 1. Deep weathered Kaogong blue-grey granite base
    n_macro = nt.nodes.new("ShaderNodeTexNoise")
    n_macro.inputs["Scale"].default_value = 2.8
    n_macro.inputs["Detail"].default_value = 8.0
    n_macro.inputs["Roughness"].default_value = 0.68
    nt.links.new(tc.outputs["Object"], n_macro.inputs["Vector"])

    n_mid = nt.nodes.new("ShaderNodeTexNoise")
    n_mid.inputs["Scale"].default_value = 18.0
    n_mid.inputs["Detail"].default_value = 8.0
    n_mid.inputs["Roughness"].default_value = 0.72
    nt.links.new(tc.outputs["Object"], n_mid.inputs["Vector"])

    n_fine = nt.nodes.new("ShaderNodeTexNoise")
    n_fine.inputs["Scale"].default_value = 42.0
    n_fine.inputs["Detail"].default_value = 10.0
    n_fine.inputs["Roughness"].default_value = 0.78
    nt.links.new(tc.outputs["Object"], n_fine.inputs["Vector"])

    # Organic rock micro-fractures (Voronoi Distance to Edge warped slightly by n_macro)
    mix_warp = nt.nodes.new("ShaderNodeMix")
    mix_warp.data_type = 'VECTOR'
    mix_warp.inputs["Factor"].default_value = 0.08
    nt.links.new(tc.outputs["Object"], mix_warp.inputs[4])
    nt.links.new(n_macro.outputs["Color"], mix_warp.inputs[5])

    vor_edge = nt.nodes.new("ShaderNodeTexVoronoi")
    vor_edge.feature = 'DISTANCE_TO_EDGE'
    vor_edge.inputs["Scale"].default_value = 4.2
    nt.links.new(mix_warp.outputs[1], vor_edge.inputs["Vector"])

    ramp_stone = nt.nodes.new("ShaderNodeValToRGB")
    ramp_stone.color_ramp.elements[0].position = 0.30
    ramp_stone.color_ramp.elements[0].color = (0.085, 0.098, 0.094, 1.0)
    ramp_stone.color_ramp.elements[1].position = 0.74
    ramp_stone.color_ramp.elements[1].color = (0.165, 0.175, 0.162, 1.0)
    nt.links.new(n_macro.outputs["Fac"], ramp_stone.inputs["Fac"])

    mix_mid = nt.nodes.new("ShaderNodeMix")
    mix_mid.data_type = 'RGBA'
    mix_mid.blend_type = 'OVERLAY'
    mix_mid.inputs["Factor"].default_value = 0.30
    nt.links.new(ramp_stone.outputs["Color"], mix_mid.inputs[6])
    nt.links.new(n_mid.outputs["Color"], mix_mid.inputs[7])

    # Rock fracture darkening along Voronoi edges
    ramp_frac = nt.nodes.new("ShaderNodeValToRGB")
    ramp_frac.color_ramp.elements[0].position = 0.012
    ramp_frac.color_ramp.elements[0].color = (0.58, 0.60, 0.56, 1.0)
    ramp_frac.color_ramp.elements[1].position = 0.065
    ramp_frac.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(vor_edge.outputs["Distance"], ramp_frac.inputs["Fac"])

    mix_frac = nt.nodes.new("ShaderNodeMix")
    mix_frac.data_type = 'RGBA'
    mix_frac.blend_type = 'MULTIPLY'
    mix_frac.inputs["Factor"].default_value = 0.45
    nt.links.new(mix_mid.outputs[2], mix_frac.inputs[6])
    nt.links.new(ramp_frac.outputs["Color"], mix_frac.inputs[7])

    # 2. Longitudinal water-wear streaks + damp mossy mottling inside lower channel
    map_flow = nt.nodes.new("ShaderNodeMapping")
    if channel_axis == 'X':
        map_flow.inputs["Scale"].default_value = (0.55, 6.0, 6.0)
    else:
        map_flow.inputs["Scale"].default_value = (6.0, 0.55, 6.0)
    nt.links.new(tc.outputs["Object"], map_flow.inputs["Vector"])

    n_flow = nt.nodes.new("ShaderNodeTexNoise")
    n_flow.inputs["Scale"].default_value = 3.8
    n_flow.inputs["Detail"].default_value = 7.0
    nt.links.new(map_flow.outputs["Vector"], n_flow.inputs["Vector"])

    ramp_flow = nt.nodes.new("ShaderNodeValToRGB")
    ramp_flow.color_ramp.elements[0].position = 0.34
    ramp_flow.color_ramp.elements[0].color = (0.58, 0.62, 0.56, 1.0)
    ramp_flow.color_ramp.elements[1].position = 0.72
    ramp_flow.color_ramp.elements[1].color = (1.02, 1.02, 0.98, 1.0)
    nt.links.new(n_flow.outputs["Fac"], ramp_flow.inputs["Fac"])

    mix_flow = nt.nodes.new("ShaderNodeMix")
    mix_flow.data_type = 'RGBA'
    mix_flow.blend_type = 'MULTIPLY'
    mix_flow.inputs["Factor"].default_value = 0.58
    nt.links.new(mix_frac.outputs[2], mix_flow.inputs[6])
    nt.links.new(ramp_flow.outputs["Color"], mix_flow.inputs[7])

    # Vertical rain streaks on outer vertical sides
    map_rain = nt.nodes.new("ShaderNodeMapping")
    map_rain.inputs["Scale"].default_value = (12.0, 12.0, 1.0)
    nt.links.new(tc.outputs["Object"], map_rain.inputs["Vector"])
    n_rain = nt.nodes.new("ShaderNodeTexNoise")
    n_rain.inputs["Scale"].default_value = 2.4
    n_rain.inputs["Detail"].default_value = 5.0
    nt.links.new(map_rain.outputs["Vector"], n_rain.inputs["Vector"])

    ramp_rain = nt.nodes.new("ShaderNodeValToRGB")
    ramp_rain.color_ramp.elements[0].position = 0.40
    ramp_rain.color_ramp.elements[0].color = (0.70, 0.72, 0.68, 1.0)
    ramp_rain.color_ramp.elements[1].position = 0.68
    ramp_rain.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(n_rain.outputs["Fac"], ramp_rain.inputs["Fac"])

    abs_nz = nt.nodes.new("ShaderNodeMath")
    abs_nz.operation = 'ABSOLUTE'
    nt.links.new(sep_n.outputs["Z"], abs_nz.inputs[0])
    is_vert = nt.nodes.new("ShaderNodeMath")
    is_vert.operation = 'LESS_THAN'
    is_vert.inputs[1].default_value = 0.55
    nt.links.new(abs_nz.outputs["Value"], is_vert.inputs[0])

    mul_rain = nt.nodes.new("ShaderNodeMath")
    mul_rain.operation = 'MULTIPLY'
    nt.links.new(is_vert.outputs["Value"], mul_rain.inputs[0])
    mul_rain.inputs[1].default_value = 0.48

    mix_rain = nt.nodes.new("ShaderNodeMix")
    mix_rain.data_type = 'RGBA'
    mix_rain.blend_type = 'MULTIPLY'
    nt.links.new(mul_rain.outputs["Value"], mix_rain.inputs["Factor"])
    nt.links.new(mix_flow.outputs[2], mix_rain.inputs[6])
    nt.links.new(ramp_rain.outputs["Color"], mix_rain.inputs[7])

    # Crevice & bevel edge wear (Pointiness)
    ramp_pt = nt.nodes.new("ShaderNodeValToRGB")
    ramp_pt.color_ramp.elements[0].position = 0.44
    ramp_pt.color_ramp.elements[0].color = (0.68, 0.70, 0.66, 1.0)
    ramp_pt.color_ramp.elements[1].position = 0.56
    ramp_pt.color_ramp.elements[1].color = (1.15, 1.15, 1.10, 1.0)
    nt.links.new(geom.outputs["Pointiness"], ramp_pt.inputs["Fac"])

    mix_pt = nt.nodes.new("ShaderNodeMix")
    mix_pt.data_type = 'RGBA'
    mix_pt.blend_type = 'MULTIPLY'
    mix_pt.inputs["Factor"].default_value = 0.65
    nt.links.new(mix_rain.outputs[2], mix_pt.inputs[6])
    nt.links.new(ramp_pt.outputs["Color"], mix_pt.inputs[7])
    nt.links.new(mix_pt.outputs[2], bsdf.inputs["Base Color"])

    # Roughness variation (damp smooth bed ~0.62, chiseled rough rock ~0.92)
    ramp_rough = nt.nodes.new("ShaderNodeValToRGB")
    ramp_rough.color_ramp.elements[0].position = 0.25
    ramp_rough.color_ramp.elements[0].color = (0.68, 0.68, 0.68, 1.0)
    ramp_rough.color_ramp.elements[1].position = 0.75
    ramp_rough.color_ramp.elements[1].color = (0.92, 0.92, 0.92, 1.0)
    nt.links.new(n_macro.outputs["Fac"], ramp_rough.inputs["Fac"])
    nt.links.new(ramp_rough.outputs["Color"], bsdf.inputs["Roughness"])

    # Multi-frequency rock chisel bump + organic fracture bump + optional underside drip groove
    bump_f = nt.nodes.new("ShaderNodeBump")
    bump_f.inputs["Strength"].default_value = 0.24
    bump_f.inputs["Distance"].default_value = 0.008
    nt.links.new(n_fine.outputs["Fac"], bump_f.inputs["Height"])

    bump_m = nt.nodes.new("ShaderNodeBump")
    bump_m.inputs["Strength"].default_value = 0.32
    bump_m.inputs["Distance"].default_value = 0.015
    nt.links.new(n_mid.outputs["Fac"], bump_m.inputs["Height"])
    nt.links.new(bump_f.outputs["Normal"], bump_m.inputs["Normal"])

    bump_v = nt.nodes.new("ShaderNodeBump")
    bump_v.inputs["Strength"].default_value = 0.22
    bump_v.inputs["Distance"].default_value = 0.018
    nt.links.new(ramp_frac.outputs["Color"], bump_v.inputs["Height"])
    nt.links.new(bump_m.outputs["Normal"], bump_v.inputs["Normal"])

    if drip_x is not None:
        coord_v = sep_obj.outputs["X"] if channel_axis == 'X' else sep_obj.outputs["Y"]
        sub_d = nt.nodes.new("ShaderNodeMath")
        sub_d.operation = 'SUBTRACT'
        nt.links.new(coord_v, sub_d.inputs[0])
        sub_d.inputs[1].default_value = drip_x
        abs_d = nt.nodes.new("ShaderNodeMath")
        abs_d.operation = 'ABSOLUTE'
        nt.links.new(sub_d.outputs["Value"], abs_d.inputs[0])
        in_drip = nt.nodes.new("ShaderNodeMath")
        in_drip.operation = 'LESS_THAN'
        in_drip.inputs[1].default_value = 0.016
        nt.links.new(abs_d.outputs["Value"], in_drip.inputs[0])
        is_bot = nt.nodes.new("ShaderNodeMath")
        is_bot.operation = 'LESS_THAN'
        is_bot.inputs[1].default_value = -0.7
        nt.links.new(sep_n.outputs["Z"], is_bot.inputs[0])
        drip_mask = nt.nodes.new("ShaderNodeMath")
        drip_mask.operation = 'MULTIPLY'
        nt.links.new(in_drip.outputs["Value"], drip_mask.inputs[0])
        nt.links.new(is_bot.outputs["Value"], drip_mask.inputs[1])

        bump_d = nt.nodes.new("ShaderNodeBump")
        bump_d.inputs["Strength"].default_value = 0.90
        bump_d.inputs["Distance"].default_value = 0.025
        bump_d.invert = True
        nt.links.new(drip_mask.outputs["Value"], bump_d.inputs["Height"])
        nt.links.new(bump_v.outputs["Normal"], bump_d.inputs["Normal"])
        nt.links.new(bump_d.outputs["Normal"], bsdf.inputs["Normal"])
    else:
        nt.links.new(bump_v.outputs["Normal"], bsdf.inputs["Normal"])

    obj.data.materials.clear()
    obj.data.materials.append(pmat)

    img_albedo = bpy.data.images.new(f"{prefix}_Baked.png", width=2048, height=2048)
    img_albedo.colorspace_settings.name = 'sRGB'
    img_normal = bpy.data.images.new(f"{prefix}_Baked_normal.png", width=2048, height=2048)
    img_normal.colorspace_settings.name = 'Non-Color'
    img_rough = bpy.data.images.new(f"{prefix}_Baked_rough.png", width=1024, height=1024)
    img_rough.colorspace_settings.name = 'Non-Color'

    bake_node = nt.nodes.new("ShaderNodeTexImage")
    nt.nodes.active = bake_node

    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    scene.render.bake.use_pass_direct = False
    scene.render.bake.use_pass_indirect = False
    scene.render.bake.use_pass_color = True
    scene.render.bake.margin = 8

    bake_node.image = img_albedo
    bpy.ops.object.bake(type='DIFFUSE')
    img_albedo.pack()

    bake_node.image = img_normal
    scene.render.bake.normal_space = 'TANGENT'
    bpy.ops.object.bake(type='NORMAL')
    img_normal.pack()

    bake_node.image = img_rough
    bpy.ops.object.bake(type='ROUGHNESS')
    img_rough.pack()

    fmat = bpy.data.materials.new(name=f"Stone_{prefix}")
    fmat.use_nodes = True
    fnt = fmat.node_tree
    fnt.nodes.clear()
    fout = fnt.nodes.new("ShaderNodeOutputMaterial")
    fbsdf = fnt.nodes.new("ShaderNodeBsdfPrincipled")
    fbsdf.inputs["Metallic"].default_value = 0.0
    fnt.links.new(fbsdf.outputs["BSDF"], fout.inputs["Surface"])

    ta = fnt.nodes.new("ShaderNodeTexImage"); ta.image = img_albedo
    fnt.links.new(ta.outputs["Color"], fbsdf.inputs["Base Color"])
    tr = fnt.nodes.new("ShaderNodeTexImage"); tr.image = img_rough
    fnt.links.new(tr.outputs["Color"], fbsdf.inputs["Roughness"])
    tn = fnt.nodes.new("ShaderNodeTexImage"); tn.image = img_normal
    nmap = fnt.nodes.new("ShaderNodeNormalMap"); nmap.inputs["Strength"].default_value = 1.0
    fnt.links.new(tn.outputs["Color"], nmap.inputs["Color"])
    fnt.links.new(nmap.outputs["Normal"], fbsdf.inputs["Normal"])

    obj.data.materials.clear()
    obj.data.materials.append(fmat)
    bpy.data.materials.remove(pmat, do_unlink=True)
    print(f"Baked 2K weathered Kaogong granite for {prefix}.", flush=True)

def setup_studio_and_render(folder, obj):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 24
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
        bg.inputs[1].default_value = 0.85

    for o in list(bpy.data.objects):
        if o.type in ('CAMERA', 'LIGHT'):
            bpy.data.objects.remove(o, do_unlink=True)

    bb = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    bmin = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
    bmax = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
    ctr = (bmin + bmax) * 0.5
    diag = (bmax - bmin).length

    def add_area(name, loc, energy, size):
        ld = bpy.data.lights.new(name=name, type='AREA')
        ld.energy = energy
        ld.size = size
        lo = bpy.data.objects.new(name, ld)
        scene.collection.objects.link(lo)
        lo.location = loc
        lo.rotation_euler = (ctr - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()

    add_area("Key", ctr + Vector((diag*1.1, -diag*1.2, diag*1.3)), 95 * (diag**2), diag)
    add_area("Fill", ctr + Vector((-diag*1.2, diag*1.0, diag*0.8)), 45 * (diag**2), diag*1.4)
    add_area("Under", ctr + Vector((diag*0.4, -diag*0.6, -diag*1.3)), 65 * (diag**2), diag*1.4)

    cd = bpy.data.cameras.new("Cam")
    cam = bpy.data.objects.new("Cam", cd)
    scene.collection.objects.link(cam)
    scene.camera = cam

    views = {
        "preview.png": ctr + Vector((diag*0.85, -diag*0.95, diag*0.68)),
        "top.png": ctr + Vector((0.0, -0.02, diag*1.25)),
        "below.png": ctr + Vector((diag*0.75, -diag*0.85, -diag*0.72)),
    }
    for fn, loc in views.items():
        cam.location = loc
        cam.rotation_euler = (ctr - loc).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(folder, fn)
        bpy.ops.render.render(write_still=True)

configs = [
    ("W02", "W02_ThroughSpout", "X", -0.76),
    ("W03", "W03_WheelTail", "Y", None),
    ("W07", "W07_CliffSpillway", "Y", -1.08),
]

for folder_name, obj_name, axis, drip_coord in configs:
    bk_blend = os.path.join(ROOT, "_backup_pre_gemini_polish", folder_name, f"{folder_name}.blend")
    out_blend = os.path.join(ROOT, folder_name, f"{folder_name}.blend")
    out_glb = os.path.join(ROOT, folder_name, f"{folder_name}.glb")

    bpy.ops.wm.open_mainfile(filepath=bk_blend)
    obj = bpy.data.objects[obj_name]
    rebuild_clean_uvs(obj)
    build_kaogong_granite_bake(obj, folder_name, channel_axis=axis, drip_x=drip_coord)

    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.ops.export_scene.gltf(filepath=out_glb, use_selection=True, export_format='GLB', export_materials='EXPORT', export_texcoords=True, export_normals=True)
    setup_studio_and_render(os.path.join(ROOT, folder_name), obj)

print("ALL W02/W03/W07 GRANITE POLISH DONE.", flush=True)
