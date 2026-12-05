using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using NarutoVR.SealLab;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using UnityEngine.XR;

public static class RuleABCGameBuild
{
    const string Id = "com.narutovr.pico.ruleab";
    static string Out => Environment.GetEnvironmentVariable("AB_WORK");
    static string Evidence => Environment.GetEnvironmentVariable("AB_EVIDENCE");
    static string[] Scenes => EditorBuildSettings.scenes.Where(x => x.enabled).Select(x => x.path).ToArray();
    static void Need(bool condition, string message) { if(!condition) throw new Exception(message); }

    public static void Run()
    {
        try {
            NarutoVR.Editor.PicoChapterBuild.Validate();
            CheckEntries();
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, Id);
            PlayerSettings.productName = "NarutoVR PICO Seal ABC";
            PlayerSettings.bundleVersion = "0.1.0-ruleabc.2";
            PlayerSettings.Android.bundleVersionCode = 112902;
            var a = AddressableAssetSettingsDefaultObject.Settings;
            Need(a!=null,"Addressables settings");
            AddressableAssetSettings.BuildPlayerContent(out var ab);
            Need(string.IsNullOrEmpty(ab.Error),ab.Error);
            a.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
            EditorUserBuildSettings.buildAppBundle = false;
            AssetDatabase.SaveAssets();
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=Scenes, target=BuildTarget.Android, locationPathName=Path.Combine(Out,"x"),
                options=BuildOptions.Development | BuildOptions.AcceptExternalModificationsToPlayer | BuildOptions.DetailedBuildReport});
            Need(report.summary.result==BuildResult.Succeeded,"Unity export result "+report.summary.result);
            File.WriteAllLines(Path.Combine(Evidence,"build-report.txt"),Scenes.Concat(new[]{Id,report.summary.result.ToString(),"packed="+report.packedAssets.Length}));
            Debug.Log("AB_GAME_EXPORT_OK");
            EditorApplication.Exit(0);
        } catch(Exception ex) { Debug.LogException(ex);EditorApplication.Exit(1); }
    }

    static void CheckEntries()
    {
        var data=Environment.GetEnvironmentVariable("AB_CONTROLS");
        var stamp=Path.Combine(Out,"offline-marker");
        Directory.CreateDirectory(stamp);
        var flag=Path.Combine(stamp,"pico-rule-v2.enable");
        var check = new List<string>();
        var frameProperty=typeof(SealLab).GetProperty("Frame");
        var evaluate=typeof(SealLab).GetMethod("Evaluate", BindingFlags.Instance|BindingFlags.NonPublic);
        var extractorField=typeof(SealLab).GetField("extractor", BindingFlags.Instance|BindingFlags.NonPublic);
        int seenChanged=0;
        foreach(var scenePath in Scenes){
            var scene=EditorSceneManager.OpenScene(scenePath);
            var player=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<LinearRpgController>(true)).Single(p=>p.isActiveAndEnabled);
            var lab=player.skills.lab;
            Need(lab && lab.xrHandsSource && lab.profiles.Any(p=>p && p.picoRuleVariant),"chapter missing bound lab and variants");
            var extractor=(SealFeatureExtractor)extractorField.GetValue(lab);
            var history=new Dictionary<string,string>();
            var bResults=new Dictionary<string,string>();
            var differentAC=new List<string>(); var differentBC=new List<string>();
            foreach(char mode in new[]{'A','B','C','A'}){
                bool v2=mode=='B'; bool law=mode=='C';
                var lawFlag=Path.Combine(stamp,"pico-law-only.enable");
                if(law) File.WriteAllText(lawFlag,"C");else if(File.Exists(lawFlag)) File.Delete(lawFlag);
                if(v2 || law) File.WriteAllText(flag,"B"); else if(File.Exists(flag)) File.Delete(flag);
                SealRuleAB.ReadForOfflineCheck(stamp);
                Need(v2==SealRuleAB.UseV2 && law==SealRuleAB.LawOnly,"startup selection");
                int frames=0,continued=0;
                foreach(string fixture in Directory.GetFiles(data,"*.jsonl").Where(p=>new FileInfo(p).Length>0).OrderBy(p=>p)){
                    lab.SetTestMode(false);
                    var oldE=new CurrentSealFeatureExtractor();var newE=new FrozenSealFeatureExtractor();
                    var lawR=new ReferenceLawRecognizer(); var oldR=new CurrentSealRecognizer();var newR=new FrozenSealRecognizer();
                    var f=new List<SealFeature>(); var trace=new List<string>();
                    foreach(var frame in SealRecording.Read(fixture)){
                        frameProperty.SetValue(lab,frame);
                        extractor.Extract(frame,lab.Features,true);
                        evaluate.Invoke(lab,new object[]{frame.time,true});
                        bool pair=frame.left.connected && frame.left.tracked && frame.left.fresh && frame.right.connected && frame.right.tracked && frame.right.fresh &&
                            Math.Abs(frame.left.observedAt-frame.right.observedAt)<=SealFeatureExtractor.MaximumHandSkew;
                        List<SealScore> refScores;SealProfile recognized;SealRecognitionState state;
                        if(v2){newE.Extract(frame,f,true);newR.Update(lab.profiles,f,frame.time,pair,lab.minimumScoreMargin,frame.left,lab.staleAfterSeconds,true,frame);
                            refScores=newR.Scores;recognized=newR.Recognized;state=newR.State;}
                        else if(law){oldE.Extract(frame,f,true);lawR.Update(lab.profiles,f,frame.time,pair,lab.minimumScoreMargin,frame.left,lab.staleAfterSeconds,true,frame);
                            refScores=lawR.Scores;recognized=lawR.Recognized;state=lawR.State;}
                        else {oldE.Extract(frame,f,true);oldR.Update(lab.profiles,f,frame.time,pair,lab.minimumScoreMargin,frame.left,lab.staleAfterSeconds,true,frame);
                            refScores=oldR.Scores;recognized=oldR.Recognized;state=oldR.State;}
                        Need(lab.Features.Count==f.Count && lab.RecognitionState==state && lab.Recognized==recognized && lab.Scores.Count==refScores.Count,"reference mismatch "+fixture+" "+frame.time);
                        for(int i=0;i<refScores.Count;i++){
                            var x=lab.Scores[i];var y=refScores[i];
                            Need(x.profile==y.profile && x.score.Equals(y.score) && x.coverage.Equals(y.coverage) && x.passes==y.passes && x.picoContinuingPose==y.picoContinuingPose,"score mismatch");
                            if(x.picoContinuingPose)continued++;
                            if(law && x.profile.sealName!="律印"){
                                var baseScore=CurrentSealScorer.Evaluate(x.profile,f,true);
                                Need(x.score.Equals(baseScore.score) && x.coverage.Equals(baseScore.coverage) && !x.picoContinuingPose,"non-law score changed");
                            }
                        }
                        trace.Add((lab.Recognized?lab.Recognized.sealName:"-")+"/"+lab.RecognitionState+"/"+string.Join(",",lab.Scores.Select(s=>s.score.ToString("R",System.Globalization.CultureInfo.InvariantCulture))));
                        frames++;
                    }
                    string seq=string.Join("|",trace);
                    if(history.TryGetValue(fixture,out string baseline)){
                        if(v2){bResults[fixture]=seq;if(seq!=baseline)seenChanged++;}
                        if(law){if(seq!=baseline)differentAC.Add(Path.GetFileName(fixture));if(seq!=bResults[fixture])differentBC.Add(Path.GetFileName(fixture));}
                        if(!v2 && !law) Need(seq==baseline,"A not reproducible");
                    } else history[fixture]=seq;
                }
                check.Add($"{scenePath} mode={mode} reference={(law?"frozenLaw":v2?"frozenV2":"formalCurrent")} matchedFrames={frames} continuingScores={continued} actualSkillControllerLab={lab.name}");
                File.WriteAllLines(Path.Combine(Evidence,"route-verification.txt"),check);
            }
            Need(differentAC.Count>0 && differentBC.Count>0,"need A-C and B-C differentiators");
            check.Add("C differs from A: "+string.Join(",",differentAC)+"; C differs from B: "+string.Join(",",differentBC));
        }
        Need(seenChanged>0,"controls do not distinguish modes");
        check.Add("A/B differing test traces="+seenChanged);
        File.WriteAllLines(Path.Combine(Evidence,"route-verification.txt"),check);
    }
}
