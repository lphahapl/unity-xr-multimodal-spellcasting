using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace NarutoVR.SealGruV3
{
    /// <summary>Raw 26-joint hand observation (matches SealCpu.HandObservation; rotations unused).</summary>
    public struct HandObservation
    {
        public bool Connected, Tracked, Fresh;
        public int Version;
        public double ObservedAt;
        public Pose[] Joints;
        public bool[] JointValid;

        internal void Validate()
        {
            if (Joints == null || Joints.Length != 26 || JointValid == null || JointValid.Length != 26 ||
                double.IsNaN(ObservedAt) || double.IsInfinity(ObservedAt))
                throw new ArgumentException("Expected 26 joints, 26 valid bits, and a finite observation stamp.");
        }
    }

    public enum SealKey { None = 0, Lv = 1, Gui = 2, Heng = 3, Ju = 4, Zhun = 5 }

    public static class SealKeyNames
    {
        public static readonly string[] Names = { "", "律印", "规印", "衡印", "矩印", "准印" };

        public static SealKey Parse(string name)
        {
            if (string.IsNullOrEmpty(name)) return SealKey.None;
            for (int i = 1; i < Names.Length; i++)
                if (string.Equals(name, Names[i], StringComparison.Ordinal)) return (SealKey)i;
            return SealKey.None;
        }

        public static string ToSealName(this SealKey key)
        {
            int idx = (int)key;
            return (idx >= 0 && idx < Names.Length) ? Names[idx] : "";
        }
    }

    /// <summary>Zero-allocation per-frame GRU + Mahalanobis OOD + release-velocity output.</summary>
    public struct GruFrameOutput
    {
        public double Milliseconds;
        public float[] Logits;       // length 6 (borrowed workspace)
        public float[] Probs;        // length 6 (borrowed workspace)
        public float[] SupportRatio; // length 6 (borrowed workspace)
        public float[] Hidden;       // length 64 (borrowed workspace)
        public bool LeftPresent, RightPresent, PairOk;
        public float WristSepVel, LeftOpenVel, RightOpenVel;
    }

    /// <summary>
    /// Zero-dependency pure-C# streaming runtime for LearnedV3 CompactCausalGRU (38,982 params).
    /// Embeds FrozenGruV3Weights.bin as an assembly manifest resource (no ONNX Runtime required).
    /// </summary>
    public sealed class SealGruV3Stream
    {
        public const int CompactDim = 68;
        public const int VelDim = 36;
        public const int InputDim = 208;
        public const int HiddenDim = 64;
        public const int ClassCount = 6;

        const double Ttl = 0.120;
        const double Skew = 0.060;
        const double TauFast = 0.045;
        const double TauSlow = 0.160;
        const float EpsLn = 1e-5f;

        static readonly int[] Roots = { 3, 7, 12, 17, 22 };
        static readonly int[] Interms = { 4, 8, 13, 18, 23 };
        static readonly int[] Tips = { 5, 10, 15, 20, 25 };
        static readonly int[] VelInComp = {
            9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21,
            35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47,
            58, 59, 60, 61, 62, 63, 64, 65, 66, 67
        };
        static readonly int[] GroupStart = { 0, 26, 52 };
        static readonly int[] GroupEnd = { 26, 52, 68 };
        static readonly Vector3 NanVec = new Vector3(float.NaN, float.NaN, float.NaN);

        // Frozen weights & statistics
        readonly float[] mean, scale, centers, invVars, radii;
        readonly float[] projW, projB, projLnW, projLnB;
        readonly float[] gruWih, gruBih, gruWhh, gruBhh;
        readonly float[] normW, normB, headW, headB;

        // ClockFilter state
        readonly bool[] hasLastVer = new bool[2];
        readonly int[] lastVer = new int[2];
        readonly double[] lastSt = new double[2];

        // Temporal EMA filter state
        bool hasLastTime;
        double lastTime;
        readonly bool[] hasGroupStamp = new bool[3];
        readonly double[] groupStamp = new double[3];
        readonly float[] fast = new float[CompactDim];
        readonly float[] slow = new float[CompactDim];
        readonly float[] prevFast = new float[CompactDim];
        readonly float[] rawCompact = new float[CompactDim];
        readonly float[] deltaCompact = new float[CompactDim];
        readonly float[] dxDt = new float[CompactDim];

        // Geometry scratchpads
        readonly Vector3[][] cleanPos = { new Vector3[26], new Vector3[26] };
        readonly Vector3[][] basis = { new Vector3[3], new Vector3[3] };
        readonly Vector3[] palmNormals = new Vector3[2];
        readonly float[] scales = new float[2];
        readonly bool[] current = new bool[2];
        readonly bool[] present = new bool[2];
        readonly double[] stamps = new double[2];
        readonly Vector3[] spanU = new Vector3[5];

        // Neural network scratchpads (zero heap allocations per Step)
        readonly float[] zc = new float[CompactDim];
        readonly float[] mc = new float[CompactDim];
        readonly float[] input = new float[InputDim];
        readonly float[] zBuf = new float[HiddenDim];
        readonly float[] gi = new float[HiddenDim * 3];
        readonly float[] gh = new float[HiddenDim * 3];
        readonly float[] hidden = new float[HiddenDim];
        readonly float[] normBuf = new float[HiddenDim];
        readonly float[] logits = new float[ClassCount];
        readonly float[] probs = new float[ClassCount];
        readonly float[] ratios = new float[ClassCount];

        public SealGruV3Stream() : this(OpenEmbeddedResource()) { }

        public SealGruV3Stream(string weightsFilePath)
        {
            using (var fs = File.OpenRead(weightsFilePath))
                LoadWeights(fs, out mean, out scale, out centers, out invVars, out radii,
                    out projW, out projB, out projLnW, out projLnB,
                    out gruWih, out gruBih, out gruWhh, out gruBhh,
                    out normW, out normB, out headW, out headB);
            Reset();
        }

        public SealGruV3Stream(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            using (stream)
                LoadWeights(stream, out mean, out scale, out centers, out invVars, out radii,
                    out projW, out projB, out projLnW, out projLnB,
                    out gruWih, out gruBih, out gruWhh, out gruBhh,
                    out normW, out normB, out headW, out headB);
            Reset();
        }

        static Stream OpenEmbeddedResource()
        {
            var asm = Assembly.GetExecutingAssembly();
            var s = asm.GetManifestResourceStream("FrozenGruV3Weights");
            if (s == null)
                throw new InvalidOperationException("Embedded resource 'FrozenGruV3Weights' not found in assembly.");
            return s;
        }

        static void LoadWeights(
            Stream stream,
            out float[] mean, out float[] scale, out float[] centers, out float[] invVars, out float[] radii,
            out float[] projW, out float[] projB, out float[] projLnW, out float[] projLnB,
            out float[] gruWih, out float[] gruBih, out float[] gruWhh, out float[] gruBhh,
            out float[] normW, out float[] normB, out float[] headW, out float[] headB)
        {
            using (var r = new BinaryReader(stream))
            {
                var magic = r.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != 'S' || magic[1] != 'G' || magic[2] != 'R' || magic[3] != 'U')
                    throw new InvalidDataException("Invalid FrozenGruV3Weights header magic.");
                int ver = r.ReadInt32();
                int dComp = r.ReadInt32();
                int dVel = r.ReadInt32();
                int inDim = r.ReadInt32();
                int hid = r.ReadInt32();
                int cls = r.ReadInt32();
                if (ver != 1 || dComp != CompactDim || dVel != VelDim || inDim != InputDim || hid != HiddenDim || cls != ClassCount)
                    throw new InvalidDataException("FrozenGruV3Weights dimension/version mismatch.");

                mean = ReadFloats(r, CompactDim);
                scale = ReadFloats(r, CompactDim);
                centers = ReadFloats(r, ClassCount * CompactDim);
                invVars = ReadFloats(r, ClassCount * CompactDim);
                radii = ReadFloats(r, ClassCount);
                projW = ReadFloats(r, HiddenDim * InputDim);
                projB = ReadFloats(r, HiddenDim);
                projLnW = ReadFloats(r, HiddenDim);
                projLnB = ReadFloats(r, HiddenDim);
                gruWih = ReadFloats(r, HiddenDim * 3 * HiddenDim);
                gruBih = ReadFloats(r, HiddenDim * 3);
                gruWhh = ReadFloats(r, HiddenDim * 3 * HiddenDim);
                gruBhh = ReadFloats(r, HiddenDim * 3);
                normW = ReadFloats(r, HiddenDim);
                normB = ReadFloats(r, HiddenDim);
                headW = ReadFloats(r, ClassCount * HiddenDim);
                headB = ReadFloats(r, ClassCount);
            }
        }

        static float[] ReadFloats(BinaryReader r, int count)
        {
            var arr = new float[count];
            for (int i = 0; i < count; i++) arr[i] = r.ReadSingle();
            return arr;
        }

        public void Reset()
        {
            for (int s = 0; s < 2; s++)
            {
                hasLastVer[s] = false;
                lastVer[s] = 0;
                lastSt[s] = double.NegativeInfinity;
            }
            hasLastTime = false;
            lastTime = 0.0;
            for (int g = 0; g < 3; g++)
            {
                hasGroupStamp[g] = false;
                groupStamp[g] = 0.0;
            }
            for (int i = 0; i < CompactDim; i++)
            {
                fast[i] = float.NaN;
                slow[i] = float.NaN;
                prevFast[i] = float.NaN;
                rawCompact[i] = float.NaN;
                deltaCompact[i] = 0f;
                dxDt[i] = 0f;
            }
            Array.Clear(hidden, 0, HiddenDim);
        }

        public GruFrameOutput Step(double now, in HandObservation left, in HandObservation right)
        {
            left.Validate();
            right.Validate();

            CleanSide(0, now, in left);
            CleanSide(1, now, in right);

            bool pairOk = ExtractCompactStatic();
            StepTemporalFilter(now);
            BuildInputAndMahalanobis();
            StepGruForward();

            float wSepVel = IsFinite(dxDt[58]) ? dxDt[58] : 0f;
            float lOpen = 0f, rOpen = 0f;
            for (int k = 0; k < 5; k++)
            {
                float lv = dxDt[14 + k];
                if (lv > 0f) lOpen += lv;
                float rv = dxDt[40 + k];
                if (rv > 0f) rOpen += rv;
            }
            lOpen *= 0.2f;
            rOpen *= 0.2f;

            return new GruFrameOutput
            {
                Milliseconds = now * 1000.0,
                Logits = logits,
                Probs = probs,
                SupportRatio = ratios,
                Hidden = hidden,
                LeftPresent = present[0],
                RightPresent = present[1],
                PairOk = pairOk,
                WristSepVel = wSepVel,
                LeftOpenVel = lOpen,
                RightOpenVel = rOpen
            };
        }

        void CleanSide(int side, double now, in HandObservation obs)
        {
            double st = obs.ObservedAt;
            stamps[side] = st;
            double age = now - st;
            bool ok = obs.Connected && obs.Tracked && obs.Fresh && age >= 0.0 && age <= Ttl;
            if (ok)
            {
                bool sameSt = (st == lastSt[side]);
                bool sameVer = hasLastVer[side] && (obs.Version == lastVer[side]);
                if (st < lastSt[side] || sameSt != sameVer)
                    ok = false;
                else
                {
                    lastSt[side] = st;
                    lastVer[side] = obs.Version;
                    hasLastVer[side] = true;
                }
            }
            current[side] = ok;
            var dst = cleanPos[side];
            if (ok)
            {
                for (int j = 0; j < 26; j++)
                {
                    Vector3 p = obs.Joints[j].position;
                    dst[j] = (obs.JointValid[j] && IsFinite(p)) ? p : NanVec;
                }
            }
            else
            {
                for (int j = 0; j < 26; j++) dst[j] = NanVec;
            }
        }

        bool ExtractCompactStatic()
        {
            for (int side = 0; side < 2; side++)
            {
                var q = cleanPos[side];
                int off = side * 26;
                Vector3 width = q[7] - q[22];
                float sc = Norm(width);
                if (!(sc > 0.015f && sc < 0.18f)) sc = float.NaN;
                scales[side] = sc;

                Vector3 bx = Unit(width);
                Vector3 mid = 0.5f * (q[7] + q[22]) - q[1];
                Vector3 bz = Unit(Cross(bx, mid));
                Vector3 by = Cross(bz, bx);
                basis[side][0] = bx;
                basis[side][1] = by;
                basis[side][2] = bz;

                float sign = (side == 0) ? 1f : -1f;
                palmNormals[side] = Unit(Cross(q[7] - q[1], q[22] - q[1]) * sign);

                int finiteTips = 0;
                for (int f = 0; f < 5; f++)
                {
                    Vector3 tip = q[Tips[f]];
                    if (IsFinite(tip.x)) finiteTips++;
                    rawCompact[off + f] = Norm(tip - q[1]) / sc; // 0..4 wrist_tip
                }
                for (int k = 0; k < 4; k++)
                    rawCompact[off + 5 + k] = Norm(q[Tips[k + 1]] - q[Tips[0]]) / sc; // 5..8 thumb_tip

                for (int f = 0; f < 5; f++)
                {
                    Vector3 span = q[Tips[f]] - q[Roots[f]];
                    Vector3 prox = q[Interms[f]] - q[Roots[f]];
                    rawCompact[off + 9 + f] = Norm(span) / sc; // 9..13 span_len
                    Vector3 su = Unit(span);
                    Vector3 pu = Unit(prox);
                    spanU[f] = su;
                    rawCompact[off + 14 + f] = Dot(su, pu); // 14..18 straight
                }
                for (int k = 0; k < 3; k++)
                {
                    rawCompact[off + 19 + k] = Norm(q[Tips[k + 2]] - q[Tips[k + 1]]) / sc; // 19..21 adj_tip_dist
                    rawCompact[off + 22 + k] = Dot(spanU[k + 2], spanU[k + 1]);            // 22..24 adj_dir_cos
                }
                rawCompact[off + 25] = Dot(Unit(q[8] - q[7]), Unit(q[9] - q[8])); // 25 idx_prox_bend

                present[side] = current[side] && IsFinite(bx) && IsFinite(by) && IsFinite(bz) && finiteTips >= 2;
            }

            bool pairOk = current[0] && current[1] && Math.Abs(stamps[0] - stamps[1]) <= Skew;
            if (!pairOk)
            {
                for (int j = 52; j < CompactDim; j++) rawCompact[j] = float.NaN;
                return false;
            }

            float avgScale = 0.5f * (scales[0] + scales[1]);
            var qL = cleanPos[0];
            var qR = cleanPos[1];
            Vector3 dw = qR[1] - qL[1];
            rawCompact[52] = Dot(dw, basis[0][0]) / avgScale;
            rawCompact[53] = Dot(dw, basis[0][1]) / avgScale;
            rawCompact[54] = Dot(dw, basis[0][2]) / avgScale;
            rawCompact[55] = Dot(basis[0][0], basis[1][0]);
            rawCompact[56] = Dot(basis[0][1], basis[1][1]);
            rawCompact[57] = Dot(basis[0][2], basis[1][2]);
            rawCompact[58] = Norm(dw) / avgScale;
            rawCompact[59] = Norm(qR[0] - qL[0]) / avgScale;
            for (int f = 0; f < 5; f++)
                rawCompact[60 + f] = Norm(qR[Tips[f]] - qL[Tips[f]]) / avgScale;
            rawCompact[65] = Norm(qL[10] - qR[5]) / avgScale;
            rawCompact[66] = Norm(qR[10] - qL[5]) / avgScale;
            rawCompact[67] = Dot(palmNormals[0], palmNormals[1]);
            return true;
        }

        void StepTemporalFilter(double now)
        {
            if (hasLastTime && (now < lastTime || now - lastTime > Ttl))
            {
                for (int g = 0; g < 3; g++) hasGroupStamp[g] = false;
                for (int i = 0; i < CompactDim; i++)
                {
                    fast[i] = float.NaN;
                    slow[i] = float.NaN;
                    prevFast[i] = float.NaN;
                }
            }
            hasLastTime = true;
            lastTime = now;

            double st0 = stamps[0], st1 = stamps[1], st2 = Math.Min(st0, st1);
            for (int i = 0; i < CompactDim; i++) dxDt[i] = 0f;

            for (int g = 0; g < 3; g++)
            {
                double st = (g == 0) ? st0 : (g == 1 ? st1 : st2);
                double dt = hasGroupStamp[g] ? (st - groupStamp[g]) : double.PositiveInfinity;
                int lo = GroupStart[g], hi = GroupEnd[g];

                if (dt < 0.0 || dt > Ttl)
                {
                    for (int j = lo; j < hi; j++)
                    {
                        float nv = rawCompact[j];
                        fast[j] = nv;
                        slow[j] = nv;
                        prevFast[j] = nv;
                    }
                }
                else
                {
                    float af = (dt > 0.0) ? (float)(1.0 - Math.Exp(-dt / TauFast)) : 0f;
                    float as_ = (dt > 0.0) ? (float)(1.0 - Math.Exp(-dt / TauSlow)) : 0f;
                    double dtEff = Math.Max(0.015, Math.Min(Ttl, dt > 0.0 ? dt : 0.022));
                    float invDt = (float)(1.0 / dtEff);

                    for (int j = lo; j < hi; j++)
                    {
                        float nv = rawCompact[j];
                        float fo = fast[j];
                        float so = slow[j];
                        prevFast[j] = fo;

                        float fn, sn;
                        if (IsFinite(nv))
                        {
                            fn = IsFinite(fo) ? (fo + af * (nv - fo)) : nv;
                            sn = IsFinite(so) ? (so + as_ * (nv - so)) : nv;
                        }
                        else
                        {
                            fn = float.NaN;
                            sn = float.NaN;
                        }
                        fast[j] = fn;
                        slow[j] = sn;

                        if (IsFinite(fn) && IsFinite(fo))
                        {
                            float d = (fn - fo) * invDt;
                            if (d < -15f) d = -15f;
                            else if (d > 15f) d = 15f;
                            dxDt[j] = d;
                        }
                    }
                }
                groupStamp[g] = st;
                hasGroupStamp[g] = true;
            }

            for (int j = 0; j < CompactDim; j++)
                deltaCompact[j] = (IsFinite(fast[j]) && IsFinite(slow[j])) ? (fast[j] - slow[j]) : 0f;
        }

        void BuildInputAndMahalanobis()
        {
            int maskCount = 0;
            for (int j = 0; j < CompactDim; j++)
            {
                if (IsFinite(fast[j]))
                {
                    mc[j] = 1f;
                    maskCount++;
                    float v = (fast[j] - mean[j]) / scale[j];
                    zc[j] = Clamp5(v);
                }
                else
                {
                    mc[j] = 0f;
                    zc[j] = 0f;
                }
                input[j] = zc[j];
                input[140 + j] = mc[j];
            }

            for (int k = 0; k < VelDim; k++)
            {
                int vi = VelInComp[k];
                if (mc[vi] > 0.5f)
                {
                    input[68 + k] = Clamp5(deltaCompact[vi] / scale[vi]);
                    input[104 + k] = Clamp5(dxDt[vi] / (scale[vi] * 5f));
                }
                else
                {
                    input[68 + k] = 0f;
                    input[104 + k] = 0f;
                }
            }

            float invDenom = 1f / (maskCount > 0 ? maskCount : 1);
            for (int c = 0; c < ClassCount; c++)
            {
                int row = c * CompactDim;
                float sum = 0f;
                for (int j = 0; j < CompactDim; j++)
                {
                    if (mc[j] > 0.5f)
                    {
                        float diff = zc[j] - centers[row + j];
                        sum += diff * diff * invVars[row + j];
                    }
                }
                ratios[c] = (float)Math.Sqrt(sum * invDenom) / radii[c];
            }
        }

        void StepGruForward()
        {
            // 1. proj: Linear(208 -> 64) + LayerNorm + SiLU
            for (int o = 0; o < HiddenDim; o++)
            {
                int row = o * InputDim;
                float s = projB[o];
                for (int i = 0; i < InputDim; i++) s += input[i] * projW[row + i];
                zBuf[o] = s;
            }
            LayerNormInPlace(zBuf, projLnW, projLnB);
            for (int o = 0; o < HiddenDim; o++)
            {
                float v = zBuf[o];
                zBuf[o] = v / (1f + (float)Math.Exp(-v)); // SiLU
            }

            // 2. GRUCell(64 -> 64)
            const int H3 = HiddenDim * 3;
            for (int o = 0; o < H3; o++)
            {
                int row = o * HiddenDim;
                float si = gruBih[o];
                float sh = gruBhh[o];
                for (int i = 0; i < HiddenDim; i++)
                {
                    si += zBuf[i] * gruWih[row + i];
                    sh += hidden[i] * gruWhh[row + i];
                }
                gi[o] = si;
                gh[o] = sh;
            }
            for (int o = 0; o < HiddenDim; o++)
            {
                float r = Sigmoid(gi[o] + gh[o]);
                float u = Sigmoid(gi[HiddenDim + o] + gh[HiddenDim + o]);
                float n = (float)Math.Tanh(gi[HiddenDim * 2 + o] + r * gh[HiddenDim * 2 + o]);
                hidden[o] = (1f - u) * n + u * hidden[o];
            }

            // 3. Residual LayerNorm(z + hidden) + Linear(64 -> 6)
            for (int o = 0; o < HiddenDim; o++) normBuf[o] = zBuf[o] + hidden[o];
            LayerNormInPlace(normBuf, normW, normB);

            float maxLogit = float.NegativeInfinity;
            for (int c = 0; c < ClassCount; c++)
            {
                int row = c * HiddenDim;
                float s = headB[c];
                for (int i = 0; i < HiddenDim; i++) s += normBuf[i] * headW[row + i];
                logits[c] = s;
                if (s > maxLogit) maxLogit = s;
            }

            float expSum = 0f;
            for (int c = 0; c < ClassCount; c++)
            {
                float e = (float)Math.Exp(logits[c] - maxLogit);
                probs[c] = e;
                expSum += e;
            }
            float invExp = 1f / expSum;
            for (int c = 0; c < ClassCount; c++) probs[c] *= invExp;
        }

        static void LayerNormInPlace(float[] x, float[] w, float[] b)
        {
            float sum = 0f;
            for (int i = 0; i < HiddenDim; i++) sum += x[i];
            float mu = sum / HiddenDim;
            float varSum = 0f;
            for (int i = 0; i < HiddenDim; i++)
            {
                float d = x[i] - mu;
                varSum += d * d;
            }
            float invStd = 1f / (float)Math.Sqrt(varSum / HiddenDim + EpsLn);
            for (int i = 0; i < HiddenDim; i++) x[i] = (x[i] - mu) * invStd * w[i] + b[i];
        }

        static float Sigmoid(float v) => 1f / (1f + (float)Math.Exp(-v));
        static float Clamp5(float v) => v < -5f ? -5f : (v > 5f ? 5f : v);
        static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static bool IsFinite(Vector3 v) => IsFinite(v.x) && IsFinite(v.y) && IsFinite(v.z);
        static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        static float Norm(Vector3 v) => (float)Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
        static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        static Vector3 Unit(Vector3 v)
        {
            float n = Norm(v);
            return (n > 1e-6f && IsFinite(n)) ? (v / n) : NanVec;
        }
    }
}
