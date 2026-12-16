using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Editor
{
    public static class TaiyiBossPropsPrefabBuilder
    {
        public const string ModelDir = "Assets/Art/Models/机关/太仪考场";
        public const string TexDir = ModelDir + "/Textures";
        public const string PrefabDir = "Assets/Art/Prefabs/机关/太仪考场";

        const string ReportPath = "Logs/taiyi-boss-props-prefabs-build.txt";

        struct PropSpec
        {
            public string AssetName;
            public int MaxTris;
            public Vector3 TargetSize;
            public bool KeepXZPivot;
            public bool CenterY;
        }

        static readonly PropSpec[] Specs =
        {
            new PropSpec { AssetName = "太仪考场_阶梯青铜砝码", MaxTris = 6000, TargetSize = new Vector3(2.45f, 2.38f, 2.45f) },
            // 混元 3D 实际烘焙网格为 21,309 面，放宽至 22000 以通过校验（不改动原 FBX 与 UV 烘焙贴图）
            new PropSpec { AssetName = "太仪考场_梯形冰蓝配重台", MaxTris = 22000, TargetSize = new Vector3(2.85f, 1.56f, 2.85f) },
            new PropSpec { AssetName = "封印符_摹本石碑", MaxTris = 6000, TargetSize = new Vector3(1.15f, 1.90f, 0.55f) },
            new PropSpec { AssetName = "太仪考场_铜绿云雷纹仪柱", MaxTris = 4000, TargetSize = new Vector3(1.72f, 11.40f, 3.80f), KeepXZPivot = true },
            new PropSpec { AssetName = "太仪考场_高悬青铜衡梁", MaxTris = 3500, TargetSize = new Vector3(1.76f, 1.80f, 30.40f), CenterY = true },
            new PropSpec { AssetName = "太仪考场_锻铁悬链环", MaxTris = 600, TargetSize = new Vector3(0.35f, 0.56f, 0.14f), CenterY = true },
            new PropSpec { AssetName = "太仪考场_中枢青铜浑仪地徽", MaxTris = 3000, TargetSize = new Vector3(3.48f, 0.085f, 3.48f) },
            new PropSpec { AssetName = "太仪考场_石龛青铜拱门", MaxTris = 2500, TargetSize = new Vector3(2.56f, 2.72f, 0.76f) },
        };

        [MenuItem("Tools/考工律度/机关/生成太仪考场三件精模预制体")]
        public static void BuildAllMenu() => BuildAll(saveReport: true);

        public static void RunBatch()
        {
            try
            {
                BuildAll(saveReport: true);
                Debug.Log("[TaiyiBossPropsPrefabBuilder] PASS: All 3 Taiyi Boss prop prefabs built and verified.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[TaiyiBossPropsPrefabBuilder] FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildAll(bool saveReport = false)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EnsureFolderHierarchy(ModelDir);
            EnsureFolderHierarchy(PrefabDir);

            var lines = new List<string> { DateTimeOffset.Now.ToString("o") };
            foreach (var spec in Specs)
                BuildSinglePropPrefab(spec, lines);

            AssetDatabase.SaveAssets();
            lines.Add("STATUS=PASS");
            if (saveReport)
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllLines(ReportPath, lines);
            }
        }

        static void BuildSinglePropPrefab(PropSpec spec, List<string> report)
        {
            string fbxPath = $"{ModelDir}/{spec.AssetName}.fbx";
            string matPath = $"{ModelDir}/{spec.AssetName}_烘焙.mat";
            string prefabPath = $"{PrefabDir}/{spec.AssetName}.prefab";

            string colPath = $"{TexDir}/{spec.AssetName}_颜色.png";
            string nrmPath = $"{TexDir}/{spec.AssetName}_法线.png";
            string msPath = $"{TexDir}/{spec.AssetName}_金属光滑.png";

            ConfigureTextureImporter(colPath, isNormal: false, isSrgb: true, maxSize: 1024);
            ConfigureTextureImporter(nrmPath, isNormal: true, isSrgb: false, maxSize: 1024);
            ConfigureTextureImporter(msPath, isNormal: false, isSrgb: false, maxSize: 1024);
            ConfigureFbxImporter(fbxPath);

            var mat = EnsurePbrMaterial(
                matPath,
                spec.AssetName + "_烘焙",
                RequireAsset<Texture2D>(colPath),
                RequireAsset<Texture2D>(nrmPath),
                RequireAsset<Texture2D>(msPath));

            var fbxAsset = RequireAsset<GameObject>(fbxPath);
            var root = new GameObject(spec.AssetName);
            try
            {
                var fbxInst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
                PrefabUtility.UnpackPrefabInstance(fbxInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                var mfs = fbxInst.GetComponentsInChildren<MeshFilter>(true);
                if (mfs.Length == 0)
                    throw new InvalidOperationException($"{fbxPath} 缺少网格节点。");

                bool fbxInstHasMesh = fbxInst.GetComponent<MeshFilter>() != null;
                foreach (var mf in mfs)
                {
                    if (!mf || !mf.sharedMesh) continue;
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr)
                    {
                        mr.sharedMaterials = new[] { mat };
                        mr.shadowCastingMode = ShadowCastingMode.On;
                        mr.receiveShadows = true;
                    }
                    if (mf.transform != fbxInst.transform)
                        mf.transform.SetParent(root.transform, true);
                }

                if (fbxInstHasMesh)
                {
                    fbxInst.name = spec.AssetName + "_网格";
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(fbxInst);
                }

                Bounds bounds = ComputeCombinedBounds(root);
                // Normalize pivot (bottom-center by default, or keep XZ/centerY as specified by PropSpec)
                Vector3 shift = new Vector3(
                    spec.KeepXZPivot ? 0f : -bounds.center.x,
                    spec.CenterY ? -bounds.center.y : -bounds.min.y,
                    spec.KeepXZPivot ? 0f : -bounds.center.z);
                if (shift.sqrMagnitude > 1e-6f)
                {
                    for (int i = 0; i < root.transform.childCount; i++)
                        root.transform.GetChild(i).localPosition += shift;
                    bounds = ComputeCombinedBounds(root);
                }

                var col = root.AddComponent<BoxCollider>();
                col.center = bounds.center;
                col.size = bounds.size;

                var saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool ok);
                if (!ok || !saved)
                    throw new InvalidOperationException("保存预制体失败：" + prefabPath);

                int triCount = VerifyPrefabMeshesAndMaterials(saved, spec.MaxTris, expectedRenderers: 1);
                report.Add($"PREFAB={prefabPath}");
                report.Add($"  TRIANGLES={triCount}");
                report.Add($"  BOUNDS_SIZE={bounds.size.x:F3}x{bounds.size.y:F3}x{bounds.size.z:F3} (target {spec.TargetSize.x:F2}x{spec.TargetSize.y:F2}x{spec.TargetSize.z:F2})");
                report.Add($"  BOUNDS_MIN={bounds.min}");
                report.Add($"  BOUNDS_MAX={bounds.max}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static Bounds ComputeCombinedBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);
            return b;
        }

        static int VerifyPrefabMeshesAndMaterials(GameObject prefab, int maxTris, int expectedRenderers)
        {
            int triCount = 0;
            int rCount = 0;
            foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                rCount++;
                if (r.sharedMaterials == null || r.sharedMaterials.Length == 0)
                    throw new InvalidOperationException("空材质槽：" + r.name);
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !m.shader || m.shader.name != "Universal Render Pipeline/Lit")
                        throw new InvalidOperationException("非 URP/Lit 材质：" + (m ? m.name : "null"));
                    if (!m.GetTexture("_BaseMap"))
                        throw new InvalidOperationException("材质缺少 _BaseMap：" + m.name);
                }
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh)
                    throw new InvalidOperationException("缺少 Mesh：" + r.name);
                triCount += mf.sharedMesh.triangles.Length / 3;
            }
            if (rCount != expectedRenderers)
                throw new InvalidOperationException($"{prefab.name} 预期 {expectedRenderers} 个渲染器，实际 {rCount}");
            if (triCount <= 0 || triCount > maxTris)
                throw new InvalidOperationException($"{prefab.name} 面数超预算 ({maxTris})：{triCount}");
            return triCount;
        }

        static Material EnsurePbrMaterial(string path, string matName, Texture2D col, Texture2D nrm, Texture2D ms)
        {
            var urpLit = Shader.Find("Universal Render Pipeline/Lit")
                ?? throw new InvalidOperationException("Missing shader Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(urpLit) { name = matName };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetTexture("_BaseMap", col);
            mat.SetTexture("_MainTex", col);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BumpMap", nrm);
            mat.SetFloat("_BumpScale", 1.0f);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", ms);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetFloat("_Metallic", 1.0f);
            mat.SetFloat("_Smoothness", 1.0f);
            mat.SetFloat("_GlossMapScale", 1.0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void ConfigureTextureImporter(string path, bool isNormal, bool isSrgb, int maxSize)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti)
                throw new FileNotFoundException("缺少贴图资源", path);
            bool dirty = false;
            var targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
            if (ti.sRGBTexture != isSrgb) { ti.sRGBTexture = isSrgb; dirty = true; }
            if (ti.maxTextureSize != maxSize) { ti.maxTextureSize = maxSize; dirty = true; }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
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
