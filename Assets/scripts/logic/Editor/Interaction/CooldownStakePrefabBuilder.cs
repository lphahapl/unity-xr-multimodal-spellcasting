using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Rpg;
using NeuGameMRTools.Runtime.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Editor
{
    public static class CooldownStakePrefabBuilder
    {
        public const string ModelDir = "Assets/Art/Models/道具/定律铜橛";
        public const string TexDir = ModelDir + "/Textures";
        public const string FbxPath = ModelDir + "/定律铜橛.fbx";
        public const string ColorTexPath = TexDir + "/定律铜橛_颜色.png";
        public const string NormalTexPath = TexDir + "/定律铜橛_法线.png";
        public const string MetalTexPath = TexDir + "/定律铜橛_金属光滑.png";
        public const string BakedMatPath = ModelDir + "/定律铜橛_烘焙.mat";
        public const string DialMeshPath = ModelDir + "/冰蓝日晷网格.asset";
        public const string DialMatPath = ModelDir + "/冰蓝日晷材质.mat";
        public const string ItemConfigPath = ModelDir + "/定律铜橛配置.asset";
        public const string PrefabDir = "Assets/Art/Prefabs/道具/定律铜橛";
        public const string PrefabPath = PrefabDir + "/定律铜橛.prefab";
        const string ReportPath = "Logs/cooldown-stake-build.txt";

        static readonly string[] SkillAssetPaths =
        {
            "Assets/ScriptableObjects/技能定义配置/火球术.asset",
            "Assets/ScriptableObjects/技能定义配置/左手护盾.asset",
            "Assets/ScriptableObjects/技能定义配置/飞炎术.asset",
            "Assets/ScriptableObjects/技能定义配置/龙火之术.asset",
            "Assets/ScriptableObjects/雷光剑配置/雷光剑.asset",
        };

        [MenuItem("Tools/考工律度/道具/生成定律铜橛预制体")]
        public static void BuildMenu() => Build(saveReport: true);

        public static void RunBatch()
        {
            try
            {
                Build(saveReport: true);
                Debug.Log("[CooldownStakePrefabBuilder] PASS: CooldownStake assets & prefab built successfully.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[CooldownStakePrefabBuilder] FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        public static GameObject Build(bool saveReport = false)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EnsureFolderHierarchy(PrefabDir);

            ConfigureTextureImporter(ColorTexPath, isNormal: false, isSrgb: true);
            ConfigureTextureImporter(NormalTexPath, isNormal: true, isSrgb: false);
            ConfigureTextureImporter(MetalTexPath, isNormal: false, isSrgb: false);
            ConfigureFbxImporter(FbxPath);

            var colorTex = RequireAsset<Texture2D>(ColorTexPath);
            var normalTex = RequireAsset<Texture2D>(NormalTexPath);
            var metalTex = RequireAsset<Texture2D>(MetalTexPath);
            var fbxAsset = RequireAsset<GameObject>(FbxPath);
            var dialMesh = RequireAsset<Mesh>(DialMeshPath);

            Material bakedMat = EnsureBakedMaterial(colorTex, normalTex, metalTex);
            Material dialMat = EnsureDialMaterial();
            GameItemConfigSO itemConfig = EnsureItemConfig();
            SkillDefinition[] skills = SkillAssetPaths
                .Select(AssetDatabase.LoadAssetAtPath<SkillDefinition>)
                .Where(s => s != null)
                .ToArray();
            if (skills.Length == 0)
                throw new InvalidOperationException("未找到可用的 SkillDefinition 资产，无法装配定律铜橛 affectedSkills。");

            var root = new GameObject("定律铜橛");
            try
            {
                var snapItem = root.AddComponent<SnapItem>();
                var rb = root.AddComponent<Rigidbody>();
                rb.mass = 0.4f;
                rb.linearDamping = 0f;
                rb.angularDamping = 0.05f;
                rb.useGravity = false;
                rb.isKinematic = true;

                var rootCollider = root.AddComponent<BoxCollider>();
                rootCollider.center = new Vector3(0f, 0.1375f, 0f);
                rootCollider.size = new Vector3(0.042f, 0.165f, 0.042f);

                var stake = root.AddComponent<CooldownStake>();
                stake.definition = itemConfig;
                stake.recoveryRate = 2f;
                stake.duration = 12f;
                stake.radius = 1.5f;
                stake.stowEuler = Vector3.zero;
                stake.affectedSkills = skills;

                // 探地端与握点
                var tip = new GameObject("探地端").transform;
                tip.SetParent(root.transform, false);
                tip.localPosition = Vector3.zero;
                stake.insertionTip = tip;

                var grip = new GameObject("握点").transform;
                grip.SetParent(root.transform, false);
                grip.localPosition = new Vector3(0f, 0.115f, 0f);
                stake.grip = grip;

                // 窄鞘入鞘判定包络（仅底部 5.5cm 锥段进入工具带 TallSleeve）
                var stowGo = new GameObject("入鞘段");
                stowGo.transform.SetParent(root.transform, false);
                stowGo.transform.localPosition = Vector3.zero;
                var stowCol = stowGo.AddComponent<BoxCollider>();
                stowCol.center = new Vector3(0f, 0.0275f, 0f);
                stowCol.size = new Vector3(0.008f, 0.055f, 0.008f);
                stake.stowEnvelope = stowCol;

                // 冰蓝日晷半径示意盘（默认关闭，插地激活后在锥尖地面展开）
                var dialGo = new GameObject("冰蓝日晷");
                dialGo.transform.SetParent(root.transform, false);
                dialGo.transform.localPosition = Vector3.zero;
                dialGo.AddComponent<MeshFilter>().sharedMesh = dialMesh;
                var dialMr = dialGo.AddComponent<MeshRenderer>();
                dialMr.sharedMaterial = dialMat;
                dialMr.shadowCastingMode = ShadowCastingMode.Off;
                dialMr.receiveShadows = false;
                dialGo.SetActive(false);
                stake.dial = dialGo.transform;

                // 解包混元烘焙 FBX 网格（主体 + 独立齿环转轴）
                var fbxInst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
                PrefabUtility.UnpackPrefabInstance(fbxInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                var meshChildren = fbxInst.GetComponentsInChildren<MeshFilter>(true);
                Transform bodyTf = null;
                Transform gearMeshTf = null;
                foreach (var mf in meshChildren)
                {
                    if (!mf || !mf.sharedMesh) continue;
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr) mr.sharedMaterials = new[] { bakedMat };

                    if (mf.gameObject.name.Contains("齿环"))
                        gearMeshTf = mf.transform;
                    else
                        bodyTf = mf.transform;
                }

                if (!bodyTf || !gearMeshTf)
                    throw new InvalidOperationException("定律铜橛.fbx 缺少预期的 主体 或 齿环 网格节点。");

                // 保留主体世界姿势在 root 下，并用局部零旋转转轴包裹齿环使 Quaternion.Euler(0, yaw, 0) 严格绕垂直 Y 轴自转
                bodyTf.SetParent(root.transform, true);
                var gearPivot = new GameObject("齿环转轴").transform;
                gearPivot.SetParent(root.transform, false);
                gearPivot.position = gearMeshTf.position;
                gearPivot.localRotation = Quaternion.identity;
                gearMeshTf.SetParent(gearPivot, true);
                stake.gear = gearPivot;

                UnityEngine.Object.DestroyImmediate(fbxInst);

                var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok || !saved)
                    throw new InvalidOperationException("保存定律铜橛预制体失败：" + PrefabPath);

                AssetDatabase.SaveAssets();
                VerifySavedPrefab(saved, bakedMat, dialMat, saveReport);
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static void VerifySavedPrefab(GameObject prefab, Material bakedMat, Material dialMat, bool saveReport)
        {
            var stake = prefab.GetComponent<CooldownStake>();
            if (!stake || !stake.definition || !stake.grip || !stake.insertionTip || !stake.stowEnvelope || !stake.gear || !stake.dial)
                throw new InvalidOperationException("定律铜橛.prefab 关键字段引用存在空值。");
            if (stake.Kind != GameItemKind.CooldownStake)
                throw new InvalidOperationException("定律铜橛配置 Kind 不是 CooldownStake。");
            if (stake.gear.localRotation != Quaternion.identity)
                throw new InvalidOperationException("齿环转轴 localRotation 必须为 identity 以保证绕 Y 轴水平旋转。");
            if (stake.dial.gameObject.activeSelf)
                throw new InvalidOperationException("冰蓝日晷默认应处于关闭状态。");

            int triCount = 0;
            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var r in renderers)
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !m.shader || !m.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal))
                        throw new InvalidOperationException("定律铜橛存在非 URP 材质：" + (m ? m.name : "null"));
                }
                if (r.gameObject.name == "冰蓝日晷") continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh) triCount += mf.sharedMesh.triangles.Length / 3;
            }

            if (triCount <= 0 || triCount > 6000)
                throw new InvalidOperationException($"定律铜橛模型面数超出预期范围：{triCount}");

            if (saveReport)
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllLines(ReportPath, new[]
                {
                    DateTimeOffset.Now.ToString("o"),
                    $"PREFAB={PrefabPath}",
                    $"TRIANGLES={triCount}",
                    $"AFFECTED_SKILLS={stake.affectedSkills.Length}",
                    $"GEAR_PIVOT={stake.gear.name} @ {stake.gear.localPosition}",
                    $"BAKED_MAT={bakedMat.shader.name}",
                    $"DIAL_MAT={dialMat.shader.name}",
                    "STATUS=PASS"
                });
            }
        }

        static Material EnsureBakedMaterial(Texture2D colorTex, Texture2D normalTex, Texture2D metalTex)
        {
            var urpLit = Shader.Find("Universal Render Pipeline/Lit")
                ?? throw new InvalidOperationException("Missing shader Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(BakedMatPath);
            if (!mat)
            {
                mat = new Material(urpLit) { name = "定律铜橛_烘焙" };
                AssetDatabase.CreateAsset(mat, BakedMatPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetTexture("_BaseMap", colorTex);
            mat.SetTexture("_MainTex", colorTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BumpMap", normalTex);
            mat.SetFloat("_BumpScale", 1.0f);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", metalTex);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetFloat("_Metallic", 1.0f);
            mat.SetFloat("_Smoothness", 1.0f);
            mat.SetFloat("_GlossMapScale", 1.0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material EnsureDialMaterial()
        {
            var urpUnlit = Shader.Find("Universal Render Pipeline/Unlit")
                ?? throw new InvalidOperationException("Missing shader Universal Render Pipeline/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(DialMatPath);
            if (!mat)
            {
                mat = new Material(urpUnlit) { name = "冰蓝日晷材质" };
                AssetDatabase.CreateAsset(mat, DialMatPath);
            }
            else if (mat.shader != urpUnlit)
            {
                mat.shader = urpUnlit;
            }

            mat.SetColor("_BaseColor", new Color(0.31f, 0.86f, 1f, 1f));
            mat.SetColor("_Color", new Color(0.31f, 0.86f, 1f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameItemConfigSO EnsureItemConfig()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<GameItemConfigSO>(ItemConfigPath);
            if (!cfg)
            {
                cfg = ScriptableObject.CreateInstance<GameItemConfigSO>();
                AssetDatabase.CreateAsset(cfg, ItemConfigPath);
            }
            cfg.kind = GameItemKind.CooldownStake;
            cfg.heldScaleMultiplier = GameItemConfigSO.DefaultHeldScaleMultiplier;
            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        static void ConfigureTextureImporter(string path, bool isNormal, bool isSrgb)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti)
                throw new FileNotFoundException("缺少贴图资源", path);
            bool dirty = false;
            var targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
            if (ti.sRGBTexture != isSrgb) { ti.sRGBTexture = isSrgb; dirty = true; }
            if (ti.maxTextureSize != 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        static void ConfigureFbxImporter(string path)
        {
            if (AssetImporter.GetAtPath(path) is not ModelImporter mi)
                throw new FileNotFoundException("缺少 FBX 模型", path);
            bool dirty = false;
            if (mi.importBlendShapes) { mi.importBlendShapes = false; dirty = true; }
            if (mi.importCameras) { mi.importCameras = false; dirty = true; }
            if (mi.importLights) { mi.importLights = false; dirty = true; }
            if (mi.importAnimation) { mi.importAnimation = false; dirty = true; }
            if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; dirty = true; }
            if (mi.meshCompression != ModelImporterMeshCompression.Low) { mi.meshCompression = ModelImporterMeshCompression.Low; dirty = true; }
            if (mi.isReadable) { mi.isReadable = false; dirty = true; }
            if (dirty) mi.SaveAndReimport();
        }

        static T RequireAsset<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new FileNotFoundException("缺少资产", path);
            return asset;
        }

        static void EnsureFolderHierarchy(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string[] parts = folderPath.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
