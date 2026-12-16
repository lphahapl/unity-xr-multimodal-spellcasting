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
        const float Height = 860f;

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

            var tutorialBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "tutorial", 158f, 64f, 152f, 50f, "操作教学", null, 22, KaogongButtonStyle.Tab);
            KaogongUIWidgetFactory.AddText("标题", _panelRoot, Width * 0.5f, 62f, Width - 490f, 54f, "考 工 暂 停", 42, TextAnchor.MiddleCenter, KaogongTheme.GoldInlay);
            var recenterBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "recenter", 762f, 64f, 152f, 50f, "重定位", null, 22, KaogongButtonStyle.Tab);
            KaogongUIWidgetFactory.AddInsetCard("会话状态牌", _panelRoot, Width * 0.5f, 132f, Width - 150f, 76f);
            _chapterInfo = KaogongUIWidgetFactory.AddText("章节信息", _panelRoot, Width * 0.5f, 114f, Width - 170f, 38f, "", 24, TextAnchor.MiddleCenter, KaogongTheme.JadeWarm);
            _saveStatus = KaogongUIWidgetFactory.AddText("存档状态", _panelRoot, Width * 0.5f, 150f, Width - 170f, 36f, "", 22, TextAnchor.MiddleCenter, KaogongTheme.SilkMuted);
            KaogongUIWidgetFactory.AddDivider("顶分界", _panelRoot, Width * 0.5f, 184f, Width - 130f);

            float btnW = 620f;
            float cx = Width * 0.5f;
            var resumeBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "resume", cx, 236f, btnW, 78f, "继续游戏", null, 29, KaogongButtonStyle.Primary);
            var saveBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "quick-save", cx, 324f, btnW, 72f, "保存当前进度", null, 27, KaogongButtonStyle.Normal);
            var restoreBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "restore", cx, 408f, btnW, 72f, "恢复最近检查点", null, 27, KaogongButtonStyle.Normal);
            var loadBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "load", cx, 492f, btnW, 72f, "存档 / 读档 / 章节", null, 27, KaogongButtonStyle.Normal);
            var setBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "settings", cx, 576f, btnW, 72f, "系统设置", null, 27, KaogongButtonStyle.Normal);
            var mainBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "main-menu", cx, 660f, btnW, 72f, "返回主界面", null, 27, KaogongButtonStyle.Normal);
            var quitBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "quit", cx, 750f, btnW, 74f, "退出游戏", null, 27, KaogongButtonStyle.Danger);

            RegisterTarget("tutorial", tutorialBtn.rect, tutorialBtn);
            RegisterTarget("recenter", recenterBtn.rect, recenterBtn);
            RegisterTarget("resume", resumeBtn.rect, resumeBtn);
            RegisterTarget("quick-save", saveBtn.rect, saveBtn);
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
                _chapterInfo.text = "当前未处于关卡会话";
                _saveStatus.text = "请在正式章节中保存或读取检查点";
                _saveStatus.color = KaogongTheme.SilkMuted;
                SetTargetInteractable("quick-save", false);
                SetTargetInteractable("restore", false);
                return;
            }

            string cpId = rpg.CurrentStageCheckpoint ? rpg.CurrentStageCheckpoint.nodeId : string.Empty;
            var resolved = CampaignSceneCatalog.ResolveChapter(rpg.gameObject.scene.path, cpId, rpg.saveFileName);
            _chapterInfo.text = $"{resolved.ChapterName} · {resolved.CheckpointName}";

            string slotLabel = ActiveSaveSlotContext.SlotIndex >= 1
                ? $"档案槽 {ActiveSaveSlotContext.SlotIndex}"
                : "默认本地档";
            if (rpg.CheckpointSavePending)
            {
                _saveStatus.text = $"{slotLabel} · 有待写入进度";
                _saveStatus.color = KaogongTheme.Cinnabar;
            }
            else if (rpg.HasPersistedSaveOnDisk)
            {
                _saveStatus.text = $"{slotLabel} · 进度已保存";
                _saveStatus.color = KaogongTheme.JadeAccent;
            }
            else
            {
                _saveStatus.text = $"{slotLabel} · 尚未写入磁盘";
                _saveStatus.color = KaogongTheme.GoldInlay;
            }

            bool aliveReady = rpg.IsReady && rpg.Player != null && rpg.Player.Alive;
            SetTargetInteractable("quick-save", aliveReady);
            SetTargetInteractable("restore", rpg.IsReady);
        }

        protected override void OnTargetActivated(string id)
        {
            switch (id)
            {
                case "tutorial":
                {
                    var prompt = TrainingTutorialPrompt.FindActive();
                    UIManager.Instance?.Close(this);
                    if (prompt) prompt.OpenTutorial(null, triggerVoiceHint: false);
                    else UIManager.Instance?.Open<TrainingTutorialPanel>();
                    break;
                }
                case "recenter":
                    UIManager.Instance?.RecenterTopPanel();
                    break;
                case "resume":
                    UIManager.Instance?.Close(this);
                    break;
                case "quick-save":
                {
                    var rpg = ResolveRpg();
                    if (!rpg) break;
                    if (ActiveSaveSlotContext.SlotIndex >= 1)
                    {
                        bool ok = rpg.SaveCheckpointFromMenu(ActiveSaveSlotContext.SlotIndex, out string msg);
                        UIManager.Instance?.RefreshAll();
                        if (_saveStatus)
                        {
                            _saveStatus.text = msg;
                            _saveStatus.color = ok ? KaogongTheme.JadeAccent : KaogongTheme.Cinnabar;
                        }
                    }
                    else
                    {
                        UIManager.Instance?.Open<SaveSlotPanel>(SaveSlotPanel.Mode.Save);
                    }
                    break;
                }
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
