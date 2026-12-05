"""外置匿名佩戴者映射：冻结模板或校验已有导出，不操作App/ADB，不修改原trial key。"""
import argparse
import csv
import hashlib
import json
import math
import shutil
from datetime import datetime, timezone
from pathlib import Path
from negative_review import eligible_intervals

ROOT = Path(__file__).resolve().parents[2]


def sha(path):
    digest = hashlib.sha256()
    with Path(path).open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def read(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def resolve(base, value):
    if not value:
        raise ValueError("缺少文件路径")
    return (base / value).resolve()


def new_output(path):
    path = Path(path).resolve()
    path.relative_to(ROOT)  # 本任务的写入始终限定PICO工程。
    if path.exists():
        raise ValueError("输出已存在，禁止覆盖旧版本或验收证据")
    path.mkdir(parents=True)
    return path


def publication_identity(frozen, folder):
    reference = frozen.get("publication")
    if not reference:
        return {"publicationSha256": "unknown", "profileHashes": {f["seal"]: f["sha256"] for f in frozen["files"] if f["role"] == "template"}}
    path = resolve(folder, reference["path"])
    if sha(path) != reference["sha256"]:
        raise ValueError("模板发布清单SHA不匹配")
    published = read(path); hashes = {}
    for file in frozen["files"]:
        profile = published.get("profiles", {}).get(file["seal"], {})
        expected = profile.get("after", published.get("unchanged", {}).get(file["seal"])) if file["role"] == "template" else profile.get("meta")
        if file["role"] == "template" and not expected or expected and file["sha256"] != expected:
            raise ValueError("冻结模板与指定发布版本不符: " + file["seal"])
        if file["role"] == "template":
            hashes[file["seal"]] = file["sha256"]
    return {"publicationSha256": reference["sha256"], "profileHashes": hashes}


def freeze(destination, templates, publication=None):
    if not templates or len({seal for seal, _ in templates}) != len(templates):
        raise ValueError("每个印提供一次模板路径")
    destination = new_output(destination)
    files = []
    for index, (seal, filename) in enumerate(templates):
        source = Path(filename).resolve()
        if not source.is_file():
            raise ValueError(f"模板不存在: {source}")
        for role, original in [("template", source), ("meta", Path(str(source) + ".meta"))]:
            if not original.exists():
                continue
            target = destination / (f"{index:02}-" + original.name)
            before = sha(original); shutil.copyfile(original, target)
            if before != sha(target) or before != sha(original):
                raise ValueError("冻结时原文件改变，请停止修改后另建新快照；当前目录未形成有效版本")
            files.append({"seal": seal, "role": role, "path": target.name, "sha256": before})
    canonical = sorted((f["seal"], f["role"], f["sha256"]) for f in files)
    version = "templates-" + hashlib.sha256(json.dumps(canonical, ensure_ascii=False).encode()).hexdigest()
    value = {"schema": 1, "id": version, "utc": datetime.now(timezone.utc).isoformat(), "files": files,
             "meaning": "frozen file bytes, not proof of deployed/runtime template; default for offline replay"}
    if publication:
        publication = Path(publication).resolve()
        shutil.copyfile(publication, destination / "publication.json")
        value["publication"] = {"path": "publication.json", "sha256": sha(destination / "publication.json")}
        publication_identity(value, destination)
    (destination / "templates.json").write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding="utf-8")
    return {"templateVersionId": version, "manifestPath": str(destination / "templates.json"), "manifestSha256": sha(destination / "templates.json")}


