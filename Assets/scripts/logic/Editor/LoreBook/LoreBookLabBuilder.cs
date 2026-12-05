using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.LoreBook;
using NarutoVR.SealLab;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using Oculus.Interaction.Input.UnityXR;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Lab = NarutoVR.SealLab.SealLab;

namespace NarutoVR.Editor
{
    public static class LoreBookLabBuilder
    {
        public const string ScenePath = "Assets/Scene/LoreBookLab.unity";
        public const string PrefabPath = "Assets/Prefabs/LoreBook/LoreBookModule.prefab";
        public const string BookDataAssetPath = "Assets/ScriptableObjects/LoreBooks/KaogongTulu_BookData.asset";
        public const string GestureConfigAssetPath = "Assets/ScriptableObjects/LoreBooks/LoreBook_GestureConfig.asset";

        private const string XrSdkRoot = "Packages/com.meta.xr.sdk.interaction/Runtime/UnityXR/Prefabs/";
        private const string AudioRoot = "Assets/Audio/KaogongOpenAudio/03_UI_准望匣与墨规画符/";

        [MenuItem("Tools/NarutoVR/LoreBook/Build LoreBook Lab Scene")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
            EditorSceneManager.OpenScene(ScenePath);
            Debug.Log("[LoreBookLabBuilder] 独立典籍实验场景、SO 与预制体构建完成：" + ScenePath);
        }

