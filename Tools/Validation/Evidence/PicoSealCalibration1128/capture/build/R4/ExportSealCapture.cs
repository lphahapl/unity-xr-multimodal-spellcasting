using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using NarutoVR.SealLab;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.Hands.OpenXR;
using Unity.XR.OpenXR.Features.PICOSupport;

public static class ExportSealCapture
{
    const string BaseScene = "Assets/Scene/SealLabSteamLink.unity";
    const string ScenePath = "Assets/Scene/PicoSealCapture.unity";
    const string Package = "com.narutovr.pico.sealcapture";
    static void Require(bool ok, string check)
    {
        if (!ok) throw new InvalidOperationException(check);
        Debug.Log("SEAL_CAPTURE_CHECK " + check);
    }

    public static void Run()
    {
        try
        {
            var display = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(display);
            var android = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            var desktop = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            Require(display.All(d => !d.running) && !desktop.InitManagerOnStart && desktop.Manager.activeLoaders.Count == 0, "desktop XR off, zero active XR displays");
            Require(android.InitManagerOnStart && android.Manager.activeLoaders.Any(l => l is OpenXRLoader), "Android initializes OpenXR loader");
            var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            var priorFeatures = openxr.GetFeatures().Where(f=>f && f.enabled).Select(f=>f.GetType().FullName).ToHashSet();
            UnityEditor.XR.OpenXR.Features.FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
            openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            var rgb = openxr.GetFeatures().Single(f=>f && f.GetType().Name=="PicoRgbFeature");
            var details = new SerializedObject(rgb);
            Require(details.FindProperty("featureIdInternal").stringValue=="narutovr.openxr.pico.rgb-capture","Camera feature ID narutovr.openxr.pico.rgb-capture");
            var importer=AssetImporter.GetAtPath("Assets/Plugins/Android/arm64-v8a/libpico_rgb_capture.so") as PluginImporter;
            Require(importer && importer.GetCompatibleWithPlatform(BuildTarget.Android) && !importer.GetCompatibleWithEditor() && importer.GetPlatformData(BuildTarget.Android,"CPU")=="ARM64","capture plugin Android ARM64 only");
            var extensions = details.FindProperty("openxrExtensionStrings").stringValue.Split(' ');
            Require(extensions.Contains("XR_PICO_camera_image") && extensions.Contains("XR_EXT_future"),"RGB extension declarations " + string.Join(" ",extensions));
            rgb.enabled=true;
            EditorUtility.SetDirty(rgb);
            AssetDatabase.SaveAssets();
            var enabled = openxr.GetFeatures().Where(f=>f && f.enabled).Select(f=>f.GetType().FullName).ToHashSet();
            Require(priorFeatures.IsSubsetOf(enabled) && rgb.enabled, "Camera feature enabled with prior XR set " + string.Join(", ", enabled.OrderBy(k=>k)));
            Require(openxr.GetFeature<PICOFeature>().enabled && openxr.GetFeature<HandTracking>().enabled, "PICOFeature and XR Hands tracking enabled");
            Require(PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64, "ARM64");

            var scene = EditorSceneManager.OpenScene(BaseScene, OpenSceneMode.Single);
            var lab = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<NarutoVR.SealLab.SealLab>(true)).Single();
            var view = lab.GetComponent<SealLabView>();
            var camera = Camera.main;
            Require(camera && camera.GetComponents<Behaviour>().Any(b => b && b.enabled && b.GetType().Name == "TrackedPoseDriver"), "tracked CenterEye camera");
            Require(lab.xrHandsSource && lab.xrHandsSource.IsConfigured && lab.recordingOrigin && view && view.statusText && view.chineseFont, "two distinct XR hands + origin + status + Noto");
            var canvas = view.statusText.canvas;
            Require(canvas.renderMode == RenderMode.WorldSpace && canvas.transform.IsChildOf(camera.transform), "world-space cue panel follows tracking camera");
            canvas.worldCamera = camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.03f, .035f, .05f);
            lab.gameObject.AddComponent<SealCalibrationSession>();
            Debug.Log("SEAL_CAPTURE_PROTOCOL " + SealCalibrationSession.ValidateProtocol());
            Require(EditorSceneManager.SaveScene(scene, ScenePath), "isolated capture scene saved");
            var saved = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var savedSession = saved.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<SealCalibrationSession>(true)).Single();
            Require(savedSession.GetComponent<SealLabView>().statusText.canvas.worldCamera == Camera.main &&
                savedSession.GetComponent<NarutoVR.SealLab.SealLab>().xrHandsSource.IsConfigured, "scene reopened and XR / UI / capture component verified");
            EditorBuildSettings.scenes = new [] { new EditorBuildSettingsScene(ScenePath, true) };
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, Package);
            PlayerSettings.productName = "PICO 结印采集";
            PlayerSettings.bundleVersion = "1.3.0";
            PlayerSettings.Android.bundleVersionCode = 4;
            var addressables = AddressableAssetSettingsDefaultObject.Settings;
            if (addressables) addressables.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
            AssetDatabase.SaveAssets();
            string path = Environment.GetEnvironmentVariable("SEAL_CAPTURE_EXPORT");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new [] { ScenePath }, target = BuildTarget.Android,
                locationPathName = path,
                options = BuildOptions.Development | BuildOptions.AcceptExternalModificationsToPlayer | BuildOptions.DetailedBuildReport
            });
            Require(report.summary.result == BuildResult.Succeeded, "Android IL2CPP export succeeded");
            Require(report.packedAssets.SelectMany(a => a.contents).Any(a => a.sourceAssetPath.EndsWith("NotoSansCJKsc-Regular.otf")), "Chinese font packed");
            var packedPaths=report.packedAssets.SelectMany(a=>a.contents)
                .Select(a=>a.sourceAssetPath.Replace((char)92,'/')).ToHashSet(StringComparer.Ordinal);
            var packageManifest=Environment.GetEnvironmentVariable("R4_PACKED_ASSET_PATHS");
            var expectedImages=File.ReadAllLines(packageManifest).Where(p=>p.Length>0).Distinct().ToArray();
            Require(expectedImages.Length>=5,"guide assets in frozen manifest");
            foreach(var imagePath in expectedImages)
            {
                var image=AssetDatabase.LoadAssetAtPath<Texture2D>(imagePath);
                Require(image && image.width>=64 && image.height>=64 && packedPaths.Contains(imagePath),
                    "guide image packed " + imagePath + " " + (image ? image.width+"x"+image.height : "missing"));
            }
            var plan=SealCalibrationSession.BuildPlan(new[]{"律印","规印","衡印","矩印","准印"}, 1128);
            Require(plan.Count==45 && plan.Count(t=>t.trialKind=="heng-covered-entry")==3,"five-seal plan: 45 trials, three covered entries");
            Debug.Log("SEAL_CAPTURE_EXPORT_PASS " + path);
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
