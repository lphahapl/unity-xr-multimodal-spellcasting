"""Fast cached evaluator across dev63, live28, and blind75_eval_only.
Reconstructs exact anonymous causal views from cached arrays (zero JSON I/O).
"""
import json
import math
import sys
import time
from collections import Counter
from pathlib import Path
import numpy as np

REPO = Path(r"D:\UnityProjects\NarutoVR-PICO")
CACHE_DIR = REPO / "Library/SealCalibration1128/LearnedV3/cache"
QA_JOINT = REPO / "Library/SealCalibration1128/IndependentP01P02QA/joint"
LEARNED_SRC = REPO / "Tools/Validation/Evidence/PicoSealCalibration1128/tuning/learned"
sys.path.insert(0, str(QA_JOINT))
sys.path.insert(0, str(LEARNED_SRC))
sys.path.insert(0, str(LEARNED_SRC / "iteration2"))

import trace_score as ts
import runtime as rt1
import candidate as rt2

CLASSES = rt1.CLASSES
SEALS = ts.SEALS


def iter_views(npz, prefix):
    times_rel = npz[f"{prefix}_times_rel"]
    pos = npz[f"{prefix}_pos"]
    valid = npz[f"{prefix}_valid"]
    flags = npz[f"{prefix}_flags"]
    versions = npz[f"{prefix}_versions"]
    stamps = npz[f"{prefix}_stamps_rel"]
    fids = npz[f"{prefix}_frame_ids"]
    times_abs = npz[f"{prefix}_times_abs"]
    n = len(times_rel)
    views = []
    for i in range(n):
        v = {"time": float(times_rel[i])}
        for si, side in enumerate(("left", "right")):
            fl = flags[i, si]
            val = valid[i, si]
            p_si = pos[i, si]
            v[side] = {
                "connected": bool(fl[0]),
                "tracked": bool(fl[1]),
                "fresh": bool(fl[2]),
                "version": int(versions[i, si]),
                "observedAt": float(stamps[i, si]),
                "jointValid": [bool(x) for x in val],
                "joints": [{"position": {"x": float(p_si[j, 0]), "y": float(p_si[j, 1]), "z": float(p_si[j, 2])}} for j in range(26)],
            }
        views.append((int(fids[i]), float(times_abs[i]), v))
    return views


def run_trace_on_slice(npz, prefix, reset_fn, step_fn, sample_id, expected_sha=None):
    reset_fn()
    rows = []
    for fid, t_abs, view in iter_views(npz, prefix):
        out = step_fn(view)
        rows.append((fid, t_abs, out["state"], out["edge"], out.get("decision", ts.decision_for(out["state"]))))
    return rows


def make_learned_runner(model_dict, kind="v2"):
    holder = [None]
    def reset():
        holder[0] = rt1.Stream(model_dict) if kind == "v1" else rt2.Candidate(model_dict)
    def step(view):
        v = holder[0].step(view)
        active = v["active"]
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
        return {"state": st, "edge": edge, "decision": dec}
    return reset, step


def make_axis_from_cache(npz, prefix, start, end, ignored, left_only):
    times = npz[f"{prefix}_times_abs"].tolist()
    expires = npz[f"{prefix}_obs_until_left" if left_only else f"{prefix}_obs_until_both"].tolist()
    points = {start, end}
    points.update(times)
    points.update(x for x in expires if start < x < end)
    for lo, hi in ignored:
        points.update((lo, hi))
    ordered = sorted(points)
    from bisect import bisect_right
    spans = []
    for a, b in zip(ordered, ordered[1:]):
        mid = (a + b) / 2
        i = bisect_right(times, mid) - 1
        status = "ignored" if any(lo <= mid < hi for lo, hi in ignored) else ("observable" if i >= 0 and mid < expires[i] else "unknown")
        spans.append((a, b, i, status))
    return spans