def derive(receipts, exports, template_path, example=False, data_role="evaluation-candidate", reviewed=(), observations=()):
    """唯一绑人来源是采集方的bind/finish回执；不接收participantId参数。"""
    template_path = Path(template_path).resolve(); frozen = read(template_path)
    value = {"schema": 1, "example": example, "batchId": "PICO-PARTICIPANTS-1128",
             "partitionPolicy": "p01-p02-last-round-and-p03-all-heldout", "bindingAuthority": "wearer_session.py bind/finish",
             "participants": [{"id": p, "status": "not-recorded"} for p in ("P01", "P02", "P03")],
             "templateVersions": [{"templateVersionId": frozen["id"], "manifestPath": str(template_path), "manifestSha256": sha(template_path)}], "sessions": []}
    attached_reviews = set()
    for receipt_path in receipts:
        receipt_path = Path(receipt_path).resolve(); receipt = read(receipt_path); sid = receipt["sessionId"]
        if receipt_path.parent.name != "receipts":
            raise ValueError("--receipt只接原Index/receipts；复核另用--reviewed和--observations指定")
        binding = receipt_path.parent.parent / (sid + ".json")
        matches = []
        for exported_path in exports:
            exported_path = Path(exported_path).resolve()
            if any(x.get("externalSessionId") == sid for x in read(exported_path).get("links", [])):
                matches.append(exported_path)
        if len(matches) != 1:
            raise ValueError(f"{sid} 必须对应唯一导出export.json，当前{len(matches)}份")
        exported_path = matches[0]; hashes = exported_path.parent / "sha256.json"
        value["sessions"].append({"participantId": receipt["wearer"], "sessionId": sid, "receiptPath": str(receipt_path), "receiptSha256": sha(receipt_path),
                                  "bindingPath": str(binding), "bindingSha256": sha(binding), "templateVersionId": frozen["id"],
                                  "templateUse": "fitting-source" if data_role == "template-fitting" else "offline-replay", "dataRole": data_role,
                                  "exportPath": str(exported_path), "exportSha256": sha(exported_path), "sha256IndexPath": str(hashes),
                                  "sha256IndexSha256": sha(hashes), "videos": []})
        selected = [Path(p).resolve() for p in reviewed if read(p).get("sessionId") == sid]
        if len(selected) > 1:
            raise ValueError("同一session只能显式选择一份批注SHA复核，不自动取最新或叠加版本")
        if selected:
            review_path = selected[0]; review = read(review_path)
            notes = [Path(p).resolve() for p in observations if sha(p) == review.get("observationFileSha256")]
            if len(notes) != 1:
                raise ValueError("必须提供reviewed指定SHA的唯一批注原件")
            value["sessions"][-1]["negativeReview"] = {"reviewedPath": str(review_path), "reviewedSha256": sha(review_path),
                                                       "observationsPath": str(notes[0]), "observationsSha256": sha(notes[0])}
            attached_reviews.add(review_path)
        for person in value["participants"]:
            if person["id"] == receipt["wearer"]:
                person["status"] = "recorded"
    if attached_reviews != {Path(p).resolve() for p in reviewed}:
        raise ValueError("有复核回执未对应本次session，不允许悄悄忽略")
    return value


