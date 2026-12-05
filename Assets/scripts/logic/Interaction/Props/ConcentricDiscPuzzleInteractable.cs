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

        readonly DiscAlignmentState discs = new();
        readonly InteractionAudioCuePlayer audioCuePlayer = new();

        DiscGrip grip;
        bool manualEnabled;
        bool pinchReleased = true;
        bool heldInLeft;
        bool reconfirmGrip;
        string pinchSource;
        double lastPinchAt = double.NegativeInfinity;
        double trackingLostAt = double.NaN;
        long gripClaim;
        float lastAngle;
        LinearRpgController subscribedRpg;

        public event Action Solved;
        public event Action<bool> StateRestored;
        public event Action<bool> DiscSnapped;

        public bool IsSolved => discs.Solved;
        public bool IsOuterAligned => discs.OuterAligned(tolerance);
        public bool IsInnerAligned => discs.InnerAligned(tolerance);
        public bool IsGripping => grip != DiscGrip.None;
        public float OuterDegrees => discs.OuterDegrees;
        public float InnerDegrees => discs.InnerDegrees;
        public int AudioPlayCount => audioCuePlayer.PlayCount;
        public AudioClip LastPlayedClip => audioCuePlayer.LastPlayedClip;

        bool IsUnlockActive
        {
            get
            {
                if (requireManualEnable && !manualEnabled) return false;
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
        }

        protected virtual void OnDestroy()
        {
            UnsubscribeRpgEvents();
            audioCuePlayer.Dispose();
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
            bool solvedByStage = solvedStage && completedStages != null &&
                ContainsId(completedStages, solvedStage.stageId);
            bool solvedByFlow = rpg && solvedFlowNode && rpg.IsFlowDone(solvedFlowNode);
            discs.Restore(solvedByStage || solvedByFlow, outerStartDegrees, innerStartDegrees);
            manualEnabled = false;
            DropTracking();
            SetDiscs();
            StateRestored?.Invoke(discs.Solved);
            onStateRestored?.Invoke(discs.Solved);
        }

        /// <summary>推进一次双盘手部交互、旋转防抖与松手稳态结算；供 LateUpdate 或协调器/测试确定性调用。</summary>
        public void TickPuzzle(float deltaTime)
        {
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
            bool rightValid = rightHand.FreshTip(now, rpg.handSampleMaxAge) && rightHand.pinchValid;
            bool leftValid = leftHand.FreshTip(now, rpg.handSampleMaxAge) && leftHand.pinchValid;

            PlayerHandObservation hand;
            bool valid;
            if (grip != DiscGrip.None)
            {
                hand = heldInLeft ? leftHand : rightHand;
                valid = heldInLeft ? leftValid : rightValid;
            }
            else if (rightValid && (rightHand.PinchDown(pinchClose) || !leftValid || !leftHand.PinchDown(pinchClose)))
            {
                hand = rightHand;
                valid = true;
                heldInLeft = false;
            }
            else if (leftValid)
            {
                hand = leftHand;
                valid = true;
                heldInLeft = true;
            }
            else
            {
                hand = rightHand;
                valid = false;
            }
            if (!valid)
            {
                if (grip != DiscGrip.None)
                {
                    reconfirmGrip = true;
                    if (double.IsNaN(trackingLostAt)) trackingLostAt = now;
                    if (now - trackingLostAt <= 0.35f) return;
                }
                DropTracking();
                CheckAlignment(deltaTime);
                return;
            }

            if (pinchSource != hand.pinchSource || hand.rightObserved < lastPinchAt ||
                hand.rightObserved - lastPinchAt > rpg.handSampleMaxAge)
            {
                pinchReleased = false;
                if (grip != DiscGrip.None)
                {
                    reconfirmGrip = true;
                    if (double.IsNaN(trackingLostAt)) trackingLostAt = now;
                }
            }

            pinchSource = hand.pinchSource;
            lastPinchAt = hand.rightObserved;
            if (!double.IsNaN(trackingLostAt) && now - trackingLostAt > 0.35f)
                DropTracking();

            if (reconfirmGrip)
            {
                if (!hand.PinchDown(pinchClose)) return;
                if (grip != DiscGrip.None) lastAngle = Angle(hand.rightTip);
                reconfirmGrip = false;
            }
            trackingLostAt = double.NaN;

            Vector3 tip = hand.rightTip;
            if (hand.PinchUp(pinchOpen))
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
                pinchReleased = true;
            }
            else if (pinchReleased && hand.PinchDown(pinchClose))
            {
                pinchReleased = false;
                if (!discs.Solved && IsUnlockActive)
                {
                    if (Near(tip, outerHandle)) TryGrip(DiscGrip.Outer);
                    else if (Near(tip, innerHandle)) TryGrip(DiscGrip.Inner);
                    else if (TryHitDiscRing(tip, out var ringHit)) TryGrip(ringHit);
                    if (grip != DiscGrip.None) discs.BeginTurn();
                    lastAngle = Angle(tip);
                }
            }

            if (grip != DiscGrip.None)
            {
                float angle = Angle(tip);
                bool openingToRelease = !hand.systemPinch && hand.pinchValid &&
                    hand.pinchDistance >= Mathf.Max(releaseFreezePinch, pinchClose + .004f);
                if (!openingToRelease)
                {
                    float delta = Mathf.DeltaAngle(lastAngle, angle);
                    if (Mathf.Abs(delta) >= turnJitterDeadzone)
                    {
                        bool isOuter = grip == DiscGrip.Outer;
                        float distToSlot = isOuter ? discs.OuterDistanceToSlot : discs.InnerDistanceToSlot;
                        if (distToSlot <= snapCaptureDegrees) delta *= nearSlotDamping;
                        discs.Turn(isOuter, delta);
                        lastAngle = angle;
                        SetDiscs();
                    }
                }
                else
                {
                    lastAngle = angle;
                }
            }

            CheckAlignment(deltaTime);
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
            if (solvedFlowNode && rpg)
                rpg.MarkFlowCompleted(solvedFlowNode);

            bool audioHandled = audioProfile &&
                audioCuePlayer.PlayFromProfile(audioProfile, true, feedbackAudioSource, transform);
            if (publishInteractionFeedback && rpg)
                rpg.PublishInteractionFeedback(true, solvedFeedbackMessage, audioHandled);

            Solved?.Invoke();
            onSolved?.Invoke();
            WorldTriggerEvents.Publish(this, WorldTriggerVerbs.Solved,
                solvedFlowNode ? solvedFlowNode.EffectiveId : null);
        }

        void SetDiscs()
        {
            if (outerDisc) outerDisc.localRotation = Quaternion.Euler(0f, discs.OuterDegrees, 0f);
            if (innerDisc) innerDisc.localRotation = Quaternion.Euler(0f, discs.InnerDegrees, 0f);
        }

        float Angle(Vector3 tip)
        {
            Vector3 local = outerDisc.parent.InverseTransformPoint(tip) - outerDisc.localPosition;
            return Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        }

        bool Near(Vector3 point, Transform handle) =>
            handle && (point - handle.position).sqrMagnitude <= grabRadius * grabRadius;

        /// <summary>允许玩家在圆环任意方位直接捏住外盘或内盘边缘旋转，不再局限于单一隐藏把手点。</summary>
        bool TryHitDiscRing(Vector3 tip, out DiscGrip hit)
        {
            hit = DiscGrip.None;
            if (!outerDisc || !outerDisc.parent) return false;
            Vector3 local = outerDisc.parent.InverseTransformPoint(tip) - outerDisc.localPosition;
            if (Mathf.Abs(local.y) > 0.25f) return false;

            float r = new Vector2(local.x, local.z).magnitude;
            float outerRefR = outerHandle ? new Vector2(outerHandle.localPosition.x, outerHandle.localPosition.z).magnitude : 0.36f;
            float innerRefR = innerHandle ? new Vector2(innerHandle.localPosition.x, innerHandle.localPosition.z).magnitude : 0.16f;
            float splitR = Mathf.Max(0.18f, (outerRefR + innerRefR) * 0.5f);
            float outerMaxR = Mathf.Max(0.55f, outerRefR + grabRadius + 0.12f);

            if (r >= splitR && r <= outerMaxR)
            {
                hit = DiscGrip.Outer;
                return true;
            }
            if (r <= splitR)
            {
                hit = DiscGrip.Inner;
                return true;
            }
            return false;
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
            reconfirmGrip = false;
        }

        void DropTracking()
        {
            ReleaseGrip();
            pinchReleased = false;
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
