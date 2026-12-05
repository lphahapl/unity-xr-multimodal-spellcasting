using System;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>基于流程条件（支持主线阶段与支线流程节点组合）推进章节目标。</summary>
    public sealed class CompletedFlowChapterObjective : ChapterObjective
    {
        [InspectorName("需要满足的流程条件")] public FlowCondition condition = new();

        public override bool IsComplete => IsRunning && Owner && condition != null &&
            condition.IsSatisfied(Owner, out _);

        int observedRevision;
        bool previouslyCompleted;

        protected override void OnBegin()
        {
            observedRevision = Owner.ProgressRevision;
            previouslyCompleted = IsComplete;
        }

        void Update()
        {
            if (!IsRunning || observedRevision == Owner.ProgressRevision) return;
            observedRevision = Owner.ProgressRevision;
            bool completed = IsComplete;
            if (completed == previouslyCompleted) return;
            previouslyCompleted = completed;
            NotifyStateChanged();
        }

        public override void ValidateObjective()
        {
            if (condition == null || !condition.HasRules)
                throw new InvalidOperationException("已完成流程目标需要至少一条有效的流程条件：" + name);
        }
    }
}
