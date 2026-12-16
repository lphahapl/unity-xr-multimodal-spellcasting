import bpy, math, os

ROOT = r"D:\UnityProjects\NarutoVR-PICO\ArtSource\Environment\HunyuanRepairs20261216"

def add_uv1_lightmap(obj):
    me = obj.data
    # Remove any old UVMap_Lightmap to regenerate cleanly
    while len(me.uv_layers) > 1:
        me.uv_layers.remove(me.uv_layers[-1])
    uv0 = me.uv_layers[0]
    uv1 = me.uv_layers.new(name="UVMap_Lightmap")
    me.uv_layers.active = uv1
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    me.uv_layers.active = uv0
    uv0.active_render = True

for name in ["P01", "P01B", "P01Corner"]:
    bp = os.path.join(ROOT, name, f"{name}.blend")
    gp = os.path.join(ROOT, name, f"{name}.glb")
    bpy.ops.wm.open_mainfile(filepath=bp)
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    for o in meshes:
        add_uv1_lightmap(o)
    bpy.ops.wm.save_as_mainfile(filepath=bp)
    bpy.ops.object.select_all(action='DESELECT')
    for o in meshes:
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=gp, use_selection=True, export_format='GLB', export_materials='EXPORT', export_texcoords=True, export_normals=True)
    print(f"Updated UVMap_Lightmap on {name} ({len(meshes)} meshes) -> {gp}")
