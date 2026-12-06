using NarutoVR.SealCombat.TimeScale;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>水车转轮与传动齿轮恒速驱动组件。</summary>
    public sealed class WaterwheelRotator : MonoBehaviour, ITimeScalable
    {
        [Header("一、转动部件与参数")]
        [InspectorName("水车转轮（Waterwheel_Rotor）")] public Transform wheelRotor;
        [InspectorName("传动齿轮（Waterwheel_DriveGear）")] public Transform driveGear;
        [InspectorName("局部转轴")] public Vector3 localAxis = Vector3.right;
        [InspectorName("转速（圈/分钟）"), Min(0f)] public float rpm = 4.5f;
        [InspectorName("齿轮传动比")] public float gearRatio = 1f;
        [InspectorName("环境水车音效（可选）")] public AudioSource ambientAudio;

        public float AccumulatedRotorDegrees { get; private set; }
        public TimeScaleTargetMask TimeTargetCategory => TimeScaleTargetMask.SceneObject;
        public float TimeFix { get; private set; } = 1f;
        public TimeScaleCategory ActiveTimeCategory { get; private set; } = TimeScaleCategory.None;
        public object ActiveTimeSource { get; private set; }

        void OnEnable() => RegisterToTimeManager();

        void OnDisable() => UnregisterFromTimeManager();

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

        /// <summary>按当前 RPM 与传动比推进水车及传动齿轮旋转；供 Update 与测试调用。</summary>
        public void TickRotation(float deltaTime)
        {
            float dt = Mathf.Max(0f, deltaTime);
            float deltaDeg = (rpm / 60f) * 360f * dt;
            if (Mathf.Approximately(deltaDeg, 0f)) return;

            Vector3 axis = localAxis.sqrMagnitude > 0.0001f ? localAxis.normalized : Vector3.right;
            if (wheelRotor)
                wheelRotor.Rotate(axis, deltaDeg, Space.Self);
            if (driveGear)
                driveGear.Rotate(axis, deltaDeg * gearRatio, Space.Self);

            AccumulatedRotorDegrees += deltaDeg;
        }
    }
}
