using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 符形摹本拾取交互体（如第二章朱砂祭坛【千钧符摹本】）：
    /// 继承 InteractableBase，支持近手捏取与腕间射线轻捏取用；
    /// 取得后隐藏实体摹本、写入主线流程节点，立即展开左腕准望匣画符教学卡，并为首次主动绘制开启逐笔示范。
    /// </summary>
    public sealed class GlyphRubbingInteractable : InteractableBase
    {
        [Header("四、符形摹本与教学联动")]
        [InspectorName("对应符形模板")] public GlyphTemplate glyphTemplate;
        [InspectorName("摹本实体视觉根（取走后隐藏）")] public GameObject rubbingVisualRoot;
        [InspectorName("指引流光视觉根（取走后熄灭）")] public GameObject glowingAuraRoot;
        [InspectorName("战斗中禁止拾取")] public bool blockDuringCombat = true;
        [InspectorName("取后弹出准望匣画符教学")] public bool openWristTeachingOnTake = true;
        [InspectorName("取后开启一次主动板笔顺示范")] public bool armFirstDrawGuide = true;
        [InspectorName("取后自动保存检查点")] public bool saveCheckpointOnTake = true;

        bool taken;

        public bool IsTaken => defaultPlayer && defaultPlayer.IsReady && completionFlowNode
            ? defaultPlayer.IsFlowDone(completionFlowNode)
            : taken;

        protected override string InteractionVerb =>
            glyphTemplate ? "GlyphRubbing:" + glyphTemplate.SymbolKey : "GlyphRubbing";

        protected override string DefaultSuccessMessage =>
            !string.IsNullOrWhiteSpace(successFeedback)
                ? successFeedback
                : $"已取得【{(glyphTemplate ? glyphTemplate.Title : "符形")}摹本】，准望匣已展开画符教学";

        void LateUpdate()
        {
            if (!defaultPlayer || !defaultPlayer.IsReady || !completionFlowNode) return;
            bool restored = IsTaken;
            if (restored == taken) return;
            taken = restored;
            ApplyVisualState(restored);
        }

        void ApplyVisualState(bool isTaken)
        {
            if (rubbingVisualRoot) rubbingVisualRoot.SetActive(!isTaken);
            if (glowingAuraRoot) glowingAuraRoot.SetActive(!isTaken);
        }

        protected override bool CanInteractCore(in InteractionContext context, out string reason)
        {
            if (IsTaken)
            {
                reason = $"已取得【{(glyphTemplate ? glyphTemplate.Title : "符形")}摹本】";
                return false;
            }
            if (blockDuringCombat)
            {
                var player = ResolvePlayer(context);
                if (player && player.locomotion && player.locomotion.EncounterCombat)
                {
                    reason = "请先击退祭坛守卫，再取摹本";
                    return false;
                }
            }
            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            if (IsTaken) return false;
            taken = true;
            ApplyVisualState(true);
            return true;
        }

        protected override void OnInteractionFeedback(in InteractionContext context, bool succeeded, string message)
        {
            base.OnInteractionFeedback(context, succeeded, message);
            if (!succeeded) return;

            var player = ResolvePlayer(context);
            if (!player) return;

            if (armFirstDrawGuide && glyphTemplate)
            {
                var pen = player.GlyphPen ? player.GlyphPen : player.GetComponent<GlyphPenController>();
                if (pen) pen.ArmFirstDrawGuide(glyphTemplate);
            }

            if (openWristTeachingOnTake && glyphTemplate && player.wristMenu)
                player.wristMenu.ShowGlyphTeaching(glyphTemplate, player);

            if (saveCheckpointOnTake && Application.isPlaying && player.IsReady && !player.StateCommitInProgress)
                player.SaveCheckpoint();
        }
    }
}
