using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.Android;

// Permissions, room pixels and clocks belong to the private capture session.
// Hands still come directly from the existing Dynamic XR Hands observer.
internal sealed class RgbSessionCapture
{
    [Serializable] sealed class Observation
    {
        public string utc, state, detail, stream;
        public double sessionTime;
        public long acquired, submitted, written, writerDrops, noImagePolls, missedPollSlots, overwrittenCallbacks;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Timespec { public long seconds, nanoseconds; }
    [DllImport("libc", EntryPoint="clock_gettime")] static extern int ClockGetTime(int id, out Timespec value);
    static double Now => Time.realtimeSinceStartupAsDouble;
    readonly bool onHeadset = Application.platform == RuntimePlatform.Android && !Application.isEditor;
    readonly SealCalibrationGuide guide;
    readonly string folder;
    readonly RgbTrialCoverage trialCoverage = new RgbTrialCoverage();
    StreamWriter observations, trialReports;
    SealRgbFrameWriter writer;
    RgbEnterpriseCamera enterprise;
    PermissionCallbacks callbacks;
    double nextPoll, nextStatus, started, lastAccepted = -100, firstPermissionTime, lastStats, lastProviderFrame;
    long acquired, submitted, noImage, missedPollSlots;
    bool closed, paused, prompted, denied, fatal, triedEnterprise, consentWasGranted;
    string state = "", detail = "", stream = "XR_PICO_camera_image";
    public string Instructions { get; private set; } = "相机会把前方真实画面与手部动作同时存入头显。请在系统提示中选择允许。";
    public bool Ready => !onHeadset || (!closed && !fatal && writer != null && writer.WrittenCount > 0 &&
        string.IsNullOrEmpty(writer.LastError) && Now-lastAccepted < 1.5);

    public RgbSessionCapture(string sessionFolder, SealCalibrationGuide hud)
    {
        folder=sessionFolder; guide=hud;
        if (!onHeadset) return;
        observations = new StreamWriter(new FileStream(Path.Combine(folder,"camera-events.jsonl"),
            FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false)) { AutoFlush=true };
        trialReports = new StreamWriter(new FileStream(Path.Combine(folder,"rgb-trials.jsonl"),
            FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false)) { AutoFlush=true };
        firstPermissionTime=Now+1.3;
        Change("consent","Android camera permission is checked before either backend");
    }

    void Log(string key,string message)
    {
        observations?.WriteLine(JsonUtility.ToJson(new Observation {utc=DateTime.UtcNow.ToString("o"),sessionTime=Now,
            state=key,detail=message,stream=stream,acquired=acquired,submitted=submitted,written=writer?.WrittenCount??0,
            writerDrops=writer?.DroppedCount??0,noImagePolls=noImage,missedPollSlots=missedPollSlots,
            overwrittenCallbacks=enterprise?.Replaced??0}));
    }
    void Change(string key,string message)
    {
        if (key==state && detail==message) return;
        state=key; detail=message; Log(key,message);
        Debug.Log("PICO_RGB_STATE "+key+" "+message);
    }
    bool HasConsent()
    {
        if (Permission.HasUserAuthorizedPermission(Permission.Camera))
        {
            if (!consentWasGranted) { consentWasGranted=true; denied=false; Log("permission-granted",Permission.Camera); }
            return true;
        }
        if (consentWasGranted) { StopSource(); consentWasGranted=false; denied=true; }
        if (!prompted && !denied && Now>=firstPermissionTime && Application.isFocused)
        {
            prompted=true;
            callbacks=new PermissionCallbacks();
            callbacks.PermissionGranted += _ => denied=false;
            callbacks.PermissionDenied += _ => denied=true;
            callbacks.PermissionDeniedAndDontAskAgain += _ => denied=true;
            Change("permission-requested",Permission.Camera);
            Permission.RequestUserPermission(Permission.Camera,callbacks);
        }
        if(denied)
        {
            Instructions="相机权限未开启。若要同录，请在系统的应用权限中允许相机，再返回采集器。";
            Change("permission-denied",Permission.Camera);
        }
        guide.SetCameraStatus(denied ? "相机权限未开启" : "前置相机 · 等待授权");
        return false;
    }

    public void Tick(int trial,int attempt,string phase,string label,int round,string guideKey,bool guideVisible,
                     bool active,string jointFile,double jointTime,int leftVersion,int rightVersion,bool bothHands)
    {
        if (!onHeadset || closed || paused || fatal) return;
        double before=Now;
        if(before<nextPoll) return;
        // Poll at most once per Unity frame. Do not replay missed polls on the hand thread.
        if(nextPoll>0 && before-nextPoll>.1) missedPollSlots+=(long)((before-nextPoll)*10);
        nextPoll=before+.09;
        try
        {
            if(!HasConsent()) return;
            // Verify camera capability once even before hands are presented. After that,
            // an unattended waiting screen does not keep recording the room.
            if(!active && !bothHands && writer!=null && writer.WrittenCount>0)
            {
                started=before;
                Instructions="把双手放到视野内，相机与手追就绪后开始。";
                guide.SetCameraStatus("同录待机 · 等待双手");
                return;
            }
            if(writer==null)
            {
                writer=new SealRgbFrameWriter(folder,10);
                writer.FrameWritten+=trialCoverage.Committed;
            }
            if(!string.IsNullOrEmpty(writer.LastError)) { FailCamera("写盘失败",writer.LastError); return; }
            if(started==0) started=before;
            byte[] bytes=null; int w=0,h=0,stride=0; long capture=0, nativeClock=0;
            bool timeValid=false,mapped=false; string sourceId="",meaning,streamId;
            if (!triedEnterprise)
            {
                bool ok = PicoRgbFeature.TryStart(out var openStatus);
                bool got=false; PicoRgbFrame f=null; string result=openStatus;
                if(ok) got=PicoRgbFeature.TryGetFrame(out f,out result);
                if(!got)
                {
                    ++noImage;
                    if(result!=null && (result.StartsWith("unavailable:") || result.StartsWith("failed:")) ||
                       (before-Math.Max(started,lastProviderFrame)>12))
                    {
                        if (!Permission.HasUserAuthorizedPermission(Permission.Camera) ||
                            (result??"").IndexOf("permission",StringComparison.OrdinalIgnoreCase)>=0 ||
                            (result??"").Contains("-1000710000"))
                        { FailCamera("相机授权不足",result); return; }
                        Change("public-unavailable",result??"no frames in 12 seconds");
                        PicoRgbFeature.StopCapture();
                        triedEnterprise=true; stream="PICO.Enterprise.LEFT"; started=before;
                        enterprise=new RgbEnterpriseCamera();
                    }
                    else { Waiting(result); return; }
                }
                if(got)
                {
                    if(f==null || f.format!="RGBA8888" || f.pixelStride!=4) { FailCamera("相机格式无法保存",f?.format); return; }
                    bytes=f.bytes; w=f.width; h=f.height; stride=f.rowStride; capture=f.captureTime;
                    timeValid=f.captureTimeValid; mapped=f.convertedTimeValid; nativeClock=f.captureMonotonicNs;
                    if(f.imageIdValid) sourceId=capture.ToString(CultureInfo.InvariantCulture)+":"+f.imageId.ToString(CultureInfo.InvariantCulture);
                    stream="XR_PICO_camera_image/"+f.cameraSide+"/"+f.cameraId.ToString(CultureInfo.InvariantCulture);
                }
            }
            if(triedEnterprise)
            {
                if(!enterprise.TryStart(out var status)) { FailCamera("企业相机未能打开",status); return; }
                if(!enterprise.Take(out bytes,out w,out h,out capture))
                {
                    ++noImage;
                    if(before-Math.Max(started,lastProviderFrame)>12) FailCamera("企业相机未返回图像",status);
                    else Waiting(status);
                    return;
                }
                stride=checked(w*4); timeValid=capture>0;
            }
            double after=Now;
            lastProviderFrame=after;
            // The public XrTime must first be converted by the runtime. The enterprise SDK
            // documents its physical frame timestamp as BOOTTIME start of exposure.
            int clock = triedEnterprise ? 7 : 1; // Linux CLOCK_BOOTTIME, CLOCK_MONOTONIC
            long sourceClock=triedEnterprise ? capture : nativeClock;
            double estimate=0,halfWidth=0;
            double a=Now;
            if((triedEnterprise ? timeValid : mapped) && ClockGetTime(clock,out var t)==0)
            {
                double b=Now;
                long nanos=checked(t.seconds*1000000000L+t.nanoseconds);
                estimate=(a+b)*.5+(sourceClock-nanos)*1e-9;
                halfWidth=(b-a)*.5;
                mapped=estimate<=after+.05 && estimate>=before-10;
            }
            else mapped=false;
            meaning=triedEnterprise ? "Enterprise Frame.timestamp; SDK declares start of exposure, CLOCK_BOOTTIME" :
                "XrCameraImagePICO.captureTime (runtime capture instant); exposure start and duration unknown";
            streamId=stream;
            var stamp=new SealFrameStamp {streamId=streamId,sourceFrameId=sourceId,xrTimeUnit="ns",xrTimeMeaning=meaning,
                xrTime=capture,xrTimeValid=timeValid,captureMonotonicNs=triedEnterprise ? 0 : nativeClock,
                convertedTimeValid=mapped,estimatedSessionCaptureTime=mapped ? estimate : 0,clockAnchorHalfWidthSeconds=mapped ? halfWidth : 0,
                sessionTimeBefore=before,sessionTimeAfter=after,rowOrigin="provider memory order; unmirrored",
                trial=trial,attempt=attempt,round=round,phase=phase,label=label,guideKey=guideKey,guideVisible=guideVisible,
                cueId=trial+"/"+attempt+"/"+phase,jointActive=active,jointFile=jointFile,jointSessionTime=jointTime,leftVersion=leftVersion,rightVersion=rightVersion};
            ++acquired;
            if(writer.TrySubmit(bytes,bytes.Length,w,h,stride,SealPixelFormat.RGBA32,stamp))
            { ++submitted; lastAccepted=after; trialCoverage.Accepted(stamp); }
            if (writer.WrittenCount>0) Change("recording","saved RGB images");
            if(before>=nextStatus)
            {
                nextStatus=before+.4;
                guide.SetCameraStatus("前置相机 ● 已存 "+writer.WrittenCount+" 帧");
                Instructions="相机已开启。把双手放进视野，跟随文字提示。";
            }
            if(before-lastStats>=3) { lastStats=before; Log("counts","per-session counters"); }
        }
        catch(Exception e) { FailCamera("相机采集错误",e.GetType().Name+": "+e.Message); }
    }
    void Waiting(string status)
    {
        Instructions="正在等前置相机图像，请让双手保持在视野内。";
        if(writer!=null && writer.WrittenCount>0 && Now-lastAccepted<1.5) return;
        guide.SetCameraStatus("前置相机 · 等待画面");
        Change("waiting",status??"no update");
    }
    void FailCamera(string why,string error)
    {
        fatal=true;
        Instructions=why+"。可退出后检查相机权限及系统版本。";
        guide.SetCameraStatus(why);
        try { Change("failed",why+" "+error); } finally { StopSource(); }
    }
    void StopSource()
    {
        if(!onHeadset) return;
        try
        {
            if(triedEnterprise)
            {
                if(enterprise!=null && !enterprise.Close())
                {
                    fatal=true; Instructions="上一次企业相机请求仍未完全关闭。请退出采集器后重新打开。";
                    Change("enterprise-close-unconfirmed",Instructions);
                }
            } else PicoRgbFeature.StopCapture();
        }
        catch(Exception e) { Debug.LogWarning("PICO_RGB_CLOSE "+e.Message); }
        started=0; lastAccepted=-100;
    }
    public void BeginTrial(int ordinal,int attempt,double at) => trialCoverage.Begin(ordinal,attempt,at);
    public void Phase(double at) => trialCoverage.Phase(at);
    public void JointRecorded(double at) => trialCoverage.JointRecorded(at);
    // 0 = wait without blocking hand updates, -1 = preserve partial attempt, 1 = both streams complete.
    public int FinishTrial(double end,double now)
    {
        if(!onHeadset) return 1; // Desktop runs retain the original hand-only protocol.
        var result=trialCoverage.Check(end,now,fatal ? Instructions : writer?.LastError);
        if(result.result=="draining") return 0;
        trialReports.WriteLine(JsonUtility.ToJson(result));
        return result.result=="passed" ? 1 : -1;
    }
    public void SetPaused(bool value)
    {
        if(!onHeadset || closed || paused==value) return;
        paused=value;
        if(value) { StopSource(); writer?.Pause(); Change("paused","application pause"); }
        else
        {
            if(triedEnterprise && !fatal) enterprise=new RgbEnterpriseCamera();
            writer?.Resume(); nextPoll=0; Change("resumed","application resumed");
        }
    }
    public void Close()
    {
        if(closed) return;
        closed=true;
        StopSource();
        try { writer?.Dispose(); Log("close-requested","worker confirms disk closure in status-final.json"); }
        finally { observations?.Dispose(); trialReports?.Dispose(); }
        if(onHeadset) guide.SetCameraStatus((fatal ? "相机采集结束" : "前置相机已停止")+" · 已存 "+(writer?.WrittenCount??0)+" 帧");
    }
}
