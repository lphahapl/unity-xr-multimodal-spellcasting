import json, pathlib, hashlib
root=pathlib.Path("D:/UnityProjects/NarutoVR-PICO")
work=root/"Library/SealCalibration1128"
q=work/"R3"; cap=root/"Tools/Validation/Evidence/PicoSealCalibration1128/capture"; ev=cap/"evidence/R3"
def read(p): return json.loads(p.read_text(encoding="utf-8-sig"))
def lines(p): return [json.loads(x) for x in p.read_text(encoding="utf-8-sig").splitlines()]
def sha(p):
    with p.open("rb") as f: return hashlib.file_digest(f,"sha256").hexdigest()
def save(n,x): (ev/n).write_text(json.dumps(x,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
log=(q/"logs/disk-smoke.log").read_text(encoding="utf-8",errors="replace")
marker=next(t for t in log.splitlines() if t.startswith("CAPTURE_DISK_SMOKE_PASS "))
assert "frames=195 trials=45 aborted=1 no_active_XR=1" in marker
d=pathlib.Path(marker.split(" folder=")[1])
assert d.is_relative_to(q/"synthetic-disk-smoke")
events=lines(d/"events.jsonl")
session=read(d/"session.json")
assert session['protocolVersion']==2 and len(session['trials'])==45 and sum(t['split']=='holdout' for t in session['trials'])==15
kinds=[t for t in session['trials'] if t['trialKind']=='heng-covered-entry']
assert [t['round'] for t in kinds]==[1,2,3] and all(t['repetition']==3 and t['target']=='衡印' for t in kinds)
phases=['Neutral','PreCover','CoveredEnter','CoveredHold','Reveal','Exit']
partial={}
for no in (15,30,45):
    complete=next(e for e in events if e.get('trial')==no and e['action']=='trial-complete')
    cue=[e for e in events if e.get('trial')==no and e.get('attempt')==complete['attempt'] and e['action']=='cue']
    assert [e['phase'] for e in cue]==phases
    raw=lines(d/complete['file'])
    features=lines(d/complete['featureFile'])
    assert [e['label'] for e in raw]==[e['label'] for e in features]==[e['label'] for e in cue]
    partial[str(no)]=[e['label'] for e in cue]
assert events[-1]['action']=='session-complete'
probe=d/'provider-wire-synthetic'
raw,=list(p for p in probe.glob('hands-*.jsonl') if '.features.' not in p.name)
ff=raw.with_suffix('.features.jsonl'); rows=lines(raw); frows=lines(ff)
assert [r['left']['xrProviderSampleState'] for r in rows]==[0,1,1,2,3,1]
snapshots=[]
for n,(r,f) in enumerate(zip(rows,frows,strict=True)):
    h=r['left']
    observed=n in (1,2,3,5)
    assert f['time']==r['time'] and h['version']==f['leftVersion'] and len(f['features'])==50
    assert len(h['xrJointTrackingState'])==(26 if observed else 0) and len(h['jointValid'])==26
    assert (h['xrJointPoseValidMask'],h['xrJointLayoutKnownMask'],h['xrJointInLayoutMask'])==((2,7,3) if observed else (0,0,0))
    if observed: assert h['xrJointTrackingState'][:4]==[0,34,16,2]
    # Retained stale provider flags must survive, but gameplay-facing wrist validity must have dropped.
    assert h['jointValid'][1]==(n in (1,2,5))
    snapshots.append({'case':r['label'],'state':h['xrProviderSampleState'],'age_ms':round((r['time']-h['observedAt'])*1000,4),'version':h['version'],'valid_wrist':h['jointValid'][1],'raw_flags_first_4':h['xrJointTrackingState'][:4],'pose_mask':h['xrJointPoseValidMask'],'layout_known_mask':h['xrJointLayoutKnownMask'],'in_layout_mask':h['xrJointInLayoutMask']})
assert rows[1]['left']['version']==rows[2]['left']['version']==rows[3]['left']['version']
assert rows[1]['left']['observedAt']==rows[2]['left']['observedAt']==rows[3]['left']['observedAt']
assert rows[5]['left']['version']>rows[4]['left']['version']
save("disk-smoke-summary.json",{"scope":"Unity Play using synthetic hand input, accelerated cue boundaries, no XR display or real device","protocol":2,"trials":45,"usable_frames_for_IO_smoke":195,"fresh_player_samples":0,"aborted_attempts":1,"heldout_trials":15,"special_trials":kinds,"special_raw_labels":partial,"private_root":str(d.relative_to(root))})
save("provider-wire.json",{"scope":"Constructed provider State / CopyProviderObservation + ApplyValidity through real SealCalibrationSession.Record, actual Unity JsonUtility raw and feature JSON rows. Device and runtime confidence interpretation still require native wearing.","raw_path":str(raw.relative_to(root)),"raw_sha256":sha(raw),"sidecar_sha256":sha(ff),"observations":snapshots,"feature_ids_per_row":50,"preserved_version_and_observed_time_on_repeat_and_expiry":True})
apk=read(ev/"apk-readback.json")
v1=sha(root/"Builds/Pico/PicoSealCalibration1128.apk")
assert v1=='235bcb3acb41d835593105441b4241d1e9215dc0b845b6a57d8b1b7af2d953a6'
gradle=(q/"logs/gradle.log").read_text(encoding="utf-8",errors="replace")
assert "BUILD SUCCESSFUL" in gradle and ":launcher:assembleDebug" in gradle
inputs={}
for src,live in [('source/R3/SealCalibrationGuide.cs','Assets/scripts/logic/SealLab/SealCalibrationGuide.cs'),('source/R3/CaptureContinuation.cs','Assets/scripts/logic/SealLab/CaptureContinuation.cs'),('source/R3/SealCalibrationSession.cs','Assets/scripts/logic/SealLab/SealCalibrationSession.cs'),('source/provider/HandSnapshot.cs','Assets/scripts/data/SealLab/HandSnapshot.cs'),('source/provider/SealXRHandsSource.cs','Assets/scripts/logic/SealLab/SealXRHandsSource.cs')]:
    assert (cap/src).read_bytes()==(work/'CaptureProject'/live).read_bytes()
    inputs[live]=sha(cap/src)
for live in ['Assets/scripts/logic/SealLab/SealLab.cs','Assets/scripts/logic/SealLab/SealFeatureExtractor.cs','Assets/scripts/data/SealLab/SealProfile.cs']:
    assert (root/live).read_bytes()==(work/'CaptureProject'/live).read_bytes()
    inputs[live]=sha(root/live)
r2=sha(root/"Builds/Pico/PicoSealCalibration1128-R2.apk")
assert r2=="6b7353f788eadb481bbd7528127b4221dfe1c5bbe0c165cd94141926c89daaca"
assert len(read(ev/"packed-guides.json"))==6
save("build-summary.json",{"apk":apk["apk"],"apk_sha256":apk["sha256"],"versionCode":3,"versionName":"1.2.0","same_v1_signer":apk["signer_sha256"]==read(cap/'evidence/apk-readback.json')['signer_sha256'],"v1_apk_preserved_sha256":v1,"v2_apk_preserved_sha256":r2,"Resources_Texture2D_objects":6,"unity":"6000.3.10f1","export":"Succeeded","gradle":next(t for t in gradle.splitlines() if t.startswith("BUILD SUCCESSFUL")),"capture_input_hashes":inputs,"model_sources":str((cap/'source').relative_to(root)),"raw_logs":str((q/'logs').relative_to(root)),"no_physical_device":True})
assert read(ev/"build-summary.json")["same_v1_signer"]
print(apk["sha256"], "OK")
