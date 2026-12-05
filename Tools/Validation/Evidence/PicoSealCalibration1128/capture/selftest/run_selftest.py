"""Synthetic receiver fixtures (no Unity, devices, or actual gesture labels). Run with -B."""
from datetime import datetime, timedelta, timezone
from pathlib import Path
from tempfile import TemporaryDirectory
from itertools import chain
import importlib.util
import json
import hashlib

HERE = Path(__file__).resolve().parent
ROOT = next(p for p in HERE.parents if (p / "ProjectSettings/ProjectVersion.txt").is_file())
TEST_ROOT = ROOT / "Library/SealCalibration1128/ReceiverTest"
mod = importlib.util.spec_from_file_location("verify_capture", HERE.parent / "verify_capture.py")
v = importlib.util.module_from_spec(mod)
mod.loader.exec_module(v)
SOURCE = "OpenXR / XR Hands / Pico XRRuntime()"
ZERO = datetime(2026, 11, 28, tzinfo=timezone.utc)
POSE = {"position": {"x": .021, "y": .3, "z": .1}, "rotation": {"x": 0, "y": 0, "z": 0, "w": 1}}
sid = ["律印", "规印", "衡印", "natural-open", "fist"]
seq = ["Neutral", "Enter", "Hold", "Exit"]
special = ["Neutral", "Enter", "Hold", "Cover", "Reveal", "NearMiss", "Exit"]
labels = {"Cover": "covered/衡印", "Reveal": "revealed/衡印", "NearMiss": "near_miss/左食指指地"}
duration = {"Neutral": 2., "Enter": 2.6, "Hold": 2.4, "Cover": 2., "Reveal": 2., "NearMiss": 2.4, "Exit": 1.8}
covered_seq = ["Neutral", "PreCover", "CoveredEnter", "CoveredHold", "Reveal", "Exit"]
duration.update(PreCover=3., CoveredEnter=2.6, CoveredHold=2.4)
labels.update(PreCover="covered-neutral/衡印", CoveredEnter="covered-entry/衡印", CoveredHold="covered-hold/衡印")


def line(o):
    return json.dumps(o, ensure_ascii=False, separators=(",", ":")) + "\n"


def hand(now, version, tracked):
    return dict(observedAt=now, version=version, fresh=tracked, tracked=tracked, connected=True, highConfidence=tracked,
                wristPosesValid=tracked, scale=1., joints=[POSE]*26, jointValid=[tracked]*26, wristPoses=[POSE]*26, fingerConfidence=[tracked]*5)


