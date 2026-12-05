import json
import sys
from pathlib import Path
import numpy as np

REPO = Path(r"D:\UnityProjects\NarutoVR-PICO")
CACHE_DIR = REPO / "Library/SealCalibration1128/LearnedV3/cache"
sys.path.insert(0, str(REPO / "Tools/Validation/Evidence/PicoSealMlV3_1130"))
import fast_eval as fe

m2 = json.loads((REPO / "Library/SealCalibration1128/LearnedExperiment/Iteration2/visual-bd1c36d239b7/qa-model.json").read_text("utf8"))
r_fn, s_fn = fe.make_learned_runner(m2, "v2")

dev_npz = np.load(CACHE_DIR / "dev63.npz")
dev_meta = json.loads((CACHE_DIR / "dev63_meta.json").read_text("utf8"))

print("=== DEV63 FAILURES OF CODEX LEARNED V2 ===")
prem_reasons = {}
neg_details = []
for m in dev_meta:
    idx = m["idx"]
    rows = fe.run_trace_on_slice(dev_npz, str(idx), r_fn, s_fn, m["id"])
    edges = [(r[1] - m["start"], r[3]) for r in rows if r[3]]
    states = [r[2] for r in rows]
    t_rel = dev_npz[f"{idx}_times_rel"]
    if m["expected"] in fe.SEALS:
        prem = [e for e in edges if e[0] < m["enter"] - 1e-5]
        in_win = [e for e in edges if m["enter"] - 1e-5 <= e[0] < m["cover"] - 1e-5]
        if prem or not (in_win and in_win[0][1] == m["expected"]):
            print(f"  {m['person']} T{m['trial']:02d} exp={m['expected']} prem={[(round(x[0],2),x[1]) for x in prem]} win={[(round(x[0],2),x[1]) for x in in_win]}")
    else:
        fps = [(round(float(t_rel[j]),2), st) for j, st in enumerate(states) if st in fe.SEALS]
        if fps:
            print(f"  NEG {m['person']} T{m['trial']:02d} ({m['expected']}) fp_frames={len(fps)} sample={fps[:3]}..{fps[-2:]}")
