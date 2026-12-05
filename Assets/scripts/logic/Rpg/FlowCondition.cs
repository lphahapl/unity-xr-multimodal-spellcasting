using System;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>声明式流程门控条件：校验前置已完成节点/阶段以及互斥阻断节点/阶段。</summary>
    [Serializable]
    public sealed class FlowCondition
    {
        [Header("前置必须已完成")]
        [InspectorName("前置阶段")] public RpgStageDefinition[] requiredStages = Array.Empty<RpgStageDefinition>();
        [InspectorName("前置流程节点")] public FlowNodeSO[] requiredFlows = Array.Empty<FlowNodeSO>();
        [InspectorName("额外前置标识")] public string[] extraRequiredIds = Array.Empty<string>();

        [Header("以下任意项已完成则阻断")]
        [InspectorName("阻断阶段")] public RpgStageDefinition[] blockedByStages = Array.Empty<RpgStageDefinition>();
        [InspectorName("阻断流程节点")] public FlowNodeSO[] blockedByFlows = Array.Empty<FlowNodeSO>();
        [InspectorName("额外阻断标识")] public string[] extraBlockedByIds = Array.Empty<string>();

        [Header("提示文案")]
        [InspectorName("前置未满足提示")] public string unmetRequiredReason = "前置条件尚未满足";
        [InspectorName("已阻断提示")] public string blockedReason = "该流程节点已完成或当前不可触发";

        public bool HasRules =>
            HasValidStage(requiredStages) ||
            HasValidFlow(requiredFlows) ||
            HasValidId(extraRequiredIds) ||
            HasValidStage(blockedByStages) ||
            HasValidFlow(blockedByFlows) ||
            HasValidId(extraBlockedByIds);

        public bool IsSatisfied(LinearRpgController rpg, out string reason)
        {
            if (!HasRules)
            {
                reason = null;
                return true;
            }
            if (!rpg)
            {
                reason = HasRequiredRules ? EffectiveUnmetReason : EffectiveBlockedReason;
                return false;
            }
            return IsSatisfied(rpg.IsFlowDone, out reason);
        }

        public bool IsSatisfied(Func<string, bool> isDone, out string reason)
        {
            if (!HasRules)
            {
                reason = null;
                return true;
            }
            if (isDone == null)
            {
                reason = HasRequiredRules ? EffectiveUnmetReason : EffectiveBlockedReason;
                return false;
            }

            if (requiredStages != null)
            {
                for (int i = 0; i < requiredStages.Length; i++)
                {
                    var stage = requiredStages[i];
                    if (!stage || string.IsNullOrWhiteSpace(stage.stageId)) continue;
                    if (!isDone(stage.stageId.Trim()))
                    {
                        reason = EffectiveUnmetReason;
                        return false;
                    }
                }
            }
            if (requiredFlows != null)
            {
                for (int i = 0; i < requiredFlows.Length; i++)
                {
                    var node = requiredFlows[i];
                    if (!node) continue;
                    string id = node.EffectiveId;
                    if (!string.IsNullOrEmpty(id) && !isDone(id))
                    {
                        reason = EffectiveUnmetReason;
                        return false;
                    }
                }
            }
            if (extraRequiredIds != null)
            {
                for (int i = 0; i < extraRequiredIds.Length; i++)
                {
                    string raw = extraRequiredIds[i];
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    if (!isDone(raw.Trim()))
                    {
                        reason = EffectiveUnmetReason;
                        return false;
                    }
                }
            }

            if (blockedByStages != null)
            {
                for (int i = 0; i < blockedByStages.Length; i++)
                {
                    var stage = blockedByStages[i];
                    if (!stage || string.IsNullOrWhiteSpace(stage.stageId)) continue;
                    if (isDone(stage.stageId.Trim()))
                    {
                        reason = EffectiveBlockedReason;
                        return false;
                    }
                }
            }
            if (blockedByFlows != null)
            {
                for (int i = 0; i < blockedByFlows.Length; i++)
                {
                    var node = blockedByFlows[i];
                    if (!node) continue;
                    string id = node.EffectiveId;
                    if (!string.IsNullOrEmpty(id) && isDone(id))
                    {
                        reason = EffectiveBlockedReason;
                        return false;
                    }
                }
            }
            if (extraBlockedByIds != null)
            {
                for (int i = 0; i < extraBlockedByIds.Length; i++)
                {
                    string raw = extraBlockedByIds[i];
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    if (isDone(raw.Trim()))
                    {
                        reason = EffectiveBlockedReason;
                        return false;
                    }
                }
            }

            reason = null;
            return true;
        }

        bool HasRequiredRules =>
            HasValidStage(requiredStages) ||
            HasValidFlow(requiredFlows) ||
            HasValidId(extraRequiredIds);

        string EffectiveUnmetReason => string.IsNullOrWhiteSpace(unmetRequiredReason) ? "前置条件尚未满足" : unmetRequiredReason;
        string EffectiveBlockedReason => string.IsNullOrWhiteSpace(blockedReason) ? "该流程节点已完成或当前不可触发" : blockedReason;

        static bool HasValidStage(RpgStageDefinition[] items)
        {
            if (items == null) return false;
            for (int i = 0; i < items.Length; i++)
                if (items[i] && !string.IsNullOrWhiteSpace(items[i].stageId)) return true;
            return false;
        }

        static bool HasValidFlow(FlowNodeSO[] items)
        {
            if (items == null) return false;
            for (int i = 0; i < items.Length; i++)
                if (items[i] && !string.IsNullOrEmpty(items[i].EffectiveId)) return true;
            return false;
        }

        static bool HasValidId(string[] items)
        {
            if (items == null) return false;
            for (int i = 0; i < items.Length; i++)
                if (!string.IsNullOrWhiteSpace(items[i])) return true;
            return false;
        }
    }
}