def make(root, abort=False, protocol=1, requested=None):
    selected = sid[:3] if requested is None else requested
    all_targets = selected + ["natural-open", "fist"]
    targets = []
    for r in range(1, 4):
        for rep in range(1, 3):
            offset = (r + rep) % len(all_targets)
            block = all_targets[offset:] + all_targets[:offset]
            if targets and targets[-1]["target"] == block[0]:
                block[0], block[1] = block[1], block[0]
            targets += [dict(round=r, repetition=rep, target=k, split="development" if r < 3 else "holdout") for k in block]
        if protocol == 2 and "衡印" in selected:
            targets.append(dict(round=r, repetition=3, target="衡印", trialKind="heng-covered-entry", split="development" if r < 3 else "holdout"))
    if protocol == 2:
        for t in targets:
            t.setdefault("trialKind", "standard")
    session = dict(seed=1, requested=selected, trials=targets, package="com.narutovr.pico.sealcapture", platform="Android",
                   device="SYNTHETIC PICO A9210", build="a"*32, source=SOURCE, utc=ZERO.isoformat(), engine="synthetic", appVersion="synthetic",
                   inputMeaning="prompt-clock intent; synthetic self-test")
    if protocol == 2:
        session["protocolVersion"] = 2
    (root / "session.json").write_text(line(session), encoding="utf-8")
    journal = []
    tm = 1
    version = 0
    for n, t in enumerate(targets, 1):
        target = t["target"]
        if n == 1:
            journal.append(dict(t, action="session-open", trial=1, attempt=0, utc=ZERO.isoformat(), time=0))
        for att in ([1, 2] if n == 1 and abort else [1]):
            rows = 0
            rf = f"hands-synthetic-{n}-{att}.jsonl"
            ff = rf.replace(".jsonl", ".features.jsonl")
            rc = dict(trial=n, attempt=att, **t, file=rf, featureFile=ff)
            raw, extracted = [], []
            def event(action, now, phase, lab, l, r, b):
                journal.append(dict(rc, action=action, time=now, utc=(ZERO + timedelta(seconds=now)).isoformat(),
                                    phase=phase, label=lab, rows=rows, leftValid=l, rightValid=r, bothValid=b))
            event("trial-start", tm, "Neutral", "none", 0, 0, 0)
            phases = special if target == "衡印" and t["repetition"] == 2 else seq
            if t.get("trialKind") == "heng-covered-entry":
                phases = covered_seq
            stopped = False
            for phase in phases:
                label = labels.get(phase) or dict(Neutral="none", Enter="entry/"+target, Exit="exit/"+target,
                                            Hold=("none/" if target in ("natural-open", "fist") else "")+target).get(phase)
                event("cue", tm, phase, label, 0, 0, 0)
                tally = [0, 0, 0]
                count = 0 if (phase, t["round"]) == ("PreCover", 1) else 8
                for j in range(count):
                    timestamp = round(tm + .06 + j*.1, 5)
                    version += 1
                    left = phase != "Cover"
                    right = target != "衡印" or phase in ("Neutral", "Cover")
                    if phase in ("PreCover", "CoveredEnter", "CoveredHold"):
                        right = True
                        if t["round"] == 1:
                            left = phase == "CoveredHold" and j > 3
                    current = (left, right, left and right)
                    tally = [count + valid for count, valid in zip(tally, current)]
                    rrow = dict(time=timestamp, label=label, schema=1, skeleton="26-joint Meta IHand", source=SOURCE,
                                left=hand(timestamp, version, left), right=hand(timestamp, version, right))
                    if protocol == 2:
                        for side, tracked in (("left", left), ("right", right)):
                            full = (1 << 26) - 1
                            cached = not tracked and phase == "CoveredEnter" and side == "left"
                            measured = tracked or cached
                            rrow[side].update(xrProviderSampleState=1 if tracked else 2 if cached else 3,
                                              xrJointTrackingState=[2]*26 if measured else [], xrJointPoseValidMask=full if measured else 0,
                                              xrJointLayoutKnownMask=full if measured else 0, xrJointInLayoutMask=full if measured else 0)
                    features = []
                    for k in sorted(v.FEATURES):
                        ok = left if k.startswith("L.") else right if k.startswith("R.") else left and right
                        written = k.replace(".Pinky.", ".Max.") if protocol == 2 else k
                        features.append(dict(id=written, unit=v.UNITS[k], value=1 if ok else 0, valid=ok, highConfidence=ok))
                    frow = dict(time=timestamp, label=label, leftVersion=version, rightVersion=version, features=features)
                    raw.append(line(rrow))
                    extracted.append(line(frow))
                    rows += 1
                tm = round(tm + duration[phase], 5)
                if n == att == 1 and abort and phase == "Enter":
                    event("aborted-pause", tm, phase, label, *tally)
                    stopped = True
                    break
                event("phase-end", tm, phase, label, *tally)
            if not stopped:
                event("trial-complete", tm, phase, label, *tally)
            tm += 1
            (root / rf).write_text("".join(raw), encoding="utf-8")
            (root / ff).write_text("".join(extracted), encoding="utf-8")
    journal.append(dict(action="session-complete", trial=0, attempt=0, time=tm, utc=(ZERO + timedelta(seconds=tm)).isoformat()))
    if protocol == 2:
        journal[-1]["trialKind"] = ""
    (root / "events.jsonl").write_text("".join(map(line, journal)), encoding="utf-8")
    return journal


def change(path, fn):
    rows = [json.loads(s) for s in path.read_text(encoding="utf-8").splitlines()]
    fn(rows)
    path.write_text("".join(map(line, rows)), encoding="utf-8")


