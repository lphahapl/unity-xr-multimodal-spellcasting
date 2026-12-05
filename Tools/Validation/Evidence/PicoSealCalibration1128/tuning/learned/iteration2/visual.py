"""Pin a published development annotation snapshot. Never follow image or rawJointFile links."""
import hashlib
import json
from collections import Counter
from pathlib import Path

from candidate import OUT, CLASSES
from prepare_dev import inputs, identity, EV, sha, save
import numpy as np

ROOT=OUT/"Iteration2"
SOURCE=EV/"DevelopmentVisualV2/revisions/final-development-20261129-r1"
FINAL_SHA="bd1c36d239b7c0b2909f65c626eac5d9a5cc06d926d5429c5214b72c2ba7037c"


def snapshot():
    raw=(SOURCE/"manifest.json").read_bytes()
    digest=hashlib.sha256(raw).hexdigest()
    if digest!=FINAL_SHA:raise ValueError("Final signed revision SHA mismatch")
    meta=json.loads(raw)
    directory=ROOT/("visual-"+digest[:12])
    directory.mkdir(exist_ok=True)
    parts=meta["shards"]
    for part in parts:
        name=part["file"]
        if Path(name).name!=name:raise ValueError("Only named development shards in the manifest directory are supported")
        content=(SOURCE/name).read_bytes()
        assert hashlib.sha256(content).hexdigest()==part["sha256"]
        (directory/name).write_bytes(content)
    (directory/"visual-manifest.json").write_bytes(raw)
    print(directory.name,flush=True)
    if meta.get("externallyReferencedShards"):print("External references in manifest:",meta["externallyReferencedShards"])


def slices(directory):
    meta=json.loads((directory/"visual-manifest.json").read_bytes())
    assert directory.name=="visual-"+sha(directory/"visual-manifest.json")[:12]
    plan,old,lookup=inputs()
    rows=[]
    for part in meta["shards"]:
        assert Path(part["file"]).name==part["file"] and sha(directory/part["file"])==part["sha256"]
        data=json.loads((directory/part["file"]).read_bytes())
        for a in data["slices"]:
            rid=identity(a);original=lookup[rid]
            assert a["wearer"]==original["wearer"] and a["round"]==original["round"] in (1,2)
            assert a["groupId"]==f"{a['wearer']}/T{a['trial']:02d}"
            assert Path(a["rawJointFile"]).name==Path(original["jointFile"]).name
            rows.append(a)
    return rows


def apply(rows,directory):
    plan,_,_=inputs()
    annotations=slices(directory)
    for r,t in zip(rows,plan):
        # Clear superseded fine labels. Keep original cue proxy tags strictly separated.
        fine=r["s"]==2
        r["y"][fine]=-1;r["s"][fine]=0
        relevant=[a for a in annotations if identity(a)==r["id"]]
        # A visually unresolved interval supplies neither a positive nor a negative training target.
        # Mark it unknown before overlaying independently confirmed fine windows.
        for a in relevant:
            if a["evidenceLevel"]=="confirmed" and a["useForFineLoss"]:continue
            lo,hi=(a[k]-t["start"] for k in ("sessionStartSeconds","sessionEndSeconds"))
            if hi>lo:
                mask=(r["t"]>=lo)&(r["t"]<hi)
                r["s"][mask]=0;r["y"][mask]=-1
        for a in relevant:
            lo,hi=(a[k]-t["start"] for k in ("sessionStartSeconds","sessionEndSeconds"))
            if a["evidenceLevel"]!="confirmed" or a["useForFineLoss"] is not True or hi<=lo:continue
            expected=a["expectedSeal"]
            if expected not in CLASSES: raise ValueError("Confirmed fine interval has no known target")
            use=(r["t"]>=lo)&(r["t"]<hi)
            if np.any(use&(r["s"]==2)&(r["y"]!=CLASSES.index(expected))):raise ValueError("Conflicting confirmed labels")
            r["y"][use]=CLASSES.index(expected);r["s"][use]=2
    return rows


if __name__=="__main__":
    snapshot()
