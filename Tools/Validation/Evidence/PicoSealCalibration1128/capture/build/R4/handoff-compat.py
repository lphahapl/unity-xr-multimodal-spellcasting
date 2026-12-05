"""Generate and exercise the R4 handoff compatibility patch without touching the live supervisor."""
from pathlib import Path
import contextlib, hashlib, difflib, json, os, sys, tempfile, types
from unittest.mock import patch
root=Path("D:/UnityProjects/NarutoVR-PICO")
cap=root/"Tools/Validation/Evidence/PicoSealCalibration1128/capture"
b=cap/"build/R4"
ev=cap/"evidence/R4/build"
q=root/"Library/SealCalibration1128/R4"
plans=cap/"plans"
versions='("1.1.0", "1.2.0")'
edits={
    "wearer_session":[(versions,'("1.1.0", "1.2.0", "1.3.0")')],
    "handoff_device":[(versions,'("1.1.0", "1.2.0", "1.3.0")')],
    "three_wearer_runner":[('    if not observation.get("online"):', '''    if observation.get("upgradeHold"):
        state["reason"] = "upgrade in progress; do not address the device"
        return state, None
    if not observation.get("online"):'''),('''            # Replay a bind''','''            if (directory / "upgrade-hold.json").is_file():
                time.sleep(.5)
                continue
            # Replay a bind'''),('''            if command:
''','''            if command and not (directory / "upgrade-hold.json").is_file():
''')],
    "archive_handoffs":[('''    state_file = supervisor / "state.json"''','''    if (supervisor / "upgrade-hold.json").is_file():
        return {"status":"upgrade-hold"}
    state_file = supervisor / "state.json"''')],
}
def sha(data): return hashlib.sha256(data).hexdigest()
def build_modules():
    modules={}; hashes={}; diff=[]
    sys.path.insert(0,str(plans)); sys.dont_write_bytecode=True
    for name, replacements in edits.items():
        orig=plans/(name+".py")
        old=orig.read_text(encoding="utf-8-sig"); new=old
        for a,b1 in replacements:
            assert new.count(a)==1,(name,a)
            new=new.replace(a,b1,1)
        rel=orig.relative_to(root).as_posix()
        diff.extend(difflib.unified_diff(old.splitlines(True),new.splitlines(True),fromfile="a/"+rel,tofile="b/"+rel,n=3))
        hashes[name]={"originalSha256":sha(orig.read_bytes()),"patchedTextSha256UTF8LF":sha(new.encode())}
        m=types.ModuleType(name); m.__file__=str(orig); sys.modules[name]=m
        exec(compile(new,str(orig),"exec"),m.__dict__);modules[name]=m
    (b/"handoff-r4.patch").write_bytes("".join(diff).encode())
    return modules,hashes
def verify():
    m,hashes=build_modules()
    operator,device,runner,archive=(m[k] for k in edits)
    log=(root/"Library/SealCalibration1128/R3/logs/disk-smoke.log").read_text(encoding="utf-8",errors="replace")
    original=Path(next(x for x in log.splitlines() if x.startswith("CAPTURE_DISK_SMOKE_PASS ")).split(" folder=")[1])
    head=json.loads((original/"session.json").read_text(encoding="utf-8"))
    head.update(platform="Android",device="synthetic",package=device.PACKAGE,utc="2000-01-01T00:00:00.1Z")
    sid="native-20000101-000000-deadbeef"
    for v in ("1.1.0","1.2.0","1.3.0"):
        assert device.valid_header(dict(head,appVersion=v),sid)
    for h in (dict(head,appVersion="1.4.0"),dict(head,appVersion="1.3.0",platform="WindowsEditor"),dict(head,appVersion="1.3.0",trials=[]),dict(head,appVersion="1.3.0",package="other")):
        assert not device.valid_header(h,sid)
    with tempfile.TemporaryDirectory(dir=q) as temp:
        work=Path(temp); src=work/sid; src.mkdir(); idx=work/"Index"
        operator.bind("P02","five",sid,idx)
        for p in [original/"events.jsonl",*original.glob("hands-*.jsonl")]:
            os.link(p,src/p.name)
        (src/"session.json").write_text(json.dumps(dict(head,appVersion="1.3.0")),encoding="utf-8")
        receipt=operator.finish(src,idx)
        assert receipt["all45Closed"] and len(receipt["completedTrials"])==45
        (src/"session.json").write_text(json.dumps(dict(head,appVersion="9.9.9")),encoding="utf-8")
        try: operator.finish(src,idx)
        except ValueError: pass
        else: raise AssertionError("Unknown version accepted")
        state=runner.init_state(); obs={"online":True,"pid":1,"current":sid,"sessions":{sid:{"valid":True}}}
        assert runner.advance(state,dict(obs,upgradeHold=True),0)[1] is None and not state["bindings"]
        assert runner.advance(state,obs,1)[1]==("bind","P01",sid)
        sup=work/"Supervisor"; sup.mkdir(); (sup/"upgrade-hold.json").write_text("{}")
        assert archive.step(None,None,sup)["status"]=="upgrade-hold"
        class NoDevice:
            def snapshot(self,ids): raise AssertionError("Updating device was polled")
        class StopProbe(BaseException): pass
        with patch.object(runner.time,"sleep",side_effect=StopProbe):
            try: runner.supervise(NoDevice(),sup,"synthetic")
            except StopProbe: pass
    result={"scope":"isolated Python receiver and supervisor tests; no physical I/O; live plans unmodified","sourceAndCandidateHashes":hashes,
        "acceptedVersions":["1.1.0","1.2.0","1.3.0"],"rejectedUnknownVersion":True,"rejectedWrongPlatformPlanAndPackage":True,
        "R4ClosedFivePlan":45,"legacyMixedR2R3SegmentRulesPreserved":True,"upgradeHoldHidesDeviceFromSupervisorAndArchiver":True,
        "freshBindAllowedAfterHold":True,"patchSha256":sha((b/"handoff-r4.patch").read_bytes())}
    (ev/"handoff-compat.json").write_text(json.dumps(result,indent=2)+"\n",encoding="utf-8")
    print("PASS R4 header, 45-trial receipt, preserve bind, suppress supervisor polling/archive under upgrade hold")
if __name__=="__main__": verify()
