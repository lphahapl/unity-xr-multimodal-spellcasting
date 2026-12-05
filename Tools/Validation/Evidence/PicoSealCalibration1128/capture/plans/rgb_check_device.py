"""Install the signed R4 on the verified restarted headset and request one isolated RGB check."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import re
import shlex
import subprocess
import uuid

CAP=Path(__file__).resolve().parents[1]
ROOT=CAP.parents[4]
EVIDENCE=CAP/"evidence/R4/device"
PRE=EVIDENCE/"before.json"
REVIEW=ROOT/"Library/SealCalibration1128/ThreeWearers/P01Review"
SERIAL="PA9410MGK9080075G"
PKG="com.narutovr.pico.sealcapture"
FILES="/sdcard/Android/data/"+PKG+"/files"
ADB="D:/unity_hub/6000.3.10f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"


def adb(*args):
    cmd=subprocess.run([ADB,"-s",SERIAL,*map(str,args)],capture_output=True,timeout=180)
    text=cmd.stdout.decode("utf8","replace").replace("\r","").strip()
    if cmd.returncode:
        raise RuntimeError((text+" "+cmd.stderr.decode("utf8","replace")).strip() or f"ADB exit {cmd.returncode}")
    return text


def shell(script):
    return adb("shell",script)


def filehash(p):
    with p.open("rb") as f:
        return hashlib.file_digest(f,"sha256").hexdigest()


def get(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def save(filename, data):
    path=EVIDENCE/filename
    temp=path.with_suffix(".new")
    temp.write_text(json.dumps(data,indent=2,ensure_ascii=False)+"\n",encoding="utf8")
    temp.replace(path)


def identity():
    pre=get(PRE)
    if (shell("getprop ro.product.model")!="A9210" or shell("getprop sys.boot_completed")!="1" or
        shell("cat /proc/sys/kernel/random/boot_id")!=pre["bootId"] or pre["bootId"]==pre["priorBootId"] or
        shell("getprop ro.build.fingerprint")!=pre["properties"]["ro.build.fingerprint"]):
        raise RuntimeError("Headset, updated build or completed boot differs from verified snapshot")
    return pre


def installed_hash():
    path=shell("pm path "+PKG).removeprefix("package:")
    if not path.startswith("/data/app/") or not path.endswith("/base.apk"):
        raise RuntimeError("Could not locate installed calibration APK")
    return shell("sha256sum "+shlex.quote(path)).split()[0]


def protect():
    groups={}
    for f in get(REVIEW/"file-hashes.json"):
        parts=Path(f["file"]).parts
        if parts[0]=="sessions":
            groups.setdefault(parts[1],{})[parts[2]]=f["sha256"]
    for sid,expected in groups.items():
        output=shell("cd "+FILES+"/SealRecordings/"+sid+" && sha256sum *.json *.jsonl")
        if {x.split()[1]:x.split()[0] for x in output.splitlines()}!=expected:
            raise RuntimeError("Old P01 files differ: "+sid)
    return {k:len(v) for k,v in groups.items()}


def install(expected):
    pre=identity()
    signed=ROOT/"Builds/Pico/PicoSealCalibration1128-R4.apk"
    if re.fullmatch("[0-9a-f]{64}",expected) is None or filehash(signed)!=expected:
        raise RuntimeError("Signed local APK SHA mismatch")
    if not (CAP/"evidence/R4/build/apk-readback.json").exists():
        raise RuntimeError("Require signer and package readback")
    if installed_hash()==expected and (EVIDENCE/"installed.json").is_file():
        return get(EVIDENCE/"installed.json")
    before=protect()
    if shell("pidof "+PKG+" || true") or installed_hash()!=pre["installedCaptureSha256"]:
        raise RuntimeError("Capture app running or package baseline changed; inspect before installation")
    result=adb("install","-r","-t",signed)
    if "Success" not in result:
        raise RuntimeError(result)
    sha=installed_hash()
    ver=shell("dumpsys package "+PKG+' | grep -E "versionCode=|versionName="')
    if sha!=expected or "versionCode=4 " not in ver or "versionName=1.3.0" not in ver:
        raise RuntimeError("Installed version/hash inconsistent")
    after=protect()
    game=shell("pm path com.narutovr.pico.dev")
    if game!=pre["gamePackagePath"]:
        raise RuntimeError("Game APK path differs from baseline")
    receipt=dict(verifiedUtc=datetime.now(timezone.utc).isoformat(),package=PKG,serial=SERIAL,
                 firmware=pre["properties"],version=ver,deviceSha256=sha,localSha256=expected,
                 protectedBefore=before,protectedAfter=after,gameApkPath=game,result=result)
    save("installed.json",receipt)
    return receipt


def short_check():
    identity()
    if installed_hash()!=get(EVIDENCE/"installed.json")["deviceSha256"]:
        raise RuntimeError("Unexpected installed APK")
    ticket=EVIDENCE/"short-check-ticket.json"
    if not ticket.exists():
        save(ticket.name,dict(check=str(uuid.uuid4()),createdUtc=datetime.now(timezone.utc).isoformat()))
    match=filehash(ticket)
    # Moving request.used into the new directory atomically makes repeated launches idempotent.
    copies=shell("for f in "+FILES+"/RgbChecks/*/request.used; do [ ! -f \"$f\" ] || sha256sum \"$f\"; done")
    for row in copies.splitlines():
        if row.split()[0]==match:
            return {"alreadyOpened":row.split(maxsplit=1)[1]}
    if shell("pidof "+PKG+" || true"):
        raise RuntimeError("Capture process already started; inspect it without restarting")
    remote=FILES+"/seal-rgb-smoke.once"
    prior=shell("if [ -f "+remote+" ]; then sha256sum "+remote+"; fi")
    if prior and prior.split()[0]!=match:
        raise RuntimeError("A different isolated check is pending")
    adb("push",ticket,remote+".staged")
    if shell("sha256sum "+remote+".staged").split()[0]!=match:
        raise RuntimeError("One-use ticket SHA mismatch")
    shell("mv "+remote+".staged "+remote)
    launch=shell("am start -n "+PKG+"/com.unity3d.player.UnityPlayerGameActivity")
    receipt=dict(requestedUtc=datetime.now(timezone.utc).isoformat(),ticketSha=match,launch=launch,
                 handoff="held",permission="wearer responds to Android prompt")
    save("check-request.json",receipt)
    return receipt


def check_status():
    identity()
    ticket=EVIDENCE/"short-check-ticket.json"
    folders=shell("for f in "+FILES+"/RgbChecks/*/request.used; do [ ! -f \"$f\" ] || sha256sum \"$f\"; done")
    ids=[Path(row.split(maxsplit=1)[1]).parent.name for row in folders.splitlines()
         if ticket.exists() and row.split()[0]==filehash(ticket)]
    if len(ids)>1 or any(not re.fullmatch(r"rgb-check-\d{8}-\d{6}-[a-f0-9]{8}",sid) for sid in ids):
        raise RuntimeError("Unexpected check token binding")
    data=dict(pid=shell("pidof "+PKG+" || true"),
              permission=shell("dumpsys package "+PKG+" | grep 'android.permission.CAMERA: granted=' | tail -1"),
              state=shell("dumpsys power | grep mWakefulness= | head -1"),check=ids[0] if ids else None)
    if ids:
        folder=FILES+"/RgbChecks/"+ids[0]
        def last(name):
            t=shell("if [ -f "+folder+"/"+name+" ]; then tail -n 1 "+folder+"/"+name+"; fi")
            return json.loads(t) if t else None
        data.update(camera=last("camera-events.jsonl"),event=last("events.jsonl"),coverage=last("rgb-trials.jsonl"),
                    final=shell("ls "+folder+"/rgb/run-*/status-final.json 2>/dev/null || true"))
    return data


def retrieve():
    status=check_status()
    if (not status.get("event") or status["event"]["action"]!="session-complete" or
            not status["final"] or not status["coverage"] or status["coverage"]["result"]!="passed"):
        raise RuntimeError("Wait for actual check completion and writer closure: "+json.dumps(status,ensure_ascii=False))
    sid=status["check"]
    remote=FILES+"/RgbChecks/"+sid
    d=ROOT/"Library/SealCalibration1128/R4/device-checks"
    d.mkdir(exist_ok=True,parents=True)
    folder=d/sid
    adb("pull","-a",remote,d)
    out=shell("cd "+remote+" && find . -type f -exec sha256sum '{}' \\;")
    remote_hashes={row.split(maxsplit=1)[1].removeprefix("./"):row.split()[0] for row in out.splitlines()}
    local_hashes={f.relative_to(folder).as_posix():filehash(f) for f in folder.rglob("*") if f.is_file()}
    if local_hashes!=remote_hashes:
        raise RuntimeError("Short check local/device SHA set differs")
    save("retrieved.json",dict(check=sid,dir=str(folder),files=len(local_hashes),sha256=local_hashes,
                               verifiedUtc=datetime.now(timezone.utc).isoformat(),protectedP01=protect()))
    return {"check":sid,"folder":str(folder),"files":len(local_hashes)}


if __name__=="__main__":
    cli=argparse.ArgumentParser(description=__doc__)
    cli.add_argument("mode",choices=["install","short-check","status","retrieve"])
    cli.add_argument("sha",nargs="?")
    a=cli.parse_args()
    commands={"install":lambda:install(a.sha or ""),"short-check":short_check,"status":check_status,"retrieve":retrieve}
    print(json.dumps(commands[a.mode](),ensure_ascii=False,indent=2))