def eval_dev63(name, reset_fn=None, step_fn=None, array_runner=None):
    npz = np.load(CACHE_DIR / "dev63.npz")
    meta = json.loads((CACHE_DIR / "dev63_meta.json").read_text("utf8"))
    pos_trials = []
    neg_trials = []
    ver_cm = np.zeros((6, 7), dtype=np.int64)
    weak_cm = np.zeros((6, 7), dtype=np.int64)

    for m in meta:
        idx = m["idx"]
        if array_runner is not None:
            rows = array_runner(npz, str(idx), m)
        else:
            rows = run_trace_on_slice(npz, str(idx), reset_fn, step_fn, m["id"])
        times_rel = npz[f"{idx}_times_rel"]
        y = npz[f"{idx}_y"]
        s = npz[f"{idx}_s"]
        states = [r[2] for r in rows]
        edges = [{"time": r[1] - m["start"], "key": r[3]} for r in rows if r[3]]

        # confusion matrices
        dec_idx = np.array([CLASSES.index(st) if st in CLASSES else (0 if st == "" else 6) for st in states], dtype=np.int64)
        for flag, cm in ((2, ver_cm), (1, weak_cm)):
            mask = (s == flag) & (y >= 0)
            if mask.any():
                np.add.at(cm, (y[mask], dec_idx[mask]), 1)

        target_name = m["expected"]
        if target_name in SEALS:
            ent = m["enter"]
            cov = m["cover"]
            hold_lo = m["hold"] + 0.300
            hold_hi = min(m["cover"], m["hold"] + 2.100)
            premature = [e for e in edges if e["time"] < ent - 1e-5]
            in_win = [e for e in edges if ent - 1e-5 <= e["time"] < cov - 1e-5]
            strict = bool(not premature and in_win and in_win[0]["key"] == target_name)
            wrong = sum(1 for e in in_win if e["key"] != target_name)
            dups = max(0, sum(1 for e in in_win if e["key"] == target_name) - 1)
            # stable 1.8s check on frames
            hmask = (times_rel >= hold_lo) & (times_rel < hold_hi)
            stable = bool((hold_hi - hold_lo >= 1.799) and hmask.any() and all(states[j] == target_name for j in np.flatnonzero(hmask)))
            hold_hit = sum(1 for j in np.flatnonzero(hmask) if states[j] == target_name)
            pos_trials.append((m, strict, stable, dups, wrong, hold_hit, int(hmask.sum())))
        else:
            all_fp = sum(1 for st in states if st in SEALS)
            hmask = (times_rel >= m["hold"] + 0.300) & (times_rel < min(m["cover"], m["hold"] + 2.100))
            hold_fp = sum(1 for j in np.flatnonzero(hmask) if states[j] in SEALS)
            neg_trials.append((m, all_fp, hold_fp))

    std = [x for x in pos_trials if x[0]["kind"] == "standard"]
    # first attempt per (person, trial)
    first_map = {}
    for x in std:
        k = (x[0]["person"], x[0]["trial"])
        first_map.setdefault(k, x)
    first_std = list(first_map.values())

    return {
        "name": name,
        "stdFirst": len(first_std),
        "strictFirst": sum(x[1] for x in first_std),
        "stable18s": sum(x[2] for x in first_std),
        "holdPct": round(100.0 * sum(x[5] for x in pos_trials) / max(1, sum(x[6] for x in pos_trials)), 2),
        "duplicateEntries": sum(x[3] for x in pos_trials),
        "wrongEntries": sum(x[4] for x in pos_trials),
        "negAllFpTrials": sum(x[1] > 0 for x in neg_trials),
        "negHoldFpTrials": sum(x[2] > 0 for x in neg_trials),
        "negTotal": len(neg_trials),
        "verifiedNoSealFpFrames": int(ver_cm[0, 1:6].sum()),
        "verifiedNoSealTotalFrames": int(ver_cm[0].sum()),
    }


