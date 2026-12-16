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

OUT_DIR = os.path.join(ROOT, "P04")
TEX_DIR = os.path.join(OUT_DIR, "textures")


def build_l_strip_with_grooves(bm, arm_len=1.200, rim_w=0.220, z_top=0.0280, z_outer_toe=0.006, z_inner_lip=0.022):
    """
    Build a watertight manifold L-shaped basalt corner trim using a grid-extruded 2D profile
    swept symmetrically along the two arms + mitered corner.
    Outer corner is at (0,0), arms extend along +X in [0, arm_len] and +Y in [0, arm_len].
    Top surface is strictly <= z_top (0.0280 m <= 33 mm hard cap).
    Cross-section across rim width u in [0, rim_w] includes:
      - gentle outer bevel u: 0.000 -> 0.024 (z: z_outer_toe -> z_top)
      - 3 shallow chiseled parallel grooves (depth 2.8 mm, width 9 mm) at u = 0.068, 0.110, 0.152
      - inner bevel u: 0.204 -> 0.220 (z: z_top -> z_inner_lip)
    """
    # Define cross-section profile points: (u_dist_from_outer_edge, z_height)
    g_depth = 0.0028
    # Keep corner zone near outer edge slightly clean; grooves run along the middle band
    prof = [
        (0.000, z_outer_toe),
        (0.022, z_top),
        (0.062, z_top),
        (0.065, z_top - g_depth),
        (0.072, z_top - g_depth),
        (0.075, z_top),
        (0.104, z_top),
        (0.107, z_top - g_depth),
        (0.114, z_top - g_depth),
        (0.117, z_top),
        (0.146, z_top),
        (0.149, z_top - g_depth),
        (0.156, z_top - g_depth),
        (0.159, z_top),
        (0.204, z_top),
        (0.220, z_inner_lip),
    ]
    n_p = len(prof)

    # Sweep stations along the L-path:
    # Station 0: +Y arm end (y = arm_len, x = u)
    # Station 1: +Y arm before corner transition (y = 0.265, x = u)
    # Station 2: 45-deg miter diagonal at corner (x = u, y = u) -> slightly stepped down by 0.6mm under corner bronze?
    #            Keep grooves continuous cleanly around the 45-deg miter, and let bronze tenon sit in outer corner recess!
    # Station 3: +X arm after corner transition (x = 0.265, y = u)
    # Station 4: +X arm end (x = arm_len, y = u)
    # Define flat corner profile (no grooves under corner bronze plaza) vs grooved arm profile
    prof_flat = [
        (0.000, z_outer_toe),
        (0.022, z_top),
        (0.062, z_top),
        (0.065, z_top),
        (0.072, z_top),
        (0.075, z_top),
        (0.104, z_top),
        (0.107, z_top),
        (0.114, z_top),
        (0.117, z_top),
        (0.146, z_top),
        (0.149, z_top),
        (0.156, z_top),
        (0.159, z_top),
        (0.204, z_top),
        (0.220, z_inner_lip),
    ]
    stations = [
        ("Y_END", [(u, arm_len, z) for u, z in prof]),
        ("Y_MID", [(u, 0.720, z) for u, z in prof]),
        ("Y_GROOVE_STOP", [(u, 0.255, z) for u, z in prof]),
        ("Y_FLAT", [(u, 0.238, z) for u, z in prof_flat]),
        ("MITER", [(u, u, z) for u, z in prof_flat]),
        ("X_FLAT", [(0.238, u, z) for u, z in prof_flat]),
        ("X_GROOVE_STOP", [(0.255, u, z) for u, z in prof]),
        ("X_MID", [(0.720, u, z) for u, z in prof]),
        ("X_END", [(arm_len, u, z) for u, z in prof]),
    ]

    # Build closed ring at each station: top profile (0..n_p-1) + bottom inner (u=rim_w, z=0) + bottom outer (u=0, z=0)
    rings = []
    for _, pts in stations:
        ring = []
        for x, y, z in pts:
            ring.append(bm.verts.new((x, y, z)))
        # Bottom edge along inner rim and outer rim
        x_in, y_in, _ = pts[-1]
        x_out, y_out, _ = pts[0]
        ring.append(bm.verts.new((x_in, y_in, 0.0)))
        ring.append(bm.verts.new((x_out, y_out, 0.0)))
        rings.append(ring)

    ring_len = n_p + 2
    # Skin adjacent station rings
    for s in range(len(rings) - 1):
        r0 = rings[s]
        r1 = rings[s + 1]
        for i in range(ring_len):
            j = (i + 1) % ring_len
            bm.faces.new((r0[i], r0[j], r1[j], r1[i]))

    # Cap both flat ends (Y_END and X_END) cleanly as manifold end faces
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)


