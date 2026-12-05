"""Read enabled OpenXR feature objects and ARM64 camera implementations directly from the signed APK."""
from pathlib import Path
import hashlib,json,re,runpy,struct,subprocess,zipfile
root=Path("D:/UnityProjects/NarutoVR-PICO")
cap=root/"Tools/Validation/Evidence/PicoSealCalibration1128/capture"
b=cap/"build/R4"
work=root/"Library/SealCalibration1128"
q=work/"R4/native-check"
q.mkdir(exist_ok=True)
ev=cap/"evidence/R4/build"
tools=Path("D:/unity_hub/6000.3.10f1/Editor/Data/PlaybackEngines/AndroidPlayer/NDK/toolchains/llvm/prebuilt/windows-x86_64/bin")
table=runpy.run_path(str(b/"packed_guides.py"))["serialized_objects"]
def dig(raw):return hashlib.sha256(raw).hexdigest()
def text(data,off):
    count=struct.unpack_from("<i",data,off)[0]
    if not 0<count<=16384 or off+4+count>len(data): raise ValueError("not string")
    return data[off+4:off+4+count].decode("utf-8"),(off+4+count+3)&~3
def features(apk,link_result=None):
    base="assets/bin/Data/globalgamemanagers.assets"
    with zipfile.ZipFile(apk) as z:
        names=z.namelist()
        pieces=[base] if base in names else sorted((n for n in names if re.fullmatch(re.escape(base)+r"\.split\d+",n)),key=lambda n:int(n.rsplit(".split",1)[1]))
        data=b"".join(z.read(n) for n in pieces)
    found={}
    for pid,(cls,st,sz) in table(data).items():
        if cls!=114:continue
        obj=data[st:st+sz]
        try:
            name,i=text(obj,28)
            if not name.endswith(" Android"): continue
            enabled=struct.unpack_from("<i",obj,i)[0]; ui,i=text(obj,i+4); version,i=text(obj,i); feature_id,i=text(obj,i)
        except (ValueError,UnicodeError,struct.error):continue
        if enabled not in (0,1) or not re.fullmatch(r"[a-zA-Z0-9_.-]+",feature_id):continue
        try: ext,_=text(obj,i)
        except (ValueError,UnicodeError,struct.error): ext=""
        # MicrosoftHandInteraction and XRHands share a registered ID in this SDK.
        if feature_id in found:
            assert not (enabled and found[feature_id]["enabled"]),feature_id
            if found[feature_id]["enabled"]: continue
        found[feature_id]=dict(objectName=name,enabled=bool(enabled),ui=ui,version=version,extensions=ext.split(),serializedPathId=pid)
    assert found
    enabled_ids={k:v["serializedPathId"] for k,v in found.items() if v["enabled"]}
    containers=[]
    for pid,(cls,st,sz) in table(data).items():
        if cls!=114:continue
        obj=data[st:st+sz]
        if not all(struct.pack("<iq",0,fid) in obj for fid in enabled_ids.values()): continue
        name,_=text(obj,28)
        if name=="Android":containers.append(pid)
    assert len(containers)==1,containers
    if link_result is not None:
        link_result.update(asset=base,androidSettingsPathId=containers[0],referencedEnabledFeaturePathIds=enabled_ids)
    return found
def native(path):
    s=subprocess.run([str(tools/"llvm-readelf.exe"),"-h","--dyn-syms","-W",str(path)],capture_output=True,check=True).stdout.decode("utf8","replace")
    assert "AArch64" in s and "ELF64" in s
    return {l.split()[-1] for l in s.splitlines() if re.search(r"\bFUNC\s+(GLOBAL|WEAK)\s+DEFAULT\s+\d+\s+",l)}
def run():
    apk=root/"Builds/Pico/PicoSealCalibration1128-R4.apk"
    prev=features(root/"Builds/Pico/PicoSealCalibration1128-R3.apk")
    binding={}
    final=features(apk,binding)
    old=set(k for k,v in prev.items() if v["enabled"]);new=set(k for k,v in final.items() if v["enabled"])
    camera="narutovr.openxr.pico.rgb-capture"
    assert new-old=={camera} and old<=new and any("handtracking" in k for k in old),(old,new)
    assert {"XR_PICO_camera_image","XR_EXT_future"}<=set(final[camera]["extensions"])
    with zipfile.ZipFile(apk) as z:
        custom=z.read("lib/arm64-v8a/libpico_rgb_capture.so")
        enterprise=z.read("lib/arm64-v8a/libpvrcapturelib.so")
        meta=z.read("assets/bin/Data/Managed/Metadata/global-metadata.dat")
        for sym in ("PicoRgbFeature","RgbEnterpriseCamera","RgbSessionCapture","RgbTrialCoverage","SealRgbFrameWriter","StartGetImageDatafor4U","PICO_RGB_CHECK_WAIT "):
            assert sym.encode() in meta,sym
    aar=work/"pkgs/com.unity.xr.openxr.picoxr/Enterprise/android/capturelib-0.0.7.aar"
    with zipfile.ZipFile(aar) as pack: vendor=pack.read("jni/arm64-v8a/libpvrcapturelib.so")
    lib=q/"libpico_rgb_capture.so";lib.write_bytes(custom)
    vendorlib=q/"libpvrcapturelib.so"; vendorlib.write_bytes(enterprise)
    vendorpkg=q/"vendor-arm64-from-aar.so";vendorpkg.write_bytes(vendor)
    entrypoints=sorted(x for x in native(lib) if x.startswith("rgb_"))
    assert set(entrypoints)>={"rgb_start","rgb_poll","rgb_status","rgb_release","rgb_stop"}
    vsyms=native(vendorlib)
    assert vsyms and vsyms==native(vendorpkg)
    out=dict(packageSettingsBinding=binding,previousEnabled=sorted(old),unchangedPreviousEnabled=sorted(old&new),addedEnabled=sorted(new-old),cameraFeature=final[camera],
             packagedNativeArm64={"libpico_rgb_capture.so":dict(sha256=dig(custom),size=len(custom),entryPoints=entrypoints),
             "libpvrcapturelib.so":dict(sha256=dig(enterprise),size=len(enterprise),vendorAar=aar.relative_to(root).as_posix(),sourceElfSha256=dig(vendor),matchingDynamicFunctionExports=len(vsyms))})
    (ev/"camera-readback.json").write_text(json.dumps(out,indent=2)+"\n",encoding="utf-8")
    print("Packaged camera feature enabled, all earlier features retained; both ARM64 providers and symbols verified")
if __name__=="__main__":run()
