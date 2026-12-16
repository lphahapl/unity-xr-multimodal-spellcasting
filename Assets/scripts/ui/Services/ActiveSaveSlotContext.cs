using System.IO;
using NarutoVR.SealCombat.UI;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 跨场景档案槽位上下文：在主菜单或暂停读档选定槽位后，告诉目标关卡从哪个槽位读写，
    /// 以及本次进场是「新开游戏（不读旧检查点）」还是「读档/切章」。
    /// </summary>
    public static class ActiveSaveSlotContext
    {
        /// <summary>0 = 兼容根目录默认单档（编辑器直开场景）；1..3 = Saves/slot-{n}/。</summary>
        public static int SlotIndex { get; private set; }
        public static SlotLaunchMode LaunchMode { get; private set; }
        public static string TargetScenePath { get; private set; }
        public static RpgProgressData PendingSnapshot { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            SlotIndex = 0;
            LaunchMode = SlotLaunchMode.Default;
            TargetScenePath = null;
            PendingSnapshot = null;
        }

        public static void SetDefaultCompatibleMode()
        {
            SlotIndex = 0;
            LaunchMode = SlotLaunchMode.Default;
            TargetScenePath = null;
            PendingSnapshot = null;
        }

        public static void SetActiveSlot(int slotIndex)
        {
            SlotIndex = Mathf.Clamp(slotIndex, 1, SaveSlotCatalog.SlotCount);
        }

        public static void BeginNewGame(int slotIndex, string targetScenePath)
        {
            SlotIndex = Mathf.Clamp(slotIndex, 1, SaveSlotCatalog.SlotCount);
            LaunchMode = SlotLaunchMode.NewGame;
            TargetScenePath = targetScenePath;
            PendingSnapshot = null;
        }

        public static void BeginLoadSnapshot(int slotIndex, string targetScenePath, RpgProgressData snapshot)
        {
            SlotIndex = Mathf.Clamp(slotIndex, 0, SaveSlotCatalog.SlotCount);
            LaunchMode = SlotLaunchMode.LoadSnapshot;
            TargetScenePath = targetScenePath;
            PendingSnapshot = snapshot;
        }

        public static void BeginChapterJump(int slotIndex, string targetScenePath)
        {
            SlotIndex = Mathf.Clamp(slotIndex, 0, SaveSlotCatalog.SlotCount);
            LaunchMode = SlotLaunchMode.ChapterJump;
            TargetScenePath = targetScenePath;
            PendingSnapshot = null;
        }

        public static bool TryConsumeLaunchOverride(string currentScenePath, out SlotLaunchMode mode, out RpgProgressData snapshot)
        {
            mode = LaunchMode;
            snapshot = PendingSnapshot;
            if (LaunchMode == SlotLaunchMode.Default) return false;
            if (!string.IsNullOrEmpty(TargetScenePath) && TargetScenePath != currentScenePath)
                return false;

            PendingSnapshot = null;
            LaunchMode = SlotLaunchMode.Default;
            TargetScenePath = null;
            return true;
        }

        public static string ResolveSaveFilePath(string saveFileName)
        {
            if (SlotIndex >= 1 && SlotIndex <= SaveSlotCatalog.SlotCount)
                return SaveSlotCatalog.GetSlotFilePath(Application.persistentDataPath, SlotIndex, saveFileName);
            return Path.Combine(Application.persistentDataPath, saveFileName);
        }
    }
}
