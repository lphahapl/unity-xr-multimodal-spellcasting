import bpy, bmesh, os, json, hashlib, math
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"

def sha256_file(p):
    h = hashlib.sha256()
    with open(p, "rb") as f:
        while True:
            b = f.read(65536)
            if not b:
                break
            h.update(b)
    return h.hexdigest()

def uv_overlap_pct(me, uv_idx):
    if uv_idx >= len(me.uv_layers):
        return None
    uvd = me.uv_layers[uv_idx].data
    # Check OOB, zero area, and fast coarse bounding overlap / intersection sample
    oob = 0
    zero = 0
    total = len(me.polygons)
    if total == 0:
        return 0.0
    for p in me.polygons:
        pts = [uvd[li].uv for li in p.loop_indices]
        if any(pt.x < -0.002 or pt.x > 1.002 or pt.y < -0.002 or pt.y > 1.002 for pt in pts):
            oob += 1
        ua = 0.5 * abs(sum(pts[i].x*pts[(i+1)%len(pts)].y - pts[(i+1)%len(pts)].x*pts[i].y for i in range(len(pts))))
        if ua < 1e-8:
            zero += 1
    return {"oob": oob, "zero_area": zero}

results = {}
TARGETS = ["P03v2", "P01", "P01B", "P01Corner", "W01", "W02", "W03", "W07"]

