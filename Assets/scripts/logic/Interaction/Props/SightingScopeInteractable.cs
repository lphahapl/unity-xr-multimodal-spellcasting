using System;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    [Serializable]
    public struct ScopePreset
    {
        [InspectorName("目标名称")] public string label;
        [InspectorName("水平偏航角（度）")] public float yawDegrees;
        [InspectorName("俯仰角（度）")] public float pitchDegrees;
    }

    /// <summary>窥天镜筒交互体：驱动方位叉架与镜筒在预设观测目标之间平滑转动，并支持世界坐标瞄准。</summary>
    public class SightingScopeInteractable : InteractableBase
    {
        [Header("三、镜筒部件与轴向")]
        [InspectorName("方位叉架（Scope_AzimuthYoke）")] public Transform azimuthYoke;
        [InspectorName("俯仰镜筒（Scope_Barrel）")] public Transform barrel;
        [InspectorName("顶镜枢轴（Scope_CollectorMirror）")] public Transform collectorMirror;
        [InspectorName("顶镜联动俯仰倍率")] public float collectorPitchFactor = -0.65f;
        [InspectorName("顶镜基准俯仰偏置（度）")] public Vector3 collectorRestPitchOffset;
        [InspectorName("偏航局部轴")] public Vector3 yawAxisLocal = Vector3.up;
        [InspectorName("俯仰局部轴")] public Vector3 pitchAxisLocal = Vector3.right;

        [Header("四、角度限位与观测预设")]
        [InspectorName("最小偏航角（度）")] public float minYaw = -75f;
        [InspectorName("最大偏航角（度）")] public float maxYaw = 75f;
        [InspectorName("最小俯仰角（度）")] public float minPitch = -30f;
        [InspectorName("最大俯仰角（度）")] public float maxPitch = 45f;
        [InspectorName("平滑转向速度（度/秒）"), Min(1f)] public float slewSpeedDegPerSec = 90f;
        [InspectorName("观测预设列表")] public ScopePreset[] presets =
        {
            new ScopePreset { label = "崖外衡梁", yawDegrees = 12f, pitchDegrees = -6f },
            new ScopePreset { label = "天仪高阁", yawDegrees = -28f, pitchDegrees = 14f },
            new ScopePreset { label = "东侧山谷", yawDegrees = 36f, pitchDegrees = -10f }
        };

        Quaternion yokeRestLocalRotation = Quaternion.identity;
        Quaternion barrelRestLocalRotation = Quaternion.identity;
        Quaternion collectorRestLocalRotation = Quaternion.identity;
        Transform capturedYoke, capturedBarrel, capturedCollector;

        int activePresetIndex = -1;
        float currentYawDegrees;
        float currentPitchDegrees;
        float targetYawDegrees;
        float targetPitchDegrees;

        public float CurrentYawDegrees => currentYawDegrees;
        public float CurrentPitchDegrees => currentPitchDegrees;
        public float TargetYawDegrees => targetYawDegrees;
        public float TargetPitchDegrees => targetPitchDegrees;
        public int ActivePresetIndex => activePresetIndex;
        public string CurrentTargetLabel =>
            presets != null && activePresetIndex >= 0 && activePresetIndex < presets.Length
                ? presets[activePresetIndex].label
                : "自由校准";

        protected override string InteractionVerb => "Aimed";

        protected virtual void Awake()
        {
            EnsureRestCaptured();
        }

        protected virtual void Update()
        {
            TickScope(Time.deltaTime);
        }

        public override string GetHoverPrompt(in InteractionContext context)
        {
            if (presets == null || presets.Length == 0)
                return base.GetHoverPrompt(context);
            int nextIndex = (activePresetIndex + 1) % presets.Length;
            string nextLabel = string.IsNullOrWhiteSpace(presets[nextIndex].label) ? $"目标 {nextIndex + 1}" : presets[nextIndex].label;
            return $"窥天筒：转向「{nextLabel}」";
        }

        protected override bool CanInteractCore(in InteractionContext context, out string reason)
        {
            if (presets == null || presets.Length == 0)
            {
                reason = "窥天筒缺少观测预设";
                return false;
            }
            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            if (presets == null || presets.Length == 0) return false;
            SetPreset((activePresetIndex + 1) % presets.Length);
            return true;
        }

        public void SetPreset(int index)
        {
            if (presets == null || presets.Length == 0) return;
            EnsureRestCaptured();
            activePresetIndex = ((index % presets.Length) + presets.Length) % presets.Length;
            var preset = presets[activePresetIndex];
            targetYawDegrees = Mathf.Clamp(preset.yawDegrees, minYaw, maxYaw);
            targetPitchDegrees = Mathf.Clamp(preset.pitchDegrees, minPitch, maxPitch);
        }

        public void SetTargetAngles(float yawDeg, float pitchDeg)
        {
            EnsureRestCaptured();
            targetYawDegrees = Mathf.Clamp(yawDeg, minYaw, maxYaw);
            targetPitchDegrees = Mathf.Clamp(pitchDeg, minPitch, maxPitch);
        }

        /// <summary>计算从镜筒指向世界目标点的偏航与俯仰角并限位转向。</summary>
        public void AimAtWorldPoint(Vector3 worldTarget)
        {
            EnsureRestCaptured();
            Transform pivot = barrel ? barrel : azimuthYoke ? azimuthYoke : transform;
            Vector3 worldDir = worldTarget - pivot.position;
            if (worldDir.sqrMagnitude < 0.0001f) return;

            Transform yawSpace = azimuthYoke && azimuthYoke.parent ? azimuthYoke.parent : transform;
            Vector3 localDir = Quaternion.Inverse(yokeRestLocalRotation) * yawSpace.InverseTransformDirection(worldDir.normalized);

            float yaw = Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg;
            float horiz = Mathf.Sqrt(localDir.x * localDir.x + localDir.z * localDir.z);
            float pitch = -Mathf.Atan2(localDir.y, Mathf.Max(0.0001f, horiz)) * Mathf.Rad2Deg;

            activePresetIndex = -1;
            targetYawDegrees = Mathf.Clamp(yaw, minYaw, maxYaw);
            targetPitchDegrees = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        /// <summary>按平滑角速度推进方位叉架与镜筒姿态；供 Update 与自动化测试确定性调用。</summary>
        public void TickScope(float deltaTime)
        {
            EnsureRestCaptured();
            float step = Mathf.Max(0f, deltaTime) * Mathf.Max(1f, slewSpeedDegPerSec);
            currentYawDegrees = Mathf.MoveTowards(currentYawDegrees, targetYawDegrees, step);
            currentPitchDegrees = Mathf.MoveTowards(currentPitchDegrees, targetPitchDegrees, step);

            Vector3 yawAxis = yawAxisLocal.sqrMagnitude > 0.0001f ? yawAxisLocal.normalized : Vector3.up;
            Vector3 pitchAxis = pitchAxisLocal.sqrMagnitude > 0.0001f ? pitchAxisLocal.normalized : Vector3.right;

            if (azimuthYoke)
                azimuthYoke.localRotation = yokeRestLocalRotation * Quaternion.AngleAxis(currentYawDegrees, yawAxis);
            if (barrel)
                barrel.localRotation = barrelRestLocalRotation * Quaternion.AngleAxis(currentPitchDegrees, pitchAxis);
            if (collectorMirror)
                collectorMirror.localRotation = collectorRestLocalRotation * Quaternion.Euler(collectorRestPitchOffset) *
                    Quaternion.AngleAxis(currentPitchDegrees * collectorPitchFactor, pitchAxis);
        }

        void EnsureRestCaptured()
        {
            if (azimuthYoke && capturedYoke != azimuthYoke)
            {
                yokeRestLocalRotation = azimuthYoke.localRotation;
                capturedYoke = azimuthYoke;
            }
            if (barrel && capturedBarrel != barrel)
            {
                barrelRestLocalRotation = barrel.localRotation;
                capturedBarrel = barrel;
            }
            if (collectorMirror && capturedCollector != collectorMirror)
            {
                collectorRestLocalRotation = collectorMirror.localRotation;
                capturedCollector = collectorMirror;
            }
        }
    }
}
