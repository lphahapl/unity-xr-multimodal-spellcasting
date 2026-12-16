using System;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.TimeScale;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Enemies
{
    public sealed partial class EnemyController : ITimeScalable
    {
        [Header("时间缩放")]
        [SerializeField, InspectorName("时间缩放类别")] TimeScaleTargetMask timeTargetCategory = TimeScaleTargetMask.Enemy;

        IDisposable dodgeLockListener;
        Animator scaledAnimator;
        PlaybackSpeedTracker animationPlayback, movementPlayback;

        public TimeScaleTargetMask TimeTargetCategory => timeTargetCategory;
        public float TimeFix { get; private set; } = 1f;
        public TimeScaleCategory ActiveTimeCategory { get; private set; } = TimeScaleCategory.None;
        public object ActiveTimeSource { get; private set; }
        public float DodgeTimeScale => TimeFix;

        public void RegisterToTimeManager()
        {
            if (TimeManager.Instance is { } tm)
                tm.Register(this);
        }

        public void UnregisterFromTimeManager()
        {
            // 退出时管理器可能尚未销毁，但 Instance 已停止提供服务。
            var manager = TimeManager.HasInstance ? TimeManager.Instance : null;
            if (manager)
                manager.Unregister(this);
            else
                ApplyTimeScale(TimeScaleSnapshot.Normal);
        }

        public void ApplyTimeScale(in TimeScaleSnapshot snapshot)
        {
            TimeFix = Mathf.Max(0f, snapshot.Scale);
            ActiveTimeCategory = snapshot.Category;
            ActiveTimeSource = snapshot.Source;
            RefreshTimePlayback();
        }

        void ListenForDodges()
        {
            dodgeLockListener = EventCenter.Subscribe(EnemyDodgeEffects.LockRequested, OnDodgeLock, this);
            RegisterToTimeManager();
        }

        void StopListeningForDodges()
        {
            dodgeLockListener?.Dispose();
            dodgeLockListener = null;
            ReleaseTimePlayback();
            UnregisterFromTimeManager();
        }

        void OnDodgeLock((Scene scene, Transform head, Transform rig) notice)
        {
            if (notice.scene != gameObject.scene || !CanReceiveHit || !target) return;
            bool matches = target == notice.head || (notice.rig && target.IsChildOf(notice.rig));
            if (!matches && target.TryGetComponent<CombatDamageReceiver>(out var receiver))
                matches = (notice.head && receiver.HitTransform == notice.head) ||
                          (notice.rig && receiver.DetectionColliderRoot == notice.rig);
            if (matches) enemyObj.LockStrikeDirection();
        }

        internal void ResetDodgeTime() => ReleaseTimePlayback();

        internal void ReleaseTimePlayback()
        {
            if (scaledAnimator)
            {
                scaledAnimator.speed = animationPlayback.Adjust(scaledAnimator.speed, 1f);
                scaledAnimator = null;
            }
            animationPlayback.Reset();
            if (Agent)
            {
                float speed = movementPlayback.Adjust(Agent.speed, 1f);
                if (!Mathf.Approximately(Agent.speed, speed)) Agent.speed = speed;
            }
            movementPlayback.Reset();
        }

        internal void SyncCurrentTimeScale()
        {
            if (TimeManager.HasInstance)
                ApplyTimeScale(TimeManager.Instance.ResolveSnapshot(this));
            else
                RefreshTimePlayback();
        }

        void RefreshTimePlayback()
        {
            if (suspended || IsDead)
            {
                ReleaseTimePlayback();
                return;
            }

            float rate = TimeFix;
            var current = enemyObj ? enemyObj.Animator : null;
            if (scaledAnimator != current)
            {
                if (scaledAnimator)
                    scaledAnimator.speed = animationPlayback.Adjust(scaledAnimator.speed, 1f);
                animationPlayback.Reset();
            }
            if (current)
            {
                float speed = animationPlayback.Adjust(current.speed, rate);
                if (!Mathf.Approximately(current.speed, speed))
                    current.speed = speed;
            }
            scaledAnimator = !Mathf.Approximately(rate, 1f) ? current : null;

            if (Agent)
            {
                float speed = movementPlayback.Adjust(Agent.speed, rate);
                if (!Mathf.Approximately(Agent.speed, speed))
                    Agent.speed = speed;
            }
        }

        float DodgeMovementSpeed(float speed)
        {
            // Mirror EnemyObj's navigation guard: a rejected off-mesh move never writes the native speed.
            return !Mathf.Approximately(TimeFix, 1f) && Agent && Agent.isActiveAndEnabled && Agent.isOnNavMesh
                ? movementPlayback.FromNormal(speed, TimeFix) : speed;
        }

        float AdvanceDodgeClock(float deltaTime, bool engineFrame)
        {
            if (!engineFrame && (deltaTime <= 0f || Time.timeScale <= 0f)) return 0f;
            return deltaTime * TimeFix;
        }
    }
}
