#!/usr/bin/env python3
"""Bidirectional 3-way Google Drive sync + cloud lease lock for NarutoVR-PICO.

Designed for workflows where:
  - One local PC edits D:\\UnityProjects\\NarutoVR-PICO (Unity/IDE), and
  - Other online devices (Google Drive web / mobile / other PCs) may edit, add,
    or delete files directly in Google Drive without running local sync scripts.

Uses real G:\\我的云端硬盘\\NarutoVR-PICO file tree (16-thread scan, ~2s warm)
as authoritative cloud state + per-PC baseline + .sync_meta/lock.json guard,
with zero C-drive footprint.
"""

from __future__ import annotations

import argparse
import concurrent.futures
import datetime
import getpass
import json
import os
import pathlib
import shutil
import socket
import sys
import tempfile
import threading
import time
import uuid

DEFAULT_LOCAL = r"D:\UnityProjects\NarutoVR-PICO"
DEFAULT_CLOUD = r"G:\我的云端硬盘\NarutoVR-PICO"
DEFAULT_LOG = r"D:\Tools\Logs\NarutoVR-PICO-GDriveSync.log"

EXCLUDED_DIRS = {
    "library",
    "temp",
    ".utmp",
    "obj",
    ".build-cache",
    "logs",
    "profilercaptures",
    ".git",
    ".vs",
    ".idea",
    ".sync_meta",
    "__pycache__",
}
EXCLUDED_DIR_SUFFIX = "_burstdebuginformation_donotship"
EXCLUDED_FILE_NAMES = {".git", "desktop.ini", "thumbs.db"}
EXCLUDED_FILE_EXTS = {
    ".tmp",
    ".lock",
    ".pyc",
    ".pyo",
    ".gdoc",
    ".gsheet",
    ".gslides",
    ".gdraw",
    ".gform",
    ".gsite",
    ".gmap",
}

EXIT_OK = 0
EXIT_LOCK_HELD_BY_OTHER = 10
EXIT_LOCK_LOST = 11
EXIT_MOUNT_MISSING = 12

MTIME_CLOUD_TOLERANCE = 2.5
MTIME_LOCAL_TOLERANCE = 0.002


def default_baseline_path() -> str:
    base = os.environ.get("LOCALAPPDATA") or os.path.expanduser("~")
    return os.path.join(base, "NarutoVR-PICO-Sync", "baseline.json")


def now_iso() -> str:
    return datetime.datetime.now().astimezone().isoformat(timespec="seconds")


def now_stamp() -> str:
    return datetime.datetime.now().strftime("%Y%m%d_%H%M%S")


def is_excluded_dir_name(name: str) -> bool:
    low = name.lower()
    return low in EXCLUDED_DIRS or low.endswith(EXCLUDED_DIR_SUFFIX)


def is_excluded_file_name(name: str) -> bool:
    low = name.lower()
    if low in EXCLUDED_FILE_NAMES:
        return True
    if low.startswith("~"):
        return True
    if ".conflict_" in low:
        return True
    _, ext = os.path.splitext(low)
    return ext in EXCLUDED_FILE_EXTS


def is_excluded_rel(rel_posix: str) -> bool:
    if not rel_posix:
        return True
    parts = rel_posix.split("/")
    for seg in parts[:-1]:
        if is_excluded_dir_name(seg):
            return True
    last = parts[-1]
    if is_excluded_dir_name(last) or is_excluded_file_name(last):
        return True
    return False


def to_posix_rel(full_path: str, root: pathlib.Path) -> str | None:
    try:
        rel = pathlib.Path(full_path).resolve().relative_to(root.resolve())
    except ValueError:
        try:
            norm_root = str(root).rstrip("\\/") + os.sep
            norm_full = os.path.abspath(full_path)
            if not norm_full.lower().startswith(norm_root.lower()):
                return None
            rel = pathlib.Path(norm_full[len(norm_root) :])
        except Exception:
            return None
    return rel.as_posix()


def write_log(log_path: str | None, msg: str) -> None:
    if not log_path:
        return
    p = pathlib.Path(log_path)
    p.parent.mkdir(parents=True, exist_ok=True)
    line = f"[{now_iso()}] {msg}\n"
    for _ in range(5):
        try:
            with open(p, "a", encoding="utf-8") as f:
                f.write(line)
            return
        except PermissionError:
            time.sleep(0.1)


def read_json(path: pathlib.Path, default: dict) -> dict:
    if not path.exists():
        return dict(default)
    last_err: Exception | None = None
    for _ in range(5):
        try:
            text = path.read_text(encoding="utf-8")
            if not text.strip():
                return dict(default)
            return json.loads(text)
        except (PermissionError, json.JSONDecodeError, OSError) as exc:
            last_err = exc
            time.sleep(0.25)
    raise RuntimeError(f"Failed to read JSON {path}: {last_err}")


