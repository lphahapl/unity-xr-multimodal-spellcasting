#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.UI;
using Unity.XR.OpenXR.Features.PICOSupport;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;

namespace NarutoVR.Editor
{
    /// <summary>
    /// 《考工律度》全闭环 PICO 真机打包器：
    /// 打包 [0] MainMenu -> [1] Chapter01_ThreeJinWhitebox -> [2] Chapter02_SuspendedPath_V3Whitebox，
    /// 输出至 Builds/Pico/NarutoVR-PICO-FullCampaign.apk (com.narutovr.pico.kaogong)。
    /// 对全部场景仅执行只读校验，绝不修改或重烤任何关卡内容。
    /// </summary>
    public static class PicoFullCampaignBuild
    {
        public static readonly string[] CampaignScenes =
        {
            CampaignSceneCatalog.MainMenuScenePath,
            CampaignSceneCatalog.Chapter01ScenePath,
            CampaignSceneCatalog.Chapter02ScenePath
        };

        public const string OutputPath = "Builds/Pico/NarutoVR-PICO-FullCampaign.apk";
        public const string AppId = "com.narutovr.pico.kaogong";
        public const string ProductName = "考工律度";

        [MenuItem("Tools/NarutoVR/PICO/Build Full Campaign APK")]
        public static void BuildInteractive() => BuildCore();

        public static void BuildFromCommandLine()
        {
            try
            {
                BuildCore();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildCore()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play mode before building APK.");
            Require(EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android,
                "Active build target must be Android before building PICO FullCampaign APK.");
            Require(OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android)?.GetFeature<PICOFeature>()?.enabled == true,
                "PICO OpenXR feature must be enabled before building.");

            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            Require(displays.All(d => !d.running), "Close active XR display session before building.");

            PicoNewInteractionsBuild.ValidateVoiceAssets();

            for (int i = 0; i < SceneManager.sceneCount; i++)
                Require(!SceneManager.GetSceneAt(i).isDirty, "Save open scenes before building FullCampaign APK.");

            foreach (string s in CampaignScenes)
                Require(File.Exists(s), $"Required campaign scene missing: {s}");

            string[] shaderErrors = AssetDatabase.GetDependencies(CampaignScenes, true)
                .Where(path => path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase))
                .Where(path => AssetDatabase.LoadAssetAtPath<Shader>(path) is Shader shader && ShaderUtil.ShaderHasError(shader))
                .ToArray();
            Require(shaderErrors.Length == 0, "Resolve shader errors before building: " + string.Join(", ", shaderErrors));

            ValidateAllCampaignScenesReadOnly();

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
                EditorBuildSettings.scenes = CampaignScenes.Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = CampaignScenes,
                    locationPathName = OutputPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.Development
                });

                Require(report.summary.result == BuildResult.Succeeded && File.Exists(OutputPath),
                    $"APK build failed: result={report.summary.result}, errors={report.summary.totalErrors}");
                Debug.Log($"[PICO FullCampaign] APK built cleanly at {OutputPath} ({new FileInfo(OutputPath).Length} bytes).");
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

        static void ValidateAllCampaignScenesReadOnly()
        {
            var audioBank = Resources.Load<KaogongUIAudioBank>("KaogongUI/KaogongUIAudioBank");
            Require(audioBank && audioBank.confirmClip && audioBank.backClip && audioBank.openClip && audioBank.hoverClip,
                "KaogongUIAudioBank.asset or one of its 4 AudioClips is missing.");

            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                // 1. 校验 MainMenu.unity
                var menuScene = EditorSceneManager.OpenScene(CampaignSceneCatalog.MainMenuScenePath, OpenSceneMode.Single);
                Require(menuScene.IsValid() && menuScene.isLoaded, "Failed to open MainMenu.unity.");
                var menuRoots = menuScene.GetRootGameObjects();
                Require(InScene<UIManager>(menuRoots).Length == 1, "MainMenu requires 1 UIManager.");
                Require(InScene<MainMenuPanel>(menuRoots).Length == 1, "MainMenu requires MainMenuPanel.");
                Require(InScene<SaveSlotPanel>(menuRoots).Length == 1, "MainMenu requires SaveSlotPanel.");
                Require(InScene<SettingsPanel>(menuRoots).Length == 1, "MainMenu requires SettingsPanel.");
                Require(InScene<ConfirmDialogPanel>(menuRoots).Length == 1, "MainMenu requires ConfirmDialogPanel.");
                Require(InScene<MainMenuHandInputProvider>(menuRoots).Length == 1, "MainMenu requires MainMenuHandInputProvider.");
                var mainCam = Camera.main;
                Require(mainCam && mainCam.GetComponent<TrackedPoseDriver>(), "MainMenu Camera.main requires TrackedPoseDriver.");
                Debug.Log("[PICO FullCampaign] Verified MainMenu.unity (UIManager, 4 UI panels, HandInput, TrackedPoseDriver, AudioBank).");

                // 2. 校验两章正式游玩场景（只读）
                ValidateGameplayScene(CampaignSceneCatalog.Chapter01ScenePath);
                ValidateGameplayScene(CampaignSceneCatalog.Chapter02ScenePath);
            }
            finally
            {
                if (setup.Length > 0 && setup.All(s => !string.IsNullOrEmpty(s.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        static void ValidateGameplayScene(string scenePath)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Require(scene.IsValid() && scene.isLoaded, $"Failed to open gameplay scene: {scenePath}");
            var roots = scene.GetRootGameObjects();
            var players = InScene<LinearRpgController>(roots).Where(p => p && p.isActiveAndEnabled).ToArray();
            Require(players.Length == 1, $"{scenePath} requires 1 active LinearRpgController (found {players.Length}).");

            var player = players[0];
            var lab = player.handTracking ? player.handTracking : (player.skills ? player.skills.lab : null);
            Require(lab && lab.isActiveAndEnabled && lab.recordingOrigin && lab.xrHandsSource && lab.xrHandsSource.IsConfigured,
                $"{scenePath} has invalid XR Hands configuration on player.");
            Require(player.locomotion && player.locomotion.head, $"{scenePath} is missing locomotion head.");
            Require(player.wristMenu != null, $"{scenePath} is missing wristMenu reference.");
            Debug.Log($"[PICO FullCampaign] Verified {scenePath} (LinearRpgController, XR Hands, locomotion head, wristMenu).");
        }

        static T[] InScene<T>(GameObject[] roots) where T : Component =>
            roots.SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

        static void Require(bool condition, string message)
        {
            if (!condition) throw new BuildFailedException(message);
        }
    }
}
#endif
