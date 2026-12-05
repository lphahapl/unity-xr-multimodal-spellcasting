"""Build a tiny no-XR replay project inside the PICO project's ignored Library, from current official sources."""
import hashlib,json,re,shutil,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parent
repo=ROOT.parents[4]
quest='--quest' in sys.argv
read_repo=repo.parent/'NarutoVR' if quest else repo
src=read_repo/'Assets'
proj=repo/"Library/SealCalibration1128"/("QuestReferenceProject" if quest else "TuningProject")
filemap={}
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def take(p,d):
    d.parent.mkdir(parents=True,exist_ok=True)
    shutil.copyfile(p,d)
    assert sha(p)==sha(d)
    filemap[str(d.relative_to(proj))]={"source":str(p),"sha256":sha(p)}
def emit(d,txt):
    d.parent.mkdir(parents=True,exist_ok=True);d.write_text(txt,encoding='utf8')
    filemap[str(d.relative_to(proj))]={"generated":True,"sha256":sha(d)}
files=list(src.glob("scripts/**/*.cs"))
runtime="HandSnapshot SealFeatureExtractor SealProfile SealRecognizer SealRecording SealTemplateFromRecording SkillAimProfile SkillAudioProfile SkillConfigurationValidator SkillDefinition SkillEffectDefinition SkillMatchEngine SkillMatchSettings SkillPhrase SkillRecipeInfo".split()
for n in runtime:
    [p]=[p for p in files if p.name==n+'.cs']
    for suffix in ['', '.meta']:
        take(Path(str(p)+suffix),proj/'Assets/Runtime'/(p.name+suffix))
for n in ("Oculus.Interaction","UnityEngine.UI","Unity.TextMeshPro","Unity.InternalAPIEngineBridge.004"):
    f=read_repo/"Library/ScriptAssemblies"/(n+".dll");take(f,proj/"Assets/Plugins"/f.name)
lab=(src/"scripts/logic/SealLab/SealLab.cs").read_text(encoding='utf-8-sig')
helpers=[re.search(p,lab,re.S).group(0) for p in (
    r'public const float DefaultStaleAfterSeconds\s*=.*?;',
    r'public static bool IsCurrentHand\(.*?;',
    r'public static bool FinitePose\(Pose pose\)\s*\{.*?\n        \}')]
emit(proj/'Assets/Runtime/SealLabHelpers.cs','using UnityEngine; namespace NarutoVR.SealLab { public static class SealLab {\n'+'\n'.join(helpers)+'\n} }')
emit(proj/'Assets/Runtime/Game.asmdef','{"name":"NarutoVR.Game.Runtime","rootNamespace":"NarutoVR","autoReferenced":true}')
emit(proj/'Packages/manifest.json','{"dependencies":{}}')
take(repo/'ProjectSettings/ProjectVersion.txt',proj/'ProjectSettings/ProjectVersion.txt')
emit(proj/'ProjectSettings/EditorBuildSettings.asset','%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1045 &1\nEditorBuildSettings:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Scenes: []\n  m_configObjects: {}\n')
for category,dest,names in [("手印识别配置","CurrentProfiles",["律印","规印","衡印","矩印","绳印","准印"]),("技能定义配置","Recipes",["规印加持","飞炎术","火球术","龙火之术"])]:
    for n in names:
        for suffix in [".asset",".asset.meta"]:
            f=src/"ScriptableObjects"/category/(n+suffix)
            from_archive=not quest and dest=="CurrentProfiles" and suffix==".asset"
            frozen=ROOT/"frozen-profiles"
            if from_archive:
                base=frozen/"current"/(n+".asset.txt"); old=frozen/"r41"/(n+".asset.txt")
                ident=json.loads((frozen/"identity.json").read_text(encoding="utf8"))["profiles"][n]
                assert sha(base)==ident["current"] and sha(old)==ident["r41"]
                take(old,proj/"Assets/R41Profiles"/f.name)
            use_frozen_meta=not quest and dest=="CurrentProfiles" and suffix==".asset.meta"
            meta=frozen/"current"/(n+".asset.meta.txt") if use_frozen_meta else f
            take(base if from_archive else meta,proj/"Assets"/dest/f.name)
runner='QuestReference.cs' if quest else 'Compare.cs'
take(ROOT/runner,proj/'Assets/Editor'/runner)
assert not any(proj.glob('Assets/**/*Loader*.asset'))
(ROOT/("quest-sources.json" if quest else "sources.json")).write_text(json.dumps(filemap,indent=2,ensure_ascii=False),encoding="utf8")
