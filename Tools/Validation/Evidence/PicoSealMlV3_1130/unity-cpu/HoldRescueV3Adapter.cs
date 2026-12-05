using System;

namespace NarutoVR.SealGruV3
{
    /// <summary>Configuration for Rule V3 + CompactCausalGRU Coexistence (HoldRescue).</summary>
    public struct HoldRescueConfig
    {
        public float RescueP;
        public float RescueRf;
        public float RescueNoSealCap;
        public double MaxRescueS;
        public float ReleaseVelThr;
        public bool ExitCut;
        public float CutNoSealP;
        public double CutCooldownS;

        /// <summary>Zero-leak 3W_LOPO locked winner: strict zero-regression on blind75 + LiveS2.</summary>
        public static HoldRescueConfig DefaultCons => new HoldRescueConfig
        {
            RescueP = 0.60f,
            RescueRf = 1.25f,
            RescueNoSealCap = 0.40f,
            MaxRescueS = 1.20,
            ReleaseVelThr = 1.80f,
            ExitCut = false,
            CutNoSealP = 0.60f,
            CutCooldownS = 0.35
        };
    }

    public struct HoldRescueResult
    {
        public SealKey Active;
        public SealKey Edge;
        public bool HasEdge;
        public bool IsRescuing;
        public bool ReleaseSpike;
        public GruFrameOutput Gru;
    }

    /// <summary>
    /// Drop-in causal coexistence adapter: Rule V3 owns Entry & Safety; CompactCausalGRU bridges
    /// occluded/drift Hold dropouts guarded by Mahalanobis OOD + causal release-velocity spike break.
    /// </summary>
    public sealed class HoldRescueV3Adapter
    {
        readonly SealGruV3Stream gru;
        readonly HoldRescueConfig cfg;

        SealKey active;
        bool hasRescueStart;
        double rescueStart;
        double lastCutTime = -1e9;
        SealKey lastCutKey;

        public HoldRescueV3Adapter() : this(new SealGruV3Stream(), HoldRescueConfig.DefaultCons) { }

        public HoldRescueV3Adapter(SealGruV3Stream stream, HoldRescueConfig config)
        {
            gru = stream ?? throw new ArgumentNullException(nameof(stream));
            cfg = config;
            Reset();
        }

        public void Reset()
        {
            gru.Reset();
            active = SealKey.None;
            hasRescueStart = false;
            rescueStart = 0.0;
            lastCutTime = -1e9;
            lastCutKey = SealKey.None;
        }

        public HoldRescueResult Step(double now, in HandObservation left, in HandObservation right, string ruleV3SealName)
        {
            return Step(now, in left, in right, SealKeyNames.Parse(ruleV3SealName));
        }

        public HoldRescueResult Step(double now, in HandObservation left, in HandObservation right, SealKey ruleV3Active)
        {
            GruFrameOutput g = gru.Step(now, in left, in right);

            bool relSpike =
                (g.WristSepVel > cfg.ReleaseVelThr) ||
                (g.LeftOpenVel > cfg.ReleaseVelThr * 0.7f) ||
                (active != SealKey.Heng && g.RightOpenVel > cfg.ReleaseVelThr * 0.7f);

            bool inCooldown = (now - lastCutTime < cfg.CutCooldownS) && (ruleV3Active == lastCutKey);

            bool hasEdge = false;
            SealKey edge = SealKey.None;
            bool isRescuing = false;

            if (ruleV3Active != SealKey.None && !inCooldown)
            {
                if (cfg.ExitCut && active == ruleV3Active && relSpike && g.Probs[0] >= cfg.CutNoSealP)
                {
                    active = SealKey.None;
                    hasRescueStart = false;
                    lastCutTime = now;
                    lastCutKey = ruleV3Active;
                    hasEdge = true;
                    edge = SealKey.None;
                }
                else
                {
                    if (active != ruleV3Active)
                    {
                        active = ruleV3Active;
                        hasEdge = true;
                        edge = active;
                    }
                    hasRescueStart = false;
                }
            }
            else if (active != SealKey.None)
            {
                if (!hasRescueStart)
                {
                    hasRescueStart = true;
                    rescueStart = now;
                }
                double rescueDur = now - rescueStart;
                int actIdx = (int)active;
                bool avail = g.LeftPresent && (active == SealKey.Heng || (g.RightPresent && g.PairOk));
                bool canRescue =
                    avail &&
                    !relSpike &&
                    g.Probs[actIdx] >= cfg.RescueP &&
                    g.Probs[0] < cfg.RescueNoSealCap &&
                    g.SupportRatio[actIdx] <= cfg.RescueRf &&
                    rescueDur <= cfg.MaxRescueS;

                if (canRescue)
                {
                    isRescuing = true;
                }
                else
                {
                    active = SealKey.None;
                    hasRescueStart = false;
                    hasEdge = true;
                    edge = SealKey.None;
                }
            }

            return new HoldRescueResult
            {
                Active = active,
                Edge = edge,
                HasEdge = hasEdge,
                IsRescuing = isRescuing,
                ReleaseSpike = relSpike,
                Gru = g
            };
        }
    }
}
