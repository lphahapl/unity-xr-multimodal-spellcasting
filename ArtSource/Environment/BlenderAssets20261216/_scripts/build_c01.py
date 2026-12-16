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
    make_kaogong_elm_proc,
    make_kaogong_bronze_proc,
    make_kaogong_hemp_rope_proc,
    bake_object_pbr,
    export_glb,
    render_studio,
)

OUT_DIR = os.path.join(ROOT, "C01")
TEX_DIR = os.path.join(OUT_DIR, "textures")
GB04_FBX = r"D:\UnityProjects\NarutoVR-PICO\Assets\Art\Models\建筑\三进二期白盒\白盒04_工坊吊机偶架.fbx"

# Verified exact envelope from 白盒04_工坊吊机偶架.fbx:
# - Beam bottom maps to GB04 Z = 2.950 m (anchor local Z = 0.000)
# - Max X span <= 3.720 m -> built to exact 3.680 m (X in [-1.840, +1.840])
# - Front faces -Y in Blender (-Z in Unity)
# - Upper support posts meet beam at X = ±1.133 m (inner diagonal braces) & X = ±1.455 m (outer shoulders)
# - Lowest hanging pulley strictly Z >= -0.680 m (world Z >= 2.270 m, safely clearing automaton below Z = 2.220 m)


def add_tube_along_points(bm, pts, radius, segs=10, cap_ends=True):
    """Sweep a watertight circular tube along a 3D polyline using twist-free parallel transport (Bishop frame)."""
    rings = []
    n_pts = len(pts)
    prev_u = None
    for i, p in enumerate(pts):
        p = Vector(p)
        if i == 0:
            t = (Vector(pts[1]) - p).normalized()
        elif i == n_pts - 1:
            t = (p - Vector(pts[-2])).normalized()
        else:
            t = (Vector(pts[i + 1]) - Vector(pts[i - 1])).normalized()
        if prev_u is None:
            ref = Vector((0.0, 1.0, 0.0)) if abs(t.y) < 0.9 else Vector((1.0, 0.0, 0.0))
            u = t.cross(ref).normalized()
        else:
            u = prev_u - t * prev_u.dot(t)
            if u.length < 1e-6:
                ref = Vector((0.0, 1.0, 0.0)) if abs(t.y) < 0.9 else Vector((1.0, 0.0, 0.0))
                u = t.cross(ref).normalized()
            else:
                u.normalize()
        v = t.cross(u).normalized()
        prev_u = u
        ring = []
        for k in range(segs):
            ang = 2.0 * math.pi * k / segs
            offset = (u * math.cos(ang) + v * math.sin(ang)) * radius
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    for i in range(n_pts - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(segs):
            kn = (k + 1) % segs
            bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
    if cap_ends:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])


def add_grooved_sheave_wheel(bm, center, outer_r=0.178, groove_r=0.146, hub_r=0.056, width=0.082, segs=28):
    """Build a watertight lathe-revolved bronze pulley sheave wheel rotating around Y axis."""
    cx, cy, cz = center
    hw = width * 0.5
    # Closed cross-section profile in (r, y_local) plane (counter-clockwise)
    prof = [
        (hub_r * 0.45, -hw * 1.15),
        (hub_r,        -hw * 1.15),
        (hub_r,        -hw * 0.62),
        (groove_r - 0.015, -hw * 0.55),
        (outer_r,      -hw),
        (outer_r,      -hw * 0.68),
        (groove_r,     -hw * 0.30),
        (groove_r,      hw * 0.30),
        (outer_r,       hw * 0.68),
        (outer_r,       hw),
        (groove_r - 0.015,  hw * 0.55),
        (hub_r,         hw * 0.62),
        (hub_r,         hw * 1.15),
        (hub_r * 0.45,  hw * 1.15),
    ]
    n_p = len(prof)
    rings = []
    for s in range(segs):
        ang = 2.0 * math.pi * s / segs
        ca, sa = math.cos(ang), math.sin(ang)
        ring = []
        for r, yl in prof:
            ring.append(bm.verts.new((cx + r * ca, cy + yl, cz + r * sa)))
        rings.append(ring)

    for s in range(segs):
        sn = (s + 1) % segs
        r0, r1 = rings[s], rings[sn]
        for i in range(n_p):
            j = (i + 1) % n_p
            bm.faces.new((r0[i], r0[j], r1[j], r1[i]))

    # Add 6 structural radial bronze spokes inside the recessed web for crisp Mohist mechanical detail
    for k in range(6):
        ang = math.radians(k * 60.0)
        rot = Euler((0.0, ang, 0.0), 'XYZ')
        add_beveled_box(bm, (cx, cy, cz), (outer_r * 1.60, width * 0.36, 0.024), bevel_width=0.003, segments=1, rot_euler=rot)


