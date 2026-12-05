"""Anonymous streaming implementation. Imports the pinned v1 clock, geometry and state machine."""
import json
import math
import os
import re
import sys
from pathlib import Path
import numpy as np

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from runtime import ClockFilter, geometry, Tracker, Network, OUT, CLASSES, TTL

DEST=OUT/"Iteration2"
snapshot=os.environ.get("PICO_LEARNED_VISUAL","")
if snapshot:
    if not re.fullmatch(r"visual-[a-f0-9]{12}",snapshot):raise ValueError("Invalid label snapshot")
    if os.environ.get('PICO_LEARNED_REPLAY')=='1':DEST=DEST/'reproduced'
    DEST=DEST/snapshot
SIDE=20
GROUPS=(slice(0,SIDE),slice(SIDE,2*SIDE),slice(2*SIDE,None))


def compact(x):
    parts=[]
    for off in (0,44):
        v=x[:,off:off+44]
        # Straightness of each finger: chord direction against its first phalanx.
        span=v[:,:15].reshape(-1,5,3)
        unit=v[:,15:30].reshape(-1,5,3)
        straight=(span*unit).sum(2)/np.maximum(v[:,39:44],1e-5)
        parts.extend([v[:,30:35],v[:,35:39],v[:,39:44],straight,v[:,3:4]])
    delta=x[:,88:109].reshape(-1,7,3)
    distances=np.linalg.norm(delta,axis=2)
    parts.extend([distances,delta[:,0],x[:,[109,113,117]]])
    return np.ascontiguousarray(np.concatenate(parts,axis=1),dtype="f")


class Causal:
    def __init__(self):
        self.last=[None]*3
        self.value=np.full(53,np.nan,dtype="f")
        self.time=None

    def apply(self,x,o,t):
        if self.time is not None and (t<self.time or t-self.time>TTL):
            self.last=[None]*3
        self.time=t
        stamps=[o[0][2],o[1][2],min(o[0][2],o[1][2])]
        for i,group in enumerate(GROUPS):
            new=x[group]
            old=self.value[group]
            dt=stamps[i]-self.last[i] if self.last[i] is not None else math.inf
            if dt<0 or dt>TTL:
                old[:]=new
            else:
                valid=np.isfinite(old)&np.isfinite(new)
                alpha=1-math.exp(-dt/.065)
                old[valid]+=alpha*(new[valid]-old[valid])
                old[~valid]=new[~valid]
            self.last[i]=stamps[i]
        return self.value.copy()


def transform(r,kind):
    x=compact(r["x"])
    if kind.startswith("causal") and len(x):
        filt=Causal()
        x=np.stack([filt.apply(v,o,t) for v,o,t in zip(x,r["o"],r["t"])])
    return dict(r,x=x)


class Candidate:
    def __init__(self,model):
        self.kind=model["kind"]
        self.clock=ClockFilter()
        self.hist=Causal()
        self.net=Network(model)
        self.state=Tracker(model["policy"])

    def step(self,f):
        t,p,o=self.clock.clean(f)
        x,present=geometry(p[None],[o])
        x=compact(x)
        if self.kind.startswith("causal"):
            x=self.hist.apply(x[0],o,t)[None]
        probs,ratio=self.net.predict(x)
        return self.state.update(t,o,present[0],probs[0],ratio[0])


def run(lines,model,emit):
    stream=Candidate(model)
    edges=[]
    count=0
    for line in lines:
        v=stream.step(json.loads(line))
        emit(dict(type="frame",**v))
        edges.extend(v["events"])
        count+=1
    emit(dict(type="attempt",frames=count,labTransitions=edges,recognized=[e for e in edges if e["key"]],skillGate="unavailable"))


if __name__=="__main__":
    import argparse
    ap=argparse.ArgumentParser()
    ap.add_argument("--model",type=Path,required=True)
    model=json.loads(ap.parse_args().model.read_bytes())
    run(sys.stdin.buffer,model,lambda row:print(json.dumps(row,allow_nan=False)))
