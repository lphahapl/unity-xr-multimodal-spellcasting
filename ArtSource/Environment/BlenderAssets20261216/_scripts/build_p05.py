import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix, Euler

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from kaogong_common import (
    ROOT,
    reset_scene,
    new_mesh_obj,
    set_flat_or_smooth,
    add_beveled_box,
    add_cylinder,
    build_dual_uvs,
    make_kaogong_slate_tile_proc,
    make_kaogong_elm_proc,
    make_kaogong_bronze_proc,
    bake_object_pbr,
    export_glb,
    render_studio,
)

OUT_DIR = os.path.join(ROOT, "P05")
TEX_DIR = os.path.join(OUT_DIR, "textures")

# Exact architectural parameters from Chapter02V3WhiteboxBuilder.cs (L2528-2541):
# - Bay X width: 2.000 m exact (X in [-1.000, +1.000])
# - Lower overhanging eave: 15.0 deg inward tilt (facing -Y toward arena)
# - Upper main roof: 17.0 deg inward tilt (facing -Y toward arena)
# - 8 tile channels per 2.000 m bay -> 0.250 m exact tile pitch -> 0.0 mm seam across 4-bay/9-bay spans
PITCH_LO = math.radians(15.0)
PITCH_HI = math.radians(17.0)

# Anchor coordinates in YZ plane (front overhanging lip at -Y, rising up toward +Y):
# Lower eave reference plane (top of sheathing): passes through (Y=-2.74, Z=0.22) rising at 15 deg to Y=+0.66
LO_Y0, LO_Z0 = -2.74, 0.22
LO_LEN = 3.52  # along slope

# Upper roof reference plane (top of sheathing): passes through (Y=-1.94, Z=1.34) rising at 17 deg to Y=+2.30
HI_Y0, HI_Z0 = -1.94, 1.34
HI_LEN = 4.44  # along slope


def slope_pt(y0, z0, pitch, s, n_off=0.0):
    """Point along slope: s >= 0 goes backward (+Y) and upward (+Z); n_off goes outward normal (+Z/-Y)."""
    cp, sp = math.cos(pitch), math.sin(pitch)
    y = y0 + s * cp - n_off * sp
    z = z0 + s * sp + n_off * cp
    return y, z


def add_sloped_box(bm, x0, x1, y0, z0, pitch, s0, s1, n0, n1, bevel_width=0.004):
    """Add a beveled box aligned with a roof slope (exact X in [x0, x1], slope s in [s0, s1], normal n in [n0, n1])."""
    cx = 0.5 * (x0 + x1)
    sx = x1 - x0
    sc = 0.5 * (s0 + s1)
    ss = s1 - s0
    nc = 0.5 * (n0 + n1)
    sn = n1 - n0
    cy, cz = slope_pt(y0, z0, pitch, sc, nc)
    # In Blender, rotating +Y toward +Z around +X is positive pitch!
    rot = Euler((pitch, 0.0, 0.0), 'XYZ')
    add_beveled_box(bm, (cx, cy, cz), (sx, ss, sn), bevel_width=bevel_width, segments=1, rot_euler=rot)


