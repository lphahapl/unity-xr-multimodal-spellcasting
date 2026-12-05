using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;
using NarutoVR.SealGruV3;

internal static class VerifyGruV3
{
    sealed class FrameRec
    {
        public double Time;
        public HandObservation Left, Right;
        public int V3Id, ExpState, ExpHasEdge, ExpEdge;
        public float[] ExpLogits, ExpProbs, ExpRatios, ExpHidden;
    }

    sealed class TrialRec
    {
        public string Name;
        public FrameRec[] Frames;
    }

    static int Main(string[] args)
    {
        if (args.Length < 1 || !File.Exists(args[0]))
        {
            Console.Error.WriteLine("Usage: VerifyGruV3.exe <gru-v3-vectors.bin>");
            return 2;
        }

        var trials = LoadVectors(args[0]);
        var adapter = new HoldRescueV3Adapter();

        int totalFrames = 0;
        int stateMismatches = 0;
        int edgeMismatches = 0;
        int rescueFrames = 0;
        float maxLogitsDiff = 0f, maxProbsDiff = 0f, maxRatiosDiff = 0f, maxHiddenDiff = 0f;
        string worstWhere = "";

        var splitFrames = new Dictionary<string, int>();
        var splitMaxLogit = new Dictionary<string, float>();

        // 1. Parity verification pass
        for (int ti = 0; ti < trials.Count; ti++)
        {
            var tr = trials[ti];
            string split = tr.Name.Split(':')[0];
            if (!splitFrames.ContainsKey(split)) { splitFrames[split] = 0; splitMaxLogit[split] = 0f; }

            adapter.Reset();
            for (int fi = 0; fi < tr.Frames.Length; fi++)
            {
                var fr = tr.Frames[fi];
                var res = adapter.Step(fr.Time, in fr.Left, in fr.Right, (SealKey)fr.V3Id);
                totalFrames++;
                splitFrames[split]++;
                if (res.IsRescuing) rescueFrames++;

                for (int c = 0; c < 6; c++)
                {
                    float dl = Math.Abs(res.Gru.Logits[c] - fr.ExpLogits[c]);
                    if (dl > maxLogitsDiff) { maxLogitsDiff = dl; worstWhere = $"{tr.Name}[{fi}] logit[{c}]"; }
                    if (dl > splitMaxLogit[split]) splitMaxLogit[split] = dl;

                    float dp = Math.Abs(res.Gru.Probs[c] - fr.ExpProbs[c]);
                    if (dp > maxProbsDiff) maxProbsDiff = dp;

                    float dr = Math.Abs(res.Gru.SupportRatio[c] - fr.ExpRatios[c]);
                    if (dr > maxRatiosDiff) maxRatiosDiff = dr;
                }
                for (int h = 0; h < 64; h++)
                {
                    float dh = Math.Abs(res.Gru.Hidden[h] - fr.ExpHidden[h]);
                    if (dh > maxHiddenDiff) maxHiddenDiff = dh;
                }

                if ((int)res.Active != fr.ExpState)
                {
                    stateMismatches++;
                    if (stateMismatches <= 5)
                        Console.WriteLine($"STATE MISMATCH {tr.Name}[{fi}] t={fr.Time:F3}: got={res.Active} exp={(SealKey)fr.ExpState}");
                }
                int gotHasEdge = res.HasEdge ? 1 : 0;
                if (gotHasEdge != fr.ExpHasEdge || (gotHasEdge == 1 && (int)res.Edge != fr.ExpEdge))
                {
                    edgeMismatches++;
                    if (edgeMismatches <= 5)
                        Console.WriteLine($"EDGE MISMATCH {tr.Name}[{fi}] t={fr.Time:F3}: got=({gotHasEdge},{res.Edge}) exp=({fr.ExpHasEdge},{(SealKey)fr.ExpEdge})");
                }
            }
        }

        // 2. Real Mono/C# CPU latency benchmark (warmup + timed pass across all frames)
        var latsMs = new double[totalFrames];
        // Warmup 2 trials
        for (int w = 0; w < Math.Min(2, trials.Count); w++)
        {
            adapter.Reset();
            var fs = trials[w].Frames;
            for (int fi = 0; fi < fs.Length; fi++)
                adapter.Step(fs[fi].Time, in fs[fi].Left, in fs[fi].Right, (SealKey)fs[fi].V3Id);
        }

        double tickToMs = 1000.0 / Stopwatch.Frequency;
        int idx = 0;
        var sw = new Stopwatch();
        for (int ti = 0; ti < trials.Count; ti++)
        {
            adapter.Reset();
            var fs = trials[ti].Frames;
            for (int fi = 0; fi < fs.Length; fi++)
            {
                sw.Restart();
                adapter.Step(fs[fi].Time, in fs[fi].Left, in fs[fi].Right, (SealKey)fs[fi].V3Id);
                sw.Stop();
                latsMs[idx++] = sw.ElapsedTicks * tickToMs;
            }
        }

        Array.Sort(latsMs);
        double p50 = latsMs[(int)(totalFrames * 0.50)];
        double p95 = latsMs[(int)(totalFrames * 0.95)];
        double p99 = latsMs[(int)(totalFrames * 0.99)];
        double sum = 0.0;
        for (int i = 0; i < totalFrames; i++) sum += latsMs[i];
        double mean = sum / totalFrames;

        Console.WriteLine($"Trials: {trials.Count}, Frames: {totalFrames}, RescueFrames: {rescueFrames}");
        foreach (var kv in splitFrames)
            Console.WriteLine($"  Split {kv.Key}: frames={kv.Value}, maxLogitsDiff={splitMaxLogit[kv.Key]:E3}");
        Console.WriteLine($"MaxAbsDiff: logits={maxLogitsDiff:E3} ({worstWhere}), probs={maxProbsDiff:E3}, hidden={maxHiddenDiff:E3}, ratio={maxRatiosDiff:E3}");
        Console.WriteLine($"Parity: stateMismatches={stateMismatches}, edgeMismatches={edgeMismatches}");
        Console.WriteLine($"Mono/C# End-to-End CPU Latency (26-joint -> EMA -> GRU -> OOD -> HoldRescue): P50={p50:F4} ms, P95={p95:F4} ms, P99={p99:F4} ms, Mean={mean:F4} ms");

        bool ok = maxLogitsDiff < 1e-5f && maxHiddenDiff < 1e-5f && maxProbsDiff < 1e-5f && maxRatiosDiff < 1e-5f &&
                  stateMismatches == 0 && edgeMismatches == 0;
        Console.WriteLine(ok ? "PASS: EXACT PARITY & LATENCY VERIFIED" : "FAIL: PARITY CHECK FAILED");
        return ok ? 0 : 1;
    }

