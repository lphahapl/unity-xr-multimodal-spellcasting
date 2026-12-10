using System;
using NarutoVR.SceneArt;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 统一场景切换与退出服务：负责切场前释放菜单与局部暂停令牌，衔接 AsyncSceneLoader 与 SceneLoadingOverlay。
    /// </summary>
    public static class SceneTransitionService
    {
        static SceneLoadingOverlay _overlayPrefab;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _overlayPrefab = null;

        public static void RegisterLoadingOverlay(SceneLoadingOverlay prefab)
        {
            if (prefab) _overlayPrefab = prefab;
        }

        public static bool LoadMainMenu()
        {
            ActiveSaveSlotContext.SetDefaultCompatibleMode();
            return BeginLoad(CampaignSceneCatalog.MainMenuScenePath, allowReloadCurrentScene: false);
        }

        public static bool StartNewGame(int slotIndex)
        {
            SaveSlotCatalog.ClearSlotForNewGame(Application.persistentDataPath, slotIndex);
            var ch01 = CampaignSceneCatalog.GetChapter(CampaignSceneCatalog.Chapter01Id);
            ActiveSaveSlotContext.BeginNewGame(slotIndex, ch01.ScenePath);
            return BeginLoad(ch01.ScenePath, allowReloadCurrentScene: true);
        }

        public static bool LoadSlot(SaveSlotSummary slot)
        {
            if (slot == null || slot.isEmpty || slot.isCorrupted || slot.meta == null) return false;
            if (!SaveSlotCatalog.LoadSlotSnapshot(
                Application.persistentDataPath,
                slot.slotIndex,
                slot.saveFileName,
                UnityRpgSaveJson.Instance,
                out var snapshot,
                out _))
            {
                return false;
            }

            string targetScene = !string.IsNullOrEmpty(slot.meta.scenePath)
                ? slot.meta.scenePath
                : CampaignSceneCatalog.Chapter01ScenePath;
            ActiveSaveSlotContext.BeginLoadSnapshot(slot.slotIndex, targetScene, snapshot);
            return BeginLoad(targetScene, allowReloadCurrentScene: true);
        }

        public static bool JumpToChapter(int slotIndex, string chapterId)
        {
            var entry = CampaignSceneCatalog.GetChapter(chapterId);
            if (slotIndex >= 1 && slotIndex <= SaveSlotCatalog.SlotCount)
                ActiveSaveSlotContext.BeginChapterJump(slotIndex, entry.ScenePath);
            else
                ActiveSaveSlotContext.BeginNewGame(1, entry.ScenePath);
            return BeginLoad(entry.ScenePath, allowReloadCurrentScene: true);
        }

        public static void QuitApplication()
        {
            UIManager.Instance?.CloseAllForSceneChange();
            GamePauseService.ReleaseAllForTransition();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        static bool BeginLoad(string destinationScene, bool allowReloadCurrentScene)
        {
            UIManager.Instance?.CloseAllForSceneChange();
            GamePauseService.ReleaseAllForTransition();

            var result = AsyncSceneLoader.TryLoad(destinationScene, 0.2f, _overlayPrefab, null, Camera.main, allowReloadCurrentScene);
            if (result == AsyncSceneLoader.Result.Started) return true;

            Debug.LogWarning($"[SceneTransitionService] 加载场景 {destinationScene} 返回 {result}");
            return false;
        }
    }
}
