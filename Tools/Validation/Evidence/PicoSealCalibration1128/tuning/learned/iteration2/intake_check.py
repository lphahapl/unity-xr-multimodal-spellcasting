"""Compare against the QA development split. No regression tables are opened."""
import copy
import json
import subprocess
import sys
from collections import Counter
from pathlib import Path
import numpy as np
from experiment import DEST,OUT,load_data,inputs,sha,write,freeze
from visual import apply
from prepare_dev import anonymous
from candidate import Candidate
from fixtures import frame

SRC=Path(__file__).resolve().parent
QA=freeze.REPO/"Library/SealCalibration1128/IndependentP01P02QA/v2-regression"
SHA_SPLIT="b895cb4f204ad994ccf248c60c9d8088b2f78c4cdd5e7d47b0fde0bbcf9ddf7f"


def check_split():
    split=QA/"dev-split.json";assert sha(split)==SHA_SPLIT
    official=json.loads(split.read_bytes());own=json.loads((DEST/"splits.json").read_bytes())
    rows=apply(load_data(),DEST)
    local={r["id"]:r for r in own["attempts"]};used=set();usable={}
    for r in rows:
        o=r["o"];new=np.diff(o[:,:,2],axis=0,prepend=np.full((1,2),-np.inf))>0
        sel=(r["s"]>0)&r["p"][:,0]&new[:,0]&((r["y"]==3)|(r["p"][:,1]&new[:,1]&(np.abs(o[:,0,2]-o[:,1,2])<=.06)))
        usable[r["id"]]=int(sel.sum())
        if sel.any():used.add(r["id"])
    assert set(local)=={a["id"] for a in official["attempts"]}
    for q in official["attempts"]:
        r=local[q["id"]]
        assert (r["person"],r["session"],r["trial"],r["physicalAttempt"],r["round"],r["rawSha256"])==(
            q["participant"],q["physicalSession"],q["trial"],q["attempt"],q["round"],q["rawSha256"])
    folds=[]
    for o in official["splits"]:
        s=next(f for f in own["folds"] if f["outerPerson"]==o["validationParticipant"])
        assert set(s["train"])==set(o["trainIds"]) and set(s["test"])==set(o["validationIds"])
        folds.append(dict(id=o["id"],fitIds=sorted(used&set(s["train"])),validationIds=sorted(s["test"]),
            assignedTrainIds=s["train"],fitType="trained-on-fold"))
    write("verified-fit-split.json",dict(devSplitSha256=SHA_SPLIT,outer=folds,finalFitIds=sorted(used),
            eligibleTrainingFramesByAttempt=usable,assignedPhysical=63,logicalGroups=60))
    return rows


def checks():
    rows=check_split()
    m=json.loads((DEST/"qa-model.json").read_bytes())
    cmd=[sys.executable,"-B",str(SRC/"candidate.py"),"--model",str(DEST/"qa-model.json")]
    def cli(frames):
        raw="".join(json.dumps(f)+"\n" for f in frames).encode()
        proc=subprocess.run(cmd,input=raw,stdout=subprocess.PIPE,stderr=subprocess.PIPE,check=True)
        return [json.loads(line) for line in proc.stdout.splitlines()]
    assert cli([])==[dict(type="attempt",frames=0,labTransitions=[],recognized=[],skillGate="unavailable")]
    assert cli([frame(0,"missing")])[0]["reason"]=="unobserved"
    a=frame(0);a["target"]="ignored?"
    assert subprocess.run(cmd,input=json.dumps(a).encode(),capture_output=True).returncode!=0
    # The first passing independently reviewed positive is used only to exercise hold/release mechanics.
    plans,_,_=inputs();selected=None
    raw_hash=json.loads((OUT/"development-inputs.json").read_bytes())["raw"]
    for r,t in zip(rows,plans):
        inds=np.flatnonzero((r["s"]==2)&(r["y"]>0))
        if len(inds)<10:continue
        path=Path(t["file"])
        assert sha(path)==raw_hash[path.relative_to(freeze.REPO).as_posix()]
        with path.open("rb") as f:
            raw=[anonymous(v,t["start"]) for line in f if line.strip() for v in [json.loads(line)] if t["start"]<=v["time"]<t["end"]]
        idx=int(inds[len(inds)//2]);seq=[]
        for i in range(72):
            v=copy.deepcopy(raw[idx]);v["time"]=i*.02
            for side in ("left","right"):
                h=v[side];h["observedAt"]=v["time"];h["version"]=i+1
                if 30<=i<42:h["tracked"]=False
            seq.append(v)
        result=cli(seq);events=result[-1]["labTransitions"]
        if [e["key"] for e in events]==[m["classes"][r["y"][idx]],"",m["classes"][r["y"][idx]]]:
            selected=dict(source=r["id"],frame0=idx,frames=len(seq),events=events)
            assert cli(seq[:20])[:-1]==result[:20]  # prefix never sees the future
            break
    if selected is None:raise RuntimeError("No positive hold/drop/recover smoke passed")
    out={}
    for who in ("P01","P02"):
        rs=[r for r in rows if r["person"]==who]
        stats=Counter()
        for r in rs:
            o=r["o"];lab=r["s"]>0
            same=np.all(np.diff(o[:,:,1:],axis=0)==0,axis=(1,2))
            pair=lab[:-1]&lab[1:]
            stats.update(adjacentSupervisedPairs=int(pair.sum()),sameBothObservations=int((same&pair).sum()),
                gapOver120=int((np.diff(r["t"])>.12).sum()),leftGeometryMissing=int((~r["p"][:,0]).sum()),
                rightGeometryMissing=int((~r["p"][:,1]).sum()))
        out[who]=dict(stats)
    write("intake-smoke.json",dict(anonymousExtraKeyRejected=True,empty=True,allMissing=True,prefixEqual=True,
        poseLossRecovery=selected,adjacencyAndGeometry=out))
    print("official 63 physical IDs and digests matched; CLI positive, loss, reset and prefix passed")

if __name__=="__main__":
    from experiment import require_unfrozen
    require_unfrozen()
    checks()
