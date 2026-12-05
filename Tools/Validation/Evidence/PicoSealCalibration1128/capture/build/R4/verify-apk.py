"""Read the emitted APK and Android tools output, including IL2CPP content and actual built scenes."""
from pathlib import Path
import hashlib, json, re, subprocess, zipfile
root = Path("D:/UnityProjects/NarutoVR-PICO")
capture = root/"Tools/Validation/Evidence/PicoSealCalibration1128/capture"
staging = root/"Library/SealCalibration1128"
apk = root/"Builds/Pico/PicoSealCalibration1128-R4.apk"
android = Path("D:/unity_hub/6000.3.10f1/Editor/Data/PlaybackEngines/AndroidPlayer")
bt = android/"SDK/build-tools/36.0.0"
ev=capture/"evidence/R4/build"
def tool(name, args):
    cp=subprocess.run([str(arg) for arg in args], capture_output=True, check=True)
    out=cp.stdout.decode("utf-8","replace")
    (ev/name).write_text(out,encoding="utf-8")
    return out
sign=tool("signature.txt",[android/"OpenJDK/bin/java.exe","-jar",bt/"lib/apksigner.jar","verify","--verbose","--print-certs",apk])
badging=tool("apk-badging.txt",[bt/"aapt2.exe","dump","badging",apk])
manifest=tool("apk-manifest.txt",[bt/"aapt2.exe","dump","xmltree","--file","AndroidManifest.xml",apk])
assert "Verified using v2 scheme (APK Signature Scheme v2): true" in sign
assert "package: name='com.narutovr.pico.sealcapture'" in badging and "native-code: 'arm64-v8a'" in badging
assert "versionCode='4' versionName='1.3.0'" in badging
assert "launchable-activity: name='com.unity3d.player.UnityPlayerGameActivity'" in badging
assert "com.picovr.permission.HAND_TRACKING" in manifest and re.search(r'Hand_Tracking_HighFrequency[^\n]*\n[^\n]*value[^\n]*=(?:0x1|1)\b',manifest)
assert "android.permission.CAMERA" in badging
assert re.search(r'(?m)SkipPermissionsDialog[^\n]*\n[^\n]*android:value[^\n]*=(?:true|0xffffffff|0x1)\b',manifest), "Startup permission prompt not disabled"
with zipfile.ZipFile(apk) as z:
    paths=z.namelist()
    for lib in ("libunity", "libil2cpp", "libopenxr_pico", "libopenxr_loader","libpico_rgb_capture","libpvrcapturelib"):
        assert z.getinfo(f"lib/arm64-v8a/{lib}.so").file_size>10240
    meta=z.read("assets/bin/Data/Managed/Metadata/global-metadata.dat")
    symbols=["SealCalibrationSession","SealCalibrationGuide","CaptureContinuation","SealXRHandsSource","PICO_SEAL_CAPTURE_WAIT ","PICO_SEAL_CAPTURE_TRIAL ","PICO_SEAL_CAPTURE_COMPLETE ","seal-capture-plan.json","near_miss/左食指指地","covered/衡印","revealed/衡印","natural-open","Both.FourFingerLateralGap","Both.FourFingerAxisSpread","heng-covered-entry","covered-neutral/衡印","covered-entry/衡印","covered-hold/衡印","xrProviderSampleState","xrJointTrackingState","xrJointPoseValidMask","xrJointLayoutKnownMask","xrJointInLayoutMask"]
    symbols.extend(["PicoRgbFeature","XR_PICO_camera_image","XR_EXT_future","RgbEnterpriseCamera","RgbTrialCoverage","RgbSessionCapture","android.permission.CAMERA"])
    for sym in symbols: assert sym.encode() in meta, sym
    managers=z.read("assets/bin/Data/globalgamemanagers")
    scene=b"Assets/Scene/PicoSealCapture.unity"
    assert scene in managers
    assert all(name.encode() not in managers for name in ["Assets/Scene/Chapter02_SuspendedPath.unity","Assets/Scene/Chapter01_Courtyard.unity","Assets/Scene/Chapter01_Awakening.unity"])
    assert any(re.search(r"assets/bin/Data/level0(?:\.split\d+)?$",p) for p in paths)
    assert not any(re.search(r"assets/bin/Data/level[1-9]",p) for p in paths)
    assert z.testzip() is None
staged=json.loads((ev/"stage-inputs.json").read_text(encoding="utf-8"))
assert hashlib.sha256((capture/"source/R4/SealCalibrationSession.cs").read_bytes()).hexdigest()==staged["Assets/scripts/logic/SealLab/SealCalibrationSession.cs"]["sha256"]
raw_log=(ev/"unity.log") if (ev/"unity.log").exists() else staging/"R4/logs/unity.log"
log=raw_log.read_text(encoding="utf-8",errors="replace")
checks=[l for l in log.splitlines() if l.startswith("SEAL_CAPTURE_")]
assert any("45 trials, three covered entries" in l for l in checks), checks
assert any("Chinese font packed" in l for l in checks)
(ev/"unity-checks.txt").write_text("\n".join(checks)+"\n",encoding="utf-8")
def digest(path):
    with path.open("rb") as f: return hashlib.file_digest(f, "sha256").hexdigest()
out={"package":"com.narutovr.pico.sealcapture","apk":str(apk),"sha256":digest(apk),"versionCode":4,"versionName":"1.3.0","size":apk.stat().st_size,"signature_v2":True,"signer_sha256":re.search(r"certificate SHA-256 digest: (\w+)",sign).group(1),"native":"arm64-v8a","package_scene":"Assets/Scene/PicoSealCapture.unity","runtime_symbols":symbols,"source_sha256":digest(capture/"source/R4/SealCalibrationSession.cs"),"android_xr_settings_sha256":digest(staging/"CaptureProject/Assets/XR/XRGeneralSettingsPerBuildTarget.asset"),"input_source_sha256":digest(staging/"CaptureProject/Assets/scripts/logic/SealLab/SealXRHandsSource.cs"),"device_actions":"none (offline build)"}
(ev/"apk-readback.json").write_text(json.dumps(out,indent=2,ensure_ascii=False),encoding="utf-8")
print(json.dumps(out,ensure_ascii=False))




