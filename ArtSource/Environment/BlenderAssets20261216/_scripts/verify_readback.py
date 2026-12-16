import bpy
import bmesh
import hashlib
import json
import os
from mathutils import Vector

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\BlenderAssets20261216"

TARGETS = [
    ("P02", os.path.join(ROOT, "P02", "P02.glb"), os.path.join(ROOT, "P02", "P02.blend")),
    ("P04", os.path.join(ROOT, "P04", "P04.glb"), os.path.join(ROOT, "P04", "P04.blend")),
    ("P05", os.path.join(ROOT, "P05", "P05.glb"), os.path.join(ROOT, "P05", "P05.blend")),
    ("P05_RidgeCap", os.path.join(ROOT, "P05", "P05_RidgeCap.glb"), os.path.join(ROOT, "P05", "P05_RidgeCap.blend")),
    ("P05_EndTile", os.path.join(ROOT, "P05", "P05_EndTile.glb"), os.path.join(ROOT, "P05", "P05_EndTile.blend")),
    ("C01", os.path.join(ROOT, "C01", "C01.glb"), os.path.join(ROOT, "C01", "C01.blend")),
]


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def uv_stats(me, layer_idx):
    uv_data = me.uv_layers[layer_idx].data
    oob = 0
    for d in uv_data:
        if d.uv.x < -1e-4 or d.uv.x > 1.0 + 1e-4 or d.uv.y < -1e-4 or d.uv.y > 1.0 + 1e-4:
            oob += 1
    zero_area = 0
    for poly in me.polygons:
        pts = [uv_data[li].uv for li in poly.loop_indices]
        area = 0.0
        for i in range(1, len(pts) - 1):
            a = pts[i] - pts[0]
            b = pts[i + 1] - pts[0]
            area += 0.5 * abs(a.x * b.y - a.y * b.x)
        if area < 1e-9:
            zero_area += 1
    return {"oob": oob, "zero_area": zero_area}


