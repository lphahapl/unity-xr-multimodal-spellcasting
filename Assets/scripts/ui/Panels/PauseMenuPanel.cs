using System;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 局内暂停菜单（继承 UIBase）：
    /// 开启期间通过 UIManager -> GamePauseService 申请 TimeManager.SystemPause (100) 局部冻结世界，
    /// 保持手部追踪与 UI 1.0 原速响应。
    /// </summary>
    public sealed class PauseMenuPanel : UIBase
    {
        const float Width = 920f;
        const float Height = 820f;

        public override UILayer Layer => UILayer.SystemMenu;
        public override bool PausesWorld => true;
        public override bool BlocksLowerLayers => true;

        Text _chapterInfo;
        Text _saveStatus;

        static LinearRpgController ResolveRpg() =>
            LinearRpgController.ActiveInstance ?? UnityEngine.Object.FindFirstObjectByType<LinearRpgController>();

        protected override void OnBuild()
        {
            ClearTargets();
            _panelRoot = KaogongUIWidgetFactory.CreatePanelCanvas(transform, "暂停菜单画布", Width, Height, (int)Layer * 10, 0.00076f, out _canvasGroup);
            viewRoot = _panelRoot.gameObject;
            KaogongUIWidgetFactory.AddPlate(_panelRoot, Width, Height);

            KaogongUIWidgetFactory.AddText("标题", _panelRoot, Width * 0.5f, 64f, Width - 360f, 56f, "考 工 暂 停", 42, TextAnchor.MiddleCenter, KaogongTheme.GoldInlay);
            var recenterBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "recenter", Width - 135f, 64f, 165f, 52f, "重定位", null, 22, KaogongButtonStyle.Tab);
            _chapterInfo = KaogongUIWidgetFactory.AddText("章节信息", _panelRoot, Width * 0.5f, 114f, Width - 120f, 40f, "", 24, TextAnchor.MiddleCenter, KaogongTheme.JadeWarm);
            _saveStatus = KaogongUIWidgetFactory.AddText("存档状态", _panelRoot, Width * 0.5f, 152f, Width - 120f, 38f, "", 22, TextAnchor.MiddleCenter, KaogongTheme.SilkMuted);
            KaogongUIWidgetFactory.AddDivider("顶分界", _panelRoot, Width * 0.5f, 190f, Width - 120f);

            float btnW = 620f;
            float cx = Width * 0.5f;
            var resumeBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "resume", cx, 260f, btnW, 88f, "继续游戏", null, 30, KaogongButtonStyle.Primary);
            var restoreBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "restore", cx, 360f, btnW, 82f, "恢复最近检查点", null, 28, KaogongButtonStyle.Normal);
            var loadBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "load", cx, 456f, btnW, 82f, "读取存档 / 章节", null, 28, KaogongButtonStyle.Normal);
            var setBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "settings", cx, 552f, btnW, 82f, "系统设置", null, 28, KaogongButtonStyle.Normal);
            var mainBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "main-menu", cx, 648f, btnW, 82f, "返回主界面", null, 28, KaogongButtonStyle.Normal);
            var quitBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "quit", cx, 744f, btnW, 82f, "退出游戏", null, 28, KaogongButtonStyle.Danger);

            RegisterTarget("recenter", recenterBtn.rect, recenterBtn);
            RegisterTarget("resume", resumeBtn.rect, resumeBtn);
            RegisterTarget("restore", restoreBtn.rect, restoreBtn);
            RegisterTarget("load", loadBtn.rect, loadBtn);
            RegisterTarget("settings", setBtn.rect, setBtn);
            RegisterTarget("main-menu", mainBtn.rect, mainBtn);
            RegisterTarget("quit", quitBtn.rect, quitBtn);
        }

        protected override void OnShow(object args) => Refresh();

        public override void Refresh()
        {
            if (!_built) return;
            var rpg = ResolveRpg();
            if (!rpg)
            {
                _chapterInfo.text = "未绑定关卡会话";
                _saveStatus.text = string.Empty;
                SetTargetInteractable("restore", false);
                return;
            }

            string cpId = rpg.CurrentStageCheckpoint ? rpg.CurrentStageCheckpoint.nodeId : string.Empty;
            var resolved = CampaignSceneCatalog.ResolveChapter(rpg.gameObject.scene.path, cpId, rpg.saveFileName);
            _chapterInfo.text = $"{resolved.ChapterName} · {resolved.CheckpointName}";

            string slotLabel = ActiveSaveSlotContext.SlotIndex >= 1
                ? $"档案槽 {ActiveSaveSlotContext.SlotIndex}"
                : "默认本地档";
            _saveStatus.text = rpg.CheckpointSavePending
                ? $"{slotLabel} · 有待写入检查点进度"
                : $"{slotLabel} · 阶段进度已保存";
            _saveStatus.color = rpg.CheckpointSavePending ? KaogongTheme.Cinnabar : KaogongTheme.JadeAccent;

            SetTargetInteractable("restore", rpg.IsReady);
        }

        protected override void OnTargetActivated(string id)
        {
            switch (id)
            {
                case "recenter":
                    UIManager.Instance?.RecenterTopPanel();
                    break;
                case "resume":
                    UIManager.Instance?.Close(this);
                    break;
                case "restore":
                    UIManager.Instance?.Confirm(new ConfirmDialogArgs
                    {
                        title = "恢复最近检查点",
                        message = "将把角色与状态回退到当前阶段检查点，本阶段内尚未保存的敌人或临时状态会重置。",
                        confirmLabel = "恢复",
                        cancelLabel = "取消",
                        isDanger = true
                    }, ok =>
                    {
                        if (!ok) return;
                        var rpg = ResolveRpg();
                        UIManager.Instance?.CloseAllMenus();
                        GamePauseService.ReleaseAllForTransition();
                        if (rpg) rpg.RestoreCheckpoint();
                    });
                    break;
                case "load":
                    UIManager.Instance?.Open<SaveSlotPanel>(SaveSlotPanel.Mode.LoadAndChapter);
                    break;
                case "settings":
                    UIManager.Instance?.Open<SettingsPanel>(true);
                    break;
                case "main-menu":
                    ConfirmLeaveWithSaveCheck(
                        "返回主界面",
                        "确定退出当前关卡并返回主界面吗？",
                        "返回主界面",
                        () => SceneTransitionService.LoadMainMenu());
                    break;
                case "quit":
                    ConfirmLeaveWithSaveCheck(
                        "退出《考工律度》",
                        "确定退出游戏吗？",
                        "退出游戏",
                        () => SceneTransitionService.QuitApplication());
                    break;
            }
        }

        void ConfirmLeaveWithSaveCheck(string title, string baseMessage, string confirmLabel, Action onProceed)
        {
            var rpg = ResolveRpg();
            bool pending = false;
            if (rpg && rpg.CheckpointSavePending)
            {
                // 仅刷出已在队列中的待写检查点，不在暂停或倒下状态下错误触发全量捕获覆写
                bool flushed = rpg.FlushPendingCheckpoint();
                pending = !flushed || rpg.CheckpointSavePending;
            }

            string msg = pending
                ? $"{baseMessage}\n\n【警告】当前检查点尚未写入磁盘，强行离开将丢失最近阶段进度！"
                : baseMessage;

            UIManager.Instance?.Confirm(new ConfirmDialogArgs
            {
                title = title,
                message = msg,
                confirmLabel = confirmLabel,
                cancelLabel = "留下",
                isDanger = true
            }, ok =>
            {
                if (ok) onProceed?.Invoke();
            });
        }
    }
}
