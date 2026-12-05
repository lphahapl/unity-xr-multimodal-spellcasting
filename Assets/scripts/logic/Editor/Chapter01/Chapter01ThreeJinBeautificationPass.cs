#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace NarutoVR.Editor
{
    /// <summary>
    /// 第一章三进白盒 · 淘宝精选减面资产接入、先秦重绘 PBR 贴图升级、无 UV 白盒网格 Box-UV 重烘焙与粗糙占位替换。
    /// 严格遵循《考工律度》世界观（先秦秦汉冷青灰岩+烟熏榆木+哑光老铜+灰陶+北山松）、
    /// 「界内稳 / 界外乱」物理铁律、东侧 X=+15.8 水系通道与观景视廊红线，以及 PICO 72Hz 移动 VR 预算。
    /// </summary>
    public static class Chapter01ThreeJinBeautificationPass
    {
        const string ExteriorTaobaoRoot = "Assets/Art/Models/Exterior/Taobao/";
        const string BuildingsTaobaoRoot = "Assets/Art/Models/Buildings/TaobaoArch/";
        const string PropsTaobaoRoot = "Assets/Art/Models/Props/TaobaoProps/";
        const string TexArchDir = BuildingsTaobaoRoot + "Textures/";
        const string TexTreesDir = ExteriorTaobaoRoot + "Textures/Trees/";
        const string TexPropsDir = PropsTaobaoRoot + "Textures/";
        const string TexRuinsDir = ExteriorTaobaoRoot + "Textures/Ruins/";
        const string TexWtDir = ExteriorTaobaoRoot + "Textures/WindTemple/";
        const string MatDir = ExteriorTaobaoRoot + "Materials/";
        const string MeshesDir = ExteriorTaobaoRoot + "Meshes/";
        const string ModelsPropsDir = PropsTaobaoRoot + "Models/Props/";
        const string ModelsRuinsDir = ExteriorTaobaoRoot + "Models/Ruins/";
        const string ModelsFurnDir = PropsTaobaoRoot + "Models/Furniture/";
        const string ModelsTreesDir = ExteriorTaobaoRoot + "Models/Trees/";
        const string ModelsArchDir = BuildingsTaobaoRoot + "Models/";
        const string ModelsRocksDir = ExteriorTaobaoRoot + "Models/Rocks/";

        static string PrefabAssetPath(string prefabSubPath)
        {
            if (prefabSubPath.StartsWith("树木植被/", StringComparison.Ordinal))
                return "Assets/Art/Prefabs/Exterior/Trees/" + prefabSubPath.Substring("树木植被/".Length) + ".prefab";
            if (prefabSubPath.StartsWith("山岩碎石/", StringComparison.Ordinal))
                return "Assets/Art/Prefabs/Exterior/Rocks/" + prefabSubPath.Substring("山岩碎石/".Length) + ".prefab";
            if (prefabSubPath.StartsWith("界外残垣/", StringComparison.Ordinal))
                return "Assets/Art/Prefabs/Exterior/Ruins/" + prefabSubPath.Substring("界外残垣/".Length) + ".prefab";
            if (prefabSubPath.StartsWith("建筑构件/", StringComparison.Ordinal))
                return "Assets/Art/Prefabs/Buildings/ArchParts/" + prefabSubPath.Substring("建筑构件/".Length) + ".prefab";
            if (prefabSubPath.StartsWith("工坊道具/", StringComparison.Ordinal))
                return "Assets/Art/Prefabs/Props/WorkshopProps/" + prefabSubPath.Substring("工坊道具/".Length) + ".prefab";
            if (prefabSubPath.StartsWith("家具案几/", StringComparison.Ordinal))
                return "Assets/Art/Prefabs/Props/Furniture/" + prefabSubPath.Substring("家具案几/".Length) + ".prefab";
            throw new ArgumentException("Unknown beautify prefab category: " + prefabSubPath, nameof(prefabSubPath));
        }

        const string ExistingMatDir = "Assets/Materials/Chapter01/";

        public static void UpgradeChapter01Materials(Dictionary<string, Material> mats)
        {
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(MeshesDir);
            ConfigureBeautifyTextureImporters();

            // 1. 为既有白盒核心无贴图/缺法线材质补齐先秦 PBR 贴图（1K）
            ApplyPbrTextures(
                LoadMat(ExistingMatDir + "青灰石.mat"),
                TexArchDir + "T_PreQin_SlateAshlar_D.png",
                TexArchDir + "T_PreQin_SlateAshlar_N.png",
                new Color(0.84f, 0.87f, 0.89f, 1f), metallic: 0.0f, smoothness: 0.24f, bumpScale: 0.85f);

            ApplyPbrTextures(
                LoadMat(ExistingMatDir + "石渠暗壁.mat"),
                TexArchDir + "T_PreQin_CliffDarkStone_D.png",
                TexArchDir + "T_PreQin_CliffDarkStone_N.png",
                new Color(0.76f, 0.80f, 0.83f, 1f), metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.90f);

            ApplyPbrTextures(
                LoadMat(ExistingMatDir + "烟熏榆木.mat"),
                TexArchDir + "T_PreQin_SmokedElm_D.png",
                TexArchDir + "T_PreQin_SmokedElm_N.png",
                new Color(0.88f, 0.84f, 0.80f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.80f);

            ApplyPbrTextures(
                LoadMat(ExistingMatDir + "旧铜.mat"),
                TexArchDir + "T_PreQin_AgedBronze_D.png",
                TexArchDir + "T_PreQin_AgedBronze_N.png",
                new Color(0.95f, 0.92f, 0.88f, 1f), metallic: 0.62f, smoothness: 0.40f, bumpScale: 0.65f);

            ApplyPbrTextures(
                LoadMat(ExistingMatDir + "石灰墙.mat"),
                TexArchDir + "T_PreQin_RammedLimeWall_D.png",
                TexArchDir + "T_PreQin_RammedLimeWall_N.png",
                new Color(0.92f, 0.90f, 0.86f, 1f), metallic: 0.0f, smoothness: 0.14f, bumpScale: 0.55f);

            ApplyNormalOnly(LoadMat(ExistingMatDir + "CourtyardStone.mat"), TexArchDir + "T_CourtyardStone_N.png", 0.75f);
            ApplyNormalOnly(LoadMat(ExistingMatDir + "WorkshopPaving.mat"), TexArchDir + "T_WorkshopPaving_N.png", 0.75f);
            ApplyNormalOnly(LoadMat(ExistingMatDir + "WorkshopStoneWall.mat"), TexArchDir + "T_WorkshopStoneWall_N.png", 0.75f);

            // 1b. 统一地面石材与草甸基色及贴图平铺倍率（消除暖褐/冷灰拼块冲突与 2x18 拉伸）
            HarmonizeGroundMaterial(LoadMat(ExistingMatDir + "CourtyardStone.mat"), new Color(0.80f, 0.83f, 0.85f, 1f), smoothness: 0.20f);
            HarmonizeGroundMaterial(LoadMat(ExistingMatDir + "WorkshopPaving.mat"), new Color(0.74f, 0.77f, 0.80f, 1f), smoothness: 0.20f);
            HarmonizeGroundMaterial(LoadMat("Assets/Art/Models/Exterior/CourtLayout/草甸表土.mat"), new Color(0.62f, 0.69f, 0.54f, 1f), smoothness: 0.12f, resetTextureScale: true);
            HarmonizeGroundMaterial(LoadMat("Assets/Art/Models/Exterior/MountainPolish/FoundationStone.mat"), new Color(0.58f, 0.62f, 0.65f, 1f), smoothness: 0.18f, resetTextureScale: true);

            AssetDatabase.SaveAssets();
        }

        public static void Apply(Scene scene, Dictionary<string, Material> mats, StringBuilder sb)
        {
            if (!scene.IsValid()) return;
            Directory.CreateDirectory(MeshesDir);

            var sharedMats = BuildBeautifyMaterials(mats);
            var prefabs = BuildAllChinesePrefabs(sharedMats, mats);
            int addedTrisLod0 = 0;

            // 1. 全面替换粗糙占位模型（全部通过中文命名 Unity 预制体实例化，保留原有可行走碰撞体）：
            //    - GB05 崖端关门 -> 崖端关门楼.prefab（含东西实石翼墙 青灰石挡土墙.prefab）
            //    - BuildStoneParapet 立方体护栏 -> 雕花石栏杆.prefab
            //    - Empty8 二章断衡方块 -> 远景断衡石柱.prefab
            //    - StrataRock 枕头状岩石 -> 风化崖岩甲/乙.prefab + 山崖碎石堆.prefab
            //    - 厢房木柱柱脚 -> 雕石柱础.prefab；水石堡/挡土墙 -> 青灰石挡土墙.prefab
            int replacedCount = ReplaceWhiteboxPlaceholders(scene, prefabs, sharedMats, ref addedTrisLod0);

            // 2. 修复全部无 UV 的 GB* 白盒模块（GB01/GB02b/GB03/GB04/GB06/GB07/GB07b/GB11/GB14/GB16/GB17/GB18 等）
            //    及所有拉伸的 Primitive Cube 铺装/通道/实墙（如 11 号视角前方的东西大跨平道），烘焙世界尺度 Box-UV + 切线
            int fixedUvMeshes = FixAllGreyboxAndPrimitiveBoxUVs(scene);

            // 3. 升级庭院山松为真实多档 LOD 中文树种预制体（北山松甲/乙/丙、崖壁冷杉甲）+ 补充周界崖松
            int upgradedTrees = UpgradeAndPopulateTrees(scene, prefabs, ref addedTrisLod0);

            // 4. 在安全且不挡视线的位置点缀先秦调色工坊道具、鼎炉、水井、灰陶与条案
            var beautifyRoot = new GameObject("11 · 考工场景精修点景（淘宝精选+先秦重绘贴图）").transform;
            int addedProps = PlaceWorldviewProps(scene, beautifyRoot, prefabs, ref addedTrisLod0);

            // 5. 界外失稳区、来山断道、崖壁关口补齐青灰巨石残垣与风化岩柱
            int addedRuins = PlaceGroundedAndOobRuins(scene, beautifyRoot, prefabs, ref addedTrisLod0);

            // 5b. 协调连廊 (GalleryStraight/GalleryCorner) 瓦面明度至与 CourtLowWing 深灰瓦协调（克隆材质不改动原资产）
            HarmonizeGalleryRoofMaterials(scene);

            // 6. 为后续新增或重烘焙的所有网格再次保证无缺失材质 + PICO 预算汇总
            int totalRenderers = 0;
            long totalSceneTrisLod0 = 0;
            var uniqueMats = new HashSet<Material>();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root) continue;
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf || !mf.sharedMesh) continue;
                    string n = mf.gameObject.name;
                    if (n.EndsWith("_LOD1", StringComparison.Ordinal) || n.EndsWith("_LOD2", StringComparison.Ordinal))
                        continue;
                    var mr = mf.GetComponent<Renderer>();
                    if (!mr || !mr.enabled) continue;
                    totalSceneTrisLod0 += mf.sharedMesh.triangles.Length / 3;
                }
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r || !r.enabled) continue;
                    totalRenderers++;
                    foreach (var m in r.sharedMaterials)
                        if (m) uniqueMats.Add(m);
                }
            }

            AssetDatabase.SaveAssets();
            sb.AppendLine($"Beautify Pass2: replacedPlaceholders={replacedCount}, boxUvFixedMeshes={fixedUvMeshes}, upgradedTrees={upgradedTrees}, addedProps={addedProps}, addedRuins={addedRuins}, addedLod0Tris={addedTrisLod0}");
            sb.AppendLine($"PICO Scene Budget Snapshot: activeRenderers={totalRenderers}, uniqueMaterials={uniqueMats.Count}, approxLod0Tris={totalSceneTrisLod0}, maxBeautifyTex=1024");
        }

        static Dictionary<string, Material> BuildBeautifyMaterials(Dictionary<string, Material> palette)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader urpSimple = Shader.Find("Universal Render Pipeline/Simple Lit") ?? urpLit;

            var dict = new Dictionary<string, Material>
            {
                // 风之寺建筑/山岩先秦调色材质
                ["wt_balustrade"] = EnsureUrpLitMat(MatDir + "Mat_WT_Balustrade.mat", urpLit,
                    TexWtDir + "T_WT_Balustrade_D.png", TexWtDir + "T_WT_Balustrade_N.png",
                    new Color(0.88f, 0.91f, 0.93f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.90f),
                ["wt_wall"] = EnsureUrpLitMat(MatDir + "Mat_WT_WallMasonry.mat", urpLit,
                    TexWtDir + "T_WT_WallMasonry_D.png", TexWtDir + "T_WT_WallMasonry_N.png",
                    new Color(0.88f, 0.90f, 0.92f, 1f), metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.95f),
                ["wt_stairs"] = EnsureUrpLitMat(MatDir + "Mat_WT_StairStone.mat", urpLit,
                    TexWtDir + "T_WT_StairStone_D.png", TexWtDir + "T_WT_StairStone_N.png",
                    new Color(0.88f, 0.91f, 0.93f, 1f), metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.90f),
                ["wt_pillar"] = EnsureUrpLitMat(MatDir + "Mat_WT_PillarStone.mat", urpLit,
                    TexWtDir + "T_WT_PillarStone_D.png", TexWtDir + "T_WT_PillarStone_N.png",
                    new Color(0.88f, 0.91f, 0.93f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.90f),
                ["wt_rock"] = EnsureUrpLitMat(MatDir + "Mat_WT_CliffRock.mat", urpLit,
                    TexWtDir + "T_WT_CliffRock_D.png", TexWtDir + "T_WT_CliffRock_N.png",
                    new Color(0.84f, 0.89f, 0.92f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 1.0f),
                ["wt_debris"] = EnsureUrpLitMat(MatDir + "Mat_WT_Debris.mat", urpLit,
                    TexWtDir + "T_WT_Debris_D.png", TexWtDir + "T_WT_Debris_N.png",
                    new Color(0.86f, 0.90f, 0.92f, 1f), metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.90f),

                // 工坊与遗迹道具材质
                ["props01"] = EnsureUrpLitMat(MatDir + "Mat_PreQin_Props01.mat", urpLit,
                    TexPropsDir + "T_PreQin_Props01_D.png", TexPropsDir + "T_PreQin_Props01_N.png",
                    Color.white, metallic: 0.05f, smoothness: 0.22f, bumpScale: 0.85f),
                ["props06"] = EnsureUrpLitMat(MatDir + "Mat_PreQin_Props06.mat", urpLit,
                    TexPropsDir + "T_PreQin_Props06_D.png", TexPropsDir + "T_PreQin_Props06_N.png",
                    Color.white, metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.85f),
                ["props08"] = EnsureUrpLitMat(MatDir + "Mat_PreQin_Props08.mat", urpLit,
                    TexPropsDir + "T_PreQin_Props08_D.png", TexPropsDir + "T_PreQin_Props08_N.png",
                    Color.white, metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.85f),
                ["well"] = EnsureUrpLitMat(MatDir + "Mat_PreQin_Well.mat", urpLit,
                    TexPropsDir + "T_PreQin_Well_D.png", TexPropsDir + "T_PreQin_Well_N.png",
                    Color.white, metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.85f),
                ["pottery"] = EnsureUrpLitMat(MatDir + "Mat_PreQin_GreyPottery.mat", urpLit,
                    TexPropsDir + "T_PreQin_GreyPottery_D.png", TexPropsDir + "T_PreQin_GreyPottery_N.png",
                    new Color(0.90f, 0.91f, 0.90f, 1f), metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.85f),
                ["ruins"] = EnsureUrpLitMat(MatDir + "Mat_PreQin_RuinStone.mat", urpLit,
                    TexRuinsDir + "T_PreQin_RuinStone_D.png", TexRuinsDir + "T_PreQin_RuinStone_N.png",
                    new Color(0.92f, 0.94f, 0.95f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.95f),
                ["bronze"] = palette["bronze"],
                ["timber"] = palette["timber"],
                ["stone"] = palette["stone"],
                ["slate"] = palette["slate"],
                ["wall"] = palette["wall"],
                ["lime"] = palette["lime"],
                ["hemp"] = EnsureUrpLitMat(MatDir + "Mat_PreQin_HempCloth.mat", urpLit,
                    TexPropsDir + "T_PreQin_HempCloth_D.png", TexPropsDir + "T_PreQin_HempCloth_N.png",
                    new Color(0.95f, 0.94f, 0.90f, 1f), metallic: 0.0f, smoothness: 0.06f, bumpScale: 0.45f),
                ["workshop_baked"] = EnsureWorkshopBakedRoofMat(),

                // 北山松与冷杉（Simple Lit + Alpha Clip）
                ["pine_bark"] = EnsureUrpLitMat(MatDir + "Mat_MountainPine_Bark.mat", urpSimple,
                    TexTreesDir + "T_MountainPine_Bark_D.png", TexTreesDir + "T_MountainPine_Bark_N.png",
                    Color.white, metallic: 0.0f, smoothness: 0.10f, bumpScale: 0.80f),
                ["pine_leaves"] = EnsureUrpCutoutFoliageMat(MatDir + "Mat_MountainPine_Leaves.mat", urpSimple,
                    TexTreesDir + "T_MountainPine_Leaves_D.png", TexTreesDir + "T_MountainPine_Leaves_N.png",
                    new Color(0.92f, 0.96f, 0.92f, 1f), cutoff: 0.38f),
                ["fir_bark"] = EnsureUrpLitMat(MatDir + "Mat_CliffFir_Bark.mat", urpSimple,
                    TexTreesDir + "T_CliffFir_Bark_D.png", TexTreesDir + "T_CliffFir_Bark_N.png",
                    Color.white, metallic: 0.0f, smoothness: 0.10f, bumpScale: 0.80f),
                ["fir_leaves"] = EnsureUrpCutoutFoliageMat(MatDir + "Mat_CliffFir_Leaves.mat", urpSimple,
                    TexTreesDir + "T_CliffFir_Leaves_D.png", TexTreesDir + "T_CliffFir_Leaves_N.png",
                    new Color(0.90f, 0.94f, 0.90f, 1f), cutoff: 0.38f),
            };

            AssetDatabase.SaveAssets();
            return dict;
        }

        static Dictionary<string, GameObject> BuildAllChinesePrefabs(
            Dictionary<string, Material> sharedMats,
            Dictionary<string, Material> palette)
        {
            var prefabs = new Dictionary<string, GameObject>(36);

            var namedSlotLookup = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase)
            {
                { "PreQin_SmokedElm", palette["timber"] },
                { "PreQin_RammedLime", palette["lime"] },
                { "PreQin_Stone", palette["stone"] },
                { "WT_WallMasonry", sharedMats["wt_wall"] },
                { "Workshop_Baked", sharedMats["workshop_baked"] },
                { "PreQin_Hemp", sharedMats["hemp"] },
                { "PreQin_Bronze", palette["bronze"] },
            };

            void Register(string key, string fbxDir, string prefabSubPath, Material[] mats, bool standUprightWall = false)
            {
                var p = BuildSingleChinesePrefab(fbxDir + key + ".fbx", prefabSubPath, mats, standUprightWall, namedSlotLookup);
                if (p) prefabs[key] = p;
            }

            void RegisterTree(string key, string prefabSubPath, Material barkMat, Material leafMat)
            {
                var p = BuildTreeChinesePrefab(ModelsTreesDir + key + ".fbx", prefabSubPath, barkMat, leafMat);
                if (p) prefabs[key] = p;
            }

            // 1. 建筑构件 (12) — 按材质名映射优先于槽位索引，彻底免疫 Unity FBX 子网格排序差异
            Register("WT_CliffGatehouse", ModelsArchDir, "建筑构件/崖端关门楼", new[] { sharedMats["wt_wall"], palette["timber"] });
            Register("PreQin_LibraryHall", ModelsArchDir, "建筑构件/先秦图籍室厢房", new[] { palette["stone"], palette["lime"], palette["timber"] });
            Register("PreQin_WorkshopHall", ModelsArchDir, "建筑构件/先秦考工厢房", new[] { palette["stone"], palette["lime"], palette["timber"] });
            Register("PreQin_NorthInstrumentHall", ModelsArchDir, "建筑构件/先秦校器北坊", new[] { palette["stone"], palette["lime"], palette["timber"] });
            Register("PreQin_RibbedRoof_NorthWorkshop", ModelsArchDir, "建筑构件/先秦深瓦垄北坊屋顶", new[] { sharedMats["workshop_baked"] });
            Register("PreQin_RibbedRoof_CliffGate", ModelsArchDir, "建筑构件/先秦深瓦垄关楼屋顶", new[] { sharedMats["workshop_baked"] });
            Register("WT_AqueductPier", ModelsArchDir, "建筑构件/先秦飞渠石墩", new[] { sharedMats["wt_wall"] });
            Register("WT_StoneBalustrade", ModelsArchDir, "建筑构件/雕花石栏杆", new[] { sharedMats["wt_balustrade"] });
            Register("WT_RetainingWall", ModelsArchDir, "建筑构件/青灰石挡土墙", new[] { sharedMats["wt_wall"] }, standUprightWall: true);
            Register("WT_StonePillarBase", ModelsArchDir, "建筑构件/雕石柱础", new[] { sharedMats["wt_pillar"] });
            Register("WT_StoneStairs", ModelsArchDir, "建筑构件/风化花岗岩台阶", new[] { sharedMats["wt_stairs"] });
            Register("Hero_Ch02_DistantBalanceBeam", ModelsArchDir, "建筑构件/远景断衡石柱", new[] { palette["stone"], palette["bronze"] });

            // 2. 山岩碎石 (4)
            Register("WT_CliffRockA", ModelsRocksDir, "山岩碎石/风化崖岩甲", new[] { sharedMats["wt_rock"] });
            Register("WT_CliffRockB", ModelsRocksDir, "山岩碎石/风化崖岩乙", new[] { sharedMats["wt_rock"] });
            Register("WT_StoneDebris", ModelsRocksDir, "山岩碎石/山崖碎石堆", new[] { sharedMats["wt_debris"] });
            Register("WT_CliffFaceMassif", ModelsRocksDir, "山岩碎石/风化绝壁岩", new[] { sharedMats["wt_rock"] });

            // 3. 家具案几 (2)
            Register("Furn_ScrollLongTable", ModelsFurnDir, "家具案几/卷轴长条案", new[] { sharedMats["timber"] });
            Register("Furn_SquareSideStand", ModelsFurnDir, "家具案几/方形边几", new[] { sharedMats["timber"] });

            // 4. 工坊道具 (18)
            Register("Prop_PreQinHempCurtain", ModelsPropsDir, "工坊道具/先秦素麻悬帷", new[] { sharedMats["hemp"], sharedMats["bronze"] });
            Register("Prop_PreQinCarvedScreen", ModelsPropsDir, "工坊道具/先秦雕框折屏风", new[] { sharedMats["timber"], sharedMats["lime"], sharedMats["bronze"] });
            Register("Prop_PreQinBronzeBeanLamp", ModelsPropsDir, "工坊道具/先秦青铜豆灯", new[] { sharedMats["bronze"] });
            Register("Prop_BronzeCauldron", ModelsPropsDir, "工坊道具/青铜大釜", new[] { sharedMats["bronze"] });
            Register("Prop_BronzeTripod", ModelsPropsDir, "工坊道具/青铜三足鼎", new[] { sharedMats["bronze"] });
            Register("Prop_GreyPotteryCrock", ModelsPropsDir, "工坊道具/灰陶直口缸", new[] { sharedMats["pottery"] });
            Register("Prop_GreyPotteryJar", ModelsPropsDir, "工坊道具/灰陶储水罐", new[] { sharedMats["pottery"] });
            Register("Prop_GreyPotteryUrn", ModelsPropsDir, "工坊道具/灰陶大瓮", new[] { sharedMats["pottery"] });
            Register("Prop_HempSackFlat", ModelsPropsDir, "工坊道具/平放粗麻袋", new[] { sharedMats["props01"] });
            Register("Prop_HempSackStand", ModelsPropsDir, "工坊道具/立放粗麻袋", new[] { sharedMats["props01"] });
            Register("Prop_PlankFence", ModelsPropsDir, "工坊道具/封路粗木栅", new[] { sharedMats["props06"] });
            Register("Prop_StaveBarrel", ModelsPropsDir, "工坊道具/箍木蓄水桶", new[] { sharedMats["props01"] });
            Register("Prop_StoneWell", ModelsPropsDir, "工坊道具/青石蓄水井", new[] { sharedMats["well"] });
            Register("Prop_TimberBeamStack", ModelsPropsDir, "工坊道具/方木梁材堆", new[] { sharedMats["props08"] });
            Register("Prop_TimberBench", ModelsPropsDir, "工坊道具/工匠长木凳", new[] { sharedMats["props01"] });
            Register("Prop_TimberCrate", ModelsPropsDir, "工坊道具/木板货箱", new[] { sharedMats["props01"] });
            Register("Prop_TimberLogStack", ModelsPropsDir, "工坊道具/圆木堆垛", new[] { sharedMats["props08"] });
            Register("Prop_WaterBucket", ModelsPropsDir, "工坊道具/汲水木桶", new[] { sharedMats["props01"] });

            // 5. 界外残垣 (5)
            Register("Ruin_CliffOutcrop", ModelsRuinsDir, "界外残垣/护崖天然岩柱", new[] { sharedMats["ruins"] });
            Register("Ruin_RetainingSlab", ModelsRuinsDir, "界外残垣/倾塌石墙段", new[] { sharedMats["ruins"] });
            Register("Ruin_SteppedMasonry", ModelsRuinsDir, "界外残垣/崩塌台基石块", new[] { sharedMats["ruins"] });
            Register("Ruin_SteppedObelisk", ModelsRuinsDir, "界外残垣/倾斜断柱碑", new[] { sharedMats["ruins"] });
            Register("Ruin_StonePier", ModelsRuinsDir, "界外残垣/脱榫石构方墩", new[] { sharedMats["ruins"] });

            // 6. 树木植被 (4)
            RegisterTree("Pine_MountainA", "树木植被/北山松甲", sharedMats["pine_bark"], sharedMats["pine_leaves"]);
            RegisterTree("Pine_MountainB", "树木植被/北山松乙", sharedMats["pine_bark"], sharedMats["pine_leaves"]);
            RegisterTree("Pine_MountainC", "树木植被/北山松丙", sharedMats["pine_bark"], sharedMats["pine_leaves"]);
            RegisterTree("Fir_CliffA", "树木植被/崖壁冷杉甲", sharedMats["fir_bark"], sharedMats["fir_leaves"]);

            AssetDatabase.SaveAssets();
            return prefabs;
        }

        static GameObject BuildSingleChinesePrefab(string fbxPath, string prefabSubPath, Material[] matSlots,
            bool standUprightWall, Dictionary<string, Material> namedLookup = null)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (!fbx)
            {
                Debug.LogWarning("[ThreeJinBeautify] Missing FBX for Chinese prefab: " + fbxPath);
                return null;
            }

            string prefabAssetPath = PrefabAssetPath(prefabSubPath);
            Directory.CreateDirectory(Path.GetDirectoryName(prefabAssetPath));

            var root = new GameObject(Path.GetFileName(prefabSubPath));
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;

            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                var src = r.sharedMaterials;
                int len = Mathf.Max(1, src != null ? src.Length : 1);
                var dst = new Material[len];
                for (int i = 0; i < len; i++)
                {
                    Material chosen = null;
                    if (namedLookup != null && src != null && i < src.Length && src[i] != null)
                    {
                        string sName = src[i].name;
                        foreach (var kv in namedLookup)
                        {
                            if (kv.Value != null && sName.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                chosen = kv.Value;
                                break;
                            }
                        }
                    }
                    dst[i] = chosen ?? matSlots[Mathf.Min(i, matSlots.Length - 1)];
                }
                r.sharedMaterials = dst;
            }

            if (standUprightWall && TryMeasureBounds(root, out Bounds b) && b.size.y < b.size.z * 0.5f)
            {
                inst.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                if (TryMeasureBounds(root, out Bounds b2))
                    inst.transform.localPosition += new Vector3(0f, -b2.min.y, 0f);
            }

            var saved = PrefabUtility.SaveAsPrefabAsset(root, prefabAssetPath);
            UnityEngine.Object.DestroyImmediate(root);
            return saved ?? AssetDatabase.LoadAssetAtPath<GameObject>(prefabAssetPath);
        }

        static GameObject BuildTreeChinesePrefab(string fbxPath, string prefabSubPath, Material barkMat, Material leafMat)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (!fbx)
            {
                Debug.LogWarning("[ThreeJinBeautify] Missing Tree FBX for Chinese prefab: " + fbxPath);
                return null;
            }

            string prefabAssetPath = PrefabAssetPath(prefabSubPath);
            Directory.CreateDirectory(Path.GetDirectoryName(prefabAssetPath));

            var root = new GameObject(Path.GetFileName(prefabSubPath));
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;

            var lod0Rends = new List<Renderer>();
            var lod1Rends = new List<Renderer>();
            var lod2Rends = new List<Renderer>();

            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                var src = r.sharedMaterials;
                var dst = new Material[Mathf.Max(1, src != null ? src.Length : 1)];
                for (int i = 0; i < dst.Length; i++)
                {
                    string slot = (src != null && i < src.Length && src[i]) ? src[i].name.ToLowerInvariant() : string.Empty;
                    dst[i] = (slot.Contains("leaf") || slot.Contains("leaves")) ? leafMat : barkMat;
                }
                r.sharedMaterials = dst;
                r.receiveShadows = true;

                string objName = r.gameObject.name;
                if (objName.EndsWith("_LOD2", StringComparison.Ordinal))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    lod2Rends.Add(r);
                }
                else if (objName.EndsWith("_LOD1", StringComparison.Ordinal))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    lod1Rends.Add(r);
                }
                else
                {
                    r.shadowCastingMode = ShadowCastingMode.On;
                    lod0Rends.Add(r);
                }
            }

            var lodGrp = root.AddComponent<LODGroup>();
            lodGrp.fadeMode = LODFadeMode.None;
            lodGrp.animateCrossFading = false;
            var lods = new List<LOD>();
            if (lod0Rends.Count > 0) lods.Add(new LOD(lod1Rends.Count > 0 ? 0.35f : 0.04f, lod0Rends.ToArray()));
            if (lod1Rends.Count > 0) lods.Add(new LOD(lod2Rends.Count > 0 ? 0.12f : 0.03f, lod1Rends.ToArray()));
            if (lod2Rends.Count > 0) lods.Add(new LOD(0.03f, lod2Rends.ToArray()));
            if (lods.Count > 0) lodGrp.SetLODs(lods.ToArray());

            var saved = PrefabUtility.SaveAsPrefabAsset(root, prefabAssetPath);
            UnityEngine.Object.DestroyImmediate(root);
            return saved ?? AssetDatabase.LoadAssetAtPath<GameObject>(prefabAssetPath);
        }

        // ==================================================================
        // 1. 粗糙白盒占位模型一站式替换（保留全部原有可行走碰撞体）
        // ==================================================================
        static int ReplaceWhiteboxPlaceholders(Scene scene, Dictionary<string, GameObject> prefabs,
            Dictionary<string, Material> sharedMats, ref int addedTris)
        {
            int count = 0;

            prefabs.TryGetValue("WT_CliffGatehouse", out var gatePrefab);
            prefabs.TryGetValue("WT_StoneBalustrade", out var balustradePrefab);
            prefabs.TryGetValue("WT_RetainingWall", out var wallPrefab);
            prefabs.TryGetValue("WT_StonePillarBase", out var pillarBasePrefab);
            prefabs.TryGetValue("WT_CliffRockA", out var rockAPrefab);
            prefabs.TryGetValue("WT_CliffRockB", out var rockBPrefab);
            prefabs.TryGetValue("WT_StoneDebris", out var debrisPrefab);
            prefabs.TryGetValue("Hero_Ch02_DistantBalanceBeam", out var beamPrefab);
            prefabs.TryGetValue("Prop_PreQinHempCurtain", out var hempCurtainPrefab);
            prefabs.TryGetValue("Prop_PreQinCarvedScreen", out var carvedScreenPrefab);
            prefabs.TryGetValue("Prop_PreQinBronzeBeanLamp", out var beanLampPrefab);
            prefabs.TryGetValue("PreQin_LibraryHall", out var libraryHallPrefab);
            prefabs.TryGetValue("PreQin_WorkshopHall", out var workshopHallPrefab);
            prefabs.TryGetValue("PreQin_NorthInstrumentHall", out var northHallPrefab);
            prefabs.TryGetValue("PreQin_RibbedRoof_NorthWorkshop", out var northRoofPrefab);
            prefabs.TryGetValue("PreQin_RibbedRoof_CliffGate", out var cliffRoofPrefab);
            prefabs.TryGetValue("WT_AqueductPier", out var aqueductPierPrefab);
            prefabs.TryGetValue("WT_CliffFaceMassif", out var cliffMassifPrefab);
            var courtLowWingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Buildings/CourtArchitecture/CourtLowWing/CourtLowWing.prefab");
            var lampFlameVfxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/VFX/Skills/Prefabs/龙火待吹火苗.prefab");
            sharedMats.TryGetValue("timber", out var timberMat);

            // 收集全部根节点下所有子节点，避免 GetComponentsInChildren 覆盖列表
            var allTfs = new List<Transform>();
            var tmpBuf = new List<Transform>();
            foreach (var r in scene.GetRootGameObjects())
            {
                if (!r) continue;
                r.GetComponentsInChildren(true, tmpBuf);
                allTfs.AddRange(tmpBuf);
            }

            int rockIdx = 0;
            foreach (var tf in allTfs)
            {
                if (!tf) continue;
                string n = tf.name;

                // A. 替换 GB05 崖端关门视觉（屋面剥离的厚重石墩门楼 + 顶部加冠深瓦垄大顶 PreQin_RibbedRoof_CliffGate，保留 GB05 MeshCollider 与 >=4.7m 净宽通道）
                if (n == "GB05_FortifiedCliffGatehouse" && gatePrefab)
                {
                    var crown = tf.parent ? tf.parent.Find("崖关青铜石冠 · CliffGateCrown") : null;
                    if (crown) UnityEngine.Object.DestroyImmediate(crown.gameObject);

                    if (TryMeasureBounds(tf.gameObject, out Bounds gbB))
                    {
                        DisableRenderersKeepColliders(tf.gameObject);
                        var rep = SpawnAlignedModel(gatePrefab, tf.parent, "WT_Replaced_CliffGatehouse",
                            castShadows: true, ref addedTris);
                        if (rep)
                        {
                            foreach (var c in rep.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                            TryMeasureBounds(rep, out Bounds rb0);
                            float sx = (gbB.size.x * 1.12f) / Mathf.Max(rb0.size.x, 0.1f);
                            float sz = (gbB.size.z * 0.96f) / Mathf.Max(rb0.size.z, 0.1f);
                            float targetLintelTop = Mathf.Clamp(gbB.size.y * 0.65f, 4.45f, 4.85f);
                            float sy = targetLintelTop / Mathf.Max(rb0.size.y, 0.1f);
                            rep.transform.localScale = new Vector3(sx, sy, sz);
                            TryMeasureBounds(rep, out Bounds rb1);
                            rep.transform.position += new Vector3(gbB.center.x - rb1.center.x, gbB.min.y - rb1.min.y, gbB.center.z - rb1.center.z);
                            TryMeasureBounds(rep, out Bounds gateWorldB);

                            if (cliffRoofPrefab)
                            {
                                float roofW = Mathf.Max(11.4f, gateWorldB.size.x * 1.10f);
                                float roofD = Mathf.Max(5.8f, gateWorldB.size.z * 1.24f);
                                MountPitchedRoof(tf.parent, cliffRoofPrefab, yawDeg: 0f,
                                    targetWidthX: roofW, targetDepthZ: roofD, targetH: 2.35f,
                                    centerAnchorXZ: gateWorldB.center, bottomY: gateWorldB.max.y - 0.14f,
                                    roofName: "WT_CliffGate_RibbedRoof", ref addedTris);
                            }
                            count++;
                        }
                        if (wallPrefab)
                        {
                            float wingOffsetX = gbB.size.x * 0.40f;
                            float wingHeight = gbB.size.y * 0.52f;
                            var wingW = SpawnAlignedModel(wallPrefab, tf.parent, "WT_CliffGate_Bastion_West",
                                castShadows: true, ref addedTris);
                            if (wingW)
                            {
                                OrientWallVerticalFacing(wingW, new Vector3(gbB.center.x - wingOffsetX, gbB.min.y, gbB.center.z), yawDeg: 0f, targetLen: 3.2f, targetHeight: wingHeight);
                                count++;
                            }
                            var wingE = SpawnAlignedModel(wallPrefab, tf.parent, "WT_CliffGate_Bastion_East",
                                castShadows: true, ref addedTris);
                            if (wingE)
                            {
                                OrientWallVerticalFacing(wingE, new Vector3(gbB.center.x + wingOffsetX, gbB.min.y, gbB.center.z), yawDeg: 0f, targetLen: 3.2f, targetHeight: wingHeight);
                                count++;
                            }
                        }
                    }
                }
                // C. 替换全部立方体拼接石栏 BuildStoneParapetX/Z 为风之寺雕花石栏（保留 BoxCollider！）
                else if ((n.StartsWith("悬桥", StringComparison.Ordinal) && n.Contains("护栏"))
                      || (n.StartsWith("崖台", StringComparison.Ordinal) && n.EndsWith("栏", StringComparison.Ordinal))
                      || n.StartsWith("Empty7_VistaRailing_", StringComparison.Ordinal)
                      || n.StartsWith("一进南左观断道石栏", StringComparison.Ordinal)
                      || n.StartsWith("GB11_TerraceRailing_", StringComparison.Ordinal))
                {
                    if (balustradePrefab && TryMeasureBounds(tf.gameObject, out Bounds pB))
                    {
                        DisableRenderersKeepColliders(tf.gameObject);
                        bool alongZ = pB.size.z >= pB.size.x;
                        float totalLen = alongZ ? pB.size.z : pB.size.x;
                        int segs = Mathf.Max(1, Mathf.RoundToInt(totalLen / 1.45f));
                        float segLen = totalLen / segs;

                        var railGrp = new GameObject("WT_Replaced_" + n).transform;
                        railGrp.SetParent(tf.parent, false);
                        for (int s = 0; s < segs; s++)
                        {
                            float frac = (s + 0.5f) / segs - 0.5f;
                            var seg = SpawnAlignedModel(balustradePrefab, railGrp, $"Balustrade_{s:D2}",
                                castShadows: false, ref addedTris);
                            if (!seg) continue;
                            if (alongZ) seg.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                            TryMeasureBounds(seg, out Bounds sb0);
                            float curLen = alongZ ? sb0.size.z : sb0.size.x;
                            float curH = sb0.size.y;
                            Vector3 sc = seg.transform.localScale;
                            float lenScale = segLen / Mathf.Max(curLen, 0.1f);
                            float hScale = 0.94f / Mathf.Max(curH, 0.1f);
                            seg.transform.localScale = alongZ
                                ? new Vector3(sc.x * 0.85f, sc.y * hScale, sc.z * lenScale)
                                : new Vector3(sc.x * lenScale, sc.y * hScale, sc.z * 0.85f);
                            TryMeasureBounds(seg, out Bounds sb1);
                            Vector3 targetCenter = pB.center + (alongZ ? Vector3.forward : Vector3.right) * (frac * totalLen);
                            seg.transform.position += new Vector3(targetCenter.x - sb1.center.x, pB.min.y - sb1.min.y, targetCenter.z - sb1.center.z);
                        }
                        count++;
                    }
                }
                // D. 替换 Empty8 第二章断衡粗陋米色双立方体为精雕悬臂青铜石柱断衡
                else if (n == "Empty8_Ch02_DistantBalanceBeamSilhouette" && beamPrefab)
                {
                    foreach (var oldName in new[] { "Distant_Beam_Pylon", "Distant_100m_BalanceBeam" })
                    {
                        var oldChild = tf.Find(oldName);
                        if (oldChild) UnityEngine.Object.DestroyImmediate(oldChild.gameObject);
                    }
                    var hero = SpawnAlignedModel(beamPrefab, tf, "Hero_Ch02_DistantBalanceBeam",
                        castShadows: false, ref addedTris);
                    if (hero)
                    {
                        hero.transform.localPosition = new Vector3(0f, 40f, -3f);
                        hero.transform.localRotation = Quaternion.Euler(0f, -12f, 0f);
                        count++;
                    }
                }
                // E. 替换光滑枕头状 StrataRock 为《风之寺》实拍风化岩石
                else if ((n.Contains("StrataRock") || n.StartsWith("塌断", StringComparison.Ordinal) || n.StartsWith("涵洞", StringComparison.Ordinal) || n.Contains("护崖层岩"))
                      && rockAPrefab && rockBPrefab)
                {
                    // 只替换挂载了 MeshFilter/MeshRenderer 的 StrataRock 节点本身
                    if (TryMeasureBounds(tf.gameObject, out Bounds rockB) && n != "塌断弃置运木车")
                    {
                        var rockPrefab = (rockIdx++ % 2 == 0) ? rockAPrefab : rockBPrefab;
                        DisableRenderersKeepColliders(tf.gameObject);
                        var rep = SpawnAlignedModel(rockPrefab, tf.parent, "WT_Replaced_" + n,
                            castShadows: true, ref addedTris);
                        if (rep)
                        {
                            rep.transform.localRotation = tf.localRotation;
                            TryMeasureBounds(rep, out Bounds rb0);
                            float sx = (rockB.size.x * 0.90f) / Mathf.Max(rb0.size.x, 0.1f);
                            float sy = (rockB.size.y * 0.95f) / Mathf.Max(rb0.size.y, 0.1f);
                            float sz = (rockB.size.z * 0.90f) / Mathf.Max(rb0.size.z, 0.1f);
                            float uScale = Mathf.Clamp((sx + sy + sz) / 3f, 0.25f, 3.5f);
                            float xNudge = 0f;
                            float zNudge = 0f;
                            if (n.Contains("关墙咬合山岩"))
                            {
                                uScale = Mathf.Min(uScale, 2.2f);
                                xNudge = rockB.center.x >= 0f ? 2.3f : -2.3f;
                            }
                            else if (n.StartsWith("涵洞", StringComparison.Ordinal))
                            {
                                uScale *= 0.78f;
                                zNudge = -0.6f;
                            }
                            rep.transform.localScale = Vector3.one * uScale;
                            TryMeasureBounds(rep, out Bounds rb1);
                            rep.transform.position += new Vector3(rockB.center.x - rb1.center.x + xNudge, rockB.min.y - rb1.min.y - 0.12f, rockB.center.z - rb1.center.z + zNudge);
                            if (debrisPrefab && n.StartsWith("塌断", StringComparison.Ordinal))
                            {
                                var deb = SpawnAlignedModel(debrisPrefab, tf.parent, "WT_Debris_" + n,
                                    castShadows: false, ref addedTris);
                                if (deb)
                                {
                                    deb.transform.localScale = Vector3.one * 1.4f;
                                    deb.transform.position = new Vector3(rockB.center.x + 1.2f, rockB.min.y + 0.02f, rockB.center.z - 0.8f);
                                }
                            }
                            count++;
                        }
                    }
                }
                // F. 为未整厅替换的木檐柱柱脚加设先秦雕石柱础 WT_StonePillarBase
                else if ((n.StartsWith("檐柱_", StringComparison.Ordinal) || n.StartsWith("前檐木柱_", StringComparison.Ordinal))
                      && pillarBasePrefab && tf.parent != null
                      && !tf.parent.name.StartsWith("Empty2_", StringComparison.Ordinal)
                      && !tf.parent.name.StartsWith("Empty4_", StringComparison.Ordinal))
                {
                    if (TryMeasureBounds(tf.gameObject, out Bounds colB))
                    {
                        var plinth = SpawnAlignedModel(pillarBasePrefab, tf.parent, "WT_ColumnPlinth_" + n,
                            castShadows: false, ref addedTris);
                        if (plinth)
                        {
                            plinth.transform.localScale = new Vector3(0.70f, 0.30f, 0.70f);
                            TryMeasureBounds(plinth, out Bounds pb);
                            plinth.transform.position += new Vector3(colB.center.x - pb.center.x, colB.min.y - pb.min.y - 0.02f, colB.center.z - pb.center.z);
                            count++;
                        }
                    }
                }
                // I. Zone 0 精雕素麻悬帷（替换方块片状帷幔）
                else if (n == "Alcove_HempCurtain" && hempCurtainPrefab)
                {
                    if (TryMeasureBounds(tf.gameObject, out Bounds cb))
                    {
                        DisableRenderersKeepColliders(tf.gameObject);
                        var rep = SpawnAlignedModel(hempCurtainPrefab, tf.parent, "WT_Replaced_AlcoveHempCurtain",
                            castShadows: true, ref addedTris);
                        if (rep)
                        {
                            TryMeasureBounds(rep, out Bounds localB);
                            float sx = 1.55f / Mathf.Max(localB.size.x, 0.1f);
                            float sy = 2.66f / Mathf.Max(localB.size.y, 0.1f);
                            float sz = 0.85f;
                            rep.transform.localScale = new Vector3(sx, sy, sz);
                            rep.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                            TryMeasureBounds(rep, out Bounds rb1);
                            rep.transform.position += new Vector3(cb.center.x - rb1.center.x, (cb.max.y - 0.04f) - rb1.max.y, -1.68f - rb1.center.z);
                            count++;
                        }
                    }
                }
                // J. Zone 0 精雕三折屏风（替换方块屏风，保留三扇 BoxCollider）
                else if (n == "Alcove_ThreeFoldScreen" && carvedScreenPrefab)
                {
                    if (TryMeasureBounds(tf.gameObject, out Bounds cb))
                    {
                        DisableRenderersKeepColliders(tf.gameObject);
                        var rep = SpawnAlignedModel(carvedScreenPrefab, tf.parent, "WT_Replaced_AlcoveCarvedScreen",
                            castShadows: true, ref addedTris);
                        if (rep)
                        {
                            rep.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                            TryMeasureBounds(rep, out Bounds rb0);
                            float sx = 1.88f / Mathf.Max(rb0.size.x, 0.1f);
                            float sy = 1.65f / Mathf.Max(rb0.size.y, 0.1f);
                            float sz = 0.85f;
                            rep.transform.localScale = new Vector3(sx, sy, sz);
                            TryMeasureBounds(rep, out Bounds rb1);
                            rep.transform.position += new Vector3(cb.center.x - rb1.center.x, cb.min.y - rb1.min.y, cb.center.z - rb1.center.z);
                            count++;
                        }
                    }
                }
                // K. Zone 0 精雕青铜豆灯 + 复用技能火苗 VFX（龙火待吹火苗.prefab 缩为 6-9cm 柔和灯芯，配原 WarmPointLight）
                else if (n.StartsWith("Lamp_R", StringComparison.Ordinal) && beanLampPrefab)
                {
                    DisableRenderersKeepColliders(tf.gameObject);
                    var rep = SpawnAlignedModel(beanLampPrefab, tf.parent, "WT_Replaced_" + n,
                        castShadows: true, ref addedTris);
                    if (rep)
                    {
                        rep.transform.localScale = Vector3.one * 1.95f;
                        TryMeasureBounds(rep, out Bounds rb1);
                        Vector3 basePos = tf.position;
                        rep.transform.position += new Vector3(basePos.x - rb1.center.x, basePos.y - rb1.min.y, basePos.z - rb1.center.z);
                        TryMeasureBounds(rep, out Bounds finalB);

                        if (lampFlameVfxPrefab)
                        {
                            var flame = (GameObject)PrefabUtility.InstantiatePrefab(lampFlameVfxPrefab, rep.transform);
                            flame.name = "OilLamp_WickFlame";
                            foreach (var mb in flame.GetComponentsInChildren<MonoBehaviour>(true))
                                UnityEngine.Object.DestroyImmediate(mb);
                            foreach (var au in flame.GetComponentsInChildren<AudioSource>(true))
                                UnityEngine.Object.DestroyImmediate(au);
                            foreach (var c in flame.GetComponentsInChildren<Collider>(true))
                                c.enabled = false;
                            flame.transform.position = new Vector3(finalB.center.x, finalB.max.y - 0.012f, finalB.center.z);
                            // rep 已等比放大 1.95x，局部缩放 0.69f 使世界火苗高约 7.3cm（落于 6–9cm 柔和灯芯区间）
                            flame.transform.localScale = Vector3.one * (1.35f / 1.95f);
                        }
                        var pt = tf.Find("WarmPointLight");
                        if (pt) pt.position = new Vector3(finalB.center.x, finalB.max.y + 0.14f, finalB.center.z);
                        count++;
                    }
                }
                // L. Item 2：四座厢房替换为剥顶先秦柱廊身 + 混搭深灰瓦垄大顶（下坐 -0.24f 压实山墙顶缘消除檐隙透天）
                else if (n == "Empty2_West_LoreLibraryRoom" && libraryHallPrefab)
                {
                    const float floorY = 0.40f, fullH = 5.22f;
                    ReplaceWorkshopShell(tf, libraryHallPrefab, yawDeg: 90f, targetFrontWidth: 15.2f, targetDepth: 10.4f, targetH: fullH, floorY: floorY, "WT_Replaced_LibraryHall", ref addedTris);
                    if (courtLowWingPrefab)
                    {
                        float eaveTopY = floorY + 5.15f * (3.25f / 5.02f);
                        MountPitchedRoof(tf, courtLowWingPrefab, yawDeg: 90f, targetWidthX: 16.0f, targetDepthZ: 11.0f, targetH: 2.55f,
                            centerAnchorXZ: tf.position, bottomY: eaveTopY - 0.24f, roofName: "先秦深瓦悬山顶_Library", ref addedTris);
                    }
                    count++;
                }
                else if (n.StartsWith("Empty4_West_JiaojvWorkshop", StringComparison.Ordinal) && workshopHallPrefab)
                {
                    const float floorY = 1.35f, fullH = 5.22f;
                    ReplaceWorkshopShell(tf, workshopHallPrefab, yawDeg: 90f, targetFrontWidth: 19.0f, targetDepth: 10.4f, targetH: fullH, floorY: floorY, "WT_Replaced_WestWorkshopHall", ref addedTris);
                    if (courtLowWingPrefab)
                    {
                        float eaveTopY = floorY + 5.15f * (3.25f / 5.02f);
                        MountPitchedRoof(tf, courtLowWingPrefab, yawDeg: 90f, targetWidthX: 19.6f, targetDepthZ: 10.8f, targetH: 2.65f,
                            centerAnchorXZ: tf.position, bottomY: eaveTopY - 0.24f, roofName: "先秦深瓦悬山顶_WestWorkshop", ref addedTris);
                    }
                    count++;
                }
                else if (n.StartsWith("Empty4_East_GuichiWorkshop", StringComparison.Ordinal) && workshopHallPrefab)
                {
                    const float floorY = 1.35f, fullH = 5.22f;
                    ReplaceWorkshopShell(tf, workshopHallPrefab, yawDeg: -90f, targetFrontWidth: 19.0f, targetDepth: 10.4f, targetH: fullH, floorY: floorY, "WT_Replaced_EastWorkshopHall", ref addedTris);
                    if (courtLowWingPrefab)
                    {
                        float eaveTopY = floorY + 5.15f * (3.25f / 5.02f);
                        MountPitchedRoof(tf, courtLowWingPrefab, yawDeg: -90f, targetWidthX: 19.6f, targetDepthZ: 10.8f, targetH: 2.65f,
                            centerAnchorXZ: tf.position, bottomY: eaveTopY - 0.24f, roofName: "先秦深瓦悬山顶_EastWorkshop", ref addedTris);
                    }
                    count++;
                }
                else if (n.StartsWith("Empty4_North_XiaoqiWorkshop", StringComparison.Ordinal) && northHallPrefab)
                {
                    const float floorY = 1.25f, fullH = 4.70f;
                    ReplaceWorkshopShell(tf, northHallPrefab, yawDeg: 180f, targetFrontWidth: 12.8f, targetDepth: 6.7f, targetH: fullH, floorY: floorY, "WT_Replaced_NorthInstrumentHall", ref addedTris);
                    if (northRoofPrefab)
                    {
                        float eaveTopY = floorY + 4.65f * (3.10f / 4.65f);
                        MountPitchedRoof(tf, northRoofPrefab, yawDeg: 180f, targetWidthX: 13.6f, targetDepthZ: 7.5f, targetH: 2.40f,
                            centerAnchorXZ: tf.position, bottomY: eaveTopY - 0.18f, roofName: "先秦深瓦垄大顶_NorthWorkshop", ref addedTris);
                    }
                    count++;
                }
                // Rule M 已按 #95 取消：完整保留原版 3 级 LOD 中轴 CourtGatehouse.prefab（二进仪门 / 三进校验闸门）
                // N. Item 4：东侧 X=+15.8 飞渠承托方墩升级为 先秦飞渠石墩.prefab + 烟熏榆木托梁斜撑（保留 1st 3.5m & 2nd 6.2m 下穿通道）
                else if (n == "高台飞渠接水石堰座" && aqueductPierPrefab)
                {
                    if (TryMeasureBounds(tf.gameObject, out Bounds pierB))
                    {
                        DisableRenderersKeepColliders(tf.gameObject);
                        var rep = SpawnAlignedModel(aqueductPierPrefab, tf.parent, "WT_Replaced_AqueductHeadPier",
                            castShadows: true, ref addedTris);
                        if (rep)
                        {
                            foreach (var c in rep.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                            TryMeasureBounds(rep, out Bounds rb0);
                            rep.transform.localScale = new Vector3(1.55f / Mathf.Max(rb0.size.x, 0.1f), (pierB.size.y - 0.12f) / Mathf.Max(rb0.size.y, 0.1f), 1.35f / Mathf.Max(rb0.size.z, 0.1f));
                            TryMeasureBounds(rep, out Bounds rb1);
                            rep.transform.position += new Vector3(pierB.center.x - rb1.center.x, pierB.min.y - rb1.min.y, pierB.center.z - rb1.center.z);
                            AddAqueductKneeBraces(tf.parent, timberMat, pierB.center.x, pierB.center.z, pierB.max.y - 0.12f, 0.62f);
                            count++;
                        }
                    }
                }
                else if ((n.StartsWith("GB07_1stJin_PierAqueduct_", StringComparison.Ordinal) || n.StartsWith("GB07_2ndJin_", StringComparison.Ordinal))
                      && aqueductPierPrefab)
                {
                    if (TryMeasureBounds(tf.gameObject, out Bounds gbB)
                        && TryComputeVertexSubBounds(tf.gameObject, v => v.y >= gbB.min.y + 0.04f && v.y <= gbB.max.y - 1.05f, out Bounds legB)
                        && legB.size.y > 0.6f)
                    {
                        var rep = SpawnAlignedModel(aqueductPierPrefab, tf.parent, "WT_AqueductPier_" + n,
                            castShadows: true, ref addedTris);
                        if (rep)
                        {
                            foreach (var c in rep.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                            TryMeasureBounds(rep, out Bounds rb0);
                            float targetW = Mathf.Clamp(legB.size.x + 0.16f, 1.32f, 1.85f);
                            float targetD = Mathf.Clamp(legB.size.z + 0.16f, 1.32f, 1.85f);
                            float targetH = legB.size.y + 0.06f;
                            rep.transform.localScale = new Vector3(targetW / Mathf.Max(rb0.size.x, 0.1f), targetH / Mathf.Max(rb0.size.y, 0.1f), targetD / Mathf.Max(rb0.size.z, 0.1f));
                            TryMeasureBounds(rep, out Bounds rb1);
                            rep.transform.position += new Vector3(legB.center.x - rb1.center.x, legB.min.y - rb1.min.y - 0.03f, legB.center.z - rb1.center.z);
                            AddAqueductKneeBraces(tf.parent, timberMat, legB.center.x, legB.center.z, legB.max.y + 0.02f, targetD * 0.48f);
                            count++;
                        }
                    }
                }
                else if (n == "GB07b_2ndJin_EastWorkshopPortal" && timberMat)
                {
                    if (TryMeasureBounds(tf.gameObject, out Bounds pB))
                    {
                        float soffitY = pB.max.y - 0.95f;
                        AddAqueductKneeBraces(tf.parent, timberMat, pB.center.x, 75.4f, soffitY, 0.55f);
                        AddAqueductKneeBraces(tf.parent, timberMat, pB.center.x, 82.6f, soffitY, 0.55f);
                        count++;
                    }
                }
                // O. Item 6：用 风化绝壁岩.prefab 岩体群遮蔽/替换庭院两侧拉伸尖锥峰（保留 Empty7->Empty8 远景第二章断衡视线）
                else if ((n.Contains("GraniteSpire_") || n.Contains("SaddlePeaks_"))
                      && cliffMassifPrefab
                      && !n.EndsWith("GraniteSpire_NNE", StringComparison.Ordinal)
                      && !n.EndsWith("SaddlePeaks_S", StringComparison.Ordinal)
                      && !n.Contains("Distant_Ch02"))
                {
                    if (TryMeasureBounds(tf.gameObject, out Bounds pkB))
                    {
                        DisableRenderersKeepColliders(tf.gameObject);
                        float xNudge = n.EndsWith("SaddlePeaks_NE", StringComparison.Ordinal) ? 4.5f : 0f;
                        float baseYaw = tf.localEulerAngles.y;
                        Vector3 anchor = tf.position;
                        (Vector3 off, float dyaw, Vector3 sc)[] parts =
                        {
                            (new Vector3(xNudge, 0f, 0f), baseYaw, new Vector3(3.6f, 4.1f, 3.6f)),
                            (new Vector3(xNudge + (anchor.x >= 0f ? 6.5f : -6.5f), -1.5f, 5.5f), baseYaw + 78f, new Vector3(3.1f, 3.3f, 3.1f)),
                        };
                        for (int m = 0; m < parts.Length; m++)
                        {
                            var massif = SpawnAlignedModel(cliffMassifPrefab, tf.parent, $"WT_Massif_{n}_{m}",
                                castShadows: true, ref addedTris);
                            if (!massif) continue;
                            massif.transform.localRotation = Quaternion.Euler(0f, parts[m].dyaw, 0f);
                            massif.transform.localScale = parts[m].sc;
                            TryMeasureBounds(massif, out Bounds mb1);
                            massif.transform.position += new Vector3((anchor.x + parts[m].off.x) - mb1.center.x, -34.0f - mb1.min.y, (anchor.z + parts[m].off.z) - mb1.center.z);
                        }
                        count++;
                    }
                }
            }

            // G. 用 青灰石挡土墙.prefab 包边美化「背山源头石砌高台堡」与「GB11 天仪高台」四隅
            if (wallPrefab)
            {
                var waterRoot = FindSceneRoot(scene, "06 ·");
                if (waterRoot)
                {
                    // 源头高台堡 (center X=16.1, Z=17.5, W=6.4, D=9.0, Top=+2.65) 西侧面向庭院立面加贴石砌壁面
                    var wpWest = SpawnAlignedModel(wallPrefab, waterRoot.transform, "WT_Cladding_SourceBastion_West",
                        castShadows: false, ref addedTris);
                    if (wpWest)
                    {
                        OrientWallVerticalFacing(wpWest, new Vector3(12.88f, 0.0f, 17.5f), yawDeg: -90f, targetLen: 8.6f, targetHeight: 2.68f);
                        count++;
                    }
                    var wpNorth = SpawnAlignedModel(wallPrefab, waterRoot.transform, "WT_Cladding_SourceBastion_North",
                        castShadows: false, ref addedTris);
                    if (wpNorth)
                    {
                        OrientWallVerticalFacing(wpNorth, new Vector3(16.1f, 0.0f, 22.02f), yawDeg: 0f, targetLen: 6.2f, targetHeight: 2.68f);
                        count++;
                    }
                }

                // H. 包裹 06 凌虚悬石桥两侧及凌虚崖端关台裸露黄石台缘（严格外退且顶面 <=1.72m，绝不入侵桥面 X=-3..+3 与护栏走道）
                var cliffRoot = FindSceneRoot(scene, "08 ·");
                if (cliffRoot)
                {
                    (string tag, Vector3 pos, float yaw, float len, float h)[] bridgeEdges =
                    {
                        ("NorthShoulder_W", new Vector3(-4.45f, 0.12f, 131.95f), 0f,   2.2f, 1.58f),
                        ("NorthShoulder_E", new Vector3(+4.45f, 0.12f, 131.95f), 0f,   2.2f, 1.58f),
                        ("BridgeFlank_W",   new Vector3(-3.32f, 0.12f, 135.48f), -90f, 6.6f, 1.56f),
                        ("BridgeFlank_E",   new Vector3(+3.32f, 0.12f, 135.48f), +90f, 6.6f, 1.56f),
                        ("BastionSouth_W",  new Vector3(-5.70f, 0.12f, 138.92f), 180f, 4.6f, 1.60f),
                        ("BastionSouth_E",  new Vector3(+5.70f, 0.12f, 138.92f), 180f, 4.6f, 1.60f),
                        ("BastionSide_W",   new Vector3(-8.22f, 0.12f, 144.02f), -90f, 9.8f, 1.60f),
                        ("BastionSide_E",   new Vector3(+8.22f, 0.12f, 144.02f), +90f, 9.8f, 1.60f),
                        ("BastionNorth",    new Vector3(0.0f,   0.12f, 149.18f), 0f,   15.8f,1.60f),
                    };
                    foreach (var e in bridgeEdges)
                    {
                        var seg = SpawnAlignedModel(wallPrefab, cliffRoot.transform, $"WT_BridgeCliffCladding_{e.tag}",
                            castShadows: false, ref addedTris);
                        if (seg)
                        {
                            OrientWallVerticalFacing(seg, e.pos, e.yaw, e.len, e.h);
                            count++;
                        }
                    }

                    if (rockAPrefab || rockBPrefab)
                    {
                        (GameObject p, Vector3 pos, float yaw, float sc)[] cliffFlankRocks =
                        {
                            (rockAPrefab ?? rockBPrefab, new Vector3(-6.8f, -3.2f, 134.8f), 25f,  1.45f),
                            (rockBPrefab ?? rockAPrefab, new Vector3(+6.8f, -3.2f, 134.8f), -35f, 1.45f),
                            (rockAPrefab ?? rockBPrefab, new Vector3(-10.8f,-2.8f, 139.6f), 62f,  1.60f),
                            (rockBPrefab ?? rockAPrefab, new Vector3(+10.8f,-2.8f, 139.6f), -58f, 1.60f),
                            (rockAPrefab ?? rockBPrefab, new Vector3(-10.6f,-3.0f, 148.5f), 120f, 1.55f),
                            (rockBPrefab ?? rockAPrefab, new Vector3(+10.6f,-3.0f, 148.5f), -115f,1.55f),
                        };
                        for (int i = 0; i < cliffFlankRocks.Length; i++)
                        {
                            var rc = cliffFlankRocks[i];
                            if (!rc.p) continue;
                            var rGo = SpawnAlignedModel(rc.p, cliffRoot.transform, $"WT_BridgeCliffRock_{i}",
                                castShadows: true, ref addedTris);
                            if (rGo)
                            {
                                rGo.transform.localRotation = Quaternion.Euler(0f, rc.yaw, 0f);
                                rGo.transform.localScale = Vector3.one * rc.sc;
                                TryMeasureBounds(rGo, out Bounds rb);
                                float targetMaxY = 1.58f;
                                rGo.transform.position += new Vector3(rc.pos.x - rb.center.x, targetMaxY - rb.max.y, rc.pos.z - rb.center.z);
                                count++;
                            }
                        }
                    }
                }
            }
            if (pillarBasePrefab)
            {
                var j3Root = FindSceneRoot(scene, "07 ·");
                if (j3Root)
                {
                    // 天仪高台 GB11 入口石栏隅柱墩
                    foreach (float px in new[] { -12.6f, 12.6f })
                    {
                        var corner = SpawnAlignedModel(pillarBasePrefab, j3Root.transform, $"WT_TianyiCornerPlinth_{(px < 0 ? "W" : "E")}",
                            castShadows: true, ref addedTris);
                        if (corner)
                        {
                            corner.transform.localScale = new Vector3(1.1f, 0.9f, 1.1f);
                            TryMeasureBounds(corner, out Bounds cb);
                            corner.transform.position += new Vector3(px - cb.center.x, 1.84f - cb.min.y, 104.2f - cb.center.z);
                            count++;
                        }
                    }
                }
            }

            return count;
        }

        // ==================================================================
        // 2. 全面烘焙所有无 UV GB* 灰盒模块 & 拉伸 Cube 的世界尺度 Box-UV
        // ==================================================================
        static int FixAllGreyboxAndPrimitiveBoxUVs(Scene scene)
        {
            int fixedCount = 0;
            var cache = new Dictionary<string, Mesh>();

            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root) continue;
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf || !mf.sharedMesh) continue;
                    var mr = mf.GetComponent<Renderer>();
                    if (!mr || !mr.enabled) continue;
                    bool inZone0Awakening = false;
                    for (Transform t = mf.transform; t != null; t = t.parent)
                    {
                        if (t.name == "Zone0_AwakeningHall") { inZone0Awakening = true; break; }
                    }
                    if (inZone0Awakening) continue;

                    Mesh src = mf.sharedMesh;
                    string assetPath = AssetDatabase.GetAssetPath(src);
                    string goName = mf.gameObject.name;

                    Material[] sharedMats = mr.sharedMaterials;
                    bool hasWaterMaterial = false;
                    if (sharedMats != null && sharedMats.Length == 1 && sharedMats[0] != null)
                    {
                        string sName = sharedMats[0].shader != null ? sharedMats[0].shader.name : string.Empty;
                        hasWaterMaterial = sName.Contains("Canal Flow") || sName.Contains("CanalFlow") || sharedMats[0].name.Contains("碧水");
                    }
                    if (assetPath.Contains("WaterMeshes") || assetPath.Contains("WaterMesh_") || goName.Contains("_Transparent") || hasWaterMaterial)
                        continue;
                    if (assetPath.Contains("CourtArchitecture") || assetPath.Contains("CourtyardWorkshop")
                        || assetPath.Contains("PreQin_RibbedRoof") || goName.Contains("CourtGatehouse")
                        || goName.Contains("CourtLowWing") || goName.Contains("PreQin_RibbedRoof"))
                        continue;

                    bool isGbWithoutCleanUv = assetPath.Contains("ThreeCourtV2Greybox") && !assetPath.Contains("Hero_");
                    bool isBalancedBeam = goName.Contains("Hero_Ch02_DistantBalanceBeam") || assetPath.Contains("Hero_Ch02_DistantBalanceBeam");
                    bool isScaledPrimitiveBox = (src.name == "Cube" || assetPath == "Library/unity default resources")
                        && mr.sharedMaterial != null
                        && mr.sharedMaterial.shader != null
                        && !mr.sharedMaterial.shader.name.Contains("ExteriorTerrain")
                        && !mr.sharedMaterial.shader.name.Contains("Canal Flow")
                        && !mr.sharedMaterial.shader.name.Contains("CanalFlow");

                    if (!isGbWithoutCleanUv && !isBalancedBeam && !isScaledPrimitiveBox)
                        continue;

                    // 排除已经自带清晰贴图的 Hero_* 或小块木板书架，但对所有建筑块、路面、墙面、GB01-GB18 与方柱执行世界 Box-UV
                    Vector3 absScale = new Vector3(
                        Mathf.Max(0.05f, Mathf.Abs(mf.transform.lossyScale.x)),
                        Mathf.Max(0.05f, Mathf.Abs(mf.transform.lossyScale.y)),
                        Mathf.Max(0.05f, Mathf.Abs(mf.transform.lossyScale.z)));

                    string matName = mr.sharedMaterial != null ? mr.sharedMaterial.name : string.Empty;
                    bool isTimber = matName.Contains("榆木");
                    bool isReed = matName.Contains("PreQinReed");
                    bool isHemp = matName.Contains("PreQinHempCurtain");
                    bool isMeadow = matName.Contains("草甸");
                    bool isPaving = matName.Contains("CourtyardStone") || matName.Contains("WorkshopPaving");
                    float tileMeters = isTimber ? 1.25f : (isReed ? 0.55f : (isHemp ? 0.75f : (isMeadow ? 1.20f : (isBalancedBeam ? 6.0f : (isPaving ? 2.40f : 1.80f)))));

                    bool alignWorldGroundGrid = isScaledPrimitiveBox
                        && absScale.y <= 0.35f
                        && Vector3.Dot(mf.transform.up, Vector3.up) > 0.98f
                        && Mathf.Abs(Mathf.Sin(mf.transform.eulerAngles.y * Mathf.Deg2Rad)) < 0.05f;
                    float wxMod = alignWorldGroundGrid ? RepeatPositive(mf.transform.position.x, tileMeters) : 0f;
                    float wzMod = alignWorldGroundGrid ? RepeatPositive(mf.transform.position.z, tileMeters) : 0f;

                    string key = $"{src.GetInstanceID()}_{absScale.x:F2}_{absScale.y:F2}_{absScale.z:F2}_{tileMeters:F2}_{wxMod:F2}_{wzMod:F2}";
                    if (!cache.TryGetValue(key, out Mesh bakedMesh))
                    {
                        string safeName = SanitizeFileName($"{src.name}_{Mathf.RoundToInt(absScale.x*10)}_{Mathf.RoundToInt(absScale.y*10)}_{Mathf.RoundToInt(absScale.z*10)}_{fixedCount}");
                        bakedMesh = BakeWorldScaleBoxUvMesh(src, absScale, tileMeters, MeshesDir + safeName + ".asset", wxMod, wzMod);
                        cache[key] = bakedMesh;
                        fixedCount++;
                    }
                    if (bakedMesh) mf.sharedMesh = bakedMesh;
                }
            }
            return fixedCount;
        }

        static float RepeatPositive(float v, float period)
        {
            if (period <= 0.0001f) return 0f;
            float r = v % period;
            return r < 0f ? r + period : r;
        }

        static Mesh BakeWorldScaleBoxUvMesh(Mesh src, Vector3 absScale, float tileMeters, string assetPath, float worldOffsetX = 0f, float worldOffsetZ = 0f)
        {
            var srcVerts = src.vertices;
            var srcNorms = src.normals;
            bool hasNorms = srcNorms != null && srcNorms.Length == srcVerts.Length;
            var srcUv1 = new List<Vector4>();
            src.GetUVs(1, srcUv1);
            bool hasUv1 = srcUv1.Count == srcVerts.Length;

            int subCount = src.subMeshCount;
            var outVerts = new List<Vector3>();
            var outNorms = new List<Vector3>();
            var outUvs = new List<Vector2>();
            var outUv1 = hasUv1 ? new List<Vector4>() : null;
            var subTris = new List<int>[subCount];

            for (int sub = 0; sub < subCount; sub++)
            {
                var tris = src.GetTriangles(sub);
                subTris[sub] = new List<int>(tris.Length);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                    Vector3 v0 = srcVerts[i0], v1 = srcVerts[i1], v2 = srcVerts[i2];

                    // 用放大后的真实米制坐标计算正交 Box 投影，保证任意长宽比方块/飞渠绝不拉花
                    Vector3 p0 = Vector3.Scale(v0, absScale);
                    Vector3 p1 = Vector3.Scale(v1, absScale);
                    Vector3 p2 = Vector3.Scale(v2, absScale);
                    Vector3 faceN = Vector3.Cross(p1 - p0, p2 - p0);
                    float ax = Mathf.Abs(faceN.x), ay = Mathf.Abs(faceN.y), az = Mathf.Abs(faceN.z);

                    Vector2 Project(Vector3 p)
                    {
                        if (ay >= ax && ay >= az) return new Vector2((p.x + worldOffsetX) / tileMeters, (p.z + worldOffsetZ) / tileMeters); // 顶/底面 -> 世界对齐 X,Z
                        if (ax >= ay && ax >= az) return new Vector2((p.z + worldOffsetZ) / tileMeters, p.y / tileMeters); // 东西立面 -> Z,Y
                        return new Vector2((p.x + worldOffsetX) / tileMeters, p.y / tileMeters); // 南北立面 -> X,Y
                    }

                    int b = outVerts.Count;
                    outVerts.Add(v0); outVerts.Add(v1); outVerts.Add(v2);
                    Vector3 fallbackN = faceN.sqrMagnitude > 1e-8f ? faceN.normalized : Vector3.up;
                    outNorms.Add(hasNorms ? srcNorms[i0] : fallbackN);
                    outNorms.Add(hasNorms ? srcNorms[i1] : fallbackN);
                    outNorms.Add(hasNorms ? srcNorms[i2] : fallbackN);
                    outUvs.Add(Project(p0)); outUvs.Add(Project(p1)); outUvs.Add(Project(p2));
                    if (outUv1 != null)
                    {
                        outUv1.Add(srcUv1[i0]); outUv1.Add(srcUv1[i1]); outUv1.Add(srcUv1[i2]);
                    }

                    subTris[sub].Add(b);
                    subTris[sub].Add(b + 1);
                    subTris[sub].Add(b + 2);
                }
            }

            var mesh = new Mesh { name = Path.GetFileNameWithoutExtension(assetPath) };
            if (outVerts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(outVerts);
            mesh.SetNormals(outNorms);
            mesh.SetUVs(0, outUvs);
            if (outUv1 != null && outUv1.Count == outVerts.Count)
                mesh.SetUVs(1, outUv1);
            mesh.subMeshCount = subCount;
            for (int sub = 0; sub < subCount; sub++)
                mesh.SetTriangles(subTris[sub], sub);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            var tangents = mesh.tangents;
            if (tangents != null && tangents.Length == outVerts.Count)
            {
                bool fixedAny = false;
                for (int i = 0; i < tangents.Length; i++)
                {
                    Vector3 t = new Vector3(tangents[i].x, tangents[i].y, tangents[i].z);
                    if (t.sqrMagnitude < 1e-5f)
                    {
                        Vector3 nrm = outNorms[i].sqrMagnitude > 1e-6f ? outNorms[i].normalized : Vector3.up;
                        Vector3 axis = Mathf.Abs(nrm.x) < 0.9f ? Vector3.right : Vector3.forward;
                        Vector3 orthoT = Vector3.Cross(axis, nrm).normalized;
                        tangents[i] = new Vector4(orthoT.x, orthoT.y, orthoT.z, -1f);
                        fixedAny = true;
                    }
                }
                if (fixedAny) mesh.SetTangents(tangents);
            }

            if (AssetDatabase.LoadAssetAtPath<Mesh>(assetPath) != null)
                AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(mesh, assetPath);
            return AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        }

        static int UpgradeAndPopulateTrees(Scene scene, Dictionary<string, GameObject> prefabs, ref int addedTrisLod0)
        {
            GameObject greenRoot = FindSceneRoot(scene, "09 ·");
            if (!greenRoot) return 0;

            var oldPines = new List<(Vector3 pos, Quaternion rot, float oldScale)>();
            for (int i = greenRoot.transform.childCount - 1; i >= 0; i--)
            {
                Transform c = greenRoot.transform.GetChild(i);
                if (c && c.name.StartsWith("庭院山松_MountainPine", StringComparison.Ordinal))
                {
                    oldPines.Add((c.localPosition, c.localRotation, c.localScale.x));
                    UnityEngine.Object.DestroyImmediate(c.gameObject);
                }
            }

            string[] pineVariants = { "Pine_MountainA", "Pine_MountainB", "Pine_MountainC", "Fir_CliffA" };
            int count = 0;
            for (int i = 0; i < oldPines.Count; i++)
            {
                string variant = pineVariants[i % pineVariants.Length];
                if (!prefabs.TryGetValue(variant, out var treePrefab) || !treePrefab) continue;
                float baseScale = variant switch
                {
                    "Pine_MountainA" => 0.48f,
                    "Pine_MountainB" => 0.36f,
                    "Pine_MountainC" => 0.36f,
                    _ => 1.05f
                };
                float s = baseScale * Mathf.Clamp(oldPines[i].oldScale, 0.85f, 1.25f);
                if (SpawnTreeWithLod(greenRoot.transform, treePrefab, $"北山崖松_{i:D2}_{treePrefab.name}",
                    oldPines[i].pos + Vector3.down * 0.08f, oldPines[i].rot, s, out int tris))
                {
                    addedTrisLod0 += tris;
                    count++;
                }
            }

            var perimeterPines = new (string variant, Vector3 pos, float scale, float yaw)[]
            {
                ("Pine_MountainB", new Vector3(-37.0f, 0.20f, 22.0f), 0.38f, 35f),
                ("Fir_CliffA",     new Vector3(-13.0f, -0.05f, 16.0f), 1.05f, -45f),
                ("Pine_MountainA", new Vector3(-34.8f, 0.00f, 38.5f),  0.50f, 70f),
                ("Fir_CliffA",     new Vector3(34.5f,  0.90f, 91.0f),  1.00f, -85f),
                ("Pine_MountainC", new Vector3(-32.2f, 1.80f, 108.5f), 0.36f, 125f),
                ("Pine_MountainA", new Vector3(-32.0f, 1.80f, 121.0f), 0.48f, -30f),
                ("Fir_CliffA",     new Vector3(-12.5f, 1.80f, 129.0f), 0.98f, 15f),
                ("Pine_MountainB", new Vector3(32.8f,  1.80f, 103.5f), 0.35f, -120f),
            };

            for (int i = 0; i < perimeterPines.Length; i++)
            {
                var p = perimeterPines[i];
                if (!prefabs.TryGetValue(p.variant, out var treePrefab) || !treePrefab) continue;
                if (SpawnTreeWithLod(greenRoot.transform, treePrefab, $"周界崖松_{i:D2}_{treePrefab.name}",
                    p.pos, Quaternion.Euler(0f, p.yaw, 0f), p.scale, out int tris))
                {
                    addedTrisLod0 += tris;
                    count++;
                }
            }

            return count;
        }

        static bool SpawnTreeWithLod(Transform parent, GameObject treePrefab, string instanceName,
            Vector3 groundPos, Quaternion rot, float uniformScale, out int lod0Tris)
        {
            lod0Tris = 0;
            if (!treePrefab) return false;

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, parent);
            inst.name = instanceName;
            inst.transform.localPosition = groundPos;
            inst.transform.localRotation = rot;
            inst.transform.localScale = Vector3.one * uniformScale;

            var lodGrp = inst.GetComponent<LODGroup>();
            if (lodGrp)
            {
                var lods = lodGrp.GetLODs();
                if (lods != null && lods.Length > 0 && lods[0].renderers != null)
                {
                    foreach (var r in lods[0].renderers)
                    {
                        if (!r) continue;
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf && mf.sharedMesh) lod0Tris += mf.sharedMesh.triangles.Length / 3;
                    }
                }
            }

            SnapBottomToWorldY(inst, parent.TransformPoint(groundPos).y - 0.06f);
            return true;
        }

        static int PlaceWorldviewProps(Scene scene, Transform root, Dictionary<string, GameObject> prefabs, ref int addedTris)
        {
            int count = 0;

            ReplaceLibraryBoxBookcases(scene);

            // Empty2 图籍室 (Y = +0.40m)
            var libGrp = new GameObject("一进 · Empty2图籍室陈设").transform;
            libGrp.SetParent(root, false);
            count += PlaceProp(libGrp, prefabs, "Furn_ScrollLongTable", "图籍室条案_北", new Vector3(-26.8f, 0.40f, 52.3f), 90f, 1.0f, true, ref addedTris);
            count += PlaceProp(libGrp, prefabs, "Furn_ScrollLongTable", "图籍室条案_南", new Vector3(-26.8f, 0.40f, 43.7f), 90f, 1.0f, true, ref addedTris);
            count += PlaceProp(libGrp, prefabs, "Furn_SquareSideStand", "图籍室方几", new Vector3(-26.6f, 0.40f, 46.2f), 0f, 1.0f, false, ref addedTris);
            count += PlaceProp(libGrp, prefabs, "Prop_GreyPotteryUrn", "图籍室灰陶瓮_北", new Vector3(-27.6f, 0.40f, 54.1f), 25f, 1.25f, false, ref addedTris);
            count += PlaceProp(libGrp, prefabs, "Prop_GreyPotteryJar", "图籍室灰陶罐_南", new Vector3(-27.5f, 0.40f, 41.8f), -40f, 1.20f, false, ref addedTris);
            count += PlaceProp(libGrp, prefabs, "Prop_TimberCrate", "图籍室典籍木箱", new Vector3(-25.8f, 0.40f, 41.9f), 12f, 1.05f, false, ref addedTris);

            // 一进运木车旁工料堆 & 二进仪门青铜鼎炉
            var j1Grp = new GameObject("一进 · 运料点景与仪门青铜鼎").transform;
            j1Grp.SetParent(root, false);
            count += PlaceProp(j1Grp, prefabs, "Prop_TimberBeamStack", "运木车旁方木堆", new Vector3(-17.8f, 0.00f, 39.0f), 24f, 1.15f, false, ref addedTris);
            count += PlaceProp(j1Grp, prefabs, "Prop_TimberCrate", "一进角门木箱", new Vector3(-18.6f, 0.00f, 40.9f), 8f, 1.10f, false, ref addedTris);
            count += PlaceProp(j1Grp, prefabs, "Prop_HempSackStand", "一进麻布料袋", new Vector3(-17.3f, 0.00f, 43.2f), -18f, 1.25f, false, ref addedTris);
            count += PlaceProp(j1Grp, prefabs, "Prop_BronzeTripod", "二进仪门青铜鼎_西", new Vector3(-4.0f, 0.015f, 56.2f), 0f, 1.20f, true, ref addedTris);
            count += PlaceProp(j1Grp, prefabs, "Prop_BronzeTripod", "二进仪门青铜鼎_东", new Vector3( 4.0f, 0.015f, 56.2f), 0f, 1.20f, true, ref addedTris);
            count += PlaceProp(j1Grp, prefabs, "Prop_TimberLogStack", "东角圆木堆", new Vector3(31.2f, 0.00f, 37.8f), 90f, 1.20f, false, ref addedTris);
            count += PlaceProp(j1Grp, prefabs, "Prop_StaveBarrel", "东角蓄水木桶", new Vector3(32.5f, 0.00f, 39.2f), 15f, 1.0f, false, ref addedTris);

            // 二进 · 石井提水站 + 西坊 / 东坊 / 北校器坊点景
            var j2Grp = new GameObject("二进 · 考工三坊与水井点景").transform;
            j2Grp.SetParent(root, false);
            count += PlaceProp(j2Grp, prefabs, "Prop_StoneWell", "二进东院石砌蓄水井", new Vector3(9.6f, 0.90f, 68.4f), -25f, 0.85f, true, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_WaterBucket", "水井汲水木桶_1", new Vector3(11.1f, 0.90f, 69.2f), 20f, 1.05f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_StaveBarrel", "水井旁木桶", new Vector3(10.8f, 0.90f, 67.3f), -12f, 0.95f, false, ref addedTris);

            // 西校规坊 (floorY = 1.35m)
            count += PlaceProp(j2Grp, prefabs, "Furn_ScrollLongTable", "西坊器物条案", new Vector3(-28.6f, 1.35f, 71.8f), 90f, 0.95f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_TimberCrate", "西坊木箱_1", new Vector3(-26.4f, 1.35f, 70.8f), 15f, 1.05f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_TimberBeamStack", "西坊备用木方", new Vector3(-24.2f, 1.35f, 70.8f), 85f, 1.10f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_GreyPotteryUrn", "西坊灰陶瓮", new Vector3(-29.7f, 1.35f, 74.0f), 0f, 1.20f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_HempSackFlat", "西坊配重砂袋", new Vector3(-29.4f, 1.35f, 77.6f), 45f, 1.0f, false, ref addedTris);

            // 东校规坊 (floorY = 1.35m)
            count += PlaceProp(j2Grp, prefabs, "Furn_ScrollLongTable", "东坊器尺条案", new Vector3(29.8f, 1.35f, 72.2f), 90f, 0.95f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Furn_SquareSideStand", "东坊侧几", new Vector3(30.4f, 1.35f, 75.5f), 0f, 1.05f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_GreyPotteryCrock", "东坊直口陶缸", new Vector3(30.5f, 1.35f, 74.0f), 0f, 1.25f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_TimberCrate", "东坊工具箱", new Vector3(27.8f, 1.35f, 71.2f), -14f, 1.0f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_StaveBarrel", "东坊蓄水桶", new Vector3(30.2f, 1.35f, 78.2f), -10f, 1.0f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_WaterBucket", "东坊木水桶", new Vector3(29.2f, 1.35f, 77.6f), -30f, 1.0f, false, ref addedTris);

            // 北西校器坊 (floorY = 1.25m) & 吊装架长凳 (floorY = 0.98m)
            count += PlaceProp(j2Grp, prefabs, "Prop_TimberBeamStack", "校器坊备用梁料", new Vector3(-15.8f, 1.25f, 94.6f), 5f, 1.15f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_TimberCrate", "校器坊零件木箱", new Vector3(-14.8f, 1.25f, 92.8f), -22f, 1.0f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_GreyPotteryUrn", "校器坊灰陶罐", new Vector3(-16.2f, 1.25f, 92.2f), 20f, 1.15f, false, ref addedTris);
            count += PlaceProp(j2Grp, prefabs, "Prop_TimberBench", "吊装台工匠长凳", new Vector3(-13.8f, 0.915f, 86.2f), 85f, 1.0f, false, ref addedTris);

            // 三进 · 天仪阁青铜鼎炉、灰陶大瓮、Empty6赏松长凳与东台青铜釜
            var j3Grp = new GameObject("三进 · 天仪高台鼎炉与赏松点景").transform;
            j3Grp.SetParent(root, false);
            count += PlaceProp(j3Grp, prefabs, "Prop_BronzeTripod", "天仪高台青铜鼎_西", new Vector3(-6.2f, 1.815f, 102.2f), 0f, 1.30f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_BronzeTripod", "天仪高台青铜鼎_东", new Vector3( 6.2f, 1.815f, 102.2f), 0f, 1.30f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_GreyPotteryUrn", "天仪阁北阶灰陶瓮_西", new Vector3(-8.4f, 1.815f, 127.0f), 15f, 1.35f, false, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_GreyPotteryUrn", "天仪阁北阶灰陶瓮_东", new Vector3( 8.4f, 1.815f, 127.0f), -20f, 1.35f, false, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_TimberBench", "Empty6_赏松石坪木凳", new Vector3(-21.5f, 1.83f, 115.0f), 90f, 1.05f, false, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_BronzeCauldron", "东观景台青铜大釜", new Vector3(22.4f, 1.96f, 108.5f), 25f, 1.15f, true, ref addedTris);

            // Zone 0 东西次间先秦叙事陈设群组（严格置于 |X|>3.88 次间木板微台 Y=0.035m，避开主通道、卧榻、衣箱、靶位、修缮案几与柱础）
            // Room 1 西次间寝域补充
            count += PlaceProp(j3Grp, prefabs, "Furn_SquareSideStand", "苏醒室西次间_床畔方形边几", new Vector3(-3.88f, 0.035f, -2.32f), 90f, 0.90f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_GreyPotteryJar", "苏醒室西次间_灰陶储水罐", new Vector3(-5.50f, 0.035f, 6.40f), -35f, 1.12f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_TimberCrate", "苏醒室西次间_木板货箱", new Vector3(-5.45f, 0.035f, 7.25f), 8f, 0.95f, true, ref addedTris);

            // Room 1 东次间考工书器角
            count += PlaceProp(j3Grp, prefabs, "Furn_SquareSideStand", "苏醒室东次间_方形边几", new Vector3(5.15f, 0.035f, -1.65f), -90f, 1.0f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_GreyPotteryUrn", "苏醒室东次间_灰陶大瓮", new Vector3(5.55f, 0.035f, 0.55f), 18f, 1.05f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Furn_ScrollLongTable", "苏醒室东次间_卷轴长条案", new Vector3(5.35f, 0.035f, 1.85f), -90f, 1.0f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_GreyPotteryJar", "苏醒室东次间_灰陶储水罐", new Vector3(4.95f, 0.035f, 3.05f), 25f, 1.05f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_TimberCrate", "苏醒室东次间_木板货箱", new Vector3(5.45f, 0.035f, 4.95f), -12f, 1.0f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_HempSackStand", "苏醒室东次间_立放粗麻袋", new Vector3(4.85f, 0.035f, 4.70f), 35f, 1.05f, true, ref addedTris);

            // Room 2 东西次间备战检修廊 + 北门内侧礼器
            count += PlaceProp(j3Grp, prefabs, "Prop_TimberBeamStack", "试炼室西次间_方木梁材堆", new Vector3(-6.20f, 0.035f, 20.85f), 0f, 0.95f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_TimberBench", "试炼室西次间_工匠长木凳", new Vector3(-5.65f, 0.035f, 21.85f), 90f, 1.0f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_StaveBarrel", "试炼室西次间_箍木蓄水桶", new Vector3(-5.15f, 0.035f, 22.85f), -20f, 1.05f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Furn_ScrollLongTable", "试炼室东次间_卷轴长条案", new Vector3(5.95f, 0.035f, 21.85f), -90f, 1.0f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_TimberLogStack", "试炼室东次间_圆木堆垛", new Vector3(6.20f, 0.035f, 25.80f), 0f, 0.95f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_TimberCrate", "试炼室东次间_木板货箱", new Vector3(5.45f, 0.035f, 26.85f), 12f, 1.0f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_TimberBench", "试炼室东次间_工匠长木凳", new Vector3(5.65f, 0.035f, 29.10f), -90f, 1.0f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_BronzeTripod", "试炼室北门内_青铜三足鼎", new Vector3(-5.10f, 0.035f, 31.50f), 15f, 1.05f, true, ref addedTris);
            count += PlaceProp(j3Grp, prefabs, "Prop_BronzeCauldron", "试炼室北门内_青铜大釜", new Vector3(5.10f, 0.035f, 31.50f), -15f, 1.05f, true, ref addedTris);

            return count;
        }

        static void ReplaceLibraryBoxBookcases(Scene scene)
        {
            var root = FindSceneRoot(scene, "04 ·");
            if (!root) return;
            foreach (var name in new[] { "图籍室简牍书架_北", "图籍室简牍书架_南" })
            {
                var tf = root.transform.Find(name);
                if (tf) UnityEngine.Object.DestroyImmediate(tf.gameObject);
            }
        }

        static int PlaceGroundedAndOobRuins(Scene scene, Transform root, Dictionary<string, GameObject> prefabs, ref int addedTris)
        {
            int count = 0;
            var ruinGrp = new GameObject("崖壁与界外 · 先秦青灰石遗构与风化岩柱").transform;
            ruinGrp.SetParent(root, false);

            // 1. 界外失稳参照区：为东侧脱榫悬梁支墩套加精修石构方墩，西侧残廊外侧增设斜倾方柱残碑
            count += PlaceRuin(ruinGrp, prefabs, "Ruin_StonePier", "界外东_脱榫石构方墩_1",
                new Vector3(43.2f, -2.5f, 72.0f), Quaternion.Euler(3f, 8f, -4f), new Vector3(0.95f, 1.25f, 0.95f), ref addedTris);
            count += PlaceRuin(ruinGrp, prefabs, "Ruin_StonePier", "界外东_脱榫石构方墩_2",
                new Vector3(43.0f, -2.0f, 108.0f), Quaternion.Euler(-4f, 12f, 5f), new Vector3(0.95f, 1.30f, 0.95f), ref addedTris);
            count += PlaceRuin(ruinGrp, prefabs, "Ruin_SteppedObelisk", "界外西_倾斜断柱碑",
                new Vector3(-48.5f, -6.5f, 88.0f), Quaternion.Euler(11f, 35f, -15f), Vector3.one * 0.65f, ref addedTris);
            count += PlaceRuin(ruinGrp, prefabs, "Ruin_RetainingSlab", "界外西_倾塌石墙段",
                new Vector3(-45.5f, -2.2f, 76.0f), Quaternion.Euler(4f, 84f, -6f), Vector3.one * 0.42f, ref addedTris);

            // 2. 来山塌断旧道 GB09 侧边加固崩塌石垒与粗木料栅（与抬升前移后的 GB09 崖台对齐）
            count += PlaceRuin(ruinGrp, prefabs, "Ruin_SteppedMasonry", "来山断道_崩塌台基石块",
                new Vector3(-30.5f, 0.80f, 15.0f), Quaternion.Euler(8f, 22f, -10f), Vector3.one * 0.55f, ref addedTris);
            count += PlaceRuin(ruinGrp, prefabs, "Ruin_CliffOutcrop", "来山断道_护崖天然石柱",
                new Vector3(-32.5f, -2.50f, 22.5f), Quaternion.Euler(0f, -35f, 0f), Vector3.one * 0.82f, ref addedTris);
            count += PlaceProp(ruinGrp, prefabs, "Prop_PlankFence", "来山断道_封路粗木栅",
                new Vector3(-24.6f, 1.25f, 25.8f), 22f, 1.25f, false, ref addedTris);

            // 3. 三进北端崖关 GB05 两侧咬合巨石柱 + 源头崖肩加厚
            count += PlaceRuin(ruinGrp, prefabs, "Ruin_CliffOutcrop", "北崖关西侧_咬合崖柱",
                new Vector3(-11.4f, -4.5f, 143.5f), Quaternion.Euler(0f, 42f, 0f), Vector3.one * 0.85f, ref addedTris);
            count += PlaceRuin(ruinGrp, prefabs, "Ruin_CliffOutcrop", "北崖关东侧_咬合崖柱",
                new Vector3( 11.4f, -4.5f, 143.5f), Quaternion.Euler(0f, -55f, 0f), Vector3.one * 0.85f, ref addedTris);
            count += PlaceRuin(ruinGrp, prefabs, "Ruin_CliffOutcrop", "东水轮涵洞背山_悬崖岩体",
                new Vector3(20.6f, -2.5f, 14.5f), Quaternion.Euler(0f, -20f, 0f), Vector3.one * 0.78f, ref addedTris);

            return count;
        }

        static GameObject SpawnAlignedModel(GameObject prefab, Transform parent, string name, bool castShadows, ref int addedTris, Material[] matSlots = null)
        {
            if (!prefab) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            inst.name = name;
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;

            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                if (matSlots != null && matSlots.Length > 0)
                {
                    var src = r.sharedMaterials;
                    int len = Mathf.Max(1, src != null ? src.Length : 1);
                    var dst = new Material[len];
                    for (int i = 0; i < len; i++)
                        dst[i] = matSlots[Mathf.Min(i, matSlots.Length - 1)];
                    r.sharedMaterials = dst;
                }
                r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                var mf = r.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh) addedTris += mf.sharedMesh.triangles.Length / 3;
            }
            return inst;
        }

        static void OrientWallVerticalFacing(GameObject wallWrapper, Vector3 targetBottomCenter, float yawDeg, float targetLen, float targetHeight)
        {
            Transform inner = wallWrapper.transform.childCount > 0 ? wallWrapper.transform.GetChild(0) : null;
            TryMeasureBounds(wallWrapper, out Bounds b0);
            if (inner && b0.size.y < b0.size.z * 0.5f)
            {
                inner.localRotation = Quaternion.Euler(90f, 0f, 0f);
                TryMeasureBounds(wallWrapper, out b0);
            }
            wallWrapper.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            TryMeasureBounds(wallWrapper, out Bounds b1);
            bool alongZ = Mathf.Abs(Mathf.Abs(yawDeg) - 90f) < 15f;
            float sx = alongZ ? 1f : targetLen / Mathf.Max(b1.size.x, 0.1f);
            float sz = alongZ ? targetLen / Mathf.Max(b1.size.z, 0.1f) : 1f;
            float sy = targetHeight / Mathf.Max(b1.size.y, 0.1f);
            wallWrapper.transform.localScale = new Vector3(sx, sy, sz);
            TryMeasureBounds(wallWrapper, out Bounds b2);
            wallWrapper.transform.position += new Vector3(targetBottomCenter.x - b2.center.x, targetBottomCenter.y - b2.min.y, targetBottomCenter.z - b2.center.z);
        }

        static void DisableRenderersKeepColliders(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (r) r.enabled = false;
        }

        static bool TryMeasureBounds(GameObject go, out Bounds b)
        {
            b = default;
            bool has = false;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf || !mf.sharedMesh) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                // 若已被禁用但本身有 mesh，则利用 localToWorldMatrix 计算局部 Mesh.bounds 角点，不受 enabled 状态影响
                Bounds lb = mf.sharedMesh.bounds;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                for (int ix = 0; ix < 2; ix++)
                for (int iy = 0; iy < 2; iy++)
                for (int iz = 0; iz < 2; iz++)
                {
                    Vector3 corner = m.MultiplyPoint3x4(new Vector3(
                        ix == 0 ? lb.min.x : lb.max.x,
                        iy == 0 ? lb.min.y : lb.max.y,
                        iz == 0 ? lb.min.z : lb.max.z));
                    if (!has) { b = new Bounds(corner, Vector3.zero); has = true; }
                    else b.Encapsulate(corner);
                }
            }
            return has;
        }

        static float ComputeWorldVertexAvgZ(GameObject root, Func<Vector3, bool> pred)
        {
            double sum = 0;
            int cnt = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf || !mf.sharedMesh) continue;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices)
                {
                    Vector3 wp = m.MultiplyPoint3x4(v);
                    if (pred(wp)) { sum += wp.z; cnt++; }
                }
            }
            return cnt > 0 ? (float)(sum / cnt) : 0f;
        }

        static GameObject FindSceneRoot(Scene scene, string prefix)
        {
            foreach (var r in scene.GetRootGameObjects())
                if (r && r.name.StartsWith(prefix, StringComparison.Ordinal))
                    return r;
            return null;
        }

        static int PlaceProp(Transform parent, Dictionary<string, GameObject> prefabs, string modelKey, string name, Vector3 pos, float yawDeg, float scale,
            bool castShadows, ref int addedTris)
        {
            if (!prefabs.TryGetValue(modelKey, out var prefab) || !prefab)
            {
                Debug.LogWarning("[ThreeJinBeautify] Missing prop Chinese prefab for key: " + modelKey);
                return 0;
            }

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            inst.name = name;
            inst.transform.localPosition = pos;
            inst.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            inst.transform.localScale = Vector3.one * scale;

            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                var mf = r.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh) addedTris += mf.sharedMesh.triangles.Length / 3;
            }

            float targetWorldY = parent.TransformPoint(pos).y;
            SnapBottomToWorldY(inst, targetWorldY);
            return 1;
        }

        static int PlaceRuin(Transform parent, Dictionary<string, GameObject> prefabs, string modelKey, string name, Vector3 pos, Quaternion rot, Vector3 scale,
            ref int addedTris)
        {
            if (!prefabs.TryGetValue(modelKey, out var prefab) || !prefab)
            {
                Debug.LogWarning("[ThreeJinBeautify] Missing ruin Chinese prefab for key: " + modelKey);
                return 0;
            }

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            inst.name = name;
            inst.transform.localPosition = pos;
            inst.transform.localRotation = rot;
            inst.transform.localScale = scale;

            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                r.shadowCastingMode = ShadowCastingMode.On;
                var mf = r.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh) addedTris += mf.sharedMesh.triangles.Length / 3;
            }
            return 1;
        }

        static void SnapBottomToWorldY(GameObject go, float targetWorldY)
        {
            if (TryMeasureBounds(go, out Bounds b))
                go.transform.position += new Vector3(0f, targetWorldY - b.min.y, 0f);
        }

        static string SanitizeFileName(string raw)
        {
            var sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return sb.ToString();
        }

        static void ConfigureBeautifyTextureImporters()
        {
            foreach (string texRoot in new[]
            {
                TexArchDir,
                TexPropsDir,
                ExteriorTaobaoRoot + "Textures/",
                "Assets/Art/Models/Buildings/CourtyardWorkshop/Textures/",
                "Assets/Art/Models/Buildings/CourtArchitecture/"
            })
            {
                if (!Directory.Exists(texRoot)) continue;
                foreach (var file in Directory.GetFiles(texRoot, "*.png", SearchOption.AllDirectories))
                {
                    string assetPath = file.Replace('\\', '/');
                    if (AssetImporter.GetAtPath(assetPath) is not TextureImporter ti) continue;
                    string baseName = Path.GetFileNameWithoutExtension(assetPath);
                    bool isNormal = baseName.EndsWith("_N", StringComparison.OrdinalIgnoreCase)
                                 || baseName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase);
                    bool dirty = false;
                    if (isNormal && ti.textureType != TextureImporterType.NormalMap)
                    {
                        ti.textureType = TextureImporterType.NormalMap;
                        dirty = true;
                    }
                    if (ti.maxTextureSize > 1024)
                    {
                        ti.maxTextureSize = 1024;
                        dirty = true;
                    }
                    if (dirty) ti.SaveAndReimport();
                }
            }
        }

        static Material LoadMat(string assetPath) => AssetDatabase.LoadAssetAtPath<Material>(assetPath);

        static void ApplyPbrTextures(Material mat, string albedoPath, string normalPath, Color baseColor,
            float metallic, float smoothness, float bumpScale)
        {
            if (!mat) return;
            var alb = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            if (alb)
            {
                mat.SetTexture("_BaseMap", alb);
                mat.SetTexture("_MainTex", alb);
            }
            if (nrm)
            {
                mat.SetTexture("_BumpMap", nrm);
                mat.EnableKeyword("_NORMALMAP");
                mat.SetFloat("_BumpScale", bumpScale);
            }
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
        }

        static void ApplyNormalOnly(Material mat, string normalPath, float bumpScale)
        {
            if (!mat) return;
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            if (!nrm) return;
            mat.SetTexture("_BumpMap", nrm);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", bumpScale);
            EditorUtility.SetDirty(mat);
        }

        static void HarmonizeGroundMaterial(Material mat, Color baseColor, float smoothness, bool resetTextureScale = false)
        {
            if (!mat) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (resetTextureScale)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", Vector2.one);
                if (mat.HasProperty("_MainTex")) mat.SetTextureScale("_MainTex", Vector2.one);
            }
            EditorUtility.SetDirty(mat);
        }

        static Material EnsureUrpLitMat(string outPath, Shader shader, string albedoPath, string normalPath,
            Color baseColor, float metallic, float smoothness, float bumpScale)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(outPath);
            if (!m)
            {
                m = new Material(shader) { name = Path.GetFileNameWithoutExtension(outPath) };
                AssetDatabase.CreateAsset(m, outPath);
            }
            else if (m.shader != shader)
            {
                m.shader = shader;
            }

            ApplyPbrTextures(m, albedoPath, normalPath, baseColor, metallic, smoothness, bumpScale);
            return m;
        }

        static Material EnsureUrpCutoutFoliageMat(string outPath, Shader shader, string albedoPath, string normalPath,
            Color baseColor, float cutoff)
        {
            Material m = EnsureUrpLitMat(outPath, shader, albedoPath, normalPath, baseColor, 0.0f, 0.08f, 0.65f);
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", cutoff);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void ReplaceWorkshopShell(Transform hallTf, GameObject hallPrefab, float yawDeg,
            float targetFrontWidth, float targetDepth, float targetH, float floorY, string repName, ref int addedTris)
        {
            if (!hallTf || !hallPrefab) return;

            // 仅关闭旧白盒墙体/山墙/前檐木柱/CourtLowWing 的视觉渲染，完整保留石砌台基、上台面石板及全部墙柱防穿模 BoxCollider
            for (int i = 0; i < hallTf.childCount; i++)
            {
                var c = hallTf.GetChild(i);
                string cn = c.name;
                if (cn == "石砌台基" || cn == "上台面石板") continue;
                if (cn == "后檐实墙" || cn == "山墙_南" || cn == "山墙_北" || cn == "北背实墙"
                    || cn.StartsWith("檐柱_", StringComparison.Ordinal)
                    || cn.StartsWith("前檐木柱_", StringComparison.Ordinal)
                    || cn.Contains("CourtLowWing"))
                {
                    DisableRenderersKeepColliders(c.gameObject);
                }
            }

            var rep = SpawnAlignedModel(hallPrefab, hallTf, repName, castShadows: true, ref addedTris);
            if (!rep) return;

            foreach (var col in rep.GetComponentsInChildren<Collider>(true))
                col.enabled = false;

            TryMeasureBounds(rep, out Bounds localB);
            float sx = targetFrontWidth / Mathf.Max(localB.size.x, 0.1f);
            float sy = targetH / Mathf.Max(localB.size.y, 0.1f);
            float sz = targetDepth / Mathf.Max(localB.size.z, 0.1f);
            rep.transform.localScale = new Vector3(sx, sy, sz);
            rep.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

            TryMeasureBounds(rep, out Bounds worldB);
            Vector3 anchor = hallTf.position;
            rep.transform.position += new Vector3(anchor.x - worldB.center.x, floorY - worldB.min.y, anchor.z - worldB.center.z);
        }

        static void AddAqueductKneeBraces(Transform parent, Material timberMat, float centerX, float pierZ, float soffitY, float halfPierD)
        {
            if (!parent || !timberMat) return;
            foreach (int zSign in new[] { -1, +1 })
            {
                Vector3 pA = new Vector3(centerX, soffitY - 0.68f, pierZ + zSign * Mathf.Max(0.28f, halfPierD * 0.65f));
                Vector3 pB = new Vector3(centerX, soffitY - 0.04f, pierZ + zSign * (Mathf.Max(0.28f, halfPierD * 0.65f) + 0.64f));
                Vector3 diff = pB - pA;
                float len = diff.magnitude;
                if (len < 0.1f) continue;

                var brace = GameObject.CreatePrimitive(PrimitiveType.Cube);
                brace.name = $"AqueductTimberBrace_Z{pierZ:0}_{(zSign < 0 ? "S" : "N")}";
                brace.transform.SetParent(parent, false);
                brace.transform.position = 0.5f * (pA + pB);
                Vector3 dir = diff / len;
                float angleX = -Mathf.Atan2(dir.y, dir.z) * Mathf.Rad2Deg;
                brace.transform.rotation = Quaternion.Euler(angleX, 0f, 0f);
                brace.transform.localScale = new Vector3(0.22f, 0.18f, len);
                if (brace.TryGetComponent<BoxCollider>(out var bc) && bc)
                    UnityEngine.Object.DestroyImmediate(bc);
                if (brace.TryGetComponent<MeshRenderer>(out var mr) && mr)
                    mr.sharedMaterial = timberMat;
            }
        }

        static bool TryComputeVertexSubBounds(GameObject root, Func<Vector3, bool> pred, out Bounds sub)
        {
            sub = default;
            bool has = false;
            if (!root) return false;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf ? mf.sharedMesh : null;
                if (!mesh) continue;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                foreach (var v in mesh.vertices)
                {
                    Vector3 wp = m.MultiplyPoint3x4(v);
                    if (!pred(wp)) continue;
                    if (!has) { sub = new Bounds(wp, Vector3.zero); has = true; }
                    else sub.Encapsulate(wp);
                }
            }
            return has;
        }

        static Material EnsureWorkshopBakedRoofMat()
        {
            var mat = LoadMat("Assets/Art/Models/Buildings/CourtyardWorkshop/Workshop_Baked.mat");
            if (!mat) return null;
            if (mat.HasProperty("_Smoothness") && mat.GetFloat("_Smoothness") > 0.28f)
            {
                mat.SetFloat("_Smoothness", 0.28f);
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        static void MountPitchedRoof(Transform parentHall, GameObject roofPrefab, float yawDeg,
            float targetWidthX, float targetDepthZ, float targetH, Vector3 centerAnchorXZ, float bottomY,
            string roofName, ref int addedTris)
        {
            if (!parentHall || !roofPrefab) return;
            var roof = (GameObject)PrefabUtility.InstantiatePrefab(roofPrefab, parentHall);
            roof.name = roofName;
            roof.transform.localPosition = Vector3.zero;
            roof.transform.localRotation = Quaternion.identity;

            foreach (var col in roof.GetComponentsInChildren<Collider>(true))
                col.enabled = false;

            foreach (var r in roof.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                string n = r.gameObject.name;
                bool isLowLod = n.EndsWith("_LOD1", StringComparison.Ordinal) || n.EndsWith("_LOD2", StringComparison.Ordinal)
                             || n.EndsWith("_Tier1", StringComparison.Ordinal) || n.EndsWith("_Tier2", StringComparison.Ordinal);
                r.shadowCastingMode = isLowLod ? ShadowCastingMode.Off : ShadowCastingMode.On;
                if (!isLowLod)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf && mf.sharedMesh) addedTris += mf.sharedMesh.triangles.Length / 3;
                }
            }

            TryMeasureBounds(roof, out Bounds localB);
            float sx = targetWidthX / Mathf.Max(localB.size.x, 0.1f);
            float sy = targetH / Mathf.Max(localB.size.y, 0.1f);
            float sz = targetDepthZ / Mathf.Max(localB.size.z, 0.1f);
            roof.transform.localScale = new Vector3(sx, sy, sz);
            roof.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

            TryMeasureBounds(roof, out Bounds worldB);
            roof.transform.position += new Vector3(
                centerAnchorXZ.x - worldB.center.x,
                bottomY - worldB.min.y,
                centerAnchorXZ.z - worldB.center.z);
        }

        static void HarmonizeGalleryRoofMaterials(Scene scene)
        {
            const string HarmMatPath = MatDir + "Mat_PreQin_GalleryHarmonized.mat";
            var cache = new Dictionary<Material, Material>();

            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root) continue;
                foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!mr) continue;
                    string goName = mr.gameObject.name;
                    bool isGallery = goName.Contains("GalleryStraight") || goName.Contains("GalleryCorner");
                    for (Transform p = mr.transform.parent; !isGallery && p != null; p = p.parent)
                    {
                        if (p.name.Contains("GalleryStraight") || p.name.Contains("GalleryCorner") || p.name.Contains("廊"))
                            isGallery = true;
                    }
                    if (!isGallery) continue;

                    var src = mr.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < src.Length; i++)
                    {
                        var m = src[i];
                        if (!m) continue;
                        if (!cache.TryGetValue(m, out Material mapped))
                        {
                            // 仅针对浅灰亮色连廊材质克隆调暗调冷，与 CourtLowWing 深瓦协调且不改原资产
                            Color col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                            if (col.r + col.g + col.b > 1.95f)
                            {
                                mapped = AssetDatabase.LoadAssetAtPath<Material>(HarmMatPath);
                                if (mapped == null)
                                {
                                    mapped = new Material(m) { name = "Mat_PreQin_GalleryHarmonized" };
                                    AssetDatabase.CreateAsset(mapped, HarmMatPath);
                                }
                                if (mapped.HasProperty("_BaseColor"))
                                    mapped.SetColor("_BaseColor", new Color(0.68f, 0.71f, 0.74f, 1f));
                                if (mapped.HasProperty("_Smoothness"))
                                    mapped.SetFloat("_Smoothness", Mathf.Min(m.GetFloat("_Smoothness"), 0.28f));
                                EditorUtility.SetDirty(mapped);
                            }
                            else
                            {
                                mapped = m;
                            }
                            cache[m] = mapped;
                        }
                        if (mapped != m)
                        {
                            src[i] = mapped;
                            changed = true;
                        }
                    }
                    if (changed) mr.sharedMaterials = src;
                }
            }
        }
    }
}
#endif
