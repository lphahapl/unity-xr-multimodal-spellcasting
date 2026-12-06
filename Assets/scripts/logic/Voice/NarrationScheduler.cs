using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>旁白调度提交结果。</summary>
    public enum NarrationScheduleResult
    {
        Started = 0,
        Queued = 1,
        Dropped = 2
    }

    /// <summary>一次旁白播放请求及其生命周期回调。</summary>
    public sealed class NarrationRequest
    {
        public string RequestId;
        public List<NarrationLine> Lines;
        public NarrationPriority Priority = NarrationPriority.Side;
        public NarrationConflictPolicy Policy = NarrationConflictPolicy.Queue;
        public float QueueTimeoutSeconds = 20f;
        public FlowNodeSO CompletedFlowNode;
        public Action OnStarted;
        public Action OnFinished;
        public Action OnDropped;
    }

    /// <summary>旁白进度顺位规则：阻止低顺位（过时区域/阶段）旁白在高顺位旁白之后倒放。</summary>
    [Serializable]
    public sealed class NarrationProgressionOrderEntry
    {
        [InspectorName("台本或段落标识（支持完整 ID 或 :段落名）")]
        public string requestOrSectionId;
        [InspectorName("顺位层级")]
        public int tier;
        [InspectorName("到达时推进进度水位")]
        public bool advancesWatermark = true;
    }

    /// <summary>
    /// 旁白并发调度器：协调主线、支线与提示通道的抢占、排队超时与字幕刷新。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NarrationScheduler : MonoBehaviour
    {
        struct QueuedEntry
        {
            public NarrationRequest Request;
            public double ExpiresAt;
            public long EnqueueOrder;
        }

        [Header("一、引用与字幕")]
        [InspectorName("RPG 总控")]
        public LinearRpgController rpg;
        [InspectorName("旁白播放器")]
        public NarrationController controller;
        [InspectorName("字幕文本")]
        public Text subtitleLabel;
        [Min(0), InspectorName("最大排队数量")]
        public int maxQueueSize = 4;

        [Header("二、顺位门控（可选）")]
        [InspectorName("章节顺位规则")]
        public List<NarrationProgressionOrderEntry> progressionOrder = new();

        readonly List<QueuedEntry> queue = new();
        NarrationController subscribedController;
        LinearRpgController subscribedRpg;
        OpeningSubtitlePresenter subtitlePresenter;
        NarrationRequest activeRequest;
        bool activeStartedNotified;
        long nextEnqueueOrder;
        int highestProgressionTier = int.MinValue;

        public bool IsActive => activeRequest != null || (controller != null && controller.IsPlaying);
        public NarrationPriority? ActivePriority => ExternalMainSpeaking
            ? NarrationPriority.Main
            : activeRequest != null
                ? activeRequest.Priority
                : (controller != null && controller.IsPlaying ? NarrationPriority.Main : (NarrationPriority?)null);
        public int QueuedCount => queue.Count;
        public int HighestProgressionTier => highestProgressionTier;
        public bool ExternalMainSpeaking => rpg && rpg.chapter && rpg.chapter.Speaking;

        void Awake() => EnsureController();

        void OnEnable()
        {
            EnsureController();
            BindRpg();
        }

        void OnDisable()
        {
            UnbindRpg();
            StopAll();
        }

        void OnDestroy()
        {
            UnbindRpg();
            UnsubscribeController();
        }

        void Update() => Tick();

        /// <summary>重置顺位水位（用于读档或重新开局）。</summary>
        public void ResetProgressionWatermark() => highestProgressionTier = int.MinValue;

        /// <summary>检查指定段落或请求 ID 当前是否正在播报或排队中。</summary>
        public bool IsSectionActiveOrQueued(string sectionOrRequestId)
        {
            if (string.IsNullOrWhiteSpace(sectionOrRequestId)) return false;
            if (activeRequest != null && MatchesRequestId(activeRequest.RequestId, sectionOrRequestId))
                return true;
            for (int i = 0; i < queue.Count; i++)
            {
                if (MatchesRequestId(queue[i].Request?.RequestId, sectionOrRequestId))
                    return true;
            }
            return false;
        }

        /// <summary>提交旁白请求，按顺位门控、优先级和冲突策略决定立即播报、排队或丢弃。</summary>
        public NarrationScheduleResult Submit(NarrationRequest request, double now = -1)
        {
            if (request == null) return NarrationScheduleResult.Dropped;
            if (!isActiveAndEnabled || request.Lines == null || request.Lines.Count == 0)
            {
                request.OnDropped?.Invoke();
                return NarrationScheduleResult.Dropped;
            }

            EnsureController();
            BindRpg();
            ReconcileActiveState();

            bool hasTier = TryGetProgressionRule(request.RequestId, out int reqTier, out bool advancesWatermark);
            if (hasTier)
            {
                if (reqTier < highestProgressionTier)
                {
                    request.OnDropped?.Invoke();
                    return NarrationScheduleResult.Dropped;
                }
                if (advancesWatermark && reqTier > highestProgressionTier)
                {
                    highestProgressionTier = reqTier;
                    DropQueuedBelowTier(reqTier);
                }
            }

            double currentTime = ResolveTime(now);
            bool externalBusy = ExternalMainSpeaking;
            bool internalBusy = activeRequest != null || (controller != null && controller.IsPlaying);
            bool isBusy = externalBusy || internalBusy;

            if (!isBusy)
                return StartRequest(request);

            NarrationPriority busyPriority = externalBusy
                ? NarrationPriority.Main
                : (activeRequest != null ? activeRequest.Priority : NarrationPriority.Main);

            bool activeFromLowerTierSide = hasTier && !externalBusy && activeRequest != null &&
                activeRequest.Priority < request.Priority &&
                TryGetProgressionRule(activeRequest.RequestId, out int activeTier, out _) &&
                activeTier < reqTier;

            if ((request.Policy == NarrationConflictPolicy.Preempt &&
                 request.Priority >= busyPriority &&
                 !externalBusy) ||
                activeFromLowerTierSide)
            {
                InterruptActive();
                return StartRequest(request);
            }

            if (request.Policy == NarrationConflictPolicy.Queue)
                return EnqueueRequest(request, currentTime);

            request.OnDropped?.Invoke();
            return NarrationScheduleResult.Dropped;
        }

        /// <summary>从台本资产构建并提交旁白请求。</summary>
        public NarrationScheduleResult PlayScript(
            NarrationScriptSO script,
            string sectionId = null,
            NarrationPriority? priorityOverride = null,
            NarrationConflictPolicy? policyOverride = null,
            FlowNodeSO completedFlow = null)
        {
            if (!script) return NarrationScheduleResult.Dropped;
            var section = script.FindSection(sectionId);
            if (section == null) return NarrationScheduleResult.Dropped;

            var lines = script.BuildLines(sectionId);
            if (lines.Count == 0) return NarrationScheduleResult.Dropped;

            var request = new NarrationRequest
            {
                RequestId = string.IsNullOrEmpty(section.sectionId)
                    ? script.scriptId
                    : $"{script.scriptId}:{section.sectionId}",
                Lines = lines,
                Priority = priorityOverride ?? section.defaultPriority,
                Policy = policyOverride ?? section.defaultConflictPolicy,
                CompletedFlowNode = completedFlow
            };
            return Submit(request);
        }

        /// <summary>停止指定优先级通道的当前播报与排队请求。</summary>
        public void StopChannel(NarrationPriority priority)
        {
            EnsureController();
            var dropped = new List<NarrationRequest>();
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (queue[i].Request.Priority == priority)
                {
                    dropped.Add(queue[i].Request);
                    queue.RemoveAt(i);
                }
            }

            if (activeRequest != null && activeRequest.Priority == priority)
                InterruptActive();

            for (int i = dropped.Count - 1; i >= 0; i--)
                dropped[i].OnDropped?.Invoke();
        }

        /// <summary>停止当前播报并清空所有排队请求。</summary>
        public void StopAll()
        {
            var dropped = new List<NarrationRequest>(queue.Count);
            for (int i = 0; i < queue.Count; i++)
                dropped.Add(queue[i].Request);
            queue.Clear();

            InterruptActive();

            for (int i = 0; i < dropped.Count; i++)
                dropped[i].OnDropped?.Invoke();
        }

        /// <summary>推进字幕、过期清理及空闲时按高优先进先出补播。</summary>
        public void Tick(double now = -1)
        {
            EnsureController();
            double currentTime = ResolveTime(now);

            bool paused = (rpg != null && !rpg.CanAct) || Time.timeScale <= 0f;
            subtitlePresenter?.Tick(paused);

            ReconcileActiveState();
            ExpireTimedOutEntries(currentTime);

            if (!isActiveAndEnabled) return;
            if (activeRequest == null && !ExternalMainSpeaking && (controller == null || !controller.IsPlaying))
                StartNextQueued();
        }

        void EnsureController()
        {
            if (!controller)
            {
                var child = new GameObject("旁白播放器", typeof(NarrationController));
                child.transform.SetParent(transform, false);
                controller = child.GetComponent<NarrationController>();
                var source = controller.VoiceSource;
                if (source)
                {
                    source.playOnAwake = false;
                    source.spatialBlend = 0f;
                }
            }

            if (subscribedController != controller)
            {
                UnsubscribeController();
                subscribedController = controller;
                subscribedController.StepStarted += OnStepStarted;
                subscribedController.StepEnded += OnStepEnded;
                subscribedController.onDialogueCompleted.AddListener(OnDialogueCompleted);
            }
        }

        void UnsubscribeController()
        {
            if (!subscribedController) return;
            subscribedController.StepStarted -= OnStepStarted;
            subscribedController.StepEnded -= OnStepEnded;
            subscribedController.onDialogueCompleted.RemoveListener(OnDialogueCompleted);
            subscribedController = null;
        }

        void EnsureSubtitlePresenter()
        {
            if (subtitlePresenter != null || !subtitleLabel) return;
            Transform head = rpg && rpg.locomotion ? rpg.locomotion.head : null;
            subtitlePresenter = new OpeningSubtitlePresenter(subtitleLabel, head);
        }

        void ReconcileActiveState()
        {
            if (activeRequest == null) return;
            if (!controller || !controller.IsPlaying)
            {
                activeRequest = null;
                activeStartedNotified = false;
                subtitlePresenter?.Clear();
                return;
            }

            if (ExternalMainSpeaking && activeRequest.Priority < NarrationPriority.Main)
                InterruptActive();
        }

        void InterruptActive()
        {
            activeRequest = null;
            activeStartedNotified = false;
            if (controller) controller.StopDialogue();
            subtitlePresenter?.Clear();
        }

        NarrationScheduleResult StartRequest(NarrationRequest request)
        {
            EnsureController();
            if (!controller || !controller.isActiveAndEnabled)
            {
                request.OnDropped?.Invoke();
                return NarrationScheduleResult.Dropped;
            }

            if (controller.lines == null) controller.lines = new List<NarrationLine>();
            else controller.lines.Clear();

            for (int i = 0; i < request.Lines.Count; i++)
            {
                if (request.Lines[i] != null)
                    controller.lines.Add(request.Lines[i]);
            }

            if (controller.lines.Count == 0)
            {
                request.OnDropped?.Invoke();
                return NarrationScheduleResult.Dropped;
            }

            activeRequest = request;
            activeStartedNotified = false;
            controller.StartDialogue();

            if (ReferenceEquals(activeRequest, request) && !controller.IsPlaying)
            {
                activeRequest = null;
                activeStartedNotified = false;
                subtitlePresenter?.Clear();
                request.OnDropped?.Invoke();
                return NarrationScheduleResult.Dropped;
            }

            if (ReferenceEquals(activeRequest, request) && !activeStartedNotified)
            {
                activeStartedNotified = true;
                request.OnStarted?.Invoke();
            }
            return NarrationScheduleResult.Started;
        }

        NarrationScheduleResult EnqueueRequest(NarrationRequest request, double currentTime)
        {
            int limit = Mathf.Max(0, maxQueueSize);
            if (limit == 0)
            {
                request.OnDropped?.Invoke();
                return NarrationScheduleResult.Dropped;
            }

            if (queue.Count >= limit)
            {
                int evictIndex = FindEvictionIndex();
                if (evictIndex < 0 || request.Priority < queue[evictIndex].Request.Priority)
                {
                    request.OnDropped?.Invoke();
                    return NarrationScheduleResult.Dropped;
                }

                var evicted = queue[evictIndex].Request;
                queue.RemoveAt(evictIndex);
                evicted.OnDropped?.Invoke();
            }

            double expiresAt = currentTime + Mathf.Max(0f, request.QueueTimeoutSeconds);
            queue.Add(new QueuedEntry
            {
                Request = request,
                ExpiresAt = expiresAt,
                EnqueueOrder = ++nextEnqueueOrder
            });
            return NarrationScheduleResult.Queued;
        }

        int FindEvictionIndex()
        {
            int worst = -1;
            for (int i = 0; i < queue.Count; i++)
            {
                if (worst < 0 ||
                    queue[i].Request.Priority < queue[worst].Request.Priority ||
                    (queue[i].Request.Priority == queue[worst].Request.Priority &&
                     queue[i].EnqueueOrder < queue[worst].EnqueueOrder))
                {
                    worst = i;
                }
            }
            return worst;
        }

        void ExpireTimedOutEntries(double currentTime)
        {
            if (queue.Count == 0) return;
            List<NarrationRequest> expired = null;
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (currentTime >= queue[i].ExpiresAt)
                {
                    expired ??= new List<NarrationRequest>();
                    expired.Add(queue[i].Request);
                    queue.RemoveAt(i);
                }
            }
            if (expired == null) return;
            for (int i = expired.Count - 1; i >= 0; i--)
                expired[i].OnDropped?.Invoke();
        }

        /// <summary>取消指定段落或请求 ID 的排队请求（可选同时打断同标识正在播报的请求）。</summary>
        public void CancelRequests(string sectionOrRequestId, bool interruptIfActive = false)
        {
            if (string.IsNullOrWhiteSpace(sectionOrRequestId)) return;
            var dropped = new List<NarrationRequest>();
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (MatchesRequestId(queue[i].Request?.RequestId, sectionOrRequestId))
                {
                    dropped.Add(queue[i].Request);
                    queue.RemoveAt(i);
                }
            }

            if (interruptIfActive && activeRequest != null &&
                MatchesRequestId(activeRequest.RequestId, sectionOrRequestId))
            {
                InterruptActive();
            }

            for (int i = dropped.Count - 1; i >= 0; i--)
                dropped[i].OnDropped?.Invoke();
        }

        void StartNextQueued()
        {
            while (queue.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < queue.Count; i++)
                {
                    if (queue[i].Request.Priority > queue[best].Request.Priority ||
                        (queue[i].Request.Priority == queue[best].Request.Priority &&
                         queue[i].EnqueueOrder < queue[best].EnqueueOrder))
                    {
                        best = i;
                    }
                }

                var next = queue[best].Request;
                queue.RemoveAt(best);

                if (TryGetProgressionRule(next.RequestId, out int tier, out bool advances))
                {
                    if (tier < highestProgressionTier)
                    {
                        next.OnDropped?.Invoke();
                        continue;
                    }
                    if (advances && tier > highestProgressionTier)
                    {
                        highestProgressionTier = tier;
                        DropQueuedBelowTier(tier);
                    }
                }

                if (StartRequest(next) == NarrationScheduleResult.Started)
                    break;
            }
        }

        void BindRpg()
        {
            if (subscribedRpg == rpg) return;
            UnbindRpg();
            subscribedRpg = rpg;
            if (subscribedRpg)
                subscribedRpg.CheckpointRestored += ResetProgressionWatermark;
        }

        void UnbindRpg()
        {
            if (!subscribedRpg) return;
            subscribedRpg.CheckpointRestored -= ResetProgressionWatermark;
            subscribedRpg = null;
        }

        bool TryGetProgressionRule(string requestId, out int tier, out bool advancesWatermark)
        {
            tier = 0;
            advancesWatermark = false;
            if (progressionOrder == null || progressionOrder.Count == 0 || string.IsNullOrWhiteSpace(requestId))
                return false;

            for (int i = 0; i < progressionOrder.Count; i++)
            {
                var entry = progressionOrder[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.requestOrSectionId)) continue;
                if (MatchesRequestId(requestId, entry.requestOrSectionId))
                {
                    tier = entry.tier;
                    advancesWatermark = entry.advancesWatermark;
                    return true;
                }
            }
            return false;
        }

        void DropQueuedBelowTier(int minTier)
        {
            if (queue.Count == 0) return;
            List<NarrationRequest> dropped = null;
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                var req = queue[i].Request;
                if (req != null &&
                    TryGetProgressionRule(req.RequestId, out int queuedTier, out _) &&
                    queuedTier < minTier)
                {
                    dropped ??= new List<NarrationRequest>();
                    dropped.Add(req);
                    queue.RemoveAt(i);
                }
            }
            if (dropped == null) return;
            for (int i = dropped.Count - 1; i >= 0; i--)
                dropped[i].OnDropped?.Invoke();
        }

        static bool MatchesRequestId(string requestId, string sectionOrRequestId)
        {
            if (string.IsNullOrWhiteSpace(requestId) || string.IsNullOrWhiteSpace(sectionOrRequestId))
                return false;
            string key = sectionOrRequestId.Trim();
            if (string.Equals(requestId, key, StringComparison.Ordinal))
                return true;
            return requestId.Length > key.Length + 1 &&
                   requestId[requestId.Length - key.Length - 1] == ':' &&
                   requestId.EndsWith(key, StringComparison.Ordinal);
        }

        void OnStepStarted(NarrationController.Step step)
        {
            if (activeRequest != null && !activeStartedNotified)
            {
                activeStartedNotified = true;
                activeRequest.OnStarted?.Invoke();
            }

            EnsureSubtitlePresenter();
            subtitlePresenter?.Begin(controller ? controller.VoiceSource : null, step.Line.speaker, step.Line.text);
        }

        void OnStepEnded(NarrationController.Step step) => subtitlePresenter?.Clear();

        void OnDialogueCompleted()
        {
            subtitlePresenter?.Clear();
            var finished = activeRequest;
            activeRequest = null;
            activeStartedNotified = false;
            if (finished == null) return;

            if (finished.CompletedFlowNode && rpg)
                rpg.MarkFlowCompleted(finished.CompletedFlowNode);

            finished.OnFinished?.Invoke();
        }

        static double ResolveTime(double now) => now >= 0 ? now : Time.timeAsDouble;
    }
}
