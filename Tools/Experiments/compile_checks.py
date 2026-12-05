"""复用 Unity 已解析的引用，用当前源码检查新增观察器和编辑器入口；不刷新正在运行的项目。"""
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
EVIDENCE = ROOT / "Tools/Validation/Evidence/PicoExperiments1128"
EDITOR = Path("D:/unity_hub/6000.3.10f1/Editor/Data")

def fresh_dependencies():
    EVIDENCE.mkdir(parents=True, exist_ok=True)
    outputs = {}
    compiler = [str(EDITOR / "NetCoreRuntime/dotnet.exe"), str(EDITOR / "DotNetSdkRoslyn/csc.dll")]
    for module in ("Core", "Persistence"):
        name = "NarutoVR.Game." + module
        response = ROOT / ("Library/Bee/artifacts/1300b0aP.dag/" + name + ".rsp")
        args = [x for x in response.read_text(encoding="utf-8-sig").splitlines() if not x.startswith(("-out:", "-refout:")) and not x.rstrip('"').endswith(".cs")]
        for dependency, output in outputs.items():
            args = ['-r:"' + output.as_posix() + '"' if x.startswith("-r:") and dependency + ".ref.dll" in x else x for x in args]
        args += ['"' + p.as_posix() + '"' for p in sorted((ROOT / "Assets/scripts" / module).rglob("*.cs"))]
        output = EVIDENCE / (name + ".dll"); args += ['-out:"' + output.as_posix() + '"']
        check = EVIDENCE / (module + ".rsp"); check.write_text("\n".join(args), encoding="utf-8")
        result = subprocess.run(compiler + ["@" + str(check)], cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace")
        (EVIDENCE / (module + "-compile.txt")).write_text(result.stdout + result.stderr, encoding="utf-8")
        if result.returncode:
            raise RuntimeError(result.stdout)
        outputs[name] = output
    return outputs

def refresh_refs(args, outputs):
    for name, output in outputs.items():
        args = ['-r:"' + output.as_posix() + '"' if x.startswith("-r:") and name + ".ref.dll" in x else x for x in args]
    return args


def run():
    outputs = fresh_dependencies()
    original = ROOT / "Library/Bee/artifacts/1300b0aP.dag/NarutoVR.Game.Runtime.rsp"
    args = [x for x in original.read_text(encoding="utf-8-sig").splitlines() if not x.startswith(("-out:", "-refout:")) and not x.rstrip('"').endswith(".cs")]
    args = refresh_refs(args, outputs)
    scripts = ROOT / "Assets/scripts"
    for file in sorted(scripts.rglob("*.cs")):
        ancestor = file.parent
        while ancestor != ROOT:
            if list(ancestor.glob("*.asmref")):
                break  # 本项目两个asmref均指向NarutoVR.Game.Editor。
            definitions = list(ancestor.glob("*.asmdef"))
            if definitions:
                if json.loads(definitions[0].read_text(encoding="utf-8-sig"))["name"] == "NarutoVR.Game.Runtime":
                    args.append('"' + file.as_posix() + '"')
                break
            ancestor = ancestor.parent
    EVIDENCE.mkdir(parents=True, exist_ok=True)
    output = EVIDENCE / "NarutoVR.Game.Runtime.dll"
    args.append('-out:"' + output.as_posix() + '"')
    response = EVIDENCE / "runtime-current.rsp"
    response.write_text("\n".join(args), encoding="utf-8")
    compiler = [str(EDITOR / "NetCoreRuntime/dotnet.exe"), str(EDITOR / "DotNetSdkRoslyn/csc.dll")]
    result = subprocess.run(compiler + ["@" + str(response)], cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace")
    (EVIDENCE / "runtime-current.txt").write_text(result.stdout + result.stderr, encoding="utf-8")
    print("Current runtime compile:", result.returncode, result.stdout[-6000:])
    if result.returncode:
        return result.returncode
    desktop = [x for x in (ROOT / "Library/Bee/artifacts/1300b0aE.dag/NarutoVR.Game.Runtime.rsp").read_text(encoding="utf-8-sig").splitlines()
               if not x.startswith(("-out:", "-refout:")) and not x.rstrip('"').endswith(".cs")]
    desktop = refresh_refs(desktop, outputs)
    desktop += [x for x in args if x.rstrip('"').endswith(".cs")]
    (EVIDENCE / "desktop").mkdir(exist_ok=True)
    desktop += ['-out:"' + (EVIDENCE / "desktop/NarutoVR.Game.Runtime.dll").as_posix() + '"']
    response = EVIDENCE / "runtime-desktop.rsp"; response.write_text("\n".join(desktop), encoding="utf-8")
    result = subprocess.run(compiler + ["@" + str(response)], cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace")
    (EVIDENCE / "runtime-desktop.txt").write_text(result.stdout + result.stderr, encoding="utf-8")
    print("Desktop runtime compile:", result.returncode, result.stdout[-4000:])
    if result.returncode:
        return result.returncode
    # 当前整个Runtime检查完，再编译独立编辑器入口，避免旧DLL掩盖接口差异。
    args = [x for x in args if not x.rstrip('"').endswith(".cs") and not x.startswith("-out:")]
    args += ['-r:"' + output.as_posix() + '"',
             '-r:"' + (EDITOR / "Managed/UnityEngine/UnityEditor.CoreModule.dll").as_posix() + '"',
             '-out:"' + (EVIDENCE / "ExperimentEditorCheck.dll").as_posix() + '"',
             '"' + (ROOT / "Assets/scripts/logic/Editor/Diagnostics/ExperimentWindow.cs").as_posix() + '"',
             '"' + (ROOT / "Assets/scripts/logic/Editor/Diagnostics/ExperimentBuildStamp.cs").as_posix() + '"']
    args += ['-r:"' + p.as_posix() + '"' for p in (EDITOR / "Managed/UnityEngine").glob("UnityEditor.*.dll")
             if p.name != "UnityEditor.CoreModule.dll"]
    response = EVIDENCE / "editor-current.rsp"; response.write_text("\n".join(args), encoding="utf-8")
    result = subprocess.run(compiler + ["@" + str(response)], cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace")
    (EVIDENCE / "editor-current.txt").write_text(result.stdout + result.stderr, encoding="utf-8")
    print("Experiment editor compile:", result.returncode, result.stdout[-3000:])
    return result.returncode


if __name__ == "__main__":
    raise SystemExit(run())
