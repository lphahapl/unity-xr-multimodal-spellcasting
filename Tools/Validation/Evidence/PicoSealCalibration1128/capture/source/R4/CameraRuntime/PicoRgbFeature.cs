using System;
using System.Runtime.InteropServices;
using UnityEngine.Scripting;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

[Preserve]
public sealed class PicoRgbFrame
{
    // Managed, independent of XR storage. Valid until the next TryGetFrame call; copy before retaining.
    public byte[] bytes;
    public int width, height, rowStride, pixelStride;
    public string format, cameraSide;
    public ulong cameraId, imageId;
    // imageId describes the acquired image only. The runtime may reuse it after release.
    public bool captureTimeValid, imageIdValid, convertedTimeValid;
    public long captureTime, captureMonotonicNs;
    public const string ProviderTimeUnit = "ns";
    public const string ProviderClock = "OpenXR XrTime at image capture";
    public const string ConvertedClock = "CLOCK_MONOTONIC";
}

#if UNITY_EDITOR
[UnityEditor.XR.OpenXR.Features.OpenXRFeature(
    UiName = "PICO RGB Camera Capture",
    Desc = "Acquire independently owned CPU RGBA frames using the active Unity OpenXR session.",
    Company = "NarutoVR",
    Version = "1.0.0",
    FeatureId = PicoRgbFeature.FeatureId,
    OpenxrExtensionStrings = PicoRgbFeature.Extensions,
    BuildTargetGroups = new[] { UnityEditor.BuildTargetGroup.Android })]
#endif
[Preserve]
public class PicoRgbFeature : OpenXRFeature
{
    public const string FeatureId = "narutovr.openxr.pico.rgb-capture";
    public const string Extensions = "XR_PICO_camera_image XR_EXT_future XR_KHR_convert_timespec_time";
    private static readonly object Gate = new object();
    private static ulong instance, session;
    private static byte[] copyBuffer;
    private static IntPtr getProc;
    private static bool extensionsAvailable, clockAvailable, sessionRunning, nativeStarted;
    private static string extensionStatus = "waiting: OpenXR feature has not received an instance";

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeFrame
    {
        public IntPtr bytes;
        public uint length, width, height, rowStride, pixelStride, side;
        public ulong cameraId, imageId;
        public long captureTime, captureMonotonicNs;
        public uint convertedTimeValid;
    }

    private const string LibraryName = "pico_rgb_capture";
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int rgb_start(IntPtr gipa, ulong xrInstance, ulong xrSession, int useClock);
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int rgb_poll(out NativeFrame frame);
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr rgb_status();
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int rgb_release();
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void rgb_stop();

    protected override bool OnInstanceCreate(ulong xrInstance)
    {
        lock (Gate)
        {
            instance = xrInstance;
            getProc = xrGetInstanceProcAddr;
            bool camera = OpenXRRuntime.IsExtensionEnabled("XR_PICO_camera_image");
            bool future = OpenXRRuntime.IsExtensionEnabled("XR_EXT_future");
            clockAvailable = OpenXRRuntime.IsExtensionEnabled("XR_KHR_convert_timespec_time");
            extensionsAvailable = camera && future && getProc != IntPtr.Zero;
            extensionStatus = extensionsAvailable ? "waiting: Unity OpenXR session has not begun"
                : "unavailable: enabled camera=" + camera + ", future=" + future + ", loader=" + (getProc != IntPtr.Zero);
        }
        return true;
    }

    protected override void OnSessionCreate(ulong xrSession)
    {
        lock (Gate) { session = xrSession; sessionRunning = false; }
    }

    protected override void OnSessionBegin(ulong xrSession)
    {
        lock (Gate) { if (session == xrSession) sessionRunning = true; }
    }

    protected override void OnSessionEnd(ulong xrSession)
    {
        lock (Gate)
        {
            if (session != xrSession) return;
            StopCapture();
            sessionRunning = false;
        }
    }

    protected override void OnSessionDestroy(ulong xrSession)
    {
        lock (Gate)
        {
            if (session != xrSession) return;
            StopCapture();
            session = 0;
            sessionRunning = false;
        }
    }

    protected override void OnInstanceDestroy(ulong xrInstance)
    {
        lock (Gate)
        {
            if (instance != xrInstance) return;
            StopCapture();
            instance = session = 0;
            getProc = IntPtr.Zero;
            sessionRunning = extensionsAvailable = clockAvailable = false;
            extensionStatus = "waiting: Unity OpenXR instance ended";
        }
    }

    private static bool Available(out string status)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!extensionsAvailable) { status = extensionStatus; return false; }
        if (!sessionRunning || instance == 0 || session == 0)
        {
            status = "waiting: Unity OpenXR session has not begun";
            return false;
        }
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
        {
            StopCapture();
            status = "unavailable: android.permission.CAMERA not granted";
            return false;
        }
        status = null;
        return true;
#else
        status = "unavailable: Android player required";
        return false;
#endif
    }

    // true = capture started or async creation was accepted; poll TryGetFrame on subsequent updates.
    public static bool TryStart(out string status)
    {
        lock (Gate)
        {
            if (!Available(out status)) return false;
            try
            {
                int result = rgb_start(getProc, instance, session, clockAvailable ? 1 : 0);
                nativeStarted = true;
                status = Marshal.PtrToStringAnsi(rgb_status());
                return result >= 0;
            }
            catch (DllNotFoundException e) { status = "unavailable: " + e.Message; return false; }
            catch (EntryPointNotFoundException e) { status = "failed: " + e.Message; return false; }
        }
    }

    public static bool TryGetFrame(out PicoRgbFrame frame, out string status)
    {
        frame = null;
        lock (Gate)
        {
            if (!Available(out status)) return false;
            if (!nativeStarted) { status = "waiting: call TryStart"; return false; }
            int result = rgb_poll(out NativeFrame value);
            status = Marshal.PtrToStringAnsi(rgb_status());
            if (result != 1) return false;
            try
            {
                int size = checked((int)value.length);
                byte[] copy = copyBuffer;
                if (copy == null || copy.Length != size) copyBuffer = copy = new byte[size];
                Marshal.Copy(value.bytes, copy, 0, copy.Length);
                frame = new PicoRgbFrame
                {
                    bytes = copy, width = (int)value.width, height = (int)value.height,
                    rowStride = (int)value.rowStride, pixelStride = (int)value.pixelStride,
                    format = "RGBA8888", cameraSide = value.side == 1 ? "left" : "right",
                    cameraId = value.cameraId, imageId = value.imageId,
                    captureTime = value.captureTime, captureTimeValid = true, imageIdValid = true,
                    convertedTimeValid = value.convertedTimeValid != 0,
                    captureMonotonicNs = value.captureMonotonicNs
                };
            }
            finally
            {
                if (rgb_release() < 0)
                {
                    status = Marshal.PtrToStringAnsi(rgb_status());
                    frame = null;
                }
            }
            return frame != null;
        }
    }

    public static void StopCapture()
    {
        lock (Gate)
        {
            if (nativeStarted) rgb_stop();
            nativeStarted = false;
            copyBuffer = null;
        }
    }
}
