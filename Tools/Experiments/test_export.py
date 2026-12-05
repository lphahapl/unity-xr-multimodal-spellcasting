import json
import tempfile
import unittest
from pathlib import Path
from export_experiment import export

BASE = Path(__file__).resolve().parents[2] / "Library/ExperimentExportTests1128"
BASE.mkdir(parents=True, exist_ok=True)


class ExportTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(dir=BASE)
        self.root = Path(self.temp.name)
        self.source = self.root / "files/Diagnostics/experiments/source"
        self.source.mkdir(parents=True)
        self.write("manifest.json", {"experimentId": "fixture", "execution": "unknown", "batchId": "batch-test",
                                     "persistentRoot": "/sdcard/Android/data/example/files", "evidenceLevel": "synthetic-export-test"})

    def tearDown(self):
        self.temp.cleanup()

    def write(self, name, value):
        (self.source / name).write_text(json.dumps(value), encoding="utf-8")

    def rows(self, name, values):
        (self.source / name).write_text("\n".join(json.dumps(x) for x in values) + "\n", encoding="utf-8")

    def test_interruption_and_broken_tail(self):
        self.rows("timeline.jsonl", [{"kind": "trial-start", "trial": 1, "seq": 1, "detail": '{"trial":1,"prompt":"test"}'}])
        with (self.source / "timeline.jsonl").open("a") as f:
            f.write('{"unfinished":')
        before = (self.source / "timeline.jsonl").read_bytes()
        result = export(self.source, self.root / "out")
        self.assertEqual(result["trials"][0]["outcome"], "interrupted")
        self.assertIsNone(result["trials"][0]["elapsed"])
        self.assertTrue(result["warnings"])
        self.assertEqual((self.root / "out/raw/timeline.jsonl").read_bytes(), before)
        self.assertEqual((self.source / "timeline.jsonl").read_bytes(), before)

    def test_no_false_success_or_source_inference(self):
        self.rows("trials.jsonl", [{"trial": 1, "outcome": "unknown-not-observed"}, {"trial": 2, "outcome": "no-samples"}])
        result = export(self.source, self.root / "out")
        self.assertEqual(result["execution"], "unknown")
        self.assertEqual(result["transport"], "unknown")
        self.assertEqual([t["outcome"] for t in result["trials"]], ["unknown-not-observed", "no-samples"])

    def test_device_path_remap_and_missing_link(self):
        linked = self.root / "files/SealRecordings/a.jsonl"; linked.parent.mkdir(); linked.write_text("{}\n")
        self.rows("links.jsonl", [{"path": "/sdcard/Android/data/example/files/SealRecordings/a.jsonl", "role": "raw"},
                                 {"path": "/sdcard/Android/data/example/files/missing.jsonl", "role": "missing"}])
        result = export(self.source, self.root / "out", persistent_root=self.root / "files")
        self.assertEqual(result["links"][0]["exported"], "linked/0/a.jsonl")
        self.assertIsNone(result["links"][1]["exported"])
        self.assertTrue(result["warnings"])

    def test_duplicate_event_and_trial(self):
        row = {"kind": "seal-confirmed", "seq": 1, "sourceKey": "session:1"}
        self.rows("timeline.jsonl", [row, row])
        self.rows("trials.jsonl", [{"trial": 1, "outcome": "no-samples"}, {"trial": 1, "outcome": "observed"}])
        result = export(self.source, self.root / "out")
        self.assertEqual(result["timelineRows"], 1)
        self.assertEqual(result["trials"][0]["outcome"], "no-samples")
        self.assertEqual(len(result["warnings"]), 2)

    def test_capture_preserves_unknown_and_attempts(self):
        capture = self.root / "native-original-id"; capture.mkdir()
        (capture / "session.json").write_text('{"source":"unknown"}')
        events = [{"round": 1, "trial": 1, "attempt": 1, "action": "aborted-pause"},
                  {"round": 1, "trial": 1, "attempt": 2, "action": "trial-complete", "rows": 0}]
        (capture / "events.jsonl").write_text("\n".join(map(json.dumps, events)) + "\n")
        result = export(self.source, self.root / "out", captures=[capture])
        self.assertEqual(result["links"][0]["originalProvenance"]["device"], "unknown")
        self.assertEqual(result["captureAttempts"][0]["outcome"], "interrupted")
        self.assertEqual(result["captureAttempts"][1]["outcome"], "capture-no-samples")
        self.assertEqual((capture / "session.json").read_text(), '{"source":"unknown"}')

    def test_forbids_overwrite_and_enforces_capacity(self):
        result = export(self.source, self.root / "out", max_bytes=1)
        self.assertTrue(result["warnings"])
        self.assertEqual(result["bytesCopied"], 0)
        with self.assertRaises(ValueError):
            export(self.source, self.root / "out")
        with self.assertRaises(ValueError):
            export(self.source, self.source / "sub")

    def test_video_anchor_uses_existing_event_and_clock(self):
        capture = self.root / "original"; capture.mkdir()
        (capture / "session.json").write_text('{"source":"unknown"}')
        (capture / "events.jsonl").write_text('{"action":"cue","time":20,"trial":1,"attempt":2}\n'
                                             '{"action":"phase-end","time":25,"trial":1,"attempt":2}\n')
        result = export(self.source, self.root / "out", captures=[capture], video_anchors=[
            {"sessionId": "original", "eventLine": 1, "videoSeconds": 10.5, "video": "operator-video.mp4"}])
        self.assertEqual(result["videoTimeline"][1]["videoSeconds"], 15.5)
        self.assertEqual(result["videoTimeline"][1]["eventId"], "original:events:2")

    def test_capture_only_and_protocol_v2_do_not_require_new_game_package(self):
        capture = self.root / "v2-session"; capture.mkdir()
        (capture / "session.json").write_text('{"protocolVersion":2,"trials":[{"trialKind":"heng-covered-entry"}]}')
        (capture / "events.jsonl").write_text('{"action":"session-open","trial":0}\n'
            '{"action":"cue","time":10,"round":3,"trial":33,"attempt":2,"trialKind":"heng-covered-entry","phase":"CoveredEnter"}\n'
            '{"action":"trial-complete","time":20,"round":3,"trial":33,"attempt":2,"rows":40}\n')
        result = export(capture, self.root / "out", batch_id="before-recording")
        self.assertEqual(result["execution"], "capture-import")
        self.assertEqual(result["links"][0]["declaredContract"], 2)
        self.assertEqual(result["captureAttempts"][0]["trialKind"], "heng-covered-entry")
        self.assertEqual(result["captureAttempts"][0]["trial"], 33)
        self.assertEqual(len(result["captureAttempts"]), 1)
        self.assertFalse((capture / "manifest.json").exists())
        # session-open也可能携带trial=1，不能凭此制造attempt=0。
        with (capture / "events.jsonl").open("a") as stream:
            stream.write('{"action":"session-open","trial":1,"attempt":0}\n')
        result = export(capture, self.root / "out2")
        self.assertEqual(len(result["captureAttempts"]), 1)
        (capture / "session.json").write_text('{"broken":')
        result = export(capture, self.root / "out3")
        self.assertTrue(result["warnings"])
        self.assertEqual((self.root / "out3/capture/v2-session/session.json").read_text(), '{"broken":')


if __name__ == "__main__":
    unittest.main(verbosity=2)
