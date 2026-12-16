import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\BlenderAssets20261216"


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0


def new_mesh_obj(name, bm, collection=None):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # Remove any degenerate zero-area faces
    deg = [f for f in bm.faces if f.calc_area() < 1e-8]
    if deg:
        bmesh.ops.delete(bm, geom=deg, context='FACES')
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.update()
    obj = bpy.data.objects.new(name, me)
    if collection is None:
        bpy.context.scene.collection.objects.link(obj)
    else:
        collection.objects.link(obj)
    return obj


def set_flat_or_smooth(obj, smooth=False, angle_deg=None):
    me = obj.data
    if angle_deg is not None:
        # Smooth faces whose adjacent angles are smaller than angle_deg;
        # mark sharp edges and split normals cleanly only for curved surfaces.
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        bm.edges.ensure_lookup_table()
        thresh = math.radians(angle_deg)
        for f in bm.faces:
            # Mark smooth if any incident edge has gentle angle < thresh
            gentle = False
            for e in f.edges:
                if len(e.link_faces) == 2:
                    ang = e.calc_face_angle(0.0)
                    if 1e-4 < ang < thresh:
                        gentle = True
                        break
            f.smooth = gentle
        bm.to_mesh(me)
        bm.free()
    else:
        me.polygons.foreach_set('use_smooth', [bool(smooth)] * len(me.polygons))
    me.update()


def add_beveled_box(bm, center, size, bevel_width=0.005, segments=1, rot_euler=None):
    sx, sy, sz = size
    mat = Matrix.Translation(Vector(center))
    if rot_euler is not None:
        mat = mat @ rot_euler.to_matrix().to_4x4()
    mat = mat @ Matrix.Diagonal((sx, sy, sz, 1.0))
    ret = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = ret["verts"]
    edges = list({e for v in verts for e in v.link_edges})
    if bevel_width > 0.0:
        max_b = min(sx, sy, sz) * 0.42
        bw = min(bevel_width, max_b)
        bmesh.ops.bevel(
            bm,
            geom=edges,
            offset=bw,
            offset_type='OFFSET',
            segments=segments,
            profile=0.5,
            affect='EDGES',
            clamp_overlap=True,
        )
    return verts


def add_cylinder(bm, center, radius1, radius2, depth, segments=20, axis='Z', bevel_caps=0.0):
    if axis == 'X':
        rot = Matrix.Rotation(math.radians(90.0), 4, 'Y')
    elif axis == 'Y':
        rot = Matrix.Rotation(math.radians(90.0), 4, 'X')
    else:
        rot = Matrix.Identity(4)
    mat = Matrix.Translation(Vector(center)) @ rot
    ret = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=radius1,
        radius2=radius2,
        depth=depth,
        matrix=mat,
    )
    verts = ret["verts"]
    if bevel_caps > 0.0:
        cap_edges = [
            e for v in verts for e in v.link_edges
            if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(60.0)
        ]
        cap_edges = list(set(cap_edges))
        if cap_edges:
            bmesh.ops.bevel(
                bm,
                geom=cap_edges,
                offset=bevel_caps,
                offset_type='OFFSET',
                segments=1,
                profile=0.5,
                affect='EDGES',
                clamp_overlap=True,
            )
    return verts


def _count_zero_area_uv(me, uv_idx=0, eps=1e-8):
    uv_data = me.uv_layers[uv_idx].data
    bad = 0
    for poly in me.polygons:
        pts = [uv_data[li].uv for li in poly.loop_indices]
        area = 0.0
        for i in range(1, len(pts) - 1):
            a = pts[i] - pts[0]
            b = pts[i + 1] - pts[0]
            area += 0.5 * abs(a.x * b.y - a.y * b.x)
        if area < eps:
            bad += 1
    return bad


def build_dual_uvs(obj, angle_deg=55.0, island_margin=0.012):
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

    # Smart UV Project cleanly; if any face still collapses, tighten angle_limit slightly.
    for deg, marg in ((angle_deg, island_margin), (38.0, 0.008), (20.0, 0.005)):
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(
            angle_limit=math.radians(deg),
            island_margin=marg,
            scale_to_bounds=True,
        )
        bpy.ops.object.mode_set(mode='OBJECT')
        if _count_zero_area_uv(me, 0) == 0:
            break

    # Affine-inset UV0 strictly into [0.004, 0.996] (NEVER clamp, which squashes border islands!)
    uv0 = me.uv_layers[0].data
    if len(uv0) > 0:
        u_min = min(d.uv.x for d in uv0)
        u_max = max(d.uv.x for d in uv0)
        v_min = min(d.uv.y for d in uv0)
        v_max = max(d.uv.y for d in uv0)
        du = max(1e-6, u_max - u_min)
        dv = max(1e-6, v_max - v_min)
        for d in uv0:
            d.uv.x = 0.004 + ((d.uv.x - u_min) / du) * 0.992
            d.uv.y = 0.004 + ((d.uv.y - v_min) / dv) * 0.992

    me.uv_layers.new(name="UVMap_Lightmap")
    uv1 = me.uv_layers[1].data
    for i in range(len(uv0)):
        uv1[i].uv = uv0[i].uv

    me.uv_layers.active_index = 0
    me.uv_layers[0].active = True
    me.uv_layers[0].active_render = True


