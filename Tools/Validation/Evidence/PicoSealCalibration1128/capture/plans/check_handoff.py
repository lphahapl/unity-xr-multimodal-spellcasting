"""Offline handoff regression. Uses an in-memory device; run with python -B from the PICO project."""
from collections import Counter
from copy import deepcopy
from datetime import datetime, timedelta, timezone
from hashlib import sha256
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[5]
FIVE = ["律印", "规印", "衡印", "矩印", "准印"]
BASE = datetime(2026, 11, 29, tzinfo=timezone.utc)
IDS = [f"native-20261129-01000{i}-{i:08x}" for i in range(1, 6)]


def metadata():
    targets = FIVE + ["natural-open", "fist"]
    trials = []
    for r in (1, 2, 3):
        split = "holdout" if r == 3 else "development"
        for n in (1, 2):
            for name in targets:
                trials.append(dict(trialKind="standard", round=r, repetition=n, target=name, split=split))
        trials.append(dict(trialKind="heng-covered-entry", round=r, repetition=3, target="衡印", split=split))
    return dict(platform="Android", device="SYNTHETIC PICO", package="com.narutovr.pico.sealcapture", appVersion="1.1.0",
                protocolVersion=2, requested=FIVE.copy(), trials=trials)


def journal(n=45, *, done=False):
    plan = metadata()["trials"]
    rows = [dict(plan[0], action="session-open", trial=1, attempt=0, time=.1, utc=BASE.isoformat())]
    for trial in range(1, n+1):
        for offset, (action, phase) in enumerate([("trial-start","Neutral"), ("cue","Neutral"), ("phase-end","Exit"), ("trial-complete","Exit")]):
            tm = trial*10 + offset
            rows.append(dict(plan[trial-1], action=action, trial=trial, attempt=1, phase=phase, time=tm,
                             rows=40 if offset >= 2 else 0, utc=(BASE+timedelta(seconds=tm)).isoformat()))
    if done:
        rows.append(dict(action="session-complete", trial=0, attempt=0, round=0, repetition=0, phase="", trialKind="",
                         time=550, utc=(BASE+timedelta(seconds=550)).isoformat()))
    return rows


class Clock:
    def __init__(self):
        self.mono = 100000.
        self.wall = BASE
    def advance(self, secs):
        self.mono += secs
        self.wall += timedelta(seconds=secs)


class FakeDevice:
    """Only local data. Delayed publication and ambiguous command acknowledgements are independently controllable."""
    def __init__(self):
        self.folders = {IDS[0]: (metadata(), journal(0))}
        self.commands = []
        self.connected = True
        self.running = True
        self.failures = Counter()
        self.current = IDS[0]
        self.pid = 7111
        self.bindings = {}
        self.actions = []
        self.completion_times = {}
        self.failed = []
    def online(self):
        if not self.connected:
            raise OSError("simulated device disconnected")
    def touch(self, verb):
        self.online()
        self.commands.append(verb)
        if self.failures[verb]:
            self.failures[verb] -= 1
            raise OSError("simulated command failure " + verb)
    def publish_wait(self, name):
        self.folders[name] = (metadata(), journal(0))
        self.running = True
        self.current = name
        if not self.pid:
            self.pid = 7200 + len(self.folders)
    def progress(self, name, n=45, done=False):
        self.folders[name] = (metadata(), journal(n, done=done))

    def observe(self, clock, supervisor):
        if not self.connected:
            return dict(online=False, pid=0, current="", sessions={}, clockUtc=clock.wall.isoformat())
        sessions = {}
        for sid, (info, rows) in self.folders.items():
            summary = supervisor.journal_summary(rows)
            if summary["complete"]:
                self.completion_times.setdefault(sid, clock.wall.isoformat())
            sessions[sid] = dict(valid=info["requested"] == FIVE, complete=summary["complete"], count=summary["count"],
                                 completionUtc=self.completion_times.get(sid, ""), firstFrame=None,
                                 firstTrial=next((row["time"] for row in rows if row["action"] == "trial-start"), None))
        return dict(online=True, pid=self.pid, current=self.current, sessions=sessions, clockUtc=clock.wall.isoformat())

    def apply(self, command, clock):
        verb = command[0]
        try:
            self.touch(verb)
        except OSError:
            self.failed.append((tuple(command), clock.mono))
            return False
        self.actions.append((tuple(command), clock.mono))
        if verb == "close":
            assert self.current == command[1], ("unsafe close", command, self.current)
            self.running = False
            self.pid, self.current = 0, ""
        elif verb == "launch":
            assert self.pid == 0, ("launch with a running process", command, self.pid)
            self.running = True
            self.pid = 7200 + len(self.folders)
            self.current = ""  # WAIT folder publication is a later observation.
        elif verb == "bind":
            _, wearer, sid = command
            assert wearer not in self.bindings or self.bindings[wearer] == sid, ("wearer rebound", command)
            assert not any(k != wearer and v == sid for k, v in self.bindings.items()), ("reused session", command)
            self.bindings[wearer] = sid
        else:
            raise AssertionError(("unexpected command", command))
        return True


