using System;
using System.IO;
using System.Linq;
using NarutoVR.SealCombat.Enemies;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Editor
{
    public static class TaiyiReviewSceneBuilder
    {
        const string RootDir = "Assets/Art/Models/怪物/太一负衡偶";
        const string RiggedFbxPath = RootDir + "/太一负衡偶_绑定模型.fbx";
        const string AnimDir = RootDir + "/Animations";
        const string ControllerPath = AnimDir + "/太一负衡偶.controller";
        const string TexDir = RootDir + "/Textures";
        const string MatPath = RootDir + "/太一负衡偶本体.mat";
        const string PrefabPath = RootDir + "/太一负衡偶_首领预制体.prefab";
        const string ScenePath = "Assets/Scene/TaiyiFuhengOu_AnimationReview.unity";

        static readonly (string stateName, string file, string label, float minSec, bool loop)[] Clips =
        {
            ("Idle",              "01_太一_待机.fbx",      "1. 待机 (Idle · 沉重呼吸蓄势)",             4.8f, true),
            ("SlamAttack",        "02_太一_重砸攻击.fbx",  "2. 常态技1 · 蓄势高举重砸 (1.23s冲击)",     3.2f, false),
            ("SweepAttack",       "03_太一_横扫攻击.fbx",  "3. 常态技2 · 拧腰链式横扫 (1.14s释放)",     3.2f, false),
            ("Charge",            "04_太一_蓄力充能.fbx",  "4. 机制1 · 敞胸蓄力充能 (Charge)",          3.0f, false),
            ("Shoot",             "05_太一_机巧发射.fbx",  "5. 机制2 · 发射与后坐缓冲 (0.74s离手)",     3.0f, false),
            ("HitReact",          "06_太一_受击硬直.fbx",  "6. 常态受击 · 局部震动卸力 (HitReact)",     1.6f, false),
            ("StunEnter",         "07_太一_失衡眩晕.fbx",  "7a. 破衡进入 · 踉跄单膝砸地 (StunEnter)",   1.8f, false),
            ("StunHold",          "07b_太一_失衡维持.fbx", "7b. 破衡维持 · 单膝跪挣扎循环 (StunHold)",  3.2f, true),
            ("StunRecover",       "07c_太一_失衡起身.fbx", "7c. 破衡起身 · 撑地沉稳恢复 (StunRecover)", 1.8f, false),
            ("ParalyzeEnter",     "08_太一_瘫痪跪地.fbx",  "8a. 大衡进入 · 双膝失力跪倒 (ParalyzeEnter)",1.8f, false),
            ("ParalyzeHold",      "08b_太一_瘫痪维持.fbx", "8b. 大衡维持 · 垂首露核瘫痪 (ParalyzeHold)",3.2f, true),
            ("Death",             "09_太一_倒地破坏.fbx",  "9a. 站姿击杀 · 断电重摔倒地 (Death)",       3.2f, false),
            ("DeathFromParalyzed","09b_太一_封印瘫倒.fbx", "9b. 跪姿封印 · 失能瘫倒静止 (DeathFromParalyzed)", 3.2f, false),
        };

        [MenuItem("NarutoVR/首领审阅/重建太仪负衡偶动画审阅场景")]
        public static void BuildMenu() => BuildInternal();

        public static void RunBatch()
        {
            try
            {
                BuildInternal();
                Debug.Log("[TaiyiReviewSceneBuilder] PASS: AnimatorController, Prefab & Review Scene built successfully.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[TaiyiReviewSceneBuilder] FAILED: {ex}");
                EditorApplication.Exit(1);
            }
        }

        static void BuildInternal()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 1. Configure Normal Map texture importer
            string normPath = TexDir + "/太一_法线_2K.png";
            if (AssetImporter.GetAtPath(normPath) is TextureImporter normImp)
            {
                bool dirty = false;
                if (normImp.textureType != TextureImporterType.NormalMap)
                {
                    normImp.textureType = TextureImporterType.NormalMap;
                    dirty = true;
                }
                if (normImp.maxTextureSize != 2048) { normImp.maxTextureSize = 2048; dirty = true; }
                if (dirty) normImp.SaveAndReimport();
            }

            // 2. Configure Rigged FBX as Generic with its exact native A-pose bone hierarchy
            if (AssetImporter.GetAtPath(RiggedFbxPath) is ModelImporter rigImp)
            {
                rigImp.animationType = ModelImporterAnimationType.Generic;
                rigImp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                rigImp.preserveHierarchy = true;
                rigImp.optimizeGameObjects = false;
                rigImp.animationCompression = ModelImporterAnimationCompression.Off;
                rigImp.importAnimation = false;
                rigImp.SaveAndReimport();
            }
            else
            {
                throw new FileNotFoundException("Rigged FBX not found: " + RiggedFbxPath);
            }

            var bossAvatar = AssetDatabase.LoadAllAssetsAtPath(RiggedFbxPath).OfType<Avatar>().FirstOrDefault();
            if (!bossAvatar || !bossAvatar.isValid || bossAvatar.isHuman)
                throw new InvalidOperationException("Invalid baked suspension Generic Avatar: " + RiggedFbxPath);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(RiggedFbxPath);
            var sourceSkin = RequireSuspensionSkin(model);
            var suspensionPaths = sourceSkin.bones.Where(bone => IsSuspensionBone(bone.name))
                .Select(bone => AnimationUtility.CalculateTransformPath(bone, model.transform)).ToArray();

            // 3. Configure all 13 animation FBXs as Generic with preserved hierarchy (exact 1:1 bone curves with Blender)
            var loadedClips = new AnimationClip[Clips.Length];
            for (int i = 0; i < Clips.Length; i++)
            {
                string path = $"{AnimDir}/{Clips[i].file}";
                if (AssetImporter.GetAtPath(path) is ModelImporter aImp)
                {
                    aImp.animationType = ModelImporterAnimationType.Generic;
                    aImp.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                    aImp.sourceAvatar = null;
                    aImp.preserveHierarchy = true;
                    aImp.optimizeGameObjects = false;
                    aImp.animationCompression = ModelImporterAnimationCompression.Off;
                    aImp.importAnimation = true;

                    // Always initialize from defaultClipAnimations so newly exported FBX frame counts are never truncated by stale .meta ranges
                    var clipAnims = aImp.defaultClipAnimations;
                    if (clipAnims != null && clipAnims.Length > 0)
                    {
                        for (int c = 0; c < clipAnims.Length; c++)
                            clipAnims[c].loopTime = Clips[i].loop;
                        aImp.clipAnimations = clipAnims;
                    }
                    aImp.SaveAndReimport();
                }

                loadedClips[i] = AssetDatabase.LoadAllAssetsAtPath(path)
                    .OfType<AnimationClip>()
                    .FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
                if (!loadedClips[i])
                    throw new InvalidOperationException("No AnimationClip found in " + path);
                var boneTracks = AnimationUtility.GetCurveBindings(loadedClips[i])
                    .Where(b => b.type == typeof(Transform) && !string.IsNullOrEmpty(b.path))
                    .Select(b => b.path).Distinct().ToArray();
                var missingSuspensionPaths = suspensionPaths.Except(boneTracks).ToArray();
                var unboundTracks = boneTracks.Where(track => !model.transform.Find(track)).ToArray();
                if (missingSuspensionPaths.Length != 0 || unboundTracks.Length != 0)
                    throw new InvalidOperationException($"{path}: missing suspension paths [{string.Join(", ", missingSuspensionPaths)}]; unbound paths [{string.Join(", ", unboundTracks)}].");
                if (loadedClips[i].isLooping != Clips[i].loop)
                    throw new InvalidOperationException($"{path}: baked suspension clip loop flag does not match {Clips[i].stateName}.");

                Debug.Log($"[TaiyiReviewSceneBuilder] Clip[{i}] {Clips[i].stateName} ({Clips[i].file}): length={loadedClips[i].length:F3}s, fps={loadedClips[i].frameRate:F1}, isLooping={loadedClips[i].isLooping}");
            }

            // 4. Build standard AnimatorController (aligned with TaiyiBossController state machine)
            var controller = BuildAnimatorController(loadedClips);

            // 5. Create / update URP Lit PBR material
            var litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (!mat)
            {
                mat = new Material(litShader) { name = "Mat_TaiyiFuhengOu" };
                AssetDatabase.CreateAsset(mat, MatPath);
            }
            else
            {
                mat.shader = litShader;
            }

            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/太一_颜色_2K.png");
            var msTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/太一_金属光滑_2K.png");
            var normTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normPath);

            mat.SetTexture("_BaseMap", baseTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_MetallicGlossMap", msTex);
            mat.SetFloat("_Metallic", 1f);
            mat.SetFloat("_Smoothness", 0.85f);
            mat.SetTexture("_BumpMap", normTex);
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);

            // 6. Update Boss Prefab in-place (preserving existing internal fileIDs so scene prefab overrides never break)
            bool prefabExists = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
            GameObject instance = prefabExists
                ? PrefabUtility.LoadPrefabContents(PrefabPath)
                : (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                if (!prefabExists)
                {
                    instance.name = "TaiyiFuhengOu_Boss";
                    instance.transform.position = Vector3.zero;
                    instance.transform.rotation = Quaternion.identity;
                }
                instance.transform.localScale = Vector3.one * 2.25f; // 2.0m * 2.25 = 4.5m tall Boss

                ClearLegacyModelPoseOverrides(instance);
                var skin = RequireSuspensionSkin(instance);
                var materials = skin.sharedMaterials;
                if (materials.Length == 0)
                    throw new InvalidOperationException("The imported suspension skin has no material slots.");
                for (int i = 0; i < materials.Length; i++) materials[i] = mat;
                skin.sharedMaterials = materials;

                var animator = instance.GetComponent<Animator>();
                if (!animator) animator = instance.AddComponent<Animator>();
                animator.avatar = bossAvatar;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                BindBakedMechanism(instance, skin);

                EditorUtility.SetDirty(instance);
                PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
            }
            finally
            {
                if (prefabExists)
                    PrefabUtility.UnloadPrefabContents(instance);
                else
                    UnityEngine.Object.DestroyImmediate(instance);
            }

            // 7. Build dedicated Animation Review Scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.36f, 0.40f, 0.46f);
            RenderSettings.ambientEquatorColor = new Color(0.24f, 0.25f, 0.27f);
            RenderSettings.ambientGroundColor = new Color(0.14f, 0.13f, 0.12f);

            // Studio Floor (top surface at Y = 0)
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "ReviewFloor_StonePlatform";
            floor.transform.position = new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(16f, 0.1f, 16f);
            var floorMat = AssetDatabase.LoadAssetAtPath<Material>(RootDir + "/太一审阅地面.mat");
            if (!floorMat)
            {
                floorMat = new Material(litShader) { name = "Mat_ReviewFloor" };
                AssetDatabase.CreateAsset(floorMat, RootDir + "/太一审阅地面.mat");
            }
            floorMat.shader = litShader;
            floorMat.SetColor("_BaseColor", new Color(0.22f, 0.24f, 0.27f));
            floorMat.SetFloat("_Smoothness", 0.22f);
            EditorUtility.SetDirty(floorMat);
            floor.GetComponent<Renderer>().sharedMaterial = floorMat;

            // 3-Point Studio Lighting
            CreateDirectionalLight("KeyLight", new Vector3(45f, -35f, 0f), new Color(1f, 0.96f, 0.90f), 1.6f, LightShadows.Soft);
            CreateDirectionalLight("FillLight", new Vector3(25f, 130f, 0f), new Color(0.75f, 0.86f, 1f), 0.65f, LightShadows.None);
            CreateDirectionalLight("RimLight", new Vector3(30f, 175f, 0f), new Color(0.95f, 0.88f, 0.78f), 0.9f, LightShadows.None);

            // Camera
            var camObj = new GameObject("ReviewCamera");
            camObj.tag = "MainCamera";
            var cam = camObj.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.13f, 0.15f, 0.18f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            cam.fieldOfView = 45f;
            camObj.AddComponent<AudioListener>();
            camObj.transform.position = new Vector3(2.4f, 3.6f, -6.8f);
            camObj.transform.LookAt(new Vector3(0f, 2.35f, 0f));

            // Instantiate Boss Prefab + attach lightweight Animator Reviewer
            var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var bossObj = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
            bossObj.name = "TaiyiFuhengOu_Boss";
            bossObj.transform.position = Vector3.zero;
            bossObj.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // Face the camera

            var reviewer = bossObj.AddComponent<TaiyiAnimationReviewer>();
            reviewer.reviewCamera = cam;
            reviewer.mechanismRig = bossObj.GetComponent<TaiyiBalanceMechanismRig>();
            reviewer.balanceBeam = reviewer.mechanismRig.balanceBeam;
            reviewer.scalePanLeft = reviewer.mechanismRig.scalePanLeft;
            reviewer.scalePanRight = reviewer.mechanismRig.scalePanRight;
            if (bossObj.TryGetComponent<TaiyiBossController>(out var combatBoss))
                combatBoss.enabled = false;
            reviewer.entries = new TaiyiAnimationReviewer.ReviewEntry[Clips.Length];
            for (int i = 0; i < Clips.Length; i++)
            {
                reviewer.entries[i] = new TaiyiAnimationReviewer.ReviewEntry
                {
                    stateName = Clips[i].stateName,
                    label = Clips[i].label,
                    clip = loadedClips[i],
                    minDisplaySeconds = Clips[i].minSec,
                    loop = Clips[i].loop
                };
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
        }

        static void ClearLegacyModelPoseOverrides(GameObject instance)
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(instance)) return;
            var modifications = PrefabUtility.GetPropertyModifications(instance);
            if (modifications == null) return;
            var retained = modifications.Where(modification =>
                !(modification.target is Transform bone && bone.parent &&
                  AssetDatabase.GetAssetPath(bone) == RiggedFbxPath &&
                  (modification.propertyPath.StartsWith("m_LocalRotation", StringComparison.Ordinal) ||
                   modification.propertyPath.StartsWith("m_LocalPosition", StringComparison.Ordinal) ||
                   modification.propertyPath.StartsWith("m_LocalScale", StringComparison.Ordinal) ||
                   modification.propertyPath.StartsWith("m_LocalEulerAnglesHint", StringComparison.Ordinal)))).ToArray();
            if (retained.Length != modifications.Length)
                PrefabUtility.SetPropertyModifications(instance, retained);
        }

        static bool IsSuspensionBone(string name) =>
            name == "Taiyi_BalanceBeam" || name == "Hanger_L" || name == "Hanger_R" ||
            name == "Taiyi_ScalePan_L" || name == "Taiyi_ScalePan_R" ||
            name.StartsWith("Chain_", StringComparison.Ordinal);

        internal static SkinnedMeshRenderer RequireSuspensionSkin(GameObject model)
        {
            if (!model) throw new InvalidOperationException("The baked boss model is missing.");
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (skins.Length != 1 || !skins[0].sharedMesh || skins[0].bones.Length != 76 ||
                skins[0].bones.Any(bone => !bone) ||
                skins[0].bones.Count(bone => bone.name.StartsWith("Chain_", StringComparison.Ordinal)) != 30)
                throw new InvalidOperationException($"{model.name}: expected one skinned mesh driven by 76 live bones, including 30 links.");
            return skins[0];
        }

        internal static Transform RequireSuspensionBone(SkinnedMeshRenderer skin, string name)
        {
            return skin.bones.SingleOrDefault(bone => bone.name == name)
                ?? throw new InvalidOperationException($"baked suspension skin has no weighted bone {name}.");
        }

        internal static TaiyiBalanceMechanismRig BindBakedMechanism(GameObject root, SkinnedMeshRenderer skin)
        {
            var rig = root.GetComponent<TaiyiBalanceMechanismRig>() ?? root.AddComponent<TaiyiBalanceMechanismRig>();
            rig.enabled = false;
            rig.balanceBeam = RequireSuspensionBone(skin, "Taiyi_BalanceBeam");
            rig.scalePanLeft = RequireSuspensionBone(skin, "Taiyi_ScalePan_L");
            rig.scalePanRight = RequireSuspensionBone(skin, "Taiyi_ScalePan_R");
            rig.spineReference = RequireSuspensionBone(skin, "mixamorig:Spine2");
            return rig;
        }

        static AnimatorController BuildAnimatorController(AnimationClip[] loadedClips)
        {
            // Preserve the existing controller asset and GUID
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (!controller)
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            else
            {
                var baseLayer = controller.layers[0].stateMachine;
                foreach (var transition in baseLayer.anyStateTransitions)
                    baseLayer.RemoveAnyStateTransition(transition);
                foreach (var child in baseLayer.states)
                    baseLayer.RemoveState(child.state);
                controller.parameters = Array.Empty<AnimatorControllerParameter>();
            }
            controller.AddParameter("Attack1", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Attack2", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Attack3", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Attack4", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("EnterStun", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("EnterParalyze", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("DieStanding", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("DieParalyzed", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Stunned", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Paralyzed", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            controller.AddParameter("FromKneel", AnimatorControllerParameterType.Bool);

            var sm = controller.layers[0].stateMachine;
            var states = new AnimatorState[Clips.Length];

            for (int i = 0; i < Clips.Length; i++)
            {
                int col = i % 3;
                int row = i / 3;
                var state = sm.AddState(Clips[i].stateName, new Vector3(280f + col * 240f, 40f + row * 95f, 0f));
                state.motion = loadedClips[i];
                state.iKOnFeet = false;
                state.writeDefaultValues = false;
                states[i] = state;
            }

            var idle = states[0];
            var slam = states[1];
            var sweep = states[2];
            var charge = states[3];
            var shoot = states[4];
            var hit = states[5];
            var stunEnter = states[6];
            var stunHold = states[7];
            var stunRecover = states[8];
            var paralyzeEnter = states[9];
            var paralyzeHold = states[10];
            var death = states[11];
            var deathFromParalyzed = states[12];

            sm.defaultState = idle;

            // Earlier Any State transitions have priority. The terminal states have no outgoing edges.
            AddTrigger(sm, deathFromParalyzed, "DieParalyzed", 0.10f)
                .AddCondition(AnimatorConditionMode.If, 0f, "Dead");
            AddTrigger(sm, death, "DieStanding", 0.12f)
                .AddCondition(AnimatorConditionMode.If, 0f, "Dead");

            var enterParalyze = AddTrigger(sm, paralyzeEnter, "EnterParalyze", 0.12f);
            RequireFlag(enterParalyze, "Dead", false);
            RequireFlag(enterParalyze, "Paralyzed", true);
            RequireFlag(enterParalyze, "FromKneel", false);

            const float ParalyzeFromKneelOffset = 18f / 52f;
            foreach (var kneelState in new[] { stunEnter, stunHold })
            {
                var toParalyzeFromKneel = kneelState.AddTransition(paralyzeEnter);
                ConfigureTransition(toParalyzeFromKneel, 0.10f);
                toParalyzeFromKneel.offset = ParalyzeFromKneelOffset;
                RequireFlag(toParalyzeFromKneel, "EnterParalyze", true);
                RequireFlag(toParalyzeFromKneel, "Dead", false);
                RequireFlag(toParalyzeFromKneel, "Paralyzed", true);
                RequireFlag(toParalyzeFromKneel, "FromKneel", true);
            }
            var enterStun = AddTrigger(sm, stunEnter, "EnterStun", 0.10f);
            RequireFlag(enterStun, "Dead", false);
            RequireFlag(enterStun, "Stunned", true);
            RequireFlag(enterStun, "Paralyzed", false);

            foreach (var attack in new[] { (slam, "Attack1"), (sweep, "Attack2"), (charge, "Attack3"), (shoot, "Attack4") })
                RequireStanding(AddTrigger(sm, attack.Item1, attack.Item2, 0.10f));

            // Explicit transitions required by combat flow & TaiyiBossChecks
            var chargeToShoot = charge.AddTransition(shoot);
            ConfigureTransition(chargeToShoot, 0.08f);
            RequireFlag(chargeToShoot, "Attack4", true);
            RequireStanding(chargeToShoot);

            foreach (var pState in new[] { paralyzeEnter, paralyzeHold })
            {
                var toDeadParalyzed = pState.AddTransition(deathFromParalyzed);
                ConfigureTransition(toDeadParalyzed, 0.10f);
                RequireFlag(toDeadParalyzed, "DieParalyzed", true);
                RequireFlag(toDeadParalyzed, "Dead", true);
            }

            var hitFromIdle = idle.AddTransition(hit);
            ConfigureTransition(hitFromIdle, 0.06f);
            RequireFlag(hitFromIdle, "Hit", true);
            RequireStanding(hitFromIdle);

            foreach (var attack in new[] { slam, sweep, shoot, hit, stunRecover })
                AtClipEnd(attack, idle, 0.10f);

            var stunStay = AtClipEnd(stunEnter, stunHold, 0.08f);
            RequireFlag(stunStay, "Stunned", true);
            var stunClearedEarly = AtClipEnd(stunEnter, stunRecover, 0.12f);
            RequireStanding(stunClearedEarly);
            var stunCleared = stunHold.AddTransition(stunRecover);
            ConfigureTransition(stunCleared, 0.12f);
            RequireStanding(stunCleared);

            var paralyzeStay = AtClipEnd(paralyzeEnter, paralyzeHold, 0.08f);
            RequireFlag(paralyzeStay, "Paralyzed", true);
            var paralyzeClearedEarly = AtClipEnd(paralyzeEnter, stunRecover, 0.22f);
            RequireStanding(paralyzeClearedEarly);
            var paralyzeCleared = paralyzeHold.AddTransition(stunRecover);
            ConfigureTransition(paralyzeCleared, 0.22f);
            RequireStanding(paralyzeCleared);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        static AnimatorStateTransition AddTrigger(AnimatorStateMachine machine, AnimatorState target, string trigger, float duration)
        {
            var transition = machine.AddAnyStateTransition(target);
            ConfigureTransition(transition, duration);
            transition.canTransitionToSelf = false;
            RequireFlag(transition, trigger, true);
            return transition;
        }

        static AnimatorStateTransition AtClipEnd(AnimatorState from, AnimatorState to, float duration)
        {
            var transition = from.AddTransition(to);
            ConfigureTransition(transition, duration);
            transition.hasExitTime = true;
            transition.exitTime = 1f;
            return transition;
        }

        static void ConfigureTransition(AnimatorStateTransition transition, float duration)
        {
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = duration;
            transition.interruptionSource = TransitionInterruptionSource.SourceThenDestination;
            transition.orderedInterruption = true;
            transition.canTransitionToSelf = false;
        }

        static void RequireStanding(AnimatorStateTransition transition)
        {
            RequireFlag(transition, "Dead", false);
            RequireFlag(transition, "Stunned", false);
            RequireFlag(transition, "Paralyzed", false);
        }

        static void RequireFlag(AnimatorStateTransition transition, string parameter, bool value)
        {
            transition.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, parameter);
        }

        static void CreateDirectionalLight(string name, Vector3 euler, Color color, float intensity, LightShadows shadows)
        {
            var go = new GameObject(name);
            go.transform.rotation = Quaternion.Euler(euler);
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = color;
            l.intensity = intensity;
            l.shadows = shadows;
        }
    }
}
