using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SealCombat.Diagnostics;
using NarutoVR.SealCombat.Editor;
using NarutoVR.SealLab;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using Oculus.Interaction.Input.UnityXR;
using Unity.XR.CoreUtils;
using Unity.XR.OpenXR.Features.PICOSupport;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;
using MetaHand = Oculus.Interaction.Input.Hand;

namespace NarutoVR.Editor
{
    public static class PicoLocomotionCaptureBuild
    {
        public const string ScenePath = "Assets/Scene/PicoLocomotionCapture.unity";
        public const string OutputPath = "Builds/Pico/NarutoVR-PICO-LocomotionCapture.apk";
        public const string CaptureApplicationId = "com.narutovr.pico.capture";
        public const string CaptureProductName = "NarutoVR 手势采集";

        const string SdkRoot = "Packages/com.meta.xr.sdk.interaction/Runtime/UnityXR/Prefabs/";
        const string AssetFolder = "Assets/scripts/logic/Diagnostics/LocomotionCapture";
        const string FloorMaterialPath = AssetFolder + "/CaptureFloor.mat";
        const string LineMaterialPath = AssetFolder + "/CaptureLine.mat";

        [MenuItem("Tools/NarutoVR/Create or Refresh PICO Locomotion Capture Scene")]
        public static void CreateOrRefreshSceneMenu()
        {
            CreateOrRefreshScene(restorePreviousScenes: false);
        }

        public static void CreateOrRefreshScene(bool restorePreviousScenes = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Cannot create/refresh capture scene while in Play Mode.");

            Directory.CreateDirectory("Assets/Scene");
            Directory.CreateDirectory(AssetFolder);

            var floorMat = EnsureMaterial(FloorMaterialPath, "Universal Render Pipeline/Unlit", "_BaseColor", new Color(0.06f, 0.08f, 0.12f, 1f));
            var lineMat = EnsureMaterial(LineMaterialPath, "Sprites/Default", "_Color", Color.white);
            var poseSettings = OfficialHandPoseSetup.EnsureProfile();

            var rigAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SdkRoot + "XROriginCameraRig.prefab");
            if (!rigAsset) throw new FileNotFoundException("Missing SDK XROriginCameraRig.prefab at " + SdkRoot);

