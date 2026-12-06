#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealLab;
using UnityEditor;
using UnityEngine;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>技能模块五大解耦支柱与历史遗留清理的确定性回归校验。</summary>
    public static class SkillsDecouplingChecks
    {
        const string ReportPath = "Logs/skills-decoupling-checks.txt";

        [MenuItem("NarutoVR/检查/技能模块解耦校验")]
        public static void RunBatch()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("请退出播放模式后运行技能模块解耦校验。");

            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, DateTimeOffset.Now.ToString("o") + "\n");

            int passed = 0;
            Check("支柱②：纯预制体护盾视觉（ShieldEffectDefinition + ShieldWristPulse.prefab + ShieldRuntimeEffect）", VerifyShieldPrefabVisuals, ref passed);
            Check("支柱④：SkillEffectDefinition.CanCommit 多态门控（BreathEffectDefinition 持续度力拦截）", VerifyEffectCanCommitPolymorphism, ref passed);
            Check("支柱①：SealProfile 特性旗标/教学图 + SkillDefinition.sealSequence SO 配方与延续匹配", VerifySealProfileAndSkillSequence, ref passed);
            Check("支柱③：RpgStageDefinition.EffectiveUnlockSkillIds 读取 SO 引用并移除死字段 legacyStages", VerifyRpgStageUnlockSkills, ref passed);
            Check("支柱⑤：ProjectileEffectDefinition/FireballCast 单路径 GripThrow 且无 ForwardPush 遗留", VerifyProjectileSinglePathCleanup, ref passed);
            Check("飞炎术 [律印, 规印] 先咒/迟到口令/同帧发弹与 PICO 换印容错回归", VerifyFeiyanSequenceAndLateVoice, ref passed);

            File.AppendAllText(ReportPath, $"PASS TOTAL={passed}\nPASS END\n");
            Debug.Log($"技能模块解耦校验通过：{passed} 项。报告：{ReportPath}");
        }

        static void Check(string name, Action body, ref int passed)
        {
            body();
            passed++;
            File.AppendAllText(ReportPath, "PASS " + name + "\n");
        }

        static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException("断言失败：" + message);
        }

        static void VerifyShieldPrefabVisuals()
        {
            var defType = typeof(ShieldEffectDefinition);
            Assert(defType.GetField(nameof(ShieldEffectDefinition.bodyPrefab)) != null, "缺少 bodyPrefab 字段");
            Assert(defType.GetField(nameof(ShieldEffectDefinition.visualPrefab)) != null, "缺少 visualPrefab 字段");
            Assert(defType.GetField(nameof(ShieldEffectDefinition.wristPulsePrefab)) != null, "缺少 wristPulsePrefab 字段");
            Assert(defType.GetField("material") == null &&
                   defType.GetField("bodyShieldMaterial") == null &&
                   defType.GetField("wristPulseMaterial") == null,
                "ShieldEffectDefinition 不应保留裸 Material 字段");

            var pulsePrefab = AssetDatabase.LoadAssetAtPath<MeshRenderer>("Assets/Prefabs/Skills/ShieldWristPulse.prefab");
            Assert(pulsePrefab != null && pulsePrefab.sharedMaterial != null,
                "ShieldWristPulse.prefab 必须有效且挂载材质");

            string[] shieldAssetPaths =
            {
                "Assets/ScriptableObjects/护盾效果配置/护体咒基础护盾.asset",
                "Assets/ScriptableObjects/护盾效果配置/衡印手势护盾.asset",
                "Assets/ScriptableObjects/护盾效果配置/衡印语音护盾.asset",
                "Assets/ScriptableObjects/护盾效果配置/规印与左手护盾共用护盾.asset",
                "Assets/ScriptableObjects/护盾效果配置/规印与护体咒共用护盾.asset",
                "Assets/ScriptableObjects/护盾效果配置/金刚护体强化护盾.asset"
            };
            foreach (string assetPath in shieldAssetPaths)
            {
                var def = AssetDatabase.LoadAssetAtPath<ShieldEffectDefinition>(assetPath);
                Assert(def != null, "缺失护盾资产：" + assetPath);
                Assert(def.bodyPrefab != null && def.visualPrefab != null && def.wristPulsePrefab != null,
                    $"护盾资产 {assetPath} 必须完整配置 bodyPrefab/visualPrefab/wristPulsePrefab");
                Assert(def.ValidateDefinition() == null, $"护盾资产 {assetPath} 校验失败");
            }

            var controllerGo = new GameObject("ShieldTestController");
            var bodyPrefabGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var wristVisualGo = new GameObject("WristVisualPrefab");
            try
            {
                var controller = controllerGo.AddComponent<SkillController>();
                var bodyRenderer = bodyPrefabGo.GetComponent<MeshRenderer>();
                var runtime = controller.ShieldRuntime;

                runtime.Present("测试护盾", 80f, 5f, false, 0.5f, wristVisualGo, bodyRenderer, pulsePrefab, 10.0);
                Assert(runtime.BodyShield != null, "ShieldRuntimeEffect 应直接实例化 bodyPrefab");
                Assert(runtime.BuffObject != null, "ShieldRuntimeEffect 应直接实例化 visualPrefab");
                Assert(runtime.IsPulsePlaying, "ShieldRuntimeEffect 应通过 wristPulsePrefab 启动 ShieldWristPulse");

                runtime.Cancel();
                Assert(runtime.BodyShield == null && runtime.BuffObject == null && !runtime.IsPulsePlaying,
                    "ShieldRuntimeEffect.Cancel 应彻底清理全部护盾视觉");
            }
            finally
            {
                Obj.DestroyImmediate(controllerGo);
                Obj.DestroyImmediate(bodyPrefabGo);
                Obj.DestroyImmediate(wristVisualGo);
            }
        }

        static void VerifyEffectCanCommitPolymorphism()
        {
            var shield = ScriptableObject.CreateInstance<ShieldEffectDefinition>();
            var breath = ScriptableObject.CreateInstance<BreathEffectDefinition>();
            var breathSkill = ScriptableObject.CreateInstance<SkillDefinition>();
            var controllerGo = new GameObject("BreathCommitController");
            var headGo = new GameObject("Head");
            var flamePrefab = new GameObject("FlamePrefab");

            try
            {
                var lowManaPlayer = new RpgPlayerState();
                lowManaPlayer.Respawn(100f, 5f, 0.0);

                Assert(shield.CanCommit(lowManaPlayer, 5f, out _), "默认 SkillEffectDefinition.CanCommit 应放行");

                breath.mode = BreathCastMode.Sustained;
                breath.visualPrefab = flamePrefab;
                breath.manaPerSecond = 10f;
                Assert(!breath.CanCommit(lowManaPlayer, 5f, out string lowReason) && lowReason == "当前无法开始持续消耗度力",
                    "Sustained BreathEffectDefinition 在 Mana <= manaCost 时必须拦截");

                lowManaPlayer.Respawn(100f, 20f, 0.0);
                Assert(breath.CanCommit(lowManaPlayer, 5f, out _), "Sustained BreathEffectDefinition 在 Mana > manaCost 且 CanSustain 时应放行");

                // 验证 SkillController.CommitCast 走多态 CanCommit
                breathSkill.skillId = "breath.test";
                breathSkill.displayName = "龙火测试";
                breathSkill.triggerMode = SkillTriggerMode.VoiceOnly;
                breathSkill.phrase = "火遁测试";
                breathSkill.manaCost = 5f;
                breathSkill.effectDefinition = breath;

                var controller = controllerGo.AddComponent<SkillController>();
                controller.head = headGo.transform;
                var depleted = new RpgPlayerState();
                depleted.Respawn(100f, 5f, 0.0);

                var castResult = controller.CommitCast(breathSkill, depleted, "req.breath.test", 5f, 0.0, null);
                Assert(!castResult.Confirmed && castResult.Failure == SkillCastFailure.InsufficientMana &&
                       castResult.Detail == "当前无法开始持续消耗度力",
                    "CommitCast 必须通过 definition.CanCommit 拦截并透传原因");
            }
            finally
            {
                Obj.DestroyImmediate(controllerGo);
                Obj.DestroyImmediate(headGo);
                Obj.DestroyImmediate(flamePrefab);
                Obj.DestroyImmediate(breathSkill);
                Obj.DestroyImmediate(breath);
                Obj.DestroyImmediate(shield);
            }
        }

        static void VerifySealProfileAndSkillSequence()
        {
            string[] sealPaths =
            {
                "Assets/ScriptableObjects/手印识别配置/准印.asset",
                "Assets/ScriptableObjects/手印识别配置/律印.asset",
                "Assets/ScriptableObjects/手印识别配置/矩印.asset",
                "Assets/ScriptableObjects/手印识别配置/绳印.asset",
                "Assets/ScriptableObjects/手印识别配置/衡印.asset",
                "Assets/ScriptableObjects/手印识别配置/规印.asset"
            };
            SealProfile lvProfile = null;
            SealProfile guiProfile = null;
            foreach (string path in sealPaths)
            {
                var p = AssetDatabase.LoadAssetAtPath<SealProfile>(path);
                Assert(p != null, "缺失手印配置：" + path);
                Assert(p.teachingSprite != null, $"手印 {path} 必须配置 teachingSprite");
                if (path.EndsWith("律印.asset", StringComparison.Ordinal))
                {
                    lvProfile = p;
                    Assert(p.extendedPoseContinuation, "律印.asset 必须开启 extendedPoseContinuation");
                }
                else
                {
                    Assert(!p.extendedPoseContinuation, $"非律印模板 {path} 不应开启 extendedPoseContinuation");
                }

                if (path.EndsWith("衡印.asset", StringComparison.Ordinal))
                    Assert(p.enableDiagnosticProbe, "衡印.asset 必须开启 enableDiagnosticProbe");
                else
                    Assert(!p.enableDiagnosticProbe, $"非衡印模板 {path} 不应开启 enableDiagnosticProbe");

                if (path.EndsWith("规印.asset", StringComparison.Ordinal))
                    guiProfile = p;
            }

            // 验证 SkillDefinition 使用 sealSequence SO 引用，且不再有旧字符串配方字段
            var skillType = typeof(SkillDefinition);
            Assert(skillType.GetField(nameof(SkillDefinition.sealSequence)) != null, "缺少 SkillDefinition.sealSequence 字段");
            Assert(skillType.GetField("sealName") == null && skillType.GetField("followingSeals") == null,
                "SkillDefinition 不应保留旧字符串 sealName/followingSeals 字段");

            var feiyan = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/ScriptableObjects/技能定义配置/飞炎术.asset");
            Assert(feiyan != null && feiyan.GetSealProfiles().SequenceEqual(new[] { lvProfile, guiProfile }),
                "飞炎术.asset 的 sealSequence 应为 [律印, 规印]");
            Assert(feiyan.GetSealSequence().SequenceEqual(new[] { "律印", "规印" }),
                "GetSealSequence 应从 sealSequence SO 派生手印名称序列");

            // 组合 SkillMatchEngine 端到端配方构建
            var engine = new SkillMatchEngine(new[] { feiyan });
            Assert(engine.ActiveRecipes.Count == 1 && engine.ActiveRecipes[0].Seals.SequenceEqual(new[] { "律印", "规印" }),
                "SkillMatchEngine 应正确构建 SO 配方序列");

            // 验证 SealPoseContinuation 根据 extendedPoseContinuation 决定长短窗口
            var continuation = new SealPoseContinuation(maximumAgeSeconds: 0.24, nonLawMaximumAgeSeconds: 0.15);
            var frame = BuildConsistentSealFrame(10.0);
            continuation.Remember(lvProfile, frame, 10.0);
            Assert(continuation.Matches(lvProfile, BuildConsistentSealFrame(10.20), 10.20, 10.20),
                "extendedPoseContinuation=true 在 0.20s 内应延续有效");

            continuation.Remember(guiProfile, BuildConsistentSealFrame(20.0), 20.0);
            Assert(!continuation.Matches(guiProfile, BuildConsistentSealFrame(20.20), 20.20, 20.20),
                "extendedPoseContinuation=false 在 0.20s（>0.15s）后必须过期");
        }

        static void VerifyRpgStageUnlockSkills()
        {
            var trial = AssetDatabase.LoadAssetAtPath<RpgStageDefinition>("Assets/ScriptableObjects/关卡阶段配置/阶段_trial.01.asset");
            var gate = AssetDatabase.LoadAssetAtPath<RpgStageDefinition>("Assets/ScriptableObjects/关卡阶段配置/首章/GATE_CHECK.asset");
            Assert(trial != null && trial.unlockSkills != null && trial.unlockSkills.Length > 0,
                "阶段_trial.01.asset 必须配置 unlockSkills SO 引用");
            Assert(gate != null && gate.unlockSkills != null && gate.unlockSkills.Length > 0,
                "GATE_CHECK.asset 必须配置 unlockSkills SO 引用");
            Assert(trial.EffectiveUnlockSkillIds.Contains("buff.zi") && trial.EffectiveUnlockSkillIds.Contains("buff.voice"),
                "阶段_trial.01.EffectiveUnlockSkillIds 应包含规印加持与护体咒加持 ID");
            Assert(gate.EffectiveUnlockSkillIds.Contains("fireball") && gate.EffectiveUnlockSkillIds.Contains("buff.zi"),
                "GATE_CHECK.EffectiveUnlockSkillIds 应包含火球术与规印加持 ID");

            var stage = ScriptableObject.CreateInstance<RpgStageDefinition>();
            var skill = ScriptableObject.CreateInstance<SkillDefinition>();
            try
            {
                skill.skillId = "skill.so.only";
                stage.unlockSkills = new[] { skill };
                stage.unlockSkillIds = new[] { "skill.so.only", "skill.legacy.extra" };
                Assert(stage.EffectiveUnlockSkillIds.SequenceEqual(new[] { "skill.so.only", "skill.legacy.extra" }),
                    "EffectiveUnlockSkillIds 应合并并去重 SO 与旧 ID");
            }
            finally
            {
                Obj.DestroyImmediate(stage);
                Obj.DestroyImmediate(skill);
            }

            Assert(typeof(LinearRpgController).GetField("legacyStages", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) == null &&
                   typeof(LinearRpgController).GetField("legacyCheckpoints", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) == null,
                "LinearRpgController 应已移除死字段 legacyStages 与 legacyCheckpoints");
        }

        static void VerifyProjectileSinglePathCleanup()
        {
            var projType = typeof(ProjectileEffectDefinition);
            Assert(projType.GetField("trackingLossGrace") == null &&
                   projType.GetField("releaseMode") == null &&
                   projType.GetField("pushDistance") == null &&
                   projType.GetField("pushMinimumSeconds") == null &&
                   projType.GetField("pushMaximumSeconds") == null,
                "ProjectileEffectDefinition 不应保留旧 ForwardPush 字段");

            var controllerType = typeof(SkillController);
            Assert(controllerType.GetProperty("IsForwardPush") == null &&
                   controllerType.GetMethod("TrackPush", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) == null,
                "SkillController 不应保留 IsForwardPush/TrackPush 遗留代码");

            var fireballProj = AssetDatabase.LoadAssetAtPath<ProjectileEffectDefinition>("Assets/ScriptableObjects/投射物效果配置/火球术投射物.asset");
            Assert(fireballProj != null && fireballProj.ValidateDefinition() == null,
                "火球术投射物.asset 应加载正常且通过单路径校验");
        }

        static void VerifyFeiyanSequenceAndLateVoice()
        {
            using (var f = new BreathSkillChecks.Fixture("breath.burst"))
            {
                f.HandOffset = Vector3.right * .25f;
                f.Sample(3, seal: false);
                f.Speak();
                f.Sample(10, near: false);
                var ember = f.Head.Find("飞炎掌心火种(Clone)");
                Assert(ember && ember.gameObject.activeInHierarchy && f.Effects.LaunchCount == 0,
                    "飞炎先咒后律印应只蓄掌上火苗");
                f.Sample(8, near: false, seal: false);
                f.ReleaseSeal = true;
                f.Sample(16, near: false, seal: false);
                Assert(f.Effects.LaunchCount == 1 && f.LastActivated == "breath.burst" &&
                    (!ember || !ember.gameObject.activeSelf),
                    "飞炎先咒后律印→规印应正常发球并收掉火苗");
            }
            using (var f = new BreathSkillChecks.Fixture("breath.burst"))
            {
                f.HandOffset = Vector3.right * .25f;
                f.Sample(10, near: false);
                f.Sample(8, near: false, seal: false);
                f.ReleaseSeal = true;
                f.Sample(10, near: false, seal: false);
                f.Speak();
                f.Sample(1, near: false, seal: false);
                Assert(f.Effects.LaunchCount == 1 && f.LastActivated == "breath.burst",
                    "飞炎先结律印→规印再迟到念咒应绕过蓄火前置限制正常发球");
            }
            using (var f = new BreathSkillChecks.Fixture("breath.burst"))
            {
                f.HandOffset = Vector3.right * .25f;
                f.Sample(10, near: false);
                f.Sample(8, near: false, seal: false);
                f.ReleaseSeal = true;
                f.Sample(3, near: false, seal: false);
                f.Speak();
                f.Sample(1, near: false, seal: false);
                Assert(f.Effects.LaunchCount == 1 && f.LastActivated == "breath.burst",
                    "飞炎律印后同帧完成口令与规印应正常发球");
            }

            var buffZi = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/ScriptableObjects/技能定义配置/规印加持.asset");
            var feiyan = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/ScriptableObjects/技能定义配置/飞炎术.asset");
            var lv = AssetDatabase.LoadAssetAtPath<SealProfile>("Assets/ScriptableObjects/手印识别配置/律印.asset");
            var gui = AssetDatabase.LoadAssetAtPath<SealProfile>("Assets/ScriptableObjects/手印识别配置/规印.asset");
            Assert(buffZi && feiyan && lv && gui, "缺失飞炎术/规印加持或律印/规印资产");

            var engine = new SkillMatchEngine(new[] { buffZi, feiyan });
            var activated = new List<string>();
            engine.TryActivate = skill => { activated.Add(skill.skillId); return true; };

            double t = 10.0;
            int version = 0;
            void Step(bool lvMatch, bool guiMatch, bool valid = true, double dt = 0.025)
            {
                t += dt;
                ++version;
                engine.Tick(t);
                var frame = BuildConsistentSealFrame(t);
                frame.left.version = version;
                frame.right.version = version;
                if (!valid)
                {
                    frame.left.tracked = false;
                    frame.right.tracked = false;
                }
                var scores = new[]
                {
                    new SealScore
                    {
                        profile = lv,
                        score = lvMatch ? 0.95f : 0f,
                        coverage = 1f,
                        passes = lvMatch,
                        picoApplied = true,
                        picoMinimumCoverage = 0.58f,
                        picoReleaseMargin = 0.015f,
                        holdSeconds = 0.07f
                    },
                    new SealScore
                    {
                        profile = gui,
                        score = guiMatch ? 0.95f : 0f,
                        coverage = 1f,
                        passes = guiMatch,
                        picoApplied = true,
                        picoMinimumCoverage = 0.78f,
                        picoReleaseMargin = 0.015f,
                        holdSeconds = 0.10f
                    }
                };
                engine.Observe(frame, scores);
            }

            // 未提前念咒时，先结律印，经过 0.13s PICO 换印追踪闪烁（>0.12s 普通间隔且 <0.15s 宽限），再结规印并迟到念飞炎术。
            Step(true, false);
            Step(true, false, dt: 0.08);
            Assert(engine.NextSeal("breath.burst") == "规印", "律印确认后下一印应推进为规印");
            Step(false, false, valid: false, dt: 0.065);
            Step(false, false, valid: true, dt: 0.065);
            Assert(engine.NextSeal("breath.burst") == "规印", "PICO 未念咒换印短时闪烁不应清空已结律印");
            for (int i = 0; i < 12; i++) Step(false, true, dt: 0.025);
            Assert(activated.Contains("buff.zi"), "单独先落规印仍可触发规印加持");
            t += 0.025;
            engine.Tick(t);
            engine.Voice("飞炎术", t, t);
            Assert(activated.Contains("breath.burst"),
                "规印加持消费单印后，已完成的 [律印, 规印] 证据仍应响应迟到口令飞炎术");
        }

        static SealFrame BuildConsistentSealFrame(double time)
        {
            var left = new HandSnapshot { connected = true, tracked = true, fresh = true, observedAt = time };
            var right = new HandSnapshot { connected = true, tracked = true, fresh = true, observedAt = time };
            SetJoint(left, 1, Vector3.zero, Quaternion.identity);
            SetJoint(right, 1, new Vector3(0.08f, 0f, 0f), Quaternion.identity);
            int[] tips = { 5, 10, 15, 20, 25 };
            for (int i = 0; i < tips.Length; i++)
            {
                SetJoint(left, tips[i], new Vector3(0.02f, 0.08f, 0.01f * i), Quaternion.identity);
                SetJoint(right, tips[i], new Vector3(0.06f, 0.08f, 0.01f * i), Quaternion.identity);
            }
            return new SealFrame { left = left, right = right, time = time };
        }

        static void SetJoint(HandSnapshot hand, int index, Vector3 pos, Quaternion rot)
        {
            hand.jointValid[index] = true;
            hand.joints[index] = new Pose(pos, rot);
        }
    }
}
#endif
