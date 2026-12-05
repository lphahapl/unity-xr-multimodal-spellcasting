"""用采集方真实bind/finish/review函数生成合成回执，验证通用落盘接收，不涉及佩戴数据。"""
import importlib.util
import json
import tempfile
import unittest
from pathlib import Path
from export_experiment import export
from participant_manifest import ROOT, derive, freeze, sha, validate

SOURCE = ROOT / "Tools/Validation/Evidence/PicoSealCalibration1128/capture/plans/wearer_session.py"
spec = importlib.util.spec_from_file_location("capture_authority_for_negative_test", SOURCE)
authority = importlib.util.module_from_spec(spec); spec.loader.exec_module(authority)
BASE = ROOT / "Library/NegativeIngestTests1129"; BASE.mkdir(parents=True, exist_ok=True)


def write(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding="utf-8")


def read(path):
    return json.loads(path.read_text(encoding="utf-8"))


class NegativeIngestTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(dir=BASE); self.root = Path(self.temp.name)
        self.sid = "native-20000101-000000-00000099"; self.session = self.root / self.sid; self.session.mkdir()
        self.index = self.root / "Index"
        write(self.session / "session.json", dict(package="com.narutovr.pico.sealcapture", appVersion="1.1.0", platform="Android",
              protocolVersion=2, requested=authority.FIVE, trials=[dict(round=1 + n // 15, trial=n + 1) for n in range(45)],
              build="SYNTHETIC-CAPTURE-BUILD-GUID", source="SYNTHETIC INPUT, NO WEARER"))
        events = []
        for trial in range(1, 5):
            raw, features = f"hands-{trial}.jsonl", f"hands-{trial}.features.jsonl"
            (self.session / raw).write_text('{"synthetic":true}\n'); (self.session / features).write_text('{"synthetic":true}\n')
            start = (trial - 1) * 4 + 1
            for action, moment in [("trial-start", start - .5), ("cue", start), ("phase-end", start + 2.4), ("trial-complete", start + 2.5)]:
                events.append(dict(action=action, time=moment, round=1, trial=trial, attempt=1, phase="Hold", file=raw,
                                   featureFile=features, target="原屏显印", rows=1))
        (self.session / "events.jsonl").write_text("\n".join(json.dumps(e, ensure_ascii=False) for e in events) + "\n", encoding="utf-8")
        authority.bind("P01", "negative", self.sid, self.index)
        authority.finish(self.session, self.index)
        self.receipt = self.index / "receipts" / (self.sid + ".json")
        self.exported = self.root / "export"; export(self.session, self.exported, data_role="evaluation-candidate")
        template = self.root / "template.asset"; template.write_text("SYNTHETIC TEMPLATE ONLY")
        publication = self.root / "publication.json"; write(publication, {"profiles": {"衡印": {"after": sha(template)}}})
        self.frozen = freeze(self.root / "frozen", [("衡印", template)], publication)
        self.map_path = self.root / "map.json"
        self.notes = self.root / "observations.json"
        observations = []
        for trial, status in [(1, "as-cued"), (2, "standard-zhun"), (3, "as-cued"), (4, "unknown")]:
            row = dict(trial=trial, attempt=1, status=status, source="direct-observer", reference="SYNTHETIC TEST, not a real observation",
                       fromHoldSeconds=.4, toHoldSeconds=1.3)
            if trial == 3:
                row.update(leftAtStart="front", leftAtHold="back", sameHandShape=True)
            observations.append(row)
        write(self.notes, dict(sessionId=self.sid, wearer="P01", observations=observations))

    def tearDown(self):
        self.temp.cleanup()

    def mapping(self, reviewed=False):
        reviews = []
        if reviewed:
            authority.review(self.sid, self.notes, self.index)
            reviews = [self.index / "reviewed" / (self.sid + "-" + sha(self.notes) + ".json")]
        value = derive([self.receipt], [self.exported / "export.json"], self.frozen["manifestPath"], example=True,
                       reviewed=reviews, observations=[self.notes] if reviewed else [])
        write(self.map_path, value)
        return value

    def test_unreviewed_is_not_a_denominator(self):
        self.mapping(); result = validate(self.map_path)
        self.assertEqual(result["errors"], [])
        self.assertEqual(result["negativeDenominators"][0]["seconds"], 0)
        self.assertEqual(result["negativeDenominators"][0]["reviewState"], "not-reviewed")
        self.assertFalse(result["negativeDenominatorsUsable"])

    def test_selected_review_counts_only_intervals_and_keeps_builds_separate(self):
        self.mapping(True); result = validate(self.map_path)
        self.assertEqual(result["errors"], [])
        group = result["negativeDenominators"][0]
        self.assertAlmostEqual(group["seconds"], 1.8)
        self.assertEqual([i["trial"] for i in group["intervals"]], [1, 3])
        self.assertEqual(group["attempts"], 2)
        self.assertEqual([x["reason"] for x in group["excluded"]], ["standard-zhun", "unknown"])
        self.assertIsNone(group["falsePositiveRate"])
        self.assertFalse(result["negativeDenominatorsUsable"], "synthetic example must never become human statistics")
        trial = result["trials"][0]
        self.assertEqual(trial["captureIdentity"]["build"], "SYNTHETIC-CAPTURE-BUILD-GUID")
        self.assertNotEqual(trial["templateIdentity"]["publicationSha256"], trial["captureIdentity"]["build"])
        self.assertTrue(trial["captureIdentity"]["apkSha256"].startswith("unknown"))

    def test_observation_bytes_must_match_selected_sha(self):
        value = self.mapping(True); self.notes.write_text('{"tampered":true}')
        value["sessions"][0]["negativeReview"]["observationsSha256"] = sha(self.notes); write(self.map_path, value)
        result = validate(self.map_path)
        self.assertEqual(result["status"], "invalid"); self.assertEqual(result["negativeDenominators"], [])

    def test_out_of_window_or_positive_promotion_rejected(self):
        value = self.mapping(True); reference = value["sessions"][0]["negativeReview"]; review_path = Path(reference["reviewedPath"])
        reviewed = read(review_path); reviewed["holdSegments"][0]["eligibleInterval"][1] += 20
        write(review_path, reviewed); reference["reviewedSha256"] = sha(review_path); write(self.map_path, value)
        self.assertEqual(validate(self.map_path)["status"], "invalid")
        reviewed["holdSegments"][0]["eligibleInterval"][1] -= 20
        reviewed["holdSegments"][1].update(eligibleNegative=True, eligibleInterval=[5.4, 6.3])
        write(review_path, reviewed); reference["reviewedSha256"] = sha(review_path); write(self.map_path, value)
        self.assertEqual(validate(self.map_path)["status"], "invalid")

    def test_wrong_review_directory_and_duplicate_selection_rejected(self):
        value = self.mapping(True); reference = value["sessions"][0]["negativeReview"]
        original = Path(reference["reviewedPath"]); wrong = self.root / original.name; wrong.write_bytes(original.read_bytes())
        reference["reviewedPath"] = str(wrong); write(self.map_path, value)
        self.assertEqual(validate(self.map_path)["status"], "invalid")
        with self.assertRaises(ValueError):
            derive([self.receipt], [self.exported / "export.json"], self.frozen["manifestPath"], example=True,
                   reviewed=[original, wrong], observations=[self.notes])

    def test_legacy_plan_remains_excluded(self):
        value = self.mapping(); mapping = value["sessions"][0]
        for path_key, sha_key in [("bindingPath", "bindingSha256"), ("receiptPath", "receiptSha256")]:
            path = Path(mapping[path_key]); old = read(path); old.pop("externalPlanVersion", None); write(path, old); mapping[sha_key] = sha(path)
        write(self.map_path, value); result = validate(self.map_path)
        self.assertEqual(result["errors"], [])
        self.assertEqual(result["negativeDenominators"][0]["reviewState"], "legacy-ineligible")
        self.assertEqual(result["negativeDenominators"][0]["seconds"], 0)

    def test_publication_mismatch_rejected(self):
        wrong = self.root / "wrong-publication.json"; write(wrong, {"profiles": {"衡印": {"after": "0" * 64}}})
        with self.assertRaises(ValueError):
            freeze(self.root / "wrong-frozen", [("衡印", self.root / "template.asset")], wrong)


if __name__ == "__main__":
    unittest.main(verbosity=2)
