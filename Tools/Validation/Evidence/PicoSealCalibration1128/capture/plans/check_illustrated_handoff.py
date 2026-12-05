"""Offline R2/R3 handoff and mixed physical session archival checks. No ADB."""
import hashlib
import json
import os
from pathlib import Path
import sys
import tempfile

import archive_handoffs as archive
import three_wearer_runner as runner
import wearer_session as owner

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"selftest"))
from run_selftest import make


def dump(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False), encoding="utf-8")


def run():
    scratch = owner.ROOT/"Library/SealCalibration1128/ReceiverTest"
    scratch.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=scratch) as temp:
        root = Path(temp)
        index = root/"Index"
        folders = root/"Five"
        folders.mkdir()
        old = folders/"native-20000101-000000-00000001"
        new = folders/"native-20000101-000001-00000002"
        old.mkdir(); new.mkdir()
        seed = root/"generated"
        seed.mkdir()
        make(seed, protocol=2, requested=owner.FIVE)
        events = [json.loads(line) for line in (seed/"events.jsonl").read_text(encoding="utf-8").splitlines()]
        for dest, version, stamp in ((old, "1.1.0", "00"),(new, "1.2.0", "01")):
            head = owner.read(seed/"session.json")
            head.update(appVersion=version, utc="2000-01-01T00:00:"+stamp+"Z")
            dump(dest/"session.json", head)
            part = [e.copy() for e in events if
                    (e["trial"] in (1,2,3) if dest == old else (e["trial"] >= 4 or e["action"] in ("session-open","session-complete")))]
            if dest == new:
                for e in part:
                    if e["trial"] == 4 and e["attempt"]:
                        e["attempt"] += 1
            else:
                start = next(e.copy() for e in events if e["trial"]==4 and e["action"]=="trial-start")
                start["action"]="aborted-pause"
                part.append(start)
            (dest/"events.jsonl").write_text("".join(json.dumps(e)+"\n" for e in part), encoding="utf-8")
            for name in {e.get(k) for e in part for k in ("file","featureFile") if e.get(k)}:
                os.link(seed/name,dest/name)
        h=lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
        ticket=dict(parentSessionId=old.name,parentAppVersion="1.1.0",wearer="P01",completed=3,firstTrial=4,
                    previousAttempts=1,seed=head["seed"],parentManifestSha256=h(old/"session.json"),
                    parentEventsSha256=h(old/"events.jsonl"))
        (root/"Supervisor").mkdir()
        dump(root/"Supervisor/approved-continuation.json",ticket)
        dump(new/"segment.json",ticket)
        owner.bind("P01","five",old.name,index)
        rec=archive.archive_split(None,None,root,index,"P01",old.name,new.name)
        assert rec["all45Closed"] and [len(p["completedTrials"]) for p in rec["parts"]]==[3,42]
        assert rec["parts"][0]["sessionId"]==old.name
        state=runner.init_state()
        obs=dict(online=True,pid=901,current=old.name,sessions={old.name:dict(valid=True,count=3,complete=False)})
        assert runner.advance(state,obs,0)[1]==("bind","P01",old.name)
        obs["current"]=new.name
        child=dict(valid=True,complete=False,count=20,segment=ticket)
        obs["sessions"][new.name]=child
        assert runner.advance(state,obs,1)[1] is None and state["timing"]["P01"]["closedTrials"]==20
        assert state["bindings"]["P01"]==old.name and state["activePhysical"]["P01"]==new.name
        child.update(complete=True,count=45,completionUtc="fixture")
        assert runner.advance(state,obs,2)[1] is None and state["status"]=="delay"
        obs["upgradeHold"]=True
        assert runner.advance(state,obs,40)[1] is None and state["slot"]==0
        obs["upgradeHold"]=False
        assert runner.advance(state,obs,41)[1]==("close",new.name)
        obs.update(pid=0,current="")
        assert runner.advance(state,obs,42)[1]==("launch","P02")
        bad=owner.read(new/"segment.json")
        bad["completed"]=12
        dump(new/"segment.json",bad)
        try:
            archive.archive_split(None,None,root,index,"P01",old.name,new.name)
        except ValueError:
            pass
        else:
            raise AssertionError("mismatched continuity record accepted")
        return dict(result="PASS",scope="Synthetic files and real host transition/archival code, no device",
                    closedByVersion={"1.1.0":3,"1.2.0":42},preservedOriginalId=True,
                    combinedOnlyAfter45=True,upgradeHoldBlocked=True,closedOnlyIllustratedChild=True)

if __name__ == "__main__":
    result=run()
    out=Path(__file__).resolve().parents[1]/"evidence/R3/split-host-check.json"
    dump(out,result)
    print(json.dumps(result))
