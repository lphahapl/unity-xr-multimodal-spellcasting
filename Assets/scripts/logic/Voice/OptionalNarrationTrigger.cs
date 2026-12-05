using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 区域进入或条件触发的可选支线/环境旁白触发器。
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class OptionalNarrationTrigger : MonoBehaviour
    {
        [Header("一、核心引用")]
        [InspectorName("RPG 总控")]
        public LinearRpgController rpg;
        [InspectorName("旁白调度器")]
        public NarrationScheduler scheduler;
        [InspectorName("触发区域")]
        public BoxCollider triggerArea;

        [Header("二、台本与流程条件")]
        [InspectorName("台本资产")]
        public NarrationScriptSO scriptAsset;
        [InspectorName("台本段落 ID")]
        public string sectionId;
        [InspectorName("触发前置条件")]
        public FlowCondition triggerCondition = new FlowCondition();
        [InspectorName("播完后标记的流程节点")]
        public FlowNodeSO playedFlowNode;

        [Header("三、播报策略")]
        [InspectorName("本局仅触发一次")]
        public bool playOnce = true;
        [InspectorName("播报优先级")]
        public NarrationPriority priority = NarrationPriority.Side;
        [InspectorName("冲突策略")]
        public NarrationConflictPolicy conflictPolicy = NarrationConflictPolicy.DropIfBusy;
        [Min(0f), InspectorName("重试冷却（秒）")]
        public float retryCooldownSeconds = 2f;

        double nextAllowedTime = double.NegativeInfinity;
        bool triggeredInSession;

        /// <summary>重置本局已触发状态。</summary>
        public void ResetSessionTrigger()
        {
            triggeredInSession = false;
            nextAllowedTime = double.NegativeInfinity;
        }

        void Reset() => triggerArea = GetComponent<BoxCollider>();

        void Awake()
        {
            if (!triggerArea) triggerArea = GetComponent<BoxCollider>();
        }

        void Update()
        {
            if (!rpg || !rpg.CanAct || !rpg.locomotion || !scheduler || !scriptAsset) return;
            if (!triggerArea) triggerArea = GetComponent<BoxCollider>();
            if (!ReachAreaChapterObjective.ContainsFloor(triggerArea, rpg.locomotion.PlayerFloorPosition)) return;
            TryTriggerNow();
        }

        /// <summary>检查前置条件、完成节点与冷却后向旁白调度器提交播报。</summary>
        public bool TryTriggerNow(double now = -1)
        {
            if (!isActiveAndEnabled || !rpg || !scheduler || !scriptAsset) return false;
            if (playOnce && triggeredInSession) return false;
            if (playedFlowNode && rpg.IsFlowDone(playedFlowNode)) return false;
            if (triggerCondition != null && triggerCondition.HasRules && !triggerCondition.IsSatisfied(rpg, out _))
                return false;

            double currentTime = now >= 0 ? now : Time.timeAsDouble;
            if (currentTime < nextAllowedTime) return false;

            var section = scriptAsset.FindSection(sectionId);
            if (section == null) return false;

            var lines = scriptAsset.BuildLines(sectionId);
            if (lines.Count == 0) return false;

            var request = new NarrationRequest
            {
                RequestId = string.IsNullOrEmpty(section.sectionId)
                    ? scriptAsset.scriptId
                    : $"{scriptAsset.scriptId}:{section.sectionId}",
                Lines = lines,
                Priority = priority,
                Policy = conflictPolicy,
                CompletedFlowNode = playedFlowNode
            };

            var result = scheduler.Submit(request, now);
            nextAllowedTime = currentTime + Mathf.Max(0f, retryCooldownSeconds);
            if (result != NarrationScheduleResult.Dropped)
            {
                triggeredInSession = true;
                return true;
            }
            return false;
        }
    }
}
