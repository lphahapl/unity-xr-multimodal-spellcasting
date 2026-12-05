"""Stage a frozen R4 capture into the existing private Unity project; never address a headset."""
from pathlib import Path
from hashlib import file_digest
import shutil, json, xml.etree.ElementTree as ET
root=Path("D:/UnityProjects/NarutoVR-PICO")
cap=root/"Tools/Validation/Evidence/PicoSealCalibration1128/capture"
work=root/"Library/SealCalibration1128"
project=work/"CaptureProject"
r3=cap/"source/R3"
r4=cap/"source/R4"
ev=cap/"evidence/R4/build"
prefix="Assets/scripts/logic/SealLab/"
def sha(p):
    with p.open("rb") as f:
        return file_digest(f,"sha256").hexdigest()
def save(name,data):
    (ev/name).write_text(json.dumps(data,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")
def stage(extra=None):
    assert not (project/"Temp/UnityLockfile").exists(), "CaptureProject in use"
    assert sha(root/"Builds/Pico/PicoSealCalibration1128-R3.apk")=="41119c9606d92168232accc7a9ef6ac63a2346efc65846fadb82bb5feb5c3b4a"
    prior=json.loads((cap/"evidence/R3/build-summary.json").read_text())["capture_input_hashes"]
    for name,base in prior.items():
        if name.startswith(prefix) and Path(name).name in ("SealCalibrationSession.cs","SealCalibrationGuide.cs"):
            continue
        assert sha(project/name)==base,name
    items={}
    def copy(src,dst):
        target=(project/dst).resolve()
        assert target.is_relative_to(project),dst
        target.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(src,target)
        assert sha(target)==sha(src)
        items[dst]={"input":src.relative_to(root).as_posix(),"sha256":sha(target)}
    for name in ("SealCalibrationSession","SealCalibrationGuide","RgbSessionCapture","RgbEnterpriseCamera","RgbTrialCoverage"):
        copy(r4/(name+".cs"),prefix+name+".cs")
    if (r4/"RgbSessionBackend.cs").is_file(): copy(r4/"RgbSessionBackend.cs",prefix+"RgbSessionBackend.cs")
    copy(r3/"CaptureContinuation.cs",prefix+"CaptureContinuation.cs")
    # A warm source scan observed a subsequently created Unity-ignored fixture under Tests~.
    # Remove only this private staged fixture if it matches its author file.
    fixture="CameraRuntime/Tests~/check-layout.cs"
    placed=(project/prefix/fixture).resolve()
    assert placed.is_relative_to(project.resolve())
    if placed.exists():
        assert sha(placed)==sha(r4/fixture)
        placed.unlink()
    for module in ("FrameWriter","CameraRuntime"):
        files=[p for p in sorted((r4/module).rglob("*.cs"))
               if not {s.rstrip("~").lower() for s in p.relative_to(r4/module).parts} & {"editor","fixtures","tests","qa","test","examples"}]
        assert files,"Missing "+module
        for f in files: copy(f,prefix+f.relative_to(r4).as_posix())
    native=list((r4/"CameraRuntime").rglob("libpico_rgb_capture.so"))
    assert len(native)==1,native
    dest="Assets/Plugins/Android/arm64-v8a/libpico_rgb_capture.so"
    copy(native[0],dest)
    copy(cap/"build/R4/libpico_rgb_capture.so.meta",dest+".meta")
    expected=[]
    for n in ("gui","ju","zhun","sheng","heng","lv"):
        local="Resources/SealCaptureGuide/"+n+".png"
        expected.append("Assets/"+local)
        for suf in ("",".meta"): copy(r3/(local+suf),"Assets/"+local+suf)
    (work/"R4/packed-image-paths.txt").write_text("\n".join(expected)+"\n")
    copy(cap/"build/R4/ExportSealCapture.cs","Assets/scripts/logic/Editor/Environment/ExportSealCapture.cs")
    asm=project/"Assets/scripts/NarutoVR.Game.Runtime.asmdef"
    data=json.loads(asm.read_text(encoding="utf-8-sig"))
    if "PICO.TobSupport" not in data["references"]: data["references"].append("PICO.TobSupport")
    asm.write_text(json.dumps(data,ensure_ascii=False,indent=4)+"\n",encoding="utf-8")
    items["Assets/scripts/NarutoVR.Game.Runtime.asmdef"]={"input":"R3 runtime assembly definition plus installed PICO.TobSupport", "sha256":sha(asm)}
    manifest=project/"Assets/Plugins/Android/AndroidManifest.xml"
    # The capture-only R3 manifest has no CAMERA permission. Preserve formatting/other entries.
    s=manifest.read_text(encoding="utf-8-sig")
    if "android.permission.CAMERA" not in s:
        assert s.count("</manifest>")==1
        s=s.replace("</manifest>",'  <uses-permission android:name="android.permission.CAMERA" />\n</manifest>')
    tag='android:name="unityplayer.SkipPermissionsDialog" android:value='
    assert s.count(tag)==1
    s=s.replace(tag+'"false"',tag+'"true"')
    manifest.write_text(s,encoding="utf-8")
    ns="{http://schemas.android.com/apk/res/android}"
    tree=ET.parse(manifest).getroot()
    assert any(p.get(ns+"name")=="android.permission.CAMERA" for p in tree.findall("uses-permission"))
    assert any(p.get(ns+"name")=="unityplayer.SkipPermissionsDialog" and p.get(ns+"value")=="true" for p in tree.findall("./application/meta-data"))
    save("stage-inputs.json",items)
    save("manifest-staging.json",{"privateManifestSha256":sha(manifest),"cameraPermission":True,"skipAutomaticRequests":True})
    print("Staged",len(items),"package inputs")
if __name__=="__main__": stage()
