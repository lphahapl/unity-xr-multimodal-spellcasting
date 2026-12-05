using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR;
using Lab = NarutoVR.SealLab.SealLab;
using UObj = UnityEngine.Object;

public static class CaptureVisualQA
{
    const string Key = "PicoSealCalibration.R3.Visual";
    const string Scene = "Assets/Scene/PicoSealCapture.unity";
    const int Width = 1600, Height = 1200;
    static readonly BindingFlags Private = BindingFlags.Instance|BindingFlags.NonPublic;
    static string Output => Environment.GetEnvironmentVariable("SEAL_VISUAL_OUTPUT");

    [Serializable] public class GraphicInfo {
        public string name, element, text, texture, textureAsset;
        public Rect bounds, uv; public int vertices; public float requiredTextHeight, availableTextHeight;
    }
    [Serializable] public class Shot {
        public string file, target, phase, trialKind, guideKey; public int index; public bool guideVisible;
        public List<GraphicInfo> graphics = new List<GraphicInfo>();
    }
    [Serializable] public class Report {
        public string scene, camera, pipeline, graphicsAPI, editorVersion, mode;
        public int width, height, activeDisplays, trials, phaseWindows, holdout;
        public float cameraFov;
        public List<Shot> frames = new List<Shot>();
    }
    static object Get(SealCalibrationSession s,string field)=>s.GetType().GetField(field,Private).GetValue(s);
    static void Set(SealCalibrationSession s,string field,object value)=>s.GetType().GetField(field,Private).SetValue(s,value);
    static void Invoke(SealCalibrationSession s,string method,params object[] args)=>s.GetType().GetMethod(method,Private).Invoke(s,args);
    static void Assert(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }

