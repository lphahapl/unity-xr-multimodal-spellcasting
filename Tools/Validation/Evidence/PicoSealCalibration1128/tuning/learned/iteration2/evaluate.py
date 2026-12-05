"""Evaluate saved outer-fold predictions under one set of clocks, labels and denominators."""
import csv
import json
import sys
import hashlib
from collections import Counter,defaultdict
from pathlib import Path
import numpy as np
from experiment import DEST,OUT,CLASSES,load_data,inputs,summarize,measure,write,freeze
from cases import stream
from prepare_dev import identity, save, sha
from visual import apply,slices
sys.path.append(str(Path(__file__).resolve().parents[2]))
from wearer_quality import chunks,summarize_hold
from occlusion import samples

BASE=OUT/"Iteration2"


def quality(plans):
    f=BASE/"development-quality.json"
    if f.exists():return json.loads(f.read_bytes())
    hashes=json.loads((OUT/"development-inputs.json").read_bytes())["raw"]
    all_rows={}
    for t in plans:
        p=Path(t["file"]);raw=p.read_bytes()
        if hashlib.sha256(raw).hexdigest()!=hashes[p.relative_to(freeze.REPO).as_posix()]:raise RuntimeError("Capture hash")
        data=(json.loads(v) for v in raw.splitlines() if v.strip())
        all_rows[t["id"]]=[a[:7] for a in samples((v for v in data if t["start"]<=v["time"]<t["end"]),t["start"])]
    save(f,all_rows)
    return all_rows


def proxy(r,t,obs,events):
    name=CLASSES[r["target"]];orig=t["start"];left=r["target"]==3
    def span(a,b):
        return chunks(obs,events,a,b,orig,left)
    def at(a):
        pieces=span(a-.001,a)
        return pieces[-1][2] if pieces else None
    hold=r["hold"]*1000+300;end=min(r["cover"]*1000,hold+1800)
    hs=summarize_hold(span(hold,end),name,at(hold)==name)
    length=max(0.,end-hold)
    hs["fullyTarget"]=bool(length>=1799.95 and hs["establishedAtStart"] and hs["targetMs"]>=1799.95)
    cue=r["exit"]*1000
    state=at(cue)
    released=None
    if state==name:
        for lo,hi,k in span(cue,r["end"]*1000):
            if k is None:break
            if k!=name and hi-lo>=149.95:
                released=lo-cue;break
    return dict(fullHold=hs["fullyTarget"],holdTargetMs=hs["targetMs"],holdUnknownMs=hs["unknownMs"],
                losses150=hs["losses150"],exitActive=state==name,exitUnknown=state is None,
                cueReleaseDelayMs=round(released,3) if released is not None else None)


def first(rows):
    ids={}
    for r in rows:
        k=(r["person"],r["trial"])
        if k not in ids or (r["prompted"] and not ids[k]["prompted"]):ids[k]=r
    return list(ids.values())


def aggregate(rr):
    base=summarize(rr)
    pos=[r for r in first(rr) if r["kind"]=="standard" and r["intent"] in CLASSES[1:]]
    for key in ("fullHold","holdTargetMs","holdUnknownMs","losses150","exitActive","exitUnknown"):
        base[key]=round(sum(r[key] for r in pos),3)
    delay=[r["cueReleaseDelayMs"] for r in pos if r["cueReleaseDelayMs"] is not None]
    base.update(release150Observed=len(delay),cueReleaseDelayMedianMs=float(np.median(delay)) if delay else None)
    neg=[r for r in rr if r["intent"] not in CLASSES[1:]]
    base.update(negativePhysical=len(neg),negativeFullAttemptWithEntry=sum(any(e["key"] for e in r["events"]) for r in neg),
                negativeFirstWindowActiveOrEntry=sum(bool(r["wrongEvents"] or r["activeAtEnter"]) for r in first(neg)))
    refs=[x for r in rr for x in r["humanWindows"] if x["target"] not in ("NO_SEAL",None)]
    base["humanPositiveWindows"]=dict(n=len(refs),any=sum(v["any"] for v in refs),full=sum(v["full"] for v in refs),
                                      activeAtFirstSample=sum(v["first"] for v in refs))
    return base