        public static void BuildBatch()
        {
            try
            {
                BuildAll();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[LoreBookLabBuilder] BuildBatch SUCCEEDED.");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildAll()
        {
            SealLabBuilder.ConfigureRendering();
            EnsureFolder("Assets/ScriptableObjects/LoreBooks");
            EnsureFolder("Assets/Prefabs/LoreBook");
            EnsureFolder("Assets/Scene");

            LoreBookDataSO bookData = EnsureBookDataAsset();
            LoreBookGestureConfigSO gestureCfg = EnsureGestureConfigAsset();
            GameObject prefab = EnsureModulePrefab(bookData, gestureCfg);
            BuildScene(prefab);
        }

        public static LoreBookDataSO EnsureBookDataAsset()
        {
            var data = AssetDatabase.LoadAssetAtPath<LoreBookDataSO>(BookDataAssetPath);
            if (!data)
            {
                data = ScriptableObject.CreateInstance<LoreBookDataSO>();
                AssetDatabase.CreateAsset(data, BookDataAssetPath);
            }

            data.bookTitle = "考工图录 · 大脱扣纪要";
            data.bookSubtitle = "秦汉墨工律度残卷";
            data.authorSeal = "考工司藏";
            data.innerFrontCoverNote = "以水轮为骨，以铜齿为脉。\n凡入工坊者，先正规矩，次察度数。\n\n左半与右半皆可远距捏取翻页，越九十度则首张吸附成页，半途松手则依重力自然回落。";
            data.innerBackCoverNote = "大脱扣之后，山河改度。\n水闸尚转而匠籍已散，后之览者，慎持准望，勿失本衡。";

            data.bookThickness = 0.024f;
            data.defaultPageThickness = 0.003f;
            data.pageWidth = 0.21f;
            data.pageHeight = 0.29f;
            data.coverOverhang = 0.009f;
            data.coverThickness = 0.0045f;
            data.spineGap = 0.008f;
            data.spineArchHeight = 0.032f;
            data.initialLeftSheets = 1;

            data.pages = new List<LoreBookPageData>
            {
                Page("卷一 · 规矩总纲", "考工律度",
                    "先工筑山为廓，引涧水入石涵，驱大铜轮昼夜不息。凡百工器用，皆取度于矩尺、墨绳、水准、悬锤四仪。",
                    "校规庭初入门阙"),
                Page("卷一 · 规矩总纲", "大脱扣纪要",
                    "百年前中枢总掣无故脱扣，主轴骤停者七日。嗣后虽复水轮余势，而各坊传信机括多有失调，故名大脱扣。",
                    "大脱扣纪年一"),
                Page("卷二 · 动力枢机", "水轮主轴与铜齿",
                    "涧水冲石涵而转青铜水轮，轮心贯铁轴入坊底地沟，借伞齿、棘轮、拨叉分送三庭，毋须薪炭，唯赖水势恒定。",
                    "一进水轮主轴图记"),
                Page("卷二 · 动力枢机", "木簧、压气与松香油囊",
                    "离轴之轻器，不可常连地沟主齿，乃以柘木压片蓄力、牛革气囊鼓风、松香油膏润涩，凡三端合为机偶命脉。",
                    "严禁虚妄灵气之说"),
                Page("卷三 · 机偶三阶", "寻声木甲与巡行傀儡",
                    "一阶竹木发条偶，唯守短巡；二阶铜齿压气偶，能举戈直趋；三阶悬衡重甲偶，背负蓄压囊而能远射铜弹。",
                    "战后直取工坊印绶"),
                Page("卷三 · 机偶三阶", "申徒氏纯械传声匣",
                    "申徒高工所造传声匣，纯以铜簧、蜡筒、细铜丝震膜录答，全属精微机械。风紧丝松时则声沙而断续。",
                    "申徒氏声匣铭"),
                Page("卷四 · 准望之器", "准望匣四层机括",
                    "准望匣分四重：外铜壳避尘、内定盘正北、分度环较角、游标针引信。左腕扬手可映虚实标尺于眼前。",
                    "准望测绘要诀"),
                Page("卷四 · 准望之器", "墨规画符与度力",
                    "以墨规笔蘸松墨，依规矩律印凌空勾勒，乃引准望蓄压成式。施式耗度力，嗅松墨清气可复其盈。",
                    "右手墨规笔校准"),
                Page("卷五 · 四系法门", "火系 · 燧燃击发",
                    "借机簧撞燧石引燃松脂粉丸，瞬发赤焰冲击。宜破重木栅门与寒湿苔障，唯蓄势须稳手直推。",
                    "律度攻伐篇之一"),
                Page("卷五 · 四系法门", "雷系 · 铜索蓄势",
                    "借疾转铜盘摩擦琥珀脂块聚极强斥力，沿细铜线急泻震裂机括关节。全依轮盘磨擦蓄势，声震如霆。",
                    "律度攻伐篇之二"),
                Page("卷五 · 四系法门", "风系 · 旋风气囊",
                    "双扇压气囊对冲吐纳，卷起急流旋风，可偏转飞矢铜弹，亦能借逆推之势助行者腾跃越沟。",
                    "律度攻伐篇之三"),
                Page("卷五 · 四系法门", "衡系 · 悬衡定止",
                    "以游砣与棘轮死锁相配，能令疾走之机偶骤失重心而滞步，配合重锤测度，乃工坊防暴之首器。",
                    "律度攻伐篇之四"),
                Page("卷六 · 行装补给", "五口工具带制式",
                    "工匠腰束五口革带：左软袋贮栗饼、专槽插墨规笔、方匣纳散件、扁袋藏冷铸拓片、窄鞘备用器。",
                    "一专四通收纳律"),
                Page("卷六 · 行装补给", "松墨锭与冷铸拓片",
                    "松墨锭断为三截，推盖轻嗅以补度力；冷铸薄铜拓片刻有古坊密纹，对准方匣插口方可归位。",
                    "补给与印记考"),
                Page("卷七 · 山道见闻", "背山三进校规庭",
                    "一进石涵水轮定基，二进工坊起吊重甲较技，三进高台校尺启门。门后云谷森然，正望次关悬栈。",
                    "首章动线简注"),
                Page("卷七 · 山道见闻", "断衡悬道悬崖索桥",
                    "出北崖门即入断衡悬道，铁索横绝千仞。欲渡者需先审风向与配重，复查前人留于案头之残卷。",
                    "下接第二章")
            };

            EditorUtility.SetDirty(data);
            return data;
        }

        public static LoreBookGestureConfigSO EnsureGestureConfigAsset()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<LoreBookGestureConfigSO>(GestureConfigAssetPath);
            if (!cfg)
            {
                cfg = ScriptableObject.CreateInstance<LoreBookGestureConfigSO>();
                AssetDatabase.CreateAsset(cfg, GestureConfigAssetPath);
            }

            cfg.gazeTriggerSeconds = 1.5f;
            cfg.gazeMaxDistance = 3.5f;
            cfg.gazeConeAngleDeg = 18f;
            cfg.gazeDecayMultiplier = 2.0f;
            cfg.readingDistance = 0.40f;
            cfg.readingVerticalOffset = -0.14f;
            cfg.readingPitchTiltDeg = 36f;
            cfg.enableGazeAdaptiveTilt = true;
            cfg.minBookPitchTiltDeg = 16f;
            cfg.maxBookPitchTiltDeg = 68f;
            cfg.gazeTiltErgonomicOffsetDeg = 12f;
            cfg.bookTiltSmoothSpeed = 7.0f;
            cfg.adaptTiltOnLectern = true;
            cfg.attachTransitionSeconds = 0.45f;
            cfg.followHeadYawDeadzoneDeg = 22f;
            cfg.followSmoothSpeed = 6.0f;
            cfg.lockTightlyToHead = false;
            cfg.ApplyPreset(LoreBookGesturePreset.Standard);
            cfg.snapTriggerAngleDeg = 90f;
            cfg.snapAutoCompleteAngleDeg = 160f;
            cfg.releaseGravityAccelDeg = 520f;
            cfg.releaseSnapPullAccelDeg = 420f;
            cfg.releaseAngularDamping = 3.2f;
            cfg.maxReleaseCarryVelocityDeg = 160f;
            cfg.pageBendStrength = 1.0f;
            cfg.enableTapToTurnFallback = false;
            cfg.autoRecordOnReadingStart = false;
            cfg.telemetrySampleRateHz = 30f;

            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        public static GameObject EnsureModulePrefab(LoreBookDataSO data, LoreBookGestureConfigSO cfg)
        {
            var root = new GameObject("LoreBookModule");
            try
            {
                var ctrl = root.AddComponent<LoreBookController>();
                ctrl.bookData = data;
                ctrl.gestureConfig = cfg;
                ctrl.pageThickness = data.defaultPageThickness;
                ctrl.openBookClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "UI_Oculus_ScrollBookOpen_01.wav");
                ctrl.closeBookClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "UI_Oculus_ScrollBookClose.wav");
                ctrl.pageTurnClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "UI_Oculus_ScrollPageTurn.wav");
                ctrl.snapArmClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "UI_Oculus_JadeWoodConfirm.wav");

