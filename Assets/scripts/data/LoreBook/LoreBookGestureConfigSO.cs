using UnityEngine;

namespace NarutoVR.LoreBook
{
    /// <summary>
    /// 头显手势交互预设档位，用于现场切换捏合与射线稳态参数。
    /// </summary>
    public enum LoreBookGesturePreset
    {
        Standard = 0,
        RelaxedDistanceGrab = 1,
        StrictPrecision = 2
    }

    /// <summary>
    /// 典籍凝视触发、跟手阅读、远近手势抓页、>90° 吸附与松手回落的可调参数。
    /// </summary>
    [CreateAssetMenu(menuName = "NarutoVR/Lore Book/Gesture Config SO", fileName = "LoreBookGestureConfig")]
    public sealed class LoreBookGestureConfigSO : ScriptableObject
    {
        [Header("一、凝视弹出看书按钮")]
        [InspectorName("凝视触发时长（秒）"), Min(0.1f)]
        public float gazeTriggerSeconds = 1.5f;

        [InspectorName("凝视最远距离（米）"), Min(0.5f)]
        public float gazeMaxDistance = 3.5f;

        [InspectorName("凝视锥半角（度）"), Range(4f, 40f)]
        public float gazeConeAngleDeg = 18f;

        [InspectorName("视线移开衰减倍率"), Min(0.5f)]
        public float gazeDecayMultiplier = 2.0f;

        [Header("二、阅读距离、随目倾角与可选拉近")]
        [InspectorName("阅读舒适水平距（米）"), Range(0.26f, 0.75f)]
        public float readingDistance = 0.40f;

        [InspectorName("相对视平线高度偏移（米）"), Range(-0.40f, 0.10f)]
        public float readingVerticalOffset = -0.14f;

        [InspectorName("默认/静态书本倾角（度）"), Range(5f, 75f)]
        public float readingPitchTiltDeg = 36f;

        [InspectorName("按玩家目光动态调整书本角度")]
        public bool enableGazeAdaptiveTilt = true;

        [InspectorName("目光驱动最小倾角（度，越低越平放）"), Range(5f, 45f)]
        public float minBookPitchTiltDeg = 16f;

        [InspectorName("目光驱动最大倾角（度，越高越竖立）"), Range(35f, 82f)]
        public float maxBookPitchTiltDeg = 68f;

        [InspectorName("目光阅读自然仰角余量（度）"), Range(-15f, 25f)]
        public float gazeTiltErgonomicOffsetDeg = 12f;

        [InspectorName("书本角度随目平滑速度"), Min(1f)]
        public float bookTiltSmoothSpeed = 7.0f;

        [InspectorName("经案上也允许随目微调倾角")]
        public bool adaptTiltOnLectern = true;

        [InspectorName("拉近/放回过渡时长（秒）"), Min(0.1f)]
        public float attachTransitionSeconds = 0.45f;

        [InspectorName("头转死区角（度）"), Range(0f, 60f)]
        public float followHeadYawDeadzoneDeg = 22f;

        [InspectorName("跟手追随平滑速度"), Min(1f)]
        public float followSmoothSpeed = 6.0f;

        [InspectorName("紧跟头部视角（关闭则低眩晕死区跟随）")]
        public bool lockTightlyToHead = false;

        [Header("三、捏合与远取防抖特调")]
        [InspectorName("捏合触发阈值（米）"), Range(0.012f, 0.050f)]
        public float pinchCloseDistance = 0.028f;

        [InspectorName("松手迟滞阈值（米）"), Range(0.025f, 0.080f)]
        public float pinchOpenDistance = 0.048f;

        [InspectorName("捏合起手确认帧数"), Range(1, 6)]
        public int pinchEngageConfirmFrames = 2;

        [InspectorName("瞬时松捏宽限（秒）"), Range(0f, 0.30f)]
        public float pinchReleaseGraceSeconds = 0.09f;

