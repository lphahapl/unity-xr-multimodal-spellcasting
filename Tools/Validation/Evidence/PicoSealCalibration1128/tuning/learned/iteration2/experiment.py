"""Nested development experiment. Outer labels are never passed to inner selection."""
import os
os.environ["OPENBLAS_NUM_THREADS"]="1"
os.environ["OMP_NUM_THREADS"]="1"
import argparse
from collections import Counter,defaultdict
import hashlib
import json
import time
from pathlib import Path

from candidate import CLASSES, DEST, OUT, Network, SIDE, transform
import numpy as np
import torch
from torch import nn
from train import fit, load_data, measure, summarize, quantile, SEED
from prepare_dev import inputs, save, sha
import freeze

PIN="8dd94c32c2f71db3d5e6d1a46581192599b430f82e92cb5bd029e70044a1f3a1"
KINDS=("compact","causal")
POLICIES=[
    dict(enterP=.65,exitP=.49,margin=.18,radiusFactor=1.25,enterS=.12,exitS=.10),
    dict(enterP=.68,exitP=.49,margin=.20,radiusFactor=2.,enterS=.12,exitS=.10),
    dict(enterP=.72,exitP=.52,margin=.22,radiusFactor=2.,enterS=.16,exitS=.15)]
V1=json.loads((OUT/"model.json").read_bytes())["policy"]
LOG=[]


def require_unfrozen():
    if (DEST/'submission.json').exists():raise SystemExit('Frozen submission; use replay.ps1 for a separate reproduction.')


def write(name,obj):
    save(DEST/name,obj)


def pack(rows):
    chunks=[]
    for r in rows:
        o=r["o"]
        advanced=np.diff(o[:,:,2],axis=0,prepend=np.full((1,2),-np.inf))>0
        good=r["p"][:,0]&advanced[:,0]&((r["y"]==3)|(r["p"][:,1]&advanced[:,1]&(np.abs(o[:,0,2]-o[:,1,2])<=.06)))
        good &= (r["s"]>0)
        if good.any():
            chunks.append((r,r["x"][good],r["y"][good],r["s"][good]))
    logical=Counter((r["person"],r["trial"]) for r,*_ in chunks)
    people=Counter(who for who,k in logical)
    xx=[];yy=[];ww=[]
    for r,x,y,s in chunks:
        w=np.where(s==2,1.,.15)/(len(y)*logical[r["person"],r["trial"]]*people[r["person"]])
        # Keep missing-right augmentation class-independent; do not invent joints.
        drop=x.copy();drop[:,SIDE:]=np.nan
        xx.extend([x,drop]);yy.extend([y,y]);ww.extend([w*.88,w*.12])
    x,y,w=map(np.concatenate,(xx,yy,ww))
    mass=np.bincount(y,weights=w,minlength=6)
    if np.min(mass)<=0: raise ValueError("Missing training class in inner fold")
    w/=np.sqrt(mass[y])
    return x,y,w/w.sum()


def train(rows,kind,scope,seed=SEED,width=24):
    start=time.perf_counter()
    x,y,w=pack(rows)
    torch.manual_seed(seed)
    rng=torch.Generator().manual_seed(seed+1)
    mask=np.isfinite(x)
    def avg(v,weights):
        return (np.where(mask,v,0)*weights[:,None]).sum(0)/np.maximum(1e-12,(mask*weights[:,None]).sum(0))
    mean=avg(x,w).astype("f")
    scale=np.sqrt(np.maximum(.22**2,avg((x-mean)**2,w))).astype("f")
    z=np.where(mask,np.clip((x-mean)/scale,-5,5),0)
    xx=torch.from_numpy(z)
    mm=torch.from_numpy(mask.astype("f"))
    yy=torch.tensor(y,dtype=torch.long)
    ww=torch.tensor(w,dtype=torch.float32)
    net=nn.Sequential(nn.Linear(106,width),nn.ReLU(),nn.Linear(width,6)) if width else nn.Sequential(nn.Linear(106,6))
    opt=torch.optim.AdamW(net.parameters(),lr=.009,weight_decay=.04,foreach=False)
    curve=[]
    for epoch in range(100):
        # Mild normalized measurement noise regularizes narrow single-person ranges.
        noisy=xx+torch.randn(xx.shape,generator=rng)*.12*mm
        logits=net(torch.cat((noisy,mm),1))
        loss=(nn.functional.cross_entropy(logits,yy,reduction="none",label_smoothing=.055)*ww).sum()
        opt.zero_grad();loss.backward();opt.step()
        if epoch in (0,9,24,49,74,99): curve.append([epoch+1,float(loss.detach())])
    centers=[];radii=[]
    for c in range(6):
        weight=w*(y==c);center=avg(z,weight)
        d=np.sqrt((((z-center)**2)*mask).sum(1)/np.maximum(mask.sum(1),1))
        centers.append(center.tolist())
        radii.append(max(.3,quantile(d[y==c],weight[y==c],.98)))
    layers=[dict(w=m.weight.detach().tolist(),b=m.bias.detach().tolist()) for m in net if isinstance(m,nn.Linear)]
    LOG.append(dict(scope=scope,kind=kind,seed=seed,width=width,seconds=time.perf_counter()-start,attempts=[r["id"] for r in rows],
                    nAugmented=len(y),weightedTrainCE=curve))
    return dict(schema=2,kind=kind,classes=CLASSES,mean=mean.tolist(),scale=scale.tolist(),layers=layers,
                centers=centers,radii=radii,seed=seed)


