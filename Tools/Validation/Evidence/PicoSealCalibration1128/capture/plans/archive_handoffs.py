"""Archive closed five-seal sessions on the host. No actions against the capture process."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import time

import handoff_device
import wearer_session


PEOPLE = ("P01", "P02", "P03")


def note(directory, event, **fields):
    with (directory / "archive-events.jsonl").open("a", encoding="utf-8") as stream:
        json.dump({"utc": datetime.now(timezone.utc).isoformat(), "event": event, **fields}, stream)
        stream.write("\n")
        stream.flush()
        os.fsync(stream.fileno())


def check_binding(index, wearer, sid):
    if not isinstance(sid, str) or not wearer_session.SESSION.fullmatch(sid):
        raise ValueError("Invalid bound session id")
    record = wearer_session.read(index / (sid + ".json"))
    if (record.get("wearer"), record.get("role"), record.get("sessionId")) != (wearer, "five", sid):
        raise ValueError("Binding mismatch for " + wearer)


def inspect_folder(folder, sid, expected=None, ended=True):
    if folder.name != sid or folder.is_symlink() or not folder.is_dir():
        raise ValueError("Pulled session directory does not match binding")
    header = wearer_session.read(folder / "session.json")
    if not handoff_device.valid_header(header, sid) or header.get("sessionId", sid) != sid:
        raise ValueError("Session header does not match bound five-seal session")
    closed = set()
    referenced = {}
    last = None
    with (folder / "events.jsonl").open(encoding="utf-8-sig") as journal:
        for line in journal:
            if not line.strip():
                continue
            row = json.loads(line)
            last = row["action"]
            if last == "trial-complete":
                if not row.get("file") or not row.get("featureFile"):
                    raise ValueError("Completed trial has no file pair")
                closed.add(row["trial"])
            for key in ("file", "featureFile"):
                name = row.get(key)
                if name:
                    if not isinstance(name, str) or Path(name).name != name or name in (".", "..") or ":" in name:
                        raise ValueError("Invalid attempt file name")
                    referenced[name] = referenced.get(name, False) or row.get("rows", 0) > 0
    if expected is None:
        expected = set(range(1, 46))
    if (last == "session-complete") != ended or closed != expected:
        raise ValueError("Pulled journal does not match the expected saved trials")
    for name, needs_content in referenced.items():
        f = folder / name
        if f.is_symlink() or not f.is_file() or (needs_content and f.stat().st_size == 0):
            raise ValueError("Pulled session file missing or empty")
    return len(referenced)


def pull(adb, serial, sid, destination):
    # This destination must not exist; adb writes the named original directory here.
    completed = subprocess.run([os.fspath(adb), "-s", serial, "pull",
                                handoff_device.BASE + "/" + sid, os.fspath(destination)],
                               stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                               stderr=subprocess.PIPE, timeout=600, check=False)
    if completed.returncode:
        raise OSError(f"adb pull failed ({completed.returncode}): " +
                      completed.stderr.decode("utf-8", "replace").strip()[-200:])


def archive_split(adb, serial, root, index, wearer, parent, child):
    ticket = wearer_session.read(root/"Supervisor"/"approved-continuation.json")
    if wearer != ticket["wearer"] or parent != ticket["parentSessionId"] or not wearer_session.SESSION.fullmatch(child) or parent == child:
        raise ValueError("Invalid upgrade session association")
    n = ticket["completed"]
    if not 0 <= n < 45 or n+1 != ticket["firstTrial"]:
        raise ValueError("Invalid upgrade boundary")
    final = root/"Five"
    final.mkdir(exist_ok=True)
    staging = root/".archive-staging"
    staging.mkdir(exist_ok=True)
    parts = []
    for sid, ordinals, version in ((parent, range(1,n+1), "1.1.0"), (child, range(n+1,46), "1.2.0")):
        dest = final/sid
        if not dest.exists():
            with tempfile.TemporaryDirectory(dir=staging) as scratch:
                temp = Path(scratch)/sid
                pull(adb, serial, sid, temp)
                inspect_folder(temp, sid, set(ordinals), sid == child)
                temp.rename(dest)
        pairs = inspect_folder(dest, sid, set(ordinals), sid == child)
        header = wearer_session.read(dest/"session.json")
        if header["appVersion"] != version or header["seed"] != ticket["seed"]:
            raise ValueError("Session version or seed does not match upgrade")
        parts.append(dict(sessionId=sid, appVersion=version, completedTrials=list(ordinals), pairedFilesOnDisk=pairs,
                          sessionSha256=hashlib.sha256((dest/"session.json").read_bytes()).hexdigest(),
                          eventsSha256=hashlib.sha256((dest/"events.jsonl").read_bytes()).hexdigest()))
    if (parts[0]["sessionSha256"],parts[0]["eventsSha256"]) != (ticket["parentManifestSha256"],ticket["parentEventsSha256"]):
        raise ValueError("Original R2 session changed")
    if wearer_session.read(final/child/"segment.json") != ticket:
        raise ValueError("R3 continuation metadata differs")
    receipt = dict(wearer=wearer, role="five", sessionId=parent, segmentReceiptVersion=1, parts=parts,
                   parentAppVersion="1.1.0", illustratedAppVersion="1.2.0", sealedRounds=[3] if wearer!="P03" else [1,2,3],
                   completedTrials=list(range(1,46)), all45Closed=True, sessionEnded=True,
                   sessionSha256=parts[0]["sessionSha256"], eventsSha256=parts[0]["eventsSha256"],
                   note="Logical completion across independent physical clocks, with original aborted attempts retained")
    receipts = index/"receipts"
    receipts.mkdir(exist_ok=True)
    wearer_session.write_new(receipts/(parent+".json"), receipt)
    return receipt


def publish_receipt(folder, index):
    # finish() normally writes directly into receipts. Generate on the same volume
    # first so a dead host can never leave a partial final receipt.
    receipts = index / "receipts"
    receipts.mkdir(exist_ok=True)
    name = folder.name + ".json"
    with tempfile.TemporaryDirectory(prefix=".archiver-", dir=index) as temp:
        local = Path(temp)
        (local / name).write_bytes((index / name).read_bytes())
        ready = wearer_session.finish(folder, local)
        if not ready["all45Closed"]:
            raise ValueError("Receiver rejected closure")
        source = local / "receipts" / name
        with source.open("r+b") as f:
            os.fsync(f.fileno())
        try:
            source.rename(receipts / name)
        except FileExistsError:
            if wearer_session.read(receipts / name) != ready:
                raise ValueError("Existing receipt does not match original archive")
        return ready


def step(adb, serial, supervisor):
    state_file = supervisor / "state.json"
    if not state_file.is_file():
        return {"status": "idle"}
    state = wearer_session.read(state_file)
    if state.get("status") not in ("collecting", "finished"):
        return {"status":"idle"}
    bindings = state["bindings"]
    if len(set(bindings.values())) != len(bindings):
        raise ValueError("Supervisor binds more than one wearer to the same session")
    root = supervisor.parent
    index = root / "Index"
    final_root = root / "Five"
    for i, wearer in enumerate(PEOPLE):
        sid = bindings.get(wearer)
        timing = state["timing"].get(wearer, {})
        if not sid or timing.get("closedTrials") != 45 or not timing.get("verifiedCompleteUtc"):
            return {"status": "idle"}
        check_binding(index, wearer, sid)
        if i+1 < len(PEOPLE):
            next_wearer = PEOPLE[i+1]
            if not bindings.get(next_wearer):
                return {"status": "idle"}
            check_binding(index, next_wearer, bindings[next_wearer])
        elif state["status"] != "finished":
            return {"status": "idle"}

        dest = final_root / sid
        receipt = index / "receipts" / (sid + ".json")
        active = state.get("activePhysical", {}).get(wearer)
        if active and active != sid:
            already = receipt.is_file()
            archive_split(adb, serial, root, index, wearer, sid, active)
            if already:
                continue
            note(supervisor, "split-receipt", wearer=wearer, sessionId=sid, illustratedSessionId=active)
            return {"status":"archived", "wearer":wearer, "sessionId":sid, "illustratedSessionId":active}
        if dest.exists() and receipt.exists():
            # Both are durable; fail closed if the existing receipt no longer matches local metadata.
            inspect_folder(dest, sid)
            if not wearer_session.finish(dest, index)["all45Closed"]:
                raise ValueError("Existing receipt does not close all trials")
            continue
        note(supervisor, "begin", wearer=wearer, sessionId=sid, operation="resume-receipt" if dest.exists() else "pull")
        if not dest.exists():
            staging = root / ".archive-staging"
            staging.mkdir(exist_ok=True)
            final_root.mkdir(exist_ok=True)
            with tempfile.TemporaryDirectory(prefix=wearer+"-", dir=staging) as temp:
                incoming = Path(temp) / sid
                pull(adb, serial, sid, incoming)
                count = inspect_folder(incoming, sid)
                note(supervisor, "pull-verified", wearer=wearer, sessionId=sid, referencedFiles=count)
                # On the Windows host rename is atomic and fails if the destination now exists.
                incoming.rename(dest)
            note(supervisor, "published", wearer=wearer, sessionId=sid)
        else:
            inspect_folder(dest, sid)
        ready = publish_receipt(dest, index)
        note(supervisor, "receipt", wearer=wearer, sessionId=sid, referencedFiles=ready["pairedFilesOnDisk"])
        return {"status":"archived", "wearer":wearer, "sessionId":sid}
    return {"status":"complete"}


def archive_when_ready(adb, serial, supervisor_dir):
    """One synchronous archive step for a separate host process/thread; polls no live device state."""
    import msvcrt
    supervisor = Path(supervisor_dir)
    if not supervisor.is_dir():
        return {"status":"idle"}
    with (supervisor / "archive.lock").open("a+b") as lock:
        if not lock.tell():
            lock.write(b"1")
            lock.flush()
        lock.seek(0)
        try:
            msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        except OSError:
            return {"status":"busy"}
        try:
            return step(adb, serial, supervisor)
        except (KeyError, TypeError, ValueError, OSError, subprocess.TimeoutExpired) as exc:
            note(supervisor, "retry", issue=str(exc))
            return {"status":"retry", "issue":str(exc)}


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--adb", required=True)
    cli.add_argument("--serial", required=True)
    cli.add_argument("--supervisor-dir", type=Path, default=wearer_session.INDEX.parent / "Supervisor")
    cli.add_argument("--once", action="store_true")
    args = cli.parse_args()
    while True:
        result = archive_when_ready(args.adb, args.serial, args.supervisor_dir)
        if args.once or result["status"] == "complete":
            print(json.dumps(result))
            break
        time.sleep(1 if result["status"] == "archived" else 6)
