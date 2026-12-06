using System;
using System.IO;
using System.Linq;
using NarutoVR.SealCombat.Enemies;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Editor
{
    public static class TaiyiReviewSceneBuilder
    {
        const string RootDir = "Assets/Art/Models/Monsters/TaiyiFuhengOu";
        const string RiggedFbxPath = RootDir + "/TaiyiFuhengOu_Rigged.fbx";
        const string AnimDir = RootDir + "/Animations";
        const string TexDir = RootDir + "/Textures";
        const string MatPath = RootDir + "/Mat_TaiyiFuhengOu.mat";
        const string PrefabPath = RootDir + "/TaiyiFuhengOu_Boss.prefab";
        const string ScenePath = "Assets/Scene/TaiyiFuhengOu_AnimationReview.unity";

        static readonly (string file, string label, float minSec, bool loop, float tiltDeg)[] Clips =
        {
            ("01_Taiyi_Idle.fbx",            "1. 待机 (Mutant Breathing Idle)",              4.0f, true,   0f),
            ("02_Taiyi_Attack_Smash.fbx",    "2. 常态技1 · 单侧重砸 (Mutant Punch)",         3.2f, false, 12f),
            ("03_Taiyi_Attack_Sweep.fbx",    "3. 常态技2 · 低速平扫 (Mutant Swiping)",       3.2f, false, -14f),
            ("04_Taiyi_Mech_Charge.fbx",     "4. 机制阶段1 · 敞胸蓄力 (Mutant Roaring)",     3.8f, false, 18f),
            ("05_Taiyi_Mech_Launch.fbx",     "5. 机制阶段2 · 发射射弹 (2H Magic Attack)",    3.2f, false, -20f),
            ("06_Taiyi_HitReact.fbx",        "6. 常态受击 (Big Hit To Head)",                2.6f, false, 10f),
            ("07_Taiyi_Imbalance_Stun.fbx",  "7. 单次破衡 · 失衡硬直 (Stunned)",             4.5f, true,  35f),
            ("08_Taiyi_Paralyzed_Kneel.fbx", "8. 三砝码齐 · 跪地瘫痪20s (Kneeling Down)",    4.5f, false, 42f),
            ("09_Taiyi_Death.fbx",           "9. 击杀 / 封印解体 (Mutant Dying)",            4.0f, false, 48f),
        };

        [MenuItem("NarutoVR/首领审阅/重建太仪负衡偶动画审阅场景")]
        public static void BuildMenu() => BuildInternal();

        public static void RunBatch()
        {
            try
            {
                BuildInternal();
                Debug.Log("[TaiyiReviewSceneBuilder] PASS: Scene & Prefab built successfully.");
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
            string normPath = TexDir + "/Taiyi_BakedNormal_2K.png";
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

            // 2. Configure Rigged FBX as Humanoid with its own Avatar
            if (AssetImporter.GetAtPath(RiggedFbxPath) is ModelImporter rigImp)
            {
                rigImp.animationType = ModelImporterAnimationType.Human;
                rigImp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                rigImp.importAnimation = false;
                rigImp.SaveAndReimport();
            }
            else
            {
                throw new FileNotFoundException("Rigged FBX not found: " + RiggedFbxPath);
            }

            var bossAvatar = AssetDatabase.LoadAllAssetsAtPath(RiggedFbxPath).OfType<Avatar>().FirstOrDefault();
            if (!bossAvatar) throw new InvalidOperationException("Failed to extract Humanoid Avatar from " + RiggedFbxPath);

            // 3. Configure all 9 animation FBXs to copy Avatar from TaiyiFuhengOu_Rigged
            var loadedClips = new AnimationClip[Clips.Length];
            for (int i = 0; i < Clips.Length; i++)
            {
                string path = $"{AnimDir}/{Clips[i].file}";
                if (AssetImporter.GetAtPath(path) is ModelImporter aImp)
                {
                    aImp.animationType = ModelImporterAnimationType.Human;
                    aImp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    aImp.sourceAvatar = null;
                    aImp.importAnimation = true;

                    var clipAnims = aImp.clipAnimations;
                    if (clipAnims == null || clipAnims.Length == 0)
                        clipAnims = aImp.defaultClipAnimations;
                    if (clipAnims != null && clipAnims.Length > 0)
                    {
                        for (int c = 0; c < clipAnims.Length; c++)
                        {
                            clipAnims[c].loopTime = Clips[i].loop;
                            clipAnims[c].lockRootRotation = true;
                            clipAnims[c].lockRootHeightY = true;
                            clipAnims[c].lockRootPositionXZ = true;
                            clipAnims[c].keepOriginalOrientation = true;
                            clipAnims[c].keepOriginalPositionY = true;
                            clipAnims[c].keepOriginalPositionXZ = true;
                        }
                        aImp.clipAnimations = clipAnims;
                    }
                    aImp.SaveAndReimport();
                }

                loadedClips[i] = AssetDatabase.LoadAllAssetsAtPath(path)
                    .OfType<AnimationClip>()
                    .FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
                if (!loadedClips[i])
                    throw new InvalidOperationException("No AnimationClip found in " + path);
            }

            // 4. Create / update URP Lit PBR material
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

            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/Taiyi_BaseColor_2K.png");
            var msTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/Taiyi_URP_MetallicSmoothness_2K.png");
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

            // 5. Create clean 4.5m Boss Prefab
            var fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(RiggedFbxPath);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
            instance.name = "TaiyiFuhengOu_Boss";
            instance.transform.position = Vector3.zero;
            instance.transform.rotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one * 2.25f; // 2.0m * 2.25 = 4.5m tall Boss

            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int m = 0; m < mats.Length; m++) mats[m] = mat;
                r.sharedMaterials = mats;
            }

            var animator = instance.GetComponent<Animator>() ?? instance.AddComponent<Animator>();
            animator.avatar = bossAvatar;
            animator.applyRootMotion = false;

            PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
            UnityEngine.Object.DestroyImmediate(instance);

            // 6. Build dedicated Animation Review Scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.36f, 0.40f, 0.46f);
            RenderSettings.ambientEquatorColor = new Color(0.24f, 0.25f, 0.27f);
            RenderSettings.ambientGroundColor = new Color(0.14f, 0.13f, 0.12f);

            // Studio Floor
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "ReviewFloor_StonePlatform";
            floor.transform.position = new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(16f, 0.1f, 16f);
            var floorMat = new Material(litShader) { name = "Mat_ReviewFloor" };
            floorMat.SetColor("_BaseColor", new Color(0.22f, 0.24f, 0.27f));
            floorMat.SetFloat("_Smoothness", 0.22f);
            AssetDatabase.CreateAsset(floorMat, RootDir + "/Mat_ReviewFloor.mat");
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

            // Instantiate Boss Prefab + attach Reviewer
            var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var bossObj = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
            bossObj.name = "TaiyiFuhengOu_Boss";
            bossObj.transform.position = Vector3.zero;
            bossObj.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // Face the camera

            var reviewer = bossObj.AddComponent<TaiyiAnimationReviewer>();
            reviewer.reviewCamera = cam;
            reviewer.entries = new TaiyiAnimationReviewer.ReviewEntry[Clips.Length];
            for (int i = 0; i < Clips.Length; i++)
            {
                reviewer.entries[i] = new TaiyiAnimationReviewer.ReviewEntry
                {
                    label = Clips[i].label,
                    clip = loadedClips[i],
                    minDisplaySeconds = Clips[i].minSec,
                    beamTiltDegrees = Clips[i].tiltDeg
                };
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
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
