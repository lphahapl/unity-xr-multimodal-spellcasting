"""One paired evaluation of the prespecified release correction, on the same physical trials."""
from collections import Counter
import numpy as np
from diagnose import (CLASSES, KIND, DEST, OUT, RESULT, verify, load_data, inputs, read, save, sha,
                      rawframes, ClockFilter, slices)
from gate import ContactExit, joint_gap
from runtime import Tracker
from prepare_dev import identity
from evaluate import aggregate, quality, proxy
from robust import event_audit, traced_events
from release import inspect
from visual import apply

METHODS=("frozen","zero-wait","contact-exit")
def smoke():
    c=1
    prob=np.eye(6)[c];dist=np.zeros(6)
    def play(gaps,missing=False):
        s=ContactExit(dict(enterP=.68,exitP=.49,margin=.2,radiusFactor=2.,enterS=.12,exitS=.1))
        edges=[]
        for i,g in enumerate(gaps):
            t=i*.025
            ok=not(missing and g is None)
            obs=[(ok,i,t)]*2
            v=s.step(t,obs,np.array([ok,ok]),prob,dist,g)
            edges.extend(v["events"])
        return s,edges
    s,edges=play([.2]*12+[1.2]*12+[.3]*12)
    assert [e["key"] for e in edges]==[CLASSES[c],"",CLASSES[c]] and s.forced_count==s.restorations==1
    s,missing=play([.2]*12+[None]*12,True)
    assert s.forced_count==0 and [e["key"] for e in missing]==[CLASSES[c],""]
    s,_=play([.2]*12+[1.2,None,1.2,None])
    assert s.forced_count==0
    s,_=play([.2]*12+[1.2]*2+[None]*12,True)
    assert c in s.latched and s.restorations==0
    s=ContactExit({})
    s.evidence(1.2,[(True,0,0.)]*2);s.evidence(1.2,[(True,0,0.)]*2)
    assert s.far_count==1
    return dict(contactCycle=edges,missingHandInheritedQualityLoss=missing,missingMotionExits=0,repeatObsDoNotAdvance=True)

def summarize(method,records):
    details=[r["score"] for r in records]
    base=aggregate(details)
    natural=Counter()
    for row in records:natural.update(row["natural"])
    return {k:base[k] for k in ("strict","fullHold","wrongEvents","repeats","negativeFirstWindowActiveOrEntry",
            "negativeFullAttemptWithEntry","humanPositiveWindows","losses150")} | dict(
            verifiedNatural=dict(natural),geometricExitEvents=sum(r["forced"] for r in records))

