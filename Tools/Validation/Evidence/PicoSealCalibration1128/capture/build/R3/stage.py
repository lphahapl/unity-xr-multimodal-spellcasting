"""Stage the three frozen R3 scripts and six reference textures in the private Unity project."""
from pathlib import Path
import hashlib
import json
import re
import shutil
root=Path("D:/UnityProjects/NarutoVR-PICO").resolve()
work=root/"Library/SealCalibration1128"
proj=work/"CaptureProject"
cap=root/"Tools/Validation/Evidence/PicoSealCalibration1128/capture"
freeze=cap/"source/R3"
evidence=cap/"evidence/R3"
def sha(p):
    with p.open("rb") as f: return hashlib.file_digest(f,"sha256").hexdigest()
assert sha(root/"Builds/Pico/PicoSealCalibration1128-R2.apk")=="6b7353f788eadb481bbd7528127b4221dfe1c5bbe0c165cd94141926c89daaca"
assert not (proj/'Temp/UnityLockfile').exists(), "Isolated editor is in use"
r2=json.loads((cap/"evidence/R2/build-summary.json").read_text())
for rel,h in r2["capture_input_hashes"].items():
    if rel.endswith('/SealCalibrationSession.cs'): continue
    assert sha(proj/rel)==h,rel
inputs={}
def stage(src, target):
    dst=(proj/target).resolve()
    assert dst.is_relative_to(proj)
    dst.parent.mkdir(parents=True,exist_ok=True)
    shutil.copyfile(src,dst)
    assert sha(src)==sha(dst)
    inputs[target]=dict(input=str(src.relative_to(root)),sha256=sha(dst))
images=[]
for name in ("gui","ju","zhun","sheng","heng","lv"):
    suffix="Resources/SealCaptureGuide/"+name+".png"
    images.append("Assets/"+suffix)
    stage(freeze/suffix, "Assets/"+suffix)
    stage(freeze/(suffix+".meta"), "Assets/"+suffix+".meta")
for script in ("SealCalibrationSession.cs","SealCalibrationGuide.cs","CaptureContinuation.cs"):
    stage(freeze/script,"Assets/scripts/logic/SealLab/"+script)
stage(cap/"build/R3/ExportSealCapture.cs","Assets/scripts/logic/Editor/Environment/ExportSealCapture.cs")
(work/"R3/packed-image-paths.txt").write_text("\n".join(images)+"\n",encoding="utf-8")
(evidence/"stage-inputs.json").write_text(json.dumps(inputs,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
print("Staged",len(inputs),"inputs into",proj)