def add_roof_tile_layer(bm, y0, z0, pitch, slope_len, n_courses, bay_w=2.000, n_channels=8):
    """
    Build watertight traditional Chinese Mohist pan-and-cover (板瓦+筒瓦) clay/slate tiles
    with staggered overlapping courses along the slope, plus front circular eaves discs (瓦当)
    and triangular pan drip lips (滴水). Strictly confined to X in [-bay_w/2, +bay_w/2].
    """
    ch_w = bay_w / n_channels  # 0.250 m
    x_min = -bay_w * 0.5

    # 1. Stepped overlapping pan-tile courses (板瓦) — ZERO coplanar face overlap!
    # Each course is a single continuous flat-cut board across [-1.000, +1.000] with subtle raised pan ribs,
    # strictly non-overlapping along s (2mm shadow step between courses) so Cycles never hits coplanar interior faces.
    course_step = slope_len / n_courses
    for ci in range(n_courses):
        s0 = ci * course_step - (0.04 if ci == 0 else 0.0) + 0.002
        s1 = (ci + 1) * course_step - 0.002
        # Main sloped pan course slab (flush across exact [-1.000, +1.000])
        add_sloped_box(bm, -bay_w * 0.5, bay_w * 0.5, y0, z0, pitch, s0, s1, 0.004, 0.028, bevel_width=0.002)
        # Raised stepped front shingle lip on each pan course (sits strictly above n=0.028 -> zero coplanar overlap!)
        add_sloped_box(bm, -bay_w * 0.5, bay_w * 0.5, y0, z0, pitch, s0, s0 + 0.048, 0.0285, 0.039, bevel_width=0.002)

    # 2. Semi-cylindrical cover-tile ridges (筒瓦) centered on each channel center (X = -0.875 .. +0.875)
    # Strictly non-overlapping along s (s0+0.003 .. s1-0.003) with tapered front lap step -> ZERO black coplanar dots!
    r_cov = 0.045
    segs = 10
    for ch in range(n_channels):
        xc = x_min + (ch + 0.5) * ch_w
        for ci in range(n_courses):
            s0 = ci * course_step - (0.042 if ci == 0 else 0.0) + 0.003
            s1 = (ci + 1) * course_step - 0.003
            r0 = r_cov * 1.05
            r1 = r_cov * 0.92
            n_base = 0.029
            ring_f = []
            ring_b = []
            for k in range(segs + 1):
                ang = math.pi * (k / segs)
                dx0 = math.cos(ang) * r0
                dn0 = math.sin(ang) * r0 + n_base + 0.009
                dx1 = math.cos(ang) * r1
                dn1 = math.sin(ang) * r1 + n_base + 0.002
                yf, zf = slope_pt(y0, z0, pitch, s0, dn0)
                yb, zb = slope_pt(y0, z0, pitch, s1, dn1)
                ring_f.append(bm.verts.new((xc + dx0, yf, zf)))
                ring_b.append(bm.verts.new((xc + dx1, yb, zb)))
            for k in range(segs):
                bm.faces.new((ring_f[k], ring_f[k + 1], ring_b[k + 1], ring_b[k]))
            bm.faces.new((ring_f[-1], ring_f[0], ring_b[0], ring_b[-1]))
            bm.faces.new(list(reversed(ring_f)))
            bm.faces.new(ring_b)

        # 3. Circular molded eaves end-disc (瓦当) strictly separated in front of course 0 (s = -0.056)
        s_disc = -0.058
        y_d, z_d = slope_pt(y0, z0, pitch, s_disc, 0.048)
        rot_disc = Matrix.Rotation(pitch, 4, 'X') @ Matrix.Rotation(math.radians(90.0), 4, 'X')
        mat_d = Matrix.Translation((xc, y_d, z_d)) @ rot_disc
        bmesh.ops.create_cone(
            bm, cap_ends=True, cap_tris=False, segments=14,
            radius1=0.055, radius2=0.052, depth=0.022, matrix=mat_d
        )
        # Inner raised Mohist concentric boss strictly proud of disc face (no coplanar overlap)
        y_b, z_b = slope_pt(y0, z0, pitch, s_disc - 0.015, 0.048)
        mat_b = Matrix.Translation((xc, y_b, z_b)) @ rot_disc
        bmesh.ops.create_cone(
            bm, cap_ends=True, cap_tris=False, segments=12,
            radius1=0.032, radius2=0.028, depth=0.008, matrix=mat_b
        )

        # 4. Eaves pan-tile drip lip (滴水) hanging cleanly below the pan front edge
        x_drip = x_min + ch * ch_w
        if ch > 0:
            add_sloped_box(bm, x_drip - 0.055, x_drip + 0.055, y0, z0, pitch, -0.068, -0.044, -0.022, 0.018, bevel_width=0.003)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)


