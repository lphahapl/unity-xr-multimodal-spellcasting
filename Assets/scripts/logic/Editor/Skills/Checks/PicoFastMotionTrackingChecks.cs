#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealLab;
using Oculus.Interaction.Input;
using UnityEditor;
using UnityEngine;
using Lab = NarutoVR.SealLab.SealLab;
using Object = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>
    /// Regression checks for PICO 60-90Hz beat-frequency fix, HeadTurnAndFovGuard,
    /// ThunderSword ballistic hold / Bridge Swing / estimated swing unlock, and catalog capacities.
    /// </summary>
    public static class PicoFastMotionTrackingChecks
    {
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        [MenuItem("Tools/NarutoVR/运行PICO快挥与转身抗丢追检查")]
        public static void Menu()
        {
            int count = Run();
            Debug.Log($"[PicoFastMotionTrackingChecks] ALL {count} CHECKS PASSED.");
        }

        public static int Run()
        {
            if (Application.isPlaying) throw new InvalidOperationException("请在编辑模式运行 PicoFastMotionTrackingChecks。");
            int passed = 0;
            CheckSealLabSampleCadence(); passed++;
            CheckHeadTurnAndFovGuard(); passed++;
            CheckProductionSwordAndCatalogAssets(); passed++;
            CheckThunderSwordBallisticBridgeAndEstimated(); passed++;
            Debug.Log($"[PicoFastMotionTrackingChecks] PASS: {passed} suites.");
            return passed;
        }

        static void CheckSealLabSampleCadence()
        {
            // 1. 72Hz render loop with rate=90 -> must sample every frame (0 halving to 36Hz)
            int samples72At90 = SimulateCadence(144, 1.0 / 72.0, 90, 0.0);
            Require(samples72At90 == 144, $"72Hz 渲染 + 90Hz 目标采样应 100% 采样，实际 {samples72At90}/144");

            // 2. 90Hz with +/-1ms jitter + rate=90 -> must stay >= 95% (never collapse to 45Hz)
            int samples90WithJitter = SimulateCadence(180, 1.0 / 90.0, 90, 0.001);
            Require(samples90WithJitter >= 171, $"90Hz 抖动帧 + 90Hz 目标不应降频至半频，实际 {samples90WithJitter}/180");

            // 3. 72Hz non-PICO + rate=60 -> Bresenham accumulator must yield ~60Hz (~120/144), not 36Hz (72/144)
            int samples72At60 = SimulateCadence(144, 1.0 / 72.0, 60, 0.0);
            Require(samples72At60 >= 115 && samples72At60 <= 125, $"72Hz 渲染 + 60Hz 上限应维持约 60Hz (115~125/144)，实际 {samples72At60}/144");
        }

        static int SimulateCadence(int frames, double baseDt, int rate, double jitter)
        {
            double period = 1.0 / rate;
            double now = 1.0;
            double nextSample = 0.0;
            int count = 0;
            for (int i = 0; i < frames; i++)
            {
                double dt = baseDt + (jitter > 0 ? ((i % 2 == 0) ? jitter : -jitter) : 0.0);
                now += dt;
                if (Lab.ShouldSampleAt(now, nextSample, period, dt))
                {
                    nextSample = Lab.AdvanceNextSample(now, nextSample, period);
                    count++;
                }
            }
            return count;
        }

        static void CheckHeadTurnAndFovGuard()
        {
            var guard = new HeadTurnAndFovGuard();
            double t = 10.0;
            // Fast 180 deg/s yaw turn
            for (int i = 0; i <= 10; i++)
            {
                float yaw = i * 3.6f; // 0.02s step -> 180 deg/s
                guard.UpdateHead(Vector3.zero, Quaternion.Euler(0f, yaw, 0f), t + i * 0.02);
            }
            Require(guard.IsFastTurning(t + 0.20), "180°/s 快速转头必须触发 IsFastTurning");
            for (int i = 11; i <= 18; i++)
                guard.UpdateHead(Vector3.zero, Quaternion.Euler(0f, 36f, 0f), t + i * 0.02);
            Require(guard.IsFastTurning(t + 0.36), "转头结束后 0.25s 拖尾期必须保持保护");
            for (int i = 19; i <= 32; i++)
                guard.UpdateHead(Vector3.zero, Quaternion.Euler(0f, 36f, 0f), t + i * 0.02);
            Require(!guard.IsFastTurning(t + 0.65), "超过拖尾缓冲后应退出快速转头保护");

            guard.Reset();
            guard.UpdateHead(new Vector3(0f, 1.6f, 0f), Quaternion.identity, 20.0);
            // Right hand at ~55 deg azimuth (x=0.57, z=0.40) -> edge
            guard.ObserveHand(false, new Vector3(0.57f, 1.4f, 0.40f), 20.0);
            Require(guard.IsHandNearFovEdge(false, 20.0), "55° 方位角必须识别为右手视锥边缘");
            Require(guard.IsTurnOrEdgeProtected(false, 20.30), "视锥边缘记忆应维持至 0.40s");
            Require(!guard.IsHandNearFovEdge(false, 20.45), "超过 0.40s 后右手边缘记忆应过期");

            Require(guard.TryComputeParkPosition(false, out var parkPos), "已观测头姿必须能计算右腰停靠位");
            Vector3 rel = parkPos - new Vector3(0f, 1.6f, 0f);
            Require(Mathf.Abs(rel.x - 0.28f) < 0.01f && Mathf.Abs(rel.y + 0.30f) < 0.01f && Mathf.Abs(rel.z - 0.25f) < 0.01f,
                $"腰侧安全停靠位偏差过大: {rel}");
        }

        static void CheckProductionSwordAndCatalogAssets()
        {
            var swordDef = AssetDatabase.LoadAssetAtPath<ThunderSwordEffectDefinition>(
                "Assets/ScriptableObjects/雷光剑配置/雷光剑效果.asset");
            Require(swordDef != null, "缺少 雷光剑效果.asset");
            Require(swordDef.ValidateDefinition() == null, $"雷光剑效果.asset 校验失败: {swordDef.ValidateDefinition()}");
            Require(Mathf.Approximately(swordDef.picoGripGrace, 0.15f), $"picoGripGrace 应为 0.15s，实际 {swordDef.picoGripGrace}");
            Require(Mathf.Approximately(swordDef.minSwingSpeed, 1.35f), $"minSwingSpeed 应为 1.35 m/s，实际 {swordDef.minSwingSpeed}");
            Require(Mathf.Approximately(swordDef.trackingHideDelay, 0.45f), $"trackingHideDelay 应为 0.45s，实际 {swordDef.trackingHideDelay}");
            Require(Mathf.Approximately(swordDef.ballisticHoldSeconds, 0.14f), $"ballisticHoldSeconds 应为 0.14s，实际 {swordDef.ballisticHoldSeconds}");

            var catalog = AssetDatabase.LoadAssetAtPath<SkillCatalog>("Assets/ScriptableObjects/技能目录配置/线性训练场技能目录.asset");
            Require(catalog != null && catalog.matching != null, "缺少 线性训练场技能目录.asset");
            Require(catalog.matching.capacity >= Math.Ceiling(catalog.matching.historySeconds * 90.0) + 2,
                $"线性训练场技能目录 capacity={catalog.matching.capacity} 不足 90Hz");

            var manifest = AssetDatabase.LoadAssetAtPath<SkillResourceManifest>("Assets/ScriptableObjects/技能目录配置/首章技能资源清单.asset");
            Require(manifest != null && manifest.matching != null, "缺少 首章技能资源清单.asset");
            Require(manifest.matching.capacity >= Math.Ceiling(manifest.matching.historySeconds * 90.0) + 2,
                $"首章技能资源清单 capacity={manifest.matching.capacity} 不足 90Hz");
        }

        static void CheckThunderSwordBallisticBridgeAndEstimated()
        {
            var prodSwordSkill = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/ScriptableObjects/雷光剑配置/雷光剑.asset");
            var prodSwordDef = AssetDatabase.LoadAssetAtPath<ThunderSwordEffectDefinition>("Assets/ScriptableObjects/雷光剑配置/雷光剑效果.asset");
            Require(prodSwordSkill != null && prodSwordDef != null, "正式雷光剑资产缺失");

            // Case A: 210ms tracking dropout (> sampleGap 0.18s, <= BridgeSwingMaxGap 0.25s) during fast swing:
            // ballistic hold keeps sword active through 0.14s, then Bridge Swing recovers and fires a wave,
            // and follow-up estimated (wrist-only) swing also fires cleanly.
            using (var f = new SwordFixture(prodSwordSkill, prodSwordDef))
            {
                double t = 100.0;
                f.SetHand(t, new Vector3(0.35f, 1.35f, 0.35f), Quaternion.identity, fullPalm: true);
                Require(f.CastSword(t), "应能用正式雷光剑参数召唤雷光剑");

                // Initial draw honors rearmDelay (0.12s); advance past it with steady hold
                t = 100.20;
                f.Step(t, new Vector3(0.35f, 1.35f, 0.35f), Quaternion.identity, fullPalm: true);

                // Accelerate wrist across 3 clear frames (moving right -> left)
                t = 100.22; f.Step(t, new Vector3(0.28f, 1.35f, 0.40f), Quaternion.Euler(0, -10f, 0), fullPalm: true);
                t = 100.24; f.Step(t, new Vector3(0.18f, 1.35f, 0.43f), Quaternion.Euler(0, -25f, 0), fullPalm: true);
                t = 100.26; f.Step(t, new Vector3(0.06f, 1.35f, 0.45f), Quaternion.Euler(0, -40f, 0), fullPalm: true);
                Require(f.SwordSwingNumber == 0 && f.SwordWaveCount == 0, "加速初段尚未跨越全程，暂未发波");

                // 210ms total optical dropout (> sampleGap 0.18s -> triggers Bridge Swing gap path!):
                // through 0.14s ballistic hold, sword MUST remain active (NOT reset/hidden)
                for (double dt = 0.02; dt <= 0.141; dt += 0.02)
                {
                    f.StepUnavailable(100.26 + dt);
                    Require(f.SwordObject != null && f.SwordObject.activeSelf, $"丢追 {dt * 1000:F0}ms 时雷光剑必须通过阻尼外推保持激活");
                }
                for (double dt = 0.16; dt <= 0.201; dt += 0.02)
                    f.StepUnavailable(100.26 + dt);

                // Recover at swing end across 210ms gap (100.26 -> 100.47): TryBridgeSwing MUST fire wave #1!
                t = 100.47;
                f.Step(t, new Vector3(-0.32f, 1.35f, 0.45f), Quaternion.Euler(0, -75f, 0), fullPalm: true);
                Require(f.SwordSwingNumber >= 1 && f.SwordWaveCount >= 1,
                    $"210ms 丢追恢复后 Bridge Swing 必须补发出波，当前 swing={f.SwordSwingNumber}, waves={f.SwordWaveCount}");

                // Wait past waveInterval (0.85s -> 101.32), settle slowly to clear needsRearm & refresh lastLocalPalmAt
                t = 101.33; f.Step(t, new Vector3(-0.32f, 1.35f, 0.45f), Quaternion.Euler(0, -75f, 0), fullPalm: true);
                t = 101.35; f.Step(t, new Vector3(-0.32f, 1.35f, 0.45f), Quaternion.Euler(0, -75f, 0), fullPalm: true);
                // Re-acquire as estimated (wrist only, fingers blurred!) and finish return swing within GripGrace (0.15s)
                t = 101.38; f.Step(t, new Vector3(-0.18f, 1.35f, 0.43f), Quaternion.Euler(0, -30f, 0), fullPalm: false);
                t = 101.42; f.Step(t, new Vector3(0.05f, 1.35f, 0.45f), Quaternion.Euler(0, 15f, 0), fullPalm: false);
                t = 101.46; f.Step(t, new Vector3(0.32f, 1.35f, 0.42f), Quaternion.Euler(0, 55f, 0), fullPalm: false);
                t = 101.49; f.Step(t, new Vector3(0.45f, 1.35f, 0.38f), Quaternion.Euler(0, 75f, 0), fullPalm: false);
                Require(f.SwordSwingNumber >= 2 && f.SwordWaveCount >= 2,
                    $"estimated（仅腕骨）高速回斩也必须成功出波，当前 swing={f.SwordSwingNumber}, waves={f.SwordWaveCount}");
            }

            // Case B: Snap-turn (rigJump > 25 deg) during dropout MUST NOT falsely fire via Bridge Swing
            using (var f = new SwordFixture(prodSwordSkill, prodSwordDef))
            {
                double t = 200.0;
                f.SetHand(t, new Vector3(0.35f, 1.35f, 0.35f), Quaternion.identity, fullPalm: true);
                Require(f.CastSword(t), "RigJump 保护夹具召唤失败");
                t = 200.20; f.Step(t, new Vector3(0.35f, 1.35f, 0.35f), Quaternion.identity, fullPalm: true);
                t = 200.22; f.Step(t, new Vector3(0.25f, 1.35f, 0.40f), Quaternion.identity, fullPalm: true);
                t = 200.24; f.Step(t, new Vector3(0.15f, 1.35f, 0.43f), Quaternion.identity, fullPalm: true);
                f.RotatePlayerRoot(Quaternion.Euler(0f, 60f, 0f));
                t = 200.45; f.Step(t, new Vector3(-0.25f, 1.35f, 0.43f), Quaternion.Euler(0, -60f, 0), fullPalm: true);
                Require(f.SwordSwingNumber == 0 && f.SwordWaveCount == 0,
                    $"玩家根节点发生 60° 转身跳变时 Bridge Swing 绝对不能误出波，实际 swing={f.SwordSwingNumber}, waves={f.SwordWaveCount}");
            }
        }

        sealed class SwordFixture : IDisposable
        {
            readonly List<Object> owned = new();
            readonly GameObject root, headGo, swordPrefab, wavePrefab, lightningPrefab;
            readonly Lab lab;
            public readonly SkillController Effects;
            readonly SkillDefinition skill;
            readonly ThunderSwordEffectDefinition def;
            double now;

            public SwordFixture(SkillDefinition sourceSkill, ThunderSwordEffectDefinition sourceDef)
            {
                root = Own(new GameObject("PicoFastMotionSwordCheck_Root"));
                root.transform.position = new Vector3(450f, 120f, 120f);
                headGo = Own(new GameObject("Head"));
                headGo.transform.SetParent(root.transform, false);
                headGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);

                lab = root.AddComponent<Lab>();
                lab.recordingOrigin = root.transform;

                swordPrefab = Own(new GameObject("CheckSwordPrefab"));
                swordPrefab.SetActive(false);
                wavePrefab = Own(new GameObject("CheckWavePrefab"));
                wavePrefab.SetActive(false);
                lightningPrefab = Own(new GameObject("CheckLightningPrefab"));
                lightningPrefab.SetActive(false);

                def = Own(Object.Instantiate(sourceDef));
                def.swordPrefab = swordPrefab;
                def.wavePrefab = wavePrefab;
                def.lightningPrefab = lightningPrefab;
                def.slashPrefab = null;
                def.impactPrefab = null;
                def.surfaceMark = null;
                def.showWavePreview = false;

                skill = Own(Object.Instantiate(sourceSkill));
                skill.effectDefinition = def;
                skill.cooldownSeconds = 0f;
                skill.durationSeconds = 30f;

                Effects = root.AddComponent<SkillController>();
                Effects.lab = lab;
                Effects.head = headGo.transform;
                Effects.playerRoot = root.transform;
                Effects.GameClock = () => now;
                Effects.HandInputClock = () => now;
            }

            T Own<T>(T value) where T : Object { owned.Add(value); return value; }

            public GameObject SwordObject
            {
                get
                {
                    var rightEffect = typeof(SkillController).GetField("rightHandEffect", PrivateInstance)?.GetValue(Effects);
                    if (rightEffect == null) return null;
                    return rightEffect.GetType().GetField("sword", PrivateInstance)?.GetValue(rightEffect) as GameObject;
                }
            }

            public int SwordSwingNumber
            {
                get
                {
                    var rightEffect = typeof(SkillController).GetField("rightHandEffect", PrivateInstance)?.GetValue(Effects);
                    if (rightEffect == null) return 0;
                    var val = rightEffect.GetType().GetField("swingNumber", PrivateInstance)?.GetValue(rightEffect);
                    return val is int n ? n : 0;
                }
            }

            public int SwordWaveCount
            {
                get
                {
                    var rightEffect = typeof(SkillController).GetField("rightHandEffect", PrivateInstance)?.GetValue(Effects);
                    if (rightEffect == null) return 0;
                    var waves = rightEffect.GetType().GetField("waves", PrivateInstance)?.GetValue(rightEffect) as List<SkillProjectile>;
                    return waves?.Count ?? 0;
                }
            }

            public void RotatePlayerRoot(Quaternion rot) => root.transform.rotation = rot;

            public void SetHand(double stamp, Vector3 localWristPos, Quaternion localWristRot, bool fullPalm)
            {
                now = stamp;
                var frame = new SealFrame { time = stamp };
                var right = frame.right;
                right.connected = right.tracked = right.fresh = true;
                right.observedAt = stamp;
                right.highConfidence = fullPalm;

                void Put(HandJointId id, Vector3 pos, Quaternion rot)
                {
                    int idx = (int)id;
                    right.jointValid[idx] = true;
                    right.joints[idx] = new Pose(pos, rot);
                }

                Put(HandJointId.HandWristRoot, localWristPos, localWristRot);
                if (fullPalm)
                {
                    Vector3 center = localWristPos + localWristRot * new Vector3(0f, 0f, 0.08f);
                    Vector3 index = localWristPos + localWristRot * new Vector3(-0.04f, 0f, 0.10f);
                    Vector3 pinky = localWristPos + localWristRot * new Vector3(0.04f, 0f, 0.10f);
                    Put(HandJointId.HandPalm, center, localWristRot);
                    Put(HandJointId.HandIndex1, index, localWristRot);
                    Put(HandJointId.HandPinky1, pinky, localWristRot);
                }

                typeof(Lab).GetProperty("Frame").SetValue(lab, frame);
            }

            public bool CastSword(double stamp)
            {
                now = stamp;
                return Effects.TryCast(skill);
            }

            public void Step(double stamp, Vector3 localWristPos, Quaternion localWristRot, bool fullPalm)
            {
                SetHand(stamp, localWristPos, localWristRot, fullPalm);
                typeof(SkillController).GetMethod("LateUpdate", PrivateInstance)?.Invoke(Effects, null);
            }

            public void StepUnavailable(double stamp)
            {
                now = stamp;
                var frame = new SealFrame { time = stamp };
                frame.right.connected = true;
                frame.right.tracked = false;
                frame.right.fresh = false;
                frame.right.observedAt = stamp;
                typeof(Lab).GetProperty("Frame").SetValue(lab, frame);
                typeof(SkillController).GetMethod("LateUpdate", PrivateInstance)?.Invoke(Effects, null);
            }

            public void Dispose()
            {
                Effects.CancelUnreleased();
                for (int i = owned.Count - 1; i >= 0; i--)
                    if (owned[i]) Object.DestroyImmediate(owned[i]);
            }
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception("[PicoFastMotionTrackingChecks] " + message);
        }
    }
}
#endif
