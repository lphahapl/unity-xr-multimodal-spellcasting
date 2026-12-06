using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.TimeScale;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>极限闪避敌方时间控制入口：攻击方向锁定仍走事件，局部时间减速统一交由 TimeManager 仲裁。</summary>
    public static class EnemyDodgeEffects
    {
        internal static readonly EventKey<(Scene scene, Transform head, Transform rig)> LockRequested = new("闪避锁定本次敌方攻击");

        public static void LockCurrentAttacks(Scene scene, Transform playerHead, Transform playerRig)
        {
            if (scene.IsValid() && (playerHead || playerRig))
                EventCenter.Publish(LockRequested, (scene, playerHead, playerRig));
        }

        public static void SlowEnemies(Scene scene, Transform source, float scale, float seconds)
        {
            if (scene.IsValid() && source && float.IsFinite(scale) && scale > 0f && scale < 1f &&
                float.IsFinite(seconds) && seconds > 0f && TimeManager.Instance is { } tm)
            {
                tm.PushRequest(
                    scene,
                    source,
                    TimeScaleTargetMask.Enemy | TimeScaleTargetMask.Boss,
                    TimeScaleCategory.DodgeSlow,
                    scale,
                    seconds,
                    TimeScalePreemptionPolicy.ByCategoryPriority);
            }
        }

        public static void ClearSlow(Transform source)
        {
            if (source && TimeManager.HasInstance)
                TimeManager.Instance.CancelRequest(source);
        }
    }
}
