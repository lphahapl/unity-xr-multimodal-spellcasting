from pathlib import Path
import hashlib,json,shutil
R=Path.cwd(); P=R/'.utmp/SealAB/P'; E=R/'Tools/Validation/Evidence/PicoRuleAB1129'
D=R/'Library/SealCalibration1128/RuleV2Development'
V=R/'Library/SealCalibration1128/RuleInstallCandidate'
def h(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return p.read_text(encoding='utf-8-sig')
def wr(p,s):p.parent.mkdir(parents=True,exist_ok=True);p.write_text(s,encoding='utf-8',newline='\n')
def edit(p,a,b):s=read(p);assert s.count(a)==1,(a,p);wr(p,s.replace(a,b))
assert h(D/'submission.json')=='f84ff67dff704b8f34e2badb57871725246a2d5cfbf777f45b8a0a05b82699c1'
for a in json.loads(read(D/'submission.json'))['artifacts']:assert h(R/a['path'])==a['sha256'],a
sources={}
for path,j in json.loads(read(V/'inputs.json')).items():
 assert h(R/path)==h(P/path)==j['before'] and h(V/'payload'/path)==j['after'],path
 shutil.copy2(V/'payload'/path,P/path);sources[path]=dict(formal=j['before'],candidate=j['after'])
for j in json.loads(read(D/'patch-receipt.json'))['targets']:
 path=j['path'];target=P/path
 if j['fromSha']: assert h(target)==j['fromSha'] or read(target)==read(V/'Project/Assets/Runtime'/target.name),path
 frozen=D/'Project/Assets/Runtime'/target.name
 assert hashlib.sha256(read(frozen).encode()).hexdigest()==j['targetTextSha']
 shutil.copy2(frozen,target);sources[path]=dict(formal=h(R/path) if (R/path).exists() else None,candidate=h(target))
f=P/'Assets/scripts/logic/SealLab'
sc=P/'Assets/scripts/data/SealLab/SealProfile.cs'
edit(sc,'if (pico && profile && profile.picoRuleVariant)','if (pico && SealRuleAB.UseV2 && profile && profile.picoRuleVariant)')
ext=f/'SealFeatureExtractor.cs'
edit(ext,'                AddThumbIndexSpan(frame.left, "L.ThumbIndexSpanM", output);\n                AddThumbIndexSpan(frame.right, "R.ThumbIndexSpanM", output);','                if (SealRuleAB.UseV2)\n                {\n                    AddThumbIndexSpan(frame.left, "L.ThumbIndexSpanM", output);\n                    AddThumbIndexSpan(frame.right, "R.ThumbIndexSpanM", output);\n                }')
rec=f/'SealRecognizer.cs'
edit(rec,'if (pico && Recognized && pairFrame != null)','if (pico && SealRuleAB.UseV2 && Recognized && pairFrame != null)')
edit(rec,'if (pico && (best.profile.handMode','if (pico && SealRuleAB.UseV2 && (best.profile.handMode')
for prefix,fs in [('Current',[R/'Assets/scripts/logic/SealLab/SealFeatureExtractor.cs',R/'Assets/scripts/data/SealLab/SealProfile.cs',R/'Assets/scripts/logic/SealLab/SealRecognizer.cs']),('Frozen',[D/'Project/Assets/Runtime'/n for n in ['SealFeatureExtractor.cs','SealProfile.cs','SealRecognizer.cs']])]:
 for p in fs:
  s=read(p)
  if p.name=='SealProfile.cs':s=s[:s.index('    public enum SealHandMode')]+s[s.index('    public static class SealScorer'):]
  if p.name=='SealRecognizer.cs':s='\n'.join(x for x in s.split('\n') if 'public enum SealRecognitionState' not in x)
  for symbol in ['SealFeatureExtractor','SealScorer','SealRecognizer']:s=s.replace(symbol,prefix+symbol)
  wr(f/(prefix+p.name),'#if UNITY_EDITOR\n'+s+'\n#endif\n')
for path,j in sources.items():j['ab']=h(P/path)
wr(E/'inputs.json',json.dumps(sources,ensure_ascii=False,indent=2))
