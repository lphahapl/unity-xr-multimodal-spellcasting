using System;
using System.IO;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Editor
{
    public static class GouguAndGlyphPrefabsBuilder
    {
        // 1. 校矩双榫机关台
        public const string GouguModelDir = "Assets/Art/Models/机关/校矩双榫台";
        public const string GouguTexDir = GouguModelDir + "/Textures";
        public const string GouguFbxPath = GouguModelDir + "/校矩双榫机关台.fbx";
        public const string GouguTopMatPath = GouguModelDir + "/校矩双榫台_青铜台面.mat";
        public const string GouguBaseMatPath = GouguModelDir + "/校矩双榫台_基座石木.mat";
        public const string GouguPrefabDir = "Assets/Art/Prefabs/机关/校矩双榫台";
        public const string GouguPrefabPath = GouguPrefabDir + "/校矩双榫机关台.prefab";

        // 2. 墨规画符石案
        public const string GlyphModelDir = "Assets/Art/Models/道具/墨规画符石案";
        public const string GlyphTexDir = GlyphModelDir + "/Textures";
        public const string GlyphFbxPath = GlyphModelDir + "/墨规画符石案.fbx";
        public const string GlyphMatPath = GlyphModelDir + "/墨规画符石案_烘焙.mat";
        public const string GlyphPrefabDir = "Assets/Art/Prefabs/道具/墨规画符石案";
        public const string GlyphPrefabPath = GlyphPrefabDir + "/墨规画符石案.prefab";

        const string ReportPath = "Logs/gougu-and-glyph-prefabs-build.txt";

        [MenuItem("Tools/考工律度/机关/生成校矩双榫台与墨规石案预制体")]
        public static void BuildAllMenu() => BuildAll(saveReport: true);

        public static void RunBatch()
        {
            try
            {
                BuildAll(saveReport: true);
                Debug.Log("[GouguAndGlyphPrefabsBuilder] PASS: Both 校矩双榫机关台.prefab and 墨规画符石案.prefab built and verified.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[GouguAndGlyphPrefabsBuilder] FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildAll(bool saveReport = false)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var lines = new System.Collections.Generic.List<string> { DateTimeOffset.Now.ToString("o") };

            BuildGouguTablePrefab(lines);
            BuildGlyphStoneTablePrefab(lines);

            AssetDatabase.SaveAssets();
            lines.Add("STATUS=PASS");
            if (saveReport)
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllLines(ReportPath, lines);
            }
        }

        static void BuildGouguTablePrefab(System.Collections.Generic.List<string> report)
        {
            EnsureFolderHierarchy(GouguPrefabDir);

            string topColP = GouguTexDir + "/校矩双榫台_台面_颜色.png";
            string topNrmP = GouguTexDir + "/校矩双榫台_台面_法线.png";
            string topMsP  = GouguTexDir + "/校矩双榫台_台面_金属光滑.png";
            string basColP = GouguTexDir + "/校矩双榫台_基座_颜色.png";
            string basNrmP = GouguTexDir + "/校矩双榫台_基座_法线.png";
            string basMsP  = GouguTexDir + "/校矩双榫台_基座_金属光滑.png";

            ConfigureTextureImporter(topColP, isNormal: false, isSrgb: true, maxSize: 1024);
            ConfigureTextureImporter(topNrmP, isNormal: true, isSrgb: false, maxSize: 1024);
            ConfigureTextureImporter(topMsP,  isNormal: false, isSrgb: false, maxSize: 1024);
            ConfigureTextureImporter(basColP, isNormal: false, isSrgb: true, maxSize: 1024);
            ConfigureTextureImporter(basNrmP, isNormal: true, isSrgb: false, maxSize: 1024);
            ConfigureTextureImporter(basMsP,  isNormal: false, isSrgb: false, maxSize: 1024);
            ConfigureFbxImporter(GouguFbxPath);

            var topMat = EnsurePbrMaterial(
                GouguTopMatPath, "校矩双榫台_青铜台面",
                RequireAsset<Texture2D>(topColP),
                RequireAsset<Texture2D>(topNrmP),
                RequireAsset<Texture2D>(topMsP));
            var baseMat = EnsurePbrMaterial(
                GouguBaseMatPath, "校矩双榫台_基座石木",
                RequireAsset<Texture2D>(basColP),
                RequireAsset<Texture2D>(basNrmP),
                RequireAsset<Texture2D>(basMsP));

            var fbxAsset = RequireAsset<GameObject>(GouguFbxPath);
            var root = new GameObject("校矩双榫机关台");
            try
            {
                var fbxInst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
                PrefabUtility.UnpackPrefabInstance(fbxInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                Transform baseTf = null;
                Transform gouTf = null;
                Transform guTf = null;
                Transform knobTf = null;

                foreach (var mf in fbxInst.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf || !mf.sharedMesh) continue;
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (!mr) continue;
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    mr.receiveShadows = true;

                    string n = mf.gameObject.name;
                    if (n.Contains("基座铜盘"))
                    {
                        mr.sharedMaterials = new[] { topMat, baseMat };
                        baseTf = mf.transform;
                    }
                    else if (n.Contains("勾滑榫"))
                    {
                        mr.sharedMaterials = new[] { baseMat };
                        gouTf = mf.transform;
                    }
                    else if (n.Contains("股滑榫"))
                    {
                        mr.sharedMaterials = new[] { baseMat };
                        guTf = mf.transform;
                    }
                    else if (n.Contains("校矩旋钮"))
                    {
                        mr.sharedMaterials = new[] { baseMat };
                        knobTf = mf.transform;
                    }
                }

                if (!baseTf || !gouTf || !guTf || !knobTf)
                    throw new InvalidOperationException("校矩双榫机关台.fbx 缺少 4 个预期分件节点。");

                // Wrap movable parts in clean zero-rotation pivots if FBX imported Blender -90 X Euler on meshes!
                // Ensure the visual orientation places the bottom-right corner knob at (+X, 0.88, -Z) in root local space.
                var orientWrapper = new GameObject("_orient").transform;
                orientWrapper.SetParent(root.transform, false);
                baseTf.SetParent(orientWrapper, true);
                gouTf.SetParent(orientWrapper, true);
                guTf.SetParent(orientWrapper, true);
                knobTf.SetParent(orientWrapper, true);
                UnityEngine.Object.DestroyImmediate(fbxInst);

                // Check knob world position; if knob is at (-X, +Z) rotate orientWrapper 180 deg around Y so knob is at (+X, -Z)!
                if (knobTf.position.x < 0f && knobTf.position.z > 0f)
                    orientWrapper.rotation = Quaternion.Euler(0f, 180f, 0f);

                // Create clean identity-rotation articulated pivot holders under root for the 3 movable parts
                // so GouguTenonPuzzleInteractable translates strictly along local X/Z and rotates strictly around local Y!
                baseTf.SetParent(root.transform, true);
                baseTf.name = "校矩双榫台_基座铜盘";

                Transform WrapMovable(Transform meshTf, string holderName, Vector3 colSize, Vector3 colCenter, string handleName, Vector3 handlePos)
                {
                    var holder = new GameObject(holderName).transform;
                    holder.SetParent(root.transform, false);
                    holder.localPosition = root.transform.InverseTransformPoint(meshTf.position);
                    holder.localRotation = Quaternion.identity;
                    holder.localScale = Vector3.one;

                    meshTf.name = holderName + "_网格";
                    meshTf.SetParent(holder, true);

                    var box = holder.gameObject.AddComponent<BoxCollider>();
                    box.size = colSize;
                    box.center = colCenter;

                    var handle = new GameObject(handleName).transform;
                    handle.SetParent(holder, false);
                    handle.localPosition = handlePos;
                    return holder;
                }

                var gouHolder = WrapMovable(gouTf, "校矩双榫台_勾滑榫", new Vector3(0.16f, 0.14f, 0.18f), new Vector3(0f, 0.04f, 0f), "GouHandle", new Vector3(0f, 0.045f, 0f));
                var guHolder  = WrapMovable(guTf,  "校矩双榫台_股滑榫", new Vector3(0.18f, 0.14f, 0.16f), new Vector3(0f, 0.04f, 0f), "GuHandle",  new Vector3(0f, 0.045f, 0f));
                var knobHolder = WrapMovable(knobTf, "校矩双榫台_校矩旋钮", new Vector3(0.18f, 0.14f, 0.18f), new Vector3(0f, 0.04f, 0f), "KnobHandle", new Vector3(0f, 0.04f, 0f));
                UnityEngine.Object.DestroyImmediate(orientWrapper.gameObject);

                // Static collider on pedestal + bronze plate body (below tabletop interactive colliders so no ray occlusion!)
                var baseCol = baseTf.gameObject.AddComponent<BoxCollider>();
                baseCol.center = new Vector3(0f, 0.435f, 0f);
                baseCol.size = new Vector3(1.00f, 0.87f, 1.00f);
                // Account for any non-identity rotation on baseTf by adding static collider on a clean child at root if needed
                if (Quaternion.Angle(baseTf.localRotation, Quaternion.identity) > 1f)
                {
                    UnityEngine.Object.DestroyImmediate(baseCol);
                    var colGo = new GameObject("基座碰撞体");
                    colGo.transform.SetParent(root.transform, false);
                    var c = colGo.AddComponent<BoxCollider>();
                    c.center = new Vector3(0f, 0.435f, 0f);
                    c.size = new Vector3(1.00f, 0.87f, 1.00f);
                }

                // Wire GouguTenonPuzzleInteractable directly on prefab root with exact tick-aligned travel spans!
                var puzzle = root.AddComponent<GouguTenonPuzzleInteractable>();
                puzzle.gouTenon = gouHolder;
                puzzle.guTenon = guHolder;
                puzzle.centerKnob = knobHolder;
                puzzle.gouHandle = gouHolder.Find("GouHandle");
                puzzle.guHandle = guHolder.Find("GuHandle");
                puzzle.knobHandle = knobHolder.Find("KnobHandle");
                puzzle.maxTick = 5;
                // Compute exact tick 0 -> tick 5 spans matching our healed 03_俯视图_Top.png dot pips:
                // Tick 0 = gouHolder.localPosition.x (~+0.2865), Tick 5 = -0.3019 (travel -0.5884m leftward!)
                // Tick 0 = guHolder.localPosition.z (~-0.2772), Tick 5 = +0.4053 (travel +0.6825m backward/upward!)
                float xSign = Mathf.Sign(knobHolder.localPosition.x == 0f ? 1f : knobHolder.localPosition.x);
                float zSign = Mathf.Sign(knobHolder.localPosition.z == 0f ? -1f : knobHolder.localPosition.z);
                puzzle.gouRestLocalX = gouHolder.localPosition.x;
                puzzle.gouTargetLocalX = gouHolder.localPosition.x - xSign * 0.5884f;
                puzzle.guRestLocalZ = guHolder.localPosition.z;
                puzzle.guTargetLocalZ = guHolder.localPosition.z - zSign * 0.6825f;

                var ruler = root.AddComponent<GouguScaleRulerView>();
                ruler.puzzle = puzzle;
                puzzle.scaleRulerView = ruler;
                ruler.EnsureBuilt();
                ruler.SyncFromPuzzle(puzzle);

                var saved = PrefabUtility.SaveAsPrefabAsset(root, GouguPrefabPath, out bool ok);
                if (!ok || !saved)
                    throw new InvalidOperationException("保存校矩双榫机关台预制体失败：" + GouguPrefabPath);

                int triCount = VerifyPrefabMeshesAndMaterials(saved, maxTris: 4500, expectedRenderers: 4);
                Bounds totalBounds = ComputeCombinedBounds(root);
                report.Add($"GOUGU_PREFAB={GouguPrefabPath}");
                report.Add($"GOUGU_TRIANGLES={triCount}");
                report.Add($"GOUGU_BOUNDS_SIZE={totalBounds.size.x:F3}x{totalBounds.size.y:F3}x{totalBounds.size.z:F3}");
                report.Add($"GOUGU_BOUNDS_MIN={totalBounds.min}");
                report.Add($"GOUGU_BOUNDS_MAX={totalBounds.max}");
                report.Add($"GOUGU_GOU_POS={gouHolder.localPosition} SPAN=[{puzzle.gouRestLocalX:F4}..{puzzle.gouTargetLocalX:F4}]");
                report.Add($"GOUGU_GU_POS={guHolder.localPosition} SPAN=[{puzzle.guRestLocalZ:F4}..{puzzle.guTargetLocalZ:F4}]");
                report.Add($"GOUGU_KNOB_POS={knobHolder.localPosition}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static void BuildGlyphStoneTablePrefab(System.Collections.Generic.List<string> report)
        {
            EnsureFolderHierarchy(GlyphPrefabDir);

            string colP = GlyphTexDir + "/墨规画符石案_颜色.png";
            string nrmP = GlyphTexDir + "/墨规画符石案_法线.png";
            string msP  = GlyphTexDir + "/墨规画符石案_金属光滑.png";

            ConfigureTextureImporter(colP, isNormal: false, isSrgb: true, maxSize: 1024);
            ConfigureTextureImporter(nrmP, isNormal: true, isSrgb: false, maxSize: 1024);
            ConfigureTextureImporter(msP,  isNormal: false, isSrgb: false, maxSize: 1024);
            ConfigureFbxImporter(GlyphFbxPath);

            var mat = EnsurePbrMaterial(
                GlyphMatPath, "墨规画符石案_烘焙",
                RequireAsset<Texture2D>(colP),
                RequireAsset<Texture2D>(nrmP),
                RequireAsset<Texture2D>(msP));

            var fbxAsset = RequireAsset<GameObject>(GlyphFbxPath);
            var root = new GameObject("墨规画符石案");
            try
            {
                var fbxInst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
                PrefabUtility.UnpackPrefabInstance(fbxInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                var mfs = fbxInst.GetComponentsInChildren<MeshFilter>(true);
                if (mfs.Length == 0)
                    throw new InvalidOperationException("墨规画符石案.fbx 缺少网格节点。");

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
                    fbxInst.name = "墨规画符石案_网格";
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(fbxInst);
                }

                Bounds bounds = ComputeCombinedBounds(root);
                // Ensure pivot is strictly bottom-center (Y = 0)
                Vector3 shift = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
                if (shift.sqrMagnitude > 1e-6f)
                {
                    for (int i = 0; i < root.transform.childCount; i++)
                        root.transform.GetChild(i).localPosition += shift;
                    bounds = ComputeCombinedBounds(root);
                }

                var col = root.AddComponent<BoxCollider>();
                col.center = bounds.center;
                col.size = bounds.size;

                var saved = PrefabUtility.SaveAsPrefabAsset(root, GlyphPrefabPath, out bool ok);
                if (!ok || !saved)
                    throw new InvalidOperationException("保存墨规画符石案预制体失败：" + GlyphPrefabPath);

                int triCount = VerifyPrefabMeshesAndMaterials(saved, maxTris: 4600, expectedRenderers: 1);
                report.Add($"GLYPH_PREFAB={GlyphPrefabPath}");
                report.Add($"GLYPH_TRIANGLES={triCount}");
                report.Add($"GLYPH_BOUNDS_SIZE={bounds.size.x:F3}x{bounds.size.y:F3}x{bounds.size.z:F3}");
                report.Add($"GLYPH_BOUNDS_MIN={bounds.min}");
                report.Add($"GLYPH_BOUNDS_MAX={bounds.max}");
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
