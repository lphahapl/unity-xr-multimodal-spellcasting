using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 局内 UI 自举器：在正式关卡启动时确保场景存在 UIManager 与 PauseMenuPanel / SaveSlotPanel / SettingsPanel / ConfirmDialogPanel，
    /// 无需逐个手改关卡场景即可获得全套暂停、读档、设置与退出能力。
    /// </summary>
    public static class GameplayUIBootstrap
    {
        public static UIManager EnsureForGameplay(LinearRpgController owner = null)
        {
            var manager = UIManager.HasInstance ? UIManager.Instance : Object.FindFirstObjectByType<UIManager>();
            if (!manager)
            {
                var root = new GameObject("[局内考工UI系统]");
                if (owner && owner.gameObject.scene.IsValid())
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, owner.gameObject.scene);
                manager = root.AddComponent<UIManager>();
            }

            EnsurePanel<PauseMenuPanel>(manager, "暂停菜单");
            EnsurePanel<SaveSlotPanel>(manager, "读档与章节");
            EnsurePanel<SettingsPanel>(manager, "系统设置");
            EnsurePanel<ConfirmDialogPanel>(manager, "二次确认弹窗");
            manager.CollectAll();
            return manager;
        }

        static T EnsurePanel<T>(UIManager manager, string childName) where T : UIBase
        {
            var existing = manager.GetComponentInChildren<T>(true) ?? Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
            if (existing)
            {
                manager.Register(existing);
                return existing;
            }

            var go = new GameObject(childName);
            go.transform.SetParent(manager.transform, false);
            var panel = go.AddComponent<T>();
            manager.Register(panel);
            return panel;
        }
    }
}
