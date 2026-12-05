#!/usr/bin/env python3
"""Pull and analyze PICO locomotion capture JSONL sessions.

Pulls logs from /sdcard/Android/data/com.narutovr.pico.capture/files/locomotion-capture/
via Unity SDK adb.exe (when --pull is passed) or reads local JSONL files, and computes
per-trial distributions plus optimal separation thresholds & margins for walk vs idle,
palm-up vs palm-down, sprint fist vs semi-curled negative samples, and open-hand stop.
"""

from __future__ import annotations

import argparse
import json
import math
import subprocess
import sys
from collections import Counter, defaultdict
from pathlib import Path
from typing import Any

DEFAULT_ADB = r"D:\unity_hub\6000.3.10f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
DEVICE_CAPTURE_DIR = "/sdcard/Android/data/com.narutovr.pico.capture/files/locomotion-capture"
DEFAULT_LOCAL_DIR = str(Path(__file__).resolve().parent.parent / "Logs" / "LocomotionCapture")

TRIAL_ORDER = [
    "idle_chest",
    "idle_waist",
    "idle_semi_curled",
    "walk_palm_up",
    "walk_palm_down",
    "sprint_point_to_fist_up",
    "sprint_point_to_fist_down",
    "stop_open_hand",
]

FINGER_NAMES = ["Index", "Middle", "Ring", "Pinky"]


def run_adb(adb_path: str, serial: str | None, args: list[str]) -> subprocess.CompletedProcess[str]:
    cmd = [adb_path]
    if serial:
        cmd += ["-s", serial]
    cmd += args
    return subprocess.run(cmd, capture_output=True, text=True, check=False)


def pull_from_device(adb_path: str, serial: str | None, out_dir: Path) -> list[Path]:
    if not Path(adb_path).exists():
        raise FileNotFoundError(f"adb.exe not found at: {adb_path}")
    out_dir.mkdir(parents=True, exist_ok=True)

    ls_res = run_adb(adb_path, serial, ["shell", "ls", "-1", DEVICE_CAPTURE_DIR])
    if ls_res.returncode != 0:
        raise RuntimeError(
            f"Failed to list {DEVICE_CAPTURE_DIR} on device.\n"
            f"stdout: {ls_res.stdout.strip()}\nstderr: {ls_res.stderr.strip()}"
        )

    files = [line.strip() for line in ls_res.stdout.splitlines() if line.strip().endswith(".jsonl")]
    if not files:
        print(f"No .jsonl files found in {DEVICE_CAPTURE_DIR}")
        return []

    pulled: list[Path] = []
    for fname in sorted(files):
        remote = f"{DEVICE_CAPTURE_DIR}/{fname}"
        local = out_dir / fname
        res = run_adb(adb_path, serial, ["pull", remote, str(local)])
        if res.returncode != 0:
            print(f"[WARN] Failed pulling {remote}: {res.stderr.strip()}", file=sys.stderr)
        else:
            print(f"Pulled: {local}")
            pulled.append(local)
    return pulled


def load_records(input_path: Path, include_prep: bool, all_attempts: bool) -> tuple[list[dict[str, Any]], dict[str, Any]]:
    if input_path.is_file():
        files = [input_path]
    elif input_path.is_dir():
        files = sorted(input_path.glob("*.jsonl"))
    else:
        raise FileNotFoundError(f"Input path does not exist: {input_path}")

    if not files:
        raise FileNotFoundError(f"No .jsonl files found under: {input_path}")

    raw_by_file: dict[str, list[dict[str, Any]]] = {}
    for fp in files:
        rows: list[dict[str, Any]] = []
        with fp.open("r", encoding="utf-8") as fh:
            for lineno, line in enumerate(fh, start=1):
                text = line.strip()
                if not text:
                    continue
                try:
                    rows.append(json.loads(text))
                except json.JSONDecodeError as exc:
                    print(f"[WARN] {fp.name}:{lineno} invalid JSON skipped: {exc}", file=sys.stderr)
        if rows:
            raw_by_file[fp.name] = rows

    # Keep only latest attempt per (file, trialIndex) unless --all-attempts is set
    max_attempt: dict[tuple[str, int], int] = {}
    for fname, rows in raw_by_file.items():
        for r in rows:
            key = (fname, int(r.get("trialIndex", 0)))
            att = int(r.get("attempt", 1))
            if att > max_attempt.get(key, 0):
                max_attempt[key] = att

    selected: list[dict[str, Any]] = []
    session_meta: dict[str, Any] = {}
    for fname, rows in raw_by_file.items():
        timestamps = [float(r["timestamp"]) for r in rows if isinstance(r.get("timestamp"), (int, float))]
        dt = (max(timestamps) - min(timestamps)) if len(timestamps) >= 2 else 0.0
        hz = (len(rows) - 1) / dt if dt > 0 else 0.0
        session_meta[fname] = {"raw_rows": len(rows), "duration_s": round(dt, 2), "avg_hz": round(hz, 1)}

        for r in rows:
            phase = r.get("trialPhase", "record")
            if not include_prep and phase != "record":
                continue
            key = (fname, int(r.get("trialIndex", 0)))
            att = int(r.get("attempt", 1))
            if not all_attempts and att != max_attempt.get(key, att):
                continue
            selected.append(r)

    return selected, session_meta


