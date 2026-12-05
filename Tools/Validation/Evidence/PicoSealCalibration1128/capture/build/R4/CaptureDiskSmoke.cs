using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR;
using NarutoVR.SealLab;
using Lab=NarutoVR.SealLab.SealLab;

// Runs the real capture component in Editor Play. Inputs and elapsed boundaries are synthetic.
public static class CaptureDiskSmoke
{
    const string Key="SealCapture.Smoke.Active";
    static BindingFlags NonPublic=BindingFlags.Instance|BindingFlags.NonPublic;
    static FieldInfo F(string name)=>typeof(SealCalibrationSession).GetField(name, NonPublic);
    static void Invoke(SealCalibrationSession s, string method, params object[] args)=>
        typeof(SealCalibrationSession).GetMethod(method, NonPublic).Invoke(s,args);
    static T Read<T>(SealCalibrationSession s, string name)=>(T)F(name).GetValue(s);
    static void Assert(bool ok,string msg){if(!ok)throw new Exception(msg);}
    public static void Run()
    {
        Assert(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SEAL_CAPTURE_EDITOR_OUTPUT")), "editor output missing");
        SessionState.SetInt(Key,1);
        EditorSceneManager.OpenScene("Assets/Scene/PicoSealCapture.unity");
        EditorApplication.EnterPlaymode();
    }
    static void CheckProviderWire(SealCalibrationSession session, Lab lab, string trialFolder)
    {
        string directory = Path.Combine(trialFolder, "provider-wire-synthetic");
        Directory.CreateDirectory(directory);
        var recorder = (SealRecording)F("recorder").GetValue(session);
        recorder.Start(directory);
        var stateType = typeof(SealXRHandsSource).GetNestedType("State", BindingFlags.NonPublic);
        var state = Activator.CreateInstance(stateType, true);
        void Call(string method, params object[] args) => stateType.GetMethod(method).Invoke(state,args);
        var extractor=new SealFeatureExtractor();
        int wrist = SealXRHandsSource.MetaJointIndex(UnityEngine.XR.Hands.XRHandJointID.Wrist);
        Assert(wrist==1, "recorded wrist index");
        using(var output=new StreamWriter(Path.ChangeExtension(recorder.Path, ".features.jsonl")))
        {
            F("features").SetValue(session, output);
            foreach(var name in new []{"unobserved","fresh","repeat","stale","loss","recovered"})
            {
                if(name=="fresh" || name=="recovered")
                {
                    Call("BeginObservation", name=="fresh" ? 2.0 : 4.0);
                    Call("SetJoint", 0, UnityEngine.XR.Hands.XRHandJointTrackingState.None, false,true,true);
                    Call("SetJoint", wrist,UnityEngine.XR.Hands.XRHandJointTrackingState.Pose|UnityEngine.XR.Hands.XRHandJointTrackingState.HighFidelityPose,true,true,true);
                    Call("SetJoint",2,UnityEngine.XR.Hands.XRHandJointTrackingState.WillNeverBeValid,false,true,false);
                    Call("SetJoint",3,UnityEngine.XR.Hands.XRHandJointTrackingState.Pose,false,false,false);
                }
                if(name=="loss") Call("Clear",true);
                bool fresh = name=="fresh" || name=="repeat" || name=="recovered";
                var hand=new HandSnapshot {connected=true,tracked=fresh,fresh=fresh,wristPosesValid=fresh,observedAt=(double)stateType.GetField("observed").GetValue(state),version=(int)stateType.GetField("version").GetValue(state)};
                hand.jointValid[wrist]=fresh; hand.joints[wrist]=Pose.identity;
                var valid=(bool[])stateType.GetField("valid").GetValue(state);
                Call("CopyProviderObservation",hand,true,fresh);
                SealXRHandsSource.ApplyValidity(hand,valid);
                double tick = name=="unobserved"? 1 : name=="fresh"? 2 : name=="repeat"? 2.02 : name=="stale"? 2.16 : name=="loss"? 3 : 4;
                var frame=new SealFrame{source="synthetic offline provider recorder wire check",time=tick,left=hand,right=new HandSnapshot()};
                extractor.Extract(frame,lab.Features,true);
                F("label").SetValue(session,name);
                Invoke(session,"Record",frame);
            }
            recorder.Dispose();
        }
        F("features").SetValue(session,null);
        Debug.Log("CAPTURE_PROVIDER_WIRE_R2 rows=6 folder="+directory);
    }

    [InitializeOnLoadMethod] static void Init(){EditorApplication.update+=Update;}
    static void Update()
    {
        int state=SessionState.GetInt(Key,0);
        if(state>=2 && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            SessionState.EraseInt(Key);
            EditorApplication.Exit(state==2?0:1);
        }
        if(state!=1 || !EditorApplication.isPlaying || Time.frameCount<4 || Time.realtimeSinceStartupAsDouble<5) return;
        var s=UnityEngine.Object.FindFirstObjectByType<SealCalibrationSession>();
        if(!s || !Read<bool>(s,"initialized"))
        {
            if(s && Read<bool>(s,"done"))
            {
                Debug.LogError("Failed to initialize test recorder");
                SessionState.SetInt(Key,3); EditorApplication.ExitPlaymode();
            }
            return;
        }
        try
        {
            var ds=new List<XRDisplaySubsystem>(); SubsystemManager.GetSubsystems(ds);
            Assert(ds.All(d=>!d.running),"XR display unexpectedly active");
            var lab=s.GetComponent<Lab>();
            lab.enabled=false;
            s.enabled=false;
            var frame=new SealFrame{source="SYNTHETIC EDITOR / isolated IO smoke",left=new HandSnapshot(),right=new HandSnapshot()};
            var frameProp=typeof(Lab).GetProperty("Frame");
            frameProp.SetValue(lab,frame);
            var extractor=new SealFeatureExtractor();
            var seconds=(double[])typeof(SealCalibrationSession).GetField("Seconds",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            bool shortMode=Environment.GetEnvironmentVariable("R4_SHORT_CHECK")=="1";
            Assert(shortMode==Read<bool>(s,"cameraCheck"),"wrong capture path");
            bool aborted=false;
            int steps=0;
            while(!Read<bool>(s,"done") && ++steps<1000)
            {
                double now=Time.realtimeSinceStartupAsDouble;
                foreach(var h in new[]{frame.left,frame.right}){h.connected=h.tracked=h.fresh=true; h.observedAt=now; ++h.version;}
                frame.time=now;
                extractor.Extract(frame,lab.Features,true);
                if(!Read<bool>(s,"active"))
                    F("readySince").SetValue(s,now-4);
                else
                {
                    if(!aborted && !shortMode)
                    {
                        Invoke(s,"OnApplicationPause",true); Invoke(s,"OnApplicationPause",false);
                        Assert(!Read<bool>(s,"active"),"pause failed");
                        aborted=true;
                        continue;
                    }
                    int phase=(int)Convert.ToInt32(F("phase").GetValue(s));
                    double duration=(double)typeof(SealCalibrationSession).GetMethod("PhaseDuration",NonPublic).Invoke(s,null);
                    F("phaseStart").SetValue(s,now-duration-.02);
                }
                Invoke(s,"LateUpdate");
            }
            var folder=Read<string>(s,"folder");
            if(!shortMode) Assert(Path.GetFullPath(folder).StartsWith(Path.GetFullPath(Environment.GetEnvironmentVariable("SEAL_CAPTURE_EDITOR_OUTPUT")),StringComparison.OrdinalIgnoreCase),"output escaped sandbox");
            var lines=File.ReadAllLines(Path.Combine(folder,"events.jsonl"));
            Func<string,int> n=action=>lines.Count(l=>l.Contains("\"action\":\""+action+"\""));
            if(shortMode)
            {
                Assert(folder.StartsWith(Environment.GetEnvironmentVariable("SEAL_CAPTURE_EDITOR_DATA"), StringComparison.OrdinalIgnoreCase),"camera check outside private app data");
                Assert(Directory.GetParent(folder).Name=="RgbChecks" && File.Exists(Path.Combine(folder,"request.used")),"short check marker/routing");
                Assert(n("trial-complete")==1 && n("cue")==4 && n("session-complete")==1,"short journal");
                var files=Directory.GetFiles(folder,"hands-*.jsonl").Where(f=>!f.Contains(".features.")).ToArray();
                Assert(files.Length==1 && File.ReadAllLines(files[0]).Length==4,"short pairs");
                Assert(!Directory.EnumerateFiles(folder,"*.jpg",SearchOption.AllDirectories).Any(),"Editor generated false camera images");
                Debug.Log("CAPTURE_SHORT_SMOKE_PASS 12s scheduled, 4 accelerated phases, no XR and zero camera images folder="+folder);
                SessionState.SetInt(Key,2); EditorApplication.ExitPlaymode();return;
            }
            Assert(n("trial-complete")==45 && n("cue")==196 && n("aborted-pause")==1 && n("session-complete")==1, "disk journal trial/cue/interrupt counts");
            var raw=Directory.GetFiles(folder,"hands-*.jsonl").Where(f=>!f.Contains(".features.")).ToArray();
            Assert(raw.Length==46,"trial attempts expected 46");
            int written=0;
            foreach(var f in raw)
            {
                var rows=File.ReadAllLines(f);
                var features=File.ReadAllLines(Path.ChangeExtension(f,".features.jsonl"));
                Assert(features.Length==rows.Length,"raw/feature row count mismatch");
                written+=rows.Length;
                foreach(var line in features)
                    Assert(line.Contains("Both.FourFingerAxisSpread") && line.Contains("Both.FourFingerLateralGap"),"missing four-finger features");
            }
            Assert(written==195,"one sampled frame for each of 195 cue windows");
            CheckProviderWire(s,lab,folder);
            Debug.Log("CAPTURE_DISK_SMOKE_PASS synthetic Editor frames="+written+" trials=45 aborted=1 no_active_XR=1 folder="+folder);
            SessionState.SetInt(Key,2);
        }
        catch(Exception e){ Debug.LogException(e);SessionState.SetInt(Key,3); }
        EditorApplication.ExitPlaymode();
    }
}



