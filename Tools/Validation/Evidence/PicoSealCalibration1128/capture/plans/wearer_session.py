"""Bind the WAIT directory to an anonymous wearer before any attempt. Never reads joint data."""
import argparse
import hashlib
import json
import math
import re
from pathlib import Path


ROOT = Path(__file__).resolve().parents[6]
INDEX = ROOT / "Library/SealCalibration1128/ThreeWearers/Index"
SESSION = re.compile(r"native-\d{8}-\d{6}-[a-f0-9]{8}")
FIVE = json.loads(Path(__file__).with_name("五印三人.json").read_text(encoding="utf-8"))["seals"]
NEGATIVES = (
    "separated-fists",
    "adjacent-fists-fingers-not-interlocked",
    "zhun-swap-depth-only-left-front-to-back",
    "everyday-grasp",
)
PLAN_VERSION = 2


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write_new(path, record):
    if path.exists():
        if read(path) != record:
            raise ValueError(f"既有记录有差异，请核对现场登记 {path}")
        return
    with path.open("x", encoding="utf-8") as stream:
        json.dump(record, stream, ensure_ascii=False, indent=2)
        stream.write("\n")


def bind(wearer, role, session_id, index=INDEX):
    if not SESSION.fullmatch(session_id):
        raise ValueError("请输入当前 WAIT 的完整 native-… 目录名")
    index.mkdir(parents=True, exist_ok=True)
    path = index / (session_id + ".json")
    if path.exists():
        existing = read(path)
        if (existing["sessionId"], existing["wearer"], existing["role"]) != (session_id, wearer, role):
            raise ValueError("该会话已绑定其他佩戴者或用途")
        return existing  # Keep the instructions originally given to this wearer.
    for other in index.glob("native-*.json"):
        if other.stem != session_id:
            rec = read(other)
            if (rec["wearer"], rec["role"]) == (wearer, role):
                raise ValueError(f"{wearer} 的 {role} 已登记为 {other.stem}，请先核对")
    record = dict(sessionId=session_id, wearer=wearer, role=role)
    if role == "negative":
        record["declaredSequence"] = list(NEGATIVES)
        record["externalPlanVersion"] = PLAN_VERSION
        record["depthReference"] = "front means farther from wearer's chest"
    write_new(path, record)
    return record


def finish(folder, index=INDEX):
    if not SESSION.fullmatch(folder.name):
        raise ValueError("目录名与原始 sessionId 不符")
    binding = read(index / (folder.name + ".json"))
    info = read(folder / "session.json")
    if info.get("appVersion") not in ("1.1.0", "1.2.0", "1.3.0") or (info.get("package"), info.get("platform"),
        info.get("protocolVersion"), info.get("requested")) != ("com.narutovr.pico.sealcapture", "Android", 2, FIVE):
        raise ValueError("设备包、版本、平台或五印现场计划不符，保留原始文件")
    trials = info["trials"]
    if len(trials) != 45:
        raise ValueError("计划试次不是 45 次")
    journal = folder / "events.jsonl"
    events = [json.loads(line) for line in journal.read_text(encoding="utf-8-sig").splitlines() if line.strip()]
    result = dict(binding, notice="结构收件，不评价手势是否做对或是否可观测",
                  sessionSha256=hashlib.sha256((folder / "session.json").read_bytes()).hexdigest(),
                  eventsSha256=hashlib.sha256(journal.read_bytes()).hexdigest())
    expected = {}
    for event in events:
        for key in ("file", "featureFile"):
            name = event.get(key)
            if not name:
                continue
            if Path(name).name != name or name in (".", ".."):
                raise ValueError("无效的试次文件名")
            expected[name] = max(expected.get(name, 0), event.get("rows", 0))
    missing = [name for name, rows in expected.items()
               if not (folder / name).is_file() or (rows and (folder / name).stat().st_size == 0)]
    if missing:
        raise ValueError(f"有 {len(missing)} 个试次文件缺失或未拉全；重新拉取本场。首个 {missing[0]}")
    result["pairedFilesOnDisk"] = len(expected)
    if binding["role"] == "five":
        finished = sorted({e["trial"] for e in events if e["action"] == "trial-complete"})
        result.update(completedTrials=finished, sessionEnded=any(e["action"] == "session-complete" for e in events),
                      sealedRounds=[1, 2, 3] if binding["wearer"] == "P03" else [3])
        result["all45Closed"] = finished == list(range(1, 46)) and result["sessionEnded"]
    else:
        segments = []
        declared = binding["declaredSequence"]
        revised = binding.get("externalPlanVersion") == PLAN_VERSION
        if revised and declared != list(NEGATIVES):
            raise ValueError("补录口令与已登记的版本不一致")
        for ordinal, action in enumerate(declared, 1):
            for cue in (e for e in events if e["trial"] == ordinal and e["action"] == "cue" and e["phase"] == "Hold"):
                ends = [e for e in events if e["trial"] == ordinal and e["attempt"] == cue["attempt"]
                        and e["action"] == "phase-end" and e["phase"] == "Hold" and e["file"] == cue["file"]]
                segments.append(dict(trial=ordinal, attempt=cue["attempt"], intendedExternalAction=action,
                                     observedAction=None, originalScreenTarget=cue["target"], raw=cue["file"],
                                     features=cue["featureFile"], start=cue["time"], end=ends[0]["time"] if len(ends)==1 else None))
                if revised:
                    segments[-1].update(observationStatus="unknown", eligibleNegative=False, eligibleInterval=None)
        result.update(holdSegments=segments, missingOrIncomplete=[i for i in range(1, 5)
                      if not any(s["trial"] == i and s["end"] is not None for s in segments)])
    # This index contains only metadata. Rerun after pulling a closed, unchanged session.
    outputs = index / "receipts"
    outputs.mkdir(exist_ok=True)
    write_new(outputs / (folder.name + ".json"), result)
    return result


