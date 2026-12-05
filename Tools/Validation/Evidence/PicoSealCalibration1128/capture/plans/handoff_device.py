"""ADB transport for the three-wearer R2 supervisor. Importing this module performs no I/O."""
from datetime import datetime, timezone
import hashlib
import json
import math
import os
from pathlib import Path
import re
import shlex
import subprocess

from wearer_session import FIVE, INDEX, SESSION

PACKAGE = "com.narutovr.pico.sealcapture"
ACTIVITY = PACKAGE + "/com.unity3d.player.UnityPlayerGameActivity"
BASE = "/sdcard/Android/data/" + PACKAGE + "/files/SealRecordings"
RAW = re.compile(r"hands-\d{8}-\d{6}-[a-f0-9]{32}\.jsonl")
# The full path and epoch come from the app's PID-scoped Unity log.
WAIT = re.compile(r"^\s*(\d+\.\d+)\s+.*?PICO_SEAL_CAPTURE_WAIT\s+"
                  r"(?:/sdcard|/storage/emulated/\d+)/Android/data/"
                  + re.escape(PACKAGE) + r"/files/SealRecordings/(" + SESSION.pattern + r")\s*$")
EMPTY = dict(valid=False, complete=False, count=0, completionUtc=None, firstFrame=None, firstTrial=None)
PROC = """
p=$(pidof %s); result=$?
case "$result:$p" in 1:) echo NONE; exit 0;; esac
case "$p" in ''|*[!0-9]*) echo UNKNOWN; exit 0;; esac
getstat() { cat /proc/$p/stat 2>/dev/null || run-as %s cat /proc/$p/stat 2>/dev/null; }
s=$(getstat); s=${s##*) }; set -- $s
tick=${20:-}
boot=$(cat /proc/sys/kernel/random/boot_id 2>/dev/null)
[ -n "$boot" ] || boot=$(getprop ro.runtime.firstboot)
[ -n "$boot" ] || boot=$(settings get global boot_count)
read -r uptime rest </proc/uptime
hz=$(getconf CLK_TCK 2>/dev/null)
printf 'PROC|%%s|%%s|%%s|%%s|%%s|%%s\n' "$p" "$boot" "$tick" "$uptime" "$hz" "$(date +%%s.%%N)"
""" % (PACKAGE, PACKAGE)
CLOCK = re.compile(r"[0-9]+(?:\.[0-9]+)?")

def epoch(s):
    if not isinstance(s, str):
        return None
    try:
        value = datetime.fromisoformat(s.replace("Z", "+00:00"))
        return value.timestamp() if value.tzinfo is not None else None
    except (ValueError, OverflowError, OSError):
        return None

def valid_header(m, sid):
    trials = m.get("trials")
    if not (m.get("platform") == "Android" and m.get("package") == PACKAGE
            and m.get("protocolVersion") == 2 and m.get("appVersion") in ("1.1.0", "1.2.0", "1.3.0")
            and m.get("requested") == FIVE and isinstance(trials, list) and len(trials) == 45):
        return False
    opened = epoch(m.get("utc"))
    try:
        named = datetime.strptime(sid[7:22], "%Y%m%d-%H%M%S").replace(tzinfo=timezone.utc).timestamp()
    except ValueError:
        return False
    if opened is None or not 0 <= opened - named < 10:
        return False
    targets = set(FIVE) | {"natural-open", "fist"}
    for i in range(3):
        block = trials[15*i:15*(i+1)]
        split = "holdout" if i == 2 else "development"
        if not all(isinstance(t, dict) and t.get("round") == i+1 and t.get("split") == split for t in block):
            return False
        for j in (0, 1):
            group = block[j*7:(j+1)*7]
            if (not all(t.get("repetition") == j+1 and t.get("trialKind") == "standard" for t in group)
                    or {str(t.get("target")) for t in group} != targets):
                return False
        if (block[-1].get("target"), block[-1].get("trialKind"), block[-1].get("repetition")) != ("衡印", "heng-covered-entry", 3):
            return False
    return True