class Harness:
    """Exercise the actual pure decision function across JSON state checkpoints."""
    def __init__(self, runner):
        self.runner = runner
        self.state = runner.init_state()
        self.clock = Clock()
        self.device = FakeDevice()
        self.boot = "test"
        self.steps = []
    def tick(self, delta=0, apply=True):
        self.clock.advance(delta)
        observed = self.device.observe(self.clock, self.runner)
        self.state, cmd = self.runner.advance(self.state, observed, self.clock.mono, boot=self.boot)
        if cmd is not None:
            cmd = tuple(cmd)
            if apply:
                self.device.apply(cmd, self.clock)
        self.steps.append((self.clock.mono, self.state.get("status"), cmd))
        return cmd
    def restart(self):
        self.state = json.loads(json.dumps(self.state))
    def until(self, verb, limit=12):
        for _ in range(limit):
            cmd = self.tick(0)
            if cmd and cmd[0] == verb:
                return cmd
        raise AssertionError(("command never issued", verb, self.steps[-8:]))

def run(runner):
    passed = []
    def check(ok, name):
        if not ok:
            raise AssertionError(name)
        passed.append(name)
    def no_control(commands):
        return all(c is None or c[0] not in ("close", "launch") for c in commands)
    summaries = [
        ("full journal", journal(45, done=True), 45, True),
        ("45 unique closures alone", journal(45), 45, False),
        ("terminal marker without closures", journal(0, done=True), 0, False),
        ("missing 45 despite terminal marker", journal(44, done=True), 44, False),
    ]
    duplicate = journal(44, done=True)
    duplicate.insert(-1, deepcopy(duplicate[-2]))
    summaries.append(("duplicate closure cannot replace missing trial", duplicate, 44, False))
    for name, rows, count, complete in summaries:
        s = runner.journal_summary(rows)
        check((s["count"], s["complete"]) == (count, complete), name)

    h = Harness(runner)
    d = h.device
    check(h.until("bind") == ("bind", "P01", IDS[0]), "first WAIT bound to P01 once")
    check(no_control([h.tick(65), h.tick(65), h.tick(1)]) and d.bindings == {"P01": IDS[0]},
          "waiting for hands indefinitely does not launch or close")
    d.progress(IDS[0], 44, True)
    d.folders[IDS[3]] = (metadata(), journal(45, done=True))
    check(no_control([h.tick(120), h.tick(120)]) and list(d.bindings) == ["P01"],
          "completion from a different folder cannot advance bound session")
    del d.folders[IDS[3]]
    d.progress(IDS[0], 45)
    check(no_control([h.tick(120), h.tick(1)]), "all 45 trials without same-session terminal marker still waits")
    # Process loss before session completion cannot recover its original in-memory progress.
    paused_state = deepcopy(h.state)
    d.pid, d.current, d.running = 0, "", False
    check(no_control([h.tick(120), h.tick(120)]) and d.bindings == {"P01": IDS[0]},
          "incomplete bound process disappearing does not cause automatic replacement")
    h.state = paused_state
    d.pid, d.current, d.running = 7111, IDS[0], True
    d.progress(IDS[0], 45, True)
    receipt_observed = h.clock.mono
    check(no_control([h.tick()]), "same-session completion begins 30-second handoff")
    h.restart()
    h.clock.wall += timedelta(hours=1)
    check(no_control([h.tick(29.999)]), "same-boot restart and forward wall-clock jump cannot shorten 30 seconds")
    h.clock.wall -= timedelta(hours=1)
    before = len(d.actions)
    h.tick(.001)
    if len(d.actions) == before:
        h.until("close")
    check(d.actions[-1][0] == ("close", IDS[0]) and d.actions[-1][1]-receipt_observed >= 30-1e-6,
          "previous completed session closed only after 30 monotonic seconds")
    h.until("launch")
    check(d.actions[-1][0] == ("launch", "P02"), "next wearer launches once after close")
    h.restart()
    check(no_control([h.tick(), h.tick(15), h.tick(30)]),
          "process alive before new WAIT appears does not trigger a duplicate launch")
    d.publish_wait(IDS[1])
    check(h.until("bind") == ("bind", "P02", IDS[1]), "distinct new WAIT bound to P02")
    d.connected = False
    h.restart()
    check(no_control([h.tick(45), h.tick(45)]), "offline observations never issue control commands")
    d.connected = True
    check(no_control([h.tick(45)]), "reconnected WAIT without a hand or completion does not advance")
    d.progress(IDS[1], 45, True)
    h.tick()
    check(no_control([h.tick(29.9)]), "P02 has its own fresh handoff interval")
    before = len(d.actions)
    h.tick(.101)
    if len(d.actions) == before:
        h.until("close")
    h.until("launch")
    d.publish_wait(IDS[2])
    check(h.until("bind") == ("bind", "P03", IDS[2]), "third distinct WAIT binds to P03")
    d.progress(IDS[2], 45, True)
    h.tick()
    h.restart()
    check(no_control([h.tick(600), h.tick(600)]) and h.state.get("status") == "finished",
          "P03 completion is terminal across polls and restart")
    launches = [cmd for cmd, _ in d.actions if cmd[0] == "launch"]
    check(launches == [("launch", "P02"), ("launch", "P03")], "one successful launch per subsequent wearer, no fourth wearer")
    check(d.bindings == dict(zip(["P01","P02","P03"], IDS[:3])) and len(set(d.bindings.values())) == 3,
          "three final bindings are one-to-one")
    return passed, d.actions

