"""Construct an anonymized, clock-separated R2 file-format parent from the completed synthetic scene smoke."""
import hashlib,json
from pathlib import Path
root=Path("D:/UnityProjects/NarutoVR-PICO")
q=root/"Library/SealCalibration1128/R3"
def read(p): return json.loads(p.read_text(encoding="utf-8-sig"))
def write(p,obj): p.write_text(json.dumps(obj,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
marker=next(x for x in (q/"logs/disk-smoke.log").read_text(encoding="utf-8",errors="replace").splitlines() if x.startswith("CAPTURE_DISK_SMOKE_PASS "))
src=Path(marker.split(" folder=")[1]); assert src.is_relative_to(q/"synthetic-disk-smoke")
app=q/"continuation-config"; app.mkdir(exist_ok=True)
sid="native-20200101-000000-a1b2c3d4"
parent=q/"continuation-smoke"/sid; parent.mkdir(parents=True,exist_ok=True)
h=read(src/"session.json")
h.update(utc="2020-01-01T00:00:00Z",appVersion="1.1.0",package="com.narutovr.pico.sealcapture",source="SYNTHETIC R2 FILE STRUCTURE; no player",build="R2-fixture")
write(parent/"session.json",h)
out=[]
for line in (src/"events.jsonl").read_text(encoding="utf-8").splitlines():
    row=json.loads(line)
    row["utc"]="2020-01-01T00:00:00Z"
    row["time"]=10000.0+len(out)
    row.pop("guideKey",None); row.pop("guideVisible",None)
    out.append(row)
    if row["action"]=="cue" and row["trial"]==4:
        out.append(dict(row,action="aborted-pause",time=row["time"]+1)); break
assert [r["trial"] for r in out if r["action"]=="trial-complete"]==[1,2,3]
assert out[-1]["trial"]==4 and out[-1]["attempt"]==1
(parent/"events.jsonl").write_text("".join(json.dumps(r,ensure_ascii=False,separators=(",",":"))+"\n" for r in out),encoding="utf-8")
write(app/"seal-capture-plan.json",{"seals":h["requested"]})
write(app/"seal-capture-continuation.json",dict(wearer="P01",completed=3,firstTrial=4,previousAttempts=1,seed=h["seed"],parentSessionId=sid,parentManifestSha256=sha(parent/"session.json"),parentEventsSha256=sha(parent/"events.jsonl"),parentAppVersion="1.1.0"))
print("Prepared synthetic parent",sid)
