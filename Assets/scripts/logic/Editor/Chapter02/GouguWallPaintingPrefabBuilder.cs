using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Editor
{
    public static class GouguWallPaintingPrefabBuilder
    {
        public const string TexPath = "Assets/Art/Textures/机关/校矩双榫台/墙面勾股图挂画.png";
        public const string ModelDir = "Assets/Art/Models/机关/校矩双榫台";
        public const string FbxPath = ModelDir + "/墙面勾股图挂画.fbx";
        public const string FrameMatPath = ModelDir + "/墙面勾股图_木框.mat";
        public const string CanvasMatPath = ModelDir + "/墙面勾股图_画心.mat";
        public const string PrefabDir = "Assets/Art/Prefabs/机关/校矩双榫台";
        public const string PrefabPath = PrefabDir + "/墙面勾股图挂画.prefab";
        const string ReportPath = "Logs/gougu-wall-painting-build.txt";

        [MenuItem("Tools/考工律度/机关/生成墙面勾股图挂画预制体")]
        public static void BuildMenu() => Build(saveReport: true);

        public static void RunBatch()
        {
            try
            {
                Build(saveReport: true);
                Debug.Log("[GouguWallPaintingPrefabBuilder] PASS: 墙面勾股图挂画 prefab built and verified.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[GouguWallPaintingPrefabBuilder] FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        public static GameObject Build(bool saveReport = false)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EnsureFolderHierarchy(ModelDir);
            EnsureFolderHierarchy(PrefabDir);

            ConfigureTextureImporter(TexPath);
            ConfigureFbxImporter(FbxPath);

            var paintingTex = RequireAsset<Texture2D>(TexPath);
            var fbxAsset = RequireAsset<GameObject>(FbxPath);

            Material frameMat = EnsureUrpLitMaterial(FrameMatPath, "墙面勾股图_木框", paintingTex, smoothness: 0.24f);
            Material canvasMat = EnsureUrpLitMaterial(CanvasMatPath, "墙面勾股图_画心", paintingTex, smoothness: 0.08f);

            var root = new GameObject("墙面勾股图挂画");
            try
            {
                var fbxInst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
                PrefabUtility.UnpackPrefabInstance(fbxInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                var meshFilters = fbxInst.GetComponentsInChildren<MeshFilter>(true);
                if (meshFilters.Length == 0)
                    throw new InvalidOperationException("墙面勾股图挂画.fbx 未包含有效 MeshFilter。");

                Transform frameTf = null;
                Transform canvasTf = null;
                foreach (var mf in meshFilters)
                {
                    if (!mf || !mf.sharedMesh) continue;
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (!mr) continue;

                    bool isCanvas = mf.gameObject.name.Contains("画心") || mf.sharedMesh.triangles.Length <= 6;
                    mr.sharedMaterials = new[] { isCanvas ? canvasMat : frameMat };
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    mr.receiveShadows = true;

                    if (isCanvas)
                        canvasTf = mf.transform;
                    else
                        frameTf = mf.transform;
                }

                if (!frameTf || !canvasTf)
                    throw new InvalidOperationException("墙面勾股图挂画.fbx 缺少预期的 熏榆木框 或 勾股画心 节点。");

                frameTf.SetParent(root.transform, true);
                canvasTf.SetParent(root.transform, true);
                UnityEngine.Object.DestroyImmediate(fbxInst);

                // Compute aggregate world bounds of the assembled painting at root identity
                var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
                Bounds totalBounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                    totalBounds.Encapsulate(renderers[i].bounds);

                // Ensure front faces +Z with back flush at Z = 0
                Vector3 canvasNormalWorld = GetCanvasWorldNormal(canvasTf);
                if (canvasNormalWorld.z < -0.5f)
                {
                    // Rotate both children 180 deg around Y so front faces +Z, then shift Z so back sits at 0
                    frameTf.RotateAround(Vector3.zero, Vector3.up, 180f);
                    canvasTf.RotateAround(Vector3.zero, Vector3.up, 180f);
                    totalBounds = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++)
                        totalBounds.Encapsulate(renderers[i].bounds);
                }

                // Shift children so X/Y are centered at 0 and back face is flush at Z = 0 (protruding into +Z)
                Vector3 shift = new Vector3(-totalBounds.center.x, -totalBounds.center.y, -totalBounds.min.z);
                if (shift.sqrMagnitude > 1e-6f)
                {
                    frameTf.localPosition += shift;
                    canvasTf.localPosition += shift;
                    totalBounds = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++)
                        totalBounds.Encapsulate(renderers[i].bounds);
                }

                var col = root.AddComponent<BoxCollider>();
                col.center = totalBounds.center;
                col.size = totalBounds.size;

                var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok || !saved)
                    throw new InvalidOperationException("保存墙面勾股图挂画预制体失败：" + PrefabPath);

                AssetDatabase.SaveAssets();
                VerifySavedPrefab(saved, totalBounds, GetCanvasWorldNormal(canvasTf), saveReport);
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static Vector3 GetCanvasWorldNormal(Transform canvasTf)
        {
            var mf = canvasTf.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh) return Vector3.forward;
            var mesh = mf.sharedMesh;
            var verts = mesh.vertices;
            var tris = mesh.triangles;
            if (verts == null || tris == null || tris.Length < 3) return Vector3.forward;
            Vector3 p0 = canvasTf.TransformPoint(verts[tris[0]]);
            Vector3 p1 = canvasTf.TransformPoint(verts[tris[1]]);
            Vector3 p2 = canvasTf.TransformPoint(verts[tris[2]]);
            return Vector3.Cross(p1 - p0, p2 - p0).normalized;
        }

        static void VerifySavedPrefab(GameObject prefab, Bounds bounds, Vector3 canvasNormal, bool saveReport)
        {
            int triCount = 0;
            int rendererCount = 0;
            foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                rendererCount++;
                if (r.sharedMaterials == null || r.sharedMaterials.Length == 0)
                    throw new InvalidOperationException("墙面勾股图挂画存在空材质槽：" + r.name);
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !m.shader || m.shader.name != "Universal Render Pipeline/Lit")
                        throw new InvalidOperationException("墙面勾股图挂画存在非 URP/Lit 材质：" + (m ? m.name + " (" + (m.shader ? m.shader.name : "null") + ")" : "null"));
                    if (!m.GetTexture("_BaseMap"))
                        throw new InvalidOperationException("材质缺少 _BaseMap：" + m.name);
                }
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh)
                    throw new InvalidOperationException("MeshRenderer 缺少 Mesh：" + r.name);
                triCount += mf.sharedMesh.triangles.Length / 3;
            }

            if (rendererCount != 2)
                throw new InvalidOperationException($"预期 2 个 MeshRenderer，实际：{rendererCount}");
            if (triCount <= 0 || triCount >= 500)
                throw new InvalidOperationException($"墙面勾股图挂画面数超出预期 (<500)：{triCount}");
            if (Mathf.Abs(bounds.size.x - 1.60f) > 0.05f || Mathf.Abs(bounds.size.y - 1.20f) > 0.05f || Mathf.Abs(bounds.size.z - 0.08f) > 0.02f)
                throw new InvalidOperationException($"墙面勾股图挂画尺寸异常：{bounds.size}");
            if (canvasNormal.z < 0.95f)
                throw new InvalidOperationException($"画心朝向未指向 +Z：{canvasNormal}");

            if (saveReport)
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllLines(ReportPath, new[]
                {
                    DateTimeOffset.Now.ToString("o"),
                    $"PREFAB={PrefabPath}",
                    $"FBX={FbxPath}",
                    $"TEXTURE={TexPath}",
                    $"FRAME_MAT={FrameMatPath}",
                    $"CANVAS_MAT={CanvasMatPath}",
                    $"RENDERERS={rendererCount}",
                    $"TRIANGLES={triCount}",
                    $"BOUNDS_SIZE={bounds.size.x:F3}x{bounds.size.y:F3}x{bounds.size.z:F3}",
                    $"BOUNDS_MIN={bounds.min}",
                    $"BOUNDS_MAX={bounds.max}",
                    $"CANVAS_NORMAL={canvasNormal}",
                    "STATUS=PASS"
                });
            }
        }

        static Material EnsureUrpLitMaterial(string path, string matName, Texture2D baseTex, float smoothness)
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

            mat.SetTexture("_BaseMap", baseTex);
            mat.SetTexture("_MainTex", baseTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetColor("_Color", Color.white);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_SpecularHighlights", 1f);
            mat.SetFloat("_EnvironmentReflections", 1f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void ConfigureTextureImporter(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti)
                throw new FileNotFoundException("缺少挂画贴图资源", path);
            bool dirty = false;
            if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; dirty = true; }
            if (!ti.sRGBTexture) { ti.sRGBTexture = true; dirty = true; }
            if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; dirty = true; }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
            if (ti.anisoLevel != 4) { ti.anisoLevel = 4; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        static void ConfigureFbxImporter(string path)
        {
            if (AssetImporter.GetAtPath(path) is not ModelImporter mi)
                throw new FileNotFoundException("缺少挂画 FBX 模型", path);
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