            var leftVisualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SdkRoot + "Hands/UnityXRHandVisualLeft.prefab");
            var rightVisualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SdkRoot + "Hands/UnityXRHandVisualRight.prefab");
            if (!leftVisualPrefab || !rightVisualPrefab)
                throw new FileNotFoundException("Missing UnityXRHandVisualLeft/Right prefabs under " + SdkRoot + "Hands/");

            var setup = restorePreviousScenes ? EditorSceneManager.GetSceneManagerSetup() : Array.Empty<SceneSetup>();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);

            try
            {
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigAsset, scene);
                rig.name = "XROriginCameraRig";
                var origin = rig.GetComponent<XROrigin>();
                if (!origin || !origin.Camera || !origin.CameraFloorOffsetObject)
                    throw new InvalidOperationException("XROriginCameraRig is missing XROrigin / Camera / CameraFloorOffsetObject.");

                var cam = origin.Camera;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.07f, 0.09f, 0.13f, 1f);
                if (!cam.GetComponent<UniversalAdditionalCameraData>())
                    cam.gameObject.AddComponent<UniversalAdditionalCameraData>();

                var tracking = origin.CameraFloorOffsetObject.transform;
                var sources = new GameObject("XR Hands actual tracking");
                sources.transform.SetParent(rig.transform, false);
                var transformer = sources.AddComponent<TransformTrackingToWorldTransformer>();
                SetObjectRef(transformer, "TrackingSpace", tracking);

                var xrSource = sources.AddComponent<SealXRHandsSource>();
                xrSource.leftHand = MakeRawHand(sources.transform, "Left", Handedness.Left, transformer);
                xrSource.rightHand = MakeRawHand(sources.transform, "Right", Handedness.Right, transformer);

                var leftVisual = ((GameObject)PrefabUtility.InstantiatePrefab(leftVisualPrefab, sources.transform)).GetComponent<HandVisual>();
                var rightVisual = ((GameObject)PrefabUtility.InstantiatePrefab(rightVisualPrefab, sources.transform)).GetComponent<HandVisual>();
                leftVisual.InjectHand(xrSource.leftHand);
                rightVisual.InjectHand(xrSource.rightHand);
                PrefabUtility.RecordPrefabInstancePropertyModifications(leftVisual);
                PrefabUtility.RecordPrefabInstancePropertyModifications(rightVisual);

                var lightGo = new GameObject("Directional Light");
                SceneManager.MoveGameObjectToScene(lightGo, scene);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 0.9f;
                light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

                var groundGo = GameObject.CreatePrimitive(PrimitiveType.Plane);
                SceneManager.MoveGameObjectToScene(groundGo, scene);
                groundGo.name = "Ground Grid";
                groundGo.transform.position = Vector3.zero;
                groundGo.transform.localScale = new Vector3(3f, 1f, 3f);
                var groundRenderer = groundGo.GetComponent<MeshRenderer>();
                if (groundRenderer)
                {
                    groundRenderer.sharedMaterial = floorMat;
                    groundRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    groundRenderer.receiveShadows = false;
                }
                var grid = groundGo.AddComponent<LocomotionCaptureGroundGrid>();
                grid.lineMaterial = lineMat;

                var captureRoot = new GameObject("Locomotion Capture Rig");
                SceneManager.MoveGameObjectToScene(captureRoot, scene);
                var session = captureRoot.AddComponent<LocomotionCaptureSession>();
                session.xrHandsSource = xrSource;
                session.recordingOrigin = tracking;
                session.headTransform = cam.transform;
                session.handPoseSettings = poseSettings;
                session.trials = LocomotionCaptureTrials.CreateDefault();
                session.autoStartOnBegin = true;

                var hud = captureRoot.AddComponent<LocomotionCaptureHud>();
                hud.session = session;
                hud.headTransform = cam.transform;
                hud.lineMaterial = lineMat;

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new IOException("Failed to save capture scene to " + ScenePath);

                AssetDatabase.SaveAssets();
                Debug.Log("[PICO LocomotionCapture] Scene created/refreshed: " + ScenePath);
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

        [MenuItem("Tools/NarutoVR/Build PICO Locomotion Capture APK")]
        public static void BuildFromCommandLine()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play mode before building APK.");
            Require(EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android,
                "Active build target must be Android before building PICO Locomotion Capture APK.");
            Require(OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android)?.GetFeature<PICOFeature>()?.enabled == true,
                "PICO OpenXR feature must be enabled before building.");

            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            Require(displays.All(d => !d.running), "Close active XR display session before building.");

            CreateOrRefreshScene(restorePreviousScenes: true);

            string fullOutput = Path.GetFullPath(OutputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOutput));

            string originalAppId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            string originalProductName = PlayerSettings.productName;
            EditorBuildSettingsScene[] originalScenes = EditorBuildSettings.scenes;
            bool originalAppBundle = EditorUserBuildSettings.buildAppBundle;
            bool originalExportProject = EditorUserBuildSettings.exportAsGoogleAndroidProject;

            try
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, CaptureApplicationId);
                PlayerSettings.productName = CaptureProductName;
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = OutputPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.Development
                });

                Require(report.summary.result == BuildResult.Succeeded && File.Exists(OutputPath),
                    $"Capture APK build failed: result={report.summary.result}, errors={report.summary.totalErrors}");
                Debug.Log($"[PICO LocomotionCapture] APK built cleanly at {OutputPath} ({new FileInfo(OutputPath).Length} bytes).");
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

        static MetaHand MakeRawHand(Transform parent, string sideName, Handedness handedness, TransformTrackingToWorldTransformer transformer)
        {
            var go = new GameObject(sideName + " raw UnityXR hand");
            go.transform.SetParent(parent, false);
            var data = go.AddComponent<FromUnityXRHandDataSource>();
            var serialized = new SerializedObject(data);
            serialized.FindProperty("_handedness").enumValueIndex = (int)handedness;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            data.InjectTrackingToWorldTransformer(transformer);
            var hand = go.AddComponent<MetaHand>();
            hand.InjectAllDataModifier(MetaHand.UpdateModeFlags.AfterPreviousStep, data, data, false);
            return hand;
        }

        static Material EnsureMaterial(string path, string shaderName, string colorProp, Color color)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(shaderName) ?? Shader.Find("Sprites/Default");
            if (!shader) throw new InvalidOperationException("Shader not found: " + shaderName);
            if (!mat)
            {
                mat = new Material(shader);
                if (mat.HasProperty(colorProp)) mat.SetColor(colorProp, color);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                if (mat.shader != shader) mat.shader = shader;
                if (mat.HasProperty(colorProp)) mat.SetColor(colorProp, color);
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        static void SetObjectRef(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) throw new MissingFieldException(target.GetType().Name, field);
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new BuildFailedException(message);
        }
    }
}