def write_json_atomic(path: pathlib.Path, data: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    payload = json.dumps(data, ensure_ascii=False, separators=(",", ":"))
    tmp = path.parent / f".{path.name}.{os.getpid()}.{uuid.uuid4().hex[:6]}.tmp"
    try:
        tmp.write_text(payload, encoding="utf-8")
        for _ in range(5):
            try:
                os.replace(tmp, path)
                return
            except PermissionError:
                time.sleep(0.3)
        path.write_text(payload, encoding="utf-8")
    finally:
        if tmp.exists():
            try:
                tmp.unlink()
            except OSError:
                pass


def stat_file_meta(path: pathlib.Path) -> dict | None:
    if not path.exists() or not path.is_file():
        return None
    st = path.stat()
    return {
        "size": int(st.st_size),
        "mtime": round(float(st.st_mtime), 6),
    }


def scan_tree(root: pathlib.Path) -> dict[str, dict]:
    """Parallel recursive scandir returning {rel_posix: {size, mtime}}."""
    result: dict[str, dict] = {}
    root_str = str(root)

    def scan_one(item: tuple[str, str]) -> tuple[list[tuple[str, str]], list[tuple[str, dict]]]:
        cur_dir, prefix = item
        sub_dirs: list[tuple[str, str]] = []
        files: list[tuple[str, dict]] = []
        try:
            with os.scandir(cur_dir) as it:
                for entry in it:
                    name = entry.name
                    rel = f"{prefix}/{name}" if prefix else name
                    if entry.is_dir(follow_symlinks=False):
                        if not is_excluded_dir_name(name):
                            sub_dirs.append((entry.path, rel))
                    elif entry.is_file(follow_symlinks=False):
                        if not is_excluded_file_name(name):
                            st = entry.stat(follow_symlinks=False)
                            files.append(
                                (
                                    rel,
                                    {
                                        "size": int(st.st_size),
                                        "mtime": round(float(st.st_mtime), 6),
                                    },
                                )
                            )
        except FileNotFoundError:
            pass
        return sub_dirs, files

    with concurrent.futures.ThreadPoolExecutor(max_workers=16) as pool:
        queue: list[tuple[str, str]] = [(root_str, "")]
        while queue:
            futs = [pool.submit(scan_one, item) for item in queue]
            queue = []
            for fut in futs:
                sub_dirs, files = fut.result()
                queue.extend(sub_dirs)
                for rel, meta in files:
                    result[rel] = meta
    return result


def copy_with_retry(src: pathlib.Path, dst: pathlib.Path) -> dict:
    dst.parent.mkdir(parents=True, exist_ok=True)
    last_err: Exception | None = None
    for _ in range(5):
        try:
            shutil.copy2(src, dst)
            st = dst.stat()
            return {"size": int(st.st_size), "mtime": round(float(st.st_mtime), 6)}
        except (PermissionError, OSError) as exc:
            last_err = exc
            time.sleep(0.35)
    raise RuntimeError(f"Failed copying {src} -> {dst}: {last_err}")


def remove_file_and_prune(target: pathlib.Path, stop_root: pathlib.Path) -> bool:
    if not target.exists():
        return False
    for _ in range(5):
        try:
            if target.is_dir():
                shutil.rmtree(target)
            else:
                target.unlink()
            break
        except (PermissionError, OSError):
            time.sleep(0.3)
    else:
        raise RuntimeError(f"Failed deleting {target}")

    cur = target.parent
    stop_res = stop_root.resolve()
    while cur.resolve() != stop_res:
        try:
            if any(cur.iterdir()):
                break
            cur.rmdir()
            cur = cur.parent
        except OSError:
            break
    return True


def make_conflict_path(local_file: pathlib.Path, machine: str) -> pathlib.Path:
    stem = local_file.stem
    suffix = local_file.suffix
    safe_machine = "".join(c if c.isalnum() or c in "-_" else "_" for c in machine)
    candidate = local_file.with_name(f"{stem}.conflict_{safe_machine}_{now_stamp()}{suffix}")
    idx = 1
    while candidate.exists():
        candidate = local_file.with_name(f"{stem}.conflict_{safe_machine}_{now_stamp()}_{idx}{suffix}")
        idx += 1
    return candidate


def sig_local_same(cur: dict, base: dict) -> bool:
    return (
        cur["size"] == base["size"]
        and abs(float(cur["mtime"]) - float(base["mtime"])) <= MTIME_LOCAL_TOLERANCE
    )


def sig_cloud_stat_same_as_base(cloud_stat: dict, base: dict) -> bool:
    return (
        cloud_stat["size"] == base["size"]
        and abs(float(cloud_stat["mtime"]) - float(base.get("cloud_mtime", -1))) <= MTIME_CLOUD_TOLERANCE
    )


def sig_local_matches_cloud(local_stat: dict, cloud_stat: dict) -> bool:
    return (
        local_stat["size"] == cloud_stat["size"]
        and abs(float(local_stat["mtime"]) - float(cloud_stat["mtime"])) <= MTIME_CLOUD_TOLERANCE
    )


def build_base_entry(local_stat: dict, cloud_stat: dict, rev: int = 0) -> dict:
    return {
        "size": int(local_stat["size"]),
        "mtime": round(float(local_stat["mtime"]), 6),
        "cloud_mtime": round(float(cloud_stat["mtime"]), 6),
        "cloud_rev": int(rev),
    }


def meta_paths(cloud_root: pathlib.Path) -> tuple[pathlib.Path, pathlib.Path, pathlib.Path]:
    meta_dir = cloud_root / ".sync_meta"
    return meta_dir, meta_dir / "manifest.json", meta_dir / "lock.json"


def check_cloud_mount(cloud_root: pathlib.Path, log_path: str | None) -> None:
    parent = cloud_root.parent
    if not parent.exists():
        msg = f"云盘虚拟盘未就绪：{parent} 不存在，请先确认 Google Drive 桌面端已登录并挂载 G 盘。"
        write_log(log_path, f"ERROR mount_missing: {parent}")
        print(msg, file=sys.stderr)
        sys.exit(EXIT_MOUNT_MISSING)


def print_lock_conflict(lock: dict, action_name: str) -> None:
    print(f"\n[拦截] 当前云端工程已被另一台电脑锁定，已阻止 {action_name} 以防互相覆盖！", file=sys.stderr)
    print(f"  持锁电脑: {lock.get('machine', '未知')} (用户: {lock.get('user', '未知')})", file=sys.stderr)
    print(f"  加锁时间: {lock.get('acquiredAt', '未知')}", file=sys.stderr)
    print(f"  最近心跳: {lock.get('heartbeatAt', '未知')}", file=sys.stderr)
    print("  建议做法: 先在持锁电脑运行「收工_推送并解锁.cmd」；若那台电脑已离线/忘解锁，可用 --force 强制接管锁。\n", file=sys.stderr)


def ensure_my_lock(lock_path: pathlib.Path, machine: str, log_path: str | None, op: str) -> dict:
    lock = read_json(lock_path, {"state": "released"})
    if lock.get("state") != "locked" or lock.get("machine") != machine:
        write_log(
            log_path,
            f"ERROR lock_lost during {op}: expected={machine}, actual_state={lock.get('state')}, actual_machine={lock.get('machine')}",
        )
        print(
            f"[中止] 本机（{machine}）已失去云端锁（当前锁状态：{lock.get('state')}，持锁者：{lock.get('machine') or '无'}），"
            "拒绝写入云端以防覆盖其他电脑修改！",
            file=sys.stderr,
        )
        sys.exit(EXIT_LOCK_LOST)
    return lock


def sync_three_way(
    local_root: pathlib.Path,
    cloud_root: pathlib.Path,
    baseline_path: pathlib.Path,
    machine: str,
    log_path: str | None,
    op_name: str,
) -> dict:
    """True 3-way sync comparing real local tree + real G: cloud tree + local baseline."""
    _, manifest_path, _ = meta_paths(cloud_root)
    manifest = read_json(manifest_path, {"schema": 1, "revision": 0, "files": {}})
    base_data = read_json(baseline_path, {"schema": 1, "revision": 0, "files": {}})
    base_files: dict[str, dict] = dict(base_data.get("files", {}))

    local_files = scan_tree(local_root)
    cloud_files = scan_tree(cloud_root)

    cur_rev = int(manifest.get("revision", 0))
    next_rev = cur_rev + 1
    pulled = 0
    pushed = 0
    del_local = 0
    del_cloud = 0
    conflicts: list[tuple[str, str]] = []
    new_base: dict[str, dict] = {}
    cloud_mutated = False

    all_rels = sorted(set(local_files.keys()) | set(cloud_files.keys()) | set(base_files.keys()))

    for rel in all_rels:
        l = local_files.get(rel)
        c = cloud_files.get(rel)
        b = base_files.get(rel)

        l_changed = (
            (l is not None and b is None)
            or (l is None and b is not None)
            or (l is not None and b is not None and not sig_local_same(l, b))
        )
        c_changed = (
            (c is not None and b is None)
            or (c is None and b is not None)
            or (c is not None and b is not None and not sig_cloud_stat_same_as_base(c, b))
        )

        # Case 1: Untouched on both sides
        if not l_changed and not c_changed:
            if l is not None and c is not None:
                new_base[rel] = b
            continue

        # Case 2: Only cloud changed (e.g. edited/added/deleted directly on Google Drive web/mobile)
        if not l_changed and c_changed:
            if c is None:
                if remove_file_and_prune(local_root / rel, local_root):
                    del_local += 1
            else:
                pulled_stat = copy_with_retry(cloud_root / rel, local_root / rel)
                pulled += 1
                new_base[rel] = build_base_entry(pulled_stat, c, cur_rev)
            continue

        # Case 3: Only local changed
        if l_changed and not c_changed:
            cloud_mutated = True
            if l is None:
                if remove_file_and_prune(cloud_root / rel, cloud_root):
                    del_cloud += 1
            else:
                c_stat = copy_with_retry(local_root / rel, cloud_root / rel)
                cloud_files[rel] = c_stat
                pushed += 1
                new_base[rel] = build_base_entry(l, c_stat, next_rev)
            continue

        # Case 4: Both changed (or brand-new PC without baseline)
        if l is None and c is None:
            continue
        if l is not None and c is not None:
            if sig_local_matches_cloud(l, c):
                new_base[rel] = build_base_entry(l, c, cur_rev)
                continue
            local_file = local_root / rel
            conflict_copy = make_conflict_path(local_file, machine)
            shutil.copy2(local_file, conflict_copy)
            pulled_stat = copy_with_retry(cloud_root / rel, local_file)
            pulled += 1
            conflicts.append((rel, conflict_copy.name))
            new_base[rel] = build_base_entry(pulled_stat, c, cur_rev)
        elif l is not None and c is None:
            # Cloud deleted while local modified -> preserve & push local version so work isn't lost
            cloud_mutated = True
            c_stat = copy_with_retry(local_root / rel, cloud_root / rel)
            cloud_files[rel] = c_stat
            pushed += 1
            new_base[rel] = build_base_entry(l, c_stat, next_rev)
        elif l is None and c is not None:
            # Local deleted while cloud modified -> restore cloud version
            pulled_stat = copy_with_retry(cloud_root / rel, local_root / rel)
            pulled += 1
            new_base[rel] = build_base_entry(pulled_stat, c, cur_rev)

    effective_rev = next_rev if (cloud_mutated or pulled or del_local) else cur_rev
    if cloud_mutated or not manifest_path.exists():
        snapshot_files = {
            rel: {"size": new_base[rel]["size"], "mtime": new_base[rel]["cloud_mtime"], "rev": effective_rev}
            for rel in sorted(new_base.keys())
        }
        manifest = {
            "schema": 1,
            "revision": effective_rev,
            "updatedAt": now_iso(),
            "updatedBy": machine,
            "files": snapshot_files,
        }
        write_json_atomic(manifest_path, manifest)

    write_json_atomic(baseline_path, {"schema": 1, "revision": effective_rev, "machine": machine, "files": new_base})

    summary = (
        f"{op_name} machine={machine} rev={effective_rev} pulled={pulled} pushed={pushed} "
        f"del_local={del_local} del_cloud={del_cloud} conflicts={len(conflicts)}"
    )
    write_log(log_path, summary)
    for rel, cname in conflicts:
        write_log(log_path, f"CONFLICT preserved={cname} for={rel}")

    return {
        "rev": effective_rev,
        "pulled": pulled,
        "pushed": pushed,
        "del_local": del_local,
        "del_cloud": del_cloud,
        "conflicts": conflicts,
        "total": len(new_base),
    }


def cmd_init_manifest(args: argparse.Namespace) -> int:
    local_root = pathlib.Path(args.local)
    cloud_root = pathlib.Path(args.cloud)
    baseline_path = pathlib.Path(args.baseline)
    check_cloud_mount(cloud_root, args.log)
    cloud_root.mkdir(parents=True, exist_ok=True)
    meta_dir, manifest_path, lock_path = meta_paths(cloud_root)
    meta_dir.mkdir(parents=True, exist_ok=True)

    print("正在扫描本地工程与云端目录以初始化双向同步清单...")
    local_files = scan_tree(local_root)
    cloud_files = scan_tree(cloud_root)

    copied_to_cloud = 0
    removed_extra_cloud = 0
    rev = 1
    counter_lock = threading.Lock()

    def ensure_cloud_file(rel: str) -> tuple[str, dict]:
        nonlocal copied_to_cloud
        lmeta = local_files[rel]
        cmeta = cloud_files.get(rel)
        if cmeta and cmeta["size"] == lmeta["size"] and abs(cmeta["mtime"] - lmeta["mtime"]) <= MTIME_CLOUD_TOLERANCE:
            return rel, {"size": cmeta["size"], "mtime": cmeta["mtime"], "rev": rev}
        cst = copy_with_retry(local_root / rel, cloud_root / rel)
        with counter_lock:
            copied_to_cloud += 1
            if copied_to_cloud % 20 == 0 or cst["size"] > 5 * 1024 * 1024:
                print(f"  补传云端 ({copied_to_cloud}): {rel}", flush=True)
        return rel, {"size": cst["size"], "mtime": cst["mtime"], "rev": rev}

    manifest_files: dict[str, dict] = {}
    with concurrent.futures.ThreadPoolExecutor(max_workers=1) as pool:
        for rel, entry in pool.map(ensure_cloud_file, sorted(local_files.keys())):
            manifest_files[rel] = entry

    extra_cloud = [rel for rel in cloud_files if rel not in local_files]
    for rel in extra_cloud:
        if remove_file_and_prune(cloud_root / rel, cloud_root):
            removed_extra_cloud += 1

    baseline_files = {
        rel: build_base_entry(local_files[rel], manifest_files[rel], rev)
        for rel in manifest_files
    }

    manifest = {
        "schema": 1,
        "revision": rev,
        "updatedAt": now_iso(),
        "updatedBy": args.machine,
        "files": manifest_files,
    }
    lock = {
        "state": "released",
        "machine": "",
        "user": "",
        "lastMachine": args.machine,
        "releasedAt": now_iso(),
    }

    write_json_atomic(manifest_path, manifest)
    write_json_atomic(lock_path, lock)
    write_json_atomic(baseline_path, {"schema": 1, "revision": rev, "machine": args.machine, "files": baseline_files})

    msg = f"init-manifest complete: files={len(manifest_files)} pushed={copied_to_cloud} pruned_cloud={removed_extra_cloud} rev={rev}"
    write_log(args.log, msg)
    print(f"初始化完成：共 {len(manifest_files)} 个托管文件（补传云端 {copied_to_cloud}，清理多余 {removed_extra_cloud}），云端锁当前为空闲（released）。")
    return EXIT_OK


def print_sync_stats(res: dict, header: str) -> None:
    print(header)
    print(
        f"  拉取云端更新: {res['pulled']} | 推送本地改动: {res['pushed']} | "
        f"同步云端删除: {res['del_local']} | 清理云端过期: {res['del_cloud']} | 冲突留档: {len(res['conflicts'])}"
    )
    if res["conflicts"]:
        print("\n[注意] 以下文件双方均有修改，已拉取云端版本并将你的本地版本另存为冲突副本：")
        for rel, cname in res["conflicts"][:20]:
            print(f"  - {rel} -> {cname}")


def cmd_start(args: argparse.Namespace) -> int:
    local_root = pathlib.Path(args.local)
    cloud_root = pathlib.Path(args.cloud)
    baseline_path = pathlib.Path(args.baseline)
    check_cloud_mount(cloud_root, args.log)
    local_root.mkdir(parents=True, exist_ok=True)
    meta_dir, _, lock_path = meta_paths(cloud_root)
    if not meta_dir.exists():
        print("云端尚无同步元数据（.sync_meta），请先在主开发机执行 init-manifest。", file=sys.stderr)
        return EXIT_MOUNT_MISSING

    lock = read_json(lock_path, {"state": "released"})
    if lock.get("state") == "locked" and lock.get("machine") != args.machine and not args.force:
        print_lock_conflict(lock, "开工拉取与加锁")
        write_log(args.log, f"start BLOCKED by lock holder={lock.get('machine')} requester={args.machine}")
        return EXIT_LOCK_HELD_BY_OTHER

    if lock.get("state") == "locked" and lock.get("machine") != args.machine and args.force:
        write_log(args.log, f"start FORCE takeover from holder={lock.get('machine')} by={args.machine}")
        print(f"[警告] 已强制接管原由 {lock.get('machine')} 持有的云端锁。")

    res = sync_three_way(local_root, cloud_root, baseline_path, args.machine, args.log, "start")

    new_lock = {
        "state": "locked",
        "machine": args.machine,
        "user": args.user,
        "acquiredAt": lock.get("acquiredAt") if (lock.get("state") == "locked" and lock.get("machine") == args.machine) else now_iso(),
        "heartbeatAt": now_iso(),
        "revision": res["rev"],
    }
    write_json_atomic(lock_path, new_lock)
    print_sync_stats(res, f"同步与加锁完成（当前持锁电脑：{args.machine}，版本 r{res['rev']}）：")
    return EXIT_OK


def cmd_sync(args: argparse.Namespace) -> int:
    local_root = pathlib.Path(args.local)
    cloud_root = pathlib.Path(args.cloud)
    baseline_path = pathlib.Path(args.baseline)
    check_cloud_mount(cloud_root, args.log)
    local_root.mkdir(parents=True, exist_ok=True)
    meta_dir, _, lock_path = meta_paths(cloud_root)
    if not meta_dir.exists():
        print("云端尚无同步元数据（.sync_meta），请先在主开发机执行 init-manifest。", file=sys.stderr)
        return EXIT_MOUNT_MISSING

    lock = read_json(lock_path, {"state": "released"})
    if lock.get("state") == "locked" and lock.get("machine") != args.machine:
        print_lock_conflict(lock, "立即双向同步")
        write_log(args.log, f"sync BLOCKED by lock holder={lock.get('machine')} requester={args.machine}")
        return EXIT_LOCK_HELD_BY_OTHER

    res = sync_three_way(local_root, cloud_root, baseline_path, args.machine, args.log, "sync")
    if lock.get("state") == "locked" and lock.get("machine") == args.machine:
        lock["heartbeatAt"] = now_iso()
        lock["revision"] = res["rev"]
        write_json_atomic(lock_path, lock)

    if not args.quiet or any((res["pulled"], res["pushed"], res["del_local"], res["del_cloud"], res["conflicts"])):
        print_sync_stats(res, f"双向三向同步完成（版本 r{res['rev']}）：")
    return EXIT_OK


def cmd_push_paths(args: argparse.Namespace) -> int:
    local_root = pathlib.Path(args.local)
    cloud_root = pathlib.Path(args.cloud)
    baseline_path = pathlib.Path(args.baseline)
    check_cloud_mount(cloud_root, args.log)
    _, manifest_path, lock_path = meta_paths(cloud_root)
    lock = ensure_my_lock(lock_path, args.machine, args.log, "push-paths")

    raw_paths: list[str] = list(args.paths or [])
    if args.paths_file:
        pf = pathlib.Path(args.paths_file)
        if pf.exists():
            raw_paths.extend([line.strip() for line in pf.read_text(encoding="utf-8-sig").splitlines() if line.strip()])

    rel_candidates: set[str] = set()
    for p in raw_paths:
        rel = to_posix_rel(p, local_root)
        if rel and not is_excluded_rel(rel):
            rel_candidates.add(rel)

    if not rel_candidates:
        return EXIT_OK

    manifest = read_json(manifest_path, {"schema": 1, "revision": 0, "files": {}})
    base_data = read_json(baseline_path, {"schema": 1, "revision": 0, "files": {}})
    base_files: dict[str, dict] = dict(base_data.get("files", {}))

    next_rev = int(manifest.get("revision", 0)) + 1
    copied = 0
    pulled_back = 0
    deleted = 0
    conflicts = 0
    dirty_base = False
    dirty_cloud = False

    def handle_single_file(rel: str, src_file: pathlib.Path) -> None:
        nonlocal copied, pulled_back, conflicts, dirty_base, dirty_cloud
        lmeta = stat_file_meta(src_file)
        if lmeta is None:
            return
        bmeta = base_files.get(rel)
        cloud_file = cloud_root / rel
        cmeta = stat_file_meta(cloud_file)

        cloud_changed_externally = (
            (bmeta is None and cmeta is not None)
            or (bmeta is not None and (cmeta is None or not sig_cloud_stat_same_as_base(cmeta, bmeta)))
        )

        # Unchanged both locally and in cloud
        if bmeta and not cloud_changed_externally and sig_local_same(lmeta, bmeta):
            return

        if cloud_changed_externally and cmeta is not None:
            if sig_local_matches_cloud(lmeta, cmeta):
                base_files[rel] = build_base_entry(lmeta, cmeta, next_rev)
                dirty_base = True
                return
            # Direct online edit happened while local also changed -> refuse overwrite, preserve local conflict copy, pull cloud
            conflict_copy = make_conflict_path(src_file, args.machine)
            shutil.copy2(src_file, conflict_copy)
            pulled_stat = copy_with_retry(cloud_file, src_file)
            base_files[rel] = build_base_entry(pulled_stat, cmeta, next_rev)
            dirty_base = True
            pulled_back += 1
            conflicts += 1
            write_log(args.log, f"CONFLICT_LIVE_GUARD for={rel} preserved={conflict_copy.name}")
            return

        # Cloud untouched (or online deleted while local has content) -> push local
        c_stat = copy_with_retry(src_file, cloud_file)
        base_files[rel] = build_base_entry(lmeta, c_stat, next_rev)
        copied += 1
        dirty_base = True
        dirty_cloud = True

    def handle_missing_local(rel: str) -> None:
        nonlocal pulled_back, deleted, dirty_base, dirty_cloud
        cloud_target = cloud_root / rel
        if not cloud_target.exists():
            prefix = rel + "/"
            for k in [k for k in list(base_files.keys()) if k == rel or k.startswith(prefix)]:
                base_files.pop(k, None)
                dirty_base = True
            return

        if cloud_target.is_dir():
            cloud_children = scan_tree(cloud_target)
            for sub_rel, cmeta in cloud_children.items():
                full_rel = f"{rel}/{sub_rel}"
                if is_excluded_rel(full_rel):
                    continue
                bmeta = base_files.get(full_rel)
                if bmeta is None or not sig_cloud_stat_same_as_base(cmeta, bmeta):
                    # Online user added/modified a file inside this deleted folder -> restore it instead of deleting!
                    pulled_stat = copy_with_retry(cloud_root / full_rel, local_root / full_rel)
                    base_files[full_rel] = build_base_entry(pulled_stat, cmeta, next_rev)
                    pulled_back += 1
                    dirty_base = True
                else:
                    if remove_file_and_prune(cloud_root / full_rel, cloud_root):
                        deleted += 1
                        dirty_cloud = True
                    base_files.pop(full_rel, None)
                    dirty_base = True
            return

        cmeta = stat_file_meta(cloud_target)
        bmeta = base_files.get(rel)
        if cmeta is not None and (bmeta is None or not sig_cloud_stat_same_as_base(cmeta, bmeta)):
            # Online edited/added while locally absent -> pull instead of deleting!
            pulled_stat = copy_with_retry(cloud_target, local_root / rel)
            base_files[rel] = build_base_entry(pulled_stat, cmeta, next_rev)
            pulled_back += 1
            dirty_base = True
            write_log(args.log, f"LIVE_GUARD_RESTORE cloud-modified file={rel} (refused local delete)")
        else:
            if remove_file_and_prune(cloud_target, cloud_root):
                deleted += 1
                dirty_cloud = True
            base_files.pop(rel, None)
            dirty_base = True

    for rel in sorted(rel_candidates):
        local_target = local_root / rel
        if local_target.exists():
            if local_target.is_dir():
                sub_files = scan_tree(local_target)
                for sub_rel in sorted(sub_files.keys()):
                    full_rel = f"{rel}/{sub_rel}"
                    if not is_excluded_rel(full_rel):
                        handle_single_file(full_rel, local_root / full_rel)
            elif local_target.is_file():
                handle_single_file(rel, local_target)
        else:
            handle_missing_local(rel)

    if dirty_base:
        effective_rev = next_rev if dirty_cloud else int(base_data.get("revision", 0))
        write_json_atomic(baseline_path, {"schema": 1, "revision": effective_rev, "machine": args.machine, "files": base_files})

    if dirty_cloud:
        lock["heartbeatAt"] = now_iso()
        lock["revision"] = next_rev
        write_json_atomic(lock_path, lock)

    write_log(args.log, f"push-paths copied={copied} pulled={pulled_back} deleted={deleted} conflicts={conflicts}")
    return EXIT_OK


def cmd_heartbeat(args: argparse.Namespace) -> int:
    cloud_root = pathlib.Path(args.cloud)
    check_cloud_mount(cloud_root, args.log)
    _, _, lock_path = meta_paths(cloud_root)
    lock = ensure_my_lock(lock_path, args.machine, args.log, "heartbeat")
    lock["heartbeatAt"] = now_iso()
    write_json_atomic(lock_path, lock)
    return EXIT_OK


def cmd_stop(args: argparse.Namespace) -> int:
    local_root = pathlib.Path(args.local)
    cloud_root = pathlib.Path(args.cloud)
    baseline_path = pathlib.Path(args.baseline)
    check_cloud_mount(cloud_root, args.log)
    _, _, lock_path = meta_paths(cloud_root)
    ensure_my_lock(lock_path, args.machine, args.log, "stop")

    res = sync_three_way(local_root, cloud_root, baseline_path, args.machine, args.log, "stop")

    released_lock = {
        "state": "released",
        "machine": "",
        "user": "",
        "lastMachine": args.machine,
        "lastUser": args.user,
        "releasedAt": now_iso(),
        "revision": res["rev"],
    }
    write_json_atomic(lock_path, released_lock)

    write_log(args.log, f"stop lock=released rev={res['rev']}")
    print_sync_stats(res, f"收工双向收尾与解锁完成（版本 r{res['rev']}，云端锁已释放）：")
    print("  提示: 关机或切换设备前，请确认右下角 Google Drive 图标显示「最新/同步完成」。")
    return EXIT_OK


def cmd_status(args: argparse.Namespace) -> int:
    local_root = pathlib.Path(args.local)
    cloud_root = pathlib.Path(args.cloud)
    baseline_path = pathlib.Path(args.baseline)
    check_cloud_mount(cloud_root, args.log)
    _, manifest_path, lock_path = meta_paths(cloud_root)

    lock = read_json(lock_path, {"state": "missing"})
    manifest = read_json(manifest_path, {"revision": 0, "files": {}})
    base_data = read_json(baseline_path, {"revision": 0, "files": {}})
    local_files = scan_tree(local_root)
    cloud_files = scan_tree(cloud_root)
    base_files = base_data.get("files", {})

    local_mod_or_add = sum(
        1 for rel, l in local_files.items()
        if rel not in base_files or not sig_local_same(l, base_files[rel])
    )
    local_del = sum(1 for rel in base_files if rel not in local_files)

    cloud_mod_or_add = sum(
        1 for rel, c in cloud_files.items()
        if rel not in base_files or not sig_cloud_stat_same_as_base(c, base_files[rel])
    )
    cloud_del = sum(1 for rel in base_files if rel not in cloud_files)

    print("=== NarutoVR-PICO 云盘双向同步状态 ===")
    print(f"本机名称: {args.machine} ({args.user})")
    print(f"本地目录: {local_root} ({len(local_files)} 文件)")
    print(f"云盘目录: {cloud_root} ({len(cloud_files)} 文件)")
    print(f"云端锁状态: {lock.get('state')} | 持锁电脑: {lock.get('machine') or '无'} | 用户: {lock.get('user') or '-'}")
    if lock.get("state") == "locked":
        print(f"加锁时间: {lock.get('acquiredAt')} | 最近心跳: {lock.get('heartbeatAt')}")
    else:
        print(f"上次释放: {lock.get('releasedAt', '-')} (由 {lock.get('lastMachine', '-')})")
    print(f"基线对比: 云端快照 r{manifest.get('revision', 0)} | 本机基线 r{base_data.get('revision', 0)} ({len(base_files)} 文件)")
    print(f"本机待提交变更: 新增/修改 {local_mod_or_add} | 删除 {local_del}")
    print(f"云端待拉取改动（含网页/手机直接修改）: 新增/修改 {cloud_mod_or_add} | 删除 {cloud_del}")
    return EXIT_OK


def cmd_self_test(_args: argparse.Namespace) -> int:
    """Isolated 7-scenario verification covering direct cloud edits + multi-PC lease lock."""
    with tempfile.TemporaryDirectory(prefix="pico_sync_test_") as tmp:
        root = pathlib.Path(tmp)
        pc_a = root / "PC_A"
        pc_b = root / "PC_B"
        cloud = root / "GDrive" / "NarutoVR-PICO"
        base_a = root / "base_a.json"
        base_b = root / "base_b.json"
        log_file = root / "sync.log"

        pc_a.mkdir(parents=True)
        pc_b.mkdir(parents=True)
        (root / "GDrive").mkdir(parents=True)

        (pc_a / "Assets/Scene").mkdir(parents=True)
        (pc_a / "Library/Cache").mkdir(parents=True)
        (pc_a / "Assets/Scene/Main.unity").write_text("v1_scene", encoding="utf-8")
        (pc_a / "Assets/Readme.txt").write_text("hello", encoding="utf-8")
        (pc_a / "SharedWorkSpace").mkdir(parents=True)
        (pc_a / "SharedWorkSpace/note.gdoc").write_text("skip_gdoc", encoding="utf-8")
        (pc_a / "Library/Cache/ignored.dat").write_text("skip_me", encoding="utf-8")

        def ns(local, baseline, machine, force=False, paths=None, quiet=False):
            return argparse.Namespace(
                local=str(local),
                cloud=str(cloud),
                baseline=str(baseline),
                machine=machine,
                user="tester",
                log=str(log_file),
                force=force,
                paths=paths or [],
                paths_file=None,
                quiet=quiet,
            )

        # 1. init-manifest excludes Library and .gdoc
        assert cmd_init_manifest(ns(pc_a, base_a, "PC_A")) == EXIT_OK
        assert not (cloud / "Library/Cache/ignored.dat").exists(), "Library should be excluded"
        assert not (cloud / "SharedWorkSpace/note.gdoc").exists(), ".gdoc should be excluded"
        assert cmd_start(ns(pc_a, base_a, "PC_A")) == EXIT_OK

        # 2. Direct cloud web/mobile EDIT (no script run on cloud) -> PC_A sync pulls it
        (cloud / "Assets/Readme.txt").write_text("edited_directly_on_gdrive_web", encoding="utf-8")
        assert cmd_sync(ns(pc_a, base_a, "PC_A")) == EXIT_OK
        assert (pc_a / "Assets/Readme.txt").read_text(encoding="utf-8") == "edited_directly_on_gdrive_web"

        # 3. Direct cloud web/mobile ADD -> PC_A sync pulls it
        (cloud / "Assets/WebUpload.png").write_text("png_bytes_from_mobile", encoding="utf-8")
        assert cmd_sync(ns(pc_a, base_a, "PC_A")) == EXIT_OK
        assert (pc_a / "Assets/WebUpload.png").read_text(encoding="utf-8") == "png_bytes_from_mobile"

        # 4. Direct cloud web/mobile DELETE -> PC_A sync deletes locally
        (cloud / "Assets/Readme.txt").unlink()
        assert cmd_sync(ns(pc_a, base_a, "PC_A")) == EXIT_OK
        assert not (pc_a / "Assets/Readme.txt").exists(), "Direct cloud delete should propagate locally"

        # 5. Direct cloud edit + local edit during sync -> preserves .conflict_* and pulls cloud
        (cloud / "Assets/Scene/Main.unity").write_text("web_edited_scene_xyz", encoding="utf-8")
        (pc_a / "Assets/Scene/Main.unity").write_text("local_edited_scene_12345", encoding="utf-8")
        assert cmd_sync(ns(pc_a, base_a, "PC_A")) == EXIT_OK
        assert (pc_a / "Assets/Scene/Main.unity").read_text(encoding="utf-8") == "web_edited_scene_xyz"
        c1 = list((pc_a / "Assets/Scene").glob("Main.conflict_PC_A_*.unity"))
        assert len(c1) == 1 and c1[0].read_text(encoding="utf-8") == "local_edited_scene_12345"
        c1[0].unlink()

        # 6. Pre-push live guard: direct cloud edit happens, then local edit triggers push-paths -> MUST NOT overwrite cloud!
        (cloud / "Assets/Scene/Main.unity").write_text("online_device_newer_edit", encoding="utf-8")
        (pc_a / "Assets/Scene/Main.unity").write_text("pc_a_local_edit_concurrently", encoding="utf-8")
        assert cmd_push_paths(ns(pc_a, base_a, "PC_A", paths=[str(pc_a / "Assets/Scene/Main.unity")])) == EXIT_OK
        assert (cloud / "Assets/Scene/Main.unity").read_text(encoding="utf-8") == "online_device_newer_edit"
        assert (pc_a / "Assets/Scene/Main.unity").read_text(encoding="utf-8") == "online_device_newer_edit"
        c2 = list((pc_a / "Assets/Scene").glob("Main.conflict_PC_A_*.unity"))
        assert len(c2) == 1 and c2[0].read_text(encoding="utf-8") == "pc_a_local_edit_concurrently"

        # 7. Multi-PC lock block, stop release, PC_B start, force takeover, stale watcher abort
        assert cmd_start(ns(pc_b, base_b, "PC_B")) == EXIT_LOCK_HELD_BY_OTHER
        assert cmd_stop(ns(pc_a, base_a, "PC_A")) == EXIT_OK
        assert cmd_start(ns(pc_b, base_b, "PC_B")) == EXIT_OK
        assert (pc_b / "Assets/Scene/Main.unity").read_text(encoding="utf-8") == "online_device_newer_edit"
        assert cmd_start(ns(pc_a, base_a, "PC_A", force=True)) == EXIT_OK
        try:
            cmd_push_paths(ns(pc_b, base_b, "PC_B", paths=[str(pc_b / "Assets/Scene/Main.unity")]))
            raise AssertionError("stale watcher should abort with EXIT_LOCK_LOST")
        except SystemExit as ex:
            assert ex.code == EXIT_LOCK_LOST

        print("SELF_TEST PASS 7/7 (excludes, web-edit, web-add, web-del, sync-conflict, live-push-guard, lock-lease)")
    return EXIT_OK


def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(description="NarutoVR-PICO 3-way Google Drive sync + lease lock")
    sub = p.add_subparsers(dest="cmd", required=True)

    def add_common(sp: argparse.ArgumentParser) -> None:
        sp.add_argument("--local", default=DEFAULT_LOCAL)
        sp.add_argument("--cloud", default=DEFAULT_CLOUD)
        sp.add_argument("--baseline", default=default_baseline_path())
        sp.add_argument("--machine", default=socket.gethostname())
        sp.add_argument("--user", default=getpass.getuser())
        sp.add_argument("--log", default=DEFAULT_LOG)

    add_common(sub.add_parser("init-manifest"))
    sp_start = sub.add_parser("start")
    add_common(sp_start)
    sp_start.add_argument("--force", action="store_true")

    sp_sync = sub.add_parser("sync")
    add_common(sp_sync)
    sp_sync.add_argument("--quiet", action="store_true")

    sp_push = sub.add_parser("push-paths")
    add_common(sp_push)
    sp_push.add_argument("--paths-file")
    sp_push.add_argument("paths", nargs="*")

    add_common(sub.add_parser("heartbeat"))
    add_common(sub.add_parser("stop"))
    add_common(sub.add_parser("status"))
    sub.add_parser("self-test")
    return p


def main() -> int:
    args = build_parser().parse_args()
    dispatch = {
        "init-manifest": cmd_init_manifest,
        "start": cmd_start,
        "sync": cmd_sync,
        "push-paths": cmd_push_paths,
        "heartbeat": cmd_heartbeat,
        "stop": cmd_stop,
        "status": cmd_status,
        "self-test": cmd_self_test,
    }
    return dispatch[args.cmd](args)


if __name__ == "__main__":
    sys.exit(main())