def validate(manifest_path):
    path = Path(manifest_path).resolve(); base = path.parent
    manifest = read(path)
    errors, pending, trials, incomplete = [], [], [], []
    participants, versions, identities, owners, raw_owners = {}, {}, {}, {}, {}
    denominator_groups = []
    def require(value, message):
        if not value:
            raise ValueError(message)
    def verify_file(base_path, relative, digest):
        file = resolve(base_path, relative)
        require(file.is_file() and isinstance(digest, str) and sha(file) == digest, f"文件缺失或SHA-256不匹配: {file}")
        return file
    try:
        require(manifest.get("schema") == 1, "清单schema必须为1")
        for person in manifest.get("participants", []):
            pid = person.get("id")
            require(pid in ("P01", "P02", "P03") and pid not in participants, "匿名编号必须为互不重复的P01/P02/P03")
            require(person.get("status") in ("not-recorded", "recorded"), "佩戴者状态必须为not-recorded或recorded")
            participants[pid] = person
        require(set(participants) == {"P01", "P02", "P03"}, "本批需保留三位匿名编号")
        for version in manifest.get("templateVersions", []):
            key = version["templateVersionId"]
            require(key not in versions, "模板版本重复")
            frozen_path = verify_file(base, version["manifestPath"], version["manifestSha256"])
            frozen = read(frozen_path)
            require(frozen.get("id") == key and frozen.get("files"), "模板版本标识不符或无模板文件")
            for file in frozen["files"]:
                verify_file(frozen_path.parent, file["path"], file["sha256"])
            versions[key] = frozen
            identities[key] = publication_identity(frozen, frozen_path.parent)
        for mapping in manifest.get("sessions", []):
            pid, sid = mapping["participantId"], mapping["sessionId"]
            require(pid in participants and participants[pid]["status"] == "recorded", "有session的佩戴者必须声明recorded")
            receipt_path = verify_file(base, mapping["receiptPath"], mapping["receiptSha256"])
            require(receipt_path.parent.name == "receipts", "原收件必须来自Index/receipts；不把reviewed当原收件")
            receipt = read(receipt_path)
            binding_path = verify_file(base, mapping["bindingPath"], mapping["bindingSha256"])
            binding = read(binding_path)
            require(receipt_path.parent.parent == binding_path.parent, "bind与finish必须来自同一Index")
            require((receipt.get("wearer"), receipt.get("sessionId"), receipt.get("role")) ==
                    (binding.get("wearer"), binding.get("sessionId"), binding.get("role")) and
                    receipt.get("wearer") == pid and receipt.get("sessionId") == sid, "对应关系与唯一bind/finish回执冲突")
            if receipt.get("role") == "negative":
                require(all(receipt.get(k) == binding.get(k) for k in ("externalPlanVersion", "declaredSequence", "depthReference")), "负例原口令版本与现场bind不符")
            require(sid and sid not in owners, "同一原session不可重复登记或分配给不同佩戴者")
            owners[sid] = pid
            version = mapping["templateVersionId"]
            require(version in versions, "session引用未冻结的模板版本")
            require(mapping.get("templateUse") in ("offline-replay", "fitting-source", "runtime-declared"), "必须区分离线评估、拟合来源、运行时声明")
            role = mapping.get("dataRole")
            require(role in ("template-fitting", "evaluation-candidate", "development", "unknown"), "缺少数据用途")
            require((role == "template-fitting") == (mapping["templateUse"] == "fitting-source"), "拟合来源与独立评估用途不能混用")
            exported_path = verify_file(base, mapping["exportPath"], mapping["exportSha256"])
            exported = read(exported_path)
            hash_path = verify_file(base, mapping["sha256IndexPath"], mapping["sha256IndexSha256"])
            require(hash_path.parent == exported_path.parent, "哈希清单与导出必须来自同一目录")
            for entry in read(hash_path):
                verify_file(exported_path.parent, entry["exported"], entry["sha256"])
                if entry["exported"].startswith("capture/" + sid + "/hands-") and entry["exported"].endswith(".jsonl"):
                    previous = raw_owners.get(entry["sha256"])
                    require(not previous or previous[0] == pid, "同一原始骨骼文件被映射给不同佩戴者，即使session被改名也不可接受")
                    require(not previous or {previous[1], role} != {"template-fitting", "evaluation-candidate"}, "同一原始文件同时参与拟合与独立评估")
                    raw_owners[entry["sha256"]] = (pid, role)
            verify_file(exported_path.parent, "capture/" + sid + "/session.json", receipt.get("sessionSha256"))
            verify_file(exported_path.parent, "capture/" + sid + "/events.jsonl", receipt.get("eventsSha256"))
            capture_session = read(exported_path.parent / "capture" / sid / "session.json")
            capture_identity = {k: capture_session.get(k, "unknown") for k in ("package", "appVersion", "build", "platform", "device", "protocolVersion")}
            capture_identity["apkSha256"] = "unknown; capture session is not an installed-APK hash receipt"
            collection_role = receipt.get("role")
            require(collection_role in ("five", "negative"), "未知采集角色，不能套用正例或反例统计")
            if collection_role == "five" and not receipt.get("all45Closed") or collection_role == "negative" and receipt.get("missingOrIncomplete"):
                incomplete.append(sid)
            recorded_roles = {exported.get("recordedDataRole"), exported.get("exportDeclaredDataRole")}
            require(not ("template-fitting" in recorded_roles and role == "evaluation-candidate"), "已有拟合标记的片段不能改作独立评估")
            links = [x for x in exported.get("links", []) if x.get("externalSessionId") == sid]
            require(len(links) == 1, "导出必须唯一关联原sessionId")
            declared = links[0].get("declaredTrials", [])
            rounds = [t["round"] for t in declared if isinstance(t, dict) and isinstance(t.get("round"), int)] if isinstance(declared, list) else []
            require(not exported.get("warnings"), "导出含缺失/恢复警告，先处理原始完整性问题")
            session_trials = [x for x in exported.get("captureAttempts", []) if x.get("sessionId") == sid]
            require(session_trials, "没有该session的原始尝试")
            negative_intervals, negative_exclusions, negative_state = eligible_intervals(base, mapping, receipt_path, receipt, session_trials, verify_file)
            if collection_role == "negative":
                denominator_groups.append({"participantId": pid, "sessionId": sid, "templateVersionId": version, "dataRole": role,
                    "templateUse": mapping["templateUse"], "example": bool(manifest.get("example")), "reviewState": negative_state,
                    "intervals": negative_intervals, "excluded": negative_exclusions, "seconds": sum(i["seconds"] for i in negative_intervals),
                    "attempts": len({(i["round"], i["trial"], i["attempt"]) for i in negative_intervals}), "falsePositiveRate": None})
            anchors = []
            for video in mapping.get("videos", []):
                verify_file(base, video["path"], video["sha256"])
                anchor_path = verify_file(base, video["anchorsPath"], video["anchorsSha256"])
                events = {e["eventId"]: (t, e) for t in session_trials for e in t["events"] if "eventId" in e}
                for anchor in read(anchor_path):
                    require(anchor.get("sessionId") == sid, "录像锚点串入其他session")
                    event_id = f"{sid}:events:{anchor['eventLine']}"
                    require(event_id in events and isinstance(anchor.get("videoSeconds"), (float, int)) and math.isfinite(anchor["videoSeconds"]) and anchor["videoSeconds"] >= 0, "录像事件行或秒数无效")
                    trial, event = events[event_id]
                    anchors.append({"video": video["path"], "eventId": event_id, "round": trial["round"], "trial": trial["trial"],
                                    "attempt": trial["attempt"], "videoSeconds": anchor["videoSeconds"], "phase": event.get("phase", "unknown")})
            for trial in session_trials:
                key = (sid, trial["round"], trial["trial"], trial["attempt"])
                matched_anchors = [a for a in anchors if (a["round"], a["trial"], a["attempt"]) == key[1:]]
                negative_for_trial = [i for i in negative_intervals if (i["round"], i["trial"], i["attempt"]) == key[1:]]
                partition = role if role in ("template-fitting", "development") else "unknown"
                if collection_role == "negative":
                    partition = "negative-analysis"
                elif role == "evaluation-candidate" and manifest.get("partitionPolicy") == "p01-p02-last-round-and-p03-all-heldout":
                    partition = "sealed-holdout" if trial["round"] in receipt.get("sealedRounds", []) else "development" if rounds else "unknown"
                trials.append({"participantId": pid, "sessionId": key[0], "round": key[1], "trial": key[2], "attempt": key[3],
                               "target": trial.get("target", "unknown"), "trialKind": trial.get("trialKind", "unknown"),
                               "templateVersionId": version, "templateUse": mapping["templateUse"], "dataRole": role,
                               "templateIdentity": identities[version], "captureIdentity": capture_identity,
                               "negativeReviewStatus": negative_state, "negativeEligibleIntervals": negative_for_trial,
                               "negativeEligibleSeconds": sum(i["seconds"] for i in negative_for_trial),
                               "sourceSplit": list(dict.fromkeys(e["split"] for e in trial["events"] if e.get("split"))), "evaluationPartition": partition,
                               "collectionRole": collection_role, "externalActionSegments": [s for s in receipt.get("holdSegments", []) if (s.get("trial"), s.get("attempt")) == (key[2], key[3])],
                               "captureOutcome": trial["outcome"], "videos": matched_anchors,
                               "videoStatus": "cue-linked" if matched_anchors else "no-anchor-for-this-attempt" if mapping.get("videos") else "not-provided",
                               "independence": "unverified", "wearerAttribution": "operator-declared"})
        for pid in participants:
            count = sum(1 for owner in owners.values() if owner == pid)
            if not count:
                require(participants[pid]["status"] == "not-recorded", f"{pid}声明recorded但没有session")
                pending.append(pid)
    except (KeyError, OSError, ValueError, TypeError) as exc:
        errors.append(str(exc))
    if errors:
        for trial in trials:
            trial.update(negativeEligibleIntervals=[], negativeEligibleSeconds=None, negativeReviewStatus="invalid-report")
    return {"schema": 1, "manifestSha256": sha(path), "example": bool(manifest.get("example", False)), "batchId": manifest.get("batchId", "unknown"),
            "status": "invalid" if errors else "example-only" if manifest.get("example") else "pending" if pending or incomplete else "mapping-files-verified-not-human-performance",
            "errors": errors, "unrecordedParticipants": pending, "incompleteSessions": incomplete, "trials": trials,
            "negativeDenominators": denominator_groups if not errors else [],
            "negativeDenominatorsUsable": not errors and not manifest.get("example", False) and any(g["intervals"] for g in denominator_groups),
            "negativeDenominatorRule": "Only selected Index/reviewed SHA, matching observation bytes, eligibleNegative=true and eligibleInterval; no whole-folder denominators; no rate computed",
            "meaning": "checks file identity and operator mapping; not proof of wearer identity, recognition accuracy, or independent evaluation"}