def build_ridge_cap_geometry(bm, x0=-1.000, x1=1.000, y_c=2.29, z_base=2.66):
    """Build tiered dark-slate ridge masonry body (P05_RidgeCap) with flat-cut ends for seamless X tiling."""
    # Tier 1: wide ridge saddle straddling top of upper tiles
    add_beveled_box(bm, (0.5 * (x0 + x1), y_c, z_base + 0.06), (x1 - x0, 0.46, 0.14), bevel_width=0.008, segments=1)
    # Tier 2: stepped middle ridge courses
    add_beveled_box(bm, (0.5 * (x0 + x1), y_c, z_base + 0.18), (x1 - x0, 0.36, 0.13), bevel_width=0.008, segments=1)
    # Tier 3: upper ridge coping stone
    add_beveled_box(bm, (0.5 * (x0 + x1), y_c, z_base + 0.29), (x1 - x0, 0.40, 0.10), bevel_width=0.007, segments=1)
    # Periodic subtle recessed vertical flutes/blocks along the ridge face (4 modules per 2m)
    for i in range(4):
        bx = x0 + (i + 0.5) * (x1 - x0) / 4.0
        add_beveled_box(bm, (bx, y_c, z_base + 0.18), (0.42, 0.39, 0.085), bevel_width=0.005, segments=1)


def build_ridge_bronze_geometry(bm, x0=-1.000, x1=1.000, y_c=2.29, z_base=2.66):
    """Build crowning aged-bronze ridge beam strip (正脊铜饰)."""
    add_beveled_box(bm, (0.5 * (x0 + x1), y_c, z_base + 0.385), (x1 - x0, 0.24, 0.105), bevel_width=0.008, segments=1)
    add_beveled_box(bm, (0.5 * (x0 + x1), y_c, z_base + 0.445), (x1 - x0, 0.13, 0.045), bevel_width=0.005, segments=1)
    # Subtle bronze tie collars every 0.5 m
    for i in range(4):
        bx = x0 + (i + 0.5) * (x1 - x0) / 4.0
        add_beveled_box(bm, (bx, y_c, z_base + 0.39), (0.065, 0.265, 0.12), bevel_width=0.004, segments=1)


def build_end_tile_geometry(bm_slate, bm_bronze, x_attach=0.0):
    """
    Build independent gable verge / end-tile trim (端瓦 / 博风压瓦 + 角端铜帽)
    spanning X in [x_attach, x_attach + 0.160] to cap the +X end of a gallery run (mirror for -X).
    Covers both the 17-deg upper roof edge and 15-deg lower overhanging eave edge.
    """
    # Upper roof stepped slate verge coping along 17 deg
    add_sloped_box(bm_slate, x_attach, x_attach + 0.155, HI_Y0, HI_Z0, PITCH_HI, -0.08, HI_LEN + 0.08, -0.06, 0.135, bevel_width=0.008)
    # Upper verge hanging timber/slate bargeboard skirt shielding the outer rafter profile
    add_sloped_box(bm_slate, x_attach + 0.02, x_attach + 0.125, HI_Y0, HI_Z0, PITCH_HI, -0.05, HI_LEN + 0.05, -0.24, -0.04, bevel_width=0.006)

    # Lower overhanging eave slate verge coping along 15 deg
    add_sloped_box(bm_slate, x_attach, x_attach + 0.155, LO_Y0, LO_Z0, PITCH_LO, -0.08, LO_LEN + 0.04, -0.06, 0.130, bevel_width=0.008)
    add_sloped_box(bm_slate, x_attach + 0.02, x_attach + 0.125, LO_Y0, LO_Z0, PITCH_LO, -0.05, LO_LEN + 0.02, -0.22, -0.04, bevel_width=0.006)

    # Gable ridge terminal block (端脊封头)
    add_beveled_box(bm_slate, (x_attach + 0.08, 2.29, 2.86), (0.16, 0.50, 0.42), bevel_width=0.008, segments=1)

    # Aged-bronze gable corner finials (角端铜饰) at lower eave tip, upper eave tip, and ridge end
    add_sloped_box(bm_bronze, x_attach - 0.005, x_attach + 0.165, LO_Y0, LO_Z0, PITCH_LO, -0.11, 0.14, -0.07, 0.155, bevel_width=0.007)
    add_sloped_box(bm_bronze, x_attach - 0.005, x_attach + 0.165, HI_Y0, HI_Z0, PITCH_HI, -0.11, 0.16, -0.07, 0.160, bevel_width=0.007)
    # Ridge bronze end finial (鸱尾式简洁考工铜脊端)
    add_beveled_box(bm_bronze, (x_attach + 0.08, 2.29, 3.12), (0.17, 0.30, 0.22), bevel_width=0.008, segments=1)
    add_beveled_box(bm_bronze, (x_attach + 0.08, 2.29, 3.26), (0.13, 0.18, 0.12), bevel_width=0.006, segments=1)