def quantile(sorted_vals: list[float], q: float) -> float:
    if not sorted_vals:
        return math.nan
    if len(sorted_vals) == 1:
        return sorted_vals[0]
    pos = q * (len(sorted_vals) - 1)
    lo = int(math.floor(pos))
    hi = int(math.ceil(pos))
    if lo == hi:
        return sorted_vals[lo]
    frac = pos - lo
    return sorted_vals[lo] * (1.0 - frac) + sorted_vals[hi] * frac


def summarize_values(vals: list[float]) -> dict[str, float] | None:
    clean = sorted(v for v in vals if isinstance(v, (int, float)) and math.isfinite(v))
    if not clean:
        return None
    return {
        "n": len(clean),
        "min": clean[0],
        "p05": quantile(clean, 0.05),
        "p25": quantile(clean, 0.25),
        "p50": quantile(clean, 0.50),
        "p75": quantile(clean, 0.75),
        "p95": quantile(clean, 0.95),
        "max": clean[-1],
    }


def fmt_stats(stats: dict[str, float] | None, unit: str = "") -> str:
    if not stats:
        return "no valid samples"
    return (
        f"n={stats['n']} p05={stats['p05']:.1f}{unit} p50={stats['p50']:.1f}{unit} "
        f"p95={stats['p95']:.1f}{unit} [min={stats['min']:.1f}, max={stats['max']:.1f}]"
    )


def best_threshold(pos_vals: list[float], neg_vals: list[float], pos_label: str, neg_label: str) -> dict[str, Any] | None:
    """Find optimal 1D threshold maximizing balanced accuracy (both directions: pos > thr and pos < thr)."""
    pos = sorted(v for v in pos_vals if math.isfinite(v))
    neg = sorted(v for v in neg_vals if math.isfinite(v))
    if not pos or not neg:
        return None

    combined = sorted(set(pos + neg))
    candidates = [combined[0] - 1e-3]
    for a, b in zip(combined, combined[1:]):
        candidates.append(0.5 * (a + b))
    candidates.append(combined[-1] + 1e-3)

    best_score = -1.0
    best_info: dict[str, Any] | None = None

    for direction in (">=", "<="):
        for thr in candidates:
            if direction == ">=":
                tp = sum(1 for v in pos if v >= thr)
                tn = sum(1 for v in neg if v < thr)
            else:
                tp = sum(1 for v in pos if v <= thr)
                tn = sum(1 for v in neg if v > thr)
            tpr = tp / len(pos)
            tnr = tn / len(neg)
            bal = 0.5 * (tpr + tnr)
            if bal > best_score:
                best_score = bal
                if direction == ">=":
                    margin_p05_p95 = quantile(pos, 0.05) - quantile(neg, 0.95)
                    margin_minmax = pos[0] - neg[-1]
                else:
                    margin_p05_p95 = quantile(neg, 0.05) - quantile(pos, 0.95)
                    margin_minmax = neg[0] - pos[-1]
                best_info = {
                    "rule": f"{pos_label} {direction} {thr:.2f} (vs {neg_label})",
                    "direction": direction,
                    "threshold": round(thr, 3),
                    "balanced_acc": round(bal, 4),
                    "tpr": round(tpr, 4),
                    "tnr": round(tnr, 4),
                    "margin_90pct": round(margin_p05_p95, 3),
                    "margin_strict": round(margin_minmax, 3),
                    "pos_p05": round(quantile(pos, 0.05), 3),
                    "pos_p50": round(quantile(pos, 0.50), 3),
                    "pos_p95": round(quantile(pos, 0.95), 3),
                    "neg_p05": round(quantile(neg, 0.05), 3),
                    "neg_p50": round(quantile(neg, 0.50), 3),
                    "neg_p95": round(quantile(neg, 0.95), 3),
                }
    return best_info