def run():
    checks = []
    def check(condition, title):
        assert condition, title
        checks.append(title)
    TEST_ROOT.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(prefix="synthetic-v2-", dir=TEST_ROOT) as test:
        data = Path(test)
        make(data, protocol=2)
        report = v.verify(data)
        check(report["status"] == "COMPLETE", "v2 default complete with Max alias and independently logged XR provider states")
        check(len(report["trials"]) == 33 and sum(report["phaseWindowsInVerifiedTrials"].values()) == 147 and
              report["splits"]["holdout"]["verifiedTrialFiles"] == 11, "v2 33 trials, 147 windows, 11 holdout trials")
        special = report["coveredEntryAttempts"]
        check(len(special) == 3 and [s["trial"] for s in special] == [11, 22, 33], "one covered-entry trial appended per round")
        states = {s["phase"]: s for s in special[0]["phases"]}
        check(states["PreCover"]["observationStatus"] == "NO_RECORDED_FRAMES" and states["PreCover"]["journalStatus"] == "CLOSED",
              "closed zero-row PreCover preserves the attempted exposure")
        check(states["CoveredEnter"]["observationStatus"] == "RECORDED_ZERO_USABLE_LEFT" and states["CoveredEnter"]["rows"] == 8,
              "whole-hand loss while beginning under cover stays a recorded exposure")
        check(states["CoveredHold"]["observationStatus"] == "PARTIAL_LEFT_OBSERVATIONS" and
              states["CoveredHold"]["totalContinuousObservedSeconds"] == .3, "partial covered Hold keeps observed duration")
        check(special[-1]["phases"][2]["observationStatus"] == "AVAILABLE_LEFT_OBSERVATIONS" and
              all(not s["recognitionRateEstimableFromCapture"] for s in special), "observable covered entries independent of recognition rate")
        prov = report["trials"][10]["attempts"][0]["phases"][2]["xrProvider"]["left"]
        check(prov["sampleStates"][2] == 8 and prov["joints"]["Index1"]["providerSdkValidityDiffers"] == 8,
              "cached provider pose with SDK validity cleared kept per joint")
        change(data/"hands-synthetic-11-1.features.jsonl", lambda rows: rows.pop())
        change(data/"hands-synthetic-22-1.jsonl", lambda rows: rows[0]["left"].pop("xrProviderSampleState"))
        change(data/"hands-synthetic-3-1.features.jsonl", lambda rows: rows[0]["features"].append(
            dict(next(f for f in rows[0]["features"] if f["id"] == "L.Max.Curl"), id="L.Pinky.Curl")))
        change(data/"events.jsonl", lambda rows: next(e for e in rows if e["trial"] == 33 and e["action"] == "cue").update(trialKind="standard"))
        broken = v.verify(data)
        problems = set(chain.from_iterable(a["errors"] for t in broken["trials"] for a in t["attempts"]))
        check(broken["status"] == "INCOMPLETE" and "raw/feature row missing" in problems and
              "journal trial kind contradicts v2 plan" in broken["issues"], "truncation and wrong trialKind block v2 acceptance")
        check("invalid v2 XR provider state or masks" in problems, "missing provider schema rejected for v2")
        check("incomplete, duplicate or unknown feature IDs" in problems, "both Max and Pinky aliases for same feature rejected as duplicate")
    with TemporaryDirectory(prefix="synthetic-v2-no-heng-", dir=TEST_ROOT) as test:
        data = Path(test)
        make(data, protocol=2, requested=["律印"])
        r = v.verify(data)
        check(r["status"] == "COMPLETE" and not r["coveredEntryAttempts"] and len(r["trials"]) == 18,
              "v2 selection without 衡印 adds no covered-entry trials")
    with TemporaryDirectory(prefix="synthetic-", dir=TEST_ROOT) as test:
        data = Path(test)
        check(v.verify(data)["status"] == "INCOMPLETE", "empty input rejected")
        make(data)
        def fingerprint():
            return {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in data.iterdir()}
        before = fingerprint()
        report = v.verify(data)
        check(before == fingerprint(), "receiver never modifies source captures")
        check(report["status"] == "COMPLETE", "complete synthetic 3-seal requested protocol joins raw, features and 129 windows")
        check(sum(report["phaseWindowsInVerifiedTrials"].values()) == 129, "129 distinct windows")
        check(report["splits"]["holdout"]["verifiedTrialFiles"] == 10 and report["splits"]["holdout"]["verifiedFirstExposures"] == 5,
              "10 held-out trials and five separately counted first exposures")
        check(report["firstExposuresByTarget"] == dict.fromkeys(sid, 3), "first attempt per target per round")
        holds = report["observedPositiveHoldWindows"]
        check(len(holds) == 18 and all(w["longestObservedHold"]["fromRow"] == 17 and w["longestObservedHold"]["throughRow"] == 24 for w in holds),
              "every positive Hold locates exact continuous rows in the original files")
        heng = next(t for t in report["trials"] if t["target"] == "衡印" and t["repetition"] == 2)
        hp = {s["phase"]:s for s in heng["attempts"][0]["phases"]}
        check(hp["Hold"]["current"]["left"] == 8 and hp["Hold"]["current"]["right"] == 0, "衡印 Hold is observable with right hand lost")
        check(hp["Cover"]["usableFrames"] == 0 and hp["Cover"]["missingJoints"]["left"]["IndexTip"] == 8,
              "occlusion cue records full loss and per-joint missingness without asserting occlusion truth")
        check(hp["Reveal"]["usableFrames"] == hp["NearMiss"]["usableFrames"] == 8 and hp["NearMiss"]["label"] == labels["NearMiss"],
              "reveal and pointing near-miss kept separate from positive hold")
        check(all(report["joinedFramesByIntentInVerifiedTrials"][k] > 0 for k in ["entry/律印", "exit/律印", "none", "none/fist", "none/natural-open"]),
              "entry, exit, relaxation and both natural negative classes counted independently")
        for i in (1, 2):
            path = data / f"hands-synthetic-{i}-1.features.jsonl"
            if i == 1:
                change(path, lambda rows: rows[0]["features"].pop())
            else:
                change(path, lambda rows: rows[3].update(label="unlabelled", leftVersion=-100))
        change(data / "hands-synthetic-3-1.jsonl", lambda rows: rows[1].update(time=rows[0]["time"], source="OpenXR / XR Hands / SteamVR"))
        for fn in ("hands-synthetic-4-1.features.jsonl", "hands-synthetic-5-1.jsonl"):
            change(data / fn, lambda rows: rows.pop())
        (data / "hands-stray.jsonl").write_text("", encoding="utf-8")
        # Isolate two-hand loss in otherwise well-formed files; compare its counters with the journal.
        i = next(t["trial"] for t in report["trials"] if t["trial"] > 5 and t["target"] == "律印")
        def remove_right(rows):
            for row in rows:
                if row["label"] == "律印":
                    row["right"] = hand(row["time"], row["right"]["version"], False)
        change(data / f"hands-synthetic-{i}-1.jsonl", remove_right)
        def change_events(rows):
            rows.pop()  # simulate abruptly ending the session
            rows[:] = [e for e in rows if not (e["trial"] == 9 and e["action"] == "phase-end" and e["phase"] == "Hold")]
            rows[2].update(target="瞎猜")
        change(data / "events.jsonl", change_events)
        def change_session(rows):
            rows[0].update(package="com.narutovr.pico.dev", platform="WindowsPlayer", source="尚未初始化")
            rows[0]["trials"][-1]["split"] = "development"
        change(data / "session.json", change_session)
        broken = v.verify(data)
        attempt_errors = set(chain.from_iterable(a["errors"] for t in broken["trials"] for a in t["attempts"]))
        for reason in ("incomplete, duplicate or unknown feature IDs", "raw/feature time, versions or cue label do not join",
                       "duplicate or decreasing frame time", "unexpected raw schema, skeleton or tracking source",
                       "raw/feature row missing", "insufficient continuous observable interval", "phase hand tallies disagree with raw frames",
                       "missing, duplicate or unordered phases"):
            check(reason in attempt_errors, "reject " + reason)
        for reason in ("session open/complete markers absent or misplaced", "journal contradicts planned cue",
                       "incorrect package/platform", "unconfirmed session tracking source", "unreferenced recordings", "wrong round, repetition or split in plan"):
            check(reason in broken["issues"], "reject " + reason)
        check(broken["status"] == "INCOMPLETE", "corrupted session not accepted")
    with TemporaryDirectory(prefix="synthetic-retry-", dir=TEST_ROOT) as test:
        data = Path(test)
        make(data, abort=True)
        aborted = v.verify(data)
        t = aborted["trials"][0]
        check(aborted["status"] == "INCOMPLETE" and t["trialFilesComplete"] and not t["firstExposureVerified"] and
              aborted["interruptions"]["aborted-pause"] == 1, "resumed trial complete but earlier interrupted first exposure cannot be replaced")
        for fn in ("hands-synthetic-1-1.jsonl", "hands-synthetic-1-1.features.jsonl"):
            change(data / fn, lambda rows: rows.__delitem__(slice(8, None)))
        def neutral_only(rows):
            single = [e for e in rows if e.get("trial") == e.get("attempt") == 1]
            terminal = dict(single[-1], time=single[0]["time"] + .9, phase="Neutral", label="none", rows=8,
                            leftValid=8, rightValid=8, bothValid=8)
            rows[:] = [rows[0], single[0], single[1], terminal] + [e for e in rows[1:] if not e in single]
        change(data / "events.jsonl", neutral_only)
        recovered = v.verify(data)
        check(recovered["status"] == "COMPLETE_WITH_RETRIES" and recovered["trials"][0]["firstExposureVerified"],
              "neutral-only pause kept in history; fresh subsequent entry remains the first exposure")
    return dict(origin="local synthetic self-test, no headset, no participant samples", v1Windows=129, v2Windows=147, fixtureInputDirectory=str(TEST_ROOT),
                verifiedChecks=checks, count=len(checks), verifierSha256=hashlib.sha256((HERE.parent/"verify_capture.py").read_bytes()).hexdigest())


if __name__ == "__main__":
    result = run()
    (HERE / "result.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"PASS {result['count']} receiver checks (synthetic only)")