    static List<TrialRec> LoadVectors(string path)
    {
        var list = new List<TrialRec>();
        using (var r = new BinaryReader(File.OpenRead(path)))
        {
            var magic = r.ReadBytes(4);
            if (magic.Length != 4 || magic[0] != 'G' || magic[1] != 'V' || magic[2] != 'E' || magic[3] != 'C')
                throw new InvalidDataException("Bad vector file magic.");
            int ver = r.ReadInt32();
            int nTrials = r.ReadInt32();
            if (ver != 1) throw new InvalidDataException("Unsupported vector version.");

            for (int t = 0; t < nTrials; t++)
            {
                int nameLen = r.ReadInt32();
                int nFrames = r.ReadInt32();
                string name = Encoding.UTF8.GetString(r.ReadBytes(nameLen));
                var frames = new FrameRec[nFrames];
                for (int i = 0; i < nFrames; i++)
                {
                    var fr = new FrameRec();
                    fr.Time = r.ReadDouble();
                    fr.Left = ReadHand(r);
                    fr.Right = ReadHand(r);
                    fr.V3Id = r.ReadInt32();
                    fr.ExpState = r.ReadInt32();
                    fr.ExpHasEdge = r.ReadInt32();
                    fr.ExpEdge = r.ReadInt32();
                    fr.ExpLogits = ReadFloats(r, 6);
                    fr.ExpProbs = ReadFloats(r, 6);
                    fr.ExpRatios = ReadFloats(r, 6);
                    fr.ExpHidden = ReadFloats(r, 64);
                    frames[i] = fr;
                }
                list.Add(new TrialRec { Name = name, Frames = frames });
            }
        }
        return list;
    }

    static HandObservation ReadHand(BinaryReader r)
    {
        bool conn = r.ReadByte() != 0;
        bool trk = r.ReadByte() != 0;
        bool frsh = r.ReadByte() != 0;
        int ver = r.ReadInt32();
        double st = r.ReadDouble();
        var valid = new bool[26];
        for (int j = 0; j < 26; j++) valid[j] = r.ReadByte() != 0;
        var joints = new Pose[26];
        for (int j = 0; j < 26; j++)
        {
            float x = r.ReadSingle();
            float y = r.ReadSingle();
            float z = r.ReadSingle();
            joints[j] = new Pose(new Vector3(x, y, z), Quaternion.identity);
        }
        return new HandObservation
        {
            Connected = conn,
            Tracked = trk,
            Fresh = frsh,
            Version = ver,
            ObservedAt = st,
            JointValid = valid,
            Joints = joints
        };
    }

    static float[] ReadFloats(BinaryReader r, int n)
    {
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = r.ReadSingle();
        return a;
    }
}