                var recorder = root.AddComponent<LoreBookGestureRecorder>();
                var bridge = root.AddComponent<LoreBookHandInputBridge>();
                var session = root.AddComponent<LoreBookReadingSession>();
                session.book = ctrl;
                session.inputBridge = bridge;
                session.recorder = recorder;

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                if (!prefab) throw new InvalidOperationException("无法保存 LoreBookModule.prefab");
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void BuildScene(GameObject bookPrefab)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);

            // 1. 构建与 Chapter01_Awakening / SealLabSteamLink 一致的 OpenXR + XR Hands 玩家平台
            var rigAsset = AssetDatabase.LoadAssetAtPath<GameObject>(XrSdkRoot + "XROriginCameraRig.prefab");
            if (!rigAsset) throw new FileNotFoundException("缺少 XROriginCameraRig.prefab：" + XrSdkRoot);
            var rigGo = (GameObject)PrefabUtility.InstantiatePrefab(rigAsset, scene);
            var origin = rigGo.GetComponent<XROrigin>();
            Transform tracking = origin.CameraFloorOffsetObject.transform;
            if (origin.Camera)
            {
                origin.Camera.tag = "MainCamera";
                origin.Camera.nearClipPlane = 0.02f;
                origin.Camera.clearFlags = CameraClearFlags.SolidColor;
                origin.Camera.backgroundColor = new Color(0.11f, 0.105f, 0.095f, 1f);
                if (!origin.Camera.GetComponent<UniversalAdditionalCameraData>())
                {
                    origin.Camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
                }
            }

            var sources = new GameObject("XR Hands Tracking Source");
            sources.transform.SetParent(rigGo.transform, false);
            var transformer = sources.AddComponent<TransformTrackingToWorldTransformer>();
            SetSerializedRef(transformer, "TrackingSpace", tracking);

            var xrHands = sources.AddComponent<SealXRHandsSource>();
            xrHands.leftHand = CreateRawUnityXrHand(sources.transform, transformer, "Left", Handedness.Left);
            xrHands.rightHand = CreateRawUnityXrHand(sources.transform, transformer, "Right", Handedness.Right);

            var lab = sources.AddComponent<Lab>();
            lab.xrHandsSource = xrHands;
            lab.recordingOrigin = tracking;
            OfficialHandVisualSetup.Install(lab);

            var desktopRig = rigGo.AddComponent<LoreBookLabDesktopRig>();
            desktopRig.cameraOffset = tracking;
            desktopRig.headCamera = origin.Camera ? origin.Camera.transform : null;

