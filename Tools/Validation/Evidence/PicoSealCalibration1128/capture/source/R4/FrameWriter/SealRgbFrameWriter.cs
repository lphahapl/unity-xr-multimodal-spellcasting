using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

public enum SealPixelFormat { RGB24, RGBA32, BGR24, BGRA32 }

[Serializable]
public struct SealFrameStamp
{
    public string streamId, sourceFrameId, xrTimeUnit, xrTimeMeaning, rowOrigin;
    public long xrTime, captureMonotonicNs;
    public bool xrTimeValid, convertedTimeValid;
    public double sessionTimeBefore, sessionTimeAfter, estimatedSessionCaptureTime, clockAnchorHalfWidthSeconds;
    public string cueId, phase, label, guideKey, jointFile;
    public int round, trial, attempt, leftVersion, rightVersion;
    public bool guideVisible, jointActive;
    public double jointSessionTime;
}

// Camera API owns the source until TrySubmit returns. Only the bounded copy runs on its thread.
public sealed class SealRgbFrameWriter : IDisposable
{
    [Serializable] sealed class FrameIndex
    {
        public int schema = 1, sequence, width, height, sourceRowStride, jpegQuality;
        public string sourcePixelFormat, file;
        public long fileBytes;
        public SealFrameStamp stamp;
    }
    [Serializable] sealed class Summary
    {
        public int schema = 1, queueCapacity;
        public string state, utc, lastError;
        public double targetHz;
        public long accepted, written, dropped, queueFull, invalid, writeFailed, rateLimited, duplicate, inactive, diskBytes;
    }
    sealed class Slot
    {
        public byte[] bytes;
        public int w, h, stride, sequence;
        public SealPixelFormat format;
        public SealFrameStamp stamp;
    }

    readonly object gate = new object();
    readonly Queue<Slot> free = new Queue<Slot>(), pending = new Queue<Slot>();
    readonly Dictionary<string, SealFrameStamp> latest = new Dictionary<string, SealFrameStamp>();
    readonly Dictionary<string, double> nextDue = new Dictionary<string, double>();
    readonly Thread worker;
    readonly Action<string, byte[]> writeFrameBytes;
    readonly int capacity, quality;
    readonly double period;
    readonly string frames;
    byte[] rgba;
    int next, copying, processing, pauseCount;
    bool paused, pausePending, pauseFailed, resumePending, stopping, finalStatusSaved, closeFailed;
    long accepted, written, full, invalid, failed, throttled, duplicates, inactive, diskBytes;
    string lastError = "";
    // Called on the writer thread, after the JPEG/index pair is published. Listeners
    // should enqueue the stamp and return, never join or pause this worker here.
    public event Action<SealFrameStamp> FrameWritten;
    public bool IsClosed { get { lock(gate) return finalStatusSaved; } }
    public int PendingCount { get { lock(gate) return copying + pending.Count + processing; } }
    public string LifecycleState
    {
        get
        {
            lock(gate)
            {
                if(finalStatusSaved) return "closed";
                if(closeFailed) return "close-failed";
                if(stopping) return "closing";
                if(pausePending) return "pausing";
                if(pauseFailed) return "pause-failed";
                return paused ? "paused" : "recording";
            }
        }
    }
    public string RunDirectory { get; }
    public long WrittenCount => Interlocked.Read(ref written);
    public long DroppedCount => Interlocked.Read(ref full)+Interlocked.Read(ref invalid)+Interlocked.Read(ref failed);
    public string LastError => Volatile.Read(ref lastError);

    public SealRgbFrameWriter(string sessionFolder, double targetHz=10, int queueCapacity=4, int jpegQuality=78)
        : this(sessionFolder, targetHz, queueCapacity, jpegQuality, WriteBytes) {}

