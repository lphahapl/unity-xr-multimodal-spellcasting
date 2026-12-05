from pathlib import Path
import json, shutil
stage=Path("D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128")
project=stage/"CaptureProject"
manifest=project/"Packages/manifest.json"
settings=json.loads(manifest.read_text(encoding="utf-8-sig"))
locked=json.loads((Path("D:/UnityProjects/NarutoVR-PICO/Packages/packages-lock.json")).read_text(encoding="utf-8-sig"))["dependencies"]
rows=[]
for key, entry in locked.items():
    if entry["source"] not in ("registry","git"): continue
    target=stage/"pkgs"/key
    if not target.exists():
        [src]=list((project/"Library/PackageCache").glob(key+"@*"))
        shutil.copytree(src,target)
    info=json.loads((target/"package.json").read_text(encoding="utf-8-sig"))
    assert info["name"]==key and (entry["source"]=="git" or info["version"]==entry["version"]), key
    settings["dependencies"][key]="file:../../pkgs/"+key
    rows.append({"name":key, "version":info["version"], "original":entry["version"]})
manifest.write_text(json.dumps(settings,indent=2)+"\n",encoding="utf-8")
(stage/"offline-packages.json").write_text(json.dumps(rows, indent=2),encoding="utf-8")
print(len(rows), "offline verified packages")

