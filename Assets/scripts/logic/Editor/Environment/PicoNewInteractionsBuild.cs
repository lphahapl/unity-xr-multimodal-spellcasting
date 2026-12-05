#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NarutoVR.SealCombat;
using NarutoVR.SealCombat.Rpg;
using Unity.XR.OpenXR.Features.PICOSupport;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;
using Object = UnityEngine.Object;

namespace NarutoVR.Editor
{
    public static class PicoNewInteractionsBuild
    {
        public const string ScenePath = "Assets/Scene/PicoNewInteractionsTest.unity";
        public const string OutputPath = "Builds/Pico/NarutoVR-PICO-NewInteractions.apk";
        public const string AppId = "com.narutovr.pico.newinteractions";
        public const string ProductName = "NarutoVR 新交互体验";

        const string StagePath = "Assets/ScriptableObjects/关卡阶段配置/阶段_pico_new_interactions.asset";
        const string FallbackStagePath = "Assets/ScriptableObjects/关卡阶段配置/首章/OUTLOOK.asset";
        const string VistaConfigPath = "Assets/ScriptableObjects/观景配置/PICO新交互折光观景配置.asset";

        [MenuItem("Tools/NarutoVR/PICO/Create or Refresh New Interactions Test Scene")]
        public static void CreateOrRefreshSceneMenu()
        {
            CreateOrRefreshScene(restorePreviousScenes: false);
        }

        public static void CreateOrRefreshScene(bool restorePreviousScenes = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Cannot create/refresh PICO test scene while in Play Mode.");

            Directory.CreateDirectory("Assets/Scene");

            SceneSetup[] setup = restorePreviousScenes ? EditorSceneManager.GetSceneManagerSetup() : Array.Empty<SceneSetup>();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);

            try
            {
                var sb = new StringBuilder();
                Dictionary<string, Material> mats = Chapter01ThreeJinWhiteboxBuilder.LoadMaterialPalette();
                Chapter01ThreeJinWhiteboxBuilder.ApplyChapter1Atmosphere(mats);

                var envRoot = new GameObject("01 · 体验庭院环境");
                var interactRoot = new GameObject("02 · 三进新交互验场机关");
                var landmarkRoot = new GameObject("03 · 远景折光地标");

                BuildCourtyardFloorAndRailings(envRoot.transform, mats);

                RpgStageDefinition stage = AssetDatabase.LoadAssetAtPath<RpgStageDefinition>(StagePath);
                if (!stage) stage = AssetDatabase.LoadAssetAtPath<RpgStageDefinition>(FallbackStagePath);
                if (!stage)
                    throw new FileNotFoundException($"Missing stage asset at {StagePath} and fallback {FallbackStagePath}.");

                InstalledPlayerRig installed = ChapterPlayerAndBeltInstaller.Install(
                    scene,
                    Vector3.zero,
                    "pico-new-interactions.json",
                    stage,
                    autoLoad: false,
                    autoEnableBelt: true);

                PlaceInteractionStations(interactRoot.transform, landmarkRoot.transform, installed, mats, sb);
                Chapter01ThreeJinWhiteboxBuilder.EnsureInteractableColliders(interactRoot);

                ChapterPlayerAndBeltInstaller.BindInteractablesToPlayer(scene, installed);
                ThreeJinNarrationInstaller.InstallForStationArena(scene, installed);
                ValidateBuiltScene(scene);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new IOException($"Failed to save scene to {ScenePath}.");

                AssetDatabase.SaveAssets();
                Debug.Log($"[PICO NewInteractions] Scene created/refreshed at {ScenePath}.\n{sb}");
            }
            finally
            {
                if (restorePreviousScenes)
                {
                    if (setup.Length > 0 && setup.All(s => !string.IsNullOrEmpty(s.path)))
                        EditorSceneManager.RestoreSceneManagerSetup(setup);
                    else
                        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                }
            }
        }

