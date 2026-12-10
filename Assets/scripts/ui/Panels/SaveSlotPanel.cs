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
        public enum Mode { LoadAndChapter, NewGame }
        enum Tab { Slots, Chapters }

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

            _title = KaogongUIWidgetFactory.AddText("标题", _panelRoot, 280f, 66f, 440f, 56f, "读取存档", 38, TextAnchor.MiddleLeft, KaogongTheme.JadeWarm);
            _tabSlots = KaogongUIWidgetFactory.AddButton(_panelRoot, "tab-slots", 700f, 66f, 210f, 64f, "档案槽位", null, 25, KaogongButtonStyle.Tab);
            _tabChapters = KaogongUIWidgetFactory.AddButton(_panelRoot, "tab-chapters", 940f, 66f, 210f, 64f, "章节直达", null, 25, KaogongButtonStyle.Tab);
            RegisterTarget("tab-slots", _tabSlots.rect, _tabSlots);
            RegisterTarget("tab-chapters", _tabChapters.rect, _tabChapters);

            KaogongUIWidgetFactory.AddDivider("顶分界", _panelRoot, Width * 0.5f, 118f, Width - 110f);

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
            _legacyImportBtn = KaogongUIWidgetFactory.AddButton(_slotsGroup, "import-legacy", 560f, 502f, 1060f, 72f, "导入本地历史旧档至档案槽", null, 24, KaogongButtonStyle.Normal);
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

            KaogongUIWidgetFactory.AddDivider("底分界", _panelRoot, Width * 0.5f, 722f, Width - 110f);
            _feedback = KaogongUIWidgetFactory.AddText("提示", _panelRoot, 440f, 788f, 720f, 52f, "", 23, TextAnchor.MiddleLeft, KaogongTheme.GoldInlay);
            var backBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "back", 1040f, 788f, 220f, 76f, "返回", null, 28, KaogongButtonStyle.Normal);
            RegisterTarget("back", backBtn.rect, backBtn);
        }

        protected override void OnShow(object args)
        {
            _inGameplay = ResolveRpg() != null;
            _mode = args is Mode m ? m : Mode.LoadAndChapter;
            _tab = Tab.Slots;
            if (_feedback) _feedback.text = string.Empty;
            Refresh();
        }

        public override void Refresh()
        {
            if (!_built) return;
            _summaries = SaveSlotCatalog.ListSlots(Application.persistentDataPath, UnityRpgSaveJson.Instance, CampaignSceneCatalog.ResolveChapter);
            _legacy = SaveSlotCatalog.DetectLegacySave(Application.persistentDataPath, UnityRpgSaveJson.Instance, CampaignSceneCatalog.ResolveChapter);
            RefreshViewFromData();
        }

        internal void SetSummariesForTest(List<SaveSlotSummary> summaries, SaveSlotSummary legacy = null)
        {
            EnsureBuilt();
            _mode = Mode.LoadAndChapter;
            _tab = Tab.Slots;
            _summaries = summaries ?? new List<SaveSlotSummary>();
            _legacy = legacy;
            RefreshViewFromData();
        }

        void RefreshViewFromData()
        {
            _title.text = _mode == Mode.NewGame ? "选择存档槽 · 开始新游戏" : "读取存档 / 章节选择";
            _tabChapters.rect.gameObject.SetActive(_mode == Mode.LoadAndChapter);
            SetTargetInteractable("tab-chapters", _mode == Mode.LoadAndChapter);
            if (_mode == Mode.NewGame) _tab = Tab.Slots;

            _tabSlots.SetSelected(_tab == Tab.Slots);
            _tabChapters.SetSelected(_tab == Tab.Chapters);
            _slotsGroup.gameObject.SetActive(_tab == Tab.Slots);
            _chaptersGroup.gameObject.SetActive(_tab == Tab.Chapters);

            int activeSlot = ActiveSaveSlotContext.SlotIndex;
            int firstEmpty = FindFirstEmptySlot();

            for (int i = 0; i < SaveSlotCatalog.SlotCount; i++)
            {
                var summary = i < _summaries.Count ? _summaries[i] : null;
                var btn = _slotButtons[i];
                var del = _deleteButtons[i];
                int slotNum = i + 1;
                bool isCurrent = _inGameplay && activeSlot == slotNum;
                string activeTag = isCurrent ? " [当前使用]" : string.Empty;

                if (summary == null || summary.isEmpty)
                {
                    btn.SetStyle(KaogongButtonStyle.Normal);
                    btn.SetSelected(false);
                    btn.label.text = $"档案槽 {slotNum} · 空置";
                    btn.caption.text = _mode == Mode.NewGame ? "点击在此槽开始新游戏" : "暂无进度";
                    SetTargetInteractable(btn.id, _mode == Mode.NewGame);
                    del.rect.gameObject.SetActive(false);
                    SetTargetInteractable(del.id, false);
                }
                else if (summary.isCorrupted)
                {
                    btn.SetStyle(KaogongButtonStyle.Danger);
                    btn.SetSelected(false);
                    btn.label.text = $"档案槽 {slotNum} · 数据受损{activeTag}";
                    btn.caption.text = summary.diagnostic ?? "校验未通过（建议删除或新开）";
                    SetTargetInteractable(btn.id, _mode == Mode.NewGame);
                    del.rect.gameObject.SetActive(true);
                    SetTargetInteractable(del.id, true);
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
                    btn.caption.text = $"{m.checkpointDisplayName} ｜ 血{Mathf.CeilToInt(m.health)} 度{Mathf.CeilToInt(m.mana)} ｜ 铜叶{m.collectedLeafCount} ｜ {dt}";
                    SetTargetInteractable(btn.id, true);
                    del.rect.gameObject.SetActive(true);
                    SetTargetInteractable(del.id, true);
                }
            }

            bool showLegacy = _legacy != null && _tab == Tab.Slots && _mode == Mode.LoadAndChapter;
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
            if (id == "tab-slots") { _tab = Tab.Slots; Refresh(); return; }
            if (id == "tab-chapters") { _tab = Tab.Chapters; Refresh(); return; }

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
                    if (_feedback) _feedback.text = $"已清空档案槽 {delSlot}";
                    Refresh();
                });
                return;
            }

            if (id.StartsWith("slot-", StringComparison.Ordinal) && int.TryParse(id.Substring(5), out int slotIdx))
            {
                var summary = _summaries.Find(s => s.slotIndex == slotIdx);
                if (_mode == Mode.NewGame) HandleNewGameSlot(slotIdx, summary);
                else HandleLoadSlot(summary);
            }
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
