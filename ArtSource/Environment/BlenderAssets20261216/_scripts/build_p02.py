import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from kaogong_common import (
    ROOT,
    reset_scene,
    new_mesh_obj,
    set_flat_or_smooth,
    add_beveled_box,
    build_dual_uvs,
    make_kaogong_stone_proc,
    make_kaogong_bronze_proc,
    bake_object_pbr,
    export_glb,
    render_studio,
)

OUT_DIR = os.path.join(ROOT, "P02")
TEX_DIR = os.path.join(OUT_DIR, "textures")


def add_swallowtail_tenon(bm, cx, cy, z_bot, z_top, length_x=0.205, waist_y=0.052, flare_y=0.092):
    """Build a watertight flush Mohist bow-tie / swallowtail bronze tenon."""
    hx = length_x * 0.5
    hw = waist_y * 0.5
    hf = flare_y * 0.5
    wx = hx * 0.26
    profile = [
        (-hx, -hf),
        (-wx, -hw),
        (wx, -hw),
        (hx, -hf),
        (hx, hf),
        (wx, hw),
        (-wx, hw),
        (-hx, hf),
    ]
    v_bot = [bm.verts.new((cx + px, cy + py, z_bot)) for px, py in profile]
    v_top = [bm.verts.new((cx + px, cy + py, z_top)) for px, py in profile]
    n = len(profile)
    # Bottom face (clockwise from above so normal points -Z)
    bm.faces.new(list(reversed(v_bot)))
    # Top face (counter-clockwise so normal points +Z)
    bm.faces.new(v_top)
    # Side quads
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v_bot[i], v_bot[j], v_top[j], v_top[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # Crisp subtle bevel on top perimeter edges
    top_edges = [
        e for e in bm.edges
        if all(abs(v.co.z - z_top) < 1e-4 for v in e.verts)
    ]
    bmesh.ops.bevel(
        bm,
        geom=top_edges,
        offset=0.0025,
        offset_type='OFFSET',
        segments=1,
        profile=0.5,
        affect='EDGES',
        clamp_overlap=True,
    )


def build_p02_main():
    reset_scene()
    os.makedirs(OUT_DIR, exist_ok=True)
    os.makedirs(TEX_DIR, exist_ok=True)

    # 1. P02_KerbEdge: rough-chiseled coping kerb along -X and -Y outer edges
    bm_kerb = bmesh.new()
    # Corner kerb block along -X (X: -1.000..-0.740, Y: -1.000..-0.600)
    # Slightly recessed top (0.1194) on the two blocks bridged by flush bronze tenon so tenon sits at exact 0.1200 without z-fighting
    kerb_blocks = [
        # (x0, x1, y0, y1, z_top, bev)
        (-1.000, -0.740, -1.000, -0.602, 0.1194, 0.009),  # Corner block
        (-1.000, -0.740, -0.596, -0.072, 0.1200, 0.009),  # -X block 2
        (-1.000, -0.740, -0.066,  0.464, 0.1196, 0.009),  # -X block 3
        (-1.000, -0.740,  0.470,  1.000, 0.1200, 0.009),  # -X block 4
        (-0.734, -0.160, -1.000, -0.740, 0.1194, 0.009),  # -Y block 1 (bridges corner tenon)
        (-0.154,  0.422, -1.000, -0.740, 0.1200, 0.009),  # -Y block 2
        ( 0.428,  1.000, -1.000, -0.740, 0.1197, 0.009),  # -Y block 3
    ]
    for x0, x1, y0, y1, zt, bev in kerb_blocks:
        cx = (x0 + x1) * 0.5
        cy = (y0 + y1) * 0.5
        sx = x1 - x0
        sy = y1 - y0
        add_beveled_box(bm_kerb, (cx, cy, zt * 0.5), (sx, sy, zt), bevel_width=bev, segments=1)
    obj_kerb = new_mesh_obj("P02_KerbEdge", bm_kerb)
    set_flat_or_smooth(obj_kerb, smooth=False)

    # 2. P02_Flagstones: non-overlapping solid dusty mortar bedding + staggered grey-green flagstones
    bm_flags = bmesh.new()
    # Inner solid mortar bed strictly inside the flagstone zone (X: -0.739..+1.000, Y: -0.739..+1.000, Z: 0.000..0.1135)
    # -> ZERO coplanar bottom overlap with P02_KerbEdge at Z=0!
    add_beveled_box(bm_flags, (0.1305, 0.1305, 0.05675), (1.739, 1.739, 0.1135), bevel_width=0.002, segments=1)
    # Narrow mortar fillets filling the kerb seams (strictly Z in [0.008, 0.1135] so they never touch Z=0 bottom!)
    for y_seam in (-0.599, -0.069, 0.467):
        add_beveled_box(bm_flags, (-0.870, y_seam, 0.06075), (0.254, 0.010, 0.1055), bevel_width=0.001, segments=1)
    for x_seam in (-0.737, -0.157, 0.425):
        add_beveled_box(bm_flags, (x_seam, -0.870, 0.06075), (0.010, 0.254, 0.1055), bevel_width=0.001, segments=1)
    # Flush stone mortar seat right under the corner bronze tenon so no bright seam peeks beneath its waist
    add_beveled_box(bm_flags, (-0.737, -0.870, 0.1110), (0.014, 0.088, 0.014), bevel_width=0.001, segments=1)

    # 3 staggered courses of large grey-green flagstones (X: -0.734..+1.000, Y: -0.734..+1.000)
    flag_slabs = [
        # Row 0 (Y: -0.734..-0.164)
        (-0.734,  0.078, -0.734, -0.164, 0.1196),
        ( 0.085,  1.000, -0.734, -0.164, 0.1192),
        # Row 1 (Y: -0.157..+0.418) - staggered joints
        (-0.734, -0.184, -0.157,  0.418, 0.1198),
        (-0.177,  0.514, -0.157,  0.418, 0.1193),
        ( 0.521,  1.000, -0.157,  0.418, 0.1197),
        # Row 2 (Y: +0.425..+1.000) - staggered joints
        (-0.734,  0.194,  0.425,  1.000, 0.1194),
        ( 0.201,  1.000,  0.425,  1.000, 0.1199),
    ]
    for x0, x1, y0, y1, zt in flag_slabs:
        cx = (x0 + x1) * 0.5
        cy = (y0 + y1) * 0.5
        sx = x1 - x0
        sy = y1 - y0
        z_bot = 0.098
        sz = zt - z_bot
        add_beveled_box(bm_flags, (cx, cy, z_bot + sz * 0.5), (sx, sy, sz), bevel_width=0.005, segments=1)
    obj_flags = new_mesh_obj("P02_Flagstones", bm_flags)
    set_flat_or_smooth(obj_flags, smooth=False)

    # 3. P02_CornerBronzeTenon: single flush aged-bronze swallowtail tenon bridging corner kerb joint
    bm_tenon = bmesh.new()
    add_swallowtail_tenon(
        bm_tenon,
        cx=-0.737,
        cy=-0.870,
        z_bot=0.104,
        z_top=0.1200,
        length_x=0.206,
        waist_y=0.052,
        flare_y=0.092,
    )
    obj_tenon = new_mesh_obj("P02_CornerBronzeTenon", bm_tenon)
    set_flat_or_smooth(obj_tenon, smooth=False)

    objs = [obj_kerb, obj_flags, obj_tenon]
    for o in objs:
        build_dual_uvs(o, angle_deg=55.0, island_margin=0.018)

    # Procedural materials & 2K Cycles PBR baking
    mat_kerb = make_kaogong_stone_proc(
        "P02_Kerb_Proc",
        color_dark=(0.078, 0.092, 0.086, 1.0),
        color_light=(0.152, 0.164, 0.150, 1.0),
        rough_smooth=0.78,
        rough_rough=0.92,
        dust_z_thresh=None,
        bump_scale=1.35,
        parallel_groove_axis='X',
        parallel_groove_freq=28.0,
        parallel_groove_strength=0.14,
    )
    bake_object_pbr(obj_kerb, mat_kerb, TEX_DIR, "P02_KerbEdge", metallic_val=0.0, albedo_res=2048, normal_res=2048, rough_res=1024)

    mat_flags = make_kaogong_stone_proc(
        "P02_Flags_Proc",
        color_dark=(0.082, 0.102, 0.091, 1.0),
        color_light=(0.158, 0.175, 0.156, 1.0),
        rough_smooth=0.48,   # Foot-worn satin center
        rough_rough=0.76,
        dust_color=(0.175, 0.168, 0.148, 1.0),
        dust_z_thresh=0.1145,  # Dusty mortar seams
        bump_scale=0.95,
    )
    bake_object_pbr(obj_flags, mat_flags, TEX_DIR, "P02_Flagstones", metallic_val=0.0, albedo_res=2048, normal_res=2048, rough_res=1024)

    mat_bronze = make_kaogong_bronze_proc("P02_Bronze_Proc", dark_patina=True)
    bake_object_pbr(obj_tenon, mat_bronze, TEX_DIR, "P02_CornerBronzeTenon", metallic_val=0.85, albedo_res=1024, normal_res=1024, rough_res=512)

    # Save blend & export GLB
    blend_path = os.path.join(OUT_DIR, "P02.blend")
    glb_path = os.path.join(OUT_DIR, "P02.glb")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    export_glb(objs, glb_path)

    # Render preview / top / below (framed with comfortable margin around full 2x2m square)
    ctr = Vector((0.0, 0.0, 0.06))
    views = {
        "preview.png": (Vector((-2.15, -2.25, 1.55)), Vector((-0.02, -0.02, 0.06))),
        "top.png": (Vector((0.0, -0.01, 3.85)), ctr),
        "below.png": (Vector((2.10, -2.20, -1.60)), ctr),
    }
    render_studio(OUT_DIR, objs, views_spec=views, samples=28)


def bake_p02_seamless_plain_tile():
    """Bake 100% seamless 2048x2048 plain grey-green flagstone PBR maps for Unity deck tiling."""
    reset_scene()
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
    scene.cycles.use_denoising = False

    # Build a 2.0 x 2.0 m periodic flagstone pattern tiled across a 3x3 super-grid
    # so edge bevels and procedural stone texture wrap seamlessly across [-1, 1] x [-1, 1].
    bm_hi = bmesh.new()
    # Solid mortar bedding plane beneath the 3x3 area
    add_beveled_box(bm_hi, (0.0, 0.0, 0.050), (6.4, 6.4, 0.100), bevel_width=0.0, segments=1)

    # 4 staggered ashlar courses inside 2.0 x 2.0 m period (seam = 0.008 m)
    seam = 0.008
    courses = [
        # (y0, y1, [(x0, x1, z_off), ...]) in [0, 2] space
        (0.000, 0.500, [(0.000, 0.960, 0.0000), (0.960, 2.000, -0.0004)]),
        (0.500, 1.000, [(0.000, 0.440, -0.0003), (0.440, 1.380, 0.0002), (1.380, 2.000, -0.0002)]),
        (1.000, 1.500, [(0.000, 0.780, 0.0001), (0.780, 1.620, -0.0004), (1.620, 2.000, 0.0000)]),
        (1.500, 2.000, [(0.000, 0.280, -0.0002), (0.280, 1.180, 0.0002), (1.180, 2.000, -0.0003)]),
    ]
    # Note: slabs crossing x=0/2 seam in row1/row2/row3 must remain continuous if split;
    # here every course starts at x=0.000 and ends at x=2.000 so x=0/2 has an intentional staggered joint
    # EXCEPT where we offset courses so joints don't line up vertically at x=0!
    # Wait: to avoid a continuous vertical seam line at x=0, shift alternating rows by half a stone
    # and wrap them cleanly across the 3x3 periodic grid!
    courses_wrapped = [
        (0.000, 0.500, 0.00, [0.96, 1.04]),
        (0.500, 1.000, 0.48, [0.88, 1.12]),
        (1.000, 1.500, 0.18, [0.72, 0.64, 0.64]),
        (1.500, 2.000, 0.74, [0.94, 1.06]),
    ]
    for oy in (-2.0, 0.0, 2.0):
        for ox in (-2.0, 0.0, 2.0):
            for ci, (ry0, ry1, x_shift, widths) in enumerate(courses_wrapped):
                x_cur = x_shift
                for wi, w in enumerate(widths):
                    x0 = ox + x_cur - 1.0 + seam * 0.5
                    x1 = ox + x_cur + w - 1.0 - seam * 0.5
                    y0 = oy + ry0 - 1.0 + seam * 0.5
                    y1 = oy + ry1 - 1.0 - seam * 0.5
                    # Skip stones completely outside [-1.3, 1.3] to keep bake fast
                    if x1 < -1.35 or x0 > 1.35 or y1 < -1.35 or y0 > 1.35:
                        x_cur += w
                        continue
                    zt = 0.1065 + (((ci * 7 + wi * 13) % 5) - 2) * 0.00025
                    sz = zt - 0.090
                    add_beveled_box(
                        bm_hi,
                        ((x0 + x1) * 0.5, (y0 + y1) * 0.5, 0.090 + sz * 0.5),
                        (x1 - x0, y1 - y0, sz),
                        bevel_width=0.0045,
                        segments=1,
                    )
                    x_cur += w

    obj_hi = new_mesh_obj("P02_PlainHi", bm_hi)
    set_flat_or_smooth(obj_hi, smooth=False)

    # Periodic 2D trigonometric-domain procedural stone material so BaseColor/Normal/Roughness are 100% tileable in X & Y!
    pmat = bpy.data.materials.new("P02_PlainTile_Proc")
    pmat.use_nodes = True
    nt = pmat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Metallic"].default_value = 0.0
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    geom = nt.nodes.new("ShaderNodeNewGeometry")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

    # Map periodic (x, y) in period 2.0 m to 4D torus coordinates (cos(pi*x), sin(pi*x), cos(pi*y), sin(pi*y))
    # -> 4D Noise evaluated on a 2-torus is 100% mathematically seamless across X = ±1 and Y = ±1!
    def trig_pair(sock, freq):
        mul = nt.nodes.new("ShaderNodeMath")
        mul.operation = 'MULTIPLY'
        mul.inputs[1].default_value = math.pi * freq
        nt.links.new(sock, mul.inputs[0])
        c = nt.nodes.new("ShaderNodeMath")
        c.operation = 'COSINE'
        nt.links.new(mul.outputs["Value"], c.inputs[0])
        s = nt.nodes.new("ShaderNodeMath")
        s.operation = 'SINE'
        nt.links.new(mul.outputs["Value"], s.inputs[0])
        return c.outputs["Value"], s.outputs["Value"]

    cx, sx = trig_pair(sep.outputs["X"], 1.0)
    cy, sy = trig_pair(sep.outputs["Y"], 1.0)

    comb_v = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(cx, comb_v.inputs["X"])
    nt.links.new(sx, comb_v.inputs["Y"])
    nt.links.new(cy, comb_v.inputs["Z"])

    n_macro = nt.nodes.new("ShaderNodeTexNoise")
    n_macro.noise_dimensions = '4D'
    n_macro.inputs["Scale"].default_value = 1.65
    n_macro.inputs["Detail"].default_value = 8.0
    n_macro.inputs["Roughness"].default_value = 0.68
    nt.links.new(comb_v.outputs["Vector"], n_macro.inputs["Vector"])
    nt.links.new(sy, n_macro.inputs["W"])

    n_mid = nt.nodes.new("ShaderNodeTexNoise")
    n_mid.noise_dimensions = '4D'
    n_mid.inputs["Scale"].default_value = 7.5
    n_mid.inputs["Detail"].default_value = 8.0
    n_mid.inputs["Roughness"].default_value = 0.72
    nt.links.new(comb_v.outputs["Vector"], n_mid.inputs["Vector"])
    nt.links.new(sy, n_mid.inputs["W"])

    n_fine = nt.nodes.new("ShaderNodeTexNoise")
    n_fine.noise_dimensions = '4D'
    n_fine.inputs["Scale"].default_value = 24.0
    n_fine.inputs["Detail"].default_value = 10.0
    n_fine.inputs["Roughness"].default_value = 0.78
    nt.links.new(comb_v.outputs["Vector"], n_fine.inputs["Vector"])
    nt.links.new(sy, n_fine.inputs["W"])

    ramp_stone = nt.nodes.new("ShaderNodeValToRGB")
    ramp_stone.color_ramp.elements[0].position = 0.28
    ramp_stone.color_ramp.elements[0].color = (0.082, 0.102, 0.091, 1.0)
    ramp_stone.color_ramp.elements[1].position = 0.74
    ramp_stone.color_ramp.elements[1].color = (0.156, 0.173, 0.155, 1.0)
    nt.links.new(n_macro.outputs["Fac"], ramp_stone.inputs["Fac"])

    mix_mid = nt.nodes.new("ShaderNodeMix")
    mix_mid.data_type = 'RGBA'
    mix_mid.blend_type = 'OVERLAY'
    mix_mid.inputs["Factor"].default_value = 0.24
    nt.links.new(ramp_stone.outputs["Color"], mix_mid.inputs[6])
    nt.links.new(n_mid.outputs["Color"], mix_mid.inputs[7])

    # Dusty mortar joints where Z <= 0.1015
    dust_ramp = nt.nodes.new("ShaderNodeMapRange")
    dust_ramp.clamp = True
    dust_ramp.inputs["From Min"].default_value = 0.0998
    dust_ramp.inputs["From Max"].default_value = 0.1028
    dust_ramp.inputs["To Min"].default_value = 1.0
    dust_ramp.inputs["To Max"].default_value = 0.0
    nt.links.new(sep.outputs["Z"], dust_ramp.inputs["Value"])

    mix_dust = nt.nodes.new("ShaderNodeMix")
    mix_dust.data_type = 'RGBA'
    mix_dust.blend_type = 'MIX'
    nt.links.new(dust_ramp.outputs["Result"], mix_dust.inputs["Factor"])
    nt.links.new(mix_mid.outputs[2], mix_dust.inputs[6])
    mix_dust.inputs[7].default_value = (0.175, 0.168, 0.148, 1.0)
    nt.links.new(mix_dust.outputs[2], bsdf.inputs["Base Color"])

    ramp_r = nt.nodes.new("ShaderNodeValToRGB")
    ramp_r.color_ramp.elements[0].position = 0.25
    ramp_r.color_ramp.elements[0].color = (0.48, 0.48, 0.48, 1.0)
    ramp_r.color_ramp.elements[1].position = 0.78
    ramp_r.color_ramp.elements[1].color = (0.76, 0.76, 0.76, 1.0)
    nt.links.new(n_macro.outputs["Fac"], ramp_r.inputs["Fac"])

    mix_dr = nt.nodes.new("ShaderNodeMix")
    mix_dr.data_type = 'RGBA'
    mix_dr.blend_type = 'MIX'
    nt.links.new(dust_ramp.outputs["Result"], mix_dr.inputs["Factor"])
    nt.links.new(ramp_r.outputs["Color"], mix_dr.inputs[6])
    mix_dr.inputs[7].default_value = (0.95, 0.95, 0.95, 1.0)
    nt.links.new(mix_dr.outputs[2], bsdf.inputs["Roughness"])

    b_f = nt.nodes.new("ShaderNodeBump")
    b_f.inputs["Strength"].default_value = 0.20
    b_f.inputs["Distance"].default_value = 0.005
    nt.links.new(n_fine.outputs["Fac"], b_f.inputs["Height"])

    b_m = nt.nodes.new("ShaderNodeBump")
    b_m.inputs["Strength"].default_value = 0.22
    b_m.inputs["Distance"].default_value = 0.010
    nt.links.new(n_mid.outputs["Fac"], b_m.inputs["Height"])
    nt.links.new(b_f.outputs["Normal"], b_m.inputs["Normal"])
    nt.links.new(b_m.outputs["Normal"], bsdf.inputs["Normal"])

    obj_hi.data.materials.append(pmat)

    # Low-poly target plane at Z = 0.107 covering exact [-1, 1] x [-1, 1] with exact [0,1]x[0,1] UVs
    bm_lo = bmesh.new()
    v0 = bm_lo.verts.new((-1.0, -1.0, 0.107))
    v1 = bm_lo.verts.new(( 1.0, -1.0, 0.107))
    v2 = bm_lo.verts.new(( 1.0,  1.0, 0.107))
    v3 = bm_lo.verts.new((-1.0,  1.0, 0.107))
    f = bm_lo.faces.new((v0, v1, v2, v3))
    uv_lay = bm_lo.loops.layers.uv.new("UVMap")
    uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    for loop, uv in zip(f.loops, uvs):
        loop[uv_lay].uv = uv
    obj_lo = new_mesh_obj("P02_PlainTarget", bm_lo)
    obj_lo.data.uv_layers.active_index = 0
    obj_lo.data.uv_layers[0].active = True
    obj_lo.data.uv_layers[0].active_render = True

    tmat = bpy.data.materials.new("P02_TargetMat")
    tmat.use_nodes = True
    tnt = tmat.node_tree
    t_img = tnt.nodes.new("ShaderNodeTexImage")
    tnt.nodes.active = t_img
    obj_lo.data.materials.append(tmat)

    img_bc = bpy.data.images.new("P02_PlainTile_2048_BaseColor.png", width=2048, height=2048)
    img_bc.colorspace_settings.name = 'sRGB'
    img_nm = bpy.data.images.new("P02_PlainTile_2048_Normal.png", width=2048, height=2048)
    img_nm.colorspace_settings.name = 'Non-Color'
    img_rg = bpy.data.images.new("P02_PlainTile_2048_Roughness.png", width=2048, height=2048)
    img_rg.colorspace_settings.name = 'Non-Color'

    bpy.ops.object.select_all(action='DESELECT')
    obj_hi.select_set(True)
    obj_lo.select_set(True)
    bpy.context.view_layer.objects.active = obj_lo

    scene.render.bake.use_selected_to_active = True
    scene.render.bake.cage_extrusion = 0.06
    scene.render.bake.max_ray_distance = 0.12
    scene.render.bake.margin = 0
    scene.render.bake.normal_space = 'TANGENT'

    t_img.image = img_nm
    bpy.ops.object.bake(type='NORMAL')
    img_nm.filepath_raw = os.path.join(OUT_DIR, "P02_PlainTile_2048_Normal.png")
    img_nm.file_format = 'PNG'
    img_nm.save()

    t_img.image = img_rg
    bpy.ops.object.bake(type='ROUGHNESS')
    img_rg.filepath_raw = os.path.join(OUT_DIR, "P02_PlainTile_2048_Roughness.png")
    img_rg.file_format = 'PNG'
    img_rg.save()

    # Bake BaseColor via EMIT on source high-poly
    emit = nt.nodes.new("ShaderNodeEmission")
    nt.links.new(mix_dust.outputs[2], emit.inputs["Color"])
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
    t_img.image = img_bc
    bpy.ops.object.bake(type='EMIT')
    img_bc.filepath_raw = os.path.join(OUT_DIR, "P02_PlainTile_2048_BaseColor.png")
    img_bc.file_format = 'PNG'
    img_bc.save()
    print("[Baked] Seamless P02_PlainTile_2048_{BaseColor,Normal,Roughness}.png", flush=True)


if __name__ == "__main__":
    build_p02_main()
    if "--skip-plain" not in sys.argv:
        bake_p02_seamless_plain_tile()
    print("P02 BUILD COMPLETE.", flush=True)
