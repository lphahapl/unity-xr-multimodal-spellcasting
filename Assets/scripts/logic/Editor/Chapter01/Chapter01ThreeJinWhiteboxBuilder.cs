#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.AI.Navigation;
using NarutoVR.Audio;
using NarutoVR.Interaction;
using NarutoVR.LoreBook;
using NarutoVR.SceneArt;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Rpg;
using NeuGameMRTools.Runtime.Components;

namespace NarutoVR.Editor
{
    /// <summary>
    /// 第一章 · 方案Y（完整室外三进官署制）白盒搭建与多视角离线出图工具。
    /// 只新建独立白盒场景 Assets/Scene/Chapter01_ThreeJinWhitebox.unity，不改动既有正式场景。
    /// </summary>
    public static class Chapter01ThreeJinWhiteboxBuilder
    {
        public const string TargetScenePath = "Assets/Scene/Chapter01_ThreeJinWhitebox.unity";
        public const string CourtyardScenePath = "Assets/Scene/Chapter01_Courtyard.unity";
        public const string Chapter02ScenePath = "Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity";
        public const string SceneLoadingOverlayPrefabPath = "Assets/Prefabs/SceneLoadingOverlay.prefab";
        public const string OutputDir = "docs/visuals/20261202_ch01_threejin_whitebox";
        public const string ProbeLogPath = OutputDir + "/asset_bounds_probe.txt";
        public const string MetricsLogPath = OutputDir + "/whitebox_metrics.txt";

        // 现有资产路径（来自 Chapter01_Courtyard.unity 与 Opening 资产目录）
        const string SkyboxPath = "Assets/Art/Models/外景/庭院天穹氛围/山云天穹.mat";
        const string HallRoofSetPath = "Assets/Art/Prefabs/建筑/庭院建筑/庭院正殿屋顶组.prefab";
        const string MainRoofPath = "Assets/Art/Prefabs/建筑/庭院建筑/庭院主屋顶/庭院主屋顶.prefab";
        const string LowWingPath = "Assets/Art/Prefabs/建筑/庭院建筑/庭院低厢/庭院低厢.prefab";
        const string GatehousePath = "Assets/Art/Prefabs/建筑/庭院建筑/庭院仪门/庭院仪门.prefab";
        internal const string TianyiPavilionPath = "Assets/Art/Prefabs/建筑/天仪阁套件/天仪阁.prefab";
        internal const string TianyiDaisPath = "Assets/Art/Prefabs/建筑/天仪台基/天仪台基.prefab";
        const string TianyiInstrumentPath = "Assets/Art/Prefabs/机关/星壳天仪/天仪总成.prefab";
        internal const string BrokenArmillaryPath = "Assets/Art/Models/机关/残破浑仪/残破浑仪.fbx";
        internal const string BrokenArmillaryAnimatedFbxPath = "Assets/Art/Models/机关/残破浑仪/残破浑仪_可转.fbx";

        const string WallStraightPath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙一_院墙/院墙直段.prefab";
        const string WallCornerPath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙一_院墙/院墙转角.prefab";
        const string WallEndPath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙一_院墙/院墙端头.prefab";
        const string GalleryStraightPath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙二_游廊/游廊直段.prefab";
        const string GalleryCornerPath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙二_游廊/游廊转角.prefab";
        const string PlatformEdgePath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙三_台基台阶/台基边缘.prefab";
        const string PlatformCornerPath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙三_台基台阶/台基转角.prefab";
        const string StairFlightPath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙三_台基台阶/石阶直段.prefab";
        const string CliffGateCrownPath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙四_崖门冠饰/崖门冠饰.prefab";
        const string CanalLanternPath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙五_水渠石灯/水渠石灯.prefab";
        const string CanalSectionPath = "Assets/Art/Models/建筑/通用石构模块/水渠直段.fbx";
        const string CliffPanelPath = "Assets/Art/Models/建筑/通用石构模块/崖壁护板.fbx";
        const string StoneRailPath = "Assets/Art/Models/建筑/通用石构模块/石栏杆.fbx";
        const string CliffRailPath = "Assets/Art/Prefabs/外景/庭院布局/崖径石栏.prefab";

        const string A1BedPath = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_仪座.prefab";
        const string A1OuterPath = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_外环.prefab";
        const string A1InnerPath = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_内环.prefab";
        const string A1PlinthPath = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_台基.prefab";
        const string A1BoxPath = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_铜叶匣.prefab";
        const string A1LidPath = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_匣盖.prefab";
        const string A1StelePath = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_刻碑.prefab";
        const string A1BenchPath = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_石案.prefab";
        const string FangyuanCopperLeafPath = "Assets/Art/Prefabs/道具/准望匣/五度铜叶/方圆规印.prefab";
        const string CanalStationPath = "Assets/Art/Prefabs/道具/庭院量水站/明渠量水测站.prefab";

        const string MountainPolishPath = "Assets/Art/Prefabs/外景/山体精修/山体精修组.prefab";
        const string ValleyLandscapePath = "Assets/Art/Prefabs/外景/山体精修/山谷大地形.prefab";
        const string SaddlePeaksPath = "Assets/Art/Prefabs/外景/庭院地形/马鞍双峰.prefab";
        internal const string GraniteSpirePath = "Assets/Art/Prefabs/外景/庭院地形/花岗岩尖峰.prefab";
        const string ValleyCloudPath = "Assets/Art/Prefabs/建筑/庭院补全构件/丙一_山谷云带/山谷云带团.prefab";
        const string PinePath = "Assets/Art/Models/外景/北山松/北山松.fbx";
        const string RockPath = "Assets/Art/Models/外景/层岩/层岩.fbx";
        const string DenseMeadowPath = "Assets/Art/Prefabs/外景/草地/示例/茂密草甸.prefab";
        const string ShortVergePath = "Assets/Art/Prefabs/外景/草地/示例/低矮草缘.prefab";
        const string FlowerBankPath = "Assets/Art/Prefabs/外景/草地/示例/花畔草坡.prefab";

        // Blender 白盒资产 (GB01-GB15 + GB02b + GB07b)
        const string GbDir = "Assets/Art/Models/建筑/三进二期白盒/";
        const string Gb01RetainingWallPath = GbDir + "白盒01_后山挡土墙.fbx";
        const string Gb02bRockCulvertPath = GbDir + "白盒02乙_岩涵水闸.fbx";
        const string Gb03TerraceStairsPath = GbDir + "白盒03_阶梯台地石阶.fbx";
        const string Gb04WorkshopHoistPath = GbDir + "白盒04_工坊吊机偶架.fbx";
        const string Gb05CliffGatehousePath = GbDir + "白盒05_崖壁关门楼.fbx";
        const string Gb06CliffSpillwayPath = GbDir + "白盒06_崖壁溢洪槽.fbx";
        const string Gb07AqueductTroughPath = GbDir + "白盒07_高架飞渠水槽.fbx";
        const string Gb07bAqueductPortalPath = GbDir + "白盒07乙_飞渠跨门洞.fbx";
        internal const string Gb08HydroDriveShaftPath = GbDir + "白盒08_水力青铜传动轴.fbx";
        const string Gb09BrokenSupplyRoadPath = GbDir + "白盒09_残断补给道.fbx";
        const string Gb10CopperCornerstonePath = GbDir + "白盒10_界碑铜角石.fbx";
        const string Gb11TianyiDaisPath = GbDir + "白盒11_天仪双层台基.fbx";
        const string Gb12LecternLoreBookPath = GbDir + "白盒12_讲台典籍架.fbx";
        const string Gb13PlumbScalePlinthPath = GbDir + "白盒13_悬锤衡器台座.fbx";
        const string Gb14FlatStoneBridgePath = GbDir + "白盒14_平石渡水桥.fbx";
        const string Gb15BronzeSightingScopePath = GbDir + "白盒15_青铜瞄准望筒柱.fbx";
        const string Gb16SunkenCanalPath = GbDir + "白盒16_下沉明渠模块.fbx";
        const string Gb17SideDropBasinPath = GbDir + "白盒17_侧落铜嘴水盆.fbx";
        const string Gb18CascadeWeirPath = GbDir + "白盒18_三级跌水堰.fbx";
        const string WaterMeshDir = GbDir + "水体网格/";

        // Blender Phase B 减面 Hero FBX 与贴图目录
        const string HeroDir = "Assets/Art/Models/建筑/三进二期精模/";
        const string HeroTexturesDir = HeroDir + "Textures/";
        const string HeroMaterialsDir = HeroDir + "Materials/";
        internal const string HeroWaterwheelPath = HeroDir + "精模_青铜水车.fbx";
        const string HeroTimberCartPath = HeroDir + "精模_运木独轮车.fbx";
        const string HeroHydroGearPath = HeroDir + "Hero_BronzeHydroGear.fbx";
        internal const string HeroPlumbScalePath = HeroDir + "精模_悬锤衡器台座.fbx";
        internal const string HeroSightingScopePath = HeroDir + "精模_青铜窥管望筒.fbx";
        const string HeroLecternStandPath = HeroDir + "精模_典籍讲案.fbx";
        const string HeroBookCoverSpinePath = HeroDir + "精模_典籍封皮书脊.fbx";
        internal const string HeroRationsChestPath = HeroDir + "精模_干粮补给宝箱.fbx";
        const string LoreBookModulePrefabPath = "Assets/Prefabs/LoreBook/LoreBookModule.prefab";

        // 独立可翻页《考工图录》书页与宣纸材质资源
        const string BookPagesDir = HeroDir + "书页/";
        const string BookPageLeafPath = BookPagesDir + "单页书叶.fbx";
        const string BookPageStackLeftPath = BookPagesDir + "左叠书页块.fbx";
        const string BookPageStackRightPath = BookPagesDir + "右叠书页块.fbx";
        const string BookPageTexDir = BookPagesDir + "Textures/";
        const string PaperShaderPath = "Assets/Shaders/KaogongPaper.shader";

        // 材质路径
        const string MatCourtyardStonePath = "Assets/Materials/Chapter01/CourtyardStone.mat";
        const string MatPavingPath = "Assets/Materials/Chapter01/WorkshopPaving.mat";
        const string MatWallPath = "Assets/Materials/Chapter01/WorkshopStoneWall.mat";
        const string MatSlatePath = "Assets/Materials/Chapter01/青灰石.mat";
        const string MatCliffDarkPath = "Assets/Materials/Chapter01/石渠暗壁.mat";
        const string MatLimePath = "Assets/Materials/Chapter01/石灰墙.mat";
        const string MatTimberPath = "Assets/Materials/Chapter01/烟熏榆木.mat";
        const string MatMeadowPath = "Assets/Art/Models/外景/庭院布局/草甸表土.mat";
        const string MatWaterPath = "Assets/Art/Models/外景/庭院布局/庭院碧水.mat";
        const string MatReserveMarkPath = "Assets/Materials/Chapter01/WarmSurveyMark.mat";
        const string MatFoundationPath = "Assets/Art/Models/外景/山体精修/基座青石.mat";
        const string MatBronzePath = "Assets/Materials/Chapter01/旧铜.mat";

        const string CanJiOuPath = "Assets/Art/Prefabs/怪物/残机偶/残机偶_自动LOD.prefab";
        const string TenonedBeamPath = "Assets/Art/Models/建筑/榫卯横梁/榫卯横梁.fbx";
        const string PlumbSquarePath = "Assets/Art/Prefabs/道具/量具室道具/悬垂曲尺校准板.prefab";
        const string RuleRackPath = "Assets/Art/Prefabs/道具/量具室道具/刻度直尺架.prefab";
        const string WestVisePath = "Assets/Art/Prefabs/道具/考工坊柜架陈设/西台虎钳与墨斗.prefab";
        const string EastGaugePath = "Assets/Art/Prefabs/道具/考工坊柜架陈设/东壁量具箱.prefab";
        const string AssemblyCasePath = "Assets/Art/Prefabs/道具/考工坊柜架陈设/装配零件箱.prefab";
        const string PartsCabinetPath = "Assets/Art/Prefabs/道具/考工坊柜架陈设/零件立柜.prefab";
        const string AssemblySaddlePath = "Assets/Art/Prefabs/道具/墙面规尺陈设/装配鞍架.prefab";

        static readonly string[] ProbePaths =
        {
            HallRoofSetPath, MainRoofPath, LowWingPath, GatehousePath,
            "Assets/Art/Prefabs/建筑/天仪阁套件/天仪阁组.prefab",
            TianyiPavilionPath, TianyiDaisPath, TianyiInstrumentPath,
            "Assets/Art/Prefabs/机关/星壳天仪/星壳天仪.prefab", BrokenArmillaryPath,
            WallStraightPath, WallCornerPath, WallEndPath,
            GalleryStraightPath, GalleryCornerPath,
            PlatformEdgePath, PlatformCornerPath, StairFlightPath,
            CliffGateCrownPath, CanalLanternPath, CliffRailPath,
            CanalSectionPath, CliffPanelPath, StoneRailPath,
            A1OuterPath, A1InnerPath, A1BedPath, A1PlinthPath, A1BoxPath, A1LidPath, A1StelePath, A1BenchPath,
            "Assets/Art/Prefabs/外景/庭院地形/庭院山台底座.prefab",
            "Assets/Art/Prefabs/外景/庭院地形/仪门山肩.prefab",
            SaddlePeaksPath, GraniteSpirePath, ValleyLandscapePath, MountainPolishPath,
            ValleyCloudPath, PinePath, RockPath, DenseMeadowPath, ShortVergePath, FlowerBankPath, CanalStationPath,
            Gb01RetainingWallPath, Gb02bRockCulvertPath, Gb03TerraceStairsPath, Gb04WorkshopHoistPath,
            Gb05CliffGatehousePath, Gb06CliffSpillwayPath, Gb07AqueductTroughPath, Gb07bAqueductPortalPath,
            Gb08HydroDriveShaftPath, Gb09BrokenSupplyRoadPath, Gb10CopperCornerstonePath, Gb11TianyiDaisPath,
            Gb12LecternLoreBookPath, Gb13PlumbScalePlinthPath, Gb14FlatStoneBridgePath, Gb15BronzeSightingScopePath,
            HeroWaterwheelPath, HeroTimberCartPath, HeroHydroGearPath
        };

        // ------------------------------------------------------------------
        // 主入口：一键生成三进白盒场景 + 渲染 12 张验证图 + 输出度量报告
        // ------------------------------------------------------------------
        [MenuItem("Tools/NarutoVR/第一章/生成三进白盒场景（方案Y · 现有资源组合）")]
        public static void BuildMenu()
        {
            BuildAndCapture();
        }

        public static void BuildAndCapture()
        {
            BuildSceneCore(renderOfflineViews: true);
        }

        [MenuItem("Tools/NarutoVR/第一章/构建三进可游玩场景（含旁白与字幕）")]
        public static Scene BuildPlayableScene()
        {
            return BuildSceneCore(renderOfflineViews: false);
        }

        public static void BuildPlayableBatch() => BuildPlayableScene();

        static Scene BuildSceneCore(bool renderOfflineViews)
        {
            if (renderOfflineViews) Directory.CreateDirectory(OutputDir);
            AssetDatabase.Refresh();
            var sb = new StringBuilder();
            sb.AppendLine("=== Chapter 01 · Plan Y Three-Jin Whitebox Metrics (Playable + Narration + Colliders) ===");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);
            var mats = LoadMaterialPalette();
            Chapter01ThreeJinBeautificationPass.UpgradeChapter01Materials(mats);

            ApplyChapter1Atmosphere(mats);

            // 根节点分组
            var rootEnv = new GameObject("01 · 第一章外景 · 背山面谷围合与远山");
            var rootPlateau = new GameObject("02 · 三进阶梯台基 · 来山断道与崖壁");
            var rootPrelude = new GameObject("03 · 一进靠山核心（序幕主坊 + 迎庭石坪）");
            var rootJin1 = new GameObject("04 · 一进迎庭（空置①垂锤杆秤 + 空置②图籍室 + 空置③近战东台A）");
            var rootJin2 = new GameObject("05 · 二进校规庭（双盘坛 + 空置④三坊探搜 + 空置⑤远程东台B + 界外失稳）");
            var rootWater = new GameObject("06 · 东侧重力真水系（X=+15.8 · 高崖水车+4.45m -> 飞渠下穿 -> 跌水 -> 三进沉渠平桥）");
            var rootJin3 = new GameObject("07 · 三进秦汉高台榭（GB11高台天仪阁 + 空置⑥西松坪 + 空置⑦东观景台C）");
            var rootCliff = new GameObject("08 · 咬合崖壁 · GB05崖端关隘石门 + 空置⑧远景二章衡梁剪影");
            var rootGreen = new GameObject("09 · 庭院山松草甸点景");

            BuildChapter1Exterior(rootEnv.transform, mats);
            BuildThreeJinTerracesAndCliffs(rootPlateau.transform, mats, sb);
            BuildBrokenBackMountainRoad(rootPlateau.transform, mats, sb);
            BuildPreludeHall(rootPrelude.transform, mats, sb);
            BuildFirstJin(rootJin1.transform, mats, sb);
            BuildSecondJin(rootJin2.transform, mats, sb);
            BuildOutOfBoundsDisorderProps(rootJin2.transform, mats);
            BuildUnifiedHydraulicSystem(rootWater.transform, mats, sb);
            BuildThirdJin(rootJin3.transform, mats, sb);
            BuildCliffPortalTerminus(rootCliff.transform, mats, sb);
            BuildCourtyardNatureAndFoliage(rootGreen.transform);
            Chapter01ThreeJinBeautificationPass.Apply(scene, mats, sb);

            EnsureWalkableGreyboxColliders(scene);
            foreach (var r in scene.GetRootGameObjects())
                EnsureInteractableColliders(r);
            BakeCourtyardArenaNavMeshes(scene, sb);

            VerifyAllSceneShaders(scene, sb);

            if (renderOfflineViews)
            {
                var rootCams = new GameObject("10 · 白盒检视机位（离线出图用）");
                // 离线相机多角度渲染输出 (18 views, 1600x900)
                var camSpecs = new (string file, Vector3 pos, Vector3 lookAt, bool ortho, float orthoOrFov)[]
                {
                    ("01_topdown_plan.png",                 new Vector3(0f, 180f, 70f),     new Vector3(0f, 0f, 70f),       true,  88f),
                    ("02_birdseye_34.png",                  new Vector3(-54f, 72f, 10f),    new Vector3(2f, 4f, 78f),       false, 52f),
                    ("03_1st_jin_gate_view.png",            new Vector3(4.2f, 3.0f, 35.8f), new Vector3(-4.5f, 1.4f, 47.0f),    false, 60f),
                    ("04_2nd_jin_courtyard.png",            new Vector3(0f, 3.0f, 64.5f),   new Vector3(0f, 3.8f, 96f),     false, 60f),
                    ("05_3rd_jin_tianyi_canal.png",         new Vector3(-18f, 8f, 99f),     new Vector3(7f, 4f, 118f),      false, 56f),
                    ("06_cliff_portal_vista.png",           new Vector3(0f, 4.2f, 129f),    new Vector3(6f, 3.5f, 175f),    false, 58f),
                    ("07_east_elevation_profile.png",       new Vector3(56f, 20f, 72f),     new Vector3(8f, 4f, 72f),       false, 46f),
                    ("08_closeup_hero_waterwheel.png",      new Vector3(23.2f, 5.8f, 24.5f),new Vector3(15.8f, 4.2f, 18.8f),false, 48f),
                    ("09_closeup_hero_timber_cart.png",     new Vector3(-11.0f, 2.15f, 44.5f),new Vector3(-16.0f, 1.0f, 40.5f), false, 52f),
                    ("10_closeup_workshop_hoist_gear.png",  new Vector3(-11.2f, 2.55f, 81.8f),new Vector3(-11.2f, 2.15f, 87.5f), false, 48f),
                    ("11_2ndjin_aqueduct_east_passage.png", new Vector3(4.0f, 2.5f, 79.0f), new Vector3(24.0f, 2.4f, 79.0f),false, 56f),
                    ("12_3rdjin_canal_flat_bridge_and_vista.png", new Vector3(8.5f, 4.2f, 108.5f), new Vector3(25.0f, 2.4f, 117.0f), false, 56f),
                    ("13_closeup_hero_plumb_plinth.png",     new Vector3(-1.75f, 1.65f, 38.3f), new Vector3(0f, 1.02f, 40.5f),     false, 46f),
                    ("14_closeup_hero_lectern_book.png",     new Vector3(-20.85f, 1.95f, 48.95f), new Vector3(-22.2f, 1.48f, 48.0f), false, 42f),
                    ("15_closeup_transparent_canal_weir.png",new Vector3(11.4f, 4.6f, 104.2f), new Vector3(15.8f, 1.8f, 100.4f), false, 52f),
                    ("16_closeup_2ndjin_puzzle_altar.png",   new Vector3(-3.2f, 3.3f, 73.6f), new Vector3(0f, 1.9f, 79.2f),      false, 50f),
                    ("17_closeup_east_workshop_bench.png",   new Vector3(23.8f, 2.55f, 81.2f), new Vector3(29.8f, 2.05f, 76.8f), false, 56f),
                    ("18_cliff_mountains_grounded.png",      new Vector3(-12f, 14f, 128f),    new Vector3(10f, -2f, 195f),     false, 54f),
                    ("19_zone0_wake_room_interior.png",      new Vector3(2.25f, 2.40f, -2.45f), new Vector3(-0.45f, 1.40f, 4.2f), false, 68f),
                    ("20_zone0_trial_room_interior.png",     new Vector3(2.40f, 2.45f, 18.25f), new Vector3(-0.25f, 1.50f, 29.0f), false, 68f),
                    ("21_zone0_wake_alcove_closeup.png",     new Vector3(-1.2f, 1.55f, 2.8f),   new Vector3(-4.4f, 1.0f, -1.2f),  false, 54f),
                };

                RenderViewpoints(rootCams.transform, camSpecs, sb);
                File.WriteAllText(MetricsLogPath, sb.ToString(), Encoding.UTF8);
            }

            RpgStageDefinition stage = AssetDatabase.LoadAssetAtPath<RpgStageDefinition>("Assets/ScriptableObjects/关卡阶段配置/阶段_pico_new_interactions.asset");
            if (!stage) stage = AssetDatabase.LoadAssetAtPath<RpgStageDefinition>("Assets/ScriptableObjects/关卡阶段配置/首章/OUTLOOK.asset");
            var rig = ChapterPlayerAndBeltInstaller.Install(
                scene,
                new Vector3(-1.5f, 0.02f, -1.70f),
                "ch01-threejin-whitebox.json",
                stage,
                autoLoad: false,
                autoEnableBelt: true);
            ChapterPlayerAndBeltInstaller.BindInteractablesToPlayer(scene, rig);
            ThreeJinNarrationInstaller.InstallForThreeJinScene(scene, rig);
            BindThreeJinCopperLeavesToPlayer(scene, rig);

            EditorSceneManager.SaveScene(scene, TargetScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"[ThreeJinWhitebox] Built {TargetScenePath} (renderOfflineViews={renderOfflineViews}).");
            return scene;
        }

        static void EnsureWalkableGreyboxColliders(Scene scene)
        {
            // GB03 / GB11 / GB14 均改用无卡顿平滑斜坡与平顶 BoxCollider，不再挂载阶梯状 MeshCollider
            string[] prefixes =
            {
                "GB05_FortifiedCliffGatehouse"
            };

            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root) continue;
                foreach (var tf in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!tf) continue;
                    bool matched = false;
                    for (int i = 0; i < prefixes.Length; i++)
                    {
                        if (tf.name.StartsWith(prefixes[i], StringComparison.Ordinal))
                        {
                            matched = true;
                            break;
                        }
                    }
                    if (!matched) continue;

                    foreach (var mf in tf.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (!mf || !mf.sharedMesh) continue;
                        if (mf.gameObject.TryGetComponent<Collider>(out var col) && col) continue;
                        var mc = mf.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        mc.convex = false;
                    }
                }
            }
        }

        internal static void EnsureInteractableColliders(GameObject root)
        {
            if (!root) return;

            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf || !mf.sharedMesh) continue;
                GameObject meshGo = mf.gameObject;
                if (meshGo.GetComponent<Collider>()) continue;
                if (meshGo.GetComponentInParent<PlumbPendulumInteractable>()) continue;

                // 若属于权衡秤底座/立柱/秤杆等非 InteractableBase 结构件，绝不生成覆盖桌面空间的巨型 AABB BoxCollider
                bool hasInteractable = meshGo.GetComponentInParent<InteractableBase>() != null;
                if (!hasInteractable)
                    continue;

                // 容器箱体（Chest_Body）为中空盒，绝不能用整箱实心 BoxCollider 封死内部生成的补给品/道具（否则射线拾取被箱壁挡住）
                if (meshGo.GetComponentInParent<LootContainerInteractable>() != null &&
                    meshGo.name.IndexOf("Body", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var baseBox = meshGo.AddComponent<BoxCollider>();
                    Bounds mb = mf.sharedMesh.bounds;
                    float baseH = Mathf.Max(0.04f, mb.size.y * 0.25f);
                    baseBox.center = new Vector3(mb.center.x, mb.min.y + baseH * 0.5f, mb.center.z);
                    baseBox.size = new Vector3(mb.size.x, baseH, mb.size.z);
                    continue;
                }

                var box = meshGo.AddComponent<BoxCollider>();
                Bounds meshBounds = mf.sharedMesh.bounds;
                Vector3 lossy = meshGo.transform.lossyScale;
                float minWorld = 0.06f;
                float minLocalX = minWorld / Mathf.Max(0.05f, Mathf.Abs(lossy.x));
                float minLocalY = minWorld / Mathf.Max(0.05f, Mathf.Abs(lossy.y));
                float minLocalZ = minWorld / Mathf.Max(0.05f, Mathf.Abs(lossy.z));
                box.center = meshBounds.center;
                box.size = new Vector3(
                    Mathf.Max(meshBounds.size.x, minLocalX),
                    Mathf.Max(meshBounds.size.y, minLocalY),
                    Mathf.Max(meshBounds.size.z, minLocalZ));
            }

            foreach (var scale in root.GetComponentsInChildren<LeverScaleBalanceController>(true))
            {
                if (!scale) continue;
                // 为底座石台补充仅覆盖主石台面高度以下（~1.00 本地高，即世界 Y<=0.82m）的紧凑阻挡碰撞体，保持桌面交互区完全畅通
                if (!scale.transform.Find("PlinthTableBodyCollider") && TryComputeRendererBounds(scale.transform, out Bounds fullB))
                {
                    Vector3 ls = scale.transform.lossyScale;
                    float tableHeight = Mathf.Min(fullB.size.y * 0.62f, Mathf.Abs(ls.y) * 1.00f);
                    var tableColGo = new GameObject("PlinthTableBodyCollider");
                    tableColGo.transform.SetParent(scale.transform, false);
                    tableColGo.transform.position = new Vector3(fullB.center.x, fullB.min.y + tableHeight * 0.5f, fullB.center.z);
                    var tableBox = tableColGo.AddComponent<BoxCollider>();
                    tableBox.size = new Vector3(
                        (fullB.size.x * 0.94f) / Mathf.Max(0.05f, Mathf.Abs(ls.x)),
                        tableHeight / Mathf.Max(0.05f, Mathf.Abs(ls.y)),
                        (fullB.size.z * 0.92f) / Mathf.Max(0.05f, Mathf.Abs(ls.z)));
                }
                if (scale.rightHanger && !scale.rightHanger.GetComponentInChildren<Collider>(true))
                {
                    var hangerBox = scale.rightHanger.gameObject.AddComponent<BoxCollider>();
                    Vector3 hls = scale.rightHanger.lossyScale;
                    hangerBox.size = new Vector3(
                        0.10f / Mathf.Max(0.05f, Mathf.Abs(hls.x)),
                        0.14f / Mathf.Max(0.05f, Mathf.Abs(hls.y)),
                        0.10f / Mathf.Max(0.05f, Mathf.Abs(hls.z)));
                }
            }

            foreach (var plumb in root.GetComponentsInChildren<PlumbPendulumInteractable>(true))
            {
                if (!plumb) continue;
                // 在 Plumb_Cord_And_Bob 本体挂非 Trigger 射线碰撞体，供 HandPickupQuery.OfferSurface 命中
                if (!plumb.TryGetComponent<SphereCollider>(out var rayCol) || !rayCol)
                    rayCol = plumb.gameObject.AddComponent<SphereCollider>();
                rayCol.center = plumb.bobPoint ? plumb.transform.InverseTransformPoint(plumb.bobPoint.position) : new Vector3(0f, -0.36f, 0f);
                float plumbScale = Mathf.Max(0.05f, Mathf.Abs(plumb.transform.lossyScale.y));
                rayCol.radius = 0.085f / plumbScale;
                rayCol.isTrigger = false;

                if (!plumb.bobPoint) continue;
                GameObject bobGo = plumb.bobPoint.gameObject;
                if (!bobGo.TryGetComponent<SphereCollider>(out var sphere) || !sphere)
                    sphere = bobGo.AddComponent<SphereCollider>();
                float bobScale = Mathf.Max(0.05f, Mathf.Abs(plumb.bobPoint.lossyScale.y));
                sphere.radius = 0.11f / bobScale;
                sphere.isTrigger = true; // 保留 ThreeJinNarrationChecks 所需的 isTrigger 悬锤触发球
            }

            // 为所有可拾取/交互子物体补充运动学 Rigidbody，确保 HandPickupQuery.Bind 能挂载 DistanceHandGrabInteractable 支持射线高亮与抓取
            foreach (var ib in root.GetComponentsInChildren<InteractableBase>(true))
            {
                if (!ib || !ib.registerWithHandPickup) continue;
                if (ib is LeverScaleWeightInteractable || ib is LeverScaleHangerInteractable || ib is PlumbPendulumInteractable)
                {
                    if (!ib.TryGetComponent<Rigidbody>(out var rb) || !rb)
                    {
                        rb = ib.gameObject.AddComponent<Rigidbody>();
                        rb.isKinematic = true;
                        rb.useGravity = false;
                    }
                }
            }
        }

        // ==================================================================
        // 1. 大气、天光与第一章雾效（精确复用 Chapter01_Courtyard.unity 参数）
        // ==================================================================
        internal static void ApplyChapter1Atmosphere(Dictionary<string, Material> mats)
        {
            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyboxPath);
            if (sky) RenderSettings.skybox = sky;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.69f, 0.79f, 0.86f, 1f);
            RenderSettings.fogStartDistance = 63f;
            RenderSettings.fogEndDistance = 245f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.76f, 0.83f, 0.91f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.59f, 0.62f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.355f, 0.33f, 1f);
            RenderSettings.ambientIntensity = 0.8f;

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.938f, 0.818f, 1f);
            light.intensity = 1.32f;
            light.shadows = LightShadows.Hard;
            light.shadowStrength = 0.7f;
            lightGo.transform.rotation = new Quaternion(0.31562063f, -0.30689406f, 0.10867689f, 0.89128506f);
        }

        // ==================================================================
        // 2. 第一章原外景群峰（抬高并补齐实山围合，消除低矮剪影与面片穿插）
        // ==================================================================
        static void BuildChapter1Exterior(Transform parent, Dictionary<string, Material> mats)
        {
            // 远山剪影环绕（MountainPolish）：外扩并大幅抬高作为第三层远景轮廓
            var mpAsset = AssetDatabase.LoadAssetAtPath<GameObject>(MountainPolishPath);
            if (mpAsset)
            {
                var mpGo = (GameObject)PrefabUtility.InstantiatePrefab(mpAsset, parent);
                mpGo.name = "MountainPolish · 首章远山第三层轮廓";
                PrefabUtility.UnpackPrefabInstance(mpGo, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);

                foreach (Transform c in mpGo.transform)
                {
                    var p = c.localPosition;
                    if (c.name.Contains("西窗"))      { c.localPosition = p + new Vector3(-72f, -20f, 55f);   c.localScale = Vector3.Scale(c.localScale, new Vector3(1.25f, 2.35f, 1.25f)); }
                    else if (c.name.Contains("东窗")) { c.localPosition = p + new Vector3(72f,  -20f, 55f);   c.localScale = Vector3.Scale(c.localScale, new Vector3(1.25f, 2.35f, 1.25f)); }
                    else if (c.name.Contains("远西")) { c.localPosition = p + new Vector3(-68f, -19f, 60f);   c.localScale = Vector3.Scale(c.localScale, new Vector3(1.25f, 2.25f, 1.25f)); }
                    else if (c.name.Contains("远东")) { c.localPosition = p + new Vector3(68f,  -19f, 60f);   c.localScale = Vector3.Scale(c.localScale, new Vector3(1.25f, 2.25f, 1.25f)); }
                    else if (c.name.Contains("北岭")) { c.localPosition = p + new Vector3(-38f, -21f, 128f);  c.localScale = Vector3.Scale(c.localScale, new Vector3(1.25f, 2.40f, 1.25f)); }
                    else if (c.name.Contains("北东")) { c.localPosition = p + new Vector3(44f,  -21f, 132f);  c.localScale = Vector3.Scale(c.localScale, new Vector3(1.25f, 2.40f, 1.25f)); }
                    else if (c.name.Contains("远北")) { c.localPosition = p + new Vector3(0f,   -20f, 145f);  c.localScale = Vector3.Scale(c.localScale, new Vector3(1.35f, 2.50f, 1.25f)); }
                    else if (c.name.Contains("回望")) { c.localPosition = p + new Vector3(0f,   -20f, -42f);  c.localScale = Vector3.Scale(c.localScale, new Vector3(1.50f, 2.25f, 1.25f)); }
                }
            }

            // 深谷托底（扩大 ValleyLandscape 覆域并下沉至 -28m，确保全峰扎根深谷底盘之上）
            CreateBox(parent, "远谷底托盘_FarValleyFloor", new Vector3(0f, -33f, 70f), new Vector3(900f, 2f, 900f), mats["cliff"]);
            PlacePrefab(ValleyLandscapePath, parent, "ValleyLandscape · 深谷托底", new Vector3(0f, -28f, 65f), Quaternion.identity, new Vector3(3.4f, 1.15f, 3.2f));

            // 用 CourtPlateau / 缩小且不对称的 GateSpur + 层岩围合山肩脚部（避免平直对称方台）
            PlacePrefab("Assets/Art/Prefabs/外景/庭院地形/庭院山台底座.prefab", parent, "主台基山脊托底_南中", new Vector3(0f, -2.0f, 64f), Quaternion.identity, new Vector3(1.48f, 2.15f, 1.45f));
            PlacePrefab("Assets/Art/Prefabs/外景/庭院地形/庭院山台底座.prefab", parent, "主台基山脊托底_北肩", new Vector3(0f, -2.8f, 102f), Quaternion.identity, new Vector3(1.35f, 2.05f, 0.85f));
            PlacePrefab("Assets/Art/Prefabs/外景/庭院地形/仪门山肩.prefab", parent, "西崖山肩_GateSpur_W", new Vector3(-41f, -3.2f, 76f), Quaternion.Euler(0f, 96f, 0f), new Vector3(1.55f, 3.60f, 1.35f));
            PlacePrefab("Assets/Art/Prefabs/外景/庭院地形/仪门山肩.prefab", parent, "东崖山肩_GateSpur_E", new Vector3(41.5f, -3.4f, 88f), Quaternion.Euler(0f, -84f, 0f), new Vector3(1.35f, 3.60f, 1.40f));
            PlacePrefab(RockPath, parent, "西山肩护崖层岩_1", new Vector3(-45f, -2.2f, 71f), Quaternion.Euler(0f, 35f, 0f), Vector3.one * 2.8f);
            PlacePrefab(RockPath, parent, "西山肩护崖层岩_2", new Vector3(-46f, -2.5f, 82f), Quaternion.Euler(0f, -55f, 0f), Vector3.one * 2.5f);
            PlacePrefab(RockPath, parent, "东山肩护崖层岩_1", new Vector3(44.5f, -2.4f, 84f), Quaternion.Euler(0f, -30f, 0f), Vector3.one * 2.6f);
            PlacePrefab(RockPath, parent, "东山肩护崖层岩_2", new Vector3(44.0f, -2.6f, 94f), Quaternion.Euler(0f, 65f, 0f), Vector3.one * 2.4f);

            // 补全背山面谷实山峰群：所有山峰底座扎入 -32..-34m 深谷底盘以下，同时保留 +45..+62m 天际线，彻底消除悬空
            PlacePrefab(SaddlePeaksPath, parent, "正南靠山主峰 · SaddlePeaks_S",   new Vector3(0f,    -32f, -34f), Quaternion.Euler(0f, 178f, 0f), new Vector3(2.50f, 2.65f, 1.90f));
            PlacePrefab(SaddlePeaksPath, parent, "西南靠山岩脊 · SaddlePeaks_SW",  new Vector3(-48f,  -32f, -14f), Quaternion.Euler(0f, 132f, 0f), new Vector3(2.25f, 2.45f, 1.80f));
            PlacePrefab(SaddlePeaksPath, parent, "东南靠山岩脊 · SaddlePeaks_SE",  new Vector3(50f,   -32f, -12f), Quaternion.Euler(0f, -135f, 0f),new Vector3(2.25f, 2.45f, 1.80f));
            PlacePrefab(GraniteSpirePath, parent, "背山高崖壁 · GraniteSpire_S",   new Vector3(-16f,  -32f, -44f), Quaternion.Euler(0f, 90f, 0f),  new Vector3(2.40f, 2.25f, 2.00f));

            // 东西与北峡群峰围合（底座齐平深谷底盘 -33..-34m，云海浮于 -19..-24m 环绕山腰）
            PlacePrefab(SaddlePeaksPath, parent, "北峡左峰 · SaddlePeaks_NW",   new Vector3(-56f, -33f, 184f), Quaternion.Euler(0f, 22f, 0f),  new Vector3(2.15f, 2.25f, 1.85f));
            PlacePrefab(SaddlePeaksPath, parent, "北峡右峰 · SaddlePeaks_NE",   new Vector3(62f,  -33f, 188f), Quaternion.Euler(0f, -30f, 0f), new Vector3(2.20f, 2.30f, 1.90f));
            PlacePrefab(SaddlePeaksPath, parent, "东北部叠峰 · SaddlePeaks_ENE", new Vector3(106f, -33f, 146f), Quaternion.Euler(0f, -58f, 0f), new Vector3(2.20f, 2.30f, 1.90f));
            PlacePrefab(SaddlePeaksPath, parent, "西北部叠峰 · SaddlePeaks_WNW", new Vector3(-102f,-33f, 142f), Quaternion.Euler(0f, 52f, 0f),  new Vector3(2.15f, 2.25f, 1.85f));
            PlacePrefab(SaddlePeaksPath, parent, "东中庭外山 · SaddlePeaks_E",    new Vector3(92f,  -33f, 66f),  Quaternion.Euler(0f, -85f, 0f), new Vector3(2.10f, 2.15f, 1.80f));
            PlacePrefab(SaddlePeaksPath, parent, "西中庭外山 · SaddlePeaks_W",    new Vector3(-92f, -33f, 64f),  Quaternion.Euler(0f, 82f, 0f),  new Vector3(2.10f, 2.15f, 1.80f));

            PlacePrefab(GraniteSpirePath, parent, "主峭石峰 · GraniteSpire_NW",  new Vector3(-86f, -33f, 166f), Quaternion.Euler(0f, 18f, 0f),  new Vector3(2.05f, 1.95f, 2.05f));
            PlacePrefab(GraniteSpirePath, parent, "主峭石峰 · GraniteSpire_NE",  new Vector3(90f,  -33f, 168f), Quaternion.Euler(0f, -25f, 0f), new Vector3(2.10f, 2.00f, 2.05f));
            PlacePrefab(GraniteSpirePath, parent, "远峡尖峰 · GraniteSpire_NNE", new Vector3(10f,  -34f, 256f), Quaternion.Euler(0f, -12f, 0f), new Vector3(2.30f, 2.10f, 2.10f));
            PlacePrefab(GraniteSpirePath, parent, "南西峭峰 · GraniteSpire_SW",  new Vector3(-82f, -32f, 8f),   Quaternion.Euler(0f, 45f, 0f),  new Vector3(2.00f, 1.95f, 1.85f));
            PlacePrefab(GraniteSpirePath, parent, "南东峭峰 · GraniteSpire_SE",  new Vector3(84f,  -32f, 10f),  Quaternion.Euler(0f, -40f, 0f), new Vector3(2.00f, 1.95f, 1.85f));

            // 云海谷底（环绕山麓 -19.5..-24m 托出云海层次）
            PlacePrefab(ValleyCloudPath, parent, "北崖云海 · ValleyCloudBank_N1",   new Vector3(-22f, -19.5f, 174f), Quaternion.identity, new Vector3(1.8f, 1.0f, 1.55f));
            PlacePrefab(ValleyCloudPath, parent, "北崖云海 · ValleyCloudBank_N2",   new Vector3(32f,  -20.5f, 198f), Quaternion.Euler(0f, 160f, 0f), new Vector3(1.8f, 1.0f, 1.55f));
            PlacePrefab(ValleyCloudPath, parent, "远北云海 · ValleyCloudBank_FarN", new Vector3(5f,   -22.0f, 232f), Quaternion.Euler(0f, 18f, 0f),  new Vector3(2.2f, 1.0f, 1.80f));
            PlacePrefab(ValleyCloudPath, parent, "西谷云海 · ValleyCloudBank_W",    new Vector3(-78f, -22.5f, 128f), Quaternion.Euler(0f, 78f, 0f),  new Vector3(1.5f, 1.0f, 1.45f));
            PlacePrefab(ValleyCloudPath, parent, "东谷云海 · ValleyCloudBank_E",    new Vector3(78f,  -23.5f, 132f), Quaternion.Euler(0f, -82f, 0f), new Vector3(1.5f, 1.0f, 1.45f));
        }

        // ==================================================================
        // 3. 三进阶梯台基与崖壁承托（严格错开每层 Y 标高 >= 0.04m，彻底消除 Z-fighting）
        // ==================================================================
        static void BuildThreeJinTerracesAndCliffs(Transform parent, Dictionary<string, Material> mats, StringBuilder sb)
        {
            // 南段序幕缩颈：Z = -6 .. 33.8, X = -12 .. +12
            CreateBox(parent, "基岩台基 · 序幕山脊缩颈 (Top=-0.08m)",
                new Vector3(0f, -4.54f, 13.9f), new Vector3(24f, 8.92f, 39.8f), mats["foundation"]);
            CreateBox(parent, "序幕山肩草坡 (Top=-0.02m)",
                new Vector3(0f, -0.05f, 13.9f), new Vector3(23.4f, 0.06f, 39.2f), mats["meadow"]);

            // 东侧水轮山肩石台承托（X=+11.6..+21.6, Z=10.0..34.2，确保 X=+15.8 的 GB02b 与渡槽起段坐实山肩而非悬空）
            CreateBox(parent, "基岩台基 · 东水轮山肩 (Top=-0.04m)",
                new Vector3(16.6f, -4.52f, 22.1f), new Vector3(10.0f, 8.96f, 24.2f), mats["foundation"]);
            CreateBox(parent, "东水轮山肩深崖基座",
                new Vector3(16.6f, -21.5f, 22.1f), new Vector3(9.4f, 25.0f, 23.6f), mats["cliff"]);

            // 一进台地：Z = 34.0 .. 61.8, X = -36 .. +36（统一地面高程差 <= 0.015m，绝不卡死 VR 胶囊体 0.025m skin）
            CreateBox(parent, "基岩台基 · 一进外庭 (Top=-0.08m)",
                new Vector3(0f, -4.54f, 47.9f), new Vector3(72f, 8.92f, 27.8f), mats["foundation"]);
            CreateBox(parent, "一进草坡表土垫层 (Top=0.00m)",
                new Vector3(0f, -0.04f, 47.9f), new Vector3(68f, 0.08f, 26.8f), mats["meadow"]);
            CreateBox(parent, "一进中轴迎宾大庭铺装 (Top=+0.015m)",
                new Vector3(0f, -0.015f, 48.0f), new Vector3(34f, 0.06f, 22f), mats["paving"]);

            // 二进抬升台基：Z = 62.0 .. 97.8, X = -39 .. +39
            CreateBox(parent, "二进台基 · 中央校规庭 (Top=+0.82m)",
                new Vector3(0f, -4.09f, 79.9f), new Vector3(78f, 9.82f, 35.8f), mats["foundation"]);
            CreateBox(parent, "二进东西厢房周边草甸留白垫层 (Top=+0.90m)",
                new Vector3(0f, 0.86f, 79.9f), new Vector3(74f, 0.08f, 34.8f), mats["meadow"]);
            CreateBox(parent, "二进合矩大广场铺装 (Top=+0.915m)",
                new Vector3(0f, 0.885f, 79.0f), new Vector3(38f, 0.06f, 26f), mats["paving"]);

            // 三进高台台基：Z = 98.0 .. 131.8, X = -35 .. +35（沿 X=+14.4..+17.2 真正镂空让给下沉式量水明渠，彻底零重叠穿插）
            CreateBox(parent, "三进高台_西主区 (X=-35..+14.4, Top=+1.72m)",
                new Vector3(-10.3f, -3.64f, 114.9f), new Vector3(49.4f, 10.72f, 33.8f), mats["foundation"]);
            CreateBox(parent, "三进高台_量水渠底槽 (X=+14.4..+17.2, Top=+1.22m)",
                new Vector3(15.8f, -3.89f, 114.9f), new Vector3(2.8f, 10.22f, 33.8f), mats["cliff"]);
            CreateBox(parent, "三进高台_东观景侧翼 (X=+17.2..+35, Top=+1.72m)",
                new Vector3(26.1f, -3.64f, 114.9f), new Vector3(17.8f, 10.72f, 33.8f), mats["foundation"]);

            CreateBox(parent, "三进观象坪草甸留白_西 (Top=+1.80m)",
                new Vector3(-9.25f, 1.76f, 114.9f), new Vector3(47.5f, 0.08f, 32.8f), mats["meadow"]);
            CreateBox(parent, "三进观象坪草甸留白_东 (Top=+1.80m)",
                new Vector3(25.05f, 1.76f, 114.9f), new Vector3(15.9f, 0.08f, 32.8f), mats["meadow"]);

            CreateBox(parent, "三进天仪阁外围御道铺装_西 (Top=+1.815m)",
                new Vector3(-3.25f, 1.785f, 115.0f), new Vector3(35.5f, 0.06f, 26f), mats["paving"]);
            CreateBox(parent, "三进东侧过渠铺装_东 (Top=+1.815m)",
                new Vector3(18.80f, 1.785f, 115.0f), new Vector3(3.4f, 0.06f, 26f), mats["paving"]);

            // 下部深崖基座（下延至 -34m 彻底扎入深谷底盘）
            CreateBox(parent, "三进主体深崖基座 (69×97m, Z=34.2..131.6, Y=-34..-1.2m)",
                new Vector3(0f, -17.6f, 82.9f), new Vector3(69f, 32.8f, 97.4f), mats["cliff"]);
            CreateBox(parent, "序幕山脊深崖基座 (23.2×39.4m, Z=-5.8..33.6, Y=-34..-1.5m)",
                new Vector3(0f, -17.75f, 13.9f), new Vector3(23.2f, 32.5f, 39.4f), mats["cliff"]);

            // GB01 背山阶梯挡土墙（置于 (0, 0, -7.5) 序幕正殿之后，Z缩放 0.62 使其前缘止于 Z=-3.72 绝不穿透序幕室内）
            var gb01 = PlaceGreybox(Gb01RetainingWallPath, parent, "GB01_BackMountainRetainingWall",
                new Vector3(0f, 0f, -7.5f), Quaternion.identity, new Vector3(1.18f, 1.0f, 0.62f), mats);
            if (gb01)
            {
                // 确保高背墙朝南 (-Z)，阶梯护坡朝北 (+Z)
                float highZ = ComputeFeatureAverageZ(gb01, (pt, _) => pt.y > 7.5f);
                float lowZ = ComputeFeatureAverageZ(gb01, (pt, _) => pt.y > 1.0f && pt.y < 5.5f);
                if (highZ > lowZ) gb01.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                sb.AppendLine($"GB01 Retaining Wall @ (0,0,-7.5), highZ={highZ:F2}, lowZ={lowZ:F2}, rotY={gb01.transform.localEulerAngles.y:F0}");
            }

            // 下沉西南护山挡土侧墙至 -0.5m 以下以托住崖肩且不遮挡从一进远眺 GB09 塌断旧道的视廊
            CreateBox(parent, "西南护山挡土侧墙", new Vector3(-22f, -3.1f, 5f), new Vector3(10f, 5.2f, 24f), mats["wall"]);
            CreateBox(parent, "东南护山挡土侧墙", new Vector3(22.5f, 0.4f, 1.5f), new Vector3(9f, 4.8f, 19f), mats["wall"]);

            for (float x = -32f; x <= 32f; x += 8f)
            {
                if (Mathf.Abs(x) < 4.5f) continue; // 北中留出通往凌虚桥出口
                if (Mathf.Abs(x - 15.8f) < 2.2f) continue; // 东水系出口留空给 GB06
                PlacePrefab(CliffPanelPath, parent, "北崖石壁_CliffPanel", new Vector3(x, -1.5f, 132.2f), Quaternion.Euler(0f, 180f, 0f), Vector3.one * 1.15f);
            }
            for (float z = 38f; z <= 128f; z += 11f)
            {
                PlacePrefab(CliffPanelPath, parent, "西崖石壁_CliffPanel", new Vector3(-37.5f, -1.5f, z), Quaternion.Euler(0f, -90f, 0f), Vector3.one * 1.4f);
                PlacePrefab(CliffPanelPath, parent, "东崖石壁_CliffPanel", new Vector3(37.5f, -1.5f, z), Quaternion.Euler(0f, 90f, 0f), Vector3.one * 1.4f);
            }
            for (float z = 0f; z <= 30f; z += 10f)
            {
                PlacePrefab(CliffPanelPath, parent, "南山脊西壁_CliffPanel", new Vector3(-12.5f, -2.5f, z), Quaternion.Euler(0f, -90f, 0f), Vector3.one * 1.15f);
                if (z < 10f)
                    PlacePrefab(CliffPanelPath, parent, "南山脊东壁_CliffPanel", new Vector3(12.5f, -2.5f, z), Quaternion.Euler(0f, 90f, 0f), Vector3.one * 1.15f);
                else
                    PlacePrefab(CliffPanelPath, parent, "东水轮山肩外崖壁_CliffPanel", new Vector3(21.5f, -2.5f, z), Quaternion.Euler(0f, 90f, 0f), Vector3.one * 1.15f);
            }

            // 用 PlatformEdge 修饰一进->二进(Z=62) 和 二进->三进(Z=98) 台坎边缘（避开 X=±7.2 坡道口与 X=+15.8 渡槽通道）
            TilePlatformRetainingEdge(parent, "一进到二进石台坎", -37f, 37f, 62.0f, 0.45f, 7.2f, 15.8f, 2.0f);
            TilePlatformRetainingEdge(parent, "二进到三进石台坎", -33f, 33f, 98.0f, 1.35f, 7.2f, 15.8f, 2.0f);

            float rise12 = 0.90f, run12 = 6.5f;
            float deg12 = Mathf.Atan(rise12 / run12) * Mathf.Rad2Deg;
            sb.AppendLine($"Plateau Step 1->2: rise={rise12:F2}m, rampRun={run12:F2}m, slope={deg12:F2} deg (VR limit <= 12 deg)");
            sb.AppendLine($"Plateau Step 2->3: rise={rise12:F2}m, rampRun={run12:F2}m, slope={deg12:F2} deg");
        }

        // ------------------------------------------------------------------
        // 3b. 大脱扣塌断来山运料旧道（SW 悬崖台地 X=-26.5, Z=19 + GB09 + 弃置运木车，从一进石栏望向可见且不可物理抵达）
        // ------------------------------------------------------------------
        static void BuildBrokenBackMountainRoad(Transform parent, Dictionary<string, Material> mats, StringBuilder sb)
        {
            var r = new GameObject("来山运料旧道 · GB09塌断栈道与弃置运木车").transform;
            r.SetParent(parent, false);

            // 崖肩托底岩柱，确保抬升后的 GB09 稳固坐实西南悬崖外沿
            CreateBox(r, "来山旧道断崖托底基岩", new Vector3(-26.5f, -16.5f, 19.0f), new Vector3(11.0f, 35.3f, 16.5f), mats["cliff"]);

            // 上段盘山石道（自西南主山 Z=-14, X=-42, Y=5.4 盘降至 Z=13.0, X=-28.5, Y=2.4）
            CreateSlopeRamp(r, mats, "来山旧道上段_山脊盘坡", new Vector3(-42f, 5.4f, -14f), new Vector3(-28.5f, 2.4f, 13.0f), 5.2f);

            // GB09 塌断补给栈道段：抬升至 Y=+1.15m 并前移至 (-26.5, 1.15, 19.0)，跨 Z=34.5 雕花石栏一望即见
            var gb09 = PlaceGreybox(Gb09BrokenSupplyRoadPath, r, "GB09_BrokenSupplyRoadSection",
                new Vector3(-26.5f, 1.15f, 19.0f), Quaternion.Euler(0f, 18f, 0f), Vector3.one, mats);
            if (gb09)
            {
                float highZ = ComputeFeatureAverageZ(gb09, (pt, _) => pt.y > 1.85f);
                float lowZ = ComputeFeatureAverageZ(gb09, (pt, _) => pt.y > 0.35f && pt.y < 1.35f);
                if (highZ > lowZ) gb09.transform.localRotation = Quaternion.Euler(0f, 198f, 0f);
            }

            // 北端残断崖桩（止于 Z=27.5，与一进 Z=34.5 石栏隔着 7m 断崖深涧，物理完全不可达）
            CreateSlopeRamp(r, mats, "来山旧道残断悬崖段", new Vector3(-25.5f, 1.45f, 24.0f), new Vector3(-24.8f, 0.90f, 27.5f), 4.6f);

            // 塌方滚石 StrataRock 堵路
            PlacePrefab(RockPath, r, "塌断堵路巨岩_1", new Vector3(-27.8f, 1.90f, 17.5f), Quaternion.Euler(12f, 35f, -8f), Vector3.one * 1.65f);
            PlacePrefab(RockPath, r, "塌断堵路巨岩_2", new Vector3(-24.0f, 1.85f, 20.5f), Quaternion.Euler(-8f, 110f, 14f), Vector3.one * 1.45f);
            PlacePrefab(RockPath, r, "塌断护坡层岩_3", new Vector3(-29.0f, 1.65f, 21.2f), Quaternion.Euler(4f, -40f, 6f), Vector3.one * 1.35f);

            // 塌断处弃置的微倾运木重车 Hero_TimberTransportCart
            PlaceHeroAsset(HeroTimberCartPath, r, "Hero_TimberTransportCart_Abandoned", "Hero_TimberTransportCart",
                new Vector3(-25.2f, 2.10f, 21.8f), Quaternion.Euler(8f, 24f, 14f), 3.2f, isLengthZ: true, mats["bronze"], sb);

            sb.AppendLine("BackMountain Broken Supply Road: GB09 @ (-26.5,1.15,19.0) + StrataRock boulders + Abandoned Hero_TimberTransportCart @ (-25.2,2.10,21.8)");
        }

        // ==================================================================
        // 4. Zone 0 · 序幕室内轴线（Z = -4 .. +34 m, Y = 0.0 m，从正式苏醒/试炼室完整移植）
        // ==================================================================
        static void BuildPreludeHall(Transform parent, Dictionary<string, Material> mats, StringBuilder sb)
        {
            var zone0Root = new GameObject("Zone0_AwakeningHall").transform;
            zone0Root.SetParent(parent, false);
            zone0Root.localPosition = Vector3.zero;

            Scene targetScene = parent.gameObject.scene;
            Scene existingDonor = SceneManager.GetSceneByPath(CourtyardScenePath);
            bool donorAlreadyOpen = existingDonor.IsValid() && existingDonor.isLoaded;
            Scene donor = donorAlreadyOpen
                ? existingDonor
                : EditorSceneManager.OpenScene(CourtyardScenePath, OpenSceneMode.Additive);

            int clonedCount = 0;
            try
            {
                GameObject FindDonorRoot(string exactName)
                {
                    foreach (var r in donor.GetRootGameObjects())
                    {
                        if (r && r.name == exactName) return r;
                    }
                    return null;
                }

                GameObject CloneIntoZone0(GameObject src)
                {
                    if (!src) return null;
                    var clone = UnityEngine.Object.Instantiate(src);
                    SceneManager.MoveGameObjectToScene(clone, targetScene);
                    clone.name = src.name;
                    clone.transform.SetParent(zone0Root, false);
                    clone.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
                    clone.transform.localScale = src.transform.lossyScale;

                    // 清理纯碰撞体代理（MR:OFF）上的空材质渲染器，避免 Shader 审计报 NullMaterial
                    foreach (var r in clone.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!r) continue;
                        var sm = r.sharedMaterials;
                        bool hasNullOrEmpty = sm == null || sm.Length == 0;
                        if (!hasNullOrEmpty)
                        {
                            for (int i = 0; i < sm.Length; i++)
                            {
                                if (!sm[i]) { hasNullOrEmpty = true; break; }
                            }
                        }
                        if (!hasNullOrEmpty) continue;

                        if (!r.enabled)
                        {
                            var mf = r.GetComponent<MeshFilter>();
                            UnityEngine.Object.DestroyImmediate(r);
                            if (mf) UnityEngine.Object.DestroyImmediate(mf);
                        }
                        else
                        {
                            int len = sm != null && sm.Length > 0 ? sm.Length : 1;
                            var fixedMats = new Material[len];
                            for (int i = 0; i < len; i++)
                                fixedMats[i] = (sm != null && i < sm.Length && sm[i]) ? sm[i] : mats["stone"];
                            r.sharedMaterials = fixedMats;
                        }
                    }

                    clonedCount++;
                    return clone;
                }

                void CloneDonorChildren(string rootName, params string[] childNames)
                {
                    var donorRoot = FindDonorRoot(rootName);
                    if (!donorRoot)
                    {
                        sb.AppendLine($"WARNING: Missing Zone 0 donor root '{rootName}' in {CourtyardScenePath}");
                        return;
                    }
                    foreach (var childName in childNames)
                    {
                        Transform child = donorRoot.transform.Find(childName);
                        if (!child)
                        {
                            sb.AppendLine($"WARNING: Missing Zone 0 donor child '{rootName}/{childName}'");
                            continue;
                        }
                        CloneIntoZone0(child.gameObject);
                    }
                }

                // 1) 初醒校验室室内建筑、门闸、灯火、行走与双靶演练、工坊陈设
                CloneDonorChildren("第一章 · 初醒校验室",
                    "醒来与校靶",
                    "室内 · 行走与双靶",
                    "室内 · 工坊陈设",
                    "试炼间与外门",
                    "首章 · 灯火与器物");

                // 2) FireballRange 地面石台碰撞、地面阵法与 5 米主训练靶
                CloneDonorChildren("试炼场景 · FireballRange",
                    "庭院石台",
                    "场景装饰阵法 · 不产生领域效果",
                    "练习靶 · 5米 · 可重复练习");

                // 3) 8 米连接通廊与 14×16 实战房间（保留 CombatRoomEncounter 与触发器，剔除旧导航点）
                var combatRoot = FindDonorRoot("试炼扩建 · 通廊与战斗房间");
                if (combatRoot)
                {
                    var clonedCombat = CloneIntoZone0(combatRoot);
                    Transform oldNav = clonedCombat ? clonedCombat.transform.Find("扩建导航点") : null;
                    if (oldNav) UnityEngine.Object.DestroyImmediate(oldNav.gameObject);
                }
                else
                {
                    sb.AppendLine($"WARNING: Missing Zone 0 donor root '试炼扩建 · 通廊与战斗房间' in {CourtyardScenePath}");
                }
            }
            finally
            {
                if (!donorAlreadyOpen && donor.IsValid() && donor.isLoaded)
                    EditorSceneManager.CloseScene(donor, true);
                if (targetScene.IsValid() && targetScene.isLoaded)
                    SceneManager.SetActiveScene(targetScene);
            }

            // 对齐三进序幕轴线：Y +0.05m 使室内地板顶面抬至 +0.02m（压住山肩草坡），Z -0.20m 使外门贴齐 Z=34.00m
            zone0Root.localPosition = new Vector3(0f, 0.05f, -0.20f);

            PlacePrefab(HallRoofSetPath, parent, "CourtHallRoofSet · 序幕主屋大顶",
                new Vector3(0f, 0.05f, -0.20f), Quaternion.identity, Vector3.one);

            // 5) 苏醒室与实战试炼室精品陈设（FurnishWakeTrial）
            const string FurnishDir = "Assets/Art/Prefabs/道具/苏醒与试炼陈设/";
            PlacePrefab(FurnishDir + "苏醒室衣箱.prefab", zone0Root, "WakeClothesChest",
                new Vector3(-2.95f, 0.0f, -2.50f), Quaternion.identity, Vector3.one);
            PlacePrefab(FurnishDir + "苏醒室茶几.prefab", zone0Root, "WakeTeaStand",
                new Vector3(-5.89f, 0.0f, -0.75f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            PlacePrefab(FurnishDir + "试炼备用靶标.prefab", zone0Root, "TrialSpareTargets",
                new Vector3(4.80f, -0.01f, 18.53f), Quaternion.identity, Vector3.one * 1.48f);
            PlacePrefab(FurnishDir + "试炼修械长凳.prefab", zone0Root, "TrialMendingBench",
                new Vector3(-6.46f, -0.01f, 24.20f), Quaternion.Euler(0f, 90f, 0f), Vector3.one * 1.42f);

            // 6) 先秦夯土/石裙/直棂高窗围护封墙（独立容器以接受世界 Box-UV，严丝合缝包裹东西侧跨与上檐）
            BuildZone0PerimeterEnclosure(parent, mats, sb);

            // 7) 激活护盾试射架并构建墨家青石青铜防御试炼发射器模型、发光校验弹与地面警戒带
            BuildZone0DefenseDrillVisuals(zone0Root, mats, sb);

            // 试炼室北出口外台石坪 (Top = +0.03m, Z=34.0..39.0，与序幕 +0.02m 仅差 1cm 无卡顿)
            CreateBox(parent, "关外迎庭石坪 (Top=+0.03m, Z=34..39)", new Vector3(0f, -0.01f, 36.5f), new Vector3(9.0f, 0.08f, 5.0f), mats["stone"]);
            sb.AppendLine($"Zone 0 AwakeningHall transplanted from {CourtyardScenePath}: {clonedCount} subtrees, offset=(0,+0.05,-0.20), North Exit Z=34.00");
        }

        static Material GetOrCreateZone0EmissiveMaterial(string fileName, Color baseColor, Color emissionColor, float metallic = 0.25f, float smoothness = 0.55f)
        {
            Directory.CreateDirectory(Path.GetFullPath(Zone0MeshOutDir));
            string matPath = Zone0MeshOutDir + fileName;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            if (mat == null)
            {
                mat = new Material(urpLit) { name = Path.GetFileNameWithoutExtension(fileName) };
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (urpLit && mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor("_EmissionColor", emissionColor);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void BuildZone0DefenseDrillVisuals(Transform zone0Root, Dictionary<string, Material> mats, StringBuilder sb)
        {
            if (!zone0Root) return;

            // 1) 激活原场隐藏的护盾试射架（TargetTrestle + MortiseSeat）并补充防穿模碰撞体
            Transform standTf = FindDeepChild(zone0Root, "护盾试射架");
            if (standTf)
            {
                standTf.gameObject.SetActive(true);
                if (!standTf.GetComponentInChildren<Collider>(true))
                {
                    var col = standTf.gameObject.AddComponent<BoxCollider>();
                    col.center = new Vector3(-2.50f, 0.54f, 4.44f);
                    col.size = new Vector3(0.76f, 1.16f, 0.76f);
                }
            }

            OpeningDefenseDrill drill = zone0Root.GetComponentInChildren<OpeningDefenseDrill>(true);
            Transform muzzle = drill && drill.muzzle ? drill.muzzle : FindDeepChild(zone0Root, "训练弹发射口");
            Transform bolt = drill && drill.bolt ? drill.bolt : FindDeepChild(zone0Root, "校验弹");
            Transform dangerBand = drill && drill.dangerBand ? drill.dangerBand : FindDeepChild(zone0Root, "后撤训练带");

            Material boltGlowMat = GetOrCreateZone0EmissiveMaterial(
                "试射校验弹外壳辉光.mat",
                new Color(1.0f, 0.64f, 0.16f, 1f),
                new Color(2.4f, 1.05f, 0.22f, 1f),
                metallic: 0.15f, smoothness: 0.75f);
            Material boltCoreMat = GetOrCreateZone0EmissiveMaterial(
                "试射校验弹核心辉光.mat",
                new Color(1.0f, 0.92f, 0.62f, 1f),
                new Color(3.2f, 2.20f, 0.90f, 1f),
                metallic: 0.0f, smoothness: 0.85f);
            Material dangerMat = GetOrCreateZone0EmissiveMaterial(
                "试射后撤警示带.mat",
                new Color(0.92f, 0.34f, 0.14f, 1f),
                new Color(0.85f, 0.24f, 0.06f, 1f),
                metallic: 0.10f, smoothness: 0.35f);

            // 2) 在 muzzle (-2.50, 1.10, 4.40) 建造墨家青石青铜防御试炼弩机（炮口对齐 muzzle，朝向停稳区 (-0.90, 1.25, 1.25)）
            Transform turretParent = muzzle ? muzzle.parent : zone0Root;
            Vector3 muzzleLocalPos = muzzle ? muzzle.localPosition : new Vector3(-2.50f, 1.10f, 4.40f);
            if (muzzle && muzzle.TryGetComponent<MeshRenderer>(out var muzzleMr) && muzzleMr)
                muzzleMr.enabled = false;

            Transform oldModel = turretParent ? turretParent.Find("墨家试炼弩机_MohistDrillLauncher") : null;
            if (oldModel) UnityEngine.Object.DestroyImmediate(oldModel.gameObject);

            var launcher = new GameObject("墨家试炼弩机_MohistDrillLauncher").transform;
            launcher.SetParent(turretParent, false);
            launcher.localPosition = muzzleLocalPos;
            Vector3 aimDir = new Vector3(-0.90f, 1.20f, 1.25f) - muzzleLocalPos;
            aimDir.y = 0f;
            launcher.localRotation = aimDir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(aimDir.normalized, Vector3.up) : Quaternion.Euler(0f, 153f, 0f);

            // 承重底座（若护盾试射架缺失则补全落地石柱；若存在则以青石基盘稳固坐实 MortiseSeat 顶面 y=-0.214）
            if (!standTf)
            {
                CreateDecorativeBox(launcher, "GroundStonePillar", new Vector3(0f, -0.58f, -0.14f), new Vector3(0.46f, 0.96f, 0.46f), mats["slate"]);
                CreateDecorativeBox(launcher, "GroundPlinthFoot", new Vector3(0f, -1.04f, -0.14f), new Vector3(0.62f, 0.12f, 0.62f), mats["stone"]);
                var standCol = launcher.gameObject.AddComponent<BoxCollider>();
                standCol.center = new Vector3(0f, -0.56f, -0.14f);
                standCol.size = new Vector3(0.62f, 1.18f, 0.62f);
            }

            var crossbowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/机关/墨家试炼弩机/墨家试炼弩机.prefab");
            if (crossbowPrefab != null)
            {
                if (standTf)
                {
                    Transform mortiseTf = FindDeepChild(standTf, "MortiseSeat");
                    if (mortiseTf)
                    {
                        foreach (var r in mortiseTf.GetComponentsInChildren<Renderer>(true))
                            r.enabled = false;
                    }
                }
                var inst = PrefabUtility.InstantiatePrefab(crossbowPrefab, launcher) as GameObject;
                if (inst != null)
                {
                    inst.name = "墨家试炼弩机_高模视觉";
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.identity;
                    inst.transform.localScale = Vector3.one;
                    foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                        UnityEngine.Object.DestroyImmediate(col);
                }
                CreateDecorativeBox(launcher, "MuzzleBoreGlow", new Vector3(0f, 0.0f, +0.015f), new Vector3(0.065f, 0.065f, 0.015f), boltGlowMat);
            }
            else
            {
                // 青石转盘基座与双侧机架颊板
                CreateDecorativeBox(launcher, "StoneSwivelBase", new Vector3(0f, -0.16f, -0.16f), new Vector3(0.44f, 0.11f, 0.48f), mats["slate"]);
                CreateDecorativeBox(launcher, "BronzeTurretRing", new Vector3(0f, -0.10f, -0.16f), new Vector3(0.38f, 0.04f, 0.38f), mats["bronze"]);
                CreateDecorativeBox(launcher, "CheekPlate_L", new Vector3(-0.145f, -0.01f, -0.17f), new Vector3(0.06f, 0.18f, 0.42f), mats["timber"]);
                CreateDecorativeBox(launcher, "CheekPlate_R", new Vector3(+0.145f, -0.01f, -0.17f), new Vector3(0.06f, 0.18f, 0.42f), mats["timber"]);

                // 墨家青铜弩机主体、蓄能滑槽与前射筒（筒口齐平 z=0 即 muzzle 原点）
                CreateDecorativeBox(launcher, "BronzeCoreHousing", new Vector3(0f, 0.01f, -0.22f), new Vector3(0.24f, 0.18f, 0.36f), mats["bronze"]);
                CreateDecorativeBox(launcher, "SlateCounterweight", new Vector3(0f, 0.02f, -0.44f), new Vector3(0.26f, 0.16f, 0.14f), mats["slate"]);
                CreateDecorativeBox(launcher, "BarrelMain", new Vector3(0f, 0.0f, -0.08f), new Vector3(0.16f, 0.14f, 0.24f), mats["bronze"]);
                CreateDecorativeBox(launcher, "MuzzleCollar", new Vector3(0f, 0.0f, -0.01f), new Vector3(0.20f, 0.18f, 0.055f), mats["slate"]);
                CreateDecorativeBox(launcher, "MuzzleRimBronze", new Vector3(0f, 0.0f, +0.015f), new Vector3(0.18f, 0.16f, 0.025f), mats["bronze"]);
                CreateDecorativeBox(launcher, "MuzzleBoreGlow", new Vector3(0f, 0.0f, +0.020f), new Vector3(0.085f, 0.085f, 0.02f), boltGlowMat);

                // 左右青铜扭力臂与蓄能棘轮
                CreateDecorativeBox(launcher, "TorsionCrossbar", new Vector3(0f, 0.0f, -0.12f), new Vector3(0.68f, 0.055f, 0.08f), mats["timber"]);
                CreateDecorativeBox(launcher, "TorsionCap_L", new Vector3(-0.34f, 0.0f, -0.14f), new Vector3(0.07f, 0.12f, 0.12f), mats["bronze"]);
                CreateDecorativeBox(launcher, "TorsionCap_R", new Vector3(+0.34f, 0.0f, -0.14f), new Vector3(0.07f, 0.12f, 0.12f), mats["bronze"]);
                CreateDecorativeBox(launcher, "RatchetWheel_L", new Vector3(-0.19f, 0.0f, -0.26f), new Vector3(0.03f, 0.22f, 0.22f), mats["bronze"]);
                CreateDecorativeBox(launcher, "RatchetWheel_R", new Vector3(+0.19f, 0.0f, -0.26f), new Vector3(0.03f, 0.22f, 0.22f), mats["bronze"]);

                // 顶部考工准星框
                CreateDecorativeBox(launcher, "SightPost_L", new Vector3(-0.07f, 0.12f, -0.04f), new Vector3(0.025f, 0.10f, 0.025f), mats["bronze"]);
                CreateDecorativeBox(launcher, "SightPost_R", new Vector3(+0.07f, 0.12f, -0.04f), new Vector3(0.025f, 0.10f, 0.025f), mats["bronze"]);
                CreateDecorativeBox(launcher, "SightTopBar", new Vector3(0f, 0.165f, -0.04f), new Vector3(0.165f, 0.022f, 0.025f), mats["bronze"]);
            }

            // 3) 发光校验弹网格升级（保留原有 Transform 引用，移除多余碰撞体，内置高光核心与青铜符环）
            if (bolt)
            {
                bolt.localScale = Vector3.one * 0.16f;
                if (bolt.TryGetComponent<Collider>(out var bCol) && bCol)
                    UnityEngine.Object.DestroyImmediate(bCol);
                if (bolt.TryGetComponent<MeshRenderer>(out var bMr) && bMr)
                {
                    bMr.enabled = true;
                    bMr.sharedMaterial = boltGlowMat;
                }
                Transform oldCore = bolt.Find("BoltEmissiveCore");
                if (oldCore) UnityEngine.Object.DestroyImmediate(oldCore.gameObject);
                var coreGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                coreGo.name = "BoltEmissiveCore";
                coreGo.transform.SetParent(bolt, false);
                coreGo.transform.localPosition = Vector3.zero;
                coreGo.transform.localScale = Vector3.one * 0.58f;
                if (coreGo.TryGetComponent<Collider>(out var coreCol) && coreCol)
                    UnityEngine.Object.DestroyImmediate(coreCol);
                if (coreGo.TryGetComponent<Renderer>(out var coreR) && coreR)
                    coreR.sharedMaterial = boltCoreMat;

                CreateDecorativeBox(bolt, "BoltRuneCollar_H", Vector3.zero, new Vector3(1.26f, 0.18f, 0.18f), mats["bronze"]);
                CreateDecorativeBox(bolt, "BoltRuneCollar_V", Vector3.zero, new Vector3(0.18f, 1.26f, 0.18f), mats["bronze"]);
            }

            // 4) 地面警戒带升级（保留原有 Transform 与尺寸 1.55x0.025x0.58，升级高对比警示材质与青铜边框）
            if (dangerBand)
            {
                if (dangerBand.TryGetComponent<Collider>(out var dCol) && dCol)
                    UnityEngine.Object.DestroyImmediate(dCol);
                if (dangerBand.TryGetComponent<MeshRenderer>(out var dMr) && dMr)
                {
                    dMr.enabled = true;
                    dMr.sharedMaterial = dangerMat;
                }
                foreach (string rimName in new[] { "DangerRim_Front", "DangerRim_Back", "DangerRim_Left", "DangerRim_Right" })
                {
                    Transform oldRim = dangerBand.Find(rimName);
                    if (oldRim) UnityEngine.Object.DestroyImmediate(oldRim.gameObject);
                }
                CreateDecorativeBox(dangerBand, "DangerRim_Front", new Vector3(0f, 0.25f, +0.47f), new Vector3(1.02f, 1.15f, 0.06f), mats["bronze"]);
                CreateDecorativeBox(dangerBand, "DangerRim_Back",  new Vector3(0f, 0.25f, -0.47f), new Vector3(1.02f, 1.15f, 0.06f), mats["bronze"]);
                CreateDecorativeBox(dangerBand, "DangerRim_Left",  new Vector3(-0.485f, 0.25f, 0f), new Vector3(0.03f, 1.15f, 0.94f), mats["bronze"]);
                CreateDecorativeBox(dangerBand, "DangerRim_Right", new Vector3(+0.485f, 0.25f, 0f), new Vector3(0.03f, 1.15f, 0.94f), mats["bronze"]);
            }

            sb?.AppendLine($"Zone 0 OpeningDefenseDrill visuals built: standActive={standTf != null}, muzzle={muzzle != null}, bolt={bolt != null}, dangerBand={dangerBand != null}");
        }

        /// <summary>
        /// Builds Pre-Qin ashlar wainscot, smoked-elm sills/lintels/clerestory mullions, lime walls,
        /// eaves friezes, gables, and continuous BoxColliders enclosing Zone 0 without clipping interior props.
        /// </summary>
        static void BuildZone0PerimeterEnclosure(Transform parent, Dictionary<string, Material> mats, StringBuilder sb)
        {
            var enclosure = new GameObject("Zone0_EnclosureWalls").transform;
            enclosure.SetParent(parent, false);
            enclosure.localPosition = new Vector3(0f, 0.05f, -0.20f);

            // 苏醒/校靶室（Z=-2.92..+10.05, 柱线 X=±6.00, 墙心 X=±6.36 留空壁灯与茶案）
            float[] room1Cols = { -2.92f, 0.00f, 4.00f, 8.00f, 10.05f };
            bool[] room1Clerestory = { false, true, true, false };
            BuildBayedPerimeterWallZ(enclosure, mats, "Room1_W", -6.36f, room1Cols, room1Clerestory, roofEaveY: 4.55f);
            BuildBayedPerimeterWallZ(enclosure, mats, "Room1_E", +6.36f, room1Cols, room1Clerestory, roofEaveY: 4.55f);

            // 苏醒室南北端上檐封口 + 山墙三角封堵（Y=3.92..4.55 上檐 + CourtLowWing 三角山花）
            AddFriezeX(enclosure, mats, "Room1_South_Frieze", centerZ: -2.90f, minX: -6.48f, maxX: 6.48f, botY: 3.92f, topY: 4.55f);
            AddFriezeX(enclosure, mats, "Room1_NorthW_Frieze", centerZ: 10.00f, minX: -6.48f, maxX: -3.05f, botY: 3.95f, topY: 4.55f);
            AddFriezeX(enclosure, mats, "Room1_NorthE_Frieze", centerZ: 10.00f, minX: 3.05f, maxX: 6.48f, botY: 3.95f, topY: 4.55f);
            CreateGableWall(enclosure, mats, "序章一室_南山墙", centerZ: -2.92f, baseY: 4.48f, halfWidth: 6.48f, peakHeight: 2.25f);
            CreateGableWall(enclosure, mats, "序章一室_北山墙", centerZ: 10.02f, baseY: 4.48f, halfWidth: 6.48f, peakHeight: 2.25f);

            // 8米连接通廊上檐封口（过廊石砌顶 Y=3.00 -> 通廊屋檐 Y=3.68）
            AddFriezeZ(enclosure, mats, "Corridor_W_Frieze", centerX: -3.22f, minZ: 10.00f, maxZ: 18.00f, botY: 2.94f, topY: 3.68f);
            AddFriezeZ(enclosure, mats, "Corridor_E_Frieze", centerX: +3.22f, minZ: 10.00f, maxZ: 18.00f, botY: 2.94f, topY: 3.68f);

            // 实战试炼室（Z=17.85..34.30, 柱线 X=±6.90, 墙心 X=±7.26 避让修械台/壁灯/备用靶）
            float[] room2Cols = { 17.85f, 20.00f, 24.00f, 28.00f, 32.00f, 34.30f };
            bool[] room2Clerestory = { false, true, true, true, false };
            BuildBayedPerimeterWallZ(enclosure, mats, "Room2_W", -7.26f, room2Cols, room2Clerestory, roofEaveY: 4.65f);
            BuildBayedPerimeterWallZ(enclosure, mats, "Room2_E", +7.26f, room2Cols, room2Clerestory, roofEaveY: 4.65f);

            // 实战试炼室南北端上檐全幅封口 + 山墙三角封堵（彻底封死屋顶山花与外景之间的通透缝隙）
            AddFriezeX(enclosure, mats, "Room2_South_Frieze", centerZ: 18.00f, minX: -7.38f, maxX: 7.38f, botY: 3.96f, topY: 4.65f);
            AddFriezeX(enclosure, mats, "Room2_North_Frieze", centerZ: 34.20f, minX: -7.38f, maxX: 7.38f, botY: 3.98f, topY: 4.65f);
            CreateGableWall(enclosure, mats, "序章二室_南山墙", centerZ: 17.95f, baseY: 4.58f, halfWidth: 7.38f, peakHeight: 2.40f);
            CreateGableWall(enclosure, mats, "序章二室_北山墙", centerZ: 34.22f, baseY: 4.58f, halfWidth: 7.38f, peakHeight: 2.40f);

            // 先秦双排金柱 + 抬梁木构梁架（划分西次间/中明间/东次间，并保留全部玩法视线与通道）
            BuildZone0InteriorFraming(enclosure, mats, sb);
            // 西次间寝域：草筵地席 + 素木三折屏风（扆）
            BuildZone0SleepingAlcove(enclosure, mats, sb);
            // 地面分化：次间烟熏榆木微台 + 过门石条 + 明间《考工律度》中轴青铜标尺嵌线
            BuildZone0FloorDifferentiation(enclosure, mats, sb);
            // 空间分隔：直棂矮木栏楯 + 局部镂空格扇 + 素麻半帷与考工素幡
            BuildZone0BayDividersAndTextiles(enclosure, mats, sb);
            // 次间叙事架格与落地青铜豆灯暖光焦点
            BuildZone0SideBayAccents(enclosure, mats, sb);

            sb.AppendLine("Zone 0 Perimeter Enclosure: Room1(X=±6.36, 4 bays, 2 clerestories), Corridor frieze, Room2(X=±7.26, 5 bays, 3 clerestories), Roof gables sealed.");
        }

        const string Zone0MeshOutDir = "Assets/Art/Models/建筑/三进二期白盒/序章大厅网格/";
        const string StonePillarBasePrefabPath = "Assets/Art/Prefabs/建筑/建筑构件/雕石柱础.prefab";

        static void BuildZone0InteriorFraming(Transform enclosure, Dictionary<string, Material> mats, StringBuilder sb)
        {
            var framingRoot = new GameObject("Zone0_InteriorTimberFraming").transform;
            framingRoot.SetParent(enclosure, false);

            var shaftMesh = GetOrCreateOctagonalShaftMesh();
            float floorLocalY = -0.03f;
            float floorWorldY = enclosure.TransformPoint(new Vector3(0f, floorLocalY, 0f)).y;

            // Room 1（苏醒/校靶室）：实际外檐柱 Z = {0.00, 4.00, 8.00}，X_eave = ±6.00，金柱 X = ±3.55
            float[] room1BaysZ = { 0.00f, 4.00f, 8.00f };
            float room1GoldX = 3.55f;
            foreach (float z in room1BaysZ)
            {
                BuildGoldenColumn(framingRoot, enclosure, mats, shaftMesh, "R1_W", -room1GoldX, z, floorLocalY, floorWorldY, 2.86f);
                BuildGoldenColumn(framingRoot, enclosure, mats, shaftMesh, "R1_E", +room1GoldX, z, floorLocalY, floorWorldY, 2.86f);
                BuildRaisedBeamBayTruss(framingRoot, mats, "R1", z, 6.00f, room1GoldX, hasExistingUpperBeam: true, topLimitY: 3.61f);
            }
            BuildGoldenRowStringers(framingRoot, mats, "R1_W", -room1GoldX, -2.86f, 10.02f, room1BaysZ);
            BuildGoldenRowStringers(framingRoot, mats, "R1_E", +room1GoldX, -2.86f, 10.02f, room1BaysZ);

            // Room 2（实战试炼室）：实际外檐柱 Z = {20.00, 24.00, 28.00, 32.00}，X_eave = ±6.90，金柱 X = ±3.90
            float[] room2BaysZ = { 20.00f, 24.00f, 28.00f, 32.00f };
            float room2GoldX = 3.90f;
            foreach (float z in room2BaysZ)
            {
                BuildGoldenColumn(framingRoot, enclosure, mats, shaftMesh, "R2_W", -room2GoldX, z, floorLocalY, floorWorldY, 2.86f);
                BuildGoldenColumn(framingRoot, enclosure, mats, shaftMesh, "R2_E", +room2GoldX, z, floorLocalY, floorWorldY, 2.86f);
                BuildRaisedBeamBayTruss(framingRoot, mats, "R2", z, 6.90f, room2GoldX, hasExistingUpperBeam: false, topLimitY: 3.92f);
            }
            BuildGoldenRowStringers(framingRoot, mats, "R2_W", -room2GoldX, 17.92f, 34.22f, room2BaysZ);
            BuildGoldenRowStringers(framingRoot, mats, "R2_E", +room2GoldX, 17.92f, 34.22f, room2BaysZ);

            sb.AppendLine("Zone 0 Interior Timber Framing: Room1(6 golden cols X=±3.55, Z=0/4/8) + Room2(8 golden cols X=±3.90, Z=20/24/28/32), DaFu+ShuZhu+ChaShou trusses.");
        }

        static void BuildGoldenColumn(Transform root, Transform enclosure, Dictionary<string, Material> mats,
            Mesh shaftMesh, string tag, float localX, float localZ, float floorLocalY, float floorWorldY, float shaftTopLocalY)
        {
            var colGo = new GameObject($"GoldenCol_{tag}_Z{localZ:0}");
            colGo.transform.SetParent(root, false);
            colGo.transform.localPosition = new Vector3(localX, 0f, localZ);

            // 1) 雕石柱础（优先使用中式雕石柱础预制体，实测包围盒贴合地面 Y_world=0.02m）
            float plinthTopLocalY = floorLocalY + 0.18f;
            var plinth = PlacePrefab(StonePillarBasePrefabPath, colGo.transform, $"GoldenColBase_{tag}",
                new Vector3(0f, floorLocalY, 0f), Quaternion.identity, new Vector3(0.74f, 0.34f, 0.74f));
            if (plinth != null)
            {
                // 关闭柱础自带细碎碰撞体，统一使用整柱 BoxCollider（不修改 Prefab 实例结构）
                foreach (var c in plinth.GetComponentsInChildren<Collider>(true))
                    c.enabled = false;

                Bounds pb = ComputeWorldBounds(plinth, out int cnt);
                if (cnt > 0 && pb.size.y > 0.02f)
                {
                    float deltaY = floorWorldY - pb.min.y - 0.004f;
                    plinth.transform.position += new Vector3(0f, deltaY, 0f);
                    float maxWorldY = pb.max.y + deltaY;
                    plinthTopLocalY = enclosure.InverseTransformPoint(new Vector3(0f, maxWorldY, 0f)).y;
                }
            }
            else
            {
                CreateDecorativeBox(colGo.transform, $"GoldenColBase_{tag}",
                    new Vector3(0f, floorLocalY + 0.09f, 0f), new Vector3(0.58f, 0.18f, 0.58f), mats["stone"]);
            }

            // 2) 八角削边先秦深胡桃榆木柱身
            float shaftBot = Mathf.Max(floorLocalY + 0.10f, plinthTopLocalY - 0.01f);
            float shaftHeight = Mathf.Max(1.0f, shaftTopLocalY - shaftBot);
            var shaftGo = new GameObject($"GoldenColShaft_{tag}");
            shaftGo.transform.SetParent(colGo.transform, false);
            shaftGo.transform.localPosition = new Vector3(0f, shaftBot + shaftHeight * 0.5f, 0f);
            shaftGo.transform.localScale = new Vector3(1f, shaftHeight, 1f);
            shaftGo.AddComponent<MeshFilter>().sharedMesh = shaftMesh;
            shaftGo.AddComponent<MeshRenderer>().sharedMaterial = mats["timber"];

            // 3) 柱顶极克制青铜箍圈 + 早期秦汉栌斗/替木/散斗柱头
            CreateDecorativeBox(colGo.transform, "BronzeCollar",
                new Vector3(0f, shaftTopLocalY - 0.025f, 0f), new Vector3(0.39f, 0.045f, 0.39f), mats["bronze"]);
            CreateDecorativeBox(colGo.transform, "Capital_Ludou",
                new Vector3(0f, shaftTopLocalY + 0.07f, 0f), new Vector3(0.48f, 0.14f, 0.48f), mats["timber"]);
            CreateDecorativeBox(colGo.transform, "Capital_Timu",
                new Vector3(0f, shaftTopLocalY + 0.20f, 0f), new Vector3(0.34f, 0.12f, 0.96f), mats["timber"]);
            CreateDecorativeBox(colGo.transform, "Capital_Sandou_S",
                new Vector3(0f, shaftTopLocalY + 0.30f, -0.35f), new Vector3(0.28f, 0.08f, 0.24f), mats["timber"]);
            CreateDecorativeBox(colGo.transform, "Capital_Sandou_N",
                new Vector3(0f, shaftTopLocalY + 0.30f, +0.35f), new Vector3(0.28f, 0.08f, 0.24f), mats["timber"]);

            // 4) 整柱实体防穿模碰撞体
            var box = colGo.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, floorLocalY + 1.56f, 0f);
            box.size = new Vector3(0.42f, 3.12f, 0.42f);
        }

        static void BuildGoldenRowStringers(Transform root, Dictionary<string, Material> mats, string tag,
            float localX, float minZ, float maxZ, float[] baysZ)
        {
            float lenZ = maxZ - minZ;
            float centerZ = 0.5f * (minZ + maxZ);
            // 纵向贯通顺枋（底面 Y_local=3.12m -> Y_world=3.17m >= 3.15m）
            CreateDecorativeBox(root, $"ShunFang_{tag}",
                new Vector3(localX, 3.24f, centerZ), new Vector3(0.24f, 0.24f, lenZ), mats["timber"]);

            // 柱顶两侧雀替斜撑（沿 Z 方向支撑顺枋）
            foreach (float z in baysZ)
            {
                BuildDiagonalTimberBrace(root, $"QueTi_{tag}_Z{z:0}_S",
                    new Vector3(localX, 2.66f, z - 0.12f), new Vector3(localX, 3.14f, z - 0.58f),
                    0.14f, mats["timber"]);
                BuildDiagonalTimberBrace(root, $"QueTi_{tag}_Z{z:0}_N",
                    new Vector3(localX, 2.66f, z + 0.12f), new Vector3(localX, 3.14f, z + 0.58f),
                    0.14f, mats["timber"]);
            }
        }

        static void BuildRaisedBeamBayTruss(Transform root, Dictionary<string, Material> mats, string roomTag,
            float bayZ, float eaveX, float goldX, bool hasExistingUpperBeam, float topLimitY)
        {
            string bTag = $"{roomTag}_Z{bayZ:0}";
            // 1) 中明间横贯大栿（底面 Y_local=3.11m -> Y_world=3.16m >= 3.15m）
            float dafuSpan = (goldX + 0.34f) * 2f;
            CreateDecorativeBox(root, $"DaFu_{bTag}",
                new Vector3(0f, 3.24f, bayZ), new Vector3(dafuSpan, 0.26f, 0.28f), mats["timber"]);

            // 2) 东西次间抱头梁（外檐柱 <-> 金柱）
            float sideSpan = Mathf.Max(0.8f, eaveX - goldX - 0.10f);
            float sideCenterX = 0.5f * (eaveX + goldX);
            CreateDecorativeBox(root, $"BaoTouLiang_W_{bTag}",
                new Vector3(-sideCenterX, 3.22f, bayZ), new Vector3(sideSpan, 0.22f, 0.24f), mats["timber"]);
            CreateDecorativeBox(root, $"BaoTouLiang_E_{bTag}",
                new Vector3(+sideCenterX, 3.22f, bayZ), new Vector3(sideSpan, 0.22f, 0.24f), mats["timber"]);

            // 3) 外侧檐柱托脚斜撑
            BuildDiagonalTimberBrace(root, $"TuoJiao_W_{bTag}",
                new Vector3(-goldX - 0.12f, 2.68f, bayZ), new Vector3(-goldX - 0.78f, 3.14f, bayZ),
                0.13f, mats["timber"]);
            BuildDiagonalTimberBrace(root, $"TuoJiao_E_{bTag}",
                new Vector3(+goldX + 0.12f, 2.68f, bayZ), new Vector3(+goldX + 0.78f, 3.14f, bayZ),
                0.13f, mats["timber"]);

            // 4) 蜀柱、金柱墩柱与人字叉手（Room 1 对接现有横梁底 Y=3.61，Room 2 完整建到平梁与试炼间顶下方）
            float dafuTopY = 3.37f;
            float ridgeNodeY = hasExistingUpperBeam ? topLimitY : 3.88f;
            float shuZhuH = Mathf.Max(0.20f, ridgeNodeY - dafuTopY);
            CreateDecorativeBox(root, $"ShuZhu_Center_{bTag}",
                new Vector3(0f, dafuTopY + shuZhuH * 0.5f, bayZ), new Vector3(0.22f, shuZhuH, 0.24f), mats["timber"]);

            if (hasExistingUpperBeam)
            {
                // 金柱上方短墩柱托住既有横梁
                CreateDecorativeBox(root, $"DunZhu_W_{bTag}",
                    new Vector3(-goldX, dafuTopY + shuZhuH * 0.5f, bayZ), new Vector3(0.22f, shuZhuH, 0.22f), mats["timber"]);
                CreateDecorativeBox(root, $"DunZhu_E_{bTag}",
                    new Vector3(+goldX, dafuTopY + shuZhuH * 0.5f, bayZ), new Vector3(0.22f, shuZhuH, 0.22f), mats["timber"]);

                BuildDiagonalTimberBrace(root, $"ChaShou_W_{bTag}",
                    new Vector3(-1.55f, 3.35f, bayZ), new Vector3(-0.08f, ridgeNodeY - 0.02f, bayZ),
                    0.13f, mats["timber"]);
                BuildDiagonalTimberBrace(root, $"ChaShou_E_{bTag}",
                    new Vector3(+1.55f, 3.35f, bayZ), new Vector3(+0.08f, ridgeNodeY - 0.02f, bayZ),
                    0.13f, mats["timber"]);
            }
            else
            {
                // Room 2：金柱敦柱 + 上层平梁 + 人字叉手完整抬梁屋架（顶不高于 Y=3.92）
                CreateDecorativeBox(root, $"DunZhu_W_{bTag}",
                    new Vector3(-goldX, dafuTopY + shuZhuH * 0.5f, bayZ), new Vector3(0.22f, shuZhuH, 0.22f), mats["timber"]);
                CreateDecorativeBox(root, $"DunZhu_E_{bTag}",
                    new Vector3(+goldX, dafuTopY + shuZhuH * 0.5f, bayZ), new Vector3(0.22f, shuZhuH, 0.22f), mats["timber"]);

                float pingLiangW = goldX * 1.15f;
                CreateDecorativeBox(root, $"PingLiang_{bTag}",
                    new Vector3(0f, 3.66f, bayZ), new Vector3(pingLiangW, 0.16f, 0.20f), mats["timber"]);

                BuildDiagonalTimberBrace(root, $"ChaShou_W_{bTag}",
                    new Vector3(-1.85f, 3.35f, bayZ), new Vector3(-0.08f, 3.86f, bayZ),
                    0.14f, mats["timber"]);
                BuildDiagonalTimberBrace(root, $"ChaShou_E_{bTag}",
                    new Vector3(+1.85f, 3.35f, bayZ), new Vector3(+0.08f, 3.86f, bayZ),
                    0.14f, mats["timber"]);
            }
        }

        static void BuildDiagonalTimberBrace(Transform root, string name, Vector3 pA, Vector3 pB, float thickness, Material mat)
        {
            Vector3 diff = pB - pA;
            float len = diff.magnitude;
            if (len < 0.05f) return;

            Vector3 dir = diff / len;
            Vector3 mid = 0.5f * (pA + pB);
            if (Mathf.Abs(dir.z) < 0.01f)
            {
                var go = CreateDecorativeBox(root, name, mid, new Vector3(len, thickness, thickness), mat);
                float angleZ = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                go.transform.localRotation = Quaternion.Euler(0f, 0f, angleZ);
            }
            else if (Mathf.Abs(dir.x) < 0.01f)
            {
                var go = CreateDecorativeBox(root, name, mid, new Vector3(thickness, thickness, len), mat);
                float angleX = -Mathf.Atan2(dir.y, dir.z) * Mathf.Rad2Deg;
                go.transform.localRotation = Quaternion.Euler(angleX, 0f, 0f);
            }
            else
            {
                var go = CreateDecorativeBox(root, name, mid, new Vector3(len, thickness, thickness), mat);
                go.transform.localRotation = Quaternion.FromToRotation(Vector3.right, dir);
            }
        }

        static Mesh GetOrCreateOctagonalShaftMesh()
        {
            Directory.CreateDirectory(Path.GetFullPath(Zone0MeshOutDir));
            string assetPath = Zone0MeshOutDir + "先秦八角立柱.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null) return existing;

            const int sides = 8;
            const float radius = 0.185f;
            var verts = new List<Vector3>(sides * 4);
            var norms = new List<Vector3>(sides * 4);
            var uvs = new List<Vector2>(sides * 4);
            var tris = new List<int>(sides * 6);

            for (int i = 0; i < sides; i++)
            {
                float a0 = (i + 0.5f) * Mathf.PI * 2f / sides;
                float a1 = (i + 1.5f) * Mathf.PI * 2f / sides;
                float x0 = Mathf.Cos(a0) * radius, z0 = Mathf.Sin(a0) * radius;
                float x1 = Mathf.Cos(a1) * radius, z1 = Mathf.Sin(a1) * radius;
                float am = 0.5f * (a0 + a1);
                var n = new Vector3(Mathf.Cos(am), 0f, Mathf.Sin(am));

                int v0 = verts.Count;
                verts.Add(new Vector3(x0, -0.5f, z0));
                verts.Add(new Vector3(x1, -0.5f, z1));
                verts.Add(new Vector3(x1, +0.5f, z1));
                verts.Add(new Vector3(x0, +0.5f, z0));
                for (int k = 0; k < 4; k++) norms.Add(n);
                uvs.Add(new Vector2((float)i / sides, 0f));
                uvs.Add(new Vector2((float)(i + 1) / sides, 0f));
                uvs.Add(new Vector2((float)(i + 1) / sides, 1f));
                uvs.Add(new Vector2((float)i / sides, 1f));

                tris.Add(v0); tris.Add(v0 + 2); tris.Add(v0 + 1);
                tris.Add(v0); tris.Add(v0 + 3); tris.Add(v0 + 2);
            }

            var mesh = new Mesh { name = "PreQinOctagonalShaft" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            AssetDatabase.CreateAsset(mesh, assetPath);
            return AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        }

        static void BuildZone0SleepingAlcove(Transform enclosure, Dictionary<string, Material> mats, StringBuilder sb)
        {
            var alcove = new GameObject("Zone0_SleepingAlcove").transform;
            alcove.SetParent(enclosure, false);

            // 1) 西次间编织草筵地席（置于新铺次间榆木微台 top Y_local=-0.015f/Y_world=+0.035m 之上，顶面 Y_world=+0.043m，严格停在 Z=-0.45 以南避开柱础）
            var reedMat = GetOrCreatePreQinReedMaterial(mats["lime"]);
            CreateDecorativeBox(alcove, "Alcove_WovenReedMat",
                new Vector3(-4.62f, -0.011f, -1.585f), new Vector3(2.80f, 0.008f, 2.27f), reedMat);

            // 2) 素木三折屏风（扆）：置于 WakeCot 东北、金柱 (-3.55, 0.00) 北侧西次间木板上 (X <= -3.76，Z >= +0.47)
            var screenRoot = new GameObject("Alcove_ThreeFoldScreen").transform;
            screenRoot.SetParent(alcove, false);
            float floorY = -0.015f;

            void BuildScreenLeaf(string leafName, Vector3 localCenter, float yawDeg, float width, bool hingeLeft, bool hingeRight)
            {
                var leaf = new GameObject(leafName).transform;
                leaf.SetParent(screenRoot, false);
                leaf.localPosition = new Vector3(localCenter.x, floorY, localCenter.z);
                leaf.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

                const float h = 1.65f;
                const float stileW = 0.045f;
                const float frameT = 0.036f;
                float halfW = width * 0.5f;

                // 素麻夯灰心板
                CreateDecorativeBox(leaf, "Panel",
                    new Vector3(0f, h * 0.5f + 0.04f, 0f), new Vector3(width - stileW * 1.4f, h - 0.18f, 0.016f), mats["lime"]);
                // 左右素木立框 + 上下横枨 + 矮足
                CreateDecorativeBox(leaf, "Stile_L",
                    new Vector3(-halfW + stileW * 0.5f, h * 0.5f, 0f), new Vector3(stileW, h, frameT), mats["timber"]);
                CreateDecorativeBox(leaf, "Stile_R",
                    new Vector3(+halfW - stileW * 0.5f, h * 0.5f, 0f), new Vector3(stileW, h, frameT), mats["timber"]);
                CreateDecorativeBox(leaf, "Rail_Top",
                    new Vector3(0f, h - 0.03f, 0f), new Vector3(width, 0.06f, frameT), mats["timber"]);
                CreateDecorativeBox(leaf, "Rail_Bot",
                    new Vector3(0f, 0.11f, 0f), new Vector3(width, 0.055f, frameT), mats["timber"]);
                CreateDecorativeBox(leaf, "Rail_Mid",
                    new Vector3(0f, 0.42f, 0f), new Vector3(width - stileW, 0.032f, 0.024f), mats["timber"]);

                // 极小青铜合页角件（仅设于左右折叠接缝处）
                if (hingeLeft)
                {
                    CreateDecorativeBox(leaf, "Hinge_L_Top",
                        new Vector3(-halfW + 0.008f, h - 0.18f, 0f), new Vector3(0.024f, 0.045f, frameT + 0.004f), mats["bronze"]);
                    CreateDecorativeBox(leaf, "Hinge_L_Bot",
                        new Vector3(-halfW + 0.008f, 0.28f, 0f), new Vector3(0.024f, 0.045f, frameT + 0.004f), mats["bronze"]);
                }
                if (hingeRight)
                {
                    CreateDecorativeBox(leaf, "Hinge_R_Top",
                        new Vector3(+halfW - 0.008f, h - 0.18f, 0f), new Vector3(0.024f, 0.045f, frameT + 0.004f), mats["bronze"]);
                    CreateDecorativeBox(leaf, "Hinge_R_Bot",
                        new Vector3(+halfW - 0.008f, 0.28f, 0f), new Vector3(0.024f, 0.045f, frameT + 0.004f), mats["bronze"]);
                }

                var col = leaf.gameObject.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, h * 0.5f, 0f);
                col.size = new Vector3(width, h, 0.08f);
            }

            BuildScreenLeaf("Leaf_Center", new Vector3(-4.72f, 0f, 0.76f), 0f, 0.76f, hingeLeft: true, hingeRight: true);
            BuildScreenLeaf("Leaf_West", new Vector3(-5.388f, 0f, 0.620f), -26f, 0.64f, hingeLeft: false, hingeRight: false);
            BuildScreenLeaf("Leaf_East", new Vector3(-4.052f, 0f, 0.620f), +26f, 0.64f, hingeLeft: false, hingeRight: false);

            sb.AppendLine("Zone 0 Sleeping Alcove: Woven reed mat (X=-6.02..-3.22, Z=-2.72..-0.45) + 3-fold Pre-Qin screen (X=-5.68..-3.77, Z=0.48..0.76, H=1.65m).");
        }

        static Material GetOrCreatePreQinReedMaterial(Material limeBase)
        {
            Directory.CreateDirectory(Path.GetFullPath(Zone0MeshOutDir));
            const string ReedMatPath = Zone0MeshOutDir + "先秦芦苇席.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(ReedMatPath);
            if (mat == null)
            {
                mat = new Material(limeBase);
                mat.name = "PreQinReedMat";
                AssetDatabase.CreateAsset(mat, ReedMatPath);
            }
            mat.SetColor("_BaseColor", new Color(0.76f, 0.66f, 0.42f, 1f));
            mat.SetFloat("_Smoothness", 0.08f);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.45f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material GetOrCreatePreQinHempCurtainMaterial(Material limeBase)
        {
            Directory.CreateDirectory(Path.GetFullPath(Zone0MeshOutDir));
            const string HempMatPath = Zone0MeshOutDir + "先秦素麻悬帷.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(HempMatPath);
            if (mat == null)
            {
                mat = new Material(limeBase);
                mat.name = "PreQinHempCurtain";
                AssetDatabase.CreateAsset(mat, HempMatPath);
            }
            mat.SetColor("_BaseColor", new Color(0.812f, 0.780f, 0.714f, 1f)); // #CFC7B6 素麻本色
            mat.SetFloat("_Smoothness", 0.05f);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.35f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void BuildZone0FloorDifferentiation(Transform enclosure, Dictionary<string, Material> mats, StringBuilder sb)
        {
            var floorGrp = new GameObject("Zone0_FloorDifferentiation").transform;
            floorGrp.SetParent(enclosure, false);

            // 1) 左右次间烟熏榆木地板微台（top Y_local = -0.015 -> Y_world = +0.035m，+1.5cm 于中明间青石地，无碰撞体防绊脚）
            // 配沿金柱轴线贯通的青灰石过门石条（top Y_local = -0.015）
            void BuildGalleryFloorWing(string tag, float minX, float maxX, float minZ, float maxZ)
            {
                float lenZ = maxZ - minZ;
                float cz = 0.5f * (minZ + maxZ);
                float cx = 0.5f * (minX + maxX);
                CreateDecorativeBox(floorGrp, $"TimberDeck_{tag}",
                    new Vector3(cx, -0.025f, cz), new Vector3(maxX - minX, 0.020f, lenZ), mats["timber"]);
            }

            // Room 1 次间木台 + X=±3.55 过门石条
            BuildGalleryFloorWing("R1_W", -6.28f, -3.72f, -2.86f, 10.02f);
            BuildGalleryFloorWing("R1_E", +3.72f, +6.28f, -2.86f, 10.02f);
            CreateDecorativeBox(floorGrp, "StoneCurb_R1_W", new Vector3(-3.55f, -0.025f, 3.58f), new Vector3(0.34f, 0.020f, 12.88f), mats["stone"]);
            CreateDecorativeBox(floorGrp, "StoneCurb_R1_E", new Vector3(+3.55f, -0.025f, 3.58f), new Vector3(0.34f, 0.020f, 12.88f), mats["stone"]);

            // Room 2 次间木台 + X=±3.90 过门石条
            BuildGalleryFloorWing("R2_W", -7.18f, -4.07f, 17.92f, 34.22f);
            BuildGalleryFloorWing("R2_E", +4.07f, +7.18f, 17.92f, 34.22f);
            CreateDecorativeBox(floorGrp, "StoneCurb_R2_W", new Vector3(-3.90f, -0.025f, 26.07f), new Vector3(0.34f, 0.020f, 16.30f), mats["stone"]);
            CreateDecorativeBox(floorGrp, "StoneCurb_R2_E", new Vector3(+3.90f, -0.025f, 26.07f), new Vector3(0.34f, 0.020f, 16.30f), mats["stone"]);

            // 2) 明间《考工律度》中轴青铜标尺嵌线（石底托 top -0.027 -> +0.023m；青铜律度尺与刻度 top -0.0255 -> +0.0245m，零 Z-fighting）
            void BuildAxisRule(string tag, float minLocalZ, float maxLocalZ, float[] majorStationsZ)
            {
                float len = maxLocalZ - minLocalZ;
                float cz = 0.5f * (minLocalZ + maxLocalZ);
                CreateDecorativeBox(floorGrp, $"AxisStoneRunner_{tag}",
                    new Vector3(0f, -0.030f, cz), new Vector3(0.34f, 0.006f, len), mats["stone"]);
                CreateDecorativeBox(floorGrp, $"AxisBronzeLine_{tag}",
                    new Vector3(0f, -0.0285f, cz), new Vector3(0.065f, 0.006f, len - 0.12f), mats["bronze"]);

                int tickIdx = 0;
                for (float z = minLocalZ + 0.4f; z <= maxLocalZ - 0.3f; z += 1.0f)
                {
                    bool major = false;
                    foreach (float ms in majorStationsZ)
                        if (Mathf.Abs(z - ms) < 0.45f) { major = true; break; }
                    float tickW = major ? 0.66f : 0.44f;
                    float tickZ = major ? 0.048f : 0.030f;
                    CreateDecorativeBox(floorGrp, $"AxisTick_{tag}_{tickIdx++}",
                        new Vector3(0f, -0.0285f, z), new Vector3(tickW, 0.006f, tickZ), mats["bronze"]);
                }
            }

            // Room 1 world Z=-2.2..+9.2 => local Z=-2.0..+9.4；Room 2 world Z=18.2..33.4 => local Z=18.4..33.6
            BuildAxisRule("R1", -2.0f, 9.4f, new[] { 0.0f, 4.0f, 8.0f });
            BuildAxisRule("R2", 18.4f, 33.6f, new[] { 20.0f, 24.0f, 28.0f, 32.0f });

            // 白石记号 (-0.90, Z_world=1.05 -> Z_local=1.25) 周围嵌入方正青石与青铜角钉框
            const float mx = -0.90f, mz = 1.25f, half = 0.40f;
            CreateDecorativeBox(floorGrp, "WhiteMarkFrame_N", new Vector3(mx, -0.030f, mz + half), new Vector3(0.86f, 0.006f, 0.06f), mats["stone"]);
            CreateDecorativeBox(floorGrp, "WhiteMarkFrame_S", new Vector3(mx, -0.030f, mz - half), new Vector3(0.86f, 0.006f, 0.06f), mats["stone"]);
            CreateDecorativeBox(floorGrp, "WhiteMarkFrame_W", new Vector3(mx - half, -0.030f, mz), new Vector3(0.06f, 0.006f, 0.80f), mats["stone"]);
            CreateDecorativeBox(floorGrp, "WhiteMarkFrame_E", new Vector3(mx + half, -0.030f, mz), new Vector3(0.06f, 0.006f, 0.80f), mats["stone"]);
            CreateDecorativeBox(floorGrp, "WhiteMarkPin_NW", new Vector3(mx - half, -0.0285f, mz + half), new Vector3(0.07f, 0.006f, 0.07f), mats["bronze"]);
            CreateDecorativeBox(floorGrp, "WhiteMarkPin_NE", new Vector3(mx + half, -0.0285f, mz + half), new Vector3(0.07f, 0.006f, 0.07f), mats["bronze"]);
            CreateDecorativeBox(floorGrp, "WhiteMarkPin_SW", new Vector3(mx - half, -0.0285f, mz - half), new Vector3(0.07f, 0.006f, 0.07f), mats["bronze"]);
            CreateDecorativeBox(floorGrp, "WhiteMarkPin_SE", new Vector3(mx + half, -0.0285f, mz - half), new Vector3(0.07f, 0.006f, 0.07f), mats["bronze"]);

            sb.AppendLine("Zone 0 Floor Differentiation: Timber side-bay micro-decks (top +0.035m) + stone curbs + central bronze Kaogong rule inlay (+0.0245m).");
        }

        static void BuildZone0BayDividersAndTextiles(Transform enclosure, Dictionary<string, Material> mats, StringBuilder sb)
        {
            var divGrp = new GameObject("Zone0_BayDividersAndTextiles").transform;
            divGrp.SetParent(enclosure, false);
            var hempMat = GetOrCreatePreQinHempCurtainMaterial(mats["lime"]);

            // 1) Room 1 西次间寝域：素麻半帷（挂于 X=-3.55, Z=-2.84..-0.38 顺枋下，向北束拢于 Z=-0.35，Z=-2.45..-0.80 完全畅通出入）
            var curtainGrp = new GameObject("Alcove_HempCurtain").transform;
            curtainGrp.SetParent(divGrp, false);
            const float cx = -3.55f;
            CreateDecorativeBox(curtainGrp, "CurtainRod", new Vector3(cx, 2.94f, -1.61f), new Vector3(0.042f, 0.042f, 2.48f), mats["timber"]);
            CreateDecorativeBox(curtainGrp, "RodCap_S", new Vector3(cx, 2.94f, -2.85f), new Vector3(0.056f, 0.056f, 0.04f), mats["bronze"]);
            CreateDecorativeBox(curtainGrp, "RodCap_N", new Vector3(cx, 2.94f, -0.37f), new Vector3(0.056f, 0.056f, 0.04f), mats["bronze"]);

            // 上部整幅素麻帷幔檐（Y=2.36..2.92，微折褶波浪）
            const int valancePleats = 8;
            float vStart = -2.80f, vEnd = -0.40f, vStep = (vEnd - vStart) / valancePleats;
            for (int i = 0; i < valancePleats; i++)
            {
                float pz = vStart + (i + 0.5f) * vStep;
                float pxOff = (i % 2 == 0) ? -0.012f : +0.012f;
                CreateDecorativeBox(curtainGrp, $"ValancePleat_{i}",
                    new Vector3(cx + pxOff, 2.64f, pz), new Vector3(0.022f, 0.54f, vStep * 0.94f), hempMat);
                CreateDecorativeBox(curtainGrp, $"RodRing_{i}",
                    new Vector3(cx, 2.94f, pz), new Vector3(0.054f, 0.054f, 0.018f), mats["bronze"]);
            }

            // 北侧束拢半帷（上部 Z=-0.76..-0.38 向 Z=-0.46 束腰于 Y=1.26 青铜束带环，下摆自然微散）
            CreateDecorativeBox(curtainGrp, "GatheredDrape_UpperOuter",
                new Vector3(cx - 0.01f, 1.84f, -0.58f), new Vector3(0.032f, 1.12f, 0.42f), hempMat);
            CreateDecorativeBox(curtainGrp, "GatheredDrape_UpperInner",
                new Vector3(cx + 0.015f, 1.84f, -0.48f), new Vector3(0.028f, 1.12f, 0.24f), hempMat);
            CreateDecorativeBox(curtainGrp, "GatheredDrape_TieBronze",
                new Vector3(cx, 1.26f, -0.48f), new Vector3(0.075f, 0.06f, 0.24f), mats["bronze"]);
            CreateDecorativeBox(curtainGrp, "GatheredDrape_LowerOuter",
                new Vector3(cx - 0.01f, 0.64f, -0.51f), new Vector3(0.034f, 1.24f, 0.30f), hempMat);
            CreateDecorativeBox(curtainGrp, "GatheredDrape_LowerInner",
                new Vector3(cx + 0.016f, 0.64f, -0.43f), new Vector3(0.026f, 1.24f, 0.16f), hempMat);

            // 南端壁畔垂幅收边（不挡走道）
            CreateDecorativeBox(curtainGrp, "SouthEdgeDrape",
                new Vector3(cx - 0.01f, 1.18f, -2.68f), new Vector3(0.028f, 2.34f, 0.26f), hempMat);

            // 2) 考工素幡（夹挂于校靶内闸 Z=8 及试炼室外门 Z=32 两侧金柱靠次间一侧，底缘 Y >= 1.62m > 1.55m）
            void BuildGateBanner(string bName, float colX, float colZ, int sideSign)
            {
                var bg = new GameObject(bName).transform;
                bg.SetParent(divGrp, false);
                float bx = colX + sideSign * 0.36f;
                CreateDecorativeBox(bg, "ArmBracket", new Vector3(colX + sideSign * 0.22f, 2.94f, colZ), new Vector3(0.36f, 0.035f, 0.035f), mats["bronze"]);
                CreateDecorativeBox(bg, "TopDowel", new Vector3(bx, 2.90f, colZ), new Vector3(0.44f, 0.032f, 0.032f), mats["timber"]);
                CreateDecorativeBox(bg, "BotDowel", new Vector3(bx, 1.64f, colZ), new Vector3(0.42f, 0.030f, 0.030f), mats["timber"]);
                CreateDecorativeBox(bg, "TopCap_L", new Vector3(bx - 0.23f, 2.90f, colZ), new Vector3(0.035f, 0.042f, 0.042f), mats["bronze"]);
                CreateDecorativeBox(bg, "TopCap_R", new Vector3(bx + 0.23f, 2.90f, colZ), new Vector3(0.035f, 0.042f, 0.042f), mats["bronze"]);
                CreateDecorativeBox(bg, "BotCap_L", new Vector3(bx - 0.22f, 1.64f, colZ), new Vector3(0.032f, 0.040f, 0.040f), mats["bronze"]);
                CreateDecorativeBox(bg, "BotCap_R", new Vector3(bx + 0.22f, 1.64f, colZ), new Vector3(0.032f, 0.040f, 0.040f), mats["bronze"]);
                CreateDecorativeBox(bg, "HempCloth", new Vector3(bx, 2.27f, colZ), new Vector3(0.34f, 1.24f, 0.016f), hempMat);
                CreateDecorativeBox(bg, "SlateBorder", new Vector3(bx, 2.27f, colZ), new Vector3(0.11f, 1.12f, 0.020f), mats["slate"]);
            }

            BuildGateBanner("Banner_R1Gate_W", -3.55f, 8.00f, -1);
            BuildGateBanner("Banner_R1Gate_E", +3.55f, 8.00f, +1);
            BuildGateBanner("Banner_R2Gate_W", -3.90f, 32.00f, -1);
            BuildGateBanner("Banner_R2Gate_E", +3.90f, 32.00f, +1);

            // 3) 柱间先秦寻杖栏楯（Y_world = 0.02..0.76m，横枨+素灰嵌板+宽距望柱，彻底取消密栅监狱栏感）与东侧考工博物矮架
            void BuildBayBalustrade(string tag, float railX, float minZ, float maxZ, bool withCurioRack)
            {
                float span = maxZ - minZ;
                float cz = 0.5f * (minZ + maxZ);
                var bg = new GameObject($"Balustrade_{tag}").transform;
                bg.SetParent(divGrp, false);
                bg.localPosition = new Vector3(railX, 0f, cz);

                // 青灰石地袱 + 上下榆木寻杖横枨 + 凹框素灰心板（无密集垂直铁栅）
                CreateDecorativeBox(bg, "StonePlinth", new Vector3(0f, 0.00f, 0f), new Vector3(0.20f, 0.06f, span), mats["stone"]);
                CreateDecorativeBox(bg, "BotRail", new Vector3(0f, 0.06f, 0f), new Vector3(0.14f, 0.06f, span), mats["timber"]);
                CreateDecorativeBox(bg, "TopHandrail", new Vector3(0f, 0.68f, 0f), new Vector3(0.16f, 0.06f, span), mats["timber"]);
                CreateDecorativeBox(bg, "RecessedDadoPanel", new Vector3(0f, 0.37f, 0f), new Vector3(0.032f, 0.56f, span - 0.06f), mats["lime"]);

                // 宽距望柱（约 1.1m 一柱）与端头青铜柱帽
                int panelDivs = Mathf.Max(2, Mathf.RoundToInt(span / 1.10f));
                float postStep = span / panelDivs;
                for (int i = 0; i <= panelDivs; i++)
                {
                    float pz = -span * 0.5f + i * postStep;
                    if (i == 0) pz += 0.05f;
                    if (i == panelDivs) pz -= 0.05f;
                    CreateDecorativeBox(bg, $"WangZhu_{i}", new Vector3(0f, 0.375f, pz), new Vector3(0.105f, 0.77f, 0.105f), mats["timber"]);
                    CreateDecorativeBox(bg, $"WangZhuCap_{i}", new Vector3(0f, 0.78f, pz), new Vector3(0.085f, 0.04f, 0.085f), mats["bronze"]);
                }

                if (withCurioRack)
                {
                    // 考工多宝陈设矮架（位于 R1_E_Mid 中段 Z=±0.92，Y_world = 0.76..1.63m，纯横向通透层板配少许器物，不挡光不似牢笼）
                    const float rackSpan = 1.84f;
                    CreateDecorativeBox(bg, "Curio_PostS", new Vector3(0f, 1.145f, -rackSpan * 0.5f), new Vector3(0.24f, 0.87f, 0.06f), mats["timber"]);
                    CreateDecorativeBox(bg, "Curio_PostM", new Vector3(0f, 1.145f, 0f), new Vector3(0.22f, 0.87f, 0.05f), mats["timber"]);
                    CreateDecorativeBox(bg, "Curio_PostN", new Vector3(0f, 1.145f, +rackSpan * 0.5f), new Vector3(0.24f, 0.87f, 0.06f), mats["timber"]);
                    CreateDecorativeBox(bg, "Curio_Shelf_Low", new Vector3(0f, 0.99f, 0f), new Vector3(0.26f, 0.042f, rackSpan + 0.06f), mats["timber"]);
                    CreateDecorativeBox(bg, "Curio_Shelf_Mid", new Vector3(0f, 1.29f, 0f), new Vector3(0.26f, 0.042f, rackSpan + 0.06f), mats["timber"]);
                    CreateDecorativeBox(bg, "Curio_Shelf_Top", new Vector3(0f, 1.57f, 0f), new Vector3(0.28f, 0.048f, rackSpan + 0.10f), mats["timber"]);

                    // 多宝架陈设小件（简牍卷轴、灰陶小盂、青铜矩尺）
                    for (int s = 0; s < 3; s++)
                    {
                        float sz = -0.64f + s * 0.13f;
                        CreateDecorativeBox(bg, $"Curio_Scroll_{s}", new Vector3(0f, 1.045f, sz), new Vector3(0.18f, 0.055f, 0.055f), mats["lime"]);
                        CreateDecorativeBox(bg, $"Curio_ScrollCap_{s}", new Vector3(-0.095f, 1.045f, sz), new Vector3(0.016f, 0.062f, 0.062f), mats["bronze"]);
                    }
                    CreateDecorativeBox(bg, "Curio_VesselA", new Vector3(0f, 1.38f, +0.46f), new Vector3(0.14f, 0.14f, 0.14f), mats["stone"]);
                    CreateDecorativeBox(bg, "Curio_VesselRimA", new Vector3(0f, 1.46f, +0.46f), new Vector3(0.11f, 0.03f, 0.11f), mats["bronze"]);
                    CreateDecorativeBox(bg, "Curio_BronzeRule", new Vector3(0f, 1.335f, -0.44f), new Vector3(0.04f, 0.03f, 0.54f), mats["bronze"]);
                    CreateDecorativeBox(bg, "Curio_TokenB", new Vector3(0f, 1.635f, +0.28f), new Vector3(0.12f, 0.08f, 0.12f), mats["slate"]);

                    var rackCol = bg.gameObject.AddComponent<BoxCollider>();
                    rackCol.center = new Vector3(0f, 1.15f, 0f);
                    rackCol.size = new Vector3(0.28f, 0.90f, rackSpan + 0.08f);
                }

                var col = bg.gameObject.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, 0.35f, 0f);
                col.size = new Vector3(0.20f, 0.74f, span);
            }

            // Room 1：西侧留空 Z=-2.9..0 与 Z=0..4；东侧留空 Z=-2.9..0；全改寻杖栏楯，仅东中跨设通透考工多宝矮架
            BuildBayBalustrade("R1_W_North", -3.55f, 4.38f, 7.62f, withCurioRack: false);
            BuildBayBalustrade("R1_E_Mid",   +3.55f, 0.38f, 3.62f, withCurioRack: true);
            BuildBayBalustrade("R1_E_North", +3.55f, 4.38f, 7.62f, withCurioRack: false);

            // Room 2：东西侧 Z=20..24 与 Z=28..32 设精致寻杖栏楯，中央 Z=24..28 及端跨全幅敞开
            BuildBayBalustrade("R2_W_South", -3.90f, 20.38f, 23.62f, withCurioRack: false);
            BuildBayBalustrade("R2_W_North", -3.90f, 28.38f, 31.62f, withCurioRack: false);
            BuildBayBalustrade("R2_E_South", +3.90f, 20.38f, 23.62f, withCurioRack: false);
            BuildBayBalustrade("R2_E_North", +3.90f, 28.38f, 31.62f, withCurioRack: false);

            sb.AppendLine("Zone 0 Dividers & Textiles: Alcove gathered hemp half-curtain, 4 gate Kaogong banners, 7 XunZhang balustrade bays + R1 East open curio shelf (zero jail bars).");
        }

        static void BuildZone0SideBayAccents(Transform enclosure, Dictionary<string, Material> mats, StringBuilder sb)
        {
            var accGrp = new GameObject("Zone0_SideBayAccents").transform;
            accGrp.SetParent(enclosure, false);

            // 1) 轻量化落地青铜豆灯（站立于次间木板微台 top Y_local=-0.015f，附带无阴影小暖光 point light）
            void BuildBronzeBeanLamp(string name, float localX, float localZ)
            {
                var lg = new GameObject(name).transform;
                lg.SetParent(accGrp, false);
                lg.localPosition = new Vector3(localX, -0.015f, localZ);

                CreateDecorativeBox(lg, "FootBase", new Vector3(0f, 0.025f, 0f), new Vector3(0.26f, 0.05f, 0.26f), mats["bronze"]);
                CreateDecorativeBox(lg, "Stem", new Vector3(0f, 0.49f, 0f), new Vector3(0.055f, 0.88f, 0.055f), mats["bronze"]);
                CreateDecorativeBox(lg, "Dish", new Vector3(0f, 0.955f, 0f), new Vector3(0.22f, 0.05f, 0.22f), mats["bronze"]);
                CreateDecorativeBox(lg, "FlameCup", new Vector3(0f, 1.00f, 0f), new Vector3(0.11f, 0.04f, 0.11f), mats["reserve"]);

                var ptGo = new GameObject("WarmPointLight");
                ptGo.transform.SetParent(lg, false);
                ptGo.transform.localPosition = new Vector3(0f, 1.14f, 0f);
                var l = ptGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1.0f, 0.72f, 0.42f, 1f);
                l.range = 3.2f;
                l.intensity = 0.55f;
                l.shadows = LightShadows.None;
            }

            BuildBronzeBeanLamp("Lamp_R1_AlcoveSW", -5.78f, -2.42f);
            BuildBronzeBeanLamp("Lamp_R1_EastCraft", +5.82f, +1.85f);
            BuildBronzeBeanLamp("Lamp_R2_WestPrep", -6.35f, +21.85f);
            BuildBronzeBeanLamp("Lamp_R2_EastGate", +6.35f, +30.15f);

            // 2) Room 1 东次间考工卷轴木架（靠东墙 |X|=5.95，Z=5.90，不挡过道）
            var rack = new GameObject("R1_East_KaogongScrollRack").transform;
            rack.SetParent(accGrp, false);
            rack.localPosition = new Vector3(5.96f, -0.015f, 5.90f);
            CreateDecorativeBox(rack, "Post_S", new Vector3(0f, 0.88f, -0.72f), new Vector3(0.07f, 1.76f, 0.07f), mats["timber"]);
            CreateDecorativeBox(rack, "Post_N", new Vector3(0f, 0.88f, +0.72f), new Vector3(0.07f, 1.76f, 0.07f), mats["timber"]);
            CreateDecorativeBox(rack, "Shelf_1", new Vector3(0f, 0.36f, 0f), new Vector3(0.32f, 0.04f, 1.48f), mats["timber"]);
            CreateDecorativeBox(rack, "Shelf_2", new Vector3(0f, 0.96f, 0f), new Vector3(0.32f, 0.04f, 1.48f), mats["timber"]);
            CreateDecorativeBox(rack, "Shelf_3", new Vector3(0f, 1.54f, 0f), new Vector3(0.32f, 0.04f, 1.48f), mats["timber"]);
            for (int i = 0; i < 4; i++)
            {
                float sz = -0.45f + i * 0.28f;
                CreateDecorativeBox(rack, $"ScrollRoll_{i}", new Vector3(-0.02f, 1.02f, sz), new Vector3(0.24f, 0.065f, 0.065f), mats["lime"]);
                CreateDecorativeBox(rack, $"ScrollCap_{i}", new Vector3(-0.145f, 1.02f, sz), new Vector3(0.02f, 0.072f, 0.072f), mats["bronze"]);
            }
            // 上层青铜曲尺装饰
            CreateDecorativeBox(rack, "KaogongRule_Long", new Vector3(-0.04f, 1.595f, -0.15f), new Vector3(0.04f, 0.03f, 0.62f), mats["bronze"]);
            CreateDecorativeBox(rack, "KaogongRule_Short", new Vector3(-0.04f, 1.69f, +0.14f), new Vector3(0.04f, 0.22f, 0.04f), mats["bronze"]);
            var rackCol = rack.gameObject.AddComponent<BoxCollider>();
            rackCol.center = new Vector3(0f, 0.88f, 0f);
            rackCol.size = new Vector3(0.38f, 1.76f, 1.54f);

            sb.AppendLine("Zone 0 Side-Bay Accents: 4 bronze bean lamps (warm 3.2m/0.55 lights) + R1 East Kaogong scroll/rule rack.");
        }

        static GameObject CreateDecorativeBox(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = CreateBox(parent, name, localPos, localScale, mat);
            if (go.TryGetComponent<BoxCollider>(out var col) && col)
                UnityEngine.Object.DestroyImmediate(col);
            return go;
        }

        static void BuildBayedPerimeterWallZ(Transform parent, Dictionary<string, Material> mats, string tag,
            float wallX, float[] colZs, bool[] clerestoryFlags, float roofEaveY)
        {
            float zStart = colZs[0];
            float zEnd = colZs[colZs.Length - 1];
            float totalLen = zEnd - zStart;
            float midZ = (zStart + zEnd) * 0.5f;

            // 单体连续墙体物理碰撞（杜绝玩家穿墙或卡柱缝）
            var colGo = new GameObject($"WallCollider_{tag}");
            colGo.transform.SetParent(parent, false);
            colGo.transform.localPosition = new Vector3(wallX, roofEaveY * 0.5f, midZ);
            var box = colGo.AddComponent<BoxCollider>();
            box.size = new Vector3(0.32f, roofEaveY + 0.10f, totalLen + 0.12f);

            // 1. 底部青灰石墙基裙（Y=-0.05..+1.00，压实地面杜绝草地/崖体渗漏）
            CreateDecorativeBox(parent, $"{tag}_StonePlinth", new Vector3(wallX, 0.475f, midZ), new Vector3(0.26f, 1.05f, totalLen + 0.06f), mats["wall"]);

            // 2. 烟熏榆木腰枋（Y=1.00..1.12）与上额枋（Y=2.82..2.96）
            CreateDecorativeBox(parent, $"{tag}_TimberSill", new Vector3(wallX, 1.06f, midZ), new Vector3(0.28f, 0.12f, totalLen + 0.08f), mats["timber"]);
            CreateDecorativeBox(parent, $"{tag}_TimberLintel", new Vector3(wallX, 2.89f, midZ), new Vector3(0.28f, 0.14f, totalLen + 0.08f), mats["timber"]);

            // 3. 逐跨夯土石灰墙与直棂高窗（人眼平视 1.12..2.08 全实墙，2.08..2.82 设直棂采光高窗）
            for (int b = 0; b < colZs.Length - 1; b++)
            {
                float za = colZs[b];
                float zb = colZs[b + 1];
                float span = zb - za;
                float bayMidZ = (za + zb) * 0.5f;

                if (b < clerestoryFlags.Length && clerestoryFlags[b] && span >= 2.6f)
                {
                    CreateDecorativeBox(parent, $"{tag}_Bay{b}_LimeLower", new Vector3(wallX, 1.60f, bayMidZ), new Vector3(0.24f, 0.96f, span + 0.04f), mats["lime"]);

                    float pierW = 0.65f;
                    float winW = span - pierW * 2f;
                    CreateDecorativeBox(parent, $"{tag}_Bay{b}_LimePierS", new Vector3(wallX, 2.45f, za + pierW * 0.5f), new Vector3(0.24f, 0.74f, pierW + 0.04f), mats["lime"]);
                    CreateDecorativeBox(parent, $"{tag}_Bay{b}_LimePierN", new Vector3(wallX, 2.45f, zb - pierW * 0.5f), new Vector3(0.24f, 0.74f, pierW + 0.04f), mats["lime"]);

                    CreateDecorativeBox(parent, $"{tag}_Bay{b}_WinSill", new Vector3(wallX, 2.115f, bayMidZ), new Vector3(0.26f, 0.07f, winW + 0.04f), mats["timber"]);
                    CreateDecorativeBox(parent, $"{tag}_Bay{b}_WinHead", new Vector3(wallX, 2.785f, bayMidZ), new Vector3(0.26f, 0.07f, winW + 0.04f), mats["timber"]);

                    const int mullions = 7;
                    for (int m = 0; m < mullions; m++)
                    {
                        float mz = Mathf.Lerp(za + pierW + 0.18f, zb - pierW - 0.18f, m / (float)(mullions - 1));
                        CreateDecorativeBox(parent, $"{tag}_Bay{b}_Mullion{m}", new Vector3(wallX, 2.45f, mz), new Vector3(0.10f, 0.60f, 0.07f), mats["timber"]);
                    }
                }
                else
                {
                    CreateDecorativeBox(parent, $"{tag}_Bay{b}_LimeSolid", new Vector3(wallX, 1.97f, bayMidZ), new Vector3(0.24f, 1.70f, span + 0.04f), mats["lime"]);
                }
            }

            // 4. 上檐封墙（Y=2.96..roofEaveY）与挑檐木枋
            float friezeH = Mathf.Max(0.20f, roofEaveY - 2.96f);
            CreateDecorativeBox(parent, $"{tag}_UpperFrieze", new Vector3(wallX, 2.96f + friezeH * 0.5f, midZ), new Vector3(0.24f, friezeH, totalLen + 0.06f), mats["lime"]);
            CreateDecorativeBox(parent, $"{tag}_EavesPlate", new Vector3(wallX, roofEaveY - 0.07f, midZ), new Vector3(0.28f, 0.14f, totalLen + 0.08f), mats["timber"]);
        }

        static void AddFriezeX(Transform parent, Dictionary<string, Material> mats, string name,
            float centerZ, float minX, float maxX, float botY, float topY)
        {
            float w = maxX - minX;
            float h = topY - botY;
            if (w <= 0.05f || h <= 0.05f) return;
            CreateDecorativeBox(parent, name, new Vector3((minX + maxX) * 0.5f, (botY + topY) * 0.5f, centerZ), new Vector3(w, h, 0.28f), mats["lime"]);
            CreateDecorativeBox(parent, name + "_Plate", new Vector3((minX + maxX) * 0.5f, topY - 0.07f, centerZ), new Vector3(w + 0.04f, 0.14f, 0.30f), mats["timber"]);
        }

        static void AddFriezeZ(Transform parent, Dictionary<string, Material> mats, string name,
            float centerX, float minZ, float maxZ, float botY, float topY)
        {
            float l = maxZ - minZ;
            float h = topY - botY;
            if (l <= 0.05f || h <= 0.05f) return;
            CreateDecorativeBox(parent, name, new Vector3(centerX, (botY + topY) * 0.5f, (minZ + maxZ) * 0.5f), new Vector3(0.26f, h, l), mats["lime"]);
            CreateDecorativeBox(parent, name + "_Plate", new Vector3(centerX, topY - 0.07f, (minZ + maxZ) * 0.5f), new Vector3(0.28f, 0.14f, l + 0.04f), mats["timber"]);
        }

        static void CreateGableWall(Transform parent, Dictionary<string, Material> mats, string meshName,
            float centerZ, float baseY, float halfWidth, float peakHeight)
        {
            const string MeshOutDir = "Assets/Art/Models/建筑/三进二期白盒/序章大厅网格/";
            Directory.CreateDirectory(MeshOutDir);
            const float halfT = 0.12f;
            const float tile = 1.80f;

            var verts = new Vector3[]
            {
                // Front (-Z) & Back (+Z) triangle faces + 2 sloped sides + bottom
                new(-halfWidth, 0f, -halfT), new(0f, peakHeight, -halfT), new(halfWidth, 0f, -halfT),
                new(halfWidth, 0f, +halfT),  new(0f, peakHeight, +halfT), new(-halfWidth, 0f, +halfT),
                // Left slope quad
                new(-halfWidth, 0f, +halfT), new(0f, peakHeight, +halfT), new(0f, peakHeight, -halfT), new(-halfWidth, 0f, -halfT),
                // Right slope quad
                new(0f, peakHeight, -halfT), new(0f, peakHeight, +halfT), new(halfWidth, 0f, +halfT), new(halfWidth, 0f, -halfT),
            };
            var norms = new Vector3[]
            {
                Vector3.back, Vector3.back, Vector3.back,
                Vector3.forward, Vector3.forward, Vector3.forward,
                new Vector3(-peakHeight, halfWidth, 0f).normalized, new Vector3(-peakHeight, halfWidth, 0f).normalized,
                new Vector3(-peakHeight, halfWidth, 0f).normalized, new Vector3(-peakHeight, halfWidth, 0f).normalized,
                new Vector3(peakHeight, halfWidth, 0f).normalized, new Vector3(peakHeight, halfWidth, 0f).normalized,
                new Vector3(peakHeight, halfWidth, 0f).normalized, new Vector3(peakHeight, halfWidth, 0f).normalized,
            };
            var uvs = new Vector2[verts.Length];
            for (int i = 0; i < 6; i++)
                uvs[i] = new Vector2((verts[i].x + halfWidth) / tile, verts[i].y / tile);
            for (int i = 6; i < verts.Length; i++)
                uvs[i] = new Vector2((verts[i].z + halfT) / tile, verts[i].y / tile);

            int[] tris =
            {
                0, 1, 2,
                3, 4, 5,
                6, 7, 8, 6, 8, 9,
                10, 11, 12, 10, 12, 13
            };

            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();

            string assetPath = MeshOutDir + meshName + ".asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(assetPath) != null)
                AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(mesh, assetPath);

            var go = new GameObject(meshName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, baseY, centerZ);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mats["lime"];
        }

        // ==================================================================
        // 5. 一进 · 空置①垂锤杆秤台 + 空置②西图籍室 + 空置③东近战台A + 高架飞渠下穿（Z = 34 .. 62 m, Y = 0.0m）
        // ==================================================================
        static void BuildFirstJin(Transform parent, Dictionary<string, Material> mats, StringBuilder sb)
        {
            // 中央轴向石板大道 (6m宽, Top = +0.03m, 从 Z=39.0 接续，零高差接续关外迎庭石坪)
            CreateBox(parent, "一进中轴大道 (Top=+0.03m, 6×22.6m)", new Vector3(0f, 0.00f, 50.3f), new Vector3(6.0f, 0.06f, 22.6f), mats["stone"]);

            // 东向穿渠石板通道 (Top=+0.03m, X=+3.0..+19.4 无共面重叠)：从一进东院穿过高架飞渠底(净高3.5m)直入空置③近战东台A阶前
            CreateBox(parent, "一进东向穿飞渠平路_通空置③ (Top=+0.03m)", new Vector3(11.2f, 0.00f, 48.0f), new Vector3(16.4f, 0.06f, 4.4f), mats["stone"]);

            // 空置 ①：一进广场物理校准热身台 Hero_PlumbScalePlinth（VR 人体工学腰高台面 ~0.85m, 宽 1.54m × 深 1.00m）
            CreateBox(parent, "Empty1_Plinth_SteppedBase", new Vector3(0f, 0.17f, 40.5f), new Vector3(1.72f, 0.28f, 1.14f), mats["slate"]);
            var plumbGo = PlaceHeroAsset(HeroPlumbScalePath, parent, "Empty1_Hero_PlumbScalePlinth", "Hero_PlumbScalePlinth",
                new Vector3(0f, 0.31f, 40.5f), Quaternion.Euler(0f, 180f, 0f), 1.54f, isLengthZ: true, mats["stone"], sb);
            WirePlumbAndScale(plumbGo);

            // 外围一进院墙（东西线在 X = ±34；西南 X=-33..-15 改为低矮雕花石栏视廊望向 GB09 塌断旧道）
            TileWallZ(parent, "一进西院墙_北段", -34.0f, 35.0f, 61.0f, 0.0f, 1.45f, mats);
            TileWallZ(parent, "一进东院墙", 34.0f, 35.0f, 61.0f, 0.0f, 1.45f, mats);
            TileWallX(parent, "一进南左护墙_近门段", -15.0f, -9.0f, 34.5f, 0.0f, 1.3f, mats);
            PlacePrefab(WallEndPath, parent, "一进南左护墙端柱_东", new Vector3(-15.0f, 0.0f, 34.5f), Quaternion.identity, new Vector3(1f, 1.3f, 1f));
            PlacePrefab(WallEndPath, parent, "一进南左护墙端柱_西", new Vector3(-33.0f, 0.0f, 34.5f), Quaternion.identity, new Vector3(1f, 1.3f, 1f));
            BuildStoneParapetX(parent, mats, "一进南左观断道石栏_VistaRailing", -32.8f, -15.2f, 34.5f, 0.0f);
            var brokenRoadGuard = CreateBox(parent, "一进南左观断道防越界屏障", new Vector3(-24.0f, 0.78f, 34.5f), new Vector3(17.8f, 1.56f, 0.40f), mats["slate"]);
            if (brokenRoadGuard.TryGetComponent<MeshRenderer>(out var brgMr) && brgMr) brgMr.enabled = false;
            TileWallX(parent, "一进南右护墙", 9.0f, 14.2f, 34.5f, 0.0f, 1.3f, mats);
            TileWallX(parent, "一进南右护墙_水渠东", 17.4f, 33.0f, 34.5f, 0.0f, 1.3f, mats);
            CreateBox(parent, "一进南水口过水石券楣", new Vector3(15.8f, 4.85f, 34.5f), new Vector3(3.6f, 1.1f, 0.9f), mats["wall"]);

            // 空置 ②：一进西厢 · 考工图籍室（11×15m 敞口柱廊面东, 台面 Y=+0.40m）+ 接引铺装与青灰石台阶/平滑缓坡
            BuildPitchedSideHall(parent, mats, "Empty2_West_LoreLibraryRoom",
                new Vector3(-24f, 0.0f, 48f), 11f, 15f, 0.35f, faceEast: true);
            CreateBox(parent, "Empty2_图籍室阶前铺装连接 (Top=+0.015m)", new Vector3(-16.6f, -0.015f, 46.35f), new Vector3(1.2f, 0.06f, 4.4f), mats["paving"]);
            BuildStoneStairsWithSmoothRamp(parent, mats, "Empty2_图籍室石阶与无障碍坡道",
                new Vector3(-16.2f, 0.015f, 46.35f), new Vector3(-18.55f, 0.40f, 46.35f), 3.6f, stepCount: 3);
            BuildInteractiveLecternAndBook(parent, mats, new Vector3(-22.2f, 0.40f, 48.0f), 90f, sb);
            CreateBox(parent, "图籍室简牍书架_北", new Vector3(-26.8f, 1.25f, 52.0f), new Vector3(0.9f, 1.7f, 2.8f), mats["timber"]);
            CreateBox(parent, "图籍室简牍书架_南", new Vector3(-26.8f, 1.25f, 44.0f), new Vector3(0.9f, 1.7f, 2.8f), mats["timber"]);

            // 西南接引院前主视觉：Hero_TimberTransportCart @ (-15.5, 0.015, 41.5) 略微内倾面向中庭
            var yardCart = PlaceHeroAsset(HeroTimberCartPath, parent, "Hero_TimberTransportCart_Yard", "Hero_TimberTransportCart",
                new Vector3(-15.5f, 0.015f, 41.5f), Quaternion.Euler(0f, 32f, 0f), 3.2f, isLengthZ: true, mats["bronze"], sb);
            if (yardCart)
            {
                var cartBounds = ComputeWorldBounds(yardCart, out _);
                if (cartBounds.size.sqrMagnitude > 0.01f)
                {
                    var colGo = new GameObject("TimberCart_SolidCollider");
                    colGo.transform.SetParent(yardCart.transform, false);
                    colGo.transform.position = cartBounds.center;
                    colGo.transform.rotation = yardCart.transform.rotation;
                    var box = colGo.AddComponent<BoxCollider>();
                    Vector3 lossy = colGo.transform.lossyScale;
                    box.size = new Vector3(
                        Mathf.Max(0.4f, cartBounds.size.x * 0.86f) / Mathf.Max(0.05f, Mathf.Abs(lossy.x)),
                        Mathf.Max(0.6f, cartBounds.size.y) / Mathf.Max(0.05f, Mathf.Abs(lossy.y)),
                        Mathf.Max(0.4f, cartBounds.size.z * 0.86f) / Mathf.Max(0.05f, Mathf.Abs(lossy.z)));
                }
            }

            // 空置 ③：东侧近战练兵平台 A (12×16m @ X=+26.5, Z=48, 西缘留口 + 青灰石台阶/平滑缓坡)
            var arenaA = BuildArenaPad(parent, mats, "Empty3_EastPlatformA_Pad",
                new Vector3(26.5f, 0.0f, 48f), 12f, 16f, westGapZCenters: new[] { 0f }, westGapWidth: 3.8f);
            BuildStoneStairsWithSmoothRamp(parent, mats, "Empty3_东台A石阶与无障碍坡道",
                new Vector3(19.35f, 0.030f, 48.0f), new Vector3(20.58f, 0.160f, 48.0f), 3.4f, stepCount: 2);
            CreateBox(arenaA, "EnemySpawn_Melee01_FloorRing", new Vector3(-2.0f, 0.17f, -3.5f), new Vector3(1.6f, 0.04f, 1.6f), mats["bronze"]);
            CreateBox(arenaA, "EnemySpawn_Melee02_FloorRing", new Vector3(2.2f, 0.17f, 2.0f), new Vector3(1.6f, 0.04f, 1.6f), mats["bronze"]);
            WireCourtyardCombatEncounter(arenaA, "Empty3_EastA", new Vector3(12.2f, 4.2f, 16.2f), new[]
            {
                ("canjiou", "EnemySpawn_EastA_Melee01", new Vector3(-2.0f, 0.16f, -3.5f), -110f, new Vector3(-2.0f, 0.16f, -5.2f), new Vector3(-2.0f, 0.16f, 1.5f)),
                ("canjiou", "EnemySpawn_EastA_Melee02", new Vector3(2.2f, 0.16f, 2.0f),  -145f, new Vector3(2.2f, 0.16f, -2.5f),  new Vector3(2.2f, 0.16f, 3.6f)),
            });
            var rationsChest = PlaceHeroAsset(HeroRationsChestPath, arenaA, "RewardChest_EastA_Rations", "Hero_RationsRewardChest",
                new Vector3(0f, 0.16f, 5.8f), Quaternion.Euler(0f, 180f, 0f), 1.50f, isLengthZ: true, mats["bronze"], sb);
            WireRationsChest(rationsChest);

            // 一进北缘分隔墙与中央仪门（Z = 62m，东段在 X=+14.2..+17.4 留出高架飞渠水口并设过水石券楣）
            TileWallX(parent, "一进二进分隔墙_西段", -33.5f, -5.0f, 62.0f, 0.90f, 1.35f, mats);
            TileWallX(parent, "一进二进分隔墙_东内段", 5.0f, 14.2f, 62.0f, 0.90f, 1.35f, mats);
            TileWallX(parent, "一进二进分隔墙_东外段", 17.4f, 33.5f, 62.0f, 0.90f, 1.35f, mats);
            CreateBox(parent, "二门过飞渠石券顶楣 (Z=62)", new Vector3(15.8f, 4.45f, 62.0f), new Vector3(3.6f, 0.85f, 0.95f), mats["wall"]);

            PlacePrefab(GatehousePath, parent, "二进仪门 · CourtGatehouse",
                new Vector3(0f, 0.90f, 62.6f), Quaternion.identity, new Vector3(1.22f, 1.15f, 1.15f));

            // GB03 9.09° 宽石阶抬升模块 @ Z=60.5：挂载平滑隐形坡道碰撞体消除台阶卡顿 + 两侧零突起 7.9° 无障碍缓坡
            var gb03a = PlaceGreybox(Gb03TerraceStairsPath, parent, "GB03_SteppedTerraceStairs_1to2",
                new Vector3(0f, 0.03f, 60.5f), Quaternion.identity, new Vector3(1.38f, 1.10f, 1.0f), mats);
            if (gb03a)
            {
                float lowZ = ComputeFeatureAverageZ(gb03a, (pt, _) => pt.y > 0.05f && pt.y < 0.25f);
                float highZ = ComputeFeatureAverageZ(gb03a, (pt, _) => pt.y > 0.60f && pt.y < 0.95f);
                if (highZ < lowZ) gb03a.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                BuildSmoothStairRampCollider(gb03a, mats, lowerY: 0.030f, upperY: 0.930f, clearWidth: 4.4f);
            }
            CreateBox(parent, "二进仪门接引石坪 (Top=+0.93m)", new Vector3(0f, 0.90f, 63.3f), new Vector3(6.0f, 0.06f, 2.2f), mats["stone"]);

            CreateSlopeRamp(parent, mats, "仪门西侧无障碍坡道 (7.9 deg)", new Vector3(-4.0f, 0.015f, 55.5f), new Vector3(-4.0f, 0.90f, 62.0f), 1.75f);
            CreateSlopeRamp(parent, mats, "仪门东侧无障碍坡道 (7.9 deg)", new Vector3( 4.0f, 0.015f, 55.5f), new Vector3( 4.0f, 0.90f, 62.0f), 1.75f);

            sb.AppendLine("1st Jin: Empty1 GB13 @ (0,0.31,40.5) [ergonomic 1.54x1.00m, tabletop~0.85m], Empty2 West Library + stairs @ (-22.2,0.4,48), Empty3 East Melee Pad A + stairs @ (+26.5,0,48)");
        }

        // ==================================================================
        // 6. 二进 · 校规中庭 + 空置④三坊探搜 + 飞渠6.2m主跨穿入东坊 + 空置⑤远程台B（Z = 63 .. 98 m, Y = +0.90m）
        // ==================================================================
        static void BuildSecondJin(Transform parent, Dictionary<string, Material> mats, StringBuilder sb)
        {
            float baseY = 0.90f;

            // 中央大道与核心圆坛基座 (Top = +0.93m，消除与 +0.915m 广场铺装的 4cm 卡边)
            CreateBox(parent, "二进中轴甬道 (Top=+0.93m, 6×31m)", new Vector3(0f, baseY + 0.00f, 79.5f), new Vector3(6.0f, 0.06f, 31.0f), mats["stone"]);

            // 东向主跨通道 (Top=+0.93m, X=+3.0..+19.5 无共面重叠)：穿 GB07b (Z=75..83) 直入东廊与东坊阶前
            CreateBox(parent, "二进东向穿GB07b大跨平道 (Top=+0.93m)", new Vector3(11.25f, baseY + 0.00f, 79.0f), new Vector3(16.5f, 0.06f, 6.2f), mats["stone"]);
            // 东北向通空置⑤东台B平道 (Top=+0.93m, X=8.75..19.6 止于东台B阶前)
            CreateBox(parent, "二进东北穿飞渠通空置⑤平道 (Top=+0.93m)", new Vector3(14.175f, baseY + 0.00f, 93.4f), new Vector3(10.85f, 0.06f, 4.0f), mats["stone"]);

            // 二进中心礼仪双盘谜题坛（X=0, Z=79）：两级规矩石坛 + 平滑南向踏步坡道
            var altar = new GameObject("二进中庭 · 双盘校规坛 (Z=79)").transform;
            altar.SetParent(parent, false);
            altar.position = new Vector3(0f, baseY + 0.03f, 79f);

            const float daisTop = 0.32f;
            CreateBox(altar, "双盘礼坛下级青石基座 (5.8×4.8m)", new Vector3(0f, 0.08f, 0f), new Vector3(5.8f, 0.16f, 4.8f), mats["slate"]);
            CreateBox(altar, "双盘礼坛上级石台面 (4.6×3.6m)", new Vector3(0f, 0.24f, 0f), new Vector3(4.6f, 0.16f, 3.6f), mats["stone"]);
            BuildStoneStairsWithSmoothRamp(altar, mats, "礼坛南向平滑踏步",
                new Vector3(0f, 0.00f, -3.55f), new Vector3(0f, daisTop, -1.78f), 2.6f, stepCount: 3, localSpace: true);
            // 坛面嵌铜规矩框线 (Y = +0.33m 绝无 Z-fighting) + 四隅矮石灯
            CreateBox(altar, "礼坛嵌铜规矩框_北", new Vector3(0f, daisTop + 0.01f,  1.40f), new Vector3(3.88f, 0.02f, 0.08f), mats["bronze"]);
            CreateBox(altar, "礼坛嵌铜规矩框_南", new Vector3(0f, daisTop + 0.01f, -1.40f), new Vector3(3.88f, 0.02f, 0.08f), mats["bronze"]);
            CreateBox(altar, "礼坛嵌铜规矩框_西", new Vector3(-1.90f, daisTop + 0.01f, 0f), new Vector3(0.08f, 0.02f, 2.72f), mats["bronze"]);
            CreateBox(altar, "礼坛嵌铜规矩框_东", new Vector3( 1.90f, daisTop + 0.01f, 0f), new Vector3(0.08f, 0.02f, 2.72f), mats["bronze"]);
            foreach (float lx in new[] { -2.55f, 2.55f })
                foreach (float lz in new[] { -2.05f, 2.05f })
                    PlacePrefab(CanalLanternPath, altar, $"双盘坛隅石灯_{(lx < 0 ? "W" : "E")}_{(lz < 0 ? "S" : "N")}", new Vector3(lx, 0.16f, lz), Quaternion.identity, Vector3.one * 0.9f);

            // 主案 A1_Bench 坐于上级台面正中偏北 (前方预留 1.5m 站位操作空间)，双盘严密嵌置于主案顶面
            PlacePrefab(A1BenchPath, altar, "双盘主石案_A1_Bench", new Vector3(0f, daisTop, 0.25f), Quaternion.identity, Vector3.one);
            PlacePrefab(A1BedPath,   altar, "盘床_A1_Bed",         new Vector3(0f, daisTop + 0.99f,  0.18f), Quaternion.identity, Vector3.one * 1.15f);
            var outerDiscGo = PlacePrefab(A1OuterPath, altar, "外圆盘_A1_Outer",     new Vector3(0f, daisTop + 0.99f,  0.18f), Quaternion.Euler(0f, 65f, 0f), Vector3.one * 1.15f);
            var innerDiscGo = PlacePrefab(A1InnerPath, altar, "内方盘_A1_Inner",     new Vector3(0f, daisTop + 1.008f, 0.18f), Quaternion.Euler(0f, 20f, 0f), Vector3.one * 1.15f);

            // 右侧 A1_Plinth 石墩承托铜叶匣 A1_Box/A1_Lid，左侧 A1_Stele 校规碑微斜面向玩家
            PlacePrefab(A1PlinthPath, altar, "铜叶匣石墩_A1_Plinth", new Vector3(1.22f, daisTop, 0.18f), Quaternion.identity, Vector3.one);
            PlacePrefab(A1BoxPath,    altar, "铜叶匣_A1_Box",        new Vector3(1.22f, daisTop + 0.90f, 0.18f), Quaternion.identity, Vector3.one);
            var lidGo = PlacePrefab(A1LidPath, altar, "匣盖_A1_Lid", new Vector3(1.22f, daisTop + 1.01f, 0.18f), Quaternion.identity, Vector3.one);
            PlacePrefab(A1StelePath,  altar, "校规刻石碑_A1_Stele",  new Vector3(-1.30f, daisTop, 0.32f), Quaternion.Euler(0f, 14f, 0f), Vector3.one * 1.05f);
            WireConcentricDiscPuzzle(altar.gameObject, outerDiscGo, innerDiscGo, lidGo);

            // 空置 ④：考工三坊（挂板正式挂装至后檐实墙 + 悬空桌面道具配齐实木工作案 + 可搜索木匣/铜箱占位）
            const float westFloorY = 0.90f + 0.45f; // baseY + 0.45f = 1.35m (西坊后墙内侧面 X = -26.5 - 4.62 + 0.225 = -30.895)
            BuildPitchedSideHall(parent, mats, "Empty4_West_JiaojvWorkshop (11×19m)",
                new Vector3(-26.5f, baseY, 77.6f), 11f, 19f, 0.40f, faceEast: true);
            PlacePrefab(PlumbSquarePath, parent, "西坊陈设_悬锤方矩板", new Vector3(-30.84f, westFloorY + 0.96f, 75.0f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            BuildTimberWorkbench(parent, mats, "西坊陈设_测绘工作案", new Vector3(-24.2f, westFloorY, 80.0f), 90f, 2.0f, 0.85f, 0.832f);
            PlacePrefab(WestVisePath, parent, "西坊陈设_测绘台钳墨线", new Vector3(-24.2f, westFloorY + 0.832f, 80.0f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            var westChest = PlaceHeroAsset(HeroRationsChestPath, parent, "SearchContainer_West_DrawerChest", "Hero_RationsRewardChest",
                new Vector3(-27.8f, westFloorY, 83.2f), Quaternion.Euler(0f, 90f, 0f), 1.30f, isLengthZ: true, mats["bronze"], sb);
            WireLootChest(westChest, "Flow_ThreeJin_WestWorkshopChest");

            const float eastFloorY = 0.90f + 0.45f; // 东坊后墙内侧面 X = +27.5 + 4.62 - 0.225 = +31.895
            BuildPitchedSideHall(parent, mats, "Empty4_East_GuichiWorkshop (11×19m)",
                new Vector3(27.5f, baseY, 78f), 11f, 19f, 0.40f, faceEast: false);
            PlacePrefab(RuleRackPath, parent, "东坊陈设_刻度规尺架", new Vector3(31.83f, eastFloorY + 0.93f, 75.5f), Quaternion.Euler(0f, -90f, 0f), Vector3.one);
            BuildTimberWorkbench(parent, mats, "东坊陈设_规尺校量案", new Vector3(25.6f, eastFloorY, 80.5f), -90f, 2.1f, 0.85f, 0.832f);
            PlacePrefab(EastGaugePath, parent, "东坊陈设_标准度量匣", new Vector3(25.6f, eastFloorY + 0.832f, 80.5f), Quaternion.Euler(0f, -90f, 0f), Vector3.one);
            var eastChest = PlaceHeroAsset(HeroRationsChestPath, parent, "SearchContainer_East_BronzeBox", "Hero_RationsRewardChest",
                new Vector3(29.0f, eastFloorY, 83.5f), Quaternion.Euler(0f, -90f, 0f), 1.30f, isLengthZ: true, mats["bronze"], sb);
            WireLootChest(eastChest, "Flow_ThreeJin_EastWorkshopChest");

            // 廊庑紧贴三坊前檐（东廊 X=+20.6，玩家穿 GB07b 后经东廊明间步入东坊），配齐西/东/北三坊石阶与平滑缓坡
            TileGalleryZ(parent, "二进西廊庑_贴西坊 (X=-19.6)", -19.6f, 66.5f, 90.0f, baseY + 0.015f, yaw: 90f);
            TileGalleryZ(parent, "二进东廊庑_贴东坊 (X=+20.6)",  20.6f, 66.5f, 90.0f, baseY + 0.015f, yaw: -90f);
            for (float x = -18.5f; x <= -14.0f; x += 3.0f)
                PlacePrefab(GalleryStraightPath, parent, "二进北角连廊_串联校器坊", new Vector3(x, baseY + 0.015f, 89.2f), Quaternion.identity, Vector3.one);

            CreateBox(parent, "西坊廊前铺装连接 (Top=+0.915m)", new Vector3(-18.8f, 0.885f, 77.0f), new Vector3(1.2f, 0.06f, 3.2f), mats["paving"]);
            BuildStoneStairsWithSmoothRamp(parent, mats, "Empty4_西校规坊石阶与无障碍坡道",
                new Vector3(-18.50f, 0.915f, 77.0f), new Vector3(-21.05f, westFloorY, 77.0f), 2.4f, stepCount: 4);
            BuildStoneStairsWithSmoothRamp(parent, mats, "Empty4_东规尺坊石阶与无障碍坡道",
                new Vector3(19.45f, 0.930f, 77.0f), new Vector3(22.05f, eastFloorY, 77.0f), 2.4f, stepCount: 4);

            // [3] 北西校器装配坊 (-20.0, 93.4) + 装配长案 + 可搜索工具箱 + 门口静态重工陈设 GB04（残机偶正立挂于架台正中）
            const float northFloorY = 0.90f + 0.35f; // BuildLowCornerPavilion 高石台基顶面 1.25m
            BuildLowCornerPavilion(parent, mats, "Empty4_North_XiaoqiWorkshop (13×7m)", new Vector3(-20.0f, baseY, 93.4f), 13f, 7f, 0.35f);
            CreateBox(parent, "北校器坊阶前铺装连接 (Top=+0.915m)", new Vector3(-21.5f, 0.885f, 89.8f), new Vector3(5.2f, 0.06f, 4.4f), mats["paving"]);
            BuildStoneStairsWithSmoothRamp(parent, mats, "Empty4_北校器坊石阶与无障碍坡道",
                new Vector3(-22.5f, 0.915f, 88.359f), new Vector3(-22.5f, northFloorY, 89.95f), 2.8f, stepCount: 3);
            BuildTimberWorkbench(parent, mats, "校器坊陈设_装配长案", new Vector3(-22.5f, northFloorY, 93.2f), 180f, 1.6f, 0.85f, 0.832f);
            PlacePrefab(AssemblyCasePath, parent, "校器坊陈设_装配零件箱", new Vector3(-22.5f, northFloorY + 0.832f, 93.2f), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
            PlacePrefab(PartsCabinetPath, parent, "校器坊陈设_铜套零件柜", new Vector3(-17.8f, northFloorY, 93.8f), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
            var northChest = PlaceHeroAsset(HeroRationsChestPath, parent, "SearchContainer_North_ToolChest", "Hero_RationsRewardChest",
                new Vector3(-24.8f, northFloorY, 93.6f), Quaternion.Euler(0f, 180f, 0f), 1.25f, isLengthZ: true, mats["bronze"], sb);
            WireLootChest(northChest, "Flow_ThreeJin_NorthWorkshopChest");

            var rig = new GameObject("Decor_GB04_StaticWorkshopHoist").transform;
            rig.SetParent(parent, false);
            rig.localPosition = new Vector3(-11.2f, baseY + 0.015f, 87.5f);
            PlaceGreybox(Gb04WorkshopHoistPath, rig, "GB04_WorkshopHoistAutomatonRack",
                Vector3.zero, Quaternion.identity, Vector3.one, mats);
            PlacePrefab(AssemblySaddlePath, rig, "承座木鞍_AssemblySaddle",
                new Vector3(-2.35f, 0.0f, 0.15f), Quaternion.Euler(0f, 15f, 0f), Vector3.one);
            PlacePrefab(CanJiOuPath, rig, "静态重工展示残机偶_CanJiOu",
                new Vector3(0f, 0.34f, 0f), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
            CreateBox(parent, "GB04_吊装展示台承台", new Vector3(-11.2f, 1.085f, 87.37f),
                new Vector3(2f, 0.34f, 1.34f), mats["paving"]);
            BuildStoneStairsWithSmoothRamp(parent, mats, "GB04_吊装展示台前石阶与坡道",
                new Vector3(-11.2f, 0.915f, 85.1f), new Vector3(-11.2f, 1.255f, 86.7f), 2.0f, stepCount: 3);

            // 空置 ⑤：东侧可选远程测试场 B (+27.0, +0.90, 93.4, 12×7m) -> 1 具掷火远程机偶 + 【醒神松墨锭】补给架 + 西缘入口台阶/缓坡
            var arenaB = BuildArenaPad(parent, mats, "Empty5_EastPlatformB_Pad", new Vector3(27.0f, baseY, 93.4f), 12f, 7f,
                westGapZCenters: new[] { 0f }, westGapWidth: 3.6f);
            BuildStoneStairsWithSmoothRamp(parent, mats, "Empty5_东台B石阶与无障碍坡道",
                new Vector3(19.55f, 0.930f, 93.4f), new Vector3(21.05f, 1.060f, 93.4f), 3.2f, stepCount: 2);
            // 低矮齐平石徽座 (Top=+0.18m，仅高出 +0.16m 垫层 2cm)，保障掷火残机出生点与巡逻点 NavMesh 完全连通不断岛
            CreateBox(arenaB, "EnemySpawn_Zhihuo_ArchPlinth", new Vector3(2.8f, 0.16f, 0.6f), new Vector3(2.0f, 0.04f, 2.0f), mats["slate"]);
            WireCourtyardCombatEncounter(arenaB, "Empty5_EastB", new Vector3(12.2f, 4.2f, 7.2f), new[]
            {
                ("zhihuocanji", "EnemySpawn_EastB_ZhihuoRanged01", new Vector3(2.8f, 0.18f, 0.6f), -125f, new Vector3(0.4f, 0.16f, -1.5f), new Vector3(0.4f, 0.16f, 1.8f)),
            });
            var rackB = new GameObject("SupplyRack_EastB_SongmoInk").transform;
            rackB.SetParent(arenaB, false);
            rackB.localPosition = new Vector3(-4.2f, 0.16f, -1.4f);
            BuildSongmoInkRackVisuals(rackB, mats);
            var pineInkSupply = EnsureThreeJinPineInkSupply(parent);
            WirePineInkRack(rackB.gameObject, pineInkSupply);

            // 二进东西外院墙（X = ±37.5）与北隔墙（X=+14.2..+17.4 留出跌水石闸口）
            TileWallZ(parent, "二进西院墙", -37.5f, 63.0f, 97.5f, baseY, 1.45f, mats);
            TileWallZ(parent, "二进东院墙",  37.5f, 63.0f, 97.5f, baseY, 1.45f, mats);
            TileWallX(parent, "二进三进分隔墙_西段", -36.5f, -5.0f, 98.0f, 1.80f, 1.35f, mats);
            TileWallX(parent, "二进三进分隔墙_东内段", 5.0f, 14.2f, 98.0f, 1.80f, 1.35f, mats);
            TileWallX(parent, "二进三进分隔墙_东外段", 17.4f, 36.5f, 98.0f, 1.80f, 1.35f, mats);
            CreateBox(parent, "三进隔墙分水石闸门楣 (Z=98)", new Vector3(15.8f, 4.65f, 98.0f), new Vector3(3.6f, 0.85f, 0.95f), mats["wall"]);

            PlacePrefab(GatehousePath, parent, "三进校验闸门 · CourtGatehouse",
                new Vector3(0f, 1.80f, 98.6f), Quaternion.identity, new Vector3(1.25f, 1.18f, 1.15f));

            // GB03 9.09° 宽石阶抬升模块 @ Z=96.5：挂载平滑隐形坡道碰撞体 + 两侧零突起 7.9° 缓坡
            var gb03b = PlaceGreybox(Gb03TerraceStairsPath, parent, "GB03_SteppedTerraceStairs_2to3",
                new Vector3(0f, baseY + 0.03f, 96.5f), Quaternion.identity, new Vector3(1.38f, 1.10f, 1.0f), mats);
            if (gb03b)
            {
                float lowZ = ComputeFeatureAverageZ(gb03b, (pt, _) => pt.y > 0.05f && pt.y < 0.25f);
                float highZ = ComputeFeatureAverageZ(gb03b, (pt, _) => pt.y > 0.60f && pt.y < 0.95f);
                if (highZ < lowZ) gb03b.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                BuildSmoothStairRampCollider(gb03b, mats, lowerY: 0.930f, upperY: 1.815f, clearWidth: 4.4f);
            }
            CreateBox(parent, "三进校验闸接引石坪 (Top=+1.815m)", new Vector3(0f, 1.785f, 100.2f), new Vector3(6.0f, 0.06f, 4.2f), mats["stone"]);

            CreateSlopeRamp(parent, mats, "校验闸西侧无障碍坡道 (7.9 deg)", new Vector3(-4.0f, 0.915f, 91.5f), new Vector3(-4.0f, 1.80f, 98.0f), 1.75f);
            CreateSlopeRamp(parent, mats, "校验闸东侧无障碍坡道 (7.9 deg)", new Vector3( 4.0f, 0.915f, 91.5f), new Vector3( 4.0f, 1.80f, 98.0f), 1.75f);

            sb.AppendLine("2nd Jin: Empty4 Searchable Workshop Chests + GB07b 6.2m Portal Walk-through + Empty5 Ranged Pad B (+27,0.9,93.4)");
        }

        // ------------------------------------------------------------------
        // 6b. 界外乱（院墙之外可见脱榫悬梁与巡逻/失稳残机偶，与界内稳态形成对照）
        // ------------------------------------------------------------------
        static void BuildOutOfBoundsDisorderProps(Transform parent, Dictionary<string, Material> mats)
        {
            var oob = new GameObject("界外失稳参照区 · 脱榫悬梁与游离残机偶").transform;
            oob.SetParent(parent, false);

            CreateBox(oob, "界外西残廊断台", new Vector3(-44.5f, -0.5f, 76f), new Vector3(5.5f, 2.2f, 14.0f), mats["cliff"]);
            PlacePrefab(CanJiOuPath, oob, "界外失控残机偶_1", new Vector3(-44.2f, 0.6f, 72.5f), Quaternion.Euler(7f, 115f, -6f), Vector3.one * 1.1f);
            PlacePrefab(CanJiOuPath, oob, "界外失控残机偶_2", new Vector3(-44.5f, 0.6f, 80.0f), Quaternion.Euler(-4f, 65f, 8f), Vector3.one * 1.1f);

            CreateBox(oob, "东界外断梁支墩_1", new Vector3(43.2f, -0.4f, 72f), new Vector3(3.4f, 3.6f, 3.4f), mats["cliff"]);
            PlacePrefab(TenonedBeamPath, oob, "界外脱榫悬梁_E1", new Vector3(44.5f, 1.6f, 72f), Quaternion.Euler(14f, 82f, -11f), Vector3.one * 1.35f);
            CreateBox(oob, "东界外断梁支墩_2", new Vector3(43.0f, 0.2f, 108f), new Vector3(3.6f, 3.8f, 3.6f), mats["cliff"]);
            PlacePrefab(TenonedBeamPath, oob, "界外脱榫悬梁_E2", new Vector3(44.2f, 2.3f, 108f), Quaternion.Euler(-11f, 95f, 15f), Vector3.one * 1.40f);
        }

        // ------------------------------------------------------------------
        // 6c. 东侧重力自流真水系（X = +15.8 · 全程自南向北重力下坡，绝不阻断东西向通行）：
        //     靠山石堡 + GB02b 涵洞(Y=+2.65) + Hero_BronzeWaterwheel(Y_water=+4.45->4.13)
        //     -> 一进高架石飞渠 GB07 (槽底+3.65->+3.45m, 净高3.45~3.65m平地直穿东台A)
        //     -> 二进 GB07 + GB07b 主跨门(Z=75..83 净宽6.2m×净高2.48m直通东坊) + Z=85.5 旁落水尺与GB08齿轮池
        //     -> Z=98..100.5 三级石堰跌水(+3.83 -> +1.74m)
        //     -> 三进下沉青石明渠(+1.74->+1.56m) + 双座 GB14 零高差平桥(Z=104.5, 115.0) -> GB06 崖口悬瀑
        // ------------------------------------------------------------------
        static void BuildUnifiedHydraulicSystem(Transform parent, Dictionary<string, Material> mats, StringBuilder sb)
        {
            const float wx = 15.8f;
            Directory.CreateDirectory(WaterMeshDir);

            // 1) 背山源头高台水石堡 + GB02b 山岩涵洞 + Hero_BronzeWaterwheel (Y_base=+2.65m)
            CreateBox(parent, "背山源头石砌高台堡 (Top=+2.65m, 6.4x9.0m)", new Vector3(wx + 0.3f, 1.325f, 17.5f), new Vector3(6.4f, 2.65f, 9.0f), mats["wall"]);
            CreateBox(parent, "背山暗渠高位进水石槽 (WaterY=+4.45m)", new Vector3(wx, 4.10f, 11.2f), new Vector3(2.8f, 0.70f, 5.8f), mats["cliff"]);
            CreateTransparentWaterRibbon(parent, "背山高位进水流面_Transparent", "水体网格_高位进水槽",
                new[] { new Vector3(wx, 4.46f, 8.6f), new Vector3(wx, 4.44f, 12.8f), new Vector3(wx, 4.38f, 16.5f), new Vector3(wx, 4.24f, 18.95f) },
                1.76f, new[] { 0f, 0f, 0.15f, 0.65f }, new[] { 0.35f, 0.35f, 0.55f, 0.85f }, 4, mats["water"]);

            var gb02b = PlaceGreybox(Gb02bRockCulvertPath, parent, "GB02b_RockCulvertSluiceOnly",
                new Vector3(wx, 2.65f, 18.0f), Quaternion.identity, Vector3.one, mats);
            if (gb02b)
            {
                float rockZ = ComputeFeatureAverageZ(gb02b, (pt, mat) => mat.Contains("rock") || mat.Contains("mountain") || pt.y > 3.65f);
                float waterZ = ComputeFeatureAverageZ(gb02b, (pt, mat) => mat.Contains("water") || mat.Contains("canal"));
                if (rockZ > waterZ) gb02b.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            PlacePrefab(RockPath, parent, "涵洞背靠高崖层岩_E", new Vector3(wx + 2.6f, 2.3f, 14.5f), Quaternion.Euler(0f, -35f, 0f), Vector3.one * 1.75f);
            PlacePrefab(RockPath, parent, "涵洞侧护层岩_S", new Vector3(wx - 0.6f, 2.1f, 13.4f), Quaternion.Euler(0f, 20f, 0f), Vector3.one * 1.45f);

            // Hero_BronzeWaterwheel (3.2m) 悬嵌在 +2.93..+6.13m 高台涵洞水口
            var waterwheelGo = PlaceHeroWaterwheel(HeroWaterwheelPath, parent, "Hero_BronzeWaterwheel",
                new Vector3(wx, 2.93f, 19.05f), 3.20f, mats["bronze"], sb);
            WireWaterwheelRotator(waterwheelGo);

            // 高位接水石堰盒（Z=21.25）：承接水轮尾流平滑注入首跨 GB07 飞渠 (+4.16m)
            CreateBox(parent, "高台飞渠接水石堰座", new Vector3(wx, 2.02f, 21.15f), new Vector3(2.48f, 4.04f, 0.90f), mats["stone"]);

            // 2) 一进与二进高架石飞渠（Z=21.5..98.0，槽底由 +3.65m 匀速重力下坡至 +3.35m，透明碧水顺石槽漫流）
            var aqueductRoot = new GameObject("东侧重力自流高架飞渠_GB07+GB07b (Z=21.5..98)").transform;
            aqueductRoot.SetParent(parent, false);
            float AqueductYAtZ(float z) => Mathf.Lerp(3.65f, 3.35f, Mathf.Clamp01((z - 24.5f) / (95.5f - 24.5f)));

            // 一进 7 跨标准 GB07 (Z=24.5 .. 60.5, 步距 6.0m，一进地面 0.00 -> 净高 3.45..3.65m)
            float[] z1st = { 24.5f, 30.5f, 36.5f, 42.5f, 48.5f, 54.5f, 60.5f };
            for (int i = 0; i < z1st.Length; i++)
            {
                PlaceGreybox(Gb07AqueductTroughPath, aqueductRoot, $"GB07_1stJin_PierAqueduct_{i:D2}",
                    new Vector3(wx, AqueductYAtZ(z1st[i]), z1st[i]), Quaternion.identity, Vector3.one, mats);
            }

            // 二进南段两跨 GB07 (Z=66.5, Z=72.0，无缝对接 Z=75.0 宽跨门)
            PlaceGreybox(Gb07AqueductTroughPath, aqueductRoot, "GB07_2ndJin_South_00",
                new Vector3(wx, AqueductYAtZ(66.5f), 66.5f), Quaternion.identity, Vector3.one, mats);
            PlaceGreybox(Gb07AqueductTroughPath, aqueductRoot, "GB07_2ndJin_South_01",
                new Vector3(wx, AqueductYAtZ(72.0f), 72.0f), Quaternion.identity, Vector3.one, mats);

            // 二进中段大跨门 GB07b @ Z=79.0 (Z=75..83, 净宽 6.2m × 净高 2.48m 直通东廊与东坊!)
            PlaceGreybox(Gb07bAqueductPortalPath, aqueductRoot, "GB07b_2ndJin_EastWorkshopPortal",
                new Vector3(wx, AqueductYAtZ(79.0f), 79.0f), Quaternion.identity, Vector3.one, mats);

            // 二进北段两跨 GB07 (Z=86.0, Z=92.0) + 尾接短段 (Z=95.5) 贯通至 Z=98 隔墙
            PlaceGreybox(Gb07AqueductTroughPath, aqueductRoot, "GB07_2ndJin_North_00",
                new Vector3(wx, AqueductYAtZ(86.0f), 86.0f), Quaternion.identity, Vector3.one, mats);
            PlaceGreybox(Gb07AqueductTroughPath, aqueductRoot, "GB07_2ndJin_North_01",
                new Vector3(wx, AqueductYAtZ(92.0f), 92.0f), Quaternion.identity, Vector3.one, mats);
            PlaceGreybox(Gb07AqueductTroughPath, aqueductRoot, "GB07_2ndJin_NorthTail",
                new Vector3(wx, AqueductYAtZ(95.5f), 95.5f), Quaternion.identity, Vector3.one, mats);

            // 连续细分透明水流面（使用 庭院碧水.mat，透见槽内青石垫底与边沿暗坎）
            const int aqSteps = 26;
            var aqPts = new Vector3[aqSteps];
            var aqAir = new float[aqSteps];
            var aqTurb = new float[aqSteps];
            for (int i = 0; i < aqSteps; i++)
            {
                float z = Mathf.Lerp(21.1f, 98.4f, i / (float)(aqSteps - 1));
                aqPts[i] = new Vector3(wx, AqueductYAtZ(z) + 0.56f, z);
                aqAir[i] = 0f;
                aqTurb[i] = (z > 84.5f && z < 86.5f) ? 0.42f : 0.16f;
            }
            CreateTransparentWaterRibbon(aqueductRoot, "高架飞渠主水流面_Transparent", "水体网格_高架主飞渠",
                aqPts, 1.56f, aqAir, aqTurb, 4, mats["water"]);

            // 3) 二进飞渠旁落分水嘴与沉淀池精修模块 GB17 + 透明水帘 + GB08 青铜齿轮箱 (Z=85.5)
            var gaugeGrp = new GameObject("二进旁落分水池_GB17与GB08青铜传动齿轮组").transform;
            gaugeGrp.SetParent(parent, false);
            var gb17 = PlaceGreybox(Gb17SideDropBasinPath, gaugeGrp, "GB17_SideDropSpoutAndBasin",
                new Vector3(13.85f, 0.94f, 85.5f), Quaternion.identity, Vector3.one, mats);
            if (gb17)
            {
                float spoutX = ComputeFeatureAverageX(gb17, (pt, _) => pt.y > 2.4f);
                if (spoutX < 0f) gb17.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            CreateTransparentWaterRibbon(gaugeGrp, "旁落铜嘴支流_Transparent", "水体网格_侧落铜嘴支流",
                new[] { new Vector3(15.05f, 3.82f, 85.5f), new Vector3(13.92f, 3.74f, 85.5f) },
                0.42f, new[] { 0.25f, 0.55f }, new[] { 0.55f, 0.78f }, 2, mats["water"]);
            CreateTransparentWaterRibbon(gaugeGrp, "旁落跌水水柱_Transparent", "水体网格_侧落水柱",
                new[] { new Vector3(13.88f, 3.74f, 85.5f), new Vector3(13.88f, 2.48f, 85.5f), new Vector3(13.88f, 1.24f, 85.5f) },
                0.42f, new[] { 0.95f, 1.0f, 0.90f }, new[] { 0.85f, 0.95f, 0.90f }, 3, mats["water"], doubleSided: true, fixedNormal: Vector3.left);
            CreateTransparentWaterRibbon(gaugeGrp, "沉淀池水面_Transparent", "水体网格_沉淀池",
                new[] { new Vector3(13.85f, 1.24f, 84.5f), new Vector3(13.85f, 1.24f, 86.5f) },
                2.04f, new[] { 0f, 0f }, new[] { 0.32f, 0.22f }, 4, mats["water"]);

            var hydroPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/机关/水力青铜传动轴/水力青铜传动轴.prefab");
            GameObject gb08 = null;
            if (hydroPrefab != null)
            {
                gb08 = PrefabUtility.InstantiatePrefab(hydroPrefab, gaugeGrp) as GameObject;
                if (gb08 != null)
                {
                    gb08.name = "GB08_HydroBronzeDriveShaft";
                    gb08.transform.localPosition = new Vector3(13.3f, 0.94f, 88.4f);
                    gb08.transform.localRotation = Quaternion.identity;
                    gb08.transform.localScale = Vector3.one;
                }
            }
            if (gb08 == null)
            {
                gb08 = PlaceGreybox(Gb08HydroDriveShaftPath, gaugeGrp, "GB08_HydroBronzeDriveShaft",
                    new Vector3(13.3f, 0.94f, 88.4f), Quaternion.identity, Vector3.one, mats);
                if (gb08)
                {
                    float slateX = ComputeFeatureAverageX(gb08, (pt, mat) => mat.Contains("slate"));
                    if (slateX > 0f) gb08.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }
            }
            if (gb08) WireDriveShaftRotator(gb08);
            // 为 GB08 青铜水轮传动轴补齐直冲叶轮的分水石槽、跌水水柱与轮下水池，消除“无水空转”穿帮
            CreateBox(gaugeGrp, "GB08_水轮分水石嘴", new Vector3(14.35f, 3.62f, 88.4f), new Vector3(1.65f, 0.24f, 0.72f), mats["stone"]);
            CreateTransparentWaterRibbon(gaugeGrp, "GB08_水轮分水支流_Transparent", "水体网格_水轮分水支流",
                new[] { new Vector3(15.10f, 3.82f, 88.4f), new Vector3(13.55f, 3.74f, 88.4f) },
                0.48f, new[] { 0.25f, 0.60f }, new[] { 0.55f, 0.85f }, 2, mats["water"]);
            CreateTransparentWaterRibbon(gaugeGrp, "GB08_冲轮跌水水柱_Transparent", "水体网格_水轮跌水瀑",
                new[] { new Vector3(13.48f, 3.74f, 88.4f), new Vector3(13.36f, 2.45f, 88.4f), new Vector3(13.32f, 1.18f, 88.4f) },
                0.48f, new[] { 0.95f, 1.0f, 0.92f }, new[] { 0.88f, 0.96f, 0.92f }, 3, mats["water"], doubleSided: true, fixedNormal: Vector3.left);
            CreateTransparentWaterRibbon(gaugeGrp, "GB08_轮下接水池面_Transparent", "水体网格_水轮接水池",
                new[] { new Vector3(13.30f, 1.18f, 87.3f), new Vector3(13.30f, 1.18f, 89.5f) },
                1.80f, new[] { 0.1f, 0.1f }, new[] { 0.45f, 0.35f }, 4, mats["water"]);
            PlacePrefab(CanalStationPath, gaugeGrp, "量水测站案台 · CanalMeasuringStation",
                new Vector3(11.3f, 0.94f, 85.5f), Quaternion.Euler(0f, -90f, 0f), Vector3.one * 1.1f);

            // 4) Z=98.0..101.2 二→三进精修三级跌水石堰 GB18（水面 +3.91m 重力阶梯跌落至 +1.72m）
            var weirGrp = new GameObject("二进三进_GB18三级跌水石堰").transform;
            weirGrp.SetParent(parent, false);
            var gb18 = PlaceGreybox(Gb18CascadeWeirPath, weirGrp, "GB18_CascadeWeir3Tier",
                new Vector3(wx, 1.48f, 99.6f), Quaternion.identity, Vector3.one, mats);
            if (gb18)
            {
                float highZ = ComputeFeatureAverageZ(gb18, (pt, _) => pt.y > 1.6f);
                float lowZ = ComputeFeatureAverageZ(gb18, (pt, _) => pt.y < 0.7f);
                if (highZ > lowZ) gb18.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            CreateTransparentWaterRibbon(weirGrp, "三级跌水阶梯水瀑_Transparent", "水体网格_三级跌水",
                new[]
                {
                    new Vector3(wx, 3.91f, 98.35f),
                    new Vector3(wx, 3.55f, 99.00f),
                    new Vector3(wx, 2.78f, 99.15f),
                    new Vector3(wx, 2.68f, 100.05f),
                    new Vector3(wx, 2.02f, 100.18f),
                    new Vector3(wx, 1.72f, 101.05f),
                },
                1.68f, new[] { 0.1f, 0.9f, 0.25f, 0.95f, 0.25f, 0.85f }, new[] { 0.35f, 0.85f, 0.65f, 0.90f, 0.65f, 0.80f },
                4, mats["water"], doubleSided: true);

            // 5) 三进下沉青石明渠精修模块 GB16×7 (Z=100.5..131.5) + 连续透明水帯 + 双座 GB14 平桥 + GB06 崖口悬瀑
            var canalRoot = new GameObject("三进东庭 · GB16下沉明渠与双平桥_GB14").transform;
            canalRoot.SetParent(parent, false);
            for (int i = 0; i < 7; i++)
            {
                float zSeg = 102.2f + i * 4.45f; // 102.2 .. 128.9
                PlaceGreybox(Gb16SunkenCanalPath, canalRoot, $"GB16_SunkenCanalModule_{i:D2}",
                    new Vector3(wx, 1.80f, zSeg), Quaternion.identity, Vector3.one, mats);
                if (i < 6) PlacePrefab(CanalLanternPath, canalRoot, $"量水渠石灯_{i}", new Vector3(wx - 1.75f, 1.84f, zSeg + 1.5f), Quaternion.identity, Vector3.one);
            }
            const int cnSteps = 20;
            var cnPts = new Vector3[cnSteps];
            var cnAir = new float[cnSteps];
            var cnTurb = new float[cnSteps];
            for (int i = 0; i < cnSteps; i++)
            {
                float t = i / (float)(cnSteps - 1);
                cnPts[i] = new Vector3(wx, Mathf.Lerp(1.72f, 1.56f, t), Mathf.Lerp(100.8f, 132.2f, t));
                cnAir[i] = 0f;
                cnTurb[i] = 0.14f;
            }
            CreateTransparentWaterRibbon(canalRoot, "三进下沉明渠水面_Transparent", "水体网格_三进明渠",
                cnPts, 2.02f, cnAir, cnTurb, 4, mats["water"]);

            // 双座 GB14 青石过水石板桥 (Z=104.5 与 Z=115.0)，挂载平滑桥面与两端顺接坡道碰撞体（消除桥头台阶卡顿）
            var bridgeS = PlaceGreybox(Gb14FlatStoneBridgePath, canalRoot, "GB14_FlatStoneCanalBridge_South",
                new Vector3(wx, 1.815f, 104.5f), Quaternion.identity, Vector3.one, mats);
            BuildCanalBridgeCollidersAndAprons(bridgeS, canalRoot, mats, wx, 104.5f, 1.815f);
            var bridgeM = PlaceGreybox(Gb14FlatStoneBridgePath, canalRoot, "GB14_FlatStoneCanalBridge_Main",
                new Vector3(wx, 1.815f, 115.0f), Quaternion.identity, Vector3.one, mats);
            BuildCanalBridgeCollidersAndAprons(bridgeM, canalRoot, mats, wx, 115.0f, 1.815f);

            // GB06_CliffSpillway @ (X=+15.8, Y=+0.92, Z=132.2) + 崖口直落深谷透明水帘
            var gb06 = PlaceGreybox(Gb06CliffSpillwayPath, canalRoot, "GB06_CliffSpillway",
                new Vector3(wx, 0.92f, 132.2f), Quaternion.identity, Vector3.one, mats);
            if (gb06)
            {
                float dropZ = ComputeFeatureAverageZ(gb06, (pt, mat) => (mat.Contains("water") || mat.Contains("canal")) && pt.y < 0.35f);
                float upperZ = ComputeFeatureAverageZ(gb06, (pt, mat) => (mat.Contains("water") || mat.Contains("canal")) && pt.y > 0.75f);
                if (dropZ < upperZ) gb06.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            CreateTransparentWaterRibbon(canalRoot, "量水道北崖跌水水帘_Transparent", "水体网格_北崖跌水帘",
                new[] { new Vector3(wx, 1.56f, 134.5f), new Vector3(wx, -3.5f, 134.9f), new Vector3(wx, -10.5f, 135.2f) },
                1.92f, new[] { 0.85f, 1.0f, 1.0f }, new[] { 0.80f, 0.95f, 1.0f }, 4, mats["water"], doubleSided: true, fixedNormal: Vector3.forward);

            sb.AppendLine("East Gravity Hydraulic Spine (X=+15.8): Refined GB07/GB07b/GB16/GB17/GB18/GB14 + Transparent CanalFlow (庭院碧水.mat)");
        }

        // ==================================================================
        // 7. 三进 · 秦汉“高台榭”天仪阁 + 空置⑥西松风留白 + 空置⑦东观景台C + 窥管 + 语音区
        // ==================================================================
        static void BuildThirdJin(Transform parent, Dictionary<string, Material> mats, StringBuilder sb)
        {
            float baseY = 1.80f;

            TileWallZ(parent, "三进西院墙", -34.0f, 99.0f, 131.5f, baseY, 1.45f, mats);
            TileWallZ(parent, "三进东院墙",  34.0f, 99.0f, 131.5f, baseY, 1.45f, mats);
            TileWallX(parent, "三进北临崖墙_西", -33.5f, -5.5f, 131.8f, baseY, 1.15f, mats);
            TileWallX(parent, "三进北临崖墙_东内", 5.5f, 14.0f, 131.8f, baseY, 1.15f, mats);
            TileWallX(parent, "三进北临崖墙_东外", 17.6f, 33.5f, 131.8f, baseY, 1.15f, mats);

            // GB11_TianyiDoubleTierDais (26x22x1.44m) @ (0, 1.815, 115.0)，修复阶梯平台反面剔除孔洞并拆建双层平台与四向阶梯平滑斜坡碰撞体
            var gb11 = PlaceGreybox(Gb11TianyiDaisPath, parent, "GB11_TianyiDoubleTierDais",
                new Vector3(0f, 1.815f, 115.0f), Quaternion.identity, Vector3.one, mats);
            float tier1Y = 2.715f;
            float gb11Top = 1.815f + 1.44f;
            if (gb11)
            {
                PatchGb11TianyiDaisMesh(gb11);
                BuildTianyiDaisColliders(gb11, parent, mats, groundY: 1.815f, out tier1Y, out gb11Top);
            }

            CreateSlopeRamp(parent, mats, "天仪高台西侧无障碍缓坡 (7.9 deg)",
                new Vector3(-14.35f, 1.815f, 108.0f), new Vector3(-14.35f, tier1Y, 114.5f), 2.6f);
            float rampBaseH = Mathf.Max(0.20f, tier1Y - 1.80f);
            CreateBox(parent, "天仪高台西坡顶接台",
                new Vector3(-14.35f, 1.80f + rampBaseH * 0.5f, 116.0f), new Vector3(2.6f, rampBaseH, 3.0f), mats["stone"]);

            float pavilionY = gb11Top - 0.04f;
            var pavilionGo = PlacePrefab(TianyiPavilionPath, parent, "天仪阁主阁 · TianyiPavilion",
                new Vector3(0f, pavilionY, 115f), Quaternion.identity, Vector3.one * 1.42f);
            ApplyPreQinSlateRoofTint(pavilionGo, mats["slate"]);
            // 补齐整个天仪阁/测候台底部实心青石承托台基并下扎进 GB11 顶面，彻底消除台下悬空缝隙
            CreateBox(parent, "高台天仪承托方石台基", new Vector3(0f, gb11Top - 0.06f, 115f), new Vector3(11.6f, 0.24f, 11.6f), mats["slate"]);
            PlacePrefab(TianyiDaisPath, parent, "高台内圆座 · TianyiDais",
                new Vector3(0f, pavilionY + 0.04f, 115f), Quaternion.identity, Vector3.one * 1.18f);
            var armillaryGo = PlacePrefab(BrokenArmillaryAnimatedFbxPath, parent, "断轴天仪核心 · BrokenArmillary",
                new Vector3(0f, pavilionY + 0.42f, 115f), Quaternion.Euler(0f, 25f, 0f), Vector3.one * 1.28f)
                ?? PlacePrefab(BrokenArmillaryPath, parent, "断轴天仪核心 · BrokenArmillary",
                    new Vector3(0f, pavilionY + 0.42f, 115f), Quaternion.Euler(0f, 25f, 0f), Vector3.one * 1.28f);
            WireBrokenArmillaryRotator(armillaryGo);

            // 空置 ⑥：三进西侧松风留白与崖边浮悬石（汀步 Top=+1.830m，与 +1.815m 御道仅差 1.5cm 无卡顿）
            var westScenic = new GameObject("Empty6_WestScenic_LawnPad").transform;
            westScenic.SetParent(parent, false);
            westScenic.localPosition = new Vector3(-24.0f, baseY, 115.0f);
            CreateBox(westScenic, "Empty6_西侧青石赏松汀步", new Vector3(2.5f, 0.00f, 0f), new Vector3(4.5f, 0.06f, 12.0f), mats["stone"]);
            PlacePrefab(RockPath, westScenic, "Empty6_HoveringRockDecor_崖边浮石", new Vector3(-11.5f, 2.2f, 1.5f), Quaternion.Euler(14f, 38f, -12f), Vector3.one * 1.45f);
            PlacePrefab(TenonedBeamPath, westScenic, "Empty6_HoveringBeam_失稳悬木", new Vector3(-11.2f, 2.8f, 3.0f), Quaternion.Euler(-9f, 75f, 16f), Vector3.one * 1.15f);

            // 空置 ⑦：东侧观景台 C (11x21m @ +26.0, 1.80, 115.0) + 西缘对准双平桥留口并配齐青灰石台阶与平滑缓坡
            var vistaC = BuildArenaPad(parent, mats, "Empty7_EastVistaC_Pad", new Vector3(26.0f, baseY, 115.0f), 11f, 21f,
                westGapZCenters: new[] { -10.5f, 0.0f }, westGapWidth: 3.6f);
            BuildStoneStairsWithSmoothRamp(parent, mats, "Empty7_观景台C南桥石阶与缓坡",
                new Vector3(18.95f, 1.815f, 104.5f), new Vector3(20.55f, 1.960f, 104.5f), 3.2f, stepCount: 2);
            BuildStoneStairsWithSmoothRamp(parent, mats, "Empty7_观景台C主桥石阶与缓坡",
                new Vector3(18.95f, 1.815f, 115.0f), new Vector3(20.55f, 1.960f, 115.0f), 3.2f, stepCount: 2);
            BuildStoneParapetZ(vistaC, mats, "Empty7_VistaRailing_East", 5.2f, -9.8f, 9.8f, 0.16f);
            BuildStoneParapetX(vistaC, mats, "Empty7_VistaRailing_North", -4.8f, 5.2f, 9.8f, 0.16f);
            var sightingScopeGo = PlaceHeroAsset(HeroSightingScopePath, vistaC, "Empty7_Hero_BronzeSightingScope", "Hero_BronzeSightingScope",
                new Vector3(2.4f, 0.16f, 4.2f), Quaternion.Euler(0f, 12f, 0f), 2.35f, isLengthZ: false, mats["bronze"], sb);
            WireOpticalSightingScope(sightingScopeGo);

            // 凌虚悬石桥接引铺装 (Z=128..132, Top=+1.815m)
            CreateBox(parent, "凌虚悬桥南接引御道 (Top=+1.815m)", new Vector3(0f, 1.785f, 130.0f), new Vector3(6.0f, 0.06f, 4.2f), mats["stone"]);

            var voiceGo = CreateBox(vistaC, "VoiceTrigger_Ch01_VistaOverview", new Vector3(0f, 1.66f, 2.5f), new Vector3(7.0f, 3.0f, 8.0f), mats["reserve"]);
            var voiceCol = voiceGo.GetComponent<BoxCollider>();
            if (voiceCol) voiceCol.isTrigger = true;
            var voiceMr = voiceGo.GetComponent<MeshRenderer>();
            if (voiceMr) voiceMr.enabled = false; // 运行时不可见，保留 Trigger 碰撞与 SceneGizmo

            sb.AppendLine($"3rd Jin: GB11 Top={gb11Top:F2}m, Empty6 West Scenic @ (-24,1.8,115), Empty7 Vista C + GB15 Sighting Scope + VoiceTrigger @ (+26,1.8,115)");
        }

        const string DefaultWoodAudioAssetPath = "Assets/ScriptableObjects/交互音频配置/默认木器交互音.asset";
        const string FlowThreeJinRoot = "Assets/ScriptableObjects/流程节点配置/";
        const string ContainerConfigRoot = "Assets/ScriptableObjects/容器配置/";
        const string PineInkRecoveryAssetPath = "Assets/ScriptableObjects/物品效果配置/醒神松墨回度力.asset";

        static T GetOrAddComponent<T>(GameObject go) where T : Component =>
            go && go.TryGetComponent<T>(out var existing) && existing ? existing : go.AddComponent<T>();

        static InteractableAudioProfile LoadDefaultWoodAudio() =>
            AssetDatabase.LoadAssetAtPath<InteractableAudioProfile>(DefaultWoodAudioAssetPath);

        static FlowNodeSO LoadThreeJinFlowNode(string assetName) =>
            AssetDatabase.LoadAssetAtPath<FlowNodeSO>($"{FlowThreeJinRoot}{assetName}.asset");

        internal static void WireOpticalSightingScope(GameObject scopeRoot)
        {
            if (!scopeRoot) return;

            Transform yoke = FindDeepChild(scopeRoot.transform, "Scope_AzimuthYoke");
            Transform collector = FindDeepChild(scopeRoot.transform, "Scope_CollectorMirror");
            Transform barrel = FindDeepChild(scopeRoot.transform, "Scope_Barrel");

            var scope = GetOrAddComponent<SightingScopeInteractable>(scopeRoot);
            scope.azimuthYoke = yoke;
            scope.collectorMirror = collector;
            scope.barrel = barrel;
            scope.registerWithHandPickup = false;

            var vista = GetOrAddComponent<OpticalVistaController>(scopeRoot);
            vista.scope = scope;
            vista.interactionAnchor = barrel ? barrel : yoke ? yoke : scopeRoot.transform;
            vista.config = AssetDatabase.LoadAssetAtPath<OpticalVistaConfigSO>("Assets/ScriptableObjects/观景配置/三进折光观景配置.asset");
            FlowNodeSO vistaFlow = LoadThreeJinFlowNode("Flow_ThreeJin_VistaOverview");
            FlowNodeSO discSolvedFlow = LoadThreeJinFlowNode("Flow_ThreeJin_DiscPuzzleSolved");
            vista.completionFlowNode = vista.config && vista.config.completionFlowNode
                ? vista.config.completionFlowNode
                : vistaFlow;
            if (discSolvedFlow)
            {
                vista.flowCondition = new FlowCondition
                {
                    requiredFlows = new[] { discSolvedFlow },
                    unmetRequiredReason = "请先解开二进双盘机关"
                };
            }
            vista.audioProfile = LoadDefaultWoodAudio();
            vista.uiFont = AssetDatabase.LoadAssetAtPath<Font>(ThreeJinNarrationInstaller.ChineseFontPath);
            vista.showEyepieceWorldPrompt = true;
            vista.showVistaControlGuide = true;

            Transform collectorAnchor = EnsureChildAnchor(collector ? collector : scopeRoot.transform, "CollectorLightAnchor", Vector3.zero);
            Transform relayAnchor = EnsureChildAnchor(yoke ? yoke : scopeRoot.transform, "RelayLightAnchor", new Vector3(0f, 0.67f, 0f));
            Transform eyepieceAnchor = EnsureChildAnchor(barrel ? barrel : scopeRoot.transform, "EyepieceLightAnchor", Vector3.zero);
            vista.collectorLightAnchor = collectorAnchor;
            vista.relayLightAnchor = relayAnchor;
            vista.eyepieceLightAnchor = eyepieceAnchor;

            var ray = GetOrAddComponent<LineRenderer>(scopeRoot);
            ray.useWorldSpace = true;
            ray.positionCount = 3;
            ray.widthMultiplier = 0.012f;
            ray.shadowCastingMode = ShadowCastingMode.Off;
            ray.receiveShadows = false;
            if (vista.config && vista.config.lightBeamMaterial)
                ray.sharedMaterial = vista.config.lightBeamMaterial;
            vista.opticalRayLine = ray;
            vista.UpdateOpticalRay();
        }

        internal static void WirePlumbAndScale(GameObject plumbRoot)
        {
            if (!plumbRoot) return;

            InteractableAudioProfile defaultAudio = LoadDefaultWoodAudio();
            Transform rootTf = plumbRoot.transform;
            Transform plinthBase = FindDeepChild(rootTf, "Plinth_Base_And_Frame");
            Transform plumbBob = FindDeepChild(rootTf, "Plumb_Cord_And_Bob");
            Transform scaleBeam = FindDeepChild(rootTf, "Scale_Beam");
            Transform leftPan = FindDeepChild(rootTf, "Scale_Pan");
            Transform rightHanger = FindDeepChild(rootTf, "Scale_RightHanger");

            // 1. 切除原高挑木门架，将铅锤移至杠杆秤一侧更低矮的空白石台面，并用 7 根骨骼蒙皮麻绳悬挂铜锤
            Vector3 scaleLocal = scaleBeam ? rootTf.InverseTransformPoint(scaleBeam.position) : new Vector3(-0.46f, 1.674f, -0.324f);
            float scaleSideX = Mathf.Abs(scaleLocal.x) > 0.05f ? Mathf.Sign(scaleLocal.x) : -1f;
            float scaleSideZ = Mathf.Abs(scaleLocal.z) > 0.05f ? Mathf.Sign(scaleLocal.z) : -1f;

            if (plinthBase)
                TrimOriginalHighPlumbGallows(plinthBase, rootTf, scaleSideX);

            const float plinthTopLocalY = 1.005f;
            const float standCrossbeamY = 1.545f; // 明显低于 Scale_Beam (1.674)
            const float pivotLocalY = 1.515f;     // 挂环顶锚点（严格低于杠杆秤横梁）
            const float ropeLocalLen = 0.305f;
            const float bobLocalHeight = 0.175f;
            const int ropeBoneCount = 7;

            float standX = -scaleSideX * 0.56f;
            float standZ = -scaleSideZ * 0.28f;
            BuildLowerPlumbTimberStand(rootTf, standX, plinthTopLocalY, standZ, standCrossbeamY);

            GameObject plumbTarget = plumbBob ? plumbBob.gameObject : plumbRoot;
            Material bronzeMat = null;
            if (plumbBob)
            {
                if (plumbBob.TryGetComponent<MeshRenderer>(out var oldBobMr) && oldBobMr)
                {
                    bronzeMat = oldBobMr.sharedMaterial;
                    oldBobMr.enabled = false;
                }
                if (plumbBob.TryGetComponent<LineRenderer>(out var oldLine) && oldLine)
                    UnityEngine.Object.DestroyImmediate(oldLine);

                plumbBob.localPosition = new Vector3(standX, pivotLocalY, standZ);
                plumbBob.localRotation = Quaternion.identity;
                plumbBob.localScale = Vector3.one;
            }

            var plumb = GetOrAddComponent<PlumbPendulumInteractable>(plumbTarget);
            plumb.pendulumPivot = plumbBob ? plumbBob : rootTf;

            Transform bobAnchor = EnsureChildAnchor(plumbBob ? plumbBob : rootTf, "PlumbBobAnchor", new Vector3(0f, -(ropeLocalLen + bobLocalHeight * 0.5f), 0f));
            bobAnchor.localPosition = new Vector3(0f, -(ropeLocalLen + bobLocalHeight * 0.5f), 0f);
            bobAnchor.localRotation = Quaternion.identity;

            plumb.bobPoint = bobAnchor;
            plumb.interactionAnchor = bobAnchor;
            plumb.nearReach = 0.38f;
            plumb.brushRadius = 0.22f;
            plumb.grabRadius = 0.28f;
            plumb.cordLength = Mathf.Max(0.18f, Vector3.Distance((plumbBob ? plumbBob : rootTf).position, bobAnchor.position));
            plumb.audioProfile = defaultAudio;

            if (plumbBob)
            {
                SetupMultiBoneSkinnedPlumbRope(
                    rootTf,
                    plumbBob,
                    plumb,
                    bobAnchor,
                    ropeBoneCount,
                    ropeLocalLen,
                    bobLocalHeight,
                    bronzeMat);
            }

            Transform axisSpace = plumbBob ? plumbBob : rootTf;
            plumb.swingAxisA = axisSpace.InverseTransformDirection(rootTf.right).normalized;
            plumb.swingAxisB = axisSpace.InverseTransformDirection(rootTf.forward).normalized;

            var scale = GetOrAddComponent<LeverScaleBalanceController>(plumbRoot);
            scale.scaleBeam = scaleBeam;
            scale.leftPan = leftPan;
            scale.rightHanger = rightHanger;
            scale.leftArmLength = 0.274f;
            scale.rightNotchDistances = new[] { 0.137f, 0.1827f, 0.274f, 0.411f };
            scale.activeNotchIndex = 2; // 默认等臂 0.274m：小(0.10)+中(0.20) = 大(0.30) 严密调平
            scale.leftPanTareMass = 0f;
            scale.leftPanWeighRadius = 0.085f;
            scale.rightHangerWeighRadius = 0.085f;
            scale.torqueToAngleGain = 320f;
            scale.balanceToleranceDegrees = 1.5f;
            scale.calibratedFlowNode = LoadThreeJinFlowNode("Flow_ThreeJin_ScaleCalibrated");

            if (leftPan && TryComputeRendererBounds(leftPan, out Bounds panB))
                scale.leftPanSeatLocalOffset = leftPan.InverseTransformPoint(new Vector3(panB.center.x, panB.min.y + 0.04f, panB.center.z));
            if (rightHanger && TryComputeRendererBounds(rightHanger, out Bounds hangerB))
                scale.rightHangerSeatLocalOffset = rightHanger.InverseTransformPoint(new Vector3(hangerB.center.x, hangerB.min.y + 0.015f, hangerB.center.z));

            if (scaleBeam && leftPan && rightHanger)
            {
                Vector3 scaleRightWorld = Vector3.ProjectOnPlane(rightHanger.position - leftPan.position, Vector3.up);
                if (scaleRightWorld.sqrMagnitude > 0.0001f)
                {
                    scaleRightWorld.Normalize();
                    // Unity 左手系下绕 Cross(right, up) = +Z 正角旋转，使左盘下沉、右钩上抬（与 NetTorque = LeftTorque - RightTorque 物理一致）
                    Vector3 tiltWorld = Vector3.Cross(scaleRightWorld, Vector3.up).normalized;
                    scale.rightBeamAxisLocal = scaleBeam.InverseTransformDirection(scaleRightWorld).normalized;
                    scale.tiltAxisLocal = scaleBeam.InverseTransformDirection(tiltWorld).normalized;
                }
            }

            WireScaleWeight(FindDeepChild(rootTf, "Weight_Small"), scale, 0.10f, "小砝码", 0.85f, defaultAudio);
            WireScaleWeight(FindDeepChild(rootTf, "Weight_Medium"), scale, 0.20f, "中砝码", 0.85f, defaultAudio);
            WireScaleWeight(FindDeepChild(rootTf, "Weight_Large"), scale, 0.30f, "大砝码", 0.82f, defaultAudio);

            if (rightHanger)
            {
                var hanger = GetOrAddComponent<LeverScaleHangerInteractable>(rightHanger.gameObject);
                hanger.scale = scale;
                hanger.interactionAnchor = rightHanger;
                hanger.nearReach = 0.30f;
                hanger.audioProfile = defaultAudio;
            }
        }

        static void TrimOriginalHighPlumbGallows(Transform plinthBase, Transform rootTf, float scaleSideX)
        {
            if (!plinthBase || !plinthBase.TryGetComponent<MeshFilter>(out var mf) || !mf || !mf.sharedMesh)
                return;

            const string TrimmedPath = Zone0MeshOutDir + "悬锤衡器台座_裁切底座.asset";
            if (mf.sharedMesh.name == "悬锤衡器台座_裁切底座" || mf.sharedMesh.name == "Hero_PlumbScalePlinth_TrimmedBase")
                return;

            Mesh src = mf.sharedMesh;
            Matrix4x4 toRoot = rootTf.worldToLocalMatrix * plinthBase.localToWorldMatrix;
            Vector3[] verts = src.vertices;
            int subCount = src.subMeshCount;
            var newSubTris = new List<int>[subCount];
            int removedTris = 0;

            for (int sub = 0; sub < subCount; sub++)
            {
                int[] tris = src.GetTriangles(sub);
                var kept = new List<int>(tris.Length);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    Vector3 p0 = toRoot.MultiplyPoint3x4(verts[tris[i]]);
                    Vector3 p1 = toRoot.MultiplyPoint3x4(verts[tris[i + 1]]);
                    Vector3 p2 = toRoot.MultiplyPoint3x4(verts[tris[i + 2]]);
                    float maxY = Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y));
                    float avgX = (p0.x + p1.x + p2.x) / 3f;
                    // 仅移除位于远离杠杆秤一侧（gallows 侧）且高出主石台面 (y > 1.02) 的原高木架三角形
                    bool onGallowsSide = avgX * scaleSideX < 0.05f;
                    if (maxY > 1.025f && onGallowsSide)
                    {
                        removedTris++;
                        continue;
                    }
                    kept.Add(tris[i]);
                    kept.Add(tris[i + 1]);
                    kept.Add(tris[i + 2]);
                }
                newSubTris[sub] = kept;
            }

            if (removedTris == 0) return;

            Directory.CreateDirectory(Path.GetFullPath(Zone0MeshOutDir));
            var trimmed = UnityEngine.Object.Instantiate(src);
            trimmed.name = "Hero_PlumbScalePlinth_TrimmedBase";
            trimmed.subMeshCount = subCount;
            for (int sub = 0; sub < subCount; sub++)
                trimmed.SetTriangles(newSubTris[sub], sub);
            trimmed.RecalculateBounds();

            if (AssetDatabase.LoadAssetAtPath<Mesh>(TrimmedPath) != null)
                AssetDatabase.DeleteAsset(TrimmedPath);
            AssetDatabase.CreateAsset(trimmed, TrimmedPath);
            mf.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(TrimmedPath);
        }

        static Mesh GetOrCreateTrimmedPlumbBobConeMesh(Mesh sourcePlumbMesh, float targetHeight)
        {
            const string BobConePath = Zone0MeshOutDir + "悬锤纯锥头.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(BobConePath);
            if (existing != null)
                return existing;

            Directory.CreateDirectory(Path.GetFullPath(Zone0MeshOutDir));
            if (sourcePlumbMesh != null)
            {
                Vector3[] srcVerts = sourcePlumbMesh.vertices;
                Vector3[] srcNorms = sourcePlumbMesh.normals;
                var srcUvs = new List<Vector2>();
                sourcePlumbMesh.GetUVs(0, srcUvs);
                bool hasUvs = srcUvs.Count == srcVerts.Length;
                bool hasNorms = srcNorms != null && srcNorms.Length == srcVerts.Length;

                // FBX 局部空间中 Z 轴朝上（-1.580 为锤尖，-1.000 为锤顶挂环，以上为僵硬旧垂杆）
                int subCount = sourcePlumbMesh.subMeshCount;
                var keptTrisPerSub = new List<int>[subCount];
                var usedVerts = new HashSet<int>();
                float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;

                for (int sub = 0; sub < subCount; sub++)
                {
                    int[] tris = sourcePlumbMesh.GetTriangles(sub);
                    var kept = new List<int>();
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                        if (srcVerts[i0].z <= -0.98f && srcVerts[i1].z <= -0.98f && srcVerts[i2].z <= -0.98f)
                        {
                            kept.Add(i0); kept.Add(i1); kept.Add(i2);
                            usedVerts.Add(i0); usedVerts.Add(i1); usedVerts.Add(i2);
                            minZ = Mathf.Min(minZ, Mathf.Min(srcVerts[i0].z, Mathf.Min(srcVerts[i1].z, srcVerts[i2].z)));
                            maxZ = Mathf.Max(maxZ, Mathf.Max(srcVerts[i0].z, Mathf.Max(srcVerts[i1].z, srcVerts[i2].z)));
                        }
                    }
                    keptTrisPerSub[sub] = kept;
                }

                if (usedVerts.Count > 12 && maxZ - minZ > 0.05f)
                {
                    float scale = targetHeight / (maxZ - minZ);
                    var map = new Dictionary<int, int>(usedVerts.Count);
                    var newVerts = new List<Vector3>(usedVerts.Count);
                    var newNorms = new List<Vector3>(usedVerts.Count);
                    var newUvs = new List<Vector2>(usedVerts.Count);
                    Quaternion rotFix = Quaternion.Euler(-90f, 0f, 0f);

                    foreach (int oldIdx in usedVerts)
                    {
                        map[oldIdx] = newVerts.Count;
                        Vector3 v = srcVerts[oldIdx];
                        v.z -= maxZ; // 锤顶挂孔归零至 (0,0,0)
                        v *= scale;
                        newVerts.Add(rotFix * v);
                        if (hasNorms) newNorms.Add((rotFix * srcNorms[oldIdx]).normalized);
                        if (hasUvs) newUvs.Add(srcUvs[oldIdx]);
                    }

                    var bobMesh = new Mesh { name = "Hero_PlumbBob_ConeOnly" };
                    bobMesh.SetVertices(newVerts);
                    if (hasNorms) bobMesh.SetNormals(newNorms);
                    if (hasUvs) bobMesh.SetUVs(0, newUvs);
                    bobMesh.subMeshCount = subCount;
                    for (int sub = 0; sub < subCount; sub++)
                    {
                        var mapped = new int[keptTrisPerSub[sub].Count];
                        for (int k = 0; k < mapped.Length; k++)
                            mapped[k] = map[keptTrisPerSub[sub][k]];
                        bobMesh.SetTriangles(mapped, sub);
                    }
                    if (!hasNorms) bobMesh.RecalculateNormals();
                    bobMesh.RecalculateBounds();
                    bobMesh.RecalculateTangents();
                    AssetDatabase.CreateAsset(bobMesh, BobConePath);
                    return AssetDatabase.LoadAssetAtPath<Mesh>(BobConePath);
                }
            }

            // 兜底生成精巧青铜圆锥铅锤网格
            var fallback = PlumbRopeChainDriver.BuildProceduralRopeMesh(4, targetHeight, targetHeight * 0.18f, 12, 1);
            fallback.name = "Hero_PlumbBob_ConeOnly";
            AssetDatabase.CreateAsset(fallback, BobConePath);
            return AssetDatabase.LoadAssetAtPath<Mesh>(BobConePath);
        }

        static void BuildLowerPlumbTimberStand(Transform rootTf, float standX, float baseY, float standZ, float beamY)
        {
            Transform existing = rootTf.Find("PlumbLowerStand_Root");
            if (existing)
                UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var stand = new GameObject("PlumbLowerStand_Root").transform;
            stand.SetParent(rootTf, false);
            stand.localPosition = new Vector3(standX, baseY, standZ);
            stand.localRotation = Quaternion.identity;
            stand.localScale = Vector3.one;

            Material timberMat = AssetDatabase.LoadAssetAtPath<Material>(MatTimberPath)
                ?? GetOrCreateZone0EmissiveMaterial("PlumbStandTimber.mat", new Color(0.28f, 0.21f, 0.15f, 1f), Color.black, 0.05f, 0.28f);
            Material bronzeMat = AssetDatabase.LoadAssetAtPath<Material>(MatBronzePath)
                ?? GetOrCreateZone0EmissiveMaterial("PlumbStandBronze.mat", new Color(0.45f, 0.37f, 0.22f, 1f), Color.black, 0.72f, 0.45f);

            float h = Mathf.Max(0.20f, beamY - baseY);
            float postSpan = 0.28f;

            void AddPart(string partName, Vector3 localPos, Vector3 localScale, Material mat, PrimitiveType prim = PrimitiveType.Cube)
            {
                var go = GameObject.CreatePrimitive(prim);
                go.name = partName;
                go.transform.SetParent(stand, false);
                go.transform.localPosition = localPos;
                go.transform.localScale = localScale;
                if (go.TryGetComponent<Collider>(out var col) && col)
                    UnityEngine.Object.DestroyImmediate(col);
                if (go.TryGetComponent<Renderer>(out var r) && r && mat)
                    r.sharedMaterial = mat;
            }

            // 矮木底座与左右立柱（结构紧凑且完全低于杠杆秤横梁）
            AddPart("PlumbStand_FootBase_L", new Vector3(-postSpan, 0.028f, 0f), new Vector3(0.09f, 0.056f, 0.34f), timberMat);
            AddPart("PlumbStand_FootBase_R", new Vector3( postSpan, 0.028f, 0f), new Vector3(0.09f, 0.056f, 0.34f), timberMat);
            AddPart("PlumbStand_Post_L",     new Vector3(-postSpan, h * 0.5f, 0f), new Vector3(0.062f, h, 0.062f), timberMat);
            AddPart("PlumbStand_Post_R",     new Vector3( postSpan, h * 0.5f, 0f), new Vector3(0.062f, h, 0.062f), timberMat);
            AddPart("PlumbStand_Crossbeam",  new Vector3(0f, h, 0f), new Vector3(postSpan * 2f + 0.14f, 0.062f, 0.072f), timberMat);
            AddPart("PlumbStand_TopHookRing", new Vector3(0f, h - 0.032f, 0f), new Vector3(0.044f, 0.034f, 0.044f), bronzeMat, PrimitiveType.Cylinder);
        }

        static void SetupMultiBoneSkinnedPlumbRope(
            Transform rootTf,
            Transform plumbBob,
            PlumbPendulumInteractable plumb,
            Transform bobAnchor,
            int boneCount,
            float ropeLocalLen,
            float bobLocalHeight,
            Material bronzeMat)
        {
            Transform oldRope = rootTf.Find("PlumbRope_SkinnedRoot");
            if (oldRope)
                UnityEngine.Object.DestroyImmediate(oldRope.gameObject);

            // 1. 持久化 7 根骨骼蒙皮麻绳网格与 URP Lit 麻绳材质
            Directory.CreateDirectory(Path.GetFullPath(Zone0MeshOutDir));
            const string RopeMeshPath = Zone0MeshOutDir + "悬锤七节骨骼绳.asset";
            Mesh ropeMesh = PlumbRopeChainDriver.BuildProceduralRopeMesh(boneCount, ropeLocalLen, radius: 0.0085f, radialSides: 8, ringsPerSegment: 2);
            if (AssetDatabase.LoadAssetAtPath<Mesh>(RopeMeshPath) != null)
                AssetDatabase.DeleteAsset(RopeMeshPath);
            AssetDatabase.CreateAsset(ropeMesh, RopeMeshPath);
            ropeMesh = AssetDatabase.LoadAssetAtPath<Mesh>(RopeMeshPath);

            Material ropeMat = GetOrCreateZone0EmissiveMaterial("悬锤麻绳.mat", new Color(0.46f, 0.37f, 0.25f, 1f), Color.black, 0.02f, 0.18f);

            // 2. 创建独立绳骨容器（挂在 plumbRoot 下与 plumbBob 同级，避免父节点硬旋转覆盖 Verlet 骨骼弯折）
            var ropeRoot = new GameObject("PlumbRope_SkinnedRoot").transform;
            ropeRoot.SetParent(rootTf, false);
            ropeRoot.localPosition = plumbBob.localPosition;
            ropeRoot.localRotation = Quaternion.identity;
            ropeRoot.localScale = Vector3.one;

            var bones = new Transform[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                var boneGo = new GameObject($"RopeBone_{i}");
                boneGo.transform.SetParent(ropeRoot, false);
                boneGo.transform.localPosition = new Vector3(0f, -(i / (float)(boneCount - 1)) * ropeLocalLen, 0f);
                boneGo.transform.localRotation = Quaternion.identity;
                bones[i] = boneGo.transform;
            }

            var smrGo = new GameObject("PlumbRope_SkinnedMesh");
            smrGo.transform.SetParent(ropeRoot, false);
            smrGo.transform.localPosition = Vector3.zero;
            smrGo.transform.localRotation = Quaternion.identity;
            var smr = smrGo.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = ropeMesh;
            smr.sharedMaterial = ropeMat;
            smr.bones = bones;
            smr.rootBone = bones[0];
            smr.localBounds = new Bounds(new Vector3(0f, -ropeLocalLen * 0.5f, 0f), new Vector3(ropeLocalLen * 2.2f, ropeLocalLen * 2.2f, ropeLocalLen * 2.2f));
            smr.updateWhenOffscreen = true;

            // 3. 创建跟随末端绳骨的青铜铅锤本体网格（仅保留铜锤锥体，无原硬直细棍）
            Mesh srcPlumbMesh = plumbBob.TryGetComponent<MeshFilter>(out var srcMf) ? srcMf.sharedMesh : null;
            Mesh bobOnlyMesh = GetOrCreateTrimmedPlumbBobConeMesh(srcPlumbMesh, bobLocalHeight);
            var bobVisualGo = new GameObject("PlumbBob_Visual");
            bobVisualGo.transform.SetParent(ropeRoot, false);
            bobVisualGo.transform.localPosition = new Vector3(0f, -ropeLocalLen, 0f);
            bobVisualGo.transform.localRotation = Quaternion.identity;
            var bobMf = bobVisualGo.AddComponent<MeshFilter>();
            bobMf.sharedMesh = bobOnlyMesh;
            var bobMr = bobVisualGo.AddComponent<MeshRenderer>();
            bobMr.sharedMaterial = bronzeMat
                ?? AssetDatabase.LoadAssetAtPath<Material>(MatBronzePath)
                ?? GetOrCreateZone0EmissiveMaterial("PlumbBobBronze.mat", new Color(0.56f, 0.44f, 0.24f, 1f), Color.black, 0.78f, 0.52f);

            // 4. 挂载并初始化 Verlet 多骨绳链驱动器
            var driver = GetOrAddComponent<PlumbRopeChainDriver>(plumbBob.gameObject);
            driver.pendulum = plumb;
            driver.topAnchor = ropeRoot;
            driver.bobAnchor = bobAnchor;
            driver.bobVisual = bobVisualGo.transform;
            driver.bobVisualTopOffset = Vector3.zero;
            driver.ropeBones = bones;
            driver.ropeLength = Vector3.Distance(ropeRoot.position, ropeRoot.TransformPoint(new Vector3(0f, -ropeLocalLen, 0f)));
            driver.InitializeChain();
        }

        static void WireScaleWeight(Transform weightTf, LeverScaleBalanceController scale, float massKg, string label, float visualScale, InteractableAudioProfile defaultAudio)
        {
            if (!weightTf) return;
            weightTf.localScale = Vector3.one * visualScale;
            var weight = GetOrAddComponent<LeverScaleWeightInteractable>(weightTf.gameObject);
            weight.scale = scale;
            weight.massKg = massKg;
            weight.weightLabel = label;
            weight.interactionAnchor = weightTf;
            weight.nearReach = 0.34f;
            weight.directGrabRadius = 0.24f;
            weight.panSnapRadius = 0.155f;
            weight.hangerSnapRadius = 0.155f;
            weight.panSurfaceSpreadRadius = 0.038f;
            weight.tableFreeRestRadius = 0.095f;
            weight.audioProfile = defaultAudio;
        }

        internal static void WireConcentricDiscPuzzle(GameObject altarRoot, GameObject outerDiscGo, GameObject innerDiscGo, GameObject lidGo = null)
        {
            if (!altarRoot || !outerDiscGo || !innerDiscGo) return;
            InteractableAudioProfile defaultAudio = LoadDefaultWoodAudio();

            var puzzle = GetOrAddComponent<ConcentricDiscPuzzleInteractable>(altarRoot);
            puzzle.outerDisc = outerDiscGo.transform;
            puzzle.innerDisc = innerDiscGo.transform;
            // 外盘 65° + 内盘 20°（相对差 45°）：对齐外盘 (-65° -> 0°) 后内盘落至 -45°（距 90° 对齐位最大偏角），确保内环必须独立旋转
            puzzle.outerStartDegrees = 65f;
            puzzle.innerStartDegrees = 20f;
            puzzle.requireManualEnable = false;
            puzzle.managedByCoordinator = false;
            puzzle.grabRadius = 0.14f;
            puzzle.tolerance = 8f;
            puzzle.enableRayTurn = true;
            puzzle.rayTurnMaxDistance = 2.2f;
            puzzle.audioProfile = defaultAudio;
            puzzle.solvedFlowNode = LoadThreeJinFlowNode("Flow_ThreeJin_DiscPuzzleSolved");

            // 为 匣盖_A1_Lid 装配精确贴合盒体后沿的独立铰链枢轴（匣盖_A1_Lid_HingePivot），消除开盖悬空脱节与穿模
            Transform boxTf = FindDeepChild(altarRoot.transform, "铜叶匣_A1_Box");
            Transform resolvedLid = lidGo ? lidGo.transform : FindDeepChild(altarRoot.transform, "匣盖_A1_Lid");
            Transform rewardLidTarget = resolvedLid;
            if (resolvedLid)
            {
                Transform hingePivot = altarRoot.transform.Find("匣盖_A1_Lid_HingePivot");
                if (!hingePivot)
                {
                    var hingeGo = new GameObject("匣盖_A1_Lid_HingePivot");
                    hingePivot = hingeGo.transform;
                    hingePivot.SetParent(altarRoot.transform, false);
                    Vector3 hingeLocal = boxTf
                        ? new Vector3(boxTf.localPosition.x, boxTf.localPosition.y + 0.094f, boxTf.localPosition.z + 0.095f)
                        : new Vector3(resolvedLid.localPosition.x, resolvedLid.localPosition.y - 0.016f, resolvedLid.localPosition.z + 0.095f);
                    hingePivot.localPosition = hingeLocal;
                    hingePivot.localRotation = Quaternion.identity;
                    hingePivot.localScale = Vector3.one;
                }
                if (resolvedLid.parent != hingePivot)
                    resolvedLid.SetParent(hingePivot, worldPositionStays: true);
                rewardLidTarget = hingePivot;
            }
            puzzle.rewardLid = rewardLidTarget;
            puzzle.lidHingeLocalOffset = Vector3.zero;
            puzzle.lidOpenLiftLocalOffset = Vector3.zero;
            puzzle.lidOpenEuler = new Vector3(102f, 0f, 0f);

            // 外盘把手精确贴合外青铜环（r=0.155 local ≈ 0.178m world），内盘把手精确位于内方盘中心提耳（r=0, 略高防外环遮挡）
            Transform outerHandle = EnsureChildAnchor(outerDiscGo.transform, "OuterDisc_Handle", new Vector3(0f, 0.045f, 0.155f));
            outerHandle.localPosition = new Vector3(0f, 0.045f, 0.155f);
            if (!outerHandle.TryGetComponent<SphereCollider>(out var oCol) || !oCol)
                oCol = outerHandle.gameObject.AddComponent<SphereCollider>();
            oCol.radius = 0.065f;
            oCol.isTrigger = false;
            if (!outerHandle.TryGetComponent<Rigidbody>(out var oRb) || !oRb)
            {
                oRb = outerHandle.gameObject.AddComponent<Rigidbody>();
                oRb.isKinematic = true;
                oRb.useGravity = false;
            }
            puzzle.outerHandle = outerHandle;

            Transform innerHandle = EnsureChildAnchor(innerDiscGo.transform, "InnerDisc_Handle", new Vector3(0f, 0.058f, 0f));
            innerHandle.localPosition = new Vector3(0f, 0.058f, 0f);
            if (!innerHandle.TryGetComponent<SphereCollider>(out var iCol) || !iCol)
                iCol = innerHandle.gameObject.AddComponent<SphereCollider>();
            iCol.radius = 0.065f;
            iCol.isTrigger = false;
            if (!innerHandle.TryGetComponent<Rigidbody>(out var iRb) || !iRb)
            {
                iRb = innerHandle.gameObject.AddComponent<Rigidbody>();
                iRb.isKinematic = true;
                iRb.useGravity = false;
            }
            puzzle.innerHandle = innerHandle;

            // 在铜叶匣 A1_Box 内部装配奖励铜叶（方圆规印）与独立拾取入匣模块，解谜开启匣盖后即可拿取并装入腕匣导槽
            Vector3 prizeLocalPos = boxTf
                ? new Vector3(boxTf.localPosition.x, boxTf.localPosition.y + 0.075f, boxTf.localPosition.z)
                : new Vector3(1.22f, 0.32f + 0.975f, 0.18f);
            Transform prizeRest = EnsureChildAnchor(altarRoot.transform, "CopperLeaf_PrizeRest", prizeLocalPos);
            prizeRest.localPosition = prizeLocalPos;
            prizeRest.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            Transform existingLeafTf = altarRoot.transform.Find("方圆规印_CopperLeaf");
            GameObject leafGo = existingLeafTf
                ? existingLeafTf.gameObject
                : PlacePrefab(FangyuanCopperLeafPath, altarRoot.transform, "方圆规印_CopperLeaf",
                    prizeRest.localPosition, Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
            if (leafGo)
            {
                leafGo.transform.localPosition = prizeRest.localPosition;
                leafGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                leafGo.transform.localScale = Vector3.one;

                if (!leafGo.TryGetComponent<BoxCollider>(out var leafCol) || !leafCol)
                    leafCol = leafGo.AddComponent<BoxCollider>();
                leafCol.center = new Vector3(0f, 0.0275f, 0f);
                leafCol.size = new Vector3(0.045f, 0.10f, 0.020f);
                leafCol.isTrigger = false;

                if (!leafGo.TryGetComponent<Rigidbody>(out var leafRb) || !leafRb)
                    leafRb = leafGo.AddComponent<Rigidbody>();
                leafRb.isKinematic = true;
                leafRb.useGravity = false;

                var leafPickup = GetOrAddComponent<CopperLeafPickupInteractable>(altarRoot);
                leafPickup.leaf = leafGo;
                leafPickup.prizeRest = prizeRest;
                leafPickup.leafId = "leaf.fangyuan";
                leafPickup.unlockTriggerSource = puzzle;
                leafPickup.unlockTriggerVerb = WorldTriggerVerbs.Solved;
                leafPickup.requireManualEnable = false;
                leafPickup.managedByCoordinator = false;
                leafPickup.autoCommitInventoryAndSeat = true;
                leafPickup.audioProfile = defaultAudio;
            }
        }

        static void BindThreeJinCopperLeavesToPlayer(Scene scene, InstalledPlayerRig rig)
        {
            if (!scene.IsValid() || rig == null || !rig.Player) return;

            LinearRpgController player = rig.Player;
            RpgItemInventory inventory = player.GetComponentInChildren<RpgItemInventory>(true);
            SnapZone leafSlot = null;
            if (player.wristMenu && player.wristMenu.wornDevice)
            {
                SnapZone[] zones = player.wristMenu.wornDevice.GetComponentsInChildren<SnapZone>(true);
                for (int i = 0; i < zones.Length; i++)
                {
                    if (!zones[i]) continue;
                    if (!leafSlot) leafSlot = zones[i];
                    if (zones[i].name.Contains("方圆")) { leafSlot = zones[i]; break; }
                }
            }
            Transform slotEntry = leafSlot
                ? (leafSlot.transform.Find("导向头对位 · 70毫米行程") ?? leafSlot.transform)
                : null;

            foreach (var rootObj in scene.GetRootGameObjects())
            {
                if (!rootObj) continue;
                foreach (var leaf in rootObj.GetComponentsInChildren<CopperLeafPickupInteractable>(true))
                {
                    if (!leaf) continue;
                    leaf.rpg = player;
                    leaf.inventory = inventory;
                    leaf.slot = leafSlot;
                    leaf.slotEntry = slotEntry;
                    leaf.RestoreFromProgress();
                }
            }
        }

        static void WireCourtyardCombatEncounter(
            Transform arenaRoot,
            string tag,
            Vector3 areaSize,
            (string enemyId, string name, Vector3 localPos, float yawDeg, Vector3 wpA, Vector3 wpB)[] spawns)
        {
            if (!arenaRoot || spawns == null || spawns.Length == 0) return;

            var areaGo = new GameObject($"{tag}_CombatArea");
            areaGo.transform.SetParent(arenaRoot, false);
            areaGo.transform.localPosition = new Vector3(0f, areaSize.y * 0.4f, 0f);
            var areaCol = areaGo.AddComponent<BoxCollider>();
            areaCol.isTrigger = true;
            areaCol.size = areaSize;

            var list = new List<CombatRoomEncounter.SpawnPoint>(spawns.Length);
            foreach (var s in spawns)
            {
                var spGo = new GameObject(s.name);
                spGo.transform.SetParent(arenaRoot, false);
                spGo.transform.localPosition = s.localPos;
                spGo.transform.localRotation = Quaternion.Euler(0f, s.yawDeg, 0f);

                var wpA = new GameObject($"{s.name}_PatrolA").transform;
                wpA.SetParent(arenaRoot, false);
                wpA.localPosition = s.wpA;
                var wpB = new GameObject($"{s.name}_PatrolB").transform;
                wpB.SetParent(arenaRoot, false);
                wpB.localPosition = s.wpB;

                var pace = spGo.AddComponent<NarutoVR.SealCombat.Enemies.EncounterEnemyPace>();
                pace.patrolSpeed = 0.85f;
                pace.engagedSpeed = 2.0f;
                pace.patrolWait = 1.2f;
                pace.patrolPoints = new[] { wpA, wpB };

                list.Add(new CombatRoomEncounter.SpawnPoint
                {
                    enemyId = string.IsNullOrWhiteSpace(s.enemyId) ? "canjiou" : s.enemyId,
                    point = spGo.transform,
                    isSummoned = false
                });
            }

            var encounter = GetOrAddComponent<CombatRoomEncounter>(arenaRoot.gameObject);
            encounter.area = areaCol;
            encounter.spawnPoints = list.ToArray();
            encounter.enemies = Array.Empty<NarutoVR.SealCombat.Enemies.EnemyController>();
            encounter.showEnemiesBeforeEngagement = true;
            encounter.alertGuardsOnEntry = true;
            encounter.previewDistance = 45f;
            encounter.enabled = true;

            var surface = GetOrAddComponent<NavMeshSurface>(arenaRoot.gameObject);
            surface.agentTypeID = 0; // 对齐 CanJiOu_Enemy 与 ZhiHuoCanJi_Enemy 的 Humanoid agentTypeID=0
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        }

        const string CourtyardNavMeshDir = "Assets/Scene/Chapter01_ThreeJin_NavMesh";

        static void BakeCourtyardArenaNavMeshes(Scene scene, StringBuilder sb)
        {
            if (!scene.IsValid()) return;
            Directory.CreateDirectory(CourtyardNavMeshDir);
            Physics.SyncTransforms();

            (string padName, string tag)[] arenas =
            {
                ("Empty3_EastPlatformA_Pad", "Empty3_EastA"),
                ("Empty5_EastPlatformB_Pad", "Empty5_EastB"),
            };

            foreach (var (padName, tag) in arenas)
            {
                GameObject padGo = null;
                foreach (var r in scene.GetRootGameObjects())
                {
                    if (!r) continue;
                    foreach (var t in r.GetComponentsInChildren<Transform>(true))
                    {
                        if (t && t.name == padName) { padGo = t.gameObject; break; }
                    }
                    if (padGo) break;
                }
                if (!padGo) continue;

                var surface = GetOrAddComponent<NavMeshSurface>(padGo);
                surface.agentTypeID = 0;
                surface.collectObjects = CollectObjects.Children;
                surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                surface.RemoveData();
                surface.BuildNavMesh();

                if (!surface.navMeshData)
                    throw new InvalidOperationException($"[ThreeJinWhitebox] 庭院平台 {padName} 烘焙 NavMesh 失败。");

                string navAssetPath = $"{CourtyardNavMeshDir}/{tag}_NavMesh.asset";
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(navAssetPath) != null)
                    AssetDatabase.DeleteAsset(navAssetPath);
                var builtData = surface.navMeshData;
                AssetDatabase.CreateAsset(builtData, navAssetPath);
                AssetDatabase.SaveAssets();

                surface.RemoveData();
                surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(navAssetPath);
                surface.AddData();
                EditorUtility.SetDirty(surface);
                sb?.AppendLine($"Arena NavMesh Baked: {padName} -> {navAssetPath}");
            }
        }

        internal static ChapterPineInkSupply EnsureThreeJinPineInkSupply(Transform root)
        {
            Transform suppliesTf = root ? root.Find("ThreeJin_ChapterSupplies") : null;
            if (!suppliesTf && !root)
            {
                var existing = GameObject.Find("ThreeJin_ChapterSupplies");
                if (existing) suppliesTf = existing.transform;
            }

            if (!suppliesTf)
            {
                var suppliesGo = new GameObject("ThreeJin_ChapterSupplies");
                if (root) suppliesGo.transform.SetParent(root, false);
                suppliesTf = suppliesGo.transform;
            }

            var supply = GetOrAddComponent<ChapterPineInkSupply>(suppliesTf.gameObject);
            supply.fallbackRecovery = AssetDatabase.LoadAssetAtPath<RestoreDuLiItemEffectSO>(PineInkRecoveryAssetPath);
            return supply;
        }

        static bool TryComputeRendererBounds(Transform target, out Bounds bounds)
        {
            bounds = new Bounds();
            bool hasBounds = false;
            if (!target) return false;
            foreach (var r in target.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                if (!hasBounds) { bounds = r.bounds; hasBounds = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return hasBounds;
        }

        internal static void BuildSongmoInkRackVisuals(Transform rackTf, Dictionary<string, Material> mats)
        {
            if (!rackTf) return;

            CreateBox(rackTf, "松墨补给木架_底座", new Vector3(0f, 0.45f, 0f), new Vector3(1.25f, 0.90f, 0.80f), mats["timber"]);
            CreateBox(rackTf, "松墨展示托", new Vector3(0f, 0.91f, 0f), new Vector3(0.24f, 0.02f, 0.14f), mats["slate"]);

            Transform existingPlaceholder = rackTf.Find("PineInkDisplayPlaceholder");
            if (existingPlaceholder)
                UnityEngine.Object.DestroyImmediate(existingPlaceholder.gameObject);

            var placeholder = new GameObject("PineInkDisplayPlaceholder").transform;
            placeholder.SetParent(rackTf, false);
            placeholder.localPosition = new Vector3(0f, 0.94f, 0f);

            Material inkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Items/PineInk_Charcoal.mat");
            if (!inkMat) inkMat = CreateUnpackedLitColorMat(new Color(0.082f, 0.086f, 0.094f, 1f), 0.05f, 0.25f);
            Material brassMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Items/PineInk_Brass.mat");
            if (!brassMat) brassMat = CreateUnpackedLitColorMat(new Color(0.48f, 0.36f, 0.20f, 1f), 0.80f, 0.55f);

            for (int i = 0; i < 3; i++)
            {
                GameObject seg = CreateBox(
                    placeholder,
                    $"展示松墨段_{i + 1}",
                    new Vector3((i - 1) * 0.028f, 0f, 0f),
                    new Vector3(0.024f, 0.018f, 0.036f),
                    inkMat);
                if (seg.TryGetComponent<Collider>(out var col) && col)
                    UnityEngine.Object.DestroyImmediate(col);
            }

            GameObject cuff = CreateBox(
                placeholder,
                "展示铜箍",
                new Vector3(-0.028f, 0f, 0f),
                new Vector3(0.030f, 0.022f, 0.042f),
                brassMat);
            if (cuff.TryGetComponent<Collider>(out var cuffCol) && cuffCol)
                UnityEngine.Object.DestroyImmediate(cuffCol);
        }

        static Material CreateUnpackedLitColorMat(Color baseColor, float metallic, float smoothness)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(lit);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        internal static void WireRationsChest(GameObject chestRoot)
        {
            if (!chestRoot) return;
            var chest = GetOrAddComponent<SupplyRewardContainerInteractable>(chestRoot);
            chest.rewardKind = SupplyRewardKind.ChapterRation;
            if (!chest.rationSupply)
                chest.rationSupply = UnityEngine.Object.FindFirstObjectByType<ChapterRationSupply>();

            Transform lid = FindDeepChild(chestRoot.transform, "Chest_Lid");
            Transform spawnAnchor = EnsureChildAnchor(chestRoot.transform, "ChestSpawnAnchor", new Vector3(0f, 0.38f, 0f));
            spawnAnchor.localPosition = new Vector3(0f, 0.38f, 0f);
            ConfigureContainer(chest, "三进行旅干粮补给箱", lid, spawnAnchor, lid ? lid : chestRoot.transform, "Flow_ThreeJin_EastARations");
        }

        internal static void WirePineInkRack(GameObject rackRoot, ChapterPineInkSupply pineInkSupply)
        {
            if (!rackRoot) return;
            var rack = GetOrAddComponent<SupplyRewardContainerInteractable>(rackRoot);
            rack.rewardKind = SupplyRewardKind.ChapterPineInk;
            rack.pineInkSupply = pineInkSupply ? pineInkSupply : EnsureThreeJinPineInkSupply(rackRoot.transform.parent);

            Transform spawnAnchor = EnsureChildAnchor(rackRoot.transform, "PineInkSpawnAnchor", new Vector3(0f, 0.95f, 0f));
            spawnAnchor.localPosition = new Vector3(0f, 0.95f, 0f);
            ConfigureContainer(rack, "三进醒神松墨补给架", null, spawnAnchor, spawnAnchor, "Flow_ThreeJin_EastBPineInk");
        }

        internal static void WireLootChest(GameObject chestRoot, string flowNodeName)
        {
            if (!chestRoot) return;
            var chest = GetOrAddComponent<LootContainerInteractable>(chestRoot);
            Transform lid = FindDeepChild(chestRoot.transform, "Chest_Lid");
            Transform spawnAnchor = EnsureChildAnchor(chestRoot.transform, "ChestSpawnAnchor", new Vector3(0f, 0.28f, 0f));
            spawnAnchor.localPosition = new Vector3(0f, 0.28f, 0f);
            ConfigureContainer(chest, "三进考工工坊搜索箱", lid, spawnAnchor, lid ? lid : chestRoot.transform, flowNodeName);
        }

        static void ConfigureContainer(
            LootContainerInteractable container,
            string configAssetName,
            Transform movingPart,
            Transform spawnAnchor,
            Transform interactionAnchor,
            string flowNodeAssetName)
        {
            container.config = AssetDatabase.LoadAssetAtPath<ContainerConfigSO>($"{ContainerConfigRoot}{configAssetName}.asset");
            container.movingPart = movingPart;
            container.spawnAnchor = spawnAnchor;
            container.interactionAnchor = interactionAnchor;
            container.completionFlowNode = string.IsNullOrWhiteSpace(flowNodeAssetName) ? null : LoadThreeJinFlowNode(flowNodeAssetName);
            container.audioProfile = LoadDefaultWoodAudio();
        }

        internal static void WireWaterwheelRotator(GameObject waterwheelRoot)
        {
            if (!waterwheelRoot) return;
            var rotator = GetOrAddComponent<WaterwheelRotator>(waterwheelRoot);
            rotator.wheelRotor = FindDeepChild(waterwheelRoot.transform, "Waterwheel_Rotor");
            rotator.driveGear = FindDeepChild(waterwheelRoot.transform, "Waterwheel_DriveGear");
            rotator.localAxis = Vector3.right;
            rotator.rpm = 6f;
            rotator.gearRatio = 1.5f;
        }

        internal static void WireDriveShaftRotator(GameObject gb08Root)
        {
            if (!gb08Root) return;
            var rotator = GetOrAddComponent<WaterwheelRotator>(gb08Root);
            rotator.wheelRotor = FindDeepChild(gb08Root.transform, "GB08_DriveShaft_Rotor");
            rotator.driveGear = null;
            rotator.localAxis = Vector3.right;
            rotator.rpm = 9f;
            rotator.gearRatio = 1f;
        }

        internal static void WireBrokenArmillaryRotator(GameObject armillaryRoot)
        {
            if (!armillaryRoot) return;
            var sharedMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Models/机关/残破浑仪/残破浑仪.mat");
            if (sharedMat)
            {
                foreach (var mr in armillaryRoot.GetComponentsInChildren<MeshRenderer>(true))
                    mr.sharedMaterial = sharedMat;
            }

            var rotator = GetOrAddComponent<BrokenArmillaryRotator>(armillaryRoot);
            rotator.ringA = FindDeepChild(armillaryRoot.transform, "Armillary_RingA");
            rotator.ringB = FindDeepChild(armillaryRoot.transform, "Armillary_RingB");
            rotator.axisA = new Vector3(0.32f, 0.92f, 0.22f);
            rotator.speedDegPerSecA = 8.5f;
            rotator.axisB = new Vector3(-0.25f, 0.94f, -0.22f);
            rotator.speedDegPerSecB = -13.5f;
            rotator.hoverAmplitudeB = 0.018f;
            rotator.hoverSpeedB = 1.35f;
        }

        static Transform FindDeepChild(Transform root, string exactName)
        {
            if (!root) return null;
            if (root.name == exactName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindDeepChild(root.GetChild(i), exactName);
                if (found) return found;
            }
            return null;
        }

        static Transform EnsureChildAnchor(Transform parent, string anchorName, Vector3 localOffset)
        {
            if (!parent) return null;
            var existing = parent.Find(anchorName);
            if (existing) return existing;
            var go = new GameObject(anchorName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localOffset;
            return go.transform;
        }

        // ==================================================================
        // 8. 崖端终点 · GB05 咬合岩壁关隘石门楼 + 空置⑧ 远景二章百米衡梁剪影
        // ==================================================================
        static void BuildCliffPortalTerminus(Transform parent, Dictionary<string, Material> mats, StringBuilder sb)
        {
            float baseY = 1.80f;
            CreateBox(parent, "凌虚悬石桥 (6×7m)", new Vector3(0f, baseY - 0.335f, 135.48f), new Vector3(6.0f, 0.70f, 6.96f), mats["stone"]);
            BuildStoneParapetZ(parent, mats, "悬桥西护栏", -2.85f, 132.1f, 138.85f, baseY + 0.015f);
            BuildStoneParapetZ(parent, mats, "悬桥东护栏",  2.85f, 132.1f, 138.85f, baseY + 0.015f);

            CreateBox(parent, "凌虚崖端关台石面 (16×10m)", new Vector3(0f, baseY - 0.435f, 144.02f), new Vector3(16.0f, 0.90f, 10.0f), mats["stone"]);
            CreateBox(parent, "凌虚关台下撑主岩柱", new Vector3(0f, -16.3f, 144.02f), new Vector3(14.0f, 35.4f, 8.8f), mats["cliff"]);

            float py = baseY + 0.015f;
            var gb05 = PlaceGreybox(Gb05CliffGatehousePath, parent, "GB05_FortifiedCliffGatehouse",
                new Vector3(0f, py, 143.5f), Quaternion.identity, Vector3.one, mats);
            EnsureCliffChapter02TravelGate(gb05 ? gb05.transform : parent);
            // 崖关门楼中轴通行隐形平顺地坪碰撞体，防止 GB05 门槛出现细微卡边
            var gateFloorColGo = new GameObject("GB05_SmoothCenterPassageFloor");
            gateFloorColGo.transform.SetParent(parent, false);
            gateFloorColGo.transform.position = new Vector3(0f, py - 0.06f, 143.5f);
            var gateFloorBox = gateFloorColGo.AddComponent<BoxCollider>();
            gateFloorBox.size = new Vector3(4.2f, 0.12f, 6.0f);
            PlacePrefab(RockPath, parent, "左关墙咬合山岩_StrataRock", new Vector3(-7.8f, py - 0.15f, 143.5f), Quaternion.Euler(0f, 25f, 0f), Vector3.one * 2.0f);
            PlacePrefab(RockPath, parent, "右关墙咬合山岩_StrataRock", new Vector3( 7.8f, py - 0.15f, 143.5f), Quaternion.Euler(0f, -35f, 0f), Vector3.one * 2.0f);
            PlacePrefab(CliffGateCrownPath, parent, "崖关青铜石冠 · CliffGateCrown",
                new Vector3(0f, py + 6.48f, 143.5f), Quaternion.identity, new Vector3(1.65f, 1.25f, 1.35f));

            BuildStoneParapetX(parent, mats, "崖台南西栏", -7.7f, -3.05f, 139.20f, py);
            BuildStoneParapetX(parent, mats, "崖台南东栏",  3.05f,  7.7f, 139.20f, py);
            BuildStoneParapetX(parent, mats, "崖台外沿西栏", -7.7f, -2.5f, 148.85f, py);
            BuildStoneParapetX(parent, mats, "崖台外沿东栏",  2.5f,  7.7f, 148.85f, py);
            BuildStoneParapetZ(parent, mats, "崖台西缘栏", -7.85f, 139.20f, 148.85f, py);
            BuildStoneParapetZ(parent, mats, "崖台东缘栏",  7.85f, 139.20f, 148.85f, py);

            // 空置 ⑧：关外云海远景第二章百米断衡悬梁剪影（X=+54, Z=246 坐实谷底 -34m，彻底避让 GraniteSpire_NNE）
            var ch2 = new GameObject("Empty8_Ch02_DistantBalanceBeamSilhouette").transform;
            ch2.SetParent(parent, false);
            ch2.localPosition = new Vector3(54.0f, -34.0f, 246.0f);
            PlacePrefab(GraniteSpirePath, ch2, "Distant_Ch02_CliffPeak", new Vector3(0f, 0f, 0f), Quaternion.Euler(0f, 32f, 0f), new Vector3(1.65f, 1.55f, 1.55f));
            var beamPylon = CreateBox(ch2, "Distant_Beam_Pylon", new Vector3(0f, 56f, -3f), new Vector3(3.4f, 24f, 3.4f), mats["bronze"]);
            var balanceBeam = CreateBox(ch2, "Distant_100m_BalanceBeam", new Vector3(-2f, 67f, -3f), new Vector3(48f, 2.6f, 2.8f), mats["bronze"]);
            balanceBeam.transform.localRotation = Quaternion.Euler(0f, -12f, -6f);
            foreach (var col in ch2.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.DestroyImmediate(col);

            sb.AppendLine("Cliff Terminus: Bridge 6x7m + GB05 @ (0,1.81,143.5) + Empty8 Ch2 Distant Balance Beam Silhouette @ (+54,-34,246)");
        }

        static void BuildStoneParapetZ(Transform parent, Dictionary<string, Material> mats, string label, float x, float zStart, float zEnd, float baseY)
        {
            var g = new GameObject(label).transform;
            g.SetParent(parent, false);
            float len = Mathf.Abs(zEnd - zStart);
            float zMid = (zStart + zEnd) * 0.5f;
            CreateBox(g, "地袱石条", new Vector3(x, baseY + 0.10f, zMid), new Vector3(0.26f, 0.20f, len), mats["wall"]);
            CreateBox(g, "石栏扶手", new Vector3(x, baseY + 0.72f, zMid), new Vector3(0.22f, 0.14f, len), mats["slate"]);
            for (float z = zStart; z <= zEnd + 0.05f; z += 1.75f)
                CreateBox(g, "石望柱", new Vector3(x, baseY + 0.45f, z), new Vector3(0.30f, 0.90f, 0.30f), mats["slate"]);
        }

        static void BuildStoneParapetX(Transform parent, Dictionary<string, Material> mats, string label, float xStart, float xEnd, float z, float baseY)
        {
            var g = new GameObject(label).transform;
            g.SetParent(parent, false);
            float len = Mathf.Abs(xEnd - xStart);
            float xMid = (xStart + xEnd) * 0.5f;
            CreateBox(g, "地袱石条", new Vector3(xMid, baseY + 0.10f, z), new Vector3(len, 0.20f, 0.26f), mats["wall"]);
            CreateBox(g, "石栏扶手", new Vector3(xMid, baseY + 0.72f, z), new Vector3(len, 0.14f, 0.22f), mats["slate"]);
            for (float x = xStart; x <= xEnd + 0.05f; x += 1.95f)
                CreateBox(g, "石望柱", new Vector3(x, baseY + 0.45f, z), new Vector3(0.30f, 0.90f, 0.30f), mats["slate"]);
        }

        // ==================================================================
        // 9. 山松与草甸点景（避让 X=+15.8 东侧水系与东移后的预留石台 A/B/C）
        // ==================================================================
        static void BuildCourtyardNatureAndFoliage(Transform parent)
        {
            var pines = new (Vector3 pos, float scale, float yaw)[]
            {
                // 一进左右留白山松
                (new Vector3(-13.5f, 0.0f, 52.0f), 0.95f, 22f),
                (new Vector3(11.2f,  0.0f, 56.0f), 1.00f, -35f),
                (new Vector3(-30.5f, 0.0f, 57.5f), 1.05f, 65f),
                (new Vector3(32.5f,  0.0f, 37.5f), 0.90f, 110f),
                // 二进庭院内点缀（避开 Z=79 主跨门通廊与 Z=85..89 旁落水尺齿轮组）
                (new Vector3(-13.5f, 0.90f, 70f),  1.00f, 40f),
                (new Vector3(11.2f,  0.90f, 68f),  1.05f, -50f),
                (new Vector3(-33.5f, 0.90f, 91f),  0.95f, 15f),
                (new Vector3(34.5f,  0.90f, 66f),  1.00f, 140f),
                // 三进观象台旁崖松（避开 X=+15.8 渠道与 Z=104.5/115 双平桥）
                (new Vector3(19.2f,  1.80f, 127f), 1.10f, -15f),
                (new Vector3(32.5f,  1.80f, 127f), 1.10f, 85f),
                (new Vector3(-29.0f, 1.80f, 122f), 1.20f, 30f),
                (new Vector3(-28.0f, 1.80f, 104f), 1.00f, -70f),
            };
            foreach (var p in pines)
                PlacePrefab(PinePath, parent, "庭院山松_MountainPine", p.pos, Quaternion.Euler(0f, p.yaw, 0f), Vector3.one * p.scale);

            var rocks = new (Vector3 pos, float scale, float yaw)[]
            {
                (new Vector3(-15f, -0.3f, 60.5f), 0.9f, 15f),
                (new Vector3(12f, -0.3f, 60.8f),  0.9f, -45f),
                (new Vector3(-16f, 0.6f, 96.5f),  0.95f, 75f),
                (new Vector3(12f, 0.6f, 96.8f),   0.85f, -20f),
                (new Vector3(29f, 1.5f, 128f),    1.3f, 35f),
                (new Vector3(-28f, 1.5f, 129f),   1.2f, -60f),
            };
            foreach (var r in rocks)
                PlacePrefab(RockPath, parent, "护坡层岩_StrataRock", r.pos, Quaternion.Euler(0f, r.yaw, 0f), Vector3.one * r.scale);

            var grassSpots = new (string path, Vector3 pos)[]
            {
                (DenseMeadowPath, new Vector3(-11f,  0.0f, 47f)),
                (FlowerBankPath,  new Vector3(-10f,  0.0f, 52f)),
                (DenseMeadowPath, new Vector3(11f,   0.0f, 41f)),
                (ShortVergePath,  new Vector3(10.5f, 0.0f, 56f)),
                (DenseMeadowPath, new Vector3(-12f,  0.90f, 75f)),
                (FlowerBankPath,  new Vector3(11.5f, 0.90f, 72f)),
                (DenseMeadowPath, new Vector3(19.2f, 1.80f, 110f)),
                (FlowerBankPath,  new Vector3(19.2f, 1.80f, 122f)),
            };
            foreach (var g in grassSpots)
                PlacePrefab(g.path, parent, "庭院草簇", g.pos, Quaternion.identity, Vector3.one);
        }

        // ==================================================================
        // 建筑与模块组装小助手
        // ==================================================================
        static void BuildPitchedSideHall(Transform parent, Dictionary<string, Material> mats, string name,
            Vector3 floorCenter, float widthX, float depthZ, float plinthH, bool faceEast)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.position = floorCenter;

            CreateBox(g, "石砌台基", new Vector3(0f, plinthH * 0.5f, 0f), new Vector3(widthX, plinthH, depthZ), mats["slate"]);
            CreateBox(g, "上台面石板", new Vector3(0f, plinthH + 0.025f, 0f), new Vector3(widthX - 0.3f, 0.05f, depthZ - 0.3f), mats["paving"]);

            float wallBot = plinthH + 0.05f;
            float wallH = 3.2f;
            float backX = faceEast ? -widthX * 0.42f : widthX * 0.42f;
            float frontX = faceEast ? widthX * 0.38f : -widthX * 0.38f;
            CreateBox(g, "后檐实墙", new Vector3(backX, wallBot + wallH * 0.5f, 0f), new Vector3(0.45f, wallH, depthZ - 0.8f), mats["lime"]);
            CreateBox(g, "山墙_南", new Vector3(faceEast ? 0.25f : -0.25f, wallBot + wallH * 0.5f, -depthZ * 0.46f), new Vector3(widthX - 1.6f, wallH, 0.45f), mats["lime"]);
            CreateBox(g, "山墙_北", new Vector3(faceEast ? 0.25f : -0.25f, wallBot + wallH * 0.5f, depthZ * 0.46f), new Vector3(widthX - 1.6f, wallH, 0.45f), mats["lime"]);

            int cols = 5;
            for (int i = 0; i < cols; i++)
            {
                float zc = Mathf.Lerp(-depthZ * 0.40f, depthZ * 0.40f, i / (float)(cols - 1));
                CreateBox(g, $"檐柱_{i}", new Vector3(frontX, wallBot + wallH * 0.5f, zc), new Vector3(0.32f, wallH, 0.32f), mats["timber"]);
            }

            float sx = depthZ / 14.5f;
            float sz = (widthX + 1.2f) / 9.08f;
            PlacePrefab(LowWingPath, g, "先秦直坡大顶_CourtLowWing",
                new Vector3(0f, wallBot + wallH - 0.1f, 0f),
                Quaternion.Euler(0f, 90f, 0f),
                new Vector3(sx, 1.15f, sz));
        }

        static void BuildLowCornerPavilion(Transform parent, Dictionary<string, Material> mats, string name,
            Vector3 floorCenter, float widthX, float depthZ, float plinthH)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.position = floorCenter;

            CreateBox(g, "高石台基", new Vector3(0f, plinthH * 0.5f, 0f), new Vector3(widthX, plinthH, depthZ), mats["slate"]);
            CreateBox(g, "上台面石板", new Vector3(0f, plinthH - 0.015f, 0f), new Vector3(widthX - 0.3f, 0.04f, depthZ - 0.3f), mats["paving"]);
            float h = 2.9f;
            CreateBox(g, "北背实墙", new Vector3(0f, plinthH + h * 0.5f, depthZ * 0.42f), new Vector3(widthX - 0.8f, h, 0.42f), mats["lime"]);
            for (int ix = -1; ix <= 1; ix++)
                CreateBox(g, $"前檐木柱_{ix}", new Vector3(ix * (widthX * 0.36f), plinthH + h * 0.5f, -depthZ * 0.36f), new Vector3(0.3f, h, 0.3f), mats["timber"]);

            PlacePrefab(LowWingPath, g, "先秦角坊屋顶_CourtLowWing",
                new Vector3(0f, plinthH + h - 0.1f, 0f),
                Quaternion.identity,
                new Vector3(widthX / 14.5f, 1.0f, depthZ / 8.8f));
        }

        static Transform BuildArenaPad(Transform parent, Dictionary<string, Material> mats, string name,
            Vector3 floorCenter, float widthX, float depthZ, float[] westGapZCenters = null, float westGapWidth = 3.6f)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.position = floorCenter;

            CreateBox(g, "石台基座垫层 (Top=+0.16m)", new Vector3(0f, 0.10f, 0f), new Vector3(widthX - 0.12f, 0.12f, depthZ - 0.12f), mats["paving"]);
            float bar = 0.22f, h = 0.20f;
            CreateBox(g, "边沿压石_北", new Vector3(0f, h * 0.5f + 0.02f,  depthZ * 0.5f + bar * 0.5f), new Vector3(widthX + bar * 2f, h, bar), mats["slate"]);
            CreateBox(g, "边沿压石_南", new Vector3(0f, h * 0.5f + 0.02f, -depthZ * 0.5f - bar * 0.5f), new Vector3(widthX + bar * 2f, h, bar), mats["slate"]);
            CreateBox(g, "边沿压石_东", new Vector3( widthX * 0.5f + bar * 0.5f, h * 0.5f + 0.02f, 0f), new Vector3(bar, h, depthZ - 0.04f), mats["slate"]);

            float westX = -widthX * 0.5f - bar * 0.5f;
            float zMin = -depthZ * 0.5f + 0.02f;
            float zMax =  depthZ * 0.5f - 0.02f;
            if (westGapZCenters == null || westGapZCenters.Length == 0)
            {
                CreateBox(g, "边沿压石_西", new Vector3(westX, h * 0.5f + 0.02f, 0f), new Vector3(bar, h, depthZ - 0.04f), mats["slate"]);
            }
            else
            {
                Array.Sort(westGapZCenters);
                float cursor = zMin;
                int segIdx = 0;
                for (int i = 0; i < westGapZCenters.Length; i++)
                {
                    float gStart = Mathf.Max(zMin, westGapZCenters[i] - westGapWidth * 0.5f);
                    float gEnd = Mathf.Min(zMax, westGapZCenters[i] + westGapWidth * 0.5f);
                    if (gStart - cursor > 0.15f)
                        CreateBox(g, $"边沿压石_西_{segIdx++}", new Vector3(westX, h * 0.5f + 0.02f, (cursor + gStart) * 0.5f),
                            new Vector3(bar, h, gStart - cursor), mats["slate"]);
                    cursor = Mathf.Max(cursor, gEnd);
                }
                if (zMax - cursor > 0.15f)
                    CreateBox(g, $"边沿压石_西_{segIdx}", new Vector3(westX, h * 0.5f + 0.02f, (cursor + zMax) * 0.5f),
                        new Vector3(bar, h, zMax - cursor), mats["slate"]);
            }
            return g;
        }

        static void CreateSearchBoxWhitebox(Transform parent, Dictionary<string, Material> mats, string name, Vector3 pos, bool isBronze)
        {
            var box = new GameObject(name).transform;
            box.SetParent(parent, false);
            box.localPosition = pos;
            CreateBox(box, "箱体", new Vector3(0f, 0.34f, 0f), new Vector3(1.35f, 0.68f, 0.85f), mats[isBronze ? "bronze" : "timber"]);
            CreateBox(box, "盖板", new Vector3(0f, 0.72f, 0f), new Vector3(1.42f, 0.10f, 0.92f), mats[isBronze ? "slate" : "bronze"]);
        }

        static void BuildTimberWorkbench(Transform parent, Dictionary<string, Material> mats, string name,
            Vector3 floorPos, float yawDeg, float widthX, float depthZ, float height)
        {
            var bench = new GameObject(name).transform;
            bench.SetParent(parent, false);
            bench.localPosition = floorPos;
            bench.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

            const float topThick = 0.08f;
            float legH = height - topThick;
            CreateBox(bench, "实木案面", new Vector3(0f, height - topThick * 0.5f, 0f), new Vector3(widthX, topThick, depthZ), mats["timber"]);

            float legW = 0.09f;
            float lx = widthX * 0.5f - legW * 0.8f;
            float lz = depthZ * 0.5f - legW * 0.8f;
            foreach (float sx in new[] { -1f, 1f })
            {
                foreach (float sz in new[] { -1f, 1f })
                {
                    CreateBox(bench, $"案腿_{(sx < 0 ? "L" : "R")}_{(sz < 0 ? "F" : "B")}",
                        new Vector3(sx * lx, legH * 0.5f, sz * lz), new Vector3(legW, legH, legW), mats["timber"]);
                    CreateBox(bench, $"铜包角_{(sx < 0 ? "L" : "R")}_{(sz < 0 ? "F" : "B")}",
                        new Vector3(sx * (widthX * 0.5f - 0.03f), height - topThick * 0.5f, sz * (depthZ * 0.5f - 0.03f)),
                        new Vector3(0.08f, topThick + 0.01f, 0.08f), mats["bronze"]);
                }
            }

            CreateBox(bench, "下层连枨搁板", new Vector3(0f, 0.22f, 0f), new Vector3(widthX - 0.18f, 0.045f, depthZ - 0.18f), mats["timber"]);
            CreateBox(bench, "前横枨", new Vector3(0f, height - topThick - 0.05f, -lz), new Vector3(lx * 2f - legW, 0.08f, 0.045f), mats["timber"]);
            CreateBox(bench, "后横枨", new Vector3(0f, height - topThick - 0.05f,  lz), new Vector3(lx * 2f - legW, 0.08f, 0.045f), mats["timber"]);
        }

        static void TileWallX(Transform parent, string label, float xStart, float xEnd, float z, float y, float yScale,
            Dictionary<string, Material> mats = null)
        {
            var root = new GameObject(label).transform;
            root.SetParent(parent, false);
            for (float x = xStart + 1.0f; x <= xEnd - 0.8f; x += 2.0f)
                PlacePrefab(WallStraightPath, root, "WallStraight", new Vector3(x, y, z), Quaternion.identity, new Vector3(1f, yScale, 1f));

            if (mats != null && TryComputeRendererBounds(root, out Bounds wb) && wb.size.y > 0.25f)
            {
                float span = Mathf.Abs(xEnd - xStart);
                float cx = 0.5f * (xStart + xEnd);
                float thick = Mathf.Clamp(wb.size.z, 0.30f, 0.54f);
                CreateDecorativeBox(root, "Coping_Eave", new Vector3(cx, wb.max.y + 0.03f, z), new Vector3(span + 0.14f, 0.08f, thick + 0.22f), mats["slate"]);
                CreateDecorativeBox(root, "Coping_Ridge", new Vector3(cx, wb.max.y + 0.09f, z), new Vector3(span + 0.14f, 0.06f, thick + 0.06f), mats["slate"]);

                if (span >= 1.2f)
                {
                    float[] endXs = { xStart + 0.22f, xEnd - 0.22f };
                    for (int i = 0; i < endXs.Length; i++)
                    {
                        CreateDecorativeBox(root, $"Pilaster_{i}", new Vector3(endXs[i], wb.min.y + (wb.size.y + 0.12f) * 0.5f, z),
                            new Vector3(0.46f, wb.size.y + 0.12f, thick + 0.16f), mats["stone"]);
                        CreateDecorativeBox(root, $"PilasterCap_{i}", new Vector3(endXs[i], wb.max.y + 0.14f, z),
                            new Vector3(0.54f, 0.08f, thick + 0.24f), mats["slate"]);
                    }
                }
            }
        }

        static void TileWallZ(Transform parent, string label, float x, float zStart, float zEnd, float y, float yScale,
            Dictionary<string, Material> mats = null)
        {
            var root = new GameObject(label).transform;
            root.SetParent(parent, false);
            for (float z = zStart + 1.0f; z <= zEnd - 0.8f; z += 2.0f)
                PlacePrefab(WallStraightPath, root, "WallStraight", new Vector3(x, y, z), Quaternion.Euler(0f, 90f, 0f), new Vector3(1f, yScale, 1f));

            if (mats != null && TryComputeRendererBounds(root, out Bounds wb) && wb.size.y > 0.25f)
            {
                float span = Mathf.Abs(zEnd - zStart);
                float cz = 0.5f * (zStart + zEnd);
                float thick = Mathf.Clamp(wb.size.x, 0.30f, 0.54f);
                CreateDecorativeBox(root, "Coping_Eave", new Vector3(x, wb.max.y + 0.03f, cz), new Vector3(thick + 0.22f, 0.08f, span + 0.14f), mats["slate"]);
                CreateDecorativeBox(root, "Coping_Ridge", new Vector3(x, wb.max.y + 0.09f, cz), new Vector3(thick + 0.06f, 0.06f, span + 0.14f), mats["slate"]);

                if (span >= 1.2f)
                {
                    float[] endZs = { zStart + 0.22f, zEnd - 0.22f };
                    for (int i = 0; i < endZs.Length; i++)
                    {
                        CreateDecorativeBox(root, $"Pilaster_{i}", new Vector3(x, wb.min.y + (wb.size.y + 0.12f) * 0.5f, endZs[i]),
                            new Vector3(thick + 0.16f, wb.size.y + 0.12f, 0.46f), mats["stone"]);
                        CreateDecorativeBox(root, $"PilasterCap_{i}", new Vector3(x, wb.max.y + 0.14f, endZs[i]),
                            new Vector3(thick + 0.24f, 0.08f, 0.54f), mats["slate"]);
                    }
                }
            }
        }

        static void ApplyPreQinSlateRoofTint(GameObject pavilionGo, Material slateFallback)
        {
            if (!pavilionGo) return;
            Directory.CreateDirectory(Path.GetFullPath(Zone0MeshOutDir));
            const string RoofMatPath = Zone0MeshOutDir + "天仪阁青石瓦.mat";
            Material slateTileMat = AssetDatabase.LoadAssetAtPath<Material>(RoofMatPath);

            foreach (var mr in pavilionGo.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mr) continue;
                var sm = mr.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < sm.Length; i++)
                {
                    var cur = sm[i];
                    if (!cur) continue;
                    bool isRoof = cur.name.IndexOf("Tile", StringComparison.OrdinalIgnoreCase) >= 0
                               || mr.gameObject.name.Contains("屋面");
                    if (!isRoof) continue;

                    if (slateTileMat == null)
                    {
                        slateTileMat = new Material(cur.shader && cur.shader.name.Contains("Universal Render Pipeline") ? cur : slateFallback);
                        slateTileMat.name = "TianyiSlateRoofTile";
                        AssetDatabase.CreateAsset(slateTileMat, RoofMatPath);
                    }
                    // 保留天仪阁原本瓦楞贴图，仅压暗调冷为先秦青灰板瓦色调（不改原木构与天仪仪象材质）
                    if (slateTileMat.HasProperty("_BaseColor"))
                        slateTileMat.SetColor("_BaseColor", new Color(0.42f, 0.46f, 0.50f, 1f));
                    if (slateTileMat.HasProperty("_Smoothness"))
                        slateTileMat.SetFloat("_Smoothness", 0.18f);
                    EditorUtility.SetDirty(slateTileMat);
                    sm[i] = slateTileMat;
                    changed = true;
                }
                if (changed) mr.sharedMaterials = sm;
            }
        }

        static void TileGalleryZ(Transform parent, string label, float x, float zStart, float zEnd, float y, float yaw)
        {
            var root = new GameObject(label).transform;
            root.SetParent(parent, false);
            for (float z = zStart + 1.5f; z <= zEnd - 1.2f; z += 3.0f)
                PlacePrefab(GalleryStraightPath, root, "GalleryStraight", new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one);
        }

        static void TilePlatformRetainingEdge(Transform parent, string label, float xStart, float xEnd, float z, float y, float gapHalfX, float waterGapX, float waterHalfW)
        {
            var root = new GameObject(label).transform;
            root.SetParent(parent, false);
            for (float x = xStart + 1.0f; x <= xEnd - 0.8f; x += 2.0f)
            {
                if (Mathf.Abs(x) < gapHalfX) continue;
                if (Mathf.Abs(x - waterGapX) < waterHalfW) continue;
                PlacePrefab(PlatformEdgePath, root, "PlatformEdge", new Vector3(x, y, z), Quaternion.identity, Vector3.one);
            }
        }

        static GameObject CreateSlopeRamp(Transform parent, Dictionary<string, Material> mats, string name,
            Vector3 start, Vector3 end, float width, bool visible = true, bool localSpace = false, string matKey = "stone")
        {
            Vector3 delta = end - start;
            float horiz = new Vector2(delta.x, delta.z).magnitude;
            float angle = Mathf.Atan2(delta.y, horiz) * Mathf.Rad2Deg;
            float yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            Vector3 dir = delta.sqrMagnitude > 1e-6f ? delta.normalized : Vector3.forward;

            // 底端向地面之下顺延 0.18m 埋入消除翘边唇缘，顶端精确止于 end.y（零凸起）
            const float buryBack = 0.18f;
            const float thickness = 0.24f;
            Vector3 startBuried = start - dir * buryBack;
            float totalLen = Vector3.Distance(startBuried, end);
            Quaternion rot = Quaternion.Euler(-angle, yaw, 0f);
            Vector3 topCenter = (startBuried + end) * 0.5f;
            Vector3 boxCenter = topCenter - (rot * Vector3.up) * (thickness * 0.5f);

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            if (localSpace)
            {
                go.transform.localPosition = boxCenter;
                go.transform.localRotation = rot;
            }
            else
            {
                go.transform.position = boxCenter;
                go.transform.rotation = rot;
            }
            go.transform.localScale = new Vector3(width, thickness, totalLen);

            if (go.TryGetComponent<Renderer>(out var mr) && mr)
            {
                if (visible)
                {
                    if (mats != null && mats.TryGetValue(matKey, out var m) && m) mr.sharedMaterial = m;
                }
                else
                {
                    mr.enabled = false;
                }
            }
            return go;
        }

        static void BuildStoneStairsWithSmoothRamp(Transform parent, Dictionary<string, Material> mats, string name,
            Vector3 bottomCenter, Vector3 topCenter, float width, int stepCount = 3, bool localSpace = false)
        {
            var grp = new GameObject(name).transform;
            grp.SetParent(parent, false);

            Vector3 delta = topCenter - bottomCenter;
            float rise = delta.y;
            Vector3 horizDelta = new Vector3(delta.x, 0f, delta.z);
            float run = horizDelta.magnitude;
            float yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            Quaternion horizRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 fwd = run > 0.001f ? horizDelta / run : Vector3.forward;

            // 1. 连续隐形平滑斜坡碰撞体（供 VR 胶囊体零卡顿上下）
            CreateSlopeRamp(grp, mats, name + "_SmoothRampCollider", bottomCenter, topCenter, width,
                visible: false, localSpace: localSpace, matKey: "slate");

            // 2. 可见青灰石 Box-UV 石阶（移除独立台阶碰撞体，避免垂直踢脚面阻挡 CapsuleCast）
            int steps = Mathf.Max(2, stepCount);
            float stepRun = run / steps;
            float stepRise = rise / steps;
            for (int i = 0; i < steps; i++)
            {
                float frac0 = i / (float)steps;
                float frac1 = (i + 1) / (float)steps;
                float topY = bottomCenter.y + rise * frac1;
                float stepHeight = (topY - bottomCenter.y) + 0.06f;
                Vector3 pos = bottomCenter + fwd * (run * (frac0 + frac1) * 0.5f);
                pos.y = topY - stepHeight * 0.5f;

                var step = CreateBox(grp, $"青灰石台阶_{i + 1}", pos, new Vector3(width, stepHeight, stepRun + 0.04f), mats["slate"]);
                if (localSpace)
                {
                    step.transform.localPosition = pos;
                    step.transform.localRotation = horizRot;
                }
                else
                {
                    step.transform.position = pos;
                    step.transform.rotation = horizRot;
                }
                if (step.TryGetComponent<Collider>(out var col) && col)
                    UnityEngine.Object.DestroyImmediate(col);
            }
        }

        static void BuildSmoothStairRampCollider(GameObject gb03, Dictionary<string, Material> mats,
            float lowerY, float upperY, float clearWidth)
        {
            if (!gb03 || !TryComputeRendererBounds(gb03.transform, out Bounds b)) return;
            Transform host = gb03.transform.parent ? gb03.transform.parent : gb03.transform;
            float zLow = b.min.z + 0.25f;
            float zHigh = b.max.z - 0.15f;
            CreateSlopeRamp(host, mats, "GB03_SmoothRampCollider",
                new Vector3(b.center.x, lowerY, zLow),
                new Vector3(b.center.x, upperY, zHigh),
                clearWidth, visible: false, localSpace: false, matKey: "slate");

            // 两侧石栏扶墙碰撞体（挂于未缩放的父节点，避免 1.38x 缩放串扰宽度）
            float wallOffset = clearWidth * 0.5f + 0.30f;
            foreach (float sign in new[] { -1f, 1f })
            {
                var wallGo = new GameObject(sign < 0 ? "GB03_CheekWall_W" : "GB03_CheekWall_E");
                wallGo.transform.SetParent(host, false);
                wallGo.transform.position = new Vector3(b.center.x + sign * wallOffset, (lowerY + upperY) * 0.5f + 0.45f, b.center.z);
                var box = wallGo.AddComponent<BoxCollider>();
                box.size = new Vector3(0.56f, 1.50f, b.size.z);
            }

            // 确保任意嵌套子节点的 GB03_SteppedTerraceStairs* 均满足 ValidateThreeJinPlayableScene 碰撞体校验
            EnsureMatchingChildCollider(gb03.transform, "GB03_SteppedTerraceStairs",
                new Vector3(b.center.x, lowerY - 0.25f, b.center.z));
        }

        static void BuildCanalBridgeCollidersAndAprons(GameObject bridge, Transform parent, Dictionary<string, Material> mats,
            float wx, float bridgeZ, float groundY)
        {
            if (!bridge || !TryComputeRendererBounds(bridge.transform, out Bounds b)) return;
            float deckY = EstimateHorizontalBandY(bridge, b.min.y + b.size.y * 0.40f, b.min.y + b.size.y * 0.90f, fallbackY: groundY + 0.08f);
            float bridgeHalfX = Mathf.Max(2.2f, b.size.x * 0.46f);
            float walkHalfZ = 1.55f;

            var deckGo = new GameObject("GB14_SmoothDeckCollider");
            deckGo.transform.SetParent(parent, false);
            deckGo.transform.position = new Vector3(wx, deckY - 0.06f, bridgeZ);
            var deckBox = deckGo.AddComponent<BoxCollider>();
            deckBox.size = new Vector3(bridgeHalfX * 2f, 0.12f, walkHalfZ * 2f);

            foreach (float zSign in new[] { -1f, 1f })
            {
                var curbGo = new GameObject(zSign < 0 ? "GB14_Curb_S" : "GB14_Curb_N");
                curbGo.transform.SetParent(parent, false);
                curbGo.transform.position = new Vector3(wx, deckY + 0.25f, bridgeZ + zSign * (walkHalfZ + 0.25f));
                var curbBox = curbGo.AddComponent<BoxCollider>();
                curbBox.size = new Vector3(bridgeHalfX * 2f, 0.70f, 0.35f);
            }

            // 西岸由 GB11 高台石阶直连桥面，仅东端顺接坡道与青灰石过渡踏步（<= 8° 消除桥头高差卡边）
            float xEastInner = wx + bridgeHalfX;
            float xEastOuter = xEastInner + 1.15f;
            if (deckY - groundY > 0.015f)
            {
                BuildStoneStairsWithSmoothRamp(parent, mats, $"GB14_BridgeApron_E_{bridgeZ:F0}",
                    new Vector3(xEastOuter, groundY, bridgeZ), new Vector3(xEastInner, deckY, bridgeZ), walkHalfZ * 2f, stepCount: 2);
            }
            else
            {
                CreateSlopeRamp(parent, mats, $"GB14_FlushRamp_E_{bridgeZ:F0}", new Vector3(xEastOuter, groundY, bridgeZ), new Vector3(xEastInner, deckY, bridgeZ), walkHalfZ * 2f, visible: false);
            }

            // 确保任意嵌套子节点的 GB14_FlatStoneCanalBridge* 均满足 ValidateThreeJinPlayableScene 碰撞体校验
            EnsureMatchingChildCollider(bridge.transform, "GB14_FlatStoneCanalBridge",
                new Vector3(wx, deckY - 0.30f, bridgeZ));
        }

        static void EnsureMatchingChildCollider(Transform root, string namePrefix, Vector3 safeCoreWorldPos)
        {
            if (!root) return;
            var matches = new List<Transform>();
            foreach (var tf in root.GetComponentsInChildren<Transform>(true))
            {
                if (tf && tf.name.StartsWith(namePrefix, StringComparison.Ordinal))
                    matches.Add(tf);
            }
            // 自底向上遍历，确保最深层匹配节点拥有内嵌实心核心 BoxCollider
            for (int i = matches.Count - 1; i >= 0; i--)
            {
                Transform tf = matches[i];
                if (tf.GetComponentInChildren<Collider>(true) != null) continue;
                var coreGo = new GameObject("WalkableCoreCollider");
                coreGo.transform.SetParent(tf, false);
                coreGo.transform.position = safeCoreWorldPos;
                var box = coreGo.AddComponent<BoxCollider>();
                Vector3 ls = coreGo.transform.lossyScale;
                box.size = new Vector3(
                    0.06f / Mathf.Max(0.01f, Mathf.Abs(ls.x)),
                    0.06f / Mathf.Max(0.01f, Mathf.Abs(ls.y)),
                    0.06f / Mathf.Max(0.01f, Mathf.Abs(ls.z)));
            }
        }

        /// <summary>
        /// 调低 GB11_TianyiDoubleTierDais 台阶高度（0.55x，单级踢面由 30cm/27cm 降至舒适的 16.5cm/14.8cm），
        /// 并修复上下层楼梯前平台面片法线/绕序朝下的问题，消除镂空缺口；生成独立资产供 BeautificationPass 烘焙世界 Box-UV。
        /// </summary>
        static void PatchGb11TianyiDaisMesh(GameObject gb11)
        {
            if (!gb11) return;
            const float HeightScale = 0.55f;
            Directory.CreateDirectory(Path.GetFullPath(Zone0MeshOutDir));

            int mfIndex = 0;
            foreach (var mf in gb11.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf || !mf.sharedMesh) continue;
                Mesh src = mf.sharedMesh;
                Matrix4x4 toWrapper = gb11.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Matrix4x4 fromWrapper = toWrapper.inverse;
                Vector3 localUpInMesh = mf.transform.InverseTransformDirection(gb11.transform.up).normalized;

                var verts = new List<Vector3>(src.vertices);
                for (int i = 0; i < verts.Count; i++)
                {
                    Vector3 w = toWrapper.MultiplyPoint3x4(verts[i]);
                    w.y *= HeightScale;
                    verts[i] = fromWrapper.MultiplyPoint3x4(w);
                }

                var norms = new List<Vector3>(src.normals != null && src.normals.Length == verts.Count
                    ? src.normals
                    : new Vector3[verts.Count]);
                var uvs = new List<Vector2>();
                src.GetUVs(0, uvs);
                bool hasUvs = uvs.Count == verts.Count;

                int subCount = src.subMeshCount;
                var subTris = new List<int>[subCount];

                for (int sub = 0; sub < subCount; sub++)
                {
                    int[] tris = src.GetTriangles(sub);
                    var fixedTris = new List<int>(tris.Length);
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                        Vector3 w0 = toWrapper.MultiplyPoint3x4(verts[i0]);
                        Vector3 w1 = toWrapper.MultiplyPoint3x4(verts[i1]);
                        Vector3 w2 = toWrapper.MultiplyPoint3x4(verts[i2]);
                        float avgY = (w0.y + w1.y + w2.y) / 3f;
                        Vector3 fn = Vector3.Cross(w1 - w0, w2 - w0);

                        if (avgY > 0.03f && fn.sqrMagnitude > 1e-8f && fn.y < -0.5f * fn.magnitude)
                        {
                            // 为翻转的水平平台三角形复制独立顶点并置为朝上法线，避免影响共用顶点的侧面法线
                            int b = verts.Count;
                            verts.Add(verts[i0]); verts.Add(verts[i2]); verts.Add(verts[i1]);
                            norms.Add(localUpInMesh); norms.Add(localUpInMesh); norms.Add(localUpInMesh);
                            if (hasUvs) { uvs.Add(uvs[i0]); uvs.Add(uvs[i2]); uvs.Add(uvs[i1]); }
                            fixedTris.Add(b); fixedTris.Add(b + 1); fixedTris.Add(b + 2);
                        }
                        else
                        {
                            fixedTris.Add(i0); fixedTris.Add(i1); fixedTris.Add(i2);
                        }
                    }
                    subTris[sub] = fixedTris;
                }

                var patched = new Mesh { name = $"GB11_TianyiDoubleTierDais_Patched_{mfIndex}" };
                if (verts.Count > 65000) patched.indexFormat = IndexFormat.UInt32;
                patched.SetVertices(verts);
                patched.SetNormals(norms);
                if (hasUvs) patched.SetUVs(0, uvs);
                patched.subMeshCount = subCount;
                for (int sub = 0; sub < subCount; sub++)
                    patched.SetTriangles(subTris[sub], sub);
                patched.RecalculateNormals();
                patched.RecalculateBounds();
                patched.RecalculateTangents();

                string outPath = mfIndex == 0 ? $"{Zone0MeshOutDir}白盒11_天仪台基修补块.asset" : $"{Zone0MeshOutDir}白盒11_天仪台基修补块_{mfIndex}.asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(outPath) != null)
                    AssetDatabase.DeleteAsset(outPath);
                AssetDatabase.CreateAsset(patched, outPath);
                mf.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(outPath);
                mfIndex++;
            }
        }

        static void BuildTianyiDaisColliders(GameObject gb11, Transform parent, Dictionary<string, Material> mats,
            float groundY, out float tier1Y, out float tier2Y)
        {
            tier1Y = groundY + 0.495f;
            tier2Y = groundY + 0.792f;
            if (!TryComputeRendererBounds(gb11.transform, out Bounds b)) return;

            float totalH = Mathf.Max(0.25f, b.max.y - groundY);
            float t2Y = b.max.y;
            float t1Y = EstimateHorizontalBandY(
                gb11,
                groundY + totalH * 0.48f,
                groundY + totalH * 0.75f,
                fallbackY: groundY + totalH * 0.625f);
            tier1Y = t1Y;
            tier2Y = t2Y;

            Bounds t2Bounds = ComputeVertexBounds(gb11, v => v.y >= t2Y - 0.05f);
            Bounds t1Bounds = ComputeVertexBounds(gb11, v => v.y >= t1Y - 0.05f && v.y <= t1Y + 0.05f);
            if (t2Bounds.size.x < 1f) t2Bounds = new Bounds(b.center, new Vector3(b.size.x * 0.68f, 0.1f, b.size.z * 0.68f));
            if (t1Bounds.size.x < 1f) t1Bounds = new Bounds(b.center, new Vector3(b.size.x, 0.1f, b.size.z));

            float stairProbeHalfW = 2.65f;
            float yEps = Mathf.Min(0.05f, totalH * 0.06f);
            Bounds southLow = ComputeVertexBounds(gb11, v => v.y > groundY + yEps && v.y < t1Y - yEps && v.z < t2Bounds.min.z && Mathf.Abs(v.x - b.center.x) < stairProbeHalfW);
            Bounds southHigh = ComputeVertexBounds(gb11, v => v.y > t1Y + yEps && v.y < t2Y - yEps && v.z < b.center.z && Mathf.Abs(v.x - b.center.x) < stairProbeHalfW);
            Bounds northLow = ComputeVertexBounds(gb11, v => v.y > groundY + yEps && v.y < t1Y - yEps && v.z > t2Bounds.max.z && Mathf.Abs(v.x - b.center.x) < stairProbeHalfW);
            Bounds northHigh = ComputeVertexBounds(gb11, v => v.y > t1Y + yEps && v.y < t2Y - yEps && v.z > b.center.z && Mathf.Abs(v.x - b.center.x) < stairProbeHalfW);
            bool hasSouthStair = southLow.size.z > 0.2f || southHigh.size.z > 0.2f;
            bool hasNorthStair = northLow.size.z > 0.2f || northHigh.size.z > 0.2f;

            float lowStairHalfW = (southLow.size.x > 0.5f || northLow.size.x > 0.5f)
                ? Mathf.Max(2.60f, Mathf.Max(southLow.extents.x, northLow.extents.x))
                : 2.65f;
            float highStairHalfW = (southHigh.size.x > 0.5f || northHigh.size.x > 0.5f)
                ? Mathf.Max(2.20f, Mathf.Max(southHigh.extents.x, northHigh.extents.x))
                : 2.20f;

            // 全程踏步延伸范围（包含末级踏面，彻底消除旧版遗漏顶阶导致坡度 >35° 与平台前唇卡挡的问题）
            float southOuterStartZ = southLow.size.z > 0.2f ? southLow.min.z - 0.18f : t1Bounds.min.z - 0.18f;
            float southOuterEndZ = southLow.size.z > 0.2f ? Mathf.Min(t2Bounds.min.z - 1.10f, southLow.max.z + 0.30f) : t1Bounds.min.z + 1.50f;
            float southInnerStartZ = southHigh.size.z > 0.2f ? southHigh.min.z - 0.28f : t2Bounds.min.z - 0.28f;
            float southInnerEndZ = southHigh.size.z > 0.2f ? Mathf.Min(b.center.z - 5.5f, southHigh.max.z + 0.32f) : t2Bounds.min.z + 1.00f;

            float northOuterStartZ = northLow.size.z > 0.2f ? northLow.max.z + 0.18f : t1Bounds.max.z + 0.18f;
            float northOuterEndZ = northLow.size.z > 0.2f ? Mathf.Max(t2Bounds.max.z + 1.10f, northLow.min.z - 0.30f) : t1Bounds.max.z - 1.50f;
            float northInnerStartZ = northHigh.size.z > 0.2f ? northHigh.max.z + 0.28f : t2Bounds.max.z + 0.28f;
            float northInnerEndZ = northHigh.size.z > 0.2f ? Mathf.Max(b.center.z + 5.5f, northHigh.min.z - 0.32f) : t2Bounds.max.z - 1.00f;

            // 下层平台 (tier1) 碰撞体：左右两翼（全纵深）+ 南北中轴阶间平段（精确接续斜坡顶端，零突兀立墙）
            float leftW = (b.center.x - lowStairHalfW) - t1Bounds.min.x;
            float rightW = t1Bounds.max.x - (b.center.x + lowStairHalfW);
            float t1H = Mathf.Max(0.15f, tier1Y - groundY);
            float t1MidY = groundY + t1H * 0.5f;
            if (leftW > 0.2f)
                AddBoxColliderChild(gb11.transform, "GB11_Tier1_WestWing", new Vector3(t1Bounds.min.x + leftW * 0.5f, t1MidY, b.center.z), new Vector3(leftW, t1H, t1Bounds.size.z));
            if (rightW > 0.2f)
                AddBoxColliderChild(gb11.transform, "GB11_Tier1_EastWing", new Vector3(t1Bounds.max.x - rightW * 0.5f, t1MidY, b.center.z), new Vector3(rightW, t1H, t1Bounds.size.z));

            float southMidStart = hasSouthStair ? southOuterEndZ : t1Bounds.min.z;
            float southMidEnd = hasSouthStair ? southInnerStartZ : t2Bounds.min.z;
            if (southMidEnd - southMidStart > 0.10f)
                AddBoxColliderChild(gb11.transform, "GB11_Tier1_SouthLanding", new Vector3(b.center.x, t1MidY, (southMidStart + southMidEnd) * 0.5f),
                    new Vector3(lowStairHalfW * 2f, t1H, southMidEnd - southMidStart + 0.12f));

            float northMidStart = hasNorthStair ? northInnerStartZ : t2Bounds.max.z;
            float northMidEnd = hasNorthStair ? northOuterEndZ : t1Bounds.max.z;
            if (northMidEnd - northMidStart > 0.10f)
                AddBoxColliderChild(gb11.transform, "GB11_Tier1_NorthLanding", new Vector3(b.center.x, t1MidY, (northMidStart + northMidEnd) * 0.5f),
                    new Vector3(lowStairHalfW * 2f, t1H, northMidEnd - northMidStart + 0.12f));

            // 上层平台 (tier2) 碰撞体：精确按上阶实宽 highStairHalfW 划分左右两翼 + 核心主台面（零缺口零唇缘）
            float t2H = Mathf.Max(0.15f, tier2Y - tier1Y);
            float t2MidY = tier1Y + t2H * 0.5f;
            float t2LeftW = (b.center.x - highStairHalfW) - t2Bounds.min.x;
            float t2RightW = t2Bounds.max.x - (b.center.x + highStairHalfW);
            if (t2LeftW > 0.2f)
                AddBoxColliderChild(gb11.transform, "GB11_Tier2_WestWing", new Vector3(t2Bounds.min.x + t2LeftW * 0.5f, t2MidY, t2Bounds.center.z), new Vector3(t2LeftW, t2H, t2Bounds.size.z));
            if (t2RightW > 0.2f)
                AddBoxColliderChild(gb11.transform, "GB11_Tier2_EastWing", new Vector3(t2Bounds.max.x - t2RightW * 0.5f, t2MidY, t2Bounds.center.z), new Vector3(t2RightW, t2H, t2Bounds.size.z));

            float coreMinZ = hasSouthStair ? southInnerEndZ : t2Bounds.min.z;
            float coreMaxZ = hasNorthStair ? northInnerEndZ : t2Bounds.max.z;
            if (coreMaxZ > coreMinZ)
                AddBoxColliderChild(gb11.transform, "GB11_Tier2_CenterCore", new Vector3(b.center.x, t2MidY, (coreMinZ + coreMaxZ) * 0.5f),
                    new Vector3(highStairHalfW * 2f, t2H, coreMaxZ - coreMinZ + 0.08f));

            // 分段低坡度平滑斜坡碰撞体（外阶 ~16°，内阶 ~14°，远低于 RpgLocomotionController 35° 上限）
            if (hasSouthStair)
            {
                if (southLow.size.z > 0.2f)
                    CreateSlopeRamp(gb11.transform, mats, "GB11_SouthOuterStair_SmoothRamp",
                        new Vector3(b.center.x, groundY, southOuterStartZ),
                        new Vector3(b.center.x, tier1Y, southOuterEndZ),
                        Mathf.Max(3.8f, southLow.size.x * 0.98f), visible: false, localSpace: false, matKey: "slate");
                if (southHigh.size.z > 0.2f)
                    CreateSlopeRamp(gb11.transform, mats, "GB11_SouthInnerStair_SmoothRamp",
                        new Vector3(b.center.x, tier1Y, southInnerStartZ),
                        new Vector3(b.center.x, tier2Y, southInnerEndZ),
                        Mathf.Max(3.8f, southHigh.size.x * 0.98f), visible: false, localSpace: false, matKey: "slate");
            }
            if (hasNorthStair)
            {
                if (northLow.size.z > 0.2f)
                    CreateSlopeRamp(gb11.transform, mats, "GB11_NorthOuterStair_SmoothRamp",
                        new Vector3(b.center.x, groundY, northOuterStartZ),
                        new Vector3(b.center.x, tier1Y, northOuterEndZ),
                        Mathf.Max(3.8f, northLow.size.x * 0.98f), visible: false, localSpace: false, matKey: "slate");
                if (northHigh.size.z > 0.2f)
                    CreateSlopeRamp(gb11.transform, mats, "GB11_NorthInnerStair_SmoothRamp",
                        new Vector3(b.center.x, tier1Y, northInnerStartZ),
                        new Vector3(b.center.x, tier2Y, northInnerEndZ),
                        Mathf.Max(3.8f, northHigh.size.x * 0.98f), visible: false, localSpace: false, matKey: "slate");
            }

            // 为西侧与东侧补齐二层低坡度石阶与平滑斜坡 (tier1Y -> tier2Y)，并补齐东侧一层直通三进主平桥的石阶与斜坡，彻底消除断轴天仪右侧高台落差
            BuildStoneStairsWithSmoothRamp(parent, mats, "GB11_西侧二层无障碍石阶与坡道",
                new Vector3(t2Bounds.min.x - 3.00f, tier1Y, b.center.z),
                new Vector3(t2Bounds.min.x + 0.15f, tier2Y, b.center.z),
                2.6f, stepCount: 3);
            BuildStoneStairsWithSmoothRamp(parent, mats, "GB11_东侧二层无障碍石阶与坡道",
                new Vector3(t2Bounds.max.x + 2.25f, tier1Y, b.center.z),
                new Vector3(t2Bounds.max.x - 0.15f, tier2Y, b.center.z),
                2.6f, stepCount: 3);
            BuildStoneStairsWithSmoothRamp(parent, mats, "GB11_东侧一层通桥石阶与坡道",
                new Vector3(t1Bounds.max.x + 1.55f, groundY + 0.06f, b.center.z),
                new Vector3(t1Bounds.max.x - 0.10f, tier1Y, b.center.z),
                2.8f, stepCount: 3);

            // 南桥靠近台基转角，错开南侧护栏端柱。
            BuildStoneStairsWithSmoothRamp(parent, mats, "GB11_东侧一层南桥石阶与坡道",
                new Vector3(t1Bounds.max.x + 1.55f, groundY + 0.06f, 105.2f),
                new Vector3(t1Bounds.max.x - 0.10f, tier1Y, 105.2f),
                1.6f, stepCount: 3);

            // GB11 外层台基边沿青灰石压顶 + 雕花石栏（parent 为世界原点节点，避让南北踏步 ±2.95m 与东西坡道/平桥口 ±2.6m）
            float rimMinX = t1Bounds.min.x + 0.25f, rimMaxX = t1Bounds.max.x - 0.25f;
            float rimMinZ = t1Bounds.min.z + 0.25f, rimMaxZ = t1Bounds.max.z - 0.25f;
            float gapX = lowStairHalfW + 0.30f;
            float gapZ = 2.60f;
            if (b.center.x - gapX - rimMinX > 1.2f)
            {
                BuildStoneParapetX(parent, mats, "GB11_TerraceRailing_SW", rimMinX, b.center.x - gapX, rimMinZ, tier1Y);
                BuildStoneParapetX(parent, mats, "GB11_TerraceRailing_NW", rimMinX, b.center.x - gapX, rimMaxZ, tier1Y);
            }
            if (rimMaxX - (b.center.x + gapX) > 1.2f)
            {
                BuildStoneParapetX(parent, mats, "GB11_TerraceRailing_SE", b.center.x + gapX, rimMaxX, rimMinZ, tier1Y);
                BuildStoneParapetX(parent, mats, "GB11_TerraceRailing_NE", b.center.x + gapX, rimMaxX, rimMaxZ, tier1Y);
            }
            if (b.center.z - gapZ - rimMinZ > 1.2f)
            {
                BuildStoneParapetZ(parent, mats, "GB11_TerraceRailing_WS", rimMinX, rimMinZ, b.center.z - gapZ, tier1Y);
                BuildStoneParapetZ(parent, mats, "GB11_TerraceRailing_ES", rimMaxX, rimMinZ + 2.0375f, b.center.z - gapZ, tier1Y);
            }
            if (rimMaxZ - (b.center.z + gapZ) > 1.2f)
            {
                BuildStoneParapetZ(parent, mats, "GB11_TerraceRailing_WN", rimMinX, b.center.z + gapZ, rimMaxZ, tier1Y);
                BuildStoneParapetZ(parent, mats, "GB11_TerraceRailing_EN", rimMaxX, b.center.z + gapZ, rimMaxZ, tier1Y);
            }
        }

        static void AddBoxColliderChild(Transform parent, string name, Vector3 worldCenter, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldCenter;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
        }

        static float EstimateHorizontalBandY(GameObject root, float yMin, float yMax, float fallbackY)
        {
            double sum = 0;
            int cnt = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf ? mf.sharedMesh : null;
                if (!mesh) continue;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                var verts = mesh.vertices;
                var tris = mesh.triangles;
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    Vector3 p0 = m.MultiplyPoint3x4(verts[tris[i]]);
                    Vector3 p1 = m.MultiplyPoint3x4(verts[tris[i + 1]]);
                    Vector3 p2 = m.MultiplyPoint3x4(verts[tris[i + 2]]);
                    Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
                    if (n.sqrMagnitude < 1e-6f || Vector3.Dot(n.normalized, Vector3.up) < 0.95f) continue;
                    float cy = (p0.y + p1.y + p2.y) / 3f;
                    if (cy >= yMin && cy <= yMax)
                    {
                        sum += cy;
                        cnt++;
                    }
                }
            }
            return cnt > 0 ? (float)(sum / cnt) : fallbackY;
        }

        static Bounds ComputeVertexBounds(GameObject root, Func<Vector3, bool> pred)
        {
            Bounds b = default;
            bool has = false;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf ? mf.sharedMesh : null;
                if (!mesh) continue;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                foreach (var v in mesh.vertices)
                {
                    Vector3 wp = m.MultiplyPoint3x4(v);
                    if (!pred(wp)) continue;
                    if (!has) { b = new Bounds(wp, Vector3.zero); has = true; }
                    else b.Encapsulate(wp);
                }
            }
            return b;
        }

        internal static GameObject CreateBox(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (mat) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        internal static GameObject PlacePrefab(string assetPath, Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!asset)
            {
                Debug.LogWarning("[ThreeJinWhitebox] Missing prefab: " + assetPath);
                return null;
            }
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            inst.name = name;
            inst.transform.localPosition = pos;
            inst.transform.localRotation = rot;
            inst.transform.localScale = scale;
            return inst;
        }

        // ==================================================================
        // Blender GB01-GB11 与 Hero_* 实例化、URP 材质绑定及方位校验助手
        // 关键：使用外层 Wrapper 承接 Unity (pos, rot, scale)，完整保留 FBX 根节点原生的 -90° X 轴向转换！
        // ==================================================================
        internal static void BuildInteractiveLecternAndBook(Transform parent, Dictionary<string, Material> mats, Vector3 floorPos, float standYawDeg, StringBuilder sb)
        {
            var root = new GameObject("Empty2_Hero_InteractiveLecternBook").transform;
            root.SetParent(parent, false);
            root.localPosition = floorPos;
            root.localRotation = Quaternion.Euler(0f, standYawDeg, 0f);

            // 1. 平台/独立建模书台子 (Hero_LecternStand, 1.24m高, +Z/-Z 朝向自适应斜坡)
            var stand = PlaceWrappedFbx(HeroLecternStandPath, root, "Hero_LecternStand", Vector3.zero, Quaternion.identity, Vector3.one);
            bool frontIsPosZ = true;
            if (stand)
            {
                BindHeroUrpMaterials(stand, "Hero_LecternStand", mats["timber"], isBronzeDefault: false);
                float lowZ = ComputeFeatureAverageZ(stand, (pt, _) => pt.y > 0.78f && pt.y < 0.96f);
                float highZ = ComputeFeatureAverageZ(stand, (pt, _) => pt.y > 1.15f);
                frontIsPosZ = lowZ >= highZ;
                // 若 Blender -Y 映射为了 +Z，standYaw=90f 让正前方对准东侧庭院(+X)；若映射为 -Z 则旋转 180° 让正面朝向一致
                if (!frontIsPosZ)
                {
                    stand.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }
            }

            // 2. 典籍挂载锚点（贴合 36° 倾斜桌面上方，装配正式可翻页 LoreBookModule.prefab）
            float pitchDeg = 36.0f;
            var mount = new GameObject("BookMount_36Deg").transform;
            mount.SetParent(root, false);
            mount.localPosition = new Vector3(0f, 1.095f, 0.005f);
            mount.localRotation = Quaternion.Euler(pitchDeg, 0f, 0f);

            GameObject loreBookPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LoreBookModulePrefabPath);
            if (loreBookPrefab)
            {
                var bookInst = (GameObject)PrefabUtility.InstantiatePrefab(loreBookPrefab, mount);
                bookInst.name = "LoreBookModule";
                bookInst.transform.localPosition = new Vector3(0f, 0.005f, 0f);
                bookInst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                bookInst.transform.localScale = Vector3.one;
                sb.AppendLine($"InteractiveLecternBook assembled @ {Fmt(floorPos)}: stand={HeroLecternStandPath}, module={LoreBookModulePrefabPath}, frontIsPosZ={frontIsPosZ}");
            }
            else
            {
                sb.AppendLine($"WARNING: Missing LoreBookModule prefab at {LoreBookModulePrefabPath}");
            }
        }

        static void CreateTransparentWaterRibbon(Transform parent, string name, string meshAssetName,
            Vector3[] centerlinePts, float widthMeters, float[] airPerPt, float[] turbPerPt,
            int widthSegs, Material waterMat, bool doubleSided = false, Vector3? fixedNormal = null)
        {
            if (centerlinePts == null || centerlinePts.Length < 2) return;
            Directory.CreateDirectory(WaterMeshDir);

            int rows = centerlinePts.Length;
            int cols = Mathf.Max(1, widthSegs) + 1;
            var verts = new List<Vector3>(rows * cols * (doubleSided ? 2 : 1));
            var norms = new List<Vector3>(rows * cols * (doubleSided ? 2 : 1));
            var tangs = new List<Vector4>(rows * cols * (doubleSided ? 2 : 1));
            var uv0 = new List<Vector2>(rows * cols * (doubleSided ? 2 : 1));
            var uv1 = new List<Vector4>(rows * cols * (doubleSided ? 2 : 1));
            var tris = new List<int>((rows - 1) * (cols - 1) * 6 * (doubleSided ? 2 : 1));

            float[] cumDist = new float[rows];
            for (int i = 1; i < rows; i++)
                cumDist[i] = cumDist[i - 1] + Vector3.Distance(centerlinePts[i - 1], centerlinePts[i]);

            Vector3 nUp = (fixedNormal ?? Vector3.up).normalized;

            void AppendSheet(bool reverseSide)
            {
                int baseIdx = verts.Count;
                Vector3 sheetN = reverseSide ? -nUp : nUp;
                for (int i = 0; i < rows; i++)
                {
                    Vector3 tangent = i == 0
                        ? (centerlinePts[1] - centerlinePts[0]).normalized
                        : (i == rows - 1
                            ? (centerlinePts[rows - 1] - centerlinePts[rows - 2]).normalized
                            : (centerlinePts[i + 1] - centerlinePts[i - 1]).normalized);
                    Vector3 right = Vector3.Cross(nUp, tangent);
                    if (right.sqrMagnitude < 1e-5f) right = Vector3.right;
                    right.Normalize();
                    // Align bitangent = cross(sheetN, tangent) * w along downstream flow (+tangent)
                    Vector4 vTang = new Vector4(right.x, right.y, right.z, reverseSide ? 1f : -1f);

                    float air = (airPerPt != null && i < airPerPt.Length) ? airPerPt[i] : 0f;
                    float turb = (turbPerPt != null && i < turbPerPt.Length) ? turbPerPt[i] : 0.2f;
                    float dist = cumDist[i];

                    for (int j = 0; j < cols; j++)
                    {
                        float across = j / (float)(cols - 1);
                        Vector3 p = centerlinePts[i] + right * ((across - 0.5f) * widthMeters);
                        verts.Add(p);
                        norms.Add(sheetN);
                        tangs.Add(vTang);
                        uv0.Add(new Vector2(across, dist));
                        uv1.Add(new Vector4(widthMeters, air, turb, dist));
                    }
                }

                for (int i = 0; i < rows - 1; i++)
                {
                    for (int j = 0; j < cols - 1; j++)
                    {
                        int v00 = baseIdx + i * cols + j;
                        int v01 = v00 + 1;
                        int v10 = baseIdx + (i + 1) * cols + j;
                        int v11 = v10 + 1;
                        if (!reverseSide)
                        {
                            // Unity 左手系正面逆顺与 +Y 上向匹配：(v00, v10, v11) 与 (v00, v11, v01)
                            tris.Add(v00); tris.Add(v10); tris.Add(v11);
                            tris.Add(v00); tris.Add(v11); tris.Add(v01);
                        }
                        else
                        {
                            tris.Add(v00); tris.Add(v11); tris.Add(v10);
                            tris.Add(v00); tris.Add(v01); tris.Add(v11);
                        }
                    }
                }
            }

            AppendSheet(false);
            if (doubleSided) AppendSheet(true);

            var mesh = new Mesh { name = meshAssetName };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTangents(tangs);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            string assetPath = WaterMeshDir + meshAssetName + ".asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(assetPath) != null)
                AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(mesh, assetPath);

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = waterMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        static GameObject PlaceWrappedFbx(string assetPath, Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!asset)
            {
                Debug.LogWarning("[ThreeJinWhitebox] Missing FBX: " + assetPath);
                return null;
            }
            var wrapper = new GameObject(name);
            wrapper.transform.SetParent(parent, false);
            wrapper.transform.localPosition = pos;
            wrapper.transform.localRotation = rot;
            wrapper.transform.localScale = scale;

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, wrapper.transform);
            inst.transform.localPosition = Vector3.zero;
            return wrapper;
        }

        internal static GameObject PlaceGreybox(string assetPath, Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale, Dictionary<string, Material> mats)
        {
            var inst = PlaceWrappedFbx(assetPath, parent, name, pos, rot, scale);
            if (inst) BindGreyboxMaterials(inst, mats);
            return inst;
        }

        static void BindGreyboxMaterials(GameObject go, Dictionary<string, Material> mats)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                var src = r.sharedMaterials;
                if (src == null || src.Length == 0) continue;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string slot = src[i] ? src[i].name.ToLowerInvariant() : string.Empty;
                    if (slot.Contains("water") || slot.Contains("canal")) dst[i] = mats["water"];
                    else if (slot.Contains("bronze") || slot.Contains("copper")) dst[i] = mats["bronze"];
                    else if (slot.Contains("timber") || slot.Contains("oak") || slot.Contains("wood")) dst[i] = mats["timber"];
                    else if (slot.Contains("cliff") || slot.Contains("mountain") || slot.Contains("rock")) dst[i] = mats["cliff"];
                    else if (slot.Contains("slate") || slot.Contains("darkroof")) dst[i] = mats["slate"];
                    else dst[i] = mats["stone"];
                }
                r.sharedMaterials = dst;
            }
        }

        internal static GameObject PlaceHeroWaterwheel(string assetPath, Transform parent, string name, Vector3 pitCenterPos, float targetDiameter, Material fallbackMat, StringBuilder sb)
        {
            var inst = PlaceWrappedFbx(assetPath, parent, name, pitCenterPos, Quaternion.identity, Vector3.one);
            if (!inst)
            {
                sb.AppendLine($"WARNING: Missing {assetPath}");
                return null;
            }

            BindHeroUrpMaterials(inst, "Hero_BronzeWaterwheel", fallbackMat, isBronzeDefault: true);

            // 检查轮盘平面方向（需沿 Y-Z 平面转动、厚度沿 X 轴 <= 1.6m）
            var b = ComputeWorldBounds(inst, out _);
            if (b.size.x > b.size.z * 1.15f)
            {
                inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                b = ComputeWorldBounds(inst, out _);
            }

            float maxDiam = Mathf.Max(b.size.y, b.size.z);
            if (maxDiam > 0.01f)
            {
                float s = targetDiameter / maxDiam;
                inst.transform.localScale = Vector3.one * s;
            }

            // 居中对齐 Y 底边到 pitCenterPos.y（防止与轮坑底部穿插）
            b = ComputeWorldBounds(inst, out _);
            Vector3 delta = new Vector3(pitCenterPos.x - b.center.x, pitCenterPos.y - b.min.y, pitCenterPos.z - b.center.z);
            inst.transform.position += delta;
            b = ComputeWorldBounds(inst, out _);
            sb.AppendLine($"Hero_BronzeWaterwheel placed: center={Fmt(b.center)}, size={Fmt(b.size)}");
            return inst;
        }

        internal static GameObject PlaceHeroAsset(string assetPath, Transform parent, string name, string heroKey, Vector3 pos, Quaternion rot, float targetMajorDim, bool isLengthZ, Material fallbackMat, StringBuilder sb)
        {
            var inst = PlaceWrappedFbx(assetPath, parent, name, pos, rot, Vector3.one);
            if (!inst)
            {
                sb.AppendLine($"WARNING: Missing {assetPath}");
                return null;
            }

            BindHeroUrpMaterials(inst, heroKey, fallbackMat, isBronzeDefault: heroKey.Contains("Bronze"));

            // 先用零旋转测算原始包络并归一化，再应用目标旋转并将底面齐平至 pos.y
            inst.transform.localRotation = Quaternion.identity;
            var b0 = ComputeWorldBounds(inst, out _);
            float rawDim = isLengthZ ? Mathf.Max(b0.size.x, b0.size.z) : b0.size.y;
            if (rawDim > 0.01f && Mathf.Abs(rawDim - targetMajorDim) > 0.15f)
            {
                inst.transform.localScale = Vector3.one * (targetMajorDim / rawDim);
            }

            inst.transform.localRotation = rot;
            var b = ComputeWorldBounds(inst, out _);
            Vector3 worldTarget = parent ? parent.TransformPoint(pos) : pos;
            inst.transform.position += new Vector3(worldTarget.x - b.center.x, worldTarget.y - b.min.y, worldTarget.z - b.center.z);
            b = ComputeWorldBounds(inst, out _);
            sb.AppendLine($"{name} placed: center={Fmt(b.center)}, size={Fmt(b.size)}, minY={b.min.y:F2}");
            return inst;
        }

        static string ToChineseHeroKey(string heroKey)
        {
            return heroKey switch
            {
                "Hero_BookCoverSpine" => "精模_典籍封皮书脊",
                "Hero_BronzeSightingScope" => "精模_青铜窥管望筒",
                "Hero_BronzeWaterwheel" => "精模_青铜水车",
                "Hero_LecternStand" => "精模_典籍讲案",
                "Hero_PlumbScalePlinth" => "精模_悬锤衡器台座",
                "Hero_RationsRewardChest" => "精模_干粮补给宝箱",
                "Hero_TimberTransportCart" => "精模_运木独轮车",
                _ => heroKey
            };
        }

        static void BindHeroUrpMaterials(GameObject go, string heroKey, Material fallbackMat, bool isBronzeDefault)
        {
            Directory.CreateDirectory(HeroMaterialsDir);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (!urpLit)
            {
                Debug.LogError("[ThreeJinWhitebox] Cannot find Universal Render Pipeline/Lit shader!");
                return;
            }

            string cnKey = ToChineseHeroKey(heroKey);
            var texEntries = CollectHeroTextures(heroKey);
            string matAssetPath = HeroMaterialsDir + cnKey + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matAssetPath);
            if (!mat)
            {
                mat = new Material(urpLit) { name = cnKey };
                AssetDatabase.CreateAsset(mat, matAssetPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            if (texEntries.albedo != null)
            {
                mat.SetTexture("_BaseMap", texEntries.albedo);
                mat.SetTexture("_MainTex", texEntries.albedo);
                mat.SetColor("_BaseColor", Color.white);
            }
            else if (fallbackMat != null)
            {
                mat.CopyPropertiesFromMaterial(fallbackMat);
                mat.shader = urpLit;
            }

            if (texEntries.normal != null)
            {
                EnsureNormalMapImport(texEntries.normal);
                mat.SetTexture("_BumpMap", texEntries.normal);
                mat.EnableKeyword("_NORMALMAP");
                mat.SetFloat("_BumpScale", 1.0f);
            }

            if (texEntries.metallic != null)
            {
                var unityMsTex = ConvertGltfMetallicRoughnessToUnity(texEntries.metallic, HeroMaterialsDir + cnKey + "_金属光滑.png");
                if (unityMsTex != null)
                {
                    mat.SetTexture("_MetallicGlossMap", unityMsTex);
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetFloat("_Smoothness", 1.0f);
                }
            }
            else
            {
                mat.SetFloat("_Metallic", isBronzeDefault ? 0.55f : 0.12f);
                mat.SetFloat("_Smoothness", isBronzeDefault ? 0.42f : 0.30f);
            }

            if (texEntries.ao != null)
            {
                mat.SetTexture("_OcclusionMap", texEntries.ao);
                mat.SetFloat("_OcclusionStrength", 0.85f);
            }

            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();

            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                var src = r.sharedMaterials;
                int len = Mathf.Max(1, src != null ? src.Length : 1);
                var dst = new Material[len];
                for (int i = 0; i < len; i++) dst[i] = mat;
                r.sharedMaterials = dst;
            }
        }

        static (Texture2D albedo, Texture2D normal, Texture2D metallic, Texture2D ao) CollectHeroTextures(string heroKey)
        {
            if (!Directory.Exists(HeroTexturesDir)) return (null, null, null, null);
            var files = Directory.GetFiles(HeroTexturesDir, "*.png", SearchOption.AllDirectories);
            string cnKey = ToChineseHeroKey(heroKey).ToLowerInvariant();
            string shortKey = heroKey.Replace("Hero_", "").ToLowerInvariant();
            string altKey = shortKey.Contains("cart") ? "cart" : (shortKey.Contains("wheel") ? "waterwheel" : (shortKey.Contains("gear") ? "gear" : shortKey));

            Texture2D albedo = null, normal = null, metallic = null, ao = null;
            foreach (var f in files)
            {
                string normPath = f.Replace('\\', '/');
                string fn = Path.GetFileNameWithoutExtension(normPath).ToLowerInvariant();
                if (!fn.Contains(cnKey) && !fn.Contains(shortKey) && !fn.Contains(altKey)) continue;

                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(normPath);
                if (!tex) continue;

                if (fn.Contains("normal") || fn.Contains("nrm") || fn.Contains("法线")) normal ??= tex;
                else if (fn.Contains("metal") || fn.Contains("orm") || fn.Contains("rough") || fn.Contains("金属") || fn.Contains("粗糙")) metallic ??= tex;
                else if (fn.Contains("_ao") || fn.Contains("occlusion") || fn.Contains("环境光遮蔽")) ao ??= tex;
                else albedo ??= tex;
            }
            return (albedo, normal, metallic, ao);
        }

        static void EnsureNormalMapImport(Texture2D tex)
        {
            string p = AssetDatabase.GetAssetPath(tex);
            if (string.IsNullOrEmpty(p)) return;
            if (AssetImporter.GetAtPath(p) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
        }

        static Texture2D ConvertGltfMetallicRoughnessToUnity(Texture2D gltfMrTex, string outAssetPath)
        {
            string srcPath = AssetDatabase.GetAssetPath(gltfMrTex);
            if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath)) return null;

            byte[] rawBytes = File.ReadAllBytes(srcPath);
            var srcTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!srcTex.LoadImage(rawBytes))
            {
                UnityEngine.Object.DestroyImmediate(srcTex);
                return null;
            }

            var pixels = srcTex.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                byte metallic = pixels[i].b;
                byte roughness = pixels[i].g;
                byte smoothness = (byte)(255 - roughness);
                pixels[i] = new Color32(metallic, metallic, metallic, smoothness);
            }

            var dstTex = new Texture2D(srcTex.width, srcTex.height, TextureFormat.RGBA32, false, true);
            dstTex.SetPixels32(pixels);
            dstTex.Apply();
            File.WriteAllBytes(outAssetPath, dstTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(srcTex);
            UnityEngine.Object.DestroyImmediate(dstTex);

            AssetDatabase.ImportAsset(outAssetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(outAssetPath) is TextureImporter ti)
            {
                ti.sRGBTexture = false;
                ti.alphaIsTransparency = false;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outAssetPath);
        }

        static void VerifyAllSceneShaders(Scene scene, StringBuilder sb)
        {
            int rendererCount = 0;
            int slotCount = 0;
            int nullMatCount = 0;
            int errorShaderCount = 0;
            int standardShaderCount = 0;

            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r) continue;
                    rendererCount++;
                    var mats = r.sharedMaterials;
                    if (mats == null) continue;
                    foreach (var m in mats)
                    {
                        slotCount++;
                        if (!m)
                        {
                            nullMatCount++;
                            sb.AppendLine($"SHADER_AUDIT_FAIL: Null material on {r.name}");
                            continue;
                        }
                        string sName = m.shader ? m.shader.name : "NULL_SHADER";
                        if (sName == "Hidden/InternalErrorShader" || sName == "NULL_SHADER")
                        {
                            errorShaderCount++;
                            sb.AppendLine($"SHADER_AUDIT_FAIL: Error shader ({sName}) on {r.name} mat={m.name}");
                        }
                        else if (sName == "Standard" || sName.StartsWith("Legacy Shaders/"))
                        {
                            standardShaderCount++;
                            sb.AppendLine($"SHADER_AUDIT_FAIL: Non-URP shader ({sName}) on {r.name} mat={m.name}");
                        }
                    }
                }
            }

            string verdict = (nullMatCount == 0 && errorShaderCount == 0 && standardShaderCount == 0) ? "PASS" : "FAIL";
            sb.AppendLine($"Shader Verification ({verdict}): renderers={rendererCount}, slots={slotCount}, nullMaterials={nullMatCount}, Hidden/InternalErrorShader={errorShaderCount}, Standard={standardShaderCount}");
        }

        static float ComputeFeatureAverageZ(GameObject root, Func<Vector3, string, bool> predicate)
        {
            double sum = 0;
            int count = 0;
            Matrix4x4 rootInv = root.transform.worldToLocalMatrix;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (!mesh) continue;
                var mr = mf.GetComponent<Renderer>();
                var mats = mr ? mr.sharedMaterials : null;
                Matrix4x4 toRoot = rootInv * mf.transform.localToWorldMatrix;
                var verts = mesh.vertices;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    string matName = (mats != null && sub < mats.Length && mats[sub]) ? mats[sub].name.ToLowerInvariant() : "";
                    var tris = mesh.GetTriangles(sub);
                    for (int i = 0; i < tris.Length; i++)
                    {
                        Vector3 p = toRoot.MultiplyPoint3x4(verts[tris[i]]);
                        if (predicate(p, matName))
                        {
                            sum += p.z;
                            count++;
                        }
                    }
                }
            }
            return count > 0 ? (float)(sum / count) : 0f;
        }

        static float ComputeFeatureAverageX(GameObject root, Func<Vector3, string, bool> predicate)
        {
            double sum = 0;
            int count = 0;
            Matrix4x4 rootInv = root.transform.worldToLocalMatrix;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (!mesh) continue;
                var mr = mf.GetComponent<Renderer>();
                var mats = mr ? mr.sharedMaterials : null;
                Matrix4x4 toRoot = rootInv * mf.transform.localToWorldMatrix;
                var verts = mesh.vertices;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    string matName = (mats != null && sub < mats.Length && mats[sub]) ? mats[sub].name.ToLowerInvariant() : "";
                    var tris = mesh.GetTriangles(sub);
                    for (int i = 0; i < tris.Length; i++)
                    {
                        Vector3 p = toRoot.MultiplyPoint3x4(verts[tris[i]]);
                        if (predicate(p, matName))
                        {
                            sum += p.x;
                            count++;
                        }
                    }
                }
            }
            return count > 0 ? (float)(sum / count) : 0f;
        }

        internal static Dictionary<string, Material> LoadMaterialPalette()
        {
            Material LoadOrFallback(string path, Color fallback)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m) return m;
                var sh = Shader.Find("Universal Render Pipeline/Lit");
                return new Material(sh) { color = fallback };
            }

            return new Dictionary<string, Material>
            {
                { "stone",      LoadOrFallback(MatCourtyardStonePath, new Color(0.56f, 0.57f, 0.55f)) },
                { "paving",     LoadOrFallback(MatPavingPath,         new Color(0.62f, 0.61f, 0.57f)) },
                { "wall",       LoadOrFallback(MatWallPath,           new Color(0.48f, 0.46f, 0.42f)) },
                { "slate",      LoadOrFallback(MatSlatePath,          new Color(0.38f, 0.42f, 0.45f)) },
                { "cliff",      LoadOrFallback(MatCliffDarkPath,      new Color(0.28f, 0.30f, 0.32f)) },
                { "lime",       LoadOrFallback(MatLimePath,           new Color(0.74f, 0.72f, 0.66f)) },
                { "timber",     LoadOrFallback(MatTimberPath,         new Color(0.32f, 0.22f, 0.14f)) },
                { "meadow",     LoadOrFallback(MatMeadowPath,         new Color(0.34f, 0.42f, 0.29f)) },
                { "water",      LoadOrFallback(MatWaterPath,          new Color(0.20f, 0.48f, 0.52f)) },
                { "reserve",    LoadOrFallback(MatReserveMarkPath,    new Color(0.84f, 0.66f, 0.32f)) },
                { "foundation", LoadOrFallback(MatFoundationPath,     new Color(0.42f, 0.43f, 0.41f)) },
                { "bronze",     LoadOrFallback(MatBronzePath,         new Color(0.64f, 0.47f, 0.23f)) },
            };
        }

        // ==================================================================
        // 10. 离线相机渲染出图 (10 views, 1600x900)
        // ==================================================================
        static void RenderViewpoints(Transform parent,
            (string file, Vector3 pos, Vector3 lookAt, bool ortho, float orthoOrFov)[] specs, StringBuilder sb)
        {
            const int W = 1600, H = 900;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);

            var camGo = new GameObject("RenderCam_Offline");
            camGo.transform.SetParent(parent, false);
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 600f;
            cam.targetTexture = rt;

            float savedLodBias = QualitySettings.lodBias;
            QualitySettings.lodBias = 50f; // 确保俯视正交与远景机位完整渲染所有 LODGroup 建筑与山体

            foreach (var s in specs)
            {
                Vector3 upVec = s.ortho ? Vector3.forward : Vector3.up;

                var marker = new GameObject("View_" + Path.GetFileNameWithoutExtension(s.file));
                marker.transform.SetParent(parent, false);
                marker.transform.position = s.pos;
                marker.transform.LookAt(s.lookAt, upVec);

                cam.transform.position = s.pos;
                cam.transform.LookAt(s.lookAt, upVec);
                cam.orthographic = s.ortho;
                if (s.ortho) cam.orthographicSize = s.orthoOrFov;
                else cam.fieldOfView = s.orthoOrFov;

                bool savedFog = RenderSettings.fog;
                if (s.ortho) RenderSettings.fog = false; // 俯视总平面图关闭线性雾以免 180m 高空变灰蒙
                cam.Render();
                RenderSettings.fog = savedFog;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();

                string fullOut = Path.Combine(OutputDir, s.file);
                File.WriteAllBytes(fullOut, tex.EncodeToPNG());
                sb.AppendLine($"Rendered: {fullOut} | pos={Fmt(s.pos)} -> look={Fmt(s.lookAt)}");
            }

            QualitySettings.lodBias = savedLodBias;

            RenderTexture.active = null;
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        // ==================================================================
        // 既有资产边界探测方法（保留供随时查阅）
        // ==================================================================
        [MenuItem("Tools/NarutoVR/第一章/探测现有白盒可复用资产尺寸")]
        public static void ProbeAssets()
        {
            Directory.CreateDirectory(OutputDir);
            var sb = new StringBuilder();
            sb.AppendLine("=== Prefab Renderer Bounds Probe (Origin = 0,0,0) ===");

            var previewScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var path in ProbePaths)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!asset)
                {
                    sb.AppendLine($"MISSING: {path}");
                    continue;
                }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, previewScene);
                go.transform.position = Vector3.zero;
                go.transform.rotation = Quaternion.identity;
                var bounds = ComputeWorldBounds(go, out int rendererCount);
                if (rendererCount > 0)
                {
                    sb.AppendLine($"{Path.GetFileName(path)} ({path}) | renderers={rendererCount} | min={Fmt(bounds.min)} | max={Fmt(bounds.max)} | size={Fmt(bounds.size)} | center={Fmt(bounds.center)}");
                }
                else
                {
                    sb.AppendLine($"{Path.GetFileName(path)} ({path}) | renderers=0");
                }

                if (path.EndsWith("MountainPolish.prefab") || path.EndsWith("CourtHallRoofSet.prefab") || path.EndsWith("TianyiPavilionSet.prefab") || path.EndsWith("TianyiPavilion.prefab"))
                {
                    foreach (Transform c in go.transform)
                    {
                        var cb = ComputeWorldBounds(c.gameObject, out int crc);
                        sb.AppendLine($"  child [{c.name}] pos={Fmt(c.localPosition)} rot={Fmt(c.localEulerAngles)} scale={Fmt(c.localScale)} r={crc} min={Fmt(cb.min)} max={Fmt(cb.max)} size={Fmt(cb.size)}");
                    }
                }
                UnityEngine.Object.DestroyImmediate(go);
            }

            sb.AppendLine("\n=== Chapter01_Courtyard.unity Key Root / Exterior Bounds ===");
            var opened = EditorSceneManager.OpenScene(CourtyardScenePath, OpenSceneMode.Single);
            foreach (var root in opened.GetRootGameObjects())
            {
                var rb = ComputeWorldBounds(root, out int rc);
                sb.AppendLine($"ROOT [{root.name}] active={root.activeSelf} r={rc} min={Fmt(rb.min)} max={Fmt(rb.max)} size={Fmt(rb.size)}");
                if (root.name.Contains("山间校院") || root.name.Contains("初醒校验室") || root.name.Contains("外景") || root.name.Contains("试炼扩建"))
                {
                    foreach (Transform child in root.transform)
                    {
                        var cb = ComputeWorldBounds(child.gameObject, out int crc);
                        sb.AppendLine($"  [{child.name}] pos={Fmt(child.position)} r={crc} min={Fmt(cb.min)} max={Fmt(cb.max)} size={Fmt(cb.size)}");
                    }
                }
            }

            File.WriteAllText(ProbeLogPath, sb.ToString(), Encoding.UTF8);
            Debug.Log("[ThreeJinProbe] Wrote " + ProbeLogPath);
        }

        static Bounds ComputeWorldBounds(GameObject go, out int count)
        {
            var rends = go.GetComponentsInChildren<Renderer>(true);
            count = 0;
            Bounds b = default;
            foreach (var r in rends)
            {
                if (!r) continue;
                if (count == 0) b = r.bounds;
                else b.Encapsulate(r.bounds);
                count++;
            }
            return b;
        }

        static string Fmt(Vector3 v) => $"({v.x:F2}, {v.y:F2}, {v.z:F2})";

        /// <summary>确保三进崖端关门存在指向第二章 V3 白盒的 SceneTravelGate 与指引牌。</summary>
        public static void EnsureCliffChapter02TravelGate(Transform gateParent)
        {
            if (!gateParent) return;
            Transform existing = gateParent.Find("Chapter02_TravelGate");
            GameObject gateGo = existing ? existing.gameObject : new GameObject("Chapter02_TravelGate");
            if (!existing) gateGo.transform.SetParent(gateParent, false);
            gateGo.transform.position = new Vector3(0f, 3.30f, 144.80f);
            gateGo.transform.rotation = Quaternion.identity;
            gateGo.transform.localScale = Vector3.one;

            var col = GetOrAddComponent<BoxCollider>(gateGo);
            col.isTrigger = true;
            col.center = Vector3.zero;
            col.size = new Vector3(4.6f, 3.4f, 3.2f);

            var gate = GetOrAddComponent<SceneTravelGate>(gateGo);
            var overlay = AssetDatabase.LoadAssetAtPath<SceneLoadingOverlay>(SceneLoadingOverlayPrefabPath);
            var so = new SerializedObject(gate);
            so.FindProperty("destinationScene").stringValue = Chapter02ScenePath;
            so.FindProperty("loadEnabled").boolValue = true;
            so.FindProperty("minimumDelaySeconds").floatValue = 0f;
            so.FindProperty("loadingOverlayPrefab").objectReferenceValue = overlay;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(gate);

            Transform plaqueTf = gateGo.transform.Find("Chapter02_TravelGatePlaque");
            GameObject plaqueGo = plaqueTf ? plaqueTf.gameObject : new GameObject("Chapter02_TravelGatePlaque", typeof(RectTransform), typeof(Canvas));
            if (!plaqueTf) plaqueGo.transform.SetParent(gateGo.transform, false);

            var canvas = GetOrAddComponent<Canvas>(plaqueGo);
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 35;
            var rt = plaqueGo.GetComponent<RectTransform>();
            rt.localPosition = new Vector3(0f, 1.85f, -1.2f);
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one * 0.0032f;
            rt.sizeDelta = new Vector2(560f, 110f);

            Transform bgTf = plaqueGo.transform.Find("PlaqueBg");
            GameObject bgGo = bgTf ? bgTf.gameObject : new GameObject("PlaqueBg", typeof(RectTransform), typeof(Image));
            if (!bgTf) bgGo.transform.SetParent(plaqueGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = new Color(0.08f, 0.07f, 0.06f, 0.86f);
            bgImg.raycastTarget = false;

            var outline = GetOrAddComponent<Outline>(bgGo);
            outline.effectColor = new Color(0.86f, 0.72f, 0.36f, 0.92f);
            outline.effectDistance = new Vector2(2f, -2f);

            Transform txtTf = bgGo.transform.Find("PlaqueText");
            GameObject txtGo = txtTf ? txtTf.gameObject : new GameObject("PlaqueText", typeof(RectTransform), typeof(Text));
            if (!txtTf) txtGo.transform.SetParent(bgGo.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(18f, 10f);
            txtRt.offsetMax = new Vector2(-18f, -10f);

            var label = txtGo.GetComponent<Text>();
            label.font = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 30;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(0.96f, 0.89f, 0.66f, 1f);
            label.text = "步入关门 · 前往第二章 断衡悬道";
            label.raycastTarget = false;
            EditorUtility.SetDirty(gateGo);
        }

        [MenuItem("NarutoVR/工具/补齐三进崖门二章传送门与清理重复松墨")]
        public static void PatchThreeJinSceneGateAndCleanDuplicateSupply()
        {
            Scene scene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
                throw new InvalidOperationException("无法打开场景：" + TargetScenePath);

            GameObject gb05 = GameObject.Find("GB05_FortifiedCliffGatehouse");
            if (!gb05)
                gb05 = GameObject.Find("三进高台与崖端");
            if (!gb05)
                throw new InvalidOperationException("场景中未找到 GB05_FortifiedCliffGatehouse 或 三进高台与崖端");

            EnsureCliffChapter02TravelGate(gb05.transform);

            var containers = UnityEngine.Object.FindObjectsByType<SupplyRewardContainerInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var referenced = new HashSet<ChapterPineInkSupply>();
            for (int i = 0; i < containers.Length; i++)
            {
                if (containers[i] && containers[i].pineInkSupply)
                    referenced.Add(containers[i].pineInkSupply);
            }

            int removedDupes = 0;
            var supplies = UnityEngine.Object.FindObjectsByType<ChapterPineInkSupply>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < supplies.Length; i++)
            {
                var s = supplies[i];
                if (!s || referenced.Contains(s)) continue;
                if (!s.player && !s.belt && !s.pocket && !s.prefab)
                {
                    GameObject host = s.gameObject;
                    UnityEngine.Object.DestroyImmediate(s);
                    if (host && host.name == "ThreeJin_ChapterSupplies" && host.GetComponents<Component>().Length <= 1)
                        UnityEngine.Object.DestroyImmediate(host);
                    removedDupes++;
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("保存场景失败：" + TargetScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[ThreeJinPatch] Cliff gate ensured under '{gb05.name}', removed unconfigured duplicate ChapterPineInkSupply count={removedDupes}.");
        }
    }
}
#endif
