using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 统一系统设置面板（继承 UIBase）：
    /// 完整收拢原准望匣的探索移动 / 战斗移动 / 轻辅助瞄准，并扩展音画分轨、字幕与 VR 舒适校准。
    /// </summary>
    public sealed class SettingsPanel : UIBase
    {
        enum Tab { Movement, Audio, Skill, Device }

        const float Width = 1280f;
        const float Height = 880f;

        public override UILayer Layer => UILayer.SystemMenu;
        public override bool BlocksLowerLayers => true;
        public override bool PausesWorld => ResolveRpg() != null;

        Tab _tab = Tab.Movement;
        Text _feedback;
        Text _pageHeader;

        readonly Dictionary<Tab, KaogongButtonWidget> _tabButtons = new();
        RectTransform _movePage, _audioPage, _skillPage, _devicePage;

        // 移动与舒适页
        KaogongButtonWidget _exploreBtn, _combatBtn, _hitVignetteBtn;
        KaogongStepperWidget _heightStepper, _vistaTurnStepper;

        // 音画与字幕页
        KaogongStepperWidget _masterStepper, _musicStepper, _sfxStepper, _voiceStepper;
        KaogongButtonWidget _subtitlesBtn, _subtitleSizeBtn;

        // 术法与辅助页
        KaogongButtonWidget _aimAssistBtn, _rightStatusBtn, _sealHintsBtn, _voiceCastBtn;

        // 设备与校准页
        KaogongButtonWidget _recenterBtn, _retryMicBtn;

        static LinearRpgController ResolveRpg() =>
            LinearRpgController.ActiveInstance ?? UnityEngine.Object.FindFirstObjectByType<LinearRpgController>();

        protected override void OnBuild()
        {
            ClearTargets();
            _panelRoot = KaogongUIWidgetFactory.CreatePanelCanvas(transform, "系统设置画布", Width, Height, (int)Layer * 10 + 3, 0.00080f, out _canvasGroup);
            viewRoot = _panelRoot.gameObject;
            KaogongUIWidgetFactory.AddPlate(_panelRoot, Width, Height);

            KaogongUIWidgetFactory.AddText("标题", _panelRoot, 260f, 66f, 380f, 56f, "系统设置", 40, TextAnchor.MiddleLeft, KaogongTheme.JadeWarm);
            KaogongUIWidgetFactory.AddText("副题", _panelRoot, 960f, 66f, 520f, 44f, "修改即时生效并自动保存至本机", 23, TextAnchor.MiddleRight, KaogongTheme.SilkMuted);
            KaogongUIWidgetFactory.AddDivider("顶分割", _panelRoot, Width * 0.5f, 114f, Width - 110f);

            // 左 4 页签
            AddTab(Tab.Movement, "tab-move", "移动与舒适", 210f);
            AddTab(Tab.Audio, "tab-audio", "音画与字幕", 320f);
            AddTab(Tab.Skill, "tab-skill", "术法与辅助", 430f);
            AddTab(Tab.Device, "tab-device", "校准与音频设备", 540f);

            float rightX = 810f;
            float rowW = 760f;
            KaogongUIWidgetFactory.AddInsetCard("设置内容底框", _panelRoot, rightX, 425f, 836f, 560f);
            _pageHeader = KaogongUIWidgetFactory.AddText("页标题", _panelRoot, rightX, 174f, 760f, 38f, "移动与舒适 · 操控与防晕", 24, TextAnchor.MiddleLeft, KaogongTheme.GoldInlay);
            KaogongUIWidgetFactory.AddSolid("页标题细线", _panelRoot, rightX, 200f, 760f, 2f,
                new Color(KaogongTheme.BronzeAged.r, KaogongTheme.BronzeAged.g, KaogongTheme.BronzeAged.b, 0.45f));

            // 页 1：移动与舒适
            _movePage = KaogongUIWidgetFactory.NewRect("移动与舒适页", _panelRoot, rightX, 462f, 820f, 500f);
            _exploreBtn = KaogongUIWidgetFactory.AddButton(_movePage, "explore-mode", 410f, 54f, rowW, 76f, "探索移动", null, 27, KaogongButtonStyle.Normal);
            _combatBtn = KaogongUIWidgetFactory.AddButton(_movePage, "combat-mode", 410f, 144f, rowW, 76f, "战斗移动", null, 27, KaogongButtonStyle.Normal);
            _hitVignetteBtn = KaogongUIWidgetFactory.AddButton(_movePage, "hit-vignette", 410f, 234f, rowW, 72f, "受击视野提示", null, 27, KaogongButtonStyle.Normal);
            _heightStepper = KaogongUIWidgetFactory.AddStepperRow(_movePage, "身高偏移补偿", "height-minus", "height-plus", 410f, 326f, rowW, out var hMinus, out var hPlus);
            _vistaTurnStepper = KaogongUIWidgetFactory.AddStepperRow(_movePage, "握拳转视角灵敏度", "vista-turn-minus", "vista-turn-plus", 410f, 414f, rowW, out var vTurnMinus, out var vTurnPlus);
            RegisterTarget("explore-mode", _exploreBtn.rect, _exploreBtn);
            RegisterTarget("combat-mode", _combatBtn.rect, _combatBtn);
            RegisterTarget("hit-vignette", _hitVignetteBtn.rect, _hitVignetteBtn);
            RegisterTarget("height-minus", hMinus.rect, hMinus);
            RegisterTarget("height-plus", hPlus.rect, hPlus);
            RegisterTarget("vista-turn-minus", vTurnMinus.rect, vTurnMinus);
            RegisterTarget("vista-turn-plus", vTurnPlus.rect, vTurnPlus);

            // 页 2：音画与字幕
            _audioPage = KaogongUIWidgetFactory.NewRect("音画与字幕页", _panelRoot, rightX, 462f, 820f, 500f);
            _masterStepper = KaogongUIWidgetFactory.AddStepperRow(_audioPage, "主音量", "master-minus", "master-plus", 410f, 54f, rowW, out var mMinus, out var mPlus);
            _musicStepper = KaogongUIWidgetFactory.AddStepperRow(_audioPage, "背景音乐音量", "music-minus", "music-plus", 410f, 134f, rowW, out var muMinus, out var muPlus);
            _sfxStepper = KaogongUIWidgetFactory.AddStepperRow(_audioPage, "音效与环境音量", "sfx-minus", "sfx-plus", 410f, 214f, rowW, out var sMinus, out var sPlus);
            _voiceStepper = KaogongUIWidgetFactory.AddStepperRow(_audioPage, "旁白语音音量", "voice-minus", "voice-plus", 410f, 294f, rowW, out var vMinus, out var vPlus);
            _subtitlesBtn = KaogongUIWidgetFactory.AddButton(_audioPage, "subtitles", 220f, 406f, 360f, 84f, "字幕显示", null, 26, KaogongButtonStyle.Normal);
            _subtitleSizeBtn = KaogongUIWidgetFactory.AddButton(_audioPage, "subtitle-size", 600f, 406f, 360f, 84f, "字幕字号", null, 26, KaogongButtonStyle.Normal);
            RegisterTarget("master-minus", mMinus.rect, mMinus); RegisterTarget("master-plus", mPlus.rect, mPlus);
            RegisterTarget("music-minus", muMinus.rect, muMinus); RegisterTarget("music-plus", muPlus.rect, muPlus);
            RegisterTarget("sfx-minus", sMinus.rect, sMinus); RegisterTarget("sfx-plus", sPlus.rect, sPlus);
            RegisterTarget("voice-minus", vMinus.rect, vMinus); RegisterTarget("voice-plus", vPlus.rect, vPlus);
            RegisterTarget("subtitles", _subtitlesBtn.rect, _subtitlesBtn);
            RegisterTarget("subtitle-size", _subtitleSizeBtn.rect, _subtitleSizeBtn);

            // 页 3：术法与辅助
            _skillPage = KaogongUIWidgetFactory.NewRect("术法与辅助页", _panelRoot, rightX, 462f, 820f, 500f);
            _aimAssistBtn = KaogongUIWidgetFactory.AddButton(_skillPage, "aim-assist", 410f, 70f, rowW, 88f, "轻辅助瞄准", "轻微修正远距离术法抛投指向", 28, KaogongButtonStyle.Normal);
            _rightStatusBtn = KaogongUIWidgetFactory.AddButton(_skillPage, "right-status", 410f, 180f, rowW, 88f, "抬右手术法快览", "抬起右手掌心朝己查看当前就绪术法", 28, KaogongButtonStyle.Normal);
            _sealHintsBtn = KaogongUIWidgetFactory.AddButton(_skillPage, "seal-hints", 410f, 290f, rowW, 88f, "结印候选提示卡", "结印时显示接下来的可能印序", 28, KaogongButtonStyle.Normal);
            _voiceCastBtn = KaogongUIWidgetFactory.AddButton(_skillPage, "voice-cast", 410f, 400f, rowW, 88f, "离线语音口令施法", "支持中文口令召剑、唤火或取消", 28, KaogongButtonStyle.Normal);
            RegisterTarget("aim-assist", _aimAssistBtn.rect, _aimAssistBtn);
            RegisterTarget("right-status", _rightStatusBtn.rect, _rightStatusBtn);
            RegisterTarget("seal-hints", _sealHintsBtn.rect, _sealHintsBtn);
            RegisterTarget("voice-cast", _voiceCastBtn.rect, _voiceCastBtn);

            // 页 4：设备与校准
            _devicePage = KaogongUIWidgetFactory.NewRect("设备校准页", _panelRoot, rightX, 462f, 820f, 500f);
            _recenterBtn = KaogongUIWidgetFactory.AddButton(_devicePage, "recenter", 410f, 110f, rowW, 96f, "重置正前方朝向", "将当前头显方向重新设为系统正前参考并置中面板", 28, KaogongButtonStyle.Primary);
            _retryMicBtn = KaogongUIWidgetFactory.AddButton(_devicePage, "retry-mic", 410f, 236f, rowW, 96f, "重试麦克风采集", "授权麦克风或恢复断连后可点此重新启用语音识别", 28, KaogongButtonStyle.Normal);
            RegisterTarget("recenter", _recenterBtn.rect, _recenterBtn);
            RegisterTarget("retry-mic", _retryMicBtn.rect, _retryMicBtn);

            // 底栏
            KaogongUIWidgetFactory.AddDivider("底分割", _panelRoot, Width * 0.5f, 728f, Width - 110f);
            _feedback = KaogongUIWidgetFactory.AddText("反馈", _panelRoot, 450f, 796f, 680f, 48f, "", 23, TextAnchor.MiddleLeft, KaogongTheme.GoldInlay);
            var resetBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "reset-defaults", 830f, 796f, 240f, 76f, "恢复默认", null, 27, KaogongButtonStyle.Danger);
            var backBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "back", 1096f, 796f, 220f, 76f, "返回", null, 28, KaogongButtonStyle.Normal);
            RegisterTarget("reset-defaults", resetBtn.rect, resetBtn);
            RegisterTarget("back", backBtn.rect, backBtn);
        }

        void AddTab(Tab tab, string id, string label, float y)
        {
            var btn = KaogongUIWidgetFactory.AddButton(_panelRoot, id, 210f, y, 290f, 84f, label, null, 27, KaogongButtonStyle.Tab);
            _tabButtons[tab] = btn;
            RegisterTarget(id, btn.rect, btn);
        }

        protected override void OnShow(object args)
        {
            _tab = Tab.Movement;
            if (_feedback) _feedback.text = string.Empty;
            Refresh();
        }

        public override void Refresh()
        {
            if (!_built) return;
            var d = GameSettingsService.Current;

            foreach (var kv in _tabButtons)
                kv.Value.SetSelected(kv.Key == _tab);

            _movePage.gameObject.SetActive(_tab == Tab.Movement);
            _audioPage.gameObject.SetActive(_tab == Tab.Audio);
            _skillPage.gameObject.SetActive(_tab == Tab.Skill);
            _devicePage.gameObject.SetActive(_tab == Tab.Device);

            if (_pageHeader)
            {
                _pageHeader.text = _tab switch
                {
                    Tab.Movement => "移动与舒适 · 操控方式、身高与视角灵敏度",
                    Tab.Audio => "音画与字幕 · 分轨音量与字幕可读性",
                    Tab.Skill => "术法与辅助 · 结印提示、快览与语音施法",
                    Tab.Device => "校准与音频设备 · 空间朝向与麦克风重连",
                    _ => string.Empty
                };
            }

            // 移动页
            _exploreBtn.label.text = "探索移动 · " + ExploreName((ExplorationMovement)d.explorationMode);
            _combatBtn.label.text = "战斗移动 · " + CombatName((CombatMovement)d.combatMode);
            _hitVignetteBtn.label.text = d.hitVignetteEnabled ? "受击视野提示 · 开启" : "受击视野提示 · 关闭";
            PaintStepper(_heightStepper, (d.heightOffsetMeters + 0.30f) / 0.60f, $"{d.heightOffsetMeters:+0.00;-0.00;0.00}m");
            PaintStepper(_vistaTurnStepper, (d.vistaTurnSensitivity - 0.20f) / 1.30f, $"{Mathf.RoundToInt(d.vistaTurnSensitivity * 100f)}%");

            // 音画页
            PaintStepper(_masterStepper, d.masterVolume, $"{Mathf.RoundToInt(d.masterVolume * 100f)}%");
            PaintStepper(_musicStepper, d.musicVolume, $"{Mathf.RoundToInt(d.musicVolume * 100f)}%");
            PaintStepper(_sfxStepper, d.sfxVolume, $"{Mathf.RoundToInt(d.sfxVolume * 100f)}%");
            PaintStepper(_voiceStepper, d.voiceVolume, $"{Mathf.RoundToInt(d.voiceVolume * 100f)}%");
            _subtitlesBtn.label.text = d.subtitlesEnabled ? "字幕显示 · 开启" : "字幕显示 · 关闭";
            _subtitleSizeBtn.label.text = d.subtitleLargeFont ? "字幕字号 · 大字" : "字幕字号 · 标准";

            // 术法页
            _aimAssistBtn.label.text = d.aimAssistEnabled ? "轻辅助瞄准 · 开启" : "轻辅助瞄准 · 关闭";
            _rightStatusBtn.label.text = d.rightHandStatusEnabled ? "抬右手术法快览 · 开启" : "抬右手术法快览 · 关闭";
            _sealHintsBtn.label.text = d.sealHintsEnabled ? "结印候选提示卡 · 开启" : "结印候选提示卡 · 关闭";
            _voiceCastBtn.label.text = d.voiceCastEnabled ? "离线语音口令施法 · 开启" : "离线语音口令施法 · 关闭";

            // 设备页
            var rpg = ResolveRpg();
            bool hasVoice = rpg && rpg.skills && rpg.skills.voice;
            SetTargetInteractable("retry-mic", hasVoice);
        }

        protected override void OnTargetActivated(string id)
        {
            switch (id)
            {
                case "back": RequestBack(); return;
                case "tab-move": _tab = Tab.Movement; Refresh(); return;
                case "tab-audio": _tab = Tab.Audio; Refresh(); return;
                case "tab-skill": _tab = Tab.Skill; Refresh(); return;
                case "tab-device": _tab = Tab.Device; Refresh(); return;

                case "explore-mode":
                    GameSettingsService.UpdateAndSave(d => d.explorationMode = (d.explorationMode + 1) % 3);
                    Refresh(); return;
                case "combat-mode":
                    GameSettingsService.UpdateAndSave(d => d.combatMode = (d.combatMode + 1) % 2);
                    Refresh(); return;
                case "hit-vignette":
                    GameSettingsService.UpdateAndSave(d => d.hitVignetteEnabled = !d.hitVignetteEnabled);
                    Refresh(); return;
                case "height-minus":
                    GameSettingsService.UpdateAndSave(d => d.heightOffsetMeters = Mathf.Clamp(Mathf.Round((d.heightOffsetMeters - 0.05f) * 20f) / 20f, -0.30f, 0.30f));
                    Refresh(); return;
                case "height-plus":
                    GameSettingsService.UpdateAndSave(d => d.heightOffsetMeters = Mathf.Clamp(Mathf.Round((d.heightOffsetMeters + 0.05f) * 20f) / 20f, -0.30f, 0.30f));
                    Refresh(); return;
                case "vista-turn-minus":
                    GameSettingsService.UpdateAndSave(d => d.vistaTurnSensitivity = Mathf.Clamp(Mathf.Round((d.vistaTurnSensitivity - 0.10f) * 10f) / 10f, 0.20f, 1.50f));
                    Refresh(); PlayCue(true); return;
                case "vista-turn-plus":
                    GameSettingsService.UpdateAndSave(d => d.vistaTurnSensitivity = Mathf.Clamp(Mathf.Round((d.vistaTurnSensitivity + 0.10f) * 10f) / 10f, 0.20f, 1.50f));
                    Refresh(); PlayCue(true); return;

                case "master-minus": StepVolume(d => d.masterVolume = Mathf.Clamp01(d.masterVolume - 0.1f)); return;
                case "master-plus": StepVolume(d => d.masterVolume = Mathf.Clamp01(d.masterVolume + 0.1f)); return;
                case "music-minus": StepVolume(d => d.musicVolume = Mathf.Clamp01(d.musicVolume - 0.1f)); return;
                case "music-plus": StepVolume(d => d.musicVolume = Mathf.Clamp01(d.musicVolume + 0.1f)); return;
                case "sfx-minus": StepVolume(d => d.sfxVolume = Mathf.Clamp01(d.sfxVolume - 0.1f)); return;
                case "sfx-plus": StepVolume(d => d.sfxVolume = Mathf.Clamp01(d.sfxVolume + 0.1f)); return;
                case "voice-minus": StepVolume(d => d.voiceVolume = Mathf.Clamp01(d.voiceVolume - 0.1f)); return;
                case "voice-plus": StepVolume(d => d.voiceVolume = Mathf.Clamp01(d.voiceVolume + 0.1f)); return;
                case "subtitles":
                    GameSettingsService.UpdateAndSave(d => d.subtitlesEnabled = !d.subtitlesEnabled);
                    Refresh(); return;
                case "subtitle-size":
                    GameSettingsService.UpdateAndSave(d => d.subtitleLargeFont = !d.subtitleLargeFont);
                    Refresh(); return;

                case "aim-assist":
                    GameSettingsService.UpdateAndSave(d => d.aimAssistEnabled = !d.aimAssistEnabled);
                    Refresh(); return;
                case "right-status":
                    GameSettingsService.UpdateAndSave(d => d.rightHandStatusEnabled = !d.rightHandStatusEnabled);
                    Refresh(); return;
                case "seal-hints":
                    GameSettingsService.UpdateAndSave(d => d.sealHintsEnabled = !d.sealHintsEnabled);
                    Refresh(); return;
                case "voice-cast":
                    GameSettingsService.UpdateAndSave(d => d.voiceCastEnabled = !d.voiceCastEnabled);
                    Refresh(); return;

                case "recenter":
                    RecenterXR();
                    return;
                case "retry-mic":
                    var rpg = ResolveRpg();
                    if (rpg && rpg.skills && rpg.skills.voice)
                    {
                        rpg.skills.voice.RetryNativeMicrophone();
                        if (_feedback) _feedback.text = "已重新发起麦克风检测";
                    }
                    return;
                case "reset-defaults":
                    UIManager.Instance?.Confirm(new ConfirmDialogArgs
                    {
                        title = "恢复默认设置",
                        message = "确定将所有移动、音画、术法辅助与高度设置恢复为出厂默认吗？",
                        confirmLabel = "恢复默认",
                        cancelLabel = "取消",
                        isDanger = true
                    }, ok =>
                    {
                        if (!ok) return;
                        GameSettingsService.ResetToDefaults();
                        if (_feedback) _feedback.text = "已恢复默认设置";
                        Refresh();
                    });
                    return;
            }
        }

        void StepVolume(Action<GameSettingsData> apply)
        {
            GameSettingsService.UpdateAndSave(d =>
            {
                apply(d);
                d.masterVolume = Mathf.Round(d.masterVolume * 10f) / 10f;
                d.musicVolume = Mathf.Round(d.musicVolume * 10f) / 10f;
                d.sfxVolume = Mathf.Round(d.sfxVolume * 10f) / 10f;
                d.voiceVolume = Mathf.Round(d.voiceVolume * 10f) / 10f;
            });
            Refresh();
            PlayCue(true);
        }

        void RecenterXR()
        {
            var inputs = new List<XRInputSubsystem>();
            SubsystemManager.GetSubsystems(inputs);
            bool any = false;
            for (int i = 0; i < inputs.Count; i++)
                if (inputs[i].running) any |= inputs[i].TryRecenter();
            if (UIManager.HasInstance) UIManager.Instance.RecenterTopPanel();
            else if (Camera.main) PlaceInFrontOfHead(Camera.main.transform, 1.05f, 0.10f);
            if (_feedback) _feedback.text = any ? "已重置头显正前参考方向并置中面板" : "已将设置面板重新置中于当前视角前方";
        }

        static void PaintStepper(KaogongStepperWidget stepper, float normalized, string readout)
        {
            stepper?.SetNormalized(normalized);
            if (stepper != null && stepper.valueText) stepper.valueText.text = readout;
        }

        static string ExploreName(ExplorationMovement m) => m switch
        {
            ExplorationMovement.AutoWalk => "选点自动行走",
            ExplorationMovement.Teleport => "选点传送",
            _ => "食指行走／握拳快跑"
        };

        static string CombatName(CombatMovement m) =>
            m == CombatMovement.NodeTeleport ? "战斗节点传送" : "食指行走／握拳快跑";
    }
}
