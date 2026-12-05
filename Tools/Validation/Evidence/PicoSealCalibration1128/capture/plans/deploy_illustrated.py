"""Publish the verified illustrated APK only at a closed, backed-up checkpoint on the assigned PICO."""
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import re
import shlex
import subprocess
import sys
import time

from wearer_session import ROOT, INDEX, FIVE, SESSION

ADB = "D:/unity_hub/6000.3.10f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"
SERIAL = "PA9410MGK9080075G"
PACKAGE = "com.narutovr.pico.sealcapture"
FILES = "/sdcard/Android/data/" + PACKAGE + "/files"
CAP = Path(__file__).resolve().parents[1]
EVIDENCE = CAP/"evidence/R3"
RUN = INDEX.parent/"Supervisor"
APK = ROOT/"Builds/Pico/PicoSealCalibration1128-R3.apk"

def sha(file):
    with file.open("rb") as stream:
        return hashlib.file_digest(stream,"sha256").hexdigest()

def adb(*args):
    p = subprocess.run([ADB, "-s", SERIAL, *map(str,args)], stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=180)
    if p.returncode:
        raise RuntimeError((p.stderr + p.stdout).decode("utf-8","replace")[-1200:])
    return p.stdout.decode("utf-8").strip()

def remote_sha(file):
    return adb("shell","sha256sum "+shlex.quote(file)).split()[0]

def write(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")

def package_sha():
    path=adb("shell","pm path "+PACKAGE).removeprefix("package:")
    if not path.startswith("/data/app/") or not path.endswith("/base.apk"):
        raise RuntimeError("Unexpected installed APK path")
    return remote_sha(path)

def run(expected):
    if not re.fullmatch(r"[a-f0-9]{64}",expected) or sha(APK)!=expected:
        raise RuntimeError("Local signed R3 SHA mismatch")
    old=json.loads((CAP/"evidence/R2/installed.json").read_text(encoding="utf-8-sig"))["localSha256"]
    installed=package_sha()
    out=EVIDENCE/"installed.json"
    if installed==expected and out.is_file():
        return json.loads(out.read_text(encoding="utf-8"))
    if installed!=old or not (RUN/"upgrade-hold.json").is_file():
        raise RuntimeError("Expected R2 installation and upgrade hold")
    state=json.loads((RUN/"state.json").read_text(encoding="utf-8-sig"))
    sid=state["bindings"]["P01"]
    if set(state["bindings"])!={"P01"} or not SESSION.fullmatch(sid):
        raise RuntimeError("Participant changed; inspect the current wearer")
    if json.loads(adb("exec-out","cat",FILES+"/seal-capture-plan.json"))["seals"]!=FIVE:
        raise RuntimeError("Active five-seal plan changed")
    folder=FILES+"/SealRecordings/"+sid
    stamp=datetime.now().strftime("%Y%m%d-%H%M%S-%f")
    dest=INDEX.parent/"UpgradeSnapshots"/stamp
    dest.mkdir(parents=True)
    adb("pull",folder,dest)
    snap=dest/sid
    meta=json.loads((snap/"session.json").read_text(encoding="utf-8-sig"))
    events=[json.loads(line) for line in (snap/"events.jsonl").read_text(encoding="utf-8").splitlines() if line]
    closed=[e["trial"] for e in events if e["action"]=="trial-complete"]
    n=len(closed)
    if closed!=list(range(1,n+1)) or not 0<=n<=45 or meta["appVersion"]!="1.1.0" or meta["requested"]!=FIVE:
        raise RuntimeError("Original plan or closure order mismatch")
    last=events[-1]["action"]
    if (n==45 and last!="session-complete") or (n<45 and last not in ("aborted-pause","aborted-close")):
        raise RuntimeError(f"Original session still active: {last}, closed {n}, retained read-only copy")
    hashes={f.name:sha(f) for f in snap.iterdir() if f.is_file()}
    remote=adb("shell",f"cd {folder} && sha256sum *.json *.jsonl")
    if hashes!={name.strip():digest for digest,name in (line.split(maxsplit=1) for line in remote.splitlines())}:
        raise RuntimeError("Device changed during full backup; no installation")
    v2ticket=None
    approved=RUN/"approved-continuation.json"
    if n<45:
        v2ticket=dict(wearer="P01",parentSessionId=sid,parentManifestSha256=hashes["session.json"],
                      parentEventsSha256=hashes["events.jsonl"],parentAppVersion=meta["appVersion"],
                      seed=meta["seed"],completed=n,firstTrial=n+1,
                      previousAttempts=max([e["attempt"] for e in events if e["trial"]==n+1]+[0]))
        ticket_file=dest/"approved-continuation.json"
        write(ticket_file,v2ticket)
        active=FILES+"/seal-capture-continuation.json"
        adb("push",ticket_file,active+".staged")
        if remote_sha(active+".staged")!=sha(ticket_file):
            raise RuntimeError("Device continuation ticket fingerprint mismatch")
        adb("shell",f"mv {active}.staged {active}")
        if remote_sha(active)!=sha(ticket_file):
            raise RuntimeError("Active continuation ticket fingerprint mismatch")
        write(approved,v2ticket)
    (dest/"binding.json").write_bytes((INDEX/(sid+".json")).read_bytes())
    write(dest/"file-hashes.json",hashes)
    remote_apk="/data/local/tmp/seal-capture-"+expected[:16]+".apk"
    adb("push",APK,remote_apk)
    if remote_sha(remote_apk)!=expected:
        raise RuntimeError("Staged APK fingerprint mismatch")
    deadline_guard = f'[ "$(sha256sum {folder}/events.jsonl | cut -d" " -f1)" = {hashes["events.jsonl"]} ]'
    if n<45:
        deadline_guard += " && dumpsys power | grep -q 'mWakefulness=Asleep'"
    before_pid=adb("shell",f"pidof {PACKAGE} || true")
    # The last journal and power checks run on the headset immediately before pm.
    result=adb("shell",f"{deadline_guard} || exit 44; pm install -r -t {remote_apk}")
    if "Success" not in result or package_sha()!=expected:
        raise RuntimeError(f"R3 install/readback failed: {result}")
    version=adb("shell",f"dumpsys package {PACKAGE} | grep -E 'versionName=|versionCode='")
    if "versionName=1.2.0" not in version or not re.search(r"versionCode=3\b",version):
        raise RuntimeError("Installed package does not identify as R3")
    after=adb("shell",f"cd {folder} && sha256sum *.json *.jsonl")
    if set(remote.splitlines())!=set(after.splitlines()):
        raise RuntimeError("Parent files changed during safe installation; preserve both and reconcile")
    if v2ticket is not None and remote_sha(active)!=sha(ticket_file):
        raise RuntimeError("Resume ticket missing after install; keep upgrade hold")
    receipt=dict(verifiedAt=datetime.now(timezone.utc).isoformat(),serial=SERIAL,package=PACKAGE,version=version,
                 previousSha256=old,localSha256=expected,onDeviceSha256=package_sha(),installer=result,
                 sourceSession=sid,closedTrials=closed,sourceFiles=len(hashes),sourceBytes=sum(f.stat().st_size for f in snap.iterdir()),
                 snapshot=str(dest),sourceBeforeAfterIdentical=True,lastOriginalEvent=last,originalPid=before_pid,
                 resume=v2ticket,startedApplication=False)
    write(out,receipt)
    adb("shell","rm -f "+remote_apk)
    return receipt

if __name__=="__main__":
    print(json.dumps(run(sys.argv[1]),ensure_ascii=False,indent=2))
