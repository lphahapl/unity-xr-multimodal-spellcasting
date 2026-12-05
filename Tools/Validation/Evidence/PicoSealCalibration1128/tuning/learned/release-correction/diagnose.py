"""Decompose video-aligned release failures using signed, development-only data."""
import json
import os
import sys
from pathlib import Path
import numpy as np

SRC = Path(__file__).resolve().parent
sys.path.insert(0, str(SRC.parent / "iteration2"))
os.environ["PICO_LEARNED_VISUAL"] = "visual-bd1c36d239b7"
os.environ.pop("PICO_LEARNED_REPLAY", None)
from experiment import DEST, OUT, load_data, inputs, sha, freeze, PIN
from candidate import compact, CLASSES, Network
from cases import stream
from runtime import ClockFilter
from prepare_dev import anonymous
from visual import slices

RESULT = OUT / "ReleaseCorrection"
LOCK = "b063420a6ad1a6a69a67e5b44eb0c8632cbd973518887284376a25b20efe0fc7"
KIND = "causal-linear"

def read(path):
    return json.loads(path.read_bytes())

def save(name, value):
    (RESULT/name).write_text(json.dumps(value, indent=2, sort_keys=True, ensure_ascii=False, allow_nan=False)+"\n",encoding="utf8")

def verify():
    lock = DEST / "submission.json"
    assert sha(lock) == LOCK
    for f in read(lock)["artifacts"]:
        assert sha(freeze.REPO / f["path"]) == f["sha256"]
    freeze.verify(PIN)

def rawframes(t, hashes):
    path = Path(t["file"])
    assert sha(path) == hashes[path.relative_to(freeze.REPO).as_posix()]
    with path.open("rb") as f:
        for line in f:
            if line.strip():
                v=json.loads(line)
                if t["start"]<=v["time"]<t["end"]:
                    yield anonymous(v,t["start"])

def measurements(p,obs):
    if not all(o[0] for o in obs) or abs(obs[0][2]-obs[1][2])>.060 or not np.isfinite(p).all():
        return [np.nan]*3
    scale = np.linalg.norm(p[:,7]-p[:,22],axis=1)
    if not np.all((scale>.015)&(scale<.18)):
        return [np.nan]*3
    pair=np.linalg.norm(p[0,:,None]-p[1,None,:],axis=-1)/scale.mean()
    return [float(pair.min()),float(pair[1,1]),float(pair[10,10])]

def stats(values):
    values=np.asarray(values)
    values=values[np.isfinite(values)]
    return [round(float(v),4) for v in np.percentile(values,[0,50,100])] if len(values) else []

def run():
    verify()
    plan,_,_=inputs()
    trials={v["id"]:v for v in plan}
    dataset={r["id"]:r for r in load_data()}
    truth={a["id"]:a for a in slices(DEST)}
    reference=read(DEST/"release-review.json")["edges"]
    model=read(DEST/(KIND+"-P01-fold.json"))
    network=Network(model)
    hashes=read(OUT/"development-inputs.json")["raw"]
    report=[]
    with np.load(DEST/(KIND+"-P01.npz")) as cached:
        for a in reference:
            if not a["formEvidenceIds"] or a["methods"][KIND]["status"]!="scored":
                continue
            rid=a["physicalAttempt"]
            t=trials[rid];r=dataset[rid]
            idx=CLASSES.index(a["target"])
            raw=list(rawframes(t,hashes))
            clock=ClockFilter()
            measures=[]
            for ii,frame in enumerate(raw):
                tm,p,obs=clock.clean(frame)
                assert abs(tm-r["t"][ii])<1e-7
                measures.append(measurements(p,obs))
            assert len(measures)==len(r["t"])
            measures=np.array(measures)
            joint=compact(r["x"])
            instantaneous,_=network.predict(joint)
            ps,ds=cached[rid+"-p"],cached[rid+"-d"]
            state=stream(r,ps,ds,model["policy"])
            no_wait=stream(r,ps,ds,dict(model["policy"],exitS=0.))
            stamp=r["t"]+t["start"]
            fine=truth[a["formEvidenceIds"][0]]
            held=(stamp>=fine["sessionStartSeconds"])&(stamp<fine["sessionEndSeconds"])
            post=(stamp>=a["postWindow"][0])&(stamp<a["postWindow"][1])
            assert held.any() and post.any()
            # Descriptive, never used as an inference feature: nearest confirmed hold
            # with the same person, attempt, unfiltered geometry and common finite channels.
            def nearest(x):
                diff=joint[held]-x
                n=np.isfinite(diff).sum(axis=1)
                rms=np.sqrt(np.nansum(diff*diff,axis=1)/np.maximum(n,1))
                good=rms[n>=45]
                return float(np.min(good)) if len(good) else np.nan
            inds=np.flatnonzero(post)
            report.append(dict(id=rid,trial=a["trial"],target=a["target"],stableId=fine["id"],
                releaseWindow=a["postWindow"],eligible150=a["methods"][KIND]["observablePostMs"]>=149.95,
                heldCount=int(held.sum()),postCount=len(inds),completeRawHands=int(np.isfinite(measures[post]).all(1).sum()),
                jointGeometryNames=["minimum cross-hand joint distance", "wrist distance","index-tip distance"],
                rawPalmWidthsHold=[stats(x) for x in measures[held].T],rawPalmWidthsPost=[stats(x) for x in measures[post].T],
                rawPostNearestStableRms=stats([nearest(joint[i]) for i in inds]),
                rawHeadTopIsOld=int((instantaneous[post].argmax(1)==idx).sum()),rawHeadOldProb=stats(instantaneous[post,idx]),
                causalTopIsOld=int((ps[post].argmax(1)==idx).sum()),causalOldProb=stats(ps[post,idx]),
                candidatePassOld=sum(state[i]["candidate"]==a["target"] for i in inds),
                activeOld=sum(state[i]["active"]==a["target"] for i in inds),
                zeroExitActiveOld=sum(no_wait[i]["active"]==a["target"] for i in inds)))
    save("diagnosis.json",report)
    for v in report:
        print(v["trial"],v["target"],v["postCount"],v["rawPalmWidthsHold"],v["rawPalmWidthsPost"],v["rawPostNearestStableRms"],
            v["rawHeadTopIsOld"],v["candidatePassOld"],v["zeroExitActiveOld"])

if __name__=="__main__":
    run()

