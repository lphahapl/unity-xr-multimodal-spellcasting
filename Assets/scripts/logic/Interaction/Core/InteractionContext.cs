using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>单次世界交互的调用上下文快照（手部交互或脚本触发）。</summary>
    public readonly struct InteractionContext
    {
        public readonly LinearRpgController Player;
        public readonly bool IsLeftHand;
        public readonly PlayerHandObservation Hand;
        public readonly Vector3 Origin;
        public readonly bool IsScripted;

        public InteractionContext(
            LinearRpgController player,
            bool isLeftHand,
            PlayerHandObservation hand,
            Vector3 origin,
            bool isScripted)
        {
            Player = player;
            IsLeftHand = isLeftHand;
            Hand = hand;
            Origin = origin;
            IsScripted = isScripted;
        }

        public static InteractionContext FromHand(
            LinearRpgController player,
            bool isLeftHand,
            PlayerHandObservation hand,
            Vector3? originOverride = null)
        {
            Vector3 origin = originOverride ?? (PlayerHandObservation.Finite(hand.rightTip)
                ? hand.rightTip
                : (player ? player.transform.position : Vector3.zero));
            return new InteractionContext(player, isLeftHand, hand, origin, false);
        }

        public static InteractionContext Scripted(
            LinearRpgController player = null,
            Vector3? origin = null)
        {
            Vector3 resolvedOrigin = origin ?? (player ? player.transform.position : Vector3.zero);
            return new InteractionContext(player, false, default, resolvedOrigin, true);
        }
    }
}