def eval_blind75(name, reset_fn=None, step_fn=None, array_runner=None):
    npz = np.load(CACHE_DIR / "blind75_eval_only.npz")
    meta = json.loads((CACHE_DIR / "blind75_meta_eval_only.json").read_text("utf8"))
    scored = []
    for a in meta:
        idx = a["idx"]
        if array_runner is not None:
            rows = array_runner(npz, str(idx), a)
        else:
            rows = run_trace_on_slice(npz, str(idx), reset_fn, step_fn, a["sampleId"])
        # Format into trace_score inputs
        fids = npz[f"{idx}_frame_ids"]
        t_abs = npz[f"{idx}_times_abs"]
        obs_both = npz[f"{idx}_obs_until_both"]
        obs_left = npz[f"{idx}_obs_until_left"]
        trace = [(st, ed, dec) for _, _, st, ed, dec in rows]
        ignored = a["ignoreIntervals"]
        phases = {k: tuple(v) for k, v in a["phases"].items()}
        axes = {
            False: make_axis_from_cache(npz, str(idx), a["start"], a["end"], ignored, False),
            True: make_axis_from_cache(npz, str(idx), a["start"], a["end"], ignored, True),
        }
        # Score identical to trace_score.score_stream
        target = a["target"]
        positive = target in SEALS
        start, end = a["start"], a["end"]
        cold = a["kind"] == "heng-covered-entry"
        enter, hold = ("CoveredEnter", "CoveredHold") if cold else ("Enter", "Hold")
        e = phases.get(enter)
        h = phases.get(hold)
        stop = phases.get("Reveal" if cold else "Cover", phases.get("Exit", (end, end)))[0]
        edges = []
        for j, (fid, ts_val, st, key, dec) in enumerate(rows):
            if not key:
                continue
            exp_t = obs_left[j] if key == "衡印" else obs_both[j]
            status = "ignored" if any(lo <= ts_val < hi for lo, hi in ignored) else ("observable" if exp_t > ts_val else "unknown")
            edges.append(dict(frameId=int(fid), time=float(ts_val), key=key, observation=status,
                              fromEntryMs=ts.seconds_ms(ts_val - e[0]) if e else None))

        neg_win = {}
        for ph, bounds in phases.items():
            if ph == "Hold" and not positive:
                neg_win[ph] = {s: ts.negative_window(axes[s == "衡印"], trace, bounds, s, edges) for s in ts.EMISSIONS}
        verified_out = [
            dict(start=lo, end=hi, perSeal={s: ts.negative_window(axes[s == "衡印"], trace, (lo, hi), s, edges) for s in ts.EMISSIONS})
            for lo, hi in a["verifiedNoSealUnion"]
        ]
        sc = {"edges": edges, "negativeWindows": neg_win, "verifiedNoSeal": verified_out}
        if positive:
            axis = axes[target == "衡印"]
            eligible = [x for x in edges if x["observation"] != "ignored"]
            premature = [x for x in eligible if x["time"] < (e[0] if e else end)]
            initial = [x for x in eligible if e and e[0] <= x["time"] < stop]
            first = initial[0] if initial else None
            at_entry = ts.active_before(axis, trace, e[0], target) if e else None
            strict_b = bool(e and not premature and at_entry != "active" and first and first["key"] == target)
            win_exp = ts.exposure(axis, trace, e[0], stop, target) if e else None
            if not e:
                status = "no-cue"
            elif premature or at_entry == "active" or (first and first["key"] != target):
                status = "failed"
            elif strict_b:
                status = "passed" if first["observation"] == "observable" else "unobservable"
            elif win_exp["observableMs"] == 0 and win_exp["unknownMs"] == 0:
                status = "ignored" if win_exp["ignoredMs"] else "truncated"
            elif win_exp["ignoredMs"]:
                status = "ignored-part"
            elif win_exp["unknownMs"]:
                status = "unobservable"
            elif not h or a["terminal"] != "trial-complete":
                status = "truncated"
            else:
                status = "failed"
            hold_exp = ts.exposure(axis, trace, *phases[hold], target) if hold in phases else None
            sc.update(
                strictFirst=status,
                premature=premature,
                wrong=[x for x in initial if x["key"] != target],
                duplicateTargetEdges=max(0, sum(x["key"] == target for x in initial) - 1),
                actualHoldTarget=(bool(hold_exp["targetMs"]) if hold_exp and hold_exp["observableMs"] else None),
                stable=ts.stable(axis, trace, h[0] if h else None, h[1] if h else end, target, edges),
                release=ts.exit_detail(axis, trace, phases["Exit"][0] if "Exit" in phases else None, end, target),
            )
        scored.append((a, sc))

    pos_all = [(a, sc) for a, sc in scored if a["target"] in SEALS]
    std = [(a, sc) for a, sc in pos_all if a["kind"] == "standard"]
    trials = {}
    for a, sc in std:
        trials.setdefault(a["logicalTrialId"], []).append((a, sc))
    first_std = [next((x for x in lst if x[0]["entryCue"] is not None), lst[0]) for lst in trials.values()]
    strict = sum(sc["strictFirst"] == "passed" for _, sc in first_std)
    stable = sum(sc["stable"]["status"] == "passed" for _, sc in first_std)
    dups = sum(sc["duplicateTargetEdges"] for _, sc in pos_all)
    premature_cnt = sum(len(sc["premature"]) for _, sc in pos_all)
    wrong_cnt = sum(len(sc["wrong"]) for _, sc in pos_all)

    # Equal person x seal percent
    cell_first, cell_stable = [], []
    for who in ("P01", "P02", "P03"):
        for seal in SEALS:
            sub = [sc for a, sc in first_std if a["participant"] == who and a["target"] == seal]
            if sub:
                cell_first.append(sum(sc["strictFirst"] == "passed" for sc in sub) / len(sub))
                cell_stable.append(sum(sc["stable"]["status"] == "passed" for sc in sub) / len(sub))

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

    neg_trials = [(a, sc) for a, sc in scored if a["target"] not in SEALS]
    neg_fp_attempts = 0
    neg_fp_ms = 0.0
    for a, sc in neg_trials:
        hw = sc["negativeWindows"].get("Hold", {})
        if any(v.get("affectedObservableAttempt") for v in hw.values()):
            neg_fp_attempts += 1
        neg_fp_ms += sum(v.get("targetRawSeconds", 0.0) for v in hw.values()) * 1000.0

    p03_r1 = [x for x in scored if x[0]["participant"] == "P03" and x[0]["round"] == 1 and x[0]["target"] in SEALS and x[0]["entryCue"] is not None]
    p03_first = {}
    for a, sc in sorted(p03_r1, key=lambda x: (x[0]["segmentOrder"], x[0]["start"], x[0]["trial"], x[0]["attempt"])):
        p03_first.setdefault(a["target"], (a, sc))

    by_person = {}
    for who in ("P01", "P02", "P03"):
        p_first = [x for x in first_std if x[0]["participant"] == who]
        by_person[who] = {
            "denom": len(p_first),
            "strict": sum(sc["strictFirst"] == "passed" for _, sc in p_first),
            "stable": sum(sc["stable"]["status"] == "passed" for _, sc in p_first),
        }

    # Release sticky count
    sticky_assess = sum(sc["release"].get("sticky150") is not None for _, sc in pos_all)
    sticky_cnt = sum(sc["release"].get("sticky150") is True for _, sc in pos_all)

    return {
        "name": name,
        "stdDenom": len(first_std),
        "strictFirst": strict,
        "stableHold": stable,
        "eqFirstPct": round(100.0 * sum(cell_first) / len(cell_first), 2),
        "eqStablePct": round(100.0 * sum(cell_stable) / len(cell_stable), 2),
        "duplicateEntries": dups,
        "prematureEntries": premature_cnt,
        "wrongSealEntries": wrong_cnt,
        "verifiedNoSeal": {
            "valid": vn_count, "affected": vn_affected, "enterEvents": vn_entries,
            "activeMs": round(vn_active * 1000, 1), "abstainedMs": round(vn_abstained * 1000, 1),
        },
        "intentNegativesHold": {"total": len(neg_trials), "affected": neg_fp_attempts, "activeMs": round(neg_fp_ms, 1)},
        "p03First5": {
            "strict": sum(sc["strictFirst"] == "passed" for _, sc in p03_first.values()),
            "holdSeen": sum(sc["actualHoldTarget"] is True for _, sc in p03_first.values()),
            "denom": len(p03_first),
        },
        "exitSticky150": f"{sticky_cnt}/{sticky_assess}",
        "byPerson": by_person,
    }


