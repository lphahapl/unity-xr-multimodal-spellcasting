using System;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Events;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>世界交互对象基类：继承 ChapterFlowObject 统一门控校验与流程通知骨架，并扩展手部拾取与音频反馈。</summary>
    public abstract class InteractableBase : ChapterFlowObject, IInteractable, IHandPickupSource
    {
        [Header("一、交互基础配置")]
        [InspectorName("交互目标锚点")] public Transform interactionAnchor;
        [InspectorName("近距交互半径（米）"), Min(0.01f)] public float nearReach = 0.14f;
        [InspectorName("注册到手部拾取系统")] public bool registerWithHandPickup = true;
        [InspectorName("默认悬停提示")] public string hoverPrompt = "交互";
        [InspectorName("交互成功提示")] public string successFeedback = "交互完成";
        [InspectorName("交互失败提示")] public string failureFeedback = "当前无法完成交互";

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
        protected override string FlowTriggerVerb => InteractionVerb;
        protected virtual string DefaultSuccessMessage => successFeedback;
        protected virtual string DefaultFailureMessage => failureFeedback;

        protected override LinearRpgController ResolveFlowPlayer(LinearRpgController explicitPlayer = null) =>
            base.ResolveFlowPlayer(explicitPlayer ? explicitPlayer : lastQueryPlayer);

        protected LinearRpgController ResolvePlayer(in InteractionContext context) =>
            ResolveFlowPlayer(context.Player);

        protected LinearRpgController ResolvePlayer(LinearRpgController explicitPlayer) =>
            ResolveFlowPlayer(explicitPlayer);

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

        /// <summary>非虚交互模板入口：通过基类 ChapterFlowObject 统一门控校验、执行、流程写入与事件通知。</summary>
        public bool OnInteract(in InteractionContext context)
        {
            if (!CanInteract(context, out string blockReason))
            {
                OnInteractionFeedback(context, false, blockReason);
                return false;
            }

            var player = ResolvePlayer(context);
            if (TryInteract(context))
            {
                CommitFlowNotification(player, completionFlowNode, InteractionVerb, publishEvenWithoutNode: true);
                OnInteractionFeedback(context, true, DefaultSuccessMessage);
                return true;
            }

            OnInteractionFeedback(context, false, DefaultFailureMessage);
            return false;
        }

        public virtual bool CanInteract(in InteractionContext context, out string reason)
        {
            if (IsBusy)
            {
                reason = "交互正在进行中";
                return false;
            }
            if (!CanTriggerFlow(context.Player, out reason))
                return false;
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
