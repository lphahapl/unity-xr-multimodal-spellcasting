using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.TimeScale
{
    /// <summary>可参与局部时间缩放的物体类别掩码。</summary>
    [Flags]
    public enum TimeScaleTargetMask
    {
        None = 0,
        Player = 1 << 0,
        Enemy = 1 << 1,
        Boss = 1 << 2,
        Projectile = 1 << 3,
        SceneObject = 1 << 4,
        Vfx = 1 << 5,
        AllExceptPlayer = ~Player,
        All = ~0
    }

    /// <summary>局部时间缩放类别；枚举数值直接表示默认抢占优先级（越大越优先）。</summary>
    public enum TimeScaleCategory
    {
        None = 0,
        Environment = 10,
        DodgeSlow = 20,
        GlyphFocus = 30,
        HitStop = 40,
        SystemPause = 100
    }

    /// <summary>请求侧时间缩放抢占策略，由 TimeManager 在遍历下发时统一裁决。</summary>
    public enum TimeScalePreemptionPolicy
    {
        /// <summary>按 Category 优先级抢占，同优先级取更小倍率。</summary>
        ByCategoryPriority = 0,
        /// <summary>忽略类别高低，与目标当前有效请求取更慢倍率。</summary>
        TakeMinScale = 1,
        /// <summary>仅当目标当前处于 1.0 原速（未受其它请求缩放）时生效。</summary>
        IgnoreIfScaled = 2,
        /// <summary>强制覆盖常规优先级裁决（如系统暂停或剧情定身）。</summary>
        ForceOverride = 3
    }

    /// <summary>TimeManager 仲裁后下发给 ITimeScalable 的最终局部时间快照。</summary>
    public readonly struct TimeScaleSnapshot : IEquatable<TimeScaleSnapshot>
    {
        public readonly float Scale;
        public readonly TimeScaleCategory Category;
        public readonly object Source;

        public static readonly TimeScaleSnapshot Normal = new(1f, TimeScaleCategory.None, null);

        public TimeScaleSnapshot(float scale, TimeScaleCategory category, object source)
        {
            Scale = scale;
            Category = category;
            Source = source;
        }

        public bool Equals(TimeScaleSnapshot other) =>
            Mathf.Approximately(Scale, other.Scale) &&
            Category == other.Category &&
            ReferenceEquals(Source, other.Source);

        public override bool Equals(object obj) => obj is TimeScaleSnapshot other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(Mathf.RoundToInt(Scale * 10000f), (int)Category, Source);

        public static bool operator ==(in TimeScaleSnapshot left, in TimeScaleSnapshot right) => left.Equals(right);
        public static bool operator !=(in TimeScaleSnapshot left, in TimeScaleSnapshot right) => !left.Equals(right);
    }

    /// <summary>支持接收 TimeManager 局部时间倍率调控的运行时组件契约。</summary>
    public interface ITimeScalable
    {
        /// <summary>声明自身所属时间缩放目标类别。</summary>
        TimeScaleTargetMask TimeTargetCategory { get; }

        /// <summary>当前生效的局部时间倍率；业务逻辑 deltaTime 应乘以此值。</summary>
        float TimeFix { get; }

        /// <summary>当前生效的时间缩放类别。</summary>
        TimeScaleCategory ActiveTimeCategory { get; }

        /// <summary>当前生效的时间缩放请求来源。</summary>
        object ActiveTimeSource { get; }

        /// <summary>接收 TimeManager 仲裁后的最终快照并同步自身动画、寻路或粒子速度。</summary>
        void ApplyTimeScale(in TimeScaleSnapshot snapshot);

        /// <summary>向 TimeManager 注册自身并同步当前已生效的时间缩放状态。</summary>
        void RegisterToTimeManager();

        /// <summary>从 TimeManager 注销自身。</summary>
        void UnregisterFromTimeManager();
    }

    /// <summary>可选接口：为非 Component 测试桩或纯逻辑对象显式声明所属场景。</summary>
    public interface ITimeScalableSceneProvider
    {
        Scene TimeTargetScene { get; }
    }

    /// <summary>
    /// 保留作者配置的非 1.0 基础速度（如 Animator.speed / NavMeshAgent.speed），并尊重外部写入者接管后的速度。
    /// </summary>
    public struct PlaybackSpeedTracker
    {
        float normal;
        float applied;
        bool owned;

        public float Adjust(float actual, float scale)
        {
            if (!owned || !Mathf.Approximately(actual, applied))
                normal = actual;
            return FromNormal(normal, scale);
        }

        public float FromNormal(float speed, float scale)
        {
            normal = speed;
            owned = !Mathf.Approximately(scale, 1f);
            applied = speed * scale;
            return applied;
        }

        public void Reset()
        {
            normal = 0f;
            applied = 0f;
            owned = false;
        }
    }
}
