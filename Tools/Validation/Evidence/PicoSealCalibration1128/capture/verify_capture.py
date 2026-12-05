"""Read a pulled native calibration session (or its parent). Python 3.9+, stdlib only.

python -B verify_capture.py <pulled-directory> [--json <outside-input.json>]
Exit 0 means every session meets the recorded protocol and observation checks.
A cue identifies the requested gesture. Player compliance or recognition accuracy
cannot be proven by the session clock.
"""
import argparse
from collections import Counter, defaultdict
from datetime import datetime
from itertools import zip_longest
import json
import math
from pathlib import Path
import re
import sys


SEALS = {"规印", "矩印", "准印", "绳印", "衡印", "律印"}
NEG = {"natural-open", "fist"}
PHASES = ["Neutral", "Enter", "Hold", "Exit"]
DURATIONS = {"Neutral": 2., "Enter": 2.6, "Hold": 2.4, "Cover": 2., "Reveal": 2., "NearMiss": 2.4, "Exit": 1.8}
HENG_EXTRA = {"Cover": "covered/衡印", "Reveal": "revealed/衡印", "NearMiss": "near_miss/左食指指地"}
HENG_SECOND = list(DURATIONS)
COVERED_ENTRY = "heng-covered-entry"
COVERED_PHASES = ["Neutral", "PreCover", "CoveredEnter", "CoveredHold", "Reveal", "Exit"]
OCCLUSION = {"PreCover", "CoveredEnter", "CoveredHold"}
DURATIONS.update(PreCover=3., CoveredEnter=2.6, CoveredHold=2.4)
HENG_EXTRA.update(PreCover="covered-neutral/衡印", CoveredEnter="covered-entry/衡印", CoveredHold="covered-hold/衡印")
PACKAGE = "com.narutovr.pico.sealcapture"
PICO = re.compile(r"OpenXR\s*/\s*XR Hands\s*/\s*Pico\s+(?:XRRuntime|OpenXR Runtime)(?:\([^()]*\))?\s*", re.I)
STARTUP_PENDING = "OpenXR / XR Hands / 尚未初始化"  # SealXRHandsSource.RuntimeName before runtime startup
STALE = 0.12000001  # SealLab.DefaultStaleAfterSeconds
SKEW = 0.06000001  # SealFeatureExtractor.MaximumHandSkew
CLOCK_EPS = .05  # Journal time is read just after the phase clock and cue/audio work
MIN_SPAN = .5  # Receiver QC floor for a continuous observation, not a classifier threshold
FINGERS = ["Thumb", "Index", "Middle", "Ring", "Pinky"]
JOINTS = ["Palm", "Wrist", "Thumb1", "Thumb2", "Thumb3", "ThumbTip"] + [
    f + n for f in FINGERS[1:] for n in ["0", "1", "2", "3", "Tip"]]
FINGER_IDS = {f"{side}.{finger}.{feature}" for side in "LR" for finger in FINGERS
              for feature in ("Curl", "Flexion", "Abduction", "Opposition")
              if (finger, feature) not in {("Thumb", "Opposition"), ("Pinky", "Abduction")}}
FINGER_IDS_BY_HAND = {k: {fid for fid in FINGER_IDS if fid.startswith(k[0].upper() + ".")} for k in ("left", "right")}
FEATURES = FINGER_IDS | {"Both." + name for name in (
    "WristDistance", "FourFingerLateralGap", "FourFingerAxisSpread", "PalmAngle",
    "IndexTipDistance", "MiddleTipDistance", "ThumbTipDistance", "IndexDirectionAngle",
    "IndexProximalDirectionAngle", "RightWristInLeft.X", "RightWristInLeft.Y", "RightWristInLeft.Z"
)} | {"L.Index.ProximalBend", "R.Index.ProximalBend"}
UNITS = {k: ("m@scale1" if k.endswith(".Opposition") else "palm-width" if k.endswith("LateralGap")
             else "m" if k.endswith("Distance") or ".RightWristInLeft." in k else "deg") for k in FEATURES}
ABORT = {"aborted-pause", "aborted-clock-gap", "aborted-close"}


def number(x):
    return type(x) in (float, int) and math.isfinite(x)


def integer(x):
    return type(x) is int


def feature_id(fid):
    # ISDK HandFinger.Max and Pinky have the same numeric value. Unity can emit either name.
    side, sep, rest = fid.partition(".Max.")
    return side + ".Pinky." + rest if sep and side in ("L", "R") else fid