def build_bronze_corner_tenon(bm, wrap_len=0.255, wrap_w=0.060, z_bot=0.004, z_top=0.0280):
    """
    Build a restrained, flush aged-bronze L-corner clamp + diagonal inner swallowtail tenon
    for the basalt road plate corner (no protruding bolts, strictly <= 28.0 mm).
    """
    # L-shaped outer bronze corner collar (with beveled outer edge matching basalt slope)
    # Profile across width w in [0, wrap_w]
    prof = [
        (0.003, z_bot + 0.003),
        (0.022, z_top),
        (wrap_w - 0.004, z_top),
        (wrap_w, z_top - 0.002),
    ]
    stations = [
        [(u, wrap_len, z) for u, z in prof],
        [(u, u, z) for u, z in prof],
        [(wrap_len, u, z) for u, z in prof],
    ]
    rings = []
    for pts in stations:
        r = [bm.verts.new(p) for p in pts]
        r.append(bm.verts.new((pts[-1][0], pts[-1][1], z_bot)))
        r.append(bm.verts.new((pts[0][0], pts[0][1], z_bot)))
        rings.append(r)

    rlen = len(prof) + 2
    for s in range(len(rings) - 1):
        r0, r1 = rings[s], rings[s + 1]
        for i in range(rlen):
            j = (i + 1) % rlen
            bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])

    # Subtle flush inner swallowtail corner key positioned squarely on the flat miter stone bed
    # centered at (0.142, 0.142) -> cleanly separated from the outer L-wrap (wrap_w = 0.056) with ZERO overlap!
    cx, cy = 0.142, 0.142
    ang = math.radians(-45.0)
    ca, sa = math.cos(ang), math.sin(ang)
    hx, hw, hf, wx = 0.054, 0.015, 0.025, 0.014
    pts2d = [
        (-hx, -hf), (-wx, -hw), (wx, -hw), (hx, -hf),
        (hx, hf), (wx, hw), (-wx, hw), (-hx, hf),
    ]
    v_b = []
    v_t = []
    for px, py in pts2d:
        rx = cx + px * ca - py * sa
        ry = cy + px * sa + py * ca
        v_b.append(bm.verts.new((rx, ry, 0.018)))
        v_t.append(bm.verts.new((rx, ry, z_top)))
    n = len(pts2d)
    bm.faces.new(list(reversed(v_b)))
    bm.faces.new(v_t)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v_b[i], v_b[j], v_t[j], v_t[i]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)


