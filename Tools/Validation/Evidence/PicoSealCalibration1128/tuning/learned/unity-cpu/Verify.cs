using System;
using System.IO;
using System.Globalization;
using System.Diagnostics;
using System.Collections.Generic;
using NarutoVR.LearnedCandidate;
using NarutoVR.LearnedExample;
using NarutoVR.SealLab;
using UnityEngine;

internal static class Verify
{
    static readonly HandSnapshot Left = new HandSnapshot(), Right = new HandSnapshot();
    static int devFrames, syntheticFrames, devEdges, syntheticEdges, stateMismatches;
    static readonly double[] maxError = new double[4];
    static readonly List<long> ticks = new List<long>(26000);
    static long measuredAllocated;
    static readonly Func<long> AllocationCounter = GetAllocationCounter();
    static Func<long> GetAllocationCounter()
    {
        var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
        return method == null ? null : (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
    }

    static void ReadHand(BinaryReader r, HandSnapshot hand)
    {
        byte flags = r.ReadByte();
        hand.connected = (flags & 1) != 0;
        hand.tracked = (flags & 2) != 0;
        hand.fresh = (flags & 4) != 0;
        hand.version = r.ReadInt32();
        hand.observedAt = r.ReadDouble();
        uint mask = r.ReadUInt32();
        for (int i = 0; i < 26; ++i)
        {
            hand.jointValid[i] = (mask & (1u << i)) != 0;
            hand.joints[i].position = new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        }
    }

    static void CompareNumbers(BinaryReader r, SealResult result, int series, bool wide, bool distance)
    {
        for (int k = 0; k < 6; ++k)
        {
            double reference = wide ? r.ReadDouble() : r.ReadSingle();
            double observed = distance ? result.SupportRatio[k] : result.Scores[k];
            double error = Math.Abs(observed-reference);
            if (double.IsNaN(error) || double.IsInfinity(error)) throw new InvalidDataException("Non-finite output.");
            maxError[series] = Math.Max(maxError[series],error);
        }
    }

    static void Attempt(BinaryReader r, SealStream stream, bool development)
    {
        stream.Reset();
        int count = r.ReadInt32();
        for (int i = 0; i < count; ++i)
        {
            double t = r.ReadDouble();
            ReadHand(r, Left);
            ReadHand(r, Right);
            long alloc = AllocationCounter == null ? 0 : AllocationCounter();
            long start = Stopwatch.GetTimestamp();
            // Actual PICO game HandSnapshot and UnityEngine.Pose[] go through the caller adapter.
            var result = ProjectAdapter.Step(stream,t,0,Left,Right);
            long elapsed = Stopwatch.GetTimestamp()-start;
            long bytes = AllocationCounter == null ? 0 : AllocationCounter()-alloc;
            if (development)
            {
                ticks.Add(elapsed);
                measuredAllocated += bytes;
                ++devFrames;
                devEdges += result.EventCount;
            }
            else
            {
                ++syntheticFrames;
                syntheticEdges += result.EventCount;
            }
            CompareNumbers(r,result,0,false,false);
            CompareNumbers(r,result,1,true,true);
            CompareNumbers(r,result,2,false,false);
            CompareNumbers(r,result,3,false,true);
            double ms = r.ReadDouble();
            int reason = r.ReadByte(), candidate = r.ReadByte(), active = r.ReadByte();
            int edges = r.ReadByte(), first = r.ReadByte(), second = r.ReadByte();
            if (result.Milliseconds != ms || reason != (int)result.Reason || candidate != (int)result.Candidate ||
                active != (int)result.Active || edges != result.EventCount ||
                first != (int)result.FirstEvent || second != (int)result.SecondEvent)
            {
                if (++stateMismatches < 4)
                    Console.Error.WriteLine("Decision difference at row {0}, expected time {1:R} got {2:R}, reason {3}/{4}.",
                                            i,ms,result.Milliseconds,reason,(int)result.Reason);
            }
        }
    }

    static double Ms(long ticksValue) { return 1000.0*ticksValue/Stopwatch.Frequency; }
    static double Quantile(double q) { return Ms(ticks[(int)Math.Ceiling(q*ticks.Count)-1]); }
    static void Value(string name, object value)
    {
        Console.WriteLine("{0}={1}",name,Convert.ToString(value,CultureInfo.InvariantCulture));
    }

    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Pass the private conformance vectors file.");
        var start = Stopwatch.GetTimestamp();
        var stream = new SealStream();
        double load = Ms(Stopwatch.GetTimestamp()-start);
        start = Stopwatch.GetTimestamp();
        ProjectAdapter.Step(stream,0,0,Left,Right);
        double firstCall = Ms(Stopwatch.GetTimestamp()-start);
        for (int i = 0; i < 512; ++i)
            ProjectAdapter.Step(stream,i*.02,0,Left,Right);
        // A nonzero attempt origin must preserve both observation ages and the output clock.
        stream.Reset();
        Left.observedAt = Right.observedAt = 1000;
        var shifted = ProjectAdapter.Step(stream,1000.125,1000,Left,Right);
        if (shifted.Milliseconds != 125 || shifted.Reason != FrameReason.Unobserved)
            throw new InvalidDataException("Clock projection");
        try
        {
            ProjectAdapter.Step(stream,1000,1000,Left,Right);
            throw new InvalidDataException("Expected reversed frame time rejection.");
        }
        catch (ArgumentException) { }
        using (var r = new BinaryReader(File.OpenRead(args[0])))
        {
            if (r.ReadInt32()!=1) throw new InvalidDataException("Vector format");
            int synthetic = r.ReadInt32(), dev = r.ReadInt32();
            for (int j = 0; j < synthetic + dev; ++j) Attempt(r,stream,j >= synthetic);
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("Trailing data.");
            Value("syntheticAttempts",synthetic); Value("devAttempts",dev);
        }
        ticks.Sort();
        Value("devFrames",devFrames); Value("syntheticFrames",syntheticFrames);
        Value("devTransitions",devEdges); Value("syntheticTransitions",syntheticEdges);
        Value("stateOrEventDifferences",stateMismatches);
        Value("pythonScoreMaxAbs",maxError[0]); Value("pythonSupportMaxAbs",maxError[1]);
        Value("onnxScoreMaxAbs",maxError[2]); Value("onnxSupportMaxAbs",maxError[3]);
        Value("coldWeightsAndBuffersMs",load); Value("coldFirstStepMs",firstCall);
        Value("warmupSteps",512); Value("p50Ms",Quantile(.50)); Value("p95Ms",Quantile(.95));
        Value("p99Ms",Quantile(.99)); Value("maxMs",Ms(ticks[ticks.Count-1]));
        Value("allocatedBytesAcrossDevSteps",AllocationCounter == null ? -1 : measuredAllocated);
        return stateMismatches != 0 || Array.Exists(maxError,v=>v>1e-5) || devFrames!=25783 || devEdges!=172 ? 1 : 0;
    }
}
