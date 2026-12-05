"""Unified apples-to-apples evaluator across Dev (63), Frozen Blind Holdout (75), and LiveCompare0117 (28).
Strictly read-only on source data; 75-trial blind holdout is NEVER used for training or tuning.
"""
import json
import sys
from collections import Counter
from pathlib import Path
import numpy as np

REPO = Path(r"D:\UnityProjects\NarutoVR-PICO")
QA_JOINT = REPO / "Library/SealCalibration1128/IndependentP01P02QA/joint"
LEARNED_SRC = REPO / "Tools/Validation/Evidence/PicoSealCalibration1128/tuning/learned"
sys.path.insert(0, str(QA_JOINT))
sys.path.insert(0, str(LEARNED_SRC))
sys.path.insert(0, str(LEARNED_SRC / "iteration2"))

import trace_score as ts
import runtime as rt1
import candidate as rt2

SEALS = ("律印", "规印", "衡印", "矩印", "准印")


def load_jsonl(path):
    return [json.loads(line) for line in Path(path).open(encoding="utf-8-sig") if line.strip()]


def stream_learned_model(raw_rows, start, end, step_fn, reset_fn, sample_id):
    return ts.run_causal(raw_rows, start, end, reset_fn, step_fn, sample_id=sample_id)


def make_v1_runner(model):
    state = [None]
    def reset():
        state[0] = rt1.Stream(model)
    def step(view):
        v = state[0].step(view)
        active = v["active"]
        edge = ""
        for e in v["events"]:
            if e["key"]:
                edge = e["key"]
        decision = "matched" if active else ("none" if v["reason"] == "no-seal" else ("unknown" if v["reason"] == "unobserved" else "rejected"))
        # wait: if active is non-empty, trace_score expects state=active, edge=edge, decision
        # check_prediction: not edge or edge == state
        if v["reason"] in ("unobserved", "outside-support", "ambiguous") and not active:
            st = None
        else:
            st = active
        return {"state": st, "edge": edge, "decision": decision if st is not None else ("unknown" if v["reason"] == "unobserved" else "rejected")}
    return reset, step


def make_learned_runner(model_dict, kind="v2"):
    """Exact causal runner matching LearnedExperiment/runtime.py (v1) and iteration2/candidate.py (v2)."""
    holder = [None, ""]
    def reset():
        if kind == "v1":
            holder[0] = rt1.Stream(model_dict)
        else:
            holder[0] = rt2.Candidate(model_dict)
        holder[1] = ""
    def step(view):
        v = holder[0].step(view)
        active = v["active"]
        # Map to trace_score ABI:
        # When active != "", state = active, edge = active if newly entered else ""
        # When active == "", if reason == "no-seal" -> state="", decision="none"
        # elif reason == "unobserved" -> state=None, decision="unknown"
        # else -> state=None, decision="rejected"
        # Wait: what if active != "" and an exit+re-enter happened or an enter happened?
        # Look at events:
        edge = ""
        for e in v["events"]:
            if e["key"]:
                edge = e["key"]
        if active:
            st = active
            dec = "matched"
        elif v["reason"] == "no-seal":
            st = ""
            dec = "none"
        elif v["reason"] == "unobserved":
            st = None
            dec = "unknown"
        else:
            st = None
            dec = "rejected"
        if edge and edge != st:
            edge = ""
        holder[1] = st if st is not None else holder[1]
        return {"state": st, "edge": edge, "decision": dec}
    return reset, step


