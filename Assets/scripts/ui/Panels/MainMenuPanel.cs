using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>独立 VR 主菜单面板（继承 UIBase）：继续游戏、开始新游戏、直览三处存档槽、档案管理/章节、设置、退出与律度概览。</summary>
    public sealed class MainMenuPanel : UIBase
    {
        const float Width = 1280f;
        const float Height = 880f;
        static readonly string[] LeafLabels = { "规", "矩", "律", "准", "绳" };

        public override UILayer Layer => UILayer.SystemMenu;
        public override bool AllowBackDismiss => false;

        KaogongButtonWidget _continueBtn;
        KaogongButtonWidget _newBtn;
        Text _summaryTitle;
        Text _emptyHint;
        Text _statusLine;
        RectTransform _vitalGroup;
        KaogongMiniGauge _hpGauge;
        KaogongMiniGauge _mpGauge;
        readonly KaogongButtonWidget[] _slotButtons = new KaogongButtonWidget[SaveSlotCatalog.SlotCount];
        readonly Image[] _leafChips = new Image[5];
        readonly Text[] _leafChipLabels = new Text[5];
        List<SaveSlotSummary> _slots = new();
        SaveSlotSummary _mostRecent;

        protected override void OnBuild()
        {
            ClearTargets();
            _panelRoot = KaogongUIWidgetFactory.CreatePanelCanvas(transform, "主菜单画布", Width, Height, (int)Layer * 10, 0.00084f, out _canvasGroup);
            viewRoot = _panelRoot.gameObject;
            KaogongUIWidgetFactory.AddPlate(_panelRoot, Width, Height);

            KaogongUIWidgetFactory.AddText("主标题", _panelRoot, 390f, 78f, 620f, 74f, "考 工 律 度", 54, TextAnchor.MiddleLeft, KaogongTheme.JadeWarm);
            KaogongUIWidgetFactory.AddText("副题", _panelRoot, 956f, 80f, 440f, 44f, "先秦墨家 · 律度量衡", 24, TextAnchor.MiddleRight, KaogongTheme.GoldInlay);
            KaogongUIWidgetFactory.AddDivider("顶分割线", _panelRoot, Width * 0.5f, 132f, Width - 130f);

            float btnX = 335f;
            float btnW = 470f;
            _continueBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "continue", btnX, 228f, btnW, 104f, "继续游戏", "未检测到最近档案", 32, KaogongButtonStyle.Primary);
            _newBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "new-game", btnX, 352f, btnW, 90f, "开始新游戏", "第一章 · 山间校院", 30, KaogongButtonStyle.Normal);
            var loadBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "load", btnX, 460f, btnW, 90f, "档案管理 / 章节", "删档、导入旧档与章节直达", 29, KaogongButtonStyle.Normal);
            var setBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "settings", btnX, 568f, btnW, 90f, "系统设置", "移动、音画、术法与校准", 30, KaogongButtonStyle.Normal);
            var quitBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "quit", btnX, 676f, btnW, 90f, "退出游戏", null, 30, KaogongButtonStyle.Danger);

            RegisterTarget("continue", _continueBtn.rect, _continueBtn);
            RegisterTarget("new-game", _newBtn.rect, _newBtn);
            RegisterTarget("load", loadBtn.rect, loadBtn);
            RegisterTarget("settings", setBtn.rect, setBtn);
            RegisterTarget("quit", quitBtn.rect, quitBtn);

            // 右翼律度卷宗卡片：直接展示 3 处可交互档案槽 + 最近档位气血/度力/五叶状态
            var rightCard = KaogongUIWidgetFactory.NewRect("律度概览牌", _panelRoot, 918f, 450f, 564f, 560f);
            KaogongUIWidgetFactory.AddPlate(rightCard, 564f, 560f, jadeStyle: true, ppuMultiplier: 1.85f);
            _summaryTitle = KaogongUIWidgetFactory.AddText("概览标题", rightCard, 282f, 48f, 480f, 44f, "律度卷宗 · 三处档案槽", 29, TextAnchor.MiddleCenter, KaogongTheme.InkOnJade);

            for (int i = 0; i < SaveSlotCatalog.SlotCount; i++)
            {
                int slotNum = i + 1;
                float slotY = 132f + i * 114f;
                var slotBtn = KaogongUIWidgetFactory.AddButton(rightCard, $"main-slot-{slotNum}", 282f, slotY, 484f, 102f, $"档案槽 {slotNum} · 空置", "点击直接开启《第一章 · 山间校院》", 25, KaogongButtonStyle.Normal);
                _slotButtons[i] = slotBtn;
                RegisterTarget(slotBtn.id, slotBtn.rect, slotBtn);
            }

            _vitalGroup = KaogongUIWidgetFactory.NewRect("状态条组", rightCard, 282f, 474f, 484f, 96f);
            _hpGauge = KaogongUIWidgetFactory.AddMiniGauge("气血条", _vitalGroup, "气血", 242f, 18f, 470f, KaogongTheme.Cinnabar, KaogongTheme.InkOnJade);
            _mpGauge = KaogongUIWidgetFactory.AddMiniGauge("度力条", _vitalGroup, "度力", 242f, 50f, 470f, new Color(0.16f, 0.56f, 0.45f, 1f), KaogongTheme.InkOnJade);

            KaogongUIWidgetFactory.AddText("铜叶题签", _vitalGroup, 62f, 82f, 110f, 32f, "五叶印信", 20, TextAnchor.MiddleLeft, KaogongTheme.InkOnJade);
            for (int i = 0; i < 5; i++)
            {
                float cx = 158f + i * 62f;
                var chip = KaogongUIWidgetFactory.AddSolid($"铜叶_{LeafLabels[i]}", _vitalGroup, cx, 82f, 50f, 32f, KaogongTheme.SlatePanel);
                var lbl = KaogongUIWidgetFactory.AddText("字", chip.rectTransform, 25f, 16f, 46f, 30f, LeafLabels[i], 20, TextAnchor.MiddleCenter, KaogongTheme.SilkMuted);
                _leafChips[i] = chip;
                _leafChipLabels[i] = lbl;
            }

            _emptyHint = KaogongUIWidgetFactory.AddText("空槽提示", rightCard, 282f, 470f, 476f, 76f,
                "可直接点击上方任意空槽启程，或点击左侧「档案管理 / 章节」直达章节", 21, TextAnchor.MiddleCenter, KaogongTheme.InkOnJade);
            _emptyHint.lineSpacing = 1.25f;

            KaogongUIWidgetFactory.AddDivider("底分割线", _panelRoot, Width * 0.5f, 750f, Width - 130f);
            _statusLine = KaogongUIWidgetFactory.AddText("底部提示", _panelRoot, 468f, 798f, 740f, 44f,
                "抬起右手腕射线指向圭牌，轻捏拇食指确认（桌面可用鼠标）", 22, TextAnchor.MiddleLeft, KaogongTheme.SilkMuted);
            var recenterBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "recenter", 1074f, 798f, 200f, 58f, "重定位界面", null, 23, KaogongButtonStyle.Tab);
            RegisterTarget("recenter", recenterBtn.rect, recenterBtn);
        }

        protected override void OnShow(object args) => Refresh();

        public override void Refresh()
        {
            if (!_built) return;
            _slots = SaveSlotCatalog.ListSlots(
                Application.persistentDataPath,
                UnityRpgSaveJson.Instance,
                CampaignSceneCatalog.ResolveChapter);
            var legacy = SaveSlotCatalog.DetectLegacySave(
                Application.persistentDataPath,
                UnityRpgSaveJson.Instance,
                CampaignSceneCatalog.ResolveChapter);
            RefreshView(legacy);
        }

        internal void SetSlotsForTest(List<SaveSlotSummary> slots, SaveSlotSummary legacy = null)
        {
            EnsureBuilt();
            _slots = slots ?? new List<SaveSlotSummary>();
            RefreshView(legacy);
        }

        void RefreshView(SaveSlotSummary legacy)
        {
            _mostRecent = null;
            for (int i = 0; i < _slots.Count; i++)
            {
                var slot = _slots[i];
                if (slot == null || slot.isEmpty || slot.isCorrupted || slot.meta == null) continue;
                if (_mostRecent == null || slot.meta.savedUtcTicks > _mostRecent.meta.savedUtcTicks)
                    _mostRecent = slot;
            }

            bool canContinue = _mostRecent != null && _mostRecent.meta != null;
            SetTargetInteractable("continue", canContinue);
            _continueBtn.SetStyle(canContinue ? KaogongButtonStyle.Primary : KaogongButtonStyle.Normal);
            _continueBtn.SetSelected(canContinue);
            _newBtn.SetStyle(canContinue ? KaogongButtonStyle.Normal : KaogongButtonStyle.Primary);

            for (int i = 0; i < SaveSlotCatalog.SlotCount; i++)
            {
                int slotNum = i + 1;
                var summary = i < _slots.Count ? _slots[i] : null;
                var btn = _slotButtons[i];
                if (btn == null) continue;

                SetTargetInteractable(btn.id, true);
                if (summary == null || summary.isEmpty)
                {
                    btn.SetStyle(KaogongButtonStyle.Normal);
                    btn.SetSelected(false);
                    btn.label.text = $"档案槽 {slotNum} · 空置";
                    btn.caption.text = "点击直接在此槽开启第一章";
                }
                else if (summary.isCorrupted)
                {
                    btn.SetStyle(KaogongButtonStyle.Danger);
                    btn.SetSelected(false);
                    btn.label.text = $"档案槽 {slotNum} · 数据受损";
                    btn.caption.text = "点击前往档案管理清理或覆盖";
                }
                else
                {
                    var m = summary.meta;
                    bool isRecent = canContinue && _mostRecent.slotIndex == slotNum;
                    string dt = m.savedUtcTicks > 0
                        ? new DateTime(m.savedUtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm")
                        : "未知";
                    btn.SetStyle(isRecent ? KaogongButtonStyle.Primary : KaogongButtonStyle.Normal);
                    btn.SetSelected(isRecent);
                    btn.label.text = isRecent
                        ? $"档案槽 {slotNum} · {m.chapterDisplayName} [最近]"
                        : $"档案槽 {slotNum} · {m.chapterDisplayName}";
                    btn.caption.text = $"{m.checkpointDisplayName} ｜ 血{Mathf.CeilToInt(m.health)} 度{Mathf.CeilToInt(m.mana)} ｜ {dt}";
                }
            }

            if (canContinue)
            {
                var m = _mostRecent.meta;
                _continueBtn.caption.text = $"槽{m.slotIndex} · {m.chapterDisplayName} · {m.checkpointDisplayName}";
                _summaryTitle.text = $"律度卷宗 · 最近槽 {m.slotIndex}";
                if (_vitalGroup) _vitalGroup.gameObject.SetActive(true);
                if (_emptyHint) _emptyHint.gameObject.SetActive(false);

                float maxHp = Mathf.Max(1f, m.maxHealth);
                float maxMp = Mathf.Max(1f, m.maxMana);
                _hpGauge?.SetNormalized(m.health / maxHp, $"{Mathf.CeilToInt(m.health)}/{Mathf.CeilToInt(maxHp)}");
                _mpGauge?.SetNormalized(m.mana / maxMp, $"{Mathf.CeilToInt(m.mana)}/{Mathf.CeilToInt(maxMp)}");

                int leaves = Mathf.Clamp(m.collectedLeafCount, 0, 5);
                for (int i = 0; i < 5; i++)
                {
                    bool active = i < leaves;
                    if (_leafChips[i])
                        _leafChips[i].color = active ? KaogongTheme.BronzeAged : new Color(0.14f, 0.16f, 0.16f, 0.72f);
                    if (_leafChipLabels[i])
                        _leafChipLabels[i].color = active ? KaogongTheme.GoldInlay : KaogongTheme.SilkMuted;
                }
            }
            else
            {
                _continueBtn.caption.text = "暂无可用档案";
                _summaryTitle.text = "律度卷宗 · 三处档案槽";
                if (_vitalGroup) _vitalGroup.gameObject.SetActive(false);
                if (_emptyHint)
                {
                    _emptyHint.gameObject.SetActive(true);
                    _emptyHint.text = legacy != null
                        ? $"检测到本地历史旧档（{legacy.meta?.chapterDisplayName ?? "旧进度"}），可进「档案管理」导入或点击上方空槽新开"
                        : "可直接点击上方任意空槽启程，或点击左侧「档案管理 / 章节」直达章节";
                }
            }
        }

        protected override void OnTargetActivated(string id)
        {
            if (id.StartsWith("main-slot-", StringComparison.Ordinal) &&
                int.TryParse(id.Substring("main-slot-".Length), out int slotIdx))
            {
                var summary = _slots.Find(s => s != null && s.slotIndex == slotIdx);
                if (summary != null && !summary.isEmpty && !summary.isCorrupted)
                    SceneTransitionService.LoadSlot(summary);
                else if (summary != null && summary.isCorrupted)
                    UIManager.Instance?.Open<SaveSlotPanel>(SaveSlotPanel.Mode.LoadAndChapter);
                else
                    SceneTransitionService.StartNewGame(slotIdx);
                return;
            }

            switch (id)
            {
                case "continue":
                    if (_mostRecent != null) SceneTransitionService.LoadSlot(_mostRecent);
                    break;
                case "new-game":
                    UIManager.Instance?.Open<SaveSlotPanel>(SaveSlotPanel.Mode.NewGame);
                    break;
                case "load":
                    UIManager.Instance?.Open<SaveSlotPanel>(SaveSlotPanel.Mode.LoadAndChapter);
                    break;
                case "settings":
                    UIManager.Instance?.Open<SettingsPanel>(false);
                    break;
                case "recenter":
                    UIManager.Instance?.RecenterTopPanel();
                    break;
                case "quit":
                    UIManager.Instance?.Confirm(new ConfirmDialogArgs
                    {
                        title = "退出《考工律度》",
                        message = "确定要退出游戏吗？",
                        confirmLabel = "退出",
                        cancelLabel = "留下",
                        isDanger = true
                    }, confirmed =>
                    {
                        if (confirmed) SceneTransitionService.QuitApplication();
                    });
                    break;
            }
        }
    }
}
