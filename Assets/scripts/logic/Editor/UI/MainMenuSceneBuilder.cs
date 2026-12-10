#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NarutoVR.SceneArt;
using NarutoVR.SealCombat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>
    /// 独立 VR 主菜单场景（Assets/Scene/MainMenu.unity）与界面音效库（KaogongUIAudioBank.asset）构建器，
    /// 并将 BuildSettings 设为 [0] MainMenu -> [1] Chapter01_ThreeJinWhitebox -> [2] Chapter02_SuspendedPath_V3Whitebox。
    /// </summary>
    public static class MainMenuSceneBuilder
    {
        const string ScenePath = "Assets/Scene/MainMenu.unity";
        const string MaterialDir = "Assets/Materials/UI/MainMenu";
        const string LoadingOverlayPath = "Assets/Prefabs/SceneLoadingOverlay.prefab";
        public const string AudioBankAssetPath = "Assets/Resources/KaogongUI/KaogongUIAudioBank.asset";

        const string AudioConfirmPath = "Assets/Audio/KaogongOpenAudio/03_UI_准望匣与墨规画符/UI_Oculus_JadeWoodConfirm.wav";
        const string AudioBackPath = "Assets/Audio/KaogongOpenAudio/03_UI_准望匣与墨规画符/UI_Oculus_ScrollBookClose.wav";
        const string AudioOpenPath = "Assets/Audio/KaogongOpenAudio/03_UI_准望匣与墨规画符/UI_Oculus_ScrollBookOpen_01.wav";
        const string AudioHoverPath = "Assets/Audio/KaogongOpenAudio/03_UI_准望匣与墨规画符/UI_Oculus_ScrollPageTurn.wav";

        [MenuItem("Tools/NarutoVR/界面/重建独立主菜单场景")]
        public static void BuildInteractive() => BuildScene();

        public static void BuildBatch()
        {
            try
            {
                BuildScene();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildScene()
        {
            EnsureFolder("Assets/Scene");
            EnsureFolder("Assets/Materials");
            EnsureFolder("Assets/Materials/UI");
            EnsureFolder(MaterialDir);
            EnsureFolder("Assets/Resources");
            EnsureFolder("Assets/Resources/KaogongUI");

            BuildOrUpdateAudioBank();

            var floorMat = CreateOrUpdateMaterial(MaterialDir + "/MainMenu_StoneFloor.mat", "Universal Render Pipeline/Lit", new Color(0.085f, 0.105f, 0.102f, 1f), 0.18f, 0.35f);
            var ringBronzeMat = CreateOrUpdateMaterial(MaterialDir + "/MainMenu_BronzeRing.mat", "Universal Render Pipeline/Lit", new Color(0.72f, 0.57f, 0.30f, 1f), 0.75f, 0.45f);
            var jadeLineMat = CreateOrUpdateMaterial(MaterialDir + "/MainMenu_JadeHorizon.mat", "Universal Render Pipeline/Unlit", new Color(0.27f, 0.72f, 0.59f, 1f), 0f, 0f);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 天空与照明（避开纯黑与过曝纯白）
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.16f, 0.19f, 0.19f, 1f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.08f, 0.10f, 0.10f, 1f);
            RenderSettings.fogDensity = 0.025f;

            var lightGo = new GameObject("主光 · 天光定仪");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.95f, 0.90f, 0.80f, 1f);
            light.intensity = 1.15f;
            lightGo.transform.rotation = Quaternion.Euler(38f, -24f, 0f);

            // 方圆界 · 静枢序庭环境（防晕地平线基准）
            var envRoot = new GameObject("方圆界_天仪序庭");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "玄石圆台";
            floor.transform.SetParent(envRoot.transform, false);
            floor.transform.position = new Vector3(0f, -0.05f, 0f);
            floor.transform.localScale = new Vector3(12f, 0.05f, 12f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

            var horizonRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            horizonRing.name = "青玉地平环";
            horizonRing.transform.SetParent(envRoot.transform, false);
            horizonRing.transform.position = new Vector3(0f, 0.002f, 0f);
            horizonRing.transform.localScale = new Vector3(7.2f, 0.003f, 7.2f);
            horizonRing.GetComponent<MeshRenderer>().sharedMaterial = jadeLineMat;
            UnityEngine.Object.DestroyImmediate(horizonRing.GetComponent<Collider>());

            var outerAstro = CreateAstrolabeRing("浑仪外环", envRoot.transform, new Vector3(0f, 1.55f, 3.8f), 2.1f, 0.035f, ringBronzeMat);
            var innerAstro = CreateAstrolabeRing("浑仪内环", envRoot.transform, new Vector3(0f, 1.55f, 3.8f), 1.55f, 0.028f, ringBronzeMat);

            // 轻量化 XR Rig（含 TrackedPoseDriver 头显空间追踪 + 裸手输入）
            var rigRoot = new GameObject("MainMenu_XRRig");
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(rigRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.075f, 0.095f, 0.095f, 1f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>();

            var tpd = camGo.AddComponent<TrackedPoseDriver>();
            tpd.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            tpd.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            tpd.ignoreTrackingState = false;
            var posAction = new InputAction("HMD Position", binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
            posAction.AddBinding("<HandheldARInputDevice>/devicePosition");
            tpd.positionInput = new InputActionProperty(posAction);
            var rotAction = new InputAction("HMD Rotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
            rotAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
            tpd.rotationInput = new InputActionProperty(rotAction);
            var stateAction = new InputAction("HMD Tracking State", binding: "<XRHMD>/trackingState", expectedControlType: "Integer");
            tpd.trackingStateInput = new InputActionProperty(stateAction);

            var handInput = rigRoot.AddComponent<MainMenuHandInputProvider>();
            var handSo = new SerializedObject(handInput);
            handSo.FindProperty("trackingOrigin").objectReferenceValue = rigRoot.transform;
            handSo.FindProperty("headCamera").objectReferenceValue = camGo.transform;
            handSo.ApplyModifiedPropertiesWithoutUndo();

            // UI 管理器与面板
            var uiRoot = new GameObject("[主菜单UI系统]");
            var uiManager = uiRoot.AddComponent<UIManager>();

            AddPanel<MainMenuPanel>(uiRoot.transform, "主菜单面板");
            AddPanel<SaveSlotPanel>(uiRoot.transform, "读档与章节面板");
            AddPanel<SettingsPanel>(uiRoot.transform, "系统设置面板");
            AddPanel<ConfirmDialogPanel>(uiRoot.transform, "二次确认弹窗");

            var controller = uiRoot.AddComponent<MainMenuController>();
            var so = new SerializedObject(controller);
            var overlayPrefab = AssetDatabase.LoadAssetAtPath<SceneLoadingOverlay>(LoadingOverlayPath);
            if (overlayPrefab) so.FindProperty("loadingOverlayPrefab").objectReferenceValue = overlayPrefab;
            so.FindProperty("astrolabeOuterRing").objectReferenceValue = outerAstro;
            so.FindProperty("astrolabeInnerRing").objectReferenceValue = innerAstro;
            so.ApplyModifiedPropertiesWithoutUndo();

            uiManager.CollectAll();

            EditorSceneManager.SaveScene(scene, ScenePath);
            ConfigureBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[MainMenuSceneBuilder] 已重建主菜单场景（含 TrackedPoseDriver 与国风音效表）并同步 BuildSettings：{ScenePath}");
        }

        static void BuildOrUpdateAudioBank()
        {
            var bank = AssetDatabase.LoadAssetAtPath<KaogongUIAudioBank>(AudioBankAssetPath);
            if (!bank)
            {
                bank = ScriptableObject.CreateInstance<KaogongUIAudioBank>();
                AssetDatabase.CreateAsset(bank, AudioBankAssetPath);
            }
            bank.confirmClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioConfirmPath);
            bank.backClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioBackPath);
            bank.openClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioOpenPath);
            bank.hoverClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioHoverPath);
            EditorUtility.SetDirty(bank);
        }

        static T AddPanel<T>(Transform parent, string name) where T : UIBase
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var comp = go.AddComponent<T>();
            return comp;
        }

        static Transform CreateAstrolabeRing(string name, Transform parent, Vector3 center, float radius, float thickness, Material mat)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.position = center;
            const int segments = 24;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * (Mathf.PI * 2f / segments);
                float a1 = (i + 1) * (Mathf.PI * 2f / segments);
                Vector3 p0 = new(Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius, 0f);
                Vector3 p1 = new(Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius, 0f);
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = "环段_" + i;
                seg.transform.SetParent(root, false);
                seg.transform.localPosition = (p0 + p1) * 0.5f;
                seg.transform.localRotation = Quaternion.FromToRotation(Vector3.right, (p1 - p0).normalized);
                seg.transform.localScale = new Vector3(Vector3.Distance(p0, p1) * 1.04f, thickness, thickness);
                seg.GetComponent<MeshRenderer>().sharedMaterial = mat;
                UnityEngine.Object.DestroyImmediate(seg.GetComponent<Collider>());
            }
            return root;
        }

        static Material CreateOrUpdateMaterial(string assetPath, string shaderName, Color color, float metallic, float smoothness)
        {
            var shader = Shader.Find(shaderName) ?? Shader.Find("Universal Render Pipeline/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void ConfigureBuildSettings()
        {
            string[] priorityPaths =
            {
                NarutoVR.SealCombat.Rpg.CampaignSceneCatalog.MainMenuScenePath,
                NarutoVR.SealCombat.Rpg.CampaignSceneCatalog.Chapter01ScenePath,
                NarutoVR.SealCombat.Rpg.CampaignSceneCatalog.Chapter02ScenePath
            };

            var existing = EditorBuildSettings.scenes ?? Array.Empty<EditorBuildSettingsScene>();
            var ordered = new List<EditorBuildSettingsScene>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string p in priorityPaths)
            {
                if (File.Exists(p) && seen.Add(p))
                    ordered.Add(new EditorBuildSettingsScene(p, true));
            }
            foreach (var s in existing)
            {
                if (s != null && !string.IsNullOrEmpty(s.path) && seen.Add(s.path))
                    ordered.Add(s);
            }
            EditorBuildSettings.scenes = ordered.ToArray();
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(leaf))
                AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