def extract_finger(hand: dict[str, Any], field: str, valid_field: str, idx: int) -> float:
    vals = hand.get(field) or []
    valids = hand.get(valid_field) or []
    if idx < len(vals) and idx < len(valids) and valids[idx]:
        v = vals[idx]
        if isinstance(v, (int, float)) and math.isfinite(v):
            return float(v)
    return math.nan


def analyze_trials(records: list[dict[str, Any]]) -> dict[str, Any]:
    by_label: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for r in records:
        by_label[str(r.get("label", "unknown"))].append(r)

    ordered_labels = [lbl for lbl in TRIAL_ORDER if lbl in by_label] + sorted(
        lbl for lbl in by_label if lbl not in TRIAL_ORDER
    )

    trial_reports: dict[str, Any] = {}
    print("\n=== PER-TRIAL SUMMARY ===")
    for lbl in ordered_labels:
        rows = by_label[lbl]
        n = len(rows)
        left_tracked = [r["left"] for r in rows if r.get("left", {}).get("tracked")]
        right_tracked = [r["right"] for r in rows if r.get("right", {}).get("tracked")]
        state_counts = Counter(r.get("locomotionState", "unknown") for r in rows)

        nav_ready_rate = sum(1 for r in rows if r.get("navigationReady")) / n
        nav_active_rate = sum(1 for r in rows if r.get("navigationActive")) / n
        fist_rate = sum(1 for r in rows if r.get("fistPose")) / n
        open_rate = sum(1 for r in rows if r.get("openStop")) / n
        aim_rate = sum(1 for h in left_tracked if h.get("aimValid")) / max(1, len(left_tracked))

        wrist_below = summarize_values([h.get("wristBelowHead", math.nan) for h in left_tracked])
        dot_up = summarize_values([h.get("palmDotUp", math.nan) for h in left_tracked if h.get("palmValid")])
        dot_fwd = summarize_values([h.get("palmDotHeadForward", math.nan) for h in left_tracked if h.get("palmValid")])
        pinch_l = summarize_values([h.get("pinchStrength", math.nan) for h in left_tracked])

        curls = {}
        flexions = {}
        curl_rates = {}
        flex_rates = {}
        for i, fname in enumerate(FINGER_NAMES):
            c_vals = [extract_finger(h, "curl", "curlValid", i) for h in left_tracked]
            f_vals = [extract_finger(h, "flexion", "flexionValid", i) for h in left_tracked]
            c_ok = sum(1 for v in c_vals if math.isfinite(v))
            f_ok = sum(1 for v in f_vals if math.isfinite(v))
            curl_rates[fname] = round(c_ok / max(1, len(left_tracked)), 3)
            flex_rates[fname] = round(f_ok / max(1, len(left_tracked)), 3)
            curls[fname] = summarize_values(c_vals)
            flexions[fname] = summarize_values(f_vals)

        print(f"\n[{lbl}] total={n}, L_tracked={len(left_tracked)}/{n} ({len(left_tracked)/n:.0%}), "
              f"R_tracked={len(right_tracked)}/{n} ({len(right_tracked)/n:.0%}), aimValid={aim_rate:.0%}")
        print(f"  Detector: navReady={nav_ready_rate:.1%} navActive={nav_active_rate:.1%} "
              f"fist={fist_rate:.1%} openStop={open_rate:.1%} | states={dict(state_counts)}")
        if wrist_below:
            print(f"  WristBelowHead (m): p05={wrist_below['p05']:.3f} p50={wrist_below['p50']:.3f} p95={wrist_below['p95']:.3f}")
        if dot_up and dot_fwd:
            print(f"  Palm dotUp={dot_up['p50']:+.2f} [p05={dot_up['p05']:+.2f}, p95={dot_up['p95']:+.2f}] | "
                  f"dotFwd={dot_fwd['p50']:+.2f} [p05={dot_fwd['p05']:+.2f}, p95={dot_fwd['p95']:+.2f}]")
        for fname in FINGER_NAMES:
            print(f"  L.{fname:<6} Curl ({curl_rates[fname]:.0%} valid): {fmt_stats(curls[fname], '°')}")
            print(f"  L.{fname:<6} Flex ({flex_rates[fname]:.0%} valid): {fmt_stats(flexions[fname], '°')}")

        trial_reports[lbl] = {
            "total": n,
            "left_tracked": len(left_tracked),
            "right_tracked": len(right_tracked),
            "aim_valid_rate": round(aim_rate, 4),
            "detector_rates": {
                "navigationReady": round(nav_ready_rate, 4),
                "navigationActive": round(nav_active_rate, 4),
                "fistPose": round(fist_rate, 4),
                "openStop": round(open_rate, 4),
            },
            "states": dict(state_counts),
            "wristBelowHead": wrist_below,
            "palmDotUp": dot_up,
            "palmDotHeadForward": dot_fwd,
            "pinchStrength": pinch_l,
            "curl_valid_rates": curl_rates,
            "flexion_valid_rates": flex_rates,
            "curl": curls,
            "flexion": flexions,
        }

    return trial_reports


