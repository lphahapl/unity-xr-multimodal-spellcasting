using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SealLab;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR;

public static class Calibrate
{
    static readonly string[] Names = { "规印","矩印","律印","衡印","准印","绳印" };
    static readonly string[] Targets = { "矩印","准印" };
    const string Generated = "Assets/InitialCalibration";
    static PicoSealEvidence Group(params string[] ids) => new PicoSealEvidence {anyOf=ids};

    static void Fit(SealProfile profile, string stableFile)
    {
        var draft=SealTemplateFromRecording.Build(SealRecording.Read(stableFile),profile.sealName,profile.handMode);
        if(draft.error!=null) throw new InvalidDataException(draft.error);
        var measured=draft.rules.ToDictionary(r=>r.featureId);
        profile.rules=new List<FeatureRule>();
        void Use(string id,float weight,float pad,float tolerance)
        {
            var r=measured[id];
            profile.rules.Add(new FeatureRule{featureId=id,min=r.min-pad,max=r.max+pad,tolerance=tolerance,weight=weight});
        }
        bool clasp=profile.sealName=="矩印";
        foreach(var side in new[]{"L","R"})
            foreach(var finger in clasp?new[]{"Index","Middle","Ring","Max"}:new[]{"Index","Middle"})
                Use(side+"."+finger+".Curl",clasp?1.25f:1f,6,22);
        Use("Both.WristDistance",clasp?6:2,.009f,.024f);
        Use("Both.PalmAngle",clasp?4:5,6,18);
        Use("Both.IndexDirectionAngle",clasp?4:6,7,22);
        var evidence=new List<PicoSealEvidence>{
            Group("L.Index.Curl","L.Middle.Curl"),Group("R.Index.Curl","R.Middle.Curl"),
            Group("Both.IndexDirectionAngle","Both.PalmAngle") };
        if(clasp)
        {
            Use("Both.IndexTipDistance",3,.008f,.025f);
            Use("Both.MiddleTipDistance",3,.008f,.025f);
            Use("Both.ThumbTipDistance",1,.008f,.025f);
            evidence.Add(Group("Both.WristDistance"));
            evidence.Add(Group("Both.IndexTipDistance","Both.MiddleTipDistance"));
        }
        else
        {
            Use("Both.RightWristInLeft.X",1,.010f,.025f);
            Use("Both.RightWristInLeft.Y",12,.005f,.014f);
            profile.rules[profile.rules.Count-1].min-=.024f;
            Use("Both.RightWristInLeft.Z",8,.006f,.015f);
            evidence.Add(Group("Both.RightWristInLeft.Y"));
            evidence.Add(Group("Both.RightWristInLeft.Z"));
            evidence.Add(Group("Both.IndexDirectionAngle"));
        }
        profile.pico=new PicoSealTuning{minimumCoverage=.65f,toleranceMultiplier=1.05f,releaseMargin=.03f,
            evidenceMatch=.45f,evidence=evidence.ToArray()};
        profile.calibrated=true;
        var error=profile.ValidateRules();
        if(!string.IsNullOrEmpty(error))throw new InvalidDataException(error);
    }
    public static void Run()=>Execute(false);
    public static void Verify()=>Execute(true);
    static void Execute(bool verify)
    {
        try
        {
            var displays=new List<XRDisplaySubsystem>();SubsystemManager.GetSubsystems(displays);
            if(displays.Any(d=>d.running))throw new Exception("Active XR");
            string path=Environment.GetEnvironmentVariable("PICO_DRAFT_PLAN"),dir=Path.GetDirectoryName(path);
            var inputs=JsonUtility.FromJson<Drafts.Plan>(File.ReadAllText(path)).inputs;
            var old=Names.Select(n=>AssetDatabase.LoadAssetAtPath<SealProfile>("Assets/CurrentProfiles/"+n+".asset")).ToArray();
            var current=old.Select(p=>UnityEngine.Object.Instantiate(p)).ToArray();
            if(!AssetDatabase.IsValidFolder(Generated))AssetDatabase.CreateFolder("Assets","InitialCalibration");
            foreach(var name in Targets)
            {
                var i=Array.FindIndex(Names,n=>n==name);
                if(verify){current[i]=AssetDatabase.LoadAssetAtPath<SealProfile>("Assets/MergedCalibration/"+name+".asset");if(!current[i]||!current[i].calibrated)throw new Exception("Missing merged asset");continue;}
                Fit(current[i],inputs.Single(x=>x.id==(name=="矩印"?"ju-fit":"zhun-fit")).file);
                var target=Generated+"/"+name+".asset";var asset=AssetDatabase.LoadAssetAtPath<SealProfile>(target);
                if(asset){EditorUtility.CopySerialized(current[i],asset);EditorUtility.SetDirty(asset);}
                else AssetDatabase.CreateAsset(UnityEngine.Object.Instantiate(current[i]),target);
                AssetDatabase.SaveAssets(); File.Copy(target,Path.Combine(dir,name+"-隔离标定.asset"),true);
            }
            var results=new List<string>();
            foreach(bool pico in new[]{false,true})
            foreach(var mode in new[]{"old","calibrated"})
            foreach(var input in inputs.Where(x=>!x.id.EndsWith("-fit")))
            {
                var active=(mode=="old"?old:current).Where(p=>p.calibrated).ToArray();
                var frames=SealRecording.Read(input.file);
                var ex=new SealFeatureExtractor();var rec=new SealRecognizer();var feats=new List<SealFeature>();
                var o=new Drafts.Output{input=input.id,pico=pico,mode=mode,frames=frames.Count};string prev="";
                foreach(var frame in frames)
                {
                    Alter(frame,input.alter);
                    ex.Extract(frame,feats,pico);
                    bool pair=frame.left.connected&&frame.right.connected&&frame.left.tracked&&frame.right.tracked&&frame.left.fresh&&frame.right.fresh&&
                        Math.Abs(frame.left.observedAt-frame.right.observedAt)<=SealFeatureExtractor.MaximumHandSkew;
                    rec.Update(active,feats,frame.time,pair,.05f,frame.left,pico:pico,pairFrame:frame);
                    string k=rec.Recognized?rec.Recognized.sealName:"";
                    if(k!=prev){o.transitions.Add(k);o.atMs.Add(Math.Round((frame.time-frames[0].time)*1000,1));prev=k;}
                    if(rec.State==SealRecognitionState.Ambiguous)o.ambiguous++;
                    foreach(var s in rec.Scores)
                    {
                        if(s.profile.sealName=="矩印"){o.juPeak=Math.Max(o.juPeak,s.score);if(s.passes)o.juPass++;}
                        if(s.profile.sealName=="准印"){o.zhunPeak=Math.Max(o.zhunPeak,s.score);if(s.passes)o.zhunPass++;}
                    }
                }
                results.Add(JsonUtility.ToJson(o));
            }
            File.WriteAllLines(Path.Combine(dir,verify?"verified-replay.jsonl":"cal-replay.jsonl"),results);
            Debug.Log("Calibration replay completed; running XR=0, rows="+results.Count);
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void Move(HandSnapshot hand,Vector3 delta)
    {
        for(int i=0;i<hand.joints.Length;i++)hand.joints[i].position+=delta;
    }
    static void Rotate(HandSnapshot hand,Vector3 pivot,Quaternion q)
    {
        for(int i=0;i<hand.joints.Length;i++)
        {
            var p=hand.joints[i];p.position=pivot+q*(p.position-pivot);p.rotation=q*p.rotation;hand.joints[i]=p;
        }
    }
    static void Alter(SealFrame f,string op)
    {
        if(string.IsNullOrEmpty(op))return;
        var l=f.left.joints[1].position;var r=f.right.joints[1].position;
        var mid=(l+r)/2;
        if(op.StartsWith("separate")||op=="walk-fist")
        {
            float d=op=="separate7"?.07f:op=="separate12"?.12f:.22f;Move(f.right,(r-l).normalized*d);
            if(op=="walk-fist"){var v=Vector3.forward*Mathf.Sin((float)f.time*3)*.15f;Move(f.left,v);Move(f.right,v);}
        }
        else if(op.StartsWith("reverse-z"))
        {
            var d=Vector3.forward*(l.z-r.z);Move(f.left,-d);Move(f.right,d);
            if(op=="reverse-z-yaw")Alter(f,"yaw90");
        }
        else if(op.StartsWith("yaw")||op=="pitch-180")
        {
            var q=op=="pitch-180"?Quaternion.AngleAxis(180,Vector3.right):Quaternion.AngleAxis(op=="yaw90"?90:-130,Vector3.up);
            Rotate(f.left,mid,q);Rotate(f.right,mid,q);
        }
        else if(op=="neutral-palms")
        {
            var leftForward=f.left.joints[10].position-f.left.joints[7].position;
            var rightForward=f.right.joints[10].position-f.right.joints[7].position;
            var ln=Vector3.Cross(f.left.joints[7].position-l,f.left.joints[22].position-l);
            var rn=-Vector3.Cross(f.right.joints[7].position-r,f.right.joints[22].position-r);
            var q=Quaternion.LookRotation(leftForward,ln)*Quaternion.Inverse(Quaternion.LookRotation(rightForward,rn));
            Rotate(f.right,r,q); Move(f.right,(r-l).normalized*.10f);
        }
        else if(op=="parallel")
        {
            var leftDir=f.left.joints[10].position-f.left.joints[7].position;
            var rightDir=f.right.joints[10].position-f.right.joints[7].position;
            Rotate(f.right,r,Quaternion.FromToRotation(rightDir,leftDir));
        }
        else if(op=="lose-one"||op=="left-only-open"){f.right.tracked=false;f.right.fresh=false;}
        else if(op=="lose-pinky"){f.right.jointValid[25]=false;f.right.highConfidence=false;}
        else throw new ArgumentOutOfRangeException(nameof(op),op);
    }
}
