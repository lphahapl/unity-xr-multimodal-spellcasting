using UnityEngine;

namespace NarutoVR.SealCombat.Events
{
    /// <summary>通用场景触发事件的标准动作动词常量。</summary>
    public static class WorldTriggerVerbs
    {
        public const string Interacted = "Interacted";
        public const string Opened = "Opened";
        public const string Cleared = "Cleared";
        public const string Entered = "Entered";
        public const string Solved = "Solved";
        public const string Collected = "Collected";
        public const string Seated = "Seated";
        public const string Verified = "Verified";
    }

    /// <summary>场景解耦触发通知：仅携带触发源对象、动作动词与可选流程节点 ID，不引用旁白模块。</summary>
    public readonly struct WorldTriggerNotice
    {
        public readonly Object Source;
        public readonly GameObject SourceObject;
        public readonly string Verb;
        public readonly string FlowId;

        public WorldTriggerNotice(Object source, string verb = null, string flowId = null)
        {
            Source = source;
            SourceObject = source as GameObject ?? (source as Component)?.gameObject;
            Verb = string.IsNullOrWhiteSpace(verb) ? string.Empty : verb.Trim();
            FlowId = string.IsNullOrWhiteSpace(flowId) ? string.Empty : flowId.Trim();
        }
    }

    /// <summary>通用场景触发事件总线入口。</summary>
    public static class WorldTriggerEvents
    {
        public static readonly EventKey<WorldTriggerNotice> Triggered = new("通用场景触发事件");

        public static void Publish(Object source, string verb = null, string flowId = null)
        {
            if (!source) return;
            EventCenter.Publish(Triggered, new WorldTriggerNotice(source, verb, flowId));
        }
    }
}