            // 2. 光照与简朴考工书室白盒环境
            SetupEnvironment(scene);

            // 3. 经案 Lectern 与典籍模块实例（拉近至 0.64m，36° 初始斜放，面朝站在原点的玩家）
            Vector3 lecternPos = new Vector3(0f, 0f, 0.64f);
            Transform bookMount = BuildLectern(lecternPos, 36f);

            var bookInstance = (GameObject)PrefabUtility.InstantiatePrefab(bookPrefab, scene);
            bookInstance.transform.SetParent(bookMount, false);
            bookInstance.transform.localPosition = new Vector3(0f, 0.018f, 0f);
            bookInstance.transform.localRotation = Quaternion.identity;

            var ctrl = bookInstance.GetComponent<LoreBookController>();
            var bridge = bookInstance.GetComponent<LoreBookHandInputBridge>();
            var recorder = bookInstance.GetComponent<LoreBookGestureRecorder>();
            var session = bookInstance.GetComponent<LoreBookReadingSession>();

            bridge.sealLab = lab;
            bridge.headTransform = origin.Camera ? origin.Camera.transform : null;
            session.playerRootOverride = rigGo.transform;
            session.headTransformOverride = origin.Camera ? origin.Camera.transform : null;
            session.lecternTiltPivot = bookMount;

            // 4. 实时状态与手势观测大屏
            BuildTelemetryBoard(ctrl, session, bridge, recorder);

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static Hand CreateRawUnityXrHand(
            Transform parent,
            TransformTrackingToWorldTransformer transformer,
            string label,
            Handedness handedness)
        {
            var go = new GameObject(label + " raw UnityXR hand");
            go.transform.SetParent(parent, false);
            var data = go.AddComponent<FromUnityXRHandDataSource>();
            var so = new SerializedObject(data);
            so.FindProperty("_handedness").enumValueIndex = (int)handedness;
            so.ApplyModifiedPropertiesWithoutUndo();
            data.InjectTrackingToWorldTransformer(transformer);

            var hand = go.AddComponent<Hand>();
            hand.InjectAllDataModifier(Hand.UpdateModeFlags.AfterPreviousStep, data, data, false);
            return hand;
        }

