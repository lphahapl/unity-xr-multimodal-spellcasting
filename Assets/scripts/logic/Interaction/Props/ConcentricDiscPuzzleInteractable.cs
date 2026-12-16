using System;
using System.Collections.Generic;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Events;
using UnityEngine;
using UnityEngine.Events;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 独立同心双盘机械校准模块：纯粹管理外圆盘带动内方盘旋转、磁吸防抖、稳态解算，
    /// 以及解开后的 FlowNodeSO、InteractableAudioProfile 与 WorldTriggerEvents 事件派发。
    /// </summary>
    public class ConcentricDiscPuzzleInteractable : QuestGestureCondition
    {
        enum DiscGrip { None, Outer, Inner }

        struct HandChannelState
        {
            public bool armed;
            public string pinchSource;
            public double lastObserved;
        }

        [Header("一、双盘核心引用与流程门控")]
        [InspectorName("RPG 总控")] public LinearRpgController rpg;
        [InspectorName("外盘节点")] public Transform outerDisc;
        [InspectorName("内盘节点")] public Transform innerDisc;
        [InspectorName("外盘把手")] public Transform outerHandle;
        [InspectorName("内盘把手")] public Transform innerHandle;
        [InspectorName("兼容旧阶段解谜完成标记（可选）")] public RpgStageDefinition solvedStage;
        [InspectorName("前置与阻断流程条件")] public FlowCondition prerequisiteCondition = new();
        [InspectorName("解开后标记流程节点（可选）")] public FlowNodeSO solvedFlowNode;
        [InspectorName("需外部显式 EnablePuzzle 解锁")] public bool requireManualEnable;

        [Header("二、抓取与捏合参数")]
        [Min(.005f), InspectorName("把手捏合半径（米）")] public float grabRadius = .095f;
        [Min(.001f), InspectorName("捏合闭合阈值（米）")] public float pinchClose = .038f;
        [Min(.001f), InspectorName("捏合松开阈值（米）")] public float pinchOpen = .052f;

        [Header("三、对位规则与防抖参数")]
        [Range(1f, 15f), InspectorName("对齐容差（度）")] public float tolerance = 8f;
        [InspectorName("外盘初始角度（度）")] public float outerStartDegrees = 45f;
        [InspectorName("内盘初始角度（度）")] public float innerStartDegrees = 20f;
        [Min(.1f), InspectorName("松手稳态保持时长（秒）")] public float settleSeconds = .4f;
        [Range(0f, 20f), InspectorName("磁吸吸附角度（度）")] public float snapCaptureDegrees = 15f;
        [Range(.15f, 1f), InspectorName("目标附近阻尼倍率")] public float nearSlotDamping = .42f;
        [Range(0f, 3f), InspectorName("转动角度死区（度）")] public float turnJitterDeadzone = .6f;
        [Min(.005f), InspectorName("松手防漂移捏距阈值（米）")] public float releaseFreezePinch = .036f;

        [Header("四、音效、反馈与自动生命周期")]
        [InspectorName("解谜音效配置（可选）")] public InteractableAudioProfile audioProfile;
        [InspectorName("反馈声源（可选）")] public AudioSource feedbackAudioSource;
        [InspectorName("解开后上报 RPG 交互提示")] public bool publishInteractionFeedback = true;
        [InspectorName("解开成功提示文案")] public string solvedFeedbackMessage = "双盘规矩对齐";
        [InspectorName("由外部协调器手动驱动与恢复")] public bool managedByCoordinator;

        [Header("五、Unity 事件出口")]
        public UnityEvent onSolved = new();
        public UnityEvent<bool> onStateRestored = new();

        [Header("六、宝箱匣盖联动（可选）")]
        [InspectorName("联动匣盖（A1_Lid 或其后缘铰链节点，可选）")] public Transform rewardLid;
        [InspectorName("匣盖铰链本地偏置（相对联动节点）")] public Vector3 lidHingeLocalOffset = Vector3.zero;
        [InspectorName("匣盖打开旋转角（度）")] public Vector3 lidOpenEuler = new Vector3(102f, 0f, 0f);
        [InspectorName("匣盖打开上移偏置（本地）")] public Vector3 lidOpenLiftLocalOffset = Vector3.zero;
        [Min(0.05f), InspectorName("匣盖打开时长（秒）")] public float lidOpenDuration = 0.65f;

        [Header("七、手腕射线远程旋盘（可选）")]
        [InspectorName("启用手腕/手部射线旋盘")] public bool enableRayTurn = true;
        [Min(0.2f), InspectorName("射线旋盘最大距离（米）")] public float rayTurnMaxDistance = 2.2f;

        readonly DiscAlignmentState discs = new();
        readonly InteractionAudioCuePlayer audioCuePlayer = new();

        DiscGrip grip;
        bool manualEnabled;
        bool heldInLeft;
        bool heldByFist;
        bool heldByRay;
        bool reconfirmGrip;
        HandChannelState rightChannel = CreateFreshChannel();
        HandChannelState leftChannel = CreateFreshChannel();
        double trackingLostAt = double.NaN;
        long gripClaim;
        float lastAngle;
        float lastOrbitRadius;
        bool hasLastGripYaw;
        float lastGripYaw;
        LinearRpgController subscribedRpg;
        bool lidPoseCaptured;
        Vector3 lidRestLocalPos;
        Quaternion lidRestLocalRot = Quaternion.identity;
        float lidOpenProgress;
        LineRenderer ringHighlightLine;
        Material ringHighlightMat;

        static HandChannelState CreateFreshChannel() =>
            new HandChannelState { armed = true, lastObserved = double.NegativeInfinity };

        public event Action Solved;
        public event Action<bool> StateRestored;
        public event Action<bool> DiscSnapped;

        public bool IsSolved => discs.Solved;
        public bool IsOuterAligned => discs.OuterAligned(tolerance);
        public bool IsInnerAligned => discs.InnerAligned(tolerance);
        public bool IsGripping => grip != DiscGrip.None;
        public bool IsGrippingInner => grip == DiscGrip.Inner;
        public bool IsGrippingOuter => grip == DiscGrip.Outer;
        public float OuterDegrees => discs.OuterDegrees;
        public float InnerDegrees => discs.InnerDegrees;
        public int AudioPlayCount => audioCuePlayer.PlayCount;
        public AudioClip LastPlayedClip => audioCuePlayer.LastPlayedClip;

        bool IsUnlockActive
        {
            get
            {
                if (requireManualEnable && !manualEnabled) return false;
                if (flowCondition != null && flowCondition.HasRules &&
                    !flowCondition.IsSatisfied(rpg, out _))
                    return false;
                if (prerequisiteCondition != null && prerequisiteCondition.HasRules &&
                    !prerequisiteCondition.IsSatisfied(rpg, out _))
                    return false;
                return true;
            }
        }

        public override bool CanDemonstrate(Transform target)
        {
            if (discs.Solved || !IsUnlockActive || grip != DiscGrip.None || !outerHandle || !innerHandle)
                return false;
            return target == (discs.OuterAligned(tolerance) ? innerHandle : outerHandle);
        }

        protected virtual void OnEnable()
        {
            if (!managedByCoordinator)
            {
                SubscribeRpgEvents();
                RestoreFromProgress();
            }
        }

        protected virtual void Start()
        {
            if (!managedByCoordinator)
            {
                SubscribeRpgEvents();
                RestoreFromProgress();
            }
        }

        protected virtual void OnDisable()
        {
            UnsubscribeRpgEvents();
            DropTracking();
            HideRingHighlight();
        }

        protected virtual void OnDestroy()
        {
            UnsubscribeRpgEvents();
            audioCuePlayer.Dispose();
            if (ringHighlightLine)
            {
                if (Application.isPlaying) Destroy(ringHighlightLine.gameObject);
                else DestroyImmediate(ringHighlightLine.gameObject);
                ringHighlightLine = null;
            }
            if (ringHighlightMat)
            {
                if (Application.isPlaying) Destroy(ringHighlightMat);
                else DestroyImmediate(ringHighlightMat);
                ringHighlightMat = null;
            }
        }

        protected virtual void LateUpdate()
        {
            if (!managedByCoordinator)
                TickPuzzle(Time.deltaTime);
        }

        public void EnablePuzzle() => manualEnabled = true;

        public void DisablePuzzle()
        {
            manualEnabled = false;
            DropTracking();
        }

        public void ResetInteractionState() => DropTracking();

        /// <summary>按当前 RPG 流程节点或已通过阶段重建双盘状态，并触发 StateRestored。</summary>
        public void RestoreFromProgress()
        {
            var completed = rpg && rpg.Model != null ? rpg.Model.Chapter.CompletedStages : null;
            Restore(completed);
        }

        /// <summary>按指定已完成阶段列表与 FlowNodeSO 恢复双盘初始状态。</summary>
        public void Restore(IReadOnlyList<string> completedStages)
        {
            EnsureLidPoseCaptured();
            bool solvedByStage = solvedStage && completedStages != null &&
                ContainsId(completedStages, solvedStage.stageId);
            bool solvedByFlow = rpg && solvedFlowNode && rpg.IsFlowDone(solvedFlowNode);
            discs.Restore(solvedByStage || solvedByFlow, outerStartDegrees, innerStartDegrees);
            manualEnabled = false;
            DropTracking();
            ResetHandChannels();
            SetDiscs();
            lidOpenProgress = discs.Solved ? 1f : 0f;
            ApplyLidPose();
            StateRestored?.Invoke(discs.Solved);
            onStateRestored?.Invoke(discs.Solved);
        }

        /// <summary>推进一次双盘手部交互、旋转防抖与松手稳态结算；供 LateUpdate 或协调器/测试确定性调用。</summary>
        public void TickPuzzle(float deltaTime)
        {
            TickLidAnimation(deltaTime);
            if (!outerDisc || !innerDisc || !outerHandle || !innerHandle) return;
            if (!rpg || !rpg.CanAct || rpg.UiInputOwned ||
                (grip != DiscGrip.None && !rpg.Input.OwnsInteraction(this, gripClaim)))
            {
                DropTracking();
                return;
            }

            var rightHand = rpg.Input.LatestHand;
            var leftHand = rpg.Input.LeftPickupHand;
            double now = Time.realtimeSinceStartupAsDouble;
            bool rightValid = IsHandUsable(rightHand, now, out Vector3 rightTip);
            bool leftValid = IsHandUsable(leftHand, now, out Vector3 leftTip);

            if (grip == DiscGrip.None)
            {
                UpdateIdleChannel(rightHand, rightValid, ref rightChannel);
                UpdateIdleChannel(leftHand, leftValid, ref leftChannel);

                bool rightStarted = TryConsumeIdleGrab(rightHand, rightValid, rightTip, isLeft: false, ref rightChannel);
                if (!rightStarted)
                    TryConsumeIdleGrab(leftHand, leftValid, leftTip, isLeft: true, ref leftChannel);

                if (grip == DiscGrip.None && !discs.Solved && IsUnlockActive)
                {
                    DiscGrip hovered = DiscGrip.None;
                    if (rightValid && TryResolveHandTarget(rightHand, rightTip, out var rh, out _, out _))
                        hovered = rh;
                    else if (leftValid && TryResolveHandTarget(leftHand, leftTip, out var lh, out _, out _))
                        hovered = lh;
                    UpdateRingHighlight(hovered, active: false);
                }
                else if (grip == DiscGrip.None)
                {
                    HideRingHighlight();
                }
            }
            else
            {
                if (heldInLeft)
                {
                    UpdateIdleChannel(rightHand, rightValid, ref rightChannel);
                    TickActiveGrip(leftHand, leftValid, leftTip, now, ref leftChannel);
                }
                else
                {
                    UpdateIdleChannel(leftHand, leftValid, ref leftChannel);
                    TickActiveGrip(rightHand, rightValid, rightTip, now, ref rightChannel);
                }
                UpdateRingHighlight(grip, active: true);
            }

            CheckAlignment(deltaTime);
        }

        void ResetHandChannels()
        {
            rightChannel = CreateFreshChannel();
            leftChannel = CreateFreshChannel();
        }

        bool IsHandUsable(in PlayerHandObservation hand, double now, out Vector3 tip)
        {
            tip = default;
            if (!PlayerHandObservation.Fresh(hand.rightValid, hand.rightObserved, now, rpg.handSampleMaxAge))
                return false;
            return TryResolveHandPoint(hand, out tip);
        }

        bool TryResolveHandPoint(in PlayerHandObservation hand, out Vector3 point)
        {
            bool isFist = IsFistGrasping(hand);
            bool isPinching = hand.PinchDown(pinchOpen);
            if (!hand.tipUnavailable && PlayerHandObservation.Finite(hand.rightTip) && (!isFist || isPinching))
            {
                point = hand.rightTip;
                return true;
            }
            if (hand.gripPoseValid && PlayerHandObservation.Finite(hand.gripPosition))
            {
                point = hand.gripPosition;
                return true;
            }
            if (!hand.tipUnavailable && PlayerHandObservation.Finite(hand.rightTip))
            {
                point = hand.rightTip;
                return true;
            }
            if (PlayerHandObservation.Finite(hand.rightWrist))
            {
                point = hand.rightWrist;
                return true;
            }
            point = default;
            return false;
        }

        bool IsFistGrasping(in PlayerHandObservation hand) => hand.rightClosed && !hand.rightOpen;

        bool IsGraspDown(in PlayerHandObservation hand) => hand.PinchDown(pinchClose) || IsFistGrasping(hand);

        bool IsGraspReleased(in PlayerHandObservation hand, bool treatAsFist)
        {
            if (IsGraspDown(hand)) return false;
            if (treatAsFist)
                return hand.rightOpen || !hand.rightClosed;
            if (hand.pinchValid)
                return hand.PinchUp(pinchOpen);
            return hand.rightOpen || !hand.rightClosed;
        }

        void UpdateIdleChannel(in PlayerHandObservation hand, bool usable, ref HandChannelState channel)
        {
            if (!usable) return;

            bool hadGap = channel.lastObserved > double.NegativeInfinity &&
                (hand.rightObserved < channel.lastObserved ||
                 hand.rightObserved - channel.lastObserved > rpg.handSampleMaxAge);
            if (hadGap)
                channel.armed = true;

            channel.pinchSource = hand.pinchSource;
            channel.lastObserved = hand.rightObserved;

            if (IsGraspReleased(hand, treatAsFist: false))
                channel.armed = true;
        }

        bool TryConsumeIdleGrab(
            in PlayerHandObservation hand,
            bool usable,
            Vector3 tip,
            bool isLeft,
            ref HandChannelState channel)
        {
            if (!usable || !channel.armed || !IsGraspDown(hand))
                return false;

            channel.armed = false;
            if (discs.Solved || !IsUnlockActive)
                return false;

            if (!TryResolveHandTarget(hand, tip, out DiscGrip requested, out Vector3 controlPoint, out bool viaRay))
                return false;

            if (!TryGrip(requested))
                return false;

            heldInLeft = isLeft;
            heldByFist = IsFistGrasping(hand) && !hand.PinchDown(pinchClose);
            heldByRay = viaRay;
            discs.BeginTurn();
            lastAngle = AngleAndRadius(controlPoint, out lastOrbitRadius);
            hasLastGripYaw = TryGetHandYaw(hand, out lastGripYaw);
            trackingLostAt = double.NaN;
            reconfirmGrip = false;
            return true;
        }

        void TickActiveGrip(
            in PlayerHandObservation hand,
            bool usable,
            Vector3 tip,
            double now,
            ref HandChannelState channel)
        {
            if (!usable)
            {
                reconfirmGrip = true;
                if (double.IsNaN(trackingLostAt)) trackingLostAt = now;
                if (now - trackingLostAt <= 0.35f) return;
                DropTracking();
                return;
            }

            bool continuityBroken = channel.pinchSource != hand.pinchSource ||
                hand.rightObserved < channel.lastObserved ||
                hand.rightObserved - channel.lastObserved > rpg.handSampleMaxAge;
            if (continuityBroken)
            {
                reconfirmGrip = true;
                if (double.IsNaN(trackingLostAt)) trackingLostAt = now;
            }

            channel.pinchSource = hand.pinchSource;
            channel.lastObserved = hand.rightObserved;
            if (!double.IsNaN(trackingLostAt) && now - trackingLostAt > 0.35f)
            {
                DropTracking();
                return;
            }

            Vector3 controlPoint = heldByRay && TryIntersectDiscPlane(hand, out Vector3 rayPt) ? rayPt : tip;

            if (reconfirmGrip)
            {
                if (!IsGraspDown(hand))
                {
                    if (IsGraspReleased(hand, heldByFist))
                    {
                        CommitRelease(ref channel);
                    }
                    return;
                }
                lastAngle = AngleAndRadius(controlPoint, out lastOrbitRadius);
                hasLastGripYaw = TryGetHandYaw(hand, out lastGripYaw);
                reconfirmGrip = false;
            }
            trackingLostAt = double.NaN;

            if (IsGraspReleased(hand, heldByFist))
            {
                CommitRelease(ref channel);
                return;
            }

            float angle = AngleAndRadius(controlPoint, out float currRadius);
            bool hasCurrYaw = TryGetHandYaw(hand, out float currYaw);
            bool openingToRelease = !heldByFist && !hand.systemPinch && hand.pinchValid &&
                hand.pinchDistance >= Mathf.Max(releaseFreezePinch, pinchClose + .004f);
            if (!openingToRelease)
            {
                bool canOrbit = currRadius >= 0.032f && lastOrbitRadius >= 0.032f;
                float orbitDelta = canOrbit ? Mathf.DeltaAngle(lastAngle, angle) : 0f;
                float twistDelta = hasCurrYaw && hasLastGripYaw ? Mathf.DeltaAngle(lastGripYaw, currYaw) : 0f;

                float delta;
                if (grip == DiscGrip.Inner)
                {
                    if (!canOrbit)
                        delta = twistDelta;
                    else if (currRadius < 0.080f && hasCurrYaw && hasLastGripYaw)
                        delta = Mathf.Abs(twistDelta) >= Mathf.Abs(orbitDelta) ? twistDelta : orbitDelta;
                    else
                        delta = orbitDelta;
                }
                else
                {
                    delta = canOrbit ? orbitDelta : twistDelta;
                }

                if (Mathf.Abs(delta) >= turnJitterDeadzone)
                {
                    bool isOuter = grip == DiscGrip.Outer;
                    float distToSlot = isOuter ? discs.OuterDistanceToSlot : discs.InnerDistanceToSlot;
                    if (distToSlot <= snapCaptureDegrees) delta *= nearSlotDamping;
                    discs.Turn(isOuter, delta);
                    lastAngle = angle;
                    lastOrbitRadius = currRadius;
                    if (hasCurrYaw) { lastGripYaw = currYaw; hasLastGripYaw = true; }
                    SetDiscs();
                }
            }
            else
            {
                lastAngle = angle;
                lastOrbitRadius = currRadius;
                if (hasCurrYaw) { lastGripYaw = currYaw; hasLastGripYaw = true; }
            }
        }

        void CommitRelease(ref HandChannelState channel)
        {
            if (grip != DiscGrip.None)
            {
                bool isOuter = grip == DiscGrip.Outer;
                bool snapped = isOuter
                    ? discs.TrySnapOuter(snapCaptureDegrees)
                    : discs.TrySnapInner(snapCaptureDegrees);
                if (snapped)
                {
                    SetDiscs();
                    DiscSnapped?.Invoke(isOuter);
                }
                discs.Release();
                ReleaseGrip();
            }
            channel.armed = true;
        }

        void CheckAlignment(float deltaTime)
        {
            if (requireManualEnable && !manualEnabled) return;
            if (prerequisiteCondition != null && prerequisiteCondition.HasRules &&
                !prerequisiteCondition.IsSatisfied(rpg, out _))
                return;
            if (!discs.TrySettle(grip == DiscGrip.None, tolerance, settleSeconds, deltaTime))
                return;

            SetDiscs();
            EnsureLidPoseCaptured();
            TickLidAnimation(deltaTime);

            bool audioHandled = audioProfile &&
                audioCuePlayer.PlayFromProfile(audioProfile, true, feedbackAudioSource, transform);
            if (publishInteractionFeedback && rpg)
                rpg.PublishInteractionFeedback(true, solvedFeedbackMessage, audioHandled);

            Solved?.Invoke();
            onSolved?.Invoke();
            CommitFlowNotification(rpg, solvedFlowNode, WorldTriggerVerbs.Solved, publishEvenWithoutNode: true);
        }

        void EnsureLidPoseCaptured()
        {
            if (lidPoseCaptured || !rewardLid) return;
            lidRestLocalPos = rewardLid.localPosition;
            lidRestLocalRot = rewardLid.localRotation;
            lidPoseCaptured = true;
        }

        void TickLidAnimation(float deltaTime)
        {
            if (!rewardLid) return;
            EnsureLidPoseCaptured();
            float target = discs.Solved ? 1f : 0f;
            if (Mathf.Approximately(lidOpenProgress, target)) return;

            float step = Mathf.Max(0f, deltaTime) / Mathf.Max(0.05f, lidOpenDuration);
            lidOpenProgress = Mathf.MoveTowards(lidOpenProgress, target, step);
            ApplyLidPose();
        }

        void ApplyLidPose()
        {
            if (!rewardLid) return;
            EnsureLidPoseCaptured();
            float t = Mathf.Clamp01(lidOpenProgress);
            float eased = t * t * (3f - 2f * t);
            Vector3 hingeInParent = lidRestLocalPos + lidRestLocalRot * lidHingeLocalOffset;
            Quaternion rot = lidRestLocalRot * Quaternion.Euler(lidOpenEuler * eased);
            Vector3 pos = hingeInParent + rot * (-lidHingeLocalOffset) + lidRestLocalRot * (lidOpenLiftLocalOffset * eased);
            rewardLid.localPosition = pos;
            rewardLid.localRotation = rot;
        }

        void SetDiscs()
        {
            if (outerDisc) outerDisc.localRotation = Quaternion.Euler(0f, discs.OuterDegrees, 0f);
            if (innerDisc) innerDisc.localRotation = Quaternion.Euler(0f, discs.InnerDegrees, 0f);
        }

        float AngleAndRadius(Vector3 point, out float planarRadius)
        {
            Vector3 local = outerDisc.parent.InverseTransformPoint(point) - outerDisc.localPosition;
            planarRadius = new Vector2(local.x, local.z).magnitude;
            return Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        }

        bool TryGetHandYaw(in PlayerHandObservation hand, out float yawDeg)
        {
            yawDeg = 0f;
            if (!hand.gripPoseValid || !outerDisc || !outerDisc.parent) return false;
            Vector3 worldFwd = hand.gripRotation * Vector3.forward;
            Vector3 localDir = outerDisc.parent.InverseTransformDirection(worldFwd);
            Vector2 planar = new Vector2(localDir.x, localDir.z);
            if (planar.sqrMagnitude < 0.04f)
            {
                Vector3 worldRight = hand.gripRotation * Vector3.right;
                localDir = outerDisc.parent.InverseTransformDirection(worldRight);
                planar = new Vector2(localDir.x, localDir.z);
            }
            if (planar.sqrMagnitude < 0.01f) return false;
            yawDeg = Mathf.Atan2(planar.x, planar.y) * Mathf.Rad2Deg;
            return true;
        }

        bool Near(Vector3 point, Transform handle) =>
            handle && (point - handle.position).sqrMagnitude <= grabRadius * grabRadius;

        bool TryResolveHandTarget(in PlayerHandObservation hand, Vector3 tip, out DiscGrip hit, out Vector3 controlPoint, out bool viaRay)
        {
            if (TryResolveGrabTarget(tip, out hit))
            {
                controlPoint = tip;
                viaRay = false;
                return true;
            }

            if (enableRayTurn && TryIntersectDiscPlane(hand, out Vector3 rayPoint) &&
                TryComputeRingMetrics(out float splitR, out float outerMaxR, out _))
            {
                Vector3 local = outerDisc.parent.InverseTransformPoint(rayPoint) - outerDisc.localPosition;
                float r = new Vector2(local.x, local.z).magnitude;
                if (r <= splitR)
                {
                    hit = DiscGrip.Inner;
                    controlPoint = rayPoint;
                    viaRay = true;
                    return true;
                }
                if (r <= outerMaxR)
                {
                    hit = DiscGrip.Outer;
                    controlPoint = rayPoint;
                    viaRay = true;
                    return true;
                }
            }

            hit = DiscGrip.None;
            controlPoint = tip;
            viaRay = false;
            return false;
        }

        bool TryIntersectDiscPlane(in PlayerHandObservation hand, out Vector3 hitWorld)
        {
            hitWorld = default;
            if (!outerDisc || !outerDisc.parent || !hand.rayValid) return false;
            if (!PlayerHandObservation.Finite(hand.rayOrigin) || !PlayerHandObservation.Finite(hand.rayDirection) ||
                hand.rayDirection.sqrMagnitude < 0.25f)
                return false;

            Vector3 dir = hand.rayDirection.normalized;
            Vector3 planeNormal = outerDisc.parent.up;
            float denom = Vector3.Dot(planeNormal, dir);
            if (Mathf.Abs(denom) < 0.05f) return false;

            Vector3 planeOrigin = outerDisc.position + planeNormal * 0.04f;
            float t = Vector3.Dot(planeOrigin - hand.rayOrigin, planeNormal) / denom;
            if (t < 0.05f || t > rayTurnMaxDistance) return false;

            hitWorld = hand.rayOrigin + dir * t;
            return true;
        }

        bool TryResolveGrabTarget(Vector3 tip, out DiscGrip hit)
        {
            if (TryComputeRingMetrics(out float splitR, out float outerMaxR, out bool hasMeshes))
            {
                if (hasMeshes)
                {
                    // 优先按真实双环平面半径判定：内方盘与中心提耳区域（r <= splitR）始终优先命中内盘，
                    // 防止外把手或外环吞掉内盘抓取
                    if (TryHitDiscRing(tip, splitR, outerMaxR, out hit))
                        return true;
                }

                if (Near(tip, innerHandle))
                {
                    hit = DiscGrip.Inner;
                    return true;
                }
                if (Near(tip, outerHandle))
                {
                    hit = DiscGrip.Outer;
                    return true;
                }
                return TryHitDiscRing(tip, splitR, outerMaxR, out hit);
            }

            if (Near(tip, innerHandle)) { hit = DiscGrip.Inner; return true; }
            if (Near(tip, outerHandle)) { hit = DiscGrip.Outer; return true; }
            hit = DiscGrip.None;
            return false;
        }

        /// <summary>允许玩家在圆环任意方位直接捏住或握持外盘/内盘边缘或中心提耳旋转。</summary>
        bool TryHitDiscRing(Vector3 tip, float splitR, float outerMaxR, out DiscGrip hit)
        {
            hit = DiscGrip.None;
            if (!outerDisc || !outerDisc.parent) return false;

            Vector3 local = outerDisc.parent.InverseTransformPoint(tip) - outerDisc.localPosition;
            if (Mathf.Abs(local.y) > 0.25f) return false;

            float r = new Vector2(local.x, local.z).magnitude;
            if (r <= splitR)
            {
                hit = DiscGrip.Inner;
                return true;
            }
            if (r <= outerMaxR)
            {
                hit = DiscGrip.Outer;
                return true;
            }
            return false;
        }

        bool TryComputeRingMetrics(out float splitR, out float outerMaxR, out bool hasMeshes)
        {
            splitR = 0.135f;
            outerMaxR = 0.36f;
            hasMeshes = false;
            if (!outerDisc || !outerDisc.parent) return false;

            float outerMeshR = MeasureDiscPlanarRadius(outerDisc);
            float innerMeshR = MeasureDiscPlanarRadius(innerDisc);
            float outerHandleR = HandlePlanarRadius(outerHandle, 0.18f);
            float innerHandleR = HandlePlanarRadius(innerHandle, 0.04f);

            hasMeshes = outerMeshR > 0.02f && innerMeshR > 0.01f && outerMeshR > innerMeshR + 0.01f;
            if (hasMeshes)
            {
                splitR = Mathf.Lerp(innerMeshR, outerMeshR, 0.35f);
                outerMaxR = outerMeshR + Mathf.Min(grabRadius, 0.14f) + 0.04f;
                return true;
            }

            float outerRefR = outerHandleR;
            float innerRefR = innerHandleR;
            if (outerRefR <= innerRefR + 0.01f)
            {
                outerRefR = Mathf.Max(outerRefR, 0.36f);
                innerRefR = Mathf.Min(innerRefR, outerRefR * 0.5f);
            }
            splitR = Mathf.Clamp((outerRefR + innerRefR) * 0.5f, 0.05f, outerRefR * 0.85f);
            outerMaxR = Mathf.Max(0.36f, outerRefR + Mathf.Min(grabRadius, 0.14f) + 0.06f);
            return true;
        }

        void UpdateRingHighlight(DiscGrip target, bool active)
        {
            if (target == DiscGrip.None || !outerDisc || !outerDisc.parent)
            {
                HideRingHighlight();
                return;
            }
            if (!Application.isPlaying) return;

            if (!ringHighlightLine)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (!shader) return;
                ringHighlightMat = new Material(shader);
                var go = new GameObject("DiscRingHighlight");
                go.transform.SetParent(outerDisc.parent, false);
                ringHighlightLine = go.AddComponent<LineRenderer>();
                ringHighlightLine.sharedMaterial = ringHighlightMat;
                ringHighlightLine.useWorldSpace = true;
                ringHighlightLine.loop = true;
                ringHighlightLine.positionCount = 32;
                ringHighlightLine.widthMultiplier = 0.005f;
                ringHighlightLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ringHighlightLine.receiveShadows = false;
            }

            float outerMeshR = MeasureDiscPlanarRadius(outerDisc);
            float innerMeshR = MeasureDiscPlanarRadius(innerDisc);
            float radius = target == DiscGrip.Inner
                ? (innerMeshR > 0.02f ? innerMeshR + 0.008f : 0.105f)
                : (outerMeshR > 0.02f ? outerMeshR + 0.010f : 0.215f);

            Color col = target == DiscGrip.Inner
                ? (active ? new Color(0.28f, 1.0f, 0.86f, 0.95f) : new Color(0.32f, 0.88f, 0.78f, 0.65f))
                : (active ? new Color(1.0f, 0.82f, 0.26f, 0.95f) : new Color(0.95f, 0.72f, 0.28f, 0.65f));
            ringHighlightMat.color = col;
            ringHighlightLine.enabled = true;

            Vector3 center = outerDisc.position + outerDisc.parent.up * (target == DiscGrip.Inner ? 0.072f : 0.064f);
            Vector3 right = outerDisc.parent.right;
            Vector3 fwd = outerDisc.parent.forward;
            for (int i = 0; i < 32; i++)
            {
                float a = i * Mathf.PI * 2f / 32f;
                ringHighlightLine.SetPosition(i, center + (right * Mathf.Cos(a) + fwd * Mathf.Sin(a)) * radius);
            }
        }

        void HideRingHighlight()
        {
            if (ringHighlightLine)
                ringHighlightLine.enabled = false;
        }

        float HandlePlanarRadius(Transform handle, float fallback)
        {
            if (!handle || !outerDisc || !outerDisc.parent) return fallback;
            Vector3 local = outerDisc.parent.InverseTransformPoint(handle.position) - outerDisc.localPosition;
            return new Vector2(local.x, local.z).magnitude;
        }

        float MeasureDiscPlanarRadius(Transform disc)
        {
            if (!disc || !outerDisc || !outerDisc.parent) return 0f;
            float maxR = 0f;
            MeshFilter[] filters = disc.GetComponentsInChildren<MeshFilter>(false);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (!mf || !mf.sharedMesh || mf.transform == outerHandle || mf.transform == innerHandle) continue;
                Bounds b = mf.sharedMesh.bounds;
                float localHalfExtent = Mathf.Max(
                    Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)),
                    Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)));
                Vector3 rightInParent = outerDisc.parent.InverseTransformVector(mf.transform.right);
                Vector3 fwdInParent = outerDisc.parent.InverseTransformVector(mf.transform.forward);
                float scaleXZ = Mathf.Max(
                    new Vector2(rightInParent.x, rightInParent.z).magnitude,
                    new Vector2(fwdInParent.x, fwdInParent.z).magnitude);
                maxR = Mathf.Max(maxR, localHalfExtent * scaleXZ);
            }
            return maxR;
        }

        bool TryGrip(DiscGrip requested)
        {
            if (!rpg || !rpg.Input.TryAcquireInteraction(this, out long claim)) return false;
            gripClaim = claim;
            grip = requested;
            return true;
        }

        void ReleaseGrip()
        {
            if (rpg && gripClaim != 0) rpg.Input.ReleaseInteraction(this, gripClaim);
            gripClaim = 0;
            grip = DiscGrip.None;
            heldInLeft = false;
            heldByFist = false;
            heldByRay = false;
            hasLastGripYaw = false;
            reconfirmGrip = false;
            HideRingHighlight();
        }

        void DropTracking()
        {
            ReleaseGrip();
            ResetHandChannels();
            trackingLostAt = double.NaN;
        }

        void SubscribeRpgEvents()
        {
            if (subscribedRpg == rpg) return;
            UnsubscribeRpgEvents();
            if (!rpg) return;
            subscribedRpg = rpg;
            subscribedRpg.CheckpointRestored += RestoreFromProgress;
        }

        void UnsubscribeRpgEvents()
        {
            if (!subscribedRpg) return;
            subscribedRpg.CheckpointRestored -= RestoreFromProgress;
            subscribedRpg = null;
        }

        static bool ContainsId(IReadOnlyList<string> items, string target)
        {
            if (items == null || string.IsNullOrEmpty(target)) return false;
            for (int i = 0; i < items.Count; i++)
                if (items[i] == target) return true;
            return false;
        }
    }
}
