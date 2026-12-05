"""Validate committed per-frame indices and optionally rebuild a JSONL index. Originals stay read-only."""
import argparse
import hashlib
import json
from pathlib import Path
from statistics import median


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def inspect(path, *, decode=False, synthetic=False):
    from PIL import Image
    root = path if (path / "frames").is_dir() else path / "rgb"
    runs = [path] if root == path else sorted(root.glob("run-*"))
    if not runs:
        raise ValueError("No RGB writer run found")
    report = {"runs": [], "issues": []}
    index = []
    for run in runs:
        records, times, pixel_hashes, black = [], [], set(), 0
        formats, input_streams, brackets = set(), set(), []
        begin = read(run / "status-open.json")
        final = read(run / "status-final.json") if (run / "status-final.json").is_file() else None
        for folder in sorted((run / "frames").iterdir()):
            try:
                row = read(folder / "index.json")
                if folder.name != f"{row['sequence']:08d}" or row["file"] != "frame.jpg":
                    raise ValueError("frame directory or file mismatch")
                file = folder / "frame.jpg"
                if row["fileBytes"] < 4 or file.stat().st_size != row["fileBytes"]:
                    raise ValueError("JPEG size mismatch")
                with file.open("rb") as stream:
                    if stream.read(2) != b"\xff\xd8":
                        raise ValueError("JPEG SOI missing")
                    stream.seek(-2, 2)
                    if stream.read(2) != b"\xff\xd9":
                        raise ValueError("JPEG EOI missing")
                stamp = row["stamp"]
                t = stamp["sessionTimeAfter"]
                if t < stamp["sessionTimeBefore"]:
                    raise ValueError("invalid acquisition bounds")
                if decode or synthetic:
                    with Image.open(file) as image:
                        image.load()
                        if image.size != (row["width"], row["height"]) or image.mode != "RGB":
                            raise ValueError("decoded dimensions or pixel mode")
                        rgb = image.tobytes()
                        pixel_hashes.add(hashlib.sha256(rgb).hexdigest())
                        black += int(max(maximum for _, maximum in image.getextrema()) < 8)
                        if synthetic and stamp["streamId"] == "synthetic-0":
                            k = int(stamp["sourceFrameId"])
                            gray = 50+(k*3)%172
                            for pt, ref in [((60,60),(230,20,20)),((580,60),(20,230,20)),
                                            ((60,400),(20,20,230)),((580,400),(gray,gray,gray))]:
                                if max(abs(a-b) for a,b in zip(image.getpixel(pt),ref)) > 7:
                                    raise ValueError("synthetic color, row order, or channel order mismatch")
                            if (stamp["xrTime"] != k*34500000 or not stamp["convertedTimeValid"] or
                                    stamp["cueId"] != "synthetic-"+str(k//30) or stamp["leftVersion"] != k or
                                    abs(stamp["estimatedSessionCaptureTime"]-(t-.002)) > .00001 or
                                    abs(stamp["jointSessionTime"]-(t-.003)) > .00001):
                                raise ValueError("synthetic joint/cue/source clock association mismatch")
                        elif synthetic and stamp["streamId"] != "pressure":
                            raise ValueError("unrecognized synthetic source")
                brackets.append(t-stamp["sessionTimeBefore"])
                formats.add(row["sourcePixelFormat"])
                input_streams.add(stamp["streamId"])
                times.append(t)
                records.append(row)
                index.append(dict(run=run.name, path="frames/"+folder.name+"/frame.jpg", **row))
            except (OSError, ValueError, KeyError, TypeError) as err:
                report["issues"].append({"run":run.name, "frame":folder.name, "error":str(err)})
        times.sort()
        duration = times[-1]-times[0] if len(times)>1 else None
        sizes = [r["fileBytes"] for r in records]
        if final and (final["written"]!=len(records) or final["diskBytes"]!=sum(sizes)):
            report["issues"].append({"run":run.name,"error":"closed counters disagree with committed complete frames"})
        report["runs"].append(dict(run=run.name, committed=len(records), seconds=duration,
            targetHz=begin["targetHz"], fps=(len(times)-1)/duration if duration else None,
            JPEGBytes=sum(sizes), medianJPEGBytes=median(sizes) if sizes else None,
            maxBracketSeconds=max(brackets,default=None), sources=sorted(input_streams), formats=sorted(formats),
            distinctDecodedFrames=len(pixel_hashes) if decode or synthetic else None,
            blackFrames=black if decode or synthetic else None, pendingIgnored=len(list(run.glob(".pending-*"))),
            finalStatus=final))
    return report,index

if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("session_or_run",type=Path)
    parser.add_argument("--decode",action="store_true",help="decode the images to verify content and count repeats")
    parser.add_argument("--synthetic",action="store_true",help="only the provided synthetic fixture, check expected pattern and clocks")
    parser.add_argument("--index",type=Path,help="new JSONL export path; existing files are preserved")
    opts=parser.parse_args()
    report,index=inspect(opts.session_or_run,decode=opts.decode,synthetic=opts.synthetic)
    if opts.index:
        with opts.index.open("x",encoding="utf-8") as output:
            for row in index:
                print(json.dumps(row,ensure_ascii=False),file=output)
    print(json.dumps(report,ensure_ascii=False,indent=2))
    raise SystemExit(int(bool(report["issues"])))
