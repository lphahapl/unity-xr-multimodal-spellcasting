"""Score signed physical movement bounds against development-only event streams."""
import json
import numpy as np
from experiment import DEST, OUT, CLASSES, inputs, write, freeze, sha, load_data
from evaluate import chunks, quality
from prepare_dev import EV, identity
from visual import slices, FINAL_SHA

BRACKETS = "Tools/Validation/Evidence/PicoSealCalibration1128/tuning/p01-video-transitions/attempts.json"


def at(edges, ms):
    return next((e["key"] for e in reversed(edges) if e["milliseconds"] <= ms), "")


def read_json(path):
    return json.loads(path.read_bytes())


def reviewed(directory, plan):
    manifest = directory / "visual-manifest.json"
    assert sha(manifest) == FINAL_SHA
    pin = read_json(manifest)["references"]["entryReleaseBrackets"]
    path = freeze.REPO / BRACKETS
    assert pin["file"] == BRACKETS and sha(path) == pin["sha256"]
    index = {p["id"]: p for p in plan}
    labels = slices(directory)
    windows = {a["id"]: a for a in labels}
    rows = []
    for a in read_json(path)["attempts"]:
        rid = identity(dict(a, session=a["sessionId"]))
        assert rid in index and a["wearer"] == "P01" and a["round"] in (1, 2)
        key = a.get("postReleaseWindowId")
        if not key:
            continue
        s = windows[key]
        assert identity(s) == rid and a["observedRelease"]
        target = s["absentTarget"]
        if target not in CLASSES[1:]:
            continue
        fine = [v["id"] for v in labels if identity(v) == rid and v["useForFineLoss"]
                and v["evidenceLevel"] == "confirmed" and v["expectedSeal"] == target
                and v["sessionEndSeconds"] <= a["observedRelease"]["sessionClockSec"][1]]
        t = index[rid]
        lo, hi = a["observedRelease"]["sessionClockSec"]
        start, end = s["sessionStartSeconds"], s["sessionEndSeconds"]
        assert lo <= hi <= start + .000002 and start < end
        rows.append(dict(physicalAttempt=rid, groupId=a["groupId"], round=a["round"], trial=a["trial"],
                  attempt=a["attempt"], target=target, formEvidenceIds=fine, releaseWindow=key,
                  entryBracket=(a.get("observedEntry") or {}).get("sessionClockSec"),
                  entryStatus=a.get("entryStatus"), releaseBracket=[lo, hi], postWindow=[start, end],
                  postScope=s["scope"], attemptClock=[t["start"], t["end"]],
                  postPhoneSamples=s["sampledPhoneSeconds"], releasePhoneBracket=a["observedRelease"]["phoneSeconds"],
                  rawJointCoverage=s["rawJointCoverage"], afterCueEnd=s["afterCueEnd"],
                  priorForm="confirmed in same attempt" if fine else "target absence only; prior full shape unverified"))
    return rows


def rule_edges(allowed):
    lock = EV / "selection.lock.json"
    assert sha(lock) == freeze.RULE
    selection = read_json(lock)
    path = EV / "dev-P01.results.jsonl"
    assert selection["decisionEvidence"][str(path)] == sha(path)
    result = {}
    with path.open(encoding="utf-8-sig") as f:
        for line in f:
            v = json.loads(line)
            assert v["trial"] in allowed
            if v["variant"] == selection["selected"]:
                result[v["trial"]] = v["labTransitions"]
    return result


