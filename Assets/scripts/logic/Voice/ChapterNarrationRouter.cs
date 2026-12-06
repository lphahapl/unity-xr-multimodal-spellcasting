using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Events;
using UnityEngine;
using UnityObject = UnityEngine.Object;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>通用旁白触发规则：将任意场景触发源、流程节点或主线阶段映射到台本段落。</summary>
    [Serializable]
    public sealed class NarrationTriggerRule
    {
        [Header("一、触发过滤（物体引用 / 流程 / 阶段三选一或多选）")]
        [InspectorName("触发源物体或组件引用（可选）")]
        public UnityObject triggerSource;
        [InspectorName("触发动作标签过滤（留空匹配任意，如 Opened/Cleared/Entered）")]
        public string verbFilter;
        [InspectorName("触发流程节点（可选）")]
        public FlowNodeSO triggerFlow;
        [InspectorName("触发主线阶段（可选）")]
        public RpgStageDefinition triggerStage;

        [Header("二、前置门禁与防重")]
        [InspectorName("前置与阻断条件")]
        public FlowCondition condition = new();
        [InspectorName("仅播放一次")]
        public bool playOnce = true;
        [InspectorName("播后标记完成的流程节点（可选）")]
        public FlowNodeSO playedFlowNode;
        [InspectorName("触发冷却（秒）"), Min(0f)]
        public float cooldownSeconds = 1f;

        [Header("三、播放内容")]
        [InspectorName("台本覆盖（留空用默认台本）")]
        public NarrationScriptSO scriptOverride;
        [InspectorName("台本段落 ID")]
        public string sectionId;
        [InspectorName("覆盖优先级")]
        public bool overridePriority;
        [InspectorName("优先级")]
        public NarrationPriority priority = NarrationPriority.Side;
        [InspectorName("覆盖冲突策略")]
        public bool overrideConflictPolicy;
        [InspectorName("冲突策略")]
        public NarrationConflictPolicy conflictPolicy = NarrationConflictPolicy.DropIfBusy;
        [InspectorName("触发时取消的过时段落（可选）")]
        public string[] supersedesSectionIds;
    }

    /// <summary>
    /// 通用章节旁白路由器：通过通用事件与物体引用驱动旁白调度，不耦合具体章节机关类型。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChapterNarrationRouter : MonoBehaviour
    {
        [Header("一、核心引用")]
        [InspectorName("RPG 总控")]
        public LinearRpgController rpg;
        [InspectorName("旁白调度器")]
        public NarrationScheduler scheduler;
        [InspectorName("默认台本资产")]
        public NarrationScriptSO defaultScript;

        [Header("二、触发规则列表")]
        [InspectorName("旁白触发规则")]
        public List<NarrationTriggerRule> rules = new();

        readonly Dictionary<UnityObject, List<int>> sourceIndex = new();
        readonly Dictionary<string, List<int>> flowIndex = new(StringComparer.Ordinal);
        readonly Dictionary<string, List<int>> stageIndex = new(StringComparer.Ordinal);
        readonly HashSet<int> firedInSession = new();
        readonly Dictionary<int, double> nextAllowedTimes = new();
        readonly List<int> matchedScratch = new();
        readonly HashSet<int> deduplicateScratch = new();

        IDisposable worldTriggerSubscription;
        IDisposable stageEnteredSubscription;
        LinearRpgController subscribedRpg;

        public int FiredCount { get; private set; }

        void OnEnable()
        {
            RebuildIndex();
        }

        void OnDisable()
        {
            worldTriggerSubscription?.Dispose();
            worldTriggerSubscription = null;
            stageEnteredSubscription?.Dispose();
            stageEnteredSubscription = null;
            UnsubscribeRpg();
        }

        /// <summary>重建规则索引并同步事件订阅，供运行时或测试动态增删规则后调用。</summary>
        public void RebuildIndex()
        {
            sourceIndex.Clear();
            flowIndex.Clear();
            stageIndex.Clear();

            if (rules != null)
            {
                for (int i = 0; i < rules.Count; i++)
                {
                    var rule = rules[i];
                    if (rule == null) continue;

                    if (rule.triggerSource)
                        AddIndex(sourceIndex, rule.triggerSource, i);

                    string flowId = rule.triggerFlow ? rule.triggerFlow.EffectiveId : string.Empty;
                    if (!string.IsNullOrEmpty(flowId))
                        AddIndex(flowIndex, flowId, i);

                    string stageId = rule.triggerStage && !string.IsNullOrWhiteSpace(rule.triggerStage.stageId)
                        ? rule.triggerStage.stageId.Trim()
                        : string.Empty;
                    if (!string.IsNullOrEmpty(stageId))
                        AddIndex(stageIndex, stageId, i);
                }
            }

            if (isActiveAndEnabled)
                EnsureSubscriptions();
        }

        /// <summary>按序号评估并执行指定旁白规则。</summary>
        public bool TryExecuteRule(int ruleIndex, double now = -1)
        {
            if (!isActiveAndEnabled || rules == null || ruleIndex < 0 || ruleIndex >= rules.Count)
                return false;

            var rule = rules[ruleIndex];
            if (rule == null || !scheduler) return false;
            if (rule.playOnce && firedInSession.Contains(ruleIndex)) return false;
            if (rule.playedFlowNode && rpg && rpg.IsFlowDone(rule.playedFlowNode)) return false;

            double currentTime = now >= 0 ? now : Time.timeAsDouble;
            if (nextAllowedTimes.TryGetValue(ruleIndex, out double nextAllowed) && currentTime < nextAllowed)
                return false;

            if (rule.condition != null && rule.condition.HasRules && !rule.condition.IsSatisfied(rpg, out _))
                return false;

            var script = rule.scriptOverride ? rule.scriptOverride : defaultScript;
            if (!script) return false;

            if (rule.supersedesSectionIds != null)
            {
                for (int i = 0; i < rule.supersedesSectionIds.Length; i++)
                {
                    string oldId = rule.supersedesSectionIds[i];
                    if (!string.IsNullOrWhiteSpace(oldId))
                        scheduler.CancelRequests(oldId, interruptIfActive: true);
                }
            }

            var result = scheduler.PlayScript(
                script,
                rule.sectionId,
                rule.overridePriority ? rule.priority : (NarrationPriority?)null,
                rule.overrideConflictPolicy ? rule.conflictPolicy : (NarrationConflictPolicy?)null,
                rule.playedFlowNode);

            if (result == NarrationScheduleResult.Dropped)
                return false;

            if (rule.playOnce)
                firedInSession.Add(ruleIndex);
            nextAllowedTimes[ruleIndex] = currentTime + Mathf.Max(0f, rule.cooldownSeconds);
            FiredCount++;
            return true;
        }

        void EnsureSubscriptions()
        {
            worldTriggerSubscription ??= EventCenter.Subscribe(WorldTriggerEvents.Triggered, OnWorldTrigger, this);
            stageEnteredSubscription ??= EventCenter.Subscribe(PlayerEvents.StageEntered, OnStageEntered, this);

            if (subscribedRpg != rpg)
            {
                UnsubscribeRpg();
                subscribedRpg = rpg;
                if (subscribedRpg)
                {
                    subscribedRpg.FlowCompleted += OnFlowCompleted;
                    subscribedRpg.CheckpointRestored += ResetSessionState;
                }
            }
        }

        void UnsubscribeRpg()
        {
            if (!subscribedRpg) return;
            subscribedRpg.FlowCompleted -= OnFlowCompleted;
            subscribedRpg.CheckpointRestored -= ResetSessionState;
            subscribedRpg = null;
        }

        void ResetSessionState()
        {
            firedInSession.Clear();
            nextAllowedTimes.Clear();
        }

        void OnWorldTrigger(WorldTriggerNotice notice)
        {
            if (!isActiveAndEnabled) return;

            matchedScratch.Clear();
            deduplicateScratch.Clear();

            if (notice.Source && sourceIndex.TryGetValue(notice.Source, out var directMatches))
                CollectMatches(directMatches);

            if (notice.SourceObject && !ReferenceEquals(notice.SourceObject, notice.Source) &&
                sourceIndex.TryGetValue(notice.SourceObject, out var objectMatches))
                CollectMatches(objectMatches);

            for (int i = 0; i < matchedScratch.Count; i++)
            {
                int ruleIndex = matchedScratch[i];
                var rule = rules[ruleIndex];
                if (rule == null) continue;

                if (!string.IsNullOrWhiteSpace(rule.verbFilter) &&
                    !string.Equals(rule.verbFilter.Trim(), notice.Verb, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (rule.triggerFlow && !string.IsNullOrEmpty(rule.triggerFlow.EffectiveId) &&
                    !string.Equals(rule.triggerFlow.EffectiveId, notice.FlowId, StringComparison.Ordinal) &&
                    (!rpg || !rpg.IsFlowDone(rule.triggerFlow)))
                    continue;

                if (rule.triggerStage && !IsAtStage(rule.triggerStage))
                    continue;

                TryExecuteRule(ruleIndex);
            }
        }

        void OnFlowCompleted(string flowId)
        {
            if (!isActiveAndEnabled || string.IsNullOrWhiteSpace(flowId)) return;
            if (!flowIndex.TryGetValue(flowId.Trim(), out var matches)) return;

            for (int i = 0; i < matches.Count; i++)
            {
                int ruleIndex = matches[i];
                var rule = rules[ruleIndex];
                if (rule == null || rule.triggerSource) continue;
                if (rule.triggerStage && !IsAtStage(rule.triggerStage)) continue;
                TryExecuteRule(ruleIndex);
            }
        }

        void OnStageEntered(PlayerStageNotice notice)
        {
            if (!isActiveAndEnabled || !notice.Stage || string.IsNullOrWhiteSpace(notice.Stage.stageId)) return;
            if (rpg && notice.Player && rpg.Entity && notice.Player != rpg.Entity) return;
            if (!stageIndex.TryGetValue(notice.Stage.stageId.Trim(), out var matches)) return;

            for (int i = 0; i < matches.Count; i++)
            {
                int ruleIndex = matches[i];
                var rule = rules[ruleIndex];
                if (rule == null || rule.triggerSource) continue;
                if (rule.triggerFlow && (!rpg || !rpg.IsFlowDone(rule.triggerFlow))) continue;
                TryExecuteRule(ruleIndex);
            }
        }

        bool IsAtStage(RpgStageDefinition stage) =>
            stage && rpg && !rpg.CampaignComplete && rpg.StageCount > rpg.StageIndex && rpg.StageAt(rpg.StageIndex) == stage;

        void CollectMatches(List<int> indices)
        {
            for (int i = 0; i < indices.Count; i++)
            {
                int ruleIndex = indices[i];
                if (deduplicateScratch.Add(ruleIndex))
                    matchedScratch.Add(ruleIndex);
            }
        }

        static void AddIndex<TKey>(Dictionary<TKey, List<int>> map, TKey key, int ruleIndex)
        {
            if (!map.TryGetValue(key, out var list))
            {
                list = new List<int>();
                map.Add(key, list);
            }
            list.Add(ruleIndex);
        }
    }
}
