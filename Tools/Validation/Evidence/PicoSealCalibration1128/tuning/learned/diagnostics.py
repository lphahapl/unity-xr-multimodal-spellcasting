"""Development error analysis, full-attempt negative exposure, and artificial sequence tests."""
import argparse
from collections import Counter
import json
import os

os.environ["OPENBLAS_NUM_THREADS"]="1"
from train import load_data, trace
from prepare_dev import save
from runtime import Network, OUT, CLASSES
import numpy as np


def diagnostics(dest):
    rows=load_data(dest)
    oof=json.loads((dest/"oof-attempts.json").read_bytes())
    errors={}
    for axis,rr in oof.items():
        by_id={a["id"]:a for a in rr}
        natural=[]
        wrong=Counter()
        for r in rows:
            out=by_id[r["id"]]
            edges=out["events"]
            if r["intent"] not in ("natural-open","fist"):
                for e in edges:
                    if r["enter"]<=e["milliseconds"]/1000<r["cover"] and e["key"] not in ("",r["intent"]):
                        wrong[(r["intent"],e["key"])]+=1
                continue
            def active(t):
                return next((e["key"] for e in reversed(edges) if e["milliseconds"]<=1000*t),"")
            atStart=active(r["enter"])
            keys=[e["key"] for e in edges if e["key"]]
            verified=np.array(out["verified"])[0]
            natural.append(dict(id=r["id"],person=r["person"],trial=r["trial"],intent=r["intent"],
                     physicalEntersAll=len(keys),promptedWindowEnters=out["wrongEvents"],
                     activeAtEnter=atStart,verifiedNegativeFrames=int(verified.sum()),
                     verifiedNegativeFramesWithSeal=int(verified[1:6].sum()),verifiedAbstentions=int(verified[6])))
        errors[axis]=dict(natural=natural,positivePromptConfusion=[dict(target=a,entered=b,n=n) for (a,b),n in sorted(wrong.items())])
    model=json.loads((dest/"model.json").read_bytes())
    net=Network(model)
    # Deterministic first verified windows in the whitelist, irrespective of performance.
    segments=[]
    for c in (1,5):
        for r in rows:
            use=(r["s"]==2)&(r["y"]==c)
            if use.sum()>=15:
                segments.append((r,use))
                break
    assert len(segments)==2
    def joined(ordered,missing):
        xs=[];times=[];observations=[];present=[];start=.12
        for i,(r,use) in enumerate(ordered):
            time=r["t"][use]
            feat=r["x"][use].copy()
            obs=r["o"][use].copy()
            avail=r["p"][use].copy()
            offset=start-time[0]
            obs[:,:,2]+=offset
            obs[:,:,1]+=i*1000000
            if missing:
                feat[:]=np.nan
                obs[:,:,0]=0
                avail[:]=False
            xs.append(feat);times.append(time+offset);observations.append(obs);present.append(avail)
            start=time[-1]+offset+.25
        test=dict(t=np.concatenate(times),x=np.concatenate(xs),o=np.concatenate(observations),p=np.concatenate(present))
        _,_,events,reasons=trace(test,*net.predict(test["x"]),model["policy"])
        return dict(events=events,reasons=reasons,frames=len(test["x"]))
    sequences=dict(source=[r["id"] for r,_ in segments],
                   forward=joined(segments,False),reverse=joined(segments[::-1],False),bothMissing=joined(segments,True))
    assert not sequences["bothMissing"]["events"]
    save(dest/"diagnostics.json",dict(oof=errors,artificialRefit=sequences,
                 note="Artificial reordering and tracker loss on training reference segments. Upstream only; no skill outcome."))


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("--replay",action="store_true")
    args=p.parse_args()
    dest=OUT/"replay" if args.replay else OUT
    if (dest/"model.lock.json").exists():
        raise SystemExit("frozen; use --replay")
    diagnostics(dest)
