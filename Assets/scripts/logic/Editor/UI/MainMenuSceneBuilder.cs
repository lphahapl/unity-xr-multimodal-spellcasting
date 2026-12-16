#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NarutoVR.SceneArt;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>
    /// 独立 VR 主菜单场景（Assets/Scene/MainMenu.unity）与界面音效库（KaogongUIAudioBank.asset）构建器：
    /// 搭建“云巅天仪观台”先秦墨家空间箱庭（近景案几灯火、右中青铜天仪运转、左翼古松悬帷、远山崖门云海、微动与声景），
    /// 并同步 BuildSettings 为 [0] MainMenu -> [1] Chapter01_ThreeJinWhitebox -> [2] Chapter02_SuspendedPath_V3Whitebox。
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
        const string AmbientAudioPath = "Assets/Audio/kaogong_yicun_shanhe_ambient_loop.wav";
        const string MountainSkyMatPath = "Assets/Art/Models/外景/庭院天穹氛围/山云天穹.mat";
        const string PavingMatPath = "Assets/Materials/Chapter01/WorkshopPaving.mat";
        const string StoneWallMatPath = "Assets/Materials/Chapter01/WorkshopStoneWall.mat";

        // 复用既有先秦墨家精模
        const string TianyiDaisPath = "Assets/Art/Prefabs/建筑/天仪台基/天仪台基.prefab";
        const string HeroArmillaryPath = "Assets/Art/Models/机关/残破浑仪/残破浑仪_可转.fbx";
        const string CarvedBalustradePath = "Assets/Art/Prefabs/建筑/建筑构件/雕花石栏杆.prefab";
        const string CornerPlinthPath = "Assets/Art/Prefabs/建筑/建筑构件/雕石柱础.prefab";
        const string PlatformEdgePath = "Assets/Art/Prefabs/建筑/庭院补全构件/乙三_台基台阶/台基边缘.prefab";
        const string ValleyCloudBankPath = "Assets/Art/Prefabs/建筑/庭院补全构件/丙一_山谷云带/山谷云带团.prefab";
        const string AstroOuterPath = "Assets/Art/Prefabs/机关/同心规仪/同心规仪_外环.prefab";
        const string GlyphDeskPath = "Assets/Art/Prefabs/道具/墨规画符石案/墨规画符石案.prefab";
        const string BronzeLampPath = "Assets/Art/Prefabs/道具/工坊道具/先秦青铜豆灯.prefab";
        const string BronzeDingPath = "Assets/Art/Prefabs/道具/工坊道具/青铜三足鼎.prefab";
        const string InkBrushPath = "Assets/Art/Prefabs/道具/墨规笔/墨规笔.prefab";
        const string PineAPath = "Assets/Art/Prefabs/外景/树木植被/北山松甲.prefab";
        const string PineBPath = "Assets/Art/Prefabs/外景/树木植被/北山松乙.prefab";
        const string LinenBannerPath = "Assets/Art/Prefabs/道具/工坊道具/先秦素麻悬帷.prefab";
        const string CliffGatePath = "Assets/Art/Prefabs/建筑/崖门石闩玉楣/崖门石闩玉楣.prefab";
        const string CliffRockAPath = "Assets/Art/Prefabs/外景/山岩碎石/风化崖岩甲.prefab";
        const string CliffRockBPath = "Assets/Art/Prefabs/外景/山岩碎石/风化崖岩乙.prefab";
        const string SaddlePeaksPath = "Assets/Art/Prefabs/外景/庭院地形/马鞍双峰.prefab";
        const string GraniteSpirePath = "Assets/Art/Prefabs/外景/庭院地形/花岗岩尖峰.prefab";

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

            var stoneFloorMat = CreateOrUpdateFlagstoneMaterial(MaterialDir + "/MainMenu_StoneFloor.mat", PavingMatPath, 5f);
            var curbWallMat = AssetDatabase.LoadAssetAtPath<Material>(StoneWallMatPath) ?? stoneFloorMat;
            var flameMat = CreateOrUpdateUnlitMaterial(MaterialDir + "/MainMenu_LampFlame.mat", new Color(1.0f, 0.72f, 0.24f, 1f));
            var dustMat = CreateOrUpdateUnlitMaterial(MaterialDir + "/MainMenu_DustMote.mat", new Color(0.95f, 0.80f, 0.44f, 0.55f));
            var mistMat = CreateOrUpdateTransparentMat(MaterialDir + "/MainMenu_MistCard.mat", new Color(0.56f, 0.66f, 0.74f, 0.16f));
            var dawnSkyMat = AssetDatabase.LoadAssetAtPath<Material>(MountainSkyMatPath);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. 山云天穹（Cubemap 天空盒）+ 三段环境光 + 破晓山岚线性雾
            if (dawnSkyMat) RenderSettings.skybox = dawnSkyMat;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.54f, 0.64f, 0.74f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.50f, 0.54f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.23f, 0.21f, 1f);
            RenderSettings.ambientIntensity = 0.85f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.56f, 0.66f, 0.75f, 1f);
            RenderSettings.fogStartDistance = 24f;
            RenderSettings.fogEndDistance = 155f;

            // 主光：低角度破晓斜阳（左侧后方暖金逆光勾出青铜与石雕轮廓）
            var keyLightGo = new GameObject("主光 · 破晓斜阳");
            var keyLight = keyLightGo.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.color = new Color(1.0f, 0.88f, 0.68f, 1f);
            keyLight.intensity = 1.42f;
            keyLight.shadows = LightShadows.Soft;
            keyLight.shadowStrength = 0.72f;
            keyLightGo.transform.rotation = Quaternion.Euler(22f, -132f, 0f);

            // 补光：冷青天光平抑硬暗部
            var fillLightGo = new GameObject("补光 · 山岚天光");
            var fillLight = fillLightGo.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.color = new Color(0.56f, 0.72f, 0.86f, 1f);
            fillLight.intensity = 0.45f;
            fillLight.shadows = LightShadows.None;
            fillLightGo.transform.rotation = Quaternion.Euler(46f, 48f, 0f);

            // 2. 云巅天仪观台 · 三层景深箱庭
            var envRoot = new GameObject("云巅天仪观台_场景");

            // 2A. 近景脚下青石观台与雕花石栏（Top Y = 0.00m；托底崖岩自顶面向下锚固，绝不穿出台面）
            var floorSlab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floorSlab.name = "观台青石基盘";
            floorSlab.transform.SetParent(envRoot.transform, false);
            floorSlab.transform.position = new Vector3(0.90f, -0.25f, 2.20f);
            floorSlab.transform.localScale = new Vector3(9.4f, 0.50f, 7.6f);
            floorSlab.GetComponent<MeshRenderer>().sharedMaterial = stoneFloorMat;

            var trimRim = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trimRim.name = "观台青石缘槛";
            trimRim.transform.SetParent(envRoot.transform, false);
            trimRim.transform.position = new Vector3(0.90f, -0.58f, 2.20f);
            trimRim.transform.localScale = new Vector3(9.8f, 0.28f, 8.0f);
            trimRim.GetComponent<MeshRenderer>().sharedMaterial = curbWallMat;

            var terraceUnderRock = PlaceAnchoredTop(CliffRockAPath, envRoot.transform, "观台托底山岩", new Vector3(0.9f, -0.45f, 2.2f), 22f, 1.65f);
            if (terraceUnderRock) SanitizeUrpMaterials(terraceUnderRock);

            // 雕花石栏围合（U型三面凭栏：左(-3.6) -> 前沿(Z=5.75) -> 右(+5.4)，无交叉穿模）
            Vector3 cornerSW = new(-3.60f, 0f, -1.20f);
            Vector3 cornerNW = new(-3.60f, 0f, 5.75f);
            Vector3 cornerNE = new(5.40f, 0f, 5.75f);
            Vector3 cornerSE = new(5.40f, 0f, -1.20f);
            PlaceCarvedBalustradeSpan(envRoot.transform, "前景石栏_左侧", cornerSW, cornerNW, curbWallMat);
            PlaceCarvedBalustradeSpan(envRoot.transform, "前景石栏_前临崖", cornerNW, cornerNE, curbWallMat);
            PlaceCarvedBalustradeSpan(envRoot.transform, "前景石栏_右侧", cornerNE, cornerSE, curbWallMat);
            PlaceGrounded(CornerPlinthPath, envRoot.transform, "石栏角柱墩_前左", cornerNW, 0f, 0.85f);
            PlaceGrounded(CornerPlinthPath, envRoot.transform, "石栏角柱墩_前右", cornerNE, 0f, 0.85f);

            // 2B. 左前桌案与灯火陈设（墨规石案 + 青铜豆灯 + 暖火光 + 迷你三足铜鼎 + 墨规笔 + 小规仪）
            var deskGo = PlaceGrounded(GlyphDeskPath, envRoot.transform, "案前_墨规画符石案", new Vector3(-0.78f, 0f, 1.32f), 16f, 0.78f);
            float deskTopY = 0.74f;
            Vector3 deskCenter = new(-0.78f, 0.74f, 1.32f);
            Vector3 deskRight = Quaternion.Euler(0f, 16f, 0f) * Vector3.right;
            Vector3 deskForward = Quaternion.Euler(0f, 16f, 0f) * Vector3.forward;
            if (deskGo)
            {
                var deskBounds = ComputeBounds(deskGo);
                deskTopY = deskBounds.max.y;
                deskCenter = new Vector3(deskBounds.center.x, deskTopY, deskBounds.center.z);
            }

            Vector3 lampAnchor = deskCenter - deskRight * 0.36f + deskForward * 0.04f;
            var lampGo = PlaceGrounded(BronzeLampPath, envRoot.transform, "案前_先秦青铜豆灯", new Vector3(lampAnchor.x, deskTopY - 0.01f, lampAnchor.z), 0f, 0.58f);
            Transform lampFlame = null;
            Light lampLight = null;
            if (lampGo)
            {
                var lb = ComputeBounds(lampGo);
                Vector3 flamePos = new(lb.center.x, lb.max.y + 0.016f, lb.center.z);
                var flameGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                flameGo.name = "豆灯火苗";
                flameGo.transform.SetParent(lampGo.transform, true);
                flameGo.transform.position = flamePos;
                flameGo.transform.localScale = new Vector3(0.016f, 0.028f, 0.016f);
                UnityEngine.Object.DestroyImmediate(flameGo.GetComponent<Collider>());
                var flameMr = flameGo.GetComponent<MeshRenderer>();
                flameMr.sharedMaterial = flameMat;
                flameMr.shadowCastingMode = ShadowCastingMode.Off;
                flameMr.receiveShadows = false;
                lampFlame = flameGo.transform;

                var ptGo = new GameObject("豆灯暖火光");
                ptGo.transform.SetParent(envRoot.transform, false);
                ptGo.transform.position = flamePos + Vector3.up * 0.09f;
                lampLight = ptGo.AddComponent<Light>();
                lampLight.type = LightType.Point;
                lampLight.color = new Color(1.0f, 0.68f, 0.30f, 1f);
                lampLight.range = 4.4f;
                lampLight.intensity = 1.90f;
                lampLight.shadows = LightShadows.None;
            }

            Vector3 tripodAnchor = deskCenter - deskRight * 0.08f - deskForward * 0.03f;
            PlaceGrounded(BronzeDingPath, envRoot.transform, "案前_青铜三足鼎", new Vector3(tripodAnchor.x, deskTopY - 0.008f, tripodAnchor.z), -22f, 0.19f);
            Vector3 brushAnchor = deskCenter + deskRight * 0.18f - deskForward * 0.02f;
            PlaceGrounded(InkBrushPath, envRoot.transform, "案前_墨规笔", new Vector3(brushAnchor.x, deskTopY - 0.006f, brushAnchor.z), 48f, 0.85f);
            Vector3 gaugeAnchor = deskCenter + deskRight * 0.34f + deskForward * 0.06f;
            PlaceGrounded(AstroOuterPath, envRoot.transform, "案前_桌面同心铜规", new Vector3(gaugeAnchor.x, deskTopY - 0.004f, gaugeAnchor.z), 12f, 0.38f);

            // 2C. 左翼山水框景（古松悬枝 + 先秦素麻悬帷，接入微风轻曳）
            var swayList = new List<Transform>();
            DeduplicatePrefabLodGroups(PineAPath);
            DeduplicatePrefabLodGroups(PineBPath);
            DeduplicatePrefabLodGroups("Assets/Art/Prefabs/外景/树木植被/北山松丙.prefab");
            var pineLeft = PlaceGrounded(PineAPath, envRoot.transform, "左翼_古松崖枝", new Vector3(-4.45f, -1.65f, 3.85f), 26f, 0.88f);
            if (pineLeft) swayList.Add(pineLeft.transform);
            var banner = PlaceGrounded(LinenBannerPath, envRoot.transform, "左翼_先秦素麻悬帷", new Vector3(-2.95f, 0.0f, 2.75f), 32f, 0.88f);
            if (banner) swayList.Add(banner.transform);

            // 2D. 右中景核心墨家巨构（天仪台基 + 可分环旋转大型浑仪）
            Vector3 astroPos = new(2.45f, 0f, 3.85f);
            var heroDais = PlaceGrounded(TianyiDaisPath, envRoot.transform, "天仪台基座", astroPos, -26f, 0.88f);
            float heroDeckY = heroDais ? ComputeBounds(heroDais).max.y - 0.04f : 0.48f;

            var heroArmillary = PlaceGrounded(HeroArmillaryPath, envRoot.transform, "观台_墨家青铜天仪", new Vector3(astroPos.x, heroDeckY, astroPos.z), -26f, 1.06f);
            var armMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Models/机关/残破浑仪/残破浑仪.mat");
            if (heroArmillary && armMat)
            {
                foreach (var mr in heroArmillary.GetComponentsInChildren<MeshRenderer>(true))
                    mr.sharedMaterial = armMat;
            }
            Transform outerRing = heroArmillary ? FindChildRecursive(heroArmillary.transform, "Armillary_RingA") : null;
            Transform innerRing = heroArmillary ? FindChildRecursive(heroArmillary.transform, "Armillary_RingB") : null;
            float coreY = heroArmillary ? ComputeBounds(heroArmillary).center.y : heroDeckY + 1.35f;

            var astroLightGo = new GameObject("天仪青辉点光");
            astroLightGo.transform.SetParent(envRoot.transform, false);
            astroLightGo.transform.position = new Vector3(astroPos.x - 0.55f, coreY + 0.45f, astroPos.z - 1.15f);
            var astroLight = astroLightGo.AddComponent<Light>();
            astroLight.type = LightType.Point;
            astroLight.color = new Color(0.68f, 0.86f, 0.80f, 1f);
            astroLight.range = 8.2f;
            astroLight.intensity = 1.45f;
            astroLight.shadows = LightShadows.None;

            // 2E. 远景峰峦、崖门石闩玉楣剪影与金色浮尘（剔除纯白平面雾片，保持山云天穹与真实群山纵深）
            PlaceAnchoredTop(CliffRockBPath, envRoot.transform, "远景_崖门承岩", new Vector3(16.5f, -1.25f, 32.0f), -35f, 1.85f);
            PlaceGrounded(CliffGatePath, envRoot.transform, "远景_崖门石闩玉楣", new Vector3(16.5f, -1.35f, 32.0f), -135f, 1.05f);
            PlaceGrounded(PineBPath, envRoot.transform, "右侧_悬崖苍松", new Vector3(6.8f, -2.2f, 7.6f), -42f, 0.95f);
            PlaceGrounded(SaddlePeaksPath, envRoot.transform, "远景_马鞍双峰", new Vector3(-28f, -24f, 64f), 18f, 1.35f);
            PlaceGrounded(GraniteSpirePath, envRoot.transform, "远景_右峰孤峦", new Vector3(34f, -25f, 62f), -24f, 1.45f);

            CreateDustMotes(envRoot.transform, new Vector3(0.4f, 1.55f, 2.4f), dustMat);

            // 全场 Material 着色器统一合规清理（0 Standard / 0 ErrorShader）
            SanitizeUrpMaterials(envRoot);

            // 3. 轻量化 XR Rig（含 TrackedPoseDriver 头显空间追踪 + 零绿点裸手输入）
            var rigRoot = new GameObject("MainMenu_XRRig");
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(rigRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.backgroundColor = new Color(0.14f, 0.21f, 0.25f, 1f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 260f;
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
            handSo.FindProperty("showHandVisuals").boolValue = false;
            handSo.ApplyModifiedPropertiesWithoutUndo();

            // 4. UI 管理器、面板与主菜单氛围控制器
            var uiRoot = new GameObject("[主菜单UI系统]");
            var uiManager = uiRoot.AddComponent<UIManager>();

            AddPanel<MainMenuPanel>(uiRoot.transform, "主菜单面板");
            AddPanel<SaveSlotPanel>(uiRoot.transform, "读档与章节面板");
            AddPanel<SettingsPanel>(uiRoot.transform, "系统设置面板");
            AddPanel<ConfirmDialogPanel>(uiRoot.transform, "二次确认弹窗");

            AudioSource ambientSource = null;
            var ambientClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AmbientAudioPath);
            if (ambientClip)
            {
                ambientSource = uiRoot.AddComponent<AudioSource>();
                ambientSource.clip = ambientClip;
                ambientSource.loop = true;
                ambientSource.playOnAwake = true;
                ambientSource.spatialBlend = 0f;
                ambientSource.volume = 0.24f;
            }

            var controller = uiRoot.AddComponent<MainMenuController>();
            var so = new SerializedObject(controller);
            var overlayPrefab = AssetDatabase.LoadAssetAtPath<SceneLoadingOverlay>(LoadingOverlayPath);
            if (overlayPrefab) so.FindProperty("loadingOverlayPrefab").objectReferenceValue = overlayPrefab;
            so.FindProperty("astrolabeOuterRing").objectReferenceValue = outerRing;
            so.FindProperty("astrolabeInnerRing").objectReferenceValue = innerRing;
            so.FindProperty("starShellCore").objectReferenceValue = null;
            var swayProp = so.FindProperty("swayTargets");
            swayProp.arraySize = swayList.Count;
            for (int i = 0; i < swayList.Count; i++)
                swayProp.GetArrayElementAtIndex(i).objectReferenceValue = swayList[i];
            so.FindProperty("lampLight").objectReferenceValue = lampLight;
            so.FindProperty("lampFlame").objectReferenceValue = lampFlame;
            so.FindProperty("keySunLight").objectReferenceValue = keyLight;
            so.FindProperty("ambientAudio").objectReferenceValue = ambientSource;
            so.ApplyModifiedPropertiesWithoutUndo();

            uiManager.CollectAll();

            EditorSceneManager.SaveScene(scene, ScenePath);
            ConfigureBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[MainMenuSceneBuilder] 已重建云巅天仪观台主菜单场景（0 Standard, 含天仪微动与全景音效）：{ScenePath}");
        }

        public static void CaptureMainMenuPreview()
        {
            string outDir = Path.GetFullPath("docs/visuals/20261210_mainmenu_scene");
            Directory.CreateDirectory(outDir);

            string prevScene = SceneManager.GetActiveScene().path;
            try
            {
                var menuScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                if (!menuScene.IsValid()) throw new InvalidOperationException("无法打开 MainMenu.unity");

                var cam = Camera.main;
                if (!cam) throw new InvalidOperationException("MainMenu.unity 缺少 Main Camera");

                void RenderShot(Vector3 pos, Quaternion rot, float fov, string fileName)
                {
                    Vector3 savedPos = cam.transform.position;
                    Quaternion savedRot = cam.transform.rotation;
                    float savedFov = cam.fieldOfView;
                    cam.transform.SetPositionAndRotation(pos, rot);
                    cam.fieldOfView = fov;
                    var rt = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
                    var prevTarget = cam.targetTexture;
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 720, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(outDir, fileName), tex.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(tex);
                    RenderTexture.active = null;
                    cam.targetTexture = prevTarget;
                    RenderTexture.ReleaseTemporary(rt);
                    cam.transform.SetPositionAndRotation(savedPos, savedRot);
                    cam.fieldOfView = savedFov;
                }

                // View 2: First-person environment view without UI
                RenderShot(new Vector3(0f, 1.65f, 0f), Quaternion.Euler(4f, 6f, 0f), 68f, "02_fpv_environment_only.png");

                // View 3: 3/4 terrace overview (clear of under-cliff rocks)
                RenderShot(new Vector3(-3.0f, 3.35f, -1.6f), Quaternion.LookRotation(new Vector3(0.95f, 0.95f, 3.2f) - new Vector3(-3.0f, 3.35f, -1.6f), Vector3.up), 60f, "03_terrace_overview_34.png");

                // View 1: First-person view WITH asymmetrical left-center MainMenuPanel open!
                var mgr = UnityEngine.Object.FindFirstObjectByType<UIManager>();
                var main = UnityEngine.Object.FindFirstObjectByType<MainMenuPanel>(FindObjectsInactive.Include);
                if (mgr && main)
                {
                    mgr.BindForEditModeTest();
                    mgr.Open(main);
                    main.SetSlotsForTest(new List<SaveSlotSummary>
                    {
                        new() { slotIndex = 1, isEmpty = false, meta = new SaveSlotMetaData { slotIndex = 1, chapterDisplayName = "第一章 · 山间校院", checkpointDisplayName = "二进仪庭", health = 86f, maxHealth = 100f, mana = 72f, maxMana = 100f, collectedLeafCount = 2, savedUtcTicks = DateTime.UtcNow.Ticks } },
                        new() { slotIndex = 2, isEmpty = true },
                        new() { slotIndex = 3, isEmpty = true }
                    });
                    Vector3 fwd = Quaternion.Euler(0f, -13f, 0f) * Vector3.forward;
                    Vector3 uiPos = new Vector3(0f, 1.65f, 0f) + fwd * 1.38f - Vector3.up * 0.08f;
                    Quaternion uiRot = Quaternion.LookRotation((uiPos - new Vector3(0f, 1.65f, 0f)).normalized, Vector3.up);
                    main.SetPanelPose(new Pose(uiPos, uiRot));
                    main.TickUI(1.0f);
                    Canvas.ForceUpdateCanvases();
                    RenderShot(new Vector3(0f, 1.65f, 0f), Quaternion.Euler(3f, 5f, 0f), 72f, "01_fpv_mainmenu_with_ui.png");
                    mgr.ReleaseForEditModeTest();
                }

                Debug.Log("[MainMenuSceneBuilder] MainMenu preview captured -> " + outDir);
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
            finally
            {
                if (!string.IsNullOrEmpty(prevScene) && File.Exists(prevScene) && prevScene != ScenePath)
                    EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
            }
        }

        static GameObject PlaceGrounded(string assetPath, Transform parent, string name, Vector3 groundPos, float yawDeg, float uniformScale)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!prefab)
            {
                Debug.LogWarning("[MainMenuSceneBuilder] Prefab missing: " + assetPath);
                return null;
            }
            var go = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
            if (!go) return null;
            StripRedundantChildLodGroups(go);
            go.name = name;
            go.transform.position = groundPos;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            go.transform.localScale = Vector3.one * uniformScale;

            var b = ComputeBounds(go);
            if (b.size != Vector3.zero)
            {
                float dy = groundPos.y - b.min.y;
                go.transform.position += new Vector3(0f, dy, 0f);
            }
            return go;
        }

        static void DeduplicatePrefabLodGroups(string assetPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!prefab) return;
            var rootLod = prefab.GetComponent<LODGroup>();
            var childLods = prefab.GetComponentsInChildren<LODGroup>(true);
            if (!rootLod || childLods.Length <= 1) return;

            var contents = PrefabUtility.LoadPrefabContents(assetPath);
            try
            {
                if (StripRedundantChildLodGroups(contents))
                {
                    PrefabUtility.SaveAsPrefabAsset(contents, assetPath);
                    Debug.Log("[MainMenuSceneBuilder] 已移除重复嵌套 LODGroup: " + assetPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        static bool StripRedundantChildLodGroups(GameObject go)
        {
            if (!go) return false;
            var rootLod = go.GetComponent<LODGroup>();
            if (!rootLod) return false;
            var allLods = go.GetComponentsInChildren<LODGroup>(true);
            bool changed = false;
            for (int i = 0; i < allLods.Length; i++)
            {
                var lod = allLods[i];
                if (!lod || lod == rootLod) continue;
                var sub = lod.gameObject;
                if (PrefabUtility.IsPartOfPrefabInstance(sub))
                {
                    var outer = PrefabUtility.GetOutermostPrefabInstanceRoot(sub);
                    if (outer)
                        PrefabUtility.UnpackPrefabInstance(outer, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                if (lod) UnityEngine.Object.DestroyImmediate(lod);
                changed = true;
            }
            return changed;
        }

        static GameObject PlaceAnchoredTop(string assetPath, Transform parent, string name, Vector3 topPos, float yawDeg, float uniformScale)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!prefab)
            {
                Debug.LogWarning("[MainMenuSceneBuilder] Prefab missing: " + assetPath);
                return null;
            }
            var go = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
            if (!go) return null;
            StripRedundantChildLodGroups(go);
            go.name = name;
            go.transform.position = topPos;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            go.transform.localScale = Vector3.one * uniformScale;

            var b = ComputeBounds(go);
            if (b.size != Vector3.zero)
            {
                float dy = topPos.y - b.max.y;
                go.transform.position += new Vector3(0f, dy, 0f);
            }
            return go;
        }

        static void PlaceCarvedBalustradeSpan(Transform parent, string prefix, Vector3 start, Vector3 end, Material curbMat)
        {
            Vector3 delta = end - start;
            float dist = delta.magnitude;
            if (dist < 0.4f) return;
            Vector3 mid = (start + end) * 0.5f;
            float yaw = -Mathf.Atan2(delta.z, delta.x) * Mathf.Rad2Deg;

            var railPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarvedBalustradePath);
            if (railPrefab != null)
            {
                var probe = PrefabUtility.InstantiatePrefab(railPrefab, parent) as GameObject;
                if (probe != null)
                {
                    probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    probe.transform.localScale = Vector3.one;
                    Bounds b = ComputeBounds(probe);
                    UnityEngine.Object.DestroyImmediate(probe);

                    float nativeHeight = b.size.y;
                    bool longAlongZ = b.size.z > b.size.x;
                    float nativeSpan = longAlongZ ? b.size.z : b.size.x;
                    if (nativeHeight > 0.1f && nativeSpan > 0.2f)
                    {
                        float targetHeight = 0.96f;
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
                            var seg = PrefabUtility.InstantiatePrefab(railPrefab, parent) as GameObject;
                            if (seg != null)
                            {
                                seg.name = $"{prefix}_{i}";
                                seg.transform.SetPositionAndRotation(segPos, Quaternion.Euler(0f, segYaw, 0f));
                                seg.transform.localScale = segScale;
                                var sb = ComputeBounds(seg);
                                if (sb.size != Vector3.zero)
                                    seg.transform.position += new Vector3(0f, segPos.y - sb.min.y, 0f);
                            }
                        }
                        return;
                    }
                }
            }

            // Fallback stone rail if balustrade prefab unavailable
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = prefix + "_FallbackRail";
            bar.transform.SetParent(parent, false);
            bar.transform.SetPositionAndRotation(mid + Vector3.up * 0.48f, Quaternion.Euler(0f, yaw, 0f));
            bar.transform.localScale = new Vector3(dist, 0.96f, 0.24f);
            bar.GetComponent<MeshRenderer>().sharedMaterial = curbMat;
        }

        static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (!root) return null;
            if (string.Equals(root.name, targetName, StringComparison.Ordinal)) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChildRecursive(root.GetChild(i), targetName);
                if (found) return found;
            }
            return null;
        }

        static GameObject PlaceGroundedCentered(string assetPath, Transform parent, string name, Vector3 targetCenterPos, float yawDeg, float uniformScale)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!prefab) return null;
            var go = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
            if (!go) return null;
            StripRedundantChildLodGroups(go);
            go.name = name;
            go.transform.position = targetCenterPos;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            go.transform.localScale = Vector3.one * uniformScale;

            var b = ComputeBounds(go);
            if (b.size != Vector3.zero)
                go.transform.position += targetCenterPos - b.center;
            return go;
        }

        static Transform CreateCenteredPivot(GameObject target, Transform parent, string pivotName)
        {
            if (!target) return null;
            var b = ComputeBounds(target);
            Vector3 center = b.size != Vector3.zero ? b.center : target.transform.position;
            var pivot = new GameObject(pivotName).transform;
            pivot.SetParent(parent, false);
            pivot.position = center;
            target.transform.SetParent(pivot, true);
            return pivot;
        }

        static Bounds ComputeBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers == null || renderers.Length == 0)
                return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);
            return b;
        }

        static void CreateMistLayer(string name, Transform parent, Vector3 pos, float diameter, Material mat)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.SetParent(parent, false);
            quad.transform.position = pos;
            quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(diameter, diameter, 1f);
            UnityEngine.Object.DestroyImmediate(quad.GetComponent<Collider>());
            var mr = quad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        static void CreateDustMotes(Transform parent, Vector3 center, Material dustMat)
        {
            var go = new GameObject("观台浮尘");
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 6f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 7.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.026f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.95f, 0.80f, 0.44f, 0.45f), new Color(0.65f, 0.88f, 0.82f, 0.35f));
            main.maxParticles = 42;
            var emission = ps.emission;
            emission.rateOverTime = 7f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(5.2f, 2.2f, 4.8f);
            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr) psr.sharedMaterial = dustMat;
        }

        static void SanitizeUrpMaterials(GameObject root)
        {
            if (!root) return;
            var litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            if (!litShader) return;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = mr.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (!m) continue;
                    string sname = m.shader ? m.shader.name : string.Empty;
                    if (sname == "Standard" || sname == "Hidden/InternalErrorShader" || (!sname.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal) && sname != "Sprites/Default"))
                    {
                        string assetPath = $"{MaterialDir}/Sanitized_{m.name.Replace("/", "_")}.mat";
                        var clone = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
                        if (!clone)
                        {
                            clone = new Material(litShader);
                            if (m.HasProperty("_Color")) clone.SetColor("_BaseColor", m.GetColor("_Color"));
                            if (m.HasProperty("_MainTex") && m.GetTexture("_MainTex")) clone.SetTexture("_BaseMap", m.GetTexture("_MainTex"));
                            AssetDatabase.CreateAsset(clone, assetPath);
                        }
                        mats[i] = clone;
                        changed = true;
                    }
                }
                if (changed) mr.sharedMaterials = mats;
            }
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
            return go.AddComponent<T>();
        }

        static Material CreateOrUpdateFlagstoneMaterial(string assetPath, string templatePath, float tiling)
        {
            var template = AssetDatabase.LoadAssetAtPath<Material>(templatePath);
            var litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (!mat)
            {
                mat = template ? new Material(template) : new Material(litShader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (template)
            {
                mat.CopyPropertiesFromMaterial(template);
            }
            else if (litShader && mat.shader != litShader)
            {
                mat.shader = litShader;
            }
            if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
            if (mat.HasProperty("_MainTex")) mat.SetTextureScale("_MainTex", new Vector2(tiling, tiling));
            if (mat.HasProperty("_BumpMap")) mat.SetTextureScale("_BumpMap", new Vector2(tiling, tiling));
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.76f, 0.78f, 0.76f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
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

        static Material CreateOrUpdateUnlitMaterial(string assetPath, Color color) =>
            CreateOrUpdateMaterial(assetPath, "Universal Render Pipeline/Unlit", color, 0f, 0f);

        static Material CreateOrUpdateTransparentMat(string assetPath, Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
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
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void ConfigureBuildSettings()
        {
            string[] priorityPaths =
            {
                CampaignSceneCatalog.MainMenuScenePath,
                CampaignSceneCatalog.Chapter01ScenePath,
                CampaignSceneCatalog.Chapter02ScenePath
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