def eval_blind_75(name, reset_fn, step_fn):
    att_v2 = json.loads((REPO / "Library/SealCalibration1128/IndependentP01P02QA/v2-regression/fixed-regression-results/attempts-v2.json").read_text("utf-8-sig"))
    rules = json.loads((QA_JOINT / "joint-blind/private/rules.json").read_text("utf-8-sig"))
    rules_by_id = {t["id"]: t for t in rules["trials"]}
    raw_cache = {}
    scored = []
    for a in att_v2:
        tid = a["sampleId"]
        t = rules_by_id[tid]
        rf = t["file"]
        if rf not in raw_cache:
            raw_cache[rf] = load_jsonl(rf)
        raw_rows = raw_cache[rf]
        frames = list(ts.window(raw_rows, a["start"], a["end"]))
        env = ts.run_causal(raw_rows, a["start"], a["end"], reset_fn, step_fn, sample_id=tid)
        trace = ts.learned_trace(t, frames, raw_rows, env)
        ignored = a["ignoreIntervals"]
        phases = {k: tuple(v) for k, v in a["phases"].items()}
        axes = {left: ts.make_axis(frames, a["start"], a["end"], ignored, left) for left in (False, True)}
        meta = {
            "id": tid, "participant": a["participant"], "trialKind": a["kind"],
            "target": a["target"], "terminal": a["terminal"]
        }
        sc = ts.score_stream(t, meta, frames, axes, ignored, phases, trace)
        verified = a["verifiedNoSealUnion"]
        sc["verifiedNoSeal"] = [
            dict(start=lo, end=hi, perSeal={s: ts.negative_window(axes[s == "衡印"], trace, (lo, hi), s, sc["edges"]) for s in ts.EMISSIONS})
            for lo, hi in verified
        ]
        scored.append((a, sc))

    # Aggregate identically to review_summary.py
    pos_all = [(a, sc) for a, sc in scored if a["target"] in SEALS]
    std = [(a, sc) for a, sc in pos_all if a["kind"] == "standard"]
    # First attempt per logicalTrialId
    trials = {}
    for a, sc in std:
        trials.setdefault(a["logicalTrialId"], []).append((a, sc))
    first_std = [next((x for x in lst if x[0]["entryCue"] is not None), lst[0]) for lst in trials.values()]
    strict = sum(sc["strictFirst"] == "passed" for _, sc in first_std)
    stable = sum(sc["stable"]["status"] == "passed" for _, sc in first_std)
    dups = sum(sc["duplicateTargetEdges"] for _, sc in pos_all)
    premature_cnt = sum(len(sc["premature"]) for _, sc in pos_all)
    wrong_cnt = sum(len(sc["wrong"]) for _, sc in pos_all)

    # Verified no seal (7 windows)
    vn_count = vn_affected = vn_entries = 0
    vn_active = vn_abstained = vn_sec = 0.0
    for _, sc in scored:
        for win in sc["verifiedNoSeal"]:
            by = win["perSeal"]
            spans = [v["observableRawSeconds"] for v in by.values()]
            vn_count += 1
            vn_sec += min(spans)
            act = sum(v["targetRawSeconds"] for v in by.values())
            n = sum(v["observableEdges"] for v in by.values())
            vn_affected += int(act > 0 or n > 0)
            vn_entries += n
            vn_active += act
            vn_abstained += max(v["abstainedRawSeconds"] for v in by.values())

    # Intent negatives (natural-open / fist Hold)
    neg_trials = [(a, sc) for a, sc in scored if a["target"] not in SEALS]
    neg_fp_attempts = 0
    neg_fp_ms = 0.0
    for a, sc in neg_trials:
        hold_w = sc["negativeWindows"].get("Hold", {})
        if any(v.get("affectedObservableAttempt") for v in hold_w.values()):
            neg_fp_attempts += 1
        neg_fp_ms += sum(v.get("targetRawSeconds", 0.0) for v in hold_w.values()) * 1000.0

    # P03 first 5 encounters
    p03_r1 = [x for x in scored if x[0]["participant"] == "P03" and x[0]["round"] == 1 and x[0]["target"] in SEALS and x[0]["entryCue"] is not None]
    p03_first = {}
    for a, sc in sorted(p03_r1, key=lambda x: (x[0]["segmentOrder"], x[0]["start"], x[0]["trial"], x[0]["attempt"])):
        p03_first.setdefault(a["target"], (a, sc))
    p03_strict = sum(sc["strictFirst"] == "passed" for _, sc in p03_first.values())
    p03_hold = sum(sc["actualHoldTarget"] is True for _, sc in p03_first.values())

    # By person
    by_person = {}
    for who in ("P01", "P02", "P03"):
        p_first = [x for x in first_std if x[0]["participant"] == who]
        by_person[who] = {
            "denom": len(p_first),
            "strict": sum(sc["strictFirst"] == "passed" for _, sc in p_first),
            "stable": sum(sc["stable"]["status"] == "passed" for _, sc in p_first),
        }

    return {
        "name": name,
        "stdDenom": len(first_std),
        "strictFirst": strict,
        "stableHold": stable,
        "duplicateEntries": dups,
        "prematureEntries": premature_cnt,
        "wrongSealEntries": wrong_cnt,
        "verifiedNoSeal": {
            "valid": vn_count, "affected": vn_affected, "enterEvents": vn_entries,
            "activeMs": round(vn_active * 1000, 1), "abstainedMs": round(vn_abstained * 1000, 1),
        },
        "intentNegativesHold": {"total": len(neg_trials), "affected": neg_fp_attempts, "activeMs": round(neg_fp_ms, 1)},
        "p03First5": {"strict": p03_strict, "holdSeen": p03_hold, "denom": len(p03_first)},
        "byPerson": by_person,
    }


