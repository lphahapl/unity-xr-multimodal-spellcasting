"""Headless Blender + Pillow review sheet generator for Hunyuan GLB assets.

Usage (via system Python; spawns Blender headless automatically):
    python render_review_sheet.py <input.glb> <output_prefix> [--samples 32] [--size 768] [--engine CYCLES]

Usage (directly inside Blender):
    blender -b --factory-startup --python render_review_sheet.py -- <input.glb> <output_prefix> [--samples 32] [--size 768]

Outputs:
    <output_prefix>_review.png      (2x2 numbered review sheet, 768x768 per panel)
    <output_prefix>_metrics.json    (mesh/vertex/triangle counts, bounding box, file stats)
    <output_dir>/metrics.json       (merged summary map keyed by asset prefix)
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

DEFAULT_BLENDER_CANDIDATES = [
    r"D:\Blender\Blender 5.2\blender.exe",
    r"C:\Program Files\Blender Foundation\Blender 5.2\blender.exe",
    r"C:\Program Files\Blender Foundation\Blender 4.5\blender.exe",
    r"C:\Program Files\Blender Foundation\Blender 4.4\blender.exe",
    r"C:\Program Files\Blender Foundation\Blender 4.3\blender.exe",
    r"C:\Program Files\Blender Foundation\Blender 4.2\blender.exe",
]

PANELS = [
    ("01", "01_正面 (Front -Z)", (0.0, -1.0, 0.0), (0.0, 0.0, 1.0), False),
    ("02", "02_背面 (Back +Z)", (0.0, 1.0, 0.0), (0.0, 0.0, 1.0), False),
    ("03", "03_仰视底部 (Bottom-Up -Y)", (0.0, 0.0, -1.0), (0.0, -1.0, 0.0), False),
    ("04", "04_灰模拼装视角 (Clay Matte 3/4)", (0.85, -1.05, 0.68), (0.0, 0.0, 1.0), True),
]


def _in_blender() -> bool:
    try:
        import bpy  # noqa: F401
        return True
    except ImportError:
        return False


def _resolve_outputs(output_prefix: str) -> tuple[Path, Path, Path, str]:
    prefix_path = Path(output_prefix)
    stem = prefix_path.name
    if stem.endswith("_review"):
        base_stem = stem[: -len("_review")]
        review_png = prefix_path.with_name(f"{stem}.png")
    else:
        base_stem = stem
        review_png = prefix_path.with_name(f"{stem}_review.png")
    metrics_json = prefix_path.with_name(f"{base_stem}_metrics.json")
    summary_json = prefix_path.parent / "metrics.json"
    return review_png, metrics_json, summary_json, base_stem


def _sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def _find_blender(explicit: str | None = None) -> str:
    if explicit and Path(explicit).is_file():
        return explicit
    env_path = os.environ.get("BLENDER_EXE")
    if env_path and Path(env_path).is_file():
        return env_path
    which = shutil.which("blender")
    if which:
        return which
    for cand in DEFAULT_BLENDER_CANDIDATES:
        if Path(cand).is_file():
            return cand
    for root_dir in (
        Path(r"C:\Program Files\Blender Foundation"),
        Path(r"D:\Blender"),
    ):
        if root_dir.is_dir():
            found = sorted(root_dir.glob("**/blender.exe"), reverse=True)
            if found:
                return str(found[0])
    raise FileNotFoundError("Could not locate blender.exe; pass --blender <path>")


def _stitch_panels(
    panel_paths: list[tuple[str, Path]],
    out_png: Path,
    panel_size: int,
    metrics: dict,
) -> None:
    from PIL import Image, ImageDraw, ImageFont

    header_h = 44
    footer_h = 34
    label_h = 32
    pad = 14
    cell_w = panel_size
    cell_h = panel_size + label_h

    sheet_w = pad * 3 + cell_w * 2
    sheet_h = header_h + pad * 3 + cell_h * 2 + footer_h

    sheet = Image.new("RGB", (sheet_w, sheet_h), (34, 36, 40))
    draw = ImageDraw.Draw(sheet)

    font_path = Path(r"C:\Windows\Fonts\msyh.ttc")
    if font_path.is_file():
        font_title = ImageFont.truetype(str(font_path), 20)
        font_label = ImageFont.truetype(str(font_path), 18)
        font_footer = ImageFont.truetype(str(font_path), 15)
    else:
        font_title = ImageFont.load_default()
        font_label = ImageFont.load_default()
        font_footer = ImageFont.load_default()

    glb_name = Path(metrics["input_glb"]).name
    size_xyz = metrics["bbox_gltf_xyz"]["size"]
    header_text = (
        f"{glb_name}  |  Meshes: {metrics['mesh_count']}  "
        f"Verts: {metrics['vertex_count']:,}  Tris: {metrics['triangle_count']:,}  "
        f"Size(X,Y,Z): ({size_xyz[0]:.3f}, {size_xyz[1]:.3f}, {size_xyz[2]:.3f}) m"
    )
    draw.text((pad, 10), header_text, font=font_title, fill=(238, 236, 228))

    for idx, (label, panel_file) in enumerate(panel_paths):
        col = idx % 2
        row = idx // 2
        x = pad + col * (cell_w + pad)
        y = header_h + pad + row * (cell_h + pad)

        draw.rectangle([x, y, x + cell_w - 1, y + label_h - 1], fill=(48, 51, 58))
        draw.text((x + 10, y + 5), label, font=font_label, fill=(245, 225, 175))

        with Image.open(panel_file) as im:
            rgb = im.convert("RGB")
            if rgb.size != (panel_size, panel_size):
                rgb = rgb.resize((panel_size, panel_size), Image.Resampling.LANCZOS)
            sheet.paste(rgb, (x, y + label_h))

    footer_text = (
        f"Engine: {metrics['render_engine']} ({metrics['samples']} spp, {panel_size}x{panel_size}/panel)  |  "
        f"File: {metrics['file_size_bytes']:,} bytes  |  SHA-256: {metrics['sha256'][:16]}..."
    )
    draw.text((pad, sheet_h - footer_h + 7), footer_text, font=font_footer, fill=(185, 190, 198))

    out_png.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_png, format="PNG")


def _update_summary_json(summary_json: Path, key: str, entry: dict) -> None:
    data: dict = {}
    if summary_json.is_file():
        try:
            data = json.loads(summary_json.read_text(encoding="utf-8"))
        except Exception:
            data = {}
    if not isinstance(data, dict):
        data = {}
    data[key] = entry
    summary_json.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")


def _run_blender_worker(args: argparse.Namespace) -> None:
    import bpy
    from mathutils import Matrix, Vector

    input_glb = Path(args.input_glb).resolve()
    if not input_glb.is_file():
        raise FileNotFoundError(f"Input GLB not found: {input_glb}")

    review_png, metrics_json, summary_json, base_stem = _resolve_outputs(args.output_prefix)
    review_png.parent.mkdir(parents=True, exist_ok=True)

    # Reset to clean empty scene
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene

    # Import GLB
    bpy.ops.import_scene.gltf(filepath=str(input_glb))

    depsgraph = bpy.context.evaluated_depsgraph_get()
    mesh_objects = [o for o in scene.objects if o.type == "MESH"]
    if not mesh_objects:
        raise RuntimeError(f"No MESH objects found after importing {input_glb}")

    total_verts = 0
    total_polys = 0
    total_tris = 0
    all_world_pts: list[Vector] = []
    material_names: set[str] = set()

    for obj in mesh_objects:
        obj.hide_render = False
        obj.hide_set(False)
        eval_obj = obj.evaluated_get(depsgraph)
        mesh = eval_obj.to_mesh()
        mesh.calc_loop_triangles()
        total_verts += len(mesh.vertices)
        total_polys += len(mesh.polygons)
        total_tris += len(mesh.loop_triangles)
        mat_world = eval_obj.matrix_world
        for v in mesh.vertices:
            all_world_pts.append(mat_world @ v.co)
        for slot in obj.material_slots:
            if slot.material:
                material_names.add(slot.material.name)
        eval_obj.to_mesh_clear()

    xs = [p.x for p in all_world_pts]
    ys = [p.y for p in all_world_pts]
    zs = [p.z for p in all_world_pts]
    min_b = Vector((min(xs), min(ys), min(zs)))
    max_b = Vector((max(xs), max(ys), max(zs)))
    size_b = max_b - min_b
    center_b = (min_b + max_b) * 0.5

    # glTF Y-up mapping from Blender Z-up: gltf(x, y, z) = blender(x, z, -y)
    min_g = [round(min_b.x, 5), round(min_b.z, 5), round(-max_b.y, 5)]
    max_g = [round(max_b.x, 5), round(max_b.z, 5), round(-min_b.y, 5)]
    size_g = [round(size_b.x, 5), round(size_b.z, 5), round(size_b.y, 5)]
    center_g = [round(center_b.x, 5), round(center_b.z, 5), round(-center_b.y, 5)]

    # Configure render engine (prefer CYCLES CPU, or EEVEE with fallback to CYCLES CPU)
    chosen_engine = args.engine
    if chosen_engine == "BLENDER_EEVEE_NEXT":
        available = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
        if "BLENDER_EEVEE_NEXT" in available:
            chosen_engine = "BLENDER_EEVEE_NEXT"
        elif "BLENDER_EEVEE" in available:
            chosen_engine = "BLENDER_EEVEE"
        else:
            chosen_engine = "CYCLES"

    def _configure_cycles() -> str:
        scene.render.engine = "CYCLES"
        scene.cycles.device = "CPU"
        scene.cycles.samples = args.samples
        scene.cycles.use_denoising = True
        scene.cycles.max_bounces = 4
        scene.cycles.diffuse_bounces = 2
        scene.cycles.glossy_bounces = 2
        return "CYCLES"

    if chosen_engine == "CYCLES":
        chosen_engine = _configure_cycles()
    else:
        try:
            scene.render.engine = chosen_engine
        except Exception:
            chosen_engine = _configure_cycles()

    scene.render.resolution_x = args.size
    scene.render.resolution_y = args.size
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"

    # Neutral studio world + 3-point + bottom fill lighting so back/bottom are readable
    world = bpy.data.worlds.new("ReviewWorld")
    scene.world = world
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value = (0.24, 0.25, 0.27, 1.0)
    bg.inputs[1].default_value = 0.85

    def _add_sun(name: str, direction: tuple[float, float, float], energy: float, angle: float = 0.25) -> None:
        bpy.ops.object.light_add(type="SUN", location=(0.0, 0.0, 10.0))
        lt = bpy.context.object
        lt.name = name
        lt.data.energy = energy
        lt.data.angle = angle
        lt.rotation_euler = Vector(direction).to_track_quat("-Z", "Y").to_euler()

    _add_sun("KeySun", (0.55, 0.85, -0.75), 2.4, 0.2)
    _add_sun("BackSun", (-0.5, -0.9, -0.5), 1.8, 0.3)
    _add_sun("BottomFillSun", (0.25, 0.25, 1.0), 1.6, 0.5)

    bpy.ops.object.camera_add()
    cam = bpy.context.object
    cam.name = "ReviewCam"
    cam.data.type = "ORTHO"
    cam.data.clip_start = 0.01
    cam.data.clip_end = 1000.0
    scene.camera = cam

    # Save original materials to restore if needed, and prepare Clay Matte material
    orig_mats = {obj.name: [slot.material for slot in obj.material_slots] for obj in mesh_objects}
    clay_mat = bpy.data.materials.new("ClayMatteReview")
    clay_mat.use_nodes = True
    nt = clay_mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (0.56, 0.55, 0.52, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.78
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.25
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 8
    ao.inputs["Distance"].default_value = max(0.15, max(size_b.x, size_b.y, size_b.z) * 0.12)
    ao.inputs["Color"].default_value = (0.62, 0.61, 0.58, 1.0)
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs["Factor"].default_value = 0.55
    mix.inputs["A"].default_value = (0.62, 0.61, 0.58, 1.0)
    nt.links.new(ao.outputs["Color"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])

    diag = max(size_b.length, 0.01)
    cam_dist = diag * 3.0

    # Sample bounding points (subsampled if huge mesh) for tight ortho framing
    step = max(1, len(all_world_pts) // 8000)
    sample_pts = all_world_pts[::step]

    tmp_dir = Path(tempfile.mkdtemp(prefix="hunyuan_review_"))
    panel_files: list[tuple[str, Path]] = []

    try:
        for code, label, offset_dir, up_hint, use_clay in PANELS:
            if use_clay:
                for obj in mesh_objects:
                    if len(obj.data.materials) == 0:
                        obj.data.materials.append(clay_mat)
                    else:
                        for i in range(len(obj.material_slots)):
                            obj.material_slots[i].material = clay_mat
            else:
                for obj in mesh_objects:
                    saved = orig_mats[obj.name]
                    for i, m in enumerate(saved):
                        if i < len(obj.material_slots):
                            obj.material_slots[i].material = m

            view_dir = Vector(offset_dir).normalized()  # from target toward camera
            look_dir = -view_dir
            up_vec = Vector(up_hint).normalized()
            if abs(look_dir.dot(up_vec)) > 0.999:
                up_vec = Vector((0.0, 1.0, 0.0))

            # Build camera matrix explicitly: -Z = look_dir, +Y = up_ortho, +X = right
            z_axis = -look_dir
            x_axis = up_vec.cross(z_axis).normalized()
            y_axis = z_axis.cross(x_axis).normalized()
            rot_mat = Matrix((x_axis, y_axis, z_axis)).transposed().to_4x4()

            cam.location = center_b + view_dir * cam_dist
            cam.rotation_euler = rot_mat.to_euler()
            bpy.context.view_layer.update()

            cam_inv = cam.matrix_world.inverted()
            proj = [cam_inv @ p for p in sample_pts]
            px_min = min(p.x for p in proj)
            px_max = max(p.x for p in proj)
            py_min = min(p.y for p in proj)
            py_max = max(p.y for p in proj)

            # Re-center camera in its local XY plane so the silhouette sits dead-center
            cx_off = (px_min + px_max) * 0.5
            cy_off = (py_min + py_max) * 0.5
            cam.location += x_axis * cx_off + y_axis * cy_off
            span = max(px_max - px_min, py_max - py_min, 0.01)
            cam.data.ortho_scale = span * 1.18

            panel_path = tmp_dir / f"{base_stem}_{code}.png"
            scene.render.filepath = str(panel_path)

            try:
                bpy.ops.render.render(write_still=True)
            except Exception:
                if scene.render.engine != "CYCLES":
                    chosen_engine = _configure_cycles()
                    bpy.ops.render.render(write_still=True)
                else:
                    raise

            panel_files.append((label, panel_path))

        metrics = {
            "id": base_stem,
            "input_glb": str(input_glb),
            "review_png": str(review_png),
            "file_size_bytes": input_glb.stat().st_size,
            "sha256": _sha256_file(input_glb),
            "mesh_count": len(mesh_objects),
            "vertex_count": total_verts,
            "polygon_count": total_polys,
            "triangle_count": total_tris,
            "material_count": len(material_names),
            "material_names": sorted(material_names),
            "bbox_gltf_xyz": {
                "min": min_g,
                "max": max_g,
                "size": size_g,
                "center": center_g,
            },
            "bbox_blender_xyz": {
                "min": [round(min_b.x, 5), round(min_b.y, 5), round(min_b.z, 5)],
                "max": [round(max_b.x, 5), round(max_b.y, 5), round(max_b.z, 5)],
                "size": [round(size_b.x, 5), round(size_b.y, 5), round(size_b.z, 5)],
                "center": [round(center_b.x, 5), round(center_b.y, 5), round(center_b.z, 5)],
            },
            "render_engine": chosen_engine,
            "samples": args.samples if chosen_engine == "CYCLES" else 1,
            "panel_size": args.size,
        }

        metrics_json.write_text(json.dumps(metrics, ensure_ascii=False, indent=2), encoding="utf-8")
        _update_summary_json(summary_json, base_stem, metrics)

        # Save panel metadata for external Pillow stitching if PIL is not inside Blender's Python
        manifest = {
            "review_png": str(review_png),
            "panel_size": args.size,
            "metrics": metrics,
            "panels": [[lbl, str(p)] for lbl, p in panel_files],
        }
        try:
            _stitch_panels(panel_files, review_png, args.size, metrics)
        except ImportError:
            manifest_path = Path(args.panel_manifest) if args.panel_manifest else (tmp_dir / "manifest.json")
            manifest_path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
            # Keep tmp_dir alive for parent Python process to stitch & clean up
            print(f"PANEL_MANIFEST:{manifest_path}", flush=True)
            return
    finally:
        if not args.panel_manifest:
            shutil.rmtree(tmp_dir, ignore_errors=True)

    print(f"REVIEW_PNG:{review_png}", flush=True)
    print(f"METRICS_JSON:{metrics_json}", flush=True)


def _run_host_launcher(args: argparse.Namespace) -> int:
    blender_exe = _find_blender(args.blender)
    input_glb = Path(args.input_glb).resolve()
    if not input_glb.is_file():
        raise FileNotFoundError(f"Input GLB not found: {input_glb}")

    review_png, metrics_json, _, _ = _resolve_outputs(args.output_prefix)
    review_png.parent.mkdir(parents=True, exist_ok=True)

    tmp_manifest_dir = Path(tempfile.mkdtemp(prefix="hunyuan_manifest_"))
    manifest_path = tmp_manifest_dir / "manifest.json"
    try:
        cmd = [
            blender_exe,
            "-b",
            "--factory-startup",
            "--python",
            str(Path(__file__).resolve()),
            "--",
            str(input_glb),
            str(args.output_prefix),
            "--samples",
            str(args.samples),
            "--size",
            str(args.size),
            "--engine",
            args.engine,
            "--panel-manifest",
            str(manifest_path),
        ]
        proc = subprocess.run(cmd, check=False)
        if proc.returncode != 0:
            return proc.returncode

        if manifest_path.is_file():
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
            panel_paths = [(lbl, Path(p)) for lbl, p in manifest["panels"]]
            try:
                _stitch_panels(
                    panel_paths,
                    Path(manifest["review_png"]),
                    int(manifest["panel_size"]),
                    manifest["metrics"],
                )
            finally:
                for _, p in panel_paths:
                    shutil.rmtree(p.parent, ignore_errors=True)
        if not review_png.is_file():
            raise RuntimeError(f"Expected review PNG was not created: {review_png}")
        print(f"Generated: {review_png}")
        print(f"Metrics:   {metrics_json}")
        return 0
    finally:
        shutil.rmtree(tmp_manifest_dir, ignore_errors=True)


def _parse_args(argv: list[str]) -> argparse.Namespace:
    if "--" in argv:
        argv = argv[argv.index("--") + 1 :]
    parser = argparse.ArgumentParser(description="Render 4-panel GLB review sheet.")
    parser.add_argument("input_glb", help="Path to input .glb file")
    parser.add_argument("output_prefix", help="Output path prefix (e.g. .../P01)")
    parser.add_argument("--samples", type=int, default=32, help="CYCLES CPU sample count")
    parser.add_argument("--size", type=int, default=768, help="Per-panel resolution (square)")
    parser.add_argument(
        "--engine",
        default="CYCLES",
        choices=["CYCLES", "BLENDER_EEVEE_NEXT", "BLENDER_EEVEE"],
        help="Render engine (default CYCLES CPU)",
    )
    parser.add_argument("--blender", default=None, help="Explicit path to blender.exe")
    parser.add_argument("--panel-manifest", default=None, help=argparse.SUPPRESS)
    return parser.parse_args(argv)


def main() -> int:
    args = _parse_args(sys.argv[1:])
    if _in_blender():
        _run_blender_worker(args)
        return 0
    return _run_host_launcher(args)


if __name__ == "__main__":
    raise SystemExit(main())
