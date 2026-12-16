using System;
using System.Collections.Generic;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>权衡天平/杠杆秤独立解算脚本：实时统计左右两盘承重砝码总质量，按力矩差连续解算秤杆偏转角度并判定定衡。</summary>
    public class LeverScaleBalanceController : ChapterFlowObject
    {
        [Header("一、核心引用与机械轴向")]
        [InspectorName("RPG 总控（可选）")] public LinearRpgController rpg;
        [InspectorName("秤杆支点（Scale_Beam）")] public Transform scaleBeam;
        [InspectorName("左秤盘（Scale_Pan）")] public Transform leftPan;
        [InspectorName("右秤钩（Scale_RightHanger）")] public Transform rightHanger;
        [InspectorName("左挂钩在秤杆局部坐标")] public Vector3 leftHookLocalPos;
        [InspectorName("左臂长（米）"), Min(0.01f)] public float leftArmLength = 0.274f;
        [InspectorName("右臂刻度距（米）")] public float[] rightNotchDistances = { 0.137f, 0.1827f, 0.274f, 0.411f };
        [InspectorName("当前刻度索引")] public int activeNotchIndex = 2;
        [InspectorName("右臂局部延伸轴")] public Vector3 rightBeamAxisLocal = Vector3.right;
        [InspectorName("秤杆倾转局部轴（正向使左盘下沉）")] public Vector3 tiltAxisLocal = Vector3.forward;

        [Header("二、称重承托偏置与检测半径")]
        [InspectorName("左盘砝码落点局部偏置")] public Vector3 leftPanSeatLocalOffset = new Vector3(0f, 0.02f, 0f);
        [InspectorName("右钩砝码落点局部偏置")] public Vector3 rightHangerSeatLocalOffset = new Vector3(0f, -0.06f, 0f);
        [InspectorName("左盘实时称重检测半径（米）"), Min(0.05f)] public float leftPanWeighRadius = 0.085f;
        [InspectorName("右钩实时称重检测半径（米）"), Min(0.05f)] public float rightHangerWeighRadius = 0.085f;

        [Header("三、物理动力学与定衡判定")]
        [InspectorName("左盘基准校准负荷（kg）"), Min(0f)] public float leftPanTareMass = 0f;
        [InspectorName("最大倾角（度）"), Range(1f, 45f)] public float maxTiltDegrees = 18f;
        [InspectorName("力矩到倾角增益"), Min(1f)] public float torqueToAngleGain = 320f;
        [InspectorName("弹簧频率（Hz）"), Min(0.1f)] public float springFrequency = 6f;
        [InspectorName("阻尼比"), Min(0.05f)] public float dampingRatio = 0.65f;
        [InspectorName("定衡容差（度）"), Min(0.05f)] public float balanceToleranceDegrees = 1.5f;
        [InspectorName("定衡保持时长（秒）"), Min(0f)] public float balanceHoldSeconds = 0.6f;
        [InspectorName("定衡后标记流程节点（可选）")] public FlowNodeSO calibratedFlowNode;

        readonly List<LeverScaleWeightInteractable> registeredWeights = new();

        Quaternion beamRestLocalRotation = Quaternion.identity;
        Quaternion uprightLeftPanWorldRotation = Quaternion.identity;
        Quaternion uprightRightHangerWorldRotation = Quaternion.identity;
        Vector3 rightHangerHookPerpOffset;
        bool posesCaptured;

        float beamAngleDegrees;
        float beamAngularVelocity;
        float balanceHoldTimer;
        bool hasMarkedFlow;

        float leftLoadedMass;
        float rightLoadedMass;
        int loadedWeightCount;

        public float BeamAngleDegrees => beamAngleDegrees;
        public bool IsBalanced { get; private set; }
        public int ActiveNotchIndex => NotchCount > 0 ? Mathf.Clamp(activeNotchIndex, 0, NotchCount - 1) : 0;
        public int NotchCount => rightNotchDistances != null ? rightNotchDistances.Length : 0;
        public float CurrentRightArmLength => NotchCount > 0 ? Mathf.Max(0.01f, rightNotchDistances[ActiveNotchIndex]) : 0.26f;

        public float LeftLoadedMass => leftLoadedMass;
        public float RightLoadedMass => rightLoadedMass;
        public float LeftTotalMass => leftPanTareMass + leftLoadedMass;
        public float RightTotalMass => rightLoadedMass;

        public float LeftTorque => LeftTotalMass * Mathf.Max(0.01f, leftArmLength);
        public float RightTorque => RightTotalMass * CurrentRightArmLength;
        public float NetTorque => LeftTorque - RightTorque;
        public bool HasAnyWeightOnScale => loadedWeightCount > 0;

        public Quaternion UprightLeftPanWorldRotation
        {
            get { EnsurePosesCaptured(); return uprightLeftPanWorldRotation; }
        }

        public Quaternion UprightRightHangerWorldRotation
        {
            get { EnsurePosesCaptured(); return uprightRightHangerWorldRotation; }
        }

        public event Action<LeverScaleBalanceController> Balanced;

        protected virtual void Awake()
        {
            EnsurePosesCaptured();
            RecalculateSideMasses();
        }

        protected virtual void Update()
        {
            TickBalance(Time.deltaTime);
        }

        public void RegisterWeight(LeverScaleWeightInteractable weight)
        {
            if (!weight) return;
            if (!registeredWeights.Contains(weight))
                registeredWeights.Add(weight);
            RecalculateSideMasses();
        }

        public void UnregisterWeight(LeverScaleWeightInteractable weight)
        {
            if (!weight) return;
            registeredWeights.Remove(weight);
            RecalculateSideMasses();
        }

        public Vector3 GetLeftPanTargetWorldPosition() =>
            leftPan ? leftPan.TransformPoint(leftPanSeatLocalOffset) : transform.position;

        public Vector3 GetRightHangerTargetWorldPosition() =>
            rightHanger ? rightHanger.TransformPoint(rightHangerSeatLocalOffset) : transform.position;

        public Vector3 GetCarrierTargetWorldPosition(Transform carrier)
        {
            if (carrier && carrier == leftPan) return GetLeftPanTargetWorldPosition();
            if (carrier && carrier == rightHanger) return GetRightHangerTargetWorldPosition();
            return transform.position;
        }

        /// <summary>根据世界坐标判定是否处于左秤盘或右秤钩承重区域内；都不在范围内则返回 null（自由落回桌面）。</summary>
        public Transform ResolveCarrierAtPosition(Vector3 worldPos, float panRadius = -1f, float hangerRadius = -1f, bool generousVerticalDrop = false)
        {
            float effPanRadius = panRadius > 0f ? panRadius : leftPanWeighRadius;
            float effHangerRadius = hangerRadius > 0f ? hangerRadius : rightHangerWeighRadius;

            float distLeft = MeasureCarrierDistance(worldPos, leftPan, GetLeftPanTargetWorldPosition(), effPanRadius, generousVerticalDrop, out bool inLeft);
            float distRight = MeasureCarrierDistance(worldPos, rightHanger, GetRightHangerTargetWorldPosition(), effHangerRadius, generousVerticalDrop, out bool inRight);

            if (inLeft && inRight)
                return distLeft <= distRight ? leftPan : rightHanger;
            if (inLeft)
                return leftPan;
            if (inRight)
                return rightHanger;
            return null;
        }

        static float MeasureCarrierDistance(Vector3 worldPos, Transform carrier, Vector3 seatPos, float radius, bool generousVerticalDrop, out bool inside)
        {
            inside = false;
            if (!carrier) return float.PositiveInfinity;

            float dist3D = Mathf.Min(
                Vector3.Distance(worldPos, seatPos),
                Vector3.Distance(worldPos, carrier.position));
            if (!generousVerticalDrop)
            {
                inside = dist3D <= radius;
                return dist3D;
            }

            float horizSeat = Vector2.Distance(new Vector2(worldPos.x, worldPos.z), new Vector2(seatPos.x, seatPos.z));
            float horizPivot = Vector2.Distance(new Vector2(worldPos.x, worldPos.z), new Vector2(carrier.position.x, carrier.position.z));
            float horiz = Mathf.Min(horizSeat, horizPivot);
            float dy = worldPos.y - seatPos.y;
            bool inCyl = horiz <= radius && dy >= -0.08f && dy <= 0.22f;
            inside = inCyl || dist3D <= radius;
            return inCyl ? horiz : dist3D;
        }

        /// <summary>判断候选砝码是否为当前所有未抓持砝码中距离手部最近的一个，避免近距直抓误抓相邻砝码。</summary>
        public bool IsClosestWeightToPoint(LeverScaleWeightInteractable candidate, Vector3 worldPos)
        {
            if (!candidate) return false;
            Vector3 candAnchor = candidate.interactionAnchor ? candidate.interactionAnchor.position : candidate.transform.position;
            float candDistSq = Mathf.Min(
                (worldPos - candAnchor).sqrMagnitude,
                (worldPos - candidate.transform.position).sqrMagnitude);
            for (int i = 0; i < registeredWeights.Count; i++)
            {
                var other = registeredWeights[i];
                if (!other || other == candidate || !other.isActiveAndEnabled || other.IsGrabbed) continue;
                Vector3 otherAnchor = other.interactionAnchor ? other.interactionAnchor.position : other.transform.position;
                float otherDistSq = Mathf.Min(
                    (worldPos - otherAnchor).sqrMagnitude,
                    (worldPos - other.transform.position).sqrMagnitude);
                if (otherDistSq + 0.0001f < candDistSq)
                    return false;
            }
            return true;
        }

        /// <summary>统计当前位于该承载件（左盘或右钩）上的未抓持砝码数量，供堆叠偏置参考。</summary>
        public int CountWeightsOnCarrier(Transform carrier, LeverScaleWeightInteractable exclude = null)
        {
            if (!carrier) return 0;
            int count = 0;
            for (int i = 0; i < registeredWeights.Count; i++)
            {
                var w = registeredWeights[i];
                if (!w || w == exclude || w.IsGrabbed) continue;
                if (w.AttachedCarrier == carrier)
                    count++;
            }
            return count;
        }

        /// <summary>根据所有已注册砝码的实际承载与位置实时重算左右总质量与力矩（手持悬空的砝码不计重）。</summary>
        public void RecalculateSideMasses()
        {
            float lMass = 0f;
            float rMass = 0f;
            int count = 0;

            for (int i = 0; i < registeredWeights.Count; i++)
            {
                var w = registeredWeights[i];
                if (!w || !w.isActiveAndEnabled || w.IsGrabbed)
                    continue;

                Transform side = w.AttachedCarrier;
                if (side == null && w.AllowProximityWeighing)
                    side = ResolveCarrierAtPosition(w.transform.position, leftPanWeighRadius, rightHangerWeighRadius);

                if (side && side == leftPan)
                {
                    lMass += Mathf.Max(0f, w.massKg);
                    count++;
                }
                else if (side && side == rightHanger)
                {
                    rMass += Mathf.Max(0f, w.massKg);
                    count++;
                }
            }

            leftLoadedMass = lMass;
            rightLoadedMass = rMass;
            loadedWeightCount = count;
        }

        public void SetNotchIndex(int index)
        {
            if (NotchCount == 0) return;
            EnsurePosesCaptured();
            activeNotchIndex = Mathf.Clamp(index, 0, NotchCount - 1);
            RecalculateSideMasses();
            ApplyMechanicalTransforms();
            SyncAttachedWeights();
        }

        public int StepNotch()
        {
            if (NotchCount == 0) return 0;
            SetNotchIndex((ActiveNotchIndex + 1) % NotchCount);
            return ActiveNotchIndex;
        }

        /// <summary>推进秤杆弹簧阻尼运动、更新挂件垂向姿态与定衡计时；供 Update 与测试调用。</summary>
        public void TickBalance(float deltaTime)
        {
            EnsurePosesCaptured();
            RecalculateSideMasses();

            float targetAngle = Mathf.Clamp(NetTorque * torqueToAngleGain, -maxTiltDegrees, maxTiltDegrees);
            float remaining = Mathf.Max(0f, deltaTime);
            const float maxStep = 0.02f;
            float omega = 2f * Mathf.PI * Mathf.Max(0.1f, springFrequency);

            while (remaining > 0f)
            {
                float dt = Mathf.Min(remaining, maxStep);
                remaining -= dt;

                float accel = omega * omega * (targetAngle - beamAngleDegrees) - 2f * dampingRatio * omega * beamAngularVelocity;
                beamAngularVelocity += accel * dt;
                beamAngleDegrees += beamAngularVelocity * dt;

                if (beamAngleDegrees > maxTiltDegrees)
                {
                    beamAngleDegrees = maxTiltDegrees;
                    if (beamAngularVelocity > 0f) beamAngularVelocity = 0f;
                }
                else if (beamAngleDegrees < -maxTiltDegrees)
                {
                    beamAngleDegrees = -maxTiltDegrees;
                    if (beamAngularVelocity < 0f) beamAngularVelocity = 0f;
                }
            }

            ApplyMechanicalTransforms();
            SyncAttachedWeights();

            bool withinTolerance = HasAnyWeightOnScale && Mathf.Abs(beamAngleDegrees) <= balanceToleranceDegrees;
            if (withinTolerance && CanTriggerFlow(rpg, out _))
            {
                balanceHoldTimer += Mathf.Max(0f, deltaTime);
                if (!IsBalanced && balanceHoldTimer >= balanceHoldSeconds)
                {
                    IsBalanced = true;
                    var owner = ResolveFlowPlayer(rpg);
                    var node = calibratedFlowNode ? calibratedFlowNode : completionFlowNode;
                    bool record = !hasMarkedFlow && node && owner;
                    hasMarkedFlow |= record;
                    CommitFlowNotification(owner, node, "Balanced", publishEvenWithoutNode: true, recordNode: record);
                    Balanced?.Invoke(this);
                }
            }
            else
            {
                balanceHoldTimer = 0f;
                IsBalanced = false;
            }
        }

        void EnsurePosesCaptured()
        {
            if (!scaleBeam) return;
            if (!posesCaptured)
            {
                beamRestLocalRotation = scaleBeam.localRotation;
                if (leftPan)
                {
                    if (leftHookLocalPos == Vector3.zero)
                        leftHookLocalPos = scaleBeam.InverseTransformPoint(leftPan.position);
                    uprightLeftPanWorldRotation = leftPan.rotation;
                }
                if (rightHanger)
                {
                    Vector3 rightAxis = NormalizedRightAxis;
                    Vector3 localHanger = scaleBeam.InverseTransformPoint(rightHanger.position);
                    rightHangerHookPerpOffset = localHanger - rightAxis * Vector3.Dot(localHanger, rightAxis);
                    uprightRightHangerWorldRotation = rightHanger.rotation;
                }
                posesCaptured = true;
            }
            else
            {
                if (leftPan && leftHookLocalPos == Vector3.zero)
                    leftHookLocalPos = scaleBeam.InverseTransformPoint(leftPan.position);
            }
        }

        Vector3 NormalizedRightAxis => rightBeamAxisLocal.sqrMagnitude > 0.0001f ? rightBeamAxisLocal.normalized : Vector3.right;
        Vector3 NormalizedTiltAxis => tiltAxisLocal.sqrMagnitude > 0.0001f ? tiltAxisLocal.normalized : Vector3.forward;

        void ApplyMechanicalTransforms()
        {
            if (!scaleBeam) return;
            scaleBeam.localRotation = beamRestLocalRotation * Quaternion.AngleAxis(beamAngleDegrees, NormalizedTiltAxis);

            if (leftPan)
            {
                leftPan.position = scaleBeam.TransformPoint(leftHookLocalPos);
                leftPan.rotation = uprightLeftPanWorldRotation;
            }
            if (rightHanger)
            {
                Vector3 localPos = NormalizedRightAxis * CurrentRightArmLength + rightHangerHookPerpOffset;
                rightHanger.position = scaleBeam.TransformPoint(localPos);
                rightHanger.rotation = uprightRightHangerWorldRotation;
            }
        }

        void SyncAttachedWeights()
        {
            for (int i = 0; i < registeredWeights.Count; i++)
            {
                var weight = registeredWeights[i];
                if (!weight || weight.IsGrabbed || !weight.AttachedCarrier) continue;

                Quaternion upright = weight.AttachedCarrier == leftPan
                    ? uprightLeftPanWorldRotation
                    : uprightRightHangerWorldRotation;
                weight.SyncToCarrier(upright);
            }
        }
    }
}
