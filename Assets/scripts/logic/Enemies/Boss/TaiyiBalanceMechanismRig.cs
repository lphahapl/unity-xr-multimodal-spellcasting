using UnityEngine;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>
    /// V4 的横梁、吊架、链节和盘心全部由 Generic 动画驱动。
    /// 只从实际挂点读角度，供工作台与离线录像共用。不得在采样后改写骨骼。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TaiyiBalanceMechanismRig : MonoBehaviour
    {
        [InspectorName("横梁")] public Transform balanceBeam;
        [InspectorName("模型左盘心")] public Transform scalePanLeft;
        [InspectorName("模型右盘心")] public Transform scalePanRight;
        [InspectorName("躯干")] public Transform spineReference;

        // 旧录像脚本的告警值仅供显示，绝不限制烘焙动作。
        [HideInInspector] public float maxBeamRollDeg = 32f;
        [HideInInspector] public float maxBeamYawDeg = 18f;

        Transform leftHanger;
        Transform rightHanger;

        public bool HasBakedSuspension => balanceBeam && scalePanLeft && scalePanRight &&
            leftHanger && rightHanger && scalePanLeft.parent == leftHanger && scalePanRight.parent == rightHanger;

        public void EnsureInitialized()
        {
            if (!balanceBeam) balanceBeam = FindBone(transform, "Taiyi_BalanceBeam");
            if (!spineReference) spineReference = FindBone(transform, "mixamorig:Spine2");
            if (!balanceBeam) return;
            if (!leftHanger) leftHanger = FindBone(balanceBeam, "Hanger_L");
            if (!rightHanger) rightHanger = FindBone(balanceBeam, "Hanger_R");
            if (leftHanger && (!scalePanLeft || scalePanLeft.parent != leftHanger))
                scalePanLeft = leftHanger.Find("Taiyi_ScalePan_L");
            if (rightHanger && (!scalePanRight || scalePanRight.parent != rightHanger))
                scalePanRight = rightHanger.Find("Taiyi_ScalePan_R");
        }

        void Awake() => EnsureInitialized();

        // 使用两吊架连线，避免把盘心摆幅误计为横梁转角。
        Vector3 BeamAxis
        {
            get
            {
                if (!HasBakedSuspension) EnsureInitialized();
                if (!leftHanger || !rightHanger) return Vector3.right;
                var axis = transform.InverseTransformDirection(rightHanger.position - leftHanger.position);
                return axis.x < 0f ? -axis : axis;
            }
        }

        public float CurrentBeamRollDeg
        {
            get
            {
                var axis = BeamAxis;
                return Mathf.Atan2(axis.y, Mathf.Sqrt(axis.x * axis.x + axis.z * axis.z)) * Mathf.Rad2Deg;
            }
        }

        public float CurrentBeamYawDeg
        {
            get
            {
                var axis = BeamAxis;
                return Mathf.Atan2(-axis.z, axis.x) * Mathf.Rad2Deg;
            }
        }

        // 吊架到盘心的摆角。盘底由骨骼另行调平，不能用盘自身的欧拉角代替。
        float Swing(bool left, bool pitch)
        {
            if (!HasBakedSuspension) EnsureInitialized();
            if (!HasBakedSuspension) return 0f;
            var offset = left ? scalePanLeft.position - leftHanger.position : scalePanRight.position - rightHanger.position;
            var local = transform.InverseTransformDirection(offset);
            return Mathf.Atan2(pitch ? local.z : local.x, -local.y) * Mathf.Rad2Deg;
        }

        public float LeftPanPitchDeg => Swing(true, true);
        public float LeftPanRollDeg => Swing(true, false);
        public float RightPanPitchDeg => Swing(false, true);
        public float RightPanRollDeg => Swing(false, false);

        // 老导演脚本会直接调用这些入口，即使组件被禁用。V4 只解析引用，不再叠加物理补偿。
        public void ResetMechanism() => EnsureInitialized();
        public void TickMechanism(float dt) => EnsureInitialized();
        public void NotifyPhase(TaiyiBossPhase phase, int seatedWeights) { }
        public void ApplyAttackImpulse(float rollVelKickDeg, float yawVelKickDeg, float panPitchVelKickDeg) { }
        public void ApplyImpactImpulse(Vector3 worldHitDir, float intensity, bool broken) { }
        public void SetManualPreviewTilt(float tiltDeg) { }
        public void OnPowerDown() { }

        static Transform FindBone(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindBone(root.GetChild(i), name);
                if (found) return found;
            }
            return null;
        }
    }
}
