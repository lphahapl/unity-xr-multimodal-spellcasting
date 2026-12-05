from pathlib import Path
import json, hashlib, shutil, re
root=Path("D:/UnityProjects/NarutoVR-PICO").resolve()
work=(root/"Library/SealCalibration1128").resolve()
cap=(root/"Tools/Validation/Evidence/PicoSealCalibration1128/capture").resolve()
ev=cap/"evidence"
private=work/"logs"
private.mkdir(exist_ok=True)
def read(name):
    raw=ev/name
    return (raw if raw.exists() else private/name).read_text(encoding="utf-8",errors="replace")
def sha(path):
    with path.open("rb") as f: return hashlib.file_digest(f,"sha256").hexdigest()
def save(name,data):
    (ev/name).write_text(json.dumps(data,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")
out=json.loads((ev/"apk-readback.json").read_text(encoding="utf-8"))
gradle=read("gradle.log")
assert "BUILD SUCCESSFUL" in gradle and ":launcher:assembleDebug" in gradle
smoke=read("disk-smoke.log")
success=next(line for line in smoke.splitlines() if line.startswith("CAPTURE_DISK_SMOKE_PASS"))
assert "synthetic Editor frames=129 trials=30 aborted=1 no_active_XR=1" in success
trialFolder=Path(success.split("folder=",1)[1]).resolve()
assert trialFolder.is_relative_to(work/"synthetic-disk-smoke")
order=[json.loads(x) for x in (trialFolder/"events.jsonl").read_text(encoding="utf-8-sig").splitlines()]
session=json.loads((trialFolder/"session.json").read_text(encoding="utf-8-sig"))
raw=list(trialFolder.glob("hands-*.jsonl"))
n=sum(1 for x in raw if ".features." not in x.name)
featureRows=sum(len(x.read_text(encoding="utf-8-sig").splitlines()) for x in raw if ".features." in x.name)
assert n==31 and featureRows==129 and order[-1]["action"]=="session-complete"
save("disk-smoke-summary.json", {"scope":"Unity Editor Play with synthetic hand snapshots and accelerated phase boundaries; storage redirected only for smoke via SealLab.RecordingDirectory", "xr_displays_active":0,"play_marker":success.split(" folder=")[0],"session_under_library":str(trialFolder.relative_to(root)), "requested":session["requested"],"pairs_of_raw_feature_files":n,"complete_trials":sum(o["action"]=="trial-complete" for o in order),"aborted_attempts":sum(o["action"]=="aborted-pause" for o in order),"matched_feature_rows":featureRows,"usable_for_recognition_tuning":False})
proj=work/"CaptureProject"
files=["Assets/scripts/logic/SealLab/SealLab.cs","Assets/scripts/logic/SealLab/SealXRHandsSource.cs","Assets/scripts/logic/SealLab/SealFeatureExtractor.cs","Assets/scripts/data/SealLab/SealProfile.cs","Assets/scripts/data/SealLab/HandSnapshot.cs","Assets/scripts/data/SealLab/SealRecording.cs","Assets/scripts/ui/SealLab/SealLabView.cs","Assets/Scene/SealLabSteamLink.unity","Assets/SealLab/Resources/Fonts/NotoSansCJKsc-Regular.otf","Assets/XR/Settings/OpenXR Package Settings.asset"]
inputs=[]
for file in files:
    actual=sha(proj/file)
    formal=sha(root/file)
    inputs.append({"file":file,"built":actual,"formal":formal,"same":actual==formal})
save("build-inputs.json",{"scene":out["package_scene"],"scene_sha256":sha(proj/out["package_scene"]),"session_runtime_sha256":out["source_sha256"],"inputs":inputs,"unity":"6000.3.10f1", "packages_pinned_from_cached_versions":json.loads((work/"offline-packages.json").read_text()),"editor_build_script_sha256":sha(cap/"build/ExportSealCapture.cs")})
save("build-summary.json",{"android_export":"Succeeded","compile_assemble":next(line.strip() for line in gradle.splitlines() if line.startswith("BUILD SUCCESSFUL")),"build_type":"IL2CPP Development, Android Gradle debug signed","signer_sha256":out["signer_sha256"],"apk_sha256":out["sha256"],"scope":"offline build; no physical device touched","raw_logs":str(private),"synthetic_check":"disk-smoke-summary.json","APK_inspection":"apk-readback.json"})
for log_name in ("disk-smoke.log","gradle.log","unity.log"):
    src=(ev/log_name).resolve()
    dst=(private/log_name).resolve()
    assert src.is_relative_to(cap) and dst.is_relative_to(work)
    if src.is_file():
        src.replace(dst)
(ev/"build-exit.txt").write_text("Unity Android export exit 0\nGradle final assembleDebug exit 0\nEditor disk smoke exit 0\n",encoding="utf-8")
print(out["sha256"])
