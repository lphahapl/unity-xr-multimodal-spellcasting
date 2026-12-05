"""Tail and orphan fault injection against synthetic output alone. No headset I/O."""
import hashlib
import json
from pathlib import Path
import shutil
import sys
import tempfile

here=Path(__file__).resolve().parent.parent
sys.path.insert(0,str(here))
from recover_frames import inspect, read

def run(folder):
    report,rows=inspect(folder,synthetic=True)
    assert not report["issues"]
    main,pressure=report["runs"]
    assert 8 <= main["fps"] <= 12 and main["committed"] >= 80
    assert main["distinctDecodedFrames"]==main["committed"] and main["blackFrames"]==0
    assert set(main["formats"])=={"RGB24","RGBA32","BGR24","BGRA32"}
    assert main["finalStatus"]["accepted"]==main["committed"] and main["finalStatus"]["dropped"]==0
    # Resume is asynchronous when the previous pause is still publishing its checkpoint.
    assert main["finalStatus"]["inactive"]>=1 and main["finalStatus"]["duplicate"]==main["committed"]
    assert pressure["finalStatus"]["queueFull"]>0 and pressure["finalStatus"]["written"]>0
    source=folder/"rgb"/main["run"]
    assert read(source/"status-pause-0001.json")["state"]=="paused"
    with tempfile.TemporaryDirectory(dir=folder.parent) as t:
        staged=Path(t)/"case"
        (staged/"frames").mkdir(parents=True)
        shutil.copyfile(source/"status-open.json",staged/"status-open.json")
        names=sorted((source/"frames").iterdir())
        for p in names[:3]: shutil.copytree(p,staged/"frames"/p.name)
        # No completion file and a residual private write must leave all completed pairs readable.
        partial=staged/".pending-interrupted";partial.mkdir()
        (partial/"frame.jpg").write_bytes(b"\xff\xd8abc")
        reopened,recovered=inspect(staged,synthetic=True)
        assert not reopened["issues"] and len(recovered)==3 and reopened["runs"][0]["pendingIgnored"]==1
        # Truncate a separate QA copy; even if its advertised byte count matches, EOI must be present.
        tail=staged/"frames"/names[2].name
        jpeg=tail/"frame.jpg"; jpeg.write_bytes(jpeg.read_bytes()[:-2])
        meta=read(tail/"index.json");meta["fileBytes"]=jpeg.stat().st_size
        (tail/"index.json").write_text(json.dumps(meta))
        broken,safe=inspect(staged,synthetic=True)
        assert len(safe)==2 and len(broken["issues"])==1 and "EOI" in broken["issues"][0]["error"]
    report.update(synthetic=True,source="Separate no-XR Unity 6000.3.10f1 Windows batch editor, 10 seconds on wall clock",
        writerSha256=hashlib.sha256((here/"SealRgbFrameWriter.cs").read_bytes()).hexdigest(),
        fixtureSourceSha256=hashlib.sha256((here/"tests/SealRgbOfflineFixture.cs").read_bytes()).hexdigest(),
        clockMeaning="Synthetic ns and known 2ms/3ms offsets; recovery compares the exact per-frame stamp. No on-device synchronization claim.",
        restart="Same parent; second writer has a separate run; both decode",
        uncleanExit="Three committed synthetic JPEG/index pairs recovered without final status; one pending directory ignored.",
        damagedTail="Matching-length but EOI-truncated synthetic JPEG rejected; two prior frames recovered.",
        extent="No actual PICO sample or hardware throughput measured.")
    return report
if __name__=="__main__":
    print(json.dumps(run(Path(sys.argv[1])),ensure_ascii=False,indent=2))
