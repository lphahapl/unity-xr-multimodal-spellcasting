#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NarutoVR.Audio;
using NarutoVR.Interaction;
using NarutoVR.SealCombat;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NarutoVR.Editor
{
    /// <summary>
    /// 第一章（三进重制版）旁白台本资产生成与场景旁白路由器/触发盒自动装配器。
    /// </summary>
    public static class ThreeJinNarrationInstaller
    {
        public const string CsvRelativePath = "docs/architecture/首章三进重制旁白/01_三进首章旁白总表_审核版.csv";
        public const string ScriptAssetPath = "Assets/ScriptableObjects/旁白台本配置/首章三进重制旁白台本.asset";
        public const string ChineseFontPath = "Assets/SealLab/Resources/Fonts/NotoSansCJKsc-Regular.otf";

        static readonly Regex CsvTokenRegex = new Regex(@"\G(?:""((?:[^""]|"""")*)""|([^"",\r\n]*))(,|\r\n|\r|\n|\z)", RegexOptions.Compiled);

        sealed class CsvMasterRow
        {
            public string StepId;
            public string LineId;
            public string ControllerGroup;
            public string AudioFileName;
            public string Speaker;
            public string Text;
            public string AdvanceModeRaw;
            public string PriorityRaw;
            public string ConflictRaw;
            public float DelayAfter;
        }

        [MenuItem("Tools/NarutoVR/第一章/从三进CSV生成旁白台本资产")]
        public static NarrationScriptSO CreateOrRefreshScriptAsset()
        {
            string repoRoot = Directory.GetParent(Application.dataPath).FullName;
            string csvFullPath = Path.Combine(repoRoot, CsvRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(csvFullPath))
                throw new FileNotFoundException($"Missing Three-Jin master CSV at {csvFullPath}");

            List<CsvMasterRow> rows = ParseMasterCsv(File.ReadAllText(csvFullPath));

            Directory.CreateDirectory(Path.GetDirectoryName(ScriptAssetPath));
            var script = AssetDatabase.LoadAssetAtPath<NarrationScriptSO>(ScriptAssetPath);
            if (!script)
            {
                script = ScriptableObject.CreateInstance<NarrationScriptSO>();
                AssetDatabase.CreateAsset(script, ScriptAssetPath);
            }

            script.scriptId = "ch01.threejin.v2";
            script.sections = new List<NarrationSectionData>();

            var groupOrder = new List<string>();
            var byGroup = new Dictionary<string, List<CsvMasterRow>>(StringComparer.Ordinal);
            var byLineId = new Dictionary<string, CsvMasterRow>(StringComparer.Ordinal);

            foreach (var r in rows)
            {
                byLineId[r.LineId] = r;
                if (!byGroup.TryGetValue(r.ControllerGroup, out var list))
                {
                    list = new List<CsvMasterRow>();
                    byGroup[r.ControllerGroup] = list;
                    groupOrder.Add(r.ControllerGroup);
                }
                list.Add(r);
            }

            foreach (string groupId in groupOrder)
            {
                List<CsvMasterRow> grpRows = byGroup[groupId];
                var first = grpRows[0];
                var section = new NarrationSectionData
                {
                    sectionId = groupId,
                    defaultPriority = ParsePriority(first.PriorityRaw),
                    defaultConflictPolicy = ParseConflict(first.ConflictRaw),
                    lines = grpRows.Select(ToLineData).ToList()
                };
                script.sections.Add(section);
            }

            // 细粒度单句/双句段落（供 ChapterNarrationRouter 与 OptionalNarrationTrigger 精确触发）
            AddSplitSection(script, byLineId, "ZONE0_WAKE_MOVE",      NarrationPriority.Side, NarrationConflictPolicy.Queue, "MV01");
            AddSplitSection(script, byLineId, "ZONE0_EXIT_ONLY",      NarrationPriority.Main, NarrationConflictPolicy.Preempt, "EX01");
            AddSplitSection(script, byLineId, "PUZZLE_SOLVED_WITH_LEAF", NarrationPriority.Main, NarrationConflictPolicy.Preempt, "PZ02", "LF01");
            AddSplitSection(script, byLineId, "J1_PLUMB_SCALE_INTRO", NarrationPriority.Side, NarrationConflictPolicy.Queue, "PS01", "PS02");
            AddSplitSection(script, byLineId, "J1_PLUMB_SCALE_DONE",  NarrationPriority.Side, NarrationConflictPolicy.Queue, "PS03");
            AddSplitSection(script, byLineId, "J1_LIBRARY_INTRO",     NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy, "LB01");
            AddSplitSection(script, byLineId, "J1_LIBRARY_OPENED",    NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy, "LB02");
            AddSplitSection(script, byLineId, "J1_EAST_A_INTRO",      NarrationPriority.Side, NarrationConflictPolicy.Queue, "EA01");
            AddSplitSection(script, byLineId, "J1_EAST_A_COMBAT",     NarrationPriority.Main, NarrationConflictPolicy.Preempt, "EA02");
            AddSplitSection(script, byLineId, "J1_EAST_A_DONE",       NarrationPriority.Side, NarrationConflictPolicy.Queue, "EA03");
            AddSplitSection(script, byLineId, "J2_WORKSHOPS_INTRO",   NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy, "WS01");
            AddSplitSection(script, byLineId, "J2_WORKSHOPS_CHEST",   NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy, "WS02");
            AddSplitSection(script, byLineId, "J2_EAST_B_INTRO",      NarrationPriority.Side, NarrationConflictPolicy.Queue, "EB01");
            AddSplitSection(script, byLineId, "J2_EAST_B_COMBAT",     NarrationPriority.Main, NarrationConflictPolicy.Preempt, "EB02");
            AddSplitSection(script, byLineId, "J2_EAST_B_DONE",       NarrationPriority.Side, NarrationConflictPolicy.Queue, "EB03");
            AddSplitSection(script, byLineId, "J3_TIANYI_MAIN",       NarrationPriority.Side, NarrationConflictPolicy.Queue, "TY01");
            AddSplitSection(script, byLineId, "J3_TIANYI_WEST",       NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy, "TY02");
            AddSplitSection(script, byLineId, "J3_OPTICAL_VISTA_INTRO", NarrationPriority.Side, NarrationConflictPolicy.Queue, "VS01", "VS02");
            AddSplitSection(script, byLineId, "J3_OPTICAL_VISTA_DONE",  NarrationPriority.Side, NarrationConflictPolicy.Queue, "VS03");

            EditorUtility.SetDirty(script);
            AssetDatabase.SaveAssets();
            Debug.Log($"[ThreeJinNarrationInstaller] Updated {ScriptAssetPath}: {rows.Count} rows, {script.sections.Count} sections.");
            return script;
        }

        public static void InstallForThreeJinScene(Scene scene, InstalledPlayerRig installed)
        {
            if (!scene.IsValid() || !scene.isLoaded || installed == null || !installed.Player)
                return;

            NarrationScriptSO script = CreateOrRefreshScriptAsset();
            SetupSchedulerAndRouter(scene, installed.Player, script, out NarrationScheduler scheduler, out ChapterNarrationRouter router);
            ConfigureThreeJinProgressionOrder(scheduler);

            // 1) ChapterNarrationRouter 流程节点与机关完成事件规则
            AddFlowRule(router, LoadFlow("Flow_ThreeJin_ScaleCalibrated"), "J1_PLUMB_SCALE_DONE", NarrationPriority.Side, NarrationConflictPolicy.Queue,
                supersedesSections: new[] { "J1_PLUMB_SCALE_INTRO", "HINT_PLUMB_SCALE" });
            AddFlowRule(router, LoadFlow("Flow_ThreeJin_VistaOverview"),   "J3_OPTICAL_VISTA_DONE", NarrationPriority.Side, NarrationConflictPolicy.Queue,
                supersedesSections: new[] { "J3_OPTICAL_VISTA_INTRO", "HINT_VISTA" });

            // 注意：RewardChest/SupplyRack 的 completionFlowNode 在 WorldTriggerEvents.Opened 发布前已由 InteractableBase 标记完成，
            // 故这里 playedFlow 必须传 null（靠 playOnce + 容器自身防重），否则 TryExecuteRule 会被误判已完成而跳过！
            BindNamedObjectRule(scene, router, "RewardChest_EastA_Rations", WorldTriggerVerbs.Opened,
                null, "J1_EAST_A_DONE", NarrationPriority.Side, NarrationConflictPolicy.Queue,
                playOnce: true, supersedesSections: new[] { "J1_EAST_A_INTRO", "J1_EAST_A_COMBAT" });
            BindNamedObjectRule(scene, router, "SupplyRack_EastB_SongmoInk", WorldTriggerVerbs.Opened,
                null, "J2_EAST_B_DONE", NarrationPriority.Side, NarrationConflictPolicy.Queue,
                playOnce: true, supersedesSections: new[] { "J2_EAST_B_INTRO", "J2_EAST_B_COMBAT" });

            bool hasCopperLeaf = FindAllInScene<CopperLeafPickupInteractable>(scene).Any(l => l && l.leaf);
            FlowNodeSO discSolvedFlow = EnsureFlowNode("Flow_ThreeJin_DiscPuzzleSolved", "threejin.puzzle.disc_solved");
            AddFlowRule(router, discSolvedFlow, hasCopperLeaf ? "PUZZLE_SOLVED_WITH_LEAF" : "PUZZLE_SOLVED",
                NarrationPriority.Main, NarrationConflictPolicy.Preempt,
                supersedesSections: new[] { "PUZZLE_INTRO", "J2_COURTYARD", "HINT_PUZZLE1", "HINT_PUZZLE2", "HINT_PUZZLE3" });

            foreach (var leaf in FindAllInScene<CopperLeafPickupInteractable>(scene))
            {
                if (!leaf || !leaf.leaf) continue;
                router.rules.Add(new NarrationTriggerRule
                {
                    triggerSource = leaf,
                    verbFilter = WorldTriggerVerbs.Collected,
                    playOnce = true,
                    sectionId = "LEAF_SEAT",
                    overridePriority = true,
                    priority = NarrationPriority.Main,
                    overrideConflictPolicy = true,
                    conflictPolicy = NarrationConflictPolicy.Preempt,
                    supersedesSectionIds = new[] { "PUZZLE_SOLVED_WITH_LEAF", "PUZZLE_SOLVED", "LEAF_PICKUP", "PUZZLE_INTRO", "HINT_PUZZLE1", "HINT_PUZZLE2", "HINT_PUZZLE3" }
                });
            }

            BindNamedObjectRule(scene, router, "SearchContainer_West_DrawerChest", WorldTriggerVerbs.Opened,
                null, "J2_WORKSHOPS_CHEST", NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy, playOnce: true);
            BindNamedObjectRule(scene, router, "SearchContainer_East_BronzeBox", WorldTriggerVerbs.Opened,
                null, "J2_WORKSHOPS_CHEST", NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy, playOnce: true);
            BindNamedObjectRule(scene, router, "SearchContainer_North_ToolChest", WorldTriggerVerbs.Opened,
                null, "J2_WORKSHOPS_CHEST", NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy, playOnce: true);

            router.RebuildIndex();

            // 2) 空间触发盒（16 处 + 复用已有 VoiceTrigger_Ch01_VistaOverview；已移除不存在校验座的 Trigger_J2_GateCheck）
            Transform triggerRoot = RecreateTriggerGroupRoot(scene, "11 · 三进旁白触发区");

            var specs = new (string name, Vector3 pos, Vector3 size, string section, NarrationPriority prio, NarrationConflictPolicy pol)[]
            {
                ("Trigger_J1_Arrive",          new Vector3(  0.0f, 1.5f,  36.8f), new Vector3(10.0f, 4f,  5.0f), "J1_ARRIVE",           NarrationPriority.Main, NarrationConflictPolicy.Preempt),
                ("Trigger_J1_PlumbScale",      new Vector3(  0.0f, 1.5f,  40.8f), new Vector3( 5.5f, 4f,  4.5f), "J1_PLUMB_SCALE_INTRO", NarrationPriority.Side, NarrationConflictPolicy.Queue),
                ("Trigger_J1_Library",         new Vector3(-22.2f, 1.8f,  48.0f), new Vector3( 9.0f, 4f, 11.0f), "J1_LIBRARY",          NarrationPriority.Side, NarrationConflictPolicy.Queue),
                ("Trigger_J1_EastA",           new Vector3( 24.0f, 1.5f,  48.0f), new Vector3(10.0f, 4f, 12.0f), "J1_EAST_A_INTRO",     NarrationPriority.Side, NarrationConflictPolicy.Queue),
                ("Trigger_J1_BrokenRoad",      new Vector3(-17.5f, 1.5f,  40.5f), new Vector3( 8.0f, 4f,  8.0f), "J1_BROKEN_ROAD",      NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy),
                ("Trigger_J1_Gate",            new Vector3(  0.0f, 1.8f,  58.5f), new Vector3(15.0f, 4f,  5.5f), "J1_GATE",             NarrationPriority.Main, NarrationConflictPolicy.Preempt),
                ("Trigger_J2_Courtyard",       new Vector3(  0.0f, 2.4f,  68.5f), new Vector3(14.0f, 4f,  7.0f), "J2_COURTYARD",        NarrationPriority.Main, NarrationConflictPolicy.Queue),
                ("Trigger_J2_PuzzleIntro",     new Vector3(  0.0f, 2.4f,  77.5f), new Vector3( 8.5f, 4f,  6.5f), "PUZZLE_INTRO",        NarrationPriority.Main, NarrationConflictPolicy.Queue),
                ("Trigger_J2_Workshops_West",  new Vector3(-22.5f, 2.4f,  78.0f), new Vector3( 9.0f, 4f, 14.0f), "J2_WORKSHOPS_INTRO",  NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy),
                ("Trigger_J2_Workshops_East",  new Vector3( 23.5f, 2.4f,  78.0f), new Vector3( 9.0f, 4f, 14.0f), "J2_WORKSHOPS_INTRO",  NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy),
                ("Trigger_J2_HydroGear",       new Vector3( 12.2f, 2.4f,  86.0f), new Vector3( 6.5f, 4f,  7.0f), "J2_HYDRO_GEAR",       NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy),
                ("Trigger_J2_EastB",           new Vector3( 25.0f, 2.4f,  93.4f), new Vector3( 9.0f, 4f,  7.0f), "J2_EAST_B_INTRO",     NarrationPriority.Side, NarrationConflictPolicy.Queue),
                ("Trigger_J3_WaterPath",       new Vector3(  0.0f, 3.3f, 102.5f), new Vector3(14.0f, 4f,  6.5f), "WATER_PATH",          NarrationPriority.Main, NarrationConflictPolicy.Preempt),
                ("Trigger_J3_Tianyi",          new Vector3(  0.0f, 4.8f, 115.0f), new Vector3(12.0f, 5f, 12.0f), "J3_TIANYI_MAIN",      NarrationPriority.Side, NarrationConflictPolicy.Queue),
                ("Trigger_J3_WestScenic",      new Vector3(-22.0f, 3.3f, 115.0f), new Vector3(10.0f, 4f, 12.0f), "J3_TIANYI_WEST",      NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy),
                ("Trigger_J3_CliffEnd",        new Vector3(  0.0f, 3.3f, 141.5f), new Vector3(12.0f, 4f, 10.0f), "CHAPTER_END",         NarrationPriority.Main, NarrationConflictPolicy.Preempt),
            };

            foreach (var sp in specs)
            {
                var go = new GameObject(sp.name);
                go.transform.SetParent(triggerRoot, false);
                go.transform.position = sp.pos;
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = sp.size;
                var trig = go.AddComponent<OptionalNarrationTrigger>();
                trig.rpg = installed.Player;
                trig.scheduler = scheduler;
                trig.triggerArea = box;
                trig.scriptAsset = script;
                trig.sectionId = sp.section;
                trig.priority = sp.prio;
                trig.conflictPolicy = sp.pol;
                trig.playOnce = true;
                if (discSolvedFlow && sp.name == "Trigger_J2_PuzzleIntro")
                {
                    trig.triggerCondition = new FlowCondition
                    {
                        blockedByFlows = new[] { discSolvedFlow },
                        blockedReason = "二进双盘已校准"
                    };
                }
            }

            // 绑定已有的东观景台 C 触发盒 VoiceTrigger_Ch01_VistaOverview
            GameObject existingVistaTrigger = FindObjectByName(scene, "VoiceTrigger_Ch01_VistaOverview");
            if (existingVistaTrigger)
            {
                // 确保纵深覆盖玩家脚底高度 Y=1.96m
                Vector3 lp = existingVistaTrigger.transform.localPosition;
                if (lp.y > 1.55f)
                    existingVistaTrigger.transform.localPosition = new Vector3(lp.x, 1.45f, lp.z);

                var col = existingVistaTrigger.TryGetComponent<BoxCollider>(out var c) && c ? c : existingVistaTrigger.AddComponent<BoxCollider>();
                col.isTrigger = true;
                var trig = GetOrAdd<OptionalNarrationTrigger>(existingVistaTrigger);
                trig.rpg = installed.Player;
                trig.scheduler = scheduler;
                trig.triggerArea = col;
                trig.scriptAsset = script;
                trig.sectionId = "J3_OPTICAL_VISTA_INTRO";
                trig.priority = NarrationPriority.Side;
                trig.conflictPolicy = NarrationConflictPolicy.Queue;
                trig.playOnce = true;
            }

            // 3) Zone 0 苏醒序幕演出（帘黑渐变、低位起身与 WK01/WK02 -> MV01 引导）+ 光点引路
            InstallWakeUpPreludeAndTrail(scene, installed.Player, scheduler, script);

            EditorSceneManager.MarkSceneDirty(scene);
        }

        static void InstallWakeUpPreludeAndTrail(
            Scene scene,
            LinearRpgController player,
            NarrationScheduler scheduler,
            NarrationScriptSO script)
        {
            if (!player) return;

            var wake = GetOrAdd<ThreeJinWakeUpPrelude>(player.gameObject);
            wake.rpg = player;
            wake.scheduler = scheduler;
            wake.scriptAsset = script;
            wake.wakeSectionId = "ROOM_WAKE";
            wake.moveHintSectionId = "ZONE0_WAKE_MOVE";
            wake.curtain = GetOrAdd<OpticalVistaCurtain>(player.gameObject);

            var vistaCfg = AssetDatabase.LoadAssetAtPath<OpticalVistaConfigSO>("Assets/ScriptableObjects/观景配置/三进折光观景配置.asset");
            if (vistaCfg && vistaCfg.overlayMaterial)
                wake.curtainOverlayMaterial = vistaCfg.overlayMaterial;

            // 1) 为首阶段授权 Zone 0 与三进庭院可用术法
            ObjectiveChapterFlow flow = player.chapter as ObjectiveChapterFlow;
            GrantZone0Skills(player, flow);

            // 2) 接线 Zone 0 试炼室（室内训练靶/防御钻/CombatRoomEncounter/门闸拉环安全阀/T02..T10 控制器）
            GameObject zone0Hall = FindObjectByName(scene, "Zone0_AwakeningHall");
            ThreeJinZone0TrialController trial = InstallZone0GameplayWiring(scene, player, scheduler, script, flow, zone0Hall);
            wake.trialController = trial;
            wake.zone0ExitZ = zone0Hall ? 34.0f : 33.7f;

            var tutorialPrompt = GetOrAdd<TrainingTutorialPrompt>(player.gameObject);
            tutorialPrompt.rpg = player;
            tutorialPrompt.wakePrelude = wake;
            tutorialPrompt.trialController = trial;
            tutorialPrompt.narrationScheduler = scheduler;
            tutorialPrompt.trainingRoomMaxZ = wake.zone0ExitZ;
            tutorialPrompt.autoOpenInTrainingRoom = true;
            tutorialPrompt.restrictAutoOpenToChapter01TrainingRoom = true;
            tutorialPrompt.waitForWakeUpPrelude = true;
            tutorialPrompt.followHeadByDefault = true;
            tutorialPrompt.playZhunwangHintOnAutoOpen = true;
            tutorialPrompt.EnsureDefaultTopics();

            // 3) 光点引路路线：Zone 0 苏醒室 -> 停稳区 -> 校靶内闸 -> 实战室 -> 外门 -> 一进校准台 -> 二进仪门 -> 二进双盘 -> 三进天仪高台
            Transform guideRoot = RecreateTriggerGroupRoot(scene, "12 · 三进光点引路路线");
            var route = guideRoot.gameObject.AddComponent<QuestGuideRoute>();
            var courtyardCoords = new[]
            {
                new Vector3(0f, 0.08f, 37.2f),
                new Vector3(0f, 0.08f, 38.6f),
                new Vector3(2.15f, 0.08f, 40.5f),
                new Vector3(0f, 0.08f, 43.2f),
                new Vector3(0f, 0.08f, 54.0f),
                new Vector3(0f, 0.50f, 58.8f),
                new Vector3(0f, 0.98f, 68.0f),
                new Vector3(0f, 0.98f, 75.5f),
                new Vector3(0f, 0.98f, 92.5f),
                new Vector3(0f, 1.40f, 98.5f),
                new Vector3(0f, 1.88f, 108.0f),
            };
            var zone0Coords = zone0Hall
                ? new[]
                {
                    new Vector3(-1.5f, 0.05f, -1.70f),
                    new Vector3(-0.9f, 0.05f,  1.05f),
                    new Vector3( 0.0f, 0.05f,  9.80f),
                    new Vector3( 0.0f, 0.05f, 14.00f),
                    new Vector3( 0.0f, 0.05f, 24.50f),
                    new Vector3( 0.0f, 0.05f, 33.80f),
                }
                : new[]
                {
                    new Vector3(0f, 0.03f, 24.5f),
                    new Vector3(0f, 0.03f, 29.5f),
                    new Vector3(0f, 0.04f, 33.7f),
                };
            var waypointCoords = zone0Coords.Concat(courtyardCoords).ToArray();
            var pts = new Transform[waypointCoords.Length];
            for (int i = 0; i < waypointCoords.Length; i++)
            {
                var wp = new GameObject($"路点_{i + 1:00}");
                wp.transform.SetParent(guideRoot, false);
                wp.transform.position = waypointCoords[i];
                pts[i] = wp.transform;
            }
            route.points = pts;

            if (flow != null && flow.stages != null && flow.stages.Length > 0)
            {
                flow.worldNavigationMarks = true;
                flow.stages[0].visuals.route = route;
                flow.stages[0].visuals.destination = pts[pts.Length - 1];
                flow.stages[0].visuals.trailDelay = 0.5f;

                var taskGuide = GetOrAdd<CourtyardTaskGuide>(guideRoot.gameObject);
                taskGuide.chapter = flow;
                taskGuide.showTrail = true;
                taskGuide.showGestures = false;
                taskGuide.trailHeight = 0.14f;
                Material trailMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Chapter01/QuestTrailGold.mat");
                if (trailMat) taskGuide.guideMaterial = trailMat;
            }
        }

        static void GrantZone0Skills(LinearRpgController player, ObjectiveChapterFlow flow)
        {
            if (!player || flow == null) return;
            var knownIds = new HashSet<string>(StringComparer.Ordinal);
            if (player.skills && player.skills.catalog && player.skills.catalog.skills != null)
            {
                foreach (var s in player.skills.catalog.skills)
                {
                    if (s && !string.IsNullOrWhiteSpace(s.skillId))
                        knownIds.Add(s.skillId);
                }
            }

            string[] desired = { "fireball", "buff.zi", "thunder.sword", "breath.burst", "breath.stream" };
            string[] granted = knownIds.Count > 0
                ? desired.Where(knownIds.Contains).ToArray()
                : desired;

            flow.initialDiscoveries = granted;
            if (flow.stages != null && flow.stages.Length > 0 && flow.stages[0] != null)
                flow.stages[0].trialSkills = granted;
        }

        static ThreeJinZone0TrialController InstallZone0GameplayWiring(
            Scene scene,
            LinearRpgController player,
            NarrationScheduler scheduler,
            NarrationScriptSO script,
            ObjectiveChapterFlow flow,
            GameObject zone0Hall)
        {
            var enemyMgr = player.GetComponent<EnemyManager>();
            var allEncounters = FindAllInScene<CombatRoomEncounter>(scene);
            if (allEncounters.Count > 0)
            {
                player.roomControlsEncounter = true;
                foreach (var enc in allEncounters)
                {
                    if (!enc) continue;
                    enc.rpg = player;
                    if (!enc.enemyManager && enemyMgr)
                        enc.enemyManager = enemyMgr;
                }
            }

            foreach (var drill in FindAllInScene<OpeningDefenseDrill>(scene))
            {
                if (drill) drill.rpg = player;
            }

            FlowNodeSO zone0PrimaryHitFlow = EnsureFlowNode("Flow_ThreeJin_Zone0PrimaryTargetHit", "threejin.zone0.primary_target_hit");
            FlowNodeSO zone0SecondaryHitFlow = EnsureFlowNode("Flow_ThreeJin_Zone0SecondaryTargetHit", "threejin.zone0.secondary_target_hit");
            FlowNodeSO zone0TrialEnteredFlow = EnsureFlowNode("Flow_ThreeJin_Zone0TrialEntered", "threejin.zone0.trial_entered");
            FlowNodeSO zone0TrialClearedFlow = EnsureFlowNode("Flow_ThreeJin_Zone0TrialCleared", "threejin.zone0.trial_cleared");
            FlowNodeSO discSolvedFlow = EnsureFlowNode("Flow_ThreeJin_DiscPuzzleSolved", "threejin.puzzle.disc_solved");
            foreach (var disc in FindAllInScene<ConcentricDiscPuzzleInteractable>(scene))
            {
                if (!disc) continue;
                disc.rpg = player;
                disc.defaultPlayer = player;
                disc.solvedFlowNode = discSolvedFlow;
                var gate = new FlowCondition
                {
                    requiredFlows = new[] { zone0TrialClearedFlow },
                    unmetRequiredReason = "请先完成试炼室实战"
                };
                disc.flowCondition = gate;
                disc.prerequisiteCondition = new FlowCondition
                {
                    requiredFlows = new[] { zone0TrialClearedFlow },
                    unmetRequiredReason = "请先完成试炼室实战"
                };
            }
            foreach (var leaf in FindAllInScene<CopperLeafPickupInteractable>(scene))
            {
                if (!leaf) continue;
                leaf.rpg = player;
                leaf.defaultPlayer = player;
                leaf.unlockCondition = new FlowCondition
                {
                    requiredFlows = new[] { discSolvedFlow },
                    unmetRequiredReason = "请先对齐双盘校规坛"
                };
            }
            foreach (var vista in FindAllInScene<OpticalVistaController>(scene))
            {
                if (!vista) continue;
                vista.defaultPlayer = player;
                vista.flowCondition = new FlowCondition
                {
                    requiredFlows = new[] { discSolvedFlow },
                    unmetRequiredReason = "请先解开二进双盘机关"
                };
            }

            foreach (var enc in FindAllInScene<CombatRoomEncounter>(scene))
            {
                if (!enc) continue;
                enc.rpg = player;
                enc.enemyManager = enemyMgr;
            }

            if (!zone0Hall)
                return null;

            GameObject stopZoneGo = FindChildByName(zone0Hall, "收指停稳区");
            GameObject primaryTargetGo = FindChildByName(zone0Hall, "练习靶 · 5米 · 可重复练习");
            GameObject secondaryTargetGo = FindChildByName(zone0Hall, "第二面侧靶");
            GameObject innerGate = FindChildByName(zone0Hall, "校靶内闸");
            GameObject outerGate = FindChildByName(zone0Hall, "试炼室外门");

            var stopZoneArea = stopZoneGo ? stopZoneGo.GetComponent<BoxCollider>() : null;
            var primaryTarget = primaryTargetGo ? primaryTargetGo.GetComponent<SkillTrainingTarget>() : null;
            var secondaryTarget = secondaryTargetGo ? secondaryTargetGo.GetComponent<SkillTrainingTarget>() : null;
            var defenseDrill = zone0Hall.GetComponentInChildren<OpeningDefenseDrill>(true);
            var zone0Encounter = zone0Hall.GetComponentInChildren<CombatRoomEncounter>(true);

            TrialRoomEncounterTrigger zone0EncounterTrigger = null;

            if (primaryTarget)
            {
                primaryTarget.defaultPlayer = player;
                primaryTarget.completionFlowNode = zone0PrimaryHitFlow;
                primaryTarget.completeFlowOnDefeatOnly = false;
            }
            if (secondaryTarget)
            {
                secondaryTarget.defaultPlayer = player;
                secondaryTarget.flowCondition = new FlowCondition
                {
                    requiredFlows = new[] { zone0PrimaryHitFlow },
                    unmetRequiredReason = "请先命中主训练靶"
                };
                secondaryTarget.completionFlowNode = zone0SecondaryHitFlow;
                secondaryTarget.completeFlowOnDefeatOnly = false;
            }

            if (zone0Encounter)
            {
                zone0Encounter.rpg = player;
                zone0Encounter.enemyManager = enemyMgr;
                zone0Encounter.enemies = Array.Empty<EnemyController>();
                zone0Encounter.clearedFlowNode = zone0TrialClearedFlow;
                if (!zone0Encounter.area)
                {
                    GameObject areaGo = FindChildByName(zone0Hall, "战斗区域 · 仅检测玩家脚下位置");
                    if (areaGo) zone0Encounter.area = areaGo.GetComponent<BoxCollider>();
                }
                Transform spawnPt = FindChildByName(zone0Hall, "出生点 · 残机偶")?.transform;
                if (spawnPt && (zone0Encounter.spawnPoints == null || zone0Encounter.spawnPoints.Length == 0 ||
                                !zone0Encounter.spawnPoints[0].point))
                {
                    zone0Encounter.spawnPoints = new[]
                    {
                        new CombatRoomEncounter.SpawnPoint { enemyId = "canjiou", point = spawnPt, isSummoned = false }
                    };
                }
                zone0Encounter.enabled = false;

                if (zone0Encounter.area)
                {
                    zone0Encounter.area.isTrigger = true;
                    var triggerRb = GetOrAdd<Rigidbody>(zone0Encounter.area.gameObject);
                    triggerRb.isKinematic = true;
                    triggerRb.useGravity = false;

                    zone0EncounterTrigger = GetOrAdd<TrialRoomEncounterTrigger>(zone0Encounter.area.gameObject);
                    zone0EncounterTrigger.defaultPlayer = player;
                    zone0EncounterTrigger.encounter = zone0Encounter;
                    zone0EncounterTrigger.triggerCollider = zone0Encounter.area;
                    zone0EncounterTrigger.registerWithHandPickup = false;
                    zone0EncounterTrigger.closeEncounterOnExit = true;
                    zone0EncounterTrigger.suppressBlockedFeedbackAfterTrigger = true;
                    zone0EncounterTrigger.flowCondition = new FlowCondition
                    {
                        requiredFlows = new[] { zone0SecondaryHitFlow },
                        unmetRequiredReason = "请先命中第二面侧靶"
                    };
                    zone0EncounterTrigger.completionFlowNode = zone0TrialEnteredFlow;
                }
            }

            ConfigureThreeJinObjectiveFlowStages(player, flow, zone0PrimaryHitFlow, zone0SecondaryHitFlow, zone0TrialClearedFlow, discSolvedFlow);

            var targetList = new List<SkillTrainingTarget>();
            if (primaryTarget) targetList.Add(primaryTarget);
            if (secondaryTarget) targetList.Add(secondaryTarget);
            if (targetList.Count > 0)
            {
                var targetGroup = GetOrAdd<TrainingTargetGroup>(zone0Hall);
                targetGroup.targets = targetList.ToArray();
                targetGroup.resetAfterSeconds = 2f;
                if (flow != null && flow.stages != null && flow.stages.Length > 0)
                {
                    targetGroup.stageHealth = flow.stages
                        .Where(s => s != null && s.stage)
                        .Select(s => new TrainingTargetGroup.StageHealth { stage = s.stage, health = 100f })
                        .ToArray();
                }
            }

            var trial = GetOrAdd<ThreeJinZone0TrialController>(player.gameObject);
            trial.rpg = player;
            trial.scheduler = scheduler;
            trial.scriptAsset = script;
            trial.stopZoneArea = stopZoneArea;
            trial.primaryTarget = primaryTarget;
            trial.secondaryTarget = secondaryTarget;
            trial.defenseDrill = defenseDrill;
            trial.room2Encounter = zone0Encounter;
            trial.room2EncounterTrigger = zone0EncounterTrigger;
            trial.innerGate = innerGate;
            trial.outerGate = outerGate;
            trial.exitSectionId = "ZONE0_EXIT_ONLY";
            trial.zone0ExitZ = 34.0f;

            if (zone0EncounterTrigger)
                zone0EncounterTrigger.trialController = trial;

            InstallGateLatch(innerGate, isOuter: false, player, trial);
            InstallGateLatch(outerGate, isOuter: true, player, trial);

            return trial;
        }

        static void ConfigureThreeJinObjectiveFlowStages(
            LinearRpgController player,
            ObjectiveChapterFlow flow,
            FlowNodeSO primaryHitFlow,
            FlowNodeSO secondaryHitFlow,
            FlowNodeSO trialClearedFlow,
            FlowNodeSO discSolvedFlow)
        {
            if (!player || !flow) return;

            var stageSpecs = new (string assetName, FlowNodeSO flowNode)[]
            {
                ("ROOM_FIRE",     primaryHitFlow),
                ("ROOM_FIRE2",    secondaryHitFlow),
                ("ROOM_FIGHT",    trialClearedFlow),
                ("PUZZLE_SOLVED", discSolvedFlow),
                ("OUTLOOK",       LoadFlow("Flow_ThreeJin_VistaOverview")),
            };

            string[] sharedTrials = (flow.stages != null && flow.stages.Length > 0 && flow.stages[0].trialSkills != null && flow.stages[0].trialSkills.Length > 0)
                ? flow.stages[0].trialSkills
                : new[] { "fireball", "buff.zi", "thunder.sword", "breath.burst", "breath.stream" };
            var sharedTrialDefs = (flow.stages != null && flow.stages.Length > 0 && flow.stages[0].trialSkillDefinitions != null)
                ? flow.stages[0].trialSkillDefinitions
                : Array.Empty<SkillDefinition>();

            NavigationNode spawnNode = flow.finalCheckpoint
                ? flow.finalCheckpoint
                : (player.StageCount > 0 ? player.CheckpointAt(0) : null);

            Transform oldObjRoot = player.transform.Find("ChapterFlowObjectives");
            if (oldObjRoot) Object.DestroyImmediate(oldObjRoot.gameObject);
            var objRoot = new GameObject("ChapterFlowObjectives");
            objRoot.transform.SetParent(player.transform, false);

            var stageDefs = new List<RpgStageDefinition>();
            var checkpoints = new List<NavigationNode>();
            var flowStages = new List<ChapterObjectiveStage>();

            foreach (var (assetName, node) in stageSpecs)
            {
                var stageDef = AssetDatabase.LoadAssetAtPath<RpgStageDefinition>($"Assets/ScriptableObjects/关卡阶段配置/首章/{assetName}.asset");
                if (!stageDef || !node) continue;

                var objGo = new GameObject($"Objective_{assetName}");
                objGo.transform.SetParent(objRoot.transform, false);
                var obj = objGo.AddComponent<CompletedFlowChapterObjective>();
                obj.condition = new FlowCondition
                {
                    requiredFlows = new[] { node },
                    unmetRequiredReason = $"请先完成阶段目标：{stageDef.displayName}"
                };

                stageDefs.Add(stageDef);
                checkpoints.Add(spawnNode);
                flowStages.Add(new ChapterObjectiveStage
                {
                    stage = stageDef,
                    objectives = new ChapterObjective[] { obj },
                    trialSkillDefinitions = sharedTrialDefs,
                    trialSkills = sharedTrials
                });
            }

            if (flowStages.Count == 0) return;

            flow.stages = flowStages.ToArray();
            player.ConfigureRoute(stageDefs.ToArray(), checkpoints.ToArray());
        }

        static void InstallGateLatch(GameObject gate, bool isOuter, LinearRpgController player, ThreeJinZone0TrialController trial)
        {
            if (!gate) return;

            Transform old = gate.transform.Find("门闸拉环");
            if (old) Object.DestroyImmediate(old.gameObject);

            Physics.SyncTransforms();
            Bounds gateBounds = ComputeGateBounds(gate);

            var latchGo = new GameObject("门闸拉环");
            latchGo.transform.SetParent(gate.transform, false);
            latchGo.transform.position = new Vector3(
                gateBounds.center.x,
                gateBounds.min.y + 1.25f,
                gateBounds.min.z - 0.14f);

            var latch = latchGo.AddComponent<ThreeJinZone0GateLatch>();
            latch.defaultPlayer = player;
            latch.gateRoot = gate;
            latch.isOuterGate = isOuter;
            latch.trialController = trial;
            latch.interactionAnchor = latchGo.transform;
            latch.nearReach = 0.42f;
            latch.registerWithHandPickup = true;
            latch.audioProfile = AssetDatabase.LoadAssetAtPath<InteractableAudioProfile>(
                "Assets/ScriptableObjects/交互音频配置/默认木器交互音.asset");
        }

        static Bounds ComputeGateBounds(GameObject gate)
        {
            bool hasBounds = false;
            Bounds total = default;
            foreach (var col in gate.GetComponentsInChildren<Collider>(true))
            {
                if (!col || !col.enabled) continue;
                if (!hasBounds) { total = col.bounds; hasBounds = true; }
                else total.Encapsulate(col.bounds);
            }
            if (!hasBounds)
            {
                foreach (var mr in gate.GetComponentsInChildren<Renderer>(true))
                {
                    if (!mr || !mr.enabled) continue;
                    if (!hasBounds) { total = mr.bounds; hasBounds = true; }
                    else total.Encapsulate(mr.bounds);
                }
            }
            if (!hasBounds)
                total = new Bounds(gate.transform.position + Vector3.up * 1.5f, new Vector3(4f, 3f, 0.3f));
            return total;
        }

        static GameObject FindChildByName(GameObject root, string name)
        {
            if (!root) return null;
            foreach (var tf in root.GetComponentsInChildren<Transform>(true))
            {
                if (tf && tf.name == name)
                    return tf.gameObject;
            }
            return null;
        }

        static List<T> FindAllInScene<T>(Scene scene) where T : Component
        {
            var results = new List<T>();
            foreach (var r in scene.GetRootGameObjects())
            {
                if (!r) continue;
                results.AddRange(r.GetComponentsInChildren<T>(true));
            }
            return results;
        }

        public static void InstallForStationArena(Scene scene, InstalledPlayerRig installed)
        {
            if (!scene.IsValid() || !scene.isLoaded || installed == null || !installed.Player)
                return;

            NarrationScriptSO script = CreateOrRefreshScriptAsset();
            SetupSchedulerAndRouter(scene, installed.Player, script, out NarrationScheduler scheduler, out ChapterNarrationRouter router);

            AddFlowRule(router, LoadFlow("Flow_ThreeJin_ScaleCalibrated"), "J1_PLUMB_SCALE_DONE", NarrationPriority.Side, NarrationConflictPolicy.Queue);
            AddFlowRule(router, LoadFlow("Flow_ThreeJin_VistaOverview"),   "J3_OPTICAL_VISTA_DONE", NarrationPriority.Side, NarrationConflictPolicy.Queue);
            BindNamedObjectRule(scene, router, "RewardChest_EastA_Rations", WorldTriggerVerbs.Opened,
                LoadFlow("Flow_ThreeJin_EastARations"), "J1_EAST_A_DONE", NarrationPriority.Side, NarrationConflictPolicy.Queue);
            BindNamedObjectRule(scene, router, "SupplyRack_EastB_SongmoInk", WorldTriggerVerbs.Opened,
                LoadFlow("Flow_ThreeJin_EastBPineInk"), "J2_EAST_B_DONE", NarrationPriority.Side, NarrationConflictPolicy.Queue);
            FlowNodeSO discSolvedFlow = EnsureFlowNode("Flow_ThreeJin_DiscPuzzleSolved", "threejin.puzzle.disc_solved");
            AddFlowRule(router, discSolvedFlow, "PUZZLE_SOLVED", NarrationPriority.Main, NarrationConflictPolicy.Queue);

            BindNamedObjectRule(scene, router, "SearchContainer_West_DrawerChest", WorldTriggerVerbs.Opened,
                null, "J2_WORKSHOPS_CHEST", NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy, playOnce: true);

            router.RebuildIndex();

            Transform triggerRoot = RecreateTriggerGroupRoot(scene, "04 · 新交互验场旁白触发区");
            var stationSpecs = new (string name, Vector3 pos, Vector3 size, string section, NarrationPriority prio, NarrationConflictPolicy pol)[]
            {
                ("Trigger_Arena_Start",       new Vector3( 0.0f, 1.5f,  0.0f), new Vector3(3.0f, 4f, 3.0f), "J1_ARRIVE",             NarrationPriority.Main, NarrationConflictPolicy.Preempt),
                ("Trigger_Arena_PlumbScale",  new Vector3(-2.5f, 1.5f,  3.2f), new Vector3(2.8f, 4f, 2.8f), "J1_PLUMB_SCALE_INTRO",  NarrationPriority.Side, NarrationConflictPolicy.Queue),
                ("Trigger_Arena_Vista",       new Vector3( 2.5f, 1.5f,  3.2f), new Vector3(2.8f, 4f, 2.8f), "J3_OPTICAL_VISTA_INTRO", NarrationPriority.Side, NarrationConflictPolicy.Queue),
                ("Trigger_Arena_Library",     new Vector3(-4.2f, 1.5f, -0.8f), new Vector3(2.8f, 4f, 2.8f), "J1_LIBRARY",            NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy),
            };
            foreach (var sp in stationSpecs)
            {
                var go = new GameObject(sp.name);
                go.transform.SetParent(triggerRoot, false);
                go.transform.position = sp.pos;
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = sp.size;
                var trig = go.AddComponent<OptionalNarrationTrigger>();
                trig.rpg = installed.Player;
                trig.scheduler = scheduler;
                trig.triggerArea = box;
                trig.scriptAsset = script;
                trig.sectionId = sp.section;
                trig.priority = sp.prio;
                trig.conflictPolicy = sp.pol;
                trig.playOnce = true;
            }

            EditorSceneManager.MarkSceneDirty(scene);
        }

        static void SetupSchedulerAndRouter(
            Scene scene,
            LinearRpgController player,
            NarrationScriptSO script,
            out NarrationScheduler scheduler,
            out ChapterNarrationRouter router)
        {
            GameObject playerRoot = player.gameObject;
            scheduler = GetOrAdd<NarrationScheduler>(playerRoot);
            scheduler.rpg = player;
            scheduler.maxQueueSize = 4;
            scheduler.progressionOrder = new List<NarrationProgressionOrderEntry>();
            scheduler.ResetProgressionWatermark();

            Transform oldCtrlTf = playerRoot.transform.Find("旁白播放器");
            if (oldCtrlTf) Object.DestroyImmediate(oldCtrlTf.gameObject);

            var ctrlGo = new GameObject("旁白播放器");
            ctrlGo.transform.SetParent(playerRoot.transform, false);
            var controller = ctrlGo.AddComponent<NarrationController>();
            var voiceSrc = controller.VoiceSource;
            if (voiceSrc)
            {
                voiceSrc.playOnAwake = false;
                voiceSrc.spatialBlend = 0f;
                voiceSrc.volume = 1f;
            }
            scheduler.controller = controller;
            scheduler.subtitleLabel = EnsureSubtitleHud(scene, player);

            router = GetOrAdd<ChapterNarrationRouter>(playerRoot);
            router.rpg = player;
            router.scheduler = scheduler;
            router.defaultScript = script;
            router.rules = new List<NarrationTriggerRule>();
        }

        static void ConfigureThreeJinProgressionOrder(NarrationScheduler scheduler)
        {
            if (!scheduler) return;
            scheduler.progressionOrder = new List<NarrationProgressionOrderEntry>
            {
                // Zone 0 严格递增顺位（0..9）
                new NarrationProgressionOrderEntry { requestOrSectionId = "ROOM_WAKE",              tier = 0,  advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ZONE0_WAKE_MOVE",        tier = 0,  advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ROOM_WRIST",             tier = 1,  advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ROOM_MOVE",              tier = 2,  advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_MOVE",              tier = 2,  advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ROOM_FIRE",              tier = 3,  advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_FIRE",              tier = 3,  advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ROOM_FIRE2",             tier = 4,  advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ROOM_REST",              tier = 5,  advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ROOM_SHIELD",            tier = 6,  advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ROOM_DODGE",             tier = 7,  advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_DODGE",             tier = 7,  advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ROOM_FIGHT",             tier = 8,  advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_FIGHT",             tier = 8,  advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ROOM_EXIT",              tier = 9,  advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "ZONE0_EXIT_ONLY",        tier = 9,  advancesWatermark = true  },

                // 一进外庭（10）-> 二进仪门（20）
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_ARRIVE",              tier = 10, advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_PLUMB_SCALE_INTRO",   tier = 10, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_PLUMB_SCALE_DONE",    tier = 10, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_LIBRARY",             tier = 10, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_LIBRARY_INTRO",       tier = 10, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_LIBRARY_OPENED",      tier = 10, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_EAST_A_INTRO",        tier = 10, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_EAST_A_COMBAT",       tier = 10, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_EAST_A_DONE",         tier = 10, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_BROKEN_ROAD",         tier = 10, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_PLUMB_SCALE",       tier = 10, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J1_GATE",                tier = 20, advancesWatermark = true  },

                // 二进校规中庭（30 -> 31 -> 32；工坊/水车/东台B 在进入三进前均可自由触发）
                new NarrationProgressionOrderEntry { requestOrSectionId = "J2_COURTYARD",           tier = 30, advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "PUZZLE_INTRO",           tier = 31, advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_PUZZLE1",           tier = 31, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_PUZZLE2",           tier = 31, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_PUZZLE3",           tier = 31, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "PUZZLE_SOLVED_WITH_LEAF", tier = 32, advancesWatermark = true },
                new NarrationProgressionOrderEntry { requestOrSectionId = "PUZZLE_SOLVED",          tier = 32, advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "LEAF_PICKUP",            tier = 32, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "LEAF_SEAT",              tier = 32, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_LEAF",              tier = 32, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J2_WORKSHOPS_INTRO",     tier = 32, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J2_WORKSHOPS_CHEST",     tier = 32, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J2_HYDRO_GEAR",          tier = 32, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J2_EAST_B_INTRO",        tier = 32, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J2_EAST_B_COMBAT",       tier = 32, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J2_EAST_B_DONE",         tier = 32, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_PINE_INK",          tier = 32, advancesWatermark = false },

                // 三进天仪高台（40）-> 崖端终章（50）
                new NarrationProgressionOrderEntry { requestOrSectionId = "WATER_PATH",             tier = 40, advancesWatermark = true  },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J3_TIANYI_MAIN",         tier = 40, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J3_TIANYI_WEST",         tier = 40, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J3_OPTICAL_VISTA_INTRO", tier = 40, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "J3_OPTICAL_VISTA_DONE",  tier = 40, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "HINT_VISTA",             tier = 40, advancesWatermark = false },
                new NarrationProgressionOrderEntry { requestOrSectionId = "CHAPTER_END",            tier = 50, advancesWatermark = true  },
            };
        }

        static Text EnsureSubtitleHud(Scene scene, LinearRpgController player)
        {
            foreach (var r in scene.GetRootGameObjects())
            {
                if (!r) continue;
                foreach (var tf in r.GetComponentsInChildren<Transform>(true))
                {
                    if (tf && tf.name == "三进字幕板")
                        Object.DestroyImmediate(tf.gameObject);
                }
            }

            Transform head = player.locomotion && player.locomotion.head ? player.locomotion.head : player.transform;
            var canvasGo = new GameObject("三进字幕板", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(head, false);
            canvasGo.transform.localPosition = new Vector3(0f, -0.34f, 1.15f);
            canvasGo.transform.localRotation = Quaternion.identity;
            canvasGo.transform.localScale = Vector3.one * 0.0012f;

            var rect = canvasGo.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(800f, 84f);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 50;

            var textGo = new GameObject("字幕正文", typeof(RectTransform), typeof(Text), typeof(Outline), typeof(Shadow));
            textGo.transform.SetParent(canvasGo.transform, false);
            var txtRect = textGo.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = new Vector2(14f, 6f);
            txtRect.offsetMax = new Vector2(-14f, -6f);

            var txt = textGo.GetComponent<Text>();
            Font font = AssetDatabase.LoadAssetAtPath<Font>(ChineseFontPath);
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.font = font;
            txt.fontSize = 30;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(1f, 0.96f, 0.86f, 1f);
            txt.supportRichText = false;
            txt.raycastTarget = false;
            txt.text = string.Empty;

            var outline = textGo.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.90f);
            outline.effectDistance = new Vector2(1.6f, -1.6f);

            var shadow = textGo.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
            shadow.effectDistance = new Vector2(2f, -2f);

            return txt;
        }

        static Transform RecreateTriggerGroupRoot(Scene scene, string rootName)
        {
            GameObject existing = FindObjectByName(scene, rootName);
            if (existing) Object.DestroyImmediate(existing);
            var go = new GameObject(rootName);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go.transform;
        }

        static void AddFlowRule(
            ChapterNarrationRouter router,
            FlowNodeSO flow,
            string sectionId,
            NarrationPriority priority,
            NarrationConflictPolicy policy,
            string[] supersedesSections = null)
        {
            if (!router || !flow) return;
            router.rules.Add(new NarrationTriggerRule
            {
                triggerFlow = flow,
                playOnce = true,
                sectionId = sectionId,
                overridePriority = true,
                priority = priority,
                overrideConflictPolicy = true,
                conflictPolicy = policy,
                supersedesSectionIds = supersedesSections
            });
        }

        static void BindNamedObjectRule(
            Scene scene,
            ChapterNarrationRouter router,
            string objectName,
            string verb,
            FlowNodeSO playedFlow,
            string sectionId,
            NarrationPriority priority,
            NarrationConflictPolicy policy,
            bool playOnce = true,
            string[] supersedesSections = null)
        {
            GameObject target = FindObjectByName(scene, objectName);
            if (!target || !router) return;

            LootContainerInteractable container = target.GetComponentInChildren<LootContainerInteractable>(true);
            Object triggerSource = container ? (Object)container : target;

            router.rules.Add(new NarrationTriggerRule
            {
                triggerSource = triggerSource,
                verbFilter = verb,
                playOnce = playOnce,
                playedFlowNode = playedFlow,
                sectionId = sectionId,
                overridePriority = true,
                priority = priority,
                overrideConflictPolicy = true,
                conflictPolicy = policy,
                supersedesSectionIds = supersedesSections
            });
        }

        static GameObject FindObjectByName(Scene scene, string name)
        {
            foreach (var r in scene.GetRootGameObjects())
            {
                if (!r) continue;
                foreach (var tf in r.GetComponentsInChildren<Transform>(true))
                {
                    if (tf && tf.name == name)
                        return tf.gameObject;
                }
            }
            return null;
        }

        static FlowNodeSO LoadFlow(string assetName) =>
            AssetDatabase.LoadAssetAtPath<FlowNodeSO>($"Assets/ScriptableObjects/流程节点配置/{assetName}.asset");

        static FlowNodeSO EnsureFlowNode(string assetName, string flowId)
        {
            string path = $"Assets/ScriptableObjects/流程节点配置/{assetName}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<FlowNodeSO>(path);
            if (existing) return existing;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var created = ScriptableObject.CreateInstance<FlowNodeSO>();
            created.flowId = flowId;
            AssetDatabase.CreateAsset(created, path);
            EditorUtility.SetDirty(created);
            AssetDatabase.SaveAssets();
            return created;
        }

        static T GetOrAdd<T>(GameObject go) where T : Component =>
            go.TryGetComponent<T>(out var c) && c ? c : go.AddComponent<T>();

        static void AddSplitSection(
            NarrationScriptSO script,
            Dictionary<string, CsvMasterRow> byLineId,
            string sectionId,
            NarrationPriority priority,
            NarrationConflictPolicy policy,
            params string[] lineIds)
        {
            var lines = new List<NarrationLineData>();
            foreach (string id in lineIds)
            {
                if (byLineId.TryGetValue(id, out var row))
                    lines.Add(ToLineData(row));
            }
            if (lines.Count == 0) return;

            script.sections.Add(new NarrationSectionData
            {
                sectionId = sectionId,
                defaultPriority = priority,
                defaultConflictPolicy = policy,
                lines = lines
            });
        }

        static NarrationLineData ToLineData(CsvMasterRow r) => new NarrationLineData
        {
            lineId = r.LineId,
            audioFileName = r.AudioFileName,
            speaker = r.Speaker,
            text = r.Text,
            advanceMode = NarrationAdvanceMode.AudioFinished,
            delayAfter = r.DelayAfter
        };

        static NarrationPriority ParsePriority(string raw)
        {
            return (raw ?? string.Empty).Trim() switch
            {
                "Main" => NarrationPriority.Main,
                "Hint" => NarrationPriority.Hint,
                _ => NarrationPriority.Side
            };
        }

        static NarrationConflictPolicy ParseConflict(string raw)
        {
            return (raw ?? string.Empty).Trim() switch
            {
                "Preempt" => NarrationConflictPolicy.Preempt,
                "DropIfBusy" => NarrationConflictPolicy.DropIfBusy,
                _ => NarrationConflictPolicy.Queue
            };
        }

        static List<CsvMasterRow> ParseMasterCsv(string csvText)
        {
            List<List<string>> table = ReadCsvRows(csvText);
            if (table.Count < 2) throw new InvalidDataException("CSV has no data rows.");
            List<string> headers = table[0];
            int Col(string n)
            {
                int i = headers.FindIndex(h => string.Equals((h ?? string.Empty).Trim('\uFEFF', ' '), n, StringComparison.OrdinalIgnoreCase));
                if (i < 0) throw new InvalidDataException($"Missing CSV header column '{n}'");
                return i;
            }

            int iStep = Col("stepId");
            int iLine = Col("lineId");
            int iGroup = Col("controllerGroup");
            int iAudio = Col("audioFileName");
            int iSpeaker = Col("speaker");
            int iText = Col("text");
            int iAdv = Col("advanceMode");
            int iPrio = Col("priority");
            int iConf = Col("conflictPolicy");
            int iDelay = Col("delayAfter");

            var list = new List<CsvMasterRow>(table.Count - 1);
            for (int r = 1; r < table.Count; r++)
            {
                List<string> row = table[r];
                if (row.All(string.IsNullOrWhiteSpace)) continue;
                float delay = 0f;
                string dStr = (row.ElementAtOrDefault(iDelay) ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(dStr))
                    float.TryParse(dStr, NumberStyles.Float, CultureInfo.InvariantCulture, out delay);

                list.Add(new CsvMasterRow
                {
                    StepId = (row.ElementAtOrDefault(iStep) ?? string.Empty).Trim(),
                    LineId = (row.ElementAtOrDefault(iLine) ?? string.Empty).Trim(),
                    ControllerGroup = (row.ElementAtOrDefault(iGroup) ?? string.Empty).Trim(),
                    AudioFileName = (row.ElementAtOrDefault(iAudio) ?? string.Empty).Trim(),
                    Speaker = (row.ElementAtOrDefault(iSpeaker) ?? string.Empty).Trim(),
                    Text = (row.ElementAtOrDefault(iText) ?? string.Empty).Trim(),
                    AdvanceModeRaw = (row.ElementAtOrDefault(iAdv) ?? string.Empty).Trim(),
                    PriorityRaw = (row.ElementAtOrDefault(iPrio) ?? string.Empty).Trim(),
                    ConflictRaw = (row.ElementAtOrDefault(iConf) ?? string.Empty).Trim(),
                    DelayAfter = Mathf.Max(0f, delay)
                });
            }
            return list;
        }

        static List<List<string>> ReadCsvRows(string text)
        {
            if (text.Length > 0 && text[0] == '\uFEFF')
                text = text.Substring(1);

            var all = new List<List<string>>();
            var row = new List<string>();
            int pos = 0;
            while (pos < text.Length)
            {
                Match m = CsvTokenRegex.Match(text, pos);
                if (!m.Success) throw new InvalidDataException($"Invalid CSV near char {pos + 1}");
                row.Add(m.Groups[1].Success ? m.Groups[1].Value.Replace("\"\"", "\"") : m.Groups[2].Value);
                pos += m.Length;
                string delim = m.Groups[3].Value;
                if (delim == ",") continue;
                all.Add(row);
                if (pos >= text.Length) break;
                row = new List<string>();
            }
            return all;
        }
    }
}
#endif
