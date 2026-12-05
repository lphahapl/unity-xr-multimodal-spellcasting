using System;
using System.Linq;
using Oculus.Interaction.PoseDetection;
using UnityEngine;

namespace NarutoVR.SealCombat
{
    [CreateAssetMenu(menuName = "NarutoVR/基础手形/官方手指状态配置")]
    public sealed class BasicHandPoseSettings : ScriptableObject
    {
        [Header("一、Meta官方手指状态阈值")]
        [InspectorName("食指阈值")] public FingerFeatureStateThresholds index;
        [InspectorName("中指阈值")] public FingerFeatureStateThresholds middle;
        [InspectorName("无名指与小指阈值")] public FingerFeatureStateThresholds ringAndPinky;
        [Header("二、说明：原始Curl伸直约180度；拇指不参与")]
        [SerializeField, InspectorName("检测规则"), TextArea(2, 4)]
        string description = "移动时伸直左食指，中指与无名指或小指自然弯曲即可。严格指向要求食指 Open、其余三指 Closed。右张掌要求四指 Open。使用 SDK 的滞回和最短确认时间。";

        [Header("三、PICO 本地追踪调校（仅 PICO 路径使用，Quest/桌面不读取）")]
        [InspectorName("PICO 握拳进入弯曲角（度）"), Min(215f), Tooltip("实机握拳时无名指、小指常停在 SDK Closed 阈值 245 度之前（约241-247度）。食指与中指已Closed时，这两指达到此角度即视为握拳；录制中的握拳最低约 241 度。")]
        public float picoFistEntryCurl = 235f;
        [InspectorName("PICO 握拳保持弯曲角（度）"), Min(200f), Tooltip("已判定握拳后，四指只要都不低于此角度就保持握拳，避免小指在阈值上抖动导致快跑断续。必须低于进入角度；张手（Curl约180度）远低于此值。")]
        public float picoFistHoldCurl = 224f;
        [InspectorName("PICO 食指指向保持时间（秒）"), Range(0f, .3f), Tooltip("已判定指向后，只要食指仍伸直且还有手指弯曲，中指/无名指/小指的短暂抖动不会取消指向。四指全部伸直（张手）立即取消。")]
        public float picoPointSustainSeconds = .12f;
        [InspectorName("PICO 食指指向入态确认时间（秒）"), Range(0f, .25f), Tooltip("静止状态下连续满足指向条件达到此时间才进入行走，过滤张手握拳过渡期 30-60ms 的中指抢跑误触。")]
        public float picoPointEntrySeconds = .045f;

        public FingerFeatureStateThresholds ForFinger(int finger) => finger == 1 ? index : finger == 2 ? middle : ringAndPinky;

        public string Validate()
        {
            if (!float.IsFinite(picoFistEntryCurl) || !float.IsFinite(picoFistHoldCurl) || !float.IsFinite(picoPointSustainSeconds) ||
                !float.IsFinite(picoPointEntrySeconds) ||
                picoFistEntryCurl < 215f || picoFistHoldCurl < 200f || picoFistHoldCurl > picoFistEntryCurl ||
                picoPointSustainSeconds < 0f || picoPointSustainSeconds > .3f ||
                picoPointEntrySeconds < 0f || picoPointEntrySeconds > .25f)
                return "PICO握拳/指向调校参数无效：保持角度不得高于进入角度，指向保持时间需在0到0.3秒，指向入态确认时间需在0到0.25秒";
            for (int finger = 1; finger <= 4; finger++)
            {
                var asset = ForFinger(finger);
                if (!asset) return "缺少官方手指阈值资产";
                if (!double.IsFinite(asset.MinTimeInState) || asset.MinTimeInState <= 0) return "手指状态确认时间必须为正数";
                var features = asset.FeatureStateThresholds;
                if (features == null) return "手指阈值列表为空";
                foreach (FingerFeature feature in Enum.GetValues(typeof(FingerFeature)))
                {
                    var entries = features.Where(f => f != null && f.Feature == feature).ToArray();
                    if (entries.Length != 1 || entries[0].Thresholds == null || entries[0].Thresholds.Count == 0) return "官方状态阈值缺失或重复";
                    foreach (var threshold in entries[0].Thresholds)
                        if (threshold == null || !float.IsFinite(threshold.ToFirstWhenBelow) || !float.IsFinite(threshold.ToSecondWhenAbove) ||
                            threshold.ToFirstWhenBelow > threshold.ToSecondWhenAbove || string.IsNullOrEmpty(threshold.FirstState) || string.IsNullOrEmpty(threshold.SecondState))
                            return "官方状态阈值无效";
                }
                var curl = features.Single(f => f.Feature == FingerFeature.Curl).Thresholds;
                if (curl.Count != 2 || curl[0].FirstState != "0" || curl[0].SecondState != "1" || curl[1].FirstState != "1" || curl[1].SecondState != "2" ||
                    curl[0].ToFirstWhenBelow <= 90 || curl[1].ToFirstWhenBelow <= curl[0].ToSecondWhenAbove)
                    return "Curl必须使用SDK原始角度的Open/Neutral/Closed阈值，不能使用归零弯曲角";
            }
            return null;
        }
    }
}
