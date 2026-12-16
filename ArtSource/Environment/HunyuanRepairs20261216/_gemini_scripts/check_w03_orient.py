import bpy, os, math
from mathutils.bvhtree import BVHTree

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "W03", "W03.blend"))
o3 = bpy.data.objects["W03_WheelTail"]
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "_backup_pre_gemini_polish", "W03", "W03.blend"))
o3_bk = bpy.data.objects["W03_WheelTail"]

# Re-open new W03 and compare vertex coords hash + probe both Y=+0.975 and Y=-0.975
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "W03", "W03.blend"))
o3 = bpy.data.objects["W03_WheelTail"]
bvh = BVHTree.FromObject(o3, bpy.context.evaluated_depsgraph_get())

for sign_name, yc in [("Y=-0.975", -0.975), ("Y=+0.975", +0.975)]:
    min_gap = 99.0
    for xi in range(19):
        x = -0.72 + 1.44 * (xi / 18.0)
        for ai in range(320):
            ang = math.pi * (ai / 319.0)  # bottom half -Z: sin(ang) < 0 -> -ang
            dy = math.cos(ang); dz = -math.sin(ang)
            hit, _, _, _ = bvh.ray_cast((x, yc, 1.72), (0, dy, dz), 2.50)
            if hit:
                r = math.hypot(hit.y - yc, hit.z - 1.72)
                min_gap = min(min_gap, r - 1.60)
    print(f"W03 wheel radial gap ({sign_name}, center z=1.72, R=1.60): {min_gap:.6f} m")

# Outlet clear width at both ends (Y=-1.02 and Y=+1.02)
for yn in [-1.02, -0.50, 0.0, 0.50, 1.02]:
    lh, _, _, _ = bvh.ray_cast((0.0, yn, 0.90), (-1, 0, 0), 1.30)
    rh, _, _, _ = bvh.ray_cast((0.0, yn, 0.90), (1, 0, 0), 1.30)
    print(f"W03 width at Y={yn:+.2f}, Z=0.90: {(rh.x - lh.x):.4f} m" if (lh and rh) else f"Y={yn:+.2f} open")
