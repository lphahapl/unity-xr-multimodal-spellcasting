using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NarutoVR.Audio;
using NarutoVR.SealCombat;
using NarutoVR.SealCombat.Editor;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Rpg;
using NeuGameMRTools.Runtime.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace NarutoVR.Editor
{
    public static class Chapter02V3WhiteboxBuilder
    {
        const string SourceScenePath = "Assets/Scene/Chapter02_SuspendedPath.unity";
        const string TargetScenePath = "Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity";
        const string ArtEditScenePath = "Assets/Scene/Chapter02_SuspendedPath_ArtEdit.unity";
        const string WhiteboxRootName = "V3_第二章白盒拓展";
        const string MatFolder = "Assets/Materials/Chapter02V3Whitebox";
        const string TerrainMeshPath = "Assets/Materials/Chapter02V3Whitebox/V3_ValleyCanyonMesh.asset";
        const string FunnelFloorMeshPath = "Assets/Materials/Chapter02V3Whitebox/V3_FunnelFloorMesh.asset";
        const string OutputDir = "docs/visuals/20261206_ch02_v3_whitebox";
        const string MenuRoot = "Tools/NarutoVR/第二章V3白盒/";

        // Shared existing URP materials
        const string MatQingHuiStonePath = "Assets/Materials/Chapter01/青灰石.mat";
        const string MatDarkSlatePath = "Assets/Materials/Chapter01/石渠暗壁.mat";
        const string MatTimberPath = "Assets/Materials/Chapter01/烟熏榆木.mat";
        const string MatOldBronzePath = "Assets/Materials/Chapter01/旧铜.mat";
        const string MatLimePath = "Assets/Materials/Chapter01/石灰墙.mat";
        const string MatCourtyardStonePath = "Assets/Materials/Chapter01/CourtyardStone.mat";
        const string MatWorkshopPavingPath = "Assets/Materials/Chapter01/WorkshopPaving.mat";
        const string MatWorkshopWallPath = "Assets/Materials/Chapter01/WorkshopStoneWall.mat";
        const string MatWarmMarkPath = "Assets/Materials/Chapter01/WarmSurveyMark.mat";
        const string MatCliffFacesPath = "Assets/Art/Models/外景/山崖工巧/Materials/悬崖岩壁.mat";

        // Reusable pre-Qin / Mountain prefabs (post-reorg paths)
        const string PrefabRetainingWall = "Assets/Art/Prefabs/建筑/建筑构件/青灰石挡土墙.prefab";
        const string PrefabPillarBase = "Assets/Art/Prefabs/建筑/建筑构件/雕石柱础.prefab";
        const string PrefabRockA = "Assets/Art/Prefabs/外景/山岩碎石/风化崖岩甲.prefab";
        const string PrefabRockB = "Assets/Art/Prefabs/外景/山岩碎石/风化崖岩乙.prefab";
        const string PrefabRockCliff = "Assets/Art/Prefabs/外景/山岩碎石/风化绝壁岩.prefab";
        const string PrefabRockRubble = "Assets/Art/Prefabs/外景/山岩碎石/山崖碎石堆.prefab";
        const string PrefabBrokenWall = "Assets/Art/Prefabs/外景/界外残垣/倾塌石墙段.prefab";
        const string PrefabBrokenPier = "Assets/Art/Prefabs/外景/界外残垣/脱榫石构方墩.prefab";
        const string PrefabPineA = "Assets/Art/Prefabs/外景/树木植被/北山松甲.prefab";
        const string PrefabPineB = "Assets/Art/Prefabs/外景/树木植被/北山松乙.prefab";
        const string PrefabBronzeLamp = "Assets/Art/Prefabs/道具/工坊道具/先秦青铜豆灯.prefab";
        const string PrefabCrate = "Assets/Art/Prefabs/道具/工坊道具/木板货箱.prefab";
        const string PrefabSack = "Assets/Art/Prefabs/道具/工坊道具/平放粗麻袋.prefab";
        const string PrefabBench = "Assets/Art/Prefabs/道具/工坊道具/工匠长木凳.prefab";
        const string PrefabTripod = "Assets/Art/Prefabs/道具/工坊道具/青铜三足鼎.prefab";
        const string PrefabCopperLeaf = "Assets/Art/Prefabs/道具/准望匣/五度铜叶/勾股矩印.prefab";
        const string PrefabGouguTable = "Assets/Art/Prefabs/机关/校矩双榫台/校矩双榫机关台.prefab";
        const string PrefabGouguWallPainting = "Assets/Art/Prefabs/机关/校矩双榫台/墙面勾股图挂画.prefab";
        const string PrefabCopperLeafBox = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_铜叶匣.prefab";
        const string PrefabCopperLeafLid = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_匣盖.prefab";
        const string PrefabGlyphStoneDesk = "Assets/Art/Prefabs/道具/墨规画符石案/墨规画符石案.prefab";
        const string PrefabBasketBHero = "Assets/Art/Prefabs/机关/谷底吊篮/谷底乘员吊篮.prefab";
        const string PrefabSurveySteleHero = "Assets/Art/Prefabs/道具/司衡校石残碑/司衡校石残碑.prefab";
        const string PrefabCliffGateHero = "Assets/Art/Prefabs/建筑/崖门石闩玉楣/崖门石闩玉楣.prefab";
        const string PrefabHeroRationsChestFbx = "Assets/Art/Models/建筑/三进二期精模/精模_干粮补给宝箱.fbx";
        const string MatHeroRationsChest = "Assets/Art/Models/建筑/三进二期精模/Materials/精模_干粮补给宝箱.mat";
        const string PrefabTiltedGantryHero = "Assets/Art/Prefabs/道具/倾颓候装吊架/倾颓候装吊架.prefab";
        const string MeshBronzeLeverReadable = "Assets/Art/Models/机关/青铜棘轮分控杆/青铜棘轮分控杆_可动网格.asset";
        const string MatBronzeLever = "Assets/Art/Models/机关/青铜棘轮分控杆/青铜棘轮分控杆_烘焙.mat";
        const string PrefabCarvedStoneRailing = "Assets/Art/Prefabs/建筑/建筑构件/雕花石栏杆.prefab";
        const string PrefabStake = "Assets/Art/Prefabs/道具/定律铜橛/定律铜橛.prefab";
        const string PrefabBallastStone = "Assets/Art/Prefabs/怪物/残机偶/压舱石.prefab";
        const string PrefabTimberBeamStack = "Assets/Art/Prefabs/道具/工坊道具/方木梁材堆.prefab";
        const string PrefabTimberLogStack = "Assets/Art/Prefabs/道具/工坊道具/圆木堆垛.prefab";
        const string PrefabStaveBarrel = "Assets/Art/Prefabs/道具/工坊道具/箍木蓄水桶.prefab";
        const string PrefabStoneWell = "Assets/Art/Prefabs/道具/工坊道具/青石蓄水井.prefab";
        const string PrefabPotteryJar = "Assets/Art/Prefabs/道具/工坊道具/灰陶储水罐.prefab";
        const string PrefabHempCurtain = "Assets/Art/Prefabs/道具/工坊道具/先秦素麻悬帷.prefab";
        const string PrefabCarvedScreen = "Assets/Art/Prefabs/道具/工坊道具/先秦雕框折屏风.prefab";
        const string PrefabScrollLongTable = "Assets/Art/Prefabs/道具/家具案几/卷轴长条案.prefab";
        const string PrefabPartsCabinet = "Assets/Art/Prefabs/道具/考工坊柜架陈设/零件立柜.prefab";
        const string PrefabEastGaugeChest = "Assets/Art/Prefabs/道具/考工坊柜架陈设/东壁量具箱.prefab";
        const string PrefabAssemblyBox = "Assets/Art/Prefabs/道具/考工坊柜架陈设/装配零件箱.prefab";
        const string PrefabEastWallRulers = "Assets/Art/Prefabs/道具/墙面规尺陈设/东壁五直尺.prefab";
        const string PrefabWestWallSquares = "Assets/Art/Prefabs/道具/墙面规尺陈设/西壁矩尺群.prefab";
        const string PrefabRuleRack = "Assets/Art/Prefabs/道具/量具室道具/刻度直尺架.prefab";
        const string PrefabPlumbSquare = "Assets/Art/Prefabs/道具/量具室道具/悬垂曲尺校准板.prefab";
        const string PrefabPineC = "Assets/Art/Prefabs/外景/树木植被/北山松丙.prefab";
        const string PrefabBrokenObelisk = "Assets/Art/Prefabs/外景/界外残垣/倾斜断柱碑.prefab";
        const string PrefabBrokenMasonry = "Assets/Art/Prefabs/外景/界外残垣/崩塌台基石块.prefab";
        const string PrefabCliffOutcropPillar = "Assets/Art/Prefabs/外景/界外残垣/护崖天然岩柱.prefab";
        const string PrefabValleyCloudBank = "Assets/Art/Prefabs/建筑/庭院补全构件/丙一_山谷云带/山谷云带团.prefab";
        const string PrefabSackStanding = "Assets/Art/Prefabs/道具/工坊道具/立放粗麻袋.prefab";
        const string PrefabClayUrn = "Assets/Art/Prefabs/道具/工坊道具/灰陶大瓮.prefab";
        const string PrefabGraniteSteps = "Assets/Art/Prefabs/建筑/建筑构件/风化花岗岩台阶.prefab";
        const string PineInkPrefabPath = "Assets/Prefabs/Items/PineInkItem.prefab";
        const string PineInkRecoveryPath = "Assets/ScriptableObjects/物品效果配置/醒神松墨回度力.asset";
        const string AudioWoodProfilePath = "Assets/ScriptableObjects/交互音频配置/默认木器交互音.asset";
        const string TexStoneBrick01Dir = "Assets/Art/Textures/风格化地面贴图/贴图/石砖地砖_01";
        const string TexStoneBrick04Dir = "Assets/Art/Textures/风格化地面贴图/贴图/石砖地砖_04";
        const string TexCliffFace01Dir = "Assets/Art/Textures/风格化地面贴图/贴图/岩石崖面_01";
        const string FlowPinningStoneClearedPath = "Assets/ScriptableObjects/流程节点配置/Flow_Ch02_Layer1_PinningStoneCleared.asset";
        const string FlowExploreSupplyOpenedPath = "Assets/ScriptableObjects/流程节点配置/Flow_Ch02_Layer1_ExploreSupplyOpened.asset";
        const string FlowSurveySteleReadPath = "Assets/ScriptableObjects/流程节点配置/Flow_Ch02_Layer1_SurveySteleRead.asset";
        const string FlowGouguPuzzleSolvedPath = "Assets/ScriptableObjects/流程节点配置/Flow_Ch02_Layer2_GouguPuzzleSolved.asset";
        const string FlowGouguLeafCollectedPath = "Assets/ScriptableObjects/流程节点配置/Flow_Ch02_Layer2_GouguLeafCollected.asset";
        const string FlowGouguLeafSeatedPath = "Assets/ScriptableObjects/流程节点配置/Flow_Ch02_Layer2_GouguLeafSeated.asset";
        const string FlowAltarQianjunRubbingPath = "Assets/ScriptableObjects/流程节点配置/Flow_Ch02_Altar_QianjunRubbingTaken.asset";
        const string FlowSealBossLearnedPath = "Assets/ScriptableObjects/Flow/Flow_Glyph_SealBoss_Learned.asset";
        const string PrefabConcentricBench = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_石案.prefab";
        const string GlyphQianjunPath = "Assets/Art/Glyphs/千钧符.asset";
        const string GlyphSealBossPath = "Assets/Art/Glyphs/封印符.asset";
        const string ConfigExploreChestPath = "Assets/ScriptableObjects/容器配置/二章校石坪补给箱.asset";
        const string PrefabCanJiOu = "Assets/Art/Prefabs/怪物/残机偶/残机偶_自动LOD.prefab";
        const string PrefabZhiHuo = "Assets/Art/Prefabs/怪物/炙火残机/炙火残机.prefab";
        const string PrefabTaiyiBoss = "Assets/Art/Models/怪物/太一负衡偶/太一负衡偶_首领预制体.prefab";
        const string PrefabTaiyiWeight = "Assets/Art/Prefabs/机关/太仪考场/太仪考场_阶梯青铜砝码.prefab";
        const string PrefabTaiyiPedestal = "Assets/Art/Prefabs/机关/太仪考场/太仪考场_梯形冰蓝配重台.prefab";
        const string PrefabSealGlyphStele = "Assets/Art/Prefabs/机关/太仪考场/封印符_摹本石碑.prefab";
        const string PrefabTaiyiPillar = "Assets/Art/Prefabs/机关/太仪考场/太仪考场_铜绿云雷纹仪柱.prefab";
        const string PrefabTaiyiBeam = "Assets/Art/Prefabs/机关/太仪考场/太仪考场_高悬青铜衡梁.prefab";
        const string PrefabTaiyiChainLink = "Assets/Art/Prefabs/机关/太仪考场/太仪考场_锻铁悬链环.prefab";
        const string PrefabTaiyiMedallion = "Assets/Art/Prefabs/机关/太仪考场/太仪考场_中枢青铜浑仪地徽.prefab";
        const string PrefabTaiyiShrineArch = "Assets/Art/Prefabs/机关/太仪考场/太仪考场_石龛青铜拱门.prefab";
        const string TaiyiFbxPath = "Assets/Art/Models/怪物/太一负衡偶/太一负衡偶_绑定模型.fbx";
        const string TaiyiMatPath = "Assets/Art/Models/怪物/太一负衡偶/太一负衡偶本体.mat";
        const string TaiyiTexDir = "Assets/Art/Models/怪物/太一负衡偶/Textures";
        const string ArenaOctagonMeshPath = "Assets/Materials/Chapter02V3Whitebox/V3_ArenaOctagonMesh.asset";
        const string PedestalFrustumMeshPath = "Assets/Materials/Chapter02V3Whitebox/V3_PedestalFrustumMesh.asset";

        const float ValleyFloorY = -79.95f;
        static readonly Vector2 FunnelStart = new Vector2(80.0f, 23.0f);
        static readonly Vector2 FunnelEnd = new Vector2(7.5f, 52.0f);

        static void GetFunnelFrame(out Vector2 axis, out Vector2 perp, out float axisYaw)
        {
            axis = (FunnelEnd - FunnelStart).normalized;
            perp = new Vector2(-axis.y, axis.x); // +perp points SSW, -perp points NNE
            axisYaw = -Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg;
        }

        static Vector3 FunnelWorldPos(float t, float perpOffset, float y = ValleyFloorY)
        {
            GetFunnelFrame(out _, out Vector2 perp, out _);
            Vector2 p = Vector2.Lerp(FunnelStart, FunnelEnd, t) + perp * perpOffset;
            return new Vector3(p.x, y, p.y);
        }

        sealed class Palette
        {
            public Material Stone;
            public Material DarkSlate;
            public Material Timber;
            public Material Bronze;
            public Material Lime;
            public Material Courtyard;
            public Material Paving;
            public Material WorkshopWall;
            public Material WarmMark;
            public Material Cliff;
            public Material CavernStone;
            public Material BronzeGlow;
            public Material EnemyMarker;
            public Material SupplyAccent;
            public Material BossBronze;
            public Material DistantTower;
            public Material IceBlueScale;
            public Material PatinaBronze;
            public Material Layer1StoneDeck;
            public Material Layer1WalkwayStone;
            public Material Layer1DaisStone;
            public Material Layer1CliffSupport;
            public Material ArenaBasaltFloor;
        }

        sealed class Layer1ExploreAssets
        {
            public FlowNodeSO FlowStoneCleared;
            public FlowNodeSO FlowSupplyOpened;
            public FlowNodeSO FlowSteleRead;
            public FlowNodeSO FlowGouguSolved;
            public FlowNodeSO FlowGouguLeafCollected;
            public FlowNodeSO FlowGouguLeafSeated;
            public ContainerConfigSO ChestConfig;
            public InteractableAudioProfile WoodAudio;
        }

        sealed class SceneExplorationContext
        {
            public LinearRpgController Player;
            public ChapterPineInkSupply PineInkSupply;
            public BoxCollider Layer1ExploreArea;
            public BoxCollider Layer1DaisArea;
            public BoxCollider Layer1OverlookArea;
            public GlyphHeavyBody Layer1PinningStone;
            public LootContainerInteractable Layer1SupplyChest;
            public BoxCollider StakePickupArea;
            public BoxCollider EastPlatformArea;
            public BoxCollider MohistRoomArea;
            public GouguTenonPuzzleInteractable GouguPuzzle;
            public CopperLeafPickupInteractable GouguLeaf;
        }

        [MenuItem(MenuRoot + "一键生成V3白盒场景并出图", false, 1)]
        public static void BuildAndCapture()
        {
            Directory.CreateDirectory(OutputDir);
            var sb = new StringBuilder();
            sb.AppendLine($"=== Chapter 2 V8 Elongated Funnel & Concept Boss Arena Build Report ({DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}) ===");

            var palette = EnsurePalette();

            var scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
                throw new InvalidOperationException("Failed to open source scene: " + SourceScenePath);

            var exploreAssets = EnsureLayer1ExploreAssets(sb);

            EditorSceneManager.SaveScene(scene, TargetScenePath);
            sb.AppendLine($"Cloned {SourceScenePath} -> {TargetScenePath} cleanly.");

            foreach (var r in scene.GetRootGameObjects())
            {
                if (r.name == WhiteboxRootName)
                    UnityEngine.Object.DestroyImmediate(r);
            }

            var rootGo = new GameObject(WhiteboxRootName);
            var root = rootGo.transform;

            ConfigureChapter02Atmosphere(scene, root, sb);

            OpenPassageInExistingGroup(scene, "02 · 祭坛战场", "祭坛区石木护栏",
                new Bounds(new Vector3(1.9f, 81.2f, 32.8f), new Vector3(3.2f, 4.0f, 8.6f)), sb);

            bool midEastFenceWasMerged = OpenRailingInBounds(scene,
                new Bounds(new Vector3(34.5f, 0.8f, 58.0f), new Vector3(2.4f, 3.0f, 16.4f)), sb);

            DisableNamedChild(scene, "05 · 谷底平地", "连续谷底地面", sb);
            ClearBottomRockObstructions(scene, root, palette, sb);

            LogExistingCliffCollisions(scene, sb);

            var exploreCtx = EnsureSceneExplorationContext(scene, sb);
            BuildUpperLeftExploration(scene, root, palette, exploreAssets, exploreCtx, sb);
            BuildMidExtendedPlatformAndRoom(root, palette, midEastFenceWasMerged, exploreAssets, exploreCtx, sb);
            UpgradeHeroSceneVisuals(scene, palette, sb);
            BuildFunnelValleyPlaza(root, palette, sb);
            BuildFunnelRockCaves(root, palette, sb);
            BuildOpenFunnelBossArena(root, palette, sb);
            FinishWorkshopAndValley(scene, openRepairRoom: true);
            Physics.SyncTransforms();
            PlaceAllEnemyFormations(scene, root, palette, sb);
            WireChapter02V2Narration(scene, exploreCtx, sb);
            WireExplorationFlow(scene);

            Physics.SyncTransforms();
            VerifyShaders(scene, root, sb);
            VerifyWalkability(sb);

            EditorSceneManager.MarkSceneDirty(scene);
            var chestsBeforeSave = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<SupplyRewardContainerInteractable>(true))
                .Where(c => c && c.name == "千钧锁匣_考工补给箱")
                .ToArray();
            foreach (var c in chestsBeforeSave)
            {
                int rfLen = c.flowCondition?.requiredFlows?.Length ?? -1;
                string rf0 = rfLen > 0 && c.flowCondition.requiredFlows[0] ? c.flowCondition.requiredFlows[0].name : "null";
                sb.AppendLine($"PreSave Chest '{c.name}': requiredFlows.Length={rfLen}, first={rf0}");
            }
            EditorSceneManager.SaveScene(scene, TargetScenePath);
            AssetDatabase.SaveAssets();

            CaptureAllViews(root, sb);

            EditorSceneManager.SaveScene(scene, TargetScenePath);
            File.Copy(TargetScenePath, ArtEditScenePath, overwrite: true);
            sb.AppendLine($"Synced {TargetScenePath} -> {ArtEditScenePath} cleanly.");

            string reportPath = Path.Combine(OutputDir, "whitebox_metrics.txt");
            File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Chapter02V3Whitebox] V7 Open Funnel Build & capture finished. Report: {reportPath}");
        }

        // ==================================================================
        // Zone 1: Upper Left Exploration Platform (+80m, 24 x 22 m — 司衡外库·校石候装坪)
        // ==================================================================
        static void BuildUpperLeftExploration(
            Scene scene,
            Transform parent,
            Palette pal,
            Layer1ExploreAssets assets,
            SceneExplorationContext ctx,
            StringBuilder sb)
        {
            var zone = CreateZoneRoot(parent, "V3_01_上层左侧露天探索平台 (+80m)");

            // Main expanded stone deck: X = 1.88..25.88 (24m), Z = 25.0..47.0 (22m), Y = 80m.
            // Uses formal URP/Lit tiled Taobao PBR materials; south edge locked at Z = 25.0 for 120m beam clearance.
            MakeFloorSlab(zone, "探索平台_主石面", new Vector3(13.88f, 80.0f, 36.0f), new Vector3(24.0f, 1.6f, 22.0f), pal.Layer1StoneDeck);
            // Separate the visible seam from the deck without raising its walking surface.
            var seam = MakeFloorSlab(zone, "探索平台_入口接缝石板", new Vector3(1.88f, 80.012f, 32.8f), new Vector3(1.8f, 1.6f, 8.8f), pal.Layer1WalkwayStone);
            seam.GetComponent<BoxCollider>().center = Vector3.down * .0075f;
            AttachPierFace(zone, "South22", new Vector3(13.88f, 74.4f, 25.012f));

            // Structural stone trim & upper-cliff support piers (bottom Y = 55.6m, strictly clear of 0m mid workshop)
            MakeBox(zone, "探索平台_台基石边", new Vector3(13.88f, 79.0f, 36.0f), new Vector3(24.4f, 0.8f, 22.4f), pal.Stone, 0f, false);
            MakeBox(zone, "探索平台_悬崖承重墩_南", new Vector3(13.88f, 67.0f, 26.2f), new Vector3(22.6f, 22.8f, 2.4f), pal.Layer1CliffSupport);
            MakeBox(zone, "探索平台_悬崖承重墩_北", new Vector3(13.88f, 67.0f, 45.8f), new Vector3(22.6f, 22.8f, 2.4f), pal.Layer1CliffSupport);
            MakeBox(zone, "探索平台_悬崖承重墩_东", new Vector3(24.8f, 67.0f, 36.0f), new Vector3(2.2f, 22.8f, 21.6f), pal.Layer1CliffSupport);
            MakeBox(zone, "探索平台_悬崖承重墩_西", new Vector3(3.1f, 67.0f, 36.0f), new Vector3(2.2f, 22.8f, 21.6f), pal.Layer1CliffSupport, 0f, false);
            MakeBox(zone, "探索平台_崖底封磐", new Vector3(13.88f, 57.5f, 36.0f), new Vector3(23.6f, 2.0f, 21.6f), pal.Layer1CliffSupport, 0f, false);
            PlacePrefabGroundedNoCol(PrefabRockCliff, zone, "探索平台_底托绝壁_W", new Vector3(9.5f, 52.0f, 35.0f), 18f, new Vector3(2.1f, 1.15f, 2.0f));
            PlacePrefabGroundedNoCol(PrefabRockCliff, zone, "探索平台_底托绝壁_E", new Vector3(19.5f, 52.0f, 37.0f), -135f, new Vector3(2.1f, 1.15f, 2.0f));
            PlacePrefabGrounded(PrefabRetainingWall, zone, "挡土石壁_East_南段", new Vector3(25.2f, 74.0f, 31.0f), 90f, new Vector3(2.6f, 1.8f, 1.4f), true);
            PlacePrefabGrounded(PrefabRetainingWall, zone, "挡土石壁_East_北段", new Vector3(25.2f, 74.0f, 41.0f), 90f, new Vector3(2.6f, 1.8f, 1.4f), true);

            // Entry boundary markers, ceremonial bronze pillars & overhead lintel, guiding pavement, and flanking lanterns (8.6m passage)
            MakeBox(zone, "探索平台_入口界石_北", new Vector3(2.95f, 80.38f, 37.35f), new Vector3(0.68f, 0.76f, 0.68f), pal.DarkSlate);
            MakeBox(zone, "探索平台_入口界石_南", new Vector3(2.95f, 80.38f, 28.25f), new Vector3(0.68f, 0.76f, 0.68f), pal.DarkSlate);
            PlacePrefabGroundedNoCol(PrefabPillarBase, zone, "入口门柱础_北", new Vector3(2.25f, 80.0f, 38.05f), 0f, Vector3.one * 1.15f);
            PlacePrefabGroundedNoCol(PrefabPillarBase, zone, "入口门柱础_南", new Vector3(2.25f, 80.0f, 27.55f), 0f, Vector3.one * 1.15f);
            PlaceScaledPillarPair(zone, "探索平台_入口仪柱", new Vector3(2.25f, 80.0f, 27.55f), new Vector3(2.25f, 80.0f, 38.05f), 0f, 4.4f, pal);
            PlacePrefabGrounded(PrefabBronzeLamp, zone, "入口豆灯_北", new Vector3(2.95f, 80.76f, 37.35f), 0f, Vector3.one, true);
            PlacePrefabGrounded(PrefabBronzeLamp, zone, "入口豆灯_南", new Vector3(2.95f, 80.76f, 28.25f), 0f, Vector3.one, true);
            AddWarmLight(zone, "探索入口暖光", new Vector3(2.8f, 82.6f, 32.8f), new Color(1.0f, 0.78f, 0.46f), 11f, 2.1f);
            MakeBox(zone, "探索平台_引路青石板带", new Vector3(7.1525f, 80.015f, 34.5f), new Vector3(10.095f, 0.03f, 3.2f), AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/V3_EntryPathStone.mat"), 0f, false);
            MakeBox(zone, "探索平台_引路青铜镶边_南", new Vector3(7.1525f, 80.019f, 32.85f), new Vector3(10.095f, 0.036f, 0.14f), pal.Bronze, 0f, false);
            MakeBox(zone, "探索平台_引路青铜镶边_北", new Vector3(7.1525f, 80.019f, 36.15f), new Vector3(10.095f, 0.036f, 0.14f), pal.Bronze, 0f, false);
            MakeBox(zone, "探索平台_跨坎石阶过渡", new Vector3(1.88f, 80.012f, 32.8f), new Vector3(0.45f, 0.04f, 8.8f), pal.Bronze, 0f, false);

            // Ceremonial flanking props framing the west apron edges without touching altar deck
            PlacePrefabGroundedNoCol(PrefabTripod, zone, "入口南礼鼎", new Vector3(3.6f, 80.0f, 26.6f), 25f, Vector3.one * 1.05f);
            PlacePrefabGroundedNoCol(PrefabStoneWell, zone, "外库西南青石蓄水井", new Vector3(4.0f, 80.0f, 39.2f), 15f, Vector3.one);
            PlacePrefabGroundedNoCol(PrefabStaveBarrel, zone, "外库西南蓄水桶", new Vector3(3.4f, 80.0f, 41.0f), -20f, Vector3.one);
            PlacePrefabGroundedNoCol(PrefabPotteryJar, zone, "外库西南陶水罐", new Vector3(5.1f, 80.0f, 38.6f), 35f, Vector3.one);
            PlacePrefabGroundedNoCol(PrefabTimberLogStack, zone, "外库圆木堆垛_西", new Vector3(3.7f, 80.0f, 44.8f), 12f, Vector3.one);
            PlacePrefabGroundedNoCol(PrefabHempCurtain, zone, "外库NW素麻悬帷", new Vector3(9.8f, 80.0f, 45.4f), -18f, Vector3.one * 0.92f);

            // Perimeter balustrades & corner pillar bases
            BuildStoneBalustradeRun(zone, pal, "南栏杆", new Vector3(2.6f, 80.0f, 25.35f), new Vector3(25.5f, 80.0f, 25.35f));
            BuildStoneBalustradeRun(zone, pal, "东观景栏杆", new Vector3(25.5f, 80.0f, 25.35f), new Vector3(25.5f, 80.0f, 46.65f));
            BuildStoneBalustradeRun(zone, pal, "北栏杆", new Vector3(2.6f, 80.0f, 46.65f), new Vector3(25.5f, 80.0f, 46.65f));
            PlacePrefabGrounded(PrefabPillarBase, zone, "角柱础_SE", new Vector3(25.4f, 80.0f, 25.5f), 0f, Vector3.one, true);
            PlacePrefabGrounded(PrefabPillarBase, zone, "角柱础_NE", new Vector3(25.4f, 80.0f, 46.5f), 0f, Vector3.one, true);
            PlacePrefabGrounded(PrefabPillarBase, zone, "角柱础_NW", new Vector3(2.7f, 80.0f, 46.5f), 0f, Vector3.one, true);

            // Sub-zone 1 (NW Staging Yard): stacked ballast stones, tilted timber gantry, formal craft props
            PlacePrefabGrounded(PrefabBrokenWall, zone, "外库倾塌石墙_NW", new Vector3(6.2f, 80.0f, 44.2f), 14f, new Vector3(0.28f, 0.22f, 0.28f), true);
            PlacePrefabGrounded(PrefabBrokenPier, zone, "外库脱榫方墩_NW", new Vector3(10.0f, 80.0f, 43.8f), -22f, new Vector3(0.32f, 0.28f, 0.32f), true);
            PlaceBallastBlock(zone, pal, "候装镇石_甲", new Vector3(5.6f, 80.0f, 40.6f), 12f);
            PlaceBallastBlock(zone, pal, "候装镇石_乙", new Vector3(7.1f, 80.0f, 41.4f), -18f);
            PlaceBallastBlock(zone, pal, "候装镇石_丙", new Vector3(6.3f, 80.95f, 41.0f), 6f);
            BuildTiltedGantryFrame(zone, pal, new Vector3(9.8f, 80.0f, 40.8f));
            PlacePrefabGrounded(PrefabCrate, zone, "候装木箱_NW甲", new Vector3(11.6f, 80.0f, 42.4f), 18f, Vector3.one, true);
            PlacePrefabGrounded(PrefabCrate, zone, "候装木箱_NW乙", new Vector3(8.2f, 80.0f, 43.2f), -32f, new Vector3(0.88f, 0.88f, 0.88f), true);
            PlacePrefabGrounded(PrefabSack, zone, "候装麻袋_NW甲", new Vector3(7.6f, 80.0f, 39.8f), 25f, Vector3.one, true);
            PlacePrefabGrounded(PrefabSackStanding, zone, "候装立袋_NW乙", new Vector3(11.2f, 80.0f, 40.2f), -48f, Vector3.one, true);
            PlacePrefabGrounded(PrefabTimberBeamStack, zone, "候装方木梁垛_NW", new Vector3(4.3f, 80.0f, 43.4f), 8f, Vector3.one, true);
            PlacePrefabGrounded(PrefabClayUrn, zone, "候装灰陶大瓮_NW", new Vector3(12.2f, 80.0f, 44.6f), 20f, Vector3.one, true);

            // Sub-zone 2 (Central-North Calibrating Dais + Real Stele & Qianjun Puzzle Supply Chest)
            var daisPos = new Vector3(15.4f, 80.0f, 36.8f);
            MakeBox(zone, "校衡石台基", daisPos + new Vector3(0f, 0.11f, 0f), new Vector3(6.8f, 0.22f, 6.2f), pal.Stone);
            MakeBox(zone, "校衡石台_内嵌铺面", daisPos + new Vector3(0f, 0.225f, 0f), new Vector3(5.8f, 0.03f, 5.2f), pal.Layer1DaisStone, 0f, false);
            foreach (var sx in new[] { -3.32f, 3.32f })
                foreach (var sz in new[] { -3.02f, 3.02f })
                    MakeBox(zone, $"校衡台青铜角饰_{(sx < 0 ? "W" : "E")}{(sz < 0 ? "S" : "N")}",
                        daisPos + new Vector3(sx, 0.12f, sz), new Vector3(0.24f, 0.26f, 0.24f), pal.Bronze, 0f, false);

            var steleGo = BuildSurveyStele(zone, pal, "司衡校石残碑", daisPos + new Vector3(1.6f, 0.22f, 1.8f), -110f, 2.3f);
            WireSurveyStele(steleGo, assets, ctx);

            PlacePrefabGrounded(PrefabTripod, zone, "校衡青铜三足鼎", daisPos + new Vector3(-1.7f, 0.22f, 1.7f), 20f, Vector3.one, true);
            PlacePrefabGrounded(PrefabBronzeLamp, zone, "校衡石台豆灯", daisPos + new Vector3(0.2f, 0.22f, 2.1f), 0f, Vector3.one, true);
            AddWarmLight(zone, "探索平台暖光", daisPos + new Vector3(0f, 2.6f, 0.2f), new Color(1.0f, 0.80f, 0.50f), 14f, 2.6f);

            // Qianjun Talisman Puzzle: Hinged Pine-Ink Supply Chest + Movable GlyphHeavyBody Pinning Stone
            Vector3 chestPos = daisPos + new Vector3(-1.05f, 0.22f, -1.15f);
            var supplyChest = BuildInteractiveSupplyChest(zone, pal, assets, ctx, chestPos, 196f);
            var ringGo = MakeCylinder(zone, "上层补给点标识环", chestPos + new Vector3(0f, 0.008f, 0f), 0.82f, 0.016f, pal.BronzeGlow, false);
            var ringRend = ringGo.GetComponent<MeshRenderer>();

            // Placed cleanly adjacent (>= 0.23m clearance gap from chest hull) on flat dais surface
            Vector3 stonePos = daisPos + new Vector3(0.28f, 0.22f, -1.72f);
            var pinningStone = BuildMovablePinningStone(zone, pal, assets, ctx, stonePos, ringRend, pal.BronzeGlow, pal.SupplyAccent);
            if (ctx != null)
            {
                ctx.Layer1SupplyChest = supplyChest;
                ctx.Layer1PinningStone = pinningStone;
                ctx.Layer1ExploreArea = CreateNarrationAreaTrigger(zone, "旁白触发区_上层司衡外库", new Vector3(13.88f, 81.5f, 36.0f), new Vector3(23.5f, 4.0f, 21.5f));
                ctx.Layer1DaisArea = CreateNarrationAreaTrigger(zone, "旁白触发区_上层校衡石台", new Vector3(15.4f, 81.5f, 36.8f), new Vector3(8.0f, 4.0f, 7.6f));
                ctx.Layer1OverlookArea = CreateNarrationAreaTrigger(zone, "旁白触发区_上层东崖观澜", new Vector3(22.8f, 81.5f, 31.4f), new Vector3(5.4f, 4.0f, 10.0f));
            }

            PlacePrefabGrounded(PrefabBench, zone, "校衡工匠长凳", daisPos + new Vector3(2.0f, 0.22f, -1.1f), 85f, Vector3.one, true);
            PlacePrefabGrounded(PrefabSack, zone, "校衡补给麻袋", daisPos + new Vector3(-2.1f, 0.22f, -0.2f), 42f, Vector3.one, true);

            // Sub-zone 3 (East/South 180° Cliff Overlook): bronze sighting posts & resting bench
            BuildOverlookPost(zone, pal, "东崖观澜标柱_南", new Vector3(23.8f, 80.0f, 28.4f), -90f);
            BuildOverlookPost(zone, pal, "东崖观澜标柱_北", new Vector3(23.8f, 80.0f, 34.4f), -90f);
            PlacePrefabGrounded(PrefabBench, zone, "观澜木凳", new Vector3(22.4f, 80.0f, 31.4f), 90f, Vector3.one, true);

            // Sub-zone 4 (NE Natural Cliff Edge & SE Pine Accent)
            PlacePrefabGrounded(PrefabBrokenWall, zone, "外库残垣_NE", new Vector3(21.4f, 80.0f, 43.8f), -28f, new Vector3(0.26f, 0.22f, 0.26f), true);
            PlacePrefabGrounded(PrefabRockA, zone, "东北角风化岩甲", new Vector3(23.8f, 80.0f, 43.2f), 40f, new Vector3(0.85f, 0.85f, 0.85f), true);
            PlacePrefabGrounded(PrefabRockB, zone, "东北角风化岩乙", new Vector3(20.6f, 80.0f, 44.8f), -55f, new Vector3(0.80f, 0.80f, 0.80f), true);
            PlacePrefabGrounded(PrefabRockRubble, zone, "东北角碎石堆", new Vector3(22.2f, 80.0f, 41.8f), 15f, Vector3.one, true);
            PlacePrefabGrounded(PrefabPineA, zone, "探崖北山松_东北", new Vector3(23.9f, 80.0f, 44.8f), 115f, new Vector3(0.92f, 0.92f, 0.92f), true);
            PlacePrefabGrounded(PrefabPineB, zone, "探崖山松_北缘", new Vector3(18.6f, 80.0f, 44.8f), -42f, new Vector3(0.80f, 0.80f, 0.80f), true);
            PlacePrefabGrounded(PrefabPineA, zone, "探崖南山松", new Vector3(19.8f, 80.0f, 26.8f), 35f, new Vector3(0.76f, 0.76f, 0.76f), true);

            sb.AppendLine("Built Zone 1: Formal Layer1 Explore Platform (24x22m @ X=1.88..25.88, Z=25..47, Y=80m) with PBR stone/cliff mats, interactive Stele, and Qianjun Stone->Chest puzzle.");
        }

        static Layer1ExploreAssets EnsureLayer1ExploreAssets(StringBuilder sb)
        {
            T LoadOrCreateSO<T>(string assetPath, Action<T> configure) where T : ScriptableObject
            {
                string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                var so = AssetDatabase.LoadAssetAtPath<T>(assetPath);
                if (!so)
                {
                    so = ScriptableObject.CreateInstance<T>();
                    AssetDatabase.CreateAsset(so, assetPath);
                }
                configure(so);
                EditorUtility.SetDirty(so);
                return so;
            }

            var flowStoneCleared = LoadOrCreateSO<FlowNodeSO>(FlowPinningStoneClearedPath, f =>
            {
                f.flowId = "ch02.layer1.pinning_stone_cleared";
                f.displayName = "二章上层·移开压匣镇石";
                f.description = "在第二章第一层司衡外库，以千钧符牵引移开压住考工补给箱的镇石。";
            });
            var flowSupplyOpened = LoadOrCreateSO<FlowNodeSO>(FlowExploreSupplyOpenedPath, f =>
            {
                f.flowId = "ch02.layer1.explore_supply_opened";
                f.displayName = "二章上层·开启司衡外库补给箱";
                f.description = "移开压匣镇石后开启司衡外库补给箱并取得醒神松墨。";
            });
            var flowSteleRead = LoadOrCreateSO<FlowNodeSO>(FlowSurveySteleReadPath, f =>
            {
                f.flowId = "ch02.layer1.survey_stele_read";
                f.displayName = "二章上层·阅览司衡校石残碑";
                f.description = "在司衡外库中央校衡石台阅览校石残碑铭文。";
            });
            var flowGouguSolved = LoadOrCreateSO<FlowNodeSO>(FlowGouguPuzzleSolvedPath, f =>
            {
                f.flowId = "ch02.layer2.gougu_puzzle_solved";
                f.displayName = "二章中层·校矩秘室勾股合榫";
                f.description = "在校矩秘室将勾、股滑榫对准(3,4)或(4,3)并旋定校矩旋钮。";
            });
            var flowGouguLeafCollected = LoadOrCreateSO<FlowNodeSO>(FlowGouguLeafCollectedPath, f =>
            {
                f.flowId = "ch02.layer2.gougu_leaf_collected";
                f.displayName = "二章中层·拾取勾股矩印铜叶";
                f.description = "解开校矩双榫台并从铜叶匣中取出勾股矩印铜叶。";
            });
            var flowGouguLeafSeated = LoadOrCreateSO<FlowNodeSO>(FlowGouguLeafSeatedPath, f =>
            {
                f.flowId = "ch02.layer2.gougu_leaf_seated";
                f.displayName = "二章中层·装入勾股矩印铜叶";
                f.description = "将勾股矩印铜叶装入左腕准望匣导槽。";
            });

            var woodAudio = AssetDatabase.LoadAssetAtPath<InteractableAudioProfile>(AudioWoodProfilePath);
            var chestConfig = LoadOrCreateSO<ContainerConfigSO>(ConfigExploreChestPath, c =>
            {
                c.displayName = "司衡外库考工补给箱";
                c.openPrompt = "开启考工补给箱";
                c.openedSuccessMessage = "已启司衡外库补给箱，取出醒神松墨";
                c.alreadyOpenedMessage = "司衡外库补给箱已取空";
                c.openMode = ContainerOpenMode.HingeLid;
                c.openLocalEuler = new Vector3(-95f, 0f, 0f);
                c.openLocalOffset = new Vector3(0f, 0f, 0.35f);
                c.openDuration = 0.55f;
                c.audioProfile = woodAudio;
            });

            AssetDatabase.SaveAssets();
            sb.AppendLine("Ensured Chapter 2 Explore FlowNodeSOs (x6) and ContainerConfigSO (二章校石坪补给箱.asset).");
            return new Layer1ExploreAssets
            {
                FlowStoneCleared = flowStoneCleared,
                FlowSupplyOpened = flowSupplyOpened,
                FlowSteleRead = flowSteleRead,
                FlowGouguSolved = flowGouguSolved,
                FlowGouguLeafCollected = flowGouguLeafCollected,
                FlowGouguLeafSeated = flowGouguLeafSeated,
                ChestConfig = chestConfig,
                WoodAudio = woodAudio
            };
        }

        // 不从旧二章重新克隆，也不覆盖 ArtEdit。保留在 V3 里手工调整过的层级、布景和原有主线接线。
        [MenuItem(MenuRoot + "只重建V3白盒流程接线", false, 2)]
        public static void RebuildChapterFlow()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            WireExplorationFlow(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, TargetScenePath))
                throw new InvalidOperationException("无法保存 " + TargetScenePath);
        }

        static void WireExplorationFlow(Scene scene)
        {
            if (!scene.IsValid() || scene.path != TargetScenePath)
                throw new InvalidOperationException("仅允许接线到 V3 白盒。");

            var roots = scene.GetRootGameObjects();
            var chapter = roots.SelectMany(r => r.GetComponentsInChildren<ObjectiveChapterFlow>(true)).Single();
            var player = chapter.rpg;
            if (!player || player.chapter != chapter)
                throw new InvalidOperationException("V3 章节与玩家的双向引用缺失。");

            var sources = roots.SelectMany(r => r.GetComponentsInChildren<ChapterFlowObject>(true)).ToArray();
            foreach (var source in sources)
            {
                source.defaultPlayer = player;
                if (PrefabUtility.IsPartOfPrefabInstance(source))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(source);
            }

            var lift = roots.SelectMany(r => r.GetComponentsInChildren<Chapter02BasketMotion>(true)).Single();
            lift.departureClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BasketDeparture.wav");
            if (!lift.departureClip) throw new InvalidOperationException("缺少二章吊篮启动声。");
            lift.dockingClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BasketDocking.wav");
            if (!lift.dockingClip) throw new InvalidOperationException("缺少二章吊篮停靠声。");
            if (PrefabUtility.IsPartOfPrefabInstance(lift)) PrefabUtility.RecordPrefabInstancePropertyModifications(lift);

            var tenon = roots.SelectMany(r => r.GetComponentsInChildren<WorkshopTenonObjective>(true)).Single();
            tenon.glideClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/TenonGlide.wav");
            tenon.latchClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/TenonLatch.wav");
            if (!tenon.glideClip || !tenon.latchClip) throw new InvalidOperationException("缺少主榫轻滑或合扣音效。");
            if (PrefabUtility.IsPartOfPrefabInstance(tenon)) PrefabUtility.RecordPrefabInstancePropertyModifications(tenon);

            var pen = player.GetComponent<GlyphPenController>();
            var qianjun = AssetDatabase.LoadAssetAtPath<GlyphTemplate>(GlyphQianjunPath);
            var seal = AssetDatabase.LoadAssetAtPath<GlyphTemplate>(GlyphSealBossPath);
            if (!pen || !qianjun || !seal || !(seal.effect is SealBossGlyphEffectDefinition))
                throw new InvalidOperationException("二章缺少墨规笔、千钧符或封印符效果。");
            var flowAltarRubbing = EnsureAltarRubbingFlowNode();
            var palette = EnsurePalette();
            var altarRubbing = UpgradeAltarAndInstallRubbing(scene, palette, player, qianjun, flowAltarRubbing);
            var sealStele = sources.OfType<SealGlyphSteleInteractable>().Single();
            WireNorthCaveSealTeaching(sealStele, seal);

            pen.sealBoss = sources.OfType<TaiyiBossController>().Single();
            pen.sealStele = sealStele;
            pen.qianjunRubbingFlowNode = flowAltarRubbing;
            pen.activeTemplates = (pen.activeTemplates ?? Array.Empty<GlyphTemplate>())
                .Where(t => t && !(t.effect is SealBossGlyphEffectDefinition)).Append(seal).ToArray();
            if (PrefabUtility.IsPartOfPrefabInstance(pen)) PrefabUtility.RecordPrefabInstancePropertyModifications(pen);

            WireAltarMainLineFlow(scene, chapter, player, lift, altarRubbing, flowAltarRubbing);

            var narration = roots.SelectMany(r => r.GetComponentsInChildren<Chapter02Narration>(true)).FirstOrDefault();
            if (narration)
                Chapter02V2NarrationInstaller.ApplyToNarration(narration, validateAudioFiles: true);

            // Re-collect flow objects after installing the altar rubbing so its defaultPlayer is also verified.
            sources = roots.SelectMany(r => r.GetComponentsInChildren<ChapterFlowObject>(true)).ToArray();
            foreach (var source in sources)
            {
                source.defaultPlayer = player;
                if (PrefabUtility.IsPartOfPrefabInstance(source))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(source);
            }

            // The source dock mesh is shared with the original chapter. Rebind only this scene.
            var oldBank = AssetDatabase.LoadAssetAtPath<Mesh>(AssetDatabase.GUIDToAssetPath("679b308f23a24a1080aac20a975380dc"));
            if (oldBank)
            {
                var newBank = AssetDatabase.LoadAssetAtPath<Mesh>($"{MatFolder}/V3_DockABank.asset");
                if (!newBank) throw new InvalidOperationException("缺少 A 岸网格");
                foreach (var filter in roots.SelectMany(r => r.GetComponentsInChildren<MeshFilter>(true)))
                    if (filter.sharedMesh == oldBank)
                    {
                        filter.sharedMesh = newBank;
                        if (PrefabUtility.IsPartOfPrefabInstance(filter))
                            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
                    }
            }
            var stone = sources.OfType<GlyphHeavyBody>().Single(h => h.clearedFlowNode);
            var chest = sources.OfType<SupplyRewardContainerInteractable>().Single(c => c.completionFlowNode);
            var stele = sources.OfType<SurveySteleInteractable>().Single();
            var puzzle = sources.OfType<GouguTenonPuzzleInteractable>().Single();
            var leaf = sources.OfType<CopperLeafPickupInteractable>().Single(l => l.leafId == "leaf.gougu");

            // 支线只观察各交互物已写入的原节点，不反向写进度，不参与主线五段的 AND 条件。
            var objectives = new List<CompletedFlowChapterObjective>(chapter.optionalFlows);
            void Observe(FlowNodeSO node, string expectedPath)
            {
                if (!node || AssetDatabase.GetAssetPath(node) != expectedPath)
                    throw new InvalidOperationException("V3 流程节点未接到对应交互物：" + expectedPath);
                var objective = objectives.SingleOrDefault(o => o && o.condition?.requiredFlows?.Length == 1 &&
                    o.condition.requiredFlows[0] == node);
                if (objective) return;

                var go = new GameObject(node.displayName);
                go.transform.SetParent(chapter.transform, false);
                objective = go.AddComponent<CompletedFlowChapterObjective>();
                objective.condition.requiredFlows = new[] { node };
                objectives.Add(objective);
            }

            Observe(stone.clearedFlowNode, FlowPinningStoneClearedPath);
            Observe(chest.completionFlowNode, FlowExploreSupplyOpenedPath);
            Observe(stele.completionFlowNode, FlowSurveySteleReadPath);
            Observe(puzzle.solvedFlowNode, FlowGouguPuzzleSolvedPath);
            Observe(leaf.collectedFlowNode, FlowGouguLeafCollectedPath);
            Observe(leaf.seatedFlowNode, FlowGouguLeafSeatedPath);
            chapter.optionalFlows = objectives.ToArray();
            Debug.Log($"[Chapter02V3Whitebox] 玩家已接入 {sources.Length} 个流程物体，主线 {chapter.stages.Length} 段，可选目标 {objectives.Count} 项。");
        }

        static FlowNodeSO EnsureAltarRubbingFlowNode()
        {
            string dir = Path.GetDirectoryName(FlowAltarQianjunRubbingPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var node = AssetDatabase.LoadAssetAtPath<FlowNodeSO>(FlowAltarQianjunRubbingPath);
            if (!node)
            {
                node = ScriptableObject.CreateInstance<FlowNodeSO>();
                AssetDatabase.CreateAsset(node, FlowAltarQianjunRubbingPath);
            }
            node.flowId = "ch02.altar.qianjun_rubbing_taken";
            node.displayName = "二章祭坛·取得千钧符摹本";
            node.description = "在第二章第一层朱砂祭坛取得【千钧符摹本】，弹出左腕准望匣画符教学卡。";
            EditorUtility.SetDirty(node);
            return node;
        }

        static GlyphRubbingInteractable UpgradeAltarAndInstallRubbing(
            Scene scene,
            Palette pal,
            LinearRpgController player,
            GlyphTemplate qianjun,
            FlowNodeSO flowAltarRubbing)
        {
            var roots = scene.GetRootGameObjects();
            var altarTf = roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t && t.name == "朱砂祭坛");
            if (!altarTf)
                throw new InvalidOperationException("V3 场景缺少【朱砂祭坛】节点。");

            // 1. Hide whitebox MeshRenderer and tune BoxCollider top to ergonomic VR table height (local Y = 1.04m).
            var oldRenderer = altarTf.GetComponent<MeshRenderer>();
            if (oldRenderer)
            {
                oldRenderer.enabled = false;
                if (PrefabUtility.IsPartOfPrefabInstance(oldRenderer))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(oldRenderer);
            }
            var altarCol = altarTf.GetComponent<BoxCollider>();
            if (altarCol)
            {
                altarCol.size = new Vector3(2.34f, 1.04f, 2.34f);
                altarCol.center = new Vector3(0f, 0.52f, 0f);
                EditorUtility.SetDirty(altarCol);
                if (PrefabUtility.IsPartOfPrefabInstance(altarCol))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(altarCol);
            }

            // 2. Rebuild formal pre-Qin Cinnabar Altar visual assembly (idempotent).
            var oldVisual = altarTf.Find("朱砂祭坛_高模视觉");
            if (oldVisual) UnityEngine.Object.DestroyImmediate(oldVisual.gameObject);
            var visualRoot = new GameObject("朱砂祭坛_高模视觉").transform;
            visualRoot.SetParent(altarTf, false);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Material EnsureAltarMat(string path, Color col, float metallic, float smooth, Color? emission = null, Texture2D baseTex = null)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m)
                {
                    m = new Material(urpLit);
                    AssetDatabase.CreateAsset(m, path);
                }
                else if (urpLit && m.shader != urpLit) m.shader = urpLit;
                m.SetColor("_BaseColor", col);
                m.SetFloat("_Metallic", metallic);
                m.SetFloat("_Smoothness", smooth);
                if (baseTex) m.SetTexture("_BaseMap", baseTex);
                if (emission.HasValue)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", emission.Value);
                }
                else
                {
                    m.DisableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", Color.black);
                }
                EditorUtility.SetDirty(m);
                return m;
            }

            var cinnabarMat = EnsureAltarMat($"{MatFolder}/V3_AltarCinnabarLacquer.mat",
                new Color(0.56f, 0.13f, 0.09f), 0.12f, 0.42f, new Color(0.14f, 0.025f, 0.015f));
            var paperTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/Resources/KaogongUI/GlyphPaper.png");
            var parchmentMat = EnsureAltarMat($"{MatFolder}/V3_RubbingParchment.mat",
                new Color(0.95f, 0.90f, 0.80f), 0f, 0.18f, new Color(0.16f, 0.12f, 0.06f), paperTex);

            // Stepped ceremonial stone & dark slate plinth with bronze corner clasps
            MakeLocalBox(visualRoot, "祭坛_石台基座下阶", new Vector3(0f, 0.14f, 0f), new Vector3(2.44f, 0.28f, 2.44f), pal.Layer1DaisStone, 0f, false);
            MakeLocalBox(visualRoot, "祭坛_石台基座上阶", new Vector3(0f, 0.36f, 0f), new Vector3(2.04f, 0.16f, 2.04f), pal.DarkSlate, 0f, false);
            foreach (float sx in new[] { -1.14f, 1.14f })
                foreach (float sz in new[] { -1.14f, 1.14f })
                    MakeLocalBox(visualRoot, $"祭坛_青铜角饰_{(sx < 0 ? "L" : "R")}{(sz < 0 ? "F" : "B")}",
                        new Vector3(sx, 0.18f, sz), new Vector3(0.20f, 0.36f, 0.20f), pal.Bronze, 0f, false);

            // Ceremonial altar table body using formal Concentric Bench prefab (fallback: carved stone core)
            var benchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabConcentricBench);
            if (benchPrefab)
            {
                var benchInst = PrefabUtility.InstantiatePrefab(benchPrefab, visualRoot) as GameObject;
                if (benchInst)
                {
                    benchInst.name = "祭坛_礼仪石案";
                    benchInst.transform.localPosition = new Vector3(0f, 0.44f, 0f);
                    benchInst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    benchInst.transform.localScale = Vector3.one;
                    StripVisualOnlyPrefabComponents(benchInst, stripColliders: true);
                    Physics.SyncTransforms();
                    var rends = benchInst.GetComponentsInChildren<Renderer>(true);
                    if (rends.Length > 0)
                    {
                        Bounds b = rends[0].bounds;
                        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                        float targetHeight = 0.58f;
                        float currentH = Mathf.Max(0.1f, b.size.y);
                        float scaleY = targetHeight / currentH;
                        float scaleXZ = Mathf.Min(1.56f / Mathf.Max(0.1f, b.size.x), 1.32f / Mathf.Max(0.1f, b.size.z));
                        benchInst.transform.localScale = new Vector3(scaleXZ, scaleY, scaleXZ);
                        GroundVisualToLocalY(benchInst.transform, visualRoot, 0.44f);
                    }
                }
            }
            else
            {
                MakeLocalBox(visualRoot, "祭坛_礼仪石柱体", new Vector3(0f, 0.72f, 0f), new Vector3(1.36f, 0.56f, 1.12f), pal.Stone, 0f, false);
            }

            // Formal bronze-trimmed cinnabar ritual slab at local Y = 1.00..1.06m (tabletop at world Y = 81.06m)
            MakeLocalBox(visualRoot, "祭坛_青铜托边", new Vector3(0f, 1.015f, 0f), new Vector3(1.54f, 0.05f, 1.26f), pal.Bronze, 0f, false);
            MakeLocalBox(visualRoot, "祭坛_朱砂礼盘", new Vector3(0f, 1.045f, 0f), new Vector3(1.42f, 0.04f, 1.14f), cinnabarMat, 0f, false);
            MakeLocalBox(visualRoot, "祭坛_错金前饰条", new Vector3(0f, 1.045f, -0.59f), new Vector3(1.46f, 0.03f, 0.04f), pal.BronzeGlow, 0f, false);

            // Flanking bronze ritual lamps on front-left and front-right corners (-local Z faces arena/player)
            var lampPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabBronzeLamp);
            if (lampPrefab)
            {
                foreach (var (lampName, lx) in new[] { ("祭坛豆灯_左", -0.88f), ("祭坛豆灯_右", 0.88f) })
                {
                    var lampInst = PrefabUtility.InstantiatePrefab(lampPrefab, visualRoot) as GameObject;
                    if (!lampInst) continue;
                    lampInst.name = lampName;
                    lampInst.transform.localPosition = new Vector3(lx, 0.44f, -0.78f);
                    lampInst.transform.localRotation = Quaternion.identity;
                    lampInst.transform.localScale = Vector3.one * 0.92f;
                    StripVisualOnlyPrefabComponents(lampInst, stripColliders: true);
                    GroundVisualToLocalY(lampInst.transform, visualRoot, 0.44f);
                }
            }
            AddWarmLight(visualRoot, "朱砂祭坛暖光", altarTf.TransformPoint(new Vector3(0f, 2.05f, -0.35f)),
                new Color(1.0f, 0.78f, 0.46f), 11f, 3.0f);

            // 3. Install interactive main-line 【千钧符摹本】 on the front-center of the cinnabar ritual slab.
            var oldRubbing = altarTf.Find("千钧符摹本_祭坛主线");
            if (oldRubbing) UnityEngine.Object.DestroyImmediate(oldRubbing.gameObject);

            var rubbingGo = new GameObject("千钧符摹本_祭坛主线");
            rubbingGo.transform.SetParent(altarTf, false);
            rubbingGo.transform.localPosition = new Vector3(0f, 1.065f, -0.34f);
            rubbingGo.transform.localRotation = Quaternion.identity;

            var scrollVisual = new GameObject("摹本实体视觉根");
            scrollVisual.transform.SetParent(rubbingGo.transform, false);
            scrollVisual.transform.localPosition = new Vector3(0f, 0.11f, 0f);
            // Tilted gently toward -local Z (world -X, facing approaching player) for crisp readability.
            scrollVisual.transform.localRotation = Quaternion.Euler(-26f, 0f, 0f);

            // Wooden lectern base + unfurled parchment scroll + bronze rollers + raised cinnabar 【千钧符】 emblem
            MakeLocalBox(rubbingGo.transform, "摹本_青铜书托", new Vector3(0f, 0.025f, 0.04f), new Vector3(0.56f, 0.05f, 0.34f), pal.Bronze, 0f, false);
            MakeLocalBox(scrollVisual.transform, "摹本_拓纸卷面", Vector3.zero, new Vector3(0.48f, 0.36f, 0.014f), parchmentMat, 0f, false);
            MakeLocalBox(scrollVisual.transform, "摹本_左卷轴杆", new Vector3(-0.255f, 0f, 0f), new Vector3(0.032f, 0.40f, 0.032f), pal.Timber, 0f, false);
            MakeLocalBox(scrollVisual.transform, "摹本_右卷轴杆", new Vector3(0.255f, 0f, 0f), new Vector3(0.032f, 0.40f, 0.032f), pal.Timber, 0f, false);
            MakeLocalBox(scrollVisual.transform, "摹本_左轴铜帽", new Vector3(-0.255f, 0.21f, 0f), new Vector3(0.038f, 0.026f, 0.038f), pal.BronzeGlow, 0f, false);
            MakeLocalBox(scrollVisual.transform, "摹本_右轴铜帽", new Vector3(0.255f, 0.21f, 0f), new Vector3(0.038f, 0.026f, 0.038f), pal.BronzeGlow, 0f, false);

            // Raised cinnabar strokes of 【千钧符】 on the front (-local Z) face of the scroll
            MakeLocalBox(scrollVisual.transform, "摹本_千钧顶横", new Vector3(0f, 0.105f, -0.011f), new Vector3(0.26f, 0.022f, 0.008f), cinnabarMat, 0f, false);
            MakeLocalBox(scrollVisual.transform, "摹本_千钧中竖", new Vector3(0f, 0.040f, -0.011f), new Vector3(0.022f, 0.13f, 0.008f), cinnabarMat, 0f, false);
            MakeLocalBox(scrollVisual.transform, "摹本_千钧梯顶", new Vector3(0f, -0.025f, -0.011f), new Vector3(0.11f, 0.020f, 0.008f), cinnabarMat, 0f, false);
            MakeLocalBox(scrollVisual.transform, "摹本_千钧梯底", new Vector3(0f, -0.115f, -0.011f), new Vector3(0.20f, 0.020f, 0.008f), cinnabarMat, 0f, false);
            var leftLeg = MakeLocalBox(scrollVisual.transform, "摹本_千钧左腰", new Vector3(-0.072f, -0.070f, -0.011f), new Vector3(0.020f, 0.102f, 0.008f), cinnabarMat, 0f, false);
            leftLeg.transform.localRotation = Quaternion.Euler(0f, 0f, -24f);
            var rightLeg = MakeLocalBox(scrollVisual.transform, "摹本_千钧右腰", new Vector3(0.072f, -0.070f, -0.011f), new Vector3(0.020f, 0.102f, 0.008f), cinnabarMat, 0f, false);
            rightLeg.transform.localRotation = Quaternion.Euler(0f, 0f, 24f);

            var auraRoot = new GameObject("摹本指引流光根");
            auraRoot.transform.SetParent(rubbingGo.transform, false);
            auraRoot.transform.localPosition = Vector3.zero;
            MakeLocalCylinder(auraRoot.transform, "摹本_底座鎏金光环", new Vector3(0f, 0.006f, 0f), 0.36f, 0.012f, pal.BronzeGlow, false);
            AddWarmLight(auraRoot.transform, "千钧符摹本流光", rubbingGo.transform.TransformPoint(new Vector3(0f, 0.32f, -0.14f)),
                new Color(1.0f, 0.84f, 0.44f), 5.5f, 3.4f);

            var anchor = new GameObject("千钧符摹本_交互锚点").transform;
            anchor.SetParent(rubbingGo.transform, false);
            // Clear above altar BoxCollider (top Y=1.04m) and forward toward player for unobstructed ray & near pickup.
            anchor.localPosition = new Vector3(0f, 0.18f, -0.14f);

            var rubbing = rubbingGo.AddComponent<GlyphRubbingInteractable>();
            rubbing.defaultPlayer = player;
            rubbing.glyphTemplate = qianjun;
            rubbing.completionFlowNode = flowAltarRubbing;
            rubbing.interactionAnchor = anchor;
            rubbing.rubbingVisualRoot = scrollVisual;
            rubbing.glowingAuraRoot = auraRoot;
            rubbing.nearReach = 0.95f;
            rubbing.registerWithHandPickup = true;
            rubbing.blockDuringCombat = true;
            rubbing.openWristTeachingOnTake = true;
            rubbing.armFirstDrawGuide = true;
            rubbing.saveCheckpointOnTake = true;
            rubbing.hoverPrompt = "取用【千钧符摹本】";
            rubbing.successFeedback = "已取得【千钧符摹本】，准望匣已展开画符教学";
            rubbing.audioProfile = AssetDatabase.LoadAssetAtPath<InteractableAudioProfile>(AudioWoodProfilePath);

            EditorUtility.SetDirty(altarTf);
            EditorUtility.SetDirty(rubbingGo);
            return rubbing;
        }

        static void WireAltarMainLineFlow(
            Scene scene,
            ObjectiveChapterFlow chapter,
            LinearRpgController player,
            Chapter02BasketMotion lift,
            GlyphRubbingInteractable rubbing,
            FlowNodeSO flowAltarRubbing)
        {
            var roots = scene.GetRootGameObjects();

            // 1. Add mandatory CompletedFlowChapterObjective into CH02_REACH_HUB stage objectives (idempotent).
            var reachHubRow = chapter.stages.Single(s => s.stage && s.stage.stageId == "CH02_REACH_HUB");
            var existingObj = chapter.GetComponentsInChildren<CompletedFlowChapterObjective>(true)
                .FirstOrDefault(o => o && o.condition?.requiredFlows?.Length == 1 && o.condition.requiredFlows[0] == flowAltarRubbing);
            if (!existingObj)
            {
                var objGo = new GameObject(flowAltarRubbing.displayName);
                objGo.transform.SetParent(chapter.transform, false);
                existingObj = objGo.AddComponent<CompletedFlowChapterObjective>();
                existingObj.condition.requiredFlows = new[] { flowAltarRubbing };
            }
            if (!reachHubRow.objectives.Contains(existingObj))
            {
                reachHubRow.objectives = reachHubRow.objectives.Append(existingObj).ToArray();
                EditorUtility.SetDirty(chapter);
            }

            // 2. Wire Basket A softlock guard & Bridge checkpoint compatibility.
            lift.requiredUpperRubbing = rubbing;
            EditorUtility.SetDirty(lift);
            if (PrefabUtility.IsPartOfPrefabInstance(lift))
                PrefabUtility.RecordPrefabInstancePropertyModifications(lift);

            var bridge = roots.SelectMany(r => r.GetComponentsInChildren<Chapter02BridgeEquipment>(true)).Single();
            bridge.altarRubbing = rubbing;
            EditorUtility.SetDirty(bridge);
            if (PrefabUtility.IsPartOfPrefabInstance(bridge))
                PrefabUtility.RecordPrefabInstancePropertyModifications(bridge);

            // 3. Wire Chapter02GoldTrail.Leg.AltarToRubbing (appended at index 13 without shifting legs 0..12).
            var trail = roots.SelectMany(r => r.GetComponentsInChildren<Chapter02GoldTrail>(true)).Single();
            trail.altarRubbing = rubbing;
            int rubbingLegIdx = (int)Chapter02GoldTrail.Leg.AltarToRubbing;
            if (trail.legs == null || trail.legs.Length <= rubbingLegIdx)
            {
                var expanded = new QuestVisualHints[rubbingLegIdx + 1];
                if (trail.legs != null) Array.Copy(trail.legs, expanded, trail.legs.Length);
                trail.legs = expanded;
            }

            var encounterPt = trail.transform.Find("入祭坛守备区域") ??
                roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t && t.name == "首次接敌线");
            var altarFrontPt = trail.transform.Find("朱砂祭坛取摹位");
            if (!altarFrontPt)
            {
                altarFrontPt = new GameObject("朱砂祭坛取摹位").transform;
                altarFrontPt.SetParent(trail.transform, false);
            }
            var altarTf = rubbing.transform.parent;
            Vector3 frontWorld = altarTf.TransformPoint(new Vector3(0f, 0f, -1.85f));
            frontWorld.y = altarTf.position.y;
            altarFrontPt.position = frontWorld;

            var legNode = trail.transform.Find(nameof(Chapter02GoldTrail.Leg.AltarToRubbing));
            if (!legNode)
            {
                legNode = new GameObject(nameof(Chapter02GoldTrail.Leg.AltarToRubbing)).transform;
                legNode.SetParent(trail.transform, false);
                legNode.localPosition = Vector3.zero;
            }
            var route = legNode.GetComponent<QuestGuideRoute>() ?? legNode.gameObject.AddComponent<QuestGuideRoute>();
            route.points = encounterPt ? new[] { encounterPt, altarFrontPt } : new[] { altarFrontPt };
            trail.legs[rubbingLegIdx] = new QuestVisualHints { route = route, destination = altarFrontPt, trailDelay = 0f };
            EditorUtility.SetDirty(route);
            EditorUtility.SetDirty(trail);
            if (PrefabUtility.IsPartOfPrefabInstance(trail))
                PrefabUtility.RecordPrefabInstancePropertyModifications(trail);
        }

        static void WireNorthCaveSealTeaching(SealGlyphSteleInteractable stele, GlyphTemplate seal)
        {
            if (!stele || !seal) return;
            stele.sealTemplate = seal;
            stele.openWristTeachingOnLearn = true;
            stele.successFeedback = "已习得【封印符】，准望匣已展开笔顺教学";

            // Build/refresh optional safe practice GlyphStoryPanel right beside the North Cave shrine.
            var shrineTf = stele.transform;
            var oldBoard = shrineTf.Find("封印符_洞内试写画板");
            if (oldBoard) UnityEngine.Object.DestroyImmediate(oldBoard.gameObject);

            var boardGo = new GameObject("封印符_洞内试写画板");
            boardGo.transform.SetParent(shrineTf, false);
            boardGo.transform.localPosition = new Vector3(-0.88f, 1.38f, 0.96f);
            // GlyphBoard's -local Z faces the writer standing in front of the shrine (-local X, z=0).
            boardGo.transform.localRotation = Quaternion.LookRotation(new Vector3(0.75f, 0f, 0.92f), Vector3.up);

            var board = boardGo.AddComponent<GlyphBoard>();
            var panel = boardGo.AddComponent<GlyphStoryPanel>();
            panel.board = board;
            panel.template = seal;
            stele.practicePanel = panel;

            EditorUtility.SetDirty(boardGo);
            EditorUtility.SetDirty(stele);
        }

        static SceneExplorationContext EnsureSceneExplorationContext(Scene scene, StringBuilder sb)
        {
            var players = new List<LinearRpgController>();
            foreach (var r in scene.GetRootGameObjects())
                players.AddRange(r.GetComponentsInChildren<LinearRpgController>(true));
            var player = players.FirstOrDefault(p => p && p.isActiveAndEnabled) ?? players.FirstOrDefault(p => p);

            var pineSupplies = new List<ChapterPineInkSupply>();
            foreach (var r in scene.GetRootGameObjects())
                pineSupplies.AddRange(r.GetComponentsInChildren<ChapterPineInkSupply>(true));
            var pineInkSupply = pineSupplies.FirstOrDefault(s => s && s.isActiveAndEnabled) ?? pineSupplies.FirstOrDefault(s => s);

            if (player && !pineInkSupply)
            {
                pineInkSupply = player.gameObject.AddComponent<ChapterPineInkSupply>();
                pineInkSupply.player = player;
                var belt = player.GetComponentInChildren<ChapterToolBelt>(true);
                if (belt && belt.interaction)
                {
                    pineInkSupply.belt = belt.interaction;
                    if (belt.interaction.slots != null)
                        pineInkSupply.pocket = belt.interaction.slots.OfType<ToolBeltSlot>()
                            .FirstOrDefault(s => s && s.opening && s.opening.name == "FlatSleeve")
                            ?? belt.interaction.slots.OfType<ToolBeltSlot>().FirstOrDefault(s => s);
                    if (belt.pen && belt.pen.worldFallBoundary)
                        pineInkSupply.worldFallBoundary = belt.pen.worldFallBoundary;
                }
                var inkGo = AssetDatabase.LoadAssetAtPath<GameObject>(PineInkPrefabPath);
                pineInkSupply.prefab = inkGo ? inkGo.GetComponent<PineInkItem>() : null;
                pineInkSupply.fallbackRecovery = AssetDatabase.LoadAssetAtPath<RestoreDuLiItemEffectSO>(PineInkRecoveryPath);
                sb.AppendLine($"Installed & wired ChapterPineInkSupply on player '{player.name}' (pocket={(pineInkSupply.pocket ? pineInkSupply.pocket.name : "null")}).");
            }
            else
            {
                sb.AppendLine($"Resolved scene exploration context: player={(player ? player.name : "null")}, pineInkSupply={(pineInkSupply ? pineInkSupply.name : "null")}.");
            }

            return new SceneExplorationContext { Player = player, PineInkSupply = pineInkSupply };
        }

        static void WireSurveyStele(GameObject steleGo, Layer1ExploreAssets assets, SceneExplorationContext ctx)
        {
            if (!steleGo) return;
            var stele = steleGo.AddComponent<SurveySteleInteractable>();
            stele.steleTitle = "司衡校石残碑";
            stele.defaultPlayer = ctx?.Player;
            stele.completionFlowNode = assets?.FlowSteleRead;
            stele.audioProfile = assets?.WoodAudio;
            stele.nearReach = 0.45f;
            var plaque = steleGo.transform.Find("铜铭牌");
            if (plaque)
                stele.interactionAnchor = plaque;
        }

        static SupplyRewardContainerInteractable BuildInteractiveSupplyChest(
            Transform parent,
            Palette pal,
            Layer1ExploreAssets assets,
            SceneExplorationContext ctx,
            Vector3 groundPos,
            float yawDeg)
        {
            var chestGo = new GameObject("千钧锁匣_考工补给箱");
            chestGo.transform.SetParent(parent, false);
            chestGo.transform.position = groundPos;
            chestGo.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            var root = chestGo.transform;

            var hingeGo = new GameObject("箱盖铰链");
            hingeGo.transform.SetParent(root, false);
            hingeGo.transform.localPosition = new Vector3(0f, 0.40f, -0.26f);

            var chestFbx = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabHeroRationsChestFbx);
            var chestMat = AssetDatabase.LoadAssetAtPath<Material>(MatHeroRationsChest);
            var chestInst = chestFbx ? PrefabUtility.InstantiatePrefab(chestFbx, root) as GameObject : null;
            if (chestInst != null)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(chestInst))
                    PrefabUtility.UnpackPrefabInstance(chestInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                chestInst.name = "千钧锁匣_精模视觉";
                chestInst.transform.localPosition = Vector3.zero;
                chestInst.transform.localRotation = Quaternion.identity;
                chestInst.transform.localScale = Vector3.one * 0.55f;
                if (chestMat != null)
                {
                    foreach (var mr in chestInst.GetComponentsInChildren<MeshRenderer>(true))
                        mr.sharedMaterial = chestMat;
                }
                foreach (var col in chestInst.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(col);

                var lidTf = chestInst.transform.Find("Chest_Lid");
                if (lidTf)
                {
                    hingeGo.transform.position = lidTf.position;
                    hingeGo.transform.localRotation = Quaternion.identity;
                    lidTf.SetParent(hingeGo.transform, true);
                }

                var chestCol = chestGo.AddComponent<BoxCollider>();
                chestCol.center = new Vector3(0f, 0.24f, 0f);
                chestCol.size = new Vector3(0.84f, 0.48f, 0.50f);
            }
            else
            {
                // Fallback articulated Mohist timber-and-bronze supply chest (0.86 x 0.48 x 0.56 m)
                MakeLocalBox(root, "箱底板", new Vector3(0f, 0.04f, 0f), new Vector3(0.86f, 0.08f, 0.56f), pal.Timber);
                MakeLocalBox(root, "箱后壁", new Vector3(0f, 0.24f, -0.24f), new Vector3(0.86f, 0.32f, 0.08f), pal.Timber);
                MakeLocalBox(root, "箱前壁", new Vector3(0f, 0.24f, 0.24f), new Vector3(0.86f, 0.32f, 0.08f), pal.Timber);
                MakeLocalBox(root, "箱左壁", new Vector3(-0.39f, 0.24f, 0f), new Vector3(0.08f, 0.32f, 0.40f), pal.Timber);
                MakeLocalBox(root, "箱右壁", new Vector3(0.39f, 0.24f, 0f), new Vector3(0.08f, 0.32f, 0.40f), pal.Timber);
                MakeLocalBox(root, "前锁扣铜饰", new Vector3(0f, 0.33f, 0.29f), new Vector3(0.16f, 0.14f, 0.04f), pal.Bronze, 0f, false);

                MakeLocalBox(hingeGo.transform, "木盖主体", new Vector3(0f, 0.045f, 0.26f), new Vector3(0.90f, 0.09f, 0.60f), pal.Timber);
                MakeLocalBox(hingeGo.transform, "盖面铜箍_左", new Vector3(-0.28f, 0.095f, 0.26f), new Vector3(0.06f, 0.02f, 0.58f), pal.Bronze, 0f, false);
                MakeLocalBox(hingeGo.transform, "盖面铜箍_右", new Vector3(0.28f, 0.095f, 0.26f), new Vector3(0.06f, 0.02f, 0.58f), pal.Bronze, 0f, false);
            }

            var anchorGo = new GameObject("生成锚点");
            anchorGo.transform.SetParent(root, false);
            anchorGo.transform.localPosition = new Vector3(0f, 0.24f, 0f);

            var pineInkPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PineInkPrefabPath);
            var inkDisplay = pineInkPrefab ? PrefabUtility.InstantiatePrefab(pineInkPrefab, root) as GameObject : null;
            if (inkDisplay != null)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(inkDisplay))
                    PrefabUtility.UnpackPrefabInstance(inkDisplay, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inkDisplay.name = "PineInkDisplayVisual";
                inkDisplay.transform.localPosition = new Vector3(0f, 0.17f, 0f);
                inkDisplay.transform.localRotation = Quaternion.Euler(0f, 22f, 0f);
                inkDisplay.transform.localScale = Vector3.one;
                foreach (var rb in inkDisplay.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(rb);
                foreach (var col in inkDisplay.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(col);
                foreach (var mb in inkDisplay.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb) UnityEngine.Object.DestroyImmediate(mb);
            }
            else
            {
                var placeholder = MakeLocalBox(root, "PineInkDisplayPlaceholder", new Vector3(0f, 0.18f, 0f), new Vector3(0.04f, 0.03f, 0.14f), pal.DarkSlate, 22f, false);
                MakeLocalBox(placeholder.transform, "松墨金印点", new Vector3(0f, 0.6f, 0f), new Vector3(0.5f, 0.2f, 0.4f), pal.BronzeGlow, 0f, false);
            }

            var interactAnchor = new GameObject("开箱抓手锚点");
            interactAnchor.transform.SetParent(hingeGo.transform, false);
            interactAnchor.transform.localPosition = new Vector3(0f, 0.12f, 0.46f);

            var reward = chestGo.AddComponent<SupplyRewardContainerInteractable>();
            reward.config = assets?.ChestConfig;
            reward.movingPart = hingeGo.transform;
            reward.spawnAnchor = anchorGo.transform;
            reward.interactionAnchor = interactAnchor.transform;
            reward.nearReach = 0.35f;
            reward.defaultPlayer = ctx?.Player;
            reward.rewardKind = SupplyRewardKind.ChapterPineInk;
            reward.pineInkSupply = ctx?.PineInkSupply;
            reward.audioProfile = assets?.WoodAudio;
            reward.completionFlowNode = assets?.FlowSupplyOpened;
            if (assets != null && assets.FlowStoneCleared)
            {
                var flowAsset = AssetDatabase.LoadAssetAtPath<FlowNodeSO>(FlowPinningStoneClearedPath) ?? assets.FlowStoneCleared;
                reward.flowCondition ??= new FlowCondition();
                reward.flowCondition.requiredFlows = new[] { flowAsset };
                reward.flowCondition.unmetRequiredReason = "石压箱盖，先以千钧符牵引移开压匣镇石";

                var so = new SerializedObject(reward);
                so.Update();
                var condProp = so.FindProperty("flowCondition");
                var reqProp = condProp.FindPropertyRelative("requiredFlows");
                reqProp.ClearArray();
                reqProp.InsertArrayElementAtIndex(0);
                reqProp.GetArrayElementAtIndex(0).objectReferenceValue = flowAsset;
                condProp.FindPropertyRelative("unmetRequiredReason").stringValue = "石压箱盖，先以千钧符牵引移开压匣镇石";
                so.ApplyModifiedPropertiesWithoutUndo();

                if (reward.flowCondition == null || reward.flowCondition.requiredFlows == null ||
                    reward.flowCondition.requiredFlows.Length != 1 || reward.flowCondition.requiredFlows[0] != flowAsset)
                    throw new InvalidOperationException("Failed to wire SupplyRewardContainerInteractable.flowCondition.requiredFlows");
            }
            EditorUtility.SetDirty(reward);
            return reward;
        }

        static GlyphHeavyBody BuildMovablePinningStone(
            Transform parent,
            Palette pal,
            Layer1ExploreAssets assets,
            SceneExplorationContext ctx,
            Vector3 groundPos,
            Renderer statusRing,
            Material lockedMat,
            Material unlockedMat)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabBallastStone);
            GameObject root = prefab ? PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject : null;
            bool loadedFromPrefab = root != null;
            if (loadedFromPrefab)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(root))
                    PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                root.name = "千钧符轻解谜_压匣镇石";
                root.transform.position = groundPos;
                root.transform.rotation = Quaternion.Euler(0f, 24f, 0f);

                // Remove only the A-Basket / StoneCarrier-specific component, keeping native Rigidbody, BoxCollider, and PhysicsMaterial intact
                var carrierStone = root.GetComponent<NarutoVR.SealCombat.Enemies.BallastStone>();
                if (carrierStone)
                    UnityEngine.Object.DestroyImmediate(carrierStone);

                var col = root.GetComponent<BoxCollider>();
                if (col) col.enabled = true;

                Physics.SyncTransforms();
                if (col != null)
                {
                    root.transform.position += new Vector3(0f, groundPos.y - col.bounds.min.y, 0f);
                }
                else
                {
                    var renderers = root.GetComponentsInChildren<Renderer>(true);
                    if (renderers.Length > 0)
                    {
                        Bounds b = renderers[0].bounds;
                        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                        root.transform.position += new Vector3(0f, groundPos.y - b.min.y, 0f);
                    }
                }
            }
            else
            {
                root = new GameObject("千钧符轻解谜_压匣镇石");
                root.transform.SetParent(parent, false);
                root.transform.position = groundPos;
                root.transform.rotation = Quaternion.Euler(0f, 24f, 0f);
                var col = root.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, 0.43f, 0f);
                col.size = new Vector3(0.88f, 0.86f, 0.88f);
                MakeLocalBox(root.transform, "压匣倾石体", new Vector3(0f, 0.43f, 0f), new Vector3(0.88f, 0.86f, 0.88f), pal.Stone, 0f, false);
                MakeLocalBox(root.transform, "千钧缚铜带", new Vector3(0f, 0.45f, 0f), new Vector3(0.92f, 0.14f, 0.92f), pal.Bronze, 0f, false);
            }

            var rb = root.GetComponent<Rigidbody>() ?? root.AddComponent<Rigidbody>();
            if (!loadedFromPrefab)
            {
                rb.mass = 5f;
                rb.linearDamping = 0f;
                rb.angularDamping = 0.05f;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
            rb.useGravity = true;
            rb.isKinematic = false;
            rb.constraints &= ~RigidbodyConstraints.FreezeRotation;

            var heavy = root.GetComponent<GlyphHeavyBody>() ?? root.AddComponent<GlyphHeavyBody>();
            heavy.enabled = true;
            heavy.localAxis = Vector3.zero;
            heavy.player = ctx?.Player;
            heavy.clearedFlowNode = assets?.FlowStoneCleared;
            heavy.unlockDistance = 0.95f;
            heavy.requireGlyphImpulse = true;
            heavy.unlockFeedbackMessage = "压匣镇石已移开，可开启司衡外库补给箱";
            heavy.statusRingRenderer = statusRing;
            heavy.lockedRingMaterial = lockedMat;
            heavy.unlockedRingMaterial = unlockedMat;
            heavy.audioProfile = assets?.WoodAudio;
            EditorUtility.SetDirty(heavy);

            return heavy;
        }

        static void PlaceBallastBlock(Transform parent, Palette pal, string name, Vector3 groundPos, float yawDeg)
        {
            var inst = PlacePrefabGrounded(PrefabBallastStone, parent, name, groundPos, yawDeg, Vector3.one, true);
            if (inst != null) return;
            MakeBox(parent, name + "_石坯", groundPos + new Vector3(0f, 0.45f, 0f), new Vector3(0.95f, 0.9f, 0.95f), pal.Stone, yawDeg);
            MakeBox(parent, name + "_铜箍", groundPos + new Vector3(0f, 0.45f, 0f), new Vector3(1.0f, 0.14f, 1.0f), pal.Bronze, yawDeg, false);
        }

        static void BuildTiltedGantryFrame(Transform parent, Palette pal, Vector3 pos)
        {
            var holder = new GameObject("倾颓候装吊架");
            holder.transform.SetParent(parent, false);
            holder.transform.position = pos;
            holder.transform.rotation = Quaternion.Euler(0f, -16f, 0f);

            var gantryPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabTiltedGantryHero);
            if (gantryPrefab != null)
            {
                var inst = PrefabUtility.InstantiatePrefab(gantryPrefab, holder.transform) as GameObject;
                if (inst != null)
                {
                    inst.name = "倾颓候装吊架_精模视觉";
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.identity;
                    inst.transform.localScale = Vector3.one;
                }
                var colL = holder.AddComponent<BoxCollider>();
                colL.center = new Vector3(-1.10f, 1.15f, 0f);
                colL.size = new Vector3(0.38f, 2.30f, 1.44f);
                var colR = holder.AddComponent<BoxCollider>();
                colR.center = new Vector3(1.12f, 1.05f, 0f);
                colR.size = new Vector3(0.38f, 2.10f, 1.44f);
                return;
            }

            MakeLocalBox(holder.transform, "吊架地袱_左", new Vector3(-1.1f, 0.12f, 0f), new Vector3(0.32f, 0.24f, 1.4f), pal.Stone);
            MakeLocalBox(holder.transform, "吊架地袱_右", new Vector3(1.1f, 0.12f, 0f), new Vector3(0.32f, 0.24f, 1.4f), pal.Stone);

            var leftPost = MakeLocalBox(holder.transform, "吊架立柱_左", new Vector3(-1.05f, 1.35f, 0f), new Vector3(0.22f, 2.35f, 0.22f), pal.Timber);
            leftPost.transform.localRotation = Quaternion.Euler(0f, 0f, -6f);

            var rightPost = MakeLocalBox(holder.transform, "吊架立柱_右", new Vector3(1.15f, 1.15f, 0f), new Vector3(0.22f, 2.0f, 0.22f), pal.Timber);
            rightPost.transform.localRotation = Quaternion.Euler(4f, 0f, -14f);

            var beam = MakeLocalBox(holder.transform, "吊架倾梁", new Vector3(0.15f, 2.22f, 0f), new Vector3(2.85f, 0.24f, 0.24f), pal.Timber);
            beam.transform.localRotation = Quaternion.Euler(0f, 0f, -9f);

            var pulley = MakeLocalCylinder(holder.transform, "吊架铜滑轮", new Vector3(0.1f, 2.0f, 0f), 0.18f, 0.12f, pal.Bronze, false);
            pulley.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        static void BuildOverlookPost(Transform parent, Palette pal, string name, Vector3 groundPos, float yawDeg)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.position = groundPos;
            holder.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            MakeLocalBox(holder.transform, "望台标柱石座", new Vector3(0f, 0.225f, 0f), new Vector3(0.46f, 0.45f, 0.46f), pal.Stone);
            MakeLocalCylinder(holder.transform, "望台铜准标杆", new Vector3(0f, 1.15f, 0f), 0.06f, 1.45f, pal.Bronze, false);
            MakeLocalCylinder(holder.transform, "望台准度刻度环", new Vector3(0f, 1.55f, 0f), 0.16f, 0.05f, pal.WarmMark, false);
        }

        // ==================================================================
        // Zone 2: Mid-Level Extended Open Platform (15x16m) + Seated Mohist Room + CooldownStake (0m)
        // ==================================================================
        static void BuildMidExtendedPlatformAndRoom(
            Transform parent,
            Palette pal,
            bool rebuildFlankingRail,
            Layer1ExploreAssets assets,
            SceneExplorationContext ctx,
            StringBuilder sb)
        {
            var zone = CreateZoneRoot(parent, "V3_02_中层东扩平台与校矩秘室 (0m)");

            var stakePos = new Vector3(18.5f, 0.0f, 45.2f);
            var stakePlaceholderRoot = CreateZoneRoot(zone, "冷却镇桩_白盒视觉占位");
            MakeBox(stakePlaceholderRoot, "冷却镇桩_石基座", stakePos + new Vector3(0f, 0.45f, 0f), new Vector3(1.4f, 0.9f, 0.95f), pal.Stone);
            MakeBox(stakePlaceholderRoot, "冷却镇桩_木卡架", stakePos + new Vector3(0f, 1.02f, 0f), new Vector3(1.0f, 0.24f, 0.55f), pal.Timber);
            var stakeObj = PlacePrefabGrounded(PrefabStake, stakePlaceholderRoot, "冷却镇桩_视觉占位", stakePos + new Vector3(0f, 1.15f, 0f), 90f, Vector3.one, true);
            if (stakeObj == null)
                MakeCylinder(stakePlaceholderRoot, "冷却镇桩_替身铜橛", stakePos + new Vector3(0f, 1.45f, 0f), 0.14f, 0.65f, pal.BronzeGlow, false);

            MakeCylinder(stakePlaceholderRoot, "冷却镇桩_1.5m半径示意环", stakePos + new Vector3(0f, 0.015f, 0f), 1.5f, 0.02f, pal.SupplyAccent, false);
            MakeCylinder(stakePlaceholderRoot, "冷却镇桩_内圈铜框", stakePos + new Vector3(0f, 0.02f, 0f), 0.72f, 0.022f, pal.Bronze, false);
            AddWarmLight(stakePlaceholderRoot, "冷却镇桩指引光", stakePos + new Vector3(0f, 2.4f, 0f), new Color(0.55f, 0.95f, 0.85f), 5.5f, 1.8f);
            stakePlaceholderRoot.gameObject.SetActive(false);

            MakeFloorSlab(zone, "东扩平台_主石台", new Vector3(41.9f, 0.0f, 58.0f), new Vector3(15.2f, 1.6f, 16.0f), pal.Courtyard);
            MakeFloorSlab(zone, "东扩平台_西向接缝石阶", new Vector3(34.5f, 0.0f, 58.0f), new Vector3(1.4f, 1.6f, 15.6f), pal.Stone);
            MakeBox(zone, "东扩平台_台基边石", new Vector3(41.9f, -1.0f, 58.0f), new Vector3(15.6f, 0.8f, 16.4f), pal.Stone, 0f, false);

            AttachPierFace(zone, "South14", new Vector3(41.9f, -5.8f, 50.012f));
            MakeBox(zone, "东扩平台_承重石墩_南", new Vector3(41.9f, -11.8f, 51.2f), new Vector3(14.0f, 20.0f, 2.4f), pal.Layer1CliffSupport);
            MakeBox(zone, "东扩平台_承重石墩_北", new Vector3(41.9f, -11.8f, 64.8f), new Vector3(14.0f, 20.0f, 2.4f), pal.CavernStone);
            MakeBox(zone, "东扩平台_承重石墩_东", new Vector3(48.2f, -11.8f, 58.0f), new Vector3(2.4f, 20.0f, 15.6f), pal.CavernStone);
            MakeBox(zone, "东扩平台_承重石墩_西", new Vector3(35.3f, -11.8f, 58.0f), new Vector3(2.4f, 20.0f, 15.6f), pal.CavernStone, 0f, false);
            MakeBox(zone, "东扩平台_崖底封磐", new Vector3(41.9f, -19.8f, 58.0f), new Vector3(14.8f, 2.4f, 15.2f), pal.Cliff, 0f, false);
            PlacePrefabGroundedNoCol(PrefabRockCliff, zone, "东扩平台_托底山岩_SW", new Vector3(38.0f, -28.0f, 53.5f), 28f, new Vector3(1.85f, 1.15f, 1.85f));
            PlacePrefabGroundedNoCol(PrefabRockCliff, zone, "东扩平台_托底山岩_NE", new Vector3(45.5f, -28.0f, 61.5f), -140f, new Vector3(1.85f, 1.15f, 1.85f));
            PlacePrefabGroundedNoCol(PrefabRockA, zone, "东扩平台_托底乱岩_S", new Vector3(41.8f, -26.5f, 53.0f), 75f, new Vector3(1.9f, 1.1f, 1.7f));
            PlacePrefabGroundedNoCol(PrefabRockB, zone, "东扩平台_托底乱岩_NW", new Vector3(37.2f, -26.0f, 61.2f), -48f, new Vector3(1.9f, 1.1f, 1.7f));
            PlacePrefabGrounded(PrefabRetainingWall, zone, "东扩平台_挡土岩壁", new Vector3(48.8f, -5.0f, 57.5f), 90f, new Vector3(2.8f, 1.8f, 1.4f), true);

            if (rebuildFlankingRail)
            {
                BuildStoneBalustradeRun(zone, pal, "工坊东缘北段补栏", new Vector3(34.55f, 0.0f, 66.0f), new Vector3(34.55f, 0.0f, 72.3f));
                BuildStoneBalustradeRun(zone, pal, "工坊东缘南段补栏", new Vector3(34.55f, 0.0f, 36.8f), new Vector3(34.55f, 0.0f, 50.0f));
            }

            BuildStoneBalustradeRun(zone, pal, "东扩平台_南观景栏", new Vector3(34.6f, 0.0f, 50.35f), new Vector3(49.1f, 0.0f, 50.35f));
            BuildStoneBalustradeRun(zone, pal, "东扩平台_东观景栏", new Vector3(49.1f, 0.0f, 50.35f), new Vector3(49.1f, 0.0f, 65.65f));
            BuildStoneBalustradeRun(zone, pal, "东扩平台_西北角栏", new Vector3(34.6f, 0.0f, 65.65f), new Vector3(40.5f, 0.0f, 65.65f));
            PlacePrefabGrounded(PrefabPillarBase, zone, "东扩平台_东南角柱础", new Vector3(49.0f, 0.0f, 50.5f), 0f, Vector3.one, true);
            PlacePrefabGrounded(PrefabBronzeLamp, zone, "东扩平台_露天豆灯", new Vector3(38.0f, 0.0f, 53.5f), 0f, Vector3.one, true);
            PlacePrefabGrounded(PrefabPineA, zone, "东扩平台_崖松", new Vector3(47.8f, 0.0f, 52.0f), -20f, new Vector3(0.85f, 0.85f, 0.85f), true);
            PlacePrefabGroundedNoCol(PrefabPineB, zone, "东扩平台_西南崖松", new Vector3(35.8f, 0.0f, 51.6f), 42f, Vector3.one * 0.78f);
            PlacePrefabGroundedNoCol(PrefabStoneWell, zone, "东扩平台_工坊蓄水井", new Vector3(47.5f, 0.0f, 54.6f), 15f, Vector3.one * 0.92f);
            PlacePrefabGroundedNoCol(PrefabTimberLogStack, zone, "东扩平台_南侧圆木堆", new Vector3(37.4f, 0.0f, 51.4f), 6f, Vector3.one * 0.92f);
            PlacePrefabGroundedNoCol(PrefabTimberBeamStack, zone, "东扩平台_南侧方木垛", new Vector3(40.6f, 0.0f, 51.4f), -8f, Vector3.one * 0.92f);
            PlacePrefabGroundedNoCol(PrefabStaveBarrel, zone, "东扩平台_蓄水桶", new Vector3(46.2f, 0.0f, 51.6f), 25f, Vector3.one);
            PlacePrefabGroundedNoCol(PrefabClayUrn, zone, "东扩平台_西北陶瓮", new Vector3(39.0f, 0.0f, 64.5f), 18f, Vector3.one);
            PlacePrefabGroundedNoCol(PrefabAssemblyBox, zone, "东扩平台_装配零件箱", new Vector3(36.8f, 0.0f, 64.4f), -12f, Vector3.one);
            PlacePrefabGroundedNoCol(PrefabBronzeLamp, zone, "东扩平台_门口东豆灯", new Vector3(45.9f, 0.0f, 58.6f), 0f, Vector3.one);
            PlacePrefabGroundedNoCol(PrefabBronzeLamp, zone, "东扩平台_门口西豆灯", new Vector3(42.1f, 0.0f, 58.6f), 0f, Vector3.one);
            AddWarmLight(zone, "东扩庭院暖光", new Vector3(41.9f, 3.6f, 55.2f), new Color(1.0f, 0.78f, 0.48f), 16f, 2.2f);
            MakeBox(zone, "东扩平台_正中石径铺装", new Vector3(44.0f, 0.015f, 55.0f), new Vector3(2.8f, 0.03f, 8.6f), pal.Layer1DaisStone, 0f, false);

            MakeBox(zone, "秘室踏阶基座", new Vector3(44.0f, 0.06f, 62.5f), new Vector3(7.4f, 0.12f, 6.4f), pal.Stone);
            MakeBox(zone, "秘室南墙_西段", new Vector3(41.6f, 2.1f, 59.5f), new Vector3(2.2f, 4.2f, 0.45f), pal.WorkshopWall);
            MakeBox(zone, "秘室南墙_东段", new Vector3(46.4f, 2.1f, 59.5f), new Vector3(2.2f, 4.2f, 0.45f), pal.WorkshopWall);
            MakeBox(zone, "秘室南墙_门楣上墙", new Vector3(44.0f, 3.65f, 59.5f), new Vector3(2.6f, 1.1f, 0.45f), pal.WorkshopWall);
            MakeBox(zone, "秘室青铜门框_顶", new Vector3(44.0f, 3.08f, 59.48f), new Vector3(2.8f, 0.22f, 0.55f), pal.Bronze);
            MakeBox(zone, "秘室青铜门柱_西", new Vector3(42.72f, 1.56f, 59.48f), new Vector3(0.20f, 2.95f, 0.52f), pal.Bronze, 0f, false);
            MakeBox(zone, "秘室青铜门柱_东", new Vector3(45.28f, 1.56f, 59.48f), new Vector3(0.20f, 2.95f, 0.52f), pal.Bronze, 0f, false);
            MakeBox(zone, "秘室南檐挑梁_中", new Vector3(44.0f, 3.88f, 59.05f), new Vector3(7.5f, 0.24f, 0.42f), pal.Timber, 0f, false);
            PlacePrefabGroundedNoCol(PrefabPillarBase, zone, "秘室门柱础_西", new Vector3(42.3f, 0.0f, 58.95f), 0f, Vector3.one * 0.72f);
            PlacePrefabGroundedNoCol(PrefabPillarBase, zone, "秘室门柱础_东", new Vector3(45.7f, 0.0f, 58.95f), 0f, Vector3.one * 0.72f);

            MakeBox(zone, "秘室北墙_下", new Vector3(44.0f, 1.25f, 65.5f), new Vector3(7.2f, 2.5f, 0.45f), pal.WorkshopWall);
            MakeBox(zone, "秘室北墙_左窗肩", new Vector3(41.6f, 2.95f, 65.5f), new Vector3(2.4f, 0.9f, 0.45f), pal.Lime);
            MakeBox(zone, "秘室北墙_右窗肩", new Vector3(46.4f, 2.95f, 65.5f), new Vector3(2.4f, 0.9f, 0.45f), pal.Lime);
            MakeBox(zone, "秘室北墙_上", new Vector3(44.0f, 3.8f, 65.5f), new Vector3(7.2f, 0.8f, 0.45f), pal.WorkshopWall);
            // Clerestory timber window sill & lattice mullions + closed gable wood infill
            MakeBox(zone, "秘室北窗_木棂框底", new Vector3(44.0f, 2.53f, 65.5f), new Vector3(2.5f, 0.10f, 0.50f), pal.Timber, 0f, false);
            MakeBox(zone, "秘室北窗_木棂框顶", new Vector3(44.0f, 3.37f, 65.5f), new Vector3(2.5f, 0.10f, 0.50f), pal.Timber, 0f, false);
            for (int mi = -2; mi <= 2; mi++)
                MakeBox(zone, $"秘室北窗_竖棂_{mi + 2}", new Vector3(44.0f + mi * 0.46f, 2.95f, 65.5f), new Vector3(0.07f, 0.82f, 0.12f), pal.Timber, 0f, false);
            foreach (float gz in new[] { 59.5f, 65.5f })
            {
                MakeBox(zone, $"秘室山花封板下_{(gz < 62f ? "南" : "北")}", new Vector3(44.0f, 4.35f, gz), new Vector3(5.6f, 0.72f, 0.30f), pal.Timber, 0f, false);
                MakeBox(zone, $"秘室山花封板上_{(gz < 62f ? "南" : "北")}", new Vector3(44.0f, 4.92f, gz), new Vector3(3.1f, 0.60f, 0.30f), pal.Timber, 0f, false);
            }
            foreach (float tz in new[] { 60.8f, 64.0f })
            {
                MakeBox(zone, $"秘室抬梁横枋_{tz:0}", new Vector3(44.0f, 4.02f, tz), new Vector3(6.8f, 0.22f, 0.24f), pal.Timber, 0f, false);
                MakeBox(zone, $"秘室蜀柱_{tz:0}", new Vector3(44.0f, 4.65f, tz), new Vector3(0.20f, 1.10f, 0.20f), pal.Timber, 0f, false);
            }

            MakeBox(zone, "秘室西墙_下", new Vector3(40.5f, 1.35f, 62.5f), new Vector3(0.45f, 2.7f, 6.2f), pal.WorkshopWall);
            MakeBox(zone, "秘室西墙_上", new Vector3(40.5f, 3.85f, 62.5f), new Vector3(0.45f, 0.7f, 6.2f), pal.Lime);
            MakeBox(zone, "秘室东墙_下", new Vector3(47.5f, 1.35f, 62.5f), new Vector3(0.45f, 2.7f, 6.2f), pal.WorkshopWall);
            MakeBox(zone, "秘室东墙_上", new Vector3(47.5f, 3.85f, 62.5f), new Vector3(0.45f, 0.7f, 6.2f), pal.Lime);
            MakeBox(zone, "秘室西檐_木桁", new Vector3(40.52f, 3.35f, 62.5f), new Vector3(0.24f, 0.22f, 6.2f), pal.Timber, 0f, false);
            MakeBox(zone, "秘室东檐_木桁", new Vector3(47.48f, 3.35f, 62.5f), new Vector3(0.24f, 0.22f, 6.2f), pal.Timber, 0f, false);

            float[] rx = { 40.65f, 47.35f };
            float[] rz = { 59.65f, 62.5f, 65.35f };
            int pi = 0;
            foreach (var x in rx)
                foreach (var z in rz)
                    MakeBox(zone, $"秘室木柱_{pi++}", new Vector3(x, 2.1f, z), new Vector3(0.28f, 4.2f, 0.28f), pal.Timber);

            MakeBox(zone, "秘室坡顶_西坡", new Vector3(42.4f, 4.7f, 62.5f), new Vector3(4.3f, 0.3f, 7.2f), pal.DarkSlate)
                .transform.rotation = Quaternion.Euler(0f, 0f, 22f);
            MakeBox(zone, "秘室坡顶_东坡", new Vector3(45.6f, 4.7f, 62.5f), new Vector3(4.3f, 0.3f, 7.2f), pal.DarkSlate)
                .transform.rotation = Quaternion.Euler(0f, 0f, -22f);
            MakeBox(zone, "秘室屋脊梁", new Vector3(44.0f, 5.48f, 62.5f), new Vector3(0.45f, 0.35f, 7.4f), pal.Timber);

            // 1. Formal Mohist Dual-Tenon Calibrating Table (校矩双榫机关台.prefab) grounded on room floor Y = 0.12m
            //    Bottom X-groove faces -Z (south doorway), right Y-groove faces +X, bottom-right knob at (+0.38, 0.88, -0.38).
            var puzzlePos = new Vector3(44.0f, 0.12f, 62.2f);
            GouguTenonPuzzleInteractable gouguPuzzle = null;
            var gouguPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabGouguTable);
            if (gouguPrefab != null)
            {
                var tableGo = PrefabUtility.InstantiatePrefab(gouguPrefab, zone) as GameObject;
                if (tableGo != null)
                {
                    tableGo.name = "校矩双榫机关台";
                    tableGo.transform.position = puzzlePos;
                    tableGo.transform.rotation = Quaternion.identity;
                    tableGo.transform.localScale = Vector3.one;

                    if (!tableGo.TryGetComponent(out gouguPuzzle) || !gouguPuzzle)
                        gouguPuzzle = tableGo.AddComponent<GouguTenonPuzzleInteractable>();
                    Transform gouTf = tableGo.transform.Find("校矩双榫台_勾滑榫");
                    Transform guTf = tableGo.transform.Find("校矩双榫台_股滑榫");
                    Transform knobTf = tableGo.transform.Find("校矩双榫台_校矩旋钮");

                    gouguPuzzle.rpg = ctx?.Player;
                    if (gouTf) gouguPuzzle.gouTenon = gouTf;
                    if (guTf) gouguPuzzle.guTenon = guTf;
                    if (knobTf) gouguPuzzle.centerKnob = knobTf;
                    if (gouTf && gouTf.Find("GouHandle")) gouguPuzzle.gouHandle = gouTf.Find("GouHandle");
                    if (guTf && guTf.Find("GuHandle")) gouguPuzzle.guHandle = guTf.Find("GuHandle");
                    if (knobTf && knobTf.Find("KnobHandle")) gouguPuzzle.knobHandle = knobTf.Find("KnobHandle");

                    gouguPuzzle.maxTick = 5;
                    gouguPuzzle.gouRestLocalX = 0.2865f;
                    gouguPuzzle.gouTargetLocalX = -0.3019f;
                    gouguPuzzle.guRestLocalZ = -0.2772f;
                    gouguPuzzle.guTargetLocalZ = 0.4053f;
                    gouguPuzzle.grabRadius = 0.12f;
                    gouguPuzzle.tickSnapTolerance = 0.38f;
                    gouguPuzzle.tenonSnapCapture = 0.055f;
                    gouguPuzzle.alwaysSnapNearestOnRelease = true;
                    gouguPuzzle.nearSlotDamping = 0.48f;
                    gouguPuzzle.dragPullStrength = 0.18f;
                    gouguPuzzle.knobTolerance = 10f;
                    gouguPuzzle.knobSnapCaptureDegrees = 22f;
                    gouguPuzzle.enableRayTurn = true;
                    gouguPuzzle.rayTurnMaxDistance = 2.2f;
                    gouguPuzzle.requireManualEnable = false;
                    gouguPuzzle.managedByCoordinator = false;
                    gouguPuzzle.solvedFlowNode = assets?.FlowGouguSolved;
                    gouguPuzzle.audioProfile = assets?.WoodAudio;

                    // Subtle collar indicator ring right beneath 校矩旋钮 for instant visual feedback when (3,4)/(4,3) locks
                    if (knobTf)
                    {
                        var ringGo = MakeLocalCylinder(tableGo.transform, "校矩解锁指示环",
                            knobTf.localPosition + new Vector3(0f, -0.008f, 0f), 0.095f, 0.012f, pal.Bronze, false);
                        gouguPuzzle.statusRenderer = ringGo.GetComponent<MeshRenderer>();
                        gouguPuzzle.lockedIndicatorMat = pal.Bronze;
                        gouguPuzzle.alignedIndicatorMat = pal.IceBlueScale;
                    }

                    EditorUtility.SetDirty(gouguPuzzle);
                    sb.AppendLine($"Installed & wired 校矩双榫机关台.prefab @ {puzzlePos} (gou=[0.2865..-0.3019], gu=[-0.2772..0.4053], flow={assets?.FlowGouguSolved?.name ?? "null"}).");
                }
            }
            else
            {
                sb.AppendLine("WARN: 校矩双榫机关台.prefab missing; skipping formal puzzle table.");
            }

            // 2. Framed Wall Gougu 3-4-5 Painting mounted flush on north inner wall facing south (-Z)
            var paintingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabGouguWallPainting);
            if (paintingPrefab != null)
            {
                var paintingGo = PrefabUtility.InstantiatePrefab(paintingPrefab, zone) as GameObject;
                if (paintingGo != null)
                {
                    paintingGo.name = "墙面勾股图挂画";
                    paintingGo.transform.position = new Vector3(44.0f, 1.75f, 65.24f);
                    paintingGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // CANVAS_NORMAL +Z -> -Z toward player
                    paintingGo.transform.localScale = Vector3.one;
                    sb.AppendLine("Mounted 墙面勾股图挂画.prefab on Mohist Room north wall @ (44.0, 1.75, 65.24) facing -Z.");
                }
            }

            // 3. Hinged Copper-Leaf Chest (同心规仪_铜叶匣 + 同心规仪_匣盖) + Second Copper Leaf (勾股矩印)
            var leafPos = new Vector3(44.0f, 0.0f, 64.2f);
            MakeBox(zone, "新铜叶_阶座", leafPos + new Vector3(0f, 0.25f, 0f), new Vector3(1.3f, 0.5f, 1.3f), pal.Stone);
            MakeBox(zone, "新铜叶_方矩台", leafPos + new Vector3(0f, 0.75f, 0f), new Vector3(0.75f, 0.5f, 0.75f), pal.Bronze);

            var chestHolder = new GameObject("勾股铜叶匣_台位");
            chestHolder.transform.SetParent(zone, false);
            chestHolder.transform.position = leafPos + new Vector3(0f, 1.00f, 0f);
            chestHolder.transform.rotation = Quaternion.identity;

            var boxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabCopperLeafBox);
            var lidPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabCopperLeafLid);
            if (boxPrefab != null)
            {
                var boxGo = PrefabUtility.InstantiatePrefab(boxPrefab, chestHolder.transform) as GameObject;
                if (boxGo)
                {
                    boxGo.name = "铜叶匣_勾股_Box";
                    boxGo.transform.localPosition = Vector3.zero;
                    boxGo.transform.localRotation = Quaternion.identity;
                    boxGo.transform.localScale = Vector3.one;
                }
            }

            Transform lidHingePivot = null;
            if (lidPrefab != null)
            {
                var lidGo = PrefabUtility.InstantiatePrefab(lidPrefab, chestHolder.transform) as GameObject;
                if (lidGo)
                {
                    lidGo.name = "匣盖_勾股_Lid";
                    lidGo.transform.localPosition = new Vector3(0f, 0.11f, 0f);
                    lidGo.transform.localRotation = Quaternion.identity;
                    lidGo.transform.localScale = Vector3.one;

                    // Rear-edge (+Z) hinge pivot matching Ch01 ThreeJin so opening rotates +102 deg backward cleanly without clipping
                    var hingeGo = new GameObject("匣盖_勾股_HingePivot");
                    lidHingePivot = hingeGo.transform;
                    lidHingePivot.SetParent(chestHolder.transform, false);
                    lidHingePivot.localPosition = new Vector3(0f, 0.094f, 0.095f);
                    lidHingePivot.localRotation = Quaternion.identity;
                    lidHingePivot.localScale = Vector3.one;
                    lidGo.transform.SetParent(lidHingePivot, worldPositionStays: true);
                }
            }

            if (gouguPuzzle != null && lidHingePivot != null)
            {
                gouguPuzzle.rewardLid = lidHingePivot;
                gouguPuzzle.lidHingeLocalOffset = Vector3.zero;
                gouguPuzzle.lidOpenLiftLocalOffset = Vector3.zero;
                gouguPuzzle.lidOpenEuler = new Vector3(102f, 0f, 0f);
                EditorUtility.SetDirty(gouguPuzzle);
            }

            var prizeRestGo = new GameObject("CopperLeaf_Gougu_PrizeRest");
            prizeRestGo.transform.SetParent(chestHolder.transform, false);
            prizeRestGo.transform.localPosition = new Vector3(0f, 0.075f, 0f);
            prizeRestGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            CopperLeafPickupInteractable gouguLeafPickup = null;
            var leafPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabCopperLeaf);
            if (leafPrefab != null)
            {
                var leafGo = PrefabUtility.InstantiatePrefab(leafPrefab, chestHolder.transform) as GameObject;
                if (leafGo != null)
                {
                    leafGo.name = "勾股矩印_CopperLeaf";
                    leafGo.transform.localPosition = prizeRestGo.transform.localPosition;
                    leafGo.transform.localRotation = prizeRestGo.transform.localRotation;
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

                    gouguLeafPickup = chestHolder.AddComponent<CopperLeafPickupInteractable>();
                    gouguLeafPickup.rpg = ctx?.Player;
                    gouguLeafPickup.leaf = leafGo;
                    gouguLeafPickup.prizeRest = prizeRestGo.transform;
                    gouguLeafPickup.leafId = "leaf.gougu";
                    gouguLeafPickup.unlockTriggerSource = gouguPuzzle;
                    gouguLeafPickup.unlockTriggerVerb = WorldTriggerVerbs.Solved;
                    gouguLeafPickup.requireManualEnable = false;
                    gouguLeafPickup.managedByCoordinator = false;
                    gouguLeafPickup.autoCommitInventoryAndSeat = true;
                    gouguLeafPickup.collectedFlowNode = assets?.FlowGouguLeafCollected;
                    gouguLeafPickup.seatedFlowNode = assets?.FlowGouguLeafSeated;
                    gouguLeafPickup.audioProfile = assets?.WoodAudio;

                    if (assets != null && assets.FlowGouguSolved)
                    {
                        gouguLeafPickup.unlockCondition ??= new FlowCondition();
                        gouguLeafPickup.unlockCondition.requiredFlows = new[] { assets.FlowGouguSolved };
                        var so = new SerializedObject(gouguLeafPickup);
                        so.Update();
                        var reqProp = so.FindProperty("unlockCondition").FindPropertyRelative("requiredFlows");
                        reqProp.ClearArray();
                        reqProp.InsertArrayElementAtIndex(0);
                        reqProp.GetArrayElementAtIndex(0).objectReferenceValue = assets.FlowGouguSolved;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }

                    BindCopperLeafToPlayer(ctx?.Player, gouguLeafPickup, "勾股");
                    EditorUtility.SetDirty(gouguLeafPickup);
                    sb.AppendLine($"Wired Hinged Copper-Leaf Chest + 勾股矩印 (leafId=leaf.gougu, slot={(gouguLeafPickup.slot ? gouguLeafPickup.slot.name : "null")}).");
                }
            }

            if (ctx != null)
            {
                ctx.GouguPuzzle = gouguPuzzle;
                ctx.GouguLeaf = gouguLeafPickup;
                ctx.StakePickupArea = CreateNarrationAreaTrigger(zone, "旁白触发区_中层定律铜橛", new Vector3(18.5f, 1.5f, 45.2f), new Vector3(5.0f, 4.0f, 5.0f));
                ctx.EastPlatformArea = CreateNarrationAreaTrigger(zone, "旁白触发区_中层东扩平台", new Vector3(41.9f, 1.5f, 58.0f), new Vector3(14.6f, 4.0f, 15.4f));
                ctx.MohistRoomArea = CreateNarrationAreaTrigger(zone, "旁白触发区_中层校矩秘室", new Vector3(44.0f, 1.8f, 62.5f), new Vector3(6.6f, 4.0f, 5.8f));
            }

            PlacePrefabGrounded(PrefabBronzeLamp, zone, "秘室豆灯_西", new Vector3(41.5f, 0.12f, 60.6f), 0f, Vector3.one, true);
            PlacePrefabGrounded(PrefabBronzeLamp, zone, "秘室豆灯_东", new Vector3(46.5f, 0.12f, 60.6f), 0f, Vector3.one, true);
            PlacePrefabGroundedNoCol(PrefabScrollLongTable, zone, "秘室西侧_卷轴长条案", new Vector3(41.45f, 0.12f, 62.7f), 90f, Vector3.one * 0.88f);
            PlacePrefabGroundedNoCol(PrefabRuleRack, zone, "秘室西北_刻度直尺架", new Vector3(41.55f, 0.12f, 64.55f), 45f, Vector3.one * 0.90f);
            PlacePrefabGroundedNoCol(PrefabPartsCabinet, zone, "秘室东侧_零件立柜", new Vector3(46.72f, 0.12f, 62.6f), -90f, Vector3.one * 0.88f);
            PlacePrefabGroundedNoCol(PrefabEastGaugeChest, zone, "秘室东南_东壁量具箱", new Vector3(46.72f, 0.12f, 60.9f), -90f, Vector3.one * 0.88f);
            PlacePrefabGroundedNoCol(PrefabCarvedScreen, zone, "秘室东北_雕框折屏风", new Vector3(46.25f, 0.12f, 64.65f), -135f, Vector3.one * 0.78f);
            PlacePropWallMounted(PrefabWestWallSquares, zone, "秘室西墙_矩尺群", new Vector3(40.82f, 1.55f, 61.15f), 90f, Vector3.one * 0.82f);
            PlacePropWallMounted(PrefabEastWallRulers, zone, "秘室东墙_五直尺", new Vector3(47.18f, 1.65f, 61.15f), -90f, Vector3.one * 0.82f);
            PlacePropWallMounted(PrefabPlumbSquare, zone, "秘室北壁西_悬垂曲尺板", new Vector3(41.85f, 1.65f, 65.16f), 180f, Vector3.one * 0.85f);
            AddWarmLight(zone, "校矩秘室主灯", new Vector3(44.0f, 3.2f, 62.5f), new Color(1.0f, 0.80f, 0.52f), 9.5f, 2.8f);
            AddWarmLight(zone, "新铜叶重点光", new Vector3(44.0f, 2.0f, 63.8f), new Color(1.0f, 0.85f, 0.55f), 4.8f, 2.4f);

            sb.AppendLine("Built Zone 2: 15x16m Open East Platform + Seated Mohist Room @ (44,0.12,62.5) w/ 校矩双榫机关台, 墙面勾股图挂画 & Hinged 勾股矩印 Chest.");
        }

        static BoxCollider CreateNarrationAreaTrigger(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.layer = 2; // Ignore Raycast so VR pointer & ground walkability probes never hit trigger box
            var col = go.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = Vector3.zero;
            col.size = size;
            return col;
        }

        static void BindCopperLeafToPlayer(LinearRpgController player, CopperLeafPickupInteractable leafPickup, string preferredSlotKeyword)
        {
            if (!player || !leafPickup) return;
            leafPickup.rpg = player;
            leafPickup.inventory = player.GetComponentInChildren<RpgItemInventory>(true);
            SnapZone leafSlot = null;
            if (player.wristMenu && player.wristMenu.wornDevice)
            {
                SnapZone[] zones = player.wristMenu.wornDevice.GetComponentsInChildren<SnapZone>(true);
                for (int i = 0; i < zones.Length; i++)
                {
                    if (!zones[i]) continue;
                    if (!leafSlot) leafSlot = zones[i];
                    if (!string.IsNullOrEmpty(preferredSlotKeyword) && zones[i].name.Contains(preferredSlotKeyword))
                    {
                        leafSlot = zones[i];
                        break;
                    }
                }
            }
            if (!leafSlot && player.wristMenu && player.wristMenu.wornDevice)
            {
                Transform slotAnchor = player.wristMenu.wornDevice.transform.Find("勾股矩印_导槽");
                if (!slotAnchor)
                {
                    var slotGo = new GameObject("勾股矩印_导槽");
                    slotAnchor = slotGo.transform;
                    slotAnchor.SetParent(player.wristMenu.wornDevice.transform, false);
                    slotAnchor.localPosition = new Vector3(0f, 0.015f, 0f);
                    slotAnchor.localRotation = Quaternion.identity;
                }
                if (!slotAnchor.TryGetComponent(out leafSlot) || !leafSlot)
                    leafSlot = slotAnchor.gameObject.AddComponent<SnapZone>();
                var snapSo = new SerializedObject(leafSlot);
                snapSo.FindProperty("_requireNameMatch").boolValue = false;
                snapSo.FindProperty("_followZoneDuringSnap").boolValue = true;
                snapSo.FindProperty("_snapDuration").floatValue = 0.22f;
                snapSo.ApplyModifiedPropertiesWithoutUndo();
            }
            leafPickup.slot = leafSlot;
            Transform entry = leafSlot ? leafSlot.transform.Find("导向头对位 · 70毫米行程") : null;
            leafPickup.slotEntry = entry ? entry : (leafSlot ? leafSlot.transform : null);
        }

        // Apply to the V3 copy after construction, before collision checks and capture.
        static void FinishWorkshopAndValley(Scene scene, bool openRepairRoom = false)
        {
            var nodes = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
            var room = nodes.Single(t => t.name == "F3 · 修械房");
            void Place(string group, string name, Vector3 offset, Vector3 scale)
            {
                var item = nodes.Single(t => t.name == name && t.parent && t.parent.name == group && t.parent.parent == room.parent);
                item.SetPositionAndRotation(room.TransformPoint(offset), room.rotation * Quaternion.Euler(0f, 180f, 0f));
                item.localScale = scale;
            }
            Place("工坊器物 · 炉与工案", "PartsCabinet", new Vector3(-.3f, .21f, 1.04f), new Vector3(1.28f, 1.14f, 1.22f));
            Place("锻造与修械工位 · 器具", "EastGaugeCase", new Vector3(-.3f, 1.13283f, 1.04f), Vector3.one);
            Place("工坊器物 · 炉与工案", "WestAngleSamples", new Vector3(1.275f, .21f, 1.045f), new Vector3(1.18f, 1.42f, 1.48f));
            if (openRepairRoom)
            {
                // The cabinet hall has a two-metre opening between front lattice panels.
                var left = room.GetComponents<BoxCollider>().Single(c => !c.isTrigger && c.center == new Vector3(0, 1.55f, 0)
                    && c.size == new Vector3(8.35f, 3.1f, 4.35f));
                var right = room.gameObject.AddComponent<BoxCollider>();
                left.size = right.size = new Vector3(2.81f, 2.88f, .5f);
                left.center = new Vector3(-2.405f, 1.64f, -1.75f);
                right.center = new Vector3(2.405f, 1.64f, -1.75f);
            }

            T LoadFinish<T>(string file) where T : UnityEngine.Object
            {
                var asset = AssetDatabase.LoadAssetAtPath<T>($"{MatFolder}/{file}");
                if (!asset) throw new InvalidOperationException($"Missing V3 finish: {file}");
                return asset;
            }
            var stone = LoadFinish<Material>("V3_ValleyDressedStone.mat");
            var bond = LoadFinish<Mesh>("V3_ValleyBrokenBond.asset");
            var inlay = LoadFinish<Material>("V3_ArenaPatinaInlay.mat");
            var wall = LoadFinish<Material>("V3_ValleyCaveWall.mat");
            var ice = LoadFinish<Material>("V3_IceBlueScale.mat");
            var root = nodes.Single(t => !t.parent && t.name == WhiteboxRootName);
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string name = renderer.name;
                if (name.StartsWith("漏斗中轴导引石框_", StringComparison.Ordinal))
                    renderer.enabled = false;
                else if (name.StartsWith("漏斗中轴导引石纹_", StringComparison.Ordinal))
                {
                    renderer.GetComponent<MeshFilter>().sharedMesh = bond;
                    renderer.sharedMaterial = stone;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
                else if (name.StartsWith("考场坪_", StringComparison.Ordinal) && renderer.sharedMaterial == ice)
                {
                    renderer.sharedMaterial = inlay;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
                else if ((name.StartsWith("北封印洞_", StringComparison.Ordinal) || name.StartsWith("南勘律洞_", StringComparison.Ordinal))
                    && name.EndsWith("岩壁", StringComparison.Ordinal))
                    renderer.sharedMaterial = wall;
            }
        }

        // ==================================================================
        // Hero Visual Upgrades (Non-destructive on cloned V3 whitebox scene)
        // 1. Layer 1 Entrance 墨规画符石案 -> 墨规画符石案.prefab (preserving Chapter02BridgeEquipment)
        // 2. Layer 2 B · 谷底吊篮 -> 谷底乘员吊篮.prefab (preserving basketB colliders & passengerB trigger)
        // ==================================================================
        static void UpgradeHeroSceneVisuals(Scene scene, Palette pal, StringBuilder sb)
        {
            // 1. Layer 1 Entrance 墨规画符石案
            var bridge = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Chapter02BridgeEquipment>(true))
                .FirstOrDefault(b => b != null);
            var deskPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabGlyphStoneDesk);
            if (bridge && bridge.panel && bridge.panel.transform.parent && bridge.panel.transform.parent.parent && deskPrefab)
            {
                Transform desk = bridge.panel.transform.parent.parent;
                var existing = desk.Find("墨规画符石案_高模视觉");
                if (existing) UnityEngine.Object.DestroyImmediate(existing.gameObject);

                var oldRenderer = desk.GetComponent<MeshRenderer>();
                if (oldRenderer) oldRenderer.enabled = false;

                var inst = PrefabUtility.InstantiatePrefab(deskPrefab, desk) as GameObject;
                if (inst != null)
                {
                    inst.name = "墨规画符石案_高模视觉";
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.identity;
                    inst.transform.localScale = Vector3.one;
                    foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                        UnityEngine.Object.DestroyImmediate(col);
                }

                Ch02BronzeMount.Verify(scene);
                sb.AppendLine($"Upgraded Layer 1 hero desk '{desk.name}' with 墨规画符石案.prefab (Ch02BronzeMount.Verify PASS).");
            }
            else
            {
                sb.AppendLine("WARN: Could not upgrade 墨规画符石案 (bridge equipment or prefab missing).");
            }

            // 2. Layer 2 B · 谷底吊篮 (under Chapter02BasketMotion.basketB)
            var motion = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Chapter02BasketMotion>(true))
                .FirstOrDefault(m => m != null);
            var basketPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabBasketBHero);
            if (motion && motion.basketB && basketPrefab)
            {
                Transform basketB = motion.basketB;
                var existing = basketB.Find("谷底乘员吊篮_高模视觉");
                if (existing) UnityEngine.Object.DestroyImmediate(existing.gameObject);
                var existingSlings = basketB.Find("谷底乘员吊篮_四角吊索");
                if (existingSlings) UnityEngine.Object.DestroyImmediate(existingSlings.gameObject);

                var oldRenderer = basketB.GetComponent<MeshRenderer>();
                if (oldRenderer) oldRenderer.enabled = false;

                var inst = PrefabUtility.InstantiatePrefab(basketPrefab, basketB) as GameObject;
                if (inst != null)
                {
                    inst.name = "谷底乘员吊篮_高模视觉";
                    // basketB center is local (1.6, 0, 0) with open boarding doorway facing -X (west toward B 岸接驳栈道).
                    // 谷底乘员吊篮.prefab has open doorway on +Z and deck top at Y=0.240m -> rot -90Y aligns +Z to -X;
                    // localY=-0.17f @ scaleY=1.05f places deck top at +0.082m (cleanly above -79.94m valley floor & flush at 0m).
                    inst.transform.localPosition = new Vector3(1.60f, -0.17f, 0.0f);
                    inst.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                    inst.transform.localScale = new Vector3(1.36f, 1.05f, 1.36f);
                    foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                        UnityEngine.Object.DestroyImmediate(col);
                    foreach (var rb in inst.GetComponentsInChildren<Rigidbody>(true))
                        UnityEngine.Object.DestroyImmediate(rb);

                    // Connect the 4 corner bronze hoisting rings cleanly up to B 篮顶吊耳 (local 1.6, 2.335, 0)
                    var slingsGo = new GameObject("谷底乘员吊篮_四角吊索");
                    slingsGo.transform.SetParent(basketB, false);
                    Vector3 apex = new Vector3(1.60f, 2.30f, 0.0f);
                    Vector3[] ringAnchors =
                    {
                        new Vector3(1.60f - 1.08f, 1.14f, -1.12f),
                        new Vector3(1.60f - 1.08f, 1.14f,  1.12f),
                        new Vector3(1.60f + 1.08f, 1.14f, -1.12f),
                        new Vector3(1.60f + 1.08f, 1.14f,  1.12f),
                    };
                    for (int i = 0; i < ringAnchors.Length; i++)
                    {
                        Vector3 a = ringAnchors[i];
                        Vector3 diff = apex - a;
                        var rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        rod.name = $"吊索_{i}";
                        rod.transform.SetParent(slingsGo.transform, false);
                        rod.transform.localPosition = (a + apex) * 0.5f;
                        rod.transform.localRotation = Quaternion.FromToRotation(Vector3.up, diff.normalized);
                        rod.transform.localScale = new Vector3(0.055f, diff.magnitude * 0.5f, 0.055f);
                        var mr = rod.GetComponent<MeshRenderer>();
                        if (mr) mr.sharedMaterial = pal.DarkSlate;
                        var c = rod.GetComponent<Collider>();
                        if (c) UnityEngine.Object.DestroyImmediate(c);
                    }
                }

                sb.AppendLine($"Upgraded Layer 2 hero Basket B '{basketB.name}' with 谷底乘员吊篮.prefab (open +Z -> -X boarding bridge, deck flush Y=0, passengerB preserved).");
            }
            else
            {
                sb.AppendLine("WARN: Could not upgrade B · 谷底吊篮 (Chapter02BasketMotion.basketB or prefab missing).");
            }

            // 3. Layer 1 Cliff Gatehouse 崖门 · 石闩与玉楣 -> 崖门石闩玉楣.prefab (preserving original 3 BoxColliders)
            var gatePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabCliffGateHero);
            Transform gateTf = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t && t.name == "崖门 · 石闩与玉楣");
            if (gateTf && gatePrefab)
            {
                var existing = gateTf.Find("崖门石闩玉楣_高模视觉");
                if (existing) UnityEngine.Object.DestroyImmediate(existing.gameObject);

                foreach (var mr in gateTf.GetComponents<MeshRenderer>())
                    mr.enabled = false;

                var inst = PrefabUtility.InstantiatePrefab(gatePrefab, gateTf) as GameObject;
                if (inst != null)
                {
                    inst.name = "崖门石闩玉楣_高模视觉";
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.identity;
                    inst.transform.localScale = Vector3.one;
                    foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                        UnityEngine.Object.DestroyImmediate(col);
                }

                sb.AppendLine($"Upgraded Layer 1 hero gatehouse '{gateTf.name}' with 崖门石闩玉楣.prefab (3 BoxColliders preserved, doorway bolt cleared).");
            }
            else
            {
                sb.AppendLine($"WARN: Could not upgrade 崖门 · 石闩与玉楣 (gateTf={gateTf != null}, prefab={gatePrefab != null}).");
            }

            // 4. Layer 2 Balance Control Levers (A 分控杆 / B 分控杆) -> 4-submesh readable URP mesh + baked mat
            var leverMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshBronzeLeverReadable);
            var leverMat = AssetDatabase.LoadAssetAtPath<Material>(MatBronzeLever);
            if (leverMesh && leverMat)
            {
                int upgradedLevers = 0;
                foreach (string leverName in new[] { "A 分控杆", "B 分控杆" })
                {
                    Transform leverTf = scene.GetRootGameObjects()
                        .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                        .FirstOrDefault(t => t && t.name == leverName);
                    if (!leverTf) continue;
                    var mf = leverTf.GetComponent<MeshFilter>();
                    var mr = leverTf.GetComponent<MeshRenderer>();
                    if (mf && mr)
                    {
                        mf.sharedMesh = leverMesh;
                        mr.sharedMaterials = new[] { leverMat, leverMat, leverMat, leverMat };
                        upgradedLevers++;
                    }
                }
                sb.AppendLine($"Upgraded Layer 2 balance control levers count={upgradedLevers} with 青铜棘轮分控杆_可动网格.asset (4 submeshes).");
            }
            else
            {
                sb.AppendLine($"WARN: Bronze lever assets missing (mesh={leverMesh != null}, mat={leverMat != null}).");
            }
        }

        // ==================================================================
        // Chapter 2 V2 44-Line Narration Wiring (strictly up to BDN04)
        // ==================================================================
        static void WireChapter02V2Narration(Scene scene, SceneExplorationContext ctx, StringBuilder sb)
        {
            var narration = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Chapter02Narration>(true))
                .FirstOrDefault(n => n != null);
            if (!narration)
            {
                sb.AppendLine("WARN: No Chapter02Narration component found in cloned scene.");
                return;
            }

            var stakeSupply = ctx?.Player ? ctx.Player.GetComponent<ChapterStakeSupply>() : null;
            NarrationLine[] lines = Chapter02V2NarrationInstaller.ApplyToNarration(
                narration,
                exploreArea: ctx?.Layer1ExploreArea,
                daisArea: ctx?.Layer1DaisArea,
                overlookArea: ctx?.Layer1OverlookArea,
                pinningStone: ctx?.Layer1PinningStone,
                supplyChest: ctx?.Layer1SupplyChest,
                stake: stakeSupply,
                stakeArea: ctx?.StakePickupArea,
                eastDeckArea: ctx?.EastPlatformArea,
                roomArea: ctx?.MohistRoomArea,
                puzzle: ctx?.GouguPuzzle,
                leaf: ctx?.GouguLeaf,
                validateAudioFiles: true);

            sb.AppendLine($"Wired Chapter02V2 Narration ({lines.Length} lines, last={lines[lines.Length - 1].lineId}, validateAudioFiles=true) + all V3 zone/puzzle/leaf bindings.");
        }

        // ==================================================================
        // Bottom Rock Obstruction Cleanup (-80m): Remove/Trim deep-hanging cliffs blocking funnel
        // ==================================================================
        static void ClearBottomRockObstructions(Scene scene, Transform root, Palette pal, StringBuilder sb)
        {
            foreach (var r in scene.GetRootGameObjects())
            {
                if (r.name == WhiteboxRootName) continue;
                foreach (Transform tr in r.GetComponentsInChildren<Transform>(true))
                {
                    if (!tr.gameObject.activeSelf) continue;
                    if (tr.name.Contains("西崖肩"))
                    {
                        tr.gameObject.SetActive(false);
                        sb.AppendLine($"Removed lower stone obstruction at -80m: deactivated '{r.name}/{tr.name}'");
                    }
                }
            }

            // Preserve upper rock shoulder under 0m workshop bridge (Y = -36 .. -0.1) so -80m valley stays completely open
            var upperSupport = CreateZoneRoot(root, "工坊西桥肩_上层承托段 (仅Y>-36)");
            PlacePrefabGrounded(PrefabRockCliff, upperSupport, "上层悬崖承托岩体", new Vector3(16.14f, -36.0f, 31.48f), 12f, new Vector3(1.1f, 0.9f, 0.75f), true);
            MakeBox(upperSupport, "桥肩上层岩基", new Vector3(16.14f, -18.0f, 31.48f), new Vector3(14.0f, 35.6f, 10.5f), pal.Cliff);
            PlacePrefabGroundedNoCol(PrefabRockCliff, upperSupport, "桥肩底托绝壁岩_西", new Vector3(11.5f, -37.5f, 31.2f), -42f, new Vector3(1.1f, 0.75f, 0.95f));
            PlacePrefabGroundedNoCol(PrefabRockCliff, upperSupport, "桥肩底托绝壁岩_东", new Vector3(20.5f, -37.5f, 32.0f), 128f, new Vector3(1.1f, 0.75f, 0.95f));

            // Trim the -80m deep skirt meshes under 0m workshop & basket-transfer deck cleanly at Y = -24m and cap undersides
            TrimDeepCliffBaseMesh(scene, upperSupport, pal, "03 · 失衡工坊战区", "工坊院场 · 地面与崖基", -24.0f, $"{MatFolder}/V3_WorkshopUpperTrimmed.asset", sb);
            TrimDeepCliffBaseMesh(scene, upperSupport, pal, "04 · 衡梁中控", "换篮地坪 · 双接驳缺口", -24.0f, $"{MatFolder}/V3_TransferUpperTrimmed.asset", sb);
        }

        static void TrimDeepCliffBaseMesh(Scene scene, Transform capParent, Palette pal, string rootPrefix, string targetNameContains, float cutWorldY, string assetPath, StringBuilder sb)
        {
            foreach (var r in scene.GetRootGameObjects())
            {
                if (!r.name.StartsWith(rootPrefix, StringComparison.Ordinal)) continue;
                foreach (Transform tr in r.GetComponentsInChildren<Transform>(true))
                {
                    if (!tr.gameObject.activeSelf || !tr.name.Contains(targetNameContains)) continue;
                    var mf = tr.GetComponent<MeshFilter>();
                    if (!mf || !mf.sharedMesh) continue;

                    var src = mf.sharedMesh;
                    var copy = UnityEngine.Object.Instantiate(src);
                    copy.name = Path.GetFileNameWithoutExtension(assetPath);
                    var verts = copy.vertices;
                    var bCenterW = tr.TransformPoint(src.bounds.center);
                    int clampedCount = 0;

                    for (int i = 0; i < verts.Length; i++)
                    {
                        Vector3 w = tr.TransformPoint(verts[i]);
                        if (w.y < cutWorldY)
                        {
                            float depth = cutWorldY - w.y;
                            w.y = cutWorldY - Mathf.Clamp(depth * 0.04f, 0f, 3.0f);
                            w.x = Mathf.Lerp(w.x, bCenterW.x, 0.14f);
                            w.z = Mathf.Lerp(w.z, bCenterW.z, 0.14f);
                            verts[i] = tr.InverseTransformPoint(w);
                            clampedCount++;
                        }
                    }

                    if (clampedCount == 0)
                    {
                        UnityEngine.Object.DestroyImmediate(copy);
                        continue;
                    }

                    copy.vertices = verts;
                    copy.RecalculateBounds();

                    if (File.Exists(assetPath))
                        AssetDatabase.DeleteAsset(assetPath);
                    AssetDatabase.CreateAsset(copy, assetPath);
                    AssetDatabase.SaveAssets();

                    mf.sharedMesh = copy;
                    var mc = tr.GetComponent<MeshCollider>();
                    if (mc) mc.sharedMesh = copy;

                    var mr = tr.GetComponent<MeshRenderer>();
                    if (mr && capParent && pal != null)
                    {
                        Bounds wb = mr.bounds;
                        float capY = Mathf.Max(-34.5f, wb.min.y + 2.2f);
                        MakeBox(capParent, $"{tr.name}_崖底封磐", new Vector3(wb.center.x, capY, wb.center.z),
                            new Vector3(Mathf.Max(6f, wb.size.x * 0.84f), 2.4f, Mathf.Max(6f, wb.size.z * 0.84f)), pal.Cliff, 0f, false);
                        float rockY = Mathf.Max(-38.0f, wb.min.y - 3.6f);
                        PlacePrefabGroundedNoCol(PrefabRockCliff, capParent, $"{tr.name}_托底岩体_1",
                            new Vector3(wb.center.x - wb.extents.x * 0.28f, rockY, wb.center.z + wb.extents.z * 0.22f), 24f, new Vector3(2.2f, 1.2f, 2.0f));
                        PlacePrefabGroundedNoCol(PrefabRockCliff, capParent, $"{tr.name}_托底岩体_2",
                            new Vector3(wb.center.x + wb.extents.x * 0.28f, rockY, wb.center.z - wb.extents.z * 0.22f), -135f, new Vector3(2.2f, 1.2f, 2.0f));
                        PlacePrefabGroundedNoCol(PrefabRockA, capParent, $"{tr.name}_托底岩体_3",
                            new Vector3(wb.center.x, rockY + 1.2f, wb.center.z), 68f, new Vector3(2.3f, 1.15f, 2.1f));
                    }

                    sb.AppendLine($"Trimmed deep stone base '{r.name}/{tr.name}' above Y={cutWorldY:F1}m: clamped {clampedCount} verts -> {assetPath}");
                }
            }
        }

        // ==================================================================
        // Zone 3 (V8 Elongated Slim Funnel Plaza + Dual Exploration Caves):
        // Basket B Outlet (80, 23) -> 42m Slim Neck -> Octagonal Boss Arena (7.5, 52)
        // ==================================================================
        static void BuildFunnelValleyPlaza(Transform parent, Palette pal, StringBuilder sb)
        {
            var zone = CreateZoneRoot(parent, "V3_03_谷底漏斗开阔广场 (-80m)");

            Mesh floorMesh = BuildAndSaveFunnelMesh(FunnelFloorMeshPath, "V3_FunnelFloorMesh", true, sb);
            var floorGo = new GameObject("谷底漏斗广场_石面");
            floorGo.transform.SetParent(zone, false);
            floorGo.AddComponent<MeshFilter>().sharedMesh = floorMesh;
            floorGo.AddComponent<MeshRenderer>().sharedMaterial = pal.Courtyard;
            floorGo.AddComponent<MeshCollider>().sharedMesh = floorMesh;

            Mesh skirtMesh = BuildAndSaveFunnelMesh(TerrainMeshPath, "V3_ValleyCanyonMesh", false, sb);
            var skirtGo = new GameObject("谷底漏斗岩基_CliffSkirt");
            skirtGo.transform.SetParent(zone, false);
            skirtGo.AddComponent<MeshFilter>().sharedMesh = skirtMesh;
            skirtGo.AddComponent<MeshRenderer>().sharedMaterial = pal.Cliff;
            skirtGo.AddComponent<MeshCollider>().sharedMesh = skirtMesh;

            GetFunnelFrame(out Vector2 axis, out Vector2 perp, out float axisYaw);

            // Basket B open welcome plaza rings centered right under Basket B (78.72, -80, 20.40)
            MakeCylinder(zone, "下漏出口_落脚校准环", new Vector3(78.72f, ValleyFloorY + 0.02f, 20.40f), 2.5f, 0.025f, pal.SupplyAccent, false);
            MakeCylinder(zone, "下漏出口_石心圈", new Vector3(78.72f, ValleyFloorY + 0.026f, 20.40f), 2.15f, 0.028f, pal.Paving, false);

            // Ceremonial central promenade guide inlays with bronze-framed basalt tiles pointing down the slimmed neck toward Boss
            for (int i = 0; i < 5; i++)
            {
                float t = 0.14f + i * 0.13f;
                Vector2 c = Vector2.Lerp(FunnelStart, FunnelEnd, t);
                MakeBox(zone, $"漏斗中轴导引石框_{i}", new Vector3(c.x, ValleyFloorY + 0.015f, c.y),
                    new Vector3(5.65f, 0.020f, 3.05f), pal.Bronze, axisYaw, false);
                MakeBox(zone, $"漏斗中轴导引石纹_{i}", new Vector3(c.x, ValleyFloorY + 0.021f, c.y),
                    new Vector3(5.35f, 0.024f, 2.75f), pal.ArenaBasaltFloor, axisYaw, false);
            }

            // Ceremonial twin Mohist bronze pillar gates framing the vista down to the Boss Arena
            foreach (float gateT in new[] { 0.16f, 0.62f })
            {
                float hw = FunnelHalfWidth(gateT) - 0.65f;
                Vector3 gS = FunnelWorldPos(gateT, +hw, ValleyFloorY);
                Vector3 gN = FunnelWorldPos(gateT, -hw, ValleyFloorY);
                PlacePrefabGroundedNoCol(PrefabPillarBase, zone, $"漏斗仪门柱础_南_{gateT:F2}", gS, axisYaw, Vector3.one * 1.15f);
                PlacePrefabGroundedNoCol(PrefabPillarBase, zone, $"漏斗仪门柱础_北_{gateT:F2}", gN, axisYaw, Vector3.one * 1.15f);
                PlaceScaledPillarPair(zone, $"漏斗仪门_{gateT:F2}", gS, gN, axisYaw, 6.0f, pal);
                AddWarmLight(zone, $"漏斗仪门暖光_{gateT:F2}", FunnelWorldPos(gateT, 0f, ValleyFloorY + 5.2f), new Color(1.0f, 0.78f, 0.45f), 20f, 2.2f);
            }

            // Scenic cliffside outcrops, ancient ruined piers & gorge cloud banks outside the balustrades (clear of cave mouths t~0.32/0.54)
            foreach (float st in new[] { 0.12f, 0.22f, 0.43f, 0.68f })
            {
                float offS = FunnelHalfWidth(st) + 2.8f;
                float offN = FunnelHalfWidth(st) + 2.8f;
                Vector3 sPos = FunnelWorldPos(st, +offS, ValleyFloorY - 1.2f);
                Vector3 nPos = FunnelWorldPos(st, -offN, ValleyFloorY - 1.2f);
                if (st < 0.25f || st > 0.42f)
                {
                    PlacePrefabGroundedNoCol(PrefabRockCliff, zone, $"峡谷南坡绝壁岩_{st:F2}", sPos, axisYaw + 25f, new Vector3(0.65f, 0.72f, 0.65f));
                    PlacePrefabGroundedNoCol(PrefabPineC, zone, $"峡谷南坡松_{st:F2}", FunnelWorldPos(st, +offS + 0.6f, ValleyFloorY - 0.4f), axisYaw + 40f, Vector3.one * 0.85f);
                }
                if (st < 0.42f || st > 0.64f)
                {
                    PlacePrefabGroundedNoCol(PrefabRockCliff, zone, $"峡谷北坡绝壁岩_{st:F2}", nPos, axisYaw - 35f, new Vector3(0.65f, 0.75f, 0.65f));
                    PlacePrefabGroundedNoCol(PrefabPineA, zone, $"峡谷北坡松_{st:F2}", FunnelWorldPos(st, -offN - 0.5f, ValleyFloorY - 0.3f), axisYaw - 20f, Vector3.one * 0.82f);
                }
            }
            PlacePrefabGroundedNoCol(PrefabBrokenObelisk, zone, "峡谷遗构_南侧断柱碑", FunnelWorldPos(0.18f, +(FunnelHalfWidth(0.18f) + 1.85f), ValleyFloorY - 0.6f), axisYaw + 18f, Vector3.one * 0.58f);
            PlacePrefabGroundedNoCol(PrefabBrokenMasonry, zone, "峡谷遗构_北侧台基石", FunnelWorldPos(0.26f, -(FunnelHalfWidth(0.26f) + 2.1f), ValleyFloorY - 0.5f), axisYaw - 24f, Vector3.one * 0.62f);
            PlacePrefabGroundedNoCol(PrefabBrokenObelisk, zone, "峡谷遗构_北侧断碑", FunnelWorldPos(0.68f, -(FunnelHalfWidth(0.68f) + 1.8f), ValleyFloorY - 0.6f), axisYaw - 15f, Vector3.one * 0.62f);
            PlacePrefabGroundedNoCol(PrefabRockA, zone, "峡谷南坡中段岩体", FunnelWorldPos(0.49f, +(FunnelHalfWidth(0.49f) + 2.4f), ValleyFloorY - 0.8f), axisYaw + 18f, new Vector3(0.95f, 0.85f, 0.95f));
            PlacePrefabGroundedNoCol(PrefabRockRubble, zone, "峡谷南坡碎石带", FunnelWorldPos(0.55f, +(FunnelHalfWidth(0.55f) + 2.2f), ValleyFloorY - 0.4f), axisYaw - 12f, Vector3.one);
            PlacePrefabGroundedNoCol(PrefabValleyCloudBank, zone, "深渊山谷云带_东", new Vector3(112f, ValleyFloorY - 12f, 8f), 14f, new Vector3(1.6f, 0.9f, 1.5f));
            PlacePrefabGroundedNoCol(PrefabValleyCloudBank, zone, "深渊山谷云带_西", new Vector3(-42f, ValleyFloorY - 10f, 86f), -35f, new Vector3(1.9f, 1.0f, 1.6f));
            PlacePrefabGroundedNoCol(PrefabValleyCloudBank, zone, "深渊山谷云带_北", new Vector3(28f, -34f, 108f), 25f, new Vector3(1.8f, 0.9f, 1.5f));

            // Split balustrades along slimmed neck so South Cave (t~0.32) & North Cave (t~0.54) doorways (~5.6m wide) stay open!
            void AddEdgeRun(string label, float tStart, float tEnd, float sideSign, bool placeStartTripod, bool placeEndTripod)
            {
                float r0 = FunnelHalfWidth(tStart) - 0.55f;
                float r1 = FunnelHalfWidth(tEnd) - 0.55f;
                Vector2 e0 = Vector2.Lerp(FunnelStart, FunnelEnd, tStart) + perp * (sideSign * r0);
                Vector2 e1 = Vector2.Lerp(FunnelStart, FunnelEnd, tEnd) + perp * (sideSign * r1);
                BuildStoneBalustradeRun(zone, pal, label, new Vector3(e0.x, ValleyFloorY, e0.y), new Vector3(e1.x, ValleyFloorY, e1.y));
                if (placeStartTripod)
                {
                    Vector2 tp = e0 - perp * (sideSign * 0.85f);
                    PlacePrefabGrounded(PrefabTripod, zone, label + "_始端火鼎", new Vector3(tp.x, ValleyFloorY, tp.y), axisYaw, Vector3.one, true);
                }
                if (placeEndTripod)
                {
                    Vector2 tp = e1 - perp * (sideSign * 0.85f);
                    PlacePrefabGrounded(PrefabTripod, zone, label + "_末端火鼎", new Vector3(tp.x, ValleyFloorY, tp.y), axisYaw, Vector3.one, true);
                }
            }

            // South rim (+perp): open gap [0.275 .. 0.365] for Cave 1
            AddEdgeRun("漏斗南缘低栏_东段", 0.08f, 0.275f, +1f, true, true);
            AddEdgeRun("漏斗南缘低栏_西段", 0.365f, 0.65f, +1f, true, false);

            // North rim (-perp): open gap [0.495 .. 0.585] for Cave 2
            AddEdgeRun("漏斗北缘低栏_东段", 0.08f, 0.29f, -1f, true, true);
            AddEdgeRun("漏斗北缘低栏_中段", 0.29f, 0.495f, -1f, false, true);
            AddEdgeRun("漏斗北缘低栏_西段", 0.585f, 0.65f, -1f, true, false);

            // Low East rim balustrade behind Basket B arrival apron
            BuildStoneBalustradeRun(zone, pal, "下漏出口东后缘低栏",
                new Vector3(83.2f, ValleyFloorY, 20.5f), new Vector3(82.0f, ValleyFloorY, 29.8f));

            AddWarmLight(zone, "下漏出口广场暖光", new Vector3(FunnelStart.x, ValleyFloorY + 6.0f, FunnelStart.y), new Color(1.0f, 0.78f, 0.48f), 26f, 2.8f);
            AddWarmLight(zone, "漏斗颈部中段暖光", FunnelWorldPos(0.42f, 0f, ValleyFloorY + 7.0f), new Color(0.96f, 0.88f, 0.76f), 34f, 2.8f);

            sb.AppendLine("Built Zone 3 (V8): Elongated 78m Slim Funnel Plaza (13.2-15.2m neck -> 38.4m Boss mouth) with open cave doorways.");
        }

        // ==================================================================
        // Dual Walkable Exploration Rock Caves off Elongated Funnel Neck (-80m)
        // ==================================================================
        static void BuildFunnelRockCaves(Transform parent, Palette pal, StringBuilder sb)
        {
            GetFunnelFrame(out Vector2 axis, out Vector2 perp, out float axisYaw);

            // Cave 1 (SSW, t = 0.32, +perp): Survey Cave keeping Z >= 18.4m clear of South cliff
            var cave1 = CreateZoneRoot(parent, "V3_03a_南侧勘律岩洞 (-80m)");
            float c1Yaw = -Mathf.Atan2(perp.y, perp.x) * Mathf.Rad2Deg; // local +X points deeper into SSW cave
            Vector3 c1Mouth = FunnelWorldPos(0.32f, 7.0f, ValleyFloorY);
            Vector3 c1Center = FunnelWorldPos(0.32f, 9.8f, ValleyFloorY);
            BuildCaveShell(cave1, pal, "南勘律洞", c1Center, c1Yaw, 7.2f, 8.6f, 4.8f);

            // Cave 1 interior furnishings
            Vector3 c1BackLeft = FunnelWorldPos(0.32f, 11.8f, ValleyFloorY) + new Vector3(axis.x, 0f, axis.y) * 2.1f;
            BuildSurveyStele(cave1, pal, "南洞_衡道勘律残碑", c1BackLeft, c1Yaw + 150f, 2.0f);
            Vector3 c1CrateA = FunnelWorldPos(0.32f, 11.4f, ValleyFloorY) - new Vector3(axis.x, 0f, axis.y) * 2.0f;
            Vector3 c1CrateB = FunnelWorldPos(0.32f, 10.2f, ValleyFloorY) - new Vector3(axis.x, 0f, axis.y) * 2.4f;
            PlacePrefabGrounded(PrefabCrate, cave1, "南洞补给箱_甲", c1CrateA, c1Yaw + 20f, Vector3.one, true);
            PlacePrefabGrounded(PrefabCrate, cave1, "南洞补给箱_乙", c1CrateB, c1Yaw - 15f, new Vector3(0.85f, 0.85f, 0.85f), true);
            PlacePrefabGrounded(PrefabSack, cave1, "南洞补给麻袋", FunnelWorldPos(0.32f, 11.6f, ValleyFloorY), c1Yaw + 45f, Vector3.one, true);
            PlacePrefabGrounded(PrefabBronzeLamp, cave1, "南洞口豆灯_左", c1Mouth - new Vector3(axis.x, 0f, axis.y) * 2.3f, 0f, Vector3.one, true);
            PlacePrefabGrounded(PrefabBronzeLamp, cave1, "南洞内豆灯_右", FunnelWorldPos(0.32f, 11.8f, ValleyFloorY) + new Vector3(axis.x, 0f, axis.y) * 0.5f, 0f, Vector3.one, true);
            AddWarmLight(cave1, "南洞火光", FunnelWorldPos(0.32f, 9.6f, ValleyFloorY + 3.2f), new Color(1.0f, 0.72f, 0.40f), 14f, 3.4f);

            // Cave 2 (NNE, t = 0.54, -perp): Secret Seal-Glyph Shrine Cave (【封印符】摹本)
            var cave2 = CreateZoneRoot(parent, "V3_03b_北侧封印符岩洞 (-80m)");
            float c2Yaw = -Mathf.Atan2(-perp.y, -perp.x) * Mathf.Rad2Deg; // local +X points deeper into NNE cave
            Vector3 c2Mouth = FunnelWorldPos(0.54f, -7.2f, ValleyFloorY);
            Vector3 c2Center = FunnelWorldPos(0.54f, -11.4f, ValleyFloorY);
            BuildCaveShell(cave2, pal, "北封印洞", c2Center, c2Yaw, 8.2f, 9.2f, 5.0f);

            // 【封印符】摹本石龛祭台 at back of North cave
            Vector3 shrinePos = FunnelWorldPos(0.54f, -13.9f, ValleyFloorY);
            var shrineGo = new GameObject("封印符摹本_石龛祭台").transform;
            shrineGo.SetParent(cave2, false);
            shrineGo.position = shrinePos;
            shrineGo.rotation = Quaternion.Euler(0f, c2Yaw, 0f);
            Vector3 SPos(float lx, float ly, float lz) => shrineGo.TransformPoint(new Vector3(lx, ly, lz));

            MakeBox(shrineGo, "石龛_台基下阶", SPos(0f, 0.25f, 0f), new Vector3(1.9f, 0.50f, 2.8f), pal.DarkSlate, c2Yaw);
            MakeBox(shrineGo, "石龛_台基上阶", SPos(-0.08f, 0.65f, 0f), new Vector3(1.5f, 0.30f, 2.2f), pal.Stone, c2Yaw);

            var archPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabTaiyiShrineArch);
            if (archPrefab)
            {
                var archInst = PrefabUtility.InstantiatePrefab(archPrefab, shrineGo) as GameObject;
                if (archInst)
                {
                    archInst.name = "石龛_青铜拱门";
                    archInst.transform.localPosition = new Vector3(0.24f, 0.80f, 0f);
                    archInst.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                    archInst.transform.localScale = Vector3.one;
                    StripVisualOnlyPrefabComponents(archInst, stripColliders: true);
                    GroundVisualToLocalY(archInst.transform, shrineGo, 0.80f);
                }
            }
            else
            {
                MakeBox(shrineGo, "石龛_背屏石壁", SPos(0.55f, 1.95f, 0f), new Vector3(0.45f, 2.50f, 2.5f), pal.DarkSlate, c2Yaw);
                MakeBox(shrineGo, "石龛_青铜龛楣", SPos(0.38f, 3.05f, 0f), new Vector3(0.75f, 0.28f, 2.7f), pal.Bronze, c2Yaw);
                MakeCylinder(shrineGo, "石龛_左铜柱", SPos(0.32f, 1.85f, -1.08f), 0.12f, 2.3f, pal.Bronze, false);
                MakeCylinder(shrineGo, "石龛_右铜柱", SPos(0.32f, 1.85f,  1.08f), 0.12f, 2.3f, pal.Bronze, false);
            }

            var glowingGlyphRoot = new GameObject("封印符_发光篆符根");
            glowingGlyphRoot.transform.SetParent(shrineGo, false);
            glowingGlyphRoot.transform.localPosition = Vector3.zero;
            glowingGlyphRoot.transform.localRotation = Quaternion.identity;

            var stelePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabSealGlyphStele);
            if (stelePrefab)
            {
                var steleInst = PrefabUtility.InstantiatePrefab(stelePrefab, shrineGo) as GameObject;
                if (steleInst)
                {
                    steleInst.name = "封印符_摹本石碑";
                    steleInst.transform.localPosition = new Vector3(0.05f, 0.80f, 0f);
                    // Prefab width is X (~1.15m), depth is Z (~0.55m); rotate -90Y so wide front face faces -local X (toward cave entrance)
                    steleInst.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                    steleInst.transform.localScale = Vector3.one;
                    StripVisualOnlyPrefabComponents(steleInst, stripColliders: false);
                    GroundVisualToLocalY(steleInst.transform, shrineGo, 0.80f);
                }

                // Subtle cyan-gold seal aura light inside glowingGlyphRoot so unlocking visibly dims the shrine glow
                AddWarmLight(glowingGlyphRoot.transform, "封印符_篆纹流光", SPos(-0.38f, 1.85f, 0f), new Color(0.45f, 0.94f, 1.0f), 8.5f, 4.6f);
                sb.AppendLine("North Cave Seal Stele: loaded formal prefab '封印符_摹本石碑.prefab'.");
            }
            else
            {
                // Whitebox fallback: glowing 【封印符】 glyph tablet facing out toward funnel entrance (-local X)
                MakeBox(shrineGo, "封印符_摹本石碑", SPos(0.24f, 1.75f, 0f), new Vector3(0.16f, 1.55f, 1.15f), pal.DarkSlate, c2Yaw, false);
                MakeBox(glowingGlyphRoot.transform, "封印符_外框光纹_顶", SPos(0.14f, 2.36f, 0f), new Vector3(0.05f, 0.08f, 0.82f), pal.IceBlueScale, c2Yaw, false);
                MakeBox(glowingGlyphRoot.transform, "封印符_外框光纹_底", SPos(0.14f, 1.14f, 0f), new Vector3(0.05f, 0.08f, 0.82f), pal.IceBlueScale, c2Yaw, false);
                MakeBox(glowingGlyphRoot.transform, "封印符_外框光纹_左", SPos(0.14f, 1.75f, -0.38f), new Vector3(0.05f, 1.24f, 0.08f), pal.IceBlueScale, c2Yaw, false);
                MakeBox(glowingGlyphRoot.transform, "封印符_外框光纹_右", SPos(0.14f, 1.75f,  0.38f), new Vector3(0.05f, 1.24f, 0.08f), pal.IceBlueScale, c2Yaw, false);
                MakeBox(glowingGlyphRoot.transform, "封印符_中枢竖符", SPos(0.12f, 1.75f, 0f), new Vector3(0.06f, 1.05f, 0.10f), pal.BronzeGlow, c2Yaw, false);
                MakeBox(glowingGlyphRoot.transform, "封印符_横矩符", SPos(0.12f, 1.92f, 0f), new Vector3(0.06f, 0.09f, 0.56f), pal.BronzeGlow, c2Yaw, false);
                MakeBox(glowingGlyphRoot.transform, "封印符_底定符", SPos(0.12f, 1.50f, 0f), new Vector3(0.06f, 0.09f, 0.44f), pal.IceBlueScale, c2Yaw, false);
                sb.AppendLine("North Cave Seal Stele: formal prefab absent, built whitebox fallback.");
            }

            var steleAnchor = new GameObject("封印符_交互锚点").transform;
            steleAnchor.SetParent(shrineGo, false);
            steleAnchor.localPosition = new Vector3(-0.32f, 1.55f, 0f);
            steleAnchor.localRotation = Quaternion.identity;

            var steleInteractable = shrineGo.gameObject.AddComponent<SealGlyphSteleInteractable>();
            steleInteractable.completionFlowNode = AssetDatabase.LoadAssetAtPath<FlowNodeSO>(FlowSealBossLearnedPath);
            steleInteractable.glowingGlyphRoot = glowingGlyphRoot;
            steleInteractable.interactionAnchor = steleAnchor;
            steleInteractable.nearReach = 1.6f;
            steleInteractable.hoverPrompt = "触碰习得【封印符】";
            steleInteractable.successFeedback = "已习得【封印符】，已录入左腕准望匣";
            if (!steleInteractable.completionFlowNode)
                sb.AppendLine($"WARN: FlowNodeSO missing at {FlowSealBossLearnedPath}");

            PlacePrefabGrounded(PrefabTripod, cave2, "北洞祭台铜鼎", FunnelWorldPos(0.54f, -11.6f, ValleyFloorY), c2Yaw, Vector3.one, true);
            Vector3 lampL = c2Mouth - new Vector3(axis.x, 0f, axis.y) * 2.4f;
            Vector3 lampR = c2Mouth + new Vector3(axis.x, 0f, axis.y) * 2.4f;
            PlacePrefabGrounded(PrefabBronzeLamp, cave2, "北洞口豆灯_左", lampL, 0f, Vector3.one, true);
            PlacePrefabGrounded(PrefabBronzeLamp, cave2, "北洞口豆灯_右", lampR, 0f, Vector3.one, true);
            AddWarmLight(cave2, "北洞豆灯火光_左", lampL + Vector3.up * 0.95f, new Color(1.0f, 0.72f, 0.34f), 8.5f, 3.4f);
            AddWarmLight(cave2, "北洞豆灯火光_右", lampR + Vector3.up * 0.95f, new Color(1.0f, 0.72f, 0.34f), 8.5f, 3.4f);
            MakeCylinder(cave2, "北洞_封印引途外圈", c2Mouth + Vector3.up * 0.014f, 1.45f, 0.022f, pal.Bronze, false);
            MakeCylinder(cave2, "北洞_封印引途流光芯", c2Mouth + Vector3.up * 0.020f, 1.15f, 0.022f, pal.IceBlueScale, false);
            AddWarmLight(cave2, "北洞秘龛蓝金光", FunnelWorldPos(0.54f, -12.8f, ValleyFloorY + 2.5f), new Color(0.58f, 0.92f, 1.0f), 16f, 4.8f);
            AddWarmLight(cave2, "北洞口火炬暖光", FunnelWorldPos(0.54f, -8.2f, ValleyFloorY + 3.4f), new Color(1.0f, 0.78f, 0.44f), 16f, 4.4f);

            sb.AppendLine("Built Dual Walkable Rock Caves off slim neck: South Survey Cave (t=0.32) & North 【封印符】 Shrine Cave (t=0.54).");
        }

        static void BuildCaveShell(Transform parent, Palette pal, string prefix, Vector3 center, float yawDeg, float depth, float width, float ceilingH)
        {
            var holder = new GameObject(prefix + "_岩洞穹壳").transform;
            holder.SetParent(parent, false);
            holder.position = center;
            holder.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 CPos(float lx, float ly, float lz) => holder.TransformPoint(new Vector3(lx, ly, lz));

            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;

            // Compact textured-cliff inner collision/shadow shell buried completely inside rock boulders (sunk deep below ValleyFloorY)
            float wallBottom = -3.8f;
            float wallH = ceilingH - wallBottom;
            float wallMidY = wallBottom + wallH * 0.5f;
            MakeBox(holder, prefix + "_后岩壁", CPos(halfD + 0.55f, wallMidY, 0f), new Vector3(1.1f, wallH, width), pal.Cliff, yawDeg);
            MakeBox(holder, prefix + "_左岩壁", CPos(0.15f, wallMidY, -halfW - 0.45f), new Vector3(depth + 0.4f, wallH, 1.0f), pal.Cliff, yawDeg);
            MakeBox(holder, prefix + "_右岩壁", CPos(0.15f, wallMidY,  halfW + 0.45f), new Vector3(depth + 0.4f, wallH, 1.0f), pal.Cliff, yawDeg);

            // Narrow stepped vault core strictly >= ceilingH so interior walkability & 3m raycasts stay 100% clear
            MakeBox(holder, prefix + "_穹顶内拱", CPos(0.25f, ceilingH + 0.35f, 0f), new Vector3(depth - 0.2f, 0.7f, width - 0.2f), pal.Cliff, yawDeg);
            // Architectural Mohist cave portal lintel & flanking stone/bronze doorway piers
            MakeBox(holder, prefix + "_洞口石门楣", CPos(-halfD + 0.35f, ceilingH - 0.12f, 0f), new Vector3(1.25f, 0.85f, width - 0.5f), pal.DarkSlate, yawDeg, false);
            MakeBox(holder, prefix + "_洞口青铜额枋", CPos(-halfD + 0.20f, ceilingH - 0.56f, 0f), new Vector3(0.45f, 0.22f, width - 1.0f), pal.Bronze, yawDeg, false);
            MakeBox(holder, prefix + "_洞口青铜门槛石_左", CPos(-halfD + 0.20f, ceilingH * 0.45f, -halfW + 0.75f), new Vector3(0.42f, ceilingH * 0.9f, 0.38f), pal.DarkSlate, yawDeg, false);
            MakeBox(holder, prefix + "_洞口青铜门槛石_右", CPos(-halfD + 0.20f, ceilingH * 0.45f,  halfW - 0.75f), new Vector3(0.42f, ceilingH * 0.9f, 0.38f), pal.DarkSlate, yawDeg, false);

            // Organic perimeter rock cliff walls sunk into valley slope (concealing all box edges from outside)
            float[] sideXs = { -halfD * 0.52f, 0.0f, halfD * 0.55f };
            for (int i = 0; i < sideXs.Length; i++)
            {
                float sy = 1.05f + (i % 2) * 0.15f;
                PlacePrefabGrounded(PrefabRockCliff, holder, $"{prefix}_外围左崖_{i}",
                    CPos(sideXs[i], -4.2f, -halfW - 1.55f), yawDeg - 35f + i * 28f, new Vector3(0.75f, sy, 0.75f), true);
                PlacePrefabGrounded(PrefabRockCliff, holder, $"{prefix}_外围右崖_{i}",
                    CPos(sideXs[i], -4.2f,  halfW + 1.55f), yawDeg + 40f - i * 24f, new Vector3(0.75f, sy, 0.75f), true);
            }
            float[] backZs = { -halfW * 0.50f, 0.0f, halfW * 0.50f };
            for (int i = 0; i < backZs.Length; i++)
            {
                PlacePrefabGrounded(PrefabRockCliff, holder, $"{prefix}_后山崖峰_{i}",
                    CPos(halfD + 2.45f, -4.2f, backZs[i]), yawDeg + 90f + i * 32f, new Vector3(0.82f, 1.15f + (i == 1 ? 0.15f : 0f), 0.82f), true);
            }

            // Organic craggy roof mound boulders overlapping all edges (raised clearly above interior shrines)
            PlacePrefabGrounded(PrefabRockA, holder, prefix + "_穹顶岩丘_前", CPos(-halfD * 0.36f, ceilingH + 0.65f, -halfW * 0.28f), yawDeg + 18f, new Vector3(1.45f, 0.85f, 1.45f), true);
            PlacePrefabGrounded(PrefabRockB, holder, prefix + "_穹顶岩丘_前右", CPos(-halfD * 0.32f, ceilingH + 0.65f, halfW * 0.30f), yawDeg - 26f, new Vector3(1.45f, 0.82f, 1.45f), true);
            PlacePrefabGrounded(PrefabRockB, holder, prefix + "_穹顶岩丘_中", CPos(0.15f, ceilingH + 0.85f, 0f), yawDeg + 55f, new Vector3(1.75f, 0.95f, 1.65f), true);
            PlacePrefabGrounded(PrefabRockA, holder, prefix + "_穹顶岩丘_后左", CPos(halfD * 0.42f, ceilingH + 1.15f, -halfW * 0.32f), yawDeg + 80f, new Vector3(1.50f, 0.90f, 1.50f), true);
            PlacePrefabGrounded(PrefabRockB, holder, prefix + "_穹顶岩丘_后右", CPos(halfD * 0.42f, ceilingH + 1.15f,  halfW * 0.32f), yawDeg - 70f, new Vector3(1.50f, 0.88f, 1.50f), true);

            // Natural rock pillars & shoulder boulders framing the cave entrance (-local X)
            PlacePrefabGrounded(PrefabRockCliff, holder, prefix + "_洞口左崖柱", CPos(-halfD + 0.2f, -1.2f, -halfW + 0.05f), yawDeg - 18f, new Vector3(0.55f, 0.85f, 0.55f), true);
            PlacePrefabGrounded(PrefabRockCliff, holder, prefix + "_洞口右崖柱", CPos(-halfD + 0.2f, -1.2f,  halfW - 0.05f), yawDeg + 18f, new Vector3(0.55f, 0.85f, 0.55f), true);
            PlacePrefabGrounded(PrefabRockA, holder, prefix + "_洞肩乱岩_左", CPos(-halfD + 0.6f, -0.5f, -halfW - 0.7f), yawDeg + 25f, new Vector3(1.05f, 0.95f, 1.05f), true);
            PlacePrefabGrounded(PrefabRockB, holder, prefix + "_洞肩乱岩_右", CPos(-halfD + 0.6f, -0.5f,  halfW + 0.7f), yawDeg - 30f, new Vector3(1.05f, 0.95f, 1.05f), true);
            PlacePrefabGrounded(PrefabRockRubble, holder, prefix + "_洞缘碎石_内", CPos(halfD - 0.8f, 0f, halfW - 1.3f), yawDeg, new Vector3(0.85f, 0.65f, 0.85f), true);
            PlacePrefabGroundedNoCol(PrefabRockRubble, holder, prefix + "_洞前左碎石过渡", CPos(-halfD - 0.45f, 0f, -halfW - 0.35f), yawDeg + 35f, new Vector3(0.95f, 0.70f, 0.95f));
            PlacePrefabGroundedNoCol(PrefabRockRubble, holder, prefix + "_洞前右碎石过渡", CPos(-halfD - 0.45f, 0f,  halfW + 0.35f), yawDeg - 40f, new Vector3(0.95f, 0.70f, 0.95f));
            PlacePrefabGrounded(PrefabPineA, holder, prefix + "_洞顶山松", CPos(halfD * 0.35f, ceilingH + 1.9f, -halfW * 0.25f), yawDeg + 25f, new Vector3(0.85f, 0.85f, 0.85f), true);
        }

        // ==================================================================
        // Zone 4 (V8 Boss Exam Arena — 1:1 from Reference Concept Art)
        // ==================================================================
        static void BuildOpenFunnelBossArena(Transform parent, Palette pal, StringBuilder sb)
        {
            var zone = CreateZoneRoot(parent, "V3_04_漏斗上口_太仪考场大坪 (-80m)");
            var arenaController = zone.gameObject.AddComponent<TaiyiBossArenaController>();
            arenaController.arenaFloorY = -80f;

            GetFunnelFrame(out Vector2 axis, out _, out _);
            Vector2 dirToEntry = -axis; // arenaRoot +X faces straight down funnel toward Basket B
            float arenaYaw = -Mathf.Atan2(dirToEntry.y, dirToEntry.x) * Mathf.Rad2Deg;

            var arenaRoot = new GameObject("漏斗上口_考场坐标轴").transform;
            arenaRoot.SetParent(zone, false);
            arenaRoot.position = new Vector3(FunnelEnd.x, ValleyFloorY, FunnelEnd.y);
            arenaRoot.rotation = Quaternion.Euler(0f, arenaYaw, 0f);

            Vector3 WPos(float lx, float ly, float lz) => arenaRoot.TransformPoint(new Vector3(lx, ly, lz));

            // 1. Octagonal Dark-Slate Floor + Glowing Ice-Blue Concentric Scale Lines & Tick Marks
            Mesh octMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{MatFolder}/V3_ArenaFloorTangents.asset");
            if (!octMesh) throw new InvalidOperationException("缺少考场带切线石面");
            var octGo = new GameObject("考场坪_大八角深青石面");
            octGo.transform.SetParent(zone, false);
            octGo.transform.position = WPos(0f, 0.01f, 0f);
            octGo.transform.rotation = Quaternion.Euler(0f, arenaYaw, 0f);
            octGo.AddComponent<MeshFilter>().sharedMesh = octMesh;
            octGo.AddComponent<MeshRenderer>().sharedMaterial = pal.ArenaBasaltFloor;

            // Concentric octagonal scale loops (vertices at 22.5 + k*45 deg -> flat front edge perpendicular to +X!)
            DrawOctagonScaleLoop(zone, pal, "考场坪_外八角冰蓝刻度线", arenaRoot, 15.4f, 0.22f, 0.038f, 9, 0.56f);
            DrawOctagonScaleLoop(zone, pal, "考场坪_中八角冰蓝刻度线", arenaRoot, 10.6f, 0.18f, 0.039f, 7, 0.40f);

            // 8 Radial glowing scale spokes connecting inner disc (r=5.0m) to outer octagon (r=15.4m)
            for (int k = 0; k < 8; k++)
            {
                float rad = (22.5f + k * 45f) * Mathf.Deg2Rad;
                float dirX = Mathf.Cos(rad);
                float dirZ = Mathf.Sin(rad);
                float midR = (5.0f + 15.4f) * 0.5f;
                float spokeLen = 15.4f - 5.0f;
                float worldYaw = arenaYaw - (22.5f + k * 45f);
                MakeBox(zone, $"考场坪_辐射刻度线_{k}", WPos(dirX * midR, 0.036f, dirZ * midR),
                    new Vector3(spokeLen, 0.020f, 0.14f), pal.IceBlueScale, worldYaw, false);
            }

            // Center circular-octagonal disc (r=5.0m outer ice-blue ring + r=3.45m inner ring + sculpted astrolabe medallion)
            MakeCylinder(zone, "考场坪_中心外冰蓝环", WPos(0f, 0.036f, 0f), 5.00f, 0.022f, pal.IceBlueScale, false);
            MakeCylinder(zone, "考场坪_中心暗石环带", WPos(0f, 0.039f, 0f), 4.74f, 0.022f, pal.ArenaBasaltFloor, false);
            MakeCylinder(zone, "考场坪_中心内冰蓝环", WPos(0f, 0.042f, 0f), 3.48f, 0.022f, pal.IceBlueScale, false);
            MakeCylinder(zone, "考场坪_中心内暗石面", WPos(0f, 0.045f, 0f), 3.24f, 0.022f, pal.ArenaBasaltFloor, false);
            var medalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabTaiyiMedallion);
            if (medalPrefab)
            {
                var medInst = PrefabUtility.InstantiatePrefab(medalPrefab, zone) as GameObject;
                if (medInst)
                {
                    medInst.name = "考场坪_中枢青铜浑仪地徽";
                    medInst.transform.position = WPos(0f, 0.032f, 0f);
                    medInst.transform.rotation = Quaternion.Euler(0f, arenaYaw, 0f);
                    StripVisualOnlyPrefabComponents(medInst, stripColliders: true);
                }
            }
            else
            {
                MakeCylinder(zone, "考场坪_中心青铜核", WPos(0f, 0.049f, 0f), 1.55f, 0.024f, pal.Bronze, false);
            }

            // Wide-open entrance steles (angled cleanly outside the octagonal rim)
            BuildSurveyStele(zone, pal, "考场上口_南侧律碑", WPos(13.8f, 0f, -15.2f), arenaYaw - 35f, 2.6f);
            BuildSurveyStele(zone, pal, "考场上口_北侧律碑", WPos(13.8f, 0f,  15.2f), arenaYaw + 35f, 2.6f);

            // 2. Left (-Z screen left) & Right (+Z screen right) Heavy Patina-Bronze Pillared Pavilions
            BuildExamColonnadePavilion(zone, pal, "考场左侧仪廊_铜绿巨柱", WPos(0.0f, 0f, -14.6f), arenaYaw, -1f);
            BuildExamColonnadePavilion(zone, pal, "考场右侧仪廊_铜绿巨柱", WPos(0.0f, 0f,  14.6f), arenaYaw, +1f);

            // 3. Overhead Sculpted Stone/Bronze Crossbeam spanning flush across both pavilion eaves
            var beamPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabTaiyiBeam);
            if (beamPrefab)
            {
                var beamInst = PrefabUtility.InstantiatePrefab(beamPrefab, zone) as GameObject;
                if (beamInst)
                {
                    beamInst.name = "考场高悬_青铜衡梁精模";
                    beamInst.transform.position = WPos(-2.3f, 13.55f, 0f);
                    beamInst.transform.rotation = Quaternion.Euler(0f, arenaYaw, 0f);
                    var bCol = beamInst.GetComponent<Collider>();
                    if (bCol) bCol.isTrigger = false;
                }
            }
            else
            {
                MakeBox(zone, "考场高悬_主横梁", WPos(-2.3f, 13.55f, 0f), new Vector3(1.45f, 1.30f, 30.0f), pal.DarkSlate, arenaYaw);
                MakeBox(zone, "考场高悬_梁顶木檐", WPos(-2.3f, 14.32f, 0f), new Vector3(1.75f, 0.28f, 30.4f), pal.Timber, arenaYaw, false);
                MakeBox(zone, "考场高悬_下缘青铜桁", WPos(-2.3f, 12.82f, 0f), new Vector3(0.88f, 0.34f, 29.4f), pal.Bronze, arenaYaw, false);
            }

            // 4. 3 Stepped-Pyramid Hanging Bronze Weights with Segmented Chain Links + Mid-Front Safe Drop Anchors
            var safeDropRoot = new GameObject("考场_砝码安全落点").transform;
            safeDropRoot.SetParent(zone, false);
            safeDropRoot.position = arenaRoot.position;
            safeDropRoot.rotation = arenaRoot.rotation;

            var weightSpecs = new (string name, float lz, float bottomY, Vector3 safeDropLocal)[]
            {
                ("高悬方砝码_左_低悬", -8.6f, 7.4f, new Vector3(1.5f, 0.04f, -6.2f)),
                ("高悬方砝码_中",       0.0f, 9.2f, new Vector3(4.5f, 0.04f,  0.0f)),
                ("高悬方砝码_右",      +8.6f, 9.8f, new Vector3(1.5f, 0.04f,  6.2f)),
            };

            var weightPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabTaiyiWeight);
            var weights = new TaiyiBalanceWeightInteractable[weightSpecs.Length];
            var safeDropPoints = new Transform[weightSpecs.Length];

            for (int wi = 0; wi < weightSpecs.Length; wi++)
            {
                var w = weightSpecs[wi];
                const float beamUnderY = 12.66f;
                float weightTopRingY = w.bottomY + 2.38f;

                // Safe landing anchor in mid-front zone (clear of Boss slam strip & pedestals)
                var dropAnchor = new GameObject($"砝码安全落点_{wi}_{w.name}").transform;
                dropAnchor.SetParent(safeDropRoot, false);
                dropAnchor.localPosition = w.safeDropLocal;
                dropAnchor.localRotation = Quaternion.identity;
                safeDropPoints[wi] = dropAnchor;

                // Bronze beam clasp collar only when fallback whitebox beam is used (sculpted beam already includes clasps)
                if (!beamPrefab)
                    MakeBox(zone, w.name + "_梁抱铜箍", WPos(-2.3f, 13.55f, w.lz), new Vector3(1.60f, 1.42f, 0.92f), pal.Bronze, arenaYaw, false);

                // Hanging chain visual root (hidden when Boss balance breaks and weight falls)
                var chainVisualRoot = new GameObject(w.name + "_悬吊铁链组");
                chainVisualRoot.transform.SetParent(zone, false);
                chainVisualRoot.transform.position = WPos(-2.3f, beamUnderY, w.lz);
                chainVisualRoot.transform.rotation = Quaternion.Euler(0f, arenaYaw, 0f);

                MakeCylinder(chainVisualRoot.transform, w.name + "_梁吊环", WPos(-2.3f, beamUnderY - 0.12f, w.lz), 0.24f, 0.24f, pal.Bronze, false);
                var chainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabTaiyiChainLink);
                int links = Mathf.Max(4, Mathf.RoundToInt(Mathf.Max(0.8f, (beamUnderY - 0.20f) - weightTopRingY) / 0.44f));
                float chainSpan = Mathf.Max(0.8f, (beamUnderY - 0.20f) - weightTopRingY);
                float linkStep = chainSpan / links;
                for (int li = 0; li < links; li++)
                {
                    float ly = (beamUnderY - 0.20f) - (li + 0.5f) * linkStep;
                    float linkYaw = arenaYaw + (li % 2 == 0 ? 0f : 90f);
                    if (chainPrefab)
                    {
                        var lInst = PrefabUtility.InstantiatePrefab(chainPrefab, chainVisualRoot.transform) as GameObject;
                        if (lInst)
                        {
                            lInst.name = $"{w.name}_锻铁链环_{li}";
                            lInst.transform.position = WPos(-2.3f, ly, w.lz);
                            lInst.transform.rotation = Quaternion.Euler(0f, linkYaw, 0f);
                            lInst.transform.localScale = new Vector3(1f, Mathf.Max(0.85f, linkStep * 2.15f), 1f);
                            StripVisualOnlyPrefabComponents(lInst, stripColliders: true);
                        }
                    }
                    else
                    {
                        MakeBox(chainVisualRoot.transform, $"{w.name}_铁链环_{li}", WPos(-2.3f, ly, w.lz),
                            new Vector3(0.32f, linkStep * 1.15f, 0.14f), pal.DarkSlate, linkYaw, false);
                    }
                }

                // Weight root (bottom-center pivot at w.bottomY so landing & pedestal seating align flush at Y=0)
                var weightGo = new GameObject(w.name);
                weightGo.transform.SetParent(zone, false);
                weightGo.transform.position = WPos(-2.3f, w.bottomY, w.lz);
                weightGo.transform.rotation = Quaternion.Euler(0f, arenaYaw, 0f);

                if (weightPrefab)
                {
                    var wInst = PrefabUtility.InstantiatePrefab(weightPrefab, weightGo.transform) as GameObject;
                    if (wInst)
                    {
                        wInst.name = w.name + "_精模视觉";
                        wInst.transform.localPosition = Vector3.zero;
                        wInst.transform.localRotation = Quaternion.identity;
                        wInst.transform.localScale = Vector3.one;
                        StripVisualOnlyPrefabComponents(wInst, stripColliders: true);
                        GroundVisualToLocalY(wInst.transform, weightGo.transform, 0f);
                    }
                }
                else
                {
                    // Whitebox fallback: 3-tier stepped-pyramid bronze weight + top lifting loop
                    MakeBox(weightGo.transform, w.name + "_底阶", WPos(-2.3f, w.bottomY + 0.42f, w.lz), new Vector3(2.45f, 0.84f, 2.45f), pal.BossBronze, arenaYaw, false);
                    MakeBox(weightGo.transform, w.name + "_中阶", WPos(-2.3f, w.bottomY + 1.16f, w.lz), new Vector3(1.88f, 0.64f, 1.88f), pal.Bronze, arenaYaw, false);
                    MakeBox(weightGo.transform, w.name + "_顶阶", WPos(-2.3f, w.bottomY + 1.76f, w.lz), new Vector3(1.32f, 0.56f, 1.32f), pal.Bronze, arenaYaw, false);
                    MakeCylinder(weightGo.transform, w.name + "_顶吊鼻", WPos(-2.3f, w.bottomY + 2.22f, w.lz), 0.26f, 0.36f, pal.BronzeGlow, false);
                }

                // Trigger BoxCollider for hand pickup without pushing player when carried in miniature
                var weightCol = weightGo.AddComponent<BoxCollider>();
                weightCol.isTrigger = true;
                weightCol.center = new Vector3(0f, 1.15f, 0f);
                weightCol.size = new Vector3(2.45f, 2.30f, 2.45f);

                var weightAnchor = new GameObject(w.name + "_交互锚点").transform;
                weightAnchor.SetParent(weightGo.transform, false);
                weightAnchor.localPosition = new Vector3(0f, 0.90f, 0f);

                var weightComp = weightGo.AddComponent<TaiyiBalanceWeightInteractable>();
                weightComp.weightIndex = wi;
                weightComp.arenaController = arenaController;
                weightComp.dropLandingAnchor = dropAnchor;
                weightComp.chainVisualRoot = chainVisualRoot;
                weightComp.interactionAnchor = weightAnchor;
                weightComp.nearReach = 3.2f;
                weightComp.remotePullRadius = 3.2f;
                weightComp.hoverPrompt = "隔空吸取【青铜砝码】";
                weightComp.successFeedback = "已将青铜砝码微缩纳于掌中，靠近前景配重台自动归位";

                // Dropped retrieval ice-blue beacon & landing impact particles
                var conduitMat = AssetDatabase.LoadAssetAtPath<Material>(TaiyiBossSetupBuilder.VfxMatDir + "/ConduitBeamFlow.mat");
                var dustMat = AssetDatabase.LoadAssetAtPath<Material>(TaiyiBossSetupBuilder.VfxMatDir + "/DustParticle.mat");
                var beaconGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beaconGo.name = w.name + "_落地拾取信标";
                UnityEngine.Object.DestroyImmediate(beaconGo.GetComponent<Collider>());
                beaconGo.transform.SetParent(weightGo.transform, false);
                beaconGo.transform.localPosition = new Vector3(0f, 2.2f, 0f);
                beaconGo.transform.localScale = new Vector3(1.1f, 2.2f, 1.1f);
                var beaconMr = beaconGo.GetComponent<MeshRenderer>();
                beaconMr.sharedMaterial = conduitMat ? conduitMat : pal.IceBlueScale;
                beaconMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                beaconGo.SetActive(false);
                weightComp.droppedBeaconVisual = beaconGo;

                var dustGo = new GameObject(w.name + "_落地尘埃粒子");
                dustGo.transform.SetParent(weightGo.transform, false);
                dustGo.transform.localPosition = new Vector3(0f, 0.15f, 0f);
                var dustPs = dustGo.AddComponent<ParticleSystem>();
                var dMain = dustPs.main;
                dMain.playOnAwake = false;
                dMain.loop = false;
                dMain.startLifetime = 0.85f;
                dMain.startSpeed = 2.8f;
                dMain.startSize = 0.65f;
                dMain.maxParticles = 24;
                var dEm = dustPs.emission;
                dEm.rateOverTime = 0f;
                dEm.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });
                var dShape = dustPs.shape;
                dShape.shapeType = ParticleSystemShapeType.Circle;
                dShape.radius = 1.1f;
                var dPr = dustPs.GetComponent<ParticleSystemRenderer>();
                dPr.sharedMaterial = dustMat ? dustMat : pal.IceBlueScale;
                dPr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                weightComp.landImpactParticles = dustPs;

                weights[wi] = weightComp;
            }
            sb.AppendLine($"Taiyi Arena Weights (x3): {(weightPrefab ? "loaded formal prefab '太仪考场_阶梯青铜砝码.prefab'" : "whitebox fallback")}.");

            // 5. 3 Foreground Trapezoidal Ice-Blue Counterweight Pedestals
            var pedestalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabTaiyiPedestal);
            Mesh frustumMesh = pedestalPrefab ? null : BuildAndSaveFrustumMesh(PedestalFrustumMeshPath, "V3_PedestalFrustumMesh", 2.48f, 2.04f, 0.82f);
            var pedOffsets = new (string name, Vector3 lpos)[]
            {
                ("配重台_左前", new Vector3(5.2f, 0f, -8.8f)),
                ("配重台_正前", new Vector3(9.2f, 0f,  0.0f)),
                ("配重台_右前", new Vector3(5.2f, 0f,  8.8f)),
            };
            var pedestals = new TaiyiCounterweightPedestal[pedOffsets.Length];
            var weightLatchClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/TaiyiWeightLatch.wav");
            if (!weightLatchClip) throw new InvalidOperationException("缺少太仪砝码归位音效。");

            for (int pi = 0; pi < pedOffsets.Length; pi++)
            {
                var p = pedOffsets[pi];
                var pedGo = new GameObject(p.name);
                pedGo.transform.SetParent(zone, false);
                pedGo.transform.position = WPos(p.lpos.x, 0f, p.lpos.z);
                pedGo.transform.rotation = Quaternion.Euler(0f, arenaYaw, 0f);

                float seatLocalY = 1.56f;
                Renderer glowRingRenderer = null;

                if (pedestalPrefab)
                {
                    var pInst = PrefabUtility.InstantiatePrefab(pedestalPrefab, pedGo.transform) as GameObject;
                    if (pInst)
                    {
                        pInst.name = p.name + "_精模视觉";
                        pInst.transform.localPosition = Vector3.zero;
                        pInst.transform.localRotation = Quaternion.identity;
                        pInst.transform.localScale = Vector3.one;
                        StripVisualOnlyPrefabComponents(pInst, stripColliders: true);
                        float measuredH = GroundVisualToLocalY(pInst.transform, pedGo.transform, 0f);
                        if (measuredH > 0.6f && measuredH < 2.6f)
                            seatLocalY = measuredH;
                    }

                    // Solid pedestal body collider so player walks cleanly around the pedestal
                    var pedCol = pedGo.AddComponent<BoxCollider>();
                    pedCol.center = new Vector3(0f, seatLocalY * 0.5f, 0f);
                    pedCol.size = new Vector3(2.60f, seatLocalY, 2.60f);

                    // Crisp glowing ice-blue lock ring collar fitted snugly under platen lip for dynamic idle/seated emission feedback
                    var ringGo = MakeBox(pedGo.transform, p.name + "_冰蓝光环",
                        WPos(p.lpos.x, Mathf.Max(0.4f, seatLocalY - 0.16f), p.lpos.z),
                        new Vector3(1.86f, 0.075f, 1.86f), pal.IceBlueScale, arenaYaw, false);
                    glowRingRenderer = ringGo.GetComponent<Renderer>();
                }
                else
                {
                    MakeBox(pedGo.transform, p.name + "_石底座", WPos(p.lpos.x, 0.14f, p.lpos.z), new Vector3(2.85f, 0.28f, 2.85f), pal.DarkSlate, arenaYaw);

                    var frustumGo = new GameObject(p.name + "_梯形石台身");
                    frustumGo.transform.SetParent(pedGo.transform, false);
                    frustumGo.transform.position = WPos(p.lpos.x, 0.28f, p.lpos.z);
                    frustumGo.transform.rotation = Quaternion.Euler(0f, arenaYaw, 0f);
                    frustumGo.AddComponent<MeshFilter>().sharedMesh = frustumMesh;
                    frustumGo.AddComponent<MeshRenderer>().sharedMaterial = pal.DarkSlate;
                    var fCol = frustumGo.AddComponent<BoxCollider>();
                    fCol.center = new Vector3(0f, 0.41f, 0f);
                    fCol.size = new Vector3(2.3f, 0.82f, 2.3f);

                    // 4 Vertical bronze center clasps hugging the 4 trapezoidal slopes
                    MakeBox(pedGo.transform, p.name + "_铜扣_前", WPos(p.lpos.x + 1.13f, 0.68f, p.lpos.z), new Vector3(0.16f, 0.80f, 0.46f), pal.Bronze, arenaYaw, false);
                    MakeBox(pedGo.transform, p.name + "_铜扣_后", WPos(p.lpos.x - 1.13f, 0.68f, p.lpos.z), new Vector3(0.16f, 0.80f, 0.46f), pal.Bronze, arenaYaw, false);
                    MakeBox(pedGo.transform, p.name + "_铜扣_左", WPos(p.lpos.x, 0.68f, p.lpos.z - 1.13f), new Vector3(0.46f, 0.80f, 0.16f), pal.Bronze, arenaYaw, false);
                    MakeBox(pedGo.transform, p.name + "_铜扣_右", WPos(p.lpos.x, 0.68f, p.lpos.z + 1.13f), new Vector3(0.46f, 0.80f, 0.16f), pal.Bronze, arenaYaw, false);

                    // Bright glowing ice-blue light collar + dark vertical graduation tick bars
                    var ringGo = MakeBox(pedGo.transform, p.name + "_冰蓝光环", WPos(p.lpos.x, 1.18f, p.lpos.z), new Vector3(2.14f, 0.16f, 2.14f), pal.IceBlueScale, arenaYaw, false);
                    glowRingRenderer = ringGo.GetComponent<Renderer>();
                    for (int ti = -2; ti <= 2; ti++)
                    {
                        float offset = ti * 0.34f;
                        MakeBox(pedGo.transform, $"{p.name}_刻度条_前_{ti}", WPos(p.lpos.x + 1.08f, 1.18f, p.lpos.z + offset), new Vector3(0.03f, 0.17f, 0.05f), pal.DarkSlate, arenaYaw, false);
                        MakeBox(pedGo.transform, $"{p.name}_刻度条_左_{ti}", WPos(p.lpos.x + offset, 1.18f, p.lpos.z - 1.08f), new Vector3(0.05f, 0.17f, 0.03f), pal.DarkSlate, arenaYaw, false);
                        MakeBox(pedGo.transform, $"{p.name}_刻度条_右_{ti}", WPos(p.lpos.x + offset, 1.18f, p.lpos.z + 1.08f), new Vector3(0.05f, 0.17f, 0.03f), pal.DarkSlate, arenaYaw, false);
                    }

                    // 2-Tier Bronze Top Platen
                    MakeBox(pedGo.transform, p.name + "_铜承盘下", WPos(p.lpos.x, 1.33f, p.lpos.z), new Vector3(1.96f, 0.14f, 1.96f), pal.Bronze, arenaYaw);
                    MakeBox(pedGo.transform, p.name + "_铜承盘顶", WPos(p.lpos.x, 1.48f, p.lpos.z), new Vector3(1.66f, 0.16f, 1.66f), pal.Bronze, arenaYaw);
                }

                var pedLight = AddWarmLight(pedGo.transform, p.name + "_冰蓝台光", WPos(p.lpos.x, seatLocalY + 0.54f, p.lpos.z), new Color(0.58f, 0.94f, 1.0f), 6.5f, 1.6f);

                var seatAnchor = new GameObject(p.name + "_落座锚点").transform;
                seatAnchor.SetParent(pedGo.transform, false);
                seatAnchor.localPosition = new Vector3(0f, seatLocalY, 0f);
                seatAnchor.localRotation = Quaternion.identity;

                var pedComp = pedGo.AddComponent<TaiyiCounterweightPedestal>();
                pedComp.pedestalIndex = pi;
                pedComp.latchClip = weightLatchClip;
                pedComp.seatAnchor = seatAnchor;
                pedComp.fallbackAnchorHeight = seatLocalY;
                pedComp.glowRingRenderer = glowRingRenderer;
                pedComp.pedestalLight = pedLight;
                var sparkMat = AssetDatabase.LoadAssetAtPath<Material>(TaiyiBossSetupBuilder.VfxMatDir + "/SparkParticle.mat");
                var seatFxGo = new GameObject(p.name + "_落座光环粒子");
                seatFxGo.transform.SetParent(pedGo.transform, false);
                seatFxGo.transform.localPosition = new Vector3(0f, seatLocalY + 0.08f, 0f);
                var seatPs = seatFxGo.AddComponent<ParticleSystem>();
                var sMain = seatPs.main;
                sMain.playOnAwake = false;
                sMain.loop = false;
                sMain.startLifetime = 0.9f;
                sMain.startSpeed = 3.2f;
                sMain.startSize = 0.25f;
                sMain.startColor = new Color(0.38f, 0.95f, 1.0f, 1f);
                sMain.maxParticles = 32;
                var sEm = seatPs.emission;
                sEm.rateOverTime = 0f;
                sEm.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
                var sShape = seatPs.shape;
                sShape.shapeType = ParticleSystemShapeType.Circle;
                sShape.radius = 1.0f;
                var sPr = seatPs.GetComponent<ParticleSystemRenderer>();
                sPr.sharedMaterial = sparkMat ? sparkMat : pal.IceBlueScale;
                sPr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pedComp.seatBurstParticles = seatPs;
                pedestals[pi] = pedComp;
            }
            sb.AppendLine($"Taiyi Arena Pedestals (x3): {(pedestalPrefab ? "loaded formal prefab '太仪考场_梯形冰蓝配重台.prefab'" : "whitebox fallback")}.");

            // 6. Real Wired Boss 【BOSS_太仪负衡偶】 (太一负衡偶_首领预制体.prefab, active & wired to TaiyiBossArenaController)
            var bossController = PlaceTaiyiRealBoss(zone, arenaRoot, pal, arenaYaw, sb);

            arenaController.boss = bossController;
            arenaController.weights = weights;
            arenaController.pedestals = pedestals;
            arenaController.safeDropPoints = safeDropPoints;
            if (bossController) bossController.arenaController = arenaController;
            arenaController.BindReferences();
            sb.AppendLine($"Wired TaiyiBossArenaController: boss={(bossController ? bossController.name : "NULL")}, weights={weights.Length}, pedestals={pedestals.Length}, safeDropPoints={safeDropPoints.Length}, arenaFloorY={arenaController.arenaFloorY:F2}.");

            AddWarmLight(zone, "考场大坪主照明", WPos(0f, 17.5f, 0f), new Color(0.95f, 0.90f, 0.84f), 54f, 3.6f);
            AddWarmLight(zone, "BOSS正面冷暖聚焦光", WPos(-3.5f, 7.2f, 0f), new Color(1.0f, 0.78f, 0.54f), 28f, 3.0f);
            AddWarmLight(zone, "BOSS背渊冷调轮廓光", WPos(-15.5f, 6.8f, 0f), new Color(0.46f, 0.78f, 1.0f), 26f, 4.2f);

            // Entrance ceremonial bronze braziers framing the Boss courtyard mouth
            foreach (float bSide in new[] { -12.2f, 12.2f })
            {
                Vector3 bPos = WPos(12.6f, 0f, bSide);
                PlacePrefabGrounded(PrefabTripod, zone, bSide < 0 ? "考场门阙_南铜火鼎" : "考场门阙_北铜火鼎", bPos, arenaYaw, Vector3.one * 1.15f, true);
                AddWarmLight(zone, bSide < 0 ? "南铜鼎暖光" : "北铜鼎暖光", bPos + Vector3.up * 1.85f, new Color(1.0f, 0.58f, 0.22f), 14f, 2.8f);
            }

            // 7. Rear Low Balustrade with completely open mountain gorge vista behind Boss
            BuildStoneBalustradeRun(zone, pal, "考场背渊低栏_中", WPos(-17.0f, 0f, -10.0f), WPos(-17.0f, 0f,  10.0f));
            BuildStoneBalustradeRun(zone, pal, "考场背渊低栏_左斜", WPos(-14.0f, 0f, -15.5f), WPos(-17.0f, 0f, -10.0f));
            BuildStoneBalustradeRun(zone, pal, "考场背渊低栏_右斜", WPos(-17.0f, 0f,  10.0f), WPos(-14.0f, 0f,  15.5f));

            // Distant Chapter 3 landmark 【第一量天阁】
            var towerBase = new Vector3(-28.0f, 12.0f, 145.0f);
            MakeBox(zone, "远景_第一量天阁_一层", towerBase + new Vector3(0f, 7.0f, 0f), new Vector3(15.0f, 14.0f, 15.0f), pal.DistantTower, 0f, false);
            MakeBox(zone, "远景_第一量天阁_二层", towerBase + new Vector3(0f, 21.0f, 0f), new Vector3(11.0f, 14.0f, 11.0f), pal.DistantTower, 0f, false);
            MakeBox(zone, "远景_第一量天阁_三层", towerBase + new Vector3(0f, 35.0f, 0f), new Vector3(7.6f, 14.0f, 7.6f), pal.DistantTower, 0f, false);
            MakeBox(zone, "远景_第一量天阁_顶浑仪铜冠", towerBase + new Vector3(0f, 46.0f, 0f), new Vector3(4.8f, 8.0f, 4.8f), pal.BronzeGlow, 0f, false);
            AddWarmLight(zone, "第一量天阁远景烽光", towerBase + new Vector3(0f, 48.0f, 0f), new Color(1.0f, 0.78f, 0.45f), 60f, 4.5f);

            sb.AppendLine("Built Zone 4 (V8): Concept-Art Octagonal Boss Exam Arena w/ Patina Bronze Pavilions, 3 Chain Weights, 3 Trapezoidal Pedestals & 6.0m TaiyiFuhengOu Boss.");
        }

        static void DrawOctagonScaleLoop(Transform parent, Palette pal, string prefix, Transform arenaRoot, float radius, float thickness, float yLocal, int ticksPerEdge, float tickLen)
        {
            Vector3 WPos(float lx, float ly, float lz) => arenaRoot.TransformPoint(new Vector3(lx, ly, lz));
            float arenaYaw = arenaRoot.eulerAngles.y;

            for (int k = 0; k < 8; k++)
            {
                float a0 = (22.5f + k * 45f) * Mathf.Deg2Rad;
                float a1 = (22.5f + ((k + 1) % 8) * 45f) * Mathf.Deg2Rad;
                Vector2 v0 = new Vector2(Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius);
                Vector2 v1 = new Vector2(Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius);
                Vector2 edge = v1 - v0;
                float edgeLen = edge.magnitude;
                Vector2 mid = (v0 + v1) * 0.5f;
                Vector2 inward = (-mid).normalized;
                float edgeYaw = arenaYaw - Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg;

                MakeBox(parent, $"{prefix}_边_{k}", WPos(mid.x, yLocal, mid.y),
                    new Vector3(edgeLen + thickness * 0.45f, 0.022f, thickness), pal.IceBlueScale, edgeYaw, false);

                float tickYaw = arenaYaw - Mathf.Atan2(inward.y, inward.x) * Mathf.Rad2Deg;
                for (int ti = 1; ti <= ticksPerEdge; ti++)
                {
                    float u = (float)ti / (ticksPerEdge + 1);
                    Vector2 p = Vector2.Lerp(v0, v1, u);
                    float len = (ti % 3 == 0) ? tickLen : tickLen * 0.65f;
                    Vector2 tc = p + inward * (len * 0.5f + thickness * 0.35f);
                    MakeBox(parent, $"{prefix}_刻度_{k}_{ti}", WPos(tc.x, yLocal, tc.y),
                        new Vector3(len, 0.020f, 0.075f), pal.IceBlueScale, tickYaw, false);
                }
            }
        }

        static void BuildExamColonnadePavilion(Transform parent, Palette pal, string name, Vector3 center, float yawDeg, float sideSign)
        {
            // sideSign = -1 for screen-left (-Z), +1 for screen-right (+Z). Inward points toward -sideSign.
            float inward = -sideSign;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            var t = go.transform;
            Vector3 P(float lx, float ly, float lz) => t.TransformPoint(new Vector3(lx, ly, lz));

            // Stepped stone foundation
            MakeBox(t, "廊亭_石台基", P(0f, 0.36f, sideSign * 0.5f), new Vector3(17.2f, 0.72f, 3.8f), pal.ArenaBasaltFloor, yawDeg);

            var pillarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabTaiyiPillar);
            float[] xs = { -6.9f, -2.3f, 2.3f, 6.9f };
            for (int i = 0; i < xs.Length; i++)
            {
                if (pillarPrefab)
                {
                    var pInst = PrefabUtility.InstantiatePrefab(pillarPrefab, t) as GameObject;
                    if (pInst)
                    {
                        pInst.name = $"廊亭_铜绿云雷仪柱_{i}";
                        pInst.transform.position = P(xs[i], 0.72f, 0f);
                        pInst.transform.rotation = Quaternion.Euler(0f, yawDeg + (inward > 0f ? 0f : 180f), 0f);
                        pInst.transform.localScale = new Vector3(1f, 0.92f, 1f);
                        StripVisualOnlyPrefabComponents(pInst, stripColliders: true);
                        var shaftCol = pInst.AddComponent<CapsuleCollider>();
                        shaftCol.center = new Vector3(0f, 5.2f, 0f);
                        shaftCol.radius = 0.72f;
                        shaftCol.height = 10.4f;
                    }
                }
                else
                {
                    // Two-step stone column plinth + patina-bronze pillar + 3 raised bronze relief collars
                    MakeBox(t, $"廊亭_柱础_{i}", P(xs[i], 0.92f, 0f), new Vector3(1.55f, 0.42f, 1.55f), pal.DarkSlate, yawDeg, false);
                    MakeCylinder(t, $"廊亭_铜绿巨柱_{i}", P(xs[i], 5.85f, 0f), 0.62f, 9.6f, pal.PatinaBronze, true);
                    MakeCylinder(t, $"廊亭_底金铜箍_{i}", P(xs[i], 1.32f, 0f), 0.69f, 0.38f, pal.Bronze, false);
                    MakeCylinder(t, $"廊亭_浮雕铜箍_{i}", P(xs[i], 3.25f, 0f), 0.68f, 0.92f, pal.Bronze, false);
                    MakeCylinder(t, $"廊亭_顶金铜箍_{i}", P(xs[i], 8.95f, 0f), 0.68f, 0.52f, pal.Bronze, false);

                    // Layered Dougong timber bracket cluster cantilevering inward toward arena center
                    MakeBox(t, $"廊亭_斗拱底坐_{i}", P(xs[i], 9.75f, inward * 0.35f), new Vector3(0.95f, 0.45f, 1.75f), pal.Timber, yawDeg, false);
                    MakeBox(t, $"廊亭_斗拱二挑_{i}", P(xs[i], 10.35f, inward * 0.75f), new Vector3(0.85f, 0.42f, 2.45f), pal.Timber, yawDeg, false);
                    MakeBox(t, $"廊亭_斗拱三挑_{i}", P(xs[i], 11.00f, inward * 1.15f), new Vector3(0.75f, 0.38f, 3.05f), pal.Timber, yawDeg, false);
                    MakeBox(t, $"廊亭_挑梁铜端_{i}", P(xs[i], 11.00f, inward * 2.65f), new Vector3(0.68f, 0.30f, 0.24f), pal.Bronze, yawDeg, false);
                }
            }

            // Longitudinal Dougong lintels & beams
            MakeBox(t, "廊亭_下额枋", P(0f, 9.85f, 0f), new Vector3(16.4f, 0.68f, 0.85f), pal.Timber, yawDeg, false);
            MakeBox(t, "廊亭_上檐枋", P(0f, 11.15f, inward * 0.45f), new Vector3(17.0f, 0.65f, 0.95f), pal.Timber, yawDeg, false);

            // Recessed dark timber & slate coffered outer back wall behind the columns
            float wallZ = sideSign * 2.05f;
            MakeBox(t, "廊亭_外背格壁", P(0f, 5.4f, wallZ), new Vector3(16.2f, 9.4f, 0.32f), pal.DarkSlate, yawDeg);
            for (int mi = -3; mi <= 3; mi++)
                MakeBox(t, $"廊亭_格壁木棂_{mi}", P(mi * 2.3f, 5.4f, wallZ + inward * 0.14f), new Vector3(0.28f, 9.2f, 0.22f), pal.Timber, yawDeg, false);
            MakeBox(t, "廊亭_格壁腰枋", P(0f, 5.2f, wallZ + inward * 0.14f), new Vector3(16.0f, 0.32f, 0.22f), pal.Timber, yawDeg, false);
            MakeBox(t, "廊亭_格壁顶枋", P(0f, 8.8f, wallZ + inward * 0.14f), new Vector3(16.0f, 0.42f, 0.24f), pal.Timber, yawDeg, false);

            // Exposed rafter tails & sweeping inward-sloped double slate roof eaves
            for (int ri = -4; ri <= 4; ri++)
            {
                var rafter = MakeBox(t, $"廊亭_椽子_{ri}", P(ri * 2.0f, 11.95f, inward * 0.75f), new Vector3(0.22f, 0.24f, 5.4f), pal.Timber, yawDeg, false);
                rafter.transform.Rotate(Vector3.right * (inward * 18f), Space.Self);
            }
            var lowerEave = MakeBox(t, "廊亭_重檐下挑", P(0f, 11.85f, inward * 1.15f), new Vector3(18.2f, 0.38f, 4.4f), pal.DarkSlate, yawDeg, false);
            lowerEave.transform.Rotate(Vector3.right * (inward * 15f), Space.Self);

            var upperRoof = MakeBox(t, "廊亭_重檐瓦顶", P(0f, 13.05f, inward * 0.55f), new Vector3(18.8f, 0.55f, 5.6f), pal.DarkSlate, yawDeg);
            upperRoof.transform.Rotate(Vector3.right * (inward * 17f), Space.Self);
            MakeBox(t, "廊亭_飞檐正脊", P(0f, 13.88f, sideSign * 0.95f), new Vector3(19.0f, 0.45f, 0.52f), pal.Timber, yawDeg, false);
            MakeBox(t, "廊亭_正脊铜饰", P(0f, 14.12f, sideSign * 0.95f), new Vector3(18.6f, 0.16f, 0.32f), pal.Bronze, yawDeg, false);
        }

        static TaiyiBossController PlaceTaiyiRealBoss(Transform zone, Transform arenaRoot, Palette pal, float arenaYaw, StringBuilder sb)
        {
            Vector3 groundPos = arenaRoot.TransformPoint(new Vector3(-10.5f, 0f, 0f));

            // 1. Primary path: instantiate wired combat Boss prefab ACTIVE (太一负衡偶_首领预制体.prefab)
            var bossPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabTaiyiBoss);
            if (bossPrefab)
            {
                var inst = PrefabUtility.InstantiatePrefab(bossPrefab, arenaRoot) as GameObject;
                if (inst)
                {
                    inst.name = "BOSS_太仪负衡偶";
                    inst.transform.localPosition = new Vector3(-10.5f, 0.04f, 0f);
                    // Prefab forward is +Z -> local +90Y aims +X straight down the funnel toward Basket B
                    inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    inst.SetActive(true);

                    var bossCtrl = inst.GetComponent<TaiyiBossController>();
                    if (bossCtrl && bossCtrl.slamTelegraphObject)
                    {
                        var telMr = bossCtrl.slamTelegraphObject.GetComponent<MeshRenderer>();
                        if (telMr && !telMr.sharedMaterial)
                            telMr.sharedMaterial = pal.EnemyMarker;
                    }

                    // Ensure no renderer on Boss prefab carries a null material (preserves Shader Audit 0/0/0)
                    var mat = EnsureTaiyiPbrMaterial(sb);
                    foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!r) continue;
                        var mats = r.sharedMaterials;
                        bool changed = false;
                        for (int m = 0; m < mats.Length; m++)
                        {
                            if (!mats[m])
                            {
                                mats[m] = (bossCtrl && bossCtrl.slamTelegraphObject && r.gameObject == bossCtrl.slamTelegraphObject)
                                    ? pal.EnemyMarker
                                    : mat;
                                changed = true;
                            }
                        }
                        if (changed) r.sharedMaterials = mats;
                    }

                    // Log grounded height for QA metrics without overriding prefab-authored scale/hitZones
                    var skinnedOrMeshRenderers = inst.GetComponentsInChildren<Renderer>(false);
                    if (skinnedOrMeshRenderers.Length > 0)
                    {
                        Bounds b = skinnedOrMeshRenderers[0].bounds;
                        for (int i = 1; i < skinnedOrMeshRenderers.Length; i++) b.Encapsulate(skinnedOrMeshRenderers[i].bounds);
                        sb.AppendLine($"Instantiated active combat Boss prefab '{PrefabTaiyiBoss}': scale={inst.transform.localScale.x:F2}, worldH={b.size.y:F2}m, minY={b.min.y:F2}, facing=+X funnel.");
                    }

                    AddWarmLight(zone, "BOSS_胸口浑天仪红光", arenaRoot.TransformPoint(new Vector3(-9.2f, 3.6f, 0f)),
                        new Color(1.0f, 0.34f, 0.12f), 10.5f, 3.2f);
                    return bossCtrl;
                }
            }

            // 2. Fallback: raw FBX if combat prefab missing
            var fallbackMat = EnsureTaiyiPbrMaterial(sb);
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(TaiyiFbxPath);
            if (fbx != null)
            {
                var inst = PrefabUtility.InstantiatePrefab(fbx, arenaRoot) as GameObject;
                if (inst != null)
                {
                    inst.name = "BOSS_太仪负衡偶";
                    inst.transform.localPosition = new Vector3(-10.5f, 0f, 0f);
                    inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    inst.transform.localScale = Vector3.one;

                    foreach (var rb in inst.GetComponentsInChildren<Rigidbody>(true))
                        UnityEngine.Object.DestroyImmediate(rb);
                    foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                        UnityEngine.Object.DestroyImmediate(col);
                    foreach (var mb in inst.GetComponentsInChildren<MonoBehaviour>(true))
                        if (mb) UnityEngine.Object.DestroyImmediate(mb);

                    var renderers = inst.GetComponentsInChildren<Renderer>(true);
                    if (fallbackMat != null)
                    {
                        foreach (var r in renderers)
                        {
                            var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                            for (int m = 0; m < mats.Length; m++) mats[m] = fallbackMat;
                            r.sharedMaterials = mats;
                        }
                    }

                    if (renderers.Length > 0)
                    {
                        Bounds b = renderers[0].bounds;
                        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                        float h = b.size.y;
                        float scale = h > 0.1f ? Mathf.Clamp(6.0f / h, 1.5f, 5.0f) : 3.0f;
                        inst.transform.localScale = Vector3.one * scale;

                        Bounds bScaled = renderers[0].bounds;
                        for (int i = 1; i < renderers.Length; i++) bScaled.Encapsulate(renderers[i].bounds);
                        inst.transform.position += new Vector3(0f, arenaRoot.position.y - bScaled.min.y, 0f);
                        sb.AppendLine($"WARN: Combat Boss prefab missing; fell back to raw FBX '{TaiyiFbxPath}' (worldH={bScaled.size.y:F2}m).");
                    }

                    AddWarmLight(zone, "BOSS_胸口浑天仪红光", arenaRoot.TransformPoint(new Vector3(-9.2f, 3.6f, 0f)),
                        new Color(1.0f, 0.34f, 0.12f), 10.5f, 3.2f);
                    return null;
                }
            }

            // Geometric fallback only if both prefab & FBX are missing
            sb.AppendLine("WARN: Both Taiyi Boss prefab & FBX missing; falling back to placeholder Boss silhouette.");
            var bossRoot = new GameObject("BOSS_太仪负衡偶_占位");
            bossRoot.transform.SetParent(zone, false);
            bossRoot.transform.position = groundPos;
            bossRoot.transform.rotation = Quaternion.Euler(0f, arenaYaw, 0f);
            var bT = bossRoot.transform;
            Vector3 BPos(float lx, float ly, float lz) => bT.TransformPoint(new Vector3(lx, ly, lz));
            MakeBox(bT, "BOSS_青铜躯干", BPos(0f, 3.6f, 0f), new Vector3(1.8f, 3.2f, 2.6f), pal.BossBronze, arenaYaw, false);
            MakeBox(bT, "BOSS_肩负大衡梁", BPos(0f, 5.2f, 0f), new Vector3(0.55f, 0.45f, 7.6f), pal.Bronze, arenaYaw, false);
            return null;
        }

        static void StripVisualOnlyPrefabComponents(GameObject go, bool stripColliders)
        {
            if (!go) return;
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true))
                if (rb) UnityEngine.Object.DestroyImmediate(rb);
            if (stripColliders)
            {
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    if (col) UnityEngine.Object.DestroyImmediate(col);
            }
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb) UnityEngine.Object.DestroyImmediate(mb);
        }

        static float GroundVisualToLocalY(Transform visual, Transform referenceParent, float targetLocalY)
        {
            if (!visual || !referenceParent) return 0f;
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return 0f;
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            float targetWorldY = referenceParent.TransformPoint(new Vector3(0f, targetLocalY, 0f)).y;
            visual.position += new Vector3(0f, targetWorldY - b.min.y, 0f);
            return b.size.y;
        }

        // ==================================================================
        // Layer 1, Layer 2 & Layer 3 Enemy Formations (Design-Aligned V8.1)
        // ==================================================================
        static void PlaceAllEnemyFormations(Scene scene, Transform parent, Palette pal, StringBuilder sb)
        {
            var root = CreateZoneRoot(parent, "V3_05_全层残机偶敌军布防");
            GetFunnelFrame(out Vector2 axis, out _, out _);
            float YawForForward(Vector2 dirXZ) => Mathf.Atan2(dirXZ.x, dirXZ.y) * Mathf.Rad2Deg;
            float towardBasketBYaw = YawForForward(-axis);

            bool HasExistingRoofEnemyPost(string buildingName, string postName)
            {
                foreach (var rgo in scene.GetRootGameObjects())
                {
                    if (rgo.name == WhiteboxRootName) continue;
                    foreach (var tr in rgo.GetComponentsInChildren<Transform>(true))
                    {
                        if (tr.name != buildingName) continue;
                        foreach (var child in tr.GetComponentsInChildren<Transform>(true))
                        {
                            if (!child.gameObject.activeInHierarchy) continue;
                            if (child.name == postName || child.GetComponent<NarutoVR.SealCombat.Enemies.EnemyController>() != null)
                                return true;
                        }
                    }
                }
                return false;
            }

            Vector3 ResolveWorkshopRoofSpot(string buildingName, Vector3 localOffset, Vector3 fallbackWorld)
            {
                foreach (var rgo in scene.GetRootGameObjects())
                {
                    if (rgo.name == WhiteboxRootName) continue;
                    foreach (var tr in rgo.GetComponentsInChildren<Transform>(true))
                    {
                        if (tr.name != buildingName) continue;
                        Vector3 probe = tr.TransformPoint(localOffset) + Vector3.up * 2.5f;
                        var cols = tr.GetComponentsInChildren<Collider>(true);
                        float bestY = float.NegativeInfinity;
                        var ray = new Ray(probe, Vector3.down);
                        foreach (var c in cols)
                        {
                            if (!c || c.isTrigger) continue;
                            if (c.GetComponentInParent<NarutoVR.SealCombat.Enemies.EnemyController>() != null ||
                                c.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() != null)
                                continue;
                            if (c.Raycast(ray, out RaycastHit hit, 5.0f) && hit.point.y > bestY)
                                bestY = hit.point.y;
                        }
                        if (bestY > float.NegativeInfinity)
                            return new Vector3(probe.x, bestY, probe.z);

                        var rends = tr.GetComponentsInChildren<Renderer>(true);
                        if (rends.Length > 0)
                        {
                            Bounds b = rends[0].bounds;
                            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                            return new Vector3(probe.x, b.max.y, probe.z);
                        }
                    }
                }
                return fallbackWorld;
            }

            // Layer 1 (+80m Altar Battleground): 2 melee CanJiOu + 1 ranged ZhiHuoCanJi
            PlaceEnemyStandIn(root, pal, "上层祭坛_残机偶_甲", PrefabCanJiOu, new Vector3(-14.0f, 80.0f, 40.5f),  15f);
            PlaceEnemyStandIn(root, pal, "上层祭坛_残机偶_乙", PrefabCanJiOu, new Vector3( -6.5f, 80.0f, 34.0f), -25f);
            PlaceEnemyStandIn(root, pal, "上层祭坛_掷火残机",  PrefabZhiHuo,  new Vector3(-11.0f, 80.0f, 27.5f),   8f);

            // Layer 2 (0m Workshop Battleground): 1 Summoner Elite Commander + 2 Rooftop Ranged Shooters
            var elitePos = new Vector3(23.5f, 0.0f, 52.0f);
            float eliteYaw = YawForForward(new Vector2(30.6f, 36.5f) - new Vector2(elitePos.x, elitePos.z));
            PlaceEnemyStandIn(root, pal, "精英指挥残机_召唤者", PrefabCanJiOu, elitePos, eliteYaw, 1.38f);
            AddWarmLight(root, "精英指挥残机_召唤金光", elitePos + new Vector3(0f, 2.8f, 0f), new Color(1.0f, 0.68f, 0.25f), 7.5f, 2.4f);

            Vector2 courtyardCenterXZ = new Vector2(22.5f, 51.0f);
            Vector3 forgeRoofPos = new Vector3(11.50f, 4.46f, 44.42f);
            if (!HasExistingRoofEnemyPost("F1 · 锻造房", "ForgeRoofPost"))
            {
                forgeRoofPos = ResolveWorkshopRoofSpot("F1 · 锻造房", new Vector3(0f, 4.463f, -0.90f), forgeRoofPos);
                float forgeYaw = YawForForward(courtyardCenterXZ - new Vector2(forgeRoofPos.x, forgeRoofPos.z));
                PlaceEnemyStandIn(root, pal, "掷火残机_锻造房顶", PrefabZhiHuo, forgeRoofPos, forgeYaw);
            }
            else
            {
                sb.AppendLine("Preserved existing grounded rooftop enemy post: F1 · 锻造房/ForgeRoofPost (skipped duplicate stand-in).");
            }

            Vector3 shedRoofPos = new Vector3(10.48f, 2.69f, 55.87f);
            if (!HasExistingRoofEnemyPost("F2 · 炭棚", "ShedRoofPost"))
            {
                shedRoofPos = ResolveWorkshopRoofSpot("F2 · 炭棚", new Vector3(0f, 2.691f, -0.90f), shedRoofPos);
                float shedYaw = YawForForward(courtyardCenterXZ - new Vector2(shedRoofPos.x, shedRoofPos.z));
                PlaceEnemyStandIn(root, pal, "掷火残机_炭棚房顶", PrefabZhiHuo, shedRoofPos, shedYaw);
            }
            else
            {
                sb.AppendLine("Preserved existing grounded rooftop enemy post: F2 · 炭棚/ShedRoofPost (skipped duplicate stand-in).");
            }

            // Layer 3 (-80m Slimmed Funnel Neck): 1 front Melee + 1 rear Ranged (caves kept clean for exploration)
            Vector3 neckMeleePos = FunnelWorldPos(0.28f, 0.0f, ValleyFloorY);
            Vector3 neckRangedPos = FunnelWorldPos(0.54f, 0.0f, ValleyFloorY);
            PlaceEnemyStandIn(root, pal, "残机偶_漏斗前段近战",   PrefabCanJiOu, neckMeleePos,  towardBasketBYaw);
            PlaceEnemyStandIn(root, pal, "掷火残机_漏斗后段远程", PrefabZhiHuo,  neckRangedPos, towardBasketBYaw);

            root.gameObject.SetActive(false);
            sb.AppendLine($"Enemy Formations (deactivated for live testing): Layer1=3, Layer2 Elite={elitePos:F2} (scale=1.38) + Existing Roof1/Roof2, Layer3 Neck Melee={neckMeleePos:F2} + Ranged={neckRangedPos:F2}.");
        }

        // ==================================================================
        // Procedural V8 Elongated Slim Funnel + Caves + Octagon/Frustum Meshes
        // ==================================================================
        static Mesh BuildAndSaveFunnelMesh(string assetPath, string meshName, bool floorOnly, StringBuilder sb)
        {
            const float minX = -22.0f, maxX = 100.0f;
            const float minZ =  10.0f, maxZ =  82.0f;
            const float step = 1.0f;
            int nx = Mathf.RoundToInt((maxX - minX) / step) + 1;
            int nz = Mathf.RoundToInt((maxZ - minZ) / step) + 1;

            var verts = new Vector3[nx * nz];
            var uvs = new Vector2[nx * nz];
            var dists = new float[nx * nz];
            var tris = new List<int>((nx - 1) * (nz - 1) * 6);

            for (int iz = 0; iz < nz; iz++)
            {
                float z = minZ + iz * step;
                for (int ix = 0; ix < nx; ix++)
                {
                    float x = minX + ix * step;
                    float dist = ComputeFunnelSignedDist(x, z);
                    float y;
                    if (floorOnly)
                    {
                        float drop = Mathf.Max(0f, dist);
                        y = ValleyFloorY + 0.01f - drop * 0.25f;
                    }
                    else
                    {
                        if (dist <= 0f)
                            y = ValleyFloorY - 0.12f;
                        else if (dist <= 1.2f)
                            y = ValleyFloorY - 0.12f - 0.55f * (dist / 1.2f);
                        else
                        {
                            float dt = Mathf.Clamp01((dist - 1.2f) / 8.5f);
                            float crag = 0.65f * Mathf.Sin(x * 0.25f + z * 0.19f) + 0.4f * Mathf.Cos(x * 0.51f - z * 0.37f);
                            y = ValleyFloorY - 0.67f - dt * dt * 16.0f + crag * dt;
                        }
                    }

                    int idx = iz * nx + ix;
                    dists[idx] = dist;
                    verts[idx] = new Vector3(x, y, z);
                    uvs[idx] = floorOnly ? new Vector2(x * 0.16f, z * 0.16f) : new Vector2(x * 0.09f, z * 0.09f);
                }
            }

            float maxAllowedDist = floorOnly ? 0.55f : 8.5f;
            for (int iz = 0; iz < nz - 1; iz++)
            {
                for (int ix = 0; ix < nx - 1; ix++)
                {
                    int i00 = iz * nx + ix;
                    int i10 = i00 + 1;
                    int i01 = i00 + nx;
                    int i11 = i01 + 1;
                    float minCornerDist = Mathf.Min(Mathf.Min(dists[i00], dists[i10]), Mathf.Min(dists[i01], dists[i11]));
                    if (minCornerDist > maxAllowedDist) continue;
                    tris.Add(i00); tris.Add(i01); tris.Add(i10);
                    tris.Add(i10); tris.Add(i01); tris.Add(i11);
                }
            }

            if (File.Exists(assetPath))
                AssetDatabase.DeleteAsset(assetPath);

            var mesh = new Mesh
            {
                name = meshName,
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            AssetDatabase.CreateAsset(mesh, assetPath);
            AssetDatabase.SaveAssets();
            sb.AppendLine($"Generated & persisted V8 Mesh '{meshName}': {verts.Length} verts, {tris.Count / 3} tris -> {assetPath}");
            return mesh;
        }

        static Mesh BuildAndSaveOctagonMesh(string assetPath, string meshName, float radius, float height)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            Vector2 OctPt(int k)
            {
                float rad = (22.5f + (k % 8) * 45f) * Mathf.Deg2Rad;
                return new Vector2(Mathf.Cos(rad) * radius, Mathf.Sin(rad) * radius);
            }

            // Top face (k = 0..7, center at 0)
            verts.Add(new Vector3(0f, height, 0f));
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int k = 0; k < 8; k++)
            {
                Vector2 p = OctPt(k);
                verts.Add(new Vector3(p.x, height, p.y));
                uvs.Add(new Vector2(0.5f + p.x / (radius * 2f), 0.5f + p.y / (radius * 2f)));
            }
            for (int k = 0; k < 8; k++)
            {
                int i0 = 1 + k;
                int i1 = 1 + ((k + 1) % 8);
                tris.Add(0); tris.Add(i1); tris.Add(i0);
            }

            // 8 Beveled side quads
            for (int k = 0; k < 8; k++)
            {
                Vector2 p0 = OctPt(k);
                Vector2 p1 = OctPt(k + 1);
                int b = verts.Count;
                verts.Add(new Vector3(p0.x, height, p0.y));
                verts.Add(new Vector3(p1.x, height, p1.y));
                verts.Add(new Vector3(p1.x, 0f,     p1.y));
                verts.Add(new Vector3(p0.x, 0f,     p0.y));
                uvs.Add(new Vector2(0f, 1f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(0f, 0f));
                tris.Add(b + 0); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b + 0); tris.Add(b + 2); tris.Add(b + 3);
            }

            if (File.Exists(assetPath))
                AssetDatabase.DeleteAsset(assetPath);
            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, assetPath);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        static Mesh BuildAndSaveFrustumMesh(string assetPath, string meshName, float bottomSize, float topSize, float height)
        {
            float hb = bottomSize * 0.5f;
            float ht = topSize * 0.5f;
            var verts = new List<Vector3>(24);
            var uvs = new List<Vector2>(24);
            var tris = new List<int>(36);

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                uvs.Add(new Vector2(0f, 1f)); uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(0f, 0f));
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            // Top (+Y), Bottom (-Y), +X, -X, +Z, -Z
            AddQuad(new Vector3(-ht, height,  ht), new Vector3( ht, height,  ht), new Vector3( ht, height, -ht), new Vector3(-ht, height, -ht));
            AddQuad(new Vector3(-hb, 0f,     -hb), new Vector3( hb, 0f,     -hb), new Vector3( hb, 0f,      hb), new Vector3(-hb, 0f,      hb));
            AddQuad(new Vector3( ht, height, -ht), new Vector3( ht, height,  ht), new Vector3( hb, 0f,      hb), new Vector3( hb, 0f,     -hb));
            AddQuad(new Vector3(-ht, height,  ht), new Vector3(-ht, height, -ht), new Vector3(-hb, 0f,     -hb), new Vector3(-hb, 0f,      hb));
            AddQuad(new Vector3( ht, height,  ht), new Vector3(-ht, height,  ht), new Vector3(-hb, 0f,      hb), new Vector3( hb, 0f,      hb));
            AddQuad(new Vector3(-ht, height, -ht), new Vector3( ht, height, -ht), new Vector3( hb, 0f,     -hb), new Vector3(-hb, 0f,     -hb));

            if (File.Exists(assetPath))
                AssetDatabase.DeleteAsset(assetPath);
            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, assetPath);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        static float FunnelHalfWidth(float t)
        {
            t = Mathf.Clamp01(t);
            if (t <= 0.10f)
            {
                float u = t / 0.10f;
                return Mathf.Lerp(7.8f, 6.6f, u * u * (3f - 2f * u));
            }
            if (t <= 0.64f)
            {
                float u = (t - 0.10f) / 0.54f;
                return Mathf.Lerp(6.6f, 7.6f, u);
            }
            float f = (t - 0.64f) / 0.36f;
            float smooth = f * f * (3f - 2f * f);
            return Mathf.Lerp(7.6f, 19.2f, smooth);
        }

        static float ComputeFunnelSignedDist(float x, float z)
        {
            GetFunnelFrame(out Vector2 axis, out Vector2 perp, out _);
            Vector2 delta = FunnelEnd - FunnelStart;
            Vector2 p = new Vector2(x, z);
            float lenSq = delta.sqrMagnitude;
            float t = lenSq > 1e-5f ? Mathf.Clamp01(Vector2.Dot(p - FunnelStart, delta) / lenSq) : 0f;
            Vector2 c = FunnelStart + delta * t;
            float dFunnel = Vector2.Distance(p, c) - FunnelHalfWidth(t);

            // Basket B Arrival Apron Lobe (under Basket B drop-off 78.72, 20.40)
            float dBasketApron = DistToEllipse(x, z, 78.5f, 21.5f, 4.8f, 4.5f);

            // Cave 1 (South SSW, t=0.32): entrance corridor + chamber staying Z >= 18.4m clear of South cliff
            Vector2 c1Mouth = FunnelStart + delta * 0.32f + perp * 5.5f;
            Vector2 c1Center = FunnelStart + delta * 0.32f + perp * 9.8f;
            float dCave1 = Mathf.Min(
                DistToCapsule2D(p, c1Mouth, c1Center, 2.85f),
                DistToOrientedEllipse(p, c1Center, axis, perp, 4.35f, 3.45f));

            // Cave 2 (North NNE, t=0.54): entrance corridor + 【封印符】 shrine chamber
            Vector2 c2Mouth = FunnelStart + delta * 0.54f - perp * 5.8f;
            Vector2 c2Center = FunnelStart + delta * 0.54f - perp * 11.4f;
            float dCave2 = Mathf.Min(
                DistToCapsule2D(p, c2Mouth, c2Center, 2.95f),
                DistToOrientedEllipse(p, c2Center, axis, perp, 4.65f, 4.10f));

            return Mathf.Min(Mathf.Min(dFunnel, dBasketApron), Mathf.Min(dCave1, dCave2));
        }

        static float DistToCapsule2D(Vector2 p, Vector2 a, Vector2 b, float radius)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            float h = lenSq > 1e-5f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
            return Vector2.Distance(p, a + ab * h) - radius;
        }

        static float DistToOrientedEllipse(Vector2 p, Vector2 center, Vector2 uAxis, Vector2 vAxis, float ru, float rv)
        {
            Vector2 d = p - center;
            float du = Vector2.Dot(d, uAxis) / ru;
            float dv = Vector2.Dot(d, vAxis) / rv;
            return (Mathf.Sqrt(du * du + dv * dv) - 1.0f) * Mathf.Min(ru, rv);
        }

        static float DistToEllipse(float px, float pz, float cx, float cz, float rx, float rz)
        {
            float dx = (px - cx) / rx;
            float dz = (pz - cz) / rz;
            float r = Mathf.Sqrt(dx * dx + dz * dz);
            return (r - 1.0f) * Mathf.Min(rx, rz);
        }

        // ==================================================================
        // Helper Utilities & Existing Geometry Handling
        // ==================================================================
        static GameObject BuildSurveyStele(Transform parent, Palette pal, string name, Vector3 groundPos, float yawDeg, float height = 2.1f)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.position = groundPos;
            holder.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            var stelePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabSurveySteleHero);
            if (stelePrefab != null)
            {
                float uniformScale = (0.35f + height) / 2.65f;
                var inst = PrefabUtility.InstantiatePrefab(stelePrefab, holder.transform) as GameObject;
                if (inst != null)
                {
                    inst.name = "司衡校石残碑_高模视觉";
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.identity;
                    inst.transform.localScale = Vector3.one * uniformScale;

                    foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                        UnityEngine.Object.DestroyImmediate(col);
                    var innerPlaque = inst.transform.Find("铜铭牌");
                    if (innerPlaque)
                        UnityEngine.Object.DestroyImmediate(innerPlaque.gameObject);
                }

                var boxCol = holder.AddComponent<BoxCollider>();
                boxCol.center = new Vector3(0f, 1.325f * uniformScale, 0f);
                boxCol.size = new Vector3(1.12f * uniformScale, 2.65f * uniformScale, 0.58f * uniformScale);

                var plaqueAnchor = new GameObject("铜铭牌");
                plaqueAnchor.transform.SetParent(holder.transform, false);
                plaqueAnchor.transform.localPosition = new Vector3(0f, 1.62f * uniformScale, 0.29f * uniformScale);
                return holder;
            }

            var plinth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plinth.name = "碑座";
            plinth.transform.SetParent(holder.transform, false);
            plinth.transform.localPosition = new Vector3(0f, 0.175f, 0f);
            plinth.transform.localScale = new Vector3(1.05f, 0.35f, 0.56f);
            plinth.GetComponent<MeshRenderer>().sharedMaterial = pal.Stone;

            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "碑身";
            body.transform.SetParent(holder.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.35f + height * 0.5f, 0f);
            body.transform.localScale = new Vector3(0.82f, height, 0.24f);
            body.GetComponent<MeshRenderer>().sharedMaterial = pal.Stone;

            var plaque = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plaque.name = "铜铭牌";
            plaque.transform.SetParent(holder.transform, false);
            plaque.transform.localPosition = new Vector3(0f, 0.35f + height * 0.56f, 0.125f);
            plaque.transform.localScale = new Vector3(0.54f, height * 0.55f, 0.04f);
            plaque.GetComponent<MeshRenderer>().sharedMaterial = pal.Bronze;
            UnityEngine.Object.DestroyImmediate(plaque.GetComponent<Collider>());
            return holder;
        }

        static void OpenPassageInExistingGroup(Scene scene, string rootPrefix, string childKeyword, Bounds openingBox, StringBuilder sb)
        {
            int disabled = 0;
            int splitCount = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.name.StartsWith(rootPrefix, StringComparison.Ordinal)) continue;
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.Contains(childKeyword)) continue;

                    Transform oldSplit = t.Find(t.name + "_SplitColliders");
                    if (oldSplit) UnityEngine.Object.DestroyImmediate(oldSplit.gameObject);

                    var splitSegments = new List<(Vector3 center, Vector3 size)>();
                    foreach (var boxCol in t.GetComponents<BoxCollider>())
                    {
                        if (!boxCol || !boxCol.enabled || !boxCol.bounds.Intersects(openingBox)) continue;
                        if (TrySplitBoxColliderAroundWorldBounds(t, boxCol, openingBox, splitSegments))
                        {
                            boxCol.enabled = false;
                            splitCount++;
                            sb.AppendLine($"Opened passage: split BoxCollider '{boxCol.center}/{boxCol.size}' on '{root.name}/{t.name}' into {splitSegments.Count} total segment(s)");
                        }
                    }
                    if (splitSegments.Count > 0)
                    {
                        var splitGo = new GameObject(t.name + "_SplitColliders");
                        splitGo.transform.SetParent(t, false);
                        foreach (var seg in splitSegments)
                        {
                            var sc = splitGo.AddComponent<BoxCollider>();
                            sc.center = seg.center;
                            sc.size = seg.size;
                        }
                    }

                    foreach (Transform sub in t.GetComponentsInChildren<Transform>(true))
                    {
                        if (sub == t) continue;
                        if (splitSegments.Count > 0 && sub.name == t.name + "_SplitColliders") continue;
                        bool hit = false;
                        var r = sub.GetComponent<Renderer>();
                        if (r && r.bounds.Intersects(openingBox)) hit = true;
                        var c = sub.GetComponent<Collider>();
                        if (c && c.bounds.Intersects(openingBox)) hit = true;
                        if (hit && sub.gameObject.activeSelf)
                        {
                            sub.gameObject.SetActive(false);
                            disabled++;
                            sb.AppendLine($"Opened passage: deactivated '{sub.name}' under '{root.name}/{t.name}'");
                        }
                    }
                }
            }
            if (disabled == 0 && splitCount == 0)
                sb.AppendLine($"Note: no match for '{rootPrefix}/{childKeyword}' in {openingBox}");
        }

        static bool TrySplitBoxColliderAroundWorldBounds(
            Transform host,
            BoxCollider col,
            Bounds worldOpening,
            List<(Vector3 center, Vector3 size)> results)
        {
            Vector3 c = worldOpening.center;
            Vector3 e = worldOpening.extents;
            float openMinX = float.PositiveInfinity, openMaxX = float.NegativeInfinity;
            float openMinZ = float.PositiveInfinity, openMaxZ = float.NegativeInfinity;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 wp = c + new Vector3(sx * e.x, sy * e.y, sz * e.z);
                Vector3 lp = host.InverseTransformPoint(wp);
                openMinX = Mathf.Min(openMinX, lp.x);
                openMaxX = Mathf.Max(openMaxX, lp.x);
                openMinZ = Mathf.Min(openMinZ, lp.z);
                openMaxZ = Mathf.Max(openMaxZ, lp.z);
            }

            Vector3 colMin = col.center - col.size * 0.5f;
            Vector3 colMax = col.center + col.size * 0.5f;
            if (openMaxX < colMin.x || openMinX > colMax.x || openMaxZ < colMin.z || openMinZ > colMax.z)
                return false;

            const float minSegmentSpan = 0.15f;
            if (col.size.x >= col.size.z)
            {
                float leftSpan = Mathf.Min(openMinX, colMax.x) - colMin.x;
                if (leftSpan >= minSegmentSpan)
                {
                    Vector3 s = col.size; s.x = leftSpan;
                    Vector3 ctr = col.center; ctr.x = colMin.x + leftSpan * 0.5f;
                    results.Add((ctr, s));
                }
                float rightStart = Mathf.Max(openMaxX, colMin.x);
                float rightSpan = colMax.x - rightStart;
                if (rightSpan >= minSegmentSpan)
                {
                    Vector3 s = col.size; s.x = rightSpan;
                    Vector3 ctr = col.center; ctr.x = rightStart + rightSpan * 0.5f;
                    results.Add((ctr, s));
                }
            }
            else
            {
                float nearSpan = Mathf.Min(openMinZ, colMax.z) - colMin.z;
                if (nearSpan >= minSegmentSpan)
                {
                    Vector3 s = col.size; s.z = nearSpan;
                    Vector3 ctr = col.center; ctr.z = colMin.z + nearSpan * 0.5f;
                    results.Add((ctr, s));
                }
                float farStart = Mathf.Max(openMaxZ, colMin.z);
                float farSpan = colMax.z - farStart;
                if (farSpan >= minSegmentSpan)
                {
                    Vector3 s = col.size; s.z = farSpan;
                    Vector3 ctr = col.center; ctr.z = farStart + farSpan * 0.5f;
                    results.Add((ctr, s));
                }
            }
            return true;
        }

        static bool OpenRailingInBounds(Scene scene, Bounds box, StringBuilder sb)
        {
            bool deactivatedWideMerged = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == WhiteboxRootName) continue;
                foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!tr.gameObject.activeSelf) continue;
                    string n = tr.name;
                    if (n.Contains("地面") || n.Contains("院坪") || n.Contains("院场") || n.Contains("崖") || n.Contains("Peaks") || n.Contains("Spire"))
                        continue;

                    Bounds b = default;
                    bool hasBounds = false;
                    var r = tr.GetComponent<Renderer>();
                    if (r) { b = r.bounds; hasBounds = true; }
                    else
                    {
                        var c = tr.GetComponent<Collider>();
                        if (c) { b = c.bounds; hasBounds = true; }
                    }
                    if (!hasBounds || !b.Intersects(box)) continue;

                    if (b.size.y < 3.4f && (b.size.x < 10.0f || b.size.z < 40.0f))
                    {
                        if (b.size.z > 20.0f) deactivatedWideMerged = true;
                        tr.gameObject.SetActive(false);
                        sb.AppendLine($"Opened Workshop East doorway: deactivated '{root.name}/{n}' bounds={b}");
                    }
                }
            }
            return deactivatedWideMerged;
        }

        static void DisableNamedChild(Scene scene, string rootPrefix, string childContains, StringBuilder sb)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.name.StartsWith(rootPrefix, StringComparison.Ordinal)) continue;
                foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                {
                    if (tr.name.Contains(childContains) && tr.gameObject.activeSelf)
                    {
                        tr.gameObject.SetActive(false);
                        sb.AppendLine($"Replaced V2 placeholder: deactivated '{root.name}/{tr.name}'");
                    }
                }
            }
        }

        static void LogExistingCliffCollisions(Scene scene, StringBuilder sb)
        {
            var bossArenaBox = new Bounds(new Vector3(FunnelEnd.x, -76.0f, FunnelEnd.y), new Vector3(38.5f, 8.0f, 38.5f));
            var valleyFlowBox = new Bounds(new Vector3(52.0f, -76.0f, 34.0f), new Vector3(54.0f, 8.0f, 32.0f));
            int bossHits = 0, valleyHits = 0;

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == WhiteboxRootName) continue;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.gameObject.activeInHierarchy) continue;
                    bool isCliff = root.name.StartsWith("崖谷", StringComparison.Ordinal);
                    bool bHit = r.bounds.Intersects(bossArenaBox);
                    bool vHit = r.bounds.Intersects(valleyFlowBox);
                    if (!isCliff && !bHit && !vHit) continue;
                    if (isCliff && bHit) bossHits++;
                    if (isCliff && vHit) valleyHits++;
                    string tag = (bHit || vHit) ? $"OVERLAP(boss={bHit},funnel={vHit})" : "CLEAR";
                    sb.AppendLine($"CLIFF_CHECK [{tag}]: '{root.name}/{r.name}' bounds={r.bounds}");
                }
            }
            sb.AppendLine($"CLIFF_CHECK Summary: bossArenaOverlaps={bossHits}, valleyFlowOverlaps={valleyHits}");
        }

        static Transform CreateZoneRoot(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static void AttachPierFace(Transform parent, string name, Vector3 position)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/PicoDressing1216/{name}.prefab");
            if (!prefab) throw new InvalidOperationException("缺少南侧台基饰面 " + name);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.localPosition = position;
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
        }

        static GameObject MakeFloorSlab(Transform parent, string name, Vector3 topCenter, Vector3 size, Material mat, float yawDeg = 0f)
        {
            Vector3 center = new Vector3(topCenter.x, topCenter.y - size.y * 0.5f, topCenter.z);
            return MakeBox(parent, name, center, size, mat, yawDeg, true);
        }

        static GameObject MakeBox(Transform parent, string name, Vector3 center, Vector3 size, Material mat, float yawDeg = 0f, bool addCollider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            go.transform.localScale = size;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr && mat) mr.sharedMaterial = mat;
            if (!addCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col) UnityEngine.Object.DestroyImmediate(col);
            }
            return go;
        }

        static GameObject MakeLocalBox(Transform parent, string name, Vector3 localCenter, Vector3 size, Material mat, float localYawDeg = 0f, bool addCollider = true)
        {
            var go = MakeBox(parent, name, Vector3.zero, size, mat, 0f, addCollider);
            go.transform.localPosition = localCenter;
            go.transform.localRotation = Quaternion.Euler(0f, localYawDeg, 0f);
            return go;
        }

        static GameObject MakeCylinder(Transform parent, string name, Vector3 center, float radius, float height, Material mat, bool addCollider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr && mat) mr.sharedMaterial = mat;
            if (!addCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col) UnityEngine.Object.DestroyImmediate(col);
            }
            return go;
        }

        static GameObject MakeLocalCylinder(Transform parent, string name, Vector3 localCenter, float radius, float height, Material mat, bool addCollider)
        {
            var go = MakeCylinder(parent, name, Vector3.zero, radius, height, mat, addCollider);
            go.transform.localPosition = localCenter;
            go.transform.localRotation = Quaternion.identity;
            return go;
        }

        static void BuildStoneBalustradeRun(Transform parent, Palette pal, string prefix, Vector3 start, Vector3 end)
        {
            Vector3 delta = end - start;
            float dist = delta.magnitude;
            if (dist < 0.5f) return;
            Vector3 mid = (start + end) * 0.5f;
            float yaw = -Mathf.Atan2(delta.z, delta.x) * Mathf.Rad2Deg;

            // Preserve exact continuous curb collider (+ protective invisible waist barrier) along the run
            var curb = MakeBox(parent, prefix + "_石槛", mid + new Vector3(0f, 0.2f, 0f), new Vector3(dist, 0.4f, 0.35f), pal.Stone, yaw, true);

            var railPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabCarvedStoneRailing);
            if (railPrefab != null)
            {
                var probe = PrefabUtility.InstantiatePrefab(railPrefab, parent) as GameObject;
                if (probe != null)
                {
                    probe.transform.position = Vector3.zero;
                    probe.transform.rotation = Quaternion.identity;
                    probe.transform.localScale = Vector3.one;
                    var rends = probe.GetComponentsInChildren<Renderer>(true);
                    Bounds b = default;
                    if (rends.Length > 0)
                    {
                        b = rends[0].bounds;
                        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                    }
                    UnityEngine.Object.DestroyImmediate(probe);

                    float nativeHeight = b.size.y;
                    bool longAlongZ = b.size.z > b.size.x;
                    float nativeSpan = longAlongZ ? b.size.z : b.size.x;
                    if (nativeHeight > 0.1f && nativeSpan > 0.2f)
                    {
                        // Hide solid curb cube renderer so carved stone balustrade sits cleanly on the deck edge
                        var curbMr = curb.GetComponent<MeshRenderer>();
                        if (curbMr) curbMr.enabled = false;

                        float targetHeight = 1.05f;
                        float uniformScale = targetHeight / nativeHeight;
                        float segSpan = nativeSpan * uniformScale;
                        int count = Mathf.Max(1, Mathf.RoundToInt(dist / segSpan));
                        float actualSegSpan = dist / count;
                        float spanScale = actualSegSpan / nativeSpan;
                        float segYaw = yaw + (longAlongZ ? 90f : 0f);
                        Vector3 segScale = longAlongZ
                            ? new Vector3(uniformScale, uniformScale, spanScale)
                            : new Vector3(spanScale, uniformScale, uniformScale);

                        for (int i = 0; i < count; i++)
                        {
                            float t = (i + 0.5f) / count;
                            Vector3 segPos = Vector3.Lerp(start, end, t);
                            var seg = PlacePrefabGrounded(PrefabCarvedStoneRailing, parent, $"{prefix}_雕花石栏_{i}", segPos, segYaw, segScale, true);
                            if (seg != null)
                            {
                                foreach (var c in seg.GetComponentsInChildren<Collider>(true))
                                    UnityEngine.Object.DestroyImmediate(c);
                            }
                        }
                        return;
                    }
                }
            }

            // Fallback to whitebox stone balustrade if prefab is unavailable
            MakeBox(parent, prefix + "_扶手石条", mid + new Vector3(0f, 0.92f, 0f), new Vector3(dist, 0.16f, 0.28f), pal.Stone, yaw, false);
            int posts = Mathf.Max(2, Mathf.RoundToInt(dist / 2.6f) + 1);
            for (int i = 0; i < posts; i++)
            {
                float t = (float)i / (posts - 1);
                Vector3 p = Vector3.Lerp(start, end, t);
                MakeBox(parent, $"{prefix}_望柱_{i}", p + new Vector3(0f, 0.56f, 0f), new Vector3(0.28f, 1.12f, 0.28f), pal.Stone, yaw, false);
            }
        }

        static GameObject PlacePrefabGroundedNoCol(string assetPath, Transform parent, string name, Vector3 targetGroundPos, float yawDeg, Vector3 scale)
        {
            var go = PlacePrefabGrounded(assetPath, parent, name, targetGroundPos, yawDeg, scale, stripRuntime: true);
            if (go)
            {
                foreach (var c in go.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(c);
            }
            return go;
        }

        static GameObject PlacePropWallMounted(string assetPath, Transform parent, string name, Vector3 worldPos, float yawDeg, Vector3 scale)
        {
            var go = PlacePrefabGrounded(assetPath, parent, name, worldPos, yawDeg, scale, stripRuntime: true);
            if (go)
            {
                go.transform.position = worldPos;
                foreach (var c in go.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(c);
            }
            return go;
        }

        static void PlaceScaledPillarPair(Transform parent, string prefix, Vector3 southBase, Vector3 northBase, float yawDeg, float targetHeight, Palette pal)
        {
            Vector3 inwardDir = northBase - southBase;
            inwardDir.y = 0f;
            float southYaw = inwardDir.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(inwardDir.x, inwardDir.z) * Mathf.Rad2Deg
                : yawDeg;
            float northYaw = southYaw + 180f;

            var pillarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabTaiyiPillar);
            float actualH = targetHeight;
            if (pillarPrefab)
            {
                var probe = PlacePrefabGroundedNoCol(PrefabTaiyiPillar, parent, prefix + "_柱南", southBase, southYaw, Vector3.one);
                if (probe)
                {
                    var rends = probe.GetComponentsInChildren<Renderer>(true);
                    if (rends.Length > 0)
                    {
                        Bounds b = rends[0].bounds;
                        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                        float s = targetHeight / Mathf.Max(0.5f, b.size.y);
                        probe.transform.localScale = Vector3.one * s;
                        Physics.SyncTransforms();
                        Bounds sb = rends[0].bounds;
                        for (int i = 1; i < rends.Length; i++) sb.Encapsulate(rends[i].bounds);
                        probe.transform.position += new Vector3(0f, southBase.y - sb.min.y, 0f);
                        actualH = sb.size.y;
                    }
                }
                PlacePrefabGroundedNoCol(PrefabTaiyiPillar, parent, prefix + "_柱北", northBase, northYaw, probe ? probe.transform.localScale : Vector3.one * 0.42f);
            }
            else
            {
                MakeCylinder(parent, prefix + "_柱南", southBase + Vector3.up * (targetHeight * 0.5f), 0.34f, targetHeight, pal.PatinaBronze, false);
                MakeCylinder(parent, prefix + "_柱北", northBase + Vector3.up * (targetHeight * 0.5f), 0.34f, targetHeight, pal.PatinaBronze, false);
            }

            Vector3 spanDelta = northBase - southBase;
            float span = spanDelta.magnitude;
            if (span > 1.0f)
            {
                Vector3 lintelCenter = (southBase + northBase) * 0.5f + Vector3.up * (actualH - 0.15f);
                float lintelYaw = -Mathf.Atan2(spanDelta.z, spanDelta.x) * Mathf.Rad2Deg;
                MakeBox(parent, prefix + "_石额枋", lintelCenter, new Vector3(span + 1.2f, 0.36f, 0.72f), pal.DarkSlate, lintelYaw, false);
                MakeBox(parent, prefix + "_铜额桁", lintelCenter - Vector3.up * 0.24f, new Vector3(span + 0.8f, 0.16f, 0.52f), pal.Bronze, lintelYaw, false);
            }
        }

        static void ConfigureChapter02Atmosphere(Scene scene, Transform root, StringBuilder sb)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.50f, 0.60f, 0.70f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.46f, 0.50f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.20f, 0.19f, 0.17f, 1f);
            RenderSettings.ambientIntensity = 0.82f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.51f, 0.61f, 0.70f, 1f);
            RenderSettings.fogStartDistance = 42f;
            RenderSettings.fogEndDistance = 240f;

            Light mainDir = null;
            foreach (var r in scene.GetRootGameObjects())
            {
                foreach (var l in r.GetComponentsInChildren<Light>(true))
                {
                    if (l && l.type == LightType.Directional && l.gameObject.activeInHierarchy)
                    {
                        mainDir = l;
                        break;
                    }
                }
                if (mainDir) break;
            }
            if (mainDir)
            {
                mainDir.color = new Color(1.0f, 0.87f, 0.69f, 1f);
                mainDir.intensity = 1.48f;
                mainDir.shadows = LightShadows.Soft;
                mainDir.shadowStrength = 0.72f;
            }

            var fillGo = new GameObject("天穹补光_山岚天光");
            fillGo.transform.SetParent(root, false);
            fillGo.transform.rotation = Quaternion.Euler(46f, 48f, 0f);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.55f, 0.72f, 0.86f, 1f);
            fill.intensity = 0.36f;
            fill.shadows = LightShadows.None;

            sb.AppendLine("Configured Chapter 2 atmosphere: Trilight ambient, Linear mountain-gorge fog (42m..240m), warm directional key & cool cerulean sky fill.");
        }

        static GameObject PlacePrefabGrounded(string assetPath, Transform parent, string name, Vector3 targetGroundPos, float yawDeg, Vector3 scale, bool stripRuntime)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!prefab) return null;
            var inst = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
            if (!inst) return null;
            inst.name = name;
            inst.transform.position = targetGroundPos;
            inst.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            inst.transform.localScale = scale;

            if (stripRuntime)
            {
                foreach (var rb in inst.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(rb);
                foreach (var mb in inst.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb) UnityEngine.Object.DestroyImmediate(mb);
            }

            var renderers = inst.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                inst.transform.position += new Vector3(0f, targetGroundPos.y - b.min.y, 0f);
            }
            return inst;
        }

        static void PlaceEnemyStandIn(Transform parent, Palette pal, string name, string prefabPath, Vector3 groundPos, float yawDeg, float scaleMul = 1.0f)
        {
            Physics.SyncTransforms();
            var hits = Physics.RaycastAll(groundPos + Vector3.up * 2.5f, Vector3.down, 6.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestGroundY = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (!h.collider) continue;
                var tr = h.collider.transform;
                if (tr.GetComponentInParent<NarutoVR.SealCombat.Enemies.EnemyController>() != null ||
                    tr.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() != null ||
                    tr.IsChildOf(parent))
                    continue;
                if (h.point.y > bestGroundY)
                    bestGroundY = h.point.y;
            }
            if (bestGroundY > float.NegativeInfinity)
                groundPos.y = bestGroundY;

            var go = PlacePrefabGrounded(prefabPath, parent, name, groundPos, yawDeg, Vector3.one * scaleMul, true);
            if (go != null)
            {
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(col);
            }
            else
            {
                MakeCylinder(parent, name + "_替身躯体", groundPos + new Vector3(0f, 0.9f * scaleMul, 0f), 0.36f * scaleMul, 1.8f * scaleMul, pal.EnemyMarker, false);
            }
        }

        static Light AddWarmLight(Transform parent, string name, Vector3 pos, Color color, float range, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            return l;
        }

        static Material EnsureTaiyiPbrMaterial(StringBuilder sb)
        {
            var urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? throw new InvalidOperationException("URP Lit shader missing");
            string normPath = $"{TaiyiTexDir}/太一_法线_2K.png";
            if (AssetImporter.GetAtPath(normPath) is TextureImporter normImp && normImp.textureType != TextureImporterType.NormalMap)
            {
                normImp.textureType = TextureImporterType.NormalMap;
                normImp.SaveAndReimport();
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>(TaiyiMatPath);
            if (!mat)
            {
                mat = new Material(urpLit) { name = "Mat_TaiyiFuhengOu" };
                AssetDatabase.CreateAsset(mat, TaiyiMatPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TaiyiTexDir}/太一_颜色_2K.png");
            var msTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TaiyiTexDir}/太一_金属光滑_2K.png");
            var normTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normPath);

            mat.SetTexture("_BaseMap", baseTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_MetallicGlossMap", msTex);
            mat.SetFloat("_Metallic", 1f);
            mat.SetFloat("_Smoothness", 0.85f);
            mat.SetTexture("_BumpMap", normTex);
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            sb.AppendLine($"Ensured Taiyi URP Lit PBR material: {TaiyiMatPath} (base={baseTex != null}, ms={msTex != null}, norm={normTex != null})");
            return mat;
        }

        static Palette EnsurePalette()
        {
            Directory.CreateDirectory(MatFolder);
            AssetDatabase.Refresh();
            var urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? throw new InvalidOperationException("URP Lit shader missing");

            Material LoadOrMake(string path, Color col, float metallic = 0f, float smooth = 0.25f, Color? emission = null)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m)
                {
                    m = new Material(urpLit);
                    AssetDatabase.CreateAsset(m, path);
                }
                else if (m.shader != urpLit)
                {
                    m.shader = urpLit;
                }
                m.SetColor("_BaseColor", col);
                m.SetFloat("_Metallic", metallic);
                m.SetFloat("_Smoothness", smooth);
                if (emission.HasValue)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", emission.Value);
                }
                else
                {
                    m.DisableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", Color.black);
                }
                EditorUtility.SetDirty(m);
                return m;
            }

            Material ReuseOrFallback(string path, string fallbackMatPath, Color col)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m) return m;
                return LoadOrMake(fallbackMatPath, col);
            }

            Material MakeTiledPbrMat(string path, string texDir, string texPrefix, Color tint, Vector2 tiling, float smoothness)
            {
                var m = LoadOrMake(path, tint, 0f, smoothness);
                var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/{texPrefix}_颜色光滑.png");
                var bumpMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/{texPrefix}_法线.png");
                var msMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/{texPrefix}_金属光滑.png");

                if (bumpMap)
                {
                    string bumpPath = AssetDatabase.GetAssetPath(bumpMap);
                    if (AssetImporter.GetAtPath(bumpPath) is TextureImporter bi && bi.textureType != TextureImporterType.NormalMap)
                    {
                        bi.textureType = TextureImporterType.NormalMap;
                        bi.SaveAndReimport();
                    }
                }

                if (baseMap) m.SetTexture("_BaseMap", baseMap);
                m.SetTextureScale("_BaseMap", tiling);
                if (bumpMap)
                {
                    m.SetTexture("_BumpMap", bumpMap);
                    m.SetTextureScale("_BumpMap", tiling);
                    m.SetFloat("_BumpScale", 1.0f);
                    m.EnableKeyword("_NORMALMAP");
                }
                if (msMap)
                {
                    m.SetTexture("_MetallicGlossMap", msMap);
                    m.SetTextureScale("_MetallicGlossMap", tiling);
                    m.SetFloat("_Metallic", 0.08f);
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                EditorUtility.SetDirty(m);
                return m;
            }

            Material MakeClonedTiledMat(string path, string refMatPath, Color tint, Vector2 tiling, float smoothness)
            {
                var m = LoadOrMake(path, tint, 0f, smoothness);
                var refMat = AssetDatabase.LoadAssetAtPath<Material>(refMatPath);
                if (refMat)
                {
                    var baseMap = refMat.GetTexture("_BaseMap");
                    var bumpMap = refMat.GetTexture("_BumpMap");
                    var msMap = refMat.GetTexture("_MetallicGlossMap");
                    var occMap = refMat.GetTexture("_OcclusionMap");
                    if (baseMap)
                    {
                        m.SetTexture("_BaseMap", baseMap);
                        m.SetTextureScale("_BaseMap", tiling);
                    }
                    if (bumpMap)
                    {
                        m.SetTexture("_BumpMap", bumpMap);
                        m.SetTextureScale("_BumpMap", tiling);
                        m.SetFloat("_BumpScale", 1.0f);
                        m.EnableKeyword("_NORMALMAP");
                    }
                    if (msMap)
                    {
                        m.SetTexture("_MetallicGlossMap", msMap);
                        m.SetTextureScale("_MetallicGlossMap", tiling);
                        m.EnableKeyword("_METALLICSPECGLOSSMAP");
                    }
                    else
                    {
                        m.DisableKeyword("_METALLICSPECGLOSSMAP");
                        m.SetTexture("_MetallicGlossMap", null);
                    }
                    if (occMap)
                    {
                        m.SetTexture("_OcclusionMap", occMap);
                        m.SetTextureScale("_OcclusionMap", tiling);
                        m.EnableKeyword("_OCCLUSIONMAP");
                    }
                }
                EditorUtility.SetDirty(m);
                return m;
            }

            var walkwayMat = MakeClonedTiledMat($"{MatFolder}/V3_Layer1_WalkwayStone.mat", MatWorkshopPavingPath,
                new Color(0.74f, 0.78f, 0.80f), new Vector2(3.2f, 1.0f), 0.30f);

            return new Palette
            {
                Stone        = ReuseOrFallback(MatQingHuiStonePath,   $"{MatFolder}/Fallback_Stone.mat",       new Color(0.55f, 0.56f, 0.54f)),
                DarkSlate    = ReuseOrFallback(MatDarkSlatePath,      $"{MatFolder}/Fallback_DarkSlate.mat",   new Color(0.30f, 0.33f, 0.36f)),
                Timber       = ReuseOrFallback(MatTimberPath,         $"{MatFolder}/Fallback_Timber.mat",      new Color(0.32f, 0.21f, 0.14f)),
                Bronze       = ReuseOrFallback(MatOldBronzePath,      $"{MatFolder}/Fallback_Bronze.mat",      new Color(0.56f, 0.42f, 0.22f)),
                Lime         = ReuseOrFallback(MatLimePath,           $"{MatFolder}/Fallback_Lime.mat",        new Color(0.75f, 0.73f, 0.67f)),
                Courtyard    = ReuseOrFallback(MatCourtyardStonePath, $"{MatFolder}/Fallback_Courtyard.mat",   new Color(0.58f, 0.57f, 0.53f)),
                Paving       = ReuseOrFallback(MatWorkshopPavingPath, $"{MatFolder}/Fallback_Paving.mat",      new Color(0.62f, 0.60f, 0.56f)),
                WorkshopWall = ReuseOrFallback(MatWorkshopWallPath,   $"{MatFolder}/Fallback_Wall.mat",        new Color(0.47f, 0.45f, 0.42f)),
                WarmMark     = ReuseOrFallback(MatWarmMarkPath,       $"{MatFolder}/Fallback_WarmMark.mat",    new Color(0.84f, 0.66f, 0.32f)),
                Cliff        = ReuseOrFallback(MatCliffFacesPath,     $"{MatFolder}/Fallback_Cliff.mat",       new Color(0.34f, 0.36f, 0.38f)),
                CavernStone  = LoadOrMake($"{MatFolder}/V3_CavernStone.mat",  new Color(0.28f, 0.30f, 0.33f), 0f, 0.18f),
                BronzeGlow   = LoadOrMake($"{MatFolder}/V3_BronzeGlow.mat",   new Color(0.78f, 0.58f, 0.28f), 0.7f, 0.65f, new Color(0.55f, 0.35f, 0.10f)),
                EnemyMarker  = LoadOrMake($"{MatFolder}/V3_EnemyMarker.mat",  new Color(0.72f, 0.23f, 0.17f), 0.15f, 0.35f, new Color(0.30f, 0.07f, 0.04f)),
                SupplyAccent = LoadOrMake($"{MatFolder}/V3_SupplyAccent.mat", new Color(0.26f, 0.58f, 0.50f), 0.2f, 0.45f, new Color(0.08f, 0.25f, 0.20f)),
                BossBronze   = LoadOrMake($"{MatFolder}/V3_BossBronze.mat",   new Color(0.30f, 0.24f, 0.19f), 0.65f, 0.55f),
                DistantTower = LoadOrMake($"{MatFolder}/V3_DistantTower.mat", new Color(0.36f, 0.40f, 0.44f), 0.1f, 0.2f),
                IceBlueScale = LoadOrMake($"{MatFolder}/V3_IceBlueScale.mat", new Color(0.68f, 0.96f, 1.00f), 0.25f, 0.75f, new Color(0.45f, 0.92f, 1.00f) * 1.6f),
                PatinaBronze = LoadOrMake($"{MatFolder}/V3_PatinaBronze.mat", new Color(0.235f, 0.373f, 0.333f), 0.55f, 0.42f),
                Layer1StoneDeck    = MakeClonedTiledMat($"{MatFolder}/V3_Layer1_StoneDeck.mat",    MatCourtyardStonePath, new Color(0.84f, 0.83f, 0.80f), new Vector2(4.0f, 3.6f), 0.24f),
                Layer1WalkwayStone = walkwayMat,
                Layer1DaisStone    = MakeTiledPbrMat($"{MatFolder}/V3_Layer1_DaisStone.mat",       TexStoneBrick04Dir, "石砖地砖_04", new Color(0.64f, 0.68f, 0.70f), new Vector2(2.4f, 2.2f), 0.30f),
                Layer1CliffSupport = MakeClonedTiledMat($"{MatFolder}/V3_Layer1_CliffSupport.mat", MatCliffFacesPath,     new Color(0.76f, 0.76f, 0.75f), new Vector2(2.5f, 2.5f), 0.18f),
                ArenaBasaltFloor   = MakeTiledPbrMat($"{MatFolder}/V3_ArenaBasaltFloor.mat",       TexStoneBrick01Dir, "石砖地砖_01", new Color(0.24f, 0.28f, 0.33f), new Vector2(8.5f, 8.5f), 0.34f),
            };
        }

        // ==================================================================
        // Audits & Offline Camera Renders (1600 x 900)
        // ==================================================================
        static void VerifyShaders(Scene scene, Transform v3Root, StringBuilder sb)
        {
            void AuditTransformSet(IEnumerable<Renderer> renderers, string label)
            {
                int rCount = 0, slots = 0, nullMats = 0, errShaders = 0, stdShaders = 0, detailLogged = 0;
                var details = new List<string>();
                foreach (var r in renderers)
                {
                    if (!r) continue;
                    rCount++;
                    var mats = r.sharedMaterials;
                    if (mats == null) continue;
                    foreach (var m in mats)
                    {
                        slots++;
                        if (!m)
                        {
                            nullMats++;
                            if (detailLogged < 10) { details.Add($"  [ShaderAudit:{label}] null mat on '{r.name}'"); detailLogged++; }
                            continue;
                        }
                        string sName = m.shader ? m.shader.name : "NULL_SHADER";
                        if (sName == "Hidden/InternalErrorShader" || sName == "NULL_SHADER")
                        {
                            errShaders++;
                            if (detailLogged < 10) { details.Add($"  [ShaderAudit:{label}] error shader '{sName}' mat='{m.name}' on '{r.name}'"); detailLogged++; }
                        }
                        else if (sName == "Standard" || sName.StartsWith("Legacy Shaders/", StringComparison.Ordinal))
                        {
                            stdShaders++;
                            if (detailLogged < 10) { details.Add($"  [ShaderAudit:{label}] legacy/standard '{sName}' mat='{m.name}' on '{r.name}'"); detailLogged++; }
                        }
                    }
                }
                string verdict = (nullMats == 0 && errShaders == 0 && stdShaders == 0) ? "PASS" : "FAIL";
                sb.AppendLine($"Shader Audit [{label}] ({verdict}): renderers={rCount}, slots={slots}, null={nullMats}, error={errShaders}, Standard/Legacy={stdShaders}");
                foreach (var d in details) sb.AppendLine(d);
            }

            AuditTransformSet(v3Root.GetComponentsInChildren<Renderer>(true), "V3_Whitebox_Only");
            var all = new List<Renderer>();
            foreach (var r in scene.GetRootGameObjects()) all.AddRange(r.GetComponentsInChildren<Renderer>(true));
            AuditTransformSet(all, "Whole_Scene");
        }

        static void VerifyWalkability(StringBuilder sb)
        {
            var probes = new (string name, Vector3 pos, float expectedY)[]
            {
                ("01_Upper_Altar_EastEntry",     new Vector3( 1.9f, 83.0f, 32.8f), 80.0f),
                ("01_Upper_Explore_EntryPath",   new Vector3( 7.5f, 83.0f, 33.5f), 80.0f),
                ("01_Upper_Explore_SouthWalk",   new Vector3(14.5f, 83.0f, 29.0f), 80.0f),
                ("01_Upper_Explore_EastOverlook",new Vector3(23.2f, 83.0f, 35.0f), 80.0f),
                ("01_Upper_Explore_NorthYard",   new Vector3(13.5f, 83.0f, 44.0f), 80.0f),
                ("02_Workshop_CooldownStake",    new Vector3(18.5f,  3.0f, 47.0f),  0.0f),
                ("02_Mid_EastPlatform_OpenDeck", new Vector3(41.5f,  3.0f, 54.5f),  0.0f),
                ("02_MohistRoom_OpenFloor",      new Vector3(42.2f,  3.0f, 62.2f),  0.12f),
                ("03_Funnel_BasketB_Apron",      new Vector3(78.5f, ValleyFloorY + 3.0f, 21.5f), ValleyFloorY),
                ("03_Funnel_Outlet_Center",      FunnelWorldPos(0.04f,  0.0f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("03_Funnel_Neck_T020",          FunnelWorldPos(0.20f,  0.0f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("03_Funnel_Neck_T035_South",    FunnelWorldPos(0.35f,  3.5f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("03_Cave1_South_Mouth",         FunnelWorldPos(0.32f,  6.6f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("03_Cave1_South_Interior",      FunnelWorldPos(0.32f,  9.6f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("03_Funnel_Neck_T045",          FunnelWorldPos(0.45f,  0.0f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("03_Cave2_North_Mouth",         FunnelWorldPos(0.54f, -7.2f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("03_Cave2_North_Interior",      FunnelWorldPos(0.54f,-10.2f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("03_Funnel_Neck_T060",          FunnelWorldPos(0.60f,  0.0f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("03_Funnel_UpperTransition",    FunnelWorldPos(0.78f,  0.0f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("04_Boss_Arena_EastFront",      FunnelWorldPos(0.84f,  0.0f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("04_Boss_Arena_Center",         FunnelWorldPos(1.00f,  0.0f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("04_Boss_Arena_SouthWing",      FunnelWorldPos(1.00f, 12.5f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("04_Boss_Arena_NorthWing",      FunnelWorldPos(1.00f,-12.5f, ValleyFloorY + 3.0f), ValleyFloorY),
                ("04_Boss_Arena_WestBehind",     FunnelWorldPos(1.18f,  0.0f, ValleyFloorY + 3.0f), ValleyFloorY),
            };

            int pass = 0;
            foreach (var p in probes)
            {
                bool hit = Physics.Raycast(p.pos, Vector3.down, out RaycastHit rh, 6.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool ok = hit && Mathf.Abs(rh.point.y - p.expectedY) <= 0.15f;
                if (ok) pass++;
                sb.AppendLine($"Walkability [{(ok ? "PASS" : "FAIL")}] {p.name}: expectedY={p.expectedY:F2}, hit={(hit ? rh.point.y.ToString("F2") + " (" + rh.collider.name + ")" : "MISS")}");
            }
            sb.AppendLine($"Walkability Summary: {pass}/{probes.Length} waypoints grounded.");

            // M01 bidirectional capsule passage + outside anti-fall checks across Layer1 entrance (X=0.2..3.8, Y=80)
            bool SweepPassage(float z, out string blocker)
            {
                blocker = null;
                Vector3 p1 = new Vector3(0.2f, 80.35f, z);
                Vector3 p2 = new Vector3(0.2f, 81.45f, z);
                if (Physics.CapsuleCast(p1, p2, 0.28f, Vector3.right, out RaycastHit fwd, 3.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                { blocker = $"fwd:{fwd.collider.name}@{fwd.point.x:F2}"; return false; }
                Vector3 q1 = new Vector3(3.8f, 80.35f, z);
                Vector3 q2 = new Vector3(3.8f, 81.45f, z);
                if (Physics.CapsuleCast(q1, q2, 0.28f, Vector3.left, out RaycastHit bwd, 3.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                { blocker = $"bwd:{bwd.collider.name}@{bwd.point.x:F2}"; return false; }
                return true;
            }
            foreach (float openZ in new[] { 30.0f, 32.8f, 35.6f })
            {
                bool clear = SweepPassage(openZ, out string blk);
                sb.AppendLine($"M01 Passage [{(clear ? "PASS" : "FAIL")}] Z={openZ:F1} {(clear ? "bidirectional clear" : blk)}");
            }
            foreach (float railZ in new[] { 25.0f, 40.5f })
            {
                bool blocked = !SweepPassage(railZ, out string blk);
                sb.AppendLine($"M01 AntiFall [{(blocked ? "PASS" : "FAIL")}] Z={railZ:F1} {(blocked ? blk : "NO_GUARDRAIL")}");
            }
        }

        static void CaptureAllViews(Transform parent, StringBuilder sb)
        {
            const int W = 1600, H = 900;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);

            var camGo = new GameObject("RenderCam_V3Offline");
            camGo.transform.SetParent(parent, false);
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.25f;
            cam.farClipPlane = 800f;
            cam.targetTexture = rt;

            float savedLodBias = QualitySettings.lodBias;
            QualitySettings.lodBias = 50f;

            GetFunnelFrame(out Vector2 axis, out _, out _);
            Vector3 bossCamPos = new Vector3(FunnelEnd.x, ValleyFloorY, FunnelEnd.y)
                + new Vector3(-axis.x, 0f, -axis.y) * 18.5f + Vector3.up * 3.6f;
            Vector3 bossCamLook = new Vector3(FunnelEnd.x, ValleyFloorY, FunnelEnd.y)
                + new Vector3(axis.x, 0f, axis.y) * 6.0f + Vector3.up * 4.4f;

            var views = new List<(string file, Vector3 pos, Vector3 look, bool ortho, float orthoOrFov)>
            {
                ("01_overview_vertical.png",         new Vector3(120f, 105f, 125f),    new Vector3(22f, -15f, 45f),   false, 54f),
                ("02_upper_left_exploration.png",    new Vector3(25.1f, 82.8f, 30.5f), new Vector3(40.0f, 18.0f, 36.0f),false, 65f),
                ("03_upper_altar_to_left_entry.png", new Vector3(-6.5f, 83.5f, 32.8f), new Vector3(14.5f, 80.8f, 36.5f),false, 60f),
                ("04_mid_workshop_stake_room.png",   new Vector3(10.0f, 16.0f, 34.0f), new Vector3(38.0f,  1.0f, 55.0f),false, 56f),
                ("05_mohist_small_room_interior.png",new Vector3(44.0f,  2.0f, 58.3f), new Vector3(44.0f,  1.3f, 64.5f),false, 58f),
                ("06_valley_topdown_plan.png",       new Vector3(38.0f,-38.0f, 44.0f), new Vector3(38.0f,-80.0f, 44.0f),true,  44f),
                ("07_valley_basket_entry_view.png",  new Vector3(88.0f,-61.0f, 12.0f), new Vector3(32.0f,-79.0f, 42.0f),false, 62f),
                ("08_valley_linear_canyon_fpv.png",  FunnelWorldPos(0.03f, 0f, ValleyFloorY + 4.4f), FunnelWorldPos(1.0f, 0f, ValleyFloorY + 5.0f), false, 66f),
                ("09_boss_gate_to_arena_vista.png",  bossCamPos,                       bossCamLook,                     false, 65f),
                ("10_ch02_layer1_topdown.png",       new Vector3(-1.0f,128.0f, 43.5f), new Vector3(-1.0f, 80.0f, 43.5f),true,  29.0f),
                ("11_ch02_layer2_topdown.png",       new Vector3(35.5f, 44.0f, 40.0f), new Vector3(35.5f,  0.0f, 40.0f),true,  37.5f),
                ("12_valley_caves_and_puppets.png",  new Vector3(72.0f,-64.0f, 31.0f), new Vector3(46.0f,-79.0f, 37.5f),false, 66f),
                ("13_upper_explore_expanded_overview.png", new Vector3(29.5f, 97.5f, 20.5f), new Vector3(13.8f, 80.4f, 36.2f), false, 56f),
                ("14_ch02_layer1_explore_detail_topdown.png", new Vector3(13.88f, 108.0f, 36.0f), new Vector3(13.88f, 80.0f, 36.0f), true, 13.5f),
                ("17_mohist_room_closeup_table_wall.png", new Vector3(43.2f, 1.85f, 60.5f), new Vector3(44.1f, 1.25f, 64.6f), false, 56f),
                ("19_north_cave_seal_stele.png", FunnelWorldPos(0.54f, -10.4f, ValleyFloorY + 1.85f), FunnelWorldPos(0.54f, -13.9f, ValleyFloorY + 1.65f), false, 54f),
                ("20_valley_lookup_v06_v07.png", new Vector3(56.0f, ValleyFloorY + 1.65f, 30.0f), new Vector3(33.0f, -14.0f, 54.0f), false, 68f),
            };

            var scene = SceneManager.GetActiveScene();
            var bridge = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Chapter02BridgeEquipment>(true)).FirstOrDefault();
            if (bridge && bridge.panel && bridge.panel.transform.parent && bridge.panel.transform.parent.parent)
            {
                Transform desk = bridge.panel.transform.parent.parent;
                views.Add(("15_layer1_hero_glyph_desk.png",
                    desk.TransformPoint(new Vector3(-1.55f, 1.55f, -1.65f)),
                    desk.TransformPoint(new Vector3(0.0f, 0.72f, 0.0f)), false, 52f));
            }
            var motion = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Chapter02BasketMotion>(true)).FirstOrDefault();
            if (motion && motion.basketB)
            {
                Transform basketB = motion.basketB;
                views.Add(("16_layer2_hero_basket_b.png",
                    basketB.TransformPoint(new Vector3(-3.0f, 1.85f, -1.55f)),
                    basketB.TransformPoint(new Vector3(1.6f, 0.65f, 0.0f)), false, 56f));
            }
            var leverB = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t && t.name == "B 分控杆");
            if (leverB)
            {
                views.Add(("18_layer2_hero_lever_b.png",
                    leverB.TransformPoint(new Vector3(-1.35f, 1.05f, 1.35f)),
                    leverB.TransformPoint(new Vector3(0.0f, 0.62f, 0.0f)), false, 50f));
            }

            foreach (var v in views)
            {
                Vector3 up = v.ortho ? Vector3.forward : Vector3.up;
                cam.transform.position = v.pos;
                cam.transform.LookAt(v.look, up);
                cam.orthographic = v.ortho;
                if (v.ortho) cam.orthographicSize = v.orthoOrFov;
                else cam.fieldOfView = v.orthoOrFov;

                bool savedFog = RenderSettings.fog;
                if (v.ortho) RenderSettings.fog = false;
                cam.Render();
                RenderSettings.fog = savedFog;

                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();

                string full = Path.Combine(OutputDir, v.file);
                File.WriteAllBytes(full, tex.EncodeToPNG());
                sb.AppendLine($"Rendered: {full}");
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
        // SceneView Quick Navigation Menu Items
        // ==================================================================
        [MenuItem(MenuRoot + "视角 · 01 上层左侧露天平台 (+80m)", false, 20)]
        static void ViewUpperLeft() => LookAtWorld(new Vector3(25.1f, 82.8f, 30.5f), new Vector3(40.0f, 18.0f, 36.0f));

        [MenuItem(MenuRoot + "视角 · 02 中层东扩平台与校矩秘室 (0m)", false, 21)]
        static void ViewMidRoom() => LookAtWorld(new Vector3(14.0f, 12.0f, 36.0f), new Vector3(41.0f, 1.0f, 56.5f));

        [MenuItem(MenuRoot + "视角 · 03 谷底漏斗广场俯瞰 (-80m)", false, 22)]
        static void ViewValleyEntry() => LookAtWorld(new Vector3(88.0f, -61.0f, 12.0f), new Vector3(32.0f, -79.0f, 42.0f));

        [MenuItem(MenuRoot + "视角 · 04 B篮下漏出口直视Boss (-80m)", false, 23)]
        static void ViewFunnelFpv() => LookAtWorld(FunnelWorldPos(0.03f, 0f, ValleyFloorY + 4.4f), FunnelWorldPos(1.0f, 0f, ValleyFloorY + 5.0f));

        [MenuItem(MenuRoot + "视角 · 05 漏斗上口与6.0m实模Boss考场大坪 (-80m)", false, 24)]
        static void ViewBossArena()
        {
            GetFunnelFrame(out Vector2 axis, out _, out _);
            Vector3 eye = new Vector3(FunnelEnd.x, ValleyFloorY, FunnelEnd.y) + new Vector3(-axis.x, 0f, -axis.y) * 18.5f + Vector3.up * 3.6f;
            Vector3 look = new Vector3(FunnelEnd.x, ValleyFloorY, FunnelEnd.y) + new Vector3(axis.x, 0f, axis.y) * 6.0f + Vector3.up * 4.4f;
            LookAtWorld(eye, look);
        }

        [MenuItem(MenuRoot + "视角 · 06 全景垂直三层总览", false, 25)]
        static void ViewOverview() => LookAtWorld(new Vector3(120f, 105f, 125f), new Vector3(22f, -15f, 45f));

        static void LookAtWorld(Vector3 eye, Vector3 pivot)
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != TargetScenePath && File.Exists(TargetScenePath))
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            }
            var view = SceneView.lastActiveSceneView ? SceneView.lastActiveSceneView : EditorWindow.GetWindow<SceneView>();
            if (!view) return;
            view.in2DMode = false;
            Vector3 dir = pivot - eye;
            view.LookAt(pivot, Quaternion.LookRotation(dir), dir.magnitude * 0.45f, false, true);
            view.Focus();
        }
    }
}