    // The isolated storage-fault fixture can hold an actual staged FileStream before flush.
    internal SealRgbFrameWriter(string sessionFolder,double targetHz,int queueCapacity,int jpegQuality,
                                Action<string,byte[]> writeFrameBytes)
    {
        if (string.IsNullOrEmpty(sessionFolder)) throw new ArgumentException(nameof(sessionFolder));
        if (!(targetHz > 0 && targetHz <= 120) || queueCapacity < 1 || queueCapacity > 16 ||
            jpegQuality < 1 || jpegQuality > 100) throw new ArgumentOutOfRangeException();
        this.writeFrameBytes = writeFrameBytes ?? throw new ArgumentNullException(nameof(writeFrameBytes));
        capacity=queueCapacity; quality=jpegQuality; period=1.0/targetHz;
        RunDirectory=Path.Combine(sessionFolder, "rgb", "run-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N"));
        frames=Path.Combine(RunDirectory,"frames");
        Directory.CreateDirectory(frames);
        for(int i=0;i<capacity;i++) free.Enqueue(new Slot());
        SaveStatus("opened","status-open.json");
        worker=new Thread(WriteLoop) { IsBackground=true, Name="Seal RGB frame writer" };
        worker.Start();
    }

    public bool TrySubmit(IntPtr pixels,int byteCount,int width,int height,int rowStride,SealPixelFormat format,SealFrameStamp stamp)
        => Submit(null,pixels,byteCount,width,height,rowStride,format,stamp);
    public bool TrySubmit(byte[] pixels,int byteCount,int width,int height,int rowStride,SealPixelFormat format,SealFrameStamp stamp)
        => Submit(pixels,IntPtr.Zero,byteCount,width,height,rowStride,format,stamp);

    static int Channels(SealPixelFormat f) => f==SealPixelFormat.RGB24 || f==SealPixelFormat.BGR24 ? 3 : 4;
    static bool Finite(double a) => !double.IsNaN(a) && !double.IsInfinity(a);
    bool Submit(byte[] managed,IntPtr native,int byteCount,int w,int h,int stride,SealPixelFormat format,SealFrameStamp stamp)
    {
        int channels=Channels(format);
        long required=(long)(h-1)*stride+(long)w*channels;
        if ((managed==null && native==IntPtr.Zero) || (managed!=null && byteCount>managed.Length) ||
            (uint)format>(uint)SealPixelFormat.BGRA32 || w<=0 || h<=0 || (long)w*h>12_000_000 ||
            stride < (long)w*channels || required<=0 || required>64*1024*1024 || required>byteCount ||
            !Finite(stamp.sessionTimeBefore) || !Finite(stamp.sessionTimeAfter) || stamp.sessionTimeAfter<stamp.sessionTimeBefore ||
            (stamp.convertedTimeValid && (!Finite(stamp.estimatedSessionCaptureTime) || !Finite(stamp.clockAnchorHalfWidthSeconds) || stamp.clockAnchorHalfWidthSeconds<0)) ||
            (stamp.jointActive && !Finite(stamp.jointSessionTime)))
        {
            Interlocked.Increment(ref invalid); return false;
        }
        string stream=stamp.streamId ?? "";
        Slot slot;
        lock(gate)
        {
            if (paused || stopping) { ++inactive; return false; }
            if (latest.TryGetValue(stream,out var last))
            {
                if ((stamp.xrTimeValid && last.xrTimeValid && stamp.xrTime==last.xrTime) ||
                    (!string.IsNullOrEmpty(stamp.sourceFrameId) && stamp.sourceFrameId==last.sourceFrameId))
                { ++duplicates; return false; }
                if (stamp.sessionTimeAfter+1e-8<nextDue[stream]) { ++throttled; return false; }
            }
            if (free.Count==0) { ++full; return false; }
            // Keep a monotonic sampling grid; quantization to the next delivered camera frame
            // should not accumulate a full frame of drift at every interval.
            if(nextDue.TryGetValue(stream,out double due))
                nextDue[stream]=due+(1+Math.Max(0,Math.Floor((stamp.sessionTimeAfter-due)/period)))*period;
            else nextDue[stream]=stamp.sessionTimeAfter+period;
            latest[stream]=stamp;
            slot=free.Dequeue(); ++copying;
            slot.sequence=++next;
        }
        bool copied=false;
        try
        {
            if (slot.bytes==null || slot.bytes.Length < required) slot.bytes=new byte[(int)required];
            if (managed!=null) Buffer.BlockCopy(managed,0,slot.bytes,0,(int)required);
            else Marshal.Copy(native,slot.bytes,0,(int)required);
            slot.w=w;slot.h=h;slot.stride=stride;slot.format=format;slot.stamp=stamp;
            copied=true;
        }
        catch(Exception e)
        {
            Volatile.Write(ref lastError,"Pixel copy failed: "+e.Message);
        }
        finally
        {
            lock(gate)
            {
                --copying;
                if (copied) { pending.Enqueue(slot); ++accepted; }
                else { free.Enqueue(slot); ++invalid; }
                Monitor.PulseAll(gate);
            }
        }
        return copied;
    }

    void WriteLoop()
    {
        while (true)
        {
            Slot slot = null;
            int checkpoint = 0;
            lock(gate)
            {
                while(pending.Count==0 && !(copying==0 && (pausePending || stopping))) Monitor.Wait(gate);
                if (pending.Count!=0) { slot=pending.Dequeue(); ++processing; }
                else if (pausePending) checkpoint=pauseCount;
            }
            if (slot == null)
            {
                if (checkpoint == 0)
                {
                    bool saved=SaveWorkerStatus("closed","status-final.json");
                    lock(gate) { finalStatusSaved=saved; closeFailed=!saved; }
                    return;
                }
                bool checkpointSaved=SaveWorkerStatus("paused","status-pause-"+checkpoint.ToString("D4")+".json");
                lock(gate)
                {
                    pausePending=false;
                    pauseFailed=!checkpointSaved;
                    if(checkpointSaved && resumePending && !stopping) ReopenIntake();
                }
                continue;
            }
            bool committed = false;
            try
            {
                var jpg=Encode(slot);
                if(jpg==null || jpg.Length<4) throw new InvalidDataException("Empty JPEG");
                for(int retry=0;;retry++)
                {
                    try { Commit(slot,jpg); break; }
                    catch(IOException) when(retry<1) { Thread.Sleep(20); }
                }
                Interlocked.Increment(ref written); Interlocked.Add(ref diskBytes,jpg.Length);
                committed = true;
            }
            catch(Exception e) { Volatile.Write(ref lastError,e.GetType().Name+": "+e.Message); Interlocked.Increment(ref failed); }
            finally
            {
                try
                {
                    if (committed) NotifyWritten(slot.stamp);
                }
                finally
                {
                    lock(gate) { --processing; free.Enqueue(slot); Monitor.PulseAll(gate); }
                }
            }
        }
    }

    void NotifyWritten(SealFrameStamp stamp)
    {
        var listeners = FrameWritten;
        if (listeners == null) return;
        foreach (Action<SealFrameStamp> listener in listeners.GetInvocationList())
        {
            try { listener(stamp); }
            catch (Exception) { /* An observer cannot invalidate a committed frame or block other observers. */ }
        }
    }

    byte[] Encode(Slot s)
    {
        int size=checked(s.w*s.h*4);
        if (rgba==null || rgba.Length!=size) rgba=new byte[size];
        bool bgr=s.format==SealPixelFormat.BGR24 || s.format==SealPixelFormat.BGRA32;
        int channels=Channels(s.format);
        for(int y=0;y<s.h;y++)
        {
            // Unity encodes array row zero as the JPEG's bottom scanline. Feed its native
            // convention once here so decoded row y is exactly incoming row y.
            int src=y*s.stride, dest=(s.h-1-y)*s.w*4;
            if(s.format==SealPixelFormat.RGBA32)
            {
                Buffer.BlockCopy(s.bytes,src,rgba,dest,s.w*4);
                continue;
            }
            for(int x=0;x<s.w;x++,src+=channels,dest+=4)
            {
                rgba[dest]=s.bytes[src+(bgr?2:0)]; rgba[dest+1]=s.bytes[src+1];
                rgba[dest+2]=s.bytes[src+(bgr?0:2)]; rgba[dest+3]=255;
            }
        }
        return ImageConversion.EncodeArrayToJPG(rgba,GraphicsFormat.R8G8B8A8_UNorm,(uint)s.w,(uint)s.h,(uint)(s.w*4),quality);
    }
    static void WriteBytes(string path,byte[] payload)
    {
        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
        { output.Write(payload,0,payload.Length); output.Flush(true); }
    }
    void Commit(Slot s,byte[] image)
    {
        string name=s.sequence.ToString("D8");
        string stage=Path.Combine(RunDirectory,".pending-"+name+"-"+Guid.NewGuid().ToString("N"));
        string dest=Path.Combine(frames,name);
        Directory.CreateDirectory(stage);
        var record=new FrameIndex {sequence=s.sequence,width=s.w,height=s.h,sourceRowStride=s.stride,
            sourcePixelFormat=s.format.ToString(), jpegQuality=quality, file="frame.jpg", fileBytes=image.Length,stamp=s.stamp};
        writeFrameBytes(Path.Combine(stage,"frame.jpg"),image);
        writeFrameBytes(Path.Combine(stage,"index.json"),Encoding.UTF8.GetBytes(JsonUtility.ToJson(record)));
        Directory.Move(stage,dest);
    }
    void SaveStatus(string state,string name)
    {
        Summary stat;
        lock(gate)
        {
            stat=new Summary { state=state,utc=DateTime.UtcNow.ToString("o"),targetHz=1/period,queueCapacity=capacity,
                accepted=accepted,written=WrittenCount,dropped=DroppedCount,queueFull=full,invalid=invalid,writeFailed=failed,
                rateLimited=throttled,duplicate=duplicates,inactive=inactive,diskBytes=Interlocked.Read(ref diskBytes),lastError=LastError };
        }
        string path=Path.Combine(RunDirectory,name);
        string tmp=path+".pending-"+Guid.NewGuid().ToString("N");
        WriteBytes(tmp,Encoding.UTF8.GetBytes(JsonUtility.ToJson(stat,true)));
        File.Move(tmp,path);
    }
    bool SaveWorkerStatus(string state,string name)
    {
        for(int attempt=0; attempt<2; ++attempt)
        {
            try { SaveStatus(state,name); return true; }
            catch(Exception e)
            {
                if(attempt==1) Volatile.Write(ref lastError,state+" status failed: "+e.Message);
                else Thread.Sleep(20);
            }
        }
        return false;
    }
    void ReopenIntake()
    {
        latest.Clear(); nextDue.Clear();
        paused=resumePending=false;
    }
    public void Pause()
    {
        lock(gate)
        {
            resumePending=false;
            if(stopping || paused) return;
            paused=pausePending=true; ++pauseCount;
            Monitor.PulseAll(gate);
        }
    }
    public void Resume()
    {
        lock(gate)
        {
            if(stopping || !paused) return;
            if(pauseFailed)
            {
                pauseFailed=false; resumePending=pausePending=true; ++pauseCount;
                Monitor.PulseAll(gate);
            }
            else if(pausePending) resumePending=true;
            else ReopenIntake();
        }
    }
    public void Stop()
    {
        lock(gate)
        {
            if(stopping) return;
            stopping=true;
            resumePending=false;
            Monitor.PulseAll(gate);
        }
    }
    public void Dispose() => Stop();
}
