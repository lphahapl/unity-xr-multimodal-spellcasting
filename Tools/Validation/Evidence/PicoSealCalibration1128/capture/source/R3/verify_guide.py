"""Read-only checks on guide material and session protocol; standalone C# compilation, no editor."""
from pathlib import Path
import hashlib
import json
import math
import subprocess
import tempfile
from PIL import Image

here = Path(__file__).resolve().parent
project = next(p for p in here.parents if (p / "ProjectSettings").is_dir())
capture = here.parents[1]
assets = project / "Assets"
material = capture / "plans/现场手形"
ui = (here / "SealCalibrationGuide.cs").read_text(encoding="utf-8")
session = (here / "SealCalibrationSession.cs").read_text(encoding="utf-8")
old = (here.parent / "R2/SealCalibrationSession.cs").read_text(encoding="utf-8")
digest = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
manifest = json.loads((here / "guide-manifest.json").read_text(encoding="utf-8"))
for item in manifest["files"]:
    assert item["sha256"] == digest(here/item["source"])

images = {}
for key, name in zip(("gui","ju","zhun","sheng","heng","lv"),("规印","矩印","准印","绳印","衡印","律印")):
    candidate=here / "Resources/SealCaptureGuide" / (key+".png")
    source = (assets / "Resources/Teaching/Seals" if key=="sheng" else material) / (name+".png")
    assert digest(source)==digest(candidate)
    meta=candidate.with_suffix(".png.meta").read_text(encoding="utf-8")
    for setting in ("textureType: 0","nPOTScale: 0","alphaIsTransparency: 1","sRGBTexture: 1","wrapU: 1","wrapV: 1"):
        assert setting in meta
    with Image.open(candidate) as im:
        w,h=im.size
    scale=min(512/w,377/h)
    images[key]=dict(width=w,height=h,displayWidth=round(w*scale,2),displayHeight=round(h*scale,2),sha256=digest(source))
assert "picture.uvRect = new Rect(0, 0, 1, 1)" in ui and "picture.color = Color.white" in ui
def same_section(start,end):
    def extract(src): return src[src.index(start):src.index(end,src.index(start))]
    assert extract(old)==extract(session), start
same_section("static readonly double[] Seconds", "[Serializable] public sealed class Options")
same_section("public static List<Trial> BuildPlan(", "    static Phase NextPhase(")
old_next = old.split("static Phase NextPhase(",1)[1].split("\n    }",1)[0]
assert old_next == session.split("static Phase NextPhase(",1)[1].split("\n    }",1)[0]
same_section("    void Record(SealFrame frame)","    void Event(string action)")
# Imported R2 API and CJK font with the PICO project's actual compiled assemblies.
unity = Path("D:/unity_hub/6000.3.10f1/Editor/Data")
engine = unity / "Managed/UnityEngine"
refs = [unity/"NetStandard/ref/2.1.0/netstandard.dll"]
refs.extend(engine/("UnityEngine."+s+"Module.dll") for s in ("Core","Audio","UI","ImageConversion","TextRendering","TextCoreTextEngine","JSONSerialize","Subsystems","XR"))
asm=project/"Library/ScriptAssemblies"
refs.extend(asm/(s+".dll") for s in ("UnityEngine.UI","NarutoVR.Game.Runtime","Oculus.Interaction","Oculus.Interaction.UnityXR","Unity.XR.Hands"))
with tempfile.TemporaryDirectory(dir=here) as folder:
    cmd=[str(unity/"NetCoreRuntime/dotnet.exe"),str(unity/"DotNetSdkRoslyn/csc.dll"),
         "/noconfig","/nostdlib","/nologo","/nowarn:0649","/langversion:latest","/target:library","/out:"+str(Path(folder)/"GuideCandidate.dll")]
    cmd += ["/r:"+str(x) for x in refs]
    cmd += [str(here/f) for f in ("SealCalibrationGuide.cs","SealCalibrationSession.cs","CaptureContinuation.cs")]
    subprocess.run(cmd,check=True)
print(json.dumps(dict(compile="PASS (actual PICO and Unity assemblies, no XR)",manifestEntries=len(manifest["files"]),
    inputPngByteIdentity=True,positiveFullUv=True,panelHorizontalDegrees=round(2*math.degrees(math.atan(1160*.00065/2/.85)),2),
    panelWidthUnits=1160,panelHeightUnits=552, handImageBox=[612,76,512,377],
    rawFeatureWriteMethodAndTimingConstantsMatchR2=True,images=images),ensure_ascii=False,indent=2))