def intended(target, phase):
    if phase in HENG_EXTRA:
        return HENG_EXTRA[phase]
    if phase == "Neutral":
        return "none"
    if phase == "Hold":
        return ("none/" if target in NEG else "") + target
    return ("entry/" if phase == "Enter" else "exit/") + target


def read_object(s):
    def reject_key_duplicates(pairs):
        d = dict(pairs)
        if len(d) != len(pairs):
            raise ValueError("duplicate JSON field")
        return d
    def reject_constant(token):
        raise ValueError("nonfinite JSON constant " + token)
    result = json.loads(s, object_pairs_hook=reject_key_duplicates, parse_constant=reject_constant)
    if type(result) is not dict:
        raise ValueError("expected JSON object")
    return result


class Issues:
    def __init__(self):
        self.counts = Counter()
        self.examples = {}
    def add(self, reason, where=""):
        self.counts[reason] += 1
        self.examples.setdefault(reason, str(where))
    def report(self):
        return {k: {"count": v, "first": self.examples[k]} for k, v in self.counts.items()}


def lines(path, issues):
    try:
        with path.open(encoding="utf-8-sig") as stream:
            for n, s in enumerate(stream, 1):
                try:
                    yield read_object(s)
                except (TypeError, ValueError) as exc:
                    issues.add("invalid JSON row", f"{path.name}:{n} {exc}")
                    yield {}
    except (OSError, UnicodeError) as exc:
        issues.add("file unreadable", str(exc))


