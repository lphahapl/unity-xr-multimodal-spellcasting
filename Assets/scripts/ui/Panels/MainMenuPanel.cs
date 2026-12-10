using System;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>独立 VR 主菜单面板（继承 UIBase）：继续游戏、开始新游戏、读档/章节、设置、退出与律度概览。</summary>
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
        Text _summaryBody;
        Text _statusLine;
        RectTransform _vitalGroup;
        KaogongMiniGauge _hpGauge;
        KaogongMiniGauge _mpGauge;
        readonly Image[] _leafChips = new Image[5];
        readonly Text[] _leafChipLabels = new Text[5];
        SaveSlotSummary _mostRecent;

        protected override void OnBuild()
        {
            ClearTargets();
            _panelRoot = KaogongUIWidgetFactory.CreatePanelCanvas(transform, "主菜单画布", Width, Height, (int)Layer * 10, 0.00084f, out _canvasGroup);
            viewRoot = _panelRoot.gameObject;
            KaogongUIWidgetFactory.AddPlate(_panelRoot, Width, Height);

            KaogongUIWidgetFactory.AddText("主标题", _panelRoot, 380f, 76f, 620f, 76f, "考 工 律 度", 54, TextAnchor.MiddleLeft, KaogongTheme.JadeWarm);
            KaogongUIWidgetFactory.AddText("副题", _panelRoot, 960f, 80f, 460f, 44f, "先秦墨家 · 律度量衡", 24, TextAnchor.MiddleRight, KaogongTheme.GoldInlay);
            KaogongUIWidgetFactory.AddDivider("顶分割线", _panelRoot, Width * 0.5f, 134f, Width - 120f);

            float btnX = 330f;
            float btnW = 500f;
            _continueBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "continue", btnX, 232f, btnW, 108f, "继续游戏", "未检测到最近档案", 32, KaogongButtonStyle.Primary);
            _newBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "new-game", btnX, 360f, btnW, 92f, "开始新游戏", "第一章 · 山间校院", 30, KaogongButtonStyle.Normal);
            var loadBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "load", btnX, 472f, btnW, 92f, "读取存档 / 章节", "三档案槽与章节直达", 30, KaogongButtonStyle.Normal);
            var setBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "settings", btnX, 584f, btnW, 92f, "系统设置", "移动、音画、术法与校准", 30, KaogongButtonStyle.Normal);
            var quitBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "quit", btnX, 696f, btnW, 92f, "退出游戏", null, 30, KaogongButtonStyle.Danger);

            RegisterTarget("continue", _continueBtn.rect, _continueBtn);
            RegisterTarget("new-game", _newBtn.rect, _newBtn);
            RegisterTarget("load", loadBtn.rect, loadBtn);
            RegisterTarget("settings", setBtn.rect, setBtn);
            RegisterTarget("quit", quitBtn.rect, quitBtn);

            // 右翼律度档案概览牌
            var rightCard = KaogongUIWidgetFactory.NewRect("律度概览牌", _panelRoot, 920f, 464f, 560f, 556f);
            KaogongUIWidgetFactory.AddPlate(rightCard, 560f, 556f, jadeStyle: true, ppuMultiplier: 1.5f);
            _summaryTitle = KaogongUIWidgetFactory.AddText("概览标题", rightCard, 280f, 58f, 480f, 50f, "律度档案概览", 32, TextAnchor.MiddleCenter, KaogongTheme.InkOnJade);
            _summaryBody = KaogongUIWidgetFactory.AddText("概览正文", rightCard, 280f, 198f, 460f, 196f, "", 24, TextAnchor.UpperLeft, KaogongTheme.InkOnJade);
            _summaryBody.lineSpacing = 1.32f;

            _vitalGroup = KaogongUIWidgetFactory.NewRect("状态条组", rightCard, 280f, 396f, 470f, 178f);
            _hpGauge = KaogongUIWidgetFactory.AddMiniGauge("气血条", _vitalGroup, "气血", 235f, 26f, 460f, KaogongTheme.Cinnabar, KaogongTheme.InkOnJade);
            _mpGauge = KaogongUIWidgetFactory.AddMiniGauge("度力条", _vitalGroup, "度力", 235f, 70f, 460f, new Color(0.16f, 0.56f, 0.45f, 1f), KaogongTheme.InkOnJade);

            KaogongUIWidgetFactory.AddText("铜叶题签", _vitalGroup, 62f, 128f, 110f, 38f, "五叶印信", 21, TextAnchor.MiddleLeft, KaogongTheme.InkOnJade);
            for (int i = 0; i < 5; i++)
            {
                float cx = 152f + i * 66f;
                var chip = KaogongUIWidgetFactory.AddSolid($"铜叶_{LeafLabels[i]}", _vitalGroup, cx, 128f, 54f, 42f, KaogongTheme.SlatePanel);
                var lbl = KaogongUIWidgetFactory.AddText("字", chip.rectTransform, 27f, 21f, 50f, 38f, LeafLabels[i], 22, TextAnchor.MiddleCenter, KaogongTheme.SilkMuted);
                _leafChips[i] = chip;
                _leafChipLabels[i] = lbl;
            }

            _statusLine = KaogongUIWidgetFactory.AddText("底部提示", _panelRoot, 475f, 816f, 830f, 44f,
                "抬起右手腕射线指向圭牌，轻捏拇食指确认（桌面可用鼠标）", 22, TextAnchor.MiddleLeft, KaogongTheme.SilkMuted);
            var recenterBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "recenter", 1096f, 816f, 210f, 58f, "重定位界面", null, 23, KaogongButtonStyle.Tab);
            RegisterTarget("recenter", recenterBtn.rect, recenterBtn);
        }

        protected override void OnShow(object args) => Refresh();

        public override void Refresh()
        {
            if (!_built) return;
            _mostRecent = SaveSlotCatalog.FindMostRecentValidSlot(
                Application.persistentDataPath,
                UnityRpgSaveJson.Instance,
                CampaignSceneCatalog.ResolveChapter);

            bool canContinue = _mostRecent != null && _mostRecent.meta != null;
            SetTargetInteractable("continue", canContinue);
            _continueBtn.SetStyle(canContinue ? KaogongButtonStyle.Primary : KaogongButtonStyle.Normal);
            _continueBtn.SetSelected(canContinue);
            _newBtn.SetStyle(canContinue ? KaogongButtonStyle.Normal : KaogongButtonStyle.Primary);

            if (canContinue)
            {
                var m = _mostRecent.meta;
                _continueBtn.caption.text = $"槽{m.slotIndex} · {m.chapterDisplayName} · {m.checkpointDisplayName}";
                string timeStr = m.savedUtcTicks > 0
                    ? new DateTime(m.savedUtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                    : "未知时间";
                _summaryTitle.text = $"最近档案 · 槽 {m.slotIndex}";
                _summaryBody.text =
                    $"章节：{m.chapterDisplayName}\n" +
                    $"落点：{m.checkpointDisplayName}\n" +
                    $"已解术法：{m.unlockedSkillCount} 项\n" +
                    $"保存时间：{timeStr}";

                if (_vitalGroup) _vitalGroup.gameObject.SetActive(true);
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
                var legacy = SaveSlotCatalog.DetectLegacySave(
                    Application.persistentDataPath,
                    UnityRpgSaveJson.Instance,
                    CampaignSceneCatalog.ResolveChapter);
                _summaryTitle.text = "尚未立卷";
                _summaryBody.text = legacy != null
                    ? $"检测到本地历史旧档（{legacy.meta?.chapterDisplayName ?? "旧进度"}）。\n\n可进入「读取存档 / 章节」将其导入至任意档案槽，或直接点击「开始新游戏」启程。"
                    : "当前三处档案卷轴均为空置。\n\n点击左侧「开始新游戏」将从《第一章 · 山间校院》三进学宫正式启程。";
                if (_vitalGroup) _vitalGroup.gameObject.SetActive(false);
            }
        }

        protected override void OnTargetActivated(string id)
        {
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
