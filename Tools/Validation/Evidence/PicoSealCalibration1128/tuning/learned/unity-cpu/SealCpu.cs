using System;
using System.IO;
using UnityEngine;

namespace NarutoVR.LearnedCandidate
{
    // Wrap the capture arrays for this call. Pose rotations are never read.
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
                throw new ArgumentException("Expected 26 joints, 26 valid bits and a finite observation stamp.");
        }
    }

    public enum FrameReason { Pass, NoSeal, Unobserved, OutsideSupport, Ambiguous }
    public enum SealKey { None, Lv, Gui, Heng, Ju, Zhun }

    // EventCount distinguishes an exit (None) from a frame without events.
    // Scores and SupportRatio borrow the stream's workspace until its next Step.
    public struct SealResult
    {
        public double Milliseconds;
        public float[] Scores;
        public double[] SupportRatio;
        public FrameReason Reason;
        public SealKey Candidate, Active, FirstEvent, SecondEvent;
        public int EventCount;

        internal void Emit(int value)
        {
            if (EventCount == 0) FirstEvent = (SealKey)value;
            else SecondEvent = (SealKey)value;
            EventCount++;
        }
    }

    public sealed class SealStream
    {
        const double Ttl = .120, Skew = .060;
        const int Features = 118, Hidden = 32, Classes = 6;
        static readonly int[] Roots = { 3, 7, 12, 17, 22 };
        static readonly int[] Tips = { 5, 10, 15, 20, 25 };
        static readonly int[] PairJoints = { 1, 0, 5, 10, 15, 20, 25 };
        static readonly Vector3 Missing = new Vector3(float.NaN, float.NaN, float.NaN);

        // Packed row-major, exactly one float32 conversion from the locked JSON.
        readonly float[] mean, scale, first, firstBias, second, secondBias, centers, radii;
        readonly double enterP, exitP, margin, factor, enterS, exitS;
        readonly Vector3[][] points = { new Vector3[26], new Vector3[26] };
        readonly Vector3[][] axes = { new Vector3[3], new Vector3[3] };
        readonly float[] sizes = new float[2], features = new float[Features];
        readonly float[] input = new float[Features * 2], hidden = new float[Hidden], scores = new float[Classes];
        readonly double[] ratios = new double[Classes];
        readonly bool[] present = new bool[2], current = new bool[2];
        readonly int[] versions = new int[2];
        readonly double[] stamps = new double[2], used = new double[2];
        double previousTime, began, loss;
        int pending, active;

        public SealStream()
        {
            using (var stream = typeof(SealStream).Assembly.GetManifestResourceStream("FrozenSealWeights"))
            using (var reader = new BinaryReader(stream ?? throw new InvalidDataException("Missing embedded weights.")))
            {
                if (reader.ReadInt32() != 1) throw new InvalidDataException("Unsupported model format.");
                mean = Read(reader, Features); scale = Read(reader, Features);
                first = Read(reader, Hidden * Features * 2); firstBias = Read(reader, Hidden);
                second = Read(reader, Classes * Hidden); secondBias = Read(reader, Classes);
                centers = Read(reader, Classes * Features); radii = Read(reader, Classes);
                enterP = reader.ReadDouble(); exitP = reader.ReadDouble(); margin = reader.ReadDouble();
                factor = reader.ReadDouble(); enterS = reader.ReadDouble(); exitS = reader.ReadDouble();
                if (stream.Position != stream.Length) throw new InvalidDataException("Trailing model data.");
            }
            Reset();
        }

        static float[] Read(BinaryReader reader, int count)
        {
            var result = new float[count];
            for (int i = 0; i < count; ++i) result[i] = reader.ReadSingle();
            return result;
        }

        // Call at each physical attempt start, including a retry after an abort.
        public void Reset()
        {
            previousTime = began = loss = double.NaN;
            pending = active = 0;
            for (int side = 0; side < 2; ++side)
            {
                stamps[side] = used[side] = double.NegativeInfinity;
                versions[side] = 0;
            }
        }

        public SealResult Step(double time, HandObservation left, HandObservation right)
        {
            if (double.IsNaN(time) || double.IsInfinity(time) || time < 0 || time < previousTime)
                throw new ArgumentException("Expected finite nondecreasing attempt-relative seconds.");
            left.Validate();
            right.Validate();
            Prepare(time, 0, left);
            Prepare(time, 1, right);
            bool synchronized = Math.Abs(left.ObservedAt - right.ObservedAt) <= Skew;
            Geometry(synchronized);
            Forward();
            return Update(time, left.ObservedAt, right.ObservedAt, synchronized);
        }

        static bool Finite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
        static bool Finite(Vector3 v) { return Finite(v.x) && Finite(v.y) && Finite(v.z); }
        static float Length(Vector3 v) { return (float)Math.Sqrt(Vector3.Dot(v, v)); }
        static Vector3 Unit(Vector3 v)
        {
            float len = Length(v);
            return len > 1e-6f ? v / len : Missing;
        }

        void Prepare(double time, int side, HandObservation h)
        {
            double age = time - h.ObservedAt;
            bool consistent = (h.ObservedAt == stamps[side]) ==
                (!double.IsNegativeInfinity(stamps[side]) && h.Version == versions[side]);
            bool valid = h.Connected && h.Tracked && h.Fresh && age >= 0 && age <= Ttl &&
                consistent && h.ObservedAt >= stamps[side];
            if (valid)
            {
                versions[side] = h.Version;
                stamps[side] = h.ObservedAt;
            }
            current[side] = valid;
            for (int i = 0; i < 26; ++i)
            {
                Vector3 v = h.Joints[i].position;
                points[side][i] = valid && h.JointValid[i] && Finite(v) ? v : Missing;
            }
        }

        void Project(int offset, Vector3 v, Vector3[] basis, float divisor)
        {
            for (int j = 0; j < 3; ++j) features[offset + j] = Vector3.Dot(v, basis[j]) / divisor;
        }

        void HandGeometry(int side)
        {
            Vector3[] q = points[side], basis = axes[side];
            Vector3 width = q[7] - q[22];
            float len = Length(width);
            float divisor = len > .015f && len < .18f ? len : float.NaN;
            sizes[side] = divisor;
            basis[0] = Unit(width);
            basis[2] = Unit(Vector3.Cross(basis[0], (q[7] + q[22]) * .5f - q[1]));
            basis[1] = Vector3.Cross(basis[2], basis[0]);
            int offset = side * 44, count = 0;
            for (int f = 0; f < 5; ++f)
            {
                Vector3 tip = q[Tips[f]], root = q[Roots[f]], span = tip - root;
                Project(offset + 3 * f, span, basis, divisor);
                Project(offset + 15 + 3 * f, Unit(q[Roots[f] + 1] - root), basis, 1);
                features[offset + 30 + f] = Length(tip - q[1]) / divisor;
                if (f > 0) features[offset + 34 + f] = Length(tip - q[5]) / divisor;
                features[offset + 39 + f] = Length(span) / divisor;
                if (Finite(tip.x)) count++;
            }
            present[side] = Finite(basis[0]) && Finite(basis[1]) && Finite(basis[2]) && count >= 2;
        }

        void Geometry(bool synchronized)
        {
            HandGeometry(0);
            HandGeometry(1);
            if (!current[0] || !current[1] || !synchronized)
            {
                for (int i = 88; i < Features; ++i) features[i] = float.NaN;
                return;
            }
            float size = (sizes[0] + sizes[1]) * .5f;
            for (int j = 0; j < PairJoints.Length; ++j)
            {
                int k = PairJoints[j];
                Project(88 + 3 * j, points[1][k] - points[0][k], axes[0], size);
            }
            for (int i = 0; i < 3; ++i)
                for (int j = 0; j < 3; ++j)
                    features[109 + 3 * i + j] = Vector3.Dot(axes[0][i], axes[1][j]);
        }

        static void Dense(float[] values, float[] weights, float[] bias, float[] output, bool relu)
        {
            for (int j = 0; j < output.Length; ++j)
            {
                int offset = j * values.Length;
                float sum = 0;
                for (int i = 0; i < values.Length; ++i) sum += values[i] * weights[offset + i];
                sum += bias[j];
                output[j] = relu ? Math.Max(sum, 0f) : sum;
            }
        }

        void Forward()
        {
            int count = 0;
            for (int i = 0; i < Features; ++i)
            {
                bool valid = Finite(features[i]);
                input[i + Features] = valid ? 1f : 0f;
                input[i] = valid ? Math.Max(-5f, Math.Min(5f, (features[i] - mean[i]) / scale[i])) : 0f;
                if (valid) count++;
            }
            Dense(input, first, firstBias, hidden, true);
            Dense(hidden, second, secondBias, scores, false);
            float max = scores[0], total = 0f;
            for (int k = 1; k < Classes; ++k) max = Math.Max(max, scores[k]);
            for (int k = 0; k < Classes; ++k)
            {
                scores[k] = (float)Math.Exp(scores[k] - max);
                total += scores[k];
                float squared = 0;
                for (int i = 0; i < Features; ++i)
                {
                    float delta = input[i] - centers[k * Features + i];
                    squared += delta * delta * input[i + Features];
                }
                ratios[k] = Math.Sqrt((double)squared / Math.Max(1, count)) / radii[k];
            }
            for (int k = 0; k < Classes; ++k) scores[k] /= total;
        }

        bool Available(int key, bool synchronized)
        {
            return present[0] && (key == (int)SealKey.Heng || (present[1] && synchronized));
        }

        // Match Python round(milliseconds, 1), including binary floats close to a decimal midpoint.
        static double RoundMs(double time)
        {
            double ms = time * 1000, high = ms * 8, low = ms * 2, scaled = high + low;
            double integral = Math.Floor(scaled);
            if (scaled - integral == .5)
            {
                double residual = low - (scaled - high);
                if (residual != 0) return (residual > 0 ? integral + 1 : integral) / 10;
            }
            return Math.Round(scaled, MidpointRounding.ToEven) / 10;
        }

        SealResult Update(double now, double left, double right, bool synchronized)
        {
            bool gap = now - previousTime > Ttl;
            previousTime = now;
            var result = new SealResult { Milliseconds = RoundMs(now), Scores = scores, SupportRatio = ratios };
            if (active != 0 && (gap || !Available(active, synchronized)))
            {
                result.Emit(0);
                active = 0;
                loss = double.NaN;
            }
            int best = 0;
            for (int k = 1; k < Classes; ++k) if (scores[k] > scores[best]) best = k;
            float runnerUp = float.NegativeInfinity;
            for (int k = 0; k < Classes; ++k) if (k != best) runnerUp = Math.Max(runnerUp, scores[k]);
            double threshold = best != 0 && best == active ? exitP : enterP;
            if (!Available(best, synchronized)) result.Reason = FrameReason.Unobserved;
            else if (ratios[best] > factor) result.Reason = FrameReason.OutsideSupport;
            else if (scores[best] < (float)threshold || scores[best] - runnerUp < margin) result.Reason = FrameReason.Ambiguous;
            else result.Reason = best == 0 ? FrameReason.NoSeal : FrameReason.Pass;

            int candidate = result.Reason == FrameReason.Pass ? best : 0;
            if (active != 0 && active != candidate)
            {
                if (double.IsNaN(loss)) loss = now;
                if (now - loss >= exitS)
                {
                    result.Emit(0);
                    active = 0;
                }
            }
            else loss = double.NaN;
            if (gap || candidate == 0 || candidate != pending)
            {
                began = double.NaN;
                used[0] = used[1] = double.NegativeInfinity;
            }
            pending = candidate;
            bool pair = candidate != (int)SealKey.Heng;
            if (candidate != 0 && left > used[0] && (!pair || right > used[1]))
            {
                double stamp = pair ? Math.Min(left, right) : left;
                if (double.IsNaN(began) || left - used[0] > Ttl || (pair && right - used[1] > Ttl))
                    began = stamp;
                used[0] = left;
                if (pair) used[1] = right;
                if (active == 0 && stamp - began >= enterS)
                {
                    result.Emit(candidate);
                    active = candidate;
                    loss = double.NaN;
                }
            }
            result.Candidate = (SealKey)candidate;
            result.Active = (SealKey)active;
            return result;
        }
    }
}
