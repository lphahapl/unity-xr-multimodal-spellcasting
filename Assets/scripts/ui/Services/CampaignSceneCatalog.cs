using System;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 《考工律度》正式场景、存档文件名与检查点中文名称注册表。
    /// 「开始新游戏」默认进入 Chapter01_ThreeJinWhitebox.unity；第二章进入 Chapter02_SuspendedPath_V3Whitebox.unity。
    /// </summary>
    public static class CampaignSceneCatalog
    {
        public const string MainMenuScenePath = "Assets/Scene/MainMenu.unity";

        public const string Chapter01Id = "ch01";
        public const string Chapter01Name = "第一章 · 山间校院";
        public const string Chapter01ScenePath = "Assets/Scene/Chapter01_ThreeJinWhitebox.unity";
        public const string Chapter01SaveFile = "ch01-threejin-whitebox.json";

        public const string Chapter02Id = "ch02";
        public const string Chapter02Name = "第二章 · 断衡悬道";
        public const string Chapter02ScenePath = "Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity";
        public const string Chapter02SaveFile = "chapter02-suspended-path.json";

        public const string LegacyAwakeningScene = "Assets/Scene/Chapter01_Awakening.unity";
        public const string LegacyCourtyardScene = "Assets/Scene/Chapter01_Courtyard.unity";
        public const string LegacyChapter01SaveFile = "kaogong-chapter01-v2.json";
        public const string LegacySuspendedScene = "Assets/Scene/Chapter02_SuspendedPath.unity";

        public readonly struct ChapterEntry
        {
            public readonly string Id;
            public readonly string DisplayName;
            public readonly string ScenePath;
            public readonly string SaveFileName;
            public readonly string Subtitle;

            public ChapterEntry(string id, string displayName, string scenePath, string saveFileName, string subtitle)
            {
                Id = id;
                DisplayName = displayName;
                ScenePath = scenePath;
                SaveFileName = saveFileName;
                Subtitle = subtitle;
            }
        }

        public static readonly ChapterEntry[] Chapters =
        {
            new(Chapter01Id, Chapter01Name, Chapter01ScenePath, Chapter01SaveFile, "考工三进学宫 · 律印、墨规与初战"),
            new(Chapter02Id, Chapter02Name, Chapter02ScenePath, Chapter02SaveFile, "断衡悬道 · 双层机关、校矩秘室与吊篮")
        };

        public static ChapterEntry GetChapter(string chapterId)
        {
            if (string.Equals(chapterId, Chapter02Id, StringComparison.OrdinalIgnoreCase))
                return Chapters[1];
            return Chapters[0];
        }

        public static string SlotFileForScene(string scenePath) => scenePath switch
        {
            Chapter01ScenePath => Chapter01SaveFile,
            LegacyAwakeningScene or LegacyCourtyardScene => LegacyChapter01SaveFile,
            Chapter02ScenePath or LegacySuspendedScene => Chapter02SaveFile,
            _ => null
        };

        public static SaveSlotCatalog.ChapterResolution ResolveChapter(string scenePath, string checkpointId, string fileName)
        {
            bool isCh2 = scenePath == Chapter02ScenePath || scenePath == LegacySuspendedScene ||
                fileName == Chapter02SaveFile ||
                (checkpointId != null && checkpointId.StartsWith("CH02_", StringComparison.OrdinalIgnoreCase));

            if (isCh2)
            {
                return new SaveSlotCatalog.ChapterResolution(
                    Chapter02Id,
                    Chapter02Name,
                    Chapter02ScenePath,
                    Chapter02SaveFile,
                    FriendlyCheckpointName(checkpointId));
            }

            string resolvedScene = scenePath == LegacyAwakeningScene || scenePath == LegacyCourtyardScene
                ? Chapter01ScenePath
                : Chapter01ScenePath;
            return new SaveSlotCatalog.ChapterResolution(
                Chapter01Id,
                Chapter01Name,
                resolvedScene,
                fileName == LegacyChapter01SaveFile ? Chapter01SaveFile : Chapter01SaveFile,
                FriendlyCheckpointName(checkpointId));
        }

        public static string FriendlyCheckpointName(string checkpointId) => checkpointId switch
        {
            "courtyard.0.0" or "opening.outside" or "threejin.zone0" => "一进序庭",
            "approach.0.12" or "opening.court" => "二进仪庭",
            "room.2.5" or "opening.pass" => "三进试炼",
            "opening.end" => "山门启程",
            "CH02_ENTRANCE" => "悬道入口",
            "CH02_BRIDGE_DRAW" => "墨规画符石案",
            "CH02_A_MIDDLE" => "一进栈道中段",
            "CH02_HUB" => "中枢换篮台",
            "CH02_B_VALLEY" => "断衡谷底",
            _ => string.IsNullOrEmpty(checkpointId) ? "起始落点" : checkpointId
        };
    }
}