def main():
    parser = argparse.ArgumentParser(description=__doc__); subs = parser.add_subparsers(dest="command", required=True)
    frozen = subs.add_parser("freeze"); frozen.add_argument("destination", type=Path)
    frozen.add_argument("--template", nargs=2, action="append", metavar=("印名", "文件路径"), required=True)
    frozen.add_argument("--publication", type=Path, help="可选正式模板发布清单；必须与所冻结文件哈希一致")
    check = subs.add_parser("validate"); check.add_argument("manifest", type=Path); check.add_argument("destination", type=Path)
    check.add_argument("--require-collected", action="store_true")
    derived = subs.add_parser("derive"); derived.add_argument("destination", type=Path)
    derived.add_argument("--receipt", action="append", type=Path, required=True)
    derived.add_argument("--export", dest="exports", action="append", type=Path, required=True)
    derived.add_argument("--templates", type=Path, required=True); derived.add_argument("--example", action="store_true")
    derived.add_argument("--reviewed", action="append", type=Path, default=[])
    derived.add_argument("--observations", action="append", type=Path, default=[])
    derived.add_argument("--data-role", choices=["template-fitting", "evaluation-candidate", "development", "unknown"], default="evaluation-candidate")
    args = parser.parse_args()
    if args.command == "freeze":
        print(json.dumps(freeze(args.destination, args.template, args.publication), ensure_ascii=False, indent=2)); return
    if args.command == "derive":
        value = derive(args.receipt, args.exports, args.templates, args.example, args.data_role, args.reviewed, args.observations)
        destination = new_output(args.destination); target = destination / "participants.json"
        target.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding="utf-8")
        result = validate(target)
        (destination / "derive-check.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
        print(json.dumps({"manifest": str(target), "status": result["status"], "errors": result["errors"]}, ensure_ascii=False, indent=2))
        raise SystemExit(1 if result["errors"] else 0)
    result = validate(args.manifest); output = new_output(args.destination)
    (output / "mapping-report.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    columns = ["participantId", "sessionId", "round", "trial", "attempt", "target", "trialKind", "templateVersionId", "templateUse", "dataRole", "sourceSplit", "evaluationPartition", "collectionRole", "captureOutcome", "videoStatus", "negativeReviewStatus", "negativeEligibleSeconds"]
    with (output / "participant-trials.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, columns, extrasaction="ignore"); writer.writeheader(); writer.writerows(result["trials"])
    with (output / "negative-eligible-intervals.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        fields = ["participantId", "sessionId", "round", "trial", "attempt", "templateVersionId", "dataRole", "example", "start", "end", "seconds",
                  "bounds", "raw", "features", "externalAction", "observationFileSha256", "reviewedSha256", "sourceCueEventId"]
        writer = csv.DictWriter(stream, fields, extrasaction="ignore"); writer.writeheader()
        for group in result["negativeDenominators"]:
            for interval in group["intervals"]:
                writer.writerow(dict(group, **interval))
    shutil.copyfile(args.manifest, output / "mapping-input.json")
    print(json.dumps({k: result[k] for k in ("status", "errors", "unrecordedParticipants")}, ensure_ascii=False, indent=2))
    raise SystemExit(1 if result["errors"] else 2 if args.require_collected and result["status"] != "mapping-files-verified-not-human-performance" else 0)


if __name__ == "__main__":
    main()
