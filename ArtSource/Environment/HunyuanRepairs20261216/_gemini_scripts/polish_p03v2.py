import bpy, bmesh, math, os
from mathutils import Vector
from mathutils.geometry import barycentric_transform

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"
BK_P03 = os.path.join(ROOT, "_backup_pre_gemini_polish", "P03v2", "P03v2.blend")
BLEND_PATH = os.path.join(ROOT, "P03v2", "P03v2.blend")
GLB_PATH = os.path.join(ROOT, "P03v2", "P03v2.glb")

# Start fresh from pre-polish backup so no prior edits accumulate
bpy.ops.wm.open_mainfile(filepath=BK_P03)
obj = bpy.data.objects["P03v2"]
me = obj.data

bm = bmesh.new()
bm.from_mesh(me)
bm.verts.ensure_lookup_table()
bm.faces.ensure_lookup_table()
uv_lay = bm.loops.layers.uv[0]

# Collect clean top triangles (Y in [-0.115, 0.28], Z > 0.325, normal.z > 0.80)
clean_top_tris = []
clean_end_tris = []
for f in bm.faces:
    c = f.calc_center_median()
    if f.normal.z > 0.75 and c.z > 0.325 and -0.25 <= c.x <= 0.54 and -0.115 <= c.y <= 0.28:
        if len(f.loops) == 3:
            pts = [l.vert.co.copy() for l in f.loops]
            for p in pts: p.z = 0.0
            uvs = [l[uv_lay].uv.copy() for l in f.loops]
            clean_top_tris.append((c.x, c.y, pts[0], pts[1], pts[2], uvs[0], uvs[1], uvs[2]))
    elif f.normal.x > 0.65 and c.x > 0.53 and abs(c.y + 0.18) > 0.06:
        if len(f.loops) == 3:
            pts = [l.vert.co.copy() for l in f.loops]
            for p in pts: p.x = 0.0
            uvs = [l[uv_lay].uv.copy() for l in f.loops]
            clean_end_tris.append((c.y, c.z, pts[0], pts[1], pts[2], uvs[0], uvs[1], uvs[2]))

# Snap vertices in top groove (Z > 0.22 and Z < 0.340, Y in [-0.23, -0.13], X > -0.24)
# Leave vertices on the +X end face (x > 0.552) at exact flat end x, raising only Z
moved_verts = set()
for v in bm.verts:
    if 0.22 < v.co.z < 0.340 and -0.23 <= v.co.y <= -0.13 and v.co.x > -0.245:
        neighbors_z = [
            nv.co.z for nv in bm.verts
            if abs(nv.co.x - v.co.x) < 0.04
            and ((-0.12 <= nv.co.y <= -0.07) or (-0.28 <= nv.co.y <= -0.24))
            and nv.co.z > 0.330
        ]
        target_z = sum(neighbors_z)/len(neighbors_z) if neighbors_z else 0.3422
        v.co.z = target_z
        moved_verts.add(v.index)

# Update UVs continuously around Y = -0.115 (so top stone pattern reflects seamlessly across the filled channel)
# And for +X end faces (normal.x > 0.6), mirror from clean +X end stone (Y > -0.10)
for f in bm.faces:
    if any(v.index in moved_verts for v in f.verts):
        if f.normal.x > 0.55 and clean_end_tris:
            for l in f.loops:
                qy = -0.115 + (-0.115 - l.vert.co.y)  # reflect across y=-0.115 into [-0.115..+0.02]
                qz = max(0.05, min(0.32, l.vert.co.z))
                best = min(clean_end_tris, key=lambda t: (t[0]-qy)**2 + (t[1]-qz)**2)
                _, _, p0, p1, p2, u0, u1, u2 = best
                u_new = barycentric_transform(Vector((0.0, qy, qz)), p0, p1, p2, Vector((u0.x, u0.y, 0.0)), Vector((u1.x, u1.y, 0.0)), Vector((u2.x, u2.y, 0.0)))
                l[uv_lay].uv = (u_new.x, u_new.y)
        else:
            for l in f.loops:
                qx = max(-0.23, min(0.52, l.vert.co.x))
                qy = max(-0.115, min(0.25, -0.115 + abs(l.vert.co.y - (-0.115))))
                best = min(clean_top_tris, key=lambda t: (t[0]-qx)**2 + (t[1]-qy)**2)
                _, _, p0, p1, p2, u0, u1, u2 = best
                u_new = barycentric_transform(Vector((qx, qy, 0.0)), p0, p1, p2, Vector((u0.x, u0.y, 0.0)), Vector((u1.x, u1.y, 0.0)), Vector((u2.x, u2.y, 0.0)))
                l[uv_lay].uv = (u_new.x, u_new.y)

bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.to_mesh(me)
bm.free()

# Keep UV0 intact, add non-overlapping UVMap_Lightmap (UV1)
while len(me.uv_layers) > 1:
    me.uv_layers.remove(me.uv_layers[-1])
uv1 = me.uv_layers.new(name="UVMap_Lightmap")
me.uv_layers.active = uv1
bpy.ops.object.select_all(action='DESELECT')
obj.select_set(True)
bpy.context.view_layer.objects.active = obj
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02, scale_to_bounds=True)
bpy.ops.object.mode_set(mode='OBJECT')
me.uv_layers.active = me.uv_layers[0]
me.uv_layers[0].active_render = True

bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
bpy.ops.object.select_all(action='DESELECT')
obj.select_set(True)
bpy.ops.export_scene.gltf(filepath=GLB_PATH, use_selection=True, export_format='GLB', export_materials='EXPORT', export_texcoords=True, export_normals=True)

# Render preview, top, below
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.device = 'CPU'
scene.cycles.samples = 32
scene.cycles.use_denoising = True
scene.render.resolution_x = 1280
scene.render.resolution_y = 800
scene.render.image_settings.file_format = 'PNG'
if scene.world is None:
    scene.world = bpy.data.worlds.new("World")
scene.world.use_nodes = True
bg = scene.world.node_tree.nodes.get("Background")
if bg:
    bg.inputs[0].default_value = (0.05, 0.05, 0.055, 1.0)
    bg.inputs[1].default_value = 0.85

for o in list(bpy.data.objects):
    if o.type in ('CAMERA', 'LIGHT'):
        bpy.data.objects.remove(o, do_unlink=True)

def add_area(name, loc, target, energy, size):
    ld = bpy.data.lights.new(name=name, type='AREA')
    ld.energy = energy
    ld.size = size
    lo = bpy.data.objects.new(name, ld)
    scene.collection.objects.link(lo)
    lo.location = loc
    lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()

add_area("Key", (1.6, -1.8, 2.0), (0, 0, 0.18), 180, 1.6)
add_area("Fill", (-1.8, 1.5, 1.2), (0, 0, 0.18), 90, 2.2)
add_area("BottomFill", (0.8, -1.2, -1.8), (0, 0, 0.18), 130, 2.0)

cd = bpy.data.cameras.new("Cam")
cam = bpy.data.objects.new("Cam", cd)
scene.collection.objects.link(cam)
scene.camera = cam

for fn, (loc, tgt) in {
    "preview.png": ((1.15, -1.15, 0.92), (0.0, 0.0, 0.16)),
    "top.png": ((0.0, -0.02, 1.55), (0.0, 0.0, 0.18)),
    "below.png": ((0.85, -1.05, -0.95), (0.0, -0.02, 0.16)),
}.items():
    cam.location = loc
    cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(ROOT, "P03v2", fn)
    bpy.ops.render.render(write_still=True)
print("P03v2 seamless fix done.")
