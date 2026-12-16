import bpy, os, json

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"
out = {}

# Check W02 underside near outlet lip (x in [-0.825..-0.55])
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "W02", "W02.blend"))
m2 = bpy.data.objects["W02_ThroughSpout"].data
w02_z = {}
for xi in range(-41, 42, 4):
    x = round(xi * 0.02, 2)
    zs = [v.co.z for v in m2.vertices if abs(v.co.x - x) < 0.03 and abs(v.co.y) < 0.22]
    if zs:
        w02_z[str(x)] = [round(min(zs),4), round(max(zs),4)]
out["W02_center_zs"] = w02_z

# Check W07 underside near cliff lip (y in [-1.15..-0.85])
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "W07", "W07.blend"))
m7 = bpy.data.objects["W07_CliffSpillway"].data
w07_z = {}
for yi in range(-23, 24, 2):
    y = round(yi * 0.05, 2)
    zs = [v.co.z for v in m7.vertices if abs(v.co.y - y) < 0.04 and abs(v.co.x) < 0.85]
    if zs:
        w07_z[str(y)] = [round(min(zs),4), round(max(zs),4)]
out["W07_center_zs"] = w07_z

# Check W04_PBR0 & W06_PBR0 mean RGB in linear/sRGB to calibrate baked stone tone
for nm, imn in [("W04", "W04_PBR0"), ("W06", "W06_PBR0")]:
    bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, nm, f"{nm}.blend"))
    im = bpy.data.images.get(imn)
    if im:
        px = list(im.pixels[:40000])
        rs = px[0::4]; gs = px[1::4]; bs = px[2::4]
        out[nm + "_avg_rgb"] = [round(sum(rs)/len(rs),3), round(sum(gs)/len(gs),3), round(sum(bs)/len(bs),3)]

with open(os.path.join(ROOT, "_gemini_scripts", "w02_w07_geo_probe.json"), "w") as f:
    json.dump(out, f, indent=2)
print("PROBE DONE")
