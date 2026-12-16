import math
import os
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

PROJECT_ROOT = Path(r"D:\UnityProjects\NarutoVR-PICO")
ARCH_MODEL_DIR = PROJECT_ROOT / "Assets" / "Art" / "Models" / "机关" / "太仪考场"
ARCH_TEX_DIR = ARCH_MODEL_DIR / "Textures"
VFX_MESH_DIR = PROJECT_ROOT / "Assets" / "Art" / "VFX" / "TaiyiBoss" / "Meshes"
BLEND_OUT = Path(__file__).resolve().parent / "TaiyiArenaAssets.blend"

ARCH_MODEL_DIR.mkdir(parents=True, exist_ok=True)
ARCH_TEX_DIR.mkdir(parents=True, exist_ok=True)
VFX_MESH_DIR.mkdir(parents=True, exist_ok=True)

TEX_SIZE = 1024
HALF = TEX_SIZE // 2


# ---------------------------------------------------------------------------
# Procedural Mohist 2x2 Atlas Texture Generation (1024x1024 PNGs)
# Q0 top-left:    Dark Basalt Stone (Q_STONE)
# Q1 top-right:   Aged Verdigris Patina Bronze (Q_BRONZE)
# Q2 bottom-left: Oiled Oak Timber (Q_TIMBER)
# Q3 bottom-right:Yunlei Cloud-Thunder Carved Bronze Relief (Q_RELIEF)
# ---------------------------------------------------------------------------
def _tile_noise(shape, seed, octaves=(4, 12, 32, 64)):
    rng = np.random.default_rng(seed)
    h, w = shape
    acc = np.zeros((h, w), dtype=np.float32)
    amp = 0.55
    for res in octaves:
        grid = rng.random((res, res), dtype=np.float32)
        ys = (np.arange(h, dtype=np.float32) / h) * res
        xs = (np.arange(w, dtype=np.float32) / w) * res
        y0 = np.floor(ys).astype(np.int32) % res
        x0 = np.floor(xs).astype(np.int32) % res
        y1 = (y0 + 1) % res
        x1 = (x0 + 1) % res
        fy = (ys - np.floor(ys))[:, None]
        fx = (xs - np.floor(xs))[None, :]
        sy = fy * fy * (3.0 - 2.0 * fy)
        sx = fx * fx * (3.0 - 2.0 * fx)
        c00 = grid[y0[:, None], x0[None, :]]
        c10 = grid[y0[:, None], x1[None, :]]
        c01 = grid[y1[:, None], x0[None, :]]
        c11 = grid[y1[:, None], x1[None, :]]
        val = (c00 * (1 - sx) + c10 * sx) * (1 - sy) + (c01 * (1 - sx) + c11 * sx) * sy
        acc += val * amp
        amp *= 0.5
    acc -= acc.min()
    if acc.max() > 1e-6:
        acc /= acc.max()
    return acc


def _yunlei_relief(n):
    """Sharp geometric Warring-States Yunlei spiral fret height field in [0, 1]."""
    y, x = np.mgrid[0:n, 0:n].astype(np.float32) / n
    # Repeat 4x4 motif cells per 512px quadrant
    u = (x * 4.0) % 1.0 - 0.5
    v = (y * 4.0) % 1.0 - 0.5
    au, av = np.abs(u), np.abs(v)
    ring1 = ((np.maximum(au, av) > 0.34) & (np.maximum(au, av) < 0.44)).astype(np.float32)
    ring2 = ((np.maximum(au, av) > 0.16) & (np.maximum(au, av) < 0.25)).astype(np.float32)
    notch1 = ((au < 0.07) & (v > 0.16) & (v < 0.44)).astype(np.float32)
    notch2 = ((av < 0.07) & (u < -0.16) & (u > -0.36)).astype(np.float32)
    center_stud = (np.maximum(au, av) < 0.08).astype(np.float32)
    pattern = np.clip(ring1 - notch1 + ring2 - notch2 + center_stud, 0.0, 1.0)
    # Soften 1px edges for smooth normal bevel
    blurred = (
        pattern
        + np.roll(pattern, 1, 0) + np.roll(pattern, -1, 0)
        + np.roll(pattern, 1, 1) + np.roll(pattern, -1, 1)
    ) / 5.0
    return blurred


_CACHED_MAPS = None


