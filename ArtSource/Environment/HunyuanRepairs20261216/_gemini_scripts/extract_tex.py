import bpy, os

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "W01", "W01.blend"))
for o in bpy.data.objects:
    if o.type != "MESH":
        continue
    me = o.data
    uv = me.uv_layers[0].data
    us = [d.uv.x for d in uv]
    vs = [d.uv.y for d in uv]
    print(o.name, "UV x:", round(min(us),3), round(max(us),3), "y:", round(min(vs),3), round(max(vs),3))

for fn, imgname in [("W01/W01.blend","W01.png"), ("W02/W02.blend","W02.png"), ("W03/W03.blend","W03.png"), ("W07/W07.blend","W07.png"), ("P01/P01.blend","P01.png")]:
    bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, fn))
    im = bpy.data.images.get(imgname)
    if im:
        outp = os.path.join(ROOT, "_gemini_scripts", "tex_" + imgname)
        im.filepath_raw = outp
        im.file_format = 'PNG'
        im.save()
        print("Saved", outp, im.size[:])