class Device:
    def __init__(self, adb, serial):
        self.adb, self.serial = os.fspath(adb), serial
        self.proof_file = INDEX.parent / "Supervisor" / "adb-wait-identity.json"
        self.proof = None
        self.headers = {}
        self.first = {}
        self.completed = {}
        self.segment_tickets = {}

    def _shell(self, script):
        try:
            p = subprocess.run([self.adb, "-s", self.serial, "shell", script],
                               capture_output=True, timeout=12, check=False)
        except subprocess.TimeoutExpired as e:
            raise TimeoutError("ADB command timed out; recheck device state") from e
        if p.returncode:
            msg = p.stderr.decode("utf8", "replace").strip()
            raise OSError("ADB read/command failed: " + (msg[:240] or str(p.returncode)))
        return p.stdout.decode("utf8", "strict").replace("\r\n", "\n")

    def _identity(self):
        value = self._shell(PROC).strip()
        if value == "NONE":
            return 0, None, None, None
        parts = value.split("|")
        if len(parts) != 7 or parts[0] != "PROC" or not parts[1].isdigit():
            return -1, None, None, None  # Unknown is distinct from confirmed process absence.
        _, p, boot, tick, up, hz, now = parts
        if not re.fullmatch(r"[\da-fA-F-]+", boot) or not tick.isdigit() or not int(tick):
            return int(p), None, None, None
        identity = [self.serial, boot, int(p), int(tick)]
        if not (CLOCK.fullmatch(now) and CLOCK.fullmatch(up) and hz.isdigit() and int(hz)>0):
            return int(p), identity, None, None
        wall=float(now)
        # Round up for /proc/uptime's hundredth-second display and the clock tick.
        born=wall-float(up)+int(tick)/int(hz)+0.011+1/int(hz)
        return int(p), identity, born, wall

    def _proof(self):
        if self.proof is None:
            try:
                data=json.loads(self.proof_file.read_text(encoding="utf8"))
                self.proof = data if isinstance(data, dict) else {}
            except (OSError, ValueError):
                self.proof = {}
        return self.proof

    def _remember(self, key, sid, header):
        proof=dict(identity=key, session=sid, manifestSha256=header[1])
        if proof != self._proof():
            self.proof_file.parent.mkdir(parents=True, exist_ok=True)
            tmp=self.proof_file.with_suffix(".new")
            tmp.write_text(json.dumps(proof),encoding="utf8")
            os.replace(tmp,self.proof_file)
            self.proof=proof

    def _header(self,sid,force=False):
        if not force and sid in self.headers:
            return self.headers[sid]
        path = shlex.quote(BASE + "/" + sid + "/session.json")
        txt = self._shell(f"if [ -r {path} ]; then cat {path}; fi")
        try:
            m=json.loads(txt)
        except ValueError:
            return None
        if not isinstance(m,dict) or not valid_header(m,sid):
            return None
        self.headers[sid]=(epoch(m["utc"]), hashlib.sha256(txt.encode()).hexdigest())
        return self.headers[sid]

    def _current(self, proc, dirs, force=False):
        pid,key,born,wall=proc
        if not key:
            return ""
        proof=self._proof()
        old=proof.get("session","") if proof.get("identity")==key else ""
        logs=self._shell(f"logcat -d -b main -v epoch --pid={pid} -s Unity:I | grep -F PICO_SEAL_CAPTURE_WAIT | tail -n 12")
        records=[]
        for line in logs.splitlines():
            m=WAIT.fullmatch(line)
            if m and born is not None and born <= float(m[1]) <= wall+1:
                records.append((m[2],float(m[1])))
        ids={s for s,_ in records}
        if len(ids)>1 or (ids and old and old not in ids):
            return ""
        sid=next(iter(ids),old)
        if not sid or sid not in dirs:
            return ""
        meta=self._header(sid,force)
        if not meta:
            return ""
        if records:
            if meta[0] < born or meta[0] > max(ts for _,ts in records)+.02:
                return ""
        elif proof.get("manifestSha256") != meta[1]:
            return ""
        return sid

    def _summary(self,sid,force=False):
        from three_wearer_runner import journal_summary
        if not force and sid in self.completed:
            return self.completed[sid].copy()
        if not self._header(sid,force):
            return EMPTY.copy()
        folder=BASE+"/"+sid+"/"
        path=shlex.quote(folder+"events.jsonl")
        text=self._shell(f"if [ -r {path} ]; then cat {path}; fi")
        # Unity journal.Flush() publishes complete newline-terminated events. Never close on a torn last row.
        chunks=text.splitlines(keepends=True)
        complete_lines=[x for x in chunks if x.endswith("\n")]
        try:
            events=[json.loads(x) for x in complete_lines]
            if not all(isinstance(e,dict) for e in events):
                return EMPTY.copy()
        except ValueError:
            return EMPTY.copy()
        summary=dict(journal_summary(events),valid=True)
        if chunks and not chunks[-1].endswith("\n"):
            summary.update(complete=False,completionUtc=None)
        if sid not in self.segment_tickets or force:
            p = shlex.quote(folder+"segment.json")
            segment = self._shell(f"if [ -f {p} ]; then cat {p}; fi")
            if segment.strip():
                try:
                    ticket = json.loads(segment)
                    approved = json.loads((INDEX.parent/"Supervisor"/"approved-continuation.json").read_text(encoding="utf-8-sig"))
                    if ticket != approved or not SESSION.fullmatch(ticket["parentSessionId"]) or ticket["parentSessionId"] == sid:
                        return EMPTY.copy()
                    self.segment_tickets[sid] = ticket
                except (ValueError, OSError, KeyError, TypeError):
                    return EMPTY.copy()
            else:
                self.segment_tickets[sid] = None
        ticket = self.segment_tickets[sid]
        if ticket:
            n = ticket["completed"]
            physical = set(summary["closedOrdinals"])
            tail = set(range(n+1, 46))
            if not physical <= tail:
                return EMPTY.copy()
            summary["segment"] = ticket
            summary["physicalCount"] = len(physical)
            summary["count"] = n + len(physical)
            summary["complete"] = summary["ended"] and physical == tail and text.endswith("\n")
            summary["completionUtc"] = summary["endedUtc"] if summary["complete"] else None
        if sid not in self.first:
            names=list(dict.fromkeys(e["file"] for e in events if e.get("action")=="trial-start" and
                                    isinstance(e.get("file"),str) and RAW.fullmatch(e["file"])))
            if names:
                # Parse the raw first-row prefix *on the headset*. Host receives only a numeric timestamp.
                files=" ".join(shlex.quote(folder+n) for n in names)
                number=r"[0-9]+([.][0-9]+)?([eE][-+]?[0-9]+)?"
                sed=shlex.quote(r's/^[{]"schema":[0-9]+,"time":('+number+r'),.*/\1/p')
                script=(f"for f in {files}; do [ -s \"$f\" ] || continue; "
                        '[ "$(head -n 1 "$f" | wc -l)" -ge 1 ] || continue; ' 
                        f"head -c 192 \"$f\" | sed -nE {sed}; break; done")
                t=self._shell(script).strip()
                if re.fullmatch(number,t) and math.isfinite(float(t)):
                    self.first[sid]=float(t)
        summary["firstFrame"]=self.first.get(sid)
        if summary["complete"] and summary["firstFrame"] is not None:
            self.completed[sid]=summary.copy()
        return summary

    def _snapshot(self,bound_ids,force=False):
        proc=self._identity()
        listing=self._shell(f"if [ -d {BASE} ]; then ls -1 {BASE}; fi")
        dirs={s for s in listing.splitlines() if SESSION.fullmatch(s)}
        sid=self._current(proc,dirs,force)
        sessions={key:EMPTY.copy() for key in dirs}
        for key in set(bound_ids) | {sid}:
            if key and key in dirs:
                sessions[key]=self._summary(key,force)
        again=self._identity()
        if again[:2] != proc[:2]:
            sid=""
        if sid:
            self._remember(proc[1],sid,self.headers[sid])
        out=dict(online=True,pid=again[0],current=sid,sessions=sessions)
        if again[3] is not None:
            out["clockUtc"]=datetime.fromtimestamp(again[3],timezone.utc).isoformat()
        return out,again

    def snapshot(self,bound_ids):
        try:
            return self._snapshot(bound_ids)[0]
        except (OSError,TimeoutError):
            return dict(online=False,pid=0,current="",sessions={})

    def close(self,sid):
        if not SESSION.fullmatch(sid):
            return False
        snapshot,proc=self._snapshot([sid],True)
        data=snapshot["sessions"].get(sid,{})
        if snapshot["current"]!=sid or not data.get("valid") or not data.get("complete") or data["count"]!=45:
            return False
        # Last check is executed in the same remote shell as the close. Never target an unverified live session.
        tick=proc[1][3]
        result=self._shell(f'p=$(pidof {PACKAGE}) && [ "$p" = {proc[0]} ] || exit 3; '
                           f's=$(cat /proc/$p/stat 2>/dev/null || run-as {PACKAGE} cat /proc/$p/stat) || exit 3; '
                           's=${s##*) }; set -- $s; '
                           f'[ "${{20}}" = {tick} ] || exit 3; am force-stop {PACKAGE}')
        return not result.strip() or result.strip()=="Success"

    def launch(self):
        # pidof exit 1 means the named process is absent; a missing/broken tool cannot authorize launch.
        out=self._shell(f'pidof {PACKAGE} >/dev/null; [ "$?" = 1 ] || exit 3; '
                        f'am start -n {ACTIVITY}')
        if "Error" in out or "Exception" in out or "Starting:" not in out:
            raise RuntimeError("Capture activity launch not acknowledged; recheck process and WAIT")
        return True

