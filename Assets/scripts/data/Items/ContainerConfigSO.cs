using System;
using NarutoVR.Audio;
using UnityEngine;

namespace NarutoVR.SealCombat.Items
{
    public enum ContainerOpenMode
    {
        [InspectorName("合页翻盖")] HingeLid = 0,
        [InspectorName("抽屉滑出")] SlideDrawer = 1,
        [InspectorName("瞬时开启")] Instant = 2
    }

    [Serializable]
    public sealed class ContainerSpawnEntry
    {
        [InspectorName("生成预制体")] public GameObject prefab;
        [InspectorName("相对锚点坐标")] public Vector3 localPosition;
        [InspectorName("相对锚点欧拉角")] public Vector3 localEulerAngles;
        [InspectorName("局部缩放")] public Vector3 localScale = Vector3.one;
        [InspectorName("生成数量"), Min(1)] public int count = 1;
        [InspectorName("生成延迟（秒）"), Min(0f)] public float spawnDelaySeconds;
    }

    /// <summary>纯静态容器配置资产：描述容器开启姿态、音效及内部生成物清单，不保存任何运行时开启状态。</summary>
    [CreateAssetMenu(menuName = "NarutoVR/交互/容器配置")]
    public sealed class ContainerConfigSO : ScriptableObject
    {
        [Header("一、基础文案")]
        [InspectorName("容器名称")] public string displayName = "木匣";
        [InspectorName("悬停开启提示")] public string openPrompt = "开启容器";
        [InspectorName("开启成功提示")] public string openedSuccessMessage = "已开启容器";
        [InspectorName("已开启阻断提示")] public string alreadyOpenedMessage = "容器已经开启";

        [Header("二、开启动画与音效")]
        [InspectorName("开启方式")] public ContainerOpenMode openMode = ContainerOpenMode.HingeLid;
        [InspectorName("开启目标欧拉角（相对初始）")] public Vector3 openLocalEuler = new Vector3(-95f, 0f, 0f);
        [InspectorName("开启目标位移（相对初始）")] public Vector3 openLocalOffset = new Vector3(0f, 0f, 0.35f);
        [InspectorName("开启时长（秒）"), Min(0f)] public float openDuration = 0.55f;
        [InspectorName("开启音效")] public AudioClip openSound;
        [InspectorName("阻断音效（可选）")] public AudioClip blockedSound;
        [InspectorName("交互音效配置（可选，优先于单曲槽位）")] public InteractableAudioProfile audioProfile;

        [Header("三、内部生成物清单")]
        [InspectorName("生成条目")] public ContainerSpawnEntry[] spawnEntries = Array.Empty<ContainerSpawnEntry>();
    }
}
