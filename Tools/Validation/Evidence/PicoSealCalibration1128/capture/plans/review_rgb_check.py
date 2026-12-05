"""Review one copied R4 device-check directory. Does not access the headset."""
import argparse
from bisect import bisect_left
import hashlib
import json
import math
from pathlib import Path
import statistics
import subprocess
import tempfile

import numpy as np
from PIL import Image, ImageDraw


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def lines(path):
    with path.open(encoding="utf-8-sig") as stream:
        for line in stream:
            if line.strip():
                yield json.loads(line)


def nearest_ms(samples, point, limit_ms=100):
    i = bisect_left(samples, point)
    candidates = samples[max(0, i - 1):i + 1]
    gap = min(abs(t - point) for t in candidates) * 1000 if candidates else None
    return gap if gap is not None and gap <= limit_ms else None


def stats(values):
    values = [float(v) for v in values if v is not None and math.isfinite(v)]
    if not values:
        return None
    return {"count": len(values), "median": statistics.median(values),
            "p95": float(np.percentile(values, 95)), "max": max(values)}


def prepare_movie(images, seconds, directory):
    import imageio_ffmpeg
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    # Explicit ffconcat paths and per-frame time base preserve gaps in the committed sequence.
    def quote(p):
        return "'" + p.resolve().as_posix().replace("'", "'\\''") + "'"
    with tempfile.TemporaryDirectory(dir=directory) as scratch:
        concat = Path(scratch)/"frames.txt"
        intervals = [b - a for a, b in zip(seconds, seconds[1:])]
        exposure = max(.001, statistics.median(intervals)) if intervals else .1
        entries = ["ffconcat version 1.0"]
        for frame, duration in zip(images, [*intervals, exposure]):
            entries.extend(["file " + quote(frame), "option framerate 1000", f"duration {max(.001,duration):.6f}"])
        entries.extend(["file " + quote(images[-1]), "option framerate 1000"])
        concat.write_text("\n".join(entries) + "\n", encoding="utf8")
        movie = directory/"rgb-preview.mp4"
        subprocess.run([ffmpeg, "-v", "error", "-nostdin", "-y", "-f", "concat", "-safe", "0",
                        "-i", str(concat), "-fps_mode", "vfr", "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2",
                        "-c:v", "libx264", "-pix_fmt", "yuv420p", "-movflags", "+faststart", str(movie)], check=True)
        subprocess.run([ffmpeg, "-v", "error", "-xerror", "-nostdin", "-i", str(movie),
                        "-fps_mode:v", "passthrough", "-enc_time_base:v", "demux", "-f", "null", "-"], check=True)