def inspect(item, edges, obs):
    origin, stop = item["attemptClock"]
    rel = lambda seconds: (seconds - origin) * 1000
    lo, hi = map(rel, item["releaseBracket"])
    start, end = map(rel, item["postWindow"])
    end = min(end, rel(stop))
    target = item["target"]
    output = dict(status="after attempt or no overlapping joint frames")
    if start >= end or item["rawJointCoverage"]["count"] == 0:
        return output
    spans = chunks(obs, edges, start, end, origin, target == "衡印")
    observable = sum(b-a for a,b,k in spans if k is not None)
    wrong = sum(b-a for a,b,k in spans if k == target)
    longest = max((b-a for a,b,k in spans if k == target), default=0.)
    active_at_lo = at(edges, lo)
    active_at_hi = at(edges, hi)
    next_exit = next((e["milliseconds"] for e in edges if lo < e["milliseconds"] and e["key"] != target), None)
    continuous_through_start = active_at_lo == target and (next_exit is None or next_exit > start)
    prefix = spans[0][1] - start if spans and spans[0][2] == target else 0.
    # Class-specific absence is observed only over the signed post window.
    carry = prefix if continuous_through_start else 0.
    bounds = None
    if continuous_through_start and next_exit is not None and start <= next_exit <= start+prefix+.003:
        bounds = [round(max(0.,next_exit-hi),3), round(next_exit-lo,3)]
    output.update(status="scored" if observable else "unobservable", observablePostMs=round(observable,3),
           postTargetMs=round(wrong,3), postLongestTargetMs=round(longest,3), carryTargetMs=round(carry,3),
           continuousCarry150=carry>=149.95, activeAtLastBound=active_at_lo, activeAtFirstAbsentBound=active_at_hi,
           activeAtPostStart=at(edges,start), observablePostSpans=[[round(a,3),round(b,3),k] for a,b,k in spans],
           softwareDelayBoundsMs=bounds, softwareNextExitAttemptMs=next_exit if active_at_lo==target else None)
    ent=item["entryBracket"]
    if item["formEvidenceIds"] and ent:
        l,h=map(rel,ent)
        if 0<=l<=h<=rel(stop):
            output["visibleEntryBracket"] = dict(activeAtStart=at(edges,l),activeAtEnd=at(edges,h),
                    softwareTargetEntryMs=[e["milliseconds"] for e in edges if e["key"]==target and l<=e["milliseconds"]<=h])
    return output


def run():
    plan,_,_=inputs()
    q=quality(plan)
    evidence=reviewed(DEST,plan)
    write("release-boundaries.json",evidence)
    methods = {k:{r["id"]:r["events"] for r in v} for k,v in read_json(DEST/"same-window-attempts.json").items()}
    methods["rules"]=rule_edges({t["id"] for t in plan})
    refit=read_json(DEST/"same-label-v1-refit.json")
    methods["v1-matched-refit"]={r["id"]:r["events"] for r in refit["P01"]["perAttempt"]}
    features={r["id"]:r for r in load_data() if r["person"]=="P01"}
    kind=read_json(DEST/"capacity-decision.json")["finalKind"]
    probabilities=np.load(DEST/(kind+"-P01.npz"))
    cases=[]
    for item in evidence:
        rid=item["physicalAttempt"]
        scores={k:inspect(item,v[rid],q[rid]) for k,v in methods.items()}
        row=dict(**item,methods=scores)
        p=probabilities[rid+"-p"]
        ix=CLASSES.index(item["target"])
        orig=item["attemptClock"][0]
        start,end=[x-orig for x in item["postWindow"]]
        times=features[rid]["t"]
        row["candidatePostFrames"]=[dict(index=int(i),attemptMs=round(float(times[i])*1000,3),
                targetScore=float(p[i,ix]),active=at(methods[kind][rid],round(float(times[i])*1000,1)))
                for i in np.flatnonzero((times>=start)&(times<end))]
        cases.append(row)
    probabilities.close()
    counts={}
    for k in methods:
        eligible=[v for v in cases if v["formEvidenceIds"] and v["methods"][k]["status"]=="scored"]
        counts[k]=dict(verifiedFormAndObservedRelease=len(eligible),
                       evaluable150=sum(v["methods"][k]["observablePostMs"]>=149.95 for v in eligible),
                       carry150=sum(v["methods"][k]["continuousCarry150"] for v in eligible),
                       anyPostTarget=sum(v["methods"][k]["postTargetMs"]>0 for v in eligible))
    write("release-review.json",dict(targetAbsenceEdges=len(cases),byMethod=counts,edges=cases,
         clock="session seconds; method spans and software events are in attempt milliseconds; reviewed at 10 Hz",
         scope="The preceding pose requires a separate fine record. Target-only post evidence never implies all seals absent."))
    print("Release windows:",len(cases),"verified form and observable post:",counts[kind])

if __name__=="__main__":
    from experiment import require_unfrozen
    require_unfrozen()
    run()

