using System;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>
    /// 【地渊决战坪】考场总控：
    /// 协调【太仪·负衡偶】、3 枚高悬阶梯青铜砝码与 3 座梯形冰蓝配重台；
    /// 破衡时控制砝码断链坠落上限（场上最多同时存在 3 - 已归位数 枚），
    /// 归位时更新 Boss 平衡减伤并通过 ChapterFlowObject 广播申屠旁白进度事件，第 3 枚齐备时触发考场大衡压制。
    /// </summary>
    public sealed class TaiyiBossArenaController : ChapterFlowObject
    {
        [Header("三、考场实体引用")]
        [InspectorName("首领主控（太仪·负衡偶）")] public TaiyiBossController boss;
        [InspectorName("高悬/掉落砝码列表（3枚）")] public TaiyiBalanceWeightInteractable[] weights = Array.Empty<TaiyiBalanceWeightInteractable>();
        [InspectorName("前景配重台列表（3座）")] public TaiyiCounterweightPedestal[] pedestals = Array.Empty<TaiyiCounterweightPedestal>();
        [InspectorName("安全区落点列表（空则按砝码下方投影）")] public Transform[] safeDropPoints = Array.Empty<Transform>();
        [InspectorName("安全区默认地面高度（世界 Y）")] public float arenaFloorY = -80f;

        public int SeatedCount { get; private set; }
        public int DroppedOrFallingCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < weights.Length; i++)
                {
                    if (!weights[i]) continue;
                    var s = weights[i].State;
                    if (s == TaiyiWeightState.Falling || s == TaiyiWeightState.Dropped || s == TaiyiWeightState.HeldMiniature)
                        count++;
                }
                return count;
            }
        }

        public event Action<int, int> SeatedProgressChanged;
        public event Action GreatBalanceTriggered;

        void Awake()
        {
            BindReferences();
        }

        public void BindReferences()
        {
            if (boss) boss.arenaController = this;
            for (int i = 0; i < weights.Length; i++)
            {
                if (!weights[i]) continue;
                weights[i].weightIndex = i;
                weights[i].arenaController = this;
            }
            for (int i = 0; i < pedestals.Length; i++)
            {
                if (!pedestals[i]) continue;
                pedestals[i].pedestalIndex = i;
            }
        }

        /// <summary>首领破衡回调：震落 1 枚尚未坠落的砝码至中前方安全区（不重复刷出）。</summary>
        public TaiyiBalanceWeightInteractable OnBossBalanceBroken(TaiyiBossController source, string reason, bool dropImmediately = false)
        {
            int required = boss && boss.profile ? boss.profile.totalRequiredWeights : 3;
            if (SeatedCount + DroppedOrFallingCount >= required)
                return null;

            for (int i = 0; i < weights.Length; i++)
            {
                var w = weights[i];
                if (!w || w.State != TaiyiWeightState.Suspended) continue;

                Vector3 targetFloor = ResolveDropFloorPosition(i, w);
                bool ok = dropImmediately ? w.DropImmediatelyToFloor(targetFloor) : w.TriggerDropFromCeiling(targetFloor);
                return ok ? w : null;
            }
            return null;
        }

        Vector3 ResolveDropFloorPosition(int index, TaiyiBalanceWeightInteractable weight)
        {
            if (weight && weight.dropLandingAnchor)
                return weight.dropLandingAnchor.position;
            if (safeDropPoints != null && index < safeDropPoints.Length && safeDropPoints[index])
                return safeDropPoints[index].position;
            Vector3 p = weight ? weight.transform.position : transform.position;
            return new Vector3(p.x, arenaFloorY, p.z);
        }

        public TaiyiCounterweightPedestal FindNearestAvailablePedestal(Vector3 worldPos)
        {
            TaiyiCounterweightPedestal best = null;
            float bestSqr = float.PositiveInfinity;
            for (int i = 0; i < pedestals.Length; i++)
            {
                var p = pedestals[i];
                if (!p || p.IsOccupied) continue;
                float sqr = (p.SeatWorldPosition - worldPos).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = p;
                }
            }
            return best;
        }

        internal void NotifyWeightSeated(TaiyiBalanceWeightInteractable weight, TaiyiCounterweightPedestal pedestal, LinearRpgController player)
        {
            int seated = 0;
            for (int i = 0; i < pedestals.Length; i++)
            {
                if (pedestals[i] && pedestals[i].IsOccupied)
                    seated++;
            }
            SeatedCount = seated;
            int required = boss && boss.profile ? boss.profile.totalRequiredWeights : 3;

            if (boss)
                boss.SetSeatedWeightCount(SeatedCount);

            string seatedVerb = boss && boss.profile ? boss.profile.weightSeatedVerb : "BossWeightSeated";
            CommitFlowNotification(player, overrideNode: null, verbOverride: $"{seatedVerb}:{SeatedCount}/{required}",
                publishEvenWithoutNode: true, publishEvent: true, recordNode: false);
            SeatedProgressChanged?.Invoke(SeatedCount, required);

            if (SeatedCount >= required && boss && !boss.IsConcluded)
            {
                string supVerb = boss.profile ? boss.profile.arenaSuppressedVerb : "BossSuppressed";
                CommitFlowNotification(player, overrideNode: null, verbOverride: supVerb,
                    publishEvenWithoutNode: true, publishEvent: true, recordNode: false);
                boss.TriggerGreatBalanceSuppression();
                GreatBalanceTriggered?.Invoke();
            }
        }

        public void ResetArena()
        {
            SeatedCount = 0;
            for (int i = 0; i < pedestals.Length; i++)
                pedestals[i]?.ResetPedestal();
            for (int i = 0; i < weights.Length; i++)
                weights[i]?.ResetToSuspended();
            boss?.ResetEncounter();
        }
    }
}