def eval_live_28(name, reset_fn, step_fn, split="all"):
    base = REPO / "Library/SealCalibration1128/LiveCompare0117/CompareSessions"
    sessions = sorted(base.iterdir())
    if split == "s1":
        sessions = sessions[:1]
    elif split == "s2":
        sessions = sessions[1:2]

    results = []
    for sdir in sessions:
        ev = load_jsonl(sdir / "events.jsonl")
        trials = {}
        for e in ev:
            if e["trial"] == 0:
                continue
            t = trials.setdefault(e["trial"], {"target": e["target"], "mode": e["engineMode"], "round": e["round"], "file": "", "phases": {}})
            if e.get("file"):
                t["file"] = e["file"]
            if e["action"] == "cue":
                t["phases"][e["phase"]] = [e["time"], None]
            elif e["action"] == "phase-end" and e["phase"] in t["phases"]:
                t["phases"][e["phase"]][1] = e["time"]
            elif e["action"] == "trial-start":
                t["start"] = e["time"]
            elif e["action"] == "trial-complete":
                t["end"] = e["time"]

        for tid in sorted(trials):
            t = trials[tid]
            raw_rows = load_jsonl(sdir / t["file"])
            t0 = t.get("start", raw_rows[0]["time"])
            t1 = t.get("end", raw_rows[-1]["time"])
            env = ts.run_causal(raw_rows, t0, t1, reset_fn, step_fn, sample_id=f"{sdir.name}.{tid}")
            rows = env["rows"]
            ph = t["phases"]
            hold_lo, hold_hi = ph["Hold"][0], ph["Hold"][1] or t1
            enter_lo = ph["Enter"][0]
            exit_lo = ph["Exit"][0]
            target = t["target"]
            is_pos = target in SEALS

            # Frame stats
            hold_rows = [r for r in rows if hold_lo <= r["time"] < hold_hi]
            neutral_rows = [r for r in rows if ph["Neutral"][0] <= r["time"] < ph["Neutral"][1]]
            exit_rows = [r for r in rows if exit_lo <= r["time"] < t1]

            # Hold hit rate
            hold_hit = sum(1 for r in hold_rows if r["state"] == target) if is_pos else 0
            # Stable 1.8s in [hold_lo+0.3, min(hold_hi, hold_lo+2.1)]
            stb_lo, stb_hi = hold_lo + 0.300, min(hold_hi, hold_lo + 2.100)
            stb_rows = [r for r in rows if stb_lo <= r["time"] < stb_hi]
            stable_ok = bool(is_pos and stb_rows and all(r["state"] == target for r in stb_rows))

            # strictFirst: no edges before enter_lo, first edge in [enter_lo, hold_hi) == target
            premature = [r for r in rows if r["time"] < enter_lo and r["edge"]]
            win_edges = [r for r in rows if enter_lo <= r["time"] < hold_hi and r["edge"]]
            strict_ok = bool(is_pos and not premature and win_edges and win_edges[0]["edge"] == target)
            wrong_edges = [r for r in win_edges if r["edge"] != target] if is_pos else []

            # Negatives FP (Neutral phase of all trials + whole natural-open/fist)
            neut_fp_frames = sum(1 for r in neutral_rows if r["state"] in SEALS)
            if not is_pos:
                neg_all_fp = sum(1 for r in rows if r["state"] in SEALS)
                neg_hold_fp = sum(1 for r in hold_rows if r["state"] in SEALS)
            else:
                neg_all_fp = 0
                neg_hold_fp = 0

            # Exit stickiness: how long target remains active from exit_lo onwards
            sticky_ms = 0.0
            if is_pos:
                # check last time target is active in exit phase before first non-target
                # or total sticky frames? Let's match LiveCompare compare-summary definition:
                # sticky frames where state == target during Exit
                sticky_frames = [r for r in exit_rows if r["state"] == target]
                # continuous from exit_lo
                cont_end = exit_lo
                for r in exit_rows:
                    if r["state"] == target:
                        cont_end = r["time"]
                    else:
                        break
                sticky_ms = max(0.0, (cont_end - exit_lo) * 1000.0) if (exit_rows and exit_rows[0]["state"] == target) else 0.0
                sticky_total_frames = len(sticky_frames)
            else:
                sticky_total_frames = 0

            results.append({
                "session": sdir.name, "trial": tid, "target": target, "is_pos": is_pos,
                "holdFrames": len(hold_rows), "holdHit": hold_hit, "stableOk": stable_ok,
                "strictOk": strict_ok, "premature": len(premature), "wrongEdges": len(wrong_edges),
                "neutFpFrames": neut_fp_frames, "negAllFpFrames": neg_all_fp, "negHoldFpFrames": neg_hold_fp,
                "exitStickyMs": sticky_ms, "exitStickyFrames": sticky_total_frames,
            })

    pos = [r for r in results if r["is_pos"]]
    neg = [r for r in results if not r["is_pos"]]
    return {
        "name": name, "split": split,
        "posTrials": len(pos),
        "holdPct": round(100.0 * sum(r["holdHit"] for r in pos) / max(1, sum(r["holdFrames"] for r in pos)), 2),
        "stable18s": f"{sum(r['stableOk'] for r in pos)}/{len(pos)}",
        "strictFirst": f"{sum(r['strictOk'] for r in pos)}/{len(pos)}",
        "prematurePos": sum(r["premature"] > 0 for r in pos),
        "wrongEdgesPos": sum(r["wrongEdges"] for r in pos),
        "neutralFpTrials": sum(r["neutFpFrames"] > 0 for r in results),
        "neutralFpFrames": sum(r["neutFpFrames"] for r in results),
        "negTrialsFp": sum(r["negAllFpFrames"] > 0 for r in neg),
        "negHoldFpFrames": sum(r["negHoldFpFrames"] for r in neg),
        "exitStickyMeanMs": round(float(np.mean([r["exitStickyMs"] for r in pos])), 1) if pos else 0.0,
        "exitStickyMaxMs": round(float(np.max([r["exitStickyMs"] for r in pos])), 1) if pos else 0.0,
        "exitStickyFramesTotal": sum(r["exitStickyFrames"] for r in pos),
    }


if __name__ == "__main__":
    m1 = json.loads((REPO / "Library/SealCalibration1128/LearnedExperiment/model.json").read_text("utf-8-sig"))
    m2 = json.loads((REPO / "Library/SealCalibration1128/LearnedExperiment/Iteration2/visual-bd1c36d239b7/qa-model.json").read_text("utf-8-sig"))

    for label, mod, kind in [("Codex Learned V1", m1, "v1"), ("Codex Learned V2", m2, "v2")]:
        r_fn, s_fn = make_learned_runner(mod, kind)
        b = eval_blind_75(label, r_fn, s_fn)
        print("BLIND75:", json.dumps(b, ensure_ascii=False))
        for sp in ("s1", "s2", "all"):
            lv = eval_live_28(label, r_fn, s_fn, split=sp)
            print("LIVE28 :", json.dumps(lv, ensure_ascii=False))