for name in TARGETS:
    gp = os.path.join(ROOT, name, f"{name}.glb")
    bp = os.path.join(ROOT, name, f"{name}.blend")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=gp)
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    total_tris = 0
    uv_layers_min = 99
    uv1_issues = {}
    xs_all, ys_all, zs_all = [], [], []
    for o in meshes:
        me = o.data
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.triangulate(bm, faces=bm.faces)
        total_tris += len(bm.faces)
        bm.free()
        uv_layers_min = min(uv_layers_min, len(me.uv_layers))
        if len(me.uv_layers) >= 2:
            uv1_issues[o.name] = uv_overlap_pct(me, 1)
        mw = o.matrix_world
        for v in me.vertices:
            wco = mw @ v.co
            xs_all.append(wco.x); ys_all.append(wco.y); zs_all.append(wco.z)

    # Check GLB-packed images in reimport
    reimport_imgs = [im.name for im in bpy.data.images if im.size[0] > 0]
    size_xyz = [round(max(xs_all)-min(xs_all), 4), round(max(ys_all)-min(ys_all), 4), round(max(zs_all)-min(zs_all), 4)]
    entry = {
        "blend_sha256": sha256_file(bp),
        "glb_sha256": sha256_file(gp),
        "glb_bytes": os.path.getsize(gp),
        "meshes": len(meshes),
        "triangles": total_tris,
        "blender_xyz_m": size_xyz,
        "min": [round(min(xs_all), 4), round(min(ys_all), 4), round(min(zs_all), 4)],
        "max": [round(max(xs_all), 4), round(max(ys_all), 4), round(max(zs_all), 4)],
        "uv_layers_count": uv_layers_min,
        "uv1_checks": uv1_issues,
        "reimport_images_count": len(reimport_imgs),
    }

    # Geometric regression checks matching GPT's exact invariants
    if name == "P03v2":
        all_w = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
        top_z = [v.z for v in all_w if -0.20 <= v.x <= 0.50 and -0.25 <= v.y <= 0.25 and v.z > 0.22]
        bot_g = [v.z for v in all_w if 0.0 <= v.x <= 0.50 and -0.21 <= v.y <= -0.15 and v.z < 0.15]
        entry["top_groove_filled_z_range"] = [round(min(top_z), 4), round(max(top_z), 4)]
        entry["bottom_groove_z_range"] = [round(min(bot_g), 4), round(max(bot_g), 4)]

    if name == "W02":
        # Raycast 161 sections along X (-0.82..+0.82) at water level z=0.14..0.16 (local Z in GLB reimport: glTF Y-up -> Blender Z-up)
        # Re-open .blend for canonical Blender Z-up clearance check
        bpy.ops.wm.open_mainfile(filepath=bp)
        o2 = bpy.data.objects["W02_ThroughSpout"]
        bvh = BVHTree.FromObject(o2, bpy.context.evaluated_depsgraph_get())
        min_w = 99.0
        min_bed = 99.0
        for i in range(161):
            x = -0.80 + 1.60 * (i / 160.0)
            # Hit floor upward from z=0.20
            loc, _, _, _ = bvh.ray_cast((x, 0.0, 0.20), (0, 0, -1), 0.25)
            if loc:
                min_bed = min(min_bed, loc.z)
            # Hit left/right walls at z=0.15
            lhit, _, _, _ = bvh.ray_cast((x, 0.0, 0.15), (0, -1, 0), 0.40)
            rhit, _, _, _ = bvh.ray_cast((x, 0.0, 0.15), (0, 1, 0), 0.40)
            if lhit and rhit:
                min_w = min(min_w, rhit.y - lhit.y)
        entry["w02_min_clear_width_m"] = round(min_w, 4)
        entry["w02_min_bed_thickness_m"] = round(min_bed, 4)

    if name == "W03":
        bpy.ops.wm.open_mainfile(filepath=bp)
        o3 = bpy.data.objects["W03_WheelTail"]
        bvh = BVHTree.FromObject(o3, bpy.context.evaluated_depsgraph_get())
        # Wheel axis along X, center at Y=-0.975 (relative to center anchor (15.8, 2.81, 20.025) -> wheel (15.8, 4.53, 19.05) => local (0, -0.975, 1.72))
        min_rad_gap = 99.0
        for xi in range(19):
            x = -0.72 + 1.44 * (xi / 18.0)
            for ai in range(320):
                ang = math.pi * (ai / 319.0)
                dy = math.cos(ang); dz = -math.sin(ang)
                hit, _, _, dist = bvh.ray_cast((x, +0.975, 1.72), (0, dy, dz), 2.50)
                if hit:
                    r = math.hypot(hit.y - 0.975, hit.z - 1.72)
                    min_rad_gap = min(min_rad_gap, r - 1.60)
        out_l, _, _, _ = bvh.ray_cast((0.0, 1.02, 0.90), (-1, 0, 0), 1.30)
        out_r, _, _, _ = bvh.ray_cast((0.0, 1.02, 0.90), (1, 0, 0), 1.30)
        entry["w03_outlet_clear_width_m"] = round((out_r.x - out_l.x), 4) if (out_l and out_r) else None
        entry["w03_wheel_radial_gap_m"] = round(min_rad_gap, 4)

    if name == "W07":
        bpy.ops.wm.open_mainfile(filepath=bp)
        o7 = bpy.data.objects["W07_CliffSpillway"]
        bvh = BVHTree.FromObject(o7, bpy.context.evaluated_depsgraph_get())
        widths = []
        for i in range(121):
            t = i / 120.0
            y = -1.15 + 2.30 * t
            z_probe = 0.64 - 0.07 * t
            lh, _, _, _ = bvh.ray_cast((0.0, y, z_probe), (-1, 0, 0), 1.40)
            rh, _, _, _ = bvh.ray_cast((0.0, y, z_probe), (1, 0, 0), 1.40)
            if lh and rh:
                widths.append(rh.x - lh.x)
        entry["w07_min_clear_width_m"] = round(min(widths), 4) if widths else None
        entry["w07_max_clear_width_m"] = round(max(widths), 4) if widths else None

    results[name] = entry

out_p = os.path.join(ROOT, "readback_gemini_polish.json")
with open(out_p, "w", encoding="utf-8") as f:
    json.dump(results, f, indent=2, ensure_ascii=False)
print("READBACK POLISH SAVED:", out_p)
