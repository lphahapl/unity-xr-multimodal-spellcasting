"""复核回执到误报候选暴露区间；未复核、旧版、正例和未知均不进入分母。"""
import json
import math


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def require(value, message):
    if not value:
        raise ValueError(message)


def finite(value):
    return type(value) in (int, float) and math.isfinite(value)


def close(a, b):
    return finite(a) and finite(b) and math.isclose(a, b, rel_tol=0, abs_tol=1e-8)


def eligible_intervals(base, mapping, receipt_path, receipt, session_trials, verify_file):
    """只接受显式选定的Index/reviewed回执及其指定批注SHA，返回可用区间而非整目录时长。"""
    if receipt.get("role") != "negative":
        require(not mapping.get("negativeReview"), "正例会话不能附负例复核")
        return [], [], "not-negative-session"
    reference = mapping.get("negativeReview")
    if not reference:
        reason = "legacy-ineligible" if receipt.get("externalPlanVersion") != 2 else "not-reviewed"
        return [], [{"trial": s["trial"], "attempt": s["attempt"], "reason": reason} for s in receipt.get("holdSegments", [])], reason
    require(receipt.get("externalPlanVersion") == 2, "旧版补充口令不能进入新版误报统计")
    reviewed_path = verify_file(base, reference["reviewedPath"], reference["reviewedSha256"])
    note_path = verify_file(base, reference["observationsPath"], reference["observationsSha256"])
    require(reviewed_path.parent == receipt_path.parent.parent / "reviewed", "负例复核必须来自同一Index/reviewed")
    reviewed, notes = read(reviewed_path), read(note_path)
    digest = reference["observationsSha256"]
    sid = receipt["sessionId"]
    require(reviewed_path.name == f"{sid}-{digest}.json", "复核文件名未指定该批注SHA")
    require(reviewed.get("observationFileSha256") == digest, "复核与批注SHA不匹配")
    for field in ("sessionId", "wearer", "role", "externalPlanVersion", "declaredSequence", "depthReference", "sessionSha256", "eventsSha256"):
        require(reviewed.get(field) == receipt.get(field), "复核改变了原收件身份/口令/哈希: " + field)
    require(notes.get("sessionId") == sid and notes.get("wearer") == receipt["wearer"], "批注属于其他session或佩戴者")
    original, annotations, seen, eligible, excluded = {}, {}, set(), [], []
    for segment in receipt.get("holdSegments", []):
        key = (segment["trial"], segment["attempt"])
        require(key not in original, "收件含重复保持窗")
        original[key] = segment
    for note in notes.get("observations", []):
        key = (note["trial"], note["attempt"])
        require(key in original and key not in annotations, "批注trial/attempt不存在或重复")
        annotations[key] = note
    immutable = ("trial", "attempt", "intendedExternalAction", "originalScreenTarget", "raw", "features", "start", "end")
    for segment in reviewed.get("holdSegments", []):
        key = (segment["trial"], segment["attempt"])
        require(key in original and key not in seen, "复核改变/重复了原保持窗key")
        seen.add(key); raw = original[key]; note = annotations.get(key)
        require(all(segment.get(f) == raw.get(f) for f in immutable), "复核改变了原文件或保持区间")
        if note is not None:
            require(segment.get("observation") == note, "复核内嵌批注不等于指定SHA文件中的批注")
        require(type(segment.get("eligibleNegative")) is bool, "eligibleNegative必须为明确布尔值")
        if segment["eligibleNegative"] is not True:
            require(segment.get("eligibleInterval") is None, "排除的片段不能携带可用分母区间")
            excluded.append({"trial": key[0], "attempt": key[1], "reason": segment.get("observationStatus", "unknown")})
            continue
        require(note is not None and note.get("status") == "as-cued" and segment.get("observationStatus") == "as-cued", "正例、未知或未指定批注不可进入分母")
        require(note.get("source") in ("synced-oblique-video", "direct-observer") and str(note.get("reference") or "").strip(), "缺少可见动作依据")
        if key[0] == 3:
            require((note.get("leftAtStart"), note.get("leftAtHold")) == ("front", "back") and note.get("sameHandShape") is True, "准印反摆条件未经确认")
        require(segment.get("observedAction") == segment["intendedExternalAction"], "观察动作与预注册负例不符")
        window = segment.get("eligibleInterval")
        require(isinstance(window, list) and len(window) == 2 and all(finite(t) for t in window), "负例区间必须为两端有限时间")
        require(finite(raw.get("start")) and finite(raw.get("end")) and raw["start"] <= window[0] < window[1] <= raw["end"], "负例区间超出原保持窗")
        require(close(window[0], raw["start"] + note.get("fromHoldSeconds", float("nan"))) and
                close(window[1], raw["start"] + note.get("toHoldSeconds", float("nan"))), "负例区间不等于批注明确指认的区间")
        matching = [t for t in session_trials if (t["trial"], t["attempt"]) == key]
        require(len(matching) == 1, "保持窗不能唯一定位原round/trial/attempt")
        trial = matching[0]
        cues = [e for e in trial["events"] if e.get("action") == "cue" and e.get("phase") == "Hold" and
                e.get("file") == raw["raw"] and e.get("featureFile") == raw["features"] and close(e.get("time"), raw["start"])]
        ends = [e for e in trial["events"] if e.get("action") == "phase-end" and e.get("phase") == "Hold" and
                e.get("file") == raw["raw"] and close(e.get("time"), raw["end"])]
        require(len(cues) == 1 and len(ends) == 1, "保持窗与原始cue/phase-end不一致")
        eligible.append({"sessionId": sid, "round": trial["round"], "trial": key[0], "attempt": key[1],
                         "start": window[0], "end": window[1], "seconds": window[1] - window[0],
                         "bounds": "[start,end)",
                         "raw": raw["raw"], "features": raw["features"], "externalAction": segment["intendedExternalAction"],
                         "observationFileSha256": digest, "reviewedSha256": reference["reviewedSha256"],
                         "sourceCueEventId": cues[0].get("eventId", "unknown")})
    require(seen == set(original), "复核丢失原保持窗，不能默默过滤")
    ordered = sorted(eligible, key=lambda row: row["start"])
    require(all(a["end"] <= b["start"] for a, b in zip(ordered, ordered[1:])), "同一会话有重叠的负例区间，不能重复计分母")
    return eligible, excluded, "reviewed-selected-sha"
