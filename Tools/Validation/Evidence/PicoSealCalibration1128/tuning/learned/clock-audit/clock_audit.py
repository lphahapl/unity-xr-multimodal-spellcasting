"""Shift only the published development review clocks, never the recognizer or its state."""
import json
import sys
from pathlib import Path
import numpy as np

HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/"release-correction"))
from diagnose import DEST, OUT, RESULT, LOCK, KIND, verify, read, sha, freeze, inputs, load_data, CLASSES, Network, compact
from evaluate import quality
from release import inspect
from cases import stream
from visual import slices
from prepare_dev import EV

AUDIT=OUT/"ClockAudit"
RECEIPT="1f2a4d7e7d3323fdb59ca8abc984498c7a3e979c7e84a86995cf47fce7c643c7"
OFFSETS=(-.3,0.,.3)
METHODS=("frozen","contact-exit","zero-wait")

def run():
    verify()
    original=RESULT/"evidence-receipt.json"
    assert sha(original)==RECEIPT
    for name,digest in read(original)["hashes"].items():
        assert sha(freeze.REPO/name)==digest
    plan,old,_=inputs()
    mapping=old["clocks"]["P01"]
    def phone_to_joint(phone):
        head=(phone-mapping["phonePtsPlusSeconds"])/mapping["phonePtsEqualsHeadsetPtsTimes"]
        return (head-mapping["headsetPtsPlusSeconds"])/mapping["headsetPtsEqualsLogTimes"]
    source=freeze.REPO/"Tools/Validation/Evidence/PicoSealCalibration1128/tuning/p01-video-transitions/attempts.json"
    brackets=read(source)
    refs={a["id"]:a for a in slices(DEST)}
    cases=[a for a in read(DEST/"release-review.json")["edges"] if a["formEvidenceIds"] and a["methods"][KIND]["status"]=="scored"]
    assert len(cases)==10 and len({r["physicalAttempt"] for r in cases})==10
    data={r["id"]:r for r in load_data() if r["person"]=="P01"}
    models=read(RESULT/"attempts.json")
    methods={k:{r["id"]:r for r in models[k]} for k in METHODS}
    obs=quality(plan)
    model=read(DEST/(KIND+"-P01-fold.json"))
    head=Network(model)
    rows=[]
    with np.load(DEST/(KIND+"-P01.npz")) as cache:
        for case in cases:
            rid=case["physicalAttempt"]
            r=data[rid]
            session,trial,attempt=rid.rsplit(".",2)
            assert session==mapping["session"] and attempt=="1" and r["round"] in (1,2)
            sh=refs[case["releaseWindow"]]
            review=next(b for b in brackets["attempts"] if b["sessionId"]==session and b["trial"]==int(trial) and b["attempt"]==1)
            mapped_pairs=[(review["observedRelease"]["phoneSeconds"],case["releaseBracket"]),
                          (sh["phoneSeconds"],case["postWindow"])]
            maxerr=max(abs(phone_to_joint(pts)-tm) for p,s in mapped_pairs for pts,tm in zip(p,s))
            assert maxerr<1.1e-6 and sh["sourceSha256"]==brackets["sourceSha256"]
            start,stop=case["attemptClock"]
            stamps=r["t"]+start
            target=CLASSES.index(case["target"])
            pp,dd=cache[rid+"-p"],cache[rid+"-d"]
            reference=stream(r,pp,dd,model["policy"])
            direct,_=head.predict(compact(r["x"]))
            values={}
            for offset in OFFSETS:
                lo,hi=[v+offset for v in case["releaseBracket"]]
                a,b=[v+offset for v in case["postWindow"]]
                inds=np.flatnonzero((stamps>=a)&(stamps<b))
                shifted=dict(case,releaseBracket=[lo,hi],postWindow=[a,b],rawJointCoverage={"count":len(inds)})
                scored={k:inspect(shifted,methods[k][rid]["score"]["events"],obs[rid]) for k in METHODS}
                if offset==0:
                    assert scored["frozen"]==case["methods"][KIND]
                forced=methods["contact-exit"][rid]["forcedAt"]
                offset_ms=int(round(offset*1000))
                values[str(offset_ms)]=dict(postJointClock=[a,b],insidePhysicalAttempt=bool(start<=lo<=hi<=a<=b<=stop),
                    postFrames=len(inds),directTopOld=int((direct[inds].argmax(axis=1)==target).sum()),
                    causalTopOld=int((pp[inds].argmax(axis=1)==target).sum()),
                    candidateOld=sum(reference[i]["candidate"]==case["target"] for i in inds),
                    releaseBracket=[lo,hi],postSampledActiveOld=sum(reference[i]["active"]==case["target"] for i in inds),
                    nextGeometricExitMinusFirstAbsentMs=next((round(e-(hi-start)*1000,3) for e in forced if e>=(hi-start)*1000),None),
                    methods=scored)
            rows.append(dict(id=rid,target=case["target"],round=r["round"],trial=int(trial),
                sourceFormIds=case["formEvidenceIds"],sourcePostId=case["releaseWindow"],postScope=case["postScope"],
                phoneRelease=review["observedRelease"]["phoneSeconds"],phonePost=sh["phoneSeconds"],
                nominalRelease=case["releaseBracket"],nominalPost=case["postWindow"],mappedMaxErrorUs=round(maxerr*1e6,4),
                nominal150=case["methods"][KIND]["observablePostMs"]>=149.95,shifts=values))
    summary={}
    for ms in (-300,0,300):
        v=[r["shifts"][str(ms)] for r in rows]
        complete=[r for r in v if r["insidePhysicalAttempt"]]
        eligible=[r for r in rows if r["nominal150"] and r["shifts"][str(ms)]["insidePhysicalAttempt"]
                  and r["shifts"][str(ms)]["methods"]["frozen"].get("observablePostMs",0)>=149.95]
        summary[str(ms)]=dict(nominal10FullWindows=len(complete),frameCounts={k:sum(r[k] for r in complete)
                for k in ("postFrames","directTopOld","causalTopOld","candidateOld","postSampledActiveOld")},
                fixedCohortEligibleTrials=[r["trial"] for r in eligible],methods={})
        for k in METHODS:
            held=[(r,r["shifts"][str(ms)]["methods"][k]) for r in eligible]
            summary[str(ms)]["methods"][k]=dict(carry150Trials=[r["trial"] for r,m in held if m["continuousCarry150"]],
                activeAtLastHeld=[r["trial"] for r,m in held if m["activeAtLastBound"]==r["target"]],
                anyPostTarget=[r["trial"] for r,m in held if m["postTargetMs"]>0])
    output=dict(parentSubmission=LOCK,correctionReceipt=RECEIPT,inputClock=mapping,
        sourceCamera=dict(session=mapping["session"],file=brackets["source"],sha256=brackets["sourceSha256"],
                          scope="Only existing signed development annotations, not the video itself, were used."),
        offsetMeaning="positive moves the entire label bracket and post window later on the original joint session clock",
        unchanged="Full unshifted events and weights; no refit, score threshold search, frame relabeling or correction of clocks.",
        summary=summary,windows=rows)
    (AUDIT/"sensitivity.json").write_text(json.dumps(output,ensure_ascii=False,sort_keys=True,indent=2)+"\n",encoding="utf8")
    print(json.dumps(summary,ensure_ascii=False));print("window verification us",max(r["mappedMaxErrorUs"] for r in rows))
    for r in rows:print(r["trial"],r["round"],r["target"],r["phonePost"],r["nominalPost"],r["shifts"]["300"]["methods"]["frozen"]["observablePostMs"])

if __name__=="__main__":
    run()

