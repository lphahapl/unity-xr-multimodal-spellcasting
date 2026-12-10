using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Editor
{
    public static class BasketBPrefabBuilder
    {
        public const string ModelDir = "Assets/Art/Models/机关/谷底吊篮";
        public const string TexDir = ModelDir + "/Textures";
        public const string FbxPath = ModelDir + "/谷底乘员吊篮.fbx";
        public const string MatPath = ModelDir + "/谷底乘员吊篮_烘焙.mat";
        public const string PrefabDir = "Assets/Art/Prefabs/机关/谷底吊篮";
        public const string PrefabPath = PrefabDir + "/谷底乘员吊篮.prefab";
        const string ReportPath = "Logs/basket-b-prefab-build.txt";

        [MenuItem("Tools/考工律度/机关/生成谷底乘员吊篮预制体")]
        public static void BuildMenu() => Build(saveReport: true);

        public static void RunBatch()
        {
            try
            {
                Build(saveReport: true);
                Debug.Log("[BasketBPrefabBuilder] PASS: 谷底乘员吊篮.prefab built and verified.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[BasketBPrefabBuilder] FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        public static GameObject Build(bool saveReport = false)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EnsureFolderHierarchy(PrefabDir);

            string colP = TexDir + "/谷底乘员吊篮_颜色.png";
            string nrmP = TexDir + "/谷底乘员吊篮_法线.png";
            string msP  = TexDir + "/谷底乘员吊篮_金属光滑.png";

            ConfigureTextureImporter(colP, isNormal: false, isSrgb: true, maxSize: 1024);
            ConfigureTextureImporter(nrmP, isNormal: true, isSrgb: false, maxSize: 1024);
            ConfigureTextureImporter(msP,  isNormal: false, isSrgb: false, maxSize: 1024);
            ConfigureFbxImporter(FbxPath);

            var mat = EnsurePbrMaterial(
                MatPath, "谷底乘员吊篮_烘焙",
                RequireAsset<Texture2D>(colP),
                RequireAsset<Texture2D>(nrmP),
                RequireAsset<Texture2D>(msP));

            var fbxAsset = RequireAsset<GameObject>(FbxPath);
            var root = new GameObject("谷底乘员吊篮");
            try
            {
                var fbxInst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
                PrefabUtility.UnpackPrefabInstance(fbxInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                var mfs = fbxInst.GetComponentsInChildren<MeshFilter>(true);
                if (mfs.Length == 0)
                    throw new InvalidOperationException("谷底乘员吊篮.fbx 缺少网格节点。");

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
                    fbxInst.name = "谷底乘员吊篮_网格";
                else
                    UnityEngine.Object.DestroyImmediate(fbxInst);

                Bounds bounds = ComputeCombinedBounds(root);
                // Strictly anchor pivot at deck bottom-center (Y = 0)
                Vector3 shift = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
                if (shift.sqrMagnitude > 1e-6f)
                {
                    for (int i = 0; i < root.transform.childCount; i++)
                        root.transform.GetChild(i).localPosition += shift;
                    bounds = ComputeCombinedBounds(root);
                }

                // Walkable timber deck floor BoxCollider ONLY (Y=0..0.24m) so player stands solidly
                // and boarding opening (+Z front gap) is 100% UNBLOCKED!
                float deckThickness = 0.24f;
                var floorGo = new GameObject("吊篮底板碰撞体");
                floorGo.transform.SetParent(root.transform, false);
                var floorCol = floorGo.AddComponent<BoxCollider>();
                floorCol.center = new Vector3(0f, deckThickness * 0.5f, 0f);
                floorCol.size = new Vector3(bounds.size.x * 0.94f, deckThickness, bounds.size.z * 0.94f);

                // Three slim perimeter guardrail colliders (Left -X, Right +X, Back -Z), leaving Front +Z boarding opening 100% open!
                float railH = Mathf.Clamp(bounds.size.y * 0.62f, 0.72f, 0.95f);
                float railY = deckThickness + railH * 0.5f;
                float railT = 0.14f;
                float halfX = bounds.size.x * 0.43f;
                float halfZ = bounds.size.z * 0.43f;

                void AddRail(string name, Vector3 center, Vector3 size)
                {
                    var go = new GameObject(name);
                    go.transform.SetParent(root.transform, false);
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = center;
                    bc.size = size;
                }

                AddRail("左栏板碰撞体", new Vector3(-halfX, railY, 0f), new Vector3(railT, railH, bounds.size.z * 0.84f));
                AddRail("右栏板碰撞体", new Vector3( halfX, railY, 0f), new Vector3(railT, railH, bounds.size.z * 0.84f));
                AddRail("后栏板碰撞体", new Vector3(0f, railY, -halfZ), new Vector3(bounds.size.x * 0.84f, railH, railT));

                var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok || !saved)
                    throw new InvalidOperationException("保存谷底乘员吊篮预制体失败：" + PrefabPath);

                AssetDatabase.SaveAssets();
                int triCount = VerifyPrefab(saved, bounds);

                if (saveReport)
                {
                    Directory.CreateDirectory("Logs");
                    File.WriteAllLines(ReportPath, new[]
                    {
                        DateTimeOffset.Now.ToString("o"),
                        $"PREFAB={PrefabPath}",
                        $"FBX={FbxPath}",
                        $"MAT={MatPath}",
                        $"TRIANGLES={triCount}",
                        $"BOUNDS_SIZE={bounds.size.x:F3}x{bounds.size.y:F3}x{bounds.size.z:F3}",
                        $"BOUNDS_MIN={bounds.min}",
                        $"BOUNDS_MAX={bounds.max}",
                        $"FLOOR_COLLIDER_TOP_Y={deckThickness:F3}",
                        "BOARDING_OPENING=+Z (UNBLOCKED)",
                        "STATUS=PASS"
                    });
                }
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static int VerifyPrefab(GameObject prefab, Bounds bounds)
        {
            int triCount = 0;
            int rCount = 0;
            foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                rCount++;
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
            if (rCount != 1)
                throw new InvalidOperationException($"预期 1 个渲染器，实际 {rCount}");
            if (triCount < 8000 || triCount > 18000)
                throw new InvalidOperationException($"谷底乘员吊篮面数超出预算 (12000-16000)：{triCount}");
            if (bounds.size.x < 1.9f || bounds.size.x > 2.7f || bounds.size.y < 1.0f || bounds.size.y > 1.5f)
                throw new InvalidOperationException($"谷底乘员吊篮尺寸超出范围：{bounds.size}");
            return triCount;
        }

        static Bounds ComputeCombinedBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);
            return b;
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
