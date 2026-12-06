#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.TimeScale;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>局部时间缩放系统（ITimeScalable + TimeManager）与首批接入组件自动化校验。</summary>
    public static class TimeScaleChecks
    {
        const string ReportPath = "Logs/time-scale-checks.txt";

        sealed class StubScalable : ITimeScalable, ITimeScalableSceneProvider
        {
            public Scene Scene { get; set; }
            public TimeScaleTargetMask TimeTargetCategory { get; set; }
            public float TimeFix { get; private set; } = 1f;
            public TimeScaleCategory ActiveTimeCategory { get; private set; } = TimeScaleCategory.None;
            public object ActiveTimeSource { get; private set; }
            public int ApplyCount { get; private set; }
            public Scene TimeTargetScene => Scene;

            public void ApplyTimeScale(in TimeScaleSnapshot snapshot)
            {
                TimeFix = snapshot.Scale;
                ActiveTimeCategory = snapshot.Category;
                ActiveTimeSource = snapshot.Source;
                ApplyCount++;
            }

            public void RegisterToTimeManager() => TimeManager.Instance?.Register(this);

            public void UnregisterFromTimeManager()
            {
                if (TimeManager.HasInstance) TimeManager.Instance.Unregister(this);
                else ApplyTimeScale(TimeScaleSnapshot.Normal);
            }
        }

        [MenuItem("Tools/NarutoVR/系统检查/运行局部时间缩放检查")]
        public static void RunBatch()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("请退出播放模式后运行局部时间缩放检查。");

            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, DateTimeOffset.Now.ToString("o") + "\n");

            int passed = 0;
            try
            {
                Check("新注册实体自动继承已生效局部时间倍率，玩家与全局 Time.timeScale 保持 1.0",
                    VerifyRegistrationAndImmediateInheritance, ref passed);
                Check("高优先级抢占后取消或超时时按剩余活跃请求平滑回退，最后恢复 1.0",
                    VerifyPriorityPreemptionAndTimedFallback, ref passed);
                Check("ByCategoryPriority / TakeMinScale / IgnoreIfScaled / ForceOverride 四种抢占策略准确生效",
                    VerifyAllPreemptionPolicies, ref passed);
                Check("跨场景请求严格隔离，注销时自动还原至 1.0",
                    VerifySceneIsolationAndUnregister, ref passed);
                Check("EnemyDodgeEffects 迁移后同步减速敌人与敌方火核，保护非 1.0 Animator 基速与玩家火球",
                    VerifyEnemyDodgeEffectsAndPlaybackSpeedPreservation, ref passed);
                Check("水车、悬锤与玩家投射物随 ITimeScalable 目标掩码按 TimeFix 缩放运行",
                    VerifySceneObjectsAndProjectileTimeScaling, ref passed);
                Check("GlyphPenController 打开并持笔画符时激活 GlyphFocus 0.1x，结束/关闭后立即撤销",
                    VerifyGlyphPenFocusTimeScaleLifecycle, ref passed);
            }
            finally
            {
                TimeManager.ResetAllForTests();
            }

            File.AppendAllText(ReportPath, $"PASS TOTAL={passed}\nPASS END\n");
            Debug.Log($"局部时间缩放检查通过：{passed} 项。报告：{ReportPath}");
        }

        static void Check(string name, Action body, ref int passed)
        {
            TimeManager.ResetAllForTests();
            body();
            passed++;
            File.AppendAllText(ReportPath, "PASS " + name + "\n");
        }

        static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException("断言失败：" + message);
        }

        static void AssertApprox(float actual, float expected, string message)
        {
            if (Mathf.Abs(actual - expected) > 0.0005f)
                throw new InvalidOperationException($"断言失败：{message}（期望 {expected:F4}，实际 {actual:F4}）");
        }

        static void VerifyRegistrationAndImmediateInheritance()
        {
            Scene scene = SceneManager.GetActiveScene();
            Assert(scene.IsValid(), "需要有效活动场景");

            float originalGlobalScale = Time.timeScale;
            var penSource = new object();
            var tm = TimeManager.Instance;
            tm.PushRequestAt(scene, penSource, TimeScaleTargetMask.AllExceptPlayer,
                TimeScaleCategory.GlyphFocus, 0.1f, -1f, TimeScalePreemptionPolicy.ByCategoryPriority, 10.0);

            var player = new StubScalable { Scene = scene, TimeTargetCategory = TimeScaleTargetMask.Player };
            var enemy = new StubScalable { Scene = scene, TimeTargetCategory = TimeScaleTargetMask.Enemy };
            var boss = new StubScalable { Scene = scene, TimeTargetCategory = TimeScaleTargetMask.Boss };
            var proj = new StubScalable { Scene = scene, TimeTargetCategory = TimeScaleTargetMask.Projectile };
            var prop = new StubScalable { Scene = scene, TimeTargetCategory = TimeScaleTargetMask.SceneObject };

            player.RegisterToTimeManager();
            enemy.RegisterToTimeManager();
            boss.RegisterToTimeManager();
            proj.RegisterToTimeManager();
            prop.RegisterToTimeManager();

            AssertApprox(Time.timeScale, originalGlobalScale, "绝不修改全局 Time.timeScale");
            AssertApprox(player.TimeFix, 1f, "Player 豁免 AllExceptPlayer 慢放");
            Assert(player.ActiveTimeCategory == TimeScaleCategory.None, "Player 类别保持 None");
            AssertApprox(enemy.TimeFix, 0.1f, "后注册的 Enemy 应立即继承 0.1x");
            AssertApprox(boss.TimeFix, 0.1f, "后注册的 Boss 应立即继承 0.1x");
            AssertApprox(proj.TimeFix, 0.1f, "后注册的 Projectile 应立即继承 0.1x");
            AssertApprox(prop.TimeFix, 0.1f, "后注册的 SceneObject 应立即继承 0.1x");
            Assert(ReferenceEquals(enemy.ActiveTimeSource, penSource), "应记录生效缩放来源");

            tm.CancelRequest(penSource);
            AssertApprox(enemy.TimeFix, 1f, "取消请求后恢复 1.0x");
            AssertApprox(prop.TimeFix, 1f, "取消请求后机关恢复 1.0x");
        }

        static void VerifyPriorityPreemptionAndTimedFallback()
        {
            Scene scene = SceneManager.GetActiveScene();
            var tm = TimeManager.Instance;
            var enemy = new StubScalable { Scene = scene, TimeTargetCategory = TimeScaleTargetMask.Enemy };
            enemy.RegisterToTimeManager();

            var dodgeSrc = new object();
            var glyphSrc = new object();
            var hitStopSrc = new object();

            // t = 10.0: 极限闪避 0.25x, 持续 1.5s (到 11.5)
            tm.PushRequestAt(scene, dodgeSrc, TimeScaleTargetMask.Enemy | TimeScaleTargetMask.Boss,
                TimeScaleCategory.DodgeSlow, 0.25f, 1.5f, TimeScalePreemptionPolicy.ByCategoryPriority, 10.0);
            AssertApprox(enemy.TimeFix, 0.25f, "闪避慢放应为 0.25x");
            Assert(enemy.ActiveTimeCategory == TimeScaleCategory.DodgeSlow, "当前类别应为 DodgeSlow");

            // t = 10.3: 进入画符心境 0.1x (GlyphFocus 30 > DodgeSlow 20)
            tm.PushRequestAt(scene, glyphSrc, TimeScaleTargetMask.AllExceptPlayer,
                TimeScaleCategory.GlyphFocus, 0.1f, -1f, TimeScalePreemptionPolicy.ByCategoryPriority, 10.3);
            AssertApprox(enemy.TimeFix, 0.1f, "高优先级 GlyphFocus 应抢占为 0.1x");
            Assert(enemy.ActiveTimeCategory == TimeScaleCategory.GlyphFocus, "当前类别应切为 GlyphFocus");

            // t = 10.4: 叠加上层顿帧 HitStop 0.02x, 0.1s (到 10.5)
            tm.PushRequestAt(scene, hitStopSrc, TimeScaleTargetMask.Enemy,
                TimeScaleCategory.HitStop, 0.02f, 0.1f, TimeScalePreemptionPolicy.ByCategoryPriority, 10.4);
            AssertApprox(enemy.TimeFix, 0.02f, "HitStop 优先级最高应立即抢占为 0.02x");

            // t = 10.55: HitStop 到期，自动回退 GlyphFocus (0.1x)
            tm.TickAt(10.55);
            AssertApprox(enemy.TimeFix, 0.1f, "HitStop 到期应回退到仍活跃的 GlyphFocus 0.1x");
            Assert(enemy.ActiveTimeCategory == TimeScaleCategory.GlyphFocus, "回退后类别应为 GlyphFocus");

            // t = 10.8: 收笔取消 GlyphFocus，此时 DodgeSlow 仍剩 0.7s -> 回退至 0.25x
            tm.CancelRequest(glyphSrc);
            AssertApprox(enemy.TimeFix, 0.25f, "取消 GlyphFocus 后应回退至未到期的 DodgeSlow 0.25x");
            Assert(enemy.ActiveTimeCategory == TimeScaleCategory.DodgeSlow, "回退后类别应为 DodgeSlow");

            // t = 11.55: DodgeSlow 到期 -> 恢复 1.0x
            tm.TickAt(11.55);
            AssertApprox(enemy.TimeFix, 1f, "所有定时请求到期后应恢复 1.0x");
            Assert(enemy.ActiveTimeCategory == TimeScaleCategory.None && enemy.ActiveTimeSource == null,
                "恢复原速后类别与来源应清空");
        }

        static void VerifyAllPreemptionPolicies()
        {
            Scene scene = SceneManager.GetActiveScene();
            var tm = TimeManager.Instance;
            var enemy = new StubScalable { Scene = scene, TimeTargetCategory = TimeScaleTargetMask.Enemy };
            enemy.RegisterToTimeManager();

            var glyphSrc = new object();
            var envMinSrc = new object();
            var fastIgnoreSrc = new object();
            var pauseSrc = new object();

            // IgnoreIfScaled：目标已处于 1.0 时生效；若目标已被其他请求缩放，则忽略
            tm.PushRequestAt(scene, fastIgnoreSrc, TimeScaleTargetMask.Enemy,
                TimeScaleCategory.HitStop, 0.6f, -1f, TimeScalePreemptionPolicy.IgnoreIfScaled, 1.0);
            AssertApprox(enemy.TimeFix, 0.6f, "原速时 IgnoreIfScaled 请求可生效");

            tm.PushRequestAt(scene, glyphSrc, TimeScaleTargetMask.Enemy,
                TimeScaleCategory.GlyphFocus, 0.2f, -1f, TimeScalePreemptionPolicy.ByCategoryPriority, 1.1);
            AssertApprox(enemy.TimeFix, 0.2f, "常规 ByCategoryPriority 请求应压过 IgnoreIfScaled");

            // TakeMinScale：即使类别较低（Environment = 10 < GlyphFocus = 30），只要倍率更慢（0.05 < 0.2）即可胜出
            tm.PushRequestAt(scene, envMinSrc, TimeScaleTargetMask.Enemy,
                TimeScaleCategory.Environment, 0.05f, -1f, TimeScalePreemptionPolicy.TakeMinScale, 1.2);
            AssertApprox(enemy.TimeFix, 0.05f, "TakeMinScale 更慢倍率应胜出");

            // 若 TakeMinScale 反而是较快倍率（0.5 > 0.2），不得顶掉 0.2
            tm.PushRequestAt(scene, envMinSrc, TimeScaleTargetMask.Enemy,
                TimeScaleCategory.Environment, 0.5f, -1f, TimeScalePreemptionPolicy.TakeMinScale, 1.3);
            AssertApprox(enemy.TimeFix, 0.2f, "TakeMinScale 较快倍率不得加速已被更慢请求控制的目标");

            // ForceOverride：即使倍率高于当前（例如剧情/停滞快照），或高类别暂停，必须强制覆盖
            tm.PushRequestAt(scene, pauseSrc, TimeScaleTargetMask.All,
                TimeScaleCategory.SystemPause, 0f, -1f, TimeScalePreemptionPolicy.ForceOverride, 1.4);
            AssertApprox(enemy.TimeFix, 0f, "ForceOverride 应强制生效为 0");
            Assert(enemy.ActiveTimeCategory == TimeScaleCategory.SystemPause, "来源类别应为 SystemPause");

            tm.CancelRequest(pauseSrc);
            AssertApprox(enemy.TimeFix, 0.2f, "取消 ForceOverride 后回退至 GlyphFocus 0.2");

            tm.CancelRequest(glyphSrc);
            AssertApprox(enemy.TimeFix, 0.5f, "取消 GlyphFocus 后仅剩 envMinSrc(0.5)");
        }

        static void VerifySceneIsolationAndUnregister()
        {
            Scene sceneA = EditorSceneManager.OpenScene("Assets/Scene/LinearRpgTest.unity", OpenSceneMode.Single);
            Scene sceneB = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var srcA = new object();
                var targetA = new StubScalable { Scene = sceneA, TimeTargetCategory = TimeScaleTargetMask.Enemy };
                var targetB = new StubScalable { Scene = sceneB, TimeTargetCategory = TimeScaleTargetMask.Enemy };

                targetA.RegisterToTimeManager();
                targetB.RegisterToTimeManager();

                TimeManager.Instance.PushRequestAt(sceneA, srcA, TimeScaleTargetMask.AllExceptPlayer,
                    TimeScaleCategory.GlyphFocus, 0.15f, -1f, TimeScalePreemptionPolicy.ByCategoryPriority, 2.0);

                AssertApprox(targetA.TimeFix, 0.15f, "场景 A 目标应受场景 A 请求影响");
                AssertApprox(targetB.TimeFix, 1f, "场景 B 目标不得受场景 A 请求串台");

                targetA.UnregisterFromTimeManager();
                AssertApprox(targetA.TimeFix, 1f, "注销后对象应重置回 1.0x");
            }
            finally
            {
                EditorSceneManager.CloseScene(sceneB, true);
            }
        }

        static void VerifyEnemyDodgeEffectsAndPlaybackSpeedPreservation()
        {
            Scene scene = SceneManager.GetActiveScene();
            var objects = new List<GameObject>();
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Art/Prefabs/Monsters/CanJiOu/CanJiOu_Enemy.prefab");
                Assert(prefab != null, "缺少 CanJiOu_Enemy.prefab");

                var enemyGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                objects.Add(enemyGo);
                var enemy = enemyGo.GetComponent<EnemyController>();
                Assert(enemy != null, "CanJiOu_Enemy 缺少 EnemyController");

                var anim = enemy.GetComponentInChildren<Animator>(true);
                Assert(anim != null, "CanJiOu 缺少 Animator");
                anim.speed = 1.4f; // 验证非 1.0 原生动画速度保护

                enemy.RegisterToTimeManager();
                AssertApprox(enemy.TimeFix, 1f, "初始 TimeFix 应为 1.0");

                var dodgeOwner = new GameObject("DodgeSource").transform;
                objects.Add(dodgeOwner.gameObject);

                var fireCoreGo = new GameObject("EnemyFireCore");
                SceneManager.MoveGameObjectToScene(fireCoreGo, scene);
                objects.Add(fireCoreGo);
                var fireCore = fireCoreGo.AddComponent<EnemyFireCore>();
                fireCore.RegisterToTimeManager();

                var playerProjGo = new GameObject("PlayerFireball");
                SceneManager.MoveGameObjectToScene(playerProjGo, scene);
                objects.Add(playerProjGo);
                var playerProj = playerProjGo.AddComponent<SkillProjectile>();
                playerProj.RegisterToTimeManager();

                EnemyDodgeEffects.SlowEnemies(scene, dodgeOwner, 0.25f, 2f);

                AssertApprox(enemy.TimeFix, 0.25f, "EnemyDodgeEffects 应通过 TimeManager 将敌人减速到 0.25x");
                AssertApprox(anim.speed, 1.4f * 0.25f, "应按作者原速 1.4f * 0.25f 缩放 Animator.speed");
                AssertApprox(fireCore.TimeFix, 0.25f, "EnemyDodgeEffects 应同步将敌方火核减速到 0.25x");
                AssertApprox(playerProj.TimeFix, 1f, "纯 Projectile 类别玩家火球不应被 DodgeSlow(Enemy|Boss) 减速");

                enemy.SetSuspended(true);
                AssertApprox(anim.speed, 1.4f, "外部暂停释放期间应归还原生 Animator.speed=1.4f 而不破坏慢放状态");

                enemy.SetSuspended(false);
                AssertApprox(anim.speed, 1.4f * 0.25f, "解除暂停后应恢复 TimeFix 下的缩放速度");

                EnemyDodgeEffects.ClearSlow(dodgeOwner);
                AssertApprox(enemy.TimeFix, 1f, "ClearSlow 后 TimeFix 应归 1.0");
                AssertApprox(anim.speed, 1.4f, "ClearSlow 后 Animator.speed 应精准回到 1.4f");
                AssertApprox(fireCore.TimeFix, 1f, "ClearSlow 后火核应回到 1.0");
            }
            finally
            {
                foreach (var go in objects)
                    if (go) Obj.DestroyImmediate(go);
            }
        }

        static void VerifySceneObjectsAndProjectileTimeScaling()
        {
            Scene scene = SceneManager.GetActiveScene();
            var objects = new List<GameObject>();
            try
            {
                var wheelGo = new GameObject("WaterwheelTest");
                var rotor = new GameObject("Rotor").transform;
                rotor.SetParent(wheelGo.transform, false);
                objects.Add(wheelGo);
                var wheel = wheelGo.AddComponent<WaterwheelRotator>();
                wheel.wheelRotor = rotor;
                wheel.rpm = 10f;
                wheel.RegisterToTimeManager();

                var plumbGo = new GameObject("PlumbTest");
                var pivot = new GameObject("Pivot").transform;
                pivot.SetParent(plumbGo.transform, false);
                objects.Add(plumbGo);
                var plumb = plumbGo.AddComponent<PlumbPendulumInteractable>();
                plumb.pendulumPivot = pivot;
                plumb.enableHandBrush = false;
                plumb.enableHandGrab = false;
                plumb.RegisterToTimeManager();

                var projGo = new GameObject("FireballProjectile");
                objects.Add(projGo);
                var proj = projGo.AddComponent<SkillProjectile>();
                proj.timeTargetCategory = TimeScaleTargetMask.Projectile;
                proj.RegisterToTimeManager();

                var glyphSrc = new object();
                TimeManager.Instance.PushRequest(scene, glyphSrc, TimeScaleTargetMask.AllExceptPlayer,
                    TimeScaleCategory.GlyphFocus, 0.1f);

                AssertApprox(wheel.TimeFix, 0.1f, "水车应接收 GlyphFocus 0.1x");
                AssertApprox(plumb.TimeFix, 0.1f, "悬锤应接收 GlyphFocus 0.1x");
                AssertApprox(proj.TimeFix, 0.1f, "默认 Projectile 投射物在 AllExceptPlayer 下应接收 0.1x");

                wheel.TickRotation(1f * wheel.TimeFix);
                // 10 rpm = 60 deg/s; at 0.1x for 1s => 6 deg
                AssertApprox(wheel.AccumulatedRotorDegrees, 6f, "水车按 TimeFix 缩放后 1s 应只转 6°");

                // 若将某投射物配置为 Player 豁免，应立即转为 1.0x
                proj.timeTargetCategory = TimeScaleTargetMask.Player;
                proj.RegisterToTimeManager();
                AssertApprox(proj.TimeFix, 1f, "标记为 Player 的投射物应在画符心境期间保持 1.0x");

                TimeManager.Instance.CancelRequest(glyphSrc);
                AssertApprox(wheel.TimeFix, 1f, "取消画符请求后水车应恢复 1.0x");
                AssertApprox(plumb.TimeFix, 1f, "取消画符请求后悬锤应恢复 1.0x");
            }
            finally
            {
                foreach (var go in objects)
                    if (go) Obj.DestroyImmediate(go);
            }
        }

        static void VerifyGlyphPenFocusTimeScaleLifecycle()
        {
            Scene scene = SceneManager.GetActiveScene();
            var objects = new List<GameObject>();
            var tmpl = ScriptableObject.CreateInstance<GlyphTemplate>();
            try
            {
                var playerGo = new GameObject("PlayerStub");
                SceneManager.MoveGameObjectToScene(playerGo, scene);
                objects.Add(playerGo);
                var rpg = playerGo.AddComponent<LinearRpgController>();
                var pen = playerGo.AddComponent<GlyphPenController>();
                pen.glyphFocusTimeScale = 0.1f;

                var boardGo = new GameObject("StoryBoardStub");
                SceneManager.MoveGameObjectToScene(boardGo, scene);
                objects.Add(boardGo);
                var board = boardGo.AddComponent<GlyphBoard>();
                tmpl.symbolId = "angle";
                tmpl.SetShape(
                    new[] { new Vector2(-0.08f, 0.08f), new Vector2(-0.08f, -0.08f) },
                    new[] { new Vector2(-0.08f, -0.08f), new Vector2(0.08f, -0.08f) });
                board.Open(new[] { tmpl }, false);

                var wheelGo = new GameObject("CourtyardWheel");
                SceneManager.MoveGameObjectToScene(wheelGo, scene);
                objects.Add(wheelGo);
                var wheel = wheelGo.AddComponent<WaterwheelRotator>();
                wheel.RegisterToTimeManager();

                // 使用反射设置持笔与正在绘板的私有运行时字段，调用 internal SyncGlyphFocusTimeScale 状态同步
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(GlyphPenController).GetField("claim", flags).SetValue(pen, 1L);
                typeof(GlyphPenController).GetField("drawing", flags).SetValue(pen, board);
                var sync = typeof(GlyphPenController).GetMethod("SyncGlyphFocusTimeScale", flags);

                sync.Invoke(pen, null);
                AssertApprox(wheel.TimeFix, 0.1f, "持笔且画板开启时 GlyphPenController 应触发 0.1x 神意心境");
                Assert(TimeManager.Instance.ActiveRequestCount == 1, "TimeManager 应记录 1 条 GlyphFocus 请求");

                // 关闭画板后重新同步，应立即退出心境
                board.Close();
                sync.Invoke(pen, null);
                AssertApprox(wheel.TimeFix, 1f, "画板关闭后神意心境应立即撤销并恢复 1.0x");
                Assert(TimeManager.Instance.ActiveRequestCount == 0, "退出后活跃请求应清零");
            }
            finally
            {
                Obj.DestroyImmediate(tmpl);
                foreach (var go in objects)
                    if (go) Obj.DestroyImmediate(go);
            }
        }
    }
}
#endif
