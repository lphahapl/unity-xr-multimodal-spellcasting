"""Analyze actual Unity camera frames. Never composites or edits the capture evidence."""
from pathlib import Path
import json
from hashlib import sha256
import cv2
import numpy as np

project = Path.cwd()
folder = project / "Tools/Validation/Evidence/PicoSealCalibration1128/capture/evidence/R3/visual"
art = project / "Tools/Validation/Evidence/PicoSealCalibration1128/capture/plans/现场手形"
export = project / "Library/SealCalibration1128/CaptureProject"
metadata = json.loads((folder/"unity-frames.json").read_text(encoding="utf-8-sig"))
expected = {"规印":"gui","矩印":"ju","准印":"zhun","衡印":"heng","律印":"lv"}
no_target = {"09-exit","10-open","11-fist","12-nearmiss","14-precover","18-coveredready","19-coveredneutral"}
result = []
issues = []
def image(p):
    return cv2.imdecode(np.fromfile(str(p), dtype=np.uint8), cv2.IMREAD_UNCHANGED)
def crop_rect(r):
    return tuple(float(r[k]) for k in ["x","y","width","height"])
def overlap(a,b):
    x,y,w,h = a
    u,v,W,H = b
    return max(0,min(x+w,u+W)-max(x,u))*max(0,min(y+h,v+H)-max(y,v))
def similarity(samples, template, bg):
    target = samples.astype(np.float32) / 255
    source = template.astype(np.float32) / 255
    if source.ndim == 3 and source.shape[2] == 4:
        source = source[:,:,:3] * source[:,:,3:] + bg[None,None,:] * (1-source[:,:,3:])
    source = cv2.cvtColor(source,cv2.COLOR_BGR2GRAY)
    target = cv2.cvtColor(target,cv2.COLOR_BGR2GRAY)
    edge = target.shape
    source = cv2.resize(source,(edge[1],edge[0]),interpolation=cv2.INTER_AREA)
    if min(target.shape)<12:
        return -1
    # Sample with a small registration tolerance for floor-rounded projected pixel boundaries.
    small = source[3:-3,3:-3]
    return round(float(cv2.matchTemplate(target,small,cv2.TM_CCOEFF_NORMED).max()),5)
for row in metadata["frames"]:
    path = folder / row["file"]
    shot = image(path)
    assert shot.shape[:2] == (metadata["height"],metadata["width"]) and shot.std()>3
    graphics = row["graphics"]
    texts = [g for g in graphics if g.get("text","").strip()]
    photos = [g for g in graphics if "/SealCaptureGuide/" in g.get("textureAsset","")]
    if bool(photos)!=row["guideVisible"] or row["guideKey"]!=("SealCaptureGuide/"+photos[0]["texture"] if photos else ""):
        issues.append((path.name,"guide metadata disagrees with world-space mesh"))
    text_output = [{"node":x["name"],"text":x["text"],"bbox":crop_rect(x["bounds"]),
                    "requiredHeight":x["requiredTextHeight"],"availableHeight":x["availableTextHeight"]} for x in texts]
    for g in texts:
        if g["requiredTextHeight"]>g["availableTextHeight"]+2:
            issues.append((path.name,g["name"],"text exceeds UI slot height",g["requiredTextHeight"],g["availableTextHeight"]))
    item = dict(file=path.name, sha256=sha256(path.read_bytes()).hexdigest(),phase=row["phase"],target=row["target"],
                trialKind=row["trialKind"],textures=[g["texture"] for g in photos],texts=text_output)
    if path.stem in no_target and photos:
        issues.append((path.name,"unexpected target photo"))
    if (path.stem[:2] in ("01","02","03","04","05","08","15","16","17")):
        if len(photos)!=1 or photos[0]["texture"] != expected[row["target"]]:
            issues.append((path.name,"expected one matching reference photo"))
    for g in texts+photos:
        x,y,w,h = crop_rect(g["bounds"])
        if x<0 or y<0 or w<=0 or h<=0 or x+w>metadata["width"] or y+h>metadata["height"]:
            issues.append((path.name,g["name"],"outside camera"))
    for g in photos:
        x,y,w,h = crop_rect(g["bounds"])
        left,top,right,bottom=round(x),round(y),round(x+w),round(y+h)
        if min(w,h)<20: issues.append((path.name,"photo size too small")); continue
        asset = export/g["textureAsset"]
        ref = art / (row["target"]+".png")
        assert asset.read_bytes() == ref.read_bytes(), f"imported art differs: {asset}"
        reference = image(ref)
        samples = shot[top:bottom,left:right,:3]
        border = np.concatenate([shot[max(top-2,0),left:right,:3],shot[min(bottom+1,shot.shape[0]-1),left:right,:3]])
        bg = np.median(border,axis=0).astype(np.float32)/255
        u,v,du,dv=crop_rect(g["uv"])
        assert abs(u)<1e-4 and abs(v)<1e-4 and abs(du-1)<1e-4 and abs(dv-1)<1e-4, g["uv"]
        scores = {key:similarity(samples,candidate,bg) for key,candidate in (
            ("asSupplied",reference),("horizontalMirror",np.fliplr(reference)),("upsideDown",np.flipud(reference)),
            ("rotated180",np.flipud(np.fliplr(reference))))}
        item["imageBounds"]=crop_rect(g["bounds"])
        item["orientationScores"]=scores
        item["suppliedSha256"]=sha256(ref.read_bytes()).hexdigest()
        item["overlapWithTextPixels"]=round(sum(overlap(crop_rect(g["bounds"]),crop_rect(t["bounds"])) for t in texts),2)
        if scores["asSupplied"]<.55 or scores["asSupplied"]<max(v for k,v in scores.items() if k!="asSupplied")+.035:
            issues.append((path.name,"camera pixels inconclusive or mirrored",scores))
        if item["overlapWithTextPixels"]>1:
            issues.append((path.name,"photo overlaps visible text",item["overlapWithTextPixels"]))
    result.append(item)
receipt=dict(scope="19 actual scene camera frames in Unity Editor Play; production HUD rendering, phase/time selected by the fixture; no headset wearer or stereo optics measured.",
            method="URP main camera to 1600 x 1200 target. Projected nondegenerate UI mesh bounds; per-image grayscale normalized cross-correlation against original art in four orientations. No screenshots composed.",
            protocol={k:metadata[k] for k in ("scene","activeDisplays","trials","holdout","phaseWindows","pipeline","graphicsAPI","editorVersion","cameraFov")},
            imageCount=len(result), frames=result, issues=issues, result="PASS" if not issues else "REVIEW")
(folder/"visual-check.json").write_text(json.dumps(receipt,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
print(f"{receipt['result']}: {len(result)} frames, {len(issues)} issues")
for issue in issues: print(issue)

