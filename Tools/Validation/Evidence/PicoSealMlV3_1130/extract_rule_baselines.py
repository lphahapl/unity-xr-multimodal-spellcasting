import json
from pathlib import Path
import numpy as np

REPO = Path(r"D:\UnityProjects\NarutoVR-PICO")
CACHE_DIR = REPO / "Library/SealCalibration1128/LearnedV3/cache"
SEALS = ("律印", "规印", "衡印", "矩印", "准印")

# 1. Dev63 for V2 and V3 from RuleV3Development/v3.results.jsonl & RuleV2Development/final.results.jsonl
dev_meta = json.loads((CACHE_DIR / "dev63_meta.json").read_text("utf8"))
dev_npz = np.load(CACHE_DIR / "dev63.npz")

base_rows = {}
for line in (REPO / "Library/SealCalibration1128/RuleV3Development/base.results.jsonl").open(encoding="utf-8-sig"):
    if line.strip():
        r = json.loads(line)
        base_rows[(r["trial"], r["variant"])] = r

v3_rows = {}
for line in (REPO / "Library/SealCalibration1128/RuleV3Development/v3.results.jsonl").open(encoding="utf-8-sig"):
    if line.strip():
        r = json.loads(line)
        v3_rows[(r["trial"], r["variant"])] = r

v2_rows = {}
for line in (REPO / "Library/SealCalibration1128/RuleV2Development/final.results.jsonl").open(encoding="utf-8-sig"):
    if line.strip():
        r = json.loads(line)
        v2_rows[(r["trial"], r["variant"])] = r

def score_unity_dev63(label, rows_dict, variant):
    pos_trials, neg_trials = [], []
    ver_fp = ver_tot = 0
    for m in dev_meta:
        tid = m["id"]
        r = rows_dict[(tid, variant)]
        trans = r["labTransitions"]
        times_rel = dev_npz[f"{m['idx']}_times_rel"]
        y = dev_npz[f"{m['idx']}_y"]
        s = dev_npz[f"{m['idx']}_s"]
        states = [next((e["key"] for e in reversed(trans) if e["milliseconds"] <= round(tm * 1000, 1)), "") for tm in times_rel]
        edges = [{"time": e["milliseconds"] / 1000.0, "key": e["key"]} for e in trans if e["key"]]
        for j in np.flatnonzero((s == 2) & (y == 0)):
            ver_tot += 1
            if states[j] in SEALS:
                ver_fp += 1
        target = m["expected"]
        if target in SEALS:
            ent, cov = m["enter"], m["cover"]
            hold_lo, hold_hi = m["hold"] + 0.300, min(m["cover"], m["hold"] + 2.100)
            premature = [e for e in edges if e["time"] < ent - 1e-5]
            in_win = [e for e in edges if ent - 1e-5 <= e["time"] < cov - 1e-5]
            strict = bool(not premature and in_win and in_win[0]["key"] == target)
            wrong = sum(1 for e in in_win if e["key"] != target)
            dups = max(0, sum(1 for e in in_win if e["key"] == target) - 1)
            hmask = (times_rel >= hold_lo) & (times_rel < hold_hi)
            stable = bool((hold_hi - hold_lo >= 1.799) and hmask.any() and all(states[j] == target for j in np.flatnonzero(hmask)))
            hold_hit = sum(1 for j in np.flatnonzero(hmask) if states[j] == target)
            pos_trials.append((m, strict, stable, dups, wrong, hold_hit, int(hmask.sum())))
        else:
            all_fp = sum(1 for st in states if st in SEALS)
            hmask = (times_rel >= m["hold"] + 0.300) & (times_rel < min(m["cover"], m["hold"] + 2.100))
            hold_fp = sum(1 for j in np.flatnonzero(hmask) if states[j] in SEALS)
            neg_trials.append((m, all_fp, hold_fp))
    first_map = {}
    for x in [x for x in pos_trials if x[0]["kind"] == "standard"]:
        first_map.setdefault((x[0]["person"], x[0]["trial"]), x)
    first_std = list(first_map.values())
    print(f"DEV63 {label}: stdFirst={len(first_std)}, strict={sum(x[1] for x in first_std)}, stable={sum(x[2] for x in first_std)}, holdPct={100*sum(x[5] for x in pos_trials)/sum(x[6] for x in pos_trials):.2f}%, dup={sum(x[3] for x in pos_trials)}, wrong={sum(x[4] for x in pos_trials)}, negAllFp={sum(x[1]>0 for x in neg_trials)}/{len(neg_trials)}, verNoSealFp={ver_fp}/{ver_tot}")

score_unity_dev63("Official", base_rows, "five-baseline")
score_unity_dev63("Rule V2", v2_rows, "five-installed-default-v2")
score_unity_dev63("Rule V3-Pre", v3_rows, "five-v3-cont240")

# Check blind75 intentNegativesHold for V2 from attempts-v2.json
att_v2 = json.loads((REPO / "Library/SealCalibration1128/IndependentP01P02QA/v2-regression/fixed-regression-results/attempts-v2.json").read_text("utf-8-sig"))
for rk in ("baseline", "rule", "learned"):
    neg_att = [a for a in att_v2 if a["target"] not in SEALS]
    aff = 0; ms = 0.0
    for a in neg_att:
        hw = a["scores"][rk]["negativeWindows"].get("Hold", {})
        if any(v.get("affectedObservableAttempt") for v in hw.values()):
            aff += 1
        ms += sum(v.get("targetRawSeconds", 0.0) for v in hw.values()) * 1000.0
    print(f"BLIND75 {rk} intentNegHold: {aff}/{len(neg_att)} ({ms:.1f}ms)")
