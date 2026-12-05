"""One PICO device, three preassigned wearers. P01 opens the capture app by hand."""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import time

import wearer_session

PEOPLE = ("P01", "P02", "P03")
DELAY = 30
RETRY = 12


def utc():
    return datetime.now(timezone.utc).isoformat()


def init_state():
    return dict(schema=1, status="waiting", slot=0, bindings={}, timing={}, reason="await P01 WAIT")


def journal_summary(events):
    closed = {e.get("trial") for e in events if e.get("action") == "trial-complete"
              and type(e.get("trial")) is int and 1 <= e["trial"] <= 45}
    last = events[-1] if events else {}
    starts = [e["time"] for e in events if e.get("action") == "trial-start" and "time" in e]
    complete = len(closed) == 45 and last.get("action") == "session-complete"
    return dict(count=len(closed), closedOrdinals=sorted(closed), ended=last.get("action") == "session-complete",
                endedUtc=last.get("utc") if last.get("action") == "session-complete" else None,
                complete=complete, completionUtc=last.get("utc") if complete else None,
                firstTrial=starts[0] if starts else None, firstFrame=None)


def advance(state, observation, monotonic, boot="test"):
    """Decide one operation. Persist the returned state BEFORE executing the operation."""
    if state.get("boot") != boot:
        state["boot"] = boot
        state.pop("lastRequest", None)
        if "completedAt" in state:
            state["completedAt"] = monotonic  # new host boot, old monotonic time is incomparable
    if state["status"] == "finished":
        return state, None
    if not observation.get("online"):
        state["reason"] = "device unavailable; original bindings retained"
        return state, None
    current = observation.get("current")
    sessions = observation["sessions"]
    wearer = PEOPLE[state["slot"]]
    sid = state["bindings"].get(wearer)
    timing = state["timing"].setdefault(wearer, {})
    now_utc = observation.get("clockUtc") or utc()
    if not sid:
        assigned = set(state["bindings"].values()) | set(state.get("activePhysical", {}).values())
        if current and current not in assigned and sessions.get(current, {}).get("valid"):
            if state["slot"] and ("launchRequestedMonotonic" not in timing or current in state.get("earlySessions", [])):
                early = state.setdefault("earlySessions", [])
                if current not in early:
                    early.append(current)
                state["reason"] = "unexpected session opened before supervised launch; preserve without assigning"
                return state, None
            state["bindings"][wearer] = current
            state["status"] = "collecting"
            state["reason"] = "verified WAIT and five-seal plan"
            timing.update(waitObservedUtc=now_utc, waitObservedMonotonic=monotonic)
            return state, ("bind", wearer, current)
        if state["slot"] == 0:
            state["reason"] = "await manual P01 launch and verified WAIT"
            return state, None
        prior_wearer = PEOPLE[state["slot"]-1]
        previous = state.get("activePhysical", {}).get(prior_wearer, state["bindings"][prior_wearer])
        if observation.get("pid"):
            if current != previous:
                state["reason"] = "waiting for running process to identify its WAIT"
                return state, None
            prev_data = sessions.get(previous, {})
            if not prev_data.get("valid") or not prev_data.get("complete") or prev_data.get("count") != 45:
                state["reason"] = "previous process completion not verified; preserve process"
                return state, None
            key, command = "close", ("close", previous)
        else:
            key, command = "launch", ("launch", wearer)
        last = state.get("lastRequest", {})
        if last.get("type") == key and monotonic - last["at"] < RETRY:
            return state, None
        state["lastRequest"] = {"type": key, "at": monotonic}
        state["reason"] = f"{key} requested; await device readback"
        if key == "launch":
            timing.setdefault("launchRequestedUtc", now_utc)
            timing.setdefault("launchRequestedMonotonic", monotonic)
            timing["launchRequests"] = timing.get("launchRequests", 0) + 1
        return state, command

    current_data = sessions.get(current, {})
    marker = current_data.get("segment") or {}
    active = state.get("activePhysical", {}).get(wearer, sid)
    if (current != sid and marker.get("parentSessionId") == sid and marker.get("wearer") == wearer and
            current_data.get("valid") and active == sid):
        state.setdefault("activePhysical", {})[wearer] = current
        state.setdefault("segments", {})[wearer] = [
            {"sessionId": sid, "appVersion": marker["parentAppVersion"], "completed": marker["completed"]},
            {"sessionId": current, "appVersion": "1.2.0", "firstTrial": marker["firstTrial"]}]
        active = current
    data = sessions.get(active, {})
    if data.get("valid"):
        if data.get("firstTrial") is not None:
            timing.setdefault("firstTrialSessionSeconds", data["firstTrial"])
        if data.get("firstFrame") is not None:
            timing.setdefault("firstFrameSessionSeconds", data["firstFrame"])
            timing.setdefault("firstFrameObservedUtc", now_utc)
        timing["closedTrials"] = max(timing.get("closedTrials", 0), data.get("count", 0))
    if state["status"] != "delay":
        if not data.get("valid") or not data.get("complete") or data.get("count") != 45:
            state["reason"] = ("original session interrupted; await same session, never rebind"
                               if not observation.get("pid") or (current and current != active)
                               else "await first trial or completion of original session")
            return state, None
        timing.update(completeEventUtc=data.get("completionUtc"), verifiedCompleteUtc=now_utc,
                      verifiedCompleteMonotonic=monotonic)
        if wearer == PEOPLE[-1]:
            state.update(status="finished", reason="P03 saved; no further launch")
            return state, None
        state.update(status="delay", completedAt=monotonic, reason="30 second handoff")
        return state, None
    if monotonic - state["completedAt"] < DELAY:
        return state, None
    if observation.get("upgradeHold"):
        state["reason"] = "upgrade handoff paused; completed capture and bindings retained"
        return state, None
    state["slot"] += 1
    state.update(status="waiting", reason="handoff due")
    state.pop("completedAt")
    state.pop("lastRequest", None)
    return advance(state, observation, monotonic, boot)


