"""Create once or verify against a coordinator-supplied digest. No capture data opened."""
import argparse
import hashlib
import json
from pathlib import Path

SRC=Path(__file__).resolve().parent
REPO=SRC.parents[5]
OUT=REPO/"Library/SealCalibration1128/LearnedExperiment"
LOCK=OUT/"model.lock.json"
RULE="fa6ea2742b414e0b2a1fa4b2f4fe5e25a0272452d9b9dc7570ecf2c7a3bd7bc7"
PROTOCOL="935222771f44bcf86b46b114b8038cc0ed407430137acbda0c438b2e4c89a02c"
CODE=["runtime.py","prepare_dev.py","train.py","export_check.py","fixtures.py","diagnostics.py","qa_smoke.py","freeze.py","README.md"]
FROZEN=["model.json","model.onnx","reference-state.pt","attempts.json","development-inputs.json",
        "features.npz","dev-results.json","oof-attempts.json","diagnostics.json","environment.json",
        "export-check.json","cli-smoke.json"]
REPRO=["model.json","model.onnx","reference-state.pt","attempts.json","development-inputs.json",
       "features.npz","dev-results.json","oof-attempts.json","diagnostics.json","environment.json"]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def files():
    return {p.relative_to(REPO).as_posix():sha(p) for p in [*(SRC/n for n in CODE),*(OUT/n for n in FROZEN)]}


def create():
    if LOCK.exists():
        raise SystemExit("existing immutable lock")
    if any(sha(OUT/n)!=sha(OUT/"replay"/n) for n in REPRO):
        raise SystemExit("retraining mismatch")
    if sha(REPO/"Library/SealCalibration1128/IndependentP01P02QA/joint/common-protocol-v1.md")!=PROTOCOL:
        raise SystemExit("common protocol changed")
    model=json.loads((OUT/"model.json").read_bytes())
    check=json.loads((OUT/"export-check.json").read_bytes())
    assert check["frames"]==25783 and check["attempts"]==63 and check["streamStateOrEventDifferences"]==0
    record=dict(schema="pico-anonymous-seal-model-lock-v1",variant="learned-mlp32-open-set-v1",
                authorizedScope="60 development items, 63 attempts, P01/P02 rounds 1 and 2 only",
                comparisonRuleLock=RULE,commonProtocol=PROTOCOL,
                sourceInputs="development-inputs.json pins four indexes/labels and 63 individually allowed joint files",
                classOrder=model["classes"],seed=model["seed"],policy=model["policy"],
                handMode="left required for Heng, synchronous pair for all other positive seals; no trained rope class",
                upstreamOnly=True,ruleFallback=False,abstention=["unobserved","outside-support","ambiguous"],
                cli="runtime.py; one anonymous attempt per stdin stream or run() invocation",
                refitReproducedBytewise=REPRO,files=files())
    with LOCK.open("xb") as f:
        f.write((json.dumps(record,sort_keys=True,indent=2,ensure_ascii=False)+"\n").encode("utf8"))
    with (OUT/"model.lock.sha256").open("x",encoding="ascii") as f:
        f.write(sha(LOCK)+"  model.lock.json\n")
    print(sha(LOCK))


def verify(expected):
    if not expected or sha(LOCK)!=expected.lower():
        raise SystemExit("lock SHA-256 mismatch")
    if json.loads(LOCK.read_bytes())["files"]!=files():
        raise SystemExit("frozen artifact hash mismatch")
    print("Verified model lock and",len(CODE)+len(FROZEN),"pinned artifacts:",expected)


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("action",choices=("create","verify"))
    p.add_argument("--expected")
    args=p.parse_args()
    if args.action=="create":
        create()
    else:
        verify(args.expected)
