using System;
using NarutoVR.Audio;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    [Serializable]
    public sealed class OpticalVistaPreset
    {
        [InspectorName("机位标识")] public string presetId;
        [InspectorName("机位名称")] public string label;
        [InspectorName("高空机位世界坐标")] public Vector3 rigWorldPosition;
        [InspectorName("初始基准朝向角（度）")] public float rigBaseYawDegrees;
        [InspectorName("铜鉴台偏航角（度）")] public float scopeYawDegrees;
        [InspectorName("铜鉴台俯仰角（度）")] public float scopePitchDegrees;
        [InspectorName("机位说明"), TextArea(2, 4)] public string description;
    }

    /// <summary>墨经三镜折光观景静态配置：保存高空机位预设、转场幕帘时长、手动微调限位及视觉材质。</summary>
    [CreateAssetMenu(menuName = "NarutoVR/交互/折光观景配置", fileName = "三进折光观景配置")]
    public sealed class OpticalVistaConfigSO : ScriptableObject
    {
        [Header("一、高空观景机位预设")]
        [InspectorName("预设机位列表")] public OpticalVistaPreset[] presets = Array.Empty<OpticalVistaPreset>();

        [Header("二、帘黑转场与铜鉴滤镜")]
        [InspectorName("半程帘黑时长（秒）"), Min(0.05f)] public float blackoutHalfSeconds = 0.25f;
        [InspectorName("铜鉴视野滤镜强度"), Range(0f, 1f)] public float filterStrength = 0.85f;
        [InspectorName("帘黑与滤镜材质")] public Material overlayMaterial;
        [InspectorName("三镜折光光路材质")] public Material lightBeamMaterial;

        [Header("三、PICO 手势操纵与防误触")]
        [InspectorName("手动偏航最大偏角（度）"), Min(0f)] public float manualYawLimit = 65f;
        [InspectorName("手动俯仰最大偏角（度）"), Min(0f)] public float manualPitchLimit = 25f;
        [InspectorName("握拳平移转向灵敏度（度/米）"), Min(1f)] public float manualDragSpeedDegPerMeter = 160f;
        [InspectorName("捏合切换机位冷却（秒）"), Min(0f)] public float pinchCooldownSeconds = 0.45f;
        [InspectorName("松掌保持退出时长（秒）"), Min(0.05f)] public float exitOpenPalmHoldSeconds = 0.55f;

        [Header("四、音效与流程记录")]
        [InspectorName("交互铜器音效配置")] public InteractableAudioProfile audioProfile;
        [InspectorName("观景完成流程节点（可选）")] public FlowNodeSO completionFlowNode;
    }
}
