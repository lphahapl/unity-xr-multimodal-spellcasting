using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SealCombat;
using NarutoVR.SealLab;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR;

public sealed class ComparisonEffect : SkillEffectDefinition { }

public static class Compare
{
    const string Root = "D:/UnityProjects/NarutoVR-PICO/Tools/Validation/Evidence/PicoSealCalibration1128/tuning";
    [Serializable] public class Trial
    {
        public string id, split, role, file, following, expected, modification, voice;
        public double start, enter, hold, cover, reveal, nearMiss, exit, end;
        public bool window, mouth, measureTarget;
    }
    [Serializable] public class Plan { public string[] variants; public Trial[] trials; }
    [Serializable] public class Event
    {
        public string key;
        public double milliseconds;
    }
    [Serializable] public class PhaseStats
    {
        public int frames, freshLeft, partialLeft, missingKey, contraryKey, insufficientCoverage, belowEntry, passed;
        public int[] invalidJoints = new int[26];
        public double firstPassingMs = -1;
    }
    [Serializable] public class Output
    {
        public string trial, split, variant, expected;
        public int frames, left, right, pair, ambiguous;
        public double targetFirstPassingMs=-1;
        public List<Event> targetThresholdEdges=new();
        public List<Event> recognized = new(), confirmed = new(), skills = new(), labTransitions = new();
        public List<float> peak = new();
        public List<string> targetRuleIds = new();
        public int[] holdEvidenceRejects, holdUnavailable;
        public int holdFresh, holdShapeRejected, holdLowScore, holdCoverage, holdMissing, holdContrary, holdPassed;
        public PhaseStats[] heng = {new(),new(),new(),new(),new(),new(),new()};
    }
    static readonly string[] Names = { "律印", "规印", "衡印", "矩印", "准印", "绳印" };
    [Serializable] sealed class FieldRule { public string feature; public float min,max; }
    [Serializable] sealed class FieldShape { public string name; public FieldRule[] rules; public bool fourFinger; public float maxGap,maxSpread; }
    [Serializable] sealed class FieldFile { public FieldShape[] shapes; }
    static FieldFile fieldFile;

    static bool UsesFieldShape(string variant,string seal)
    {
        if (!variant.Contains("field-")) return false;
        return (seal=="规印" && variant.Contains("gui")) || (seal=="矩印" && variant.Contains("ju")) ||
            (seal=="准印" && variant.Contains("zhun")) ||
            (variant.Contains("trio") && (seal=="规印" || seal=="矩印" || seal=="准印"));
    }
    static void FieldPose(SealProfile profile,FieldShape s)
    {
        profile.rules=s.rules.Select(r=>new FeatureRule{featureId=r.feature,min=r.min,max=r.max,tolerance=.00001f,weight=1,required=true}).ToList();
        profile.requireFourFingersTogether=s.fourFinger;
        profile.maximumFourFingerGap=s.maxGap;profile.maximumFourFingerAxisSpread=s.maxSpread;
        profile.pico=new PicoSealTuning{minimumCoverage=1,toleranceMultiplier=1,evidenceMatch=1,releaseMargin=0,
            evidence=s.rules.Select(r=>new PicoSealEvidence{anyOf=new[]{r.feature}}).ToArray()};
    }
    static void CopyShape(SealProfile target, SealProfile source)
    {
        target.rules=source.rules;target.pico=source.pico;
        target.requireFourFingersTogether=source.requireFourFingersTogether;
        target.maximumFourFingerGap=source.maximumFourFingerGap;target.maximumFourFingerAxisSpread=source.maximumFourFingerAxisSpread;
    }

