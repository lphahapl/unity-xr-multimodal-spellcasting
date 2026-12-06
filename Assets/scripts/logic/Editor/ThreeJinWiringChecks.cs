#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NarutoVR.Audio;
using NarutoVR.Editor;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Rpg;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>第一章三进白盒场景交互组件与 SO 资产引用自动装配校验。</summary>
    public static class ThreeJinWiringChecks
    {
        const string ReportPath = "Logs/threejin-wiring-checks.txt";

        const string HeroPlumbScalePath = "Assets/Art/Models/Buildings/ThreeCourtV2Hero/Hero_PlumbScalePlinth.fbx";
        const string HeroRationsChestPath = "Assets/Art/Models/Buildings/ThreeCourtV2Hero/Hero_RationsRewardChest.fbx";
        const string HeroWaterwheelPath = "Assets/Art/Models/Buildings/ThreeCourtV2Hero/Hero_BronzeWaterwheel.fbx";
        const string Gb08DriveShaftPath = "Assets/Art/Models/Buildings/ThreeCourtV2Greybox/GB08_HydroBronzeDriveShaft.fbx";
        const string HeroSightingScopePath = "Assets/Art/Models/Buildings/ThreeCourtV2Hero/Hero_BronzeSightingScope.fbx";

        const string DefaultWoodAudioPath = "Assets/ScriptableObjects/交互音频配置/默认木器交互音.asset";
        const string VistaConfigPath = "Assets/ScriptableObjects/观景配置/三进折光观景配置.asset";
        const string PineInkRecoveryPath = "Assets/ScriptableObjects/物品效果配置/醒神松墨回度力.asset";
        const string RationsChestConfigPath = "Assets/ScriptableObjects/容器配置/三进行旅干粮补给箱.asset";
        const string PineInkRackConfigPath = "Assets/ScriptableObjects/容器配置/三进醒神松墨补给架.asset";
        const string WorkshopChestConfigPath = "Assets/ScriptableObjects/容器配置/三进考工工坊搜索箱.asset";

        [MenuItem("NarutoVR/检查/三进场景交互引用装配校验")]
        public static void RunBatch()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("请退出播放模式后运行三进场景交互引用装配校验。");

            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, DateTimeOffset.Now.ToString("o") + "\n");

            int passed = 0;
            Check("11 个新建 SO 资产与 ConfigurationAssetOrganizer 目录映射校验", VerifyAssetsAndOrganizer, ref passed);
            Check("真实 Hero_PlumbScalePlinth.fbx 悬锤与权衡杠杆秤装配校验（含幂等性）", VerifyPlumbAndScaleWiring, ref passed);
            Check("真实 Hero_RationsRewardChest.fbx 与松墨补给/三工坊搜索箱装配校验", VerifySuppliesAndContainersWiring, ref passed);
            Check("真实 Hero_BronzeWaterwheel.fbx 与 GB08_HydroBronzeDriveShaft.fbx 转动装配校验", VerifyHydraulicRotatorsWiring, ref passed);
            Check("真实 Hero_BronzeSightingScope.fbx 三镜折光与流程节点装配校验", VerifyOpticalSightingScopeWiring, ref passed);
            Check("庭院东侧双战斗平台（Empty3_EastA / Empty5_EastB）NavMesh 与巡逻刷怪校验", VerifyCourtyardArenaNavMeshAndEncounters, ref passed);

            File.AppendAllText(ReportPath, $"PASS TOTAL={passed}\nPASS END\n");
            Debug.Log($"三进场景交互引用装配校验通过：{passed} 项。报告：{ReportPath}");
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

        static GameObject InstantiateFbxTemp(string assetPath, string name, List<GameObject> cleanup)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            Assert(asset != null, $"FBX 预制资源必须可加载：{assetPath}");
            var go = Obj.Instantiate(asset);
            go.name = name;
            cleanup.Add(go);
            return go;
        }

        static void CleanupTemp(List<GameObject> cleanup)
        {
            for (int i = cleanup.Count - 1; i >= 0; i--)
            {
                if (cleanup[i])
                    Obj.DestroyImmediate(cleanup[i]);
            }
            cleanup.Clear();
        }

        static void VerifyAssetsAndOrganizer()
        {
            Assert(ConfigurationAssetOrganizer.FolderName("FlowNodeSO") == "流程节点配置", "FlowNodeSO 目录映射必须为 流程节点配置");
            Assert(ConfigurationAssetOrganizer.FolderName("ContainerConfigSO") == "容器配置", "ContainerConfigSO 目录映射必须为 容器配置");
            Assert(ConfigurationAssetOrganizer.FolderName("RestoreDuLiItemEffectSO") == "物品效果配置", "RestoreDuLiItemEffectSO 目录映射必须为 物品效果配置");

            var defaultAudio = AssetDatabase.LoadAssetAtPath<InteractableAudioProfile>(DefaultWoodAudioPath);
            Assert(defaultAudio != null, $"交互音频配置必须存在：{DefaultWoodAudioPath}");

            (string file, string flowId)[] expectedFlows =
            {
                ("Flow_ThreeJin_ScaleCalibrated.asset", "threejin.scale.calibrated"),
                ("Flow_ThreeJin_VistaOverview.asset", "threejin.vista.overview"),
                ("Flow_ThreeJin_EastARations.asset", "threejin.chest.east_a_rations"),
                ("Flow_ThreeJin_EastBPineInk.asset", "threejin.rack.east_b_pineink"),
                ("Flow_ThreeJin_WestWorkshopChest.asset", "threejin.chest.west_workshop"),
                ("Flow_ThreeJin_EastWorkshopChest.asset", "threejin.chest.east_workshop"),
                ("Flow_ThreeJin_NorthWorkshopChest.asset", "threejin.chest.north_workshop"),
            };
            foreach (var (file, flowId) in expectedFlows)
            {
                var node = AssetDatabase.LoadAssetAtPath<FlowNodeSO>("Assets/ScriptableObjects/流程节点配置/" + file);
                Assert(node != null, $"FlowNodeSO 必须存在：{file}");
                Assert(node.EffectiveId == flowId, $"{file} 的 flowId 应为 {flowId}，实际为 {node.EffectiveId}");
            }

            var rationsCfg = AssetDatabase.LoadAssetAtPath<ContainerConfigSO>(RationsChestConfigPath);
            var pineInkCfg = AssetDatabase.LoadAssetAtPath<ContainerConfigSO>(PineInkRackConfigPath);
            var workshopCfg = AssetDatabase.LoadAssetAtPath<ContainerConfigSO>(WorkshopChestConfigPath);
            Assert(rationsCfg != null && rationsCfg.openMode == ContainerOpenMode.HingeLid &&
                   Vector3.Distance(rationsCfg.openLocalEuler, new Vector3(-95f, 0f, 0f)) < 0.01f &&
                   rationsCfg.audioProfile == defaultAudio, "行旅干粮补给箱配置异常");
            Assert(pineInkCfg != null && pineInkCfg.openMode == ContainerOpenMode.Instant &&
                   Mathf.Approximately(pineInkCfg.openDuration, 0f) &&
                   pineInkCfg.audioProfile == defaultAudio, "醒神松墨补给架配置异常");
            Assert(workshopCfg != null && workshopCfg.openMode == ContainerOpenMode.HingeLid &&
                   Vector3.Distance(workshopCfg.openLocalEuler, new Vector3(-95f, 0f, 0f)) < 0.01f &&
                   workshopCfg.audioProfile == defaultAudio, "考工工坊搜索箱配置异常");

            var recovery = AssetDatabase.LoadAssetAtPath<RestoreDuLiItemEffectSO>(PineInkRecoveryPath);
            Assert(recovery != null && Mathf.Approximately(recovery.amount, 25f), "醒神松墨回度力.asset 必须存在且 amount == 25");

            var vistaCfg = AssetDatabase.LoadAssetAtPath<OpticalVistaConfigSO>(VistaConfigPath);
            var vistaFlow = AssetDatabase.LoadAssetAtPath<FlowNodeSO>("Assets/ScriptableObjects/流程节点配置/Flow_ThreeJin_VistaOverview.asset");
            Assert(vistaCfg != null && vistaCfg.completionFlowNode == vistaFlow,
                "三进折光观景配置.asset 的 completionFlowNode 必须指向 Flow_ThreeJin_VistaOverview");

            var pineInkPrefab = AssetDatabase.LoadAssetAtPath<PineInkItem>("Assets/Prefabs/Items/PineInkItem.prefab");
            Assert(pineInkPrefab != null && pineInkPrefab.segments != null && pineInkPrefab.segments.Length == 3 &&
                   pineInkPrefab.recovery == recovery,
                "正式 PineInkItem.prefab 必须存在且包含 3 段墨锭与回度力效果引用");

            var loreBookPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/LoreBook/LoreBookModule.prefab");
            Assert(loreBookPrefab != null, "LoreBookModule.prefab 必须存在");
        }

        static void VerifyPlumbAndScaleWiring()
        {
            var cleanup = new List<GameObject>();
            try
            {
                var defaultAudio = AssetDatabase.LoadAssetAtPath<InteractableAudioProfile>(DefaultWoodAudioPath);
                var scaleFlow = AssetDatabase.LoadAssetAtPath<FlowNodeSO>("Assets/ScriptableObjects/流程节点配置/Flow_ThreeJin_ScaleCalibrated.asset");
                GameObject plumbRoot = InstantiateFbxTemp(HeroPlumbScalePath, "Temp_PlumbScalePlinth", cleanup);

                Chapter01ThreeJinWhiteboxBuilder.WirePlumbAndScale(plumbRoot);
                Chapter01ThreeJinWhiteboxBuilder.WirePlumbAndScale(plumbRoot); // 验证幂等不重复挂组件

                Assert(plumbRoot.GetComponents<LeverScaleBalanceController>().Length == 1, "重复装配不得产生多个 LeverScaleBalanceController");
                var scale = plumbRoot.GetComponent<LeverScaleBalanceController>();
                Assert(scale != null, "plumbRoot 必须挂载 LeverScaleBalanceController");
                Assert(scale.scaleBeam != null && scale.scaleBeam.name == "Scale_Beam", "scaleBeam 必须绑定 Scale_Beam");
                Assert(scale.leftPan != null && scale.leftPan.name == "Scale_Pan", "leftPan 必须绑定 Scale_Pan");
                Assert(scale.rightHanger != null && scale.rightHanger.name == "Scale_RightHanger", "rightHanger 必须绑定 Scale_RightHanger");
                Assert(Mathf.Approximately(scale.leftArmLength, 0.274f), "leftArmLength 应为 0.274f");
                Assert(scale.rightNotchDistances != null && scale.rightNotchDistances.Length == 4 &&
                       Mathf.Approximately(scale.rightNotchDistances[0], 0.14f) &&
                       Mathf.Approximately(scale.rightNotchDistances[1], 0.274f) &&
                       Mathf.Approximately(scale.rightNotchDistances[2], 0.36f) &&
                       Mathf.Approximately(scale.rightNotchDistances[3], 0.44f),
                    "rightNotchDistances 应为 {0.14, 0.274, 0.36, 0.44}（最大 0.44f 防穿桌）");
                Assert(scale.activeNotchIndex == 0, "activeNotchIndex 应为 0");
                Assert(Mathf.Approximately(scale.leftPanTareMass, 0.25f), "leftPanTareMass 应为 0.25f");
                Assert(scale.calibratedFlowNode == scaleFlow, "calibratedFlowNode 必须绑定 Flow_ThreeJin_ScaleCalibrated");

                var plumbs = plumbRoot.GetComponentsInChildren<PlumbPendulumInteractable>(true);
                Assert(plumbs.Length == 1 && plumbs[0].gameObject.name == "Plumb_Cord_And_Bob", "Plumb_Cord_And_Bob 上必须唯一挂载 PlumbPendulumInteractable");
                Assert(plumbs[0].pendulumPivot == plumbs[0].transform &&
                       plumbs[0].bobPoint != null && plumbs[0].bobPoint.name == "PlumbBobAnchor" &&
                       plumbs[0].interactionAnchor == plumbs[0].bobPoint,
                    "悬锤 pendulumPivot 必须对齐 Plumb_Cord_And_Bob 且 interactionAnchor 对齐底部垂锤 PlumbBobAnchor");
                Assert(plumbs[0].cordLength >= 0.45f && plumbs[0].audioProfile == defaultAudio,
                    "悬锤 cordLength>=0.45f 且 audioProfile 绑定默认木器交互音");

                var weights = plumbRoot.GetComponentsInChildren<LeverScaleWeightInteractable>(true);
                Assert(weights.Length == 3, "必须装配 3 个砝码交互体（Small/Medium/Large）");
                AssertWeight(weights, "Weight_Small", 0.10f, "小砝码", scale, defaultAudio);
                AssertWeight(weights, "Weight_Medium", 0.25f, "中砝码", scale, defaultAudio);
                AssertWeight(weights, "Weight_Large", 0.50f, "大砝码", scale, defaultAudio);

                var hangers = plumbRoot.GetComponentsInChildren<LeverScaleHangerInteractable>(true);
                Assert(hangers.Length == 1 && hangers[0].transform == scale.rightHanger, "Scale_RightHanger 必须唯一挂载 LeverScaleHangerInteractable");
                Assert(hangers[0].scale == scale && hangers[0].interactionAnchor == scale.rightHanger && hangers[0].audioProfile == defaultAudio,
                    "右秤钩引用与音频配置必须有效绑定");
            }
            finally
            {
                CleanupTemp(cleanup);
            }
        }

        static void AssertWeight(
            LeverScaleWeightInteractable[] weights,
            string childName,
            float expectedMass,
            string expectedLabel,
            LeverScaleBalanceController expectedScale,
            InteractableAudioProfile expectedAudio)
        {
            LeverScaleWeightInteractable found = null;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i].gameObject.name == childName)
                {
                    found = weights[i];
                    break;
                }
            }
            Assert(found != null, $"未找到砝码组件：{childName}");
            Assert(found.scale == expectedScale && Mathf.Approximately(found.massKg, expectedMass) &&
                   found.weightLabel == expectedLabel && found.interactionAnchor == found.transform &&
                   found.audioProfile == expectedAudio,
                $"砝码 {childName} 字段绑定不匹配");
        }

        static void VerifySuppliesAndContainersWiring()
        {
            var cleanup = new List<GameObject>();
            try
            {
                var defaultAudio = AssetDatabase.LoadAssetAtPath<InteractableAudioProfile>(DefaultWoodAudioPath);
                var recovery = AssetDatabase.LoadAssetAtPath<RestoreDuLiItemEffectSO>(PineInkRecoveryPath);
                var rationsCfg = AssetDatabase.LoadAssetAtPath<ContainerConfigSO>(RationsChestConfigPath);
                var pineInkCfg = AssetDatabase.LoadAssetAtPath<ContainerConfigSO>(PineInkRackConfigPath);
                var workshopCfg = AssetDatabase.LoadAssetAtPath<ContainerConfigSO>(WorkshopChestConfigPath);

                var root = new GameObject("Temp_ThreeJinSupplyRoot");
                cleanup.Add(root);

                ChapterPineInkSupply supply = Chapter01ThreeJinWhiteboxBuilder.EnsureThreeJinPineInkSupply(root.transform);
                ChapterPineInkSupply supplyAgain = Chapter01ThreeJinWhiteboxBuilder.EnsureThreeJinPineInkSupply(root.transform);
                Assert(supply != null && supply == supplyAgain && supply.gameObject.name == "ThreeJin_ChapterSupplies",
                    "EnsureThreeJinPineInkSupply 必须幂等返回 ThreeJin_ChapterSupplies");
                Assert(supply.fallbackRecovery == recovery, "ChapterPineInkSupply.fallbackRecovery 必须绑定 醒神松墨回度力");

                // 1) 行旅干粮补给箱
                GameObject rationsGo = InstantiateFbxTemp(HeroRationsChestPath, "Temp_RationsChest", cleanup);
                Chapter01ThreeJinWhiteboxBuilder.WireRationsChest(rationsGo);
                var rations = rationsGo.GetComponent<SupplyRewardContainerInteractable>();
                var rationsFlow = AssetDatabase.LoadAssetAtPath<FlowNodeSO>("Assets/ScriptableObjects/流程节点配置/Flow_ThreeJin_EastARations.asset");
                Assert(rations != null && rations.rewardKind == SupplyRewardKind.ChapterRation, "干粮箱 rewardKind 应为 ChapterRation");
                Assert(rations.config == rationsCfg && rations.movingPart != null && rations.movingPart.name == "Chest_Lid",
                    "干粮箱 config 与 Chest_Lid 绑定异常");
                Assert(rations.spawnAnchor != null && rations.spawnAnchor.name == "ChestSpawnAnchor" &&
                       rations.interactionAnchor == rations.movingPart &&
                       rations.completionFlowNode == rationsFlow &&
                       rations.audioProfile == defaultAudio,
                    "干粮箱生成锚点、流程节点与音效绑定异常");

                // 2) 醒神松墨补给架
                var rackGo = new GameObject("Temp_SupplyRack_EastB_SongmoInk");
                rackGo.transform.SetParent(root.transform, false);
                Chapter01ThreeJinWhiteboxBuilder.WirePineInkRack(rackGo, supply);
                var rack = rackGo.GetComponent<SupplyRewardContainerInteractable>();
                var pineInkFlow = AssetDatabase.LoadAssetAtPath<FlowNodeSO>("Assets/ScriptableObjects/流程节点配置/Flow_ThreeJin_EastBPineInk.asset");
                Assert(rack != null && rack.rewardKind == SupplyRewardKind.ChapterPineInk && rack.pineInkSupply == supply,
                    "松墨补给架 rewardKind 与 pineInkSupply 绑定异常");
                Assert(rack.config == pineInkCfg && rack.movingPart == null &&
                       rack.spawnAnchor != null && rack.spawnAnchor.name == "PineInkSpawnAnchor" &&
                       rack.interactionAnchor == rack.spawnAnchor &&
                       rack.completionFlowNode == pineInkFlow &&
                       rack.audioProfile == defaultAudio,
                    "松墨补给架配置、锚点、流程节点与音效绑定异常");

                // 3) 三个工坊搜索箱
                (string goName, string flowFile)[] workshopCases =
                {
                    ("Temp_SearchContainer_West", "Flow_ThreeJin_WestWorkshopChest.asset"),
                    ("Temp_SearchContainer_East", "Flow_ThreeJin_EastWorkshopChest.asset"),
                    ("Temp_SearchContainer_North", "Flow_ThreeJin_NorthWorkshopChest.asset"),
                };
                foreach (var (goName, flowFile) in workshopCases)
                {
                    GameObject chestGo = InstantiateFbxTemp(HeroRationsChestPath, goName, cleanup);
                    string flowBaseName = Path.GetFileNameWithoutExtension(flowFile);
                    Chapter01ThreeJinWhiteboxBuilder.WireLootChest(chestGo, flowBaseName);
                    var loot = chestGo.GetComponent<LootContainerInteractable>();
                    var flowNode = AssetDatabase.LoadAssetAtPath<FlowNodeSO>("Assets/ScriptableObjects/流程节点配置/" + flowFile);
                    Assert(loot != null && loot.config == workshopCfg &&
                           loot.movingPart != null && loot.movingPart.name == "Chest_Lid" &&
                           loot.spawnAnchor != null && loot.spawnAnchor.name == "ChestSpawnAnchor" &&
                           loot.interactionAnchor == loot.movingPart &&
                           loot.completionFlowNode == flowNode &&
                           loot.audioProfile == defaultAudio,
                        $"工坊搜索箱 {goName} / {flowFile} 装配断言失败");
                }
            }
            finally
            {
                CleanupTemp(cleanup);
            }
        }

        static void VerifyHydraulicRotatorsWiring()
        {
            var cleanup = new List<GameObject>();
            try
            {
                GameObject waterwheelGo = InstantiateFbxTemp(HeroWaterwheelPath, "Temp_BronzeWaterwheel", cleanup);
                Chapter01ThreeJinWhiteboxBuilder.WireWaterwheelRotator(waterwheelGo);
                var wheelRotator = waterwheelGo.GetComponent<WaterwheelRotator>();
                Assert(wheelRotator != null, "Hero_BronzeWaterwheel 必须挂载 WaterwheelRotator");
                Assert(wheelRotator.wheelRotor != null && wheelRotator.wheelRotor.name == "Waterwheel_Rotor",
                    "水车 wheelRotor 必须绑定 Waterwheel_Rotor");
                Assert(wheelRotator.driveGear != null && wheelRotator.driveGear.name == "Waterwheel_DriveGear",
                    "水车 driveGear 必须绑定 Waterwheel_DriveGear");
                Assert(wheelRotator.localAxis == Vector3.right &&
                       Mathf.Approximately(wheelRotator.rpm, 6f) &&
                       Mathf.Approximately(wheelRotator.gearRatio, 1.5f),
                    "水车转动轴/RPM(6)/传动比(1.5) 配置异常");

                GameObject gb08Go = InstantiateFbxTemp(Gb08DriveShaftPath, "Temp_GB08DriveShaft", cleanup);
                Chapter01ThreeJinWhiteboxBuilder.WireDriveShaftRotator(gb08Go);
                var shaftRotator = gb08Go.GetComponent<WaterwheelRotator>();
                Assert(shaftRotator != null, "GB08_HydroBronzeDriveShaft 必须挂载 WaterwheelRotator");
                Assert(shaftRotator.wheelRotor != null && shaftRotator.wheelRotor.name == "GB08_DriveShaft_Rotor",
                    "GB08 wheelRotor 必须绑定 GB08_DriveShaft_Rotor");
                Assert(shaftRotator.driveGear == null &&
                       shaftRotator.localAxis == Vector3.right &&
                       Mathf.Approximately(shaftRotator.rpm, 9f) &&
                       Mathf.Approximately(shaftRotator.gearRatio, 1f),
                    "GB08 传动轴参数（driveGear=null, axis=right, rpm=9, gearRatio=1）异常");
            }
            finally
            {
                CleanupTemp(cleanup);
            }
        }

        static void VerifyOpticalSightingScopeWiring()
        {
            var cleanup = new List<GameObject>();
            try
            {
                var defaultAudio = AssetDatabase.LoadAssetAtPath<InteractableAudioProfile>(DefaultWoodAudioPath);
                var vistaCfg = AssetDatabase.LoadAssetAtPath<OpticalVistaConfigSO>(VistaConfigPath);
                var vistaFlow = AssetDatabase.LoadAssetAtPath<FlowNodeSO>("Assets/ScriptableObjects/流程节点配置/Flow_ThreeJin_VistaOverview.asset");

                GameObject scopeGo = InstantiateFbxTemp(HeroSightingScopePath, "Temp_BronzeSightingScope", cleanup);
                Chapter01ThreeJinWhiteboxBuilder.WireOpticalSightingScope(scopeGo);

                var scope = scopeGo.GetComponent<SightingScopeInteractable>();
                Assert(scope != null && !scope.registerWithHandPickup, "SightingScopeInteractable 必须挂载且不注册手柄抓取");
                Assert(scope.azimuthYoke != null && scope.azimuthYoke.name == "Scope_AzimuthYoke", "azimuthYoke 必须绑定 Scope_AzimuthYoke");
                Assert(scope.collectorMirror != null && scope.collectorMirror.name == "Scope_CollectorMirror", "collectorMirror 必须绑定 Scope_CollectorMirror");
                Assert(scope.barrel != null && scope.barrel.name == "Scope_Barrel", "barrel 必须绑定 Scope_Barrel");

                var vista = scopeGo.GetComponent<OpticalVistaController>();
                Assert(vista != null && vista.scope == scope && vista.config == vistaCfg &&
                       vista.completionFlowNode == vistaFlow && vista.audioProfile == defaultAudio,
                    "OpticalVistaController 引用、观景配置、流程节点或音效绑定异常");
                Assert(vista.collectorLightAnchor != null && vista.relayLightAnchor != null && vista.eyepieceLightAnchor != null,
                    "三镜光路锚点（Collector / Relay / Eyepiece）必须全部创建并绑定");
                Assert(vista.opticalRayLine != null && vista.opticalRayLine.enabled && vista.opticalRayLine.positionCount == 3,
                    "opticalRayLine 必须挂载且启用 3 顶点 Z 形光路");
            }
            finally
            {
                CleanupTemp(cleanup);
            }
        }

        static void VerifyCourtyardArenaNavMeshAndEncounters()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<EnemyCatalog>("Assets/ScriptableObjects/敌人目录配置/本关怪物目录.asset");
            Assert(catalog != null, "本关怪物目录.asset 必须存在");
            Assert(catalog.Validate(out string catReason), $"本关怪物目录.asset 校验失败：{catReason}");

            Scene scene = EditorSceneManager.OpenScene(Chapter01ThreeJinWhiteboxBuilder.TargetScenePath, OpenSceneMode.Single);
            Assert(scene.IsValid(), $"未能打开场景：{Chapter01ThreeJinWhiteboxBuilder.TargetScenePath}");

            (string padName, string expectedEnemyId)[] cases =
            {
                ("Empty3_EastPlatformA_Pad", "canjiou"),
                ("Empty5_EastPlatformB_Pad", "zhihuocanji"),
            };

            foreach (var (padName, expectedEnemyId) in cases)
            {
                GameObject padGo = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (!root) continue;
                    foreach (var tf in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (tf && tf.name == padName) { padGo = tf.gameObject; break; }
                    }
                    if (padGo) break;
                }
                Assert(padGo != null, $"场景中缺少战斗平台：{padName}");

                var surface = padGo.GetComponent<NavMeshSurface>();
                Assert(surface != null && surface.navMeshData != null, $"{padName} 必须挂载 NavMeshSurface 且 navMeshData 非空");
                string navPath = AssetDatabase.GetAssetPath(surface.navMeshData);
                Assert(!string.IsNullOrEmpty(navPath) && navPath.StartsWith("Assets/Scene/Chapter01_ThreeJin_NavMesh/", StringComparison.Ordinal) && navPath.EndsWith(".asset", StringComparison.Ordinal),
                    $"{padName} 的 navMeshData 必须持久化保存在 Assets/Scene/Chapter01_ThreeJin_NavMesh/，实际为：{navPath}");

                var encounter = padGo.GetComponent<CombatRoomEncounter>();
                Assert(encounter != null && encounter.spawnPoints != null && encounter.spawnPoints.Length > 0,
                    $"{padName} 必须装配 CombatRoomEncounter 且包含 spawnPoints");

                bool matchedExpected = false;
                var path = new NavMeshPath();
                foreach (var sp in encounter.spawnPoints)
                {
                    Assert(!string.IsNullOrEmpty(sp.enemyId) && catalog.TryGet(sp.enemyId, out var def) && def != null,
                        $"{padName} 的 spawnPoint 引用了无效或不在目录中的 enemyId：{sp.enemyId}");
                    if (sp.enemyId == expectedEnemyId) matchedExpected = true;

                    Assert(sp.point != null, $"{padName} 存在空的 spawnPoint.point");
                    Assert(NavMesh.SamplePosition(sp.point.position, out NavMeshHit spawnHit, 1.0f, NavMesh.AllAreas),
                        $"{padName}/{sp.point.name} 出生点附近无有效 NavMesh：{sp.point.position}");

                    var pace = sp.point.GetComponent<EncounterEnemyPace>();
                    Assert(pace != null && pace.patrolPoints != null && pace.patrolPoints.Length > 0,
                        $"{padName}/{sp.point.name} 必须挂载 EncounterEnemyPace 且配置 patrolPoints");
                    foreach (var wp in pace.patrolPoints)
                    {
                        Assert(wp != null, $"{padName}/{sp.point.name} 存在空 patrolPoint");
                        Assert(NavMesh.SamplePosition(wp.position, out NavMeshHit wpHit, 1.0f, NavMesh.AllAreas),
                            $"{padName}/{wp.name} 巡逻点附近无有效 NavMesh：{wp.position}");
                        Assert(NavMesh.CalculatePath(spawnHit.position, wpHit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete,
                            $"{padName}: {sp.point.name} -> {wp.name} NavMesh 路径不可达 (status={path.status})");
                    }
                }
                Assert(matchedExpected, $"{padName} 必须包含 enemyId={expectedEnemyId} 的刷怪点");
            }
        }
    }
}
#endif
