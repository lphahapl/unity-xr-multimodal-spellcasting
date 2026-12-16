import bpy, bmesh, os, json

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"
out = {}

# 1. Inspect P03v2 top/bottom Z profile and node tree
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "P03v2", "P03v2.blend"))
o = bpy.data.objects["P03v2"]
me = o.data
uv_layer = me.uv_layers[0].data
top_z_samples = []
bot_z_samples = []
for p in me.polygons:
    c = p.center
    if p.normal.z > 0.5 and -0.4 < c.x < 0.45 and abs(c.y) < 0.30:
        top_z_samples.append((round(c.x,3), round(c.y,3), round(c.z,4)))
    elif p.normal.z < -0.5 and -0.4 < c.x < 0.45 and abs(c.y) < 0.30:
        bot_z_samples.append((round(c.x,3), round(c.y,3), round(c.z,4)))

# Sample Z at grid across middle X of P03v2 to see exact groove bounds in X, Y, Z
top_verts_in_groove = [v for v in me.vertices if v.co.z > 0.25 and v.co.z < 0.345 and abs(v.co.y) < 0.34]
top_verts_crown = [v for v in me.vertices if v.co.z >= 0.345 and v.co.x > -0.30]
links_p03 = []
mat = me.materials[0]
for l in mat.node_tree.links:
    links_p03.append(f"{l.from_node.name}.{l.from_socket.name} -> {l.to_node.name}.{l.to_socket.name}")

out["P03v2"] = {
    "top_z_min": min(z for _,_,z in top_z_samples) if top_z_samples else None,
    "top_z_max": max(z for _,_,z in top_z_samples) if top_z_samples else None,
    "bot_z_min": min(z for _,_,z in bot_z_samples) if bot_z_samples else None,
    "bot_z_max": max(z for _,_,z in bot_z_samples) if bot_z_samples else None,
    "top_groove_vcount": len(top_verts_in_groove),
    "top_groove_x_range": [round(min(v.co.x for v in top_verts_in_groove),4), round(max(v.co.x for v in top_verts_in_groove),4)] if top_verts_in_groove else None,
    "top_groove_y_range": [round(min(v.co.y for v in top_verts_in_groove),4), round(max(v.co.y for v in top_verts_in_groove),4)] if top_verts_in_groove else None,
    "top_groove_z_range": [round(min(v.co.z for v in top_verts_in_groove),4), round(max(v.co.z for v in top_verts_in_groove),4)] if top_verts_in_groove else None,
    "links": links_p03,
    "render_settings": {"samples": bpy.context.scene.cycles.samples, "world_bg": [round(c,3) for c in bpy.data.worlds[0].node_tree.nodes["Background"].inputs[0].default_value] if bpy.data.worlds and bpy.data.worlds[0].node_tree and "Background" in bpy.data.worlds[0].node_tree.nodes else None}
}

# 2. Inspect W01, W02, W03, W07 node links & UV face area vs 3D area ratio
for name in ["W01", "W02", "W03", "W07"]:
    bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, name, f"{name}.blend"))
    info = {}
    for ob in bpy.data.objects:
        if ob.type != "MESH":
            continue
        m = ob.data
        uvd = m.uv_layers[0].data
        zero_uv_faces = 0
        bad_ratio_faces = 0
        end_faces = 0
        for poly in m.polygons:
            if poly.area < 1e-8:
                continue
            pts = [uvd[li].uv for li in poly.loop_indices]
            # shoelace area
            ua = 0.5 * abs(sum(pts[i].x*pts[(i+1)%len(pts)].y - pts[(i+1)%len(pts)].x*pts[i].y for i in range(len(pts))))
            if ua < 1e-8:
                zero_uv_faces += 1
            elif ua / poly.area < 0.02:
                bad_ratio_faces += 1
            if abs(poly.normal.x) > 0.7 or abs(poly.normal.y) > 0.7:
                if ua / poly.area < 0.05:
                    end_faces += 1
        mats = []
        for mat in m.materials:
            if mat and mat.node_tree:
                mats.append({
                    "name": mat.name,
                    "links": [f"{l.from_node.name}.{l.from_socket.name} -> {l.to_node.name}.{l.to_socket.name}" for l in mat.node_tree.links]
                })
        info[ob.name] = {"polys": len(m.polygons), "zero_uv": zero_uv_faces, "smeared_uv_lt002": bad_ratio_faces, "smeared_side_end": end_faces, "mats": mats}
    out[name] = info

out_p = os.path.join(ROOT, "_gemini_scripts", "uv_node_inspect.json")
with open(out_p, "w", encoding="utf-8") as f:
    json.dump(out, f, indent=2, ensure_ascii=False)
print("WROTE", out_p)
