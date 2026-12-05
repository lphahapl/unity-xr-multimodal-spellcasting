"""Replay the exact leave-P01-out trajectories for two independently marked stable shapes."""
import csv
import json
from collections import Counter
from pathlib import Path
import numpy as np
from experiment import DEST, OUT, CLASSES, V1, load_data, inputs, sha, write
from prepare_dev import identity
from runtime import Tracker

def stream(r,p,d,policy):
    state=Tracker(policy)
    return [state.update(float(t),o,a.copy(),q,z) for t,o,a,q,z in zip(r["t"],r["o"],r["p"],p,d)]

def describe(values):
    return [round(float(v),5) for v in np.percentile(values,[0,50,100])]

def run():
    plan,human,_=inputs()
    rows=load_data()
    cases=[]
    table=[]
    for ann in (v for v in human["annotations"] if v["id"] in ("D005","D052")):
        rid=identity(ann);idx=next(i for i,t in enumerate(plan) if t["id"]==rid)
        r=rows[idx];start=plan[idx]["start"]
        lo,hi=(ann[k]-start for k in ("sessionStartSeconds","sessionEndSeconds"))
        inds=np.where((r["t"]>=lo)&(r["t"]<hi))[0]
        assert np.all(r["s"][inds]==2)
        target=CLASSES.index(ann["expectedSeal"])
        entry=dict(id=rid,review=ann["id"],human=ann["notes"],round=ann["round"],expected=CLASSES[target],
                   sessionSeconds=[lo+start,hi+start],relativeSeconds=[lo,hi],phonePTS=ann["phonePtsSeconds"],
                   firstLastZeroBasedFrame=inds[[0,-1]].tolist(),n=len(inds),parts={})
        methods=["v1"]+(["compact","causal","causal-linear"] if (DEST/"selected.json").exists() else [])
        for name in methods:
            base=OUT/"Iteration2" if name=="v1" else DEST
            pth=base/(name+"-P01.npz")
            with np.load(pth) as data:
                p=data[rid+"-p"];d=data[rid+"-d"]
            policy=json.loads((base/(name+"-P01-policy.json")).read_bytes())
            state=stream(r,p,d,policy)
            selected=[state[i] for i in inds]
            reasons=Counter(v["reason"] for v in selected)
            classes=np.argmax(p[inds],axis=1)
            winner=p[inds,classes]; runner=np.sort(p[inds],axis=1)[:,-2]
            entry["parts"][name]=dict(reason=reasons,active=Counter(v["active"] or "(empty)" for v in selected),
                top1=Counter(CLASSES[k] for k in classes),targetP=describe(p[inds,target]),
                top1Ratio=describe(d[inds,classes]),top1P=describe(winner),margin=describe(winner-runner),
                bothGeometryPresent=int(r["p"][inds].all(1).sum()),policy=policy,events=[e for v in state for e in v["events"]])
            for j,i in enumerate(inds):
                win=classes[j];v=state[i]
                table.append(dict(review=ann["id"],physicalAttempt=rid,method=name,frame0=int(i),
                  sessionSeconds=start+r["t"][i],attemptSeconds=r["t"][i],human=CLASSES[target],
                  **{f"p{c}":float(p[i,k]) for k,c in enumerate(CLASSES)},top1=CLASSES[win],
                  winningSupportRatio=float(d[i,win]),margin=float(winner[j]-runner[j]),reason=v["reason"],
                  candidate=v["candidate"],active=v["active"],requiredGeometryPresent=bool(r["p"][i].all())))
        cases.append(entry)
    write("cases.json",cases)
    with (DEST/"case-frames.csv").open("w",encoding="utf-8-sig",newline="") as f:
        w=csv.DictWriter(f,fieldnames=table[0].keys());w.writeheader();w.writerows(table)
    for a in cases:
        print(a["review"],a["id"],a["relativeSeconds"],a["firstLastZeroBasedFrame"],a["n"],a["parts"]["v1"],flush=True)

if __name__=="__main__":
    from experiment import require_unfrozen
    require_unfrozen()
    run()