def review(folder, output, make_movie):
    session = read(folder/"session.json")
    events = list(lines(folder/"events.jsonl"))
    starts = {row["file"]:row for row in events if row["action"] == "trial-start"}
    ends = {row["file"]:row["time"] for row in events if row["action"]=="trial-complete" or row["action"].startswith("aborted-")}
    windows = {}
    references = {side: set() for side in ("left", "right")}
    raw_count = 0
    for name in sorted(starts):
        if Path(name).name != name:
            raise ValueError("Unexpected joint path")
        trial = starts[name]
        window={"trial":trial["trial"],"attempt":trial["attempt"],"start":trial["time"],"end":ends.get(name),
                "raw":set(),"left":set(),"right":set()}
        for row in lines(folder/name):
            raw_count += 1
            window["raw"].add(row["time"])
            for side, times in references.items():
                hand = row.get(side) or {}
                if hand.get("xrProviderSampleState") == 1 and hand.get("xrJointPoseValidMask", 0):
                    observed=hand["observedAt"]
                    if window["end"] is not None and window["start"]<=observed<=window["end"]:
                        times.add(observed); window[side].add(observed)
        for key in ("raw","left","right"):
            window[key]=sorted(window[key])
        windows[name]=window
    records = []
    hashes = set()
    previous = None
    for index in sorted((folder/"rgb").glob("run-*/frames/*/index.json")):
        info = read(index)
        p = index.with_name("frame.jpg")
        if info["file"] != p.name or p.stat().st_size != info["fileBytes"]:
            raise ValueError("Uncommitted image pair: " + str(index))
        with Image.open(p) as im:
            if im.size != (info["width"], info["height"]):
                raise ValueError("JPEG size mismatch: " + str(p))
            colors = np.asarray(im.convert("RGB").resize((64, 48)), dtype=float)
        hashes.add(hashlib.sha256(p.read_bytes()).hexdigest())
        difference = float(np.abs(colors-previous).mean()) if previous is not None else None
        previous = colors
        records.append((info["stamp"], p, float(colors.mean()), float(colors.std()), difference))
    records.sort(key=lambda r:r[0]["sessionTimeAfter"])
    times = [r[0]["sessionTimeAfter"] for r in records]
    active = [r[0] for r in records if r[0]["jointActive"] and r[0]["jointFile"] in windows]
    converted = [s for s in active if s["convertedTimeValid"]]
    gaps = [(b-a)*1000 for a,b in zip(times, times[1:])]
    # Capture-vs-observation differences are pairing distances, not hand pose accuracy.
    def pair(stamps,clock,sides=("left","right")):
        result={}
        for side in sides:
            values=[]
            for st in stamps:
                window=windows[st["jointFile"]]
                point=st[clock]
                if (st["trial"],st["attempt"])!=(window["trial"],window["attempt"]) or window["end"] is None or not window["start"]<=point<=window["end"]:
                    values.append(None)
                else:
                    values.append(nearest_ms(window[side],point))
            result[side]={"matched":sum(v is not None for v in values),"unmatched":values.count(None),"distanceMs":stats(values)}
        return result
    out = {"session":folder.name,"appVersion":session["appVersion"],"device":session["device"],
           "closed":events[-1]["action"]=="session-complete","separateDeviceCheck":folder.name.startswith("rgb-check-"),
           "decodedJpegs":len(records),"uniqueJpegHashes":len(hashes),"activeImages":len(active),
           "mappedActiveImages":len(converted),"streams":sorted({r[0]["streamId"] for r in records}),
           "jointRows":raw_count,"freshObservations":{s:len(ts) for s,ts in references.items()},
           "rawRowPresentAtObservedFrame":sum((s["trial"],s["attempt"])==(windows[s["jointFile"]]["trial"],windows[s["jointFile"]]["attempt"]) and s["jointSessionTime"] in windows[s["jointFile"]]["raw"] for s in active),
           "observedDurationSeconds":times[-1]-times[0] if times else 0,
           "activeImageDurationSeconds":active[-1]["sessionTimeAfter"]-active[0]["sessionTimeAfter"] if active else 0,
           "phasesWithRgb":sorted({s["phase"] for s in active}),"arrivalGapsMs":stats(gaps),
           "captureToObservedJointMs":pair(converted,"estimatedSessionCaptureTime"),
           "deliveryToObservedJointMs":pair(active,"sessionTimeAfter"),
           "captureClockBracketHalfWidthMs":stats(s["clockAnchorHalfWidthSeconds"]*1000 for s in converted),
           "pairingToleranceMs":100,"pairingScope":"one physical session, same trial/attempt/file, within recorded time window",
           "arrivalToNearestRawRowMs":pair(active,"sessionTimeAfter",("raw",)),
           "sourceTimestampSemantics":sorted({r[0]["xrTimeMeaning"] for r in records}),
           "meanLumaProxy0to255":stats(r[2] for r in records),"withinFrameRgbStd":stats(r[3] for r in records),
           "neighborRgbMeanAbsDiff":stats(r[4] for r in records),
           "writerReports":[read(p) for p in (folder/"rgb").glob("run-*/status-final.json")],
           "trialCoverage":list(lines(folder/"rgb-trials.jsonl")) if (folder/"rgb-trials.jsonl").exists() else [],
           "cameraEvents":list(lines(folder/"camera-events.jsonl")) if (folder/"camera-events.jsonl").exists() else [],
           "visualHandConfirmation":"requires review of the physically recorded images"}
    output.mkdir(parents=True, exist_ok=True)
    if records:
        chosen = [records[round(i*(len(records)-1)/5)] for i in range(6)]
        sheet = Image.new("RGB", (720, 408))
        draw = ImageDraw.Draw(sheet)
        for i,(stamp,p,*_) in enumerate(chosen):
            x,y=(i%3)*240,(i//3)*204
            with Image.open(p) as im:
                im.thumbnail((238,178)); sheet.paste(im,(x,y))
            draw.text((x+4,y+180),f"{stamp['sessionTimeAfter']:.3f}s  {stamp['phase']}",fill="white")
        sheet.save(output/"contact.jpg",quality=90)
        if make_movie:
            prepare_movie([r[1] for r in records],times,output)
    (output/"rgb-hand-review.json").write_text(json.dumps(out,ensure_ascii=False,indent=2)+"\n",encoding="utf8")
    return out


if __name__ == "__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture",type=Path)
    parser.add_argument("output",type=Path)
    parser.add_argument("--movie",action="store_true")
    args=parser.parse_args()
    result=review(args.capture,args.output,args.movie)
    print(json.dumps({k:result[k] for k in ("session","closed","decodedJpegs","activeImages","jointRows","freshObservations")}))