def add_ratchet_gear(bm, center, root_r=0.125, tip_r=0.158, width=0.036, n_teeth=16):
    """Build a watertight Mohist toothed bronze ratchet wheel around X axis (winch drum axis)."""
    cx, cy, cz = center
    hw = width * 0.5
    pts_2d = []
    for i in range(n_teeth):
        a0 = 2.0 * math.pi * i / n_teeth
        a1 = 2.0 * math.pi * (i + 0.22) / n_teeth
        a2 = 2.0 * math.pi * (i + 0.80) / n_teeth
        pts_2d.append((root_r * math.cos(a0), root_r * math.sin(a0)))
        pts_2d.append((tip_r * math.cos(a1), tip_r * math.sin(a1)))
        pts_2d.append((root_r * math.cos(a2), root_r * math.sin(a2)))
    v_l = [bm.verts.new((cx - hw, cy + py, cz + pz)) for py, pz in pts_2d]
    v_r = [bm.verts.new((cx + hw, cy + py, cz + pz)) for py, pz in pts_2d]
    n = len(pts_2d)
    bm.faces.new(list(reversed(v_l)))
    bm.faces.new(v_r)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v_l[i], v_l[j], v_r[j], v_r[i]))


def build_c01():
    reset_scene()
    os.makedirs(OUT_DIR, exist_ok=True)
    os.makedirs(TEX_DIR, exist_ok=True)

    # -----------------------------------------------------------------------
    # 1. C01_ElmCrossbeam (smoked ancient elm crossbeam + stepped mortise-tenon ends)
    # Total X span = exact 3.680 m (X in [-1.840, +1.840] <= 3.720 m hard cap)
    # -----------------------------------------------------------------------
    bm_beam = bmesh.new()
    # Main beam trunk: X in [-1.520, +1.520], Y in [-0.145, +0.145], Z in [0.000, +0.340]
    add_beveled_box(bm_beam, (0.0, 0.0, 0.170), (3.040, 0.290, 0.340), bevel_width=0.015, segments=1)
    # Upper reinforcing dorsal spine timber (脊梁叠木): Z in [0.325, +0.425]
    add_beveled_box(bm_beam, (0.0, 0.0, 0.375), (2.560, 0.215, 0.100), bevel_width=0.012, segments=1)

    # Symmetrical traditional Mohist stepped mortise-and-tenon beam ends (榆梁榫头)
    for sx in (-1.0, 1.0):
        # Step 1 haunch shoulder: |X| in [1.51, 1.69]
        add_beveled_box(bm_beam, (sx * 1.600, 0.0, 0.190), (0.180, 0.230, 0.260), bevel_width=0.010, segments=1)
        # Step 2 protruding locking tenon tongue: |X| in [1.68, 1.840] -> exact ±1.840 m!
        add_beveled_box(bm_beam, (sx * 1.760, 0.0, 0.200), (0.160, 0.145, 0.175), bevel_width=0.008, segments=1)
        # Vertical tapered wooden locking wedge (榫销木楔) seated through the tenon tongue
        add_beveled_box(bm_beam, (sx * 1.745, 0.0, 0.205), (0.036, 0.195, 0.270), bevel_width=0.005, segments=1)
        # Underside mortise seat saddles aligning with GB04 posts at ±1.133 m and ±1.455 m
        add_beveled_box(bm_beam, (sx * 1.133, 0.0, -0.028), (0.180, 0.260, 0.068), bevel_width=0.008, segments=1)
        add_beveled_box(bm_beam, (sx * 1.455, 0.0, -0.025), (0.190, 0.270, 0.064), bevel_width=0.008, segments=1)

    # Counterweight tie-off timber horn cleat on -X underside (X = -0.68) for hoist rope belaying
    add_beveled_box(bm_beam, (-0.68, 0.0, -0.055), (0.28, 0.21, 0.12), bevel_width=0.008, segments=1)
    add_beveled_box(bm_beam, (-0.68, -0.11, -0.085), (0.36, 0.09, 0.075), bevel_width=0.008, segments=1)

    obj_beam = new_mesh_obj("C01_ElmCrossbeam", bm_beam)
    set_flat_or_smooth(obj_beam, smooth=False)

    # -----------------------------------------------------------------------
    # 2. C01_CheekPlatePulley (independent dual timber cheek-plate block + winch drum housing)
    # Central pulley centered at X = 0, lowest Z >= -0.640 m (safely clearing automaton below -0.730 m)
    # -----------------------------------------------------------------------
    bm_cheek = bmesh.new()
    # Dual front & rear heavy elm cheek plates straddling the crossbeam and descending around the sheave
    # Sheave center is at (0.0, 0.0, -0.340)
    for sy in (-0.115, +0.115):
        # Upper beam-clamping yoke ears (Y = ±0.115 -> wait, outside beam Y=±0.145 -> put upper clamps at ±0.165 and tapered inner cheeks at ±0.088!)
        # Actually build authentic stepped mortised cheek plates: upper saddle grabs beam sides (±0.155), lower block flanks sheave (±0.082)!
        pass

    # Upper clamping side cheeks embracing beam at Y = ±0.168
    for sy in (-1.0, 1.0):
        add_beveled_box(bm_cheek, (0.0, sy * 0.168, 0.145), (0.460, 0.052, 0.360), bevel_width=0.008, segments=1)
        # Main lower pulley cheek plates (夹板) with side stanchions framing the bronze sheave (ZERO coplanar overlap!)
        add_beveled_box(bm_cheek, (-0.155, sy * 0.078, -0.285), (0.110, 0.054, 0.610), bevel_width=0.010, segments=1)
        add_beveled_box(bm_cheek, ( 0.155, sy * 0.078, -0.285), (0.110, 0.054, 0.610), bevel_width=0.010, segments=1)
        # Top & bottom cross-ties strictly between stanchions (X in [-0.099, +0.099], zero coplanar overlap!)
        add_beveled_box(bm_cheek, (0.0, sy * 0.078, -0.045), (0.198, 0.050, 0.105), bevel_width=0.008, segments=1)
        add_beveled_box(bm_cheek, (0.0, sy * 0.078, -0.545), (0.198, 0.050, 0.090), bevel_width=0.008, segments=1)
        # Central horizontal axle-bearing bridge + rounded axle boss (slightly recessed thickness so zero coplanar overlap)
        add_beveled_box(bm_cheek, (0.0, sy * 0.078, -0.340), (0.198, 0.046, 0.110), bevel_width=0.008, segments=1)
        add_cylinder(bm_cheek, (0.0, sy * 0.084, -0.340), 0.092, 0.092, 0.052, segments=18, axis='Y', bevel_caps=0.006)
    # Cross-spacer bridge blocks inside pulley housing (top throat & bottom guard bar; bottom at Z = -0.605)
    add_beveled_box(bm_cheek, (0.0, 0.0, -0.045), (0.400, 0.115, 0.090), bevel_width=0.008, segments=1)
    add_beveled_box(bm_cheek, (-0.165, 0.0, -0.560), (0.085, 0.115, 0.085), bevel_width=0.006, segments=1)
    add_beveled_box(bm_cheek, ( 0.165, 0.0, -0.560), (0.085, 0.115, 0.085), bevel_width=0.006, segments=1)

    # Offset winch drum hanging timber cheek brackets at X = +0.365 and X = +0.915 (generous 100mm clearance from right GB04 diagonal brace!)
    winch_z = -0.245
    winch_x0, winch_x1 = 0.405, 0.875
    winch_cx = 0.5 * (winch_x0 + winch_x1)  # 0.640
    for wx in (winch_x0 - 0.042, winch_x1 + 0.042):
        # Bracket hanging from main beam down to winch axle at Z = -0.245
        add_beveled_box(bm_cheek, (wx, 0.0, -0.145), (0.078, 0.250, 0.340), bevel_width=0.008, segments=1)
        # Upper clamp ears grabbing crossbeam top/sides
        add_beveled_box(bm_cheek, (wx, 0.0, 0.175), (0.088, 0.335, 0.365), bevel_width=0.008, segments=1)
        add_cylinder(bm_cheek, (wx, 0.0, winch_z), 0.125, 0.125, 0.082, segments=18, axis='X', bevel_caps=0.006)

    # Hardwood winch barrel core & flanged end cheeks (inside rope coils)
    add_cylinder(bm_cheek, (winch_cx, 0.0, winch_z), 0.095, 0.095, (winch_x1 - winch_x0), segments=20, axis='X', bevel_caps=0.004)
    add_cylinder(bm_cheek, (winch_x0 + 0.018, 0.0, winch_z), 0.148, 0.148, 0.032, segments=22, axis='X', bevel_caps=0.005)
    add_cylinder(bm_cheek, (winch_x1 - 0.018, 0.0, winch_z), 0.148, 0.148, 0.032, segments=22, axis='X', bevel_caps=0.005)

    obj_cheek = new_mesh_obj("C01_CheekPlatePulley", bm_cheek)
    set_flat_or_smooth(obj_cheek, angle_deg=40.0)

    # -----------------------------------------------------------------------
    # 3. C01_RopeWinchDrum (helical wound hemp rope coils on winch drum + hoist lead line over sheave)
    # -----------------------------------------------------------------------
    bm_rope = bmesh.new()
    rope_r = 0.0175
    drum_coil_r = 0.114
    # Layer 1 helical coil tightly wrapped along X from winch_x0+0.042 to winch_x1-0.042 (11 turns)
    n_turns = 11
    x_start = winch_x0 + 0.044
    x_end = winch_x1 - 0.044
    pts_helix = []
    steps_per_turn = 18
    total_steps = n_turns * steps_per_turn
    for i in range(total_steps + 1):
        t = i / total_steps
        ang = t * n_turns * 2.0 * math.pi
        px = x_start + t * (x_end - x_start)
        py = math.cos(ang) * drum_coil_r
        pz = winch_z + math.sin(ang) * drum_coil_r
        pts_helix.append((px, py, pz))
    add_tube_along_points(bm_rope, pts_helix, radius=rope_r, segs=10, cap_ends=True)

    # Layer 2 partial overwrap (4 turns in middle for authentic loaded-winch bulk)
    pts_helix2 = []
    n_turns2 = 4
    total_steps2 = n_turns2 * steps_per_turn
    for i in range(total_steps2 + 1):
        t = i / total_steps2
        ang = t * n_turns2 * 2.0 * math.pi + 0.6
        px = (x_start + 0.09) + t * ((x_end - 0.09) - (x_start + 0.09))
        py = math.cos(ang) * (drum_coil_r + rope_r * 1.65)
        pz = winch_z + math.sin(ang) * (drum_coil_r + rope_r * 1.65)
        pts_helix2.append((px, py, pz))
    add_tube_along_points(bm_rope, pts_helix2, radius=rope_r * 0.96, segs=10, cap_ends=True)

    # Taut hemp hoist rope running from winch drum top -> into central pulley sheave groove -> curving down toward hoist hook throat
    # Keep lowest rope end at Z = -0.635 (>= -0.680 m, never colliding with hanging automaton!)
    sheave_z = -0.340
    groove_r = 0.156
    pts_lead = [
        (x_start + 0.04, 0.0, winch_z + drum_coil_r + 0.004),
        (0.28, 0.0, -0.155),
        (0.11, 0.0, sheave_z + groove_r + 0.005),
    ]
    # Arc smoothly around the top/left side of the central bronze sheave wheel (from angle +55 deg over +90 to +190 deg)
    for k in range(13):
        ang = math.radians(55.0 + k * (135.0 / 12.0))
        pts_lead.append((math.cos(ang) * groove_r, 0.0, sheave_z + math.sin(ang) * groove_r))
    # Short terminated vertical tail hanging neatly inside the cheek-plate throat (ends at Z = -0.625)
    pts_lead.append((-groove_r * 0.96, 0.0, -0.520))
    pts_lead.append((-groove_r * 0.92, 0.0, -0.625))
    add_tube_along_points(bm_rope, pts_lead, radius=rope_r * 0.98, segs=10, cap_ends=True)

    # Secondary belay rope wrapping from the left tie-off horn cleat up onto the beam
    pts_belay = [
        (-0.74, -0.11, -0.055),
        (-0.62, -0.12, -0.055),
        (-0.62, -0.12, -0.115),
        (-0.74, -0.11, -0.115),
        (-0.74, -0.06, -0.060),
    ]
    add_tube_along_points(bm_rope, pts_belay, radius=0.013, segs=8, cap_ends=True)

    obj_rope = new_mesh_obj("C01_RopeWinchDrum", bm_rope)
    set_flat_or_smooth(obj_rope, smooth=True)

    # -----------------------------------------------------------------------
    # 4. C01_BronzeAxlePins (grooved bronze sheave wheel, bronze axle shafts,
    #    ratchet gear + locking pawl, capstan crank spokes, beam-wrap bronze straps & cotter pins)
    # -----------------------------------------------------------------------
    bm_bronze = bmesh.new()

    # Central grooved spoked bronze pulley sheave wheel at (0, 0, -0.340)
    add_grooved_sheave_wheel(bm_bronze, (0.0, 0.0, sheave_z), outer_r=0.180, groove_r=0.146, hub_r=0.056, width=0.080, segs=28)

    # Central pulley bronze axle shaft + washers + cotter pins protruding cleanly through both cheek plates
    add_cylinder(bm_bronze, (0.0, 0.0, sheave_z), 0.032, 0.032, 0.305, segments=18, axis='Y', bevel_caps=0.004)
    for sy in (-0.118, +0.118):
        add_cylinder(bm_bronze, (0.0, sy, sheave_z), 0.058, 0.058, 0.018, segments=18, axis='Y', bevel_caps=0.003)
    for sy in (-0.138, +0.138):
        # Vertical bronze cotter locking pin through axle ends
        add_beveled_box(bm_bronze, (0.0, sy, sheave_z), (0.016, 0.016, 0.095), bevel_width=0.003, segments=1)

    # Bottom bronze pulley shackle yoke & guard strap (lowest point Z = -0.665 m >= -0.680 m!)
    add_beveled_box(bm_bronze, (0.0, 0.0, -0.608), (0.435, 0.228, 0.024), bevel_width=0.004, segments=1)
    add_cylinder(bm_bronze, (0.0, 0.0, -0.642), 0.024, 0.024, 0.050, segments=14, axis='Y', bevel_caps=0.003)

    # Bronze cheek-plate clamping straps & bolt pins around central pulley
    for sx in (-0.175, +0.175):
        add_beveled_box(bm_bronze, (sx, 0.0, 0.145), (0.048, 0.405, 0.375), bevel_width=0.004, segments=1)
        add_cylinder(bm_bronze, (sx, 0.0, -0.045), 0.018, 0.018, 0.255, segments=12, axis='Y', bevel_caps=0.003)
        add_cylinder(bm_bronze, (sx, 0.0, -0.555), 0.018, 0.018, 0.255, segments=12, axis='Y', bevel_caps=0.003)

    # Winch drum heavy bronze axle shaft + toothed ratchet gear + locking pawl + capstan crank spokes
    add_cylinder(bm_bronze, (winch_cx + 0.055, 0.0, winch_z), 0.030, 0.030, 0.840, segments=18, axis='X', bevel_caps=0.004)
    # Axle washers & cotter pin on -X side of winch
    add_cylinder(bm_bronze, (winch_x0 - 0.092, 0.0, winch_z), 0.056, 0.056, 0.018, segments=18, axis='X', bevel_caps=0.003)
    add_beveled_box(bm_bronze, (winch_x0 - 0.112, 0.0, winch_z), (0.016, 0.016, 0.092), bevel_width=0.003, segments=1)

    # Toothed bronze ratchet gear right beside left winch bracket (X = winch_x0 - 0.005)
    add_ratchet_gear(bm_bronze, (winch_x0 - 0.010, 0.0, winch_z), root_r=0.118, tip_r=0.150, width=0.032, n_teeth=16)
    # Pivoting bronze locking pawl engaging the top of the ratchet wheel (facing front -Y)
    add_beveled_box(bm_bronze, (winch_x0 - 0.010, -0.095, winch_z + 0.145), (0.030, 0.145, 0.032), bevel_width=0.004, segments=1, rot_euler=Euler((math.radians(-22.0), 0.0, 0.0), 'XYZ'))
    add_cylinder(bm_bronze, (winch_x0 - 0.010, -0.148, winch_z + 0.165), 0.016, 0.016, 0.075, segments=12, axis='X', bevel_caps=0.002)

    # Bronze capstan spokes / manual hand-winch wheel on +X end (X = +1.05, clear of right post at +1.081!)
    hub_x = winch_x1 + 0.098  # 1.043 m (clear of post at 1.081!)
    add_cylinder(bm_bronze, (hub_x, 0.0, winch_z), 0.062, 0.062, 0.056, segments=18, axis='X', bevel_caps=0.004)
    for k in range(4):
        ang = math.radians(k * 90.0 + 45.0)
        dy = math.cos(ang) * 0.135
        dz = math.sin(ang) * 0.135
        rot = Euler((ang, 0.0, 0.0), 'XYZ')
        add_beveled_box(bm_bronze, (hub_x, dy * 0.65, winch_z + dz * 0.65), (0.026, 0.175, 0.028), bevel_width=0.004, segments=1, rot_euler=rot)
        # Bronze handle knob at spoke end
        add_cylinder(bm_bronze, (hub_x, dy, winch_z + dz), 0.022, 0.022, 0.044, segments=12, axis='X', bevel_caps=0.003)

    # Structural aged-bronze beam-joint reinforcement collars at post interfaces (±1.455, ±1.133) & beam ends
    for sx in (-1.0, 1.0):
        for cx in (1.455, 1.133):
            add_beveled_box(bm_bronze, (sx * cx, 0.0, 0.172), (0.068, 0.312, 0.362), bevel_width=0.005, segments=1)
            # Through-bolts on front/rear face
            add_cylinder(bm_bronze, (sx * cx, 0.0, 0.255), 0.016, 0.016, 0.342, segments=12, axis='Y', bevel_caps=0.003)
            add_cylinder(bm_bronze, (sx * cx, 0.0, 0.085), 0.016, 0.016, 0.342, segments=12, axis='Y', bevel_caps=0.003)
        # Bronze collar sleeve wrapping the shoulder before the tenon tail
        add_beveled_box(bm_bronze, (sx * 1.545, 0.0, 0.188), (0.055, 0.252, 0.282), bevel_width=0.005, segments=1)

    # Bronze straps clamping the winch brackets onto the main beam
    for wx in (winch_x0 - 0.042, winch_x1 + 0.042):
        add_beveled_box(bm_bronze, (wx, 0.0, 0.175), (0.042, 0.352, 0.382), bevel_width=0.004, segments=1)

    obj_bronze = new_mesh_obj("C01_BronzeAxlePins", bm_bronze)
    set_flat_or_smooth(obj_bronze, angle_deg=40.0)

    objs = [obj_beam, obj_cheek, obj_rope, obj_bronze]
    for o in objs:
        build_dual_uvs(o, angle_deg=55.0, island_margin=0.016)

    # Bake 2K Cycles PBR maps for each sub-object
    bake_object_pbr(obj_beam, make_kaogong_elm_proc("C01_Beam_Proc", grain_axis='X'), TEX_DIR, "C01_ElmCrossbeam", metallic_val=0.0, albedo_res=2048, normal_res=2048, rough_res=1024)
    bake_object_pbr(obj_cheek, make_kaogong_elm_proc("C01_Cheek_Proc", grain_axis='Z'), TEX_DIR, "C01_CheekPlatePulley", metallic_val=0.0, albedo_res=2048, normal_res=2048, rough_res=1024)
    bake_object_pbr(obj_rope, make_kaogong_hemp_rope_proc("C01_Rope_Proc"), TEX_DIR, "C01_RopeWinchDrum", metallic_val=0.0, albedo_res=2048, normal_res=2048, rough_res=1024)
    bake_object_pbr(obj_bronze, make_kaogong_bronze_proc("C01_Bronze_Proc", dark_patina=False), TEX_DIR, "C01_BronzeAxlePins", metallic_val=0.85, albedo_res=2048, normal_res=2048, rough_res=1024)

    # Save C01.blend & export C01.glb
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "C01.blend"))
    export_glb(objs, os.path.join(OUT_DIR, "C01.glb"))

    # Render standalone C01 views (pulled back cleanly so both stepped mortise-tenon ends X=±1.840 are fully in frame!)
    ctr = Vector((0.0, 0.0, -0.04))
    views = {
        "preview.png": (Vector((-2.35, -4.35, 0.80)), ctr),
        "rear.png": (Vector((2.45, 4.35, 0.70)), ctr),
        "below.png": (Vector((1.55, -3.75, -1.95)), ctr + Vector((0.10, 0.0, -0.12))),
    }
    render_studio(OUT_DIR, objs, views_spec=views, samples=28)

    # -----------------------------------------------------------------------
    # Render gb04_fit.png: superimpose C01 at Z = +2.950 m on imported GB04 FBX
    # -----------------------------------------------------------------------
    reset_scene()
    bpy.ops.import_scene.fbx(filepath=GB04_FBX)
    gb04_objs = [o for o in bpy.data.objects if o.type == 'MESH']
    mat_ref = bpy.data.materials.new("GB04_ClayRef")
    mat_ref.use_nodes = True
    bsdf_r = mat_ref.node_tree.nodes["Principled BSDF"]
    bsdf_r.inputs["Base Color"].default_value = (0.32, 0.34, 0.36, 1.0)
    bsdf_r.inputs["Roughness"].default_value = 0.85
    for o in gb04_objs:
        o.data.materials.clear()
        o.data.materials.append(mat_ref)

    bpy.ops.import_scene.gltf(filepath=os.path.join(OUT_DIR, "C01.glb"))
    c01_imp = [o for o in bpy.data.objects if o.type == 'MESH' and o not in gb04_objs]
    for o in c01_imp:
        o.location.z += 2.950

    all_fit = gb04_objs + c01_imp
    fit_views = {
        "gb04_fit.png": (Vector((-2.65, -4.85, 2.85)), Vector((0.0, 0.0, 2.35))),
    }
    render_studio(OUT_DIR, all_fit, views_spec=fit_views, samples=24)


if __name__ == "__main__":
    build_c01()
    print("C01 BUILD COMPLETE.", flush=True)
