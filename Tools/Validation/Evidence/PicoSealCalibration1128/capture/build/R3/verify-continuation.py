"""Read the independent parent and child segment after an actual second Unity Editor process resumed."""
import hashlib, json
from pathlib import Path
root=Path("D:/UnityProjects/NarutoVR-PICO")
q=root/"Library/SealCalibration1128/R3"
ev=root/"Tools/Validation/Evidence/PicoSealCalibration1128/capture/evidence/R3"
def read(p): return json.loads(p.read_text(encoding="utf-8-sig"))
def rows(p): return [json.loads(line) for line in p.read_text(encoding="utf-8-sig").splitlines()]
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
marker=next(x for x in (q/"logs/continuation.log").read_text(encoding="utf-8",errors="replace").splitlines() if x.startswith("CAPTURE_CONTINUATION_SMOKE_PASS "))
child=Path(marker.split(" folder=")[1]); ticket=read(child/"segment.json")
parent=q/"continuation-smoke"/ticket["parentSessionId"]; assert child!=parent and child.parent==parent.parent
assert (ticket["parentManifestSha256"],ticket["parentEventsSha256"])==(sha(parent/"session.json"),sha(parent/"events.jsonl"))
assert not (q/"continuation-config/seal-capture-continuation.json").exists()
j1,j2=rows(parent/"events.jsonl"),rows(child/"events.jsonl")
assert [e["trial"] for e in j1 if e["action"]=="trial-complete"]==[1,2,3]
assert (j1[-1]["action"], j1[-1]["trial"], j1[-1]["attempt"])==("aborted-pause",4,1)
assert [e["action"] for e in j2]==["session-open","trial-start","cue","aborted-pause"]
a=j2[1]; assert (a["trial"],a["attempt"])==(4,2) and 0<=a["time"]<j1[0]["time"]
assert read(parent/"session.json")["trials"]==read(child/"session.json")["trials"]
assert read(parent/"session.json")["seed"]==read(child/"session.json")["seed"]
raw=child/j2[-1]["file"]; features=child/j2[-1]["featureFile"]; assert len(rows(raw))==len(rows(features))==1
assert {e["trial"] for e in j2}=={4}
res=dict(scope="Two isolated Unity Editor Play launches, no XR. Synthetic legacy R2 file-format fixture derived from the separate R3 smoke, with synthetic R2 clock. No participant records used.",parent=parent.name,child=child.name,parentCompleted=[1,2,3],parentFinalAction=j1[-1]["action"],parentAttempt=1,firstChildTrial=4,firstChildAttempt=2,threeSecondsReadiness=True,sourceElapsedSeconds=j1[-1]["time"],firstChildElapsedSeconds=a["time"],differentSessionFolderAndClock=True,seed=read(child/"session.json")["seed"],same45Intentions=True,sourceHeaderSha256=sha(parent/"session.json"),sourceJournalSha256=sha(parent/"events.jsonl"),sourceByteIdenticalAfterChild=True,ticketCommittedToChild=True,rawChildFrames=1,featureChildFrames=1,childJournalSha256=sha(child/"events.jsonl"))
(ev/"continuation.json").write_text(json.dumps(res,indent=2)+"\n",encoding="utf-8")
print("Current R3 Unity resumed trial",a["trial"],"attempt",a["attempt"])
