"""封存本模块源码哈希及明确标为合成的两种路径契约示例；不读写头显。"""
import hashlib
import json
import subprocess
from datetime import datetime, timezone
from pathlib import Path
from export_experiment import export

ROOT = Path(__file__).resolve().parents[2]
EVIDENCE = ROOT / "Tools/Validation/Evidence/PicoExperiments1128"
checks = (EVIDENCE / "contracts/unity-contract-results.txt").read_text(encoding="utf-8-sig").splitlines()
assert len(checks) == 21 and all(line.startswith("PASS ") for line in checks), "Unity contracts are not all passing"
export_checks = (EVIDENCE / "export-tests.txt").read_text(encoding="utf-8-sig")
assert "Ran 8 tests" in export_checks and "OK" in export_checks and "FAILED" not in export_checks
for name in ("runtime-current.txt", "runtime-desktop.txt", "editor-current.txt"):
    assert "error CS" not in (EVIDENCE / name).read_text(encoding="utf-8-sig"), name
stamp = datetime.now(timezone.utc).strftime("%Y%m%d-%H%M%S")
examples = []
for mode in ("pc", "native"):
    source_root = EVIDENCE / "contracts" / mode / "files/Diagnostics/experiments"
    eligible = [p for p in source_root.iterdir() if (p / "trials.jsonl").is_file() and len((p / "trials.jsonl").read_text(encoding="utf-8").splitlines()) == 5]
    source = max(eligible, key=lambda p: p.name)
    target = EVIDENCE / ("example-" + mode + "-" + stamp)
    export(source, target)
    examples.append({"mode": mode, "path": target.relative_to(ROOT).as_posix(), "evidence": "Unity serializer/file IO contract with synthetic events, NOT headset"})
files = []
for folder in ("Assets/scripts/logic/Diagnostics/Experiments", "Assets/scripts/logic/Editor/Diagnostics", "Tools/Experiments"):
    for p in sorted((ROOT / folder).glob("*")):
        if p.is_file() and p.suffix in (".cs", ".py", ".json", ".meta"):
            files.append({"path": p.relative_to(ROOT).as_posix(), "sha256": hashlib.sha256(p.read_bytes()).hexdigest()})
data = {"version": "pico-experiments-v1", "utc": datetime.now(timezone.utc).isoformat(),
        "baseCommit": subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip(),
        "workingTree": "uncommitted concurrent project; file hashes identify this delivery", "files": files, "examples": examples,
        "verification": {"unityContracts": "21 passed", "pythonExportGroups": "8 passed", "managedCompile": "Android and Editor branches + new Editor entry passed",
                         "desktopGameplay": "not performed", "nativePackage": "not built or installed by this task", "wornHeadset": "not performed", "adb": "not used"}}
(EVIDENCE / "implementation.json").write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
print(json.dumps({"version": data["version"], "examples": examples}, ensure_ascii=False, indent=2))
