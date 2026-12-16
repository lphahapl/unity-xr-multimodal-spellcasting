#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>
    /// 混元 3D + Blender 5.2 二期资产（P0-3 司衡校石残碑 / P0-5 崖门石闩玉楣 / P1-1 墨家试炼弩机 / P1-2 水力青铜传动轴）
    /// URP Lit 贴图与预制体批处理构建器（零 Standard 着色器）。
    /// </summary>
    public static class Ch01Ch02HunyuanPrefabsBuilder
    {
        // P0-3 司衡校石残碑
        public const string SteleModelDir = "Assets/Art/Models/道具/司衡校石残碑";
        public const string SteleFbxPath = SteleModelDir + "/司衡校石残碑.fbx";
        public const string SteleMatPath = SteleModelDir + "/司衡校石残碑_烘焙.mat";
        public const string StelePrefabDir = "Assets/Art/Prefabs/道具/司衡校石残碑";
        public const string StelePrefabPath = StelePrefabDir + "/司衡校石残碑.prefab";

        // P0-5 崖门 · 石闩与玉楣
        public const string GateModelDir = "Assets/Art/Models/建筑/崖门石闩玉楣";
        public const string GateFbxPath = GateModelDir + "/崖门石闩玉楣.fbx";
        public const string GateMatPath = GateModelDir + "/崖门石闩玉楣_烘焙.mat";
        public const string GatePrefabDir = "Assets/Art/Prefabs/建筑/崖门石闩玉楣";
        public const string GatePrefabPath = GatePrefabDir + "/崖门石闩玉楣.prefab";

        // P1-1 墨家试炼弩机
        public const string CrossbowModelDir = "Assets/Art/Models/机关/墨家试炼弩机";
        public const string CrossbowFbxPath = CrossbowModelDir + "/墨家试炼弩机.fbx";
        public const string CrossbowMatPath = CrossbowModelDir + "/墨家试炼弩机_烘焙.mat";
        public const string CrossbowPrefabDir = "Assets/Art/Prefabs/机关/墨家试炼弩机";
        public const string CrossbowPrefabPath = CrossbowPrefabDir + "/墨家试炼弩机.prefab";

        // P1-2 水力青铜传动轴
        public const string HydroModelDir = "Assets/Art/Models/机关/水力青铜传动轴";
        public const string HydroFbxPath = HydroModelDir + "/水力青铜传动轴.fbx";
        public const string HydroMatPath = HydroModelDir + "/水力青铜传动轴_烘焙.mat";
        public const string HydroPrefabDir = "Assets/Art/Prefabs/机关/水力青铜传动轴";
        public const string HydroPrefabPath = HydroPrefabDir + "/水力青铜传动轴.prefab";

        // P1-3 青铜棘轮分控杆（A / B 分控杆）
        public const string LeverModelDir = "Assets/Art/Models/机关/青铜棘轮分控杆";
        public const string LeverFbxPath = LeverModelDir + "/青铜棘轮分控杆.fbx";
        public const string LeverMatPath = LeverModelDir + "/青铜棘轮分控杆_烘焙.mat";
        public const string LeverMeshAssetPath = LeverModelDir + "/青铜棘轮分控杆_可动网格.asset";
        public const string LeverPrefabDir = "Assets/Art/Prefabs/机关/青铜棘轮分控杆";
        public const string LeverPrefabPath = LeverPrefabDir + "/青铜棘轮分控杆.prefab";

        // P1-4B 倾颓候装吊架
        public const string GantryModelDir = "Assets/Art/Models/道具/倾颓候装吊架";
        public const string GantryFbxPath = GantryModelDir + "/倾颓候装吊架.fbx";
        public const string GantryMatPath = GantryModelDir + "/倾颓候装吊架_烘焙.mat";
        public const string GantryPrefabDir = "Assets/Art/Prefabs/道具/倾颓候装吊架";
        public const string GantryPrefabPath = GantryPrefabDir + "/倾颓候装吊架.prefab";

        const string ReportPath = "Logs/hunyuan-p0p1-prefabs-build.txt";

        [MenuItem("Tools/考工律度/资产/构建本轮混元P0P1预制体（仅已落盘资产）")]
        public static void BuildAvailableMenu() => BuildAvailable(saveReport: true);

        public static void RunBatchAvailable()
        {
            try
            {
                BuildAvailable(saveReport: true);
                Debug.Log("[Ch01Ch02HunyuanPrefabsBuilder] PASS");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[Ch01Ch02HunyuanPrefabsBuilder] FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildAvailable(bool saveReport = false)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var lines = new List<string> { DateTimeOffset.Now.ToString("o") };

            if (File.Exists(SteleFbxPath))
                BuildSingleMeshPrefab("司衡校石残碑", SteleModelDir, SteleFbxPath, SteleMatPath, StelePrefabDir, StelePrefabPath,
                    1024, 6500, addBottomCenterCollider: true, anchorOffset: new Vector3(0f, 1.62f, 0.29f), anchorName: "铜铭牌", recenterBottom: true, lines: lines);

            if (File.Exists(GateFbxPath))
                BuildSingleMeshPrefab("崖门石闩玉楣", GateModelDir, GateFbxPath, GateMatPath, GatePrefabDir, GatePrefabPath,
                    2048, 12500, addBottomCenterCollider: false, anchorOffset: Vector3.zero, anchorName: null, recenterBottom: true, lines: lines);

            if (File.Exists(CrossbowFbxPath))
                BuildSingleMeshPrefab("墨家试炼弩机", CrossbowModelDir, CrossbowFbxPath, CrossbowMatPath, CrossbowPrefabDir, CrossbowPrefabPath,
                    1024, 7000, addBottomCenterCollider: false, anchorOffset: Vector3.zero, anchorName: null, recenterBottom: false, lines: lines);

            if (File.Exists(HydroFbxPath))
                BuildHydroGearPrefab(lines);

            if (File.Exists(GantryFbxPath))
                BuildSingleMeshPrefab("倾颓候装吊架", GantryModelDir, GantryFbxPath, GantryMatPath, GantryPrefabDir, GantryPrefabPath,
                    1024, 5500, addBottomCenterCollider: false, anchorOffset: Vector3.zero, anchorName: null, recenterBottom: false, lines: lines);

            if (File.Exists(LeverFbxPath))
                BuildBronzeRatchetLeverAssets(lines);

            AssetDatabase.SaveAssets();
            lines.Add("STATUS=PASS");
            if (saveReport)
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllLines(ReportPath, lines);
            }
        }

        static Material PrepareBakedMaterial(string prefix, string modelDir, string matPath, int maxSize)
        {
            string texDir = modelDir + "/Textures";
            string colP = $"{texDir}/{prefix}_颜色.png";
            string nrmP = $"{texDir}/{prefix}_法线.png";
            string msP  = $"{texDir}/{prefix}_金属光滑.png";

            ConfigureTextureImporter(colP, isNormal: false, isSrgb: true, maxSize: maxSize);
            ConfigureTextureImporter(nrmP, isNormal: true,  isSrgb: false, maxSize: maxSize);
            ConfigureTextureImporter(msP,  isNormal: false, isSrgb: false, maxSize: maxSize);

            return EnsurePbrMaterial(
                matPath, prefix + "_烘焙",
                RequireAsset<Texture2D>(colP),
                RequireAsset<Texture2D>(nrmP),
                RequireAsset<Texture2D>(msP));
        }

        static void BuildSingleMeshPrefab(
            string prefix, string modelDir, string fbxPath, string matPath,
            string prefabDir, string prefabPath, int texSize, int maxTris,
            bool addBottomCenterCollider, Vector3 anchorOffset, string anchorName,
            bool recenterBottom, List<string> lines)
        {
            EnsureFolderHierarchy(prefabDir);
            ConfigureFbxImporter(fbxPath);
            var mat = PrepareBakedMaterial(prefix, modelDir, matPath, texSize);

            var fbxAsset = RequireAsset<GameObject>(fbxPath);
            var root = new GameObject(prefix);
            try
            {
                var fbxInst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
                PrefabUtility.UnpackPrefabInstance(fbxInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                var mfs = fbxInst.GetComponentsInChildren<MeshFilter>(true);
                if (mfs.Length == 0)
                    throw new InvalidOperationException(fbxPath + " 缺少 MeshFilter。");

                bool fbxHasMesh = fbxInst.GetComponent<MeshFilter>() != null;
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
                if (fbxHasMesh)
                    fbxInst.name = prefix + "_网格";
                else
                    UnityEngine.Object.DestroyImmediate(fbxInst);

                Bounds bounds = ComputeCombinedBounds(root);
                if (recenterBottom)
                {
                    Vector3 shift = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
                    if (shift.sqrMagnitude > 1e-6f)
                    {
                        for (int i = 0; i < root.transform.childCount; i++)
                            root.transform.GetChild(i).localPosition += shift;
                        bounds = ComputeCombinedBounds(root);
                    }
                }

                if (addBottomCenterCollider)
                {
                    var col = root.AddComponent<BoxCollider>();
                    col.center = bounds.center;
                    col.size = bounds.size;
                }

                if (!string.IsNullOrEmpty(anchorName))
                {
                    var anchor = new GameObject(anchorName);
                    anchor.transform.SetParent(root.transform, false);
                    anchor.transform.localPosition = anchorOffset;
                }

                var saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool ok);
                if (!ok || !saved)
                    throw new InvalidOperationException("保存 Prefab 失败：" + prefabPath);

                int triCount = VerifyPrefabMeshesAndMaterials(saved, maxTris);
                lines.Add($"PREFAB={prefabPath} TRIANGLES={triCount} SIZE={bounds.size.x:F3}x{bounds.size.y:F3}x{bounds.size.z:F3}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static void BuildHydroGearPrefab(List<string> lines)
        {
            EnsureFolderHierarchy(HydroPrefabDir);
            ConfigureFbxImporter(HydroFbxPath);
            var mat = PrepareBakedMaterial("水力青铜传动轴", HydroModelDir, HydroMatPath, 1024);

            var fbxAsset = RequireAsset<GameObject>(HydroFbxPath);
            var root = new GameObject("水力青铜传动轴");
            try
            {
                var fbxInst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
                PrefabUtility.UnpackPrefabInstance(fbxInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                foreach (var mr in fbxInst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    mr.sharedMaterials = new[] { mat };
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    mr.receiveShadows = true;
                }
                while (fbxInst.transform.childCount > 0)
                    fbxInst.transform.GetChild(0).SetParent(root.transform, true);
                UnityEngine.Object.DestroyImmediate(fbxInst);

                if (!root.transform.Find("GB08_DriveShaft_Rotor"))
                    throw new InvalidOperationException(HydroFbxPath + " 缺少子节点 GB08_DriveShaft_Rotor。");
                if (!root.transform.Find("GB08_StonePiers"))
                    throw new InvalidOperationException(HydroFbxPath + " 缺少子节点 GB08_StonePiers。");

                var saved = PrefabUtility.SaveAsPrefabAsset(root, HydroPrefabPath, out bool ok);
                if (!ok || !saved)
                    throw new InvalidOperationException("保存水力青铜传动轴 Prefab 失败：" + HydroPrefabPath);

                int triCount = VerifyPrefabMeshesAndMaterials(saved, 9000);
                Bounds b = ComputeCombinedBounds(root);
                lines.Add($"PREFAB={HydroPrefabPath} TRIANGLES={triCount} SIZE={b.size.x:F3}x{b.size.y:F3}x{b.size.z:F3}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static void BuildBronzeRatchetLeverAssets(List<string> lines)
        {
            EnsureFolderHierarchy(LeverPrefabDir);
            ConfigureFbxImporter(LeverFbxPath, isReadable: true);
            var mat = PrepareBakedMaterial("青铜棘轮分控杆", LeverModelDir, LeverMatPath, 1024);

            var fbxAsset = RequireAsset<GameObject>(LeverFbxPath);
            var mfSrc = fbxAsset.GetComponentInChildren<MeshFilter>(true);
            if (!mfSrc || !mfSrc.sharedMesh)
                throw new InvalidOperationException(LeverFbxPath + " 缺少 MeshFilter。");

            Mesh srcMesh = mfSrc.sharedMesh;
            if (srcMesh.subMeshCount != 4)
                throw new InvalidOperationException($"{LeverFbxPath} 必须包含 4 个子网格，当前={srcMesh.subMeshCount}");

            // Bake FBX child transform (e.g. -90° X) directly into Unity Y-up readable Mesh asset for Chapter02BasketBControl.
            Matrix4x4 bakeMat = mfSrc.transform.localToWorldMatrix;
            var bakedMesh = UnityEngine.Object.Instantiate(srcMesh);
            bakedMesh.name = "青铜棘轮分控杆_可动网格";

            Vector3[] verts = bakedMesh.vertices;
            Vector3[] norms = bakedMesh.normals;
            Vector4[] tans = bakedMesh.tangents;
            Matrix4x4 normMat = bakeMat.inverse.transpose;
            for (int i = 0; i < verts.Length; i++)
                verts[i] = bakeMat.MultiplyPoint3x4(verts[i]);
            for (int i = 0; i < norms.Length; i++)
                norms[i] = normMat.MultiplyVector(norms[i]).normalized;
            for (int i = 0; i < tans.Length; i++)
            {
                Vector3 t = normMat.MultiplyVector(new Vector3(tans[i].x, tans[i].y, tans[i].z)).normalized;
                tans[i] = new Vector4(t.x, t.y, t.z, tans[i].w);
            }
            bakedMesh.vertices = verts;
            bakedMesh.normals = norms;
            if (tans.Length == verts.Length) bakedMesh.tangents = tans;

            // Compute exact submesh bounds so TryAimGrip SubMesh(3).bounds.IntersectRay works accurately
            for (int s = 0; s < bakedMesh.subMeshCount; s++)
            {
                int[] tris = bakedMesh.GetTriangles(s);
                if (tris.Length > 0)
                {
                    Bounds sb = new Bounds(verts[tris[0]], Vector3.zero);
                    for (int k = 1; k < tris.Length; k++)
                        sb.Encapsulate(verts[tris[k]]);
                    var desc = bakedMesh.GetSubMesh(s);
                    desc.bounds = sb;
                    bakedMesh.SetSubMesh(s, desc, MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontRecalculateBounds);
                }
            }
            bakedMesh.RecalculateBounds();

            Bounds gripBounds = bakedMesh.GetSubMesh(3).bounds;
            if (Vector3.Distance(gripBounds.center, new Vector3(0.10f, 1.10f, 0f)) > 0.20f)
                throw new InvalidOperationException($"青铜棘轮分控杆 SubMesh(3) 握柄中心偏离预期 (0.10, 1.10, 0)：实际={gripBounds.center:F3}");

            var existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(LeverMeshAssetPath);
            if (existingMesh != null)
            {
                EditorUtility.CopySerialized(bakedMesh, existingMesh);
                EditorUtility.SetDirty(existingMesh);
                UnityEngine.Object.DestroyImmediate(bakedMesh);
            }
            else
            {
                AssetDatabase.CreateAsset(bakedMesh, LeverMeshAssetPath);
            }
            AssetDatabase.SaveAssets();
            var savedMesh = RequireAsset<Mesh>(LeverMeshAssetPath);

            var root = new GameObject("青铜棘轮分控杆");
            try
            {
                var mf = root.AddComponent<MeshFilter>();
                var mr = root.AddComponent<MeshRenderer>();
                mf.sharedMesh = savedMesh;
                mr.sharedMaterials = new[] { mat, mat, mat, mat };
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;

                var saved = PrefabUtility.SaveAsPrefabAsset(root, LeverPrefabPath, out bool ok);
                if (!ok || !saved)
                    throw new InvalidOperationException("保存青铜棘轮分控杆 Prefab 失败：" + LeverPrefabPath);

                int triCount = VerifyPrefabMeshesAndMaterials(saved, 6500);
                Bounds b = savedMesh.bounds;
                lines.Add($"PREFAB={LeverPrefabPath} MESH={LeverMeshAssetPath} TRIANGLES={triCount} SUBMESHES={savedMesh.subMeshCount} GRIP_CENTER={gripBounds.center:F3} SIZE={b.size.x:F3}x{b.size.y:F3}x{b.size.z:F3}");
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

        static int VerifyPrefabMeshesAndMaterials(GameObject prefab, int maxTris)
        {
            int triCount = 0;
            foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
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

        static void ConfigureFbxImporter(string path, bool isReadable = false)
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
            if (mi.isReadable != isReadable) { mi.isReadable = isReadable; dirty = true; }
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
#endif