    public static void Run()
    {
        try
        {
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            if (displays.Any(d => d.running)) throw new InvalidOperationException("XR display running");
            string planPath = Environment.GetEnvironmentVariable("PICO_COMPARE_PLAN") ?? Root+"/offline.json";
            var plan = JsonUtility.FromJson<Plan>(File.ReadAllText(planPath));
            string resultPath = Path.ChangeExtension(planPath, "results.jsonl");
            var defs = new[] { "规印加持", "飞炎术", "火球术", "龙火之术" }
                .Select(n=>AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Recipes/"+n+".asset")).ToArray();
            if (defs.Any(d=>!d)) throw new InvalidOperationException("Missing gameplay recipe");
            foreach (var d in defs) d.effectDefinition=ScriptableObject.CreateInstance<ComparisonEffect>();
            var rows = new List<string>();
            foreach (var variant in plan.variants)
            {
                bool fiveShapeSet=variant.StartsWith("five-");
                string folder=variant=="r41-templates"?"Assets/R41Profiles/":"Assets/CurrentProfiles/";
                var profiles = Names.Select(n=>AssetDatabase.LoadAssetAtPath<SealProfile>((fiveShapeSet && (n=="矩印"||n=="准印")?"Assets/MergedCalibration/":folder)+n+".asset"))
                    .Where(p=>p && p.calibrated).Select(p=>UnityEngine.Object.Instantiate(p)).ToArray();
                if(profiles.Length!=(fiveShapeSet?5:4)) throw new InvalidOperationException("Unexpected active profile count");
                string tuning=fiveShapeSet?variant.Substring(5):variant;
                if(tuning!="baseline" && tuning!="r41-templates") Configure(tuning,profiles);
                if(profiles.Any(p=>p.ValidateRules()!=null)) throw new InvalidOperationException("Invalid profile variant "+variant);
                foreach(var trial in plan.trials)
                    rows.Add(JsonUtility.ToJson(RunTrial(trial,variant,profiles,defs)));
                foreach(var p in profiles) UnityEngine.Object.DestroyImmediate(p);
            }
            File.WriteAllLines(resultPath,rows);
            Debug.Log("PICO Compare PASS run, XR displays running=0; rows="+rows.Count+" file="+resultPath);
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }

    static void Configure(string variant, SealProfile[] profiles)
    {
        if (variant.StartsWith("field-"))
        {
            if (variant.Contains("heng")) Configure("heng-local-fallback",profiles);
            if (variant.Contains("wrist")) Configure("lv-wrist",profiles);
            fieldFile??=JsonUtility.FromJson<FieldFile>(File.ReadAllText(Root+"/field-shapes.json"));
            foreach (var s in fieldFile.shapes)
                if (UsesFieldShape(variant,s.name)) FieldPose(profiles.Single(p=>p.sealName==s.name),s);
            return;
        }
        if (variant == "heng-local-fallback" || variant == "wrist-heng-fallback")
        {
            Configure("heng-local",profiles);
            if (variant == "wrist-heng-fallback") Configure("lv-wrist",profiles);
            var h=profiles.Single(p=>p.sealName=="衡印");
            // Flexion uses the measured proximal rotation; evaluate it only if distal thumb curl is unavailable.
            var flex=h.rules.Single(r=>r.featureId=="L.Thumb.Flexion");
            h.rules.Remove(flex);
            flex.weight=1;
            h.pico.additionalRules=h.pico.additionalRules.Concat(new[] {
                new PicoSealAlternative { onlyIfMissing="L.Thumb.Curl", rule=flex }
            }).ToArray();
            var thumb=h.pico.evidence.Single(g=>g.anyOf.Contains("L.Thumb.Curl"));
            thumb.anyOf=new[]{"L.Thumb.Curl","L.Thumb.Flexion"};
            return;
        }
        if (variant == "lv-wrist" || variant == "wrist-heng-local")
        {
            if (variant == "wrist-heng-local") Configure("heng-local", profiles);
            // Isolate the close end that rejects P02 even with both index evidence groups present.
            SetRange(profiles.Single(p => p.sealName == "律印"), "Both.WristDistance", .052f, .09217322f);
            return;
        }
        if (variant == "lv-proximal")
        {
            var lv = profiles.Single(p => p.sealName == "律印");
            Configure("lv-geometry", profiles);
            // Test a corroborated one-clear-index pattern only when both hands and their relative pose are measured.
            FeatureRule Rule(string id, float low, float high, float tolerance, float weight) =>
                new FeatureRule { featureId=id, min=low, max=high, tolerance=tolerance, weight=weight };
            var rules = lv.rules.ToList();
            foreach (var r in rules)
            {
                if (r.featureId == "L.Index.Curl" || r.featureId == "R.Index.Curl") r.weight = 1;
                if (r.featureId == "Both.IndexTipDistance" || r.featureId == "Both.IndexDirectionAngle") r.weight = .5f;
                if (r.featureId == "Both.ThumbTipDistance") { r.min=.012f; r.max=.052f; r.weight=2; }
                if (r.featureId == "Both.RightWristInLeft.Y") { r.min=-.089f; r.max=-.043f; r.weight=2; }
            }
            rules.Add(Rule("L.Index.ProximalBend",0,17,18,1.5f));
            rules.Add(Rule("R.Index.ProximalBend",0,17,18,1.5f));
            rules.Add(Rule("Both.IndexProximalDirectionAngle",10,75,18,2));
            lv.rules=rules;
            lv.pico.additionalRules=Array.Empty<PicoSealAlternative>();
            PicoSealEvidence Group(params string[] ids) => new PicoSealEvidence { anyOf=ids };
            lv.pico.evidence=new[] { Group("Both.WristDistance"), Group("Both.RightWristInLeft.Y"),
                Group("Both.PalmAngle"), Group("Both.ThumbTipDistance"), Group("Both.IndexProximalDirectionAngle"),
                Group("L.Index.ProximalBend","R.Index.ProximalBend"), Group("L.Index.Curl","R.Index.Curl") };
            return;
        }
        if (variant == "lv-geometry" || variant == "heng-local" || variant == "paired-geometry" || variant == "paired-hysteresis")
        {
            if (variant != "heng-local")
            {
                var lv = profiles.Single(p => p.sealName == "律印");
                // Preserve both index chains and the wrist and fingertip evidence groups.
                SetRange(lv, "Both.WristDistance", .052f, .093f);
                SetRange(lv, "Both.PalmAngle", 137f, 172f);
                SetRange(lv, "Both.IndexTipDistance", .007f, .042f);
                SetRange(lv, "Both.IndexDirectionAngle", 16f, 60f);
                SetRange(lv, "L.Index.Curl", 176f, 194f);
                SetRange(lv, "R.Index.Curl", 176f, 192f);
                SetRange(lv, "L.Middle.Curl", 176f, 202f);
                if (variant == "paired-hysteresis") lv.pico.releaseMargin = .08f;
            }
            if (variant != "lv-geometry")
            {
                var heng = profiles.Single(p => p.sealName == "衡印");
                SetRange(heng, "L.Thumb.Curl", 220f, 235f);
                SetRange(heng, "L.Index.Flexion", 178f, 192f);
                SetRange(heng, "L.Middle.Flexion", 182f, 200f);
                SetRange(heng, "L.Ring.Flexion", 179f, 196f);
                SetRange(heng, "L.Max.Flexion", 176f, 194f);
                foreach (var r in heng.rules)
                {
                    if (r.featureId == "L.Thumb.Curl") r.weight = 3;
                    if (r.featureId == "L.Thumb.Flexion" || r.featureId == "L.Thumb.Abduction" ||
                        r.featureId.EndsWith(".Opposition")) r.weight *= .25f;
                }
                // Distinguish an ordinary open hand from the extended-finger seal by positive thumb curl.
                heng.pico.evidence = heng.pico.evidence.Concat(new[] {
                    new PicoSealEvidence { anyOf = new[] { "L.Thumb.Curl" } }
                }).ToArray();
                if (variant == "paired-hysteresis") heng.pico.releaseMargin = .07f;
            }
            return;
        }
        if(variant.StartsWith("heng-"))
        {
            var h=profiles.Single(p=>p.sealName=="衡印");
            if(variant=="heng-hold110") h.holdSeconds=.11f;
            else if(variant=="heng-entry78"){ h.threshold=.78f; h.pico.releaseMargin=.02f; }
            else if(variant=="heng-shape") foreach(var rule in h.rules)
            {
                if(rule.featureId.Contains(".Thumb.") || rule.featureId.EndsWith(".Opposition")) rule.weight*=.5f;
                if(rule.featureId=="L.Index.Flexion" || rule.featureId=="L.Middle.Flexion") rule.weight*=1.5f;
            }
            else throw new ArgumentException(variant);
            return;
        }
        if(variant!="shape-weight" && variant!="metric-tolerance" && variant!="wrist-and-tip") throw new ArgumentException(variant);
        foreach(var p in profiles)
        foreach(var r in p.rules.Where(r=>r.weight>0))
        {
            string id=r.featureId;
            if(variant=="shape-weight")
            {
                // One unreliable thumb can affect four opposition measures on the same hand.
                if(p.sealName=="规印" || p.sealName=="衡印")
                {
                    if(id.EndsWith(".Opposition") || id.Contains(".Thumb.")) r.weight*=.5f;
                    if(id.EndsWith("Index.Flexion") || id.EndsWith("Middle.Flexion")) r.weight*=1.5f;
                }
                if(p.sealName=="律印")
                {
                    if(id=="Both.MiddleTipDistance") r.weight*=.5f;
                    if(id=="Both.PalmAngle") r.weight*=1.2f;
                }
            }
            else
            {
                // Test physical-size/placement sensitivity separately from finger direction evidence.
                if((p.sealName=="规印" || p.sealName=="律印") &&
                   (id=="Both.WristDistance" || id.StartsWith("Both.RightWristInLeft.") ||
                    id=="Both.MiddleTipDistance" || id=="Both.IndexTipDistance")) r.tolerance+=.010f;
                if(p.sealName=="衡印" && id.EndsWith(".Opposition")) r.tolerance+=.005f;
                if(variant=="wrist-and-tip" && p.sealName=="规印" &&
                   (id=="Both.WristDistance" || id.StartsWith("Both.RightWristInLeft."))) r.tolerance+=.012f;
            }
        }
        if(variant=="wrist-and-tip")
        {
            var gui=profiles.Single(p=>p.sealName=="规印");
            gui.pico.evidence=gui.pico.evidence.Concat(new[]{new PicoSealEvidence{anyOf=new[]{"Both.IndexTipDistance","Both.MiddleTipDistance"}}}).ToArray();
        }
    }

    static void SetRange(SealProfile p, string id, float low, float high)
    {
        var rule = p.rules.Single(r => r.featureId == id && r.weight > 0);
        rule.min = low;
        rule.max = high;
    }

    static Output RunTrial(Trial t,string variant,SealProfile[] profiles,SkillDefinition[] defs)
    {
        var result=new Output{trial=t.id,variant=variant,expected=t.expected,split=t.split};
        var frames=string.IsNullOrEmpty(t.file)?new List<SealFrame>():SealRecording.Read(t.file);
        if(t.window) frames.RemoveAll(f=>f.time<t.start || f.time>=t.end);
        if(!string.IsNullOrEmpty(t.following))
        {
            var next=SealRecording.Read(t.following);
            double delta=frames.Last().time+.045-next[0].time;
            foreach(var f in next)
            {
                f.time+=delta; f.left.observedAt+=delta; f.right.observedAt+=delta;
                f.left.version+=1000000; f.right.version+=1000000;
            }
            frames.AddRange(next);
        }
        if(frames.Count==0) return result;
        var extractor=new SealFeatureExtractor(); var recognizer=new SealRecognizer();
        var features=new List<SealFeature>();
        var fallbacks=new List<(SealProfile profile,SealProfile exact,SealProfile baseline)>();
        if (variant.Contains("field-") && variant.Contains("missing"))
            foreach (var profile in profiles.Where(p => UsesFieldShape(variant,p.sealName)))
            {
                string folder=profile.sealName=="规印"?"Assets/CurrentProfiles/":"Assets/MergedCalibration/";
                fallbacks.Add((profile,UnityEngine.Object.Instantiate(profile),AssetDatabase.LoadAssetAtPath<SealProfile>(folder+profile.sealName+".asset")));
            }
        var engine=new SkillMatchEngine(defs);
        double origin=t.window?t.start:frames[0].time, now=origin;
        Event Mark(string key,double time)=>new Event{key=key,milliseconds=Math.Round((time-origin)*1000,1)};
        engine.SealConfirmed+=(k,time)=>result.confirmed.Add(Mark(k,time));
        engine.IsCastConditionMet=d=>t.mouth;
        engine.TryActivate=d=>{result.skills.Add(Mark(d.skillId,now));return true;};
        double command=origin-.001;
        engine.Tick(command);
        if(!string.IsNullOrEmpty(t.voice))
        {
            engine.Voice(t.voice,command,command);
            if(!engine.HasPendingCast) throw new InvalidOperationException("Unarmed recipe "+t.voice);
        }
        SealProfile prior=null;
        double lastLeft=-1,lastRight=-1; int leftVersion=-1,rightVersion=-1;
        bool? previousThreshold=null;
        var peaks=Names.Select(_=>0f).ToArray();
        foreach(var f in frames)
        {
            now=f.time;
            Alter(f,t.modification);
            extractor.Extract(f,features,true);
            if (variant.Contains("field-"))
            {
                foreach(var hand in new[]{(f.left,"L"),(f.right,"R")})
                {
                    var snap=hand.Item1;
                    bool ok=snap.tracked && snap.fresh && snap.jointValid[5] && snap.jointValid[7] && snap.jointValid[10] && snap.jointValid[22];
                    features.Add(new SealFeature(hand.Item2+".ThumbIndexSpanM","m",
                        Vector3.Distance(snap.joints[10].position,snap.joints[5].position),ok,ok));
                }
                foreach (var (profile,exact,baseline) in fallbacks)
                {
                    // Keep the original profile usable on its existing missing-joint cases. Contrary measured shapes use the new gates.
                    bool missing=exact.rules.Any(rule=>!features.Exists(x=>x.id==rule.featureId && x.valid && x.highConfidence));
                    CopyShape(profile,missing?baseline:exact);
                }
            }
            bool l=f.left.connected && f.left.tracked && f.left.fresh;
            bool r=f.right.connected && f.right.tracked && f.right.fresh;
            bool pair=l && r && Math.Abs(f.left.observedAt-f.right.observedAt)<=SealFeatureExtractor.MaximumHandSkew;
            bool currentL=NarutoVR.SealLab.SealLab.IsCurrentHand(f.left,now,.12);
            bool currentR=NarutoVR.SealLab.SealLab.IsCurrentHand(f.right,now,.12);
            result.frames++;if(currentL)result.left++;if(currentR)result.right++;if(pair && currentL && currentR)result.pair++;
            if(t.measureTarget && now>=t.enter && now<t.nearMiss)
            {
                var target=Array.Find(profiles,p=>p.sealName==t.expected);
                bool leftAdvanced=currentL && f.left.version!=leftVersion && f.left.observedAt>lastLeft;
                bool rightAdvanced=currentR && f.right.version!=rightVersion && f.right.observedAt>lastRight;
                if(target && leftAdvanced && (target.handMode==SealHandMode.LeftOnly || (rightAdvanced && pair)))
                {
                    var measurement=SealScorer.Evaluate(target,features,true);
                    if (now >= t.hold+.3 && now < Math.Min(t.hold+2.1,t.cover) && variant=="five-baseline")
                    {
                        if (result.holdEvidenceRejects==null)
                        {
                            result.targetRuleIds=target.rules.Where(x=>x.weight>0).Select(x=>x.featureId).ToList();
                            result.holdEvidenceRejects=new int[result.targetRuleIds.Count];
                            result.holdUnavailable=new int[result.targetRuleIds.Count];
                        }
                        result.holdFresh++;
                        if (measurement.passes) result.holdPassed++;
                        if (measurement.fourFingerShapeRejected) result.holdShapeRejected++;
                        if (measurement.picoEvidenceUnobserved) result.holdMissing++;
                        else if (measurement.picoEvidenceMissing) result.holdContrary++;
                        if (measurement.coverage<measurement.picoMinimumCoverage) result.holdCoverage++;
                        if (measurement.score<target.threshold) result.holdLowScore++;
                        for (int i=0;i<result.targetRuleIds.Count;i++)
                        {
                            var detail=measurement.details.Find(d=>d.rule.featureId==result.targetRuleIds[i]);
                            if (!detail.available) result.holdUnavailable[i]++;
                            else if (detail.match<target.pico.evidenceMatch) result.holdEvidenceRejects[i]++;
                        }
                    }
                    var stamp=target.handMode==SealHandMode.LeftOnly?f.left.observedAt:Math.Max(f.left.observedAt,f.right.observedAt);
                    var oldest=target.handMode==SealHandMode.LeftOnly?f.left.observedAt:Math.Min(f.left.observedAt,f.right.observedAt);
                    if(measurement.passes && result.targetFirstPassingMs<0 && oldest>=t.enter)
                        result.targetFirstPassingMs=Math.Round((stamp-origin)*1000,3);
                    var coverage=measurement.picoApplied?measurement.picoMinimumCoverage:target.minimumCoverage;
                    bool? above=measurement.coverage>=coverage?measurement.score>=target.threshold:(bool?)null;
                    if(above!=previousThreshold)result.targetThresholdEdges.Add(Mark(above.HasValue?(above.Value?"above":"below"):"unobserved",now));
                    previousThreshold=above;
                }
                else if(!currentL || target && target.handMode!=SealHandMode.LeftOnly && (!currentR || !pair))
                {
                    if(previousThreshold.HasValue)result.targetThresholdEdges.Add(Mark("unobserved",now));
                    previousThreshold=null;
                }
            }
            if(currentL){leftVersion=f.left.version;lastLeft=f.left.observedAt;}
            if(currentR){rightVersion=f.right.version;lastRight=f.right.observedAt;}
            recognizer.Update(profiles,features,now,pair,.05f,f.left,pico:true,pairFrame:f);
            if(recognizer.Recognized && recognizer.Recognized!=prior)
                result.recognized.Add(Mark(recognizer.Recognized.sealName,now));
            if(prior!=recognizer.Recognized)
                result.labTransitions.Add(Mark(recognizer.Recognized?recognizer.Recognized.sealName:"",now));
            prior=recognizer.Recognized;
            if(recognizer.State==SealRecognitionState.Ambiguous) result.ambiguous++;
            foreach(var s in recognizer.Scores)
            {
                int i=Array.IndexOf(Names,s.profile.sealName);
                peaks[i]=Math.Max(peaks[i],s.score);
            }
            var h=recognizer.Scores.Single(score=>score.profile.sealName=="衡印");
            var stats=result.heng[!t.window?2:now<t.enter?0:now<t.hold?1:now<t.cover?2:now<t.reveal?3:now<t.nearMiss?4:now<t.exit?5:6];
            stats.frames++;
            if(currentL)
            {
                stats.freshLeft++;
                if(f.left.jointValid.Any(v=>!v)) stats.partialLeft++;
                for(int j=0;j<f.left.jointValid.Length;j++) if(!f.left.jointValid[j]) stats.invalidJoints[j]++;
                if(h.picoEvidenceUnobserved) stats.missingKey++;
                else if(h.picoEvidenceMissing) stats.contraryKey++;
                else if(h.coverage<h.picoMinimumCoverage) stats.insufficientCoverage++;
                else if(h.score<h.profile.threshold) stats.belowEntry++;
                if(h.passes)
                {
                    stats.passed++;
                    if(stats.firstPassingMs<0) stats.firstPassingMs=(now-origin)*1000;
                }
            }
            engine.Tick(now);engine.Observe(f,recognizer.Scores);
        }
        result.peak=peaks.ToList();
        foreach (var (profile,exact,_) in fallbacks) {CopyShape(profile,exact);UnityEngine.Object.DestroyImmediate(exact);}
        return result;
    }
    static void Alter(SealFrame f,string modification)
    {
        if(string.IsNullOrEmpty(modification))return;
        if(modification=="right-offset-18" || modification=="right-offset-65")
        {
            Vector3 dw=f.right.joints[1].position-f.left.joints[1].position;
            dw=dw.normalized*(modification=="right-offset-18"?.018f:.065f);
            for(int j=0;j<f.right.joints.Length;j++)f.right.joints[j].position+=dw;
            return;
        }
        if(modification=="pinky-spread")
        {
            f.left.joints[25].position+=(f.left.joints[22].position-f.left.joints[7].position).normalized*.035f;
            return;
        }
        if(modification=="left-thumb-tip" || modification=="right-ring-tip" || modification=="left-pinky-tip" || modification=="left-index-tip")
        {
            var h=modification=="right-ring-tip"?f.right:f.left;
            int i=modification=="left-thumb-tip"?5:modification=="right-ring-tip"?20:modification=="left-index-tip"?10:25;
            h.jointValid[i]=false; h.fingerConfidence[i/5-1]=false; h.highConfidence=false;
            return;
        }
        if(modification=="left-index-root")
        {
            f.left.jointValid[7]=false;f.left.fingerConfidence[1]=false;f.left.highConfidence=false;return;
        }
        if(modification=="no-right")
        {
            f.right.tracked=false;f.right.highConfidence=false;f.right.fresh=false;f.right.wristPosesValid=false;
            Array.Clear(f.right.jointValid,0,f.right.jointValid.Length);
            Array.Clear(f.right.fingerConfidence,0,f.right.fingerConfidence.Length);return;
        }
        throw new ArgumentException(modification);
    }
}
