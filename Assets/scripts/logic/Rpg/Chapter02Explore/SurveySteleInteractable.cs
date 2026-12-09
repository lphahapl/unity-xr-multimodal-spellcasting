using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 司衡校石残碑近距交互组件：捏合即可逐段阅览先秦考工律度碑文并记录首读流程节点。
    /// </summary>
    public sealed class SurveySteleInteractable : InteractableBase
    {
        [Header("四、残碑铭文内容")]
        [InspectorName("残碑题名")] public string steleTitle = "司衡校石残碑";
        [InspectorName("碑文段落列表")] public string[] inscriptionLines =
        {
            "【司衡校石残碑·其一】凡悬道镇石，必先于外库石台校衡定重，满百二十钧方准入篮降衡。",
            "【司衡校石残碑·其二】大脱榫之变，东侧候装木架倾折，余石散落坪北，松墨补给匣为坠石所压。",
            "【司衡校石残碑·其三】后至工徒可以千钧符引石离匣，取墨固神，登东崖望衡梁中枢再行下渡。"
        };

        int currentLineIndex = -1;
        string lastShownLine;

        public int CurrentLineIndex => currentLineIndex;
        public int ReadCount { get; private set; }
        public string CurrentLineText => lastShownLine;

        protected override string InteractionVerb => "Read";

        protected override string DefaultSuccessMessage =>
            !string.IsNullOrWhiteSpace(lastShownLine) ? lastShownLine : base.DefaultSuccessMessage;

        public override string GetHoverPrompt(in InteractionContext context)
        {
            int count = inscriptionLines != null ? inscriptionLines.Length : 0;
            if (count <= 0)
                return $"阅览《{steleTitle}》";

            int nextIndex = (currentLineIndex + 1) % count;
            return $"阅览《{steleTitle}》（{nextIndex + 1}/{count}）";
        }

        protected override bool CanInteractCore(in InteractionContext context, out string reason)
        {
            if (inscriptionLines == null || inscriptionLines.Length == 0)
            {
                reason = "残碑碑文尚未镌刻";
                return false;
            }
            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            if (inscriptionLines == null || inscriptionLines.Length == 0)
                return false;

            currentLineIndex = (currentLineIndex + 1) % inscriptionLines.Length;
            ReadCount++;
            lastShownLine = inscriptionLines[currentLineIndex];
            return true;
        }
    }
}
