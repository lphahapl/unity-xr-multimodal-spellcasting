using NarutoVR.SealCombat.Events;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>基于玩家脚底盒体区域检测的通用触发事件发射器，不直接依赖旁白系统。</summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class WorldAreaTriggerEmitter : MonoBehaviour
    {
        [Header("一、核心引用与区域")]
        [InspectorName("RPG 总控")] public LinearRpgController rpg;
        [InspectorName("触发区域")] public BoxCollider triggerArea;

        [Header("二、触发条件与事件负载")]
        [InspectorName("触发动作动词")] public string verb = WorldTriggerVerbs.Entered;
        [InspectorName("触发前置与阻断条件")] public FlowCondition condition = new();
        [InspectorName("触发后标记流程节点（可选）")] public FlowNodeSO completedFlowNode;
        [InspectorName("仅在进入瞬间触发")] public bool emitOnEnterOnly = true;
        [InspectorName("触发冷却（秒）"), Min(0f)] public float cooldownSeconds = 2f;

        bool wasInside;
        double nextAllowedTime = double.NegativeInfinity;

        void Reset() => triggerArea = GetComponent<BoxCollider>();

        void Awake()
        {
            if (!triggerArea) triggerArea = GetComponent<BoxCollider>();
        }

        void OnDisable() => wasInside = false;

        void Update()
        {
            if (!rpg || !rpg.CanAct || !rpg.locomotion)
            {
                wasInside = false;
                return;
            }
            if (!triggerArea) triggerArea = GetComponent<BoxCollider>();
            bool inside = ReachAreaChapterObjective.ContainsFloor(triggerArea, rpg.locomotion.PlayerFloorPosition);
            bool entering = inside && !wasInside;
            wasInside = inside;
            if (!inside || (emitOnEnterOnly && !entering))
                return;
            TryEmitNow();
        }

        /// <summary>校验条件与冷却后发布通用场景触发事件；供 Update 及自动化测试确定性调用。</summary>
        public bool TryEmitNow(double now = -1)
        {
            if (!isActiveAndEnabled) return false;
            if (condition != null && condition.HasRules && !condition.IsSatisfied(rpg, out _))
                return false;

            double currentTime = now >= 0 ? now : Time.timeAsDouble;
            if (currentTime < nextAllowedTime)
                return false;

            nextAllowedTime = currentTime + Mathf.Max(0f, cooldownSeconds);

            if (completedFlowNode && rpg)
                rpg.MarkFlowCompleted(completedFlowNode);

            string resolvedVerb = string.IsNullOrWhiteSpace(verb) ? WorldTriggerVerbs.Entered : verb.Trim();
            WorldTriggerEvents.Publish(this, resolvedVerb, completedFlowNode ? completedFlowNode.EffectiveId : null);
            return true;
        }
    }
}
