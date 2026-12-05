"""Create one content-addressed producer packet. Runs only QA's single-method development checker."""
import argparse
import importlib.util
import json
import os
from datetime import datetime
from pathlib import Path
from candidate import DEST,OUT
from intake_check import QA,SHA_SPLIT,SRC
from experiment import freeze,PIN,sha,write
from visual import SOURCE, FINAL_SHA

def ref(path,roles=None):
    r={"path":path.relative_to(freeze.REPO).as_posix(),"sha256":sha(path)}
    if roles:r["roles"]=roles
    return r


def packet():
    freeze.verify(PIN)
    if not sha(SOURCE/"manifest.json")==sha(DEST/"visual-manifest.json")==FINAL_SHA:
        raise RuntimeError("A new development human manifest is published; snapshot before delivery")
    visual=json.loads((DEST/"visual-manifest.json").read_bytes())
    split=json.loads((DEST/"verified-fit-split.json").read_bytes())
    model=json.loads((DEST/"qa-model.json").read_bytes())
    export=json.loads((DEST/"export.json").read_bytes())
    assert export["modelSha"]==sha(DEST/"qa-model.json") and export["onnxSha"]==sha(DEST/"model.onnx")
    assert export["stateDifferences"]==0 and export["n"]==25783
    docs=[]
    def add(path,roles):docs.append(ref(path,roles.split()))
    add(SRC/"candidate.py","inference preprocessing postprocessing class-order")
    add(SRC.parent/"runtime.py","inference preprocessing postprocessing")
    add(DEST/"qa-model.json","weights configuration")
    add(DEST/"model.onnx","weights")
    add(DEST/"export.json","environment")
    add(DEST/"reference-state.pt","weights")
    add(OUT/"Iteration2"/"development-quality.json","fit-provenance")
    bracket=visual["references"]["entryReleaseBrackets"]
    assert sha(freeze.REPO/bracket["file"])==bracket["sha256"]
    add(freeze.REPO/bracket["file"],"development-report")
    add(DEST/"release-boundaries.json","development-report")
    for name in ("development-report.md","same-window.json","same-window-attempts.json","person-class.csv",
        "seed-study.json","seed-person-class.csv","seed-attempts.json","cases.json","case-frames.csv","release-review.json",
        "pipeline-audit.json","intake-smoke.json","same-label-v1-refit.json"):
        add(DEST/name,"development-report")
    add(SRC/"HANDOFF.md","development-report")
    for name in ("experiment.py","capacity.py","label_ablation.py","robust.py","visual.py","evaluate.py","report.py","release.py","cases.py","export.py","intake_check.py","submission.py","replay.ps1"):
        add(SRC/name,"fit-provenance")
    for name in ("train.py","prepare_dev.py","fixtures.py","freeze.py","export_check.py"):
        add(SRC.parent/name,"fit-provenance")
    for name in ("occlusion.py","motion.py","wearer_quality.py"):
        add(SRC.parents[1]/name,"fit-provenance")
    for name in ("splits.json","verified-fit-split.json","training-log.json","seed-training-log.json","capacity-log.json","capacity-decision.json","selected.json","visual-manifest.json"):
        add(DEST/name,"fit-provenance")
    for sh in visual["shards"]:add(DEST/sh["file"],"fit-provenance")
    for sh in visual.get("externallyReferencedShards",[]):add(DEST/Path(sh["file"]).name,"fit-provenance")
    add(OUT/"development-inputs.json","fit-provenance");add(OUT/"model.lock.json","fit-provenance")
    for who in ("P01","P02"):
        for scope,name in [(OUT/"Iteration2","v1")]+[(DEST,k) for k in ("compact","causal","causal-linear")]:
            for suffix in ("-fold.json","-policy.json",".npz"):
                add(scope/(name+"-"+who+suffix),"fit-provenance")
    folds=[]
    for s in split["outer"]:
        folds.append(dict(id=s["id"],fitIds=s["fitIds"],validationIds=s["validationIds"],fitType="trained-on-fold",
                          evidence=ref(DEST/"verified-fit-split.json")))
    candidate="learned-v2-"+model["kind"]+"-"+sha(DEST/"qa-model.json")[:12]
    sub=dict(schema="pico-seal-v2-submission-v1",method="learned",kind="learned",candidate=candidate,frozen=True,
         devSplitSha256=SHA_SPLIT,regressionUsedToPickThisSubmission=False,artifacts=docs,folds=folds,
         finalFitIds=split["finalFitIds"],inputAndLabels=dict(
         confirmed="Only fine-eligible, confirmed development windows overlay a single physical frame once. Release-specific facts never imply global NO_SEAL.",
         coarse="Reported by wearer. Reviewed coarse/unknown intervals are excluded from training supervision.",
         prompt="Unreviewed, timely Hold+0.30 to min(Hold+2.10,Cover) can contribute a separately counted .15-weight proxy.",
         unknown="Unknown has no class, no loss. Missing features are centered zero plus an explicit availability bit. Points are not extended.",
         externalSources="No external weights, real samples or pretrained encoder. Math-only fixtures for smoke. Frozen v1 rule output is a development comparison only.",
         priorExposure="Prior v1 two-wearer development and error cases seen; outer scores are development diagnostics. No held-out trials or regression results used for V2.",
         confirmedUse="fine",visualManifest=ref(SOURCE/"manifest.json")),
         anonymousCli=["python","-B","-u",ref(SRC/"candidate.py")["path"],"--model",ref(DEST/"qa-model.json")["path"]],
         downstream="upstream seal only; skill gate unavailable",ruleFallback=False)
    target=DEST/"submission.json"
    sub["frozenAt"]=json.loads(target.read_bytes())["frozenAt"] if target.exists() else datetime.now().astimezone().isoformat()
    spec=importlib.util.spec_from_file_location("qa_local_check",QA/"intake.py")
    intake=importlib.util.module_from_spec(spec);spec.loader.exec_module(intake)
    res=intake.check_one(sub,"learned",json.loads((QA/"dev-split.json").read_bytes()),SHA_SPLIT,freeze.REPO)
    write("method-intake-check.json",res)
    encoded=(json.dumps(sub,ensure_ascii=False,sort_keys=True,indent=2)+"\n").encode("utf8")
    target=DEST/"submission.json"
    if target.exists() and target.read_bytes()!=encoded:raise RuntimeError("Existing frozen submission differs")
    if not target.exists():target.write_bytes(encoded)
    digest=sha(target)
    (DEST/"submission.sha256").write_text(digest+"  submission.json\n",encoding="ascii")
    print(candidate,digest,res)

if __name__=="__main__":packet()