def collect_left(records: list[dict[str, Any]], labels: set[str]) -> list[dict[str, Any]]:
    return [r["left"] for r in records if r.get("label") in labels and r.get("left", {}).get("tracked")]


def compute_separations(records: list[dict[str, Any]]) -> dict[str, Any]:
    print("\n=== SEPARATION THRESHOLDS & MARGINS ===")
    separations: dict[str, Any] = {}

    walk_hands = collect_left(records, {"walk_palm_up", "walk_palm_down"})
    idle_hands = collect_left(records, {"idle_chest", "idle_waist", "idle_semi_curled"})
    semi_hands = collect_left(records, {"idle_semi_curled"})
    waist_hands = collect_left(records, {"idle_waist"})
    walk_up = collect_left(records, {"walk_palm_up"})
    walk_down = collect_left(records, {"walk_palm_down"})
    stop_hands = collect_left(records, {"stop_open_hand"})

    # Sprint rows split into fist-hold frames vs non-fist frames; if fistPose never triggered
    # on a sprint trial, fall back to upper quartile of Middle Flexion to estimate fist samples.
    sprint_up_rows = [r for r in records if r.get("label") == "sprint_point_to_fist_up" and r.get("left", {}).get("tracked")]
    sprint_down_rows = [r for r in records if r.get("label") == "sprint_point_to_fist_down" and r.get("left", {}).get("tracked")]

    def split_fist(rows: list[dict[str, Any]]) -> list[dict[str, Any]]:
        flagged = [r["left"] for r in rows if r.get("fistPose")]
        if flagged:
            return flagged
        scored = []
        for r in rows:
            h = r["left"]
            mf = extract_finger(h, "flexion", "flexionValid", 1)
            mc = extract_finger(h, "curl", "curlValid", 1)
            score = mf if math.isfinite(mf) else mc
            if math.isfinite(score):
                scored.append((score, h))
        if not scored:
            return []
        scored.sort(key=lambda x: x[0])
        cutoff = scored[int(len(scored) * 0.65)][0]
        return [h for s, h in scored if s >= cutoff]

    fist_up_hands = split_fist(sprint_up_rows)
    fist_down_hands = split_fist(sprint_down_rows)
    fist_all_hands = fist_up_hands + fist_down_hands

    checks: list[tuple[str, Any]] = [
        (
            "walk_vs_idle_index_curl",
            best_threshold(
                [extract_finger(h, "curl", "curlValid", 0) for h in walk_hands],
                [extract_finger(h, "curl", "curlValid", 0) for h in idle_hands],
                "walk",
                "idle_all",
            ),
        ),
        (
            "walk_vs_idle_index_flexion",
            best_threshold(
                [extract_finger(h, "flexion", "flexionValid", 0) for h in walk_hands],
                [extract_finger(h, "flexion", "flexionValid", 0) for h in idle_hands],
                "walk",
                "idle_all",
            ),
        ),
        (
            "walk_vs_semi_curled_index_curl",
            best_threshold(
                [extract_finger(h, "curl", "curlValid", 0) for h in walk_hands],
                [extract_finger(h, "curl", "curlValid", 0) for h in semi_hands],
                "walk",
                "idle_semi_curled",
            ),
        ),
        (
            "walk_vs_waist_wrist_below_head",
            best_threshold(
                [h.get("wristBelowHead", math.nan) for h in walk_hands],
                [h.get("wristBelowHead", math.nan) for h in waist_hands],
                "walk",
                "idle_waist",
            ),
        ),
        (
            "palm_up_vs_palm_down_dot_up",
            best_threshold(
                [h.get("palmDotUp", math.nan) for h in walk_up if h.get("palmValid")],
                [h.get("palmDotUp", math.nan) for h in walk_down if h.get("palmValid")],
                "walk_palm_up",
                "walk_palm_down",
            ),
        ),
        (
            "sprint_fist_vs_semi_curled_middle_curl",
            best_threshold(
                [extract_finger(h, "curl", "curlValid", 1) for h in fist_all_hands],
                [extract_finger(h, "curl", "curlValid", 1) for h in semi_hands],
                "sprint_fist",
                "idle_semi_curled",
            ),
        ),
        (
            "sprint_fist_vs_semi_curled_middle_flexion",
            best_threshold(
                [extract_finger(h, "flexion", "flexionValid", 1) for h in fist_all_hands],
                [extract_finger(h, "flexion", "flexionValid", 1) for h in semi_hands],
                "sprint_fist",
                "idle_semi_curled",
            ),
        ),
        (
            "sprint_fist_down_vs_semi_curled_ring_flexion",
            best_threshold(
                [extract_finger(h, "flexion", "flexionValid", 2) for h in fist_down_hands],
                [extract_finger(h, "flexion", "flexionValid", 2) for h in semi_hands],
                "sprint_fist_down",
                "idle_semi_curled",
            ),
        ),
        (
            "stop_open_vs_semi_curled_max_curl",
            best_threshold(
                [
                    max((extract_finger(h, "curl", "curlValid", i) for i in range(4)), default=math.nan)
                    for h in stop_hands
                    if all(math.isfinite(extract_finger(h, "curl", "curlValid", i)) for i in range(4))
                ],
                [
                    max((extract_finger(h, "curl", "curlValid", i) for i in range(4)), default=math.nan)
                    for h in semi_hands
                    if all(math.isfinite(extract_finger(h, "curl", "curlValid", i)) for i in range(4))
                ],
                "stop_open_hand",
                "idle_semi_curled",
            ),
        ),
    ]

    for key, info in checks:
        separations[key] = info
        if info is None:
            print(f"- {key}: insufficient samples")
        else:
            print(
                f"- {key}: {info['rule']} | bal_acc={info['balanced_acc']:.1%} "
                f"(TPR={info['tpr']:.1%}, TNR={info['tnr']:.1%}) | "
                f"90%-margin={info['margin_90pct']:+.2f}, strict-margin={info['margin_strict']:+.2f} | "
                f"pos[p05/p50/p95]=[{info['pos_p05']:.1f}/{info['pos_p50']:.1f}/{info['pos_p95']:.1f}] "
                f"neg[p05/p50/p95]=[{info['neg_p05']:.1f}/{info['neg_p50']:.1f}/{info['neg_p95']:.1f}]"
            )

    return separations


