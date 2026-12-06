using System;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Events;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>世界交互对象基类：以非虚模板方法 OnInteract 统一门控校验、执行、流程写入与反馈。</summary>
    public abstract class InteractableBase : MonoBehaviour, IInteractable, IHandPickupSource
    {
        [Header("一、交互基础配置")]
        [InspectorName("交互目标锚点")] public Transform interactionAnchor;
        [InspectorName("近距交互半径（米）"), Min(0.01f)] public float nearReach = 0.14f;
        [InspectorName("注册到手部拾取系统")] public bool registerWithHandPickup = true;
        [InspectorName("默认悬停提示")] public string hoverPrompt = "交互";
        [InspectorName("交互成功提示")] public string successFeedback = "交互完成";
        [InspectorName("交互失败提示")] public string failureFeedback = "当前无法完成交互";

        [Header("二、流程门控与完成记录")]
        [InspectorName("关联玩家控制器（可选）")] public LinearRpgController defaultPlayer;
        [InspectorName("触发前置与阻断条件")] public FlowCondition flowCondition = new();
        [InspectorName("成功后记录流程节点（可选）")] public FlowNodeSO completionFlowNode;

        [Header("三、交互音效（由被交互物体 SO 负责）")]
        [InspectorName("交互音效配置（可选）")] public InteractableAudioProfile audioProfile;
        [InspectorName("交互反馈声源（可选）")] public AudioSource feedbackAudioSource;

        LinearRpgController lastQueryPlayer;
        readonly InteractionAudioCuePlayer audioCuePlayer = new();

        public string LastFeedbackMessage { get; private set; }
        public bool LastFeedbackSucceeded { get; private set; }
        public int AudioPlayCount => audioCuePlayer.PlayCount;
        public AudioClip LastPlayedClip => audioCuePlayer.LastPlayedClip;
        public event Action<bool, string> FeedbackPresented;

        protected Transform InteractionAnchor => interactionAnchor ? interactionAnchor : transform;
        protected virtual bool IsBusy => false;
        protected virtual string InteractionVerb => WorldTriggerVerbs.Interacted;
        protected virtual string DefaultSuccessMessage => successFeedback;
        protected virtual string DefaultFailureMessage => failureFeedback;

        protected LinearRpgController ResolvePlayer(in InteractionContext context) =>
            context.Player ? context.Player : defaultPlayer ? defaultPlayer : lastQueryPlayer;

        protected LinearRpgController ResolvePlayer(LinearRpgController explicitPlayer) =>
            explicitPlayer ? explicitPlayer : defaultPlayer ? defaultPlayer : lastQueryPlayer;

        protected virtual void OnEnable()
        {
            if (registerWithHandPickup)
                HandPickupQuery.Register(this);
        }

        protected virtual void OnDisable()
        {
            HandPickupQuery.Unregister(this);
        }

        protected virtual void OnDestroy() => audioCuePlayer.Dispose();

        /// <summary>非虚交互模板入口：依次校验 CanInteract、执行 TryInteract、记录流程节点并派发统一反馈。</summary>
        public bool OnInteract(in InteractionContext context)
        {
            if (!CanInteract(context, out string blockReason))
            {
                OnInteractionFeedback(context, false, blockReason);
                return false;
            }

            if (TryInteract(context))
            {
                var player = ResolvePlayer(context);
                if (completionFlowNode && player)
                    player.MarkFlowCompleted(completionFlowNode);
                WorldTriggerEvents.Publish(this, InteractionVerb, completionFlowNode ? completionFlowNode.EffectiveId : null);
                OnInteractionFeedback(context, true, DefaultSuccessMessage);
                return true;
            }

            OnInteractionFeedback(context, false, DefaultFailureMessage);
            return false;
        }

        public virtual bool CanInteract(in InteractionContext context, out string reason)
        {
            if (!isActiveAndEnabled)
            {
                reason = "交互对象当前未启用";
                return false;
            }
            if (IsBusy)
            {
                reason = "交互正在进行中";
                return false;
            }
            if (flowCondition != null && flowCondition.HasRules)
            {
                var player = ResolvePlayer(context);
                if (!flowCondition.IsSatisfied(player, out reason))
                    return false;
            }
            return CanInteractCore(context, out reason);
        }

        protected virtual bool CanInteractCore(in InteractionContext context, out string reason)
        {
            reason = null;
            return true;
        }

        public abstract bool TryInteract(in InteractionContext context);

        public virtual string GetHoverPrompt(in InteractionContext context) =>
            string.IsNullOrWhiteSpace(hoverPrompt) ? name : hoverPrompt;

        protected virtual void OnInteractionFeedback(in InteractionContext context, bool succeeded, string message)
        {
            LastFeedbackSucceeded = succeeded;
            LastFeedbackMessage = message;
            bool audioHandled = PlayInteractionAudio(context, succeeded);
            var player = ResolvePlayer(context);
            if (player)
                player.PublishInteractionFeedback(succeeded, message, audioHandled);
            FeedbackPresented?.Invoke(succeeded, message);
        }

        protected AudioSource EnsureFeedbackAudioSource() =>
            audioCuePlayer.EnsureSource(feedbackAudioSource, InteractionAnchor);

        protected bool PlayClipFromProfile(InteractableAudioProfile profile, bool succeeded, AudioSource overrideSource = null) =>
            audioCuePlayer.PlayFromProfile(profile, succeeded, overrideSource ? overrideSource : feedbackAudioSource, InteractionAnchor);

        protected bool PlayLegacyClip(AudioClip clip, float volume = 0.8f, AudioSource overrideSource = null) =>
            audioCuePlayer.PlayClip(clip, volume, overrideSource ? overrideSource : feedbackAudioSource, InteractionAnchor);

        protected virtual bool PlayInteractionAudio(in InteractionContext context, bool succeeded) =>
            audioProfile && PlayClipFromProfile(audioProfile, succeeded);

        public virtual void CollectPickups(HandPickupQuery query)
        {
            if (!registerWithHandPickup || query == null) return;
            lastQueryPlayer = query.Player;
            if (defaultPlayer && query.Player != defaultPlayer) return;
            var anchor = InteractionAnchor;
            var probeContext = InteractionContext.FromHand(ResolvePlayer(query.Player), query.Left, default, anchor.position);
            if (!CanInteract(probeContext, out _)) return;
            query.Offer(this, anchor, anchor.position, nearReach, colliderRoot: transform);
        }

        public virtual bool TryPickup(Transform target, bool left, PlayerHandObservation hand)
        {
            if (!registerWithHandPickup || !target) return false;
            var anchor = InteractionAnchor;
            if (target != anchor && target != transform) return false;
            if (hand.pinchValid && !hand.PinchDown(.040f)) return false;
            var player = ResolvePlayer(lastQueryPlayer);
            if (player && !player.CanAct) return false;
            var context = InteractionContext.FromHand(player, left, hand, anchor.position);
            return OnInteract(context);
        }
    }
}