def eval_live28(name, reset_fn=None, step_fn=None, array_runner=None, split="all"):
    npz = np.load(CACHE_DIR / "live28.npz", allow_pickle=True)
    meta = json.loads((CACHE_DIR / "live28_meta.json").read_text("utf8"))
    if split == "s1":
        meta = [m for m in meta if m["session_idx"] == 0]
    elif split == "s2":
        meta = [m for m in meta if m["session_idx"] == 1]

    results = []
    for m in meta:
        idx = m["idx"]
        if array_runner is not None:
            rows = array_runner(npz, str(idx), m)
        else:
            rows = run_trace_on_slice(npz, str(idx), reset_fn, step_fn, f"{m['session']}.{m['trial']}")
        t_rel = npz[f"{idx}_times_rel"]
        ph = m["phases_rel"]
        hold_lo, hold_hi = ph["Hold"]
        enter_lo = ph["Enter"][0]
        exit_lo = ph["Exit"][0]
        neut_lo, neut_hi = ph["Neutral"]
        target = m["target"]
        is_pos = target in SEALS

        hold_idx = np.flatnonzero((t_rel >= hold_lo) & (t_rel < hold_hi))
        neut_idx = np.flatnonzero((t_rel >= neut_lo) & (t_rel < neut_hi))
        exit_idx = np.flatnonzero(t_rel >= exit_lo)
        stb_idx = np.flatnonzero((t_rel >= hold_lo + 0.300) & (t_rel < min(hold_hi, hold_lo + 2.100)))

        states = [r[2] for r in rows]
        edges = [(r[1] - m["start"], r[3]) for r in rows if r[3]]

        hold_hit = sum(1 for j in hold_idx if states[j] == target) if is_pos else 0
        stable_ok = bool(is_pos and len(stb_idx) > 0 and all(states[j] == target for j in stb_idx))
        premature = [e for e in edges if e[0] < enter_lo]
        win_edges = [e for e in edges if enter_lo <= e[0] < hold_hi]
        strict_ok = bool(is_pos and not premature and win_edges and win_edges[0][1] == target)
        wrong_edges = [e for e in win_edges if e[1] != target] if is_pos else []

        neut_fp = sum(1 for j in neut_idx if states[j] in SEALS)
        neg_all_fp = sum(1 for st in states if st in SEALS) if not is_pos else 0
        neg_hold_fp = sum(1 for j in hold_idx if states[j] in SEALS) if not is_pos else 0

        sticky_ms = 0.0
        if is_pos and len(exit_idx) > 0 and states[exit_idx[0]] == target:
            cont_end = t_rel[exit_idx[0]]
            for j in exit_idx:
                if states[j] == target:
                    cont_end = t_rel[j]
                else:
                    break
            sticky_ms = max(0.0, (float(cont_end) - exit_lo) * 1000.0)

        results.append({
            "session_idx": m["session_idx"], "trial": m["trial"], "target": target, "is_pos": is_pos,
            "holdFrames": len(hold_idx), "holdHit": hold_hit, "stableOk": stable_ok,
            "strictOk": strict_ok, "premature": len(premature), "wrongEdges": len(wrong_edges),
            "neutFpFrames": neut_fp, "negAllFpFrames": neg_all_fp, "negHoldFpFrames": neg_hold_fp,
            "exitStickyMs": sticky_ms,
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
        "negTrialsFp": f"{sum(r['negAllFpFrames'] > 0 for r in neg)}/{len(neg)}",
        "negHoldFpTrials": f"{sum(r['negHoldFpFrames'] > 0 for r in neg)}/{len(neg)}",
        "exitStickyMeanMs": round(float(np.mean([r["exitStickyMs"] for r in pos])), 1) if pos else 0.0,
        "exitStickyMaxMs": round(float(np.max([r["exitStickyMs"] for r in pos])), 1) if pos else 0.0,
    }


if __name__ == "__main__":
    t0 = time.perf_counter()
    m1 = json.loads((REPO / "Library/SealCalibration1128/LearnedExperiment/model.json").read_text("utf8"))
    m2 = json.loads((REPO / "Library/SealCalibration1128/LearnedExperiment/Iteration2/visual-bd1c36d239b7/qa-model.json").read_text("utf8"))
    for label, mod, kind in [("Codex Learned V1", m1, "v1"), ("Codex Learned V2", m2, "v2")]:
        r_fn, s_fn = make_learned_runner(mod, kind)
        print("DEV63  :", json.dumps(eval_dev63(label, r_fn, s_fn), ensure_ascii=False), flush=True)
        print("BLIND75:", json.dumps(eval_blind75(label, r_fn, s_fn), ensure_ascii=False), flush=True)
        for sp in ("s1", "s2", "all"):
            print("LIVE28 :", json.dumps(eval_live28(label, r_fn, s_fn, split=sp), ensure_ascii=False), flush=True)
    print(f"Elapsed: {time.perf_counter()-t0:.2f}s", flush=True)