# ---------------------------------------------------------------------------
# Procedural Kaogong Materials (calibrated to HunyuanRepairs20261216 palette)
# ---------------------------------------------------------------------------

def make_kaogong_stone_proc(
    name,
    color_dark=(0.082, 0.098, 0.090, 1.0),
    color_light=(0.158, 0.172, 0.156, 1.0),
    rough_smooth=0.52,
    rough_rough=0.88,
    dust_color=(0.185, 0.178, 0.160, 1.0),
    dust_z_thresh=None,
    bump_scale=1.0,
    vein_strength=0.0,
    parallel_groove_axis=None,
    parallel_groove_freq=35.0,
    parallel_groove_strength=0.0,
):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Metallic"].default_value = 0.0
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    geom = nt.nodes.new("ShaderNodeNewGeometry")
    sep_obj = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep_obj.inputs["Vector"])
    sep_n = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Normal"], sep_n.inputs["Vector"])

    n_macro = nt.nodes.new("ShaderNodeTexNoise")
    n_macro.inputs["Scale"].default_value = 2.6
    n_macro.inputs["Detail"].default_value = 8.0
    n_macro.inputs["Roughness"].default_value = 0.68
    nt.links.new(tc.outputs["Object"], n_macro.inputs["Vector"])

    n_mid = nt.nodes.new("ShaderNodeTexNoise")
    n_mid.inputs["Scale"].default_value = 16.0
    n_mid.inputs["Detail"].default_value = 8.0
    n_mid.inputs["Roughness"].default_value = 0.72
    nt.links.new(tc.outputs["Object"], n_mid.inputs["Vector"])

    n_fine = nt.nodes.new("ShaderNodeTexNoise")
    n_fine.inputs["Scale"].default_value = 48.0
    n_fine.inputs["Detail"].default_value = 10.0
    n_fine.inputs["Roughness"].default_value = 0.78
    nt.links.new(tc.outputs["Object"], n_fine.inputs["Vector"])

    # Organic mineral veins
    mix_warp = nt.nodes.new("ShaderNodeMix")
    mix_warp.data_type = 'VECTOR'
    mix_warp.inputs["Factor"].default_value = 0.07
    nt.links.new(tc.outputs["Object"], mix_warp.inputs[4])
    nt.links.new(n_macro.outputs["Color"], mix_warp.inputs[5])

    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.feature = 'DISTANCE_TO_EDGE'
    vor.inputs["Scale"].default_value = 4.0
    nt.links.new(mix_warp.outputs[1], vor.inputs["Vector"])

    ramp_base = nt.nodes.new("ShaderNodeValToRGB")
    ramp_base.color_ramp.elements[0].position = 0.28
    ramp_base.color_ramp.elements[0].color = color_dark
    ramp_base.color_ramp.elements[1].position = 0.74
    ramp_base.color_ramp.elements[1].color = color_light
    nt.links.new(n_macro.outputs["Fac"], ramp_base.inputs["Fac"])

    mix_mid = nt.nodes.new("ShaderNodeMix")
    mix_mid.data_type = 'RGBA'
    mix_mid.blend_type = 'OVERLAY'
    mix_mid.inputs["Factor"].default_value = 0.26
    nt.links.new(ramp_base.outputs["Color"], mix_mid.inputs[6])
    nt.links.new(n_mid.outputs["Color"], mix_mid.inputs[7])

    ramp_vein = nt.nodes.new("ShaderNodeValToRGB")
    ramp_vein.color_ramp.elements[0].position = 0.010
    ramp_vein.color_ramp.elements[0].color = (0.64, 0.66, 0.63, 1.0)
    ramp_vein.color_ramp.elements[1].position = 0.065
    ramp_vein.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(vor.outputs["Distance"], ramp_vein.inputs["Fac"])

    mix_vein = nt.nodes.new("ShaderNodeMix")
    mix_vein.data_type = 'RGBA'
    mix_vein.blend_type = 'MULTIPLY'
    mix_vein.inputs["Factor"].default_value = float(vein_strength)
    nt.links.new(mix_mid.outputs[2], mix_vein.inputs[6])
    nt.links.new(ramp_vein.outputs["Color"], mix_vein.inputs[7])

    # Crevice darkening / edge wear via Pointiness
    ramp_pt = nt.nodes.new("ShaderNodeValToRGB")
    ramp_pt.color_ramp.elements[0].position = 0.45
    ramp_pt.color_ramp.elements[0].color = (0.68, 0.70, 0.67, 1.0)
    ramp_pt.color_ramp.elements[1].position = 0.56
    ramp_pt.color_ramp.elements[1].color = (1.14, 1.14, 1.10, 1.0)
    nt.links.new(geom.outputs["Pointiness"], ramp_pt.inputs["Fac"])

    mix_pt = nt.nodes.new("ShaderNodeMix")
    mix_pt.data_type = 'RGBA'
    mix_pt.blend_type = 'MULTIPLY'
    mix_pt.inputs["Factor"].default_value = 0.55
    nt.links.new(mix_vein.outputs[2], mix_pt.inputs[6])
    nt.links.new(ramp_pt.outputs["Color"], mix_pt.inputs[7])

    final_col = mix_pt.outputs[2]
    # Roughness base
    ramp_r = nt.nodes.new("ShaderNodeValToRGB")
    ramp_r.color_ramp.elements[0].position = 0.25
    ramp_r.color_ramp.elements[0].color = (rough_smooth, rough_smooth, rough_smooth, 1.0)
    ramp_r.color_ramp.elements[1].position = 0.78
    ramp_r.color_ramp.elements[1].color = (rough_rough, rough_rough, rough_rough, 1.0)
    nt.links.new(n_macro.outputs["Fac"], ramp_r.inputs["Fac"])
    final_rough = ramp_r.outputs["Color"]

    # Optional dusty mortar bed below dust_z_thresh (for recessed joints in P02/P04)
    if dust_z_thresh is not None:
        dust_ramp = nt.nodes.new("ShaderNodeMapRange")
        dust_ramp.clamp = True
        dust_ramp.inputs["From Min"].default_value = dust_z_thresh - 0.004
        dust_ramp.inputs["From Max"].default_value = dust_z_thresh + 0.002
        dust_ramp.inputs["To Min"].default_value = 1.0
        dust_ramp.inputs["To Max"].default_value = 0.0
        nt.links.new(sep_obj.outputs["Z"], dust_ramp.inputs["Value"])

        # Only apply dust to upward-facing recessed joints (not underside)
        is_up = nt.nodes.new("ShaderNodeMath")
        is_up.operation = 'GREATER_THAN'
        is_up.inputs[1].default_value = 0.25
        nt.links.new(sep_n.outputs["Z"], is_up.inputs[0])

        dust_mask = nt.nodes.new("ShaderNodeMath")
        dust_mask.operation = 'MULTIPLY'
        nt.links.new(dust_ramp.outputs["Result"], dust_mask.inputs[0])
        nt.links.new(is_up.outputs["Value"], dust_mask.inputs[1])

        mix_dust = nt.nodes.new("ShaderNodeMix")
        mix_dust.data_type = 'RGBA'
        mix_dust.blend_type = 'MIX'
        nt.links.new(dust_mask.outputs["Value"], mix_dust.inputs["Factor"])
        nt.links.new(final_col, mix_dust.inputs[6])
        mix_dust.inputs[7].default_value = dust_color
        final_col = mix_dust.outputs[2]

        mix_dr = nt.nodes.new("ShaderNodeMix")
        mix_dr.data_type = 'RGBA'
        mix_dr.blend_type = 'MIX'
        nt.links.new(dust_mask.outputs["Value"], mix_dr.inputs["Factor"])
        nt.links.new(final_rough, mix_dr.inputs[6])
        mix_dr.inputs[7].default_value = (0.95, 0.95, 0.95, 1.0)
        final_rough = mix_dr.outputs[2]

    nt.links.new(final_col, bsdf.inputs["Base Color"])
    nt.links.new(final_rough, bsdf.inputs["Roughness"])

    # Bump chain
    b_f = nt.nodes.new("ShaderNodeBump")
    b_f.inputs["Strength"].default_value = 0.22 * bump_scale
    b_f.inputs["Distance"].default_value = 0.006
    nt.links.new(n_fine.outputs["Fac"], b_f.inputs["Height"])

    b_m = nt.nodes.new("ShaderNodeBump")
    b_m.inputs["Strength"].default_value = 0.26 * bump_scale
    b_m.inputs["Distance"].default_value = 0.012
    nt.links.new(n_mid.outputs["Fac"], b_m.inputs["Height"])
    nt.links.new(b_f.outputs["Normal"], b_m.inputs["Normal"])

    b_v = nt.nodes.new("ShaderNodeBump")
    b_v.inputs["Strength"].default_value = 0.16 * bump_scale * (1.0 if vein_strength > 0.01 else 0.0)
    b_v.inputs["Distance"].default_value = 0.012
    nt.links.new(ramp_vein.outputs["Color"], b_v.inputs["Height"])
    nt.links.new(b_m.outputs["Normal"], b_v.inputs["Normal"])

    last_n = b_v.outputs["Normal"]
    if parallel_groove_axis is not None and parallel_groove_strength > 0.0:
        wave = nt.nodes.new("ShaderNodeTexWave")
        wave.wave_type = 'BANDS'
        wave.bands_direction = parallel_groove_axis
        wave.wave_profile = 'SAW'
        wave.inputs["Scale"].default_value = parallel_groove_freq
        wave.inputs["Distortion"].default_value = 1.2
        wave.inputs["Detail"].default_value = 3.0
        nt.links.new(tc.outputs["Object"], wave.inputs["Vector"])

        b_g = nt.nodes.new("ShaderNodeBump")
        b_g.inputs["Strength"].default_value = parallel_groove_strength
        b_g.inputs["Distance"].default_value = 0.004
        nt.links.new(wave.outputs["Fac"], b_g.inputs["Height"])
        nt.links.new(last_n, b_g.inputs["Normal"])
        last_n = b_g.outputs["Normal"]

    nt.links.new(last_n, bsdf.inputs["Normal"])
    return mat


