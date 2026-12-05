using System;
using System.Collections.Generic;
using UnityEngine;

namespace NarutoVR.LoreBook
{
    /// <summary>
    /// 单页典籍内容条目，供 LoreBookDataSO 按页顺序存储。
    /// </summary>
    [Serializable]
    public class LoreBookPageData
    {
        [InspectorName("卷章标签")]
        public string chapterTag = "卷一";

        [InspectorName("页眉标题")]
        public string pageTitle = "";

        [InspectorName("正文内容"), TextArea(4, 12)]
        public string bodyText = "";

        [InspectorName("页脚批注")]
        public string footnote = "";

        [InspectorName("可选插图")]
        public Sprite illustration;

        [InspectorName("可选语音")]
        public AudioClip voiceClip;
    }

    /// <summary>
    /// 典籍内容与物理规格 ScriptableObject。
    /// 持有每页图文列表、书本总厚度、单页厚度与装帧尺度。
    /// </summary>
    [CreateAssetMenu(menuName = "NarutoVR/Lore Book/Book Data SO", fileName = "NewLoreBookData")]
    public sealed class LoreBookDataSO : ScriptableObject
    {
        [Header("一、典籍题名与扉页")]
        [InspectorName("书名")]
        public string bookTitle = "考工图录 · 大脱扣纪要";

        [InspectorName("副题")]
        public string bookSubtitle = "秦汉墨工律度残卷";

        [InspectorName("钤印")]
        public string authorSeal = "考工司藏";

        [InspectorName("前封里题记"), TextArea(2, 6)]
        public string innerFrontCoverNote = "以水轮为骨，以铜齿为脉。\n凡入工坊者，先正规矩，次察度数。";

        [InspectorName("后封里题记"), TextArea(2, 6)]
        public string innerBackCoverNote = "大脱扣之后，山河改度。\n后之览者，慎持准望，勿失本衡。";

        [Header("二、物理尺寸与厚度（米）")]
        [InspectorName("整本内页总厚度"), Min(0.002f)]
        public float bookThickness = 0.024f;

        [InspectorName("单张纸页厚度"), Min(0.0002f)]
        public float defaultPageThickness = 0.003f;

        [InspectorName("单页宽度"), Min(0.08f)]
        public float pageWidth = 0.21f;

        [InspectorName("单页高度"), Min(0.10f)]
        public float pageHeight = 0.29f;

        [InspectorName("书壳出沿"), Min(0.001f)]
        public float coverOverhang = 0.009f;

        [InspectorName("书壳厚度"), Min(0.001f)]
        public float coverThickness = 0.0045f;

        [InspectorName("书脊留缝"), Min(0.002f)]
        public float spineGap = 0.008f;

        [InspectorName("翻开时的弯曲拱高上限"), Min(0.005f)]
        public float spineArchHeight = 0.032f;

        [InspectorName("初始左叠张数"), Range(0, 64)]
        public int initialLeftSheets = 1;

        [Header("三、考工设色")]
        [InspectorName("书壳底色")]
        public Color coverColor = new Color(0.145f, 0.112f, 0.088f, 1f);

        [InspectorName("铜饰边色")]
        public Color spineAccentColor = new Color(0.722f, 0.573f, 0.298f, 1f);

        [InspectorName("麻纸暖底色")]
        public Color paperColor = new Color(0.890f, 0.867f, 0.816f, 1f);

        [InspectorName("墨字色")]
        public Color inkColor = new Color(0.145f, 0.118f, 0.086f, 1f);

        [InspectorName("朱砂印色")]
        public Color sealColor = new Color(0.851f, 0.306f, 0.133f, 1f);

        [Header("四、逐页内容（每两页正反合为一张物理纸页）")]
        public List<LoreBookPageData> pages = new List<LoreBookPageData>();

        /// <summary>物理纸张总数（每 2 个逻辑页正反合 1 张）。</summary>
        public int TotalSheetCount => Mathf.Max(1, Mathf.CeilToInt((pages != null ? pages.Count : 0) / 2f));

        /// <summary>安全读取指定逻辑页内容，越界时返回 null。</summary>
        public LoreBookPageData GetPage(int pageIndex)
        {
            if (pages == null || pageIndex < 0 || pageIndex >= pages.Count)
            {
                return null;
            }
            return pages[pageIndex];
        }

        /// <summary>解析单张纸页厚度；若控制器显式覆写大于 0 则优先采用，否则回落到本 SO。</summary>
        public float ResolvePageThickness(float overrideThickness)
        {
            if (overrideThickness > 0.0001f)
            {
                return overrideThickness;
            }
            if (defaultPageThickness > 0.0001f)
            {
                return defaultPageThickness;
            }
            return bookThickness / TotalSheetCount;
        }
    }
}
