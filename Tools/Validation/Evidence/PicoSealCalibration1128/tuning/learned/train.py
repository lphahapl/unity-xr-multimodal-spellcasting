"""Deterministic development-only training, group CV, policy selection and final refit."""
import argparse
import json
import os
import platform
import sys
from collections import Counter, defaultdict
from itertools import product
from pathlib import Path

os.environ["OPENBLAS_NUM_THREADS"]="1"
os.environ["OMP_NUM_THREADS"]="1"
import numpy as np
import torch
from torch import nn

from prepare_dev import save
from runtime import CLASSES, HENG, OUT, SKEW, Network, Tracker

SEED=1128
torch.set_num_threads(1)
torch.use_deterministic_algorithms(True)
POLICIES=[dict(enterP=p,exitP=p-.16,margin=.18,radiusFactor=1.25,enterS=d,exitS=.10)
          for p,d in product((.65,.82),(.12,.22))]


def load_data(dest=OUT):
    rows=[]
    with np.load(dest/"features.npz") as bundle:
        for i,a in enumerate(json.loads((dest/"attempts.json").read_bytes())):
            rows.append(dict(**a,**{k:bundle[k+str(i)] for k in ("x","p","t","o","y","s")}))
    return rows


def training(rows):
    samples=[]
    for r in rows:
        o=r["o"]
        new=np.diff(o[:,:,2],axis=0,prepend=np.full((1,2),-np.inf))>0
        usable=r["p"][:,0] & new[:,0] & ((r["y"]==HENG) |
                    (r["p"][:,1] & new[:,1] & (np.abs(o[:,0,2]-o[:,1,2])<=SKEW)))
        valid=usable & (r["s"]>0)
        if valid.any():
            samples.append((r,r["x"][valid],r["y"][valid],r["s"][valid]))
    logical=Counter((r["person"],r["trial"]) for r,*_ in samples)
    people=Counter(who for who,trial in logical)
    xs,ys,ws=[],[],[]
    for r,x,y,s in samples:
        base=1/(people[r["person"]]*logical[r["person"],r["trial"]]*len(y))
        w=base*np.where(s==2,1.,.20)
        # For every label, expose the same proportion of left-only views.
        masked=x.copy()
        masked[:,44:]=np.nan
        xs.extend([x,masked]);ys.extend([y,y]);ws.extend([w*.85,w*.15])
    x,y,w=map(np.concatenate,(xs,ys,ws))
    mass=np.bincount(y,weights=w,minlength=6)
    assert np.all(mass>0)
    w=w/np.sqrt(mass[y])
    return x,y,w/w.sum()


def quantile(values,weights,q):
    ix=np.argsort(values)
    return float(np.interp(q, np.cumsum(weights[ix])/weights.sum(),values[ix]))


def fit(rows,width):
    torch.manual_seed(SEED)
    x,y,w=training(rows)
    mask=np.isfinite(x)
    def average(v,weight):
        return (np.where(mask,v,0)*weight[:,None]).sum(0)/np.maximum(1e-10,(mask*weight[:,None]).sum(0))
    mean=average(x,w).astype("f")
    scale=np.sqrt(np.maximum(.12**2,average((x-mean)**2,w))).astype("f")
    z=np.where(mask,np.clip((x-mean)/scale,-5,5),0)
    h=np.concatenate([z,mask.astype("f")],axis=1)
    if width:
        net=nn.Sequential(nn.Linear(h.shape[1],width),nn.ReLU(),nn.Linear(width,6))
    else:
        net=nn.Sequential(nn.Linear(h.shape[1],6))
    optimizer=torch.optim.AdamW(net.parameters(),lr=.008,weight_decay=.02,foreach=False)
    X=torch.from_numpy(h); Y=torch.tensor(y,dtype=torch.long); W=torch.tensor(w,dtype=torch.float)
    for _ in range(110):
        optimizer.zero_grad()
        loss=(nn.functional.cross_entropy(net(X),Y,reduction="none",label_smoothing=.04)*W).sum()
        loss.backward()
        optimizer.step()
    centers,radii=[],[]
    for c in range(6):
        weight=w*(y==c)
        center=average(z,weight)
        d=np.sqrt((((z-center)**2)*mask).sum(1)/np.maximum(mask.sum(1),1))
        centers.append(center.tolist())
        radii.append(max(.25,quantile(d[y==c],weight[y==c],.98)))
    layers=[{"w":m.weight.detach().tolist(),"b":m.bias.detach().tolist()} for m in net if isinstance(m,nn.Linear)]
    model=dict(schema=1,classes=CLASSES,mean=mean.tolist(),scale=scale.tolist(),layers=layers,
               centers=centers,radii=radii,seed=SEED)
    return model,net.eval()


def trace(r,scores,dist,policy):
    state=Tracker(policy)
    active=[]; prediction=[]; events=[]; reasons=Counter()
    for t,o,p,prob,d in zip(r["t"],r["o"],r["p"],scores,dist):
        v=state.update(float(t),o,p.copy(),prob,d)
        k=CLASSES.index(v["active"]) if v["active"] else 0
        active.append(k)
        prediction.append(k if k else (0 if v["reason"]=="no-seal" else 6))
        reasons[v["reason"]]+=1
        events.extend(v["events"])
    return np.array(active,int),np.array(prediction,int),events,dict(reasons)


