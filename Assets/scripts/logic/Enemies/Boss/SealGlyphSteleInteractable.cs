using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>
    /// 北侧岩洞【封印符】摹本石碑交互体：
    /// 继承 InteractableBase（自动复用 ChapterFlowObject 门控校验、FlowNodeSO 写入与 WorldTriggerEvents 广播）。
    /// 玩家触碰后符纹流光入匣，永久解锁【封印符】（供 20s 瘫痪期一击终结太仪·负衡偶）。
    /// </summary>
    public sealed class SealGlyphSteleInteractable : InteractableBase
    {
        [Header("四、封印符摹本视觉反馈")]
        [InspectorName("发光篆符视觉根（解锁后渐暗或熄灭）")] public GameObject glowingGlyphRoot;
        [InspectorName("对应封印符模板（留空自动从墨规笔查找）")] public GlyphTemplate sealTemplate;
        [InspectorName("习得后弹出准望匣画符教学")] public bool openWristTeachingOnLearn = true;
        [InspectorName("可选 · 洞内安全试写画板")] public GlyphStoryPanel practicePanel;
        [InspectorName("已解锁（运行时状态）")] bool learned;

        public bool IsLearned => defaultPlayer && defaultPlayer.IsReady && completionFlowNode
            ? defaultPlayer.IsFlowDone(completionFlowNode) : learned;

        protected override void OnEnable()
        {
            base.OnEnable();
            if (practicePanel) practicePanel.onCompleted.AddListener(OnPracticeCompleted);
        }

        protected override void OnDisable()
        {
            if (practicePanel) practicePanel.onCompleted.RemoveListener(OnPracticeCompleted);
            base.OnDisable();
        }

        void LateUpdate()
        {
            if (!defaultPlayer || !defaultPlayer.IsReady || !completionFlowNode) return;
            bool restored = IsLearned;
            if (restored == learned) return;
            learned = restored;
            if (glowingGlyphRoot) glowingGlyphRoot.SetActive(!restored);
            if (!restored && practicePanel && practicePanel.IsWaiting) practicePanel.Cancel();
        }

        protected override string InteractionVerb => "GlyphLearned:SealBoss";
        protected override string DefaultSuccessMessage => "已习得【封印符】，准望匣已展开笔顺教学";

        protected override bool CanInteractCore(in InteractionContext context, out string reason)
        {
            if (IsLearned)
            {
                reason = "已习得【封印符】";
                return false;
            }
            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            if (IsLearned) return false;
            learned = true;
            if (glowingGlyphRoot)
                glowingGlyphRoot.SetActive(false);
            return true;
        }

        protected override void OnInteractionFeedback(in InteractionContext context, bool succeeded, string message)
        {
            base.OnInteractionFeedback(context, succeeded, message);
            if (!succeeded) return;

            var player = ResolvePlayer(context);
            var template = ResolveSealTemplate(player);
            if (openWristTeachingOnLearn && player && player.wristMenu && template)
                player.wristMenu.ShowGlyphTeaching(template, player);

            if (practicePanel && practicePanel.isActiveAndEnabled && !practicePanel.IsWaiting)
                practicePanel.Show();
        }

        GlyphTemplate ResolveSealTemplate(LinearRpgController player)
        {
            if (sealTemplate) return sealTemplate;
            var pen = player ? (player.GlyphPen ? player.GlyphPen : player.GetComponent<GlyphPenController>()) : null;
            if (pen && pen.activeTemplates != null)
            {
                for (int i = 0; i < pen.activeTemplates.Length; i++)
                {
                    var candidate = pen.activeTemplates[i];
                    if (candidate && candidate.effect is SealBossGlyphEffectDefinition)
                        return candidate;
                }
            }
            return null;
        }

        void OnPracticeCompleted()
        {
            var player = ResolveFlowPlayer();
            if (player)
                player.PublishInteractionFeedback(true, "【封印符】试写完成！太仪瘫痪 20 秒窗内画成即可一击封印");
        }
    }
}
