using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>通用流程节点标识，用于跨关卡、支线交互、旁白与遭遇战的顺序与一次性状态控制。</summary>
    [CreateAssetMenu(menuName = "NarutoVR/流程/流程节点标识")]
    public sealed class FlowNodeSO : ScriptableObject
    {
        [InspectorName("稳定流程标识")] public string flowId;
        [InspectorName("显示名称")] public string displayName;
        [InspectorName("节点说明"), TextArea(2, 5)] public string description;

        public string EffectiveId => string.IsNullOrWhiteSpace(flowId) ? string.Empty : flowId.Trim();
    }
}
