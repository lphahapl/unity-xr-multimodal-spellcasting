"""Repeat fixed outer protocols across seeds; diagnostic control models never choose the shipping weights."""
import hashlib
import json
import csv
from collections import Counter,defaultdict
import numpy as np
from experiment import *
from evaluate import aggregate,classes_report,quality,proxy
from visual import apply,slices
from cases import stream
from runtime import ClockFilter,geometry
from fixtures import frame
from prepare_dev import EV,identity

SEEDS=(1128,2411,7301)


def traced_events(r,events,decision):
    target=CLASSES[r["target"]];ent=r["enter"]*1000-.05;end=r["cover"]*1000-.05
    early=any(e["key"] and e["milliseconds"]<ent for e in events)
    on=[e["key"] for e in events if e["key"] and ent<=e["milliseconds"]<end]
    out={k:r[k] for k in ("id","person","trial","attempt","round","kind","intent","closed")}
    out.update(early=early,strict=bool(r["target"] and not early and on and on[0]==target),prompted=r["enter"]<r["end"],
      repeat=max(0,on.count(target)-1),wrongEvents=sum(k!=target for k in on),events=events,
      unknownReferenceFrames=int((r["s"]==0).sum()),humanWindows=[])
    for tag,s in (("verified",2),("weak",1)):
        mask=r["s"]==s;cm=np.zeros((6,7),int)
        np.add.at(cm,(r["y"][mask],decision[mask]),1);out[tag]=cm.tolist()
    return out


def centroids(r,net):
    # Simple metric baseline on fixed geometric features, with fold-only class centers.
    x=r["x"];m=np.isfinite(x)
    z=np.where(m,np.clip((x-net.mean)/net.scale,-5,5),0)
    ds=(((z[:,None,:]-net.centers)**2)*m[:,None,:]).sum(2)/np.maximum(m.sum(1,keepdims=True),1)
    logits=-6.*ds;prob=np.exp(logits-logits.max(1,keepdims=True))
    return prob/prob.sum(1,keepdims=True),np.sqrt(ds)/net.radii


def event_audit(r,t,obs,ev,refs):
    from wearer_quality import chunks
    row=dict(n=0,nWithFalseState=0,entries=0,observableSeconds=0.,wrongSeconds=0.,labeledSeconds=0.)
    for a in refs:
        if identity(a)!=r["id"] or a["expectedSeal"]!="NO_SEAL":continue
        lo,hi=[(a[k]-t["start"])*1000 for k in ("sessionStartSeconds","sessionEndSeconds")]
        if hi<=lo:continue
        row["n"]+=1;row["labeledSeconds"]+=(hi-lo)/1000
        spans=chunks(obs,ev,lo,hi,t["start"],False)
        wrong=sum(b-a for a,b,key in spans if key)
        row["wrongSeconds"]+=wrong/1000;row["nWithFalseState"]+=int(wrong>0)
        row["observableSeconds"]+=sum(b-a for a,b,key in spans if key is not None)/1000
        for e in ev:
            tm=e["milliseconds"]
            if e["key"] and lo<=tm<hi and any(a<=tm<b and key is not None for a,b,key in spans):row["entries"]+=1
    return row


