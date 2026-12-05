"""Check the actual Unity writer's reported row pair without treating probe data as headset trials."""
import argparse
from collections import Counter
import hashlib
from itertools import zip_longest
import json
from pathlib import Path

from run_selftest import HERE, ROOT, v


def read_path(x):
    p = (ROOT / x).resolve()
    if ROOT not in p.parents:
        raise ValueError(f"Expected a path under {ROOT}: {p}")
    return p


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def verify_probe(report, version, raw_override, feature_override):
    meta = json.loads(report.read_text(encoding="utf-8-sig"))
    raw = read_path(raw_override or meta.get("raw_path") or meta["raw"]["path"])
    feature = read_path(feature_override or (raw.with_suffix(".features.jsonl") if "raw_path" in meta else meta["features"]["path"]))
    groups = {"left": {}, "right": {}}
    iss = v.Issues()
    rows = 0
    aliases = Counter()
    for i, (a, b) in enumerate(zip_longest(v.lines(raw, iss), v.lines(feature, iss)), 1):
        assert a and b and a["time"] == b["time"] and a["label"] == b["label"]
        for side in ("left", "right"):
            assert b[side + "Version"] == a[side]["version"]
            if version == 2:
                v.provider_hand(a[side], side, groups[side], iss, str(i))
        ids = []
        for f in b["features"]:
            fid = v.feature_id(f["id"])
            ids.append(fid)
            if fid != f["id"]:
                aliases[f["id"]] += 1
            assert f["unit"] == v.UNITS[fid] and v.number(f["value"])
        assert len(ids) == len(v.FEATURES) and set(ids) == v.FEATURES
        rows = i
    assert rows and not iss.counts, iss.report()
    for path, key in ((raw, "raw"), (feature, "features")):
        entry = meta.get(key)
        if isinstance(entry, dict) and entry.get("sha256"):
            assert sha(path) == entry["sha256"], key
        expected = meta.get("raw_sha256" if key == "raw" else "sidecar_sha256")
        if expected:
            assert sha(path) == expected, key
    return {"scope": "Readback of Unity writer probe only. No live headset trials or accuracy measurement.",
            "report": str(report.relative_to(ROOT)), "reportSha256": sha(report), "verifierSha256": sha(HERE.parent/"verify_capture.py"),
            "raw": str(raw.relative_to(ROOT)), "rawSha256": sha(raw), "features": str(feature.relative_to(ROOT)), "featureSha256": sha(feature),
            "protocol": version, "joinedRows": rows, "uniqueCanonicalFeatureIdsPerRow": len(v.FEATURES), "originalAliasCounts": aliases,
            "providerStates": {side: d.get("sampleStates", {}) for side, d in groups.items()}, "result": "PASS"}


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("version", choices=[1, 2], type=int)
    p.add_argument("report", type=Path)
    p.add_argument("--raw")
    p.add_argument("--features")
    args = p.parse_args()
    result = verify_probe(read_path(args.report), args.version, args.raw, args.features)
    dest = HERE / f"writer-schema-v{args.version}.json"
    dest.write_text(json.dumps(result, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")
    print(f'Unity writer probe v{args.version}: {result["joinedRows"]} paired rows, {len(v.FEATURES)} features per row, PASS')