def save(path, state):
    tmp = path.with_suffix(".new")
    with tmp.open("w", encoding="utf-8") as out:
        json.dump(state, out, ensure_ascii=False, indent=2)
        out.flush()
        os.fsync(out.fileno())
    os.replace(tmp, path)


def supervise(device, directory, boot):
    import msvcrt
    directory.mkdir(parents=True, exist_ok=True)
    lock = (directory / "run.lock").open("a+b")
    if not lock.tell():
        lock.write(b"1")
        lock.flush()
    lock.seek(0)
    msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
    state_file = directory / "state.json"
    state = wearer_session.read(state_file) if state_file.exists() else init_state()
    previous_error = None
    def log(event, **fields):
        with (directory / "events.jsonl").open("a", encoding="utf-8") as out:
            out.write(json.dumps(dict(utc=utc(), monotonic=time.monotonic(), event=event, **fields), ensure_ascii=False)+"\n")
    log("supervisor-start", pid=os.getpid(), boot=boot)
    while state["status"] != "finished":
        try:
            # Replay a bind if the host stopped between its state commit and index creation.
            for wearer, sid in state["bindings"].items():
                wearer_session.bind(wearer, "five", sid)
            tracked = set(state["bindings"].values()) | set(state.get("activePhysical", {}).values())
            obs = device.snapshot(list(tracked))
            obs["upgradeHold"] = (directory / "upgrade-hold.json").is_file()
            before = json.dumps(state, sort_keys=True)
            state, command = advance(state, obs, time.monotonic(), boot)
            if before != json.dumps(state, sort_keys=True) or not state_file.exists():
                save(state_file, state)
                log("progress", status=state["status"], wearer=PEOPLE[state["slot"]], reason=state["reason"],
                    bindings=state["bindings"], timing=state["timing"])
            if command:
                log("request", command=command)
                if command[0] == "bind":
                    wearer_session.bind(command[1], "five", command[2])
                elif command[0] == "close":
                    if device.close(command[1]) is False:
                        raise RuntimeError("previous session not safely closed; will recheck without affecting other processes")
                else:
                    if device.launch() is False:
                        raise RuntimeError("system deferred launch; will recheck foreground and WAIT")
                log("request-returned", command=command)
            previous_error = None
        except (OSError, ValueError, RuntimeError, TimeoutError) as exc:
            message = str(exc)
            if message != previous_error:
                log("issue", message=message)
            previous_error = message
        if state["status"] != "finished":
            time.sleep(0.5 if state["status"] in ("delay", "waiting") else 1)
    log("supervisor-finished", bindings=state["bindings"])


if __name__ == "__main__":
    from handoff_device import Device
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--adb", required=True)
    parser.add_argument("--serial", required=True)
    parser.add_argument("--boot", required=True, help="Host boot identity, e.g. Win32_OperatingSystem.LastBootUpTime")
    args = parser.parse_args()
    supervise(Device(args.adb, args.serial), wearer_session.INDEX.parent / "Supervisor", args.boot)
