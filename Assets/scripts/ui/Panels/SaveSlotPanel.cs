using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>多档案槽（1–3）与章节直达面板（继承 UIBase），主菜单与局内暂停共用。</summary>
    public sealed class SaveSlotPanel : UIBase
    {
        public enum Mode { LoadAndChapter, NewGame, Save }
        enum Tab { Save, Slots, Chapters }

        const float Width = 1220f;
        const float Height = 860f;

        public override UILayer Layer => UILayer.SystemMenu;
        public override bool BlocksLowerLayers => true;
        public override bool PausesWorld => ResolveRpg() != null;

        Mode _mode = Mode.LoadAndChapter;
        Tab _tab = Tab.Slots;
        bool _inGameplay;

        Text _title;
        Text _feedback;
        KaogongButtonWidget _tabSave;
        KaogongButtonWidget _tabSlots;
        KaogongButtonWidget _tabChapters;
        readonly KaogongButtonWidget[] _slotButtons = new KaogongButtonWidget[SaveSlotCatalog.SlotCount];
        readonly KaogongButtonWidget[] _deleteButtons = new KaogongButtonWidget[SaveSlotCatalog.SlotCount];
        KaogongButtonWidget _legacyImportBtn;
        readonly KaogongButtonWidget[] _chapterButtons = new KaogongButtonWidget[2];

        RectTransform _slotsGroup;
        RectTransform _chaptersGroup;
        List<SaveSlotSummary> _summaries = new();
        SaveSlotSummary _legacy;

        static LinearRpgController ResolveRpg() =>
            LinearRpgController.ActiveInstance ?? UnityEngine.Object.FindFirstObjectByType<LinearRpgController>();

        protected override void OnBuild()
        {
            ClearTargets();
            _panelRoot = KaogongUIWidgetFactory.CreatePanelCanvas(transform, "档案与章节画布", Width, Height, (int)Layer * 10 + 2, 0.00080f, out _canvasGroup);
            viewRoot = _panelRoot.gameObject;
            KaogongUIWidgetFactory.AddPlate(_panelRoot, Width, Height);

            _title = KaogongUIWidgetFactory.AddText("标题", _panelRoot, 280f, 74f, 430f, 54f, "读取存档", 38, TextAnchor.MiddleLeft, KaogongTheme.JadeWarm);
            _tabSave = KaogongUIWidgetFactory.AddButton(_panelRoot, "tab-save", 635f, 74f, 174f, 60f, "保存进度", null, 24, KaogongButtonStyle.Tab);
            _tabSlots = KaogongUIWidgetFactory.AddButton(_panelRoot, "tab-slots", 825f, 74f, 174f, 60f, "读取存档", null, 24, KaogongButtonStyle.Tab);
            _tabChapters = KaogongUIWidgetFactory.AddButton(_panelRoot, "tab-chapters", 1015f, 74f, 174f, 60f, "章节直达", null, 24, KaogongButtonStyle.Tab);
            RegisterTarget("tab-save", _tabSave.rect, _tabSave);
            RegisterTarget("tab-slots", _tabSlots.rect, _tabSlots);
            RegisterTarget("tab-chapters", _tabChapters.rect, _tabChapters);

            KaogongUIWidgetFactory.AddDivider("顶分界", _panelRoot, Width * 0.5f, 126f, Width - 130f);
            KaogongUIWidgetFactory.AddInsetCard("档案槽底盘", _panelRoot, Width * 0.5f, 424f, Width - 104f, 556f);

            // 档案槽区
            _slotsGroup = KaogongUIWidgetFactory.NewRect("档案槽区", _panelRoot, Width * 0.5f, 430f, Width - 100f, 540f);
            for (int i = 0; i < SaveSlotCatalog.SlotCount; i++)
            {
                float y = 84f + i * 144f;
                int slot = i + 1;
                var slotBtn = KaogongUIWidgetFactory.AddButton(_slotsGroup, $"slot-{slot}", 460f, y, 860f, 124f, $"档案槽 {slot}", "空置槽位", 29, KaogongButtonStyle.Normal);
                var delBtn = KaogongUIWidgetFactory.AddButton(_slotsGroup, $"del-{slot}", 995f, y, 160f, 88f, "删档", null, 24, KaogongButtonStyle.Danger);
                _slotButtons[i] = slotBtn;
                _deleteButtons[i] = delBtn;
                RegisterTarget(slotBtn.id, slotBtn.rect, slotBtn);
                RegisterTarget(delBtn.id, delBtn.rect, delBtn);
            }
            _legacyImportBtn = KaogongUIWidgetFactory.AddButton(_slotsGroup, "import-legacy", 560f, 502f, 1020f, 72f, "导入本地历史旧档至档案槽", null, 24, KaogongButtonStyle.Normal);
            RegisterTarget("import-legacy", _legacyImportBtn.rect, _legacyImportBtn);

            // 章节直达区
            _chaptersGroup = KaogongUIWidgetFactory.NewRect("章节直达区", _panelRoot, Width * 0.5f, 430f, Width - 100f, 540f);
            for (int i = 0; i < CampaignSceneCatalog.Chapters.Length && i < 2; i++)
            {
                var chap = CampaignSceneCatalog.Chapters[i];
                var cBtn = KaogongUIWidgetFactory.AddButton(_chaptersGroup, $"chap-{chap.Id}", 560f, 150f + i * 176f, 960f, 136f, chap.DisplayName, chap.Subtitle, 32, KaogongButtonStyle.Normal);
                _chapterButtons[i] = cBtn;
                RegisterTarget(cBtn.id, cBtn.rect, cBtn);
            }

            KaogongUIWidgetFactory.AddDivider("底分界", _panelRoot, Width * 0.5f, 722f, Width - 130f);
            _feedback = KaogongUIWidgetFactory.AddText("提示", _panelRoot, 448f, 782f, 690f, 52f, "", 23, TextAnchor.MiddleLeft, KaogongTheme.GoldInlay);
            var backBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "back", 1020f, 782f, 210f, 72f, "返回", null, 28, KaogongButtonStyle.Normal);
            RegisterTarget("back", backBtn.rect, backBtn);
        }

        protected override void OnShow(object args)
        {
            _inGameplay = ResolveRpg() != null;
            _mode = args is Mode m ? m : Mode.LoadAndChapter;
            _tab = _mode == Mode.Save && _inGameplay ? Tab.Save : Tab.Slots;
            if (_feedback)
            {
                _feedback.text = string.Empty;
                _feedback.color = KaogongTheme.GoldInlay;
            }
            Refresh();
        }

        public override void Refresh()
        {
            if (!_built) return;
            _inGameplay = ResolveRpg() != null;
            _summaries = SaveSlotCatalog.ListSlots(Application.persistentDataPath, UnityRpgSaveJson.Instance, CampaignSceneCatalog.ResolveChapter);
            _legacy = SaveSlotCatalog.DetectLegacySave(Application.persistentDataPath, UnityRpgSaveJson.Instance, CampaignSceneCatalog.ResolveChapter);
            RefreshViewFromData();
        }

        internal void SetSummariesForTest(List<SaveSlotSummary> summaries, SaveSlotSummary legacy = null, Mode? modeOverride = null, bool? inGameplayOverride = null)
        {
            EnsureBuilt();
            _inGameplay = inGameplayOverride ?? (ResolveRpg() != null);
            _mode = modeOverride ?? Mode.LoadAndChapter;
            _tab = _mode == Mode.Save && _inGameplay ? Tab.Save : Tab.Slots;
            _summaries = summaries ?? new List<SaveSlotSummary>();
            _legacy = legacy;
            RefreshViewFromData();
        }

        void RefreshViewFromData()
        {
            if (_mode == Mode.NewGame)
                _tab = Tab.Slots;
            else if (!_inGameplay && _tab == Tab.Save)
                _tab = Tab.Slots;

            bool showHeaderTabs = _mode != Mode.NewGame;
            bool showSaveTab = showHeaderTabs && _inGameplay;

            _tabSave.rect.gameObject.SetActive(showSaveTab);
            SetTargetInteractable("tab-save", showSaveTab);
            _tabSlots.rect.gameObject.SetActive(showHeaderTabs);
            SetTargetInteractable("tab-slots", showHeaderTabs);
            _tabChapters.rect.gameObject.SetActive(showHeaderTabs);
            SetTargetInteractable("tab-chapters", showHeaderTabs);

            if (showSaveTab)
            {
                _title.rectTransform.anchoredPosition = new Vector2(280f, -74f);
                _title.rectTransform.sizeDelta = new Vector2(430f, 54f);
                _tabSave.rect.anchoredPosition = new Vector2(635f, -74f);
                _tabSlots.rect.anchoredPosition = new Vector2(825f, -74f);
                _tabChapters.rect.anchoredPosition = new Vector2(1015f, -74f);
            }
            else if (showHeaderTabs)
            {
                _title.rectTransform.anchoredPosition = new Vector2(345f, -74f);
                _title.rectTransform.sizeDelta = new Vector2(560f, 54f);
                _tabSlots.rect.anchoredPosition = new Vector2(790f, -74f);
                _tabChapters.rect.anchoredPosition = new Vector2(1000f, -74f);
            }
            else
            {
                _title.rectTransform.anchoredPosition = new Vector2(550f, -74f);
                _title.rectTransform.sizeDelta = new Vector2(940f, 54f);
            }

            _title.text = _mode == Mode.NewGame
                ? "选择存档槽 · 开始新游戏"
                : _tab == Tab.Save
                    ? "保存当前进度至档案槽"
                    : _tab == Tab.Chapters
                        ? "章节直达"
                        : "读取存档 / 章节";

            _tabSave.SetSelected(_tab == Tab.Save);
            _tabSlots.SetSelected(_tab == Tab.Slots);
            _tabChapters.SetSelected(_tab == Tab.Chapters);
            _slotsGroup.gameObject.SetActive(_tab == Tab.Save || _tab == Tab.Slots);
            _chaptersGroup.gameObject.SetActive(_tab == Tab.Chapters);

            int activeSlot = ActiveSaveSlotContext.SlotIndex;
            int firstEmpty = FindFirstEmptySlot();

            for (int i = 0; i < SaveSlotCatalog.SlotCount; i++)
            {
                var summary = i < _summaries.Count ? _summaries[i] : null;
                var btn = _slotButtons[i];
                var del = _deleteButtons[i];
                int slotNum = i + 1;
                float rowY = 84f + i * 144f;
                bool isCurrent = _inGameplay && activeSlot == slotNum;
                string activeTag = isCurrent ? " [当前使用]" : string.Empty;
                bool showDel;

                if (summary == null || summary.isEmpty)
                {
                    btn.SetStyle(KaogongButtonStyle.Normal);
                    btn.SetSelected(isCurrent && _tab == Tab.Save);
                    btn.label.text = $"档案槽 {slotNum} · 空置{activeTag}";
                    btn.caption.text = _tab == Tab.Save
                        ? "点击将当前进度写入此档案槽"
                        : (_mode == Mode.NewGame ? "点击在此槽开始新游戏" : "暂无进度");
                    SetTargetInteractable(btn.id, _tab == Tab.Save || _mode == Mode.NewGame);
                    showDel = false;
                }
                else if (summary.isCorrupted)
                {
                    btn.SetStyle(KaogongButtonStyle.Danger);
                    btn.SetSelected(false);
                    btn.label.text = $"档案槽 {slotNum} · 数据受损{activeTag}";
                    btn.caption.text = _tab == Tab.Save
                        ? "校验异常 · 点击将当前有效进度覆盖此槽"
                        : (summary.diagnostic ?? "校验未通过（建议删除或新开）");
                    SetTargetInteractable(btn.id, _tab == Tab.Save || _mode == Mode.NewGame);
                    showDel = true;
                }
                else
                {
                    var m = summary.meta;
                    string dt = m.savedUtcTicks > 0
                        ? new DateTime(m.savedUtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm")
                        : "未知";
                    btn.SetStyle(isCurrent ? KaogongButtonStyle.Primary : KaogongButtonStyle.Normal);
                    btn.SetSelected(isCurrent);
                    btn.label.text = $"档案槽 {slotNum} · {m.chapterDisplayName}{activeTag}";
                    string actionHint = _tab == Tab.Save
                        ? (isCurrent ? "点击更新当前槽位" : "点击覆盖保存")
                        : $"血{Mathf.CeilToInt(m.health)} 度{Mathf.CeilToInt(m.mana)} ｜ 铜叶{m.collectedLeafCount}";
                    btn.caption.text = $"{m.checkpointDisplayName} ｜ {actionHint} ｜ {dt}";
                    SetTargetInteractable(btn.id, true);
                    showDel = true;
                }

                btn.rect.anchoredPosition = new Vector2(showDel ? 460f : 560f, -rowY);
                del.rect.gameObject.SetActive(showDel);
                SetTargetInteractable(del.id, showDel);
            }

            bool showLegacy = _legacy != null && _tab == Tab.Slots && _mode != Mode.NewGame;
            _legacyImportBtn.rect.gameObject.SetActive(showLegacy);
            SetTargetInteractable("import-legacy", showLegacy);
            if (showLegacy)
            {
                string targetHint = firstEmpty > 0 ? $"至空槽 {firstEmpty}" : "（三槽已满，需确认覆盖槽 1）";
                _legacyImportBtn.label.text = $"导入历史旧档（{_legacy.meta?.chapterDisplayName ?? "本地存档"}）{targetHint}";
            }
        }

        int FindFirstEmptySlot()
        {
            for (int i = 0; i < _summaries.Count; i++)
            {
                if (_summaries[i] != null && _summaries[i].isEmpty)
                    return _summaries[i].slotIndex;
            }
            return -1;
        }

        protected override void OnTargetActivated(string id)
        {
            if (id == "back") { RequestBack(); return; }
            if (id == "tab-save") { _tab = Tab.Save; ClearFeedback(); Refresh(); return; }
            if (id == "tab-slots") { _tab = Tab.Slots; ClearFeedback(); Refresh(); return; }
            if (id == "tab-chapters") { _tab = Tab.Chapters; ClearFeedback(); Refresh(); return; }

            if (id == "import-legacy")
            {
                ImportLegacy();
                return;
            }

            if (id.StartsWith("chap-", StringComparison.Ordinal))
            {
                string chapId = id.Substring("chap-".Length);
                int slot = ActiveSaveSlotContext.SlotIndex >= 1 ? ActiveSaveSlotContext.SlotIndex : 1;
                Action performJump = () => SceneTransitionService.JumpToChapter(slot, chapId);
                if (_inGameplay)
                {
                    UIManager.Instance?.Confirm(new ConfirmDialogArgs
                    {
                        title = "切换章节",
                        message = $"确定直接前往「{CampaignSceneCatalog.GetChapter(chapId).DisplayName}」吗？当前未保存状态将丢失。",
                        confirmLabel = "前往",
                        cancelLabel = "取消",
                        isDanger = true
                    }, ok => { if (ok) performJump(); });
                }
                else performJump();
                return;
            }

            if (id.StartsWith("del-", StringComparison.Ordinal) && int.TryParse(id.Substring(4), out int delSlot))
            {
                UIManager.Instance?.Confirm(new ConfirmDialogArgs
                {
                    title = $"删除档案槽 {delSlot}",
                    message = $"确定永久清除档案槽 {delSlot} 的全部进度吗？此操作不可撤销。",
                    confirmLabel = "删除",
                    cancelLabel = "保留",
                    isDanger = true
                }, ok =>
                {
                    if (!ok) return;
                    SaveSlotCatalog.DeleteSlot(Application.persistentDataPath, delSlot);
                    Refresh();
                    UIManager.Instance?.Get<PauseMenuPanel>()?.Refresh();
                    UIManager.Instance?.Get<MainMenuPanel>()?.Refresh();
                    SetFeedback($"已清空档案槽 {delSlot}", KaogongTheme.GoldInlay);
                });
                return;
            }

            if (id.StartsWith("slot-", StringComparison.Ordinal) && int.TryParse(id.Substring(5), out int slotIdx))
            {
                var summary = _summaries.Find(s => s.slotIndex == slotIdx);
                if (_tab == Tab.Save) HandleSaveSlot(slotIdx, summary);
                else if (_mode == Mode.NewGame) HandleNewGameSlot(slotIdx, summary);
                else HandleLoadSlot(summary);
            }
        }

        void ClearFeedback()
        {
            if (_feedback)
            {
                _feedback.text = string.Empty;
                _feedback.color = KaogongTheme.GoldInlay;
            }
        }

        void SetFeedback(string message, Color color)
        {
            if (!_feedback) return;
            _feedback.text = message ?? string.Empty;
            _feedback.color = color;
        }

        void HandleSaveSlot(int slotIdx, SaveSlotSummary summary)
        {
            var rpg = ResolveRpg();
            if (!rpg)
            {
                SetFeedback("当前不在关卡会话中，无法保存进度", KaogongTheme.Cinnabar);
                return;
            }

            bool isCurrent = ActiveSaveSlotContext.SlotIndex == slotIdx;
            if (summary != null && !summary.isEmpty && !isCurrent)
            {
                string detail = summary.isCorrupted
                    ? $"档案槽 {slotIdx} 存在损坏数据"
                    : $"档案槽 {slotIdx} 已有「{summary.meta?.chapterDisplayName} · {summary.meta?.checkpointDisplayName}」";
                UIManager.Instance?.Confirm(new ConfirmDialogArgs
                {
                    title = $"覆盖档案槽 {slotIdx}",
                    message = $"{detail}，确定将当前进度覆盖写入此槽吗？",
                    confirmLabel = "覆盖保存",
                    cancelLabel = "取消",
                    isDanger = true
                }, ok =>
                {
                    if (ok) ExecuteSaveToSlot(slotIdx);
                });
                return;
            }

            ExecuteSaveToSlot(slotIdx);
        }

        void ExecuteSaveToSlot(int slotIdx)
        {
            var rpg = ResolveRpg();
            if (!rpg) return;
            bool ok = rpg.SaveCheckpointFromMenu(slotIdx, out string msg);
            Refresh();
            UIManager.Instance?.Get<PauseMenuPanel>()?.Refresh();
            UIManager.Instance?.Get<MainMenuPanel>()?.Refresh();
            SetFeedback(msg, ok ? KaogongTheme.JadeAccent : KaogongTheme.Cinnabar);
        }

        void HandleNewGameSlot(int slotIdx, SaveSlotSummary summary)
        {
            if (summary != null && !summary.isEmpty)
            {
                UIManager.Instance?.Confirm(new ConfirmDialogArgs
                {
                    title = $"覆盖档案槽 {slotIdx}",
                    message = $"档案槽 {slotIdx} 已有进度，开始新游戏将覆盖该槽全部存档。是否继续？",
                    confirmLabel = "覆盖并开始",
                    cancelLabel = "取消",
                    isDanger = true
                }, ok =>
                {
                    if (ok) SceneTransitionService.StartNewGame(slotIdx);
                });
                return;
            }
            SceneTransitionService.StartNewGame(slotIdx);
        }

        void HandleLoadSlot(SaveSlotSummary summary)
        {
            if (summary == null || summary.isEmpty || summary.isCorrupted) return;
            if (_inGameplay)
            {
                UIManager.Instance?.Confirm(new ConfirmDialogArgs
                {
                    title = $"载入档案槽 {summary.slotIndex}",
                    message = $"确定载入「{summary.meta?.chapterDisplayName} · {summary.meta?.checkpointDisplayName}」吗？当前未保存进度将被替换。",
                    confirmLabel = "载入",
                    cancelLabel = "取消",
                    isDanger = true
                }, ok =>
                {
                    if (ok) SceneTransitionService.LoadSlot(summary);
                });
                return;
            }
            SceneTransitionService.LoadSlot(summary);
        }

        void ImportLegacy()
        {
            int emptySlot = FindFirstEmptySlot();
            if (emptySlot > 0)
            {
                ExecuteImportToSlot(emptySlot);
                return;
            }

            // 所有 3 个槽位均已占用：绝不静默覆盖，必须先经过模态确认
            UIManager.Instance?.Confirm(new ConfirmDialogArgs
            {
                title = "覆盖导入历史旧档",
                message = "三处档案槽均已有进度。是否永久覆盖「档案槽 1」并导入本地历史旧档？",
                confirmLabel = "覆盖槽 1 并导入",
                cancelLabel = "取消",
                isDanger = true
            }, ok =>
            {
                if (ok) ExecuteImportToSlot(1);
            });
        }

        void ExecuteImportToSlot(int targetSlot)
        {
            if (SaveSlotCatalog.ImportLegacyToSlot(Application.persistentDataPath, targetSlot, UnityRpgSaveJson.Instance, CampaignSceneCatalog.ResolveChapter, out string reason))
            {
                if (_feedback) _feedback.text = $"已将历史旧档复制导入至档案槽 {targetSlot}";
                Refresh();
            }
            else if (_feedback)
            {
                _feedback.text = reason;
            }
        }
    }
}