def make_kaogong_bronze_proc(name, dark_patina=False):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Metallic"].default_value = 0.85
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    geom = nt.nodes.new("ShaderNodeNewGeometry")

    n_macro = nt.nodes.new("ShaderNodeTexNoise")
    n_macro.inputs["Scale"].default_value = 5.5
    n_macro.inputs["Detail"].default_value = 8.0
    n_macro.inputs["Roughness"].default_value = 0.65
    nt.links.new(tc.outputs["Object"], n_macro.inputs["Vector"])

    n_fine = nt.nodes.new("ShaderNodeTexNoise")
    n_fine.inputs["Scale"].default_value = 55.0
    n_fine.inputs["Detail"].default_value = 8.0
    n_fine.inputs["Roughness"].default_value = 0.72
    nt.links.new(tc.outputs["Object"], n_fine.inputs["Vector"])

    ramp_b = nt.nodes.new("ShaderNodeValToRGB")
    ramp_b.color_ramp.elements[0].position = 0.28
    ramp_b.color_ramp.elements[1].position = 0.75
    if dark_patina:
        ramp_b.color_ramp.elements[0].color = (0.105, 0.090, 0.062, 1.0)
        ramp_b.color_ramp.elements[1].color = (0.185, 0.158, 0.108, 1.0)
    else:
        ramp_b.color_ramp.elements[0].color = (0.135, 0.112, 0.074, 1.0)
        ramp_b.color_ramp.elements[1].color = (0.245, 0.205, 0.132, 1.0)
    nt.links.new(n_macro.outputs["Fac"], ramp_b.inputs["Fac"])

    # Subtle verdigris patina settled in recessed crevices (low Pointiness)
    ramp_pat = nt.nodes.new("ShaderNodeValToRGB")
    ramp_pat.color_ramp.elements[0].position = 0.43
    ramp_pat.color_ramp.elements[0].color = (0.55, 0.55, 0.55, 1.0)
    ramp_pat.color_ramp.elements[1].position = 0.50
    ramp_pat.color_ramp.elements[1].color = (0.0, 0.0, 0.0, 1.0)
    nt.links.new(geom.outputs["Pointiness"], ramp_pat.inputs["Fac"])

    mix_pat = nt.nodes.new("ShaderNodeMix")
    mix_pat.data_type = 'RGBA'
    mix_pat.blend_type = 'MIX'
    nt.links.new(ramp_pat.outputs["Color"], mix_pat.inputs["Factor"])
    nt.links.new(ramp_b.outputs["Color"], mix_pat.inputs[6])
    mix_pat.inputs[7].default_value = (0.072, 0.125, 0.102, 1.0)
    nt.links.new(mix_pat.outputs[2], bsdf.inputs["Base Color"])

    # Roughness: semi-burnished bronze 0.36..0.54, matte patina in recesses
    ramp_r = nt.nodes.new("ShaderNodeValToRGB")
    ramp_r.color_ramp.elements[0].position = 0.25
    ramp_r.color_ramp.elements[0].color = (0.38, 0.38, 0.38, 1.0)
    ramp_r.color_ramp.elements[1].position = 0.78
    ramp_r.color_ramp.elements[1].color = (0.56, 0.56, 0.56, 1.0)
    nt.links.new(n_macro.outputs["Fac"], ramp_r.inputs["Fac"])

    mix_pr = nt.nodes.new("ShaderNodeMix")
    mix_pr.data_type = 'RGBA'
    mix_pr.blend_type = 'MIX'
    nt.links.new(ramp_pat.outputs["Color"], mix_pr.inputs["Factor"])
    nt.links.new(ramp_r.outputs["Color"], mix_pr.inputs[6])
    mix_pr.inputs[7].default_value = (0.72, 0.72, 0.72, 1.0)
    nt.links.new(mix_pr.outputs[2], bsdf.inputs["Roughness"])

    b_f = nt.nodes.new("ShaderNodeBump")
    b_f.inputs["Strength"].default_value = 0.16
    b_f.inputs["Distance"].default_value = 0.004
    nt.links.new(n_fine.outputs["Fac"], b_f.inputs["Height"])

    b_m = nt.nodes.new("ShaderNodeBump")
    b_m.inputs["Strength"].default_value = 0.12
    b_m.inputs["Distance"].default_value = 0.008
    nt.links.new(n_macro.outputs["Fac"], b_m.inputs["Height"])
    nt.links.new(b_f.outputs["Normal"], b_m.inputs["Normal"])
    nt.links.new(b_m.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_kaogong_elm_proc(name, grain_axis='X'):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Metallic"].default_value = 0.0
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    geom = nt.nodes.new("ShaderNodeNewGeometry")

    mp = nt.nodes.new("ShaderNodeMapping")
    if grain_axis == 'X':
        mp.inputs["Scale"].default_value = (0.65, 9.0, 9.0)
    elif grain_axis == 'Y':
        mp.inputs["Scale"].default_value = (9.0, 0.65, 9.0)
    else:
        mp.inputs["Scale"].default_value = (9.0, 9.0, 0.65)
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])

    n_grain = nt.nodes.new("ShaderNodeTexNoise")
    n_grain.inputs["Scale"].default_value = 5.0
    n_grain.inputs["Detail"].default_value = 10.0
    n_grain.inputs["Roughness"].default_value = 0.72
    n_grain.inputs["Distortion"].default_value = 0.45
    nt.links.new(mp.outputs["Vector"], n_grain.inputs["Vector"])

    wave = nt.nodes.new("ShaderNodeTexWave")
    wave.wave_type = 'RINGS'
    wave.rings_direction = grain_axis
    wave.inputs["Scale"].default_value = 4.5
    wave.inputs["Distortion"].default_value = 4.8
    wave.inputs["Detail"].default_value = 6.0
    nt.links.new(mp.outputs["Vector"], wave.inputs["Vector"])

    mix_gw = nt.nodes.new("ShaderNodeMix")
    mix_gw.data_type = 'FLOAT'
    mix_gw.inputs["Factor"].default_value = 0.45
    nt.links.new(n_grain.outputs["Fac"], mix_gw.inputs[2])
    nt.links.new(wave.outputs["Fac"], mix_gw.inputs[3])

    ramp_elm = nt.nodes.new("ShaderNodeValToRGB")
    ramp_elm.color_ramp.elements[0].position = 0.22
    ramp_elm.color_ramp.elements[0].color = (0.048, 0.032, 0.022, 1.0)
    ramp_elm.color_ramp.elements[1].position = 0.78
    ramp_elm.color_ramp.elements[1].color = (0.128, 0.088, 0.058, 1.0)
    nt.links.new(mix_gw.outputs[0], ramp_elm.inputs["Fac"])

    ramp_pt = nt.nodes.new("ShaderNodeValToRGB")
    ramp_pt.color_ramp.elements[0].position = 0.45
    ramp_pt.color_ramp.elements[0].color = (0.65, 0.62, 0.60, 1.0)
    ramp_pt.color_ramp.elements[1].position = 0.56
    ramp_pt.color_ramp.elements[1].color = (1.16, 1.12, 1.06, 1.0)
    nt.links.new(geom.outputs["Pointiness"], ramp_pt.inputs["Fac"])

    mix_pt = nt.nodes.new("ShaderNodeMix")
    mix_pt.data_type = 'RGBA'
    mix_pt.blend_type = 'MULTIPLY'
    mix_pt.inputs["Factor"].default_value = 0.55
    nt.links.new(ramp_elm.outputs["Color"], mix_pt.inputs[6])
    nt.links.new(ramp_pt.outputs["Color"], mix_pt.inputs[7])
    nt.links.new(mix_pt.outputs[2], bsdf.inputs["Base Color"])

    ramp_r = nt.nodes.new("ShaderNodeValToRGB")
    ramp_r.color_ramp.elements[0].position = 0.25
    ramp_r.color_ramp.elements[0].color = (0.72, 0.72, 0.72, 1.0)
    ramp_r.color_ramp.elements[1].position = 0.78
    ramp_r.color_ramp.elements[1].color = (0.90, 0.90, 0.90, 1.0)
    nt.links.new(n_grain.outputs["Fac"], ramp_r.inputs["Fac"])
    nt.links.new(ramp_r.outputs["Color"], bsdf.inputs["Roughness"])

    b_w = nt.nodes.new("ShaderNodeBump")
    b_w.inputs["Strength"].default_value = 0.28
    b_w.inputs["Distance"].default_value = 0.008
    nt.links.new(mix_gw.outputs[0], b_w.inputs["Height"])
    nt.links.new(b_w.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_kaogong_slate_tile_proc(name):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Metallic"].default_value = 0.0
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    geom = nt.nodes.new("ShaderNodeNewGeometry")

    # Rain streaks running down slope (along Y)
    mp_rain = nt.nodes.new("ShaderNodeMapping")
    mp_rain.inputs["Scale"].default_value = (8.0, 0.85, 2.0)
    nt.links.new(tc.outputs["Object"], mp_rain.inputs["Vector"])

    n_rain = nt.nodes.new("ShaderNodeTexNoise")
    n_rain.inputs["Scale"].default_value = 3.2
    n_rain.inputs["Detail"].default_value = 7.0
    n_rain.inputs["Roughness"].default_value = 0.65
    nt.links.new(mp_rain.outputs["Vector"], n_rain.inputs["Vector"])

    n_fine = nt.nodes.new("ShaderNodeTexNoise")
    n_fine.inputs["Scale"].default_value = 38.0
    n_fine.inputs["Detail"].default_value = 8.0
    nt.links.new(tc.outputs["Object"], n_fine.inputs["Vector"])

    ramp_tile = nt.nodes.new("ShaderNodeValToRGB")
    ramp_tile.color_ramp.elements[0].position = 0.28
    ramp_tile.color_ramp.elements[0].color = (0.045, 0.052, 0.058, 1.0)
    ramp_tile.color_ramp.elements[1].position = 0.76
    ramp_tile.color_ramp.elements[1].color = (0.102, 0.112, 0.116, 1.0)
    nt.links.new(n_rain.outputs["Fac"], ramp_tile.inputs["Fac"])

    ramp_pt = nt.nodes.new("ShaderNodeValToRGB")
    ramp_pt.color_ramp.elements[0].position = 0.45
    ramp_pt.color_ramp.elements[0].color = (0.64, 0.68, 0.62, 1.0)
    ramp_pt.color_ramp.elements[1].position = 0.56
    ramp_pt.color_ramp.elements[1].color = (1.16, 1.16, 1.15, 1.0)
    nt.links.new(geom.outputs["Pointiness"], ramp_pt.inputs["Fac"])

    mix_pt = nt.nodes.new("ShaderNodeMix")
    mix_pt.data_type = 'RGBA'
    mix_pt.blend_type = 'MULTIPLY'
    mix_pt.inputs["Factor"].default_value = 0.55
    nt.links.new(ramp_tile.outputs["Color"], mix_pt.inputs[6])
    nt.links.new(ramp_pt.outputs["Color"], mix_pt.inputs[7])
    nt.links.new(mix_pt.outputs[2], bsdf.inputs["Base Color"])

    ramp_r = nt.nodes.new("ShaderNodeValToRGB")
    ramp_r.color_ramp.elements[0].position = 0.25
    ramp_r.color_ramp.elements[0].color = (0.66, 0.66, 0.66, 1.0)
    ramp_r.color_ramp.elements[1].position = 0.75
    ramp_r.color_ramp.elements[1].color = (0.86, 0.86, 0.86, 1.0)
    nt.links.new(n_rain.outputs["Fac"], ramp_r.inputs["Fac"])
    nt.links.new(ramp_r.outputs["Color"], bsdf.inputs["Roughness"])

    b_f = nt.nodes.new("ShaderNodeBump")
    b_f.inputs["Strength"].default_value = 0.20
    b_f.inputs["Distance"].default_value = 0.006
    nt.links.new(n_fine.outputs["Fac"], b_f.inputs["Height"])
    nt.links.new(b_f.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_kaogong_hemp_rope_proc(name):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Metallic"].default_value = 0.0
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")

    wave = nt.nodes.new("ShaderNodeTexWave")
    wave.wave_type = 'BANDS'
    wave.bands_direction = 'DIAGONAL'
    wave.inputs["Scale"].default_value = 34.0
    wave.inputs["Distortion"].default_value = 2.4
    wave.inputs["Detail"].default_value = 6.0
    nt.links.new(tc.outputs["Object"], wave.inputs["Vector"])

    n_f = nt.nodes.new("ShaderNodeTexNoise")
    n_f.inputs["Scale"].default_value = 45.0
    n_f.inputs["Detail"].default_value = 8.0
    nt.links.new(tc.outputs["Object"], n_f.inputs["Vector"])

    ramp_c = nt.nodes.new("ShaderNodeValToRGB")
    ramp_c.color_ramp.elements[0].position = 0.20
    ramp_c.color_ramp.elements[0].color = (0.145, 0.114, 0.074, 1.0)
    ramp_c.color_ramp.elements[1].position = 0.80
    ramp_c.color_ramp.elements[1].color = (0.275, 0.222, 0.148, 1.0)
    nt.links.new(wave.outputs["Fac"], ramp_c.inputs["Fac"])
    nt.links.new(ramp_c.outputs["Color"], bsdf.inputs["Base Color"])

    ramp_r = nt.nodes.new("ShaderNodeValToRGB")
    ramp_r.color_ramp.elements[0].position = 0.2
    ramp_r.color_ramp.elements[0].color = (0.86, 0.86, 0.86, 1.0)
    ramp_r.color_ramp.elements[1].position = 0.8
    ramp_r.color_ramp.elements[1].color = (0.96, 0.96, 0.96, 1.0)
    nt.links.new(n_f.outputs["Fac"], ramp_r.inputs["Fac"])
    nt.links.new(ramp_r.outputs["Color"], bsdf.inputs["Roughness"])

    b_w = nt.nodes.new("ShaderNodeBump")
    b_w.inputs["Strength"].default_value = 0.48
    b_w.inputs["Distance"].default_value = 0.006
    nt.links.new(wave.outputs["Fac"], b_w.inputs["Height"])
    nt.links.new(b_w.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


# ---------------------------------------------------------------------------
# Cycles 2K PBR Baking (EMIT for BaseColor so metallic bronze bakes cleanly!)
# ---------------------------------------------------------------------------

def bake_object_pbr(
    obj,
    proc_mat,
    tex_dir,
    tex_prefix,
    metallic_val=0.0,
    albedo_res=2048,
    normal_res=2048,
    rough_res=1024,
):
    os.makedirs(tex_dir, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 3
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 8

    # Ensure UV0 is active before baking
    me = obj.data
    me.uv_layers.active_index = 0
    me.uv_layers[0].active = True
    me.uv_layers[0].active_render = True

    obj.data.materials.clear()
    obj.data.materials.append(proc_mat)

    nt = proc_mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL')

    img_albedo = bpy.data.images.new(f"{tex_prefix}_BaseColor.png", width=albedo_res, height=albedo_res)
    img_albedo.colorspace_settings.name = 'sRGB'
    img_normal = bpy.data.images.new(f"{tex_prefix}_Normal.png", width=normal_res, height=normal_res)
    img_normal.colorspace_settings.name = 'Non-Color'
    img_rough = bpy.data.images.new(f"{tex_prefix}_Roughness.png", width=rough_res, height=rough_res)
    img_rough.colorspace_settings.name = 'Non-Color'

    bake_node = nt.nodes.new("ShaderNodeTexImage")
    nt.nodes.active = bake_node

    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    # 1. Bake Normal (Tangent Space) from Principled BSDF
    bake_node.image = img_normal
    scene.render.bake.normal_space = 'TANGENT'
    bpy.ops.object.bake(type='NORMAL')

    # 2. Bake Roughness from Principled BSDF
    bake_node.image = img_rough
    bpy.ops.object.bake(type='ROUGHNESS')

    # 3. Bake BaseColor via Emission so metallic materials never bake black
    emit = nt.nodes.new("ShaderNodeEmission")
    bc_inp = bsdf.inputs["Base Color"]
    if bc_inp.is_linked:
        nt.links.new(bc_inp.links[0].from_socket, emit.inputs["Color"])
    else:
        emit.inputs["Color"].default_value = bc_inp.default_value
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    bake_node.image = img_albedo
    bpy.ops.object.bake(type='EMIT')

    # Save standalone PNG maps and pack into blend/glb
    p_albedo = os.path.join(tex_dir, f"{tex_prefix}_BaseColor.png")
    p_normal = os.path.join(tex_dir, f"{tex_prefix}_Normal.png")
    p_rough = os.path.join(tex_dir, f"{tex_prefix}_Roughness.png")

    img_albedo.filepath_raw = p_albedo
    img_albedo.file_format = 'PNG'
    img_albedo.save()
    img_albedo.pack()

    img_normal.filepath_raw = p_normal
    img_normal.file_format = 'PNG'
    img_normal.save()
    img_normal.pack()

    img_rough.filepath_raw = p_rough
    img_rough.file_format = 'PNG'
    img_rough.save()
    img_rough.pack()

    # Build clean final baked glTF-compatible Principled BSDF material
    fmat = bpy.data.materials.new(name=f"Mat_{tex_prefix}")
    fmat.use_nodes = True
    fnt = fmat.node_tree
    fnt.nodes.clear()
    fout = fnt.nodes.new("ShaderNodeOutputMaterial")
    fbsdf = fnt.nodes.new("ShaderNodeBsdfPrincipled")
    fbsdf.inputs["Metallic"].default_value = float(metallic_val)
    fnt.links.new(fbsdf.outputs["BSDF"], fout.inputs["Surface"])

    ta = fnt.nodes.new("ShaderNodeTexImage")
    ta.image = img_albedo
    fnt.links.new(ta.outputs["Color"], fbsdf.inputs["Base Color"])

    tr = fnt.nodes.new("ShaderNodeTexImage")
    tr.image = img_rough
    fnt.links.new(tr.outputs["Color"], fbsdf.inputs["Roughness"])

    tn = fnt.nodes.new("ShaderNodeTexImage")
    tn.image = img_normal
    nmap = fnt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 1.0
    fnt.links.new(tn.outputs["Color"], nmap.inputs["Color"])
    fnt.links.new(nmap.outputs["Normal"], fbsdf.inputs["Normal"])

    obj.data.materials.clear()
    obj.data.materials.append(fmat)
    bpy.data.materials.remove(proc_mat, do_unlink=True)
    print(f"[Baked] {tex_prefix} ({albedo_res}px albedo/normal, {rough_res}px rough, metallic={metallic_val})", flush=True)
    return fmat


def export_glb(objs, glb_path):
    os.makedirs(os.path.dirname(glb_path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    if objs:
        bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.gltf(
        filepath=glb_path,
        use_selection=True,
        export_format='GLB',
        export_materials='EXPORT',
        export_texcoords=True,
        export_normals=True,
        export_yup=True,
    )
    print(f"[Exported] {glb_path}", flush=True)


def render_studio(out_dir, objs, views_spec=None, res=(1280, 800), samples=28):
    os.makedirs(out_dir, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.image_settings.file_format = 'PNG'

    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.055, 0.058, 0.062, 1.0)
        bg.inputs[1].default_value = 0.85

    for o in list(bpy.data.objects):
        if o.type in ('CAMERA', 'LIGHT'):
            bpy.data.objects.remove(o, do_unlink=True)

    pts = []
    for o in objs:
        for c in o.bound_box:
            pts.append(o.matrix_world @ Vector(c))
    bmin = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    bmax = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    ctr = (bmin + bmax) * 0.5
    diag = max(0.5, (bmax - bmin).length)

    def add_area(name, loc, energy, size, color=(1.0, 0.98, 0.95)):
        ld = bpy.data.lights.new(name=name, type='AREA')
        ld.energy = energy
        ld.size = size
        ld.color = color
        lo = bpy.data.objects.new(name, ld)
        scene.collection.objects.link(lo)
        lo.location = loc
        lo.rotation_euler = (ctr - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()

    add_area("Key", ctr + Vector((diag * 1.1, -diag * 1.25, diag * 1.35)), 95 * (diag ** 2), diag, (1.0, 0.97, 0.92))
    add_area("Fill", ctr + Vector((-diag * 1.25, diag * 1.0, diag * 0.85)), 48 * (diag ** 2), diag * 1.4, (0.88, 0.94, 1.0))
    add_area("Under", ctr + Vector((diag * 0.4, -diag * 0.65, -diag * 1.3)), 65 * (diag ** 2), diag * 1.4, (0.95, 0.96, 1.0))

    cd = bpy.data.cameras.new("Cam")
    cd.lens = 42.0
    cam = bpy.data.objects.new("Cam", cd)
    scene.collection.objects.link(cam)
    scene.camera = cam

    if views_spec is None:
        views_spec = {
            "preview.png": (ctr + Vector((diag * 0.88, -diag * 0.96, diag * 0.66)), ctr),
            "top.png": (ctr + Vector((0.0, -0.02, diag * 1.22)), ctr),
            "below.png": (ctr + Vector((diag * 0.78, -diag * 0.86, -diag * 0.72)), ctr),
        }

    for fn, (loc, target) in views_spec.items():
        cam.location = Vector(loc)
        cam.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(out_dir, fn)
        bpy.ops.render.render(write_still=True)
        print(f"[Rendered] {os.path.join(out_dir, fn)}", flush=True)
