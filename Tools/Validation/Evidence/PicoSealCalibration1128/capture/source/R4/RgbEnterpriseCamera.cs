using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Unity.XR.PICO.TOBSupport;

// Uses the SDK's left physical RGB stream exclusively. Never reads a Unity texture.
internal sealed class RgbEnterpriseCamera
{
    const int Width = 1024, Height = 768, MaxWidth = 2048, MaxHeight = 1536;
    // Capturelib holds the registered address across asynchronous callbacks. Keep a single
    // process-lifetime native buffer, including if the vendor cannot confirm shutdown.
    static IntPtr sdkBuffer;
    static readonly object Ownership = new object();
    static RgbEnterpriseCamera owner;
    static bool requiresRestart;
    readonly object gate = new object();
    byte[] incoming, returned;
    int width, height;
    bool opening, running, opened, openResolved, ready, pending, closed, closeClean=true;
    string error;
    long lastTimestamp, pendingTimestamp, lastCopyTick;
    public long Replaced { get; private set; }
    public long CallbackCount { get; private set; }

    public bool TryStart(out string status)
    {
        if (closed || error != null) { status = "failed: " + (error ?? "enterprise camera closed"); return false; }
        if (!opening)
        {
            lock(Ownership)
            {
                if(requiresRestart || (owner!=null && owner!=this))
                { status="failed: enterprise prior close/open unresolved; restart capture app"; return false; }
                owner=this;
            }
            opening = true;
            PXR_Enterprise.Configurefor4U(false, 30);
            PXR_Enterprise.OpenCameraAsyncfor4U(ok =>
            {
                lock (gate) { openResolved=true; if (!closed) { opened = ok; if (!ok) error = "enterprise open rejected"; } }
            });
        }
        lock (gate)
        {
            if (error != null) { status = "failed: " + error; return false; }
            if (!opened) { status = "waiting: enterprise open"; return true; }
        }
        if (!running)
        {
            if (sdkBuffer == IntPtr.Zero) sdkBuffer = Marshal.AllocHGlobal(MaxWidth * MaxHeight * 4);
            if (!StartBuffer(Width, Height) && !StartBuffer(MaxWidth, MaxHeight))
            { error = "enterprise left stream configuration rejected"; status = "failed: " + error; return false; }
            running = true;
        }
        status = "running: enterprise left";
        return true;
    }

    bool StartBuffer(int w, int h)
    {
        lock (gate)
        {
            width = w; height = h; incoming = new byte[w*h*4]; returned = new byte[incoming.Length];
            ready = true; pending = false;
        }
        PXR_Enterprise.SetCameraFrameBufferfor4U(w, h, ref sdkBuffer, OnImage);
        return PXR_Enterprise.StartGetImageDatafor4U(PXRCaptureRenderMode.PXRCapture_RenderMode_LEFT, w, h);
    }

    void OnImage(Frame frame)
    {
        lock (gate)
        {
            if (!ready || closed || frame.data == IntPtr.Zero || frame.width != width || frame.height != height ||
                frame.datasize != incoming.Length || frame.timestamp == 0 || frame.timestamp > long.MaxValue) return;
            ++CallbackCount;
            long ticks = Stopwatch.GetTimestamp();
            if (ticks - lastCopyTick < Stopwatch.Frequency / 12 || (long)frame.timestamp <= lastTimestamp) return;
            lastCopyTick = ticks; lastTimestamp = (long)frame.timestamp;
            Marshal.Copy(frame.data, incoming, 0, incoming.Length);
            if (pending) ++Replaced;
            pendingTimestamp = lastTimestamp; pending = true;
        }
    }

    public bool Take(out byte[] bytes, out int w, out int h, out long timestamp)
    {
        lock (gate)
        {
            bytes = null; w = width; h = height; timestamp = pendingTimestamp;
            if (!pending) return false;
            var swap = returned; returned = incoming; incoming = swap;
            bytes = returned; pending = false; return true;
        }
    }

    public bool Close()
    {
        bool unresolved;
        lock (gate) { if (closed) return closeClean; closed = true; ready = false; pending = false; unresolved=opening && !openResolved; }
        bool released=false;
        try { released=!opening || PXR_Enterprise.CloseCamerafor4U(); }
        finally
        {
            lock(Ownership)
            {
                closeClean=released && !unresolved;
                if(owner==this) { if(!closeClean) requiresRestart=true; owner=null; }
            }
        }
        return closeClean;
    }
}