def inspect_glb(key, glb_path, blend_path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glb_path)

    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    total_tris = 0
    all_pts = []
    non_manifold_edges = 0
    loose_verts = 0
    degenerate_faces = 0
    uv_layers_min = 999
    uv0_checks = {}
    uv1_checks = {}
    sub_objects = []

    for o in meshes:
        me = o.data
        sub_objects.append(o.name)
        me.calc_loop_triangles()
        total_tris += len(me.loop_triangles)
        for v in me.vertices:
            all_pts.append(o.matrix_world @ v.co)

        bm = bmesh.new()
        bm.from_mesh(me)
        # glTF 2.0 splits GPU vertices along hard normals and UV seams; weld coincident positions
        # before evaluating topological manifoldness (same convention as COPPER-LEAVES / HunyuanRepairs QA).
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        non_manifold_edges += sum(1 for e in bm.edges if not e.is_manifold)
        loose_verts += sum(1 for v in bm.verts if len(v.link_edges) == 0)
        degenerate_faces += sum(1 for f in bm.faces if f.calc_area() < 1e-8)
        bm.free()

        uv_layers_min = min(uv_layers_min, len(me.uv_layers))
        if len(me.uv_layers) >= 1:
            uv0_checks[o.name] = uv_stats(me, 0)
        if len(me.uv_layers) >= 2:
            uv1_checks[o.name] = uv_stats(me, 1)

    bmin = [round(min(p.x for p in all_pts), 4), round(min(p.y for p in all_pts), 4), round(min(p.z for p in all_pts), 4)]
    bmax = [round(max(p.x for p in all_pts), 4), round(max(p.y for p in all_pts), 4), round(max(p.z for p in all_pts), 4)]
    dims = [round(bmax[i] - bmin[i], 4) for i in range(3)]

    reimport_imgs = [img.name for img in bpy.data.images if img.size[0] > 0]
    materials = [m.name for m in bpy.data.materials]

    rec = {
        "blend_sha256": sha256_file(blend_path) if os.path.exists(blend_path) else None,
        "glb_sha256": sha256_file(glb_path),
        "glb_bytes": os.path.getsize(glb_path),
        "meshes": len(meshes),
        "sub_objects": sorted(sub_objects),
        "triangles": total_tris,
        "blender_xyz_m": dims,
        "min": bmin,
        "max": bmax,
        "non_manifold_edges": non_manifold_edges,
        "loose_verts": loose_verts,
        "degenerate_faces": degenerate_faces,
        "uv_layers_count": uv_layers_min if meshes else 0,
        "uv0_checks": uv0_checks,
        "uv1_checks": uv1_checks,
        "materials_count": len(materials),
        "reimport_images_count": len(reimport_imgs),
        "checks": {},
    }

    # Asset-specific hard spec assertions
    if key == "P02":
        rec["checks"]["exact_2x2x0.12m"] = (
            abs(dims[0] - 2.0) <= 0.002 and abs(dims[1] - 2.0) <= 0.002 and abs(dims[2] - 0.12) <= 0.002
        )
        rec["checks"]["top_flush_le_0.120m"] = bmax[2] <= 0.1205
        # Verify companion seamless 2K plain tile maps exist
        plain_files = [
            "P02_PlainTile_2048_BaseColor.png",
            "P02_PlainTile_2048_Normal.png",
            "P02_PlainTile_2048_Roughness.png",
        ]
        rec["companion_plain_tiles"] = {}
        for pf in plain_files:
            fp = os.path.join(ROOT, "P02", pf)
            rec["companion_plain_tiles"][pf] = {
                "exists": os.path.exists(fp),
                "bytes": os.path.getsize(fp) if os.path.exists(fp) else 0,
                "sha256": sha256_file(fp) if os.path.exists(fp) else None,
            }
        rec["checks"]["plain_tiles_present"] = all(v["exists"] and v["bytes"] > 10000 for v in rec["companion_plain_tiles"].values())
    elif key == "P04":
        rec["checks"]["max_height_le_33mm"] = bmax[2] <= 0.033
        rec["checks"]["target_height_mm"] = round(bmax[2] * 1000.0, 2)
    elif key == "P05":
        rec["checks"]["exact_2.000m_x_span"] = abs(dims[0] - 2.0) <= 0.002
    elif key == "P05_RidgeCap":
        rec["checks"]["exact_2.000m_x_span"] = abs(dims[0] - 2.0) <= 0.002
    elif key == "C01":
        rec["checks"]["beam_x_le_3.72m"] = dims[0] <= 3.7205
        rec["checks"]["pulley_clears_automaton_z_ge_-0.68m"] = bmin[2] >= -0.685

    rec["checks"]["mesh_clean"] = (non_manifold_edges == 0 and loose_verts == 0 and degenerate_faces == 0)
    rec["checks"]["dual_uv_clean"] = (
        rec["uv_layers_count"] >= 2
        and all(v["oob"] == 0 and v["zero_area"] == 0 for v in uv0_checks.values())
        and all(v["oob"] == 0 and v["zero_area"] == 0 for v in uv1_checks.values())
    )
    rec["checks"]["has_packed_pbr_textures"] = rec["reimport_images_count"] >= 2
    rec["all_passed"] = all(bool(v) for k, v in rec["checks"].items() if isinstance(v, bool))
    return rec


def main():
    report = {}
    all_ok = True
    for key, glb_path, blend_path in TARGETS:
        if not os.path.exists(glb_path):
            report[key] = {"error": f"Missing {glb_path}", "all_passed": False}
            all_ok = False
            continue
        res = inspect_glb(key, glb_path, blend_path)
        report[key] = res
        all_ok = all_ok and res["all_passed"]
        print(
            f"[QA] {key}: tris={res['triangles']} dims={res['blender_xyz_m']} "
            f"nm={res['non_manifold_edges']} uv={res['uv_layers_count']} "
            f"imgs={res['reimport_images_count']} PASS={res['all_passed']}",
            flush=True,
        )

    out_json = os.path.join(ROOT, "readback.json")
    with open(out_json, "w", encoding="utf-8") as f:
        json.dump(report, f, indent=2, ensure_ascii=False)
    print(f"Wrote {out_json} (ALL_PASSED={all_ok})", flush=True)


if __name__ == "__main__":
    main()