def failures(runner):
    h = Harness(runner)
    d = h.device
    h.until("bind")
    d.progress(IDS[0],45,True)
    h.tick()
    h.tick(25)
    # On a new host boot the old monotonic offset is unusable. Re-check a full delay.
    h.boot = "test-next-boot"
    h.clock.mono = 5.
    h.restart()
    assert h.tick() is None
    assert h.tick(29.99) is None
    d.failures["close"] = 1
    assert h.tick(.02) == ("close", IDS[0]) and d.pid != 0
    assert h.tick(11.9) is None
    h.restart()
    assert h.tick(.11) == ("close", IDS[0]) and d.pid == 0
    d.failures["launch"] = 1
    assert h.tick() == ("launch", "P02") and d.pid == 0
    h.restart()
    assert h.tick(11.9) is None
    assert h.tick(.11) == ("launch", "P02") and d.pid != 0
    assert h.tick(120) is None and h.tick(120) is None
    # An unknown live process has not published a valid P02 WAIT. Never kill it by mistake.
    d.current = IDS[4]
    d.folders[IDS[4]] = (dict(metadata(), requested=["规印"]), journal(0))
    assert h.tick(120) is None and "P02" not in d.bindings
    d.current = ""
    d.publish_wait(IDS[1])
    assert h.until("bind") == ("bind","P02",IDS[1])
    assert [c for c, _ in d.actions if c[0]=="launch"] == [("launch","P02")]
    return ["new host boot restarts the 30-second monotonic interval conservatively",
            "failed close waits for readback and retry interval; no launch while old process alive",
            "failed launch retries only after retry interval; successful live process suppresses repeats",
            "unknown live process/invalid WAIT is neither killed nor rebound"]


