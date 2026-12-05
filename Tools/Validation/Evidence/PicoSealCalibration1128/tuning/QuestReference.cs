using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.XR;
using NarutoVR.SealLab;

public static class QuestReference
{
    [Serializable] class Plan { public Trial[] trials; }
    [Serializable] class Trial { public string id, file, split, modification; }
    [Serializable] class Entry { public string trial; public int frames; public List<string> recognized=new(); public List<double> ms=new(); }
    public static void Run()
    {
        try
        {
            var displays=new List<XRDisplaySubsystem>(); SubsystemManager.GetSubsystems(displays);
            if(displays.Any(d=>d.running)) throw new InvalidOperationException("Active XR display");
            var path=Environment.GetEnvironmentVariable("PICO_COMPARE_PLAN");
            var plan=JsonUtility.FromJson<Plan>(File.ReadAllText(path));
            var profiles=AssetDatabase.FindAssets("t:SealProfile",new[]{"Assets/CurrentProfiles"})
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<SealProfile>)
                .Where(p=>p && p.calibrated).ToArray();
            var output=new List<string>();
            foreach(var t in plan.trials.Where(t=>t.split=="reference-seen"||t.split=="historical-contrast"))
            {
                var frames=SealRecording.Read(t.file);var result=new Entry{trial=t.id,frames=frames.Count};
                var extractor=new SealFeatureExtractor();var features=new List<SealFeature>();var rec=new SealRecognizer();
                SealProfile prior=null;
                foreach(var f in frames)
                {
                    extractor.Extract(f,features);
                    bool pair=f.left.connected && f.left.tracked && f.left.fresh && f.right.connected && f.right.tracked && f.right.fresh &&
                        Math.Abs(f.left.observedAt-f.right.observedAt)<=SealFeatureExtractor.MaximumHandSkew;
                    rec.Update(profiles,features,f.time,pair,.05f,f.left);
                    if(rec.Recognized && rec.Recognized!=prior)
                    {
                        result.recognized.Add(rec.Recognized.sealName); result.ms.Add(Math.Round((f.time-frames[0].time)*1000,1));
                    }
                    prior=rec.Recognized;
                }
                output.Add(JsonUtility.ToJson(result));
            }
            File.WriteAllLines(Path.Combine(Path.GetDirectoryName(path),"quest-reference.results.jsonl"),output);
            Debug.Log("Quest reference comparison XR displays running=0; records="+output.Count);
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
