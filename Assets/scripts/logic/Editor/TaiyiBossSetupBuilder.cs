using System.IO;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>
    /// 【太仪·负衡偶】首领资产装配工具：
    /// 1. 生成/刷新 TaiyiBossProfile（与实际动画片段时长同步）、SealBossGlyphEffect 与流程节点 SO；
    /// 2. 生成 URP 发光射弹预制体（青铜朱砂巨弹 + 低速平扫波）及持久化材质；
    /// 3. 按真实骨骼与世界坐标尺度（抵消 2.25x 根节点缩放）装配受击区、胸口弱点核、射弹发射口与地面重砸预警带；
    /// 4. 绑定标准 AnimatorController（太一负衡偶.controller）。
    /// </summary>
    public static class TaiyiBossSetupBuilder
    {
        public const string BossPrefabPath = "Assets/Art/Models/怪物/太一负衡偶/太一负衡偶_首领预制体.prefab";
        public const string BossControllerPath = "Assets/Art/Models/怪物/太一负衡偶/Animations/太一负衡偶.controller";
        public const string BossModelDir = "Assets/Art/Models/怪物/太一负衡偶";
        public const string ProjectileDir = "Assets/Art/Prefabs/机关/太仪考场";
        public const string MechanismOrbPrefabPath = ProjectileDir + "/太仪_青铜朱砂巨弹.prefab";
        public const string SweepWavePrefabPath = ProjectileDir + "/太仪_低速平扫波.prefab";
        public const string TelegraphMatPath = BossModelDir + "/太仪_重砸预警带.mat";
        public const string ChestCoreMatPath = BossModelDir + "/太仪_胸口朱砂核.mat";
        public const string ProfileAssetPath = "Assets/ScriptableObjects/Enemies/TaiyiBossProfile.asset";
        public const string SealGlyphEffectPath = "Assets/ScriptableObjects/Glyphs/SealBossGlyphEffect.asset";
        public const string FlowSealLearnedPath = "Assets/ScriptableObjects/Flow/Flow_Glyph_SealBoss_Learned.asset";
        public const string FlowBossConcludedPath = "Assets/ScriptableObjects/Flow/Flow_Ch02_BossTaiyi_Concluded.asset";

        public const string VfxRootDir = "Assets/Art/VFX/TaiyiBoss";
        public const string VfxMatDir = VfxRootDir + "/Materials";
        public const string VfxMeshDir = VfxRootDir + "/Meshes";
        public const string TelegraphShaderPath = VfxRootDir + "/Shaders/TaiyiTelegraphStrip.shader";
        public const string EnergyFlowShaderPath = VfxRootDir + "/Shaders/TaiyiEnergyFlow.shader";

        const string OrbCageMeshFbx = VfxMeshDir + "/太仪_青铜浑仪弹笼.fbx";
        const string SweepArcMeshFbx = VfxMeshDir + "/太仪_平扫青铜月弧.fbx";
        const string SealRingMeshFbx = VfxMeshDir + "/太仪_封印阵盘环.fbx";

        const string FxOrbBullet = "Assets/Imported/MasterMagicFX/ParticlesVer2/Shoots/FireShoot/Prefabs/Par_FireShoot_Bullet.prefab";
        const string FxOrbTrail = "Assets/Imported/MasterMagicFX/ParticlesVer2/Shoots/FireShoot/Prefabs/Par_FireShoot_Trails.prefab";
        const string FxOrbHit = "Assets/Imported/MasterMagicFX/ParticlesVer2/Shoots/FireShoot/Prefabs/Par_FireShoot_Hit.prefab";
        const string FxOrbMuzzle = "Assets/Imported/MasterMagicFX/ParticlesVer2/Shoots/FireShoot/Prefabs/Par_FireShoot_Muzzle.prefab";
        const string FxParryBullet = "Assets/Imported/MasterMagicFX/ParticlesVer2/Shoots/BlueEnergyShoot/Prefabs/Par_BlueShoot_Bullet.prefab";
        const string FxParryTrail = "Assets/Imported/MasterMagicFX/ParticlesVer2/Shoots/BlueEnergyShoot/Prefabs/Par_BlueShoot_Trails (1).prefab";
        const string FxParryHit = "Assets/Imported/MasterMagicFX/ParticlesVer2/Shoots/BlueEnergyShoot/Prefabs/Par_BlueShoot_Hit (1).prefab";
        const string FxSweepWave = "Assets/Imported/MasterMagicFX/ParticlesVer1/Slashes/Slash_Yellow/Prefabs/Par_YellowSwordBeam.prefab";
        const string FxSweepMuzzle = "Assets/Imported/MasterMagicFX/ParticlesVer1/Slashes/Slash_Yellow/Prefabs/Par_YellowSwordBeam_Muzzle.prefab";
        const string FxSweepHit = "Assets/Imported/MasterMagicFX/ParticlesVer1/Slashes/Slash_Yellow/Prefabs/Par_YellowSwordBeam_Hit.prefab";
        const string FxSlamExplosion = "Assets/Imported/MasterMagicFX/ParticlesVer2/Exp/FireExplosion/Prefabs/Par_FireExplosion.prefab";
        const string FxBreakExplosion = "Assets/Imported/MasterMagicFX/ParticlesVer2/Exp/EnergyExplosion/Prefabs/Par_EnergyExplosion_Explosion.prefab";
        const string FxStunBuff = "Assets/Imported/MasterMagicFX/ParticlesVer1/RestrainBuffs/Buff_Stun/Prefabs/Par_StunBuff.prefab";
        const string FxLargeMagicCircle = "Assets/Imported/MasterMagicFX/ParticlesVer1/Fields/Field_LargeBlue/Prefabs/Par_LargeMagicCircle.prefab";
        const string FxLightExplosion = "Assets/Imported/MasterMagicFX/ParticlesVer1/Explosions/Explosion_Light/Prefabs/Par_LightExplosion_Explosion.prefab";

        // Authored suspension clips at 30 fps: impact frame 37, sweep frame 34, release near frame 22.
        const float SlamImpactSeconds = 1.23f;
        const float SweepReleaseSeconds = 1.14f;
        const float ShootReleaseSeconds = 0.74f;

        [MenuItem("Tools/NarutoVR/Boss/装配太仪负衡偶首领预制体与配置资产")]
        public static void BuildAll()
        {
            var profile = EnsureAsset<TaiyiBossProfile>(ProfileAssetPath);
            if (!profile.sweepReleaseClip || !profile.sweepFlightClip || !profile.sweepBlockClip || !profile.sweepHitClip)
            {
                if (!profile.sweepReleaseClip)
                    profile.sweepReleaseClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/TaiyiSweepRelease.wav");
                if (!profile.sweepFlightClip)
                    profile.sweepFlightClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/TaiyiSweepFlight.wav");
                if (!profile.sweepBlockClip)
                    profile.sweepBlockClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/TaiyiSweepBlock.wav");
                if (!profile.sweepHitClip)
                    profile.sweepHitClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/TaiyiSweepHit.wav");
                if (!profile.sweepReleaseClip || !profile.sweepFlightClip || !profile.sweepBlockClip || !profile.sweepHitClip)
                    throw new System.InvalidOperationException("缺少太仪平扫波的离臂声、掠风声、格挡卸风声或受击声。");
                EditorUtility.SetDirty(profile);
            }
            if (!profile.chainBreakClip || !profile.weightLandingClip)
            {
                if (!profile.chainBreakClip)
                    profile.chainBreakClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/TaiyiChainBreak.wav");
                if (!profile.weightLandingClip)
                    profile.weightLandingClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/TaiyiWeightLanding.wav");
                if (!profile.chainBreakClip || !profile.weightLandingClip)
                    throw new System.InvalidOperationException("缺少太仪断链或砝码触地音效。");
                EditorUtility.SetDirty(profile);
            }
            EnsureAsset<SealBossGlyphEffectDefinition>(SealGlyphEffectPath);

            var sealLearnedFlow = EnsureAsset<FlowNodeSO>(FlowSealLearnedPath);
            if (string.IsNullOrWhiteSpace(sealLearnedFlow.flowId))
            {
                sealLearnedFlow.flowId = "CH02_GLYPH_SEAL_BOSS_LEARNED";
                sealLearnedFlow.displayName = "习得【封印符】摹本";
                EditorUtility.SetDirty(sealLearnedFlow);
            }

            var bossConcludedFlow = EnsureAsset<FlowNodeSO>(FlowBossConcludedPath);
            if (string.IsNullOrWhiteSpace(bossConcludedFlow.flowId))
            {
                bossConcludedFlow.flowId = "CH02_BOSS_TAIYI_CONCLUDED";
                bossConcludedFlow.displayName = "通过太仪·负衡偶考场";
                EditorUtility.SetDirty(bossConcludedFlow);
            }

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(BossControllerPath);
            SyncProfileTimingWithController(profile, controller);

            var vfxMats = EnsureVfxMaterials();
            var mechanismOrbPrefab = BuildMechanismOrbPrefab();
            var sweepWavePrefab = BuildSweepWavePrefab();
            var telegraphMat = EnsureTelegraphMaterial();
            var chestCoreMat = EnsureChestCoreMaterial();

            WireBossPrefab(profile, bossConcludedFlow, controller, mechanismOrbPrefab, sweepWavePrefab, telegraphMat, chestCoreMat, vfxMats);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[TaiyiBossSetupBuilder] 太仪·负衡偶首领预制体、URP 射弹预制体与节奏配置资产装配完成。");
        }

        public static void RunBatch()
        {
            BuildAll();
            EditorApplication.Exit(0);
        }

        public static void RunFullPipelineBatch()
        {
            try
            {
                TaiyiReviewSceneBuilder.BuildMenu();
                BuildAll();
                string report = TaiyiBossChecks.ExecuteAll();
                Debug.Log(report);
                EditorApplication.Exit(0);
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[TaiyiBossSetupBuilder] FULL PIPELINE FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        static void SyncProfileTimingWithController(TaiyiBossProfile profile, AnimatorController controller)
        {
            if (!profile || !controller || controller.layers.Length == 0)
                throw new System.InvalidOperationException("Build the baked suspension animation controller before wiring Taiyi's profile.");

            var sm = controller.layers[0].stateMachine;
            float slamDur = GetStateEffectiveDuration(sm, "SlamAttack");
            float sweepDur = GetStateEffectiveDuration(sm, "SweepAttack");
            float shootDur = GetStateEffectiveDuration(sm, "Shoot");
            if (slamDur < SlamImpactSeconds + 0.45f || sweepDur < SweepReleaseSeconds + 0.20f || shootDur <= ShootReleaseSeconds)
                throw new System.InvalidOperationException("The baked suspension attack clips are shorter than their authored attack windows.");

            profile.slamWindupSeconds = SlamImpactSeconds;
            profile.slamActiveSeconds = 0.25f;
            profile.slamRecoverySeconds = slamDur - profile.slamWindupSeconds - profile.slamActiveSeconds;
            profile.sweepWindupSeconds = SweepReleaseSeconds;
            profile.sweepRecoverySeconds = sweepDur - profile.sweepWindupSeconds;
            profile.shootReleaseSeconds = ShootReleaseSeconds;
            EditorUtility.SetDirty(profile);

            Debug.Log($"[TaiyiBossSetupBuilder] Baked suspension timings: Slam={slamDur:F3}s ({profile.slamWindupSeconds:F2}/{profile.slamActiveSeconds:F2}/{profile.slamRecoverySeconds:F3}), " +
                      $"Sweep={sweepDur:F3}s ({profile.sweepWindupSeconds:F2}/{profile.sweepRecoverySeconds:F3}), Shoot={shootDur:F3}s (release@{profile.shootReleaseSeconds:F2}s)");
        }

        static float GetStateEffectiveDuration(AnimatorStateMachine sm, string stateName)
        {
            foreach (var child in sm.states)
            {
                if (child.state && child.state.name == stateName && child.state.motion is AnimationClip clip && clip.length > 0f && child.state.speed > 0f)
                    return clip.length / child.state.speed;
            }
            throw new System.InvalidOperationException($"Missing playable baked suspension animation state {stateName}.");
        }

        static TaiyiBossProjectile BuildMechanismOrbPrefab()
        {
            EnsureDir(ProjectileDir);
            var ringMat = EnsureEmissiveLitMaterial(
                ProjectileDir + "/太仪_青铜弹环.mat",
                new Color(0.68f, 0.50f, 0.24f, 1f),
                new Color(0.90f, 0.42f, 0.12f, 1f) * 1.2f,
                metallic: 0.85f,
                smoothness: 0.65f);
            var trailMat = EnsureParticleTrailMaterial(
                ProjectileDir + "/太仪_朱砂拖尾.mat");
            var fallbackSparkMat = AssetDatabase.LoadAssetAtPath<Material>(VfxMatDir + "/SparkParticle.mat") ?? trailMat;

            var root = new GameObject("太仪_青铜朱砂巨弹");
            try
            {
                var proj = root.AddComponent<TaiyiBossProjectile>();

                // Sculpted hollow bronze armillary cage spinning around the MasterMagicFX fire core
                var cageMesh = LoadMeshFromFbx(OrbCageMeshFbx);
                var cageGo = new GameObject("BronzeArmillaryCage");
                cageGo.transform.SetParent(root.transform, false);
                cageGo.transform.localScale = Vector3.one * 0.96f;
                if (cageMesh)
                {
                    cageGo.AddComponent<MeshFilter>().sharedMesh = cageMesh;
                }
                else
                {
                    var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    cageGo.AddComponent<MeshFilter>().sharedMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                    Object.DestroyImmediate(tmp);
                }
                var cageMr = cageGo.AddComponent<MeshRenderer>();
                cageMr.sharedMaterial = ringMat;
                cageMr.shadowCastingMode = ShadowCastingMode.Off;
                proj.spinVisualRoot = cageGo.transform;

                // Outgoing VFX (MasterMagicFX FireShoot Bullet + Trails)
                var outgoing = new GameObject("OutgoingVfx");
                outgoing.transform.SetParent(root.transform, false);
                InstantiateFxUnpacked(FxOrbBullet, outgoing.transform, "FireShoot_Bullet", Vector3.zero, Quaternion.identity, Vector3.one * 1.35f, fallbackSparkMat, playOnAwake: true);
                InstantiateFxUnpacked(FxOrbTrail, outgoing.transform, "FireShoot_Trails", Vector3.zero, Quaternion.identity, Vector3.one * 1.35f, fallbackSparkMat, playOnAwake: true);
                proj.outgoingVfxRoot = outgoing;

                // Parried return VFX (MasterMagicFX BlueEnergyShoot Bullet + Trails, activated on TryParryBack)
                var parry = new GameObject("ParryReturnVfx");
                parry.transform.SetParent(root.transform, false);
                InstantiateFxUnpacked(FxParryBullet, parry.transform, "BlueShoot_Bullet", Vector3.zero, Quaternion.identity, Vector3.one * 1.40f, fallbackSparkMat, playOnAwake: true);
                InstantiateFxUnpacked(FxParryTrail, parry.transform, "BlueShoot_Trails", Vector3.zero, Quaternion.identity, Vector3.one * 1.40f, fallbackSparkMat, playOnAwake: true);
                parry.SetActive(false);
                proj.parryReturnVfxRoot = parry;

                var lightGo = new GameObject("OrbGlowLight");
                lightGo.transform.SetParent(root.transform, false);
                var ptLight = lightGo.AddComponent<Light>();
                ptLight.type = LightType.Point;
                ptLight.color = new Color(1.0f, 0.36f, 0.12f);
                ptLight.intensity = 3.8f;
                ptLight.range = 6.0f;
                ptLight.shadows = LightShadows.None;
                proj.glowLight = ptLight;

                var trail = root.AddComponent<TrailRenderer>();
                trail.time = 0.22f;
                trail.startWidth = 0.16f;
                trail.endWidth = 0.02f;
                trail.minVertexDistance = 0.08f;
                trail.sharedMaterial = trailMat;
                trail.shadowCastingMode = ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.colorGradient = BuildGradient(
                    new Color(1.0f, 0.40f, 0.12f, 0.90f),
                    new Color(0.95f, 0.16f, 0.04f, 0.0f));
                proj.trailRenderer = trail;

                proj.hitBurstPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FxOrbHit);
                proj.parryBurstPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FxParryHit);

                var saved = PrefabUtility.SaveAsPrefabAsset(root, MechanismOrbPrefabPath);
                return saved.GetComponent<TaiyiBossProjectile>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static TaiyiBossProjectile BuildSweepWavePrefab()
        {
            EnsureDir(ProjectileDir);
            var trailMat = EnsureParticleTrailMaterial(
                ProjectileDir + "/太仪_平扫拖尾.mat");
            var waveMat = EnsureShaderMaterial(
                VfxMatDir + "/WaveArcGlow.mat",
                EnergyFlowShaderPath,
                m =>
                {
                    m.SetColor("_BaseColor", new Color(1.0f, 0.42f, 0.08f, 1.0f) * 2.2f);
                    m.SetColor("_SecondaryColor", new Color(1.0f, 0.85f, 0.30f, 1.0f) * 2.6f);
                    m.SetFloat("_FlowSpeed", 3.6f);
                    m.SetFloat("_BandScale", 4.0f);
                    m.SetFloat("_RimPower", 1.8f);
                    m.SetFloat("_Opacity", 0.92f);
                    m.SetFloat("_Mode", 0f);
                });
            var fallbackSparkMat = AssetDatabase.LoadAssetAtPath<Material>(VfxMatDir + "/SparkParticle.mat") ?? trailMat;

            var root = new GameObject("太仪_低速平扫波");
            try
            {
                var proj = root.AddComponent<TaiyiBossProjectile>();

                // Sculpted Mohist glowing crescent core blade + MasterMagicFX Par_YellowSwordBeam
                var arcMesh = LoadMeshFromFbx(SweepArcMeshFbx);
                var arcGo = new GameObject("SweepCrescentArc");
                arcGo.transform.SetParent(root.transform, false);
                if (arcMesh)
                {
                    arcGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                    arcGo.AddComponent<MeshFilter>().sharedMesh = arcMesh;
                }
                else
                {
                    var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    arcGo.AddComponent<MeshFilter>().sharedMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                    arcGo.transform.localScale = new Vector3(2.2f, 0.24f, 0.48f);
                    Object.DestroyImmediate(tmp);
                }
                var arcMr = arcGo.AddComponent<MeshRenderer>();
                arcMr.sharedMaterial = waveMat;
                arcMr.shadowCastingMode = ShadowCastingMode.Off;

                var outgoing = new GameObject("OutgoingVfx");
                outgoing.transform.SetParent(root.transform, false);
                InstantiateFxUnpacked(FxSweepWave, outgoing.transform, "YellowSwordBeam", Vector3.zero, Quaternion.Euler(0f, 0f, 90f), Vector3.one * 1.15f, fallbackSparkMat, playOnAwake: true);
                proj.outgoingVfxRoot = outgoing;

                var lightGo = new GameObject("WaveGlowLight");
                lightGo.transform.SetParent(root.transform, false);
                var ptLight = lightGo.AddComponent<Light>();
                ptLight.type = LightType.Point;
                ptLight.color = new Color(1.0f, 0.56f, 0.18f);
                ptLight.intensity = 3.2f;
                ptLight.range = 5.5f;
                ptLight.shadows = LightShadows.None;
                proj.glowLight = ptLight;

                var trail = root.AddComponent<TrailRenderer>();
                trail.time = 0.22f;
                trail.startWidth = 0.65f;
                trail.endWidth = 0.12f;
                trail.minVertexDistance = 0.10f;
                trail.sharedMaterial = trailMat;
                trail.shadowCastingMode = ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.colorGradient = BuildGradient(
                    new Color(1.0f, 0.62f, 0.20f, 0.85f),
                    new Color(0.90f, 0.26f, 0.06f, 0.0f));
                proj.trailRenderer = trail;

                proj.hitBurstPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FxSweepHit);

                var saved = PrefabUtility.SaveAsPrefabAsset(root, SweepWavePrefabPath);
                return saved.GetComponent<TaiyiBossProjectile>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static void CreateWaveBlade(Transform parent, string name, Vector3 localPos, Quaternion localRot, Vector3 scale, Material mat)
        {
            var blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blade.name = name;
            Object.DestroyImmediate(blade.GetComponent<Collider>());
            blade.transform.SetParent(parent, false);
            blade.transform.localPosition = localPos;
            blade.transform.localRotation = localRot;
            blade.transform.localScale = scale;
            var mr = blade.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        sealed class VfxMatSet
        {
            public Material SweepTelegraph;
            public Material RestraintArray;
            public Material SealPillarFlow;
            public Material SealRingGlow;
            public Material ConduitBeamFlow;
            public Material ShockwaveRing;
            public Material SparkParticle;
            public Material DustParticle;
            public Material PanGlow;
        }

        static VfxMatSet EnsureVfxMaterials()
        {
            EnsureDir(VfxMatDir);
            // Warm Spark & Dust first so projectile builders can find SparkParticle.mat too
            var spark = EnsureShaderMaterial(VfxMatDir + "/SparkParticle.mat", EnergyFlowShaderPath, m =>
            {
                m.SetColor("_BaseColor", new Color(1.0f, 0.42f, 0.10f, 1.0f) * 2.2f);
                m.SetColor("_SecondaryColor", new Color(1.0f, 0.88f, 0.38f, 1.0f) * 2.8f);
                m.SetFloat("_Opacity", 0.92f);
                m.SetFloat("_Mode", 1f);
            });
            var dust = EnsureShaderMaterial(VfxMatDir + "/DustParticle.mat", EnergyFlowShaderPath, m =>
            {
                m.SetColor("_BaseColor", new Color(0.75f, 0.48f, 0.28f, 0.65f));
                m.SetColor("_SecondaryColor", new Color(0.95f, 0.68f, 0.40f, 0.80f));
                m.SetFloat("_Opacity", 0.55f);
                m.SetFloat("_Mode", 1f);
            });

            return new VfxMatSet
            {
                SparkParticle = spark,
                DustParticle = dust,
                SweepTelegraph = EnsureShaderMaterial(VfxMatDir + "/SweepTelegraph.mat", TelegraphShaderPath, m =>
                {
                    m.SetColor("_BaseColor", new Color(0.95f, 0.44f, 0.08f, 0.22f));
                    m.SetColor("_FillColor", new Color(1.0f, 0.62f, 0.14f, 0.66f));
                    m.SetColor("_BorderColor", new Color(1.0f, 0.84f, 0.32f, 0.96f));
                    m.SetFloat("_Progress", 0.4f);
                    m.SetFloat("_Urgency", 0f);
                    m.SetFloat("_Style", 1f);
                }),
                RestraintArray = EnsureShaderMaterial(VfxMatDir + "/RestraintArray.mat", TelegraphShaderPath, m =>
                {
                    m.SetColor("_BaseColor", new Color(0.18f, 0.72f, 0.96f, 0.20f));
                    m.SetColor("_FillColor", new Color(0.32f, 0.90f, 1.0f, 0.45f));
                    m.SetColor("_BorderColor", new Color(0.42f, 0.96f, 1.0f, 0.95f));
                    m.SetFloat("_Progress", 1.0f);
                    m.SetFloat("_Urgency", 0.4f);
                    m.SetFloat("_Style", 2f);
                }),
                SealPillarFlow = EnsureShaderMaterial(VfxMatDir + "/SealPillarFlow.mat", EnergyFlowShaderPath, m =>
                {
                    m.SetColor("_BaseColor", new Color(1.0f, 0.80f, 0.24f, 0.88f) * 1.6f);
                    m.SetColor("_SecondaryColor", new Color(0.36f, 0.94f, 1.0f, 1.0f) * 2.2f);
                    m.SetFloat("_FlowSpeed", 2.8f);
                    m.SetFloat("_BandScale", 7.0f);
                    m.SetFloat("_RimPower", 1.6f);
                    m.SetFloat("_Opacity", 0.85f);
                    m.SetFloat("_Mode", 0f);
                }),
                SealRingGlow = EnsureShaderMaterial(VfxMatDir + "/SealRingGlow.mat", EnergyFlowShaderPath, m =>
                {
                    m.SetColor("_BaseColor", new Color(0.95f, 0.34f, 0.10f, 0.95f) * 1.9f);
                    m.SetColor("_SecondaryColor", new Color(1.0f, 0.82f, 0.28f, 1.0f) * 2.5f);
                    m.SetFloat("_FlowSpeed", 3.2f);
                    m.SetFloat("_BandScale", 6.0f);
                    m.SetFloat("_RimPower", 1.5f);
                    m.SetFloat("_Opacity", 0.88f);
                    m.SetFloat("_Mode", 0f);
                }),
                ConduitBeamFlow = EnsureShaderMaterial(VfxMatDir + "/ConduitBeamFlow.mat", EnergyFlowShaderPath, m =>
                {
                    m.SetColor("_BaseColor", new Color(0.28f, 0.90f, 1.0f, 0.92f) * 2.0f);
                    m.SetColor("_SecondaryColor", new Color(0.95f, 0.98f, 1.0f, 1.0f) * 2.6f);
                    m.SetFloat("_FlowSpeed", 4.5f);
                    m.SetFloat("_BandScale", 8.0f);
                    m.SetFloat("_RimPower", 1.4f);
                    m.SetFloat("_Opacity", 0.90f);
                    m.SetFloat("_Mode", 0f);
                }),
                ShockwaveRing = EnsureShaderMaterial(VfxMatDir + "/ShockwaveRing.mat", EnergyFlowShaderPath, m =>
                {
                    m.SetColor("_BaseColor", new Color(1.0f, 0.28f, 0.08f, 0.95f) * 2.0f);
                    m.SetColor("_SecondaryColor", new Color(1.0f, 0.82f, 0.28f, 1.0f) * 2.6f);
                    m.SetFloat("_Opacity", 0.90f);
                    m.SetFloat("_Mode", 2f);
                }),
                PanGlow = EnsureShaderMaterial(VfxMatDir + "/LeftPanGlow.mat", EnergyFlowShaderPath, m =>
                {
                    m.SetColor("_BaseColor", new Color(1.0f, 0.24f, 0.06f, 0.85f) * 2.4f);
                    m.SetColor("_SecondaryColor", new Color(1.0f, 0.65f, 0.16f, 1.0f) * 2.8f);
                    m.SetFloat("_FlowSpeed", 3.4f);
                    m.SetFloat("_BandScale", 5.0f);
                    m.SetFloat("_RimPower", 1.8f);
                    m.SetFloat("_Opacity", 0.72f);
                    m.SetFloat("_Mode", 0f);
                }),
            };
        }

        static Material EnsureTelegraphMaterial() =>
            EnsureShaderMaterial(TelegraphMatPath, TelegraphShaderPath, m =>
            {
                m.SetColor("_BaseColor", new Color(0.86f, 0.14f, 0.05f, 0.24f));
                m.SetColor("_FillColor", new Color(1.0f, 0.28f, 0.07f, 0.72f));
                m.SetColor("_BorderColor", new Color(1.0f, 0.74f, 0.22f, 0.96f));
                m.SetFloat("_Progress", 0.35f);
                m.SetFloat("_Urgency", 0f);
                m.SetFloat("_Style", 0f);
            });

        static Material EnsureChestCoreMaterial() =>
            EnsureEmissiveLitMaterial(
                ChestCoreMatPath,
                new Color(0.85f, 0.18f, 0.08f, 1f),
                new Color(0.45f, 0.12f, 0.08f, 1f) * 0.6f,
                metallic: 0.2f,
                smoothness: 0.78f);

        static Material EnsureEmissiveLitMaterial(string path, Color baseColor, Color emissionColor, float metallic, float smoothness)
        {
            EnsureDir(Path.GetDirectoryName(path));
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetColor("_EmissionColor", emissionColor);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material EnsureUnlitColorMaterial(string path, Color color, bool transparent)
        {
            EnsureDir(Path.GetDirectoryName(path));
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            if (transparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material EnsureParticleTrailMaterial(string path)
        {
            EnsureDir(Path.GetDirectoryName(path));
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                      ?? Shader.Find("Universal Render Pipeline/Unlit")
                      ?? Shader.Find("Sprites/Default");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", Color.white);
            mat.color = Color.white;
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f); // Additive
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Gradient BuildGradient(Color start, Color end)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                new[] { new GradientAlphaKey(start.a, 0f), new GradientAlphaKey(end.a, 1f) });
            return g;
        }

        static void WireBossPrefab(
            TaiyiBossProfile profile,
            FlowNodeSO concludedFlow,
            AnimatorController controller,
            TaiyiBossProjectile mechanismOrbPrefab,
            TaiyiBossProjectile sweepWavePrefab,
            Material telegraphMat,
            Material chestCoreMat,
            VfxMatSet vfxMats)
        {
            if (!File.Exists(BossPrefabPath))
                throw new FileNotFoundException("Build the baked suspension boss prefab before wiring combat.", BossPrefabPath);

            var root = PrefabUtility.LoadPrefabContents(BossPrefabPath);
            try
            {
                root.transform.position = Vector3.zero;
                root.transform.rotation = Quaternion.identity;
                float rootScale = Mathf.Max(0.01f, root.transform.localScale.y);
                float invRootScale = 1f / rootScale;

                var skin = TaiyiReviewSceneBuilder.RequireSuspensionSkin(root);
                Bounds meshBounds = skin.bounds;

                var agent = root.GetComponent<NavMeshAgent>();
                if (!agent) agent = root.AddComponent<NavMeshAgent>();
                agent.speed = 0f;
                agent.angularSpeed = 0f;
                agent.radius = 1.40f * invRootScale;
                agent.height = Mathf.Clamp(meshBounds.size.y > 0.5f ? meshBounds.size.y : 4.5f, 3.8f, 5.0f) * invRootScale;

                var entity = root.GetComponent<EnemyObj>();
                if (!entity) entity = root.AddComponent<EnemyObj>();

                var animator = root.GetComponent<Animator>();
                if (!animator || !animator.avatar || !animator.avatar.isValid || animator.avatar.isHuman || !controller)
                    throw new System.InvalidOperationException("The baked suspension boss requires the Generic root animator and its controller.");
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                entity.Animator = animator;

                var boss = root.GetComponent<TaiyiBossController>();
                if (!boss) boss = root.AddComponent<TaiyiBossController>();
                boss.profile = profile;
                boss.animator = animator;
                boss.completionFlowNode = concludedFlow;
                boss.defeatedFlowNode = concludedFlow;
                boss.sealedFlowNode = concludedFlow;
                boss.mechanismProjectilePrefab = mechanismOrbPrefab;
                boss.sweepWavePrefab = sweepWavePrefab;
                boss.projectilePrefab = mechanismOrbPrefab;

                // The Animator owns the baked suspension suspension. Keep the component wired for pose inspection.
                var mechRig = TaiyiReviewSceneBuilder.BindBakedMechanism(root, skin);
                boss.mechanismRig = mechRig;

                // 1. 躯干常规受击区（抵消 2.25x 根缩放，精确包裹 4.5m 本体）
                float worldBodyHeight = meshBounds.size.y > 0.5f ? Mathf.Clamp(meshBounds.size.y * 0.94f, 3.6f, 4.7f) : 4.2f;
                float worldBodyCenterY = meshBounds.size.y > 0.5f ? Mathf.Clamp(meshBounds.center.y, 1.7f, 2.5f) : 2.15f;
                float worldBodyRadius = 1.05f;

                var bodyZoneTransform = FindOrCreateUniqueChild(root.transform, root.transform, "Taiyi_BodyHitZone");
                bodyZoneTransform.localPosition = new Vector3(0f, worldBodyCenterY * invRootScale, 0f);
                bodyZoneTransform.localRotation = Quaternion.identity;
                bodyZoneTransform.localScale = Vector3.one;

                var bodyCol = GetOrAdd<CapsuleCollider>(bodyZoneTransform.gameObject);
                bodyCol.isTrigger = false;
                bodyCol.center = Vector3.zero;
                bodyCol.radius = worldBodyRadius * invRootScale;
                bodyCol.height = worldBodyHeight * invRootScale;

                var bodyZone = GetOrAdd<EnemyHitZone>(bodyZoneTransform.gameObject);
                bodyZone.owner = entity;
                bodyZone.isWeakPoint = false;

                // 2. 胸口浑天仪朱砂弱点区（挂接至 mixamorig:Spine2 真实胸骨，抵消父骨骼 lossyScale）
                Transform chestBone = mechRig.spineReference;
                var weakTransform = FindOrCreateUniqueChild(root.transform, chestBone, "Taiyi_ChestWeakPoint");
                float chestParentScale = Mathf.Max(0.0001f, chestBone.lossyScale.y);
                Vector3 desiredChestWorld = chestBone.position + root.transform.forward * 0.45f;
                weakTransform.localPosition = chestBone.InverseTransformPoint(desiredChestWorld);
                weakTransform.localRotation = Quaternion.identity;
                weakTransform.localScale = Vector3.one;

                var weakCol = GetOrAdd<SphereCollider>(weakTransform.gameObject);
                weakCol.isTrigger = true;
                weakCol.center = Vector3.zero;
                weakCol.radius = 0.58f / chestParentScale;

                var weakZone = GetOrAdd<EnemyHitZone>(weakTransform.gameObject);
                weakZone.owner = entity;
                weakZone.isWeakPoint = true;
                weakZone.damageMultiplier = 1f; // 倍率由 TaiyiBossController.EvaluateIncomingDamage 统一按阶段控制
                weakZone.poiseMultiplier = 2.5f;
                boss.chestWeakPointZone = weakZone;

                // 胸口发光朱砂核心视觉球，接入 boss.chestCoreRenderer
                var coreVisual = weakTransform.Find("Taiyi_ChestCoreVisual");
                if (!coreVisual)
                {
                    var coreGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    coreGo.name = "Taiyi_ChestCoreVisual";
                    Object.DestroyImmediate(coreGo.GetComponent<Collider>());
                    coreGo.transform.SetParent(weakTransform, false);
                    coreVisual = coreGo.transform;
                }
                coreVisual.localPosition = Vector3.zero;
                coreVisual.localRotation = Quaternion.identity;
                coreVisual.localScale = Vector3.one * (0.34f / chestParentScale);
                var coreRenderer = coreVisual.GetComponent<MeshRenderer>();
                if (coreRenderer)
                {
                    coreRenderer.sharedMaterial = chestCoreMat;
                    coreRenderer.shadowCastingMode = ShadowCastingMode.Off;
                    boss.chestCoreRenderer = coreRenderer;
                }

                // The mechanism orb rests over the visible bowl on the right in the front view.
                Transform muzzleBone = mechRig.scalePanRight;
                var muzzleTransform = FindOrCreateUniqueChild(root.transform, muzzleBone, "Taiyi_ProjectileMuzzle");
                Vector3 muzzleRest = GetPanMuzzleRestPosition(root.transform, skin, muzzleBone, profile.mechanismProjectileRadius);
                muzzleTransform.localPosition = muzzleBone.InverseTransformPoint(root.transform.TransformPoint(muzzleRest));
                muzzleTransform.localRotation = Quaternion.identity;
                muzzleTransform.localScale = Vector3.one;
                boss.projectileMuzzle = muzzleTransform;

                // 4. 单侧秤盘重砸地面直线预警带（抵消 2.25x 根缩放，严丝合缝贴地 Y=0.04m，绑定持久化 URP 材质）
                var telegraph = FindOrCreateUniqueChild(root.transform, root.transform, "Taiyi_SlamTelegraph");
                if (!telegraph.GetComponent<MeshFilter>())
                {
                    var tmpCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    telegraph.gameObject.AddComponent<MeshFilter>().sharedMesh = tmpCube.GetComponent<MeshFilter>().sharedMesh;
                    Object.DestroyImmediate(tmpCube);
                }
                if (telegraph.TryGetComponent<Collider>(out var teleCol))
                    Object.DestroyImmediate(teleCol);
                var teleMr = GetOrAdd<MeshRenderer>(telegraph.gameObject);
                teleMr.sharedMaterial = telegraphMat;
                teleMr.shadowCastingMode = ShadowCastingMode.Off;
                teleMr.receiveShadows = false;

                telegraph.localPosition = new Vector3(0f, 0.04f, profile.slamLength * 0.5f) * invRootScale;
                telegraph.localRotation = Quaternion.identity;
                telegraph.localScale = new Vector3(profile.slamHalfWidth * 2f, 0.03f, profile.slamLength) * invRootScale;
                telegraph.gameObject.SetActive(false);
                boss.slamTelegraphObject = telegraph.gameObject;

                // 5. Wire TaiyiBossVfxController (Sweep Telegraph, Chest/Muzzle Charge, MasterMagicFX bursts, Restraint Array & Seal Finisher)
                var vfxCtrl = GetOrAdd<TaiyiBossVfxController>(root);
                vfxCtrl.boss = boss;
                vfxCtrl.slamTelegraphRenderer = teleMr;
                boss.vfxController = vfxCtrl;

                // 运行时按右盘投影和锁定方向铺直线，初始尺寸用于编辑预览。
                var sweepTele = FindOrCreateUniqueChild(root.transform, root.transform, "Taiyi_SweepTelegraph");
                EnsureCubeVisual(sweepTele.gameObject, vfxMats.SweepTelegraph);
                sweepTele.localPosition = new Vector3(0f, 0.048f, profile.sweepWaveRange * 0.5f) * invRootScale;
                sweepTele.localRotation = Quaternion.identity;
                sweepTele.localScale = new Vector3(2f * (profile.sweepWaveRadius + 0.25f), 0.025f, profile.sweepWaveRange) * invRootScale;
                sweepTele.gameObject.SetActive(false);
                vfxCtrl.sweepTelegraphObject = sweepTele.gameObject;
                vfxCtrl.sweepTelegraphRenderer = sweepTele.GetComponent<Renderer>();

                // 5b. Chest weakpoint rotating armillary charge rings & dynamic point light
                var sealRingMesh = LoadMeshFromFbx(SealRingMeshFbx);
                var chestVfx = FindOrCreateUniqueChild(root.transform, weakTransform, "Taiyi_ChestChargeVfx");
                ClearChildren(chestVfx);
                chestVfx.localPosition = Vector3.zero;
                chestVfx.localRotation = Quaternion.identity;
                chestVfx.localScale = Vector3.one / chestParentScale;
                CreateSealRingVisual(chestVfx, "ChestChargeRing_A", sealRingMesh, vfxMats.SealRingGlow, Vector3.zero, Quaternion.Euler(78f, 0f, 15f), Vector3.one * 0.24f);
                CreateSealRingVisual(chestVfx, "ChestChargeRing_B", sealRingMesh, vfxMats.SealRingGlow, Vector3.zero, Quaternion.Euler(102f, 0f, -22f), Vector3.one * 0.20f);
                AddSimpleLoopParticles(chestVfx, "ChestConvergeSparks", vfxMats.SparkParticle,
                    startSpeed: -0.65f, startSize: 0.14f, rate: 28f, radius: 0.65f, lifetime: 0.75f,
                    new Color(1.0f, 0.36f, 0.10f, 0.9f), new Color(1.0f, 0.82f, 0.26f, 0f));
                chestVfx.gameObject.SetActive(false);
                vfxCtrl.chestChargeVisualRoot = chestVfx;

                var chestLightGo = FindOrCreateUniqueChild(root.transform, weakTransform, "Taiyi_ChestPointLight");
                chestLightGo.localPosition = Vector3.zero;
                chestLightGo.localRotation = Quaternion.identity;
                chestLightGo.localScale = Vector3.one;
                var chestLight = GetOrAdd<Light>(chestLightGo.gameObject);
                chestLight.type = LightType.Point;
                chestLight.color = new Color(1.0f, 0.34f, 0.10f);
                chestLight.intensity = 1.1f;
                chestLight.range = 6.5f;
                chestLight.shadows = LightShadows.None;
                vfxCtrl.chestChargeLight = chestLight;

                // 5c. Right pan muzzle gather ring
                float muzzleParentScale = Mathf.Max(0.0001f, muzzleBone.lossyScale.y);
                var muzzleVfx = FindOrCreateUniqueChild(root.transform, muzzleBone, "Taiyi_MuzzleChargeVfx");
                ClearChildren(muzzleVfx);
                muzzleVfx.localPosition = muzzleTransform.localPosition;
                muzzleVfx.localRotation = Quaternion.identity;
                muzzleVfx.localScale = Vector3.one / muzzleParentScale;
                CreateSealRingVisual(muzzleVfx, "MuzzleGatherRing", sealRingMesh, vfxMats.SealRingGlow, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.26f);
                AddSimpleLoopParticles(muzzleVfx, "MuzzleGatherSparks", vfxMats.SparkParticle,
                    startSpeed: -0.8f, startSize: 0.14f, rate: 26f, radius: 0.70f, lifetime: 0.55f,
                    new Color(1.0f, 0.45f, 0.12f, 0.95f), new Color(1.0f, 0.85f, 0.25f, 0f));
                muzzleVfx.gameObject.SetActive(false);
                vfxCtrl.muzzleChargeVisualRoot = muzzleVfx;

                // 5d. Left pan slam charge glow
                Transform leftPanBone = mechRig.scalePanLeft;
                float leftPanScale = Mathf.Max(0.0001f, leftPanBone.lossyScale.y);
                var leftPanGlow = FindOrCreateUniqueChild(root.transform, leftPanBone, "Taiyi_LeftPanGlow");
                ClearChildren(leftPanGlow);
                leftPanGlow.localPosition = Vector3.zero;
                leftPanGlow.localRotation = Quaternion.identity;
                leftPanGlow.localScale = Vector3.one / leftPanScale;
                var panSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                panSphere.name = "LeftPanGlowAura";
                Object.DestroyImmediate(panSphere.GetComponent<Collider>());
                panSphere.transform.SetParent(leftPanGlow, false);
                panSphere.transform.localScale = new Vector3(0.46f, 0.22f, 0.46f);
                var panGlowMr = panSphere.GetComponent<MeshRenderer>();
                panGlowMr.sharedMaterial = vfxMats.PanGlow;
                panGlowMr.shadowCastingMode = ShadowCastingMode.Off;
                AddSimpleLoopParticles(leftPanGlow, "LeftPanEmbers", vfxMats.SparkParticle,
                    startSpeed: 1.2f, startSize: 0.14f, rate: 28f, radius: 0.38f, lifetime: 0.55f,
                    new Color(1.0f, 0.52f, 0.14f, 0.95f), new Color(1.0f, 0.88f, 0.30f, 0f));
                leftPanGlow.gameObject.SetActive(false);
                vfxCtrl.leftPanGlowRoot = leftPanGlow;

                // 5e. Great Balance Restraint Floor Array + 3 Pedestal Conduit LineRenderers
                var restraintGo = FindOrCreateUniqueChild(root.transform, root.transform, "Taiyi_RestraintArray");
                ClearChildren(restraintGo);
                EnsureCubeVisual(restraintGo.gameObject, vfxMats.RestraintArray);
                restraintGo.localPosition = new Vector3(0f, 0.055f, 0f) * invRootScale;
                restraintGo.localRotation = Quaternion.identity;
                restraintGo.localScale = new Vector3(6.4f, 0.025f, 6.4f) * invRootScale;
                InstantiateFxUnpacked(FxLargeMagicCircle, restraintGo, "LargeBlueCircleFx", Vector3.zero, Quaternion.identity, Vector3.one * 0.48f, vfxMats.SparkParticle, playOnAwake: true);

                var beams = new LineRenderer[3];
                for (int bi = 0; bi < 3; bi++)
                {
                    var beamGo = new GameObject($"PedestalConduitBeam_{bi}");
                    beamGo.transform.SetParent(restraintGo, false);
                    var lr = beamGo.AddComponent<LineRenderer>();
                    lr.useWorldSpace = true;
                    lr.positionCount = 2;
                    lr.startWidth = 0.14f;
                    lr.endWidth = 0.09f;
                    lr.sharedMaterial = vfxMats.ConduitBeamFlow;
                    lr.shadowCastingMode = ShadowCastingMode.Off;
                    lr.receiveShadows = false;
                    lr.enabled = false;
                    beams[bi] = lr;
                }
                restraintGo.gameObject.SetActive(false);
                vfxCtrl.restraintArrayObject = restraintGo.gameObject;
                vfxCtrl.restraintArrayRenderer = restraintGo.GetComponent<Renderer>();
                vfxCtrl.pedestalConduitBeams = beams;

                // 5f. Real runtime Seal Finisher Pillar + 2 Counter-Rotating Concentric Rings + Light Explosion
                var sealRoot = FindOrCreateUniqueChild(root.transform, root.transform, "Taiyi_SealFinisherVfx");
                ClearChildren(sealRoot);
                sealRoot.localPosition = Vector3.zero;
                sealRoot.localRotation = Quaternion.identity;
                sealRoot.localScale = Vector3.one * invRootScale;
                var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pillar.name = "SealFinisherPillar";
                Object.DestroyImmediate(pillar.GetComponent<Collider>());
                pillar.transform.SetParent(sealRoot, false);
                pillar.transform.localPosition = new Vector3(0f, 3.6f, 0f);
                pillar.transform.localScale = new Vector3(1.1f, 3.8f, 1.1f);
                var pillarMr = pillar.GetComponent<MeshRenderer>();
                pillarMr.sharedMaterial = vfxMats.SealPillarFlow;
                pillarMr.shadowCastingMode = ShadowCastingMode.Off;
                vfxCtrl.sealPillarRenderer = pillarMr;

                var ringA = CreateSealRingVisual(sealRoot, "SealRing_Lower", sealRingMesh, vfxMats.SealPillarFlow, new Vector3(0f, 0.35f, 0f), Quaternion.identity, Vector3.one);
                var ringB = CreateSealRingVisual(sealRoot, "SealRing_Upper", sealRingMesh, vfxMats.SealPillarFlow, new Vector3(0f, 1.85f, 0f), Quaternion.identity, Vector3.one * 0.85f);
                vfxCtrl.sealRings = new[] { ringA, ringB };
                AddSimpleLoopParticles(sealRoot, "SealGoldenSparks", vfxMats.SparkParticle,
                    startSpeed: 1.6f, startSize: 0.22f, rate: 45f, radius: 1.8f, lifetime: 1.4f,
                    new Color(1.0f, 0.84f, 0.28f, 0.95f), new Color(0.38f, 0.95f, 1.0f, 0f));
                sealRoot.gameObject.SetActive(false);
                vfxCtrl.sealFinisherRoot = sealRoot.gameObject;

                // 5g. Pooled MasterMagicFX one-shot bursts & stun loop
                vfxCtrl.slamImpactFxRoot = CreatePooledFxHolder(root.transform, "Taiyi_Fx_SlamImpact", FxSlamExplosion, invRootScale * 0.30f, vfxMats.SparkParticle, loop: false);
                foreach (var system in vfxCtrl.slamImpactFxRoot.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = system.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    if (system.name.StartsWith("VerticalGlowCenter", System.StringComparison.Ordinal) ||
                        system.name.StartsWith("CenterGlowLong", System.StringComparison.Ordinal))
                        system.gameObject.SetActive(false);
                }
                CreateShockwaveQuad(vfxCtrl.slamImpactFxRoot.transform, vfxMats.ShockwaveRing, 4.2f);
                vfxCtrl.orbMuzzleFxRoot = CreatePooledFxHolder(root.transform, "Taiyi_Fx_OrbMuzzle", FxOrbMuzzle, invRootScale * 1.1f, vfxMats.SparkParticle, loop: false);
                vfxCtrl.sweepMuzzleFxRoot = CreatePooledFxHolder(root.transform, "Taiyi_Fx_SweepMuzzle", FxSweepMuzzle, invRootScale * 1.1f, vfxMats.SparkParticle, loop: false);
                vfxCtrl.breakBurstFxRoot = CreatePooledFxHolder(root.transform, "Taiyi_Fx_BreakBurst", FxBreakExplosion, invRootScale * 0.85f, vfxMats.SparkParticle, loop: false);
                vfxCtrl.sealBurstFxRoot = CreatePooledFxHolder(root.transform, "Taiyi_Fx_SealBurst", FxLightExplosion, invRootScale * 1.15f, vfxMats.SparkParticle, loop: false);

                var stunHolder = FindOrCreateUniqueChild(root.transform, weakTransform, "Taiyi_Fx_StunLoop");
                ClearChildren(stunHolder);
                stunHolder.localPosition = new Vector3(0f, 0.65f / chestParentScale, 0f);
                stunHolder.localRotation = Quaternion.identity;
                stunHolder.localScale = Vector3.one * (0.95f / chestParentScale);
                InstantiateFxUnpacked(FxStunBuff, stunHolder, "StunBuffLoop", Vector3.zero, Quaternion.identity, Vector3.one, vfxMats.SparkParticle, playOnAwake: true);
                stunHolder.gameObject.SetActive(false);
                vfxCtrl.stunLoopFxRoot = stunHolder.gameObject;

                var staleHud = root.transform.Find("Taiyi_BossHudCanvas");
                if (staleHud) Object.DestroyImmediate(staleHud.gameObject);
                var hudView = GetOrAdd<TaiyiBossHudView>(root);
                hudView.boss = boss;
                hudView.worldOffset = new Vector3(0f, 5.65f, 0f);
                hudView.worldScale = 0.0050f;
                vfxCtrl.hudView = hudView;

                vfxCtrl.ResetVfx();

                Debug.Log($"[TaiyiBossSetupBuilder] Prefab rootScale={rootScale:F2}, meshBounds=({meshBounds.min}..{meshBounds.max}, size={meshBounds.size})");
                Debug.Log($"[TaiyiBossSetupBuilder] Anchors(World): BodyZone={bodyZoneTransform.position} (r={bodyCol.radius * rootScale:F2}m, h={bodyCol.height * rootScale:F2}m), " +
                          $"ChestWeak={weakTransform.position} (parent={chestBone.name}, r={weakCol.radius * chestParentScale:F2}m), " +
                          $"Muzzle={muzzleTransform.position} (parent={muzzleBone.name}), " +
                          $"SlamTelegraph={telegraph.position} (size={telegraph.lossyScale})");

                EditorUtility.SetDirty(root);
                PrefabUtility.SaveAsPrefabAsset(root, BossPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static Vector3 GetPanMuzzleRestPosition(Transform root, SkinnedMeshRenderer skin, Transform pan, float orbRadius)
        {
            Mesh mesh = skin.sharedMesh;
            int panIndex = System.Array.IndexOf(skin.bones, pan);
            if (panIndex < 0)
                throw new System.InvalidOperationException("The baked suspension right pan is not part of the skinned bowl mesh.");

            Vector3[] vertices = mesh.vertices;
            BoneWeight[] weights = mesh.boneWeights;
            Matrix4x4 meshToRoot = root.worldToLocalMatrix * pan.localToWorldMatrix * mesh.bindposes[panIndex];
            Bounds bowl = default;
            int rigidVertices = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i].boneIndex0 != panIndex || weights[i].weight0 < 0.999f) continue;
                Vector3 point = meshToRoot.MultiplyPoint3x4(vertices[i]);
                if (rigidVertices++ == 0) bowl = new Bounds(point, Vector3.zero);
                else bowl.Encapsulate(point);
            }
            if (rigidVertices < 100)
                throw new System.InvalidOperationException($"baked suspension right bowl expected rigid geometry, found only {rigidVertices} vertices.");

            return new Vector3(bowl.center.x, bowl.max.y + orbRadius / root.lossyScale.y, bowl.center.z);
        }

        static Mesh LoadMeshFromFbx(string fbxPath)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (!go) return null;
            var mf = go.GetComponentInChildren<MeshFilter>(true);
            return mf ? mf.sharedMesh : null;
        }

        static GameObject InstantiateFxUnpacked(
            string prefabPath,
            Transform parent,
            string childName,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            Material fallbackParticleMat,
            bool playOnAwake)
        {
            var fxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (!fxAsset) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fxAsset, parent);
            if (!inst) return null;
            if (PrefabUtility.IsPartOfPrefabInstance(inst))
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = childName;
            inst.transform.localPosition = localPos;
            inst.transform.localRotation = localRot;
            inst.transform.localScale = localScale;

            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                if (col) Object.DestroyImmediate(col);
            foreach (var audio in inst.GetComponentsInChildren<AudioSource>(true))
                if (audio) Object.DestroyImmediate(audio);
            foreach (var mb in inst.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb) Object.DestroyImmediate(mb);
            foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mr || mr.GetComponent<ParticleSystem>()) continue;
                var sm = mr.sharedMaterial;
                if (sm && (sm.name == "Default-Material" || (sm.shader && sm.shader.name == "Standard")))
                    Object.DestroyImmediate(mr.gameObject);
            }
            foreach (var ps in inst.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!ps) continue;
                var main = ps.main;
                main.playOnAwake = playOnAwake;
            }
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                var mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    r.sharedMaterial = fallbackParticleMat;
                }
                else
                {
                    bool dirty = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        string sName = m && m.shader ? m.shader.name : string.Empty;
                        if (!m || !m.shader || m.name == "Default-Particle" || m.name == "Default-ParticleSystem" ||
                            m.name == "Default-Material" || sName == "Standard" ||
                            sName.StartsWith("Legacy Shaders/", System.StringComparison.Ordinal))
                        {
                            mats[i] = fallbackParticleMat;
                            dirty = true;
                        }
                    }
                    if (dirty) r.sharedMaterials = mats;
                }
            }
            return inst;
        }

        static GameObject CreatePooledFxHolder(
            Transform prefabRoot,
            string holderName,
            string fxPrefabPath,
            float localScale,
            Material fallbackMat,
            bool loop)
        {
            var holder = FindOrCreateUniqueChild(prefabRoot, prefabRoot, holderName);
            ClearChildren(holder);
            holder.localPosition = Vector3.zero;
            holder.localRotation = Quaternion.identity;
            holder.localScale = Vector3.one * localScale;
            var inst = InstantiateFxUnpacked(fxPrefabPath, holder, holderName + "_Fx", Vector3.zero, Quaternion.identity, Vector3.one, fallbackMat, playOnAwake: loop);
            if (inst)
            {
                foreach (var ps in inst.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (!ps) continue;
                    var main = ps.main;
                    main.loop = loop;
                    main.playOnAwake = loop;
                }
            }
            holder.gameObject.SetActive(false);
            return holder.gameObject;
        }

        static void CreateShockwaveQuad(Transform parent, Material mat, float diameter)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "GroundShockwaveRing";
            // 保留旧资产的挂点。定向攻击由整条地带显示范围，关闭盘下圆形范围提示。
            quad.SetActive(false);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(diameter, diameter, 1f);
            var mr = quad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        static Transform CreateSealRingVisual(Transform parent, string name, Mesh ringMesh, Material mat, Vector3 localPos, Quaternion localRot, Vector3 localScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            if (ringMesh)
            {
                var meshGo = new GameObject("RingMesh");
                meshGo.transform.SetParent(go.transform, false);
                meshGo.transform.localPosition = Vector3.zero;
                meshGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                meshGo.transform.localScale = Vector3.one;
                meshGo.AddComponent<MeshFilter>().sharedMesh = ringMesh;
                var meshMr = meshGo.AddComponent<MeshRenderer>();
                meshMr.sharedMaterial = mat;
                meshMr.shadowCastingMode = ShadowCastingMode.Off;
                meshMr.receiveShadows = false;
                return go.transform;
            }
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.AddComponent<MeshFilter>().sharedMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            go.transform.localScale = new Vector3(localScale.x * 2f, 0.04f, localScale.z * 2f);
            Object.DestroyImmediate(tmp);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        static ParticleSystem AddSimpleLoopParticles(
            Transform parent,
            string name,
            Material mat,
            float startSpeed,
            float startSize,
            float rate,
            float radius,
            float lifetime,
            Color startColor,
            Color endColor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = lifetime;
            main.startSpeed = startSpeed;
            main.startSize = startSize;
            main.startColor = startColor;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 64;
            var em = ps.emission;
            em.rateOverTime = rate;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = BuildGradient(startColor, endColor);
            var pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            return ps;
        }

        static void EnsureCubeVisual(GameObject go, Material mat)
        {
            if (!go.GetComponent<MeshFilter>())
            {
                var tmpCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.AddComponent<MeshFilter>().sharedMesh = tmpCube.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(tmpCube);
            }
            if (go.TryGetComponent<Collider>(out var col))
                Object.DestroyImmediate(col);
            var mr = GetOrAdd<MeshRenderer>(go);
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        static Material EnsureShaderMaterial(string path, string shaderPath, System.Action<Material> configure)
        {
            EnsureDir(Path.GetDirectoryName(path));
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
            if (!shader)
                shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            configure?.Invoke(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Transform FindOrCreateUniqueChild(Transform prefabRoot, Transform desiredParent, string childName)
        {
            Transform found = null;
            var all = prefabRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i] || all[i].name != childName) continue;
                if (!found)
                    found = all[i];
                else
                    Object.DestroyImmediate(all[i].gameObject);
            }

            if (!found)
            {
                var go = new GameObject(childName);
                found = go.transform;
            }

            if (found.parent != desiredParent)
                found.SetParent(desiredParent, false);
            return found;
        }

        static T GetOrAdd<T>(GameObject go) where T : Component
        {
            var existing = go.GetComponent<T>();
            return existing ? existing : go.AddComponent<T>();
        }

        static void EnsureDir(string dir)
        {
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
        }

        static T EnsureAsset<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing) return existing;
            EnsureDir(Path.GetDirectoryName(path));
            var asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