def main() -> int:
    parser = argparse.ArgumentParser(description="Pull and analyze PICO locomotion capture JSONL logs.")
    parser.add_argument("--pull", action="store_true", help="Pull JSONL sessions from PICO via adb before analyzing.")
    parser.add_argument("--adb", default=DEFAULT_ADB, help="Path to adb.exe.")
    parser.add_argument("--serial", default=None, help="Optional adb device serial.")
    parser.add_argument("--out", default=DEFAULT_LOCAL_DIR, help="Local directory to store pulled JSONL files.")
    parser.add_argument("--input", default=None, help="Local JSONL file or directory (defaults to --out).")
    parser.add_argument("--include-prep", action="store_true", help="Include prep-phase frames in analysis.")
    parser.add_argument("--all-attempts", action="store_true", help="Include superseded retry attempts.")
    parser.add_argument("--json-out", default=None, help="Optional path to save full JSON summary.")
    args = parser.parse_args()

    target = Path(args.input) if args.input else Path(args.out)
    if args.pull:
        pulled = pull_from_device(args.adb, args.serial, Path(args.out))
        if not args.input and not pulled and not list(Path(args.out).glob("*.jsonl")):
            return 1

    records, session_meta = load_records(target, args.include_prep, args.all_attempts)
    print("=== CAPTURE SESSIONS ===")
    for fname, meta in session_meta.items():
        print(f"  {fname}: {meta['raw_rows']} rows, {meta['duration_s']}s, {meta['avg_hz']} Hz")
    print(f"Analyzed records (include_prep={args.include_prep}, all_attempts={args.all_attempts}): {len(records)}")

    trials = analyze_trials(records)
    separations = compute_separations(records)

    if args.json_out:
        out_path = Path(args.json_out)
        out_path.parent.mkdir(parents=True, exist_ok=True)
        out_path.write_text(
            json.dumps({"sessions": session_meta, "trials": trials, "separations": separations}, indent=2, ensure_ascii=False),
            encoding="utf-8",
        )
        print(f"\nSaved JSON report: {out_path}")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
