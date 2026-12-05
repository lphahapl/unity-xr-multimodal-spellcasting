import json
import tempfile
import unittest
from pathlib import Path
from export_experiment import export
from participant_manifest import ROOT, derive, freeze, sha, validate

BASE = ROOT / "Library/ParticipantManifestTests1128"; BASE.mkdir(parents=True, exist_ok=True)


class MappingTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(dir=BASE); self.root = Path(self.temp.name)
        template = self.root / "模板.asset"; template.write_text("SYNTHETIC TEMPLATE", encoding="utf-8")
        version = freeze(self.root / "frozen", [("衡印", template)])
        self.value = {"schema": 1, "example": True, "batchId": "SYNTHETIC-NO-WEARER", "participants": [
            {"id": pid, "status": "not-recorded"} for pid in ("P01", "P02", "P03")], "templateVersions": [version], "sessions": []}
        self.file = self.root / "map.json"

    def tearDown(self):
        self.temp.cleanup()

    def check(self):
        self.file.write_text(json.dumps(self.value, ensure_ascii=False), encoding="utf-8")
        return validate(self.file)

    def add_session(self, pid="P01", sid="SYNTHETIC-SESSION-1"):
        source = self.root / sid; source.mkdir()
        (source / "session.json").write_text('{"protocolVersion":2,"source":"synthetic"}')
        events = [dict(action="trial-start", time=1, round=1, trial=2, attempt=1, target="衡印"),
                  dict(action="aborted-pause", time=2, round=1, trial=2, attempt=1),
                  dict(action="trial-start", time=3, round=1, trial=2, attempt=2, target="衡印"),
                  dict(action="cue", time=4, round=1, trial=2, attempt=2, phase="CoveredEnter"),
                  dict(action="trial-complete", time=5, round=1, trial=2, attempt=2, rows=1)]
        (source / "events.jsonl").write_text("\n".join(map(json.dumps, events)) + "\n")
        (source / "hands-synthetic.jsonl").write_text(json.dumps({"evidence": "synthetic", "session": sid}) + "\n")
        target = self.root / (sid + "-export"); export(source, target, data_role="evaluation-candidate")
        index = self.root / "Index"; receipts = index / "receipts"; receipts.mkdir(parents=True, exist_ok=True)
        binding = {"sessionId": sid, "wearer": pid, "role": "five"}
        binding_path = index / (sid + ".json"); binding_path.write_text(json.dumps(binding))
        receipt = dict(binding, sessionSha256=sha(source / "session.json"), eventsSha256=sha(source / "events.jsonl"),
                       all45Closed=True, sealedRounds=[1, 2, 3] if pid == "P03" else [3], notice="SYNTHETIC TEST RECEIPT, NO WEARER")
        receipt_path = receipts / (sid + ".json"); receipt_path.write_text(json.dumps(receipt))
        mapping = {"participantId": pid, "sessionId": sid, "templateVersionId": self.value["templateVersions"][0]["templateVersionId"],
                   "receiptPath": str(receipt_path), "receiptSha256": sha(receipt_path), "bindingPath": str(binding_path), "bindingSha256": sha(binding_path),
                   "templateUse": "offline-replay", "dataRole": "evaluation-candidate", "exportPath": str(target / "export.json"),
                   "exportSha256": sha(target / "export.json"), "sha256IndexPath": str(target / "sha256.json"), "sha256IndexSha256": sha(target / "sha256.json"), "videos": []}
        self.value["sessions"].append(mapping)
        next(p for p in self.value["participants"] if p["id"] == pid)["status"] = "recorded"
        return mapping

    def test_unrecorded_example_is_not_collected(self):
        result = validate(Path(__file__).with_name("participants.example.json"))
        self.assertEqual(result["status"], "example-only")
        self.assertEqual(result["unrecordedParticipants"], ["P01", "P02", "P03"])
        self.assertEqual(result["trials"], [])

    def test_keeps_retry_key_and_video_key(self):
        mapping = self.add_session()
        video = self.root / "synthetic.mp4"; video.write_bytes(b"SYNTHETIC NOT A REAL VIDEO")
        anchors = self.root / "anchors.json"; anchors.write_text(json.dumps([{"sessionId": mapping["sessionId"], "eventLine": 4, "videoSeconds": 2.5}]))
        mapping["videos"] = [{"path": str(video), "sha256": sha(video), "anchorsPath": str(anchors), "anchorsSha256": sha(anchors)}]
        result = self.check()
        self.assertEqual(result["errors"], [])
        self.assertEqual([(x["round"], x["trial"], x["attempt"]) for x in result["trials"]], [(1, 2, 1), (1, 2, 2)])
        self.assertEqual(result["trials"][0]["videoStatus"], "no-anchor-for-this-attempt")
        self.assertEqual(result["trials"][1]["videos"][0]["eventId"], "SYNTHETIC-SESSION-1:events:4")
        self.assertEqual(result["trials"][1]["templateUse"], "offline-replay")

    def test_duplicate_session_is_rejected(self):
        mapping = self.add_session(); duplicate = dict(mapping, participantId="P02")
        self.value["sessions"].append(duplicate); self.value["participants"][1]["status"] = "recorded"
        self.assertEqual(self.check()["status"], "invalid")

    def test_derive_reads_single_registration_and_detects_conflict(self):
        mapping = self.add_session()
        self.value = derive([mapping["receiptPath"]], [mapping["exportPath"]], self.value["templateVersions"][0]["manifestPath"], example=True)
        self.assertEqual(self.check()["errors"], [])
        self.assertEqual(self.value["sessions"][0]["participantId"], "P01")
        self.value["sessions"][0]["participantId"] = "P02"
        self.value["participants"][1]["status"] = "recorded"
        result = self.check()
        self.assertEqual(result["status"], "invalid")
        self.assertIn("bind/finish", result["errors"][0])

    def test_template_and_raw_tampering_rejected(self):
        mapping = self.add_session()
        frozen = Path(self.value["templateVersions"][0]["manifestPath"])
        template = frozen.parent / read_file(frozen)["files"][0]["path"]
        template.write_text("CHANGED", encoding="utf-8")
        self.assertEqual(self.check()["status"], "invalid")
        template.write_text("SYNTHETIC TEMPLATE", encoding="utf-8")
        raw = Path(mapping["exportPath"]).parent / "capture/SYNTHETIC-SESSION-1/hands-synthetic.jsonl"
        raw.write_text("ALTERED RAW", encoding="utf-8")
        self.assertEqual(self.check()["status"], "invalid")

    def test_p03_holdout_does_not_rewrite_original_split(self):
        self.value["partitionPolicy"] = "p01-p02-last-round-and-p03-all-heldout"
        self.add_session("P03", "SYNTHETIC-P03")
        result = self.check()
        self.assertEqual(result["errors"], [])
        self.assertTrue(all(t["evaluationPartition"] == "sealed-holdout" for t in result["trials"]))
        self.assertTrue(all(t["sourceSplit"] == [] for t in result["trials"]))

    def test_fitting_source_cannot_be_relabelled_evaluation(self):
        mapping = self.add_session(); exported = Path(mapping["exportPath"]); data = read_file(exported)
        data["exportDeclaredDataRole"] = "template-fitting"
        exported.write_text(json.dumps(data), encoding="utf-8"); mapping["exportSha256"] = sha(exported)
        self.assertEqual(self.check()["status"], "invalid")


def read_file(path):
    return json.loads(path.read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main(verbosity=2)
