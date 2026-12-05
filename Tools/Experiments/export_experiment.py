"""只读导出本机/ADB拉回的实验；原始文件不改写。标准库即可运行。"""
import argparse
import csv
import hashlib
import json
import shutil
import uuid
from pathlib import Path


def read_json(path, warnings):
    try:
        value = json.loads(path.read_text(encoding="utf-8-sig"))
        if not isinstance(value, dict):
            raise ValueError("JSON root must be object")
        return value
    except (OSError, ValueError) as exc:
        warnings.append(f"{path.name}: {exc}")
        return {}


def lines(path, warnings, numbered=False):
    if not path.exists():
        return []
    result = []
    with path.open(encoding="utf-8-sig", errors="replace") as stream:
        for number, line in enumerate(stream, 1):
            try:
                value = json.loads(line)
                if not isinstance(value, dict):
                    raise ValueError("row must be object")
                if numbered:
                    value["_sourceLine"] = number
                result.append(value)
            except ValueError as exc:
                warnings.append(f"{path.name}:{number}: incomplete/invalid row retained in raw: {exc}")
    return result


def within(path, root):
    try:
        path.resolve().relative_to(root.resolve())
        return True
    except ValueError:
        return False


def export(source, destination, persistent_root=None, allowed_roots=(), captures=(), max_bytes=512 * 1024 * 1024, video_anchors=(), batch_id=None, data_role=None):
    source, destination = Path(source).resolve(), Path(destination).resolve()
    # Export must be a fresh directory and must not be inside the input.
    if destination.exists() or within(destination, source):
        raise ValueError("输出必须为新的独立目录，不能覆盖已有证据或在输入目录内")
    capture_only = not (source / "manifest.json").is_file() and (source / "session.json").is_file()
    if not (source / "manifest.json").is_file() and not capture_only:
        raise ValueError("输入必须是实验manifest目录或原生采集session目录")
    warnings, hashes, index, attempts, video_timeline = [], [], [], [], []
    manifest = ({"experimentId": "capture-import-" + uuid.uuid4().hex, "batchId": batch_id or "unknown", "execution": "capture-import",
                 "transport": "unknown", "evidenceLevel": "imported-capture-not-gameplay-session"} if capture_only else read_json(source / "manifest.json", warnings))
    if capture_only:
        captures = [source] + list(captures)
    rows = lines(source / "timeline.jsonl", warnings)
    completed = lines(source / "trials.jsonl", warnings)
    links = lines(source / "links.jsonl", warnings)
    destination.mkdir(parents=True)
    used = 0

    def copy_file(original, relative):
        nonlocal used
        original = Path(original)
        if not original.is_file() or original.is_symlink():
            warnings.append(f"missing-or-symlink: {original}")
            return None
        size = original.stat().st_size
        if used + size > max_bytes:
            warnings.append(f"capacity-skipped: {original}")
            return None
        target = destination / relative
        if target.exists():
            warnings.append(f"duplicate export path skipped: {relative}")
            return None
        target.parent.mkdir(parents=True, exist_ok=True)
        # Source can be live. Hash copied bytes, not a later version of the source.
        shutil.copyfile(original, target)
        used += size
        digest = hashlib.sha256(target.read_bytes()).hexdigest()
        hashes.append({"original": str(original), "exported": relative.as_posix(), "bytes": target.stat().st_size, "sha256": digest})
        return relative.as_posix()

    for file in ([] if capture_only else sorted(source.rglob("*"))):
        if file.is_file() and within(file, source):
            copy_file(file, Path("raw") / file.relative_to(source))

    roots = [source] + [Path(r).resolve() for r in allowed_roots]
    if persistent_root:
        roots.append(Path(persistent_root).resolve())
    for number, link in enumerate(links):
        original = str(link.get("path", ""))
        candidate = Path(original)
        old_root = str(manifest.get("persistentRoot", "")).replace("\\", "/").rstrip("/")
        normalized = original.replace("\\", "/")
        if persistent_root and old_root and normalized.startswith(old_root + "/"):
            candidate = Path(persistent_root) / normalized[len(old_root) + 1:]
        if candidate.exists() and within(candidate, source):
            index.append(dict(link, exported="raw/" + candidate.resolve().relative_to(source).as_posix()))
            continue
        if not any(within(candidate, root) for root in roots):
            warnings.append(f"link outside allowed roots: {original}")
            index.append(dict(link, exported=None))
            continue
        if candidate.is_dir():
            # 原生采集必须明确 --capture-session；绝不沿任意目录递归复制全部数据。
            warnings.append(f"directory-link requires --capture-session: {original}")
            index.append(dict(link, exported=None))
            continue
        relative = Path("linked") / str(number) / candidate.name
        index.append(dict(link, exported=copy_file(candidate, relative)))

    capture_ids = set()
    for capture in captures:
        capture = Path(capture).resolve()
        session = read_json(capture / "session.json", warnings)
        session_id = capture.name
        if session_id in capture_ids:
            warnings.append(f"duplicate capture session ID skipped: {session_id}")
            continue
        capture_ids.add(session_id)
        events = lines(capture / "events.jsonl", warnings, numbered=True)
        for event in events:
            event["eventId"] = f"{session_id}:events:{event['_sourceLine']}"
        for anchor in video_anchors:
            if anchor.get("sessionId") != session_id:
                continue
            event = next((e for e in events if e.get("_sourceLine") == anchor.get("eventLine")), None)
            if not event or not isinstance(event.get("time"), (int, float)) or not isinstance(anchor.get("videoSeconds"), (int, float)):
                warnings.append(f"invalid video anchor for {session_id}")
                continue
            for e in events:
                if isinstance(e.get("time"), (int, float)):
                    video_timeline.append({"eventId": e["eventId"], "round": e.get("round"), "trial": e.get("trial"), "attempt": e.get("attempt"),
                                           "action": e.get("action"), "phase": e.get("phase"), "label": e.get("label"),
                                           "captureTime": e["time"], "videoSeconds": anchor["videoSeconds"] + e["time"] - event["time"],
                                           "video": anchor.get("video", "unknown"), "anchorEventId": event["eventId"],
                                           "precision": "operator-aligned to visible cue; display sampling and video drift not calibrated"})
        captured_files = []
        # No inferred device provenance from directory names, session labels or this experiment.
        for file in sorted(capture.iterdir()):
            if file.name in ("session.json", "events.jsonl") or file.name.startswith("hands-") and file.name.endswith(".jsonl") or file.name.endswith(".features.jsonl"):
                saved = copy_file(file, Path("capture") / session_id / file.name)
                if saved:
                    captured_files.append(saved)
        index.append({"role": "seal-calibration-session", "externalSessionId": session_id, "batchId": manifest.get("batchId", ""),
                      "relation": "operator-explicit-export-link", "clock": "independent; do not subtract process times",
                      "originalProvenance": {k: session.get(k, "unknown") for k in ("platform", "device", "package", "build", "source", "utc")},
                      "declaredTrials": session.get("trials", "unknown"), "declaredContract": session.get("protocolVersion", session.get("contractVersion", session.get("schema", "unknown"))),
                      "files": captured_files})
        grouped = {}
        for event in events:
            if event.get("action") in ("session-open", "session-complete") or not isinstance(event.get("trial"), int) or event["trial"] <= 0:
                continue  # session-open/session-complete 不是人为增加的试次。
            key = (session_id, event.get("round", "unknown"), event.get("trial", "unknown"), event.get("attempt", "unknown"))
            group = grouped.setdefault(key, {"sessionId": session_id, "round": key[1], "trial": key[2], "attempt": key[3],
                                             "trialKind": event.get("trialKind", "unknown"), "events": [], "outcome": "unknown",
                                             "actionEvidence": "cue is prompt only; player execution unverified"})
            if event not in group["events"]:
                group["events"].append(event)
            action = str(event.get("action", ""))
            if action == "trial-complete":
                group["outcome"] = "capture-no-samples" if event.get("rows") == 0 else "capture-complete-not-recognition-success"
            elif action.startswith("aborted"):
                group["outcome"] = "interrupted"
        for group in grouped.values():
            data = group["events"]
            starts = [e["time"] for e in data if e.get("action") == "trial-start" and isinstance(e.get("time"), (int, float))]
            ends = [e["time"] for e in data if (e.get("action") == "trial-complete" or str(e.get("action", "")).startswith("aborted")) and isinstance(e.get("time"), (int, float))]
            group["elapsed"] = ends[-1] - starts[0] if starts and ends else None
            for key in ("rows", "leftValid", "rightValid", "bothValid"):
                values = [e[key] for e in data if isinstance(e.get(key), (int, float))]
                group[key] = max(values) if values else None
            group["target"] = next((e.get("target") for e in data if e.get("target")), "unknown")
            group["phases"] = list(dict.fromkeys(e.get("phase") for e in data if e.get("phase")))
        attempts.extend(grouped.values())

    trials = {}
    for result in completed:
        key = result.get("trial")
        if key in trials:
            warnings.append(f"duplicate trial result {key}; kept first")
        else:
            trials[key] = result
    unique_rows, seen = [], set()
    for line_number, row in enumerate(rows, 1):
        key = row.get("sourceKey") or f"local:{row.get('seq', 'unknown-line-' + str(line_number))}"
        if key in seen:
            warnings.append(f"duplicate event ignored in derived summary: {key}")
            continue
        seen.add(key)
        unique_rows.append(row)
        if row.get("kind") == "trial-start" and row.get("trial") not in trials:
            try:
                result = json.loads(row.get("detail", "{}"))
            except ValueError:
                result = {"trial": row.get("trial")}
            result.update(outcome="interrupted", reason="no committed trial result; duration and result unknown", ended=None, elapsed=None)
            trials[row.get("trial")] = result
    closed = read_json(source / "closed.json", warnings) if (source / "closed.json").exists() else None
    summary = {"schema": 1, "experimentId": manifest.get("experimentId", "unknown"), "batchId": manifest.get("batchId", ""),
               "recordedDataRole": manifest.get("dataRole", "unknown"), "exportDeclaredDataRole": data_role or "unknown", "independence": "unverified",
               "execution": manifest.get("execution", "unknown"), "transport": manifest.get("transport", "unknown"),
               "evidenceLevel": manifest.get("evidenceLevel", "unknown"), "closed": closed,
               "recovery": "capture-only; see each original attempt end event" if capture_only else "closed" if closed else "open-or-interrupted; raw evidence preserved",
               "trials": list(trials.values()), "warnings": warnings, "links": index, "captureAttempts": attempts,
               "timelineRows": len(unique_rows), "bytesCopied": used, "videoTimeline": video_timeline}
    (destination / "export.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    (destination / "sha256.json").write_text(json.dumps(hashes, ensure_ascii=False, indent=2), encoding="utf-8")
    columns = ["trial", "prompt", "expectedKind", "expectedId", "outcome", "reason", "samples", "matches", "elapsed", "firstMatchLatency"]
    with (destination / "trials.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, columns, extrasaction="ignore")
        writer.writeheader(); writer.writerows(trials.values())
    with (destination / "capture-trials.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, ["sessionId", "round", "trial", "attempt", "trialKind", "target", "outcome", "elapsed", "rows", "leftValid", "rightValid", "bothValid", "phases"], extrasaction="ignore")
        writer.writeheader(); writer.writerows(attempts)
    text = [f"# 实验 {summary['experimentId']}", "", f"运行证据：{summary['evidenceLevel']}；运行端：{summary['execution']}；传输：{summary['transport']}。",
            f"批次：{summary['batchId']}；恢复状态：{summary['recovery']}。", "",
            f"采集时用途：{summary['recordedDataRole']}；导出时声明：{summary['exportDeclaredDataRole']}；独立性未经校验。参与模板拟合的同一原始片段不可计作独立评估。", "",
            "observed 仅表示预期事件出现；unknown/no-samples 不能证明玩家做错。耗时从提示开始计，不是纯算法延迟。", ""]
    for trial in trials.values():
        text.append(f"- 试次 {trial.get('trial')}: {trial.get('prompt', '')} → **{trial.get('outcome')}**；{trial.get('reason', '')}；首次事件延迟 {trial.get('firstMatchLatency', 'unknown')} 秒")
    for attempt in attempts:
        text.append(f"- 采集 {attempt['sessionId']} / 轮{attempt['round']} / 试次{attempt['trial']} / 尝试{attempt['attempt']}: **{attempt['outcome']}**；{attempt['trialKind']}；仅采集事件，不证明识别通过。")
    text += ["", "游戏时间线（若有）见 raw/timeline.jsonl；原始采集事件见 capture/<sessionId>/events.jsonl；关联与缺失见 export.json；逐文件校验见 sha256.json。", "", "## 缺失与恢复说明", ""]
    text.extend(f"- {w}" for w in warnings)
    (destination / "README.md").write_text("\n".join(text), encoding="utf-8")
    return summary


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    parser.add_argument("--persistent-root", type=Path, help="ADB拉回files目录，用于设备绝对路径重映射")
    parser.add_argument("--allow-root", action="append", type=Path, default=[], help="允许读取的额外PC日志根目录，可重复")
    parser.add_argument("--capture-session", action="append", type=Path, default=[], help="明确关联原生采集session目录，可重复")
    parser.add_argument("--video-anchors", type=Path, help="可选人工视频锚点JSON数组，sessionId/eventLine/videoSeconds/video")
    parser.add_argument("--batch-id", help="仅用于无通用日志的原生采集导入，明确关联本批次")
    parser.add_argument("--data-role", choices=["template-fitting", "evaluation-candidate", "unknown"], help="补充用途声明，不修改原采集元数据或证明独立性")
    args = parser.parse_args()
    anchors = json.loads(args.video_anchors.read_text(encoding="utf-8-sig")) if args.video_anchors else []
    result = export(args.source, args.destination, args.persistent_root, args.allow_root, args.capture_session, video_anchors=anchors, batch_id=args.batch_id, data_role=args.data_role)
    print(json.dumps({k: result[k] for k in ("experimentId", "execution", "recovery", "timelineRows", "bytesCopied", "warnings")}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
