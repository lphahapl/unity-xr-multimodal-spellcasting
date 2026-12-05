#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SealCombat;
using NarutoVR.SealCombat.Rpg;
using Unity.XR.OpenXR.Features.PICOSupport;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;

namespace NarutoVR.Editor
{
    /// <summary>
    /// 第一章（三进重制完整新场景）PICO 独立体验包构建器。
    /// 构建产物：Builds/Pico/NarutoVR-PICO-ThreeJin.apk (com.narutovr.pico.threejin)
    /// </summary>
    public static class PicoThreeJinBuild
    {
        public const string ScenePath = Chapter01ThreeJinWhiteboxBuilder.TargetScenePath;
        public const string OutputPath = "Builds/Pico/NarutoVR-PICO-ThreeJin.apk";
        public const string AppId = "com.narutovr.pico.threejin";
        public const string ProductName = "考工律度 三进新场景";

        [MenuItem("Tools/NarutoVR/PICO/Build Three-Jin Scene APK")]
        public static void BuildFromCommandLine()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play mode before building APK.");
            Require(EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android,
                "Active build target must be Android before building PICO Three-Jin APK.");
            Require(OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android)?.GetFeature<PICOFeature>()?.enabled == true,
                "PICO OpenXR feature must be enabled before building.");

            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            Require(displays.All(d => !d.running), "Close active XR display session before building.");

            PicoNewInteractionsBuild.ValidateVoiceAssets();

            Scene scene = Chapter01ThreeJinWhiteboxBuilder.BuildPlayableScene();
            ValidateThreeJinPlayableScene(scene);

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
                Debug.Log($"[PICO ThreeJin] APK built cleanly at {OutputPath} ({new FileInfo(OutputPath).Length} bytes).");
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

        internal static void ValidateThreeJinPlayableScene(Scene scene)
        {
            Require(scene.IsValid() && scene.isLoaded, $"{ScenePath} must be valid and loaded.");
            GameObject[] roots = scene.GetRootGameObjects();

            LinearRpgController[] players = roots.SelectMany(r => r.GetComponentsInChildren<LinearRpgController>(true))
                .Where(p => p && p.isActiveAndEnabled).ToArray();
            Require(players.Length == 1, $"{ScenePath} requires 1 active LinearRpgController (found {players.Length}).");

            LinearRpgController player = players[0];
            var lab = player.handTracking ? player.handTracking : (player.skills ? player.skills.lab : null);
            Require(lab && lab.isActiveAndEnabled && lab.recordingOrigin && lab.xrHandsSource && lab.xrHandsSource.IsConfigured,
                $"{ScenePath} has invalid XR Hands configuration on player.");
            Require(player.locomotion && player.locomotion.head, $"{ScenePath} is missing player locomotion head.");

            var scheduler = player.GetComponent<NarrationScheduler>();
            var router = player.GetComponent<ChapterNarrationRouter>();
            Require(scheduler && scheduler.controller && scheduler.subtitleLabel,
                $"{ScenePath} is missing NarrationScheduler / controller / subtitleLabel.");
            Require(router && router.defaultScript && router.rules != null && router.rules.Count >= 5,
                $"{ScenePath} is missing ChapterNarrationRouter or routing rules.");

            OptionalNarrationTrigger[] triggers = roots.SelectMany(r => r.GetComponentsInChildren<OptionalNarrationTrigger>(true)).ToArray();
            Require(triggers.Length >= 15, $"{ScenePath} expected >= 15 OptionalNarrationTriggers (found {triggers.Length}).");

            // 确保 GB03 石阶与 GB14 平桥均具备碰撞体以防踩空
            foreach (var r in roots)
            {
                if (!r) continue;
                foreach (var tf in r.GetComponentsInChildren<Transform>(true))
                {
                    if (!tf) continue;
                    if (tf.name.StartsWith("GB03_SteppedTerraceStairs", StringComparison.Ordinal) ||
                        tf.name.StartsWith("GB14_FlatStoneCanalBridge", StringComparison.Ordinal))
                    {
                        Require(tf.GetComponentInChildren<Collider>(true) != null,
                            $"{ScenePath} walkable structure '{tf.name}' is missing Collider.");
                    }
                }
            }

            // 校验台本里所有条目的音频资源均可加载
            var script = router.defaultScript;
            foreach (var sec in script.sections)
            {
                if (sec?.lines == null) continue;
                foreach (var line in sec.lines)
                {
                    if (line == null || string.IsNullOrWhiteSpace(line.audioFileName)) continue;
                    AudioClip clip = NarrationLine.LoadClip(line.audioFileName);
                    Require(clip != null, $"{ScenePath} missing AudioClip for line {line.lineId}: {line.audioFileName}");
                }
            }
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new BuildFailedException(message);
        }
    }
}
#endif