def classes_report(rr):
    records=[]
    for who in ("P01","P02"):
        rows=[r for r in rr if r["person"]==who]
        if not rows:continue
        for level in ("verified","weak"):
            m=np.sum([r[level] for r in rows],axis=0)
            for k,name in enumerate(CLASSES):
                tp=int(m[k,k]);actual=int(m[k].sum());pred=int(m[:,k].sum())
                tn=int(m.sum())-actual-pred+tp
                cases=[r for r in rows if r["intent"]==name and r["kind"]=="standard"]
                firsts=first(cases)
                refs=[w for r in rows for w in r["humanWindows"] if w["target"]==name]
                records.append(dict(wearer=who,source=level,cls=name,trueFrames=actual,predictedFrames=pred,
                    actualPhysicalWithSupport=sum(bool(sum(r[level][k])) for r in rows),
                    tp=tp,precision=tp/pred if pred else None,recall=tp/actual if actual else None,
                    oneVsRestAccuracy=(tp+tn)/int(m.sum()) if m.sum() and actual else None,
                    trueRow=m[k].tolist(),strict=[sum(r["strict"] for r in firsts),len(firsts)],
                    fullyHeld=[sum(r["fullHold"] for r in firsts),len(firsts)],repeats=sum(r["repeat"] for r in firsts),
                    humanVisibleAny=[sum(v["any"] for v in refs),len(refs)]))
    return records


def evaluate():
    plan,human,_=inputs();rows=load_data()
    if DEST!=BASE:
        apply(rows,DEST);annotations=slices(DEST)
        refs=[a for a in annotations if a["evidenceLevel"]=="confirmed" and a["useForFineLoss"] and a["expectedSeal"] in CLASSES]
    else:
        refs=[a for a in human["annotations"] if a["extent"]=="reviewed_window" and a["expectedSeal"] in CLASSES]
    quality_rows=quality(plan)
    picks=json.loads((DEST/"capacity-decision.json").read_bytes())["outerChoices"]
    reports={};per_method={};classrows=[];cache={}
    for method in ("v1","compact","causal","causal-linear","nested"):
        detail=[]
        for r,t in zip(rows,plan):
            who=r["person"]
            kind=picks[who][0] if method=="nested" else method
            if (kind,who) not in cache:
                base=BASE if kind=="v1" else DEST
                with np.load(base/(kind+"-"+who+".npz")) as z: values=dict(z)
                policy=json.loads((base/(kind+"-"+who+"-policy.json")).read_bytes())
                cache[kind,who]=(values,policy)
            values,policy=cache[kind,who]
            rid=r["id"];ps,ds=values[rid+"-p"],values[rid+"-d"]
            out=measure(r,ps,ds,policy)
            events=out["events"]
            out.update(proxy(r,t,quality_rows[rid],events))
            out["activeAtEnter"]=next((e["key"] for e in reversed(events) if e["milliseconds"]<r["enter"]*1000),"")
            states=np.array([next((e["key"] for e in reversed(events) if e["milliseconds"]<=round(tm*1000,1)),"") for tm in r["t"]])
            windows=[]
            for a in refs:
                if identity(a)!=rid:continue
                lo,hi=(a[k]-t["start"] for k in ("sessionStartSeconds","sessionEndSeconds"))
                sel=(r["t"]>=lo)&(r["t"]<hi)
                correct=(states[sel]==a["expectedSeal"]) if a["expectedSeal"]!="NO_SEAL" else None
                if correct is None:
                    neg_valid=sel&(r["s"]==2)&(r["y"]==0)
                    correct=(states[neg_valid]=="") # absence of active seal here, not a confirmed no-seal decision
                windows.append(dict(id=a["id"],target=a["expectedSeal"],lo=lo,hi=hi,frames=int(sel.sum()),
                                    first=bool(len(correct) and correct[0]),any=bool(correct.any()),full=bool(len(correct) and correct.all())))
            out["humanWindows"]=windows;detail.append(out)
        per_method[method]=detail
        reports[method]=dict(all=aggregate(detail),byPerson={w:aggregate([r for r in detail if r["person"]==w]) for w in ("P01","P02")})
        for a in classes_report(detail):classrows.append(dict(method=method,**a))
    write("same-window.json",reports);write("same-window-attempts.json",per_method)
    with (DEST/"person-class.csv").open("w",encoding="utf-8-sig",newline="") as f:
        w=csv.DictWriter(f,fieldnames=classrows[0]);w.writeheader();w.writerows(classrows)
    for m,v in reports.items():
        s=v["all"];print(m,{k:s[k] for k in ("strict","fullHold","wrongEvents","repeats","negWrong","negativeFullAttemptWithEntry","exitActive","release150Observed","cueReleaseDelayMedianMs","humanPositiveWindows")})

if __name__=="__main__":
    from experiment import require_unfrozen
    require_unfrozen()
    evaluate()
