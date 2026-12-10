using UnityEngine;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 《考工律度》UI 系统音效资源表（默认挂载在 Resources/KaogongUI/KaogongUIAudioBank.asset）。
    /// 缺失时由 UIManager 自动回退至程序合成清音，不中断流程。
    /// </summary>
    [CreateAssetMenu(menuName = "考工律度/UI/考工界面音效表")]
    public sealed class KaogongUIAudioBank : ScriptableObject
    {
        [InspectorName("按钮确认音")] public AudioClip confirmClip;
        [InspectorName("返回/关闭音")] public AudioClip backClip;
        [InspectorName("展卷打开音")] public AudioClip openClip;
        [InspectorName("悬停翻页轻响")] public AudioClip hoverClip;
    }
}