def predict(model,rows):
    net=Network(model)
    return [(r,*net.predict(r["x"])) for r in rows]


def auditpred(label,pred,policy):
    data={}
    for r,p,d in pred:
        data[r["id"]+"-p"]=p
        data[r["id"]+"-d"]=d
    np.savez_compressed(DEST/(label+".npz"),**data)
    write(label+"-policy.json",policy)


def manifest(rows):
    plans,_,_=inputs()
    raw=json.loads((OUT/"development-inputs.json").read_bytes())["raw"]
    paths={t["id"]:Path(t["file"]).relative_to(freeze.REPO).as_posix() for t in plans}
    def ids(rs): return [r["id"] for r in rs]
    folds=[]
    for who in ("P01","P02"):
        pool=[r for r in rows if r["person"]!=who]
        test=[r for r in rows if r["person"]==who]
        inner=[]
        for k in (1,2):
            tr=[r for r in pool if r["round"]!=k];val=[r for r in pool if r["round"]==k]
            def logical(rs):return {(r["person"],r["trial"]) for r in rs}
            assert logical(tr).isdisjoint(logical(val)) and logical(pool).isdisjoint(logical(test))
            inner.append(dict(train=ids(tr),validate=ids(val),heldRound=k))
        folds.append(dict(outerPerson=who,train=ids(pool),test=ids(test),inner=inner))
    attempts=[dict(id=r["id"],person=r["person"],round=r["round"],session=r["id"].rsplit(".",2)[0],trial=r["trial"],
                   physicalAttempt=r["attempt"],rawSha256=raw[paths[r["id"]]],humanFrames=int((r["s"]==2).sum()),
                   proxyFrames=int((r["s"]==1).sum()),unknownFrames=int((r["s"]==0).sum())) for r in rows]
    write("splits.json",dict(attempts=attempts,folds=folds,v1Lock=PIN,developmentInputManifestSHA=sha(OUT/"development-inputs.json"),
         featureCacheSHA=sha(OUT/"features.npz"),visualManifestSHA=sha(DEST/"visual-manifest.json") if (DEST/"visual-manifest.json").exists() else None,method="Independent sessions retained as metadata; whole logical items and their retries travel together. Inner rounds may share capture session; outer wearers and their sessions are disjoint."))


def measure_inner(r,p,d,policy):
    out=measure(r,p,d,policy)
    out["activeAtEnter"]=next((e["key"] for e in reversed(out["events"]) if e["milliseconds"]<r["enter"]*1000),"")
    return out


def grade(measures):
    s=summarize(measures)
    verified=s["verified"]["personTrialRecall"]
    weak=s["weak"]["personTrialRecall"]
    # Prioritize human-confirmed false positive attempts and proxy negative entries.
    # No human labels on training-side P02; use explicit weak-only fallback then.
    human_fp=sum(any(r["verified"][0][1:6]) for r in measures)
    proxy_errors=s["negWrong"]
    if DEST.name not in ("Iteration2","visual-0fd5ebfe9a70"):
        neg={}
        for r in measures:
            if r["intent"] in CLASSES[1:]:continue
            k=r["person"],r["trial"]
            if k not in neg or (r["prompted"] and not neg[k]["prompted"]):neg[k]=r
        proxy_errors=sum(bool(r["wrongEvents"] or r["activeAtEnter"]) for r in neg.values())
        if not any(sum(sum(row) for row in r["verified"][1:]) for r in measures):verified=None
    return (human_fp,proxy_errors,-(verified if verified is not None else weak),-weak,
            s["wrongEvents"],s["repeats"],-s["strict"])