def durability(runner):
    class PowerLoss(Exception):
        pass

    class Time:
        def __init__(self, clock):
            self.clock = clock
        def monotonic(self):
            return self.clock.mono
        def sleep(self, seconds):
            self.clock.advance(seconds)

    with TemporaryDirectory(prefix="offline-handoff-", dir=ROOT/"Library/SealCalibration1128") as scratch:
        work = Path(scratch)
        index, service = work/"Index", work/"Supervisor"
        statepath = service/"state.json"
        clock = Clock()
        read = lambda p: json.loads(p.read_text(encoding="utf-8"))

        class LoopDevice(FakeDevice):
            def __init__(self):
                super().__init__()
                self.polls = 0
                self.pending = None
                self.ready = {IDS[0]: clock.mono}
                self.uncertain = {"close","launch"}
            def snapshot(self, bound):
                self.polls += 1
                if self.polls > 500:
                    raise AssertionError("service exceeded synthetic poll budget")
                if self.pending and clock.mono >= self.pending[1]:
                    sid = self.pending[0]
                    self.publish_wait(sid)
                    self.ready[sid] = clock.mono
                    self.pending = None
                for sid in bound:
                    if sid in self.ready and clock.mono - self.ready[sid] >= 3:
                        self.progress(sid, 45, True)
                return self.observe(clock, runner)
            def close(self, sid):
                s = read(statepath)
                assert s["lastRequest"]["type"] == "close" and s["lastRequest"]["at"] == clock.mono
                assert self.apply(("close",sid),clock)
                if "close" in self.uncertain:
                    self.uncertain.remove("close")
                    raise OSError("simulated lost close acknowledgement; process already stopped")
            def launch(self):
                s = read(statepath)
                assert s["lastRequest"]["type"] == "launch" and s["lastRequest"]["at"] == clock.mono
                slot = s["slot"]
                assert self.apply(("launch",runner.PEOPLE[slot]),clock)
                self.pending = (IDS[slot],clock.mono+2.5)
                if "launch" in self.uncertain:
                    self.uncertain.remove("launch")
                    raise OSError("simulated lost launch acknowledgement; process already running")

        d = LoopDevice()
        original_bind = runner.wearer_session.bind
        def before_bind(wearer, role, sid):
            assert read(statepath)["bindings"][wearer] == sid
            raise PowerLoss("saved binding intention; crash before index creation")
        with patch.object(runner, "time", Time(clock)), patch.object(runner, "utc", lambda: clock.wall.isoformat()):
            with patch.object(runner.wearer_session, "bind", before_bind):
                try:
                    runner.supervise(d,service,"offline-fixture")
                except PowerLoss:
                    pass
                else:
                    raise AssertionError("test power loss was missed")
            assert read(statepath)["bindings"] == {"P01":IDS[0]} and not index.exists()
            def bind(wearer, role, sid):
                assert read(statepath)["bindings"][wearer] == sid
                return original_bind(wearer,role,sid,index)
            with patch.object(runner.wearer_session,"bind",bind):
                runner.supervise(d,service,"offline-fixture")
        state = read(statepath)
        assert state["status"] == "finished" and state["bindings"] == dict(zip(runner.PEOPLE, IDS[:3]))
        assert {read(p)["wearer"]:read(p)["sessionId"] for p in index.glob("*.json")} == state["bindings"]
        assert [cmd for cmd, tm in d.actions] == [
            ("close",IDS[0]),("launch","P02"),("close",IDS[1]),("launch","P03")]
        log = [json.loads(line) for line in (service/"events.jsonl").read_text(encoding="utf-8").splitlines()]
        assert sum(row["event"]=="supervisor-start" for row in log)==2 and log[-1]["event"]=="supervisor-finished"
        for slot in range(2):
            previous = runner.PEOPLE[slot]
            started = state["timing"][previous]["verifiedCompleteMonotonic"]
            close_time = next(tm for cmd,tm in d.actions if cmd == ("close",IDS[slot]))
            assert close_time-started >= 30
        return ["real supervise replays a persisted bind after crash before external index write",
                "actual immutable wearer bindings contain exactly three distinct WAIT IDs after restart",
                "real supervise persists close/launch intent before issuing either command",
                "lost command acknowledgements with observed side effects do not duplicate close/launch",
                "two durable supervisor starts, two independent 30-second delays, one terminal journal"]
 

def main():
    import three_wearer_runner as runner
    checks, actions = run(runner)
    checks.extend(failures(runner))
    checks.extend(durability(runner))
    h = Harness(runner)
    h.tick()
    h.device.progress(IDS[0], 45, True)
    h.tick()
    h.device.publish_wait(IDS[1])
    h.device.progress(IDS[1], 5)
    assert h.tick(5) is None
    cmd = h.tick(25)
    held = cmd is None and "P02" not in h.state["bindings"]
    early = dict(atSecondsAfterPreviousCompletion=30, earlyWaitAppearedAtSeconds=5, existingCompletedTrials=5,
                 launchWasIssued=False, actualCommand=cmd, preservedOriginalBindings=held)
    if held:
        checks.append("early manually opened new WAIT with five trials is never silently assigned to P02")
        h.restart()
        h.device.pid, h.device.current = 0, ""
        assert h.tick() == ("launch","P02")
        h.device.publish_wait(IDS[1])
        assert h.tick() is None and "P02" not in h.state["bindings"]
        h.device.publish_wait(IDS[2])
        assert h.tick() == ("bind","P02",IDS[2])
        checks.append("previously rejected early WAIT remains excluded after restart and a genuine new launch")
    out = dict(result="PASS" if held else "FAIL", origin="offline simulated device, no real ADB calls or participant observations",
               runnerSha256=sha256(Path(runner.__file__).read_bytes()).hexdigest(), fixtureSha256=sha256(Path(__file__).read_bytes()).hexdigest(),
               checks=checks, count=len(checks), earlyManualWait=early,
               previousEarlyWaitRegression={"runnerSha256":"4acebeab570d75b658e043a4806af7f5e95eae13c43d53e29e25f0a3bc9db637",
                   "source":"Direct pre-fix invocation of advance with the same 5s/30s FakeDevice observations",
                   "actualCommand":["bind","P02",IDS[1]], "launchWasIssued":False, "wronglyBoundTrialCount":5},
               normalActions=[{"command":list(cmd),"monotonic":clock} for cmd,clock in actions])
    dest = HERE.parent / "evidence/R2/handoff-check.json"
    dest.write_text(json.dumps(out, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")
    assert held, ("early session must not become P02's data without a post-delay launch", early)
    print("PASS",len(checks),"offline handoff checks")


if __name__ == "__main__":
    main()



