"""Create private conformance vectors from synthetic and physically allowlisted inputs only."""
import hashlib
import json
import os
from pathlib import Path
import struct
import sys

os.environ["OPENBLAS_NUM_THREADS"] = "1"
from pack import freeze, PIN, OUT
sys.path.insert(0, str(freeze.OUT/"export-deps"))
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
import numpy as np
import onnxruntime as ort
from prepare_dev import anonymous, inputs
from fixtures import frame
from runtime import CLASSES, ClockFilter, Network, Stream, Tracker, geometry

REASONS = ["pass","no-seal","unobserved","outside-support","ambiguous"]


def edge_ids(v):
    return tuple(CLASSES.index(e["key"]) if e["key"] else 0 for e in v["events"])


def synthetic():
    yield []
    for mode in ("normal","left-only","missing"):
        yield [frame(i, mode) for i in range(20)]
    stream = [frame(i) for i in range(50)]
    for i,f in enumerate(stream):
        # Duplicates, delayed hands, changed stamp without changed version, missing axes, packet gap.
        if 5 <= i < 10:
            f["right"]["observedAt"] = stream[4]["right"]["observedAt"]
            f["right"]["version"] = stream[4]["right"]["version"]
        elif 10 <= i < 20:
            f["right"]["observedAt"] -= .09
        elif i == 22:
            f["left"]["version"] -= 1
        elif 25 <= i < 28:
            f["left"]["jointValid"][7] = False
        elif i >= 30:
            f["time"] += .25
            for side in ("left","right"):
                f[side]["observedAt"] += .25
    yield stream
    yield [dict(frame(0, "missing"), time=t) for t in (.00005,.00015,.00025,.00125,.12345)]


def emit(out, frames, model, sess):
    out.write(struct.pack("<i",len(frames)))
    if not frames:
        return
    clock = ClockFilter()
    clean = [clock.clean(f) for f in frames]
    obs = [r[2] for r in clean]
    x, valid = geometry(np.stack([r[1] for r in clean]),obs)
    net = Network(model)
    _, d = net.predict(x)
    ort_p, ort_d = sess.run(None,{"geometry":np.nan_to_num(x),"valid":np.isfinite(x).astype("f")})
    py, state = Stream(model), Tracker(model["policy"])
    for i,f in enumerate(frames):
        expected = py.step(f)
        other = state.update(f["time"],obs[i],valid[i].copy(),ort_p[i],ort_d[i])
        assert all(expected[k] == other[k] for k in ("reason","candidate","active","events"))
        out.write(struct.pack("<d",f["time"]))
        for side in ("left","right"):
            h = f[side]
            flags = int(h["connected"]) + 2*int(h["tracked"]) + 4*int(h["fresh"])
            mask = sum(int(v)<<j for j,v in enumerate(h["jointValid"]))
            out.write(struct.pack("<BidI",flags,h["version"],h["observedAt"],mask))
            positions = (j["position"][axis] for j in h["joints"] for axis in "xyz")
            out.write(struct.pack("<78f",*positions))
        edges=edge_ids(expected)
        out.write(struct.pack("<6f6d6f6fd6B",*expected["scores"],*d[i],*ort_p[i],*ort_d[i],
                              expected["milliseconds"],REASONS.index(expected["reason"]),
                              CLASSES.index(expected["candidate"]) if expected["candidate"] else 0,
                              CLASSES.index(expected["active"]) if expected["active"] else 0,
                              len(edges),*(edges+(0,0))[:2]))


def main():
    freeze.verify(PIN)
    plan,_,_ = inputs()
    raw_hashes = json.loads((freeze.OUT/"development-inputs.json").read_bytes())["raw"]
    model = json.loads((freeze.OUT/"model.json").read_bytes())
    opts=ort.SessionOptions()
    opts.intra_op_num_threads=opts.inter_op_num_threads=1
    sess=ort.InferenceSession(str(freeze.OUT/"model.onnx"),opts,providers=["CPUExecutionProvider"])
    generated=list(synthetic())
    with (OUT/"private-vectors.bin").open("wb") as stream:
        stream.write(struct.pack("<3i",1,len(generated),len(plan)))
        for frames in generated:
            emit(stream,frames,model,sess)
        for t in plan:
            p=Path(t["file"])
            data=p.read_bytes()
            if hashlib.sha256(data).hexdigest()!=raw_hashes[p.relative_to(freeze.REPO).as_posix()]:
                raise RuntimeError("Allowlisted capture hash changed")
            rows=(json.loads(line) for line in data.splitlines() if line.strip())
            frames=[anonymous(row,t["start"]) for row in rows if t["start"]<=row["time"]<t["end"]]
            emit(stream,frames,model,sess)
    print("Anonymous vectors written:", len(generated), "synthetic streams and",len(plan),"development attempts")


if __name__=="__main__":
    main()
