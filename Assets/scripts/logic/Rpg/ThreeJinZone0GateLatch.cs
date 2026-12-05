using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// Zone 0 门闸手部拉环交互体（安全阀）：玩家走近或远距捏合即可手动开启校靶内闸或试炼室外门，避免教学阶段卡死。
    /// </summary>
    public class ThreeJinZone0GateLatch : InteractableBase
    {
        [Header("三、门闸绑定")]
        [InspectorName("目标门闸物体")] public GameObject gateRoot;
        [InspectorName("是否为试炼室外门")] public bool isOuterGate;
        [InspectorName("Zone 0 试炼流程控制器（可选）")] public ThreeJinZone0TrialController trialController;

        protected override string InteractionVerb => "GateOpened";

        public override string GetHoverPrompt(in InteractionContext context) =>
            isOuterGate ? "轻捏拉环：手动开启试炼室外门" : "轻捏拉环：手动开启校靶内闸";

        protected override bool CanInteractCore(in InteractionContext context, out string reason)
        {
            if (gateRoot && !gateRoot.activeSelf)
            {
                reason = "门闸已开启";
                return false;
            }
            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            if (gateRoot && !gateRoot.activeSelf) return false;
            if (trialController)
                trialController.OpenGate(isOuterGate, manual: true);
            else if (gateRoot)
                gateRoot.SetActive(false);
            return true;
        }

        public override void CollectPickups(HandPickupQuery query)
        {
            if (!registerWithHandPickup || query == null) return;
            if (gateRoot && !gateRoot.activeSelf) return;
            if (defaultPlayer && query.Player != defaultPlayer) return;

            var anchor = InteractionAnchor;
            var probeContext = InteractionContext.FromHand(ResolvePlayer(query.Player), query.Left, default, anchor.position);
            if (!CanInteract(probeContext, out _)) return;

            Transform root = gateRoot ? gateRoot.transform : transform;
            query.Offer(this, anchor, anchor.position, nearReach, colliderRoot: root);
        }
    }
}
