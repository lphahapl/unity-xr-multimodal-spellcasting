import json
import os
import shutil
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TEST = ROOT / "Library/ExperimentContract1128"
OUTPUT = ROOT / "Tools/Validation/Evidence/PicoExperiments1128/contracts"


def prepare():
    (TEST / "Assets/Editor").mkdir(parents=True, exist_ok=True)
    (TEST / "Packages").mkdir(exist_ok=True)
    (TEST / "ProjectSettings").mkdir(exist_ok=True)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    (TEST / "Packages/manifest.json").write_text(json.dumps({"dependencies": {"com.unity.modules.jsonserialize": "1.0.0"}}), encoding="utf-8")
    shutil.copyfile(ROOT / "ProjectSettings/ProjectVersion.txt", TEST / "ProjectSettings/ProjectVersion.txt")
    shutil.copyfile(ROOT / "Assets/scripts/logic/Diagnostics/Experiments/ExperimentJournal.cs", TEST / "Assets/ExperimentJournal.cs")
    shutil.copyfile(ROOT / "Assets/scripts/logic/Skills/Core/SkillCastTrace.cs", TEST / "Assets/SkillCastTrace.cs")
    observer = (ROOT / "Assets/scripts/logic/Diagnostics/Experiments/ExperimentObserver.cs").read_text(encoding="utf-8-sig")
    tail = observer[observer.index("    public sealed class ExperimentTraceTail"):]
    (TEST / "Assets/ExperimentTraceTail.cs").write_text("using System; using System.IO; using System.Collections.Generic; using UnityEngine;\nnamespace NarutoVR.SealCombat.Diagnostics {\n" + tail, encoding="utf-8")
    shutil.copyfile(Path(__file__).with_name("ExperimentContractChecks.cs"), TEST / "Assets/Editor/ExperimentContractChecks.cs")


if __name__ == "__main__":
    prepare()
    env = dict(os.environ, PICO_EXPERIMENT_EVIDENCE=str(OUTPUT))
    env.setdefault("ALLUSERSPROFILE", "C:/ProgramData")
    process = subprocess.Popen(["D:/unity_hub/6000.3.10f1/Editor/Unity.exe", "-batchmode", "-nographics", "-projectPath", str(TEST),
                                "-executeMethod", "ExperimentContractChecks.Run", "-logFile", str(OUTPUT / "unity.log")], env=env,
                               creationflags=subprocess.CREATE_NO_WINDOW)
    print("Started isolated Unity contract process", process.pid, "evidence", OUTPUT, flush=True)
    raise SystemExit(process.wait())
