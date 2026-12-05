using System;
using System.Collections.Generic;
using UnityEngine;

namespace NarutoVR.SealCombat
{
    /// <summary>旁白播报优先级，决定并发冲突时的抢占与排队顺序。</summary>
    public enum NarrationPriority
    {
        [InspectorName("提示")] Hint = 0,
        [InspectorName("支线/环境")] Side = 1,
        [InspectorName("主线")] Main = 2
    }

    /// <summary>通道占用时的并发处理策略。</summary>
    public enum NarrationConflictPolicy
    {
        [InspectorName("高优抢占")] Preempt = 0,
        [InspectorName("排队等待")] Queue = 1,
        [InspectorName("忙碌即丢弃")] DropIfBusy = 2
    }

    /// <summary>纯数据台词条目，不含场景引用或 UnityEvent，可跨章节复用。</summary>
    [Serializable]
    public sealed class NarrationLineData
    {
        [InspectorName("台词 ID")]
        public string lineId;
        [InspectorName("音频文件名")]
        public string audioFileName;
        [InspectorName("说话者")]
        public string speaker;
        [TextArea(2, 6), InspectorName("台词正文")]
        public string text;
        [InspectorName("推进方式")]
        public NarrationAdvanceMode advanceMode = NarrationAdvanceMode.AudioFinished;
        [Min(0f), InspectorName("到下一句的间隔（秒）")]
        public float delayAfter;
        [InspectorName("下一句台词 ID（留空顺序推进，__END__提前结束）")]
        public string nextLineId;

        /// <summary>转换为运行时播放条目。</summary>
        public NarrationLine ToNarrationLine() => new NarrationLine
        {
            lineId = lineId,
            audioFileName = audioFileName,
            speaker = speaker,
            text = text,
            advanceMode = advanceMode,
            delayAfter = delayAfter,
            nextLineId = nextLineId
        };
    }

    /// <summary>章节台本中的一段独立旁白序列。</summary>
    [Serializable]
    public sealed class NarrationSectionData
    {
        [InspectorName("段落 ID")]
        public string sectionId;
        [InspectorName("默认优先级")]
        public NarrationPriority defaultPriority = NarrationPriority.Side;
        [InspectorName("默认冲突策略")]
        public NarrationConflictPolicy defaultConflictPolicy = NarrationConflictPolicy.Queue;
        [InspectorName("台词列表")]
        public List<NarrationLineData> lines = new();
    }

    /// <summary>可复用的旁白章节台本数据资产。</summary>
    [CreateAssetMenu(menuName = "NarutoVR/旁白/章节台本")]
    public sealed class NarrationScriptSO : ScriptableObject
    {
        [InspectorName("台本 ID")]
        public string scriptId;
        [InspectorName("台本段落")]
        public List<NarrationSectionData> sections = new();

        /// <summary>按段落 ID 查找；传入空白时返回第一段。</summary>
        public NarrationSectionData FindSection(string sectionId)
        {
            if (sections == null || sections.Count == 0) return null;
            if (string.IsNullOrWhiteSpace(sectionId)) return sections[0];
            string key = sectionId.Trim();
            for (int i = 0; i < sections.Count; i++)
            {
                var section = sections[i];
                if (section != null && string.Equals(section.sectionId?.Trim(), key, StringComparison.Ordinal))
                    return section;
            }
            return null;
        }

        /// <summary>构建指定段落的运行时台词列表。</summary>
        public List<NarrationLine> BuildLines(string sectionId = null)
        {
            var section = FindSection(sectionId);
            var result = new List<NarrationLine>();
            if (section?.lines == null) return result;
            for (int i = 0; i < section.lines.Count; i++)
            {
                var data = section.lines[i];
                if (data != null)
                    result.Add(data.ToNarrationLine());
            }
            return result;
        }
    }
}
