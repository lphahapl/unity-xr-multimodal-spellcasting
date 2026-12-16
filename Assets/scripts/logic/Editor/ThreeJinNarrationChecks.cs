#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NarutoVR.Editor;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Rpg;
using NeuGameMRTools.Runtime.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>第一章三进重制旁白音频、台本 SO、场景触发装配与事件路由端到端校验。</summary>
    public static class ThreeJinNarrationChecks
    {
        const string ReportPath = "Logs/threejin-narration-checks.txt";
        static readonly Regex CsvLineRegex = new Regex(@"\G(?:""((?:[^""]|"""")*)""|([^"",\r\n]*))(,|\r\n|\r|\n|\z)", RegexOptions.Compiled);

        [MenuItem("NarutoVR/检查/三进旁白与场景装配校验")]
        public static void RunBatch()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("请退出播放模式后运行三进旁白与场景装配校验。");

            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, DateTimeOffset.Now.ToString("o") + "\n");

            int passed = 0;
            Check("64 条三进旁白 48kHz 单声道 WAV 资源加载校验", VerifyAll64Clips, ref passed);
            Check("首章三进重制旁白台本 SO 与目录映射校验", VerifyScriptAssetAndMapping, ref passed);
            Check("Chapter01_ThreeJinWhitebox.unity 旁白/字幕/行走碰撞校验", VerifyThreeJinSceneWiring, ref passed);
            Check("OptionalNarrationTrigger 防重播与 ChapterNarrationRouter 事件模拟校验", VerifyRuntimeDispatchSimulation, ref passed);
            Check("Zone 0 腕匣 -> 移动 -> 白石停稳区(stopZoneArea) -> Fire1 确定性状态推进校验", VerifyZone0WristMoveStopSimulation, ref passed);
            Check("Zone 0 试炼屋残机偶 InteractableBase 碰撞盒单次触发与重入拦截校验", VerifyTrialRoomEncounterTriggerOneShot, ref passed);
            Check("PicoNewInteractionsTest.unity 同步旁白/字幕装配校验", VerifyStationArenaNarrationWiring, ref passed);

            File.AppendAllText(ReportPath, $"PASS TOTAL={passed}\nPASS END\n");
            Debug.Log($"三进旁白与场景装配校验通过：{passed} 项。报告：{ReportPath}");
        }

        static void Check(string name, Action body, ref int passed)
        {
            body();
            passed++;
            File.AppendAllText(ReportPath, "PASS " + name + "\n");
        }

        static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException("断言失败：" + message);
        }

        static void VerifyAll64Clips()
        {
            string repoRoot = Directory.GetParent(Application.dataPath).FullName;
            string csvPath = Path.Combine(repoRoot, ThreeJinNarrationInstaller.CsvRelativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert(File.Exists(csvPath), $"CSV 不存在：{csvPath}");

            List<(string lineId, string audioFile)> entries = ReadCsvAudioEntries(File.ReadAllText(csvPath));
            Assert(entries.Count == 64, $"三进总表应为 64 条，实际为 {entries.Count}");

            foreach (var (lineId, audioFile) in entries)
            {
                AudioClip clip = NarrationLine.LoadClip(audioFile);
                Assert(clip != null, $"AudioClip 加载失败：{lineId} -> {audioFile}");
                Assert(clip.frequency == 48000, $"{lineId} 采样率应为 48000Hz，实际 {clip.frequency}");
                Assert(clip.channels == 1, $"{lineId} 声道数应为 1，实际 {clip.channels}");
                Assert(clip.length >= 1.0f, $"{lineId} 时长异常：{clip.length:F2}s");
            }
        }

        static void VerifyScriptAssetAndMapping()
        {
            Assert(ConfigurationAssetOrganizer.FolderName("NarrationScriptSO") == "旁白台本配置",
                "NarrationScriptSO 目录映射必须为 旁白台本配置");

            NarrationScriptSO script = ThreeJinNarrationInstaller.CreateOrRefreshScriptAsset();
            Assert(script != null, "首章三进重制旁白台本.asset 创建或加载失败");
            Assert(script.scriptId == "ch01.threejin.v2", $"scriptId 异常：{script.scriptId}");

            string[] requiredSections =
            {
                "ROOM_WAKE", "ZONE0_WAKE_MOVE", "ROOM_MOVE", "J1_ARRIVE", "J1_PLUMB_SCALE_INTRO", "J1_PLUMB_SCALE_DONE",
                "J1_LIBRARY", "J1_EAST_A_INTRO", "J1_EAST_A_DONE", "J2_COURTYARD", "PUZZLE_INTRO",
                "J2_WORKSHOPS_INTRO", "J2_WORKSHOPS_CHEST", "J2_HYDRO_GEAR", "J2_EAST_B_INTRO",
                "J2_EAST_B_DONE", "WATER_PATH", "J3_TIANYI_MAIN", "J3_OPTICAL_VISTA_INTRO",
                "J3_OPTICAL_VISTA_DONE", "CHAPTER_END",
                "HINT_MOVE", "HINT_FIRE", "HINT_DODGE", "HINT_FIGHT", "HINT_PLUMB_SCALE",
                "HINT_PUZZLE1", "HINT_PUZZLE2", "HINT_PUZZLE3", "HINT_LEAF", "HINT_PINE_INK", "HINT_VISTA"
            };
            foreach (string secId in requiredSections)
            {
                NarrationSectionData sec = script.FindSection(secId);
                Assert(sec != null && sec.lines != null && sec.lines.Count > 0, $"台本缺少段落：{secId}");
            }
        }

        static void VerifyThreeJinSceneWiring()
        {
            Scene scene = EditorSceneManager.OpenScene(Chapter01ThreeJinWhiteboxBuilder.TargetScenePath, OpenSceneMode.Single);
            PicoThreeJinBuild.ValidateThreeJinPlayableScene(scene);

            var player = Obj.FindFirstObjectByType<LinearRpgController>();
            var scheduler = player.GetComponent<NarrationScheduler>();
            Assert(scheduler.subtitleLabel != null && scheduler.subtitleLabel.font != null &&
                   scheduler.subtitleLabel.font.name.IndexOf("NotoSansCJKsc", StringComparison.OrdinalIgnoreCase) >= 0,
                "三进字幕板必须绑定 NotoSansCJKsc 中文字体");
            if (scheduler.subtitleLabel.canvas)
            {
                foreach (var img in scheduler.subtitleLabel.canvas.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                    Assert(!img.enabled || img.color.a <= 0.01f, "三进字幕板不得包含不透明黑框底板 Image");
            }

            GameObject vistaTrigGo = GameObject.Find("VoiceTrigger_Ch01_VistaOverview");
            Assert(vistaTrigGo != null && vistaTrigGo.GetComponent<OptionalNarrationTrigger>() != null,
                "VoiceTrigger_Ch01_VistaOverview 必须挂载 OptionalNarrationTrigger");

            GameObject plumbAnchor = GameObject.Find("PlumbBobAnchor");
            Assert(plumbAnchor != null && plumbAnchor.GetComponent<SphereCollider>() != null &&
                   plumbAnchor.GetComponent<SphereCollider>().isTrigger,
                "PlumbBobAnchor 必须具备 isTrigger SphereCollider");

            var wake = player.GetComponent<ThreeJinWakeUpPrelude>();
            Assert(wake != null && wake.rpg == player && wake.scheduler == scheduler && wake.scriptAsset != null &&
                   wake.wakeSectionId == "ROOM_WAKE" && wake.moveHintSectionId == "ZONE0_WAKE_MOVE",
                "Chapter01_ThreeJinWhitebox.unity 必须装配 ThreeJinWakeUpPrelude 与 ROOM_WAKE -> ZONE0_WAKE_MOVE 唤醒流程");

            Assert(player.wristMenu != null && player.wristMenu.wornDevice != null &&
                   player.wristMenu.wornDevice.gameObject.activeInHierarchy &&
                   player.wristMenu.wornDevice.enabled &&
                   player.wristMenu.wornDevice.handInput == player.wristMenu &&
                   player.wristMenu.wornDevice.playerHandInput == player,
                "Chapter01_ThreeJinWhitebox.unity 必须完整装配并激活 WristMenuController.wornDevice（准望匣）及手部输入回指");

            var belt = player.GetComponentInChildren<ChapterToolBelt>(true);
            Assert(belt != null && belt.gameObject.activeInHierarchy && belt.enabled &&
                   belt.interaction != null && belt.interaction.player == player,
                "Chapter01_ThreeJinWhitebox.unity 必须装配并启用 ChapterToolBelt 与 ToolBeltInteraction");
            Assert(belt.interaction.reach >= 0.14f && belt.interaction.placementReach >= 0.075f,
                $"ChapterToolBelt.interaction 抓放半径过小：reach={belt.interaction.reach:F3}, placementReach={belt.interaction.placementReach:F3}");
            Assert(belt.interaction.beltOffset.z >= 0.02f && belt.interaction.beltOffset.z <= 0.08f,
                $"ChapterToolBelt.interaction.beltOffset.z 应贴近腰部且不过度靠前（0.02..0.08m），当前={belt.interaction.beltOffset.z:F3}");
            foreach (string slotName in new[] { "PenSleeve", "SoftPouch", "FlatSleeve", "TallSleeve" })
            {
                var slot = belt.interaction.slots != null
                    ? belt.interaction.slots.OfType<ToolBeltSlot>().FirstOrDefault(s => s && s.opening && s.opening.name == slotName)
                    : null;
                Assert(slot != null && slot.gameObject.activeInHierarchy && slot.opening.gameObject.activeInHierarchy,
                    $"ChapterToolBelt 缺少或未启用槽位：{slotName}");
                foreach (var col in slot.GetComponentsInChildren<Collider>(true))
                    Assert(!col || col.isTrigger, $"工具带槽位 {slotName} 碰撞体必须为 trigger，避免阻挡抓握");
            }
            Assert(belt.pen != null && belt.pen.Kind == GameItemKind.GlyphPen && belt.pen.home != null &&
                   belt.pen.grip != null && belt.pen.insertionTip != null &&
                   belt.pen.GetComponentsInChildren<Collider>(true).Any(c => c && c.enabled) &&
                   belt.interaction.items != null && Array.IndexOf(belt.interaction.items, belt.pen) >= 0,
                "ChapterToolBelt.pen（墨规笔）必须完整配置 home/grip/insertionTip、有效碰撞体并注册到 ToolBeltInteraction.items");
            var autoEnable = player.GetComponent<ChapterToolBeltAutoEnable>();
            Assert(autoEnable != null && autoEnable.player == player && autoEnable.belt == belt &&
                   autoEnable.unlockStorageOnStart && autoEnable.unlockWritingOnStart,
                "ChapterToolBeltAutoEnable 必须在开局即解锁工具带收纳与书写");
            var rationSupply = player.GetComponent<ChapterRationSupply>();
            var pineInkSupply = player.GetComponent<ChapterPineInkSupply>();
            var stakeSupply = player.GetComponent<ChapterStakeSupply>();
            Assert(rationSupply != null && rationSupply.interaction != null && rationSupply.centralPocket != null &&
                   rationSupply.pouchPrefab != null && rationSupply.interaction.bagReach >= 0.14f,
                "ChapterRationSupply 与 TravelRationInteraction（SoftPouch）必须完整绑定并具备充足抓握半径");
            Assert(pineInkSupply != null && pineInkSupply.belt == belt.interaction && pineInkSupply.pocket != null &&
                   pineInkSupply.prefab != null,
                "ChapterPineInkSupply（FlatSleeve）必须完整绑定工具带、袋口与 PineInkItem 预制件");
            Assert(stakeSupply != null && stakeSupply.belt == belt.interaction && stakeSupply.pocket != null,
                "ChapterStakeSupply（TallSleeve）必须完整绑定工具带与袋口");

            if (player.chapter is ObjectiveChapterFlow flow && flow.stages != null && flow.stages.Length > 0)
            {
                string[] granted = flow.stages[0].EffectiveTrialSkillIds;
                Assert(Array.IndexOf(granted, "fireball") >= 0 && Array.IndexOf(granted, "buff.zi") >= 0,
                    "首阶段试用术法必须授权 fireball 与 buff.zi 以支持 Zone 0 试炼与战斗");
            }

            if (GameObject.Find("Zone0_AwakeningHall") != null)
            {
                var trial = player.GetComponent<ThreeJinZone0TrialController>();
                Assert(trial != null && wake.trialController == trial &&
                       trial.innerGate != null && trial.outerGate != null &&
                       trial.defenseDrill != null && trial.defenseDrill.rpg == player &&
                       trial.room2Encounter != null && trial.room2Encounter.rpg == player &&
                       trial.room2Encounter.enemyManager != null && trial.room2Encounter.area != null &&
                       trial.primaryTarget != null && trial.stopZoneArea != null,
                    "Zone0_AwakeningHall 必须完整接线 ThreeJinZone0TrialController、防卫钻机、二号战斗遭遇与双门闸");
                Assert(trial.stopZoneArea.enabled && trial.stopZoneArea.gameObject.activeInHierarchy,
                    "收指停稳区（stopZoneArea）必须处于激活可用状态");
                GameObject whiteStone = GameObject.Find("白石记号");
                Assert(whiteStone != null && trial.IsInsideStopZone(whiteStone.transform.position) &&
                       Vector2.Distance(new Vector2(whiteStone.transform.position.x, whiteStone.transform.position.z), new Vector2(-0.9f, 1.05f)) < 0.25f &&
                       trial.IsInsideStopZone(new Vector3(-0.9f, 0.02f, 1.05f)),
                    "stopZoneArea 必须覆盖白石记号及 Zone0 内玩家实际站立停稳坐标 (-0.9, y, 1.05)");
                Assert(player.roomControlsEncounter, "包含 CombatRoomEncounter 的三进场景必须开启 player.roomControlsEncounter");
                Assert(trial.innerGate.GetComponentInChildren<ThreeJinZone0GateLatch>(true) != null &&
                       trial.outerGate.GetComponentInChildren<ThreeJinZone0GateLatch>(true) != null,
                    "校靶内闸与试炼室外门必须挂载 ThreeJinZone0GateLatch 安全阀交互体");

                var encTrigger = trial.room2EncounterTrigger;
                Assert(encTrigger != null && encTrigger.encounter == trial.room2Encounter &&
                       encTrigger.triggerCollider == trial.room2Encounter.area &&
                       encTrigger.defaultPlayer == player &&
                       encTrigger.trialController == trial &&
                       !encTrigger.registerWithHandPickup &&
                       encTrigger.completionFlowNode != null &&
                       trial.room2Encounter.clearedFlowNode != null &&
                       encTrigger.completionFlowNode != trial.room2Encounter.clearedFlowNode &&
                       !trial.room2Encounter.enabled,
                    "Zone 0 二号实战室必须挂载 TrialRoomEncounterTrigger（继承 InteractableBase）并绑定独立进入/通关流程节点");
                var trigRb = encTrigger.GetComponent<Rigidbody>();
                Assert(trigRb != null && trigRb.isKinematic && !trigRb.useGravity,
                    "TrialRoomEncounterTrigger 碰撞盒物体必须具备运动学 Rigidbody 以稳定接收 OnTriggerEnter");
            }
        }

        static void VerifyRuntimeDispatchSimulation()
        {
            NarrationScriptSO script = AssetDatabase.LoadAssetAtPath<NarrationScriptSO>(ThreeJinNarrationInstaller.ScriptAssetPath);
            FlowNodeSO vistaFlow = AssetDatabase.LoadAssetAtPath<FlowNodeSO>("Assets/ScriptableObjects/流程节点配置/Flow_ThreeJin_VistaOverview.asset");
            Assert(script != null && vistaFlow != null, "仿真所需资产缺失");

            var tempRoot = new GameObject("Temp_ThreeJinNarrationSim");
            try
            {
                var scheduler = tempRoot.AddComponent<NarrationScheduler>();
                var router = tempRoot.AddComponent<ChapterNarrationRouter>();
                router.scheduler = scheduler;
                router.defaultScript = script;
                router.rules = new List<NarrationTriggerRule>
                {
                    new NarrationTriggerRule
                    {
                        triggerFlow = vistaFlow,
                        playOnce = true,
                        sectionId = "J3_OPTICAL_VISTA_DONE",
                        overridePriority = true,
                        priority = NarrationPriority.Side,
                        overrideConflictPolicy = true,
                        conflictPolicy = NarrationConflictPolicy.Queue
                    }
                };
                router.RebuildIndex();

                // 模拟进入出生点触发器（用 OptionalNarrationTrigger 核心分支，无外部 RPG 也独立校验 playOnce 与调度队列）
                var requestResult = scheduler.PlayScript(script, "J1_ARRIVE", NarrationPriority.Main, NarrationConflictPolicy.Preempt);
                Assert(requestResult == NarrationScheduleResult.Started, "J1_ARRIVE 应立即开始播报");
                Assert(scheduler.IsActive, "scheduler.IsActive 应为 true");

                bool ruleOk = router.TryExecuteRule(0, now: 10.0);
                Assert(ruleOk, "Flow_ThreeJin_VistaOverview 路由规则应成功提交或排队");
                Assert(router.FiredCount == 1 && scheduler.QueuedCount >= 1, "路由器应在主线播报时安全排队 J3_OPTICAL_VISTA_DONE");

                // 模拟 OptionalNarrationTrigger.playOnce 状态隔离
                var rpgGo = new GameObject("Temp_DummyRpg");
                var dummyRpg = rpgGo.AddComponent<LinearRpgController>();
                var trig = tempRoot.AddComponent<OptionalNarrationTrigger>();
                trig.rpg = dummyRpg;
                trig.scheduler = scheduler;
                trig.scriptAsset = script;
                trig.sectionId = "J1_LIBRARY";
                trig.conflictPolicy = NarrationConflictPolicy.Queue;
                trig.playOnce = true;

                Assert(trig.TryTriggerNow(now: 20.0), "OptionalNarrationTrigger 首次应允许触发");
                Assert(!trig.TryTriggerNow(now: 25.0), "OptionalNarrationTrigger 开启 playOnce 后同一局二次触发必须被拦截");
                trig.ResetSessionTrigger();
                Assert(trig.TryTriggerNow(now: 30.0), "ResetSessionTrigger 后应可再次触发");
                Obj.DestroyImmediate(rpgGo);
            }
            finally
            {
                Obj.DestroyImmediate(tempRoot);
            }
        }

        static void VerifyZone0WristMoveStopSimulation()
        {
            var root = new GameObject("Temp_Zone0TrialSim");
            try
            {
                var rigGo = new GameObject("SimRigRoot");
                rigGo.transform.SetParent(root.transform, false);
                rigGo.transform.position = new Vector3(-1.5f, 0.02f, -1.70f);
                var headGo = new GameObject("SimHead");
                headGo.transform.SetParent(rigGo.transform, false);
                headGo.transform.localPosition = new Vector3(0f, 1.60f, 0f);

                var stopGo = new GameObject("收指停稳区");
                stopGo.transform.SetParent(root.transform, false);
                stopGo.transform.position = new Vector3(-0.9f, -0.05f, 1.05f);
                var stopBox = stopGo.AddComponent<BoxCollider>();
                stopBox.isTrigger = true;
                stopBox.center = new Vector3(0f, 1.0f, 0f);
                stopBox.size = new Vector3(2.0f, 3.0f, 1.7f);

                var playerObj = root.AddComponent<PlayerObj>();
                playerObj.Initialize(null);
                var rpg = root.AddComponent<LinearRpgController>();
                var loco = root.AddComponent<RpgLocomotionController>();
                loco.rigRoot = rigGo.transform;
                loco.head = headGo.transform;
                var wrist = root.AddComponent<WristMenuController>();
                rpg.locomotion = loco;
                rpg.wristMenu = wrist;

                SetNonPublicField(rpg, "playerObject", playerObj);
                SetNonPublicField(rpg, "initialized", true);
                SetNonPublicField(rpg, "startCalled", true);
                SetNonPublicField(rpg, "skillCatalogReady", true);
                SetNonPublicField(rpg, "stageEntered", true);
                Assert(rpg.CanAct, "模拟 LinearRpgController.CanAct 必须为 true");

                var trial = root.AddComponent<ThreeJinZone0TrialController>();
                trial.rpg = rpg;
                trial.stopZoneArea = stopBox;
                trial.stopHoldDuration = 0.5f;

                trial.BeginTrialAfterWake();
                Assert(trial.CurrentPhase == ThreeJinZone0Phase.Wrist,
                    $"BeginTrialAfterWake 后应进入 Wrist，实际={trial.CurrentPhase}");

                // 模拟腕匣点按开启 Launcher（或直开面板）并无需额外 1.5s 等待即切入 Move
                typeof(WristMenuState).GetProperty("LauncherOpen")?.SetValue(wrist.State, true);
                MethodInfo openTeaching = typeof(ThreeJinZone0TrialController).GetMethod("OnWristTapped", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert(openTeaching != null, "ThreeJinZone0TrialController.OnWristTapped 方法缺失");
                openTeaching.Invoke(trial, new object[] { true });
                Assert(trial.CurrentPhase == ThreeJinZone0Phase.Move,
                    $"WristTapConfirmed(true) 后应立即从 Wrist 推进至 Move，实际={trial.CurrentPhase}");

                // 在出生点停稳时不得误触发 Move -> Fire1
                trial.Tick(0.8f);
                Assert(!trial.IsInsideStopZone(loco.PlayerFloorPosition) && trial.CurrentPhase == ThreeJinZone0Phase.Move,
                    "未踏入白石停稳区时不得推进到 Fire1");

                // 移至白石记号 (-0.9, 0.02, 1.05) 并停稳超过 stopHoldDuration -> 推进 Fire1
                rigGo.transform.position = new Vector3(-0.9f, 0.02f, 1.05f);
                Assert(trial.IsInsideStopZone(loco.PlayerFloorPosition),
                    "玩家站上白石记号后 IsInsideStopZone 必须为 true");
                trial.Tick(0.25f);
                Assert(trial.CurrentPhase == ThreeJinZone0Phase.Move,
                    "停稳未满 stopHoldDuration 时应保持 Move");
                trial.Tick(0.35f);
                Assert(trial.CurrentPhase == ThreeJinZone0Phase.Fire1,
                    $"在白石停稳区内驻留 >= stopHoldDuration 后必须推进至 Fire1，实际={trial.CurrentPhase}");
            }
            finally
            {
                Obj.DestroyImmediate(root);
            }
        }

        static void VerifyTrialRoomEncounterTriggerOneShot()
        {
            Assert(typeof(InteractableBase).IsAssignableFrom(typeof(TrialRoomEncounterTrigger)),
                "TrialRoomEncounterTrigger 必须继承 InteractableBase");
            MethodInfo canInteract = typeof(TrialRoomEncounterTrigger).GetMethod(
                nameof(InteractableBase.CanInteract),
                BindingFlags.Instance | BindingFlags.Public);
            Assert(canInteract != null && canInteract.DeclaringType == typeof(TrialRoomEncounterTrigger),
                "TrialRoomEncounterTrigger 必须重写 CanInteract 交互门控方法");

            var root = new GameObject("Temp_TrialRoomTriggerSim");
            var otherGo = new GameObject("NonPlayerProp");
            var enteredFlow = ScriptableObject.CreateInstance<FlowNodeSO>();
            var clearedFlow = ScriptableObject.CreateInstance<FlowNodeSO>();
            try
            {
                enteredFlow.flowId = "test.zone0.trial_entered";
                clearedFlow.flowId = "test.zone0.trial_cleared";

                var rigGo = new GameObject("SimRigRoot");
                rigGo.transform.SetParent(root.transform, false);
                rigGo.transform.position = new Vector3(0f, 0f, 26f);
                var headGo = new GameObject("SimHead");
                headGo.transform.SetParent(rigGo.transform, false);
                headGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
                var playerCol = rigGo.AddComponent<CapsuleCollider>();

                var nonPlayerCol = otherGo.AddComponent<BoxCollider>();

                var playerRootGo = new GameObject("SimPlayerController");
                playerRootGo.transform.SetParent(root.transform, false);
                var playerObj = playerRootGo.AddComponent<PlayerObj>();
                playerObj.Initialize(null);
                var rpg = playerRootGo.AddComponent<LinearRpgController>();
                var loco = playerRootGo.AddComponent<RpgLocomotionController>();
                loco.rigRoot = rigGo.transform;
                loco.head = headGo.transform;
                rpg.locomotion = loco;
                rpg.roomControlsEncounter = true;

                SetNonPublicField(rpg, "playerObject", playerObj);

                var roomGo = new GameObject("SimTrialRoom");
                roomGo.transform.SetParent(root.transform, false);
                var box = roomGo.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = new Vector3(0f, 1f, 26.4f);
                box.size = new Vector3(13.6f, 4f, 14.8f);

                var encounter = roomGo.AddComponent<CombatRoomEncounter>();
                encounter.rpg = rpg;
                encounter.area = box;
                encounter.clearedFlowNode = clearedFlow;
                encounter.enabled = false;

                var trigger = roomGo.AddComponent<TrialRoomEncounterTrigger>();
                trigger.defaultPlayer = rpg;
                trigger.encounter = encounter;
                trigger.triggerCollider = box;
                trigger.completionFlowNode = enteredFlow;
                trigger.closeEncounterOnExit = true;
                trigger.suppressBlockedFeedbackAfterTrigger = true;

                var ctx = InteractionContext.Scripted(rpg, rigGo.transform.position);
                var publishedEvents = new List<WorldTriggerNotice>();
                IDisposable eventSub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, n =>
                {
                    if (n.Source == trigger)
                        publishedEvents.Add(n);
                }, trigger);
                try
                {
                    // 0) 非玩家碰撞体进入不得触发
                    Assert(!trigger.HandleTriggerEnter(nonPlayerCol), "非玩家碰撞体进入试炼屋触发盒不得触发残机偶");
                    Assert(trigger.TriggerCount == 0 && !encounter.enabled && publishedEvents.Count == 0,
                        "非玩家误入不得启用遭遇或发布事件");

                    // 1) 首次进入前 CanInteract 必须为 true，进入碰撞盒调用 OnInteract 仅触发一次
                    Assert(trigger.CanInteract(ctx, out _), "首次进入前 CanInteract 必须返回 true");
                    Assert(trigger.HandleTriggerEnter(playerCol), "首次进入试炼屋碰撞盒必须通过 OnInteract 成功触发");
                    Assert(trigger.HasTriggered && trigger.TriggerCount == 1, "首次触发后 HasTriggered=true 且 TriggerCount=1");
                    Assert(encounter.enabled, "首次触发后必须启用试炼屋 CombatRoomEncounter");
                    Assert(publishedEvents.Count == 1 &&
                           publishedEvents[0].Verb == WorldTriggerVerbs.Entered &&
                           publishedEvents[0].FlowId == enteredFlow.EffectiveId,
                        "首次触发后 InteractableBase.OnInteract 必须通过 WorldTriggerEvents 发布 Entered 事件与流程 ID");

                    // 2) 触发后再次检查 CanInteract 必须返回 false
                    Assert(!trigger.CanInteract(ctx, out string blockReason) && !string.IsNullOrWhiteSpace(blockReason),
                        "触发一次后 CanInteract 必须返回 false 并给出阻断原因");

                    // 3) 离开试炼屋 -> 单次遭遇收口停用
                    rigGo.transform.position = new Vector3(0f, 0f, 36.5f);
                    trigger.HandleTriggerExit(playerCol);
                    Assert(!encounter.enabled && encounter.IsComplete,
                        "离开已触发的试炼屋后遭遇必须收口停用，防止后续重入再刷残机偶");

                    // 4) 重入试炼屋 -> 碰撞盒再次调用 OnInteract，但被 CanInteract 严格拦截
                    rigGo.transform.position = new Vector3(0f, 0f, 26f);
                    Assert(!trigger.HandleTriggerEnter(playerCol), "重入试炼屋必须被 CanInteract 拦截并返回 false");
                    Assert(!trigger.CanInteract(ctx, out _), "重入试炼屋时 CanInteract 仍必须为 false");
                    Assert(trigger.TriggerCount == 1 && !encounter.enabled && publishedEvents.Count == 1,
                        "重入试炼屋绝不能再次触发、发布事件或重新启用残机偶遭遇");

                    // 5) 读档/新实例检测到 enteredFlow 已完成时也必须阻断
                    Assert(playerObj.Model.CompleteFlow(enteredFlow.EffectiveId), "模拟存档已记录试炼屋进入流程节点");
                    var restoredGo = new GameObject("SimTrialRoomRestored");
                    restoredGo.transform.SetParent(root.transform, false);
                    var restoredBox = restoredGo.AddComponent<BoxCollider>();
                    restoredBox.isTrigger = true;
                    var restoredEncounter = restoredGo.AddComponent<CombatRoomEncounter>();
                    restoredEncounter.rpg = rpg;
                    restoredEncounter.area = restoredBox;
                    restoredEncounter.enabled = false;
                    var restoredTrigger = restoredGo.AddComponent<TrialRoomEncounterTrigger>();
                    restoredTrigger.defaultPlayer = rpg;
                    restoredTrigger.encounter = restoredEncounter;
                    restoredTrigger.triggerCollider = restoredBox;
                    restoredTrigger.completionFlowNode = enteredFlow;

                    Assert(!restoredTrigger.CanInteract(ctx, out _), "流程节点已记录触发时读档实例 CanInteract 必须为 false");
                    Assert(!restoredTrigger.HandleTriggerEnter(playerCol) && restoredTrigger.TriggerCount == 0 && !restoredEncounter.enabled,
                        "流程节点已记录触发时重入不得再次启用残机偶");
                }
                finally
                {
                    eventSub?.Dispose();
                }
            }
            finally
            {
                Obj.DestroyImmediate(otherGo);
                Obj.DestroyImmediate(root);
                Obj.DestroyImmediate(enteredFlow);
                Obj.DestroyImmediate(clearedFlow);
            }
        }

        static void SetNonPublicField(object target, string fieldName, object value)
        {
            FieldInfo fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(fi != null, $"{target.GetType().Name} 缺少私有字段 {fieldName}");
            fi.SetValue(target, value);
        }

        static void VerifyStationArenaNarrationWiring()
        {
            PicoNewInteractionsBuild.CreateOrRefreshScene(restorePreviousScenes: false);
            Scene scene = SceneManager.GetActiveScene();
            var player = Obj.FindFirstObjectByType<LinearRpgController>();
            Assert(player != null, "PicoNewInteractionsTest.unity 缺少 LinearRpgController");
            var scheduler = player.GetComponent<NarrationScheduler>();
            var router = player.GetComponent<ChapterNarrationRouter>();
            Assert(scheduler && scheduler.controller && scheduler.subtitleLabel,
                "PicoNewInteractionsTest.unity 缺少旁白调度器或字幕板");
            Assert(router && router.defaultScript && router.rules != null && router.rules.Count >= 4,
                "PicoNewInteractionsTest.unity 缺少旁白路由器或规则");
        }

        [MenuItem("NarutoVR/检查/三进火球术永久学习（Play）")]
        public static void VerifyFireballLearning()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("请在 Play 模式下运行");
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            var origin = new Vector3(147, 70, 381);
            var catalog = AssetDatabase.LoadAssetAtPath<SkillCatalog>(SkillConfigurationSetup.CatalogPath);
            var shield = (ShieldEffectDefinition)catalog.skills.Single(s => s.skillId == "buff.zi").effectDefinition;
            float capacity = shield.capacity;
            var group = new GameObject("三进火球教学回归");
            group.SetActive(false);
            try
            {
                var playerAsset = AssetDatabase.LoadAssetAtPath<RpgPlayerDefinition>("Assets/ScriptableObjects/玩家定义配置/默认玩家.asset");
                Assert(playerAsset, "缺少三进与二章的实际玩家定义");
                using var f = new EnemyAttackChecks.RpgFixture(origin, playerAsset, "fireball");
                var player = f.Controller;
                var trial = group.AddComponent<ThreeJinZone0TrialController>();
                trial.rpg = player;
                SkillTrainingTarget Target(string name)
                {
                    var go = new GameObject(name);
                    go.transform.SetParent(group.transform);
                    go.transform.position = origin + Vector3.up * 3f;
                    go.AddComponent<BoxCollider>().size = Vector3.one * .12f;
                    return go.AddComponent<SkillTrainingTarget>();
                }
                trial.primaryTarget = Target("正靶");
                trial.secondaryTarget = Target("侧靶");
                group.SetActive(true);
                var phase = typeof(ThreeJinZone0TrialController).GetField("phase", hidden);
                var capture = typeof(LinearRpgController).GetMethod("CaptureSaveCandidate", hidden);
                var entry = typeof(LinearRpgController).GetField("gateEntry", hidden);
                var build = typeof(LinearRpgController).GetMethod("BuildGateCheckpoint", hidden);
                var fresh = (RpgProgressData)capture.Invoke(player, null);
                RpgProgressData Transfer()
                {
                    var current = (RpgProgressData)capture.Invoke(player, null);
                    var ticket = Activator.CreateInstance(entry.FieldType, hidden, null,
                        new object[] { "Chapter02_SuspendedPath_V3Whitebox", current, new List<Type>() }, null);
                    entry.SetValue(player, ticket);
                    try { return (RpgProgressData)build.Invoke(player, new object[] { fresh }); }
                    finally { entry.SetValue(player, null); }
                }
                bool Learned() => player.IsSkillUnlocked("fireball");
                Assert(player.IsSkillAvailable("fireball") && !Learned(), "初始试用不能视为永久解锁");
                player.MarkFlowCompleted("threejin.zone0.primary_target_hit");
                player.MarkFlowCompleted("threejin.zone0.secondary_target_hit");
                Assert(player.RestoreCheckpoint() && !Learned() && !Transfer().unlockedSkillIds.Contains("fireball"),
                    "仅有旧靶记录或跳过教学时不补发火球术");
                phase.SetValue(trial, ThreeJinZone0Phase.Fire1);
                typeof(SkillController).GetMethod("OnTargetHit", hidden).Invoke(f.Effects, new object[] { trial.primaryTarget });
                Assert(!Learned(), "其他投射物命中不授予火球术");
                phase.SetValue(trial, ThreeJinZone0Phase.Fire1);
                typeof(SkillController).GetMethod("OnFireballTrainingHit", hidden).Invoke(f.Effects, new object[] { trial.secondaryTarget });
                Assert(!Learned(), "错误靶位不能授予火球术");
                f.Effects.WristPoseOverride = _ => new Pose(origin + Vector3.up * 1.4f + Vector3.forward * .5f, Quaternion.identity);
                f.Effects.ThrowGripProvider = (_, _) => default;
                Assert(player.DebugCast("fireball") && !Learned(), "只生成未命中不能授予火球术 " + player.Status);
                trial.primaryTarget.transform.position = f.Effects.HeldThrowPosition;
                Physics.SyncTransforms();
                typeof(SkillController).GetMethod("Launch", hidden).Invoke(f.Effects, new object[] { Vector3.forward });
                Assert(trial.primaryTarget.HitCount == 1 && Learned(), "真实火球命中教学靶应永久解锁 " + player.Status);
                Assert(player.FlushPendingCheckpoint() && player.RestoreCheckpoint() && Learned(), "读回检查点应保留火球术");
                int grants = player.Model.UnlockedSkillCount;
                typeof(SkillController).GetMethod("OnFireballTrainingHit", hidden).Invoke(f.Effects, new object[] { trial.secondaryTarget });
                Assert(player.Model.UnlockedSkillCount == grants, "命中第二靶不能重复发放");
                var arriving = Transfer();
                Assert(arriving.unlockedSkillIds.Count(id => id == "fireball") == 1, "传送不丢失或重复解锁火球术");
                Debug.Log("[三进火球] 试用、旧档、其他投射物、错靶、成球、实靶、恢复和跨章合并通过");
            }
            finally { shield.capacity = capacity; Obj.DestroyImmediate(group); }
        }

        static List<(string lineId, string audioFile)> ReadCsvAudioEntries(string text)
        {
            if (text.Length > 0 && text[0] == '\uFEFF')
                text = text.Substring(1);
            var rows = new List<List<string>>();
            var cur = new List<string>();
            int pos = 0;
            while (pos < text.Length)
            {
                Match m = CsvLineRegex.Match(text, pos);
                if (!m.Success) throw new InvalidDataException("CSV 格式错误");
                cur.Add(m.Groups[1].Success ? m.Groups[1].Value.Replace("\"\"", "\"") : m.Groups[2].Value);
                pos += m.Length;
                if (m.Groups[3].Value == ",") continue;
                rows.Add(cur);
                if (pos >= text.Length) break;
                cur = new List<string>();
            }
            int iLine = rows[0].FindIndex(h => h.Trim() == "lineId");
            int iAudio = rows[0].FindIndex(h => h.Trim() == "audioFileName");
            return rows.Skip(1).Where(r => r.Any(c => !string.IsNullOrWhiteSpace(c)))
                .Select(r => (r[iLine].Trim(), r[iAudio].Trim())).ToList();
        }
    }
}
#endif
