import json
from pathlib import Path
import numpy as np

SEALS = ("律印", "规印", "衡印", "矩印", "准印")
base = Path(r"D:\UnityProjects\NarutoVR-PICO\Library\SealCalibration1128\LiveCompare0117\CompareSessions")
sessions = sorted(base.iterdir())

def eval_telemetry(split="all"):
    sel = sessions if split == "all" else (sessions[:1] if split == "s1" else sessions[1:2])
    for mode in ("v2", "v3"):
        pos_trials = []
        neg_trials = []
        neut_fp_trials = 0
        neut_fp_frames = 0
        for sdir in sel:
            ev = [json.loads(l) for l in (sdir / "events.jsonl").open(encoding="utf-8-sig") if l.strip()]
            tel = [json.loads(l) for l in (sdir / "compare-telemetry.jsonl").open(encoding="utf-8-sig") if l.strip()]
            trials = {}
            for e in ev:
                if e["trial"] == 0: continue
                t = trials.setdefault(e["trial"], {"target": e["target"], "phases": {}})
                if e["action"] == "cue": t["phases"][e["phase"]] = [e["time"], None]
                elif e["action"] == "phase-end" and e["phase"] in t["phases"]: t["phases"][e["phase"]][1] = e["time"]
                elif e["action"] == "trial-start": t["start"] = e["time"]
                elif e["action"] == "trial-complete": t["end"] = e["time"]
            by_trial = {}
            for r in tel:
                by_trial.setdefault(r["trial"], []).append(r)
            for tid, t in sorted(trials.items()):
                rows = by_trial.get(tid, [])
                target = t["target"]
                is_pos = target in SEALS
                key_rec = f"{mode}Recognized"
                key_st = f"{mode}State"
                hold_rows = [r for r in rows if r["phase"] == "Hold"]
                neut_rows = [r for r in rows if r["phase"] == "Neutral"]
                enter_rows = [r for r in rows if r["phase"] == "Enter"]
                exit_rows = [r for r in rows if r["phase"] == "Exit"]
                nfp = sum(1 for r in neut_rows if r[key_rec] in SEALS)
                neut_fp_frames += nfp
                if nfp > 0:
                    neut_fp_trials += 1
                    print(f"  [NEUT FP] {mode} {sdir.name[-8:]} T{tid:02d} target={target} nfp={nfp}: {[(round(r['phaseElapsed'],2), r[key_rec]) for r in neut_rows if r[key_rec] in SEALS][:5]}")
                if is_pos:
                    hold_hit = sum(1 for r in hold_rows if r[key_rec] == target)
                    hold_lo = t["phases"]["Hold"][0]
                    stb_rows = [r for r in hold_rows if r["time"] >= hold_lo + 0.300 and r["time"] < hold_lo + 2.100]
                    stb_ok = bool(stb_rows and all(r[key_rec] == target for r in stb_rows))
                    # strictFirst: no rec in Neutral, first rec in Enter/Hold == target
                    premature = any(r[key_rec] in SEALS for r in neut_rows)
                    eh = [r[key_rec] for r in (enter_rows + hold_rows) if r[key_rec] in SEALS]
                    strict_ok = (not premature) and bool(eh) and eh[0] == target
                    # exit sticky ms
                    exit_lo = t["phases"]["Exit"][0]
                    cont_end = exit_lo
                    for r in exit_rows:
                        if r[key_rec] == target: cont_end = r["time"]
                        else: break
                    sticky_ms = max(0.0, (cont_end - exit_lo)*1000.0) if (exit_rows and exit_rows[0][key_rec] == target) else 0.0
                    pos_trials.append((hold_hit, len(hold_rows), stb_ok, strict_ok, sticky_ms))
                else:
                    neg_hold_fp = sum(1 for r in hold_rows if r[key_rec] in SEALS)
                    neg_all_fp = sum(1 for r in rows if r[key_rec] in SEALS)
                    neg_trials.append((neg_hold_fp, neg_all_fp))
        print(f"TELEMETRY {mode.upper()} split={split}: holdPct={100*sum(x[0] for x in pos_trials)/sum(x[1] for x in pos_trials):.2f}% stable={sum(x[2] for x in pos_trials)}/{len(pos_trials)} strict={sum(x[3] for x in pos_trials)}/{len(pos_trials)} neutFp={neut_fp_trials}({neut_fp_frames}f) negHoldFp={sum(x[0]>0 for x in neg_trials)}/{len(neg_trials)} negAllFp={sum(x[1]>0 for x in neg_trials)}/{len(neg_trials)} exitStickyMean={np.mean([x[4] for x in pos_trials]):.1f}ms max={np.max([x[4] for x in pos_trials]):.1f}ms")

for sp in ("s1", "s2", "all"):
    eval_telemetry(sp)
