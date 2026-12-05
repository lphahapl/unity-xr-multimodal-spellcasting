"""Isolate the supervision change using the original v1 architecture and fixed v1 policy."""
import time
from experiment import DEST,V1,SEED,fit,predict,measure,load_data,inputs,summarize,sha,write
from robust import event_audit
from evaluate import quality
from visual import apply,slices
from collections import Counter

def run():
    rows=apply(load_data(),DEST)
    plan,_,_=inputs();by_id={t["id"]:t for t in plan};q=quality(plan)
    refs=[a for a in slices(DEST) if a["evidenceLevel"]=="confirmed" and a["useForFineLoss"]]
    results={}
    for who in ("P01","P02"):
        tr=[r for r in rows if r["person"]!=who];test=[r for r in rows if r["person"]==who]
        start=time.perf_counter();model,_=fit(tr,32);duration=time.perf_counter()-start
        details=[measure(*v,V1) for v in predict(model,test)]
        neg=Counter()
        for r,v in zip(test,details):
            neg.update(event_audit(r,by_id[r["id"]],q[r["id"]],v["events"],refs))
        results[who]=dict(summary=summarize(details),verifiedNatural=neg,
                         fitSeconds=duration,perAttempt=details,seed=SEED,trainIds=[r["id"] for r in tr])
    write("same-label-v1-refit.json",results)
if __name__=="__main__":
    from experiment import require_unfrozen
    require_unfrozen()
    run()
