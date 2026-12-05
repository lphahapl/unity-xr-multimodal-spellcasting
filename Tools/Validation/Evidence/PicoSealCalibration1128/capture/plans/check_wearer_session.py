"""Replay the field operator's receipt path using synthetic R2 files and no devices."""
import json
import os
import tempfile
from pathlib import Path
import sys

import wearer_session as operator

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "selftest"))
from run_selftest import make, v


def run():
    scratch = operator.ROOT / "Library/SealCalibration1128/ReceiverTest"
    scratch.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=scratch) as tmp:
        work = Path(tmp)
        index = work / "index"
        main = work / "native-20000101-000000-00000001"
        main.mkdir()
        make(main, protocol=2, requested=operator.FIVE)
        info = operator.read(main / "session.json")
        info["appVersion"] = "1.1.0"
        (main / "session.json").write_text(json.dumps(info, ensure_ascii=False), encoding="utf-8")
        check = v.verify(main)
        assert check["status"] == "COMPLETE", check["issues"]
        for n, wearer in enumerate(("P01", "P02", "P03"), 1):
            if n > 1:
                other = work / ("native-20000101-000000-0000000" + str(n))
                other.mkdir()
                for name in ("session.json", "events.jsonl"):
                    (other / name).write_bytes((main / name).read_bytes())
                for raw in main.glob("hands-*.jsonl"):
                    os.link(raw, other / raw.name)
            else:
                other = main
            operator.bind(wearer, "five", other.name, index)
            record = operator.finish(other, index)
            assert record["all45Closed"]
            assert record["sealedRounds"] == ([1, 2, 3] if n == 3 else [3])
        for wearer, sid in (("P02", main.name), ("P01", "native-20000101-000000-00000007")):
            try:
                operator.bind(wearer, "five", sid, index)
            except ValueError:
                pass
            else:
                raise AssertionError("duplicate session / duplicate wearer not detected")
        short = work / "native-20000101-000000-00000009"
        short.mkdir()
        (short / "session.json").write_bytes((main / "session.json").read_bytes())
        events = [json.loads(row) for row in (main / "events.jsonl").read_text(encoding="utf-8").splitlines()]
        lines = [e for e in events if 0 < e["trial"] <= 4]
        (short / "events.jsonl").write_text("".join(json.dumps(e) + "\n" for e in lines), encoding="utf-8")
        operator.bind("P01", "negative", short.name, index)
        try:
            operator.finish(short, index)
        except ValueError as exc:
            assert "试次文件缺失" in str(exc)
        else:
            raise AssertionError("missing files went unnoticed")
        for e in lines:
            for key in ("file", "featureFile"):
                name = e.get(key)
                if name and not (short / name).exists():
                    os.link(main / name, short / name)
        receipt = operator.finish(short, index)
        assert not receipt["missingOrIncomplete"]
        assert [s["intendedExternalAction"] for s in receipt["holdSegments"]] == list(operator.NEGATIVES)
        assert all(s["end"] > s["start"] and s["observedAction"] is None for s in receipt["holdSegments"])
        assert not any(s["eligibleNegative"] for s in receipt["holdSegments"])
        original = (index / "receipts" / (short.name + ".json")).read_bytes()
        notes = work / "observations.json"
        def audit(rows):
            notes.write_text(json.dumps(dict(sessionId=short.name, wearer="P01", observations=rows)), encoding="utf-8")
            return operator.review(short.name, notes, index)["holdSegments"]
        def annotated(trial, status, **extras):
            return dict(trial=trial, attempt=1, status=status, source="synced-oblique-video",
                        reference="fixture-clip frame 300", **extras)
        swapped = annotated(3, "as-cued", leftAtStart="front", leftAtHold="back", sameHandShape=True,
                            fromHoldSeconds=.4, toHoldSeconds=1.3)
        seen = audit([annotated(1, "as-cued", fromHoldSeconds=.2, toHoldSeconds=1.8),
                      annotated(3, "standard-zhun"), annotated(4, "other")])
        assert [s["eligibleNegative"] for s in seen] == [True, False, False, False]
        assert seen[2]["observedAction"] == "standard-zhun"
        assert not audit([annotated(3, "unknown")])[2]["eligibleNegative"]
        seen = audit([swapped])[2]
        assert seen["eligibleInterval"] == [seen["start"]+.4, seen["start"]+1.3]
        for row in (dict(swapped, leftAtHold="front"), dict(swapped, sameHandShape=False),
                    dict(swapped, source="tracking-space-z"), dict(swapped, toHoldSeconds=8)):
            try:
                audit([row])
            except ValueError:
                pass
            else:
                raise AssertionError("unverified negative accepted")
        assert (index / "receipts" / (short.name + ".json")).read_bytes() == original
        # A reissued bind/finish must keep a pre-update session's actual instructions.
        old_index = work / "legacy"
        old_index.mkdir()
        old = dict(sessionId=short.name, wearer="P01", role="negative",
                   declaredSequence=["separated-fists","left-near-right-far","right-near-left-far","everyday-grasp"])
        (old_index / (short.name+".json")).write_text(json.dumps(old), encoding="utf-8")
        assert operator.bind("P01", "negative", short.name, old_index) == old
        old_rows = operator.finish(short, old_index)["holdSegments"]
        assert [s["intendedExternalAction"] for s in old_rows] == old["declaredSequence"]
        try:
            operator.review(short.name, notes, old_index)
        except ValueError:
            pass
        else:
            raise AssertionError("legacy trial admitted to revised negative cohort")
        return dict(scope="Offline synthetic R2 data only", receiver=check["status"], trials=45,
                    bindings=3, protectedCases=["duplicate wearer", "duplicate session"],
                    sealedRoundsByWearer={"P01": [3], "P02": [3], "P03": [1, 2, 3]},
                    secondarySession={"externalPlanVersion": 2, "completedHoldWindows": 4,
                                      "labels": list(operator.NEGATIVES), "physicalActionInferred": False,
                                      "standardZhunExcluded": True, "occludedExcluded": True,
                                      "onlyVerifiedReversedWindow": True, "legacyUnchanged": True})


if __name__ == "__main__":
    result = run()
    out = Path(__file__).resolve().parents[1] / "evidence/R2/short-plan-v2-check.json"
    out.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("PASS five-seal receiver, anonymous bindings, four revised cues, reviewed intervals and legacy isolation")