        private static void SetupEnvironment(Scene scene)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.40f, 0.37f, 1f);

            var sunGo = new GameObject("Sun Directional Light");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.85f;
            sun.color = new Color(1.0f, 0.97f, 0.92f, 1f);
            sunGo.transform.rotation = Quaternion.Euler(46f, -24f, 0f);

            var fillGo = new GameObject("Warm Lectern Fill");
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.range = 6f;
            fill.intensity = 0.65f;
            fill.color = new Color(0.98f, 0.94f, 0.88f, 1f);
            fillGo.transform.position = new Vector3(-0.7f, 1.95f, 0.55f);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material floorMat = CreateLitMaterial("LoreLab_StoneFloor", lit, new Color(0.22f, 0.21f, 0.195f, 1f), 0.12f);
            Material wallMat = CreateLitMaterial("LoreLab_WallStone", lit, new Color(0.28f, 0.26f, 0.23f, 1f), 0.08f);
            Material bronzeMat = CreateLitMaterial("LoreLab_BronzeTrim", lit, new Color(0.55f, 0.43f, 0.23f, 1f), 0.55f);

            var roomRoot = new GameObject("Kaogong Study Room");
            CreateStaticBox("StoneFloor", roomRoot.transform, new Vector3(0f, -0.05f, 1.2f), new Vector3(9f, 0.1f, 9f), floorMat);
            CreateStaticBox("NorthWall", roomRoot.transform, new Vector3(0f, 1.8f, 3.1f), new Vector3(9f, 3.6f, 0.2f), wallMat);
            CreateStaticBox("WestWall", roomRoot.transform, new Vector3(-4.2f, 1.8f, 1.2f), new Vector3(0.2f, 3.6f, 9f), wallMat);
            CreateStaticBox("EastWall", roomRoot.transform, new Vector3(4.2f, 1.8f, 1.2f), new Vector3(0.2f, 3.6f, 9f), wallMat);
            CreateStaticBox("LeftBronzePillar", roomRoot.transform, new Vector3(-1.45f, 1.75f, 2.35f), new Vector3(0.24f, 3.5f, 0.24f), bronzeMat);
            CreateStaticBox("RightBronzePillar", roomRoot.transform, new Vector3(1.45f, 1.75f, 2.35f), new Vector3(0.24f, 3.5f, 0.24f), bronzeMat);
        }

        private static Transform BuildLectern(Vector3 basePos, float tiltDeg)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material woodMat = CreateLitMaterial("LoreLab_LecternWood", lit, new Color(0.24f, 0.165f, 0.11f, 1f), 0.25f);
            Material trimMat = CreateLitMaterial("LoreLab_LecternBronze", lit, new Color(0.62f, 0.48f, 0.25f, 1f), 0.58f);

            var lectern = new GameObject("Kaogong_Lectern");
            lectern.transform.position = basePos;

            CreateStaticBox("PedestalBase", lectern.transform, new Vector3(0f, 0.04f, 0f), new Vector3(0.56f, 0.08f, 0.46f), woodMat);
            CreateStaticBox("PedestalColumn", lectern.transform, new Vector3(0f, 0.46f, 0f), new Vector3(0.16f, 0.86f, 0.16f), woodMat);
            CreateStaticBox("BronzeCollar", lectern.transform, new Vector3(0f, 0.90f, 0f), new Vector3(0.22f, 0.04f, 0.22f), trimMat);
            CreateStaticBox("CradleStem", lectern.transform, new Vector3(0f, 0.96f, 0f), new Vector3(0.09f, 0.12f, 0.09f), trimMat);

            var cradlePivot = new GameObject("LecternCradlePivot").transform;
            cradlePivot.SetParent(lectern.transform, false);
            cradlePivot.localPosition = new Vector3(0f, 1.12f, 0f);
            cradlePivot.localRotation = Quaternion.Euler(-tiltDeg, 0f, 0f);

            CreateStaticBox("CradleNeck", cradlePivot, new Vector3(0f, -0.04f, 0f), new Vector3(0.09f, 0.08f, 0.09f), trimMat);
            CreateStaticBox("ReadingTray", cradlePivot, new Vector3(0f, 0.008f, 0f), new Vector3(0.58f, 0.018f, 0.40f), woodMat);
            CreateStaticBox("FrontLipStop", cradlePivot, new Vector3(0f, 0.020f, -0.192f), new Vector3(0.58f, 0.016f, 0.016f), trimMat);
            return cradlePivot;
        }

        private static void BuildTelemetryBoard(
            LoreBookController ctrl,
            LoreBookReadingSession session,
            LoreBookHandInputBridge bridge,
            LoreBookGestureRecorder recorder)
        {
            var boardGo = new GameObject("LoreBook_TelemetryBoard", typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer), typeof(Image), typeof(LoreBookTelemetryBoard));
            boardGo.transform.position = new Vector3(0f, 1.56f, 2.75f);
            boardGo.transform.rotation = Quaternion.identity;
            boardGo.transform.localScale = Vector3.one * 0.00115f;

            var rt = boardGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(1240f, 440f);
            boardGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            boardGo.GetComponent<Image>().color = new Color(0.080f, 0.105f, 0.100f, 0.94f);

            var txtGo = new GameObject("BoardText", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            txtGo.transform.SetParent(boardGo.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(36f, 24f);
            txtRt.offsetMax = new Vector2(-36f, -24f);

            Font font = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var txt = txtGo.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = 26;
            txt.lineSpacing = 1.28f;
            txt.alignment = TextAnchor.UpperLeft;
            txt.color = new Color(0.890f, 0.867f, 0.816f, 1f);
            txt.text = "典籍实验室待命中…";

            var board = boardGo.GetComponent<LoreBookTelemetryBoard>();
            board.book = ctrl;
            board.session = session;
            board.inputBridge = bridge;
            board.recorder = recorder;
            board.bodyText = txt;
        }

        private static LoreBookPageData Page(string chapter, string title, string body, string note)
        {
            return new LoreBookPageData
            {
                chapterTag = chapter,
                pageTitle = title,
                bodyText = body,
                footnote = note
            };
        }

        private static void CreateStaticBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static Material CreateLitMaterial(string name, Shader shader, Color color, float smoothness)
        {
            EnsureFolder("Assets/Materials/LoreBookLab");
            string path = $"Assets/Materials/LoreBookLab/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void SetSerializedRef(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) throw new MissingFieldException(target.GetType().Name, field);
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/').TrimEnd('/');
            if (path == "Assets" || AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
