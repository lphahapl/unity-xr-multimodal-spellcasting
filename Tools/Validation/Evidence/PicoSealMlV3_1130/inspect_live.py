import json
from pathlib import Path

base = Path(r"D:\UnityProjects\NarutoVR-PICO\Library\SealCalibration1128\LiveCompare0117\CompareSessions")
for sdir in sorted(base.iterdir()):
    print("=== SESSION:", sdir.name)
    ev = [json.loads(l) for l in (sdir / "events.jsonl").open(encoding="utf-8-sig") if l.strip()]
    trials = {}
    for e in ev:
        if e["trial"] == 0:
            continue
        t = trials.setdefault(e["trial"], {
            "target": e["target"], "mode": e["engineMode"], "round": e["round"],
            "file": "", "phases": {}
        })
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
        hf = sdir / t["file"]
        rows = [json.loads(l) for l in hf.open(encoding="utf-8-sig") if l.strip()]
        t0, t1 = t.get("start", rows[0]["time"]), t.get("end", rows[-1]["time"])
        ph = {k: (round(v[0] - t0, 3), round((v[1] or t1) - t0, 3)) for k, v in t["phases"].items()}
        print(f"  T{tid:02d} R{t['round']} {t['mode']} {t['target']:12s} rows={len(rows):3d} dur={t1-t0:.2f}s phases={ph}")