def go():
    verify()
    checks=smoke()
    refs=[a for a in slices(DEST) if a["evidenceLevel"]=="confirmed" and a["useForFineLoss"]]
    rows=apply(load_data(),DEST)
    plan,_,_=inputs();q=quality(plan)
    by_id={p["id"]:p for p in plan}
    hashes=read(OUT/"development-inputs.json")["raw"]
    archived={r["id"]:r for r in read(DEST/"same-window-attempts.json")[KIND]}
    reviewed=read(DEST/"release-review.json")["edges"]
    records={m:[] for m in METHODS}
    for who in ("P01","P02"):
        policy=read(DEST/(KIND+"-"+who+"-policy.json"))
        with np.load(DEST/(KIND+"-"+who+".npz")) as predictions:
            for r in (r for r in rows if r["person"]==who):
                rid=r["id"];t=by_id[rid]
                probs,ds=predictions[rid+"-p"],predictions[rid+"-d"]
                clock=ClockFilter();gaps=[]
                for idx,frame in enumerate(rawframes(t,hashes)):
                    tm,pp,obs=clock.clean(frame)
                    assert abs(tm-r["t"][idx])<1e-7
                    gaps.append(joint_gap(pp,obs))
                assert len(gaps)==len(probs)
                for method in METHODS:
                    tracker=ContactExit(policy) if method=="contact-exit" else Tracker(
                        dict(policy,exitS=0.) if method=="zero-wait" else policy)
                    edges=[];dec=[];forcedAt=[]
                    for tm,o,present,prob,distance,gap in zip(r["t"],r["o"],r["p"],probs,ds,gaps):
                        args=(float(tm),o,present,prob,distance)
                        if method=="contact-exit":
                            prev=tracker.forced_count
                            v=tracker.step(*args,gap)
                            if tracker.forced_count>prev:forcedAt.append(v["milliseconds"])
                        else:v=tracker.update(*args)
                        edges.extend(v["events"])
                        dec.append(CLASSES.index(v["active"]) if v["active"] else (0 if v["reason"]=="no-seal" else 6))
                    if method=="frozen":assert edges==archived[rid]["events"]
                    dec=np.array(dec,dtype=int)
                    score=traced_events(r,edges,dec);score.update(proxy(r,t,q[rid],edges))
                    score["activeAtEnter"]=next((e["key"] for e in reversed(edges) if e["milliseconds"]<r["enter"]*1000),"")
                    for a in refs:
                        if identity(a)!=rid or a["expectedSeal"] not in CLASSES[1:]:continue
                        sel=(r["t"]>=a["sessionStartSeconds"]-t["start"])&(r["t"]<a["sessionEndSeconds"]-t["start"])
                        ok=(dec[sel]==CLASSES.index(a["expectedSeal"]))
                        score["humanWindows"].append(dict(id=a["id"],target=a["expectedSeal"],any=bool(ok.any()),
                                                          full=bool(len(ok) and ok.all()),first=bool(len(ok) and ok[0])))
                    natural=event_audit(r,t,q[rid],edges,refs)
                    records[method].append(dict(id=rid,person=who,score=score,natural=natural,forced=len(forcedAt),forcedAt=forcedAt))
    summary={m:{who:summarize(m,[r for r in records[m] if r["person"]==who]) for who in ("P01","P02")} |
                {"all":summarize(m,records[m])} for m in METHODS}
    expected=read(DEST/"same-window.json")[KIND]
    for k,v in summary["frozen"]["all"].items():
        if k in expected["all"]:assert v==expected["all"][k]
    releases=[]
    for a in reviewed:
        rid=a["physicalAttempt"];vals={}
        for method in METHODS:
            r=next(r for r in records[method] if r["id"]==rid)
            x=inspect(a,r["score"]["events"],q[rid])
            if method=="frozen":assert x==a["methods"][KIND]
            vals[method]=x
        releases.append(dict(id=rid,trial=a["trial"],target=a["target"],priorFine=a["formEvidenceIds"],methods=vals))
    eligible=[r for r in releases if r["priorFine"] and r["methods"]["frozen"].get("observablePostMs",0)>=149.95]
    def rescued(row,method):
        x=row["methods"][method]
        return bool(x["activeAtLastBound"]==row["target"] and x["postTargetMs"]<149.95 and
                    not any(key==row["target"] for _,_,key in x["observablePostSpans"][1:]))
    release_summary={m:dict(eligible=len(eligible),carry150=sum(v["methods"][m]["continuousCarry150"] for v in eligible),
                            preBoundActive=sum(v["methods"][m]["activeAtLastBound"]==v["target"] for v in eligible),
                            rescued=sum(rescued(v,m) and v["methods"]["frozen"]["continuousCarry150"] for v in eligible))
                     for m in METHODS}
    blockers=[]
    if release_summary["contact-exit"]["rescued"]<2:blockers.append("rescued fewer than two verified release windows")
    for who in ("P01","P02"):
        base=summary["frozen"][who];new=summary["contact-exit"][who]
        for key in ("strict","fullHold"):
            if new[key]<base[key]:blockers.append(who+" decreased "+key)
        for key in ("repeats","wrongEvents","negativeFirstWindowActiveOrEntry"):
            if new[key]>base[key]:blockers.append(who+" increased "+key)
        if new["verifiedNatural"]["wrongSeconds"]>base["verifiedNatural"]["wrongSeconds"]+1e-6:
            blockers.append(who+" increased observable verified negative wrong seconds")
        prior_full={h["id"] for r in records["frozen"] if r["person"]==who for h in r["score"]["humanWindows"] if h["full"]}
        current_full={h["id"] for r in records["contact-exit"] if r["person"]==who for h in r["score"]["humanWindows"] if h["full"]}
        if prior_full-current_full:blockers.append(who+" lost a previously fully correct human window")
    save("comparison.json",dict(protocolSha=sha(__import__("diagnose").SRC/"protocol.json"),release=release_summary,
             outcomes=summary,blockers=blockers,eligibleForSeparateSubmission=not blockers,smoke=checks))
    save("release-cases.json",releases)
    save("attempts.json",records)
    print(release_summary,blockers)
    for k in METHODS:print(k,summary[k]["all"])

if __name__=="__main__":
    go()