def build_p05():
    reset_scene()
    os.makedirs(OUT_DIR, exist_ok=True)
    os.makedirs(TEX_DIR, exist_ok=True)

    # 1. P05_UpperRoofTiles (17 deg, exact 2.000 m X span)
    bm_hi_tiles = bmesh.new()
    add_roof_tile_layer(bm_hi_tiles, HI_Y0, HI_Z0, PITCH_HI, HI_LEN, n_courses=11, bay_w=2.000, n_channels=8)
    obj_hi_tiles = new_mesh_obj("P05_UpperRoofTiles", bm_hi_tiles)
    set_flat_or_smooth(obj_hi_tiles, angle_deg=42.0)

    # 2. P05_LowerEaveTiles (15 deg, exact 2.000 m X span)
    bm_lo_tiles = bmesh.new()
    add_roof_tile_layer(bm_lo_tiles, LO_Y0, LO_Z0, PITCH_LO, LO_LEN, n_courses=9, bay_w=2.000, n_channels=8)
    obj_lo_tiles = new_mesh_obj("P05_LowerEaveTiles", bm_lo_tiles)
    set_flat_or_smooth(obj_lo_tiles, angle_deg=42.0)

    # 3. P05_ElmRafters (exposed smoked-elm rafters, purlins, solid sheathing underside, clerestory fascia)
    bm_elm = bmesh.new()
    rafter_xs = (-0.75, -0.25, 0.25, 0.75)

    # Lower eave sheathing (solid underside for upward arena lookup, flush X in [-1.000, +1.000], stops cleanly at clerestory face)
    add_sloped_box(bm_elm, -1.000, 1.000, LO_Y0, LO_Z0, PITCH_LO, 0.02, LO_LEN - 0.24, -0.062, 0.002, bevel_width=0.002)
    # Lower 4 exposed rafters + flying rafter tails (strictly below sheathing n=-0.063, zero coplanar overlap!)
    for rx in rafter_xs:
        add_sloped_box(bm_elm, rx - 0.065, rx + 0.065, LO_Y0, LO_Z0, PITCH_LO, -0.02, LO_LEN - 0.24, -0.220, -0.064, bevel_width=0.008)
    # Lower longitudinal purlins (strictly below rafters n=-0.222, exact [-1.000, +1.000])
    for s_purlin, h_p in ((0.62, 0.20), (1.85, 0.22), (3.00, 0.22)):
        add_sloped_box(bm_elm, -1.000, 1.000, LO_Y0, LO_Z0, PITCH_LO, s_purlin - 0.10, s_purlin + 0.10, -0.222 - h_p, -0.222, bevel_width=0.006)
    # Lower eave front fascia nogging strictly fitted between rafters (zero overlapping faces!)
    for fx0, fx1 in ((-1.000, -0.817), (-0.683, -0.317), (-0.183, 0.183), (0.317, 0.683), (0.817, 1.000)):
        add_sloped_box(bm_elm, fx0, fx1, LO_Y0, LO_Z0, PITCH_LO, 0.12, 0.24, -0.145, -0.066, bevel_width=0.004)

    # Clerestory double-eave step wall & lintel beams — strictly non-overlapping in Z & Y so ZERO black coplanar faces at X=±1.0!
    add_beveled_box(bm_elm, (0.0, 0.58, 1.44), (2.000, 0.22, 0.62), bevel_width=0.004, segments=1)  # Z: 1.13..1.75
    add_beveled_box(bm_elm, (0.0, 0.56, 1.04), (2.000, 0.26, 0.175), bevel_width=0.005, segments=1)  # Z: 0.9525..1.1275
    add_beveled_box(bm_elm, (0.0, 0.56, 1.83), (2.000, 0.26, 0.155), bevel_width=0.005, segments=1)  # Z: 1.7525..1.9075
    # Vertical timber mullion pilasters strictly between Z=1.13 and Z=1.75 in front of wall (Y=0.43, zero overlap!)
    for rx in rafter_xs:
        add_beveled_box(bm_elm, (rx, 0.43, 1.44), (0.14, 0.08, 0.61), bevel_width=0.006, segments=1)

    # Upper roof sheathing (solid underside for upward arena lookup, exact [-1.000, +1.000])
    add_sloped_box(bm_elm, -1.000, 1.000, HI_Y0, HI_Z0, PITCH_HI, 0.02, HI_LEN, -0.068, 0.002, bevel_width=0.002)
    # Upper 4 exposed rafters (strictly below sheathing n=-0.070)
    for rx in rafter_xs:
        add_sloped_box(bm_elm, rx - 0.070, rx + 0.070, HI_Y0, HI_Z0, PITCH_HI, -0.02, HI_LEN - 0.06, -0.240, -0.070, bevel_width=0.008)
    # Upper longitudinal purlins (strictly below rafters n=-0.242, avoiding clerestory overlap!)
    for s_purlin, h_p in ((0.70, 0.21), (2.25, 0.22), (3.85, 0.24)):
        add_sloped_box(bm_elm, -1.000, 1.000, HI_Y0, HI_Z0, PITCH_HI, s_purlin - 0.11, s_purlin + 0.11, -0.242 - h_p, -0.242, bevel_width=0.006)
    # Solid rear back soffit wall strictly below upper sheathing at ridge (Z: 1.72..2.54, zero overlap!)
    add_beveled_box(bm_elm, (0.0, 2.26, 2.12), (2.000, 0.22, 0.80), bevel_width=0.004, segments=1)

    obj_elm = new_mesh_obj("P05_ElmRafters", bm_elm)
    set_flat_or_smooth(obj_elm, smooth=False)

    # 4. P05_BronzeCaps (aged dark bronze sleeves on exposed lower & upper rafter tips + ridge bronze trim)
    bm_bronze = bmesh.new()
    for rx in rafter_xs:
        # Lower rafter end bronze sleeve
        add_sloped_box(bm_bronze, rx - 0.075, rx + 0.075, LO_Y0, LO_Z0, PITCH_LO, -0.048, 0.175, -0.232, -0.052, bevel_width=0.006)
        add_sloped_box(bm_bronze, rx - 0.082, rx + 0.082, LO_Y0, LO_Z0, PITCH_LO, 0.145, 0.185, -0.238, -0.050, bevel_width=0.004)
        # Upper rafter end bronze sleeve
        add_sloped_box(bm_bronze, rx - 0.080, rx + 0.080, HI_Y0, HI_Z0, PITCH_HI, -0.052, 0.185, -0.252, -0.058, bevel_width=0.006)
        add_sloped_box(bm_bronze, rx - 0.088, rx + 0.088, HI_Y0, HI_Z0, PITCH_HI, 0.155, 0.195, -0.258, -0.056, bevel_width=0.004)
    # Subtle clerestory bronze band
    add_beveled_box(bm_bronze, (0.0, 0.34, 1.05), (2.000, 0.032, 0.075), bevel_width=0.003, segments=1)
    # Crowning bronze ridge beam strip (also duplicated cleanly into standalone P05_RidgeCap.glb)
    build_ridge_bronze_geometry(bm_bronze, -1.000, 1.000, y_c=2.29, z_base=2.66)

    obj_bronze = new_mesh_obj("P05_BronzeCaps", bm_bronze)
    set_flat_or_smooth(obj_bronze, smooth=False)

    # 5. P05_RidgeCap (slate ridge masonry, exact 2.000 m X span)
    bm_ridge = bmesh.new()
    build_ridge_cap_geometry(bm_ridge, -1.000, 1.000, y_c=2.29, z_base=2.66)
    obj_ridge = new_mesh_obj("P05_RidgeCap", bm_ridge)
    set_flat_or_smooth(obj_ridge, smooth=False)

    # Shift entire P05 modular bay slightly in Z so Z_min == 0.0000 m exact (pivot bottom at Z=0)
    main_objs = [obj_hi_tiles, obj_lo_tiles, obj_elm, obj_bronze, obj_ridge]
    min_z = min((o.matrix_world @ Vector(c)).z for o in main_objs for c in o.bound_box)
    for o in main_objs:
        for v in o.data.vertices:
            v.co.z -= min_z
        o.data.update()

    # Build Dual UVs & Bake 2K Cycles PBR maps for each sub-object
    for o in main_objs:
        build_dual_uvs(o, angle_deg=55.0, island_margin=0.015)

    bake_object_pbr(obj_hi_tiles, make_kaogong_slate_tile_proc("P05_HiTile_Proc"), TEX_DIR, "P05_UpperRoofTiles", metallic_val=0.0, albedo_res=2048, normal_res=2048, rough_res=1024)
    bake_object_pbr(obj_lo_tiles, make_kaogong_slate_tile_proc("P05_LoTile_Proc"), TEX_DIR, "P05_LowerEaveTiles", metallic_val=0.0, albedo_res=2048, normal_res=2048, rough_res=1024)
    bake_object_pbr(obj_elm, make_kaogong_elm_proc("P05_Elm_Proc", grain_axis='Y'), TEX_DIR, "P05_ElmRafters", metallic_val=0.0, albedo_res=2048, normal_res=2048, rough_res=1024)
    bake_object_pbr(obj_bronze, make_kaogong_bronze_proc("P05_Bronze_Proc", dark_patina=True), TEX_DIR, "P05_BronzeCaps", metallic_val=0.85, albedo_res=1024, normal_res=1024, rough_res=512)
    bake_object_pbr(obj_ridge, make_kaogong_slate_tile_proc("P05_Ridge_Proc"), TEX_DIR, "P05_RidgeCap", metallic_val=0.0, albedo_res=1024, normal_res=1024, rough_res=512)

    # Save P05.blend and export P05.glb (strictly 2.000 m X modular bay)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "P05.blend"))
    export_glb(main_objs, os.path.join(OUT_DIR, "P05.glb"))

    # Render standalone single-bay P05 views (preview, below upward lookup, side profile)
    pts = [o.matrix_world @ Vector(c) for o in main_objs for c in o.bound_box]
    bmin = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    bmax = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    ctr = (bmin + bmax) * 0.5
    views = {
        "preview.png": (ctr + Vector((-5.6, -6.8, 3.3)), ctr + Vector((0.0, -0.15, 0.05))),
        "below.png": (ctr + Vector((-3.2, -5.8, -3.2)), ctr + Vector((0.0, -0.25, 0.20))),
        "side.png": (ctr + Vector((8.2, -0.05, 0.25)), ctr),
    }
    render_studio(OUT_DIR, main_objs, views_spec=views, samples=28)

    # -----------------------------------------------------------------------
    # Build standalone P05_RidgeCap.glb (centered on its own bottom pivot (0,0,0), 2.000 m X span)
    # -----------------------------------------------------------------------
    reset_scene()
    bm_rc_s = bmesh.new()
    build_ridge_cap_geometry(bm_rc_s, -1.000, 1.000, y_c=0.0, z_base=0.0)
    obj_rc_s = new_mesh_obj("P05_RidgeCap_Slate", bm_rc_s)
    set_flat_or_smooth(obj_rc_s, smooth=False)

    bm_rc_b = bmesh.new()
    build_ridge_bronze_geometry(bm_rc_b, -1.000, 1.000, y_c=0.0, z_base=0.0)
    obj_rc_b = new_mesh_obj("P05_RidgeCap_Bronze", bm_rc_b)
    set_flat_or_smooth(obj_rc_b, smooth=False)

    rc_objs = [obj_rc_s, obj_rc_b]
    rc_min_z = min((o.matrix_world @ Vector(c)).z for o in rc_objs for c in o.bound_box)
    for o in rc_objs:
        for v in o.data.vertices:
            v.co.z -= rc_min_z
        o.data.update()
        build_dual_uvs(o, angle_deg=55.0, island_margin=0.018)

    bake_object_pbr(obj_rc_s, make_kaogong_slate_tile_proc("P05_RCS_Proc"), TEX_DIR, "P05_RidgeCap_Slate", metallic_val=0.0, albedo_res=1024, normal_res=1024, rough_res=512)
    bake_object_pbr(obj_rc_b, make_kaogong_bronze_proc("P05_RCB_Proc", dark_patina=True), TEX_DIR, "P05_RidgeCap_Bronze", metallic_val=0.85, albedo_res=1024, normal_res=1024, rough_res=512)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "P05_RidgeCap.blend"))
    export_glb(rc_objs, os.path.join(OUT_DIR, "P05_RidgeCap.glb"))

    # -----------------------------------------------------------------------
    # Build standalone P05_EndTile.glb (gable verge end-tile cap, pivot at X=0 attach seam, Z_min shifted identically)
    # -----------------------------------------------------------------------
    reset_scene()
    bm_et_s = bmesh.new()
    bm_et_b = bmesh.new()
    build_end_tile_geometry(bm_et_s, bm_et_b, x_attach=0.0)
    obj_et_s = new_mesh_obj("P05_EaveEndTile_Slate", bm_et_s)
    obj_et_b = new_mesh_obj("P05_EaveEndTile_Bronze", bm_et_b)
    set_flat_or_smooth(obj_et_s, smooth=False)
    set_flat_or_smooth(obj_et_b, smooth=False)

    et_objs = [obj_et_s, obj_et_b]
    for o in et_objs:
        for v in o.data.vertices:
            v.co.z -= min_z
        o.data.update()
        build_dual_uvs(o, angle_deg=55.0, island_margin=0.018)

    bake_object_pbr(obj_et_s, make_kaogong_slate_tile_proc("P05_ETS_Proc"), TEX_DIR, "P05_EaveEndTile_Slate", metallic_val=0.0, albedo_res=1024, normal_res=1024, rough_res=512)
    bake_object_pbr(obj_et_b, make_kaogong_bronze_proc("P05_ETB_Proc", dark_patina=True), TEX_DIR, "P05_EaveEndTile_Bronze", metallic_val=0.85, albedo_res=1024, normal_res=1024, rough_res=512)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "P05_EndTile.blend"))
    export_glb(et_objs, os.path.join(OUT_DIR, "P05_EndTile.glb"))

    # -----------------------------------------------------------------------
    # Render 4bay_span.png: 4 copies of P05.glb tiled across 8.000 m + P05_EndTile.glb on both ends
    # -----------------------------------------------------------------------
    reset_scene()
    bpy.ops.import_scene.gltf(filepath=os.path.join(OUT_DIR, "P05.glb"))
    base_bay = [o for o in bpy.data.objects if o.type == 'MESH']
    span_objs = []
    for bi, ox in enumerate((-3.0, -1.0, 1.0, 3.0)):
        for o in base_bay:
            if bi == 0:
                o.location.x += ox
                span_objs.append(o)
            else:
                dup = o.copy()
                dup.data = o.data
                dup.location = o.location + Vector((ox - (-3.0), 0.0, 0.0))
                bpy.context.scene.collection.objects.link(dup)
                span_objs.append(dup)

    bpy.ops.import_scene.gltf(filepath=os.path.join(OUT_DIR, "P05_EndTile.glb"))
    et_imp = [o for o in bpy.data.objects if o.type == 'MESH' and o not in span_objs]
    for o in et_imp:
        # +X end at X = +4.0
        o.location.x += 4.0
        span_objs.append(o)
        # Mirrored -X end at X = -4.0
        dup = o.copy()
        dup.data = o.data
        dup.location = Vector((-4.0, o.location.y, o.location.z))
        dup.scale = Vector((-1.0, 1.0, 1.0))
        bpy.context.scene.collection.objects.link(dup)
        span_objs.append(dup)

    span_views = {
        "4bay_span.png": (Vector((-8.4, -10.8, 4.4)), Vector((0.0, -0.1, 1.3))),
    }
    render_studio(OUT_DIR, span_objs, views_spec=span_views, samples=24)


if __name__ == "__main__":
    build_p05()
    print("P05 BUILD COMPLETE.", flush=True)
