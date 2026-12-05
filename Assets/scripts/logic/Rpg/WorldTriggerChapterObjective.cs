using System;
using NarutoVR.SealCombat.Events;
using UnityEngine;
using UnityObject = UnityEngine.Object;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 零轮询、纯事件驱动的通用关卡目标：监听 WorldTriggerEvents.Triggered（与可选 FlowNodeSO），
    /// 可无缝衔接双盘解谜、铜叶拾取/入匣、腕匣校验、悬锤、杠杆秤、窥天筒或宝箱开启。
    /// </summary>
    public sealed class WorldTriggerChapterObjective : ChapterObjective
    {
        [Header("一、通用事件过滤")]
        [InspectorName("监听触发源物体或组件（可选）")] public UnityObject triggerSource;
        [InspectorName("监听动作动词过滤（留空匹配任意）")] public string verbFilter = WorldTriggerVerbs.Solved;
        [InspectorName("监听流程节点 ID 过滤（可选）")] public string flowIdFilter;

        [Header("二、持久化流程节点兜底（可选）")]
        [InspectorName("若此流程节点已完成则直接达成")] public FlowNodeSO satisfiedByFlowNode;
        [InspectorName("启动时若流程节点已完成即视为达成")] public bool checkFlowOnBegin = true;

        IDisposable triggerSubscription;
        LinearRpgController subscribedRpg;
        bool triggered;

        public override bool IsComplete => IsRunning && (triggered || IsSatisfiedBySavedFlow);

        bool IsSatisfiedBySavedFlow =>
            checkFlowOnBegin && satisfiedByFlowNode && Owner && Owner.IsFlowDone(satisfiedByFlowNode);

        protected override void OnBegin()
        {
            triggered = false;
            triggerSubscription = EventCenter.Subscribe(WorldTriggerEvents.Triggered, OnWorldTriggered, this);
            SubscribeFlowCompleted();
        }

        protected override void OnEnd()
        {
            triggered = false;
            triggerSubscription?.Dispose();
            triggerSubscription = null;
            UnsubscribeFlowCompleted();
        }

        public override void ValidateObjective()
        {
            bool hasFilter = triggerSource ||
                !string.IsNullOrWhiteSpace(verbFilter) ||
                !string.IsNullOrWhiteSpace(flowIdFilter) ||
                satisfiedByFlowNode;
            if (!hasFilter)
                throw new InvalidOperationException("事件触发目标至少需要配置触发源、动作过滤或关联流程节点：" + name);
        }

        void OnWorldTriggered(WorldTriggerNotice notice)
        {
            if (!IsRunning || IsComplete) return;
            if (!MatchesSource(notice)) return;
            if (!MatchesStringFilter(verbFilter, notice.Verb)) return;
            if (!MatchesStringFilter(flowIdFilter, notice.FlowId)) return;

            triggered = true;
            NotifyStateChanged();
        }

        void OnFlowCompleted(string completedId)
        {
            if (!IsRunning || triggered || !satisfiedByFlowNode) return;
            if (!string.Equals(satisfiedByFlowNode.EffectiveId, completedId, StringComparison.Ordinal)) return;

            triggered = true;
            NotifyStateChanged();
        }

        bool MatchesSource(in WorldTriggerNotice notice)
        {
            if (!triggerSource) return true;
            if (notice.Source == triggerSource) return true;
            if (triggerSource is GameObject targetGo) return notice.SourceObject == targetGo;
            if (triggerSource is Component targetComp) return notice.SourceObject == targetComp.gameObject;
            return false;
        }

        static bool MatchesStringFilter(string filter, string actual)
        {
            if (string.IsNullOrWhiteSpace(filter)) return true;
            return string.Equals(filter.Trim(), actual, StringComparison.Ordinal);
        }

        void SubscribeFlowCompleted()
        {
            if (subscribedRpg == Owner || !satisfiedByFlowNode) return;
            UnsubscribeFlowCompleted();
            if (!Owner) return;
            subscribedRpg = Owner;
            subscribedRpg.FlowCompleted += OnFlowCompleted;
        }

        void UnsubscribeFlowCompleted()
        {
            if (!subscribedRpg) return;
            subscribedRpg.FlowCompleted -= OnFlowCompleted;
            subscribedRpg = null;
        }
    }
}
