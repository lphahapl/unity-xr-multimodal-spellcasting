"""Read-only check for the on-site operator. No screen or application state changes."""
import argparse
import json
import re
import subprocess
from pathlib import Path

ROOT = "/sdcard/Android/data/com.narutovr.pico.sealcapture/files/SealRecordings"


def latest_sample(adb, serial):
    def read(*args):
        result = subprocess.run([str(adb), "-s", serial, "exec-out", *args],
                                capture_output=True, timeout=20)
        if result.returncode:
            raise RuntimeError(result.stderr.decode("utf8", "replace").strip() or
                               result.stdout.decode("utf8", "replace").strip() or "ADB read failed")
        return result.stdout.decode("utf8").splitlines()

    def parse(lines):
        result = []
        for line in lines:
            try:
                result.append(json.loads(line))
            except ValueError:
                pass  # The last buffered line can still be in flight.
        return result

    sessions = [s for s in read("ls", "-1t", ROOT) if re.fullmatch(r"native-\d{8}-\d{6}-[a-f0-9]{8}", s)]
    if not sessions:
        return {"status": "no session has opened"}
    session = sessions[0]
    folder = ROOT + "/" + session + "/"
    manifest = json.loads("\n".join(read("cat", folder + "session.json")))
    events = parse(read("cat", folder + "events.jsonl"))
    cues = [e for e in events if e.get("action") == "cue" and e.get("file")]
    info = {"sessionId": session, "protocolVersion": manifest.get("protocolVersion", 1),
            "lastEvent": events[-1].get("action") if events else None}
    if not cues:
        return dict(info, status="waiting for both hands at startup")
    tried = set()
    for cue in reversed(cues):
        file, feature_file = cue["file"], cue["featureFile"]
        if file in tried:
            continue
        if len(tried) == 2:
            break
        tried.add(file)
        if not re.fullmatch(r"hands-\d{8}-\d{6}-[a-f0-9]{32}\.jsonl", file) or feature_file != file[:-6] + ".features.jsonl":
            raise ValueError("unexpected recording filename")
        raw = parse(read("tail", "-n", "12", folder + file))
        features = parse(read("tail", "-n", "64", folder + feature_file))
        pairs = {(f["time"], f["leftVersion"], f["rightVersion"], f["label"]): f for f in features}
        for frame in reversed(raw):
            left, right = frame["left"], frame["right"]
            f = pairs.get((frame["time"], left["version"], right["version"], frame["label"]))
            if f is not None:
                # The last flushed row may still belong to the preceding cue.
                matched = next((e for e in reversed(cues) if e["file"] == file and
                                e["label"] == frame["label"] and e["time"] <= frame["time"] + .05), {})
                return dict(info, status="paired native recording rows received", trial=cue["trial"], target=cue["target"],
                            trialKind=cue.get("trialKind", "standard"), framePhase=matched.get("phase"),
                            frameLabel=frame["label"], source=frame.get("source"), frameTime=frame["time"],
                            leftProviderState=left.get("xrProviderSampleState"), rightProviderState=right.get("xrProviderSampleState"),
                            leftValidJoints=sum(left["jointValid"]), rightValidJoints=sum(right["jointValid"]),
                            leftCurrent=left["tracked"] and left["fresh"], rightCurrent=right["tracked"] and right["fresh"],
                            featureCount=len(f["features"]), validFeatures=sum(x["valid"] for x in f["features"]))
    return dict(info, status="trial started; waiting for flushed matching rows")


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--adb", type=Path, required=True)
    p.add_argument("--serial", required=True)
    args = p.parse_args()
    print(json.dumps(latest_sample(args.adb, args.serial), ensure_ascii=False))
