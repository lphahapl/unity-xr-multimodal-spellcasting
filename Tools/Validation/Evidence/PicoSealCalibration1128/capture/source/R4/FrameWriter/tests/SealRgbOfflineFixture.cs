#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR;

public static class SealRgbOfflineFixture
{
    public static void Run()
    {
        var displays=new List<XRDisplaySubsystem>(); SubsystemManager.GetSubsystems(displays);
        if(displays.Exists(x=>x.running)) throw new Exception("Unexpected XR display");
        string root=Environment.GetEnvironmentVariable("SEAL_RGB_SYNTHETIC_DIR");
        if(string.IsNullOrEmpty(root)) throw new ArgumentException("Missing synthetic output");
        int w=640,h=480;
        var clock=Stopwatch.StartNew();
        using(var writer=new SealRgbFrameWriter(root))
        {
            for(int k=0;k<291;k++)
            {
                double due=k*.0345;
                while(clock.Elapsed.TotalSeconds<due) Thread.Sleep(1);
                var format=(SealPixelFormat)(k%4);
                int ch=format==SealPixelFormat.RGB24 || format==SealPixelFormat.BGR24?3:4;
                int stride=w*ch+13;
                var rgb=new byte[stride*h];
                for(int y=0;y<h;y++) for(int x=0;x<w;x++)
                {
                    bool upper=y<h/2, left=x<w/2;
                    byte r=(byte)(upper&&left?230:20), g=(byte)(upper&&!left?230:20), b=(byte)(!upper&&left?230:20);
                    if(!upper&&!left) r=g=b=(byte)(50+(k*3)%172);
                    if(x>=(k*7)%600 && x<(k*7)%600+12 && y>200 && y<274) r=g=b=245;
                    int i=y*stride+x*ch;bool bgr=format==SealPixelFormat.BGR24||format==SealPixelFormat.BGRA32;
                    rgb[i]=(bgr?b:r);rgb[i+1]=g;rgb[i+2]=(bgr?r:b);
                    if(ch==4) rgb[i+3]=255;
                }
                double t=clock.Elapsed.TotalSeconds;
                var stamp=new SealFrameStamp{streamId="synthetic-0",sourceFrameId=k.ToString(),rowOrigin="top-left",
                    xrTime=k*34500000L,xrTimeValid=true,xrTimeUnit="ns",xrTimeMeaning="synthetic exposure",
                    sessionTimeBefore=t-.0002,sessionTimeAfter=t,captureMonotonicNs=(long)((t-.002)*1e9),
                    convertedTimeValid=true,estimatedSessionCaptureTime=t-.002,clockAnchorHalfWidthSeconds=.0001,
                    jointSessionTime=t-.003,jointFile="SYNTHETIC-joints.jsonl",jointActive=true,
                    leftVersion=k,rightVersion=k,trial=1,attempt=1,phase="Hold",cueId="synthetic-"+(k/30),label="SYNTHETIC"};
                if(k==150){writer.Pause();if(writer.TrySubmit(rgb,rgb.Length,w,h,stride,format,stamp))throw new Exception("pause");writer.Resume();}
                bool ok;
                if((k&1)==0)
                {
                    var mem=GCHandle.Alloc(rgb,GCHandleType.Pinned);
                    try{ok=writer.TrySubmit(mem.AddrOfPinnedObject(),rgb.Length,w,h,stride,format,stamp);}
                    finally{mem.Free();}
                }
                else ok=writer.TrySubmit(rgb,rgb.Length,w,h,stride,format,stamp);
                if(ok && writer.TrySubmit(rgb,rgb.Length,w,h,stride,format,stamp)) throw new Exception("duplicate");
                Array.Clear(rgb,0,rgb.Length);
            }
            writer.Stop();
            if (!SpinWait.SpinUntil(()=>writer.IsClosed, 5000)) throw new Exception("Synthetic archive did not close");
            if(writer.WrittenCount<80 || writer.LastError!="") throw new Exception("throughput or errors "+writer.WrittenCount+" "+writer.LastError);
        }
        // Reopen the same parent: produce one small additional independent run, then overload it.
        using(var writer=new SealRgbFrameWriter(root,120,1))
        {
            var rgb=new byte[1024*1024*4];
            for(int i=0;i<40;i++)
            {
                var stamp=new SealFrameStamp {sourceFrameId=i.ToString(),streamId="pressure",sessionTimeBefore=i,sessionTimeAfter=i};
                writer.TrySubmit(rgb,rgb.Length,1024,1024,4096,SealPixelFormat.RGBA32,stamp);
            }
            writer.Stop();
            if (!SpinWait.SpinUntil(()=>writer.IsClosed, 5000)) throw new Exception("Pressure archive did not close");
            if(writer.DroppedCount==0 || writer.WrittenCount==0) throw new Exception("queue pressure case");
        }
        UnityEngine.Debug.Log("SEAL_RGB_FIXTURE_PASS zero XR displays, synthetic source, background codec, 10-second run, reopen and pressure");
    }
}
#endif
