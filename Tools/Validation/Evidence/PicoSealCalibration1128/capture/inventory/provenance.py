"""Attach evidence to original and derivative snapshots. Only writes next to this script."""
from collections import Counter
from pathlib import Path
import hashlib
import json
import re

out = Path(__file__).resolve().parent
def load(path):
    return Path(path).read_text(encoding="utf-8-sig")
def save(name, data):
    (out / name).write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
def sha(data):
    return hashlib.sha256(data).hexdigest()

vr = Path("D:/Netease/steam/logs")
previous = vr / "vrserver.previous.txt"
current = vr / "vrserver.txt"
content = previous.read_bytes()
lines = content.decode("utf-8",errors="replace").splitlines()
indices = [1,1474,1475,1507,1530,1970,1980,2020,2030]
extracts=[]
for n in indices:
    t = lines[n-1]
    if n == 1970:
        project = re.search(r"-projectpath\s+\"?([A-Za-z]:[^\s\"]+)", t, re.I)
        assert project and "NarutoVR-PICO" in project.group(1)
        t = t[:24] + " [sanitized command line] Unity.exe -projectpath " + project.group(1)
    extracts.append({"line":n,"text":t})
assert "pico_4_ultra_enterprise" in extracts[2]["text"] and "18:10:36" in extracts[-2]["text"]
save("headset-time-correlation.json",{
    "localTimezone":"Asia/Shanghai (UTC+08:00)","nameTimestamp":"UTC from SealRecording.Start",
    "previous":str(previous),"sha256AtInspection":sha(content),"excerpts":extracts,
    "current":str(current),"currentStarts":current.open(encoding="utf-8").readline().strip()[:24],
    "conclusion":"18:09:59 and 18:10:12 are in the PICO Steam Link session. The 17:16:51 Gui capture predates both surviving vrserver sessions."
})
manifest=json.loads(load("D:/Temp/QuestPicoHands1127/masked-replay/manifest.json"))
mask={r['sha256']:r for r in manifest}
rows=json.loads(load(out/'skeletal-content-sha.json'))
types=Counter()
for r in rows:
    p=Path(r['paths'][0]); ident=r["sha256"]
    classification={"kind":"unknown","hardware":"unconfirmed","runtimeRecorded":r["sources"]}
    if "LocalLow" in p.parts:
        kind="original" if r["leftTrackedValidFrames"] or r["rightTrackedValidFrames"] else "original-no-tracked-joints"
        classification["kind"]=kind
        if p.name.startswith("hands-20261127-112457"):
            classification.update(hardware="Quest 3 via Steam Link; contemporaneous vrserver and HMD",evidence="D:/Temp/QuestHandReview1127/frames/provenance.json")
        if p.name.startswith(("hands-20261128-100959","hands-20261128-101012")):
            classification.update(hardware="PICO 4 Ultra Enterprise via Steam Link", evidence="headset-time-correlation.json", intention="recording label 衡印")
        if p.name.startswith("hands-20261128-091651"):
            classification.update(evidence="headset-time-correlation.json", intention="recording label 规印")
        for key,tag in [("110658","规"),("111313","矩"),("111525","律")]:
            if p.name.startswith("hands-20261029-"+key):
                classification.update(historicalTemplateCorrespondence=tag,evidence="D:/Temp/NarutoVR-T01Seal-20261124/handposes/index.json")
    elif ident in mask:
        m=mask[ident]
        classification.update(kind="artificial-mask-replay" if m['artificialMask'] else "original-excerpt", sourceSha256=m['sourceSha256'],sourceLines=m['sourceLines'],evidence="D:/Temp/QuestPicoHands1127/masked-replay/manifest.json")
    elif p.name in ["historical-lv-left-index-tip-missing.jsonl","historical-lv-right-index-tip-missing.jsonl"]:
        baseline=next(m for m in manifest if m['file']=="historical-lv-baseline.jsonl")
        side=p.name.split("-")[2]
        original=[json.loads(l) for l in load(p.parent/baseline["file"]).splitlines()]
        modified=[json.loads(l) for l in load(p).splitlines()]
        assert len(original)==len(modified)==48
        for a,b in zip(original,modified):
            a[side]["jointValid"][10]=False
            a[side]["fingerConfidence"][1]=False
            a[side]["highConfidence"]=False
            assert a==b
        classification.update(kind="artificial-mask-replay",sourceSha256=baseline['sourceSha256'],sourceLines=[1,48],evidence="Compared all 48 decoded frames to historical-lv-baseline, differing only in three confidence/validity flags of the nominated hand.")
    elif p.name in ["RecordedFrames.txt","selected.ndjson"] or ident.startswith("6d213936"):
        classification.update(kind="selected-display-frames",evidence="D:/Temp/QuestHandReview1127/frames/provenance.json")
    elif p.parent.name=="handposes":
        classification.update(kind="selected-teaching-frame", evidence="D:/Temp/NarutoVR-T01Seal-20261124/handposes/index.json")
    elif ident.startswith("169724f"):
        classification.update(kind="surrogate-left-guard-replay",evidence="D:/Temp/NarutoVR-LeftShield-20261122/LeftGuardScenePlay20261122.cs:65-76; cropped old 丑, blank right hand and assigned 左手护印")
    elif "synthetic-test-only" in r["labels"]:
        classification.update(kind="synthetic-fixture")
    assert classification["kind"]!="unknown",p
    types[classification["kind"]]+=1
    r["classification"]=classification
save("recording-provenance.json",{"classesByDistinctFileSha":types, "rows":rows})
print(dict(types))
