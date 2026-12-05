"""Offline observation of startup provenance, hand timing, and loss. All cases are synthetic.
Use --baseline only when intentionally preserving the original verifier output before the fix.
"""
from pathlib import Path
from tempfile import TemporaryDirectory
import argparse
import hashlib
import json

from run_selftest import HERE, TEST_ROOT, SOURCE, change, hand, make, v

PENDING = "OpenXR / XR Hands / 尚未初始化"


def source_loss_cases(baseline):
    cases = {}
    with TemporaryDirectory(prefix="source-loss-", dir=TEST_ROOT) as tmp:
        data = Path(tmp)
        make(data)
        def run(name, index=1, phase="Hold"):
            result = v.verify(data)
            item = result["trials"][index-1]
            attempt = item["attempts"][-1]
            stat = next(s for s in attempt["phases"] if s["phase"] == phase)
            cases[name] = {
                "status": result["status"], "trialFilesComplete": item["trialFilesComplete"],
                "warnings": result.get("warnings", {}), "issues": result["issues"], "attemptIssues": attempt["errors"],
                "phase": phase, **{k: stat.get(k) for k in ("rows", "joined", "usableFrames", "observedFraction",
                     "current", "missingCurrent", "longestContinuousObservedSeconds", "observationStatus",
                     "bothCurrentOverSkewRows", "maxBothCurrentSkewSeconds", "neitherCurrentRows")},
            }
            return result
        def msource(source):
            change(data / "session.json", lambda rows: rows[0].update(source=source))

        msource(PENDING)
        healthy = run("startup-before-runtime_all-raw-PICO")
        t = next(t for t in healthy["trials"] if t["target"] == "律印")
        n = t["trial"]
        raw = data / t["attempts"][0]["raw"]
        feats = data / t["attempts"][0]["features"]
        raw_good, feat_good = raw.read_bytes(), feats.read_bytes()
        change(raw, lambda rows: rows[0].update(source="OpenXR / XR Hands / SteamVR/OpenXR"))
        run("startup-before-runtime_mixed-raw-source", n)
        raw.write_bytes(raw_good)
        msource("OpenXR / XR Hands / SteamVR/OpenXR")
        run("contradictory-session_all-raw-PICO", n)
        msource(SOURCE)
        def skew(rows, seconds):
            for r in rows:
                if r["label"] == "律印":
                    r["right"]["observedAt"] = round(r["time"]-seconds, 4)
        def without_pair_features(rows):
            for r in rows:
                if r["label"] == "律印":
                    for f in r["features"]:
                        if f["id"].startswith("Both."):
                            f.update(valid=False, highConfidence=False, value=0)
        change(raw, lambda rows: skew(rows, .055))
        run("two-hands-55ms-skew", n)
        raw.write_bytes(raw_good)
        change(raw, lambda rows: skew(rows, .075))
        change(feats, without_pair_features)
        run("two-hands-75ms-skew", n)
        raw.write_bytes(raw_good)
        feats.write_bytes(feat_good)

        h = next(t for t in healthy["trials"] if t["target"] == "衡印" and t["repetition"] == 2)
        nr = h["trial"]
        rr = data / h["attempts"][0]["raw"]
        ff = data / h["attempts"][0]["features"]
        ev = data / "events.jsonl"
        def lose(rows):
            for r in rows:
                if r["label"] == "covered/衡印":
                    r["right"] = hand(r["time"], r["right"]["version"], False)
        def lose_features(rows):
            for r in rows:
                if r["label"] == "covered/衡印":
                    for f in r["features"]:
                        f.update(valid=False, highConfidence=False, value=0)
        def change_cover_counts(rows):
            for e in rows:
                if e["trial"] == nr and e.get("phase") == "Cover" and e["action"] == "phase-end":
                    e["rightValid"] = 0
        change(rr, lose)
        change(ff, lose_features)
        change(ev, change_cover_counts)
        run("cover-both-lost-with-raw", nr, "Cover")
        for path in [rr, ff]:
            change(path, lambda rows: rows.__setitem__(slice(None), [r for r in rows if r["label"] != "covered/衡印"]))
        def remove_cover_counts(rows):
            passed = False
            for e in rows:
                if e["trial"] != nr:
                    continue
                if e.get("phase") == "Cover" and e["action"] == "phase-end":
                    passed = True
                if passed:
                    e["rows"] -= 8
        change(ev, remove_cover_counts)
        run("cover-zero-raw-and-zero-feature-rows", nr, "Cover")
        if not baseline:
            # Regenerate the clean fixture before testing the same losses in a positive Hold.
            make(data)
            def lose_positive(rows):
                for row in rows:
                    if row["label"] == "律印":
                        for side in ("left", "right"):
                            row[side] = hand(row["time"], row[side]["version"], False)
            def invalidate_positive(rows):
                for row in rows:
                    if row["label"] == "律印":
                        for f in row["features"]:
                            f.update(valid=False, highConfidence=False, value=0)
            def truthful_counts(rows):
                for e in rows:
                    if e["trial"] == n and e.get("phase") == "Hold" and e["action"] == "phase-end":
                        e.update(leftValid=0, rightValid=0, bothValid=0)
            change(raw, lose_positive)
            change(feats, invalidate_positive)
            change(ev, truthful_counts)
            run("positive-hold-both-lost-with-raw", n)
            for path in [raw, feats]:
                change(path, lambda rows: rows.__setitem__(slice(None), [r for r in rows if r["label"] != "律印"]))
            def zero_positive_rows(rows):
                passed = False
                for e in rows:
                    if e["trial"] == n:
                        if e.get("phase") == "Hold" and e["action"] == "phase-end":
                            passed = True
                        if passed:
                            e["rows"] -= 8
            change(ev, zero_positive_rows)
            run("positive-hold-zero-rows", n)
    out = {"syntheticOnly": True, "verifierSha256": hashlib.sha256((HERE.parent/"verify_capture.py").read_bytes()).hexdigest(), "cases": cases}
    if not baseline:
        good = {"startup-before-runtime_all-raw-PICO", "two-hands-55ms-skew", "cover-both-lost-with-raw"}
        for name, case in cases.items():
            assert (case["status"] == "COMPLETE") == (name in good), (name, case)
        assert cases["startup-before-runtime_all-raw-PICO"]["warnings"], cases
        assert cases["two-hands-75ms-skew"]["bothCurrentOverSkewRows"] == 8
        assert cases["cover-both-lost-with-raw"]["neitherCurrentRows"] == 8
        assert cases["cover-zero-raw-and-zero-feature-rows"]["observationStatus"] == "NO_RECORDED_FRAMES"
        assert cases["positive-hold-both-lost-with-raw"]["neitherCurrentRows"] == 8
        assert cases["positive-hold-zero-rows"]["observationStatus"] == "NO_RECORDED_FRAMES"
    return out


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--baseline", action="store_true")
    args = parser.parse_args()
    out = source_loss_cases(args.baseline)
    dest = HERE / ("source-loss-baseline.json" if args.baseline else "source-loss-result.json")
    if args.baseline and dest.exists():
        parser.error("baseline evidence already exists")
    dest.write_text(json.dumps(out, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")
    for key, case in out["cases"].items():
        print(key, case["status"], case["joined"], case["usableFrames"])