        [MenuItem("Tools/NarutoVR/PICO/Build New Interactions Test APK")]
        public static void BuildFromCommandLine()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play mode before building APK.");
            Require(EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android,
                "Active build target must be Android before building PICO New Interactions APK.");
            Require(OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android)?.GetFeature<PICOFeature>()?.enabled == true,
                "PICO OpenXR feature must be enabled before building.");

            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            Require(displays.All(d => !d.running), "Close active XR display session before building.");

            ValidateVoiceAssets();

            CreateOrRefreshScene(restorePreviousScenes: true);

            string[] shaderErrors = AssetDatabase.GetDependencies(new[] { ScenePath }, true)
                .Where(path => path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase))
                .Where(path => AssetDatabase.LoadAssetAtPath<Shader>(path) is Shader shader && ShaderUtil.ShaderHasError(shader))
                .ToArray();
            Require(shaderErrors.Length == 0, "Resolve shader errors before building: " + string.Join(", ", shaderErrors));

            string fullOutput = Path.GetFullPath(OutputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOutput));

            string originalAppId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            string originalProductName = PlayerSettings.productName;
            EditorBuildSettingsScene[] originalScenes = EditorBuildSettings.scenes;
            bool originalAppBundle = EditorUserBuildSettings.buildAppBundle;
            bool originalExportProject = EditorUserBuildSettings.exportAsGoogleAndroidProject;

            try
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AppId);
                PlayerSettings.productName = ProductName;
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = OutputPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.Development
                });

                Require(report.summary.result == BuildResult.Succeeded && File.Exists(OutputPath),
                    $"APK build failed: result={report.summary.result}, errors={report.summary.totalErrors}");
                Debug.Log($"[PICO NewInteractions] APK built cleanly at {OutputPath} ({new FileInfo(OutputPath).Length} bytes).");
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, originalAppId);
                PlayerSettings.productName = originalProductName;
                EditorBuildSettings.scenes = originalScenes;
                EditorUserBuildSettings.buildAppBundle = originalAppBundle;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = originalExportProject;
                AssetDatabase.SaveAssets();
            }
        }

        static void BuildCourtyardFloorAndRailings(Transform envRoot, Dictionary<string, Material> mats)
        {
            Chapter01ThreeJinWhiteboxBuilder.CreateBox(
                envRoot, "Courtyard_Floor", new Vector3(0f, -0.05f, 10f), new Vector3(44f, 0.10f, 44f), mats["stone"]);

            Material wallMat = mats["wall"];
            Chapter01ThreeJinWhiteboxBuilder.CreateBox(
                envRoot, "Courtyard_Railing_North", new Vector3(0f, 0.425f, 31.75f), new Vector3(44f, 0.85f, 0.45f), wallMat);
            Chapter01ThreeJinWhiteboxBuilder.CreateBox(
                envRoot, "Courtyard_Railing_South", new Vector3(0f, 0.425f, -11.75f), new Vector3(44f, 0.85f, 0.45f), wallMat);
            Chapter01ThreeJinWhiteboxBuilder.CreateBox(
                envRoot, "Courtyard_Railing_West", new Vector3(-21.75f, 0.425f, 10f), new Vector3(0.45f, 0.85f, 44f), wallMat);
            Chapter01ThreeJinWhiteboxBuilder.CreateBox(
                envRoot, "Courtyard_Railing_East", new Vector3(21.75f, 0.425f, 10f), new Vector3(0.45f, 0.85f, 44f), wallMat);
        }

        static void PlaceInteractionStations(
            Transform interactRoot,
            Transform landmarkRoot,
            InstalledPlayerRig installed,
            Dictionary<string, Material> mats,
            StringBuilder sb)
        {
            // 1. 铅锤与杠杆秤 (-2.5, 0, 3.2)
            Vector3 plumbPos = new Vector3(-2.5f, 0f, 3.2f);
            GameObject plumbGo = Chapter01ThreeJinWhiteboxBuilder.PlaceHeroAsset(
                Chapter01ThreeJinWhiteboxBuilder.HeroPlumbScalePath,
                interactRoot,
                "Station_PlumbAndScale",
                "Hero_PlumbScalePlinth",
                plumbPos,
                YawFacingPlayer(plumbPos),
                3.0f,
                isLengthZ: true,
                mats["stone"],
                sb);
            Chapter01ThreeJinWhiteboxBuilder.WirePlumbAndScale(plumbGo);
            CreateStationLabel(interactRoot, "铅锤与杠杆秤\n捏合拨锤 / 换砝码 / 调秤钮", plumbPos + Vector3.up * 1.95f);

            // 2. 行旅干粮补给箱 (-1.0, 0, 4.1)
            Vector3 rationsPos = new Vector3(-1.0f, 0f, 4.1f);
            GameObject rationsGo = Chapter01ThreeJinWhiteboxBuilder.PlaceHeroAsset(
                Chapter01ThreeJinWhiteboxBuilder.HeroRationsChestPath,
                interactRoot,
                "RewardChest_EastA_Rations",
                "Hero_RationsRewardChest",
                rationsPos,
                YawFacingPlayer(rationsPos),
                1.50f,
                isLengthZ: true,
                mats["bronze"],
                sb);
            Chapter01ThreeJinWhiteboxBuilder.WireRationsChest(rationsGo);
            CreateStationLabel(interactRoot, "行旅干粮补给箱\n捏合开箱领干粮", rationsPos + Vector3.up * 1.65f);

            // 3. 醒神松墨补给架 (1.0, 0, 4.1)
            Vector3 rackPos = new Vector3(1.0f, 0f, 4.1f);
            var rackGo = new GameObject("SupplyRack_EastB_SongmoInk");
            rackGo.transform.SetParent(interactRoot, false);
            rackGo.transform.localPosition = rackPos;
            rackGo.transform.localRotation = YawFacingPlayer(rackPos);
            Chapter01ThreeJinWhiteboxBuilder.BuildSongmoInkRackVisuals(rackGo.transform, mats);
            Chapter01ThreeJinWhiteboxBuilder.WirePineInkRack(rackGo, installed.PineInkSupply);
            CreateStationLabel(interactRoot, "醒神松墨补给架\n捏合取松墨回度力", rackPos + Vector3.up * 1.65f);

            // 4. 三镜折光窥天台 (2.5, 0, 3.2)
            Vector3 scopePos = new Vector3(2.5f, 0f, 3.2f);
            GameObject scopeGo = Chapter01ThreeJinWhiteboxBuilder.PlaceHeroAsset(
                Chapter01ThreeJinWhiteboxBuilder.HeroSightingScopePath,
                interactRoot,
                "Empty7_Hero_BronzeSightingScope",
                "Hero_BronzeSightingScope",
                scopePos,
                YawFacingPlayer(scopePos),
                1.65f,
                isLengthZ: false,
                mats["bronze"],
                sb);
            Chapter01ThreeJinWhiteboxBuilder.WireOpticalSightingScope(scopeGo);
            if (scopeGo && scopeGo.TryGetComponent<OpticalVistaController>(out var vista) && vista)
            {
                OpticalVistaConfigSO picoVista = AssetDatabase.LoadAssetAtPath<OpticalVistaConfigSO>(VistaConfigPath);
                if (picoVista)
                {
                    vista.config = picoVista;
                    if (picoVista.completionFlowNode) vista.completionFlowNode = picoVista.completionFlowNode;
                    if (vista.opticalRayLine && picoVista.lightBeamMaterial)
                        vista.opticalRayLine.sharedMaterial = picoVista.lightBeamMaterial;
                }
                vista.UpdateOpticalRay();
            }
            CreateStationLabel(interactRoot, "三镜折光窥天台\n捏合入镜 / 握拳调镜 / 张掌归位", scopePos + Vector3.up * 1.95f);

            // 5. 考工搜索木匣 (-4.8, 0, 2.2) & 讲经翻页台 (-4.2, 0, -0.8)
            Vector3 lootPos = new Vector3(-4.8f, 0f, 2.2f);
            GameObject lootGo = Chapter01ThreeJinWhiteboxBuilder.PlaceHeroAsset(
                Chapter01ThreeJinWhiteboxBuilder.HeroRationsChestPath,
                interactRoot,
                "SearchContainer_West_DrawerChest",
                "Hero_RationsRewardChest",
                lootPos,
                YawFacingPlayer(lootPos),
                1.30f,
                isLengthZ: true,
                mats["bronze"],
                sb);
            Chapter01ThreeJinWhiteboxBuilder.WireLootChest(lootGo, "Flow_ThreeJin_WestWorkshopChest");
            CreateStationLabel(interactRoot, "考工搜索木匣\n捏合掀盖探查", lootPos + Vector3.up * 1.65f);

            Vector3 lecternPos = new Vector3(-4.2f, 0f, -0.8f);
            float lecternYaw = Mathf.Atan2(-lecternPos.x, -lecternPos.z) * Mathf.Rad2Deg;
            Chapter01ThreeJinWhiteboxBuilder.BuildInteractiveLecternAndBook(interactRoot, mats, lecternPos, lecternYaw, sb);
            CreateStationLabel(interactRoot, "《考工图录》翻页台\n伸手轻拨翻页", lecternPos + Vector3.up * 1.80f);

            // 6. 运转水车 & 青铜传动轴 (+5.8, 0, 6.5)
            Vector3 wheelPos = new Vector3(5.8f, 0f, 6.5f);
            GameObject wheelGo = Chapter01ThreeJinWhiteboxBuilder.PlaceHeroWaterwheel(
                Chapter01ThreeJinWhiteboxBuilder.HeroWaterwheelPath,
                interactRoot,
                "Hero_BronzeWaterwheel",
                wheelPos,
                3.20f,
                mats["bronze"],
                sb);
            Chapter01ThreeJinWhiteboxBuilder.WireWaterwheelRotator(wheelGo);

            Vector3 shaftPos = new Vector3(5.2f, 0.35f, 3.6f);
            GameObject shaftGo = Chapter01ThreeJinWhiteboxBuilder.PlaceGreybox(
                Chapter01ThreeJinWhiteboxBuilder.Gb08HydroDriveShaftPath,
                interactRoot,
                "GB08_HydroBronzeDriveShaft",
                shaftPos,
                Quaternion.identity,
                Vector3.one,
                mats);
            Chapter01ThreeJinWhiteboxBuilder.WireDriveShaftRotator(shaftGo);
            CreateStationLabel(interactRoot, "水轮传动组", wheelPos + Vector3.up * 3.55f);

            // 7. 远景地标（供高空 3 镜预设俯瞰）
            Chapter01ThreeJinWhiteboxBuilder.CreateBox(
                landmarkRoot, "Landmark_Tianyi_StoneDais", new Vector3(0f, 0.75f, 20.0f), new Vector3(11.0f, 1.50f, 11.0f), mats["stone"]);
            Chapter01ThreeJinWhiteboxBuilder.PlacePrefab(
                Chapter01ThreeJinWhiteboxBuilder.TianyiPavilionPath,
                landmarkRoot,
                "Landmark_TianyiPavilion",
                new Vector3(0f, 1.5f, 20.0f),
                Quaternion.identity,
                Vector3.one * 1.25f);
            Chapter01ThreeJinWhiteboxBuilder.PlacePrefab(
                Chapter01ThreeJinWhiteboxBuilder.TianyiDaisPath,
                landmarkRoot,
                "Landmark_TianyiDais",
                new Vector3(0f, 1.5f, 20.0f),
                Quaternion.identity,
                Vector3.one * 1.05f);
            Chapter01ThreeJinWhiteboxBuilder.PlacePrefab(
                Chapter01ThreeJinWhiteboxBuilder.BrokenArmillaryPath,
                landmarkRoot,
                "Landmark_BrokenArmillary",
                new Vector3(0f, 2.06f, 20.0f),
                Quaternion.Euler(0f, 25f, 0f),
                Vector3.one * 1.15f);

            var cliffCluster = new GameObject("Landmark_CliffBeam").transform;
            cliffCluster.SetParent(landmarkRoot, false);
            cliffCluster.localPosition = new Vector3(18.0f, 2.0f, 38.0f);
            Chapter01ThreeJinWhiteboxBuilder.PlacePrefab(
                Chapter01ThreeJinWhiteboxBuilder.GraniteSpirePath,
                cliffCluster,
                "Landmark_CliffPillar",
                new Vector3(0f, -2.0f, 0f),
                Quaternion.Euler(0f, -28f, 0f),
                new Vector3(0.85f, 0.90f, 0.85f));
            Chapter01ThreeJinWhiteboxBuilder.CreateBox(
                cliffCluster, "Landmark_Cliff_Plinth", new Vector3(0f, 3.0f, 0f), new Vector3(3.0f, 6.0f, 3.0f), mats["cliff"]);
            Chapter01ThreeJinWhiteboxBuilder.CreateBox(
                cliffCluster, "Landmark_BronzeBeam_Pylon", new Vector3(0f, 8.0f, 0f), new Vector3(2.2f, 5.0f, 2.2f), mats["bronze"]);
            GameObject beam = Chapter01ThreeJinWhiteboxBuilder.CreateBox(
                cliffCluster, "Landmark_BronzeBeam_Span", new Vector3(-1.5f, 10.6f, 0f), new Vector3(18.0f, 1.4f, 1.6f), mats["bronze"]);
            beam.transform.localRotation = Quaternion.Euler(0f, -15f, -5f);
        }

        static Quaternion YawFacingPlayer(Vector3 worldPos)
        {
            Vector3 toOrigin = new Vector3(-worldPos.x, 0f, -worldPos.z);
            if (toOrigin.sqrMagnitude < 0.0001f) return Quaternion.identity;
            return Quaternion.LookRotation(toOrigin.normalized, Vector3.up);
        }

        static void CreateStationLabel(Transform parent, string text, Vector3 pos)
        {
            var go = new GameObject("Label_" + text.Split('\n')[0]);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Vector3 fromEye = pos - new Vector3(0f, pos.y, 0f);
            if (fromEye.sqrMagnitude > 0.0001f)
                go.transform.rotation = Quaternion.LookRotation(fromEye.normalized, Vector3.up);

            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = 36;
            tm.characterSize = 0.032f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.98f, 0.95f, 0.84f, 1f);
        }

        static void ValidateBuiltScene(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            LinearRpgController[] players = roots.SelectMany(r => r.GetComponentsInChildren<LinearRpgController>(true))
                .Where(p => p && p.isActiveAndEnabled).ToArray();
            Require(players.Length == 1, $"{ScenePath} requires 1 active LinearRpgController (found {players.Length}).");

            LinearRpgController player = players[0];
            var lab = player.handTracking ? player.handTracking : (player.skills ? player.skills.lab : null);
            Require(lab && lab.isActiveAndEnabled && lab.recordingOrigin && lab.xrHandsSource && lab.xrHandsSource.IsConfigured,
                $"{ScenePath} has invalid XR Hands configuration on player.");
            Require(player.locomotion && player.locomotion.head, $"{ScenePath} is missing player locomotion head.");

            int pickupCount = roots.SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true))
                .Count(b => b is IHandPickupSource);
            Require(pickupCount > 0, $"{ScenePath} has no IHandPickupSource providers.");
        }

        internal static void ValidateVoiceAssets()
        {
            string root = Path.Combine(Application.streamingAssetsPath, "SkillVoice");
            string manifestPath = Path.Combine(root, "model-manifest.json");
            Require(File.Exists(manifestPath), "The PICO build is missing its offline voice model manifest.");
            var manifest = JsonUtility.FromJson<NativeVoiceModelFiles.Manifest>(File.ReadAllText(manifestPath));
            NativeVoiceModelFiles.ValidateManifest(manifest);
            foreach (var entry in manifest.files)
            {
                string path = Path.Combine(root, entry.name);
                Require(File.Exists(path) && new FileInfo(path).Length == entry.bytes,
                    $"Offline voice model file is missing or has wrong byte length: {entry.name}.");
                Require(NativeVoiceModelFiles.Hash(File.ReadAllBytes(path)) == entry.sha256,
                    $"Offline voice model file does not match the manifest: {entry.name}.");
            }
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new BuildFailedException(message);
        }
    }
}
#endif
