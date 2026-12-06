using System;
using NeuGameMRTools.Runtime.Components;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityObject = UnityEngine.Object;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 独立实物铜叶拾取与导轨入匣模块：负责铜叶拾取、防丢追回落/停靠、SnapZone 导轨吸附、
    /// RpgItemInventory 登记以及 Collected / Seated 通用触发事件。
    /// </summary>
    public class CopperLeafPickupInteractable : QuestGestureCondition, IHandPickupSource
    {
        [Header("一、核心引用")]
        [InspectorName("RPG 总控")] public LinearRpgController rpg;
        [InspectorName("停放复位锚点（prizeRest）")] public Transform prizeRest;
        [InspectorName("槽口导轨入口（slotEntry）")] public Transform slotEntry;
        [InspectorName("实物铜叶对象")] public GameObject leaf;
        [InspectorName("实物铜叶标识")] public string leafId = "leaf.fangyuan";
        [Min(1f), InspectorName("取用尺寸倍率")] public float heldSizeMultiplier = 1.4f;
        [InspectorName("目标吸附槽（SnapZone）")] public SnapZone slot;
        [InspectorName("物品进度模块")] public RpgItemInventory inventory;

        [Header("二、事件驱动解锁与流程节点")]
        [InspectorName("需外部显式 EnableReward / EnableInsertion")] public bool requireManualEnable;
        [InspectorName("前置触发源（解谜或容器，可选）")] public UnityObject unlockTriggerSource;
        [InspectorName("前置触发动作标签（留空匹配任意）")] public string unlockTriggerVerb = WorldTriggerVerbs.Solved;
        [InspectorName("收集解锁条件（可选）")] public FlowCondition unlockCondition = new();
        [InspectorName("入匣解锁条件（可选）")] public FlowCondition insertCondition = new();
        [InspectorName("取得后标记流程节点（可选）")] public FlowNodeSO collectedFlowNode;
        [InspectorName("入匣后标记流程节点（可选）")] public FlowNodeSO seatedFlowNode;
        [InspectorName("事件到达时自动结算库存并固定")] public bool autoCommitInventoryAndSeat = true;
        [InspectorName("由外部协调器手动驱动与注册拾取")] public bool managedByCoordinator;

        [Header("三、拾取与入匣手感参数")]
        [Min(.005f), InspectorName("抓握半径（米）")] public float grabRadius = .095f;
        [Min(.005f), InspectorName("导轨吸附半径（米）")] public float slotRadius = .055f;
        [Min(.001f), InspectorName("捏合闭合阈值（米）")] public float pinchClose = .038f;
        [Min(.001f), InspectorName("捏合松开阈值（米）")] public float pinchOpen = .052f;
        [InspectorName("导向头本地坐标（米）")] public Vector3 leafGuideLocal = new Vector3(0f, .07f, 0f);
        [Min(.01f), InspectorName("铜叶松手指距（米）")] public float leafReleaseDistance = .045f;
        [Min(0f), InspectorName("入槽后松手宽限（秒）")] public float slotReleaseGrace = .55f;
        [Min(.01f), InspectorName("松手时指尖退让距离（米）")] public float releaseFingerTravel = .16f;
        [Min(0f), InspectorName("短暂追踪丢失宽限（秒）")] public float leafTrackingGrace = .65f;
        [Min(0f), InspectorName("转身/边缘丢追保护宽限（秒）")] public float turnTrackingGrace = 1.4f;

        [Header("四、音效与 Unity 事件")]
        [InspectorName("交互音效配置（可选）")] public InteractableAudioProfile audioProfile;
        [InspectorName("反馈声源（可选）")] public AudioSource feedbackAudioSource;
        public UnityEvent onCollected = new();
        public UnityEvent<GameObject> onSeated = new();

        public event Action Collected;
        public event Action<GameObject> Seated;
        public event Action<bool> StateRestored;

        public bool IsSeated { get; private set; }
        public bool IsTaken => taken;
        public bool IsHeld => holding;
        public int AudioPlayCount => audioCuePlayer.PlayCount;
        public AudioClip LastPlayedClip => audioCuePlayer.LastPlayedClip;

        readonly InteractionAudioCuePlayer audioCuePlayer = new();
        bool holding;
        bool heldInLeft;
        bool reconfirmGrip;
        bool protectedTrackingLoss;
        bool canCollectManual;
        bool canInsertManual;
        bool unlockedByEvent;
        bool taken;
        string pinchSource;
        double lastPinchAt = double.NegativeInfinity;
        double edgeOpenSince = double.NaN;
        double trackingLostAt = double.NaN;
        double slotContactAt = double.NegativeInfinity;
        long gripClaim;
        float dropTime;
        Vector3 slotContactLocal;
        Vector3 restingLeafScale;
        float appliedLeafScale = 1f;
        Vector3 fallbackRestPosition;
        Quaternion fallbackRestRotation = Quaternion.identity;
        bool fallbackRestCaptured;

        IDisposable triggerSubscription;
        SnapZone subscribedSlot;
        LinearRpgController subscribedRpg;

        bool HasTriggerOrConditionUnlock =>
            unlockTriggerSource || (unlockCondition != null && unlockCondition.HasRules);

        bool CanCollectNow
        {
            get
            {
                if (requireManualEnable) return canCollectManual || canInsertManual;
                if (unlockedByEvent || taken) return true;
                if (unlockCondition != null && unlockCondition.HasRules)
                    return unlockCondition.IsSatisfied(rpg, out _);
                return !unlockTriggerSource;
            }
        }

        bool CanInsertNow
        {
            get
            {
                if (requireManualEnable) return canInsertManual;
                if (!taken && !CanCollectNow) return false;
                if (insertCondition != null && insertCondition.HasRules)
                    return insertCondition.IsSatisfied(rpg, out _);
                return true;
            }
        }

        bool LeafAvailable => isActiveAndEnabled && leaf && leaf.activeInHierarchy &&
            !IsSeated && !holding && CanCollectNow && slot && !slot.SnappedObject;

        public override bool CanDemonstrate(Transform target)
        {
            if (IsSeated) return false;
            if (target == slotEntry)
                return CanInsertNow && holding && slot && slot.isActiveAndEnabled && !AtSlot(leaf.transform.position);
            return leaf && target == leaf.transform && LeafAvailable;
        }

        protected virtual void Awake()
        {
            CaptureFallbackRestPose();
        }

        protected virtual void OnEnable()
        {
            if (!managedByCoordinator)
            {
                HandPickupQuery.Register(this);
                SubscribeStandaloneEvents();
                RestoreFromProgress();
            }
        }

        protected virtual void Start()
        {
            if (!managedByCoordinator)
            {
                SubscribeStandaloneEvents();
                RestoreFromProgress();
            }
        }

        protected virtual void OnDisable()
        {
            if (!managedByCoordinator)
            {
                HandPickupQuery.Unregister(this);
                UnsubscribeStandaloneEvents();
            }
            DropTracking();
        }

        protected virtual void OnDestroy()
        {
            UnsubscribeStandaloneEvents();
            audioCuePlayer.Dispose();
        }

        protected virtual void LateUpdate()
        {
            if (!managedByCoordinator)
                TickLeaf(Time.deltaTime);
        }

        public void EnableReward() => canCollectManual = true;

        public void EnableInsertion() => canInsertManual = taken;

        public void ResetInteractionState() => DropTracking();

        public bool IsEarnedLeaf(GameObject item) => taken && leaf && leaf == item;

        /// <summary>根据 RPG 库存、FlowNodeSO 或前置解锁状态恢复铜叶摆放与吸附状态。</summary>
        public void RestoreFromProgress()
        {
            if (!managedByCoordinator)
                SubscribeStandaloneEvents();

            bool unlockedByDisc = unlockTriggerSource is ConcentricDiscPuzzleInteractable disc && disc.IsSolved;
            bool unlocked = unlockedByEvent || unlockedByDisc ||
                (unlockCondition != null && unlockCondition.HasRules && unlockCondition.IsSatisfied(rpg, out _)) ||
                (!HasTriggerOrConditionUnlock && !requireManualEnable);
            Restore(unlocked);
        }

        /// <summary>由外部或本模块触发状态重算并还原摆放位置。</summary>
        public void Restore(bool unlockedHint)
        {
            if (slot && slot.SnappedObject) slot.ReleaseObject();
            CaptureFallbackRestPose();

            var state = inventory && !string.IsNullOrWhiteSpace(leafId)
                ? inventory.GetState(leafId)
                : ProgressionItemState.Missing;
            bool flowCollected = rpg && collectedFlowNode && rpg.IsFlowDone(collectedFlowNode);
            bool flowSeated = rpg && seatedFlowNode && rpg.IsFlowDone(seatedFlowNode);

            taken = state != ProgressionItemState.Missing || flowCollected || flowSeated;
            IsSeated = state == ProgressionItemState.Activated || flowSeated;
            DropTracking();
            canCollectManual = canInsertManual = false;
            unlockedByEvent = unlockedHint || taken || IsSeated;
            dropTime = 0f;

            if (leaf)
            {
                leaf.SetActive(true);
                PoseLeaf(IsSeated && slot ? slot.transform : prizeRest);
            }

            if (slot)
            {
                if (requireManualEnable)
                    slot.enabled = false;
                else if (HasTriggerOrConditionUnlock)
                    slot.enabled = (unlockedByEvent || taken) && !IsSeated;
                else
                    slot.enabled = !IsSeated;
                slot.AutomaticSnapping = false;
            }

            StateRestored?.Invoke(IsSeated);
        }

        /// <summary>尝试将铜叶注册到手部拾取查询。</summary>
        public void CollectPickups(HandPickupQuery query)
        {
            if (query != null && query.Player == rpg && LeafAvailable)
                query.Offer(this, leaf.transform, leaf.transform.position, grabRadius);
        }

        /// <summary>手部近距捏合拾取铜叶，并在满足配置时自动上报收集。</summary>
        public bool TryPickup(Transform target, bool left, PlayerHandObservation hand)
        {
            if (!LeafAvailable || !leaf || target != leaf.transform || hand.tipUnavailable ||
                !hand.PinchDown(pinchClose) || !TryGrip())
                return false;

            heldInLeft = left;
            pinchSource = hand.pinchSource;
            lastPinchAt = hand.rightObserved;
            reconfirmGrip = false;
            trackingLostAt = double.NaN;
            slotContactAt = double.NegativeInfinity;
            dropTime = 0f;
            EnlargeHeldLeaf();
            leaf.transform.position = hand.rightTip;

            if (!taken)
            {
                taken = true;
                if (autoCommitInventoryAndSeat)
                {
                    if (inventory && !string.IsNullOrWhiteSpace(leafId) &&
                        inventory.GetState(leafId) == ProgressionItemState.Missing)
                        inventory.Collect(leafId);
                    if (collectedFlowNode && rpg)
                        rpg.MarkFlowCompleted(collectedFlowNode);
                }

                PlayCue(true);
                Collected?.Invoke();
                onCollected?.Invoke();
                WorldTriggerEvents.Publish(this, WorldTriggerVerbs.Collected,
                    collectedFlowNode ? collectedFlowNode.EffectiveId : null);
            }
            return true;
        }

        /// <summary>将铜叶固定在槽内并发布入匣完成事件。</summary>
        public void Seat(GameObject item)
        {
            if (!IsEarnedLeaf(item) || !slot) return;
            IsSeated = true;
            DropTracking();
            PoseLeaf(slot.transform);
            if (seatedFlowNode && rpg)
                rpg.MarkFlowCompleted(seatedFlowNode);

            PlayCue(true);
            Seated?.Invoke(item);
            onSeated?.Invoke(item);
            WorldTriggerEvents.Publish(this, WorldTriggerVerbs.Seated,
                seatedFlowNode ? seatedFlowNode.EffectiveId : null);
        }

        /// <summary>推进持叶拖拽、转身丢追停靠、槽口接触探测与松手入匣。</summary>
        public void TickLeaf(float deltaTime)
        {
            if (!leaf || !slot) return;
            if (IsSeated)
            {
                bool visible = slot.gameObject.activeInHierarchy;
                if (leaf.activeSelf != visible) leaf.SetActive(visible);
                if (visible) PoseLeaf(slot.transform);
                return;
            }

            if (!rpg || !rpg.CanAct || rpg.UiInputOwned ||
                (holding && !rpg.Input.OwnsInteraction(this, gripClaim)))
            {
                DropTracking();
                Recall(deltaTime);
                return;
            }

            if (!holding)
            {
                Recall(deltaTime);
                return;
            }

            var hand = heldInLeft ? rpg.Input.LeftPickupHand : rpg.Input.LatestHand;
            double now = Time.realtimeSinceStartupAsDouble;
            bool turnProtected = rpg.Input.TurnGuard.IsTurnOrEdgeProtected(heldInLeft, now);
            bool valid = hand.FreshTip(now, rpg.handSampleMaxAge) && hand.pinchValid;
            if (!valid)
            {
                reconfirmGrip = true;
                if (double.IsNaN(trackingLostAt)) trackingLostAt = now;
                if (turnProtected) protectedTrackingLoss = true;
                float activeGrace = protectedTrackingLoss
                    ? Mathf.Max(leafTrackingGrace, turnTrackingGrace)
                    : leafTrackingGrace;
                if (now - trackingLostAt <= activeGrace)
                {
                    if (protectedTrackingLoss &&
                        rpg.Input.TurnGuard.TryComputeParkPosition(heldInLeft, out var parkPos))
                        leaf.transform.position = Vector3.Lerp(leaf.transform.position, parkPos,
                            1f - Mathf.Exp(-deltaTime / 0.12f));
                    return;
                }
                DropTracking();
                Recall(deltaTime);
                return;
            }

            if (pinchSource != hand.pinchSource || hand.rightObserved < lastPinchAt ||
                hand.rightObserved - lastPinchAt > rpg.handSampleMaxAge)
            {
                reconfirmGrip = true;
                if (double.IsNaN(trackingLostAt)) trackingLostAt = now;
                if (turnProtected) protectedTrackingLoss = true;
            }

            pinchSource = hand.pinchSource;
            lastPinchAt = hand.rightObserved;
            float resumeGrace = (turnProtected || protectedTrackingLoss)
                ? Mathf.Max(leafTrackingGrace, turnTrackingGrace)
                : leafTrackingGrace;
            if (!double.IsNaN(trackingLostAt) && now - trackingLostAt > resumeGrace)
            {
                DropTracking();
                Recall(deltaTime);
                return;
            }

            if (reconfirmGrip)
            {
                if (protectedTrackingLoss || turnProtected)
                {
                    bool clearlyOpen = hand.systemPinch
                        ? (!hand.pinchTransition && !hand.systemPressed)
                        : (hand.pinchValid && !hand.pinchTransition && hand.pinchDistance > pinchOpen * 1.25f);
                    if (clearlyOpen)
                    {
                        if (double.IsNaN(edgeOpenSince)) edgeOpenSince = now;
                        if (now - edgeOpenSince < 0.08) return;
                    }
                    else
                    {
                        reconfirmGrip = false;
                        protectedTrackingLoss = false;
                        edgeOpenSince = double.NaN;
                    }
                }
                else
                {
                    if (!hand.PinchDown(pinchClose)) return;
                    reconfirmGrip = false;
                    protectedTrackingLoss = false;
                }
            }
            else
            {
                protectedTrackingLoss = false;
                edgeOpenSince = double.NaN;
            }
            trackingLostAt = double.NaN;

            Vector3 tip = hand.rightTip;
            if (LeafReleased(hand))
            {
                TryInsertReleasedLeaf(tip, now);
                ReleaseGrip();
                slotContactAt = double.NegativeInfinity;
                return;
            }

            leaf.transform.position = tip;
            if (CanInsertNow && slot.isActiveAndEnabled && slotEntry &&
                Vector3.Distance(tip, slotEntry.position) <= grabRadius * 2f)
                leaf.transform.rotation = slot.transform.rotation;

            if (CanInsertNow && slot.isActiveAndEnabled)
            {
                if (AtSlot(leaf.transform.position))
                {
                    slotContactAt = now;
                    slotContactLocal = slot.transform.InverseTransformPoint(leaf.transform.position);
                }
                else if (Vector3.Distance(tip, slot.transform.TransformPoint(slotContactLocal)) > releaseFingerTravel)
                {
                    slotContactAt = double.NegativeInfinity;
                }
            }
            dropTime = 0f;
        }

        void HandleSlotSnapCompleted(GameObject item)
        {
            if (managedByCoordinator || !autoCommitInventoryAndSeat || !IsEarnedLeaf(item) || IsSeated)
                return;

            if (inventory && !string.IsNullOrWhiteSpace(leafId))
            {
                if (inventory.GetState(leafId) == ProgressionItemState.Missing)
                    inventory.Collect(leafId);
                if (inventory.Activate(leafId) == ProgressCommitResult.Rejected)
                    return;
            }
            Seat(item);
        }

        void OnWorldTriggered(WorldTriggerNotice notice)
        {
            if (!unlockTriggerSource || unlockedByEvent) return;
            bool sourceMatched = notice.Source == unlockTriggerSource ||
                (unlockTriggerSource is GameObject go && notice.SourceObject == go) ||
                (unlockTriggerSource is Component c && notice.SourceObject == c.gameObject);
            if (!sourceMatched) return;

            string expectedVerb = string.IsNullOrWhiteSpace(unlockTriggerVerb) ? string.Empty : unlockTriggerVerb.Trim();
            if (!string.IsNullOrEmpty(expectedVerb) &&
                !string.Equals(notice.Verb, expectedVerb, StringComparison.Ordinal))
                return;

            unlockedByEvent = true;
            if (slot && !requireManualEnable && !IsSeated)
                slot.enabled = true;
        }

        void OnFlowCompleted(string _)
        {
            if (unlockCondition != null && unlockCondition.HasRules && unlockCondition.IsSatisfied(rpg, out _))
                unlockedByEvent = true;
        }

        void SubscribeStandaloneEvents()
        {
            if (triggerSubscription == null && unlockTriggerSource)
                triggerSubscription = EventCenter.Subscribe(WorldTriggerEvents.Triggered, OnWorldTriggered, this);

            if (subscribedSlot != slot)
            {
                if (subscribedSlot) subscribedSlot.OnSnapCompleted -= HandleSlotSnapCompleted;
                subscribedSlot = slot;
                if (subscribedSlot) subscribedSlot.OnSnapCompleted += HandleSlotSnapCompleted;
            }

            if (subscribedRpg != rpg)
            {
                if (subscribedRpg)
                {
                    subscribedRpg.CheckpointRestored -= RestoreFromProgress;
                    subscribedRpg.FlowCompleted -= OnFlowCompleted;
                }
                subscribedRpg = rpg;
                if (subscribedRpg)
                {
                    subscribedRpg.CheckpointRestored += RestoreFromProgress;
                    subscribedRpg.FlowCompleted += OnFlowCompleted;
                }
            }
        }

        void UnsubscribeStandaloneEvents()
        {
            triggerSubscription?.Dispose();
            triggerSubscription = null;

            if (subscribedSlot)
            {
                subscribedSlot.OnSnapCompleted -= HandleSlotSnapCompleted;
                subscribedSlot = null;
            }

            if (subscribedRpg)
            {
                subscribedRpg.CheckpointRestored -= RestoreFromProgress;
                subscribedRpg.FlowCompleted -= OnFlowCompleted;
                subscribedRpg = null;
            }
        }

        bool LeafReleased(PlayerHandObservation hand) => hand.systemPinch
            ? hand.PinchUp(pinchOpen)
            : hand.pinchValid && !hand.pinchTransition &&
              hand.pinchDistance >= Mathf.Max(leafReleaseDistance, pinchClose + .005f);

        bool AtSlot(Vector3 rootPosition)
        {
            if (!slot || !slotEntry) return false;
            Vector3 fromEntry = rootPosition - slotEntry.position;
            Vector3 travel = slot.transform.position - slotEntry.position;
            float mag = travel.magnitude;
            Vector3 axis = mag > 0.0001f ? travel / mag : Vector3.forward;
            float depth = Mathf.Clamp(Vector3.Dot(fromEntry, axis), 0f, mag);
            float radiusSquared = slotRadius * slotRadius;
            float scale = appliedLeafScale > 0.0001f ? appliedLeafScale : 1f;
            return (fromEntry - axis * depth).sqrMagnitude <= radiusSquared ||
                (fromEntry + leaf.transform.TransformVector(leafGuideLocal) / scale).sqrMagnitude <= radiusSquared;
        }

        void TryInsertReleasedLeaf(Vector3 finger, double now)
        {
            if (!CanInsertNow || !slot || !slot.isActiveAndEnabled || slot.SnappedObject) return;
            float reach = releaseFingerTravel + .0001f;
            bool lastHeldPose = AtSlot(leaf.transform.position) && Vector3.Distance(finger, leaf.transform.position) <= reach;
            bool recentContact = now - slotContactAt <= slotReleaseGrace &&
                Vector3.Distance(finger, slot.transform.TransformPoint(slotContactLocal)) <= reach;
            if (AtSlot(finger) || lastHeldPose || recentContact)
                slot.TrySnapObject(leaf);
        }

        void EnlargeHeldLeaf()
        {
            if (appliedLeafScale > 1f || !leaf) return;
            restingLeafScale = leaf.transform.localScale;
            appliedLeafScale = Mathf.Max(1f, heldSizeMultiplier);
            leaf.transform.localScale = restingLeafScale * appliedLeafScale;
        }

        void PoseLeaf(Transform anchor)
        {
            if (!leaf) return;
            if (appliedLeafScale > 1f)
            {
                leaf.transform.localScale = restingLeafScale;
                appliedLeafScale = 1f;
            }
            if (anchor)
                leaf.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
            else if (fallbackRestCaptured)
                leaf.transform.SetPositionAndRotation(fallbackRestPosition, fallbackRestRotation);
        }

        void Recall(float deltaTime)
        {
            if (!taken || IsSeated || !leaf || (slot && slot.SnappedObject)) return;
            Vector3 targetPos = prizeRest ? prizeRest.position : fallbackRestPosition;
            if (Vector3.Distance(leaf.transform.position, targetPos) < .01f)
            {
                if (appliedLeafScale > 1f) PoseLeaf(prizeRest);
                return;
            }
            dropTime += deltaTime;
            if (dropTime >= 2f)
            {
                PoseLeaf(prizeRest);
                dropTime = 0f;
            }
        }

        bool TryGrip()
        {
            if (!rpg || !rpg.Input.TryAcquireInteraction(this, out long claim)) return false;
            gripClaim = claim;
            holding = true;
            return true;
        }

        void ReleaseGrip()
        {
            if (rpg && gripClaim != 0) rpg.Input.ReleaseInteraction(this, gripClaim);
            gripClaim = 0;
            holding = heldInLeft = reconfirmGrip = protectedTrackingLoss = false;
            edgeOpenSince = double.NaN;
        }

        void DropTracking()
        {
            ReleaseGrip();
            trackingLostAt = double.NaN;
            slotContactAt = double.NegativeInfinity;
            protectedTrackingLoss = false;
            edgeOpenSince = double.NaN;
        }

        void CaptureFallbackRestPose()
        {
            if (fallbackRestCaptured || !leaf) return;
            fallbackRestPosition = leaf.transform.position;
            fallbackRestRotation = leaf.transform.rotation;
            fallbackRestCaptured = true;
        }

        void PlayCue(bool succeeded)
        {
            if (!audioProfile) return;
            audioCuePlayer.PlayFromProfile(audioProfile, succeeded, feedbackAudioSource,
                leaf ? leaf.transform : transform);
        }
    }
}