def baseline(rows):
    check={r["id"]:r for r in json.loads((OUT/"oof-attempts.json").read_bytes())["person"]}
    for who in ("P01","P02"):
        trainrows=[r for r in rows if r["person"]!=who]
        test=[r for r in rows if r["person"]==who]
        t=time.perf_counter()
        m,_=fit(trainrows,32)
        pred=predict(m,test)
        out=[measure(*x,V1) for x in pred]
        if not all(a==check[a["id"]] for a in out): raise RuntimeError("v1 OOF replay mismatch")
        auditpred("v1-"+who,pred,V1)
        m["policy"]=V1;write("v1-"+who+"-fold.json",m)
        print("reconstructed and authenticated",who,len(out),"attempts",round(time.perf_counter()-t,2),"s",flush=True)


def studies(rows,first):
    people=("P01","P02")
    transforms={kind:[transform(r,kind) for r in rows] for kind in KINDS}
    inners={};outer={};selection={};allrows=defaultdict(list)
    for who in people:
        for kind in KINDS:
            rr=transforms[kind]
            pool=[r for r in rr if r["person"]!=who]
            test=[r for r in rr if r["person"]==who]
            combined=[]
            for k in (1,2):
                tr=[r for r in pool if r["round"]!=k]
                val=[r for r in pool if r["round"]==k]
                model=train(tr,kind,f"outer-{who}/inner-{k}")
                combined.extend(predict(model,val))
            ranks=[]
            for i,policy in enumerate(POLICIES):
                values=[measure_inner(*v,policy) for v in combined]
                ranks.append(grade(values))
                inners[who,kind,i]=values
            index=min(range(len(ranks)),key=lambda i:ranks[i])
            model=train(pool,kind,"outer-"+who)
            pred=predict(model,test)
            policy=POLICIES[index]
            detail=[measure(*v,policy) for v in pred]
            auditpred(f"{kind}-{who}",pred,policy)
            model["policy"]=policy
            write(f"{kind}-{who}-fold.json",model)
            outer[who,kind]=(ranks[index],index,detail)
            allrows[kind].extend(detail)
            write("first-result.json",dict(outerPerson=who,trainedOn=pool[0]["person"],kind=kind,
                    splitSha=sha(DEST/"splits.json"),policyIndex=index,innerRanks=ranks,outerSummary=summarize(detail))) if first else None
            print("outer",who,kind,"inner choice",index,"strict",summarize(detail)["strict"],
                  "negative errors",summarize(detail)["negWrong"],flush=True)
            if first:
                write("first-training-log.json",LOG)
                return
        best=min(KINDS,key=lambda k:outer[who,k][0])
        selection[who]=[best,outer[who,best][1]]
        allrows["nested"].extend(outer[who,best][2])
    # Final recipe: rank ONLY the within-person held-round validations accumulated above.
    # Do not use outer results to choose the refit configuration.
    ranking=[]
    for kind in KINDS:
        for i,policy in enumerate(POLICIES):
            vals=inners["P01",kind,i]+inners["P02",kind,i]
            ranking.append(dict(kind=kind,index=i,rank=grade(vals),summary=summarize(vals)))
    best=min(ranking,key=lambda v:v["rank"])
    kind,index=best["kind"],best["index"]
    final=train(transforms[kind],kind,"full-refit")
    final["policy"]=POLICIES[index]
    write("model.json",final)
    write("training-log.json",LOG)
    write("selected.json",dict(outerChoices=selection,finalKind=kind,finalPolicyIndex=index,innerGrid=ranking,
         perOuterInner=[dict(test=who,kind=k,index=i,rank=grade(v)) for (who,k,i),v in inners.items()]))
    write("oof.json",allrows)
    print("final",kind,index,flush=True)


if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("action",choices=("baseline","first","study"))
    args=p.parse_args();freeze.verify(PIN);DEST.mkdir(exist_ok=True)
    require_unfrozen()
    rows=load_data()
    if DEST.name.startswith("visual-"):
        if args.action=="baseline":raise ValueError("v1 reference uses its own original training labels")
        from visual import apply
        rows=apply(rows,DEST)
    manifest(rows)
    if args.action=="baseline":baseline(rows)
    else:studies(rows,args.action=="first")
