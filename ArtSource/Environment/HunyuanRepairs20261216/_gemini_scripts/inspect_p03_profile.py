import bpy, os, json

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "P03v2", "P03v2.blend"))
o = bpy.data.objects["P03v2"]
me = o.data

# Sample Z at X=0.10..0.45 across Y=-0.36..0.36
profile_y = {}
for yi in range(-18, 19):
    y = round(yi * 0.02, 2)
    zs = [v.co.z for v in me.vertices if 0.0 < v.co.x < 0.45 and abs(v.co.y - y) < 0.015]
    if zs:
        profile_y[str(y)] = [round(min(zs),4), round(max(zs),4)]

# Also check X along Y=0.22 (front/side?) and Y=-0.22
profile_pos_y = {}
profile_neg_y = {}
for xi in range(-28, 29):
    x = round(xi * 0.02, 2)
    zsp = [v.co.z for v in me.vertices if abs(v.co.x - x) < 0.015 and 0.10 < v.co.y < 0.30]
    zsn = [v.co.z for v in me.vertices if abs(v.co.x - x) < 0.015 and -0.30 < v.co.y < -0.10]
    if zsp: profile_pos_y[str(x)] = [round(min(zsp),4), round(max(zsp),4)]
    if zsn: profile_neg_y[str(x)] = [round(min(zsn),4), round(max(zsn),4)]

# Also inspect W02 bottom Y/Z near outlet lip (-X = -0.825) to see current drip groove
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "W02", "W02.blend"))
m2 = bpy.data.objects["W02_ThroughSpout"].data
w02_bot = {}
for xi in range(-41, 42, 4):
    x = round(xi * 0.02, 2)
    zs = [v.co.z for v in m2.vertices if abs(v.co.x - x) < 0.025 and abs(v.co.y) < 0.20]
    if zs: w02_bot[str(x)] = [round(min(zs),4), round(max(zs),4)]

with open(os.path.join(ROOT, "_gemini_scripts", "p03_w02_profiles.json"), "w") as f:
    json.dump({"P03v2_y_profile_x0_to_045": profile_y, "P03v2_x_at_posY": profile_pos_y, "P03v2_x_at_negY": profile_neg_y, "W02_center_profile": w02_bot}, f, indent=2)
print("DONE")
