"""The only capture-file reader. Authenticate the four fixed inputs before following a path."""
import hashlib
import json
from pathlib import Path

import numpy as np

from runtime import CLASSES, OUT, HANDS, FIELDS, ClockFilter, geometry

REPO = OUT.parents[2]
EV = REPO / "Library/SealCalibration1128/ThreeWearers/Evaluation"
PIN = {
    "initial-baseline.json":"5042ba6a887323a7a255a17196b8f7850bb152a13c673f705891fcd8ac6206a3",
    "dev-P01.json":"a3cbe1e4b43feff3b0ac7334466f36e942d2410b287b910fef1aa1bb696919ef",
    "dev-P02.json":"048e6cc3319a850c0e033f89de62ff053b926cbc29214d18e4d2af08fa6b237a",
    "P01-P02-human-labels.json":"1bc408138214f541086fa9582a215618c7c5907b9eb02a0322d09d33742d238e"
}


def save(path,obj):
    path.write_text(json.dumps(obj,ensure_ascii=False,sort_keys=True,indent=2,allow_nan=False)+"\n",encoding="utf8")


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def identity(a):
    return f"{a['session']}.{a['trial']}.{a['attempt']}"


def anonymous(row,start):
    frame = {"time":row["time"]-start}
    for side in HANDS:
        h=row[side]
        copy={k:h[k] for k in FIELDS if k!="joints"}
        copy["observedAt"]-=start
        copy["joints"]=[{"position":j["position"]} for j in h["joints"]]
        frame[side]=copy
    return frame


def inputs():
    for name,digest in PIN.items():
        if sha(EV/name)!=digest:
            raise RuntimeError("Development manifest changed: "+name)
    get=lambda name:json.loads((EV/name).read_bytes())
    plan=get("initial-baseline.json")["trials"]
    human=get("P01-P02-human-labels.json")
    lookup={identity(a):a for a in human["attempts"]}
    by_id={t["id"]:t for t in plan}
    assert len(plan)==len(by_id)==len(lookup)==63
    approved=set()
    for who in ("P01","P02"):
        for t in get("dev-"+who+".json")["trials"]:
            a=lookup[t["id"]]
            assert a["wearer"]==who and a["round"] in (1,2) and t["split"]=="development"
            assert t["id"] not in approved and t==by_id[t["id"]]
            path=Path(t["file"]).resolve()
            assert path.parent==(EV.parent/"Five"/a["session"]).resolve() and path.name==Path(a["jointFile"]).name
            approved.add(t["id"])
    assert approved==set(by_id)
    assert len({(a["wearer"],a["trial"]) for a in lookup.values()})==60
    return plan,human,lookup


def main(dest):
    plan,human,lookup=inputs()
    data={}
    sources={}
    attempts=[]
    for i,t in enumerate(plan):
        a=lookup[t["id"]]
        path=Path(t["file"])
        hasher=hashlib.sha256()
        clock=ClockFilter()
        times,xyz,observations=[],[],[]
        with path.open("rb") as stream:
            for line in stream:
                hasher.update(line)
                if not line.strip():
                    continue
                row=json.loads(line)
                if t["start"]<=row["time"]<t["end"]:
                    tm,p,obs=clock.clean(anonymous(row,t["start"]))
                    times.append(tm)
                    xyz.append(p)
                    observations.append(obs)
        sources[str(path.relative_to(REPO)).replace(chr(92),"/")]=hasher.hexdigest()
        times=np.asarray(times,float)
        assert np.all(np.diff(times)>=0)
        if len(times):
            feat,present=geometry(np.asarray(xyz),observations)
        else:
            feat,present=np.empty((0,118),np.float32),np.empty((0,2),bool)
        target=0 if t["expected"]=="none" else CLASSES.index(t["expected"])
        weak=(times>=t["hold"]-t["start"]+.30)&(times<min(t["cover"],t["hold"]+2.10)-t["start"])
        y=np.where(weak,target,-1)
        truth=weak.astype(np.uint8)  # 0 unknown, 1 cue proxy, 2 verified
        annotations=[v for v in human["annotations"] if identity(v)==t["id"]]
        for v in annotations:
            lo,hi=[v[k]-t["start"] for k in ("sessionStartSeconds","sessionEndSeconds")]
            if v["extent"]=="reviewed_window":
                mask=(times>=lo)&(times<hi)
            else:
                mask=np.isin(times,[x-t["start"] for x in v["nearestRawTimesSeconds"]])
            if v["extent"]=="reviewed_window" and v["expectedSeal"] is not None:
                y[mask],truth[mask]=CLASSES.index(v["expectedSeal"]),2
            else:
                y[mask],truth[mask]=-1,0
        for k,val in dict(x=feat,p=present,t=times,o=np.array(observations,float).reshape(-1,2,3),
                          y=y,s=truth).items():
            data[f"{k}{i}"]=val
        attempts.append(dict(id=t["id"],person=a["wearer"],trial=a["trial"],attempt=a["attempt"],
                             round=a["round"],closed=a["result"]=="trial-complete",intent=a["intent"],target=target,
                             kind=t["trialKind"],frames=len(times),**{k:t[k]-t["start"] for k in ("enter","hold","cover","exit","end")}))
    assert len(sources)==63
    dest.mkdir(parents=True,exist_ok=True)
    save(dest/"development-inputs.json",{"indexes":PIN,"raw":sources})
    save(dest/"attempts.json",attempts)
    np.savez_compressed(dest/"features.npz",**data)
    print("Development prepared:",len(attempts),"attempts,",sum(a["frames"] for a in attempts),"frames")


if __name__=="__main__":
    import argparse
    parser=argparse.ArgumentParser()
    parser.add_argument("--replay",action="store_true")
    args=parser.parse_args()
    dest=OUT/"replay" if args.replay else OUT
    if (dest/"model.lock.json").exists():
        raise SystemExit("frozen; use --replay")
    main(dest)
