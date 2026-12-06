using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>权衡秤右臂刻度钩交互体：在刻度尺标定槽位间滑动切换右臂力臂。</summary>
    public class LeverScaleHangerInteractable : InteractableBase
    {
        [Header("三、秤钩配置")]
        [InspectorName("所属杠杆秤控制器")] public LeverScaleBalanceController scale;

        protected override string InteractionVerb => "NotchAdjusted";

        public override string GetHoverPrompt(in InteractionContext context)
        {
            if (!scale || scale.NotchCount == 0)
                return base.GetHoverPrompt(context);
            float ratio = scale.leftArmLength > 0.001f ? scale.CurrentRightArmLength / scale.leftArmLength : 1f;
            return $"秤钮刻度 {scale.ActiveNotchIndex + 1}/{scale.NotchCount}（右臂 {scale.CurrentRightArmLength:F3}m / {ratio:F2}×）：拨至下一刻度";
        }

        protected override bool CanInteractCore(in InteractionContext context, out string reason)
        {
            if (!scale || scale.NotchCount == 0)
            {
                reason = "秤钩缺少杠杆秤刻度配置";
                return false;
            }
            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            if (!scale || scale.NotchCount == 0) return false;
            scale.StepNotch();
            return true;
        }
    }
}
