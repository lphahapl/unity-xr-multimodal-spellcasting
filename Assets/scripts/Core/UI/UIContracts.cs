using System;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>UI 面板渲染层级，决定世界空间 sortingOrder 基准与栈排序。</summary>
    public enum UILayer
    {
        WorldHud = 10,
        WristLauncher = 20,
        WristSubPanel = 30,
        SystemMenu = 40,
        ModalDialog = 50,
        LoadingOverlay = 100
    }

    /// <summary>VR 空间锚定方式。</summary>
    public enum UIAnchorMode
    {
        WorldPinned,
        FrontOfHead,
        AttachedAnchor,
        LazyFollowHead
    }

    /// <summary>多档案槽启动意图。</summary>
    public enum SlotLaunchMode
    {
        Default = 0,
        NewGame = 1,
        LoadSnapshot = 2,
        ChapterJump = 3
    }

    /// <summary>全游戏统一设置传输与持久化模型（纯 C#，无 UnityEngine 依赖）。</summary>
    [Serializable]
    public sealed class GameSettingsData
    {
        // 与既有 5 个 PlayerPrefs 键保持同值域
        public int explorationMode;
        public int combatMode;
        public bool aimAssistEnabled = true;
        public bool rightHandStatusEnabled = true;
        public bool sealHintsEnabled = true;

        // 统一新增音画、字幕与舒适项
        public float masterVolume = 1f;
        public float musicVolume = 0.8f;
        public float sfxVolume = 1f;
        public float voiceVolume = 1f;
        public bool subtitlesEnabled = true;
        public bool subtitleLargeFont;
        public bool hitVignetteEnabled = true;
        public float heightOffsetMeters;
        public float vistaTurnSensitivity = 0.60f;
        public bool voiceCastEnabled = true;

        public static GameSettingsData CreateDefault() => new();

        public GameSettingsData Clone() => (GameSettingsData)MemberwiseClone();
    }

    /// <summary>单个档案槽轻量摘要，保存在槽位目录 slot-meta.json 中。</summary>
    [Serializable]
    public sealed class SaveSlotMetaData
    {
        public int slotIndex;
        public string chapterId;
        public string chapterDisplayName;
        public string scenePath;
        public string saveFileName;
        public string checkpointId;
        public string checkpointDisplayName;
        public long savedUtcTicks;
        public float health = 100f;
        public float maxHealth = 100f;
        public float mana = 100f;
        public float maxMana = 100f;
        public int unlockedSkillCount;
        public int collectedLeafCount;
        public int currency;
    }

    /// <summary>供 UI 展示的档案槽运行时摘要。</summary>
    public sealed class SaveSlotSummary
    {
        public int slotIndex;
        public bool isEmpty;
        public bool isCorrupted;
        public bool isLegacy;
        public string diagnostic;
        public string slotDirectory;
        public string saveFilePath;
        public string saveFileName;
        public SaveSlotMetaData meta;
    }

    /// <summary>通用二次确认模态弹窗参数。</summary>
    public sealed class ConfirmDialogArgs
    {
        public string title;
        public string message;
        public string confirmLabel = "确认";
        public string cancelLabel = "取消";
        public bool isDanger;
        public bool hideCancel;
    }
}
