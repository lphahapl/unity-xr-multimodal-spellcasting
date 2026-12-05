from pathlib import Path
import hashlib,json,shutil,re
R=Path.cwd();P=R/'.utmp/SealAB/P';w=R/'.utmp/SealAB';E=R/'Tools/Validation/Evidence/PicoRuleABC1129';A=E.parent/'PicoRuleAB1129'
D=R/'Library/SealCalibration1128/RuleBaselineContinuation1129'
def h(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return p.read_text(encoding='utf-8-sig')
def wr(p,s):p.parent.mkdir(parents=True,exist_ok=True);p.write_text(s,encoding='utf8',newline='\n')
def sub(s,a,b):assert s.count(a)==1,(a,s.count(a));return s.replace(a,b)
assert h(D/'next-only.lock.json')=='421b63efa7deb98c75aa641c5c8d27b1c8287bc8844124e8005551c4f5d49f9e'
for x in json.loads(read(D/'next-only.lock.json'))['artifacts']:assert h(R/x['path'])==x['sha256'],x
f=P/'Assets/scripts/logic/SealLab'
src=D/'Project/Assets/Runtime'
for q in json.loads(read(D/'patch-check.json'))['changes']:
 if q['before']:assert h(R/q['path'])==q['before'],q
 assert hashlib.sha256(read(src/Path(q['path']).name).encode()).hexdigest()==q['afterText'],q
wr(f/'LawPoseContinuation.cs',read(src/'SealPoseContinuation.cs').replace('SealPoseContinuation','LawPoseContinuation'))
c=read(src/'SealRecognizer.cs')
c='\n'.join(x for x in c.split('\n') if 'public enum SealRecognitionState' not in x)
for a,b in [('SealFeatureExtractor','CurrentSealFeatureExtractor'),('SealScorer','CurrentSealScorer'),('SealRecognizer','ReferenceLawRecognizer'),('SealPoseContinuation','LawPoseContinuation')]:c=c.replace(a,b)
wr(f/'ReferenceLawRecognizer.cs','#if UNITY_EDITOR\n'+c+'\n#endif\n')
mode=read(A/'SealRuleAB.cs')
mode=sub(mode,'public static bool UseV2 { get; private set; }','public static bool UseV2 { get; private set; }\n        public static bool LawOnly { get; private set; }')
mode=sub(mode,'UseV2 = File.Exists','LawOnly = File.Exists(Path.Combine(directory, "pico-law-only.enable"));\n            UseV2 = !LawOnly && File.Exists')
mode=sub(mode,'(UseV2 ?','(LawOnly ? "C law only 421b63efa7de" : UseV2 ?')
wr(f/'SealRuleAB.cs',mode);wr(E/'SealRuleAB.cs',mode)
rec=f/'SealRecognizer.cs';s=read(rec)
s=sub(s,'private readonly SealPoseContinuation continuation;', 'private readonly SealPoseContinuation continuation;\n        private readonly LawPoseContinuation law = new();')
s=s.replace('continuation.Clear();','continuation.Clear(); law.Clear();')
s=sub(s,'pico && SealRuleAB.UseV2 && Recognized &&','pico && Recognized && (SealRuleAB.UseV2 || (SealRuleAB.LawOnly && Recognized.sealName == "律印")) &&')
s=sub(s,'current && continuation.Matches(Recognized,pairFrame,now,time)','current && (SealRuleAB.LawOnly ? law.Matches(Recognized,pairFrame,now,time) : continuation.Matches(Recognized,pairFrame,now,time))')
s=sub(s,'if (pico && SealRuleAB.UseV2 && (best.profile.handMode == SealHandMode.LeftOnly ? newLeft : newPair))\n                    continuation.Remember(Candidate,pairFrame,observed);','if (pico && (best.profile.handMode == SealHandMode.LeftOnly ? newLeft : newPair))\n                {\n                    if (SealRuleAB.LawOnly) law.Remember(Candidate,pairFrame,observed);\n                    else if (SealRuleAB.UseV2) continuation.Remember(Candidate,pairFrame,observed);\n                }')
wr(rec,s)
engine=P/'Assets/scripts/logic/Skills/Core/SkillMatchEngine.cs';s=read(engine)
s=sub(s,'ContinuingPose = Pico && source.picoContinuingPose;','ContinuingPose = Pico && (!SealRuleAB.LawOnly || Seal == "律印") && source.picoContinuingPose;')
wr(engine,s)
wr(E/'sources.json',json.dumps({str(p.relative_to(P)):h(p) for p in [rec,engine,f/'SealRuleAB.cs',f/'LawPoseContinuation.cs',P/'Assets/scripts/data/SealLab/SealProfile.cs',f/'SealFeatureExtractor.cs',*sorted((P/'Assets/ScriptableObjects/手印识别配置').glob('*.asset'))]},ensure_ascii=False,indent=2))
for p in ['RuleABGameBuild.cs','select-mode.ps1','build.ps1']:
 if p=='RuleABGameBuild.cs':
  s=read(A/p).replace('RuleABGameBuild','RuleABCGameBuild').replace('0.1.0-ruleab.1','0.1.0-ruleabc.2').replace('112901','112902').replace('Seal AB','Seal ABC')
  s=sub(s,'foreach(bool v2 in new[]{false,true,false})','var bResults=new Dictionary<string,string>();\n            var differentAC=new List<string>(); var differentBC=new List<string>();\n            foreach(char mode in new[]{\'A\',\'B\',\'C\',\'A\'})')
  s=sub(s,'                if(v2) File.WriteAllText', '                bool v2=mode==\'B\'; bool law=mode==\'C\';\n                var lawFlag=Path.Combine(stamp,"pico-law-only.enable");\n                if(law) File.WriteAllText(lawFlag,"C");else if(File.Exists(lawFlag)) File.Delete(lawFlag);\n                if(v2 || law) File.WriteAllText')
  s=sub(s,'v2==SealRuleAB.UseV2','v2==SealRuleAB.UseV2 && law==SealRuleAB.LawOnly')
  s=sub(s,'var oldR=new CurrentSealRecognizer();','var lawR=new ReferenceLawRecognizer(); var oldR=new CurrentSealRecognizer();')
  s=sub(s,'else {oldE.Extract(frame,f,true);oldR.Update', '''else if(law){oldE.Extract(frame,f,true);lawR.Update(lab.profiles,f,frame.time,pair,lab.minimumScoreMargin,frame.left,lab.staleAfterSeconds,true,frame);
                            refScores=lawR.Scores;recognized=lawR.Recognized;state=lawR.State;}
                        else {oldE.Extract(frame,f,true);oldR.Update''')
  s=sub(s,'if(x.picoContinuingPose)continued++;','''if(x.picoContinuingPose)continued++;
                            if(law && x.profile.sealName!="律印"){
                                var baseScore=CurrentSealScorer.Evaluate(x.profile,f,true);
                                Need(x.score.Equals(baseScore.score) && x.coverage.Equals(baseScore.coverage) && !x.picoContinuingPose,"non-law score changed");
                            }''')
  s=sub(s,'if(v2 && seq!=baseline)seenChanged++;','''if(v2){bResults[fixture]=seq;if(seq!=baseline)seenChanged++;}
                        if(law){if(seq!=baseline)differentAC.Add(Path.GetFileName(fixture));if(seq!=bResults[fixture])differentBC.Add(Path.GetFileName(fixture));}''')
  s=sub(s,'if(!v2) Need(seq==baseline','if(!v2 && !law) Need(seq==baseline')
  s=s.replace('{(v2?"B":"A")}','{mode}').replace('{(v2?"frozenV2":"formalCurrent")}','{(law?"frozenLaw":v2?"frozenV2":"formalCurrent")}')
  s=sub(s,'        }\n        Need(seenChanged>0','            Need(differentAC.Count>0 && differentBC.Count>0,"need A-C and B-C differentiators");\n            check.Add("C differs from A: "+string.Join(",",differentAC)+"; C differs from B: "+string.Join(",",differentBC));\n        }\n        Need(seenChanged>0')
  wr(P/'Assets/scripts/logic/Editor/RuleABCGameBuild.cs',s);wr(E/'RuleABCGameBuild.cs',s)
 elif p=='select-mode.ps1':
  s=read(A/p).replace("'A','B'","'A','B','C'").replace("$Mode='A'","$Mode='C'")
  s=sub(s,"\nif($Mode -eq 'B'){",'''
$lawMarker="$dir/pico-law-only.enable"
if($Mode -eq 'C'){ Adb shell touch $lawMarker } else { Adb shell rm -f $lawMarker }
if($Mode -eq 'B'){''')
  s=sub(s,"$expected=if($Mode -eq 'B')","$expected=if($Mode -eq 'C'){'C law only 421b63efa7de'}elseif($Mode -eq 'B')")
  wr(E/p,s)
 else:
  s=read(A/p).replace('Evidence/PicoRuleAB1129','Evidence/PicoRuleABC1129').replace('RuleABGameBuild.Run','RuleABCGameBuild.Run').replace('unity.log','unity-abc.log').replace('gradle.log','gradle-abc.log').replace('Game-RuleAB-f84ff67.apk','Game-RuleABC-421b63e.apk')
  wr(E/p,s)

