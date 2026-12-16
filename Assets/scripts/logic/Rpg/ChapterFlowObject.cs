using System;
using NarutoVR.SealCombat.Events;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 全项目统一的章节流程物体基类（模板方法骨架）：
    /// 统一管理玩家引用缓存、FlowCondition 前置/阻断校验、核心执行骨架，以及 FlowNodeSO 写入与 WorldTriggerEvents 通知广播。
    /// InteractableBase（手部交互体）、SkillTrainingTarget（法术受击靶）等所有参与章节推进的场景物体均继承此类。
    /// </summary>
    public abstract class ChapterFlowObject : MonoBehaviour
    {
        [Header("二、流程门控与完成记录")]
        [InspectorName("关联玩家控制器（可选）")] public LinearRpgController defaultPlayer;
        [InspectorName("触发前置与阻断条件")] public FlowCondition flowCondition = new();
        [InspectorName("成功后记录流程节点（可选）")] public FlowNodeSO completionFlowNode;

        LinearRpgController cachedPlayer;
        bool searchedPlayerOnce;

        protected virtual string FlowTriggerVerb => WorldTriggerVerbs.Interacted;

        /// <summary>缓存并解析玩家控制器：优先显式传入 -> defaultPlayer -> 已缓存实例 -> 至多一次场景查找并缓存。</summary>
        protected virtual LinearRpgController ResolveFlowPlayer(LinearRpgController explicitPlayer = null)
        {
            if (explicitPlayer)
            {
                cachedPlayer = explicitPlayer;
                return explicitPlayer;
            }
            if (defaultPlayer)
            {
                cachedPlayer = defaultPlayer;
                return defaultPlayer;
            }
            if (cachedPlayer)
                return cachedPlayer;
            if (!searchedPlayerOnce)
            {
                searchedPlayerOnce = true;
                cachedPlayer = FindFirstObjectByType<LinearRpgController>();
            }
            return cachedPlayer;
        }

        /// <summary>统一门控校验骨架：组件启用状态 -> FlowCondition（stageId/flowId 字符串匹配）-> 子类自定义校验。</summary>
        public bool CanTriggerFlow(LinearRpgController explicitPlayer, out string reason)
        {
            if (!isActiveAndEnabled)
            {
                reason = "交互对象当前未启用";
                return false;
            }
            if (flowCondition != null && flowCondition.HasRules)
            {
                var player = ResolveFlowPlayer(explicitPlayer);
                if (!flowCondition.IsSatisfied(player, out reason))
                    return false;
            }
            return CanTriggerFlowCore(explicitPlayer, out reason);
        }

        protected virtual bool CanTriggerFlowCore(LinearRpgController explicitPlayer, out string reason)
        {
            reason = null;
            return true;
        }

        /// <summary>
        /// 统一执行模板骨架：先门控校验 -> 执行子类动作 -> 写入 FlowNodeSO 并广播 WorldTriggerEvents。
        /// </summary>
        protected bool ExecuteFlowTemplate(
            LinearRpgController explicitPlayer,
            Func<bool> executeCore,
            out string blockReason,
            FlowNodeSO overrideNode = null,
            string verbOverride = null,
            bool publishEvenWithoutNode = false)
        {
            if (!CanTriggerFlow(explicitPlayer, out blockReason))
                return false;
            if (executeCore == null || !executeCore())
            {
                blockReason = null;
                return false;
            }
            CommitFlowNotification(explicitPlayer, overrideNode, verbOverride, publishEvenWithoutNode);
            blockReason = null;
            return true;
        }

        /// <summary>
        /// 统一完成提交与事件通知入口：供 ExecuteFlowTemplate 及多步异步解谜子类调用，避免各子类重复手写 MarkFlowCompleted + Publish。
        /// </summary>
        protected bool CommitFlowNotification(
            LinearRpgController explicitPlayer = null,
            FlowNodeSO overrideNode = null,
            string verbOverride = null,
            bool publishEvenWithoutNode = false,
            bool publishEvent = true,
            bool recordNode = true)
        {
            var node = overrideNode ? overrideNode : completionFlowNode;
            if (!node && (!publishEvenWithoutNode || !publishEvent))
                return false;

            var player = ResolveFlowPlayer(explicitPlayer);
            if (recordNode && node && player)
                player.MarkFlowCompleted(node);

            if (publishEvent)
            {
                string verb = string.IsNullOrWhiteSpace(verbOverride) ? FlowTriggerVerb : verbOverride.Trim();
                WorldTriggerEvents.Publish(this, verb, node ? node.EffectiveId : null);
            }
            return true;
        }
    }
}