def check_plan(info, issues):
    names, plan = info.get("requested"), info.get("trials")
    protocol = info.get("protocolVersion", 1)
    if not integer(protocol) or protocol not in (1, 2):
        issues.add("unsupported protocol version", protocol)
        return []
    if not isinstance(names, list) or not names or not all(isinstance(x, str) and x in SEALS for x in names) or len(set(names)) != len(names):
        issues.add("unknown, empty or duplicate requested seals")
        return []
    keys = names + ["natural-open", "fist"]
    extra = protocol == 2 and "衡印" in names
    if not isinstance(plan, list) or len(plan) != 6 * len(keys) + 3 * int(extra):
        issues.add("wrong plan length")
        return []
    previous = None
    for block in range(6):
        seen = []
        offset = block * len(keys) + block // 2 * int(extra)
        for row in plan[offset:offset + len(keys)]:
            if not isinstance(row, dict) or not isinstance(row.get("target"), str):
                issues.add("malformed planned trial")
                return []
            target = row["target"]
            if protocol == 2 and row.get("trialKind") != "standard":
                issues.add("standard trial has incorrect kind", row)
            if (row.get("round"), row.get("repetition"), row.get("split")) != (
                    block // 2 + 1, block % 2 + 1, "development" if block < 4 else "holdout"):
                issues.add("wrong round, repetition or split in plan", row)
            if target == previous:
                issues.add("adjacent duplicate cues", row)
            seen.append(target)
            previous = target
        if sorted(seen) != sorted(keys):
            issues.add("plan block missing or duplicate target", block + 1)
        if extra and block % 2:
            item = plan[offset + len(keys)]
            if not isinstance(item, dict):
                issues.add("missing covered-entry plan row")
                return []
            if (item.get("trialKind"), item.get("target"), item.get("round"), item.get("repetition"), item.get("split")) != (
                    COVERED_ENTRY, "衡印", block // 2 + 1, 3, "development" if block < 4 else "holdout"):
                issues.add("wrong or misplaced covered-entry plan row", item)
            previous = "衡印"
    return plan


def is_pose(pose):
    if not isinstance(pose, dict):
        return False
    p, q = pose.get("position"), pose.get("rotation")
    return (isinstance(p, dict) and isinstance(q, dict) and all(number(p.get(k)) for k in "xyz")
            and all(number(q.get(k)) for k in "xyzw") and sum(q[k] ** 2 for k in "xyzw") > .0001)


def phase_stats(phase, target):
    return dict(phase=phase, label=intended(target, phase), rows=0, joined=0,
                current=Counter(), neitherCurrentRows=0, bothCurrentOverSkewRows=0, maxBothCurrentSkewSeconds=None,
                repeatedVersions=Counter(), missingJoints={s: Counter() for s in ("left", "right")},
                invalidFeatures=Counter(), usableFrames=0, longestContinuousObservedSeconds=0.0,
                longestObservedRun=None, totalContinuousObservedSeconds=0., longestIntervalBetweenRowsSeconds=0.0)


def provider_hand(hand, side, summary, issues, where):
    state = hand.get("xrProviderSampleState")
    flags = hand.get("xrJointTrackingState")
    masks = [hand.get(k) for k in ("xrJointPoseValidMask", "xrJointLayoutKnownMask", "xrJointInLayoutMask")]
    if not integer(state) or state not in range(4) or not all(integer(v) and 0 <= v < 1 << 26 for v in masks):
        issues.add("invalid v2 XR provider state or masks", f"{where} {side}")
        return
    state_counts = summary.setdefault("sampleStates", Counter())
    state_counts[state] += 1
    pose, known, in_layout = masks
    if in_layout & ~known:
        issues.add("XR in-layout bits without known layout", f"{where} {side}")
    if state in (0, 3):
        if flags not in (None, []) or any(masks):
            issues.add("XR provider snapshot present for unsampled/lost hand", f"{where} {side}")
        return
    if not isinstance(flags, list) or len(flags) != 26 or not all(integer(v) and v >= 0 for v in flags):
        issues.add("invalid v2 per-joint provider flags", f"{where} {side}")
        return
    sdk = hand.get("jointValid")
    for j, (joint, flag) in enumerate(zip(JOINTS, flags)):
        bit = 1 << j
        if pose & bit and not flag & 2:
            issues.add("XR pose mask references joint without Pose flag", f"{where} {side}/{joint}")
        sums = summary.setdefault("joints", {}).setdefault(joint, Counter())
        sums["poseFlag"] += int(bool(flag & 2))
        sums["usableProviderPose"] += int(bool(pose & bit))
        sums["layoutKnown"] += int(bool(known & bit))
        sums["inLayout"] += int(bool(in_layout & bit))
        flags_seen = summary.setdefault("flagMasksByJoint", {}).setdefault(joint, Counter())
        flags_seen[flag] += 1
        if isinstance(sdk, list) and len(sdk) == 26 and bool(pose & bit) != sdk[j]:
            sums["providerSdkValidityDiffers"] += 1


def read_hand(h, side, time, stats, issues, where, prev):
    def bad(message):
        issues.add(message, f"{where} {side}")
    if not isinstance(h, dict):
        bad("missing hand")
        return False
    mask, poses, wrist = h.get("jointValid"), h.get("joints"), h.get("wristPoses")
    flags = ["connected", "fresh", "tracked", "wristPosesValid", "highConfidence"]
    if (not all(isinstance(h.get(x), list) and len(h[x]) == count for x, count in
                (("jointValid", 26), ("joints", 26), ("wristPoses", 26), ("fingerConfidence", 5))) or
        not all(type(x) is bool for x in mask + h["fingerConfidence"]) or
        not all(type(h.get(x)) is bool for x in flags) or not integer(h.get("version")) or
        not number(h.get("observedAt")) or not number(h.get("scale")) or h["scale"] <= 0):
        bad("malformed hand or joint arrays")
        return False
    if any(ok and not is_pose(p) for ok, p in zip(mask, poses)) or (
            h["wristPosesValid"] and any(not is_pose(p) for p in wrist)):
        bad("invalid measured pose")
    stamp, version = h["observedAt"], h["version"]
    if prev:
        old_stamp, old_version = prev
        if version == old_version:
            stats["repeatedVersions"][side] += 1
        if version < old_version or stamp < old_stamp or (version == old_version and stamp != old_stamp):
            bad("hand observation time/version regression")
    current = all(h[x] for x in ("connected", "tracked", "fresh")) and 0 <= time - stamp <= STALE
    stats["current"][side] += int(current)
    for i, ok in enumerate(mask):
        if not current or not ok:
            stats["missingJoints"][side][JOINTS[i]] += 1
    if current and not mask[1]:
        bad("current PICO hand without measured wrist")
    return current


def checked_path(root, name, feature, issues):
    pattern = r"hands-[\w-]+\.features\.jsonl" if feature else r"hands-[\w-]+\.jsonl"
    if isinstance(name, str) and re.fullmatch(pattern, name):
        p = root / name
        if p.resolve().parent == root:
            return p
    issues.add("invalid referenced filename", name)
    return None


def inspect_attempt(root, t, att, ev, used, previous_end, protocol):
    errors = Issues()
    target = t["target"]
    loc = f"trial {ev[0].get('trial')} attempt {att}"
    ending = ev[-1].get("action")
    phases = (COVERED_PHASES if protocol == 2 and t.get("trialKind") == COVERED_ENTRY else
              HENG_SECOND if target == "衡印" and t["repetition"] == 2 else PHASES)
    stats = [phase_stats(phase, target) for phase in phases]
    begin = ev[0]
    if sum(e.get("action") == "trial-start" for e in ev) != 1 or any(e.get("action") in ABORT | {"trial-complete"} for e in ev[:-1]):
        errors.add("duplicate attempt start or premature terminal record", loc)
    raw = checked_path(root, begin.get("file"), False, errors)
    feature = checked_path(root, begin.get("featureFile"), True, errors)
    if raw and feature and raw.stem + ".features.jsonl" != feature.name:
        errors.add("raw/feature filename pair mismatch", loc)
    for p in (raw, feature):
        if p:
            if p.name in used:
                errors.add("attempt reused another recording file", p)
            used.add(p.name)
    phase_events = [(e.get("action"), e.get("phase")) for e in ev if e.get("action") in ("cue", "phase-end")]
    expected = [(k, p) for p in phases for k in ("cue", "phase-end")]
    if phase_events != expected[:len(phase_events)] or ending == "trial-complete" and phase_events != expected:
        errors.add("missing, duplicate or unordered phases", loc)
    cues, ends = {}, {}
    for e in ev:
        action, phase = e.get("action"), e.get("phase")
        if (action not in ABORT | {"trial-start", "cue", "phase-end", "trial-complete"} or phase not in phases or
                e.get("label") != intended(target, phase) or not integer(e.get("rows")) or e["rows"] < 0 or
                (e.get("file"), e.get("featureFile")) != (begin.get("file"), begin.get("featureFile"))):
            errors.add("journal phase, label, file or row count mismatch", e.get("action"))
        if action == "cue":
            cues[phase] = e
        elif action == "phase-end":
            ends[phase] = e
    if begin.get("action") != "trial-start" or begin.get("rows") != 0 or ending not in ABORT | {"trial-complete"}:
        errors.add("incomplete attempt", loc)
    if ending == "trial-complete" and (ev[-1].get("phase"), ev[-1].get("label")) != ("Exit", intended(target, "Exit")):
        errors.add("completion before exit", loc)
    bounds = []
    for i, phase in enumerate(phases):
        if phase not in cues:
            continue
        cue = cues[phase]
        end = ends.get(phase, ev[-1])
        if not all(integer(e.get("rows")) and number(e.get("time")) for e in (cue, end)):
            continue
        lo, hi = cue["rows"], end["rows"]
        if lo != (bounds[-1][1] if bounds else 0) or hi < lo:
            errors.add("phase row boundaries inconsistent", phase)
        if phase in ends:
            duration = end["time"] - cue["time"]
            if not DURATIONS[phase] - CLOCK_EPS <= duration <= DURATIONS[phase] + .8 + CLOCK_EPS:
                errors.add("phase clock outside recorder bounds", phase)
        bounds.append((lo, hi, cue["time"], end["time"], i))
        stats[i]["cueTime"] = cue["time"]
        stats[i]["endTime"] = end["time"]
        stats[i]["rowRange1BasedInclusive"] = [lo + 1, hi] if hi > lo else None
    raw_count = feature_count = 0
    last = previous_end
    first = None
    prev_hands = {}
    prev_observation = {}
    run_start = {}
    run_row = {}
    span_previous = {}
    prev_phase = None
    sources = Counter()
    if raw and feature:
        for n, (r, f) in enumerate(zip_longest(lines(raw, errors), lines(feature, errors)), 1):
            raw_count += int(r is not None)
            feature_count += int(f is not None)
            where = f"{loc} row {n}"
            if r is None or f is None:
                errors.add("raw/feature row missing", where)
                continue
            window = next((b for b in bounds if b[0] < n <= b[1]), None)
            if not window:
                errors.add("row outside journal intervals", where)
                continue
            _, _, start, end, i = window
            s = stats[i]
            s["rows"] += 1
            time = r.get("time")
            if not number(time):
                errors.add("invalid frame time", where)
                continue
            if last is not None and time <= last:
                errors.add("duplicate or decreasing frame time", where)
            if not start - CLOCK_EPS <= time <= end + CLOCK_EPS:
                errors.add("frame time outside its phase", where)
            if prev_phase == i and last is not None:
                s["longestIntervalBetweenRowsSeconds"] = max(s["longestIntervalBetweenRowsSeconds"], round(time - last, 5))
            if first is None:
                first = time
            prev_phase, last = i, time
            source = r.get("source")
            sources[str(source)] += 1
            if not integer(r.get("schema")) or r["schema"] != 1 or r.get("skeleton") != "26-joint Meta IHand" or not PICO.fullmatch(str(source)):
                errors.add("unexpected raw schema, skeleton or tracking source", where)
            h = {side: r.get(side) if isinstance(r.get(side), dict) else {} for side in ("left", "right")}
            current = {side: read_hand(hand, side, time, s, errors, where, prev_hands.get(side))
                       for side, hand in h.items()}
            if protocol == 2:
                prov = s.setdefault("xrProvider", {"left": {}, "right": {}})
                for side, hand in h.items():
                    provider_hand(hand, side, prov[side], errors, where)
            for side, hand in h.items():
                if number(hand.get("observedAt")) and integer(hand.get("version")):
                    prev_hands[side] = (hand["observedAt"], hand["version"])
            s["current"]["both"] += int(all(current.values()))
            if all(current.values()):
                skew = abs(h["left"]["observedAt"] - h["right"]["observedAt"])
                s["maxBothCurrentSkewSeconds"] = max(s["maxBothCurrentSkewSeconds"] or 0, round(skew, 6))
                s["bothCurrentOverSkewRows"] += int(skew > SKEW)
            elif not any(current.values()):
                s["neitherCurrentRows"] += 1
            if (r.get("label") != s["label"] or f.get("label") != s["label"] or f.get("time") != time or
                    any(not integer(f.get(k + "Version")) or f[k + "Version"] != h[k].get("version") for k in h)):
                errors.add("raw/feature time, versions or cue label do not join", where)
                continue
            features = f.get("features")
            if not isinstance(features, list) or not all(isinstance(v, dict) and isinstance(v.get("id"), str) for v in features):
                errors.add("feature list missing or malformed", where)
                continue
            ids = {feature_id(v["id"]) for v in features}
            if ids != FEATURES or len(features) != len(ids):
                errors.add("incomplete, duplicate or unknown feature IDs",
                           f"{where} missing {sorted(FEATURES-ids)} extra {sorted(ids-FEATURES)}")
                continue
            if any(not number(v.get("value")) or not isinstance(v.get("valid"), bool) or
                   not isinstance(v.get("highConfidence"), bool) or v.get("unit") != UNITS[feature_id(v["id"])] for v in features):
                errors.add("malformed feature value, unit or validity", where)
                continue
            s["joined"] += 1
            valid = {feature_id(v["id"]) for v in features if v["valid"]}
            s["invalidFeatures"].update(FEATURES - valid)
            left_only = target == "衡印" and phases[i] != "Neutral"
            needed = ["left"] if left_only else ["left", "right"]
            usable = all(current[k] and bool(valid & FINGER_IDS_BY_HAND[k]) for k in needed)
            if not left_only:
                usable = usable and abs(h["left"]["observedAt"] - h["right"]["observedAt"]) <= SKEW
            if usable:
                s["usableFrames"] += 1
                # Time covered by new measurements in every required hand.
                observed = min(h[k]["observedAt"] for k in needed)
                if i not in run_start or observed - prev_observation[i] > STALE or time - span_previous[i] > STALE:
                    run_start[i] = observed
                    run_row[i] = n
                else:
                    s["totalContinuousObservedSeconds"] += max(0, observed - prev_observation[i])
                prev_observation[i], span_previous[i] = observed, time
                span = observed - run_start[i]
                if span > s["longestContinuousObservedSeconds"] or s["longestObservedRun"] is None:
                    s["longestContinuousObservedSeconds"] = round(span, 5)
                    s["longestObservedRun"] = {"fromRow": run_row[i], "throughRow": n,
                                               "fromObservedTime": run_start[i], "throughObservedTime": observed}
            else:
                run_start.pop(i, None)
    if raw_count != ev[-1].get("rows") or feature_count != raw_count:
        errors.add("file counts disagree with journal", f"{loc}: raw={raw_count}, features={feature_count}")
    for i, s in enumerate(stats):
        phase = phases[i]
        s["totalContinuousObservedSeconds"] = round(s["totalContinuousObservedSeconds"], 6)
        s["journalStatus"] = "CLOSED" if phase in ends else "CUED_WITHOUT_END" if phase in cues else "NOT_CUED"
        s["observedFraction"] = round(s["usableFrames"] / s["rows"], 4) if s["rows"] else None
        s["missingCurrent"] = {k: s["rows"] - s["current"].get(k, 0) for k in ("left", "right", "both")}
        if phase not in ends:
            s["observationStatus"] = "MISSING_OR_INTERRUPTED_PHASE"
        elif s["joined"] != ends[phase].get("rows", 0) - cues.get(phase, {}).get("rows", 0):
            s["observationStatus"] = "MISSING_OR_UNJOINED_ROWS"
        elif not s["rows"]:
            s["observationStatus"] = "NO_RECORDED_FRAMES"
        elif not s["joined"]:
            s["observationStatus"] = "NO_JOINED_FEATURES"
        elif phase in OCCLUSION:
            if not s["usableFrames"]:
                s["observationStatus"] = "RECORDED_ZERO_USABLE_LEFT"
            elif s["usableFrames"] < s["rows"] or s["missingJoints"]["left"] or any(k.startswith("L.") for k in s["invalidFeatures"]):
                s["observationStatus"] = "PARTIAL_LEFT_OBSERVATIONS"
            else:
                s["observationStatus"] = "AVAILABLE_LEFT_OBSERVATIONS"
        elif phase == "Cover":
            s["observationStatus"] = "COVER_CUE_OBSERVED" if s["usableFrames"] else "COVER_CUE_NO_USABLE_LEFT_OBSERVATION"
        elif s["longestContinuousObservedSeconds"] >= MIN_SPAN:
            s["observationStatus"] = "OBSERVED_INTERVAL"
        elif s["usableFrames"]:
            s["observationStatus"] = "SHORT_OR_FRAGMENTED_INTERVAL"
        elif s["bothCurrentOverSkewRows"] and (target != "衡印" or phase == "Neutral"):
            s["observationStatus"] = "NO_USABLE_PAIR_WITH_HAND_SKEW"
        else:
            s["observationStatus"] = "NO_USABLE_REQUIRED_HAND_FEATURES"
        if phase in ends:
            if any(ends[phase].get(k + "Valid") != s["current"].get(k, 0) for k in ("left", "right", "both")):
                errors.add("phase hand tallies disagree with raw frames", phase)
            if ending == "trial-complete" and not s["joined"] and phase not in OCCLUSION:
                errors.add("phase has zero joined frames", phase)
            if ending == "trial-complete" and phase not in OCCLUSION | {"Cover"} and s["longestContinuousObservedSeconds"] < MIN_SPAN:
                errors.add("insufficient continuous observable interval", f"{loc} {phase}")
    return dict(attempt=att, ending=ending, raw=begin.get("file"), features=begin.get("featureFile"),
                rawRows=raw_count, featureRows=feature_count, firstFrame=first, lastFrame=last if first is not None else None,
                entered=bool({"Enter", "CoveredEnter"} & cues.keys()), sources=sources, phases=stats, errors=errors.report()), last


def verify(folder):
    root = Path(folder).resolve()
    issues = Issues()
    report = {"session": str(root), "status": "INCOMPLETE", "trials": []}
    try:
        info = read_object((root / "session.json").read_text(encoding="utf-8-sig"))
    except (OSError, ValueError) as e:
        issues.add("missing or invalid session metadata", e)
        report["issues"] = issues.report()
        return report
    report["metadata"] = {k: info.get(k) for k in (
        "package", "platform", "device", "build", "engine", "appVersion", "utc", "source", "seed", "requested", "inputMeaning")}
    protocol = info.get("protocolVersion", 1)
    report["metadata"]["protocolVersion"] = protocol
    if info.get("package") != PACKAGE or info.get("platform") != "Android":
        issues.add("incorrect package/platform")
    if not re.search(r"PICO|\bA9210\b", str(info.get("device", "")), re.I):
        issues.add("unconfirmed PICO device model", info.get("device"))
    source_pending = info.get("source") == STARTUP_PENDING
    if not source_pending and not PICO.fullmatch(str(info.get("source"))):
        issues.add("unconfirmed session tracking source", info.get("source"))
    if not re.fullmatch(r"[0-9a-fA-F]{32}", str(info.get("build"))) or str(info.get("build")) == "0" * 32:
        issues.add("missing or invalid build GUID", info.get("build"))
    if not integer(info.get("seed")) or not str(info.get("inputMeaning")).startswith("prompt-clock intent"):
        issues.add("seed or cue-label provenance missing")
    plan = check_plan(info, issues)
    groups = defaultdict(list)
    journal = list(lines(root / "events.jsonl", issues))
    if not journal or journal[0].get("action") != "session-open" or journal[-1].get("action") != "session-complete":
        issues.add("session open/complete markers absent or misplaced")
    markers = Counter(e.get("action") for e in journal if isinstance(e.get("action"), str))
    if markers["session-open"] != 1 or markers["session-complete"] != 1:
        issues.add("expected exactly one session open and completion")
    previous_event = None
    previous_key = None
    for n, e in enumerate(journal, 1):
        action, time = e.get("action"), e.get("time")
        if not number(time) or previous_event is not None and time < previous_event:
            issues.add("invalid or reversing journal clock", n)
        else:
            previous_event = time
        try:
            utc = datetime.fromisoformat(str(e.get("utc")).replace("Z", "+00:00"))
            if utc.utcoffset() is None or utc.utcoffset().total_seconds() != 0:
                raise ValueError()
        except ValueError:
            issues.add("invalid journal UTC", n)
        if action in ("session-open", "session-complete"):
            expected_index = 1 if action == "session-open" else 0
            if e.get("trial") != expected_index or e.get("attempt") != 0:
                issues.add("bad session marker index", n)
            if protocol == 2 and e.get("trialKind") != ("standard" if expected_index else ""):
                issues.add("bad session marker trial kind", n)
            continue
        key = (e.get("trial"), e.get("attempt"))
        if not all(integer(v) and v > 0 for v in key) or key[0] > len(plan):
            issues.add("out-of-plan journal record", n)
            continue
        planned = plan[key[0]-1]
        if any(e.get(k) != planned.get(k) for k in ("target", "round", "repetition", "split")):
            issues.add("journal contradicts planned cue", n)
        if protocol == 2 and ("trialKind" not in e or e["trialKind"] != planned.get("trialKind")):
            issues.add("journal trial kind contradicts v2 plan", n)
        if previous_key != key:
            if previous_key is not None and (key <= previous_key or groups[previous_key][-1].get("action") not in ABORT | {"trial-complete"}):
                issues.add("overlapping, reopened or reordered attempts", n)
            previous_key = key
        groups[key].append(e)
    used = set()
    last = None
    splits = {name: Counter() for name in ["development", "holdout"]}
    phases = Counter()
    labels = Counter()
    interrupts = Counter()
    first_counts = Counter()
    poses = []
    covered_entries = []
    raw_sources = Counter()
    total_raw = 0
    per_target = defaultdict(Counter)
    for index, t in enumerate(plan, 1):
        attempts = []
        for (trial_index, att), ev in groups.items():
            if trial_index != index:
                continue
            if len(attempts) + 1 != att or attempts and attempts[-1]["ending"] not in ABORT:
                issues.add("attempt not a sequential retry of an aborted trial", (index, att))
            item, last = inspect_attempt(root, t, att, ev, used, last, protocol)
            attempts.append(item)
            raw_sources.update(item["sources"])
            total_raw += item["rawRows"]
            if item["errors"]:
                issues.add("attempt integrity or coverage failed", (index, att, list(item["errors"])))
            if item["ending"] in ABORT:
                interrupts[item["ending"]] += 1
        completed = bool(attempts and attempts[-1]["ending"] == "trial-complete" and not attempts[-1]["errors"])
        if not completed:
            issues.add("trial lacks a complete verified attempt", index)
        first_requested = t["repetition"] == 1
        repeated_entry = any(a["entered"] for a in attempts[:-1])
        clean_first = first_requested and completed and not repeated_entry
        if first_requested and repeated_entry:
            issues.add("first exposure interrupted after entry cue; retry cannot replace it", index)
        counts = splits.get(t["split"])
        if counts is not None:
            counts["planned"] += 1
            counts["verifiedTrialFiles"] += int(completed)
            counts["plannedFirsts"] += int(first_requested)
            counts["verifiedFirstExposures"] += int(clean_first)
        if completed:
            for s in attempts[-1]["phases"]:
                phases[s["phase"]] += 1
                labels[s["label"]] += s["joined"]
            per_target[t["target"]][t["split"]] += 1
            if t["target"] in SEALS and t.get("trialKind", "standard") == "standard":
                hold = next(s for s in attempts[-1]["phases"] if s["phase"] == "Hold")
                poses.append({"trial": index, "target": t["target"], "split": t["split"], "round": t["round"],
                              "repetition": t["repetition"], "attempt": attempts[-1]["attempt"], "raw": attempts[-1]["raw"],
                              "featureFile": attempts[-1]["features"], "longestObservedHold": hold["longestObservedRun"],
                              "seconds": hold["longestContinuousObservedSeconds"], "usableRows": hold["usableFrames"],
                              "joinedRows": hold["joined"]})
        if protocol == 2 and t.get("trialKind") == COVERED_ENTRY:
            for a in attempts:
                covered_entries.append({"trial": index, "round": t["round"], "split": t["split"], "attempt": a["attempt"],
                                        "ending": a["ending"], "integrityIssues": list(a["errors"]), "raw": a["raw"],
                                        "phases": [{k: s[k] for k in ("phase", "label", "journalStatus", "observationStatus", "rows",
                                                  "joined", "usableFrames", "totalContinuousObservedSeconds", "longestContinuousObservedSeconds")}
                                                   for s in a["phases"]], "recognitionRateEstimableFromCapture": False})
        if first_requested:
            first_counts[t["target"]] += int(clean_first)
        report["trials"].append(dict(trial=index, **t, firstInRound=first_requested,
                                     firstExposureVerified=clean_first, trialFilesComplete=completed, attempts=attempts))
    unlinked = sorted(p.name for p in root.glob("*.jsonl") if p.name not in used | {"events.jsonl"})
    if unlinked:
        issues.add("unreferenced recordings", unlinked)
    every_source_pico = (total_raw > 0 and sum(raw_sources.values()) == total_raw and
                         all(PICO.fullmatch(k) for k in raw_sources))
    warnings = []
    if source_pending:
        if every_source_pico:
            warnings.append("Session header captured before OpenXR initialization; every examined raw frame records the PICO runtime.")
        else:
            issues.add("startup source unresolved by raw frames", f"{total_raw} raw rows, sources {dict(raw_sources)}")
    report["sourceAudit"] = {"sessionAtStartup": info.get("source"), "rawRows": total_raw, "rawSources": raw_sources,
                             "allReferencedRawRowsHavePicoSource": every_source_pico}
    report["warnings"] = warnings
    covered_counts = Counter(s["observationStatus"] for entry in covered_entries for s in entry["phases"]
                             if s["phase"] in OCCLUSION)
    report.update(issues=issues.report(), splits=splits, firstExposuresByTarget=first_counts, observedPositiveHoldWindows=poses,
                  coveredEntryAttempts=covered_entries,
                  coveredEntryObservationCounts=covered_counts,
                  verifiedTrialsByTarget=per_target, phaseWindowsInVerifiedTrials=phases,
                  joinedFramesByIntentInVerifiedTrials=labels, interruptions=interrupts,
                  unusedFiles=unlinked, journalActions=markers,
                  observationRule="Cue-clock labels; 0.5 s continuous observable data per phase except Cover (requires joined rows but permits full tracking loss) "
                                  "and v2 PreCover/CoveredEnter/CoveredHold (zero rows permitted only when complete journal and files agree); max sample gap/staleness 0.12 s; "
                                  "required wrists and at least one finger feature per required hand; two-hand skew <= 0.06 s; "
                                  "衡印 requires only the left hand outside Neutral. Missing individual joints and invalid feature flags "
                                  "are retained. This is observation coverage, not a pose or recognition score.")
    if plan and not issues.counts:
        report["status"] = "COMPLETE_WITH_RETRIES" if interrupts else "COMPLETE"
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path)
    parser.add_argument("--json", type=Path, help="full per-trial diagnostics, outside the input folder")
    args = parser.parse_args()
    root = args.input.resolve()
    if args.json and (root == args.json.resolve() or root in args.json.resolve().parents):
        parser.error("the report must be outside the read-only input directory")
    if root.is_dir() and ((root / "session.json").exists() or (root / "events.jsonl").exists() or root.name.startswith("native-")):
        dirs = [root]
    elif root.is_dir():
        dirs = sorted({p.parent for marker in ("events.jsonl", "session.json", "hands-*.jsonl") for p in root.rglob(marker)} |
                      {p for p in root.rglob("native-*") if p.is_dir()})
    else:
        dirs = []
    results = []
    for d in dirs:
        try:
            results.append(verify(d))
        except (ValueError, TypeError, KeyError, OverflowError, OSError) as exc:
            # Corrupt or incompatible input must never be accepted even if other sessions pass.
            results.append({"session": str(d), "status": "INCOMPLETE", "issues": {"unreadable input": str(exc)}})
    success = bool(results) and all(r["status"] in {"COMPLETE", "COMPLETE_WITH_RETRIES"} for r in results)
    output = dict(sessionCount=len(results), allSessionsVerified=success, sessions=results)
    if args.json:
        with args.json.open("w", encoding="utf-8") as stream:
            json.dump(output, stream, ensure_ascii=False, indent=2)
    print(json.dumps({"allSessionsVerified": success, "sessionCount": len(results), "sessions": [
        {k: r[k] for k in ("session", "status", "splits", "interruptions", "issues", "warnings", "coveredEntryObservationCounts") if k in r}
        for r in results]}, ensure_ascii=False))
    return 0 if success else 1


if __name__ == "__main__":
    sys.exit(main())


