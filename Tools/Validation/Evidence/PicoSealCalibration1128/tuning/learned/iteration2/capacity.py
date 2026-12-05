"""Pre-release capacity correction: allow a linear head to compete on exactly the same inner folds."""
import json
from experiment import *
from visual import apply

def study():
    rows=apply(load_data(),DEST)
    current=json.loads((DEST/"selected.json").read_bytes())
    inner=[];byfold=[];outer={}
    for who in ("P01","P02"):
        rr=[transform(r,"causal") for r in rows];tr=[r for r in rr if r["person"]!=who];va=[r for r in rr if r["person"]==who]
        folded=[]
        for k in (1,2):
            m=train([r for r in tr if r["round"]!=k],"causal-linear",f"capacity/{who}/inner{k}",width=0)
            folded.extend(predict(m,[r for r in tr if r["round"]==k]))
        scores=[]
        for i,pol in enumerate(POLICIES):
            vals=[measure_inner(*v,pol) for v in folded];g=grade(vals)
            inner.append((who,i,vals));scores.append(g)
            byfold.append(dict(test=who,kind="causal-linear",index=i,rank=g))
        ix=min(range(len(scores)),key=lambda i:scores[i])
        m=train(tr,"causal-linear",f"capacity/{who}/outer",width=0)
        m["policy"]=POLICIES[ix]
        outer[who]=predict(m,va)
        write("causal-linear-"+who+"-fold.json",m)
        auditpred("causal-linear-"+who,outer[who],POLICIES[ix])
    grid=current["innerGrid"].copy()
    for i in range(len(POLICIES)):
        vals=[a for who,k,rr in inner if i==k for a in rr]
        grid.append(dict(kind="causal-linear",index=i,rank=grade(vals),summary=summarize(vals)))
    best=min(grid,key=lambda v:tuple(v["rank"]))
    foldpicks={}
    for who in ("P01","P02"):
        valid=[v for v in byfold+current["perOuterInner"] if v["test"]==who]
        v=min(valid,key=lambda z:tuple(z["rank"]));foldpicks[who]=[v["kind"],v["index"]]
    if best["kind"]=="causal-linear":
        m=train([transform(r,"causal") for r in rows],"causal-linear","capacity/full",width=0)
    else:
        assert best["kind"]==current["finalKind"]
        m=json.loads((DEST/"model.json").read_bytes())
    m["policy"]=POLICIES[best["index"]]
    write("qa-model.json",m)
    write("capacity-decision.json",dict(finalKind=best["kind"],finalPolicyIndex=best["index"],outerChoices=foldpicks,
                                         perOuterInner=current["perOuterInner"]+byfold,innerGrid=grid))
    write("capacity-log.json",LOG)
    print("QA capacity selection",best["kind"],best["index"],foldpicks)
if __name__=="__main__":
    from experiment import require_unfrozen
    require_unfrozen()
    study()
