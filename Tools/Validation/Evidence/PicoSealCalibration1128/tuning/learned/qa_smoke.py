"""Exercise the actual stdin/stdout CLI using only generated, anonymous coordinates."""
import argparse
import json
import os
import subprocess
import sys
import time
from pathlib import Path

from fixtures import frame
from runtime import OUT
from prepare_dev import save


def main(dest):
    cmd=[sys.executable,"-B","-u",str(Path(__file__).with_name("runtime.py")),"--model",str(dest/"model.json")]
    results={}
    for mode in ("empty","normal","missing","left-only"):
        n=0 if mode=="empty" else 20
        lines="".join(json.dumps(frame(i,mode))+"\n" for i in range(n))
        start=time.perf_counter_ns()
        proc=subprocess.run(cmd,input=lines.encode(),capture_output=True,check=True,
                            env=dict(os.environ,OPENBLAS_NUM_THREADS="1"))
        elapsed=(time.perf_counter_ns()-start)/1e6
        rows=[json.loads(s) for s in proc.stdout.splitlines()]
        tail=rows.pop()
        assert tail["type"]=="attempt" and len(rows)==tail["frames"]==n
        assert all(len(f["scores"])==6 and abs(sum(f["scores"])-1)<1e-5 for f in rows)
        if mode=="missing":
            assert all(f["reason"]=="unobserved" and not f["active"] for f in rows)
        results[mode]=dict(frames=n,events=tail["labTransitions"],coldProcessTotalMs=elapsed)
    invalid=frame(0)
    invalid["phase"]="test"
    assert subprocess.run(cmd,input=json.dumps(invalid).encode(),capture_output=True).returncode!=0
    save(dest/"cli-smoke.json",dict(synthetic=results,unexpectedFieldRejected=True,
         timing="separate fresh Windows processes including Python import, load, stdin/stdout and termination; one run per scenario"))
    print("CLI empty, complete, missing, left-only, metadata rejection passed")


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("--replay",action="store_true")
    args=p.parse_args()
    dest=OUT/"replay" if args.replay else OUT
    if (dest/"model.lock.json").exists():
        raise SystemExit("frozen; use --replay")
    main(dest)
