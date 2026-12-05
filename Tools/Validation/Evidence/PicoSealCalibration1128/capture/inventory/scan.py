from collections import Counter
from pathlib import Path
import csv
import hashlib
import json
import subprocess
import sys
import zipfile

OUT = Path(__file__).resolve().parent
ROOTS = [Path("D:/UnityProjects/NarutoVR"), Path("D:/UnityProjects/NarutoVR-PICO"),
         Path("D:/Temp"), Path.home()/"AppData/LocalLow"]
BASE = ["rg", "--hidden", "--no-ignore", "--no-messages"]
for pattern in [".git","Library","node_modules","PackageCache","obj","Bee","il2cppOutput"]:
    BASE += ["-g", f"!**/{pattern}/**"]
BASE += ["-g","!**/PicoSealCompare1128/capture/**"]
BASE += ["-g","!**/Tools/Validation/Evidence/PicoSealCalibration1128/**"]
FORMATS = ["json","jsonl","ndjson","jsonlines","txt","log","csv","tsv","bytes"]
SIG = r'"(jointValid|wristPoses|jointPoses|jointLocations|handJoints|joints)"\s*:'
def search(args):
    result = subprocess.run(BASE+args+[str(p) for p in ROOTS],capture_output=True)
    if result.returncode not in [0,1,2]:
        raise RuntimeError(result.stderr[:1000])
    return [Path(p) for p in result.stdout.decode("utf-8").splitlines()]
def write(name,data):
    (OUT/name).write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding="utf-8")

def consume(x,count):
    if isinstance(x,list):
        for z in x: consume(z,count)
    elif isinstance(x,dict):
        lh=x.get("left"); rh=x.get("right")
        if isinstance(lh,dict) and isinstance(rh,dict) and isinstance(lh.get("joints"),list):
            count['frames']+=1
            count['labels'][str(x.get('label',''))]+=1
            count['sources'][str(x.get('source',''))]+=1
            count['leftJointCounts'][len(lh["joints"])]+=1
            count['rightJointCounts'][len(rh.get("joints",[]))]+=1
            def usable(h):
                return h.get("tracked",False) and any(h.get("jointValid",[]))
            lk,rk=usable(lh),usable(rh)
            count['leftTrackedValidFrames']+=int(lk); count['rightTrackedValidFrames']+=int(rk)
            count['bothTrackedValidFrames']+=int(lk and rk)
        else:
            for node in x.values():
                if isinstance(node,(list,dict)): consume(node,count)
def read(content):
    summary={'frames':0,'labels':Counter(),'sources':Counter(),'leftJointCounts':Counter(),
             'rightJointCounts':Counter(),'leftTrackedValidFrames':0,'rightTrackedValidFrames':0,
             'bothTrackedValidFrames':0}
    try: consume(json.loads(content),summary)
    except (ValueError,UnicodeError):
        for line in content.splitlines():
            if b'"joints"' in line:
                try: consume(json.loads(line),summary)
                except (ValueError,UnicodeError): pass
    return summary

globs=[v for ext in FORMATS for v in ('-g',f'*.{ext}')]
paths=search(['-l']+globs+[SIG])
write("signature-candidates.json",[str(p) for p in paths])
by_sha={}; others=[]; skipped=[]
for p in sorted(paths):
    if p.stat().st_size>240*1024*1024:
        skipped.append(str(p));continue
    try: raw=p.read_bytes()
    except OSError as ex: skipped.append(str(ex));continue
    digest=hashlib.sha256(raw).hexdigest()
    if digest in by_sha: by_sha[digest]['paths'].append(str(p));continue
    # Require the actual frame schema of the known capture format; retain other signatures for review.
    if b'"left"' in raw and b'"right"' in raw and b'"joints"' in raw:
        summ=read(raw)
        if summ['frames']:
            by_sha[digest]={'sha256':digest,'bytes':len(raw),'paths':[str(p)],**summ}
            continue
    others.append(str(p))
write("skeletal-content-sha.json",list(by_sha.values()))
write("other-signatures.json",others)
write("scan-limits.json",{'excluded':BASE,'extensions':FORMATS,'oversizeOrUnreadable':skipped,
                          'signatureCandidatePaths':len(paths),'uniqueSchemaMatches':len(by_sha)})
archives=search(['--files','-g','*.zip'])
members=[];bad=[]
for p in archives:
    try:
        with zipfile.ZipFile(p) as z:
            for f in z.infolist():
                n=f.filename.lower()
                if n.endswith((".jsonl",".ndjson",".jsonlines")) or (n.endswith(".json") and any(s in n for s in ["sealrecord","handpose","hand-joint","handjoint"])):
                    members.append({'archive':str(p),'member':f.filename,'bytes':f.file_size})
    except (OSError,zipfile.BadZipFile) as ex: bad.append([str(p),str(ex)])
write("archive-members.json",{'archives':len(archives),'members':members,'unreadable':bad})
print("candidate paths",len(paths),"distinct recorded-content hashes",len(by_sha),"zip",len(archives),"index hits",len(members),"other data signatures",len(others))