def measure(r,scores,dist,policy):
    active,pred,events,reasons=trace(r,scores,dist,policy)
    enters=[(e["milliseconds"]/1000,CLASSES.index(e["key"])) for e in events if e["key"]]
    inwin=[k for t,k in enters if r["enter"]-.00005<=t<r["cover"]-.00005]
    early=any(t<r["enter"]-.00005 for t,k in enters)
    target=r["target"]
    out={k:r[k] for k in ("id","person","trial","attempt","round","kind","intent","closed")}
    out.update(early=early,strict=bool(target and not early and inwin and inwin[0]==target),
               prompted=r["enter"]<r["end"],repeat=max(0,inwin.count(target)-1),
               wrongEvents=sum(k!=target for k in inwin),reasonCounts=reasons,
               unknownReferenceFrames=int((r["s"]==0).sum()),events=events)
    for name,source in (("verified",2),("weak",1)):
        sel=r["s"]==source
        cm=np.zeros((6,7),int)
        np.add.at(cm,(r["y"][sel],pred[sel]),1)
        out[name]=cm.tolist()
    return out


def summarize(rows):
    cm={s:np.sum([r[s] for r in rows],axis=0) for s in ("verified","weak")}
    first={}
    for r in rows:
        key=r["person"],r["trial"]
        if key not in first or (r["prompted"] and not first[key]["prompted"]):
            first[key]=r
    pos=[r for r in first.values() if r["kind"]=="standard" and r["intent"] in CLASSES[1:]]
    neg=[r for r in first.values() if r["intent"] not in CLASSES[1:]]
    scored={}
    for s,m in cm.items():
        rates=defaultdict(list)
        for r in rows:
            c=np.array(r[s])
            for k in np.where(c.sum(1)>0)[0]:
                rates[(r["person"],r["trial"],k)].append(c[k,k]/c[k].sum())
        persons=defaultdict(list)
        for (person,trial,k),v in rates.items():
            persons[person].append(np.mean(v))
        scored[s]=dict(confusion=m.tolist(),frames=int(m.sum()),correct=int(m[:,:6].trace()),
                       personTrialRecall=float(np.mean([np.mean(v) for v in persons.values()])) if persons else None)
    return dict(strict=sum(r["strict"] for r in pos),standardFirst=len(pos),early=sum(r["early"] for r in pos),
                negWrong=sum(r["wrongEvents"]>0 for r in neg),negFirst=len(neg),
                repeats=sum(r["repeat"] for r in pos),wrongEvents=sum(r["wrongEvents"] for r in pos),
                unknownReferenceFrames=sum(r["unknownReferenceFrames"] for r in rows),**scored)


def split_cv(rows,axis,width):
    predictions=[]
    for group in sorted({r[axis] for r in rows}):
        train=[r for r in rows if r[axis]!=group]
        valid=[r for r in rows if r[axis]==group]
        assert {(r["person"],r["trial"]) for r in train}.isdisjoint((r["person"],r["trial"]) for r in valid)
        m,_=fit(train,width)
        net=Network(m)
        predictions.extend((r,*net.predict(r["x"])) for r in valid)
    return predictions


def main(dest):
    rows=load_data(dest)
    candidates=[]
    best=None
    details={}
    # Choose on leave-one-person-out folds. Whole-round folds are secondary.
    for width in (0,16,32):
        pred=split_cv(rows,"person",width)
        for i,policy in enumerate(POLICIES):
            results=[measure(*p,policy) for p in pred]
            s=summarize(results)
            # Lexicographic: verified natural negative errors, cue negative attempts,
            # verified recall, weak recall, repeated entries, then smaller model.
            fp=sum(any(r["verified"][0][1:6]) for r in results)
            rank=(fp,s["negWrong"],-s["verified"]["personTrialRecall"],-s["weak"]["personTrialRecall"],s["repeats"],width,i)
            candidates.append(dict(width=width,policy=policy,rank=list(rank),summary=s))
            if width and (best is None or rank<best[0]):
                best=(rank,width,i); details["person"]=results
    _,width,idx=best
    policy=POLICIES[idx]
    linear=min((v for v in candidates if v["width"]==0),key=lambda v:v["rank"])
    details["round"]=[measure(*p,policy) for p in split_cv(rows,"round",width)]
    summary={k:summarize(v) for k,v in details.items()}
    by_person={axis:{who:summarize([r for r in rr if r["person"]==who]) for who in ("P01","P02")}
               for axis,rr in details.items()}
    model,net=fit(rows,width)
    model["policy"]=policy
    save(dest/"model.json",model)
    save(dest/"dev-results.json",dict(selectedWidth=width,policy=policy,summary=summary,byPerson=by_person,
               grid=candidates,linearLOPO=linear,classes=CLASSES,confusionColumns=CLASSES+["abstain"],
               selection="LOPO selection diagnostics; round folds use the same development population."))
    save(dest/"oof-attempts.json",details)
    save(dest/"environment.json",dict(python=sys.version,torch=torch.__version__,numpy=np.__version__,platform=platform.platform(),
             processor=platform.processor(),threads=1,device="CPU",seed=SEED))
    torch.save(net.state_dict(),dest/"reference-state.pt")
    print("Frozen candidate choice",width,policy)
    for k,v in summary.items():
        print(k,{n:v[n] for n in ("strict","standardFirst","negWrong","negFirst","repeats","wrongEvents")},
              {s:round(v[s]["personTrialRecall"],4) for s in ("verified","weak")})


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("--replay",action="store_true",help="write retraining to LearnedExperiment/replay")
    args=p.parse_args()
    dest=OUT/"replay" if args.replay else OUT
    if (dest/"model.lock.json").exists():
        raise SystemExit("frozen; use --replay")
    dest.mkdir(exist_ok=True)
    main(dest)
