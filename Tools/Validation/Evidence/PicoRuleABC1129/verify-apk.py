from pathlib import Path
import hashlib, json, re, subprocess, zipfile
r=Path('D:/UnityProjects/NarutoVR-PICO')
ev=r/'Tools/Validation/Evidence/PicoRuleABC1129'
apk=r/'Builds/Pico/NarutoVR-PICO-Game-RuleABC-421b63e.apk'
sdk=Path('D:/unity_hub/6000.3.10f1/Editor/Data/PlaybackEngines/AndroidPlayer')
bt=sdk/'SDK/build-tools/36.0.0'
def cmd(file,argv):
 p=subprocess.run([str(x) for x in argv],capture_output=True,check=True)
 result=p.stdout.decode('utf8','replace')
 (ev/file).write_text(result,encoding='utf8')
 return result
def sha(p):
 with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
s=cmd('signature.txt',[sdk/'OpenJDK/bin/java.exe','-jar',bt/'lib/apksigner.jar','verify','--verbose','--print-certs',apk])
assert re.search(r'APK Signature Scheme v[23].*true',s)
b=cmd('badging.txt',[bt/'aapt2.exe','dump','badging',apk])
assert "package: name='com.narutovr.pico.ruleab'" in b and "versionCode='112902'" in b
assert "com.unity3d.player.UnityPlayerGameActivity" in b
manifest=cmd('android-manifest.txt',[bt/'aapt2.exe','dump','xmltree','--file','AndroidManifest.xml',apk])
with zipfile.ZipFile(apk) as z:
 names=z.namelist()
 abi=sorted({x.split('/')[1] for x in names if x.startswith('lib/') and x.count('/')==2})
 assert abi==['arm64-v8a'],abi
 for lib in ['libunity','libil2cpp','libopenxr_pico','libopenxr_loader','libonnxruntime','libsherpa-onnx-c-api']: assert f'lib/arm64-v8a/{lib}.so' in names,lib
 meta=z.read('assets/bin/Data/Managed/Metadata/global-metadata.dat')
 symbols=['SealRuleAB','ReadAtStartup','pico-rule-v2.enable','A current','B frozen f84ff67dff70','C law only 421b63efa7de','pico-law-only.enable','LawPoseContinuation','SealPoseContinuation','picoContinuingPose','picoVariantRequiresMeasurements','L.ThumbIndexSpanM','SkillMatchEngine','IsCurrentSealHeld','LinearRpgController','SkillInputController']
 for a in symbols:assert a.encode() in meta,a
 for a in ['CurrentSealFeatureExtractor','FrozenSealFeatureExtractor','SealCalibrationSession']:assert a.encode() not in meta,a
 gm=z.read('assets/bin/Data/globalgamemanagers')
 scenes=['Chapter01_Courtyard','Chapter01_Awakening','Chapter02_SuspendedPath']
 for n in scenes:assert ('Assets/Scene/'+n+'.unity').encode() in gm,n
 assert b'PicoSealCapture.unity' not in gm
 bundles=[x for x in names if x.endswith('.bundle')];assert bundles,'Missing local Addressables'
 voice=[n for n in names if '/SkillVoice/' in n and n.endswith('.onnx')];assert len(voice)>=3,voice
result=dict(package='com.narutovr.pico.ruleab',version='0.1.0-ruleabc.2',code=112902,bytes=apk.stat().st_size,sha256=sha(apk),signer=re.search('certificate SHA-256 digest: (\\w+)',s).group(1),architecture=abi,scenes=scenes,bundleCount=len(bundles),voiceFiles=voice,metadataChecks=symbols,submission=sha(r/'Library/SealCalibration1128/RuleV2Development/submission.json'),lawLock=sha(r/"Library/SealCalibration1128/RuleBaselineContinuation1129/next-only.lock.json"),developmentRecorderNotPackaged=True,adbInstall=False)
(ev/'apk-readback.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf8')
print(json.dumps(result,ensure_ascii=False))

