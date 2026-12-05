using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.IO;

internal static class CheckLayout
{
    public static int Main(string[] search)
    {
        if (IntPtr.Size != 8) throw new Exception("64-bit host required");
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            foreach (string dir in search)
            {
                string path = Path.Combine(dir, new AssemblyName(e.Name).Name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        Type t = Assembly.LoadFrom("Android.dll").GetType("PicoRgbFeature+NativeFrame", true);
        string[] fields = { "bytes", "length", "width", "height", "rowStride", "pixelStride", "side", "cameraId", "imageId", "captureTime", "captureMonotonicNs", "convertedTimeValid" };
        int[] expected = { 0, 8, 12, 16, 20, 24, 28, 32, 40, 48, 56, 64 };
        if (Marshal.SizeOf(t) != 72) throw new Exception("descriptor size");
        for (int i = 0; i < fields.Length; ++i)
            if (Marshal.OffsetOf(t, fields[i]).ToInt64() != expected[i]) throw new Exception(fields[i]);
        Console.WriteLine("PASS actual managed NativeFrame = 72 bytes; all 12 ABI field offsets match native ARM64 layout");
        return 0;
    }
}

