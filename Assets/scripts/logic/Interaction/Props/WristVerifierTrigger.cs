using System;
using NeuGameMRTools.Runtime.Components;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Events;
using UnityEngine;
using UnityEngine.Events;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 独立腕匣近距校验台触发器：将空间距离判定收敛到边沿事件（Verified / WorldTriggerEvents），
    /// 让上层流程通过订阅响应，彻底消除业务 Update 轮询。
    /// </summary>
    public class WristVerifierTrigger : MonoBehaviour
    {
        [Header("一、腕匣与校验点配置")]
        [InspectorName("RPG 总控")] public LinearRpgController rpg;
        [InspectorName("左腕吸附槽")] public SnapZone wristSlot;
        [InspectorName("校验座参照点（留空取自身）")] public Transform verifierAnchor;
        [Min(.01f), InspectorName("校验感应半径（米）")] public float verifyRadius = .20f;
        [InspectorName("要求吸附槽当前处于激活态")] public bool requireSlotActive = true;

        [Header("二、前置门控与流程节点")]
        [InspectorName("关联已入匣铜叶模块（可选）")] public CopperLeafPickupInteractable requiredSeatedLeaf;
        [InspectorName("前置流程条件（可选）")] public FlowCondition prerequisiteCondition = new();
        [InspectorName("校验通过后标记流程节点（可选）")] public FlowNodeSO verifiedFlowNode;
        [InspectorName("离开区域后允许再次触发事件")] public bool retriggerOnReenter;
        [InspectorName("由外部协调器手动驱动")] public bool managedByCoordinator;

        [Header("三、音效与事件出口")]
        [InspectorName("校验音效配置（可选）")] public InteractableAudioProfile audioProfile;
        [InspectorName("反馈声源（可选）")] public AudioSource feedbackAudioSource;
        public UnityEvent onVerified = new();

        public event Action Verified;
        public event Action<bool> VerificationStateChanged;

        readonly InteractionAudioCuePlayer audioCuePlayer = new();
        Func<bool> extraPrerequisite;
        LinearRpgController subscribedRpg;
        bool wasVerified;

        public bool HasVerified { get; private set; }
        public int AudioPlayCount => audioCuePlayer.PlayCount;
        public AudioClip LastPlayedClip => audioCuePlayer.LastPlayedClip;

        Transform Anchor => verifierAnchor ? verifierAnchor : transform;

        public bool IsVerifiedNow
        {
            get
            {
                if (!isActiveAndEnabled || !wristSlot || !Anchor) return false;
                if (requireSlotActive && !wristSlot.gameObject.activeInHierarchy) return false;
                if (requiredSeatedLeaf && !requiredSeatedLeaf.IsSeated) return false;
                if (extraPrerequisite != null && !extraPrerequisite()) return false;
                if (prerequisiteCondition != null && prerequisiteCondition.HasRules &&
                    !prerequisiteCondition.IsSatisfied(rpg, out _))
                    return false;

                return Vector3.Distance(wristSlot.transform.position, Anchor.position) <= verifyRadius;
            }
        }

        public void SetExtraPrerequisite(Func<bool> predicate) => extraPrerequisite = predicate;

        public void ResetVerificationState()
        {
            wasVerified = false;
            HasVerified = rpg && verifiedFlowNode && rpg.IsFlowDone(verifiedFlowNode);
        }

        protected virtual void OnEnable()
        {
            if (!managedByCoordinator)
            {
                SubscribeRpgEvents();
                ResetVerificationState();
            }
        }

        protected virtual void Start()
        {
            if (!managedByCoordinator)
            {
                SubscribeRpgEvents();
                ResetVerificationState();
            }
        }

        protected virtual void OnDisable()
        {
            UnsubscribeRpgEvents();
            wasVerified = false;
        }

        protected virtual void OnDestroy()
        {
            UnsubscribeRpgEvents();
            audioCuePlayer.Dispose();
        }

        protected virtual void LateUpdate()
        {
            if (!managedByCoordinator)
                TickVerification();
        }

        /// <summary>检测边沿状态变化，并在首次/重入校验通过时派发事件。</summary>
        public bool TickVerification()
        {
            bool verifiedNow = IsVerifiedNow;
            if (verifiedNow == wasVerified) return false;

            wasVerified = verifiedNow;
            if (!verifiedNow)
            {
                if (retriggerOnReenter) HasVerified = false;
                VerificationStateChanged?.Invoke(false);
                return false;
            }

            if (!HasVerified || retriggerOnReenter)
            {
                HasVerified = true;
                if (verifiedFlowNode && rpg)
                    rpg.MarkFlowCompleted(verifiedFlowNode);

                if (audioProfile)
                    audioCuePlayer.PlayFromProfile(audioProfile, true, feedbackAudioSource, Anchor);

                Verified?.Invoke();
                onVerified?.Invoke();
                WorldTriggerEvents.Publish(this, WorldTriggerVerbs.Verified,
                    verifiedFlowNode ? verifiedFlowNode.EffectiveId : null);
            }

            VerificationStateChanged?.Invoke(true);
            return true;
        }

        void SubscribeRpgEvents()
        {
            if (subscribedRpg == rpg) return;
            UnsubscribeRpgEvents();
            if (!rpg) return;
            subscribedRpg = rpg;
            subscribedRpg.CheckpointRestored += ResetVerificationState;
        }

        void UnsubscribeRpgEvents()
        {
            if (!subscribedRpg) return;
            subscribedRpg.CheckpointRestored -= ResetVerificationState;
            subscribedRpg = null;
        }
    }
}
