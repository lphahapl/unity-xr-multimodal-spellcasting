using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SealLab;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR;

public static class Drafts
{
    static readonly string[] Names={"规印","矩印","律印","衡印","准印","绳印"};
    [Serializable] public class Input {public string id,file,label,alter;}
    [Serializable] public class Plan {public Input[] inputs;}
    [Serializable] public class Output
    {
        public string input,mode;public bool pico;public int frames,ambiguous;
        public List<string> transitions=new();public List<double> atMs=new();
        public float juPeak,zhunPeak;public int juPass,zhunPass;
    }
    [Serializable] public class Draft
    {
        public string name;public int matching,accepted;public List<FeatureRule> rules;
    }
    public static void Run()
    {
        try
        {
            var displays=new List<XRDisplaySubsystem>();SubsystemManager.GetSubsystems(displays);
            if(displays.Any(d=>d.running))throw new Exception("Active XR");
            string path=Environment.GetEnvironmentVariable("PICO_DRAFT_PLAN"),dir=Path.GetDirectoryName(path);
            var inputs=JsonUtility.FromJson<Plan>(File.ReadAllText(path)).inputs;
            var profiles=Names.Select(n=>AssetDatabase.LoadAssetAtPath<SealProfile>("Assets/CurrentProfiles/"+n+".asset")).ToArray();
            var copies=profiles.Select(p=>UnityEngine.Object.Instantiate(p)).ToArray();
            foreach(var pair in new[]{("ju-latest","矩印"),("zhun-latest","准印")})
            {
                var clip=inputs.Single(t=>t.id==pair.Item1);
                var asset=copies.Single(p=>p.sealName==pair.Item2);
                var draft=SealTemplateFromRecording.Build(SealRecording.Read(clip.file),pair.Item2,asset.handMode);
                if(draft.error!=null)throw new Exception(draft.error);
                asset.rules=draft.rules;asset.calibrated=false;
                File.WriteAllText(Path.Combine(dir,pair.Item2+"-rules.json"),
                    JsonUtility.ToJson(new Draft{name=pair.Item2,matching=draft.matchingFrames,accepted=draft.acceptedFrames,rules=draft.rules},true));
                string dst="Assets/DraftAuditGenerated/"+pair.Item2+".asset";
                if(!AssetDatabase.IsValidFolder("Assets/DraftAuditGenerated"))AssetDatabase.CreateFolder("Assets","DraftAuditGenerated");
                var fileAsset=AssetDatabase.LoadAssetAtPath<SealProfile>(dst);
                if(fileAsset){EditorUtility.CopySerialized(asset,fileAsset);EditorUtility.SetDirty(fileAsset);}
                else {fileAsset=UnityEngine.Object.Instantiate(asset);AssetDatabase.CreateAsset(fileAsset,dst);}
                AssetDatabase.SaveAssets();
                File.Copy(dst,Path.Combine(dir,pair.Item2+"-未确认草稿.asset"),true);
                asset.calibrated=true;
            }
            var earlyCopies=copies.Select(p=>UnityEngine.Object.Instantiate(p)).ToArray();
            var early=SealTemplateFromRecording.Build(SealRecording.Read(inputs.Single(t=>t.id=="ju-earlier").file),"矩印");
            var failed=SealTemplateFromRecording.Build(SealRecording.Read(inputs.Single(t=>t.id=="no-track").file),"矩印");
            if(early.error!=null || failed.error==null)throw new InvalidOperationException("unexpected early/empty segment");
            File.WriteAllText(Path.Combine(dir,"empty-segment.txt"),failed.error);
            earlyCopies.Single(p=>p.sealName=="矩印").rules=early.rules;
            var output=new List<string>();
            foreach(bool pico in new[]{false,true})
            foreach(string mode in new[]{"current","two-drafts","earlier-ju-comparison"})
            foreach(var input in inputs)
            {
                var active=(mode=="current"?profiles:mode=="two-drafts"?copies:earlyCopies).Where(p=>p.calibrated).ToArray();
                var frames=SealRecording.Read(input.file);
                var ex=new SealFeatureExtractor();var rec=new SealRecognizer();var feats=new List<SealFeature>();
                var o=new Output{input=input.id,pico=pico,mode=mode,frames=frames.Count};
                string prev="";
                foreach(var f in frames)
                {
                    Modify(f,input.alter);
                    ex.Extract(f,feats,pico);
                    bool pair=f.left.connected&&f.right.connected&&f.left.tracked&&f.right.tracked&&f.left.fresh&&f.right.fresh&&
                        Math.Abs(f.left.observedAt-f.right.observedAt)<=SealFeatureExtractor.MaximumHandSkew;
                    rec.Update(active,feats,f.time,pair,.05f,f.left,pico:pico,pairFrame:f);
                    string k=rec.Recognized?rec.Recognized.sealName:"";
                    if(k!=prev){o.transitions.Add(k);o.atMs.Add(Math.Round((f.time-frames[0].time)*1000,1));prev=k;}
                    if(rec.State==SealRecognitionState.Ambiguous)o.ambiguous++;
                    foreach(var s in rec.Scores)
                    {
                        if(s.profile.sealName=="矩印"){o.juPeak=Math.Max(o.juPeak,s.score);if(s.passes)o.juPass++;}
                        if(s.profile.sealName=="准印"){o.zhunPeak=Math.Max(o.zhunPeak,s.score);if(s.passes)o.zhunPass++;}
                    }
                }
                output.Add(JsonUtility.ToJson(o));
            }
            File.WriteAllLines(Path.Combine(dir,"replay.jsonl"),output);
            Debug.Log("Draft review completed, running XR=0; rows="+output.Count);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e); EditorApplication.Exit(1);}
    }
    static void Modify(SealFrame f,string op)
    {
        if(string.IsNullOrEmpty(op))return;
        var l=f.left.joints[1].position;var r=f.right.joints[1].position;
        if(op=="separate")
        {
            var d=(r-l).normalized*.22f;
            for(int i=0;i<f.right.joints.Length;i++)f.right.joints[i].position+=d;
        }
        else if(op=="reverse-z")
        {
            float d=l.z-r.z;
            for(int i=0;i<f.right.joints.Length;i++){f.left.joints[i].position-=Vector3.forward*d;f.right.joints[i].position+=Vector3.forward*d;}
        }
        else if(op=="pitch-180")
        {
            var q=Quaternion.AngleAxis(180,Vector3.right);var center=(l+r)/2;
            foreach(var h in new[]{f.left,f.right})for(int i=0;i<h.joints.Length;i++)
            {
                var p=h.joints[i];p.position=center+q*(p.position-center);p.rotation=q*p.rotation;h.joints[i]=p;
            }
        }
        else throw new ArgumentOutOfRangeException(nameof(op),op);
    }
}
