#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SceneArt;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.TimeScale;
using NarutoVR.SealCombat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Editor
{
    public static class KaogongUISystemChecks
    {
        sealed class DummyTimeTarget : MonoBehaviour, ITimeScalable, ITimeScalableSceneProvider
        {
            public Scene TimeTargetScene { get; set; }
            public TimeScaleTargetMask TimeTargetCategory => TimeScaleTargetMask.Enemy;
            public float TimeFix { get; private set; } = 1f;
            public TimeScaleCategory ActiveTimeCategory { get; private set; }
            public object ActiveTimeSource { get; private set; }
            public void ApplyTimeScale(in TimeScaleSnapshot snapshot)
            {
                TimeFix = snapshot.Scale;
                ActiveTimeCategory = snapshot.Category;
                ActiveTimeSource = snapshot.Source;
            }
            public void RegisterToTimeManager() => TimeManager.Instance?.Register(this);
            public void UnregisterFromTimeManager()
            {
                if (TimeManager.HasInstance) TimeManager.Instance.Unregister(this);
            }
        }

        [MenuItem("Tools/NarutoVR/界面/运行全套 UI 系统自动化检查")]
        public static void RunInteractive()
        {
            int count = Execute();
            Debug.Log($"[KaogongUISystemChecks] PASS TOTAL={count}");
        }

        public static void RunBatch()
        {
            try
            {
                int count = Execute();
                Debug.Log($"[KaogongUISystemChecks] PASS TOTAL={count}");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        public static int Execute()
        {
            int checks = 0;
            void Check(bool ok, string msg)
            {
                if (!ok) throw new Exception("UI系统检查失败：" + msg);
                checks++;
            }

            // 1. UIBase / UIManager 注册、初始 IsOpen 语义、动态 sortingOrder、栈遮挡隐藏与模态回调
            var host = new GameObject("UI_Framework_Check") { hideFlags = HideFlags.HideAndDontSave };
            UIManager mgr = null;
            try
            {
                mgr = host.AddComponent<UIManager>();
                var mainGo = new GameObject("Main"); mainGo.transform.SetParent(host.transform);
                var main = mainGo.AddComponent<MainMenuPanel>();
                var setGo = new GameObject("Set"); setGo.transform.SetParent(host.transform);
                var settings = setGo.AddComponent<SettingsPanel>();
                var slotGo = new GameObject("Slots"); slotGo.transform.SetParent(host.transform);
                var slotPanel = slotGo.AddComponent<SaveSlotPanel>();
                var dlgGo = new GameObject("Dlg"); dlgGo.transform.SetParent(host.transform);
                var dialog = dlgGo.AddComponent<ConfirmDialogPanel>();

                // 回归：未构建过且无外部 viewRoot 的活跃宿主组件，初始 IsOpen 必须为 false
                Check(!main.IsOpen && !settings.IsOpen && !dialog.IsOpen, "未构建的 UIBase 初始 IsOpen 必须为 false");

                mgr.BindForEditModeTest();
                Check(!mgr.UsesMainMenuCues, "未打开主菜单时沿用游戏内声音");
                Check(mgr.Get<MainMenuPanel>() == main && mgr.Get<SettingsPanel>() == settings &&
                      mgr.Get<SaveSlotPanel>() == slotPanel && mgr.Get<ConfirmDialogPanel>() == dialog,
                    "UIManager CollectAll 应注册全部 UIBase 子类");

                mgr.Open(main);
                Check(mgr.UsesMainMenuCues, "主菜单悬停静音");
                Check(main.IsOpen && main.HasFocus && !main.IsStackHidden && mgr.TopPanel == main && mgr.HasBlockingMenuOpen,
                    "打开主菜单后应位于栈顶并拥有焦点且未被隐藏");

                // 回归：MainMenuPanel 直接展示 3 个可点击档案槽位（空槽与已存槽均可点击）
                main.SetSlotsForTest(new List<SaveSlotSummary>
                {
                    new() { slotIndex = 1, isEmpty = true },
                    new() { slotIndex = 2, isEmpty = true },
                    new() { slotIndex = 3, isEmpty = true }
                });
                Check(main.IsTargetInteractable("main-slot-1") && main.IsTargetInteractable("main-slot-2") && main.IsTargetInteractable("main-slot-3"),
                    "三槽全空时 MainMenuPanel 右侧仍应直接展示并允许点击 3 个档案槽");
                main.SetSlotsForTest(new List<SaveSlotSummary>
                {
                    new() { slotIndex = 1, isEmpty = false, meta = new SaveSlotMetaData { slotIndex = 1, chapterDisplayName = "第一章 · 山间校院", checkpointDisplayName = "二进仪庭", health = 82f, maxHealth = 100f, mana = 65f, maxMana = 100f, collectedLeafCount = 2, savedUtcTicks = DateTime.UtcNow.Ticks } },
                    new() { slotIndex = 2, isEmpty = true },
                    new() { slotIndex = 3, isEmpty = false, meta = new SaveSlotMetaData { slotIndex = 3, chapterDisplayName = "第二章 · 断衡悬道", checkpointDisplayName = "中枢换篮台", health = 95f, maxHealth = 100f, mana = 90f, maxMana = 100f, collectedLeafCount = 4, savedUtcTicks = DateTime.UtcNow.AddMinutes(-15).Ticks } }
                });
                Check(main.IsTargetInteractable("continue") && main.IsTargetInteractable("main-slot-1") && main.IsTargetInteractable("main-slot-2") && main.IsTargetInteractable("main-slot-3"),
                    "有存档时 MainMenuPanel 应激活继续游戏并同时保留 3 处档案槽可直达");

                mgr.Open(settings);
                Check(mgr.UsesMainMenuCues, "设置覆盖主菜单时保持主菜单反馈");
                Check(settings.IsOpen && settings.HasFocus && !settings.IsStackHidden && !main.HasFocus && main.IsStackHidden && mgr.TopPanel == settings,
                    "打开同层 BlocksLowerLayers 设置面板后应压栈、使下层失焦并隐藏下层 SystemMenu 防重叠");
                Check(settings.CurrentSortingOrder > main.CurrentSortingOrder,
                    "栈顶面板的动态 sortingOrder 必须高于下层面板");

                bool? modalResult = null;
                int callbackCount = 0;
                mgr.Confirm(new ConfirmDialogArgs { title = "T", message = "M", isDanger = true }, r => { modalResult = r; callbackCount++; });
                Check(dialog.IsOpen && dialog.HasFocus && !settings.HasFocus && !settings.IsStackHidden,
                    "打开模态弹窗应锁定设置页焦点并保留紧邻下层可见降暗");
                Check(dialog.CurrentSortingOrder > settings.CurrentSortingOrder,
                    "模态弹窗动态 sortingOrder 必须高于所有 SystemMenu");
                dialog.NotifyActivate("confirm");
                Check(modalResult == true && callbackCount == 1 && !dialog.IsOpen && settings.HasFocus && !settings.IsStackHidden,
                    "模态确认应精确触发一次回调并恢复下层焦点");

                mgr.Back();
                Check(!settings.IsOpen && main.IsOpen && main.HasFocus && !main.IsStackHidden,
                    "Back 应关闭栈顶并恢复主菜单可见与焦点");

                // 回归：三槽均满时导入旧档必须触发 ConfirmDialogPanel 确认而非静默覆盖槽 1
                var fullSlots = new List<SaveSlotSummary>
                {
                    new() { slotIndex = 1, isEmpty = false, meta = new SaveSlotMetaData { slotIndex = 1, chapterDisplayName = "第一章" } },
                    new() { slotIndex = 2, isEmpty = false, meta = new SaveSlotMetaData { slotIndex = 2, chapterDisplayName = "第一章" } },
                    new() { slotIndex = 3, isEmpty = false, meta = new SaveSlotMetaData { slotIndex = 3, chapterDisplayName = "第二章" } }
                };
                var fakeLegacy = new SaveSlotSummary { slotIndex = 0, isLegacy = true, meta = new SaveSlotMetaData { chapterDisplayName = "历史旧档" } };
                mgr.Open(slotPanel);
                Check(mgr.UsesMainMenuCues, "主菜单档案页不叠加翻页声");
                slotPanel.SetSummariesForTest(fullSlots, fakeLegacy);
                slotPanel.NotifyActivate("import-legacy");
                Check(dialog.IsOpen && mgr.TopPanel == dialog, "三槽均满时点击导入旧档必须弹出 ConfirmDialogPanel 二次确认");
                dialog.NotifyActivate("cancel");

                // 回归：SaveSlotPanel 保存页签、NewGame 隐藏页签与空槽居中对称布局
                var mixedSlots = new List<SaveSlotSummary>
                {
                    new() { slotIndex = 1, isEmpty = false, meta = new SaveSlotMetaData { slotIndex = 1, chapterDisplayName = "第一章", checkpointDisplayName = "一进序庭" } },
                    new() { slotIndex = 2, isEmpty = true },
                    new() { slotIndex = 3, isEmpty = true }
                };
                slotPanel.SetSummariesForTest(mixedSlots, null, SaveSlotPanel.Mode.NewGame, false);
                Check(!slotPanel.IsTargetInteractable("tab-save") && !slotPanel.IsTargetInteractable("tab-slots") && !slotPanel.IsTargetInteractable("tab-chapters"),
                    "NewGame 模式下 SaveSlotPanel 应隐藏所有顶栏页签");
                var slot1Target = slotPanel.Targets.First(t => t.id == "slot-1");
                var slot2Target = slotPanel.Targets.First(t => t.id == "slot-2");
                Check(Mathf.Approximately(slot1Target.rect.anchoredPosition.x, 460f) && Mathf.Approximately(slot2Target.rect.anchoredPosition.x, 560f),
                    "有删档按钮的槽位左移留位(x=460)，空槽位应居中对称(x=560)");

                slotPanel.SetSummariesForTest(mixedSlots, null, SaveSlotPanel.Mode.Save, true);
                Check(slotPanel.IsTargetInteractable("tab-save") && slotPanel.IsTargetInteractable("slot-2") && slotPanel.IsTargetInteractable("slot-3"),
                    "局内 Save 模式应启用保存页签并使全部三个存档槽可点击保存");
                mgr.Close(slotPanel);

                // 回归：PauseMenuPanel 含 quick-save 按钮
                var pauseGoPanel = new GameObject("Pause_Panel_Check");
                pauseGoPanel.transform.SetParent(host.transform, false);
                var pausePanel = pauseGoPanel.AddComponent<PauseMenuPanel>();
                pausePanel.EnsureBuilt();
                Check(pausePanel.Targets.Any(t => t.id == "quick-save") && pausePanel.Targets.Any(t => t.id == "load"),
                    "PauseMenuPanel 应包含 quick-save 与 load 按钮");

                // 回归：ActiveSaveSlotContext 章节直达标记与槽位切换
                ActiveSaveSlotContext.BeginChapterJump(2, CampaignSceneCatalog.Chapter02ScenePath);
                Check(ActiveSaveSlotContext.SlotIndex == 2 &&
                      ActiveSaveSlotContext.TryConsumeLaunchOverride(CampaignSceneCatalog.Chapter02ScenePath, out var jMode, out _) &&
                      jMode == SlotLaunchMode.ChapterJump &&
                      !ActiveSaveSlotContext.TryConsumeLaunchOverride(CampaignSceneCatalog.Chapter02ScenePath, out _, out _),
                    "ActiveSaveSlotContext.BeginChapterJump 应准确返回并单次消费 ChapterJump");
                ActiveSaveSlotContext.SetActiveSlot(3);
                Check(ActiveSaveSlotContext.SlotIndex == 3, "SetActiveSlot 应准确更新当前槽位号");
                ActiveSaveSlotContext.SetDefaultCompatibleMode();

                // 回归：StepHandInput 捏合态不被 StepDesktopMouseOnly 清零，且射线起点严格取自手腕
                double fakeNow = 100.0;
                var handObs = new PlayerHandObservation
                {
                    rightValid = true,
                    rightObserved = fakeNow,
                    rightWrist = new Vector3(0.2f, 1.2f, 0.3f),
                    rightTip = new Vector3(0.25f, 1.35f, 0.55f),
                    rayValid = true,
                    rayAnchorValid = true,
                    rayOrigin = new Vector3(0.2f, 1.2f, 0.3f),
                    rayDirection = Vector3.forward,
                    pinchValid = true,
                    pinchDistance = 0.015f
                };
                mgr.StepHandInput(handObs, fakeNow);
                Check(mgr.Interactor.IsPinchedForTest, "手部捏合观测后 Interactor 应处于捏合态");
                mgr.Interactor.StepDesktopMouseOnly(main, allowActivation: false);
                Check(mgr.Interactor.IsPinchedForTest, "桌面鼠标调试通道绝不得清零手部射线捏合状态");

                mgr.RefreshAll();
                Check(main.IsOpen, "RefreshAll 应保持幂等无报错");
            }
            finally
            {
                if (mgr) mgr.ReleaseForEditModeTest();
                UnityEngine.Object.DestroyImmediate(host);
            }

            // 1.5 主菜单手腕射线算法 + UI 控件风格与降级进度条回归
            Vector3 wristPos = new(0.18f, 1.15f, 0.25f);
            Vector3 indexProx = new(0.16f, 1.21f, 0.33f);
            Vector3 middleProx = new(0.19f, 1.22f, 0.34f);
            Vector3 ringProx = new(0.22f, 1.21f, 0.33f);
            Check(MainMenuHandInputProvider.TryComputeWristRay(
                    wristPos, true, indexProx, true, middleProx, true, ringProx, Quaternion.identity,
                    out Vector3 outOrigin, out Vector3 outDir),
                "MainMenuHandInputProvider.TryComputeWristRay 应返回 true");
            Check(Vector3.Distance(outOrigin, wristPos) < 0.0001f && Vector3.Distance(outOrigin, indexProx) > 0.05f,
                "主菜单射线起点必须严格等于手腕坐标而非指根/指尖");
            Vector3 expectedWeighted = (indexProx * 0.25f + middleProx * 0.50f + ringProx * 0.25f - wristPos).normalized;
            Check(Vector3.Angle(outDir, expectedWeighted) < 0.1f,
                "主菜单射线方向必须采用刚性腕掌骨加权主轴");

            var widgetHost = new GameObject("UI_Widget_Check", typeof(RectTransform)) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var panelRect = (RectTransform)widgetHost.transform;
                var dangerBtn = KaogongUIWidgetFactory.AddButton(panelRect, "danger-test", 100f, 100f, 200f, 70f, "危险按钮", null, 24, KaogongButtonStyle.Danger);
                dangerBtn.SetHover(true, 0.6f);
                dangerBtn.SetHover(false, 0f);
                Check(Vector4.Distance(dangerBtn.label.color, KaogongTheme.Cinnabar) < 0.02f,
                    "Danger 按钮悬停后再移开必须保留朱砂红文本颜色");

                var stepper = KaogongUIWidgetFactory.AddStepperRow(panelRect, "测试条", "m", "p", 200f, 200f, 400f, out _, out _);
                stepper.fillImage.sprite = null;
                stepper.fillImage.type = UnityEngine.UI.Image.Type.Simple;
                stepper.SetNormalized(0.4f);
                float expectedAnchorX = Mathf.Lerp(0.03f, 0.97f, 0.4f);
                Check(Mathf.Abs(stepper.fillRect.anchorMax.x - expectedAnchorX) < 0.01f,
                    "无图集精灵回退时 Stepper 必须通过 fillRect.anchorMax.x 准确反映数值比例");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(widgetHost);
            }

            // 2. WristMenuView 继承 UIBase 且收拢了旧设置项
            var wristHost = new GameObject("Wrist_UIBase_Check") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var view = wristHost.AddComponent<WristMenuView>();
                Check(view is UIBase, "WristMenuView 必须继承 UIBase");
                view.EnsureBuilt();
                Check(view.Targets.Any(t => t.id == "settings") && view.Targets.Any(t => t.id == "pause"),
                    "准望匣启动器必须包含 settings 与 pause 按钮");
                Check(!view.Targets.Any(t => t.id is "exploration" or "combat-movement" or "aim-assist"),
                    "探索/战斗/辅助瞄准按钮应已收拢出准望匣");
                view.ReleaseVisuals(true);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wristHost);
            }

            // 3. SaveSlotCatalog 多档案槽与旧档兼容
            string tempRoot = Path.Combine(Path.GetTempPath(), "kaogong_ui_slots_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                var codec = UnityRpgSaveJson.Instance;
                var store = new RpgSaveStore(
                    codec,
                    SaveSlotCatalog.GetSlotFilePath(tempRoot, 2, CampaignSceneCatalog.Chapter01SaveFile),
                    SaveSlotCatalog.DefaultProfileId,
                    new[] { "fireball" });

                var progress = new RpgProgressData
                {
                    scenePath = CampaignSceneCatalog.Chapter01ScenePath,
                    checkpointId = "threejin.zone0",
                    savedUtcTicks = DateTime.UtcNow.Ticks,
                    unlockedSkillIds = new List<string> { "fireball" },
                    items = new List<RpgItemProgressData> { new() { itemId = "leaf.fangyuan", activated = true } }
                };
                Check(store.TrySave(progress, out string err), "写入槽2 v2 存档应成功：" + err);
                SaveSlotCatalog.WriteSlotMeta(tempRoot, 2, codec, new SaveSlotMetaData
                {
                    slotIndex = 2,
                    chapterId = CampaignSceneCatalog.Chapter01Id,
                    chapterDisplayName = CampaignSceneCatalog.Chapter01Name,
                    scenePath = CampaignSceneCatalog.Chapter01ScenePath,
                    saveFileName = CampaignSceneCatalog.Chapter01SaveFile,
                    checkpointId = "threejin.zone0",
                    checkpointDisplayName = "一进序庭",
                    savedUtcTicks = progress.savedUtcTicks
                });

                var slots = SaveSlotCatalog.ListSlots(tempRoot, codec, CampaignSceneCatalog.ResolveChapter);
                Check(slots.Count == 3 && slots[0].isEmpty && !slots[1].isEmpty && slots[2].isEmpty, "应准确识别槽2非空、槽1/3为空");
                var recent = SaveSlotCatalog.FindMostRecentValidSlot(tempRoot, codec, CampaignSceneCatalog.ResolveChapter);
                Check(recent != null && recent.slotIndex == 2 && recent.meta.collectedLeafCount == 1, "最近档案与铜叶数统计应准确");

                // 根目录旧档探测与只读复制导入
                string legacyPath = Path.Combine(tempRoot, CampaignSceneCatalog.LegacyChapter01SaveFile);
                var legacyStore = new RpgSaveStore(codec, legacyPath, SaveSlotCatalog.DefaultProfileId, new[] { "fireball" });
                Check(legacyStore.TrySave(progress, out _), "写入根目录旧档应成功");
                var legacy = SaveSlotCatalog.DetectLegacySave(tempRoot, codec, CampaignSceneCatalog.ResolveChapter);
                Check(legacy != null && legacy.isLegacy, "应探测到根目录旧档");
                Check(SaveSlotCatalog.ImportLegacyToSlot(tempRoot, 1, codec, CampaignSceneCatalog.ResolveChapter, out string impErr),
                    "导入旧档至槽1应成功：" + impErr);
                Check(File.Exists(legacyPath), "导入旧档不得删除根目录原文件");
                Check(!SaveSlotCatalog.InspectSlot(tempRoot, 1, codec, CampaignSceneCatalog.ResolveChapter).isEmpty, "槽1导入后应可用");

                SaveSlotCatalog.DeleteSlot(tempRoot, 1);
                Check(SaveSlotCatalog.InspectSlot(tempRoot, 1, codec, CampaignSceneCatalog.ResolveChapter).isEmpty, "DeleteSlot 后槽1应为空");
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }

            // 4. GameSettingsService 与 5 个旧 PlayerPrefs 键兼容
            string[] prefKeys =
            {
                GameSettingsService.ExplorationKey, GameSettingsService.CombatKey, GameSettingsService.AimAssistKey,
                GameSettingsService.RightHandStatusKey, GameSettingsService.SealHintsKey,
                GameSettingsService.MasterVolumeKey, GameSettingsService.MusicVolumeKey, GameSettingsService.SfxVolumeKey,
                GameSettingsService.VoiceVolumeKey, GameSettingsService.SubtitlesEnabledKey, GameSettingsService.SubtitleLargeFontKey,
                GameSettingsService.HitVignetteKey, GameSettingsService.HeightOffsetKey, GameSettingsService.VoiceCastKey
            };
            var savedInts = new Dictionary<string, (bool exists, int val)>();
            var savedFloats = new Dictionary<string, (bool exists, float val)>();
            foreach (string k in prefKeys)
            {
                if (k.Contains("Volume") || k.Contains("Height"))
                    savedFloats[k] = (PlayerPrefs.HasKey(k), PlayerPrefs.GetFloat(k));
                else
                    savedInts[k] = (PlayerPrefs.HasKey(k), PlayerPrefs.GetInt(k));
            }
            try
            {
                GameSettingsService.UpdateAndSave(d =>
                {
                    d.explorationMode = 2;
                    d.combatMode = 1;
                    d.aimAssistEnabled = false;
                    d.rightHandStatusEnabled = false;
                    d.sealHintsEnabled = false;
                    d.musicVolume = 0.4f;
                    d.subtitlesEnabled = false;
                });
                Check(PlayerPrefs.GetInt(GameSettingsService.ExplorationKey) == 2 &&
                      PlayerPrefs.GetInt(GameSettingsService.CombatKey) == 1 &&
                      PlayerPrefs.GetInt(GameSettingsService.AimAssistKey) == 0 &&
                      PlayerPrefs.GetInt(GameSettingsService.RightHandStatusKey) == 0 &&
                      PlayerPrefs.GetInt(GameSettingsService.SealHintsKey) == 0,
                      "GameSettingsService 必须同步写入既有 5 个 PlayerPrefs 键");
                Check(Mathf.Approximately(GameSettingsService.MusicGain, 0.4f) && !GameSettingsService.Current.subtitlesEnabled,
                    "新增音画与字幕设置应即时生效");
            }
            finally
            {
                foreach (var kv in savedInts)
                {
                    if (kv.Value.exists) PlayerPrefs.SetInt(kv.Key, kv.Value.val);
                    else PlayerPrefs.DeleteKey(kv.Key);
                }
                foreach (var kv in savedFloats)
                {
                    if (kv.Value.exists) PlayerPrefs.SetFloat(kv.Key, kv.Value.val);
                    else PlayerPrefs.DeleteKey(kv.Key);
                }
                PlayerPrefs.Save();
                GameSettingsService.Load();
                AudioListener.volume = GameSettingsService.Current.masterVolume;
            }

            // 5. GamePauseService 局部时间暂停与优先级回退（不改动全局 Time.timeScale）
            var pauseGo = new GameObject("Pause_Time_Target") { hideFlags = HideFlags.HideAndDontSave };
            var glyphSrc = new object();
            var pauseToken = new object();
            try
            {
                var target = pauseGo.AddComponent<DummyTimeTarget>();
                var activeScene = SceneManager.GetActiveScene();
                target.TimeTargetScene = activeScene;
                target.RegisterToTimeManager();

                TimeManager.Instance.PushRequest(activeScene, glyphSrc, TimeScaleTargetMask.AllExceptPlayer, TimeScaleCategory.GlyphFocus, 0.1f);
                Check(Mathf.Approximately(target.TimeFix, 0.1f), "画符心境应将目标缩放为 0.1f");

                GamePauseService.AcquirePause(pauseToken, activeScene);
                Check(Mathf.Approximately(target.TimeFix, 0f) && Mathf.Approximately(Time.timeScale, 1f),
                    "SystemPause 应局部冻结目标为 0 且绝不修改全局 Time.timeScale");

                GamePauseService.ReleasePause(pauseToken);
                Check(Mathf.Approximately(target.TimeFix, 0.1f), "解除 SystemPause 后应自动回退至画符 0.1f");

                TimeManager.Instance.CancelRequest(glyphSrc);
                Check(Mathf.Approximately(target.TimeFix, 1f), "取消画符后应恢复 1.0f");
            }
            finally
            {
                GamePauseService.ReleaseAllForTransition();
                if (TimeManager.HasInstance) TimeManager.Instance.CancelRequest(glyphSrc);
                UnityEngine.Object.DestroyImmediate(pauseGo);
            }

            // 5.5 NarrationController SetMenuPaused 保护
            var narGo = new GameObject("Narration_Pause_Check") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var nar = narGo.AddComponent<NarrationController>();
                nar.SetMenuPaused(true);
                nar.SetMenuPaused(false);
                Check(!nar.IsPlaying, "NarrationController SetMenuPaused 开关应幂等安全");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(narGo);
            }

            // 6. 审计独立主菜单场景、TrackedPoseDriver、KaogongUIAudioBank、同场景重载守卫与 BuildSettings
            Check(File.Exists("Assets/Scene/MainMenu.unity"), "独立主菜单场景 Assets/Scene/MainMenu.unity 必须存在");
            var audioBank = Resources.Load<KaogongUIAudioBank>("KaogongUI/KaogongUIAudioBank");
            Check(audioBank != null && audioBank.confirmClip && audioBank.backClip && audioBank.openClip && audioBank.hoverClip,
                "KaogongUIAudioBank.asset 必须存在并绑定 4 枚国风 UI 真实音效");

            var buildScenes = EditorBuildSettings.scenes;
            Check(buildScenes.Length >= 3 &&
                  buildScenes[0].enabled && buildScenes[0].path == CampaignSceneCatalog.MainMenuScenePath &&
                  buildScenes[1].enabled && buildScenes[1].path == CampaignSceneCatalog.Chapter01ScenePath &&
                  buildScenes[2].enabled && buildScenes[2].path == CampaignSceneCatalog.Chapter02ScenePath,
                  "EditorBuildSettings 前三项应依次为 MainMenu -> Chapter01_ThreeJinWhitebox -> Chapter02_SuspendedPath_V3Whitebox");

            string previousScenePath = SceneManager.GetActiveScene().path;
            try
            {
                var menuScene = EditorSceneManager.OpenScene(CampaignSceneCatalog.MainMenuScenePath, OpenSceneMode.Single);
                Check(menuScene.IsValid(), "应能正常打开 MainMenu.unity");
                Check(AsyncSceneLoader.IsSameSceneBlocked(CampaignSceneCatalog.MainMenuScenePath, allowReloadCurrentScene: false),
                    "默认禁用同场景重载时 AsyncSceneLoader 应拦截当前场景");
                Check(!AsyncSceneLoader.IsSameSceneBlocked(CampaignSceneCatalog.MainMenuScenePath, allowReloadCurrentScene: true),
                    "启用同场景重载时 AsyncSceneLoader 应允许重载当前场景");

                Check(UnityEngine.Object.FindFirstObjectByType<UIManager>() != null, "MainMenu 应包含 UIManager");
                Check(UnityEngine.Object.FindFirstObjectByType<MainMenuPanel>(FindObjectsInactive.Include) != null, "MainMenu 应包含 MainMenuPanel");
                Check(UnityEngine.Object.FindFirstObjectByType<SaveSlotPanel>(FindObjectsInactive.Include) != null, "MainMenu 应包含 SaveSlotPanel");
                Check(UnityEngine.Object.FindFirstObjectByType<SettingsPanel>(FindObjectsInactive.Include) != null, "MainMenu 应包含 SettingsPanel");
                Check(UnityEngine.Object.FindFirstObjectByType<ConfirmDialogPanel>(FindObjectsInactive.Include) != null, "MainMenu 应包含 ConfirmDialogPanel");
                Check(UnityEngine.Object.FindFirstObjectByType<MainMenuController>() != null, "MainMenu 应包含 MainMenuController");
                Check(UnityEngine.Object.FindFirstObjectByType<MainMenuHandInputProvider>() != null, "MainMenu 应包含 MainMenuHandInputProvider");

                var cam = Camera.main;
                Check(cam != null && cam.GetComponent<TrackedPoseDriver>() != null,
                    "MainMenu 主相机必须挂载 InputSystem TrackedPoseDriver 以支持 PICO 头盔 6DoF 追踪");

                foreach (var mr in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    foreach (var mat in mr.sharedMaterials)
                    {
                        Check(mat != null && mat.shader != null &&
                              mat.shader.name != "Standard" &&
                              mat.shader.name != "Hidden/InternalErrorShader",
                              $"MainMenu 材质着色器违规：{mr.name} -> {mat?.shader?.name}");
                    }
                }
            }
            finally
            {
                if (!string.IsNullOrEmpty(previousScenePath) && File.Exists(previousScenePath) && previousScenePath != CampaignSceneCatalog.MainMenuScenePath)
                    EditorSceneManager.OpenScene(previousScenePath, OpenSceneMode.Single);
            }

            return checks;
        }
        public static void CaptureUiPreviewSheet()
        {
            string outDir = Path.GetFullPath("docs/visuals/20261210_ui_preview");
            Directory.CreateDirectory(outDir);

            var camGo = new GameObject("UI_Preview_Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.055f, 0.068f, 0.066f, 1f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 20f;
            cam.fieldOfView = 46f;

            var host = new GameObject("UI_Preview_Host");
            UIManager mgr = host.AddComponent<UIManager>();
            try
            {
                var mainGo = new GameObject("Main"); mainGo.transform.SetParent(host.transform);
                var main = mainGo.AddComponent<MainMenuPanel>();
                var slotGo = new GameObject("Slots"); slotGo.transform.SetParent(host.transform);
                var slotPanel = slotGo.AddComponent<SaveSlotPanel>();
                var pauseGo = new GameObject("Pause"); pauseGo.transform.SetParent(host.transform);
                var pause = pauseGo.AddComponent<PauseMenuPanel>();
                var setGo = new GameObject("Settings"); setGo.transform.SetParent(host.transform);
                var settings = setGo.AddComponent<SettingsPanel>();
                var dlgGo = new GameObject("Confirm"); dlgGo.transform.SetParent(host.transform);
                var dialog = dlgGo.AddComponent<ConfirmDialogPanel>();

                mgr.BindForEditModeTest();

                void RenderPanel(UIBase panel, string fileName, float dist)
                {
                    panel.TickUI(1.0f);
                    Canvas.ForceUpdateCanvases();
                    panel.SetPanelPose(new Pose(Vector3.zero, Quaternion.identity));
                    cam.transform.SetPositionAndRotation(new Vector3(0f, 0f, -dist), Quaternion.identity);
                    var rt = RenderTexture.GetTemporary(1280, 900, 24, RenderTextureFormat.ARGB32);
                    var prev = cam.targetTexture;
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 900, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, 1280, 900), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(outDir, fileName), tex.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(tex);
                    RenderTexture.active = null;
                    cam.targetTexture = prev;
                    RenderTexture.ReleaseTemporary(rt);
                }

                // 1. MainMenuPanel 全空三槽态
                mgr.Open(main);
                main.SetSlotsForTest(new List<SaveSlotSummary>
                {
                    new() { slotIndex = 1, isEmpty = true },
                    new() { slotIndex = 2, isEmpty = true },
                    new() { slotIndex = 3, isEmpty = true }
                });
                RenderPanel(main, "main_empty.png", 1.15f);

                // 2. MainMenuPanel 混合双档一空态
                main.SetSlotsForTest(new List<SaveSlotSummary>
                {
                    new() { slotIndex = 1, isEmpty = false, meta = new SaveSlotMetaData { slotIndex = 1, chapterDisplayName = "第一章 · 山间校院", checkpointDisplayName = "二进仪庭", health = 82f, maxHealth = 100f, mana = 64f, maxMana = 100f, collectedLeafCount = 2, savedUtcTicks = DateTime.UtcNow.Ticks } },
                    new() { slotIndex = 2, isEmpty = true },
                    new() { slotIndex = 3, isEmpty = false, meta = new SaveSlotMetaData { slotIndex = 3, chapterDisplayName = "第二章 · 断衡悬道", checkpointDisplayName = "中枢换篮台", health = 95f, maxHealth = 100f, mana = 90f, maxMana = 100f, collectedLeafCount = 4, savedUtcTicks = DateTime.UtcNow.AddMinutes(-20).Ticks } }
                });
                RenderPanel(main, "main_filled.png", 1.15f);
                mgr.Close(main);

                // 3. SaveSlotPanel 局内保存态（带对称空槽 + 3页签）
                mgr.Open(slotPanel);
                slotPanel.SetSummariesForTest(new List<SaveSlotSummary>
                {
                    new() { slotIndex = 1, isEmpty = false, meta = new SaveSlotMetaData { slotIndex = 1, chapterDisplayName = "第一章 · 山间校院", checkpointDisplayName = "一进序庭", health = 100f, maxHealth = 100f, mana = 100f, maxMana = 100f, collectedLeafCount = 1, savedUtcTicks = DateTime.UtcNow.Ticks } },
                    new() { slotIndex = 2, isEmpty = true },
                    new() { slotIndex = 3, isEmpty = true }
                }, null, SaveSlotPanel.Mode.Save, true);
                RenderPanel(slotPanel, "save_panel.png", 1.08f);
                mgr.Close(slotPanel);

                // 4. PauseMenuPanel
                mgr.Open(pause);
                RenderPanel(pause, "pause_panel.png", 1.02f);
                mgr.Close(pause);

                // 5. SettingsPanel
                mgr.Open(settings);
                RenderPanel(settings, "settings_panel.png", 1.15f);
                mgr.Close(settings);

                // 6. ConfirmDialogPanel
                dialog.OpenModal(new ConfirmDialogArgs { title = "覆盖档案槽 2", message = "档案槽 2 已有进度，是否覆盖？", confirmLabel = "覆盖", cancelLabel = "取消", isDanger = true }, _ => { });
                RenderPanel(dialog, "confirm_panel.png", 0.90f);

                Debug.Log("[KaogongUISystemChecks] UI preview rendered -> " + outDir);
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
            finally
            {
                if (mgr) mgr.ReleaseForEditModeTest();
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(camGo);
            }
        }
    }
}
#endif
