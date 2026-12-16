import bpy, json, os

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"
TARGETS = ["P03v2", "P01", "P01B", "P01Corner", "W01", "W02", "W03", "W07", "W04", "W06"]
report = {}

for name in TARGETS:
    bp = os.path.join(ROOT, name, f"{name}.blend")
    if not os.path.exists(bp):
        continue
    bpy.ops.wm.open_mainfile(filepath=bp)
    objs = []
    for o in bpy.data.objects:
        if o.type != "MESH":
            continue
        me = o.data
        uvs = [uv.name for uv in me.uv_layers]
        mats = []
        for m in me.materials:
            if not m:
                continue
            imgs = []
            if m.use_nodes and m.node_tree:
                for n in m.node_tree.nodes:
                    if n.type == "TEX_IMAGE" and n.image:
                        imgs.append({"img": n.image.name, "size": list(n.image.size), "cs": n.image.colorspace_settings.name, "packed": bool(n.image.packed_file)})
            mats.append({"mat": m.name, "imgs": imgs})
        xs = [v.co.x for v in me.vertices]
        ys = [v.co.y for v in me.vertices]
        zs = [v.co.z for v in me.vertices]
        objs.append({
            "name": o.name,
            "verts": len(me.vertices),
            "polys": len(me.polygons),
            "uvs": uvs,
            "mats": mats,
            "local_min": [round(min(xs),4), round(min(ys),4), round(min(zs),4)] if xs else [],
            "local_max": [round(max(xs),4), round(max(ys),4), round(max(zs),4)] if xs else [],
            "loc": [round(c,4) for c in o.location],
            "scale": [round(c,4) for c in o.scale],
        })
    cams = [o.name for o in bpy.data.objects if o.type == "CAMERA"]
    lights = [o.name for o in bpy.data.objects if o.type == "LIGHT"]
    report[name] = {
        "meshes": objs,
        "cameras": cams,
        "lights": lights,
        "render_engine": bpy.context.scene.render.engine,
        "res": [bpy.context.scene.render.resolution_x, bpy.context.scene.render.resolution_y],
    }

out_p = os.path.join(ROOT, "_gemini_scripts", "inspect_report.json")
with open(out_p, "w", encoding="utf-8") as f:
    json.dump(report, f, indent=2, ensure_ascii=False)
print("WROTE", out_p)
