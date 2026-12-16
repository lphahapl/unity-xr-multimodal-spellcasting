using NarutoVR.SealCombat.TimeScale;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 断轴天仪双环离轴自转驱动（遵循 ITimeScalable）：
    /// 让裂轴内的残环脱离原定轴心缓慢悬空异向自转，直观体现三进天仪阁“失度天文重器”的意象。
    /// </summary>
    public sealed class BrokenArmillaryRotator : MonoBehaviour, ITimeScalable
    {
        [Header("断轴旋转部件")]
        [InspectorName("外偏心环（Armillary_RingA）")] public Transform ringA;
        [InspectorName("内断游环（Armillary_RingB）")] public Transform ringB;

        [Header("自转轴向与速率")]
        [InspectorName("A环旋转轴")] public Vector3 axisA = new(0.32f, 0.92f, 0.22f);
        [InspectorName("A环角速度（度/秒）")] public float speedDegPerSecA = 8.5f;
        [InspectorName("B环旋转轴")] public Vector3 axisB = new(-0.25f, 0.94f, -0.22f);
        [InspectorName("B环角速度（度/秒）")] public float speedDegPerSecB = -13.5f;

        [Header("悬空微幅浮沉")]
        [InspectorName("B环浮沉振幅（米）")] public float hoverAmplitudeB = 0.018f;
        [InspectorName("B环浮沉角频（弧度/秒）")] public float hoverSpeedB = 1.35f;

        public float AccumulatedDegreesA { get; private set; }
        public float AccumulatedDegreesB { get; private set; }
        public TimeScaleTargetMask TimeTargetCategory => TimeScaleTargetMask.SceneObject;
        public float TimeFix { get; private set; } = 1f;
        public TimeScaleCategory ActiveTimeCategory { get; private set; } = TimeScaleCategory.None;
        public object ActiveTimeSource { get; private set; }

        bool _capturedBasePos;
        Vector3 _basePosB;
        float _hoverPhase;

        void Awake() => CaptureBasePosition();

        void OnEnable()
        {
            CaptureBasePosition();
            RegisterToTimeManager();
        }

        void OnDisable() => UnregisterFromTimeManager();

        void CaptureBasePosition()
        {
            if (!_capturedBasePos && ringB)
            {
                _basePosB = ringB.localPosition;
                _capturedBasePos = true;
            }
        }

        public void RegisterToTimeManager()
        {
            if (TimeManager.Instance is { } tm)
                tm.Register(this);
        }

        public void UnregisterFromTimeManager()
        {
            if (TimeManager.HasInstance)
                TimeManager.Instance.Unregister(this);
            else
                ApplyTimeScale(TimeScaleSnapshot.Normal);
        }

        public void ApplyTimeScale(in TimeScaleSnapshot snapshot)
        {
            TimeFix = Mathf.Max(0f, snapshot.Scale);
            ActiveTimeCategory = snapshot.Category;
            ActiveTimeSource = snapshot.Source;
        }

        void Update()
        {
            if (Time.timeScale <= 0f) return;
            TickRotation(Time.deltaTime * TimeFix);
        }

        /// <summary>按当前缩放时间推进双环离轴自转与 B 环浮沉；供 Update 与回归测试调用。</summary>
        public void TickRotation(float deltaTime)
        {
            float dt = Mathf.Max(0f, deltaTime);
            if (Mathf.Approximately(dt, 0f)) return;

            CaptureBasePosition();

            if (ringA)
            {
                float da = speedDegPerSecA * dt;
                Vector3 ax = axisA.sqrMagnitude > 0.0001f ? axisA.normalized : Vector3.up;
                ringA.Rotate(ax, da, Space.Self);
                AccumulatedDegreesA += da;
            }

            if (ringB)
            {
                float db = speedDegPerSecB * dt;
                Vector3 bx = axisB.sqrMagnitude > 0.0001f ? axisB.normalized : Vector3.up;
                ringB.Rotate(bx, db, Space.Self);
                AccumulatedDegreesB += db;

                if (_capturedBasePos && hoverAmplitudeB > 0.0001f)
                {
                    _hoverPhase += dt * hoverSpeedB;
                    ringB.localPosition = _basePosB + Vector3.up * (Mathf.Sin(_hoverPhase) * hoverAmplitudeB);
                }
            }
        }
    }
}
