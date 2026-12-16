using System;
using System.Collections.Generic;
using NeuGameMRTools.Runtime.Components;
using NarutoVR.Audio;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 首章“同心双盘 + 奖励铜叶 + 腕匣校验”向后兼容协调器：
    /// 保留原有序列化字段与脚本 GUID 供既有正式场景复用，内部全部委托给独立的
    /// ConcentricDiscPuzzleInteractable、CopperLeafPickupInteractable 与 WristVerifierTrigger 模块，
    /// 并以事件同步盒盖显隐及向上层派发 Solved / Collected / Seated / Verified 事件。
    /// </summary>
    [DefaultExecutionOrder(330)]
    public sealed class OpeningLeafPuzzle : QuestGestureCondition, IHandPickupSource
    {
        [Header("一、场景与核心引用（兼容旧正式场景序列化）")]
        public LinearRpgController rpg;
        public Transform outerDisc, innerDisc, outerHandle, innerHandle, prizeRest, verifier, slotEntry;
        public GameObject leaf, lid;
        [InspectorName("实物铜叶标识")] public string leafId = "leaf.fangyuan";
        [InspectorName("铜叶取用尺寸倍率"), Min(1f)] public float heldSizeMultiplier = 1.4f;
        public SnapZone slot;
        /// <summary>机关解开后的完成阶段，用于恢复开盖状态；铜叶归属只读取实际持有记录。</summary>
        public RpgStageDefinition solvedStage;
        /// <summary>实际物品进度的来源，机关不读取通用会话内部存档结构。</summary>
        public RpgItemInventory inventory;
        [Min(.005f)] public float grabRadius = .095f, slotRadius = .055f, verifyRadius = .20f;

        [Header("机关捏合手感")]
        [Min(.001f)] public float pinchClose = .038f, pinchOpen = .052f;

        [Header("铜叶入匣手感")]
        [InspectorName("导向头本地坐标（米）")] public Vector3 leafGuideLocal = new Vector3(0, .07f, 0);
        [InspectorName("铜叶松手指距（米）"), Min(.01f)] public float leafReleaseDistance = .045f;
        [InspectorName("入槽后松手宽限（秒）"), Min(0)] public float slotReleaseGrace = .55f;
        [InspectorName("松手时指尖退让距离（米）"), Min(.01f)] public float releaseFingerTravel = .16f;
        [InspectorName("短暂追踪丢失宽限（秒）"), Min(0)] public float leafTrackingGrace = .65f;
        [InspectorName("转身/边缘丢追保护宽限（秒）"), Min(0)] public float turnTrackingGrace = 1.4f;
        [Range(1, 15)] public float tolerance = 8;
        public float outerStartDegrees = 45, innerStartDegrees = 20;
        [Min(.1f)] public float settleSeconds = .4f;

        [Header("圆盘磁吸与防抖")]
        [InspectorName("磁吸吸附角度（度）"), Range(0, 20)] public float snapCaptureDegrees = 15f;
        [InspectorName("目标附近阻尼倍率"), Range(.15f, 1f)] public float nearSlotDamping = .42f;
        [InspectorName("转动角度死区（度）"), Range(0, 3)] public float turnJitterDeadzone = .6f;
        [InspectorName("松手防漂移捏距阈值（米）"), Min(.005f)] public float releaseFreezePinch = .036f;

        [Header("二、拆解子模块引用（留空自动在子物体装配）")]
        [InspectorName("双盘校准模块")] public ConcentricDiscPuzzleInteractable discPuzzle;
        [InspectorName("铜叶拾取入匣模块")] public CopperLeafPickupInteractable leafPickup;
        [InspectorName("腕匣近距校验模块")] public WristVerifierTrigger wristVerifier;

        [Header("三、可选音效与流程节点增强")]
        [InspectorName("统一交互音效配置（可选）")] public InteractableAudioProfile audioProfile;
        [InspectorName("双盘解开流程节点（可选）")] public FlowNodeSO solvedFlowNode;
        [InspectorName("铜叶取得流程节点（可选）")] public FlowNodeSO collectedFlowNode;
        [InspectorName("铜叶入匣流程节点（可选）")] public FlowNodeSO seatedFlowNode;
        [InspectorName("腕匣校验流程节点（可选）")] public FlowNodeSO verifiedFlowNode;

        public event Action Solved;
        public event Action Collected;
        public event Action<GameObject> Seated;
        public event Action Verified;

        public ConcentricDiscPuzzleInteractable DiscModule
        {
            get { EnsureModules(); return discPuzzle; }
        }

        public CopperLeafPickupInteractable LeafModule
        {
            get { EnsureModules(); return leafPickup; }
        }

        public WristVerifierTrigger VerifierModule
        {
            get { EnsureModules(); return wristVerifier; }
        }

        public bool IsSeated => leafPickup ? leafPickup.IsSeated : LeafModule.IsSeated;
        public bool VerifiesWrist => wristVerifier ? wristVerifier.IsVerifiedNow : VerifierModule.IsVerifiedNow;

        bool modulesBound;
        Action onDiscSolvedHandler;
        Action<bool> onDiscRestoredHandler;
        Action onLeafCollectedHandler;
        Action<GameObject> onLeafSeatedHandler;
        Action onWristVerifiedHandler;

        public override bool CanDemonstrate(Transform target)
        {
            EnsureModules();
            if (target == outerHandle || target == innerHandle)
                return discPuzzle.CanDemonstrate(target);
            return leafPickup.CanDemonstrate(target);
        }

        void Awake()
        {
            EnsureModules();
        }

        void OnEnable()
        {
            HandPickupQuery.Register(this);
            EnsureModules();
            SetModulesEnabled(true);
        }

        void OnDisable()
        {
            HandPickupQuery.Unregister(this);
            if (discPuzzle) { discPuzzle.ResetInteractionState(); discPuzzle.enabled = false; }
            if (leafPickup) { leafPickup.ResetInteractionState(); leafPickup.enabled = false; }
            if (wristVerifier) wristVerifier.enabled = false;
        }

        void OnDestroy()
        {
            UnbindModuleEvents();
        }

        public void Restore(IReadOnlyList<string> completed)
        {
            EnsureModules();
            discPuzzle.Restore(completed);
            leafPickup.Restore(discPuzzle.IsSolved);
            wristVerifier.ResetVerificationState();
        }

        public void EnablePuzzle()
        {
            EnsureModules();
            discPuzzle.EnablePuzzle();
        }

        public void EnableReward()
        {
            EnsureModules();
            leafPickup.EnableReward();
        }

        public void EnableInsertion()
        {
            EnsureModules();
            leafPickup.EnableInsertion();
        }

        public bool IsEarnedLeaf(GameObject item)
        {
            EnsureModules();
            return leafPickup.IsEarnedLeaf(item);
        }

        public void Seat(GameObject item)
        {
            EnsureModules();
            leafPickup.Seat(item);
        }

        public void CollectPickups(HandPickupQuery query)
        {
            if (!isActiveAndEnabled) return;
            EnsureModules();
            leafPickup.CollectPickups(query);
        }

        public bool TryPickup(Transform target, bool left, PlayerHandObservation hand)
        {
            if (!isActiveAndEnabled) return false;
            EnsureModules();
            return leafPickup.TryPickup(target, left, hand);
        }

        void LateUpdate()
        {
            EnsureModules();
            discPuzzle.TickPuzzle(Time.deltaTime);
            leafPickup.TickLeaf(Time.deltaTime);
            wristVerifier.TickVerification();
        }

        void EnsureModules()
        {
            bool createdDisc = false, createdLeaf = false, createdVerifier = false;
            if (!discPuzzle)
                discPuzzle = FindOrCreateModule<ConcentricDiscPuzzleInteractable>("__Module_ConcentricDiscs", out createdDisc);
            if (!leafPickup)
                leafPickup = FindOrCreateModule<CopperLeafPickupInteractable>("__Module_CopperLeaf", out createdLeaf);
            if (!wristVerifier)
                wristVerifier = FindOrCreateModule<WristVerifierTrigger>("__Module_WristVerifier", out createdVerifier);

            SyncModuleBindings();
            if (createdDisc && discPuzzle) discPuzzle.gameObject.SetActive(true);
            if (createdLeaf && leafPickup) leafPickup.gameObject.SetActive(true);
            if (createdVerifier && wristVerifier) wristVerifier.gameObject.SetActive(true);
            BindModuleEvents();
        }

        T FindOrCreateModule<T>(string childName, out bool created) where T : Component
        {
            T existing = GetComponentInChildren<T>(true);
            if (existing)
            {
                created = false;
                return existing;
            }

            var helper = new GameObject(childName);
            helper.SetActive(false);
            helper.transform.SetParent(transform, false);
            created = true;
            return helper.AddComponent<T>();
        }

        void SyncModuleBindings()
        {
            discPuzzle.managedByCoordinator = true;
            discPuzzle.requireManualEnable = true;
            discPuzzle.rpg = rpg;
            discPuzzle.outerDisc = outerDisc;
            discPuzzle.innerDisc = innerDisc;
            discPuzzle.outerHandle = outerHandle;
            discPuzzle.innerHandle = innerHandle;
            discPuzzle.solvedStage = solvedStage;
            if (!discPuzzle.solvedFlowNode) discPuzzle.solvedFlowNode = solvedFlowNode;
            if (!discPuzzle.audioProfile) discPuzzle.audioProfile = audioProfile;
            discPuzzle.grabRadius = grabRadius;
            discPuzzle.pinchClose = pinchClose;
            discPuzzle.pinchOpen = pinchOpen;
            discPuzzle.tolerance = tolerance;
            discPuzzle.outerStartDegrees = outerStartDegrees;
            discPuzzle.innerStartDegrees = innerStartDegrees;
            discPuzzle.settleSeconds = settleSeconds;
            discPuzzle.snapCaptureDegrees = snapCaptureDegrees;
            discPuzzle.nearSlotDamping = nearSlotDamping;
            discPuzzle.turnJitterDeadzone = turnJitterDeadzone;
            discPuzzle.releaseFreezePinch = releaseFreezePinch;
            discPuzzle.publishInteractionFeedback = false;

            leafPickup.managedByCoordinator = true;
            leafPickup.requireManualEnable = true;
            leafPickup.autoCommitInventoryAndSeat = false;
            leafPickup.rpg = rpg;
            leafPickup.prizeRest = prizeRest;
            leafPickup.slotEntry = slotEntry;
            leafPickup.leaf = leaf;
            leafPickup.leafId = leafId;
            leafPickup.heldSizeMultiplier = heldSizeMultiplier;
            leafPickup.slot = slot;
            leafPickup.inventory = inventory;
            if (!leafPickup.collectedFlowNode) leafPickup.collectedFlowNode = collectedFlowNode;
            if (!leafPickup.seatedFlowNode) leafPickup.seatedFlowNode = seatedFlowNode;
            if (!leafPickup.audioProfile) leafPickup.audioProfile = audioProfile;
            leafPickup.grabRadius = grabRadius;
            leafPickup.slotRadius = slotRadius;
            leafPickup.pinchClose = pinchClose;
            leafPickup.pinchOpen = pinchOpen;
            leafPickup.leafGuideLocal = leafGuideLocal;
            leafPickup.leafReleaseDistance = leafReleaseDistance;
            leafPickup.slotReleaseGrace = slotReleaseGrace;
            leafPickup.releaseFingerTravel = releaseFingerTravel;
            leafPickup.leafTrackingGrace = leafTrackingGrace;
            leafPickup.turnTrackingGrace = turnTrackingGrace;

            wristVerifier.managedByCoordinator = true;
            wristVerifier.rpg = rpg;
            wristVerifier.wristSlot = slot;
            wristVerifier.verifierAnchor = verifier;
            wristVerifier.verifyRadius = verifyRadius;
            wristVerifier.requireSlotActive = true;
            wristVerifier.requiredSeatedLeaf = leafPickup;
            wristVerifier.retriggerOnReenter = true;
            if (!wristVerifier.verifiedFlowNode) wristVerifier.verifiedFlowNode = verifiedFlowNode;
            if (!wristVerifier.audioProfile) wristVerifier.audioProfile = audioProfile;
        }

        void BindModuleEvents()
        {
            if (modulesBound) return;
            modulesBound = true;

            onDiscSolvedHandler = () =>
            {
                if (lid) lid.SetActive(false);
                Solved?.Invoke();
            };
            onDiscRestoredHandler = solved =>
            {
                if (lid) lid.SetActive(!solved);
            };
            onLeafCollectedHandler = () => Collected?.Invoke();
            onLeafSeatedHandler = item => Seated?.Invoke(item);
            onWristVerifiedHandler = () => Verified?.Invoke();

            discPuzzle.Solved += onDiscSolvedHandler;
            discPuzzle.StateRestored += onDiscRestoredHandler;
            leafPickup.Collected += onLeafCollectedHandler;
            leafPickup.Seated += onLeafSeatedHandler;
            wristVerifier.Verified += onWristVerifiedHandler;
        }

        void UnbindModuleEvents()
        {
            if (!modulesBound) return;
            modulesBound = false;

            if (discPuzzle)
            {
                discPuzzle.Solved -= onDiscSolvedHandler;
                discPuzzle.StateRestored -= onDiscRestoredHandler;
            }
            if (leafPickup)
            {
                leafPickup.Collected -= onLeafCollectedHandler;
                leafPickup.Seated -= onLeafSeatedHandler;
            }
            if (wristVerifier)
                wristVerifier.Verified -= onWristVerifiedHandler;
        }

        void SetModulesEnabled(bool state)
        {
            if (discPuzzle) discPuzzle.enabled = state;
            if (leafPickup) leafPickup.enabled = state;
            if (wristVerifier) wristVerifier.enabled = state;
        }
    }
}