def _compute_atlas_maps():
    global _CACHED_MAPS
    if _CACHED_MAPS is not None:
        return _CACHED_MAPS
    q = HALF
    col = np.zeros((TEX_SIZE, TEX_SIZE, 4), dtype=np.float32)
    col[..., 3] = 1.0
    height = np.zeros((TEX_SIZE, TEX_SIZE), dtype=np.float32)
    met = np.zeros((TEX_SIZE, TEX_SIZE), dtype=np.float32)
    smooth = np.zeros((TEX_SIZE, TEX_SIZE), dtype=np.float32)

    # Note: Unity/Blender image coordinates have row 0 = bottom (v=0), row TEX_SIZE-1 = top (v=1).
    # Q0 (Top-Left: v in [0.5, 1.0], u in [0.0, 0.5]) -> rows [HALF:, :HALF]
    n_stone = _tile_noise((q, q), 101)
    fleck = _tile_noise((q, q), 102, (16, 48, 96))
    # Subtle ashlar mortar joint lines
    yy, xx = np.mgrid[0:q, 0:q]
    seam = ((yy % 128 < 3) | (((xx + (yy // 128) * 64) % 128) < 3)).astype(np.float32)
    c_stone = np.stack([
        0.22 + 0.09 * n_stone - 0.05 * seam,
        0.25 + 0.09 * n_stone - 0.05 * seam,
        0.28 + 0.10 * n_stone - 0.05 * seam,
    ], axis=-1)
    col[q:, :q, :3] = np.clip(c_stone, 0.05, 0.95)
    height[q:, :q] = 0.5 + 0.35 * n_stone + 0.12 * fleck - 0.28 * seam
    met[q:, :q] = 0.02
    smooth[q:, :q] = 0.18 + 0.18 * n_stone - 0.08 * seam

    # Q1 (Top-Right: v in [0.5, 1.0], u in [0.5, 1.0]) -> rows [HALF:, HALF:]
    # Aged Patina Verdigris Bronze
    n_brz = _tile_noise((q, q), 202)
    patina = _tile_noise((q, q), 203, (6, 16, 40))
    patina_mask = np.clip((patina - 0.36) * 2.2, 0.0, 1.0)
    bronze_rgb = np.stack([
        0.34 + 0.14 * n_brz,
        0.27 + 0.11 * n_brz,
        0.16 + 0.07 * n_brz,
    ], axis=-1)
    verdigris_rgb = np.stack([
        0.16 + 0.08 * n_brz,
        0.36 + 0.10 * n_brz,
        0.31 + 0.09 * n_brz,
    ], axis=-1)
    c_brz = bronze_rgb * (1.0 - patina_mask[..., None]) + verdigris_rgb * patina_mask[..., None]
    col[q:, q:, :3] = np.clip(c_brz, 0.04, 0.95)
    height[q:, q:] = 0.45 + 0.25 * n_brz + 0.12 * patina_mask
    met[q:, q:] = 0.86 - 0.48 * patina_mask
    smooth[q:, q:] = 0.60 - 0.28 * patina_mask + 0.08 * n_brz

    # Q2 (Bottom-Left: v in [0.0, 0.5], u in [0.0, 0.5]) -> rows [:HALF, :HALF]
    # Oiled Dark Pre-Qin Oak Timber (grain along Y/V)
    grain_base = _tile_noise((q, q), 303, (4, 8, 24))
    grain = 0.5 + 0.5 * np.sin((xx / float(q)) * 75.0 + grain_base * 9.0)
    fine = _tile_noise((q, q), 304, (16, 64))
    c_wood = np.stack([
        0.17 + 0.11 * grain + 0.04 * fine,
        0.11 + 0.07 * grain + 0.03 * fine,
        0.07 + 0.04 * grain + 0.02 * fine,
    ], axis=-1)
    col[:q, :q, :3] = np.clip(c_wood, 0.03, 0.90)
    height[:q, :q] = 0.4 + 0.22 * grain + 0.14 * fine
    met[:q, :q] = 0.0
    smooth[:q, :q] = 0.24 + 0.14 * grain

    # Q3 (Bottom-Right: v in [0.0, 0.5], u in [0.5, 1.0]) -> rows [:HALF, HALF:]
    # Carved Warring-States Yunlei Cloud-Thunder Relief Bronze
    rel = _yunlei_relief(q)
    n_rel = _tile_noise((q, q), 404, (8, 32))
    c_rel = np.stack([
        0.21 + 0.33 * rel + 0.07 * n_rel,
        0.24 + 0.24 * rel + 0.06 * n_rel,
        0.19 + 0.11 * rel + 0.04 * n_rel,
    ], axis=-1)
    col[:q, q:, :3] = np.clip(c_rel, 0.04, 0.95)
    height[:q, q:] = 0.25 + 0.65 * rel + 0.08 * n_rel
    met[:q, q:] = 0.48 + 0.44 * rel
    smooth[:q, q:] = 0.34 + 0.38 * rel

    # Compute tangent-space normal map from height
    dy, dx = np.gradient(height)
    strength = 4.5
    nx = -dx * strength
    ny = -dy * strength
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nrm = np.zeros((TEX_SIZE, TEX_SIZE, 4), dtype=np.float32)
    nrm[..., 0] = (nx * inv_len) * 0.5 + 0.5
    nrm[..., 1] = (ny * inv_len) * 0.5 + 0.5
    nrm[..., 2] = (nz * inv_len) * 0.5 + 0.5
    nrm[..., 3] = 1.0

    # MetallicSmoothness (R=G=B=Metallic, A=Smoothness)
    ms = np.zeros((TEX_SIZE, TEX_SIZE, 4), dtype=np.float32)
    ms[..., 0] = met
    ms[..., 1] = met
    ms[..., 2] = met
    ms[..., 3] = np.clip(smooth, 0.05, 0.95)
    _CACHED_MAPS = (col, nrm, ms)
    return _CACHED_MAPS


def generate_atlas_textures(tex_dir: Path, prefix: str):
    col, nrm, ms = _compute_atlas_maps()

    def save_rgba(arr, filename, colorspace):
        out_path = tex_dir / filename
        img = bpy.data.images.new(filename, width=TEX_SIZE, height=TEX_SIZE, alpha=True, float_buffer=False)
        img.colorspace_settings.name = colorspace
        img.pixels.foreach_set(np.clip(arr, 0.0, 1.0).ravel())
        img.filepath_raw = str(out_path)
        img.file_format = "PNG"
        img.save()
        bpy.data.images.remove(img)

    save_rgba(col, f"{prefix}_颜色.png", "sRGB")
    save_rgba(nrm, f"{prefix}_法线.png", "Non-Color")
    save_rgba(ms, f"{prefix}_金属光滑.png", "Non-Color")


# ---------------------------------------------------------------------------
# BMesh Geometry & UV-Atlas Helpers
# Note: All functions construct in Unity-like coords? NO: construct directly in
# Blender coords where X_bl = -X_u, Y_bl = -Z_u, Z_bl = Y_u?
# Wait: FBX export uses axis_forward='-Z', axis_up='Y' so:
# Blender (bx, by, bz) -> Unity (bx, bz, by) when right-handed rotation is applied?
# Let's check: Blender R_x(-90 deg):
#   (x, y, z) -> (x, z, -y)!
# Let's double check: rotating +Z_bl by -90 deg around X gives +Y_unity!
# Rotating -Y_bl by -90 deg around X gives +Z_unity!
# Rotating +X_bl by -90 deg around X gives +X_unity!
# Therefore: Blender(x_u, -z_u, y_u) -> Unity(x_u, y_u, z_u) exact!
# Let's provide a tiny converter u2b(x, y, z) -> Vector((x, -z, y))!
# ---------------------------------------------------------------------------
QUAD_BOUNDS = {
    "stone":  (0.03, 0.47, 0.53, 0.97),
    "bronze": (0.53, 0.97, 0.53, 0.97),
    "timber": (0.03, 0.47, 0.03, 0.47),
    "relief": (0.53, 0.97, 0.03, 0.47),
}


def u2b(x, y, z):
    return Vector((x, -z, y))


def assign_quad_box_uv(bm, uv_layer, faces, quad_key, uv_scale=0.35):
    u0, u1, v0, v1 = QUAD_BOUNDS[quad_key]
    du, dv = u1 - u0, v1 - v0
    for f in faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            p = loop.vert.co
            if az >= ax and az >= ay:
                ru, rv = p.x * uv_scale, p.y * uv_scale
            elif ax >= ay and ax >= az:
                ru, rv = p.y * uv_scale, p.z * uv_scale
            else:
                ru, rv = p.x * uv_scale, p.z * uv_scale
            u = u0 + ((ru % 1.0) * du)
            v = v0 + ((rv % 1.0) * dv)
            loop[uv_layer].uv = (u, v)


def add_beveled_box(bm, uv_layer, center_u, size_u, quad_key, rot_u=(0.0, 0.0, 0.0), bevel_w=0.025, smooth=False):
    sx, sy, sz = size_u
    mat_rot = Euler((math.radians(rot_u[0]), math.radians(-rot_u[2]), math.radians(rot_u[1])), 'XYZ').to_matrix().to_4x4()
    mat_loc = Matrix.Translation(u2b(*center_u))
    pre_faces = set(bm.faces)
    res = bmesh.ops.create_cube(bm, size=1.0)
    verts = res["verts"]
    for v in verts:
        v.co = u2b(v.co.x * sx, v.co.y * sy, v.co.z * sz)
    edges = list({e for v in verts for f in v.link_faces for e in f.edges})
    if bevel_w > 0.001 and min(sx, sy, sz) > bevel_w * 3.0:
        bmesh.ops.bevel(bm, geom=edges, offset=bevel_w, segments=1, affect='EDGES', clamp_overlap=True)
    faces = [f for f in bm.faces if f not in pre_faces and f.is_valid]
    all_verts = list({v for f in faces for v in f.verts})
    bmesh.ops.transform(bm, matrix=mat_loc @ mat_rot, verts=all_verts)
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    for f in faces:
        f.smooth = smooth
    assign_quad_box_uv(bm, uv_layer, faces, quad_key)
    return faces


def add_lathe_y(bm, uv_layer, center_xz_u, profile_ry, segs, quad_key, smooth=True, uv_scale=0.45):
    """profile_ry: list of (radius, unity_y). Ends capped automatically."""
    cx, cz = center_xz_u
    u0, u1, v0, v1 = QUAD_BOUNDS[quad_key]
    du, dv = u1 - u0, v1 - v0
    rings = []
    for r, y_u in profile_ry:
        ring = []
        for s in range(segs):
            ang = 2.0 * math.pi * s / segs
            v = bm.verts.new(u2b(cx + r * math.cos(ang), y_u, cz + r * math.sin(ang)))
            ring.append(v)
        rings.append((ring, y_u))

    created_faces = []
    for i in range(len(rings) - 1):
        r0, y0 = rings[i]
        r1, y1 = rings[i + 1]
        for s in range(segs):
            ns = (s + 1) % segs
            f = bm.faces.new((r0[s], r0[ns], r1[ns], r1[s]))
            f.smooth = smooth
            # Direct cylindrical UV inside quad
            us0 = u0 + ((s / segs) % 1.0) * du
            us1 = u0 + (((s + 1) / segs) % 1.0 if (s + 1) < segs else 1.0) * du
            vs0 = v0 + ((y0 * uv_scale) % 1.0) * dv
            vs1 = v0 + ((y1 * uv_scale) % 1.0) * dv
            uvs = [(us0, vs0), (us1, vs0), (us1, vs1), (us0, vs1)]
            for lp, uv in zip(f.loops, uvs):
                lp[uv_layer].uv = uv
            created_faces.append(f)

    # Bottom and top caps
    f_bot = bm.faces.new(tuple(reversed(rings[0][0])))
    f_top = bm.faces.new(tuple(rings[-1][0]))
    f_bot.smooth = False
    f_top.smooth = False
    assign_quad_box_uv(bm, uv_layer, [f_bot, f_top], quad_key)
    created_faces.extend([f_bot, f_top])
    bmesh.ops.recalc_face_normals(bm, faces=created_faces)
    return created_faces


def add_torus_ring(bm, uv_layer, major_r, minor_r, maj_segs, min_segs, euler_u_deg, center_u, quad_key, smooth=True):
    rot_m = Euler((math.radians(euler_u_deg[0]), math.radians(euler_u_deg[2]), math.radians(euler_u_deg[1])), 'XYZ').to_matrix()
    # Build in Unity Y-up ring, transform, convert u2b
    c_vec = Vector(center_u)
    rings = []
    for i in range(maj_segs):
        phi = 2.0 * math.pi * i / maj_segs
        cp, sp = math.cos(phi), math.sin(phi)
        ring = []
        for j in range(min_segs):
            theta = 2.0 * math.pi * j / min_segs
            r_tot = major_r + minor_r * math.cos(theta)
            p_u = Vector((r_tot * cp, minor_r * math.sin(theta), r_tot * sp))
            p_u = rot_m @ p_u + c_vec
            ring.append(bm.verts.new(u2b(p_u.x, p_u.y, p_u.z)))
        rings.append(ring)

    u0, u1, v0, v1 = QUAD_BOUNDS[quad_key]
    du, dv = u1 - u0, v1 - v0
    faces = []
    for i in range(maj_segs):
        ni = (i + 1) % maj_segs
        for j in range(min_segs):
            nj = (j + 1) % min_segs
            f = bm.faces.new((rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]))
            f.smooth = smooth
            uvs = [
                (u0 + (i / maj_segs) * du, v0 + (j / min_segs) * dv),
                (u0 + ((i + 1) / maj_segs) * du, v0 + (j / min_segs) * dv),
                (u0 + ((i + 1) / maj_segs) * du, v0 + ((j + 1) / min_segs) * dv),
                (u0 + (i / maj_segs) * du, v0 + ((j + 1) / min_segs) * dv),
            ]
            for lp, uv in zip(f.loops, uvs):
                lp[uv_layer].uv = uv
            faces.append(f)
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    return faces


def finalize_and_export(name, bm, out_dir: Path, tex_files=None):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    tri_count = sum(len(p.vertices) - 2 for p in mesh.polygons)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)

    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    fbx_path = out_dir / f"{name}.fbx"
    bpy.ops.export_scene.fbx(
        filepath=str(fbx_path),
        use_selection=True,
        object_types={'MESH'},
        axis_forward='-Z',
        axis_up='Y',
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        bake_anim=False,
        add_leaf_bones=False,
        path_mode='STRIP',
    )
    print(f"[TaiyiArenaBuild] Exported {fbx_path.name} -> {tri_count} tris")
    return obj, tri_count


# ---------------------------------------------------------------------------
# 5 Arena Architectural Assets
# ---------------------------------------------------------------------------
def build_pillar_asset():
    name = "太仪考场_铜绿云雷纹仪柱"
    generate_atlas_textures(ARCH_TEX_DIR, name)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()

    # 2-tier chamfered basalt plinth (Y = 0 .. 0.72)
    add_beveled_box(bm, uv, (0.0, 0.17, 0.0), (1.72, 0.34, 1.72), "stone", bevel_w=0.04)
    add_beveled_box(bm, uv, (0.0, 0.51, 0.0), (1.42, 0.34, 1.42), "stone", bevel_w=0.04)

    # Tapered patina bronze pillar shaft (Y = 0.68 .. 9.60)
    add_lathe_y(bm, uv, (0.0, 0.0), [
        (0.72, 0.68), (0.64, 0.85), (0.62, 1.05),
        (0.60, 2.75), (0.58, 5.20), (0.56, 8.70), (0.55, 9.60),
    ], segs=24, quad_key="bronze", smooth=True)

    # 3 Carved Yunlei Relief Collars (bottom base, sculpted waist drum, upper capital)
    add_lathe_y(bm, uv, (0.0, 0.0), [
        (0.62, 0.90), (0.71, 0.98), (0.71, 1.28), (0.61, 1.38),
    ], segs=24, quad_key="relief", smooth=True)
    add_lathe_y(bm, uv, (0.0, 0.0), [
        (0.60, 2.55), (0.69, 2.66), (0.72, 3.05), (0.72, 3.45), (0.69, 3.68), (0.59, 3.78),
    ], segs=24, quad_key="relief", smooth=True)
    add_lathe_y(bm, uv, (0.0, 0.0), [
        (0.56, 8.52), (0.67, 8.62), (0.69, 8.95), (0.67, 9.24), (0.55, 9.35),
    ], segs=24, quad_key="relief", smooth=True)

    # Capital stone abacus & 3-tier cantilevered Mohist Dougong bracket toward +Z_unity
    add_beveled_box(bm, uv, (0.0, 9.55, 0.0), (1.28, 0.34, 1.28), "stone", bevel_w=0.03)
    add_beveled_box(bm, uv, (0.0, 9.95, 0.42), (0.88, 0.40, 1.75), "timber", bevel_w=0.03)
    add_beveled_box(bm, uv, (0.0, 10.42, 0.88), (0.78, 0.38, 2.45), "timber", bevel_w=0.03)
    add_beveled_box(bm, uv, (0.0, 10.90, 1.32), (0.68, 0.36, 3.10), "timber", bevel_w=0.03)
    # Carved bronze mortise end cap & support strut
    add_beveled_box(bm, uv, (0.0, 10.90, 2.86), (0.72, 0.42, 0.24), "relief", bevel_w=0.025)
    add_beveled_box(bm, uv, (0.0, 9.85, 0.96), (0.28, 0.26, 1.35), "bronze", rot_u=(-38.0, 0.0, 0.0), bevel_w=0.02)

    return finalize_and_export(name, bm, ARCH_MODEL_DIR)


def build_overhead_beam_asset():
    name = "太仪考场_高悬青铜衡梁"
    generate_atlas_textures(ARCH_TEX_DIR, name)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()

    # Main carved dark basalt spine (length 30m along Unity Z)
    add_beveled_box(bm, uv, (0.0, 0.0, 0.0), (1.42, 1.22, 30.0), "stone", bevel_w=0.06)
    # Upper oiled oak cornice cap
    add_beveled_box(bm, uv, (0.0, 0.72, 0.0), (1.76, 0.30, 30.4), "timber", bevel_w=0.04)
    # Lower recessed bronze girder chord
    add_beveled_box(bm, uv, (0.0, -0.72, 0.0), (0.86, 0.34, 29.4), "bronze", bevel_w=0.03)

    # 3 Sculpted bronze clasp collars + hanging clevis mounts at Z = -8.6, 0, +8.6
    for lz in (-8.6, 0.0, 8.6):
        add_beveled_box(bm, uv, (0.0, 0.02, lz), (1.58, 1.44, 0.96), "relief", bevel_w=0.04)
        add_beveled_box(bm, uv, (0.0, -0.96, lz), (0.48, 0.36, 0.48), "bronze", bevel_w=0.03)
        add_torus_ring(bm, uv, 0.20, 0.055, 16, 8, (0.0, 0.0, 90.0), (0.0, -1.16, lz), "relief")

    # End bronze tenon caps
    for ez in (-14.7, 14.7):
        add_beveled_box(bm, uv, (0.0, 0.0, ez), (1.54, 1.38, 0.56), "bronze", bevel_w=0.04)

    return finalize_and_export(name, bm, ARCH_MODEL_DIR)


def build_chain_link_asset():
    name = "太仪考场_锻铁悬链环"
    generate_atlas_textures(ARCH_TEX_DIR, name)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()

    # Elongated oblong forged iron/bronze chain link lying in XY plane (height=0.56m along Y, width=0.34m along X)
    maj_segs = 18
    min_segs = 8
    rx, ry = 0.115, 0.22
    tube_r = 0.052
    rings = []
    for i in range(maj_segs):
        t = 2.0 * math.pi * i / maj_segs
        cx = rx * math.cos(t)
        cy = ry * math.sin(t)
        nx_dir = math.cos(t) / rx
        ny_dir = math.sin(t) / ry
        n_len = math.hypot(nx_dir, ny_dir)
        nx_dir /= n_len
        ny_dir /= n_len
        ring = []
        for j in range(min_segs):
            a = 2.0 * math.pi * j / min_segs
            ca, sa = math.cos(a), math.sin(a)
            px = cx + tube_r * ca * nx_dir
            py = cy + tube_r * ca * ny_dir
            pz = tube_r * sa
            ring.append(bm.verts.new(u2b(px, py, pz)))
        rings.append(ring)

    u0, u1, v0, v1 = QUAD_BOUNDS["bronze"]
    du, dv = u1 - u0, v1 - v0
    faces = []
    for i in range(maj_segs):
        ni = (i + 1) % maj_segs
        for j in range(min_segs):
            nj = (j + 1) % min_segs
            f = bm.faces.new((rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]))
            f.smooth = True
            for lp in f.loops:
                lp[uv].uv = (u0 + 0.5 * du, v0 + 0.5 * dv)
            faces.append(f)
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    assign_quad_box_uv(bm, uv, faces, "bronze", uv_scale=1.6)
    # Forged center stud cross-bar
    add_beveled_box(bm, uv, (0.0, 0.0, 0.0), (0.20, 0.085, 0.095), "relief", bevel_w=0.015)

    return finalize_and_export(name, bm, ARCH_MODEL_DIR)


def build_medallion_asset():
    name = "太仪考场_中枢青铜浑仪地徽"
    generate_atlas_textures(ARCH_TEX_DIR, name)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()

    # Recessed basalt basin rim + stepped bronze astrolabe medallion (radius 1.70m, total thickness 0.08m)
    add_lathe_y(bm, uv, (0.0, 0.0), [
        (1.74, 0.0), (1.72, 0.045), (1.58, 0.055), (1.54, 0.03),
    ], segs=32, quad_key="stone", smooth=False)
    add_lathe_y(bm, uv, (0.0, 0.0), [
        (1.56, 0.0), (1.55, 0.065), (1.36, 0.072), (1.30, 0.042),
    ], segs=32, quad_key="relief", smooth=False)
    add_lathe_y(bm, uv, (0.0, 0.0), [
        (1.05, 0.0), (1.03, 0.060), (0.86, 0.068), (0.82, 0.038),
    ], segs=32, quad_key="bronze", smooth=False)
    add_lathe_y(bm, uv, (0.0, 0.0), [
        (0.42, 0.0), (0.40, 0.078), (0.18, 0.085),
    ], segs=24, quad_key="relief", smooth=False)

    # 8 Radial bronze gnomon spokes
    for k in range(8):
        ang_deg = k * 45.0
        rad = math.radians(ang_deg)
        mx = math.cos(rad) * 0.96
        mz = math.sin(rad) * 0.96
        add_beveled_box(bm, uv, (mx, 0.048, mz), (1.16, 0.036, 0.11), "relief", rot_u=(0.0, -ang_deg, 0.0), bevel_w=0.01)

    return finalize_and_export(name, bm, ARCH_MODEL_DIR)


def build_shrine_archway_asset():
    name = "太仪考场_石龛青铜拱门"
    generate_atlas_textures(ARCH_TEX_DIR, name)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()

    # Compact pre-Qin shrine portal framing the 1.15m x 1.90m seal stele cleanly inside the 4.6m cave!
    # Total width = 2.40m, depth = 0.76m, height = 2.65m (from base Y=0.80 -> top 3.45m, well clear of cave rock!)
    # Recessed back slate niche slab (+Z back wall? Wait: front faces Unity +Z -> back wall is at -Z = -0.26)
    add_beveled_box(bm, uv, (0.0, 1.24, -0.26), (2.28, 2.28, 0.22), "stone", bevel_w=0.03)
    # Left & Right stepped stone column bases + bronze shafts + Yunlei capitals
    for sx in (-0.98, 0.98):
        add_beveled_box(bm, uv, (sx, 0.14, 0.04), (0.44, 0.28, 0.44), "stone", bevel_w=0.025)
        add_lathe_y(bm, uv, (sx, 0.04), [
            (0.16, 0.28), (0.18, 0.34), (0.135, 0.40),
            (0.125, 1.98), (0.17, 2.06), (0.17, 2.22), (0.13, 2.28),
        ], segs=18, quad_key="bronze", smooth=True)
        add_lathe_y(bm, uv, (sx, 0.04), [
            (0.135, 0.95), (0.165, 1.02), (0.165, 1.28), (0.135, 1.35),
        ], segs=18, quad_key="relief", smooth=True)

    # Carved lintel beam & overhanging eave cornice
    add_beveled_box(bm, uv, (0.0, 2.34, -0.02), (2.38, 0.26, 0.62), "relief", bevel_w=0.03)
    add_beveled_box(bm, uv, (0.0, 2.54, 0.02), (2.56, 0.18, 0.76), "stone", bevel_w=0.03)
    add_beveled_box(bm, uv, (0.0, 2.66, 0.02), (1.42, 0.10, 0.48), "timber", bevel_w=0.02)

    return finalize_and_export(name, bm, ARCH_MODEL_DIR)


# ---------------------------------------------------------------------------
# 3 Sculpted Combat VFX Meshes
# ---------------------------------------------------------------------------
def build_orb_cage_vfx_mesh():
    name = "太仪_青铜浑仪弹笼"
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()

    add_torus_ring(bm, uv, 0.44, 0.042, 20, 8, (24.0, 0.0, 14.0), (0.0, 0.0, 0.0), "relief")
    add_torus_ring(bm, uv, 0.41, 0.038, 20, 8, (0.0, 28.0, 86.0), (0.0, 0.0, 0.0), "bronze")
    # 4 Calibration studs on outer ring
    for k in range(4):
        ang = k * math.pi * 0.5
        add_beveled_box(bm, uv, (math.cos(ang) * 0.45, 0.0, math.sin(ang) * 0.45), (0.09, 0.09, 0.09), "relief", bevel_w=0.015)

    return finalize_and_export(name, bm, VFX_MESH_DIR)


def build_sweep_crescent_vfx_mesh():
    name = "太仪_平扫青铜月弧"
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()

    # Swept curved beveled crescent blade facing +Z_unity
    segs = 20
    half_angle = math.radians(58.0)
    rings = []
    for i in range(segs + 1):
        t = i / segs
        ang = -half_angle + t * 2.0 * half_angle
        # Crescent curve: tip narrows cleanly at t=0 & t=1, thick peak at t=0.5
        taper = math.sin(t * math.pi)
        r_mid = 1.48
        thickness = 0.05 + 0.34 * (taper ** 0.85)
        height = 0.03 + 0.11 * (taper ** 0.75)

        sa, ca = math.sin(ang), math.cos(ang)
        cx, cz = sa * r_mid, (ca - math.cos(half_angle)) * r_mid * 0.95 - 0.15
        rx_dir, rz_dir = sa, ca

        # 4-point diamond cross-section (sharp leading edge, top spine, trailing inner edge, bottom spine)
        p_front = u2b(cx + rx_dir * (thickness * 0.55), 0.0, cz + rz_dir * (thickness * 0.55))
        p_top = u2b(cx - rx_dir * (thickness * 0.10), height, cz - rz_dir * (thickness * 0.10))
        p_back = u2b(cx - rx_dir * (thickness * 0.45), 0.0, cz - rz_dir * (thickness * 0.45))
        p_bot = u2b(cx - rx_dir * (thickness * 0.10), -height, cz - rz_dir * (thickness * 0.10))
        rings.append([bm.verts.new(p) for p in (p_front, p_top, p_back, p_bot)])

    faces = []
    for i in range(segs):
        r0, r1 = rings[i], rings[i + 1]
        u0, u1 = i / segs, (i + 1) / segs
        for j in range(4):
            nj = (j + 1) % 4
            f = bm.faces.new((r0[j], r1[j], r1[nj], r0[nj]))
            f.smooth = True
            v0, v1 = j / 4.0, (j + 1) / 4.0
            for lp, (u, v) in zip(f.loops, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]):
                lp[uv].uv = (u, v)
            faces.append(f)
    # Tip caps
    f0 = bm.faces.new(tuple(reversed(rings[0])))
    f1 = bm.faces.new(tuple(rings[-1]))
    faces.extend([f0, f1])
    bmesh.ops.recalc_face_normals(bm, faces=faces)

    return finalize_and_export(name, bm, VFX_MESH_DIR)


def build_seal_ring_vfx_mesh():
    name = "太仪_封印阵盘环"
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()

    def make_flat_ring(r_in, r_out, half_h, segs, v_band):
        rings = []
        for i in range(segs):
            a = 2.0 * math.pi * i / segs
            ca, sa = math.cos(a), math.sin(a)
            rings.append([
                bm.verts.new(u2b(r_in * ca, half_h, r_in * sa)),
                bm.verts.new(u2b(r_out * ca, half_h, r_out * sa)),
                bm.verts.new(u2b(r_out * ca, -half_h, r_out * sa)),
                bm.verts.new(u2b(r_in * ca, -half_h, r_in * sa)),
            ])
        faces = []
        for i in range(segs):
            ni = (i + 1) % segs
            u0, u1 = i / segs, (i + 1) / segs
            for j in range(4):
                nj = (j + 1) % 4
                f = bm.faces.new((rings[i][j], rings[i][nj], rings[ni][nj], rings[ni][j]))
                f.smooth = False
                for lp, (u, v) in zip(f.loops, [(u0, v_band[0]), (u0, v_band[1]), (u1, v_band[1]), (u1, v_band[0])]):
                    lp[uv].uv = (u, v)
                faces.append(f)
        bmesh.ops.recalc_face_normals(bm, faces=faces)

    # Outer double concentric octagonal-16 calibration ring + inner thin band
    make_flat_ring(2.08, 2.40, 0.03, 16, (0.0, 1.0))
    make_flat_ring(1.62, 1.74, 0.025, 16, (0.15, 0.85))
    return finalize_and_export(name, bm, VFX_MESH_DIR)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    builders = [
        build_pillar_asset,
        build_overhead_beam_asset,
        build_chain_link_asset,
        build_medallion_asset,
        build_shrine_archway_asset,
        build_orb_cage_vfx_mesh,
        build_sweep_crescent_vfx_mesh,
        build_seal_ring_vfx_mesh,
    ]
    created = []
    for fn in builders:
        # Clear scene objects between exports so each FBX is strictly single-mesh
        for obj in list(bpy.data.objects):
            bpy.data.objects.remove(obj, do_unlink=True)
        obj, tris = fn()
        created.append((obj.name, tris))

    print("=== TAIYI ARENA & VFX BUILD SUMMARY ===")
    for n, t in created:
        print(f"  {n}: {t} tris")

    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))
    print("Saved master blend:", BLEND_OUT)


if __name__ == "__main__":
    main()
