using System;
using System.IO;
using Unity.XR.OpenXR.Features.PICOSupport;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.XR.OpenXR;

namespace NarutoVR.Editor
{
    public static class LoreBookDeviceBuild
    {
        private const string OutputPath = "Builds/Quest/NarutoVR-LoreBookLab.apk";
        private const string ResultPath = "Logs/lorebook-device-build-result.json";

        private const string PicoOutputPath = "Builds/Pico/NarutoVR-PICO-LoreBookLab.apk";
        private const string PicoResultPath = "Logs/lorebook-pico-build-result.json";
        private const string PicoApplicationId = "com.narutovr.pico.lorebooklab";
        private const string PicoProductName = "考工图录翻页测试";

        [MenuItem("Tools/NarutoVR/LoreBook/Build Quest LoreBook APK")]
        public static void BuildMenu()
        {
            ExecuteBuild(false);
        }

        [MenuItem("Tools/NarutoVR/LoreBook/Build PICO LoreBook APK")]
        public static void BuildPicoMenu()
        {
            ExecuteBuild(true);
        }

        public static void BuildBatch()
        {
            bool ok = ExecuteBuild(false);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static void BuildPicoBatch()
        {
            bool ok = ExecuteBuild(true);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static bool ExecuteBuild(bool targetPico)
        {
            string outPath = targetPico ? PicoOutputPath : OutputPath;
            string resPath = targetPico ? PicoResultPath : ResultPath;
            string targetAppId = targetPico ? PicoApplicationId : "com.narutovr.lorebooklab";

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                string err = $"当前平台为 {EditorUserBuildSettings.activeBuildTarget}，需先切换为 BuildTarget.Android 后再打包。";
                Debug.LogError("[LoreBookDeviceBuild] " + err);
                WriteResult(resPath, outPath, false, "WrongPlatform", 1, 0, 0, err);
                return false;
            }

            if (targetPico)
            {
                bool picoEnabled = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android)?
                    .GetFeature<PICOFeature>()?.enabled == true;
                if (!picoEnabled)
                {
                    string err = "PICO OpenXR (PICOFeature) 未启用，请先在 XR Plug-in Management -> OpenXR (Android) 中勾选 PICO Support。";
                    Debug.LogError("[LoreBookDeviceBuild] " + err);
                    WriteResult(resPath, outPath, false, "PicoOpenXrDisabled", 1, 0, 0, err);
                    return false;
                }
            }

            LoreBookLabBuilder.BuildAll();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(resPath)));

            string originalId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            string originalProductName = PlayerSettings.productName;
            EditorBuildSettingsScene[] originalScenes = EditorBuildSettings.scenes;
            bool originalAppBundle = EditorUserBuildSettings.buildAppBundle;
            bool originalExportProject = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            string originalGradle = Environment.GetEnvironmentVariable("GRADLE_USER_HOME");
            string originalUnityGradle = AndroidExternalToolsSettings.Gradle.userHomePath;

            try
            {
                string gradleHome = Path.GetFullPath(".build-cache/gradle");
                Directory.CreateDirectory(gradleHome);
                Environment.SetEnvironmentVariable("GRADLE_USER_HOME", gradleHome);
                AndroidExternalToolsSettings.Gradle.userHomePath = gradleHome;

                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, targetAppId);
                if (targetPico)
                {
                    PlayerSettings.productName = PicoProductName;
                }
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(LoreBookLabBuilder.ScenePath, true) };
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

                var opts = new BuildPlayerOptions
                {
                    scenes = new[] { LoreBookLabBuilder.ScenePath },
                    locationPathName = outPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.Development
                };

                BuildReport report = BuildPipeline.BuildPlayer(opts);
                BuildSummary s = report.summary;
                bool passed = s.result == BuildResult.Succeeded && File.Exists(outPath);
                WriteResult(resPath, outPath, passed, s.result.ToString(), s.totalErrors, s.totalWarnings, s.totalSize,
                    passed ? "" : $"Build ended: {s.result}");
                Debug.Log($"[LoreBookDeviceBuild] PICO={targetPico}, Result={s.result}, Output={outPath}, Errors={s.totalErrors}, Warnings={s.totalWarnings}");
                return passed;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                WriteResult(resPath, outPath, false, "Exception", 1, 0, 0, ex.ToString());
                return false;
            }
            finally
            {
                Environment.SetEnvironmentVariable("GRADLE_USER_HOME", originalGradle);
                AndroidExternalToolsSettings.Gradle.userHomePath = originalUnityGradle;
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, originalId);
                PlayerSettings.productName = originalProductName;
                EditorBuildSettings.scenes = originalScenes;
                EditorUserBuildSettings.buildAppBundle = originalAppBundle;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = originalExportProject;
                AssetDatabase.SaveAssets();
            }
        }

        private static void WriteResult(string resPath, string outPath, bool passed, string result, int errors, int warnings, ulong size, string error)
        {
            var data = new ResultPayload
            {
                utc = DateTime.UtcNow.ToString("o"),
                passed = passed,
                outputPath = outPath,
                result = result,
                totalErrors = errors,
                totalWarnings = warnings,
                totalSize = size,
                error = error
            };
            File.WriteAllText(resPath, EditorJsonUtility.ToJson(data, true));
        }

        [Serializable]
        private sealed class ResultPayload
        {
            public string utc;
            public bool passed;
            public string outputPath;
            public string result;
            public int totalErrors;
            public int totalWarnings;
            public ulong totalSize;
            public string error;
        }
    }
}
