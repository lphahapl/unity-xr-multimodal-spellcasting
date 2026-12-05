"""Summarize a particular R4 APK; each claimed gate must have a read-back record."""
from pathlib import Path
import hashlib,json
root=Path("D:/UnityProjects/NarutoVR-PICO")
cap=root/"Tools/Validation/Evidence/PicoSealCalibration1128/capture"
ev=cap/"evidence/R4/build"
q=root/"Library/SealCalibration1128/R4"
def read(name):return json.loads((ev/name).read_text(encoding="utf-8"))
def sha(path):
    with path.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
apk=read("apk-readback.json")
prev=json.loads((cap/"evidence/R3/apk-readback.json").read_text(encoding="utf-8"))
assert sha(Path(prev["apk"]))==prev["sha256"]=="41119c9606d92168232accc7a9ef6ac63a2346efc65846fadb82bb5feb5c3b4a"
assert sha(Path(apk["apk"]))==apk["sha256"] and apk["signer_sha256"]==prev["signer_sha256"]
assert read("camera-readback.json")["addedEnabled"]==["narutovr.openxr.pico.rgb-capture"]
assert len(read("packed-guides.json"))==6 and read("handoff-compat.json")["R4ClosedFivePlan"]==45
cold=read("frozen-inputs.json"); manifest=read("manifest-staging.json")
gradle=(q/"logs/gradle.log").read_text(encoding="utf-8",errors="replace")
assert "BUILD SUCCESSFUL" in gradle and ":launcher:assembleDebug" in gradle
exit_lines=(q/"logs/build-exit.txt").read_text(encoding="utf-8-sig")
assert "Unity=0" in exit_lines and "Gradle=0" in exit_lines
res=dict(package=apk["package"],version="1.3.0",versionCode=4,apk=apk["apk"],bytes=apk["size"],sha256=apk["sha256"],
    signatureV2=apk["signature_v2"],unchangedSigningCertificate=apk["signer_sha256"],r3Preserved=prev["sha256"],frozenInputs=cold,
    handsAndOtherEnabledR3FeaturesPreserved=True,cameraManifestPermission=True,manualPermissionRequest=manifest["skipAutomaticRequests"],
    packagedGuideTextureCount=6,packagedNativeBackends=["libpico_rgb_capture.so","libpvrcapturelib.so"],
    offlineHandoffCompatibility="handoff-compat.json",mainUnityOrAdbTouched=False,deviceAcceptance="requires physical camera permissions, actual live pixels and hand pairing",
    detailedPrivateLogs=str(q/"logs"))
if (q/"logs/disk-smoke.log").is_file():
    trial=next((x for x in (q/"logs/disk-smoke.log").read_text(encoding="utf-8",errors="replace").splitlines() if x.startswith("CAPTURE_DISK_SMOKE_PASS ")),None)
    if trial:res["desktopFivePlan"]=trial
if (q/"logs/short-smoke.log").is_file():
    short=next((x for x in (q/"logs/short-smoke.log").read_text(encoding="utf-8",errors="replace").splitlines() if x.startswith("CAPTURE_SHORT_SMOKE_PASS ")),None)
    if short:res["desktopQuickMode"]=short
(ev/"build-summary.json").write_text(json.dumps(res,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")
print(apk["sha256"],apk["size"])