    public static void Run()
    {
        Assert(!string.IsNullOrEmpty(Output),"output path missing");
        var stand=XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
        Assert(stand && !stand.InitManagerOnStart && stand.Manager.activeLoaders.Count==0,"desktop XR must be disabled");
        var ds=new List<XRDisplaySubsystem>(); SubsystemManager.GetSubsystems(ds);
        Assert(ds.All(d=>!d.running),"unexpected active XR display");
        SessionState.SetInt(Key,1);
        EditorSceneManager.OpenScene(Scene,OpenSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod] static void Register(){EditorApplication.update+=Update;}
    static void Update()
    {
        int state=SessionState.GetInt(Key,0);
        if(state>=2 && !EditorApplication.isPlayingOrWillChangePlaymode) {
            SessionState.EraseInt(Key);
            EditorApplication.Exit(state==2?0:1); return;
        }
        if(state!=1 || !EditorApplication.isPlaying || Time.frameCount<4) return;
        var session=UObj.FindFirstObjectByType<SealCalibrationSession>();
        if(!session || !(bool)Get(session,"initialized")) return;
        try {
            Capture(session); SessionState.SetInt(Key,2);
            Debug.Log("CAPTURE_R3_VISUAL_PASS");
        } catch(Exception ex) {Debug.LogException(ex); SessionState.SetInt(Key,3);}
        EditorApplication.ExitPlaymode();
    }

    static void Capture(SealCalibrationSession session)
    {
        var ds=new List<XRDisplaySubsystem>(); SubsystemManager.GetSubsystems(ds);
        Assert(ds.All(d=>!d.running),"active XR display during Play");
        Assert(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"real graphics device required");
        var camera=Camera.main;
        Assert(camera && camera.gameObject.scene.path==Scene,"scene main camera missing");
        var canvas=((Text)Get(session,"ui")).canvas;
        Assert(canvas && canvas.worldCamera==camera && canvas.renderMode==RenderMode.WorldSpace &&
               canvas.transform.IsChildOf(camera.transform),"expected production world canvas on main camera");
        var lab=session.GetComponent<Lab>(); lab.enabled=false; session.enabled=false;
        var trials=(List<SealCalibrationSession.Trial>)Get(session,"trials");
        var pType=typeof(SealCalibrationSession).GetNestedType("Phase",BindingFlags.NonPublic);
        var next=typeof(SealCalibrationSession).GetMethod("NextPhase",BindingFlags.NonPublic|BindingFlags.Static);
        int windows=0;
        foreach(var t in trials) {
            object p=Enum.Parse(pType,"Neutral");
            for(int i=0; i<12; i++) {
                windows++; if(p.ToString()=="Exit") break;
                p=next.Invoke(null,new[]{(object)t,p});
            }
        }
        Assert(trials.Count==45 && windows==195 && trials.Count(t=>t.split=="holdout")==15,"five-seal protocol counts");
        var report=new Report {scene=Scene,camera=camera.name,width=Width,height=Height,activeDisplays=0,
            cameraFov=camera.fieldOfView, trials=trials.Count, phaseWindows=windows, holdout=15,
            pipeline=GraphicsSettings.currentRenderPipeline.GetType().FullName, graphicsAPI=SystemInfo.graphicsDeviceType.ToString(),
            editorVersion=Application.unityVersion, mode="Unity Editor Play; main camera, desktop 4:3 render, no XR display. Forced trial/phase solely to visit actual production PaintCue and readiness branches."};
        Directory.CreateDirectory(Output);
        var rt=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32);
        rt.Create();
        var original=camera.targetTexture;
        try {
            camera.targetTexture=rt;
            camera.aspect=Width/(float)Height;
            void Take(string file,string target,string phase,string kind="standard",int repetition=1)
            {
                int i=trials.FindIndex(t=>t.target==target && t.repetition==repetition && t.trialKind==kind);
                Assert(i>=0,"trial missing "+target);
                Set(session,"index",i); Set(session,"nextPaint",0d); Set(session,"readySince",-1d);
                double now=Time.realtimeSinceStartupAsDouble;
                if(phase=="Ready") {
                    Set(session,"active",false);
                    typeof(Lab).GetProperty("Frame").SetValue(lab,null); Invoke(session,"LateUpdate");
                } else {
                    Set(session,"active",true); Set(session,"phaseStart",now-.23);
                    Set(session,"phase",Enum.Parse(pType,phase)); Invoke(session,"PaintCue",now);
                }
                Canvas.ForceUpdateCanvases();
                var request=new UniversalRenderPipeline.SingleCameraRequest{destination=rt};
                Assert(RenderPipeline.SupportsRenderRequest(camera,request),"URP single camera render unavailable");
                RenderPipeline.SubmitRenderRequest(camera,request);
                var prev=RenderTexture.active;
                var tex=new Texture2D(Width,Height,TextureFormat.RGB24,false);
                try {
                    RenderTexture.active=rt; tex.ReadPixels(new Rect(0,0,Width,Height),0,0,false); tex.Apply(false);
                    File.WriteAllBytes(Path.Combine(Output,file+".png"),tex.EncodeToPNG());
                } finally { RenderTexture.active=prev; UObj.Destroy(tex); }
                var guide=Get(session,"guide");
                var shot=new Shot{file=file+".png",target=target,phase=phase,trialKind=kind,index=i+1,
                    guideVisible=(bool)guide.GetType().GetProperty("GuideVisible").GetValue(guide),
                    guideKey=(string)guide.GetType().GetProperty("GuideKey").GetValue(guide)};
                foreach(var graphic in canvas.GetComponentsInChildren<Graphic>(false).Where(g=>g.isActiveAndEnabled && g.color.a>.001f)) {
                    var mesh=graphic.canvasRenderer.GetMesh();
                    if(!mesh || mesh.vertexCount<3)continue;
                    var all=mesh.vertices;
                    var tris=mesh.triangles;
                    var local=new List<Vector3>();
                    for(int t=0;t+2<tris.Length;t+=3) {
                        Vector3 a=all[tris[t]], b=all[tris[t+1]], c=all[tris[t+2]];
                        if(Vector3.Cross(b-a,c-a).sqrMagnitude>1e-9f) { local.Add(a); local.Add(b); local.Add(c); }
                    }
                    if(local.Count==0)continue;
                    var positions=local.Select(v=>camera.WorldToViewportPoint(graphic.rectTransform.TransformPoint(v))).ToArray();
                    Rect bounds=Rect.MinMaxRect(positions.Min(v=>v.x)*Width,(1-positions.Max(v=>v.y))*Height,
                                                 positions.Max(v=>v.x)*Width,(1-positions.Min(v=>v.y))*Height);
                    var info=new GraphicInfo{name=graphic.name,element=graphic.GetType().Name,vertices=mesh.vertexCount,bounds=bounds};
                    if(graphic is Text text) {
                        info.text=text.text; info.requiredTextHeight=text.preferredHeight;
                        info.availableTextHeight=text.rectTransform.rect.height;
                    }
                    if(graphic is RawImage image && image.texture) {
                        info.texture=image.texture.name; info.textureAsset=AssetDatabase.GetAssetPath(image.texture);
                        info.uv=image.uvRect;
                    }
                    if(graphic is Image spriteImage && spriteImage.sprite) {
                        info.texture=spriteImage.sprite.name; info.textureAsset=AssetDatabase.GetAssetPath(spriteImage.sprite);
                        var uv=UnityEngine.Sprites.DataUtility.GetOuterUV(spriteImage.sprite);
                        info.uv=Rect.MinMaxRect(uv.x,uv.y,uv.z,uv.w);
                    }
                    shot.graphics.Add(info);
                }
                Assert(shot.graphics.Any(g=>!string.IsNullOrEmpty(g.text)),"no visible UI text");
                report.frames.Add(shot);
            }
            Take("01-gui","规印","Hold"); Take("02-ju","矩印","Hold"); Take("03-zhun","准印","Hold");
            Take("04-heng","衡印","Hold"); Take("05-lv","律印","Hold");
            Take("06-ready","准印","Ready"); Take("07-neutral","矩印","Neutral"); Take("08-enter","准印","Enter");
            Take("09-exit","矩印","Exit"); Take("10-open","natural-open","Hold"); Take("11-fist","fist","Hold");
            Take("12-nearmiss","衡印","NearMiss","standard",2); Take("13-cover","衡印","Cover","standard",2);
            Take("14-precover","衡印","PreCover","heng-covered-entry",3);
            Take("15-coveredenter","衡印","CoveredEnter","heng-covered-entry",3);
            Take("16-coveredhold","衡印","CoveredHold","heng-covered-entry",3);
            Take("17-reveal","衡印","Reveal","heng-covered-entry",3);
            Take("18-coveredready","衡印","Ready","heng-covered-entry",3);
            Take("19-coveredneutral","衡印","Neutral","heng-covered-entry",3);
        } finally {
            Set(session,"active",false); camera.targetTexture=original; camera.ResetAspect();
            rt.Release(); UObj.Destroy(rt);
        }
        File.WriteAllText(Path.Combine(Output,"unity-frames.json"),JsonUtility.ToJson(report,true));
    }
}