def review(session_id, observation_file, index=INDEX):
    if not SESSION.fullmatch(session_id):
        raise ValueError("无效的 sessionId")
    receipt = read(index / "receipts" / (session_id + ".json"))
    if receipt.get("role") != "negative" or receipt.get("externalPlanVersion") != PLAN_VERSION:
        raise ValueError("仅审本版四段补录。旧口令不能用于这版误报统计")
    note_bytes = observation_file.read_bytes()
    notes = json.loads(note_bytes.decode("utf-8-sig"))
    if (notes.get("sessionId"), notes.get("wearer")) != (session_id, receipt["wearer"]):
        raise ValueError("批注与原会话或佩戴者不符")
    segments = {(s["trial"], s["attempt"]): s for s in receipt["holdSegments"]}
    seen = set()
    for row in notes["observations"]:
        key = (row["trial"], row["attempt"])
        if key not in segments or key in seen:
            raise ValueError(f"无对应保持窗或重复批注 {key}")
        seen.add(key)
        segment = segments[key]
        status = row["status"]
        if status not in ("as-cued", "standard-zhun", "other", "unknown"):
            raise ValueError("观察结果无效")
        if status != "unknown" and (row.get("source") not in ("synced-oblique-video", "direct-observer")
                                    or not str(row.get("reference") or "").strip()):
            raise ValueError("可见动作须附同步斜侧录像帧或现场观察记录")
        if status == "as-cued" and key[0] == 3:
            if (row.get("leftAtStart"), row.get("leftAtHold")) != ("front", "back") or row.get("sameHandShape") is not True:
                raise ValueError("须确认准印左手由前换后且其余手形保持。无法辨认时记 unknown")
        if status == "as-cued":
            start, end = row.get("fromHoldSeconds"), row.get("toHoldSeconds")
            if not all(type(t) in (int, float) and math.isfinite(t) for t in (start, end)):
                raise ValueError("须填写动作清楚可辨的保持段内起止秒数")
            if segment["end"] is None or not 0 <= start < end <= segment["end"] - segment["start"]:
                raise ValueError("批注超出已完整记录的保持段")
            segment["eligibleInterval"] = [segment["start"] + start, segment["start"] + end]
        segment["observation"] = row
        segment["observationStatus"] = status
        segment["observedAction"] = segment["intendedExternalAction"] if status == "as-cued" else (
            "standard-zhun" if status == "standard-zhun" else None)
        segment["eligibleNegative"] = segment["eligibleInterval"] is not None
    dest = index / "reviewed"
    dest.mkdir(exist_ok=True)
    # The source receipt stays immutable. Each revision has its own address for audit.
    digest = hashlib.sha256(note_bytes).hexdigest()
    receipt["observationFileSha256"] = digest
    write_new(dest / f"{session_id}-{digest}.json", receipt)
    return receipt


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    registration = commands.add_parser("bind")
    registration.add_argument("wearer", choices=("P01", "P02", "P03"))
    registration.add_argument("role", choices=("five", "negative"))
    registration.add_argument("session_id")
    commands.add_parser("finish").add_argument("folder", type=Path)
    audit = commands.add_parser("review")
    audit.add_argument("session_id")
    audit.add_argument("observations", type=Path)
    args = parser.parse_args()
    try:
        if args.command == "bind":
            receipt = bind(args.wearer, args.role, args.session_id)
        elif args.command == "review":
            receipt = review(args.session_id, args.observations)
        else:
            receipt = finish(args.folder)
        print(json.dumps(receipt, ensure_ascii=False))
    except (OSError, ValueError, KeyError) as exc:
        parser.exit(1, f"{exc}\n")