        [InspectorName("瞬时失追宽限（秒）"), Range(0f, 0.40f)]
        public float trackingLossGraceSeconds = 0.15f;

        [InspectorName("手部射线平滑系数"), Range(0.05f, 1.0f)]
        public float raySmoothingAlpha = 0.35f;

        [InspectorName("近手直接抓页半径（米）"), Min(0.04f)]
        public float nearGrabRadius = 0.14f;

        [InspectorName("远手射线最大距离（米）"), Min(0.5f)]
        public float distanceGrabMaxRange = 3.0f;

        [InspectorName("页边抓取碰撞外扩（米）"), Range(0f, 0.08f)]
        public float grabColliderPadding = 0.035f;

        [Header("四、>90° 吸附与松手自然回落物理")]
        [InspectorName("触发过脊吸附的圆心角阈值（度）"), Range(60f, 130f)]
        public float snapTriggerAngleDeg = 90f;

        [InspectorName("贴近目标叠自动完成角（度）"), Range(135f, 178f)]
        public float snapAutoCompleteAngleDeg = 160f;

        [InspectorName("回落重力角加速度（度/秒²）"), Min(120f)]
        public float releaseGravityAccelDeg = 520f;

        [InspectorName("吸附磁吸角加速度（度/秒²）"), Min(120f)]
        public float releaseSnapPullAccelDeg = 420f;

        [InspectorName("自由落体角阻尼"), Min(0.2f)]
        public float releaseAngularDamping = 3.2f;

        [InspectorName("松手惯性最大保留角速度（度/秒）"), Min(20f)]
        public float maxReleaseCarryVelocityDeg = 160f;

        [InspectorName("纸页弯曲强度倍率"), Range(0.2f, 2.0f)]
        public float pageBendStrength = 1.0f;

        [Header("五、点击翻页回退与手势采样")]
        [InspectorName("启用点击/轻捏回退翻页（默认关闭）")]
        public bool enableTapToTurnFallback = false;

        [InspectorName("进入看书时自动开启手势采样")]
        public bool autoRecordOnReadingStart = false;

        [InspectorName("手势采样频率（Hz）"), Range(10f, 90f)]
        public float telemetrySampleRateHz = 30f;

        [InspectorName("当前启用预设")]
        public LoreBookGesturePreset activePreset = LoreBookGesturePreset.Standard;

        /// <summary>在运行时克隆或当前配置上应用特调手势预设。</summary>
        public void ApplyPreset(LoreBookGesturePreset preset)
        {
            activePreset = preset;
            switch (preset)
            {
                case LoreBookGesturePreset.RelaxedDistanceGrab:
                    pinchCloseDistance = 0.034f;
                    pinchOpenDistance = 0.056f;
                    pinchEngageConfirmFrames = 1;
                    pinchReleaseGraceSeconds = 0.14f;
                    trackingLossGraceSeconds = 0.22f;
                    raySmoothingAlpha = 0.26f;
                    nearGrabRadius = 0.16f;
                    grabColliderPadding = 0.045f;
                    break;
                case LoreBookGesturePreset.StrictPrecision:
                    pinchCloseDistance = 0.022f;
                    pinchOpenDistance = 0.038f;
                    pinchEngageConfirmFrames = 3;
                    pinchReleaseGraceSeconds = 0.05f;
                    trackingLossGraceSeconds = 0.08f;
                    raySmoothingAlpha = 0.48f;
                    nearGrabRadius = 0.11f;
                    grabColliderPadding = 0.022f;
                    break;
                default:
                    pinchCloseDistance = 0.028f;
                    pinchOpenDistance = 0.048f;
                    pinchEngageConfirmFrames = 2;
                    pinchReleaseGraceSeconds = 0.09f;
                    trackingLossGraceSeconds = 0.15f;
                    raySmoothingAlpha = 0.35f;
                    nearGrabRadius = 0.14f;
                    grabColliderPadding = 0.035f;
                    break;
            }
        }
    }
}