def diagnostics(rows):
    coverage={}
    for who in ("P01","P02"):
        rr=[r for r in rows if r["person"]==who];counts={}
        for c,k in enumerate(CLASSES):
            vals=[]
            for s in (1,2):
                n=sum(int(((r["y"]==c)&(r["s"]==s)).sum()) for r in rr)
                items=sum(bool(((r["y"]==c)&(r["s"]==s)).any()) for r in rr)
                vals.append(dict(frames=n,attempts=items))
            counts[k]=dict(weak=vals[0],confirmed=vals[1])
        coverage[who]=dict(nFrames=sum(len(r["t"]) for r in rr),unknown=sum(int((r["s"]==0).sum()) for r in rr),
            classCounts=counts,retries=len(rr)-len({r["trial"] for r in rr}),
            medianFrameIntervalMs=float(np.median(np.concatenate([np.diff(r["t"]) for r in rr]))*1000),
            adjacentSameSupervised=sum(int(((r["s"][1:]>0)&(r["s"][:-1]>0)&(r["y"][1:]==r["y"][:-1])).sum()) for r in rr))
    # Memorization test: one independently reviewed frame per attempt/class; no weak labels.
    subset=[]
    for r in rows:
        for y in range(6):
            ix=np.flatnonzero((r["s"]==2)&(r["y"]==y)&r["p"][:,0])
            if len(ix):
                i=ix[len(ix)//2];subset.append((r["id"],y,transform(r,"compact")["x"][i]))
    x=np.stack([v[2] for v in subset]);mask=np.isfinite(x)
    m=np.nansum(x,0)/np.maximum(mask.sum(0),1)
    scale=np.sqrt(np.nansum((x-m)**2,0)/np.maximum(mask.sum(0),1)).clip(.22)
    z=np.concatenate([np.where(mask,np.clip((x-m)/scale,-5,5),0),mask],1).astype("f")
    torch.manual_seed(SEED);net=nn.Sequential(nn.Linear(106,24),nn.ReLU(),nn.Linear(24,6))
    yy=torch.tensor([v[1] for v in subset]);xx=torch.from_numpy(z)
    opt=torch.optim.Adam(net.parameters(),lr=.015)
    for _ in range(160):
        loss=nn.functional.cross_entropy(net(xx),yy);opt.zero_grad();loss.backward();opt.step()
    correct=int((net(xx).argmax(1)==yy).sum())
    if correct!=len(xx):raise RuntimeError("Tiny verified lookup failed")
    def geo(p,o):return transform(dict(x=geometry(p[None],[o])[0]),"compact")["x"]
    _,q,obs=ClockFilter().clean(frame(1))
    g=geo(q,obs)
    rotation=np.array([[0,0,1],[1,0,0],[0,1,0]],dtype="f")
    invariant=geo((q@rotation)*1.15+np.array([.1,-.04,.07],dtype="f"),obs)
    missing=q.copy();missing[1]=np.nan
    masked=geo(missing,[obs[0],(False,0,0)])
    swapped=geo(q[::-1],obs[::-1])
    geoerr=float(np.nanmax(abs(g-invariant)))
    assert geoerr<1e-5 and np.isnan(masked[:,SIDE:]).all() and np.allclose(masked[:,:SIDE],g[:,:SIDE],equal_nan=True)
    swap=float(np.nanmax(abs(g-swapped)));assert swap>.01
    return dict(supervision=coverage,tinyFit=dict(n=len(xx),correct=correct,attemptsAndClasses=[v[:2] for v in subset]),
                geometry=dict(rigidAndScaleMaxAbs=geoerr,swappedHandsMaxDifference=swap,
                    rightLossMasksRightAndPair=True,unchangedLeft=True))


def run():
    freeze.verify(PIN);rows=apply(load_data(),DEST);plan,_,_=inputs()
    refs=[a for a in slices(DEST) if a["evidenceLevel"]=="confirmed" and a["useForFineLoss"]]
    q=quality(plan)
    write("pipeline-audit.json",diagnostics(rows))
    locked=EV/"selection.lock.json"
    assert sha(locked)==freeze.RULE
    lk=json.loads(locked.read_bytes());rules={}
    for who in ("P01","P02"):
        path=EV/("dev-"+who+".results.jsonl")
        assert sha(path)==lk["decisionEvidence"][str(path)]
        for line in path.open(encoding="utf-8-sig"):
            v=json.loads(line)
            if v["variant"]==lk["selected"]:
                assert v["trial"] in {r["id"] for r in rows if r["person"]==who}
                rules[v["trial"]]=v["labTransitions"]
    assert len(rules)==len(rows)
    summaries={};trialRows=[];classRows=[];records={}
    def score(tag,tgroups,preds,pol,rule=False):
        details=[];negative=Counter()
        for r,item in zip(tgroups,preds):
            rid=r["id"];t=next(v for v in plan if v["id"]==rid)
            if rule:
                ev=item
                states=np.array([next((e["key"] for e in reversed(ev) if e["milliseconds"]<=round(tm*1000,1)),"") for tm in r["t"]])
                # Absence of an active rule seal has no explicit no-seal confidence.
                dec=np.array([CLASSES.index(k) if k else 6 for k in states],int)
                a=traced_events(r,ev,dec)
            else:
                p,d=item;st=stream(r,p,d,pol)
                ev=[e for v in st for e in v["events"]]
                dec=np.array([CLASSES.index(v["active"]) if v["active"] else (0 if v["reason"]=="no-seal" else 6) for v in st])
                a=traced_events(r,ev,dec)
            a.update(proxy(r,t,q[rid],ev))
            a["activeAtEnter"]=next((e["key"] for e in reversed(ev) if e["milliseconds"]<r["enter"]*1000),"")
            n=event_audit(r,t,q[rid],ev,refs);negative.update(n)
            for z in refs:
                if identity(z)!=rid or z["expectedSeal"] not in CLASSES[1:]:continue
                lo,hi=(z[k]-t["start"] for k in ("sessionStartSeconds","sessionEndSeconds"))
                sel=dec[(r["t"]>=lo)&(r["t"]<hi)]==CLASSES.index(z["expectedSeal"])
                a["humanWindows"].append(dict(target=z["expectedSeal"],any=bool(sel.any()),full=bool(len(sel) and sel.all()),first=bool(len(sel) and sel[0])))
            details.append(a)
            trialRows.append(dict(run=tag,id=rid,strict=a["strict"],wrong=a["wrongEvents"],repeat=a["repeat"],early=a["early"],
                verified=a["verified"],weak=a["weak"],verifiedNatural=n))
        out=aggregate(details);out["verifiedNatural"]=dict(negative);summaries[tag]=out
        for z in classes_report(details):
            if z["wearer"]==tgroups[0]["person"]:classRows.append(dict(run=tag,**z))
        return out
    for who in ("P01","P02"):
        rr=[r for r in rows if r["person"]==who]
        score("rules-"+who,rr,[rules[r["id"]] for r in rr],None,True)
        with np.load(OUT/"Iteration2"/("v1-"+who+".npz")) as z:
            score("v1-"+who,rr,[(z[r["id"]+"-p"],z[r["id"]+"-d"]) for r in rr],V1)
        for kind in KINDS:
            allr=[transform(r,kind) for r in rows]
            tr=[r for r in allr if r["person"]!=who];va=[r for r in allr if r["person"]==who]
            policy=json.loads((DEST/(kind+"-"+who+"-policy.json")).read_bytes())
            voters=[]
            for seed in SEEDS:
                tag=f"{kind}-{who}-{seed}"
                m=train(tr,kind,tag,seed)
                pred=predict(m,va)
                voters.append([(p,d) for _,p,d in pred])
                if seed==SEED:
                    frozen=json.loads((DEST/(kind+"-"+who+"-fold.json")).read_bytes())
                    assert m["layers"]==frozen["layers"]
                val=score(tag,va,[(p,d) for _,p,d in pred],policy)
                fitted=[measure(*v,policy) for v in predict(m,tr)]
                ins=summarize(fitted)
                val["inSample"]=dict(verified=ins["verified"],weak=ins["weak"],strict=ins["strict"],n=ins["standardFirst"])
                if seed==SEED and kind=="causal":
                    for name,key,new in (("tight-support","radiusFactor",1.25),("long-exit","exitS",.15)):
                        score(name+"-"+who,va,[(p,d) for _,p,d in pred],dict(policy,**{key:new}))
                    proto=Network(m)
                    score("prototype-"+who,va,[centroids(r,proto) for r in va],policy)
                    linear=train(tr,kind,"causal-linear-"+who,seed,width=0)
                    score("linear-"+who,va,[(p,d) for _,p,d in predict(linear,va)],policy)
            if kind=="causal":
                linpolicy=json.loads((DEST/("causal-linear-"+who+"-policy.json")).read_bytes())
                for seed in SEEDS:
                    tag=f"causal-linear-{who}-{seed}"
                    head=train(tr,"causal-linear",tag,seed,width=0)
                    lin=score(tag,va,[(p,d) for _,p,d in predict(head,va)],linpolicy)
                    ins=summarize([measure(*v,linpolicy) for v in predict(head,tr)])
                    lin["inSample"]=dict(verified=ins["verified"],weak=ins["weak"],strict=ins["strict"],n=ins["standardFirst"])
                averaged=[(np.mean([v[0] for v in batch],axis=0),np.mean([v[1] for v in batch],axis=0)) for batch in zip(*voters)]
                score("seed-average-"+who,va,averaged,policy)
    write("seed-study.json",summaries);write("seed-training-log.json",LOG);write("seed-attempts.json",trialRows)
    with (DEST/"seed-person-class.csv").open("w",encoding="utf-8-sig",newline="") as f:
        w=csv.DictWriter(f,fieldnames=classRows[0]);w.writeheader();w.writerows(classRows)
    print("passed tiny-fit, geometry and masking checks;",len(summaries),"separate fold runs",flush=True)

if __name__=="__main__":
    from experiment import require_unfrozen
    require_unfrozen()
    run()