def build_p04():
    reset_scene()
    os.makedirs(OUT_DIR, exist_ok=True)
    os.makedirs(TEX_DIR, exist_ok=True)

    # 1. P04_BasaltCorner (1.200 x 1.200 x 0.0273 m -> cleanly 0.7mm below flush bronze wrap at 0.0280 m)
    bm_basalt = bmesh.new()
    build_l_strip_with_grooves(bm_basalt, arm_len=1.200, rim_w=0.220, z_top=0.0273, z_outer_toe=0.006, z_inner_lip=0.0215)
    obj_basalt = new_mesh_obj("P04_BasaltCorner", bm_basalt)
    set_flat_or_smooth(obj_basalt, smooth=False)

    # 2. P04_BronzeCornerTenon (flush 0.0280 m <= 33 mm hard limit, 0.7mm proud to eliminate z-fighting)
    bm_bronze = bmesh.new()
    build_bronze_corner_tenon(bm_bronze, wrap_len=0.236, wrap_w=0.056, z_bot=0.004, z_top=0.0280)
    obj_bronze = new_mesh_obj("P04_BronzeCornerTenon", bm_bronze)
    set_flat_or_smooth(obj_bronze, smooth=False)

    objs = [obj_basalt, obj_bronze]
    for o in objs:
        build_dual_uvs(o, angle_deg=55.0, island_margin=0.018)

    # Procedural authentic dark volcanic weathered basalt & dark aged bronze (low-contrast, non-mechanism)
    mat_basalt = make_kaogong_stone_proc(
        "P04_Basalt_Proc",
        color_dark=(0.017, 0.020, 0.024, 1.0),
        color_light=(0.040, 0.045, 0.050, 1.0),
        rough_smooth=0.68,
        rough_rough=0.88,
        dust_color=(0.058, 0.060, 0.058, 1.0),
        dust_z_thresh=0.0252,  # subtle dust settling inside the 2.8mm chiseled parallel grooves
        bump_scale=0.85,
        vein_strength=0.0,
    )
    bake_object_pbr(obj_basalt, mat_basalt, TEX_DIR, "P04_BasaltCorner", metallic_val=0.0, albedo_res=2048, normal_res=2048, rough_res=1024)

    mat_bronze = make_kaogong_bronze_proc("P04_Bronze_Proc", dark_patina=True)
    bake_object_pbr(obj_bronze, mat_bronze, TEX_DIR, "P04_BronzeCornerTenon", metallic_val=0.85, albedo_res=1024, normal_res=1024, rough_res=512)

    blend_path = os.path.join(OUT_DIR, "P04.blend")
    glb_path = os.path.join(OUT_DIR, "P04.glb")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    export_glb(objs, glb_path)

    # Render standalone P04 views (all cleanly framed with full corner + both 1.2m arms inside view)
    ctr = Vector((0.46, 0.46, 0.014))
    views = {
        "preview.png": (Vector((-0.56, -0.62, 0.68)), Vector((0.36, 0.36, 0.014))),
        "top.png": (Vector((0.58, 0.57, 2.25)), Vector((0.58, 0.58, 0.014))),
        "below.png": (Vector((-0.55, -0.65, -0.85)), ctr),
    }
    render_studio(OUT_DIR, objs, views_spec=views, samples=28)

    # Render plate_assembly.png: 4 copies of P04 wrapping exact 5.65 x 3.05 m valley road plate (core 5.35 x 0.024 x 2.75 m)
    asm_objs = list(objs)
    # Move original pair to (-2.825, -1.525, 0) temporarily for assembly render ONLY (blend & glb already saved!)
    corners = [
        (Vector((-2.825, -1.525, 0.0)), 0.0),
        (Vector(( 2.825, -1.525, 0.0)), math.radians(90.0)),
        (Vector(( 2.825,  1.525, 0.0)), math.radians(180.0)),
        (Vector((-2.825,  1.525, 0.0)), math.radians(270.0)),
    ]
    for o in objs:
        o.location = corners[0][0]
        o.rotation_euler = (0.0, 0.0, corners[0][1])

    for idx in range(1, 4):
        loc, rz = corners[idx]
        for o in objs:
            dup = o.copy()
            dup.data = o.data
            dup.location = loc
            dup.rotation_euler = (0.0, 0.0, rz)
            bpy.context.scene.collection.objects.link(dup)
            asm_objs.append(dup)

    # Reference inner basalt core (5.35 x 2.75 x 0.024 m) & subtle outer guide frame (5.65 x 3.05 x 0.020 m)
    bm_core = bmesh.new()
    add_beveled_box(bm_core, (0.0, 0.0, 0.012), (5.35, 2.75, 0.024), bevel_width=0.004, segments=1)
    obj_core = new_mesh_obj("Ref_ValleyBasaltCore", bm_core)
    mat_core = bpy.data.materials.new("RefCoreMat")
    mat_core.use_nodes = True
    bsdf_c = mat_core.node_tree.nodes["Principled BSDF"]
    bsdf_c.inputs["Base Color"].default_value = (0.026, 0.030, 0.034, 1.0)
    bsdf_c.inputs["Roughness"].default_value = 0.84
    obj_core.data.materials.append(mat_core)
    asm_objs.append(obj_core)

    bm_frame = bmesh.new()
    add_beveled_box(bm_frame, (0.0, 0.0, 0.010), (5.65, 3.05, 0.020), bevel_width=0.003, segments=1)
    obj_frame = new_mesh_obj("Ref_ValleyBaseFrame", bm_frame)
    mat_fr = bpy.data.materials.new("RefFrameMat")
    mat_fr.use_nodes = True
    bsdf_f = mat_fr.node_tree.nodes["Principled BSDF"]
    bsdf_f.inputs["Base Color"].default_value = (0.095, 0.085, 0.065, 1.0)
    bsdf_f.inputs["Metallic"].default_value = 0.55
    bsdf_f.inputs["Roughness"].default_value = 0.60
    obj_frame.data.materials.append(mat_fr)
    asm_objs.append(obj_frame)

    asm_views = {
        "plate_assembly.png": (Vector((-4.65, -4.85, 3.75)), Vector((0.0, 0.0, 0.02))),
    }
    render_studio(OUT_DIR, asm_objs, views_spec=asm_views, samples=24)


if __name__ == "__main__":
    build_p04()
    print("P04 BUILD COMPLETE.", flush=True)
