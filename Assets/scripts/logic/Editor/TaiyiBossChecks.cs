using System;
using System.Collections.Generic;
using System.Linq;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.TimeScale;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>
    /// 【太仪·负衡偶】考场机制战全链路自动化校验（无头 EditMode 确定性测试）：
    /// 覆盖常态双招交替、平衡减伤递减、弱点打断破衡、弹反破衡、砝码上限/微缩抓取/自动吸附归位、
    /// 考场大衡 30% 血量压制与 20s 瘫痪、0.1x 局部时间缩放、封印符一击终结、硬打空血过关，
    /// 以及真实预制体尺度/骨骼锚点/AnimatorController 状态机与真实射弹飞行/格挡/弹反全链路校验。
    /// </summary>
    public static class TaiyiBossChecks
    {
        sealed class DummyDamageReceiver : CombatDamageReceiver
        {
            public bool parryActive;
            public int damageCount;
            public int parryCount;
            public float totalDamage;

            public override Vector3 HitPosition => transform.position + Vector3.up * 1.4f;
            public override bool CanReceiveDamage => true;
            public override bool HasFireCoreParry => parryActive;
            public override void PresentFireCoreParry() => parryCount++;
            public override bool TryReceiveDamage(EnemyAttackHit hit)
            {
                damageCount++;
                totalDamage += hit.Damage;
                return true;
            }
            public void RegisterInEditMode() => OnEnable();
            public void UnregisterInEditMode() => OnDestroy();
        }

        [MenuItem("Tools/NarutoVR/Boss/运行太仪负衡偶机制自动化校验")]
        public static void RunMenu()
        {
            var report = ExecuteAll();
            Debug.Log(report);
        }

        public static void RunBatch()
        {
            try
            {
                string report = ExecuteAll();
                Debug.Log(report);
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[TaiyiBossChecks] FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        public static string ExecuteAll()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var passed = new List<string>();

            VerifyCommittedAttacks(passed);
            VerifySlamLanes(passed);
            VerifyNormalCycleAndBalanceMitigation(passed);
            VerifyWeakPointBreakAndWeightLimitAndSnap(passed);
            VerifyParryReturnBreakAndSuppressionAndSeal(passed);
            VerifyHardKillWithoutWeights(passed);
            VerifyTimeScaleIntegration(scene, passed);
            VerifySealSteleUnlockFlow(passed);
            VerifyBossPrefabAnchorsAnimatorAndProjectiles(passed);
            VerifyRuntimeAnimatorStateTraversal(passed);
            VerifyRealProjectileFlightHitBlockAndParry(scene, passed);

            return $"[TaiyiBossChecks] PASS ({passed.Count}/{passed.Count}): " + string.Join(" | ", passed);
        }

        static (TaiyiBossArenaController arena, TaiyiBossController boss, EnemyHitZone weakZone, EnemyHitZone bodyZone, TaiyiBalanceWeightInteractable[] weights, TaiyiCounterweightPedestal[] pedestals, DummyDamageReceiver player) CreateHarness()
        {
            var root = new GameObject("TaiyiTestArena");
            var arena = root.AddComponent<TaiyiBossArenaController>();
            arena.arenaFloorY = 0f;

            var playerGo = new GameObject("DummyPlayer");
            playerGo.transform.SetParent(root.transform, false);
            playerGo.transform.position = new Vector3(0f, 0f, 8f);
            var player = playerGo.AddComponent<DummyDamageReceiver>();

            var bossGo = new GameObject("TaiyiBoss");
            bossGo.transform.SetParent(root.transform, false);
            bossGo.transform.position = Vector3.zero;
            bossGo.AddComponent<NavMeshAgent>();
            var entity = bossGo.AddComponent<EnemyObj>();
            var boss = bossGo.AddComponent<TaiyiBossController>();
            boss.profile = ScriptableObject.CreateInstance<TaiyiBossProfile>();
            boss.target = playerGo.transform;

            var weakGo = new GameObject("WeakZone");
            weakGo.transform.SetParent(bossGo.transform, false);
            weakGo.transform.localPosition = new Vector3(0f, 2.75f, 0.7f);
            weakGo.AddComponent<SphereCollider>().isTrigger = true;
            var weakZone = weakGo.AddComponent<EnemyHitZone>();
            weakZone.owner = entity;
            weakZone.isWeakPoint = true;
            boss.chestWeakPointZone = weakZone;

            var bodyGo = new GameObject("BodyZone");
            bodyGo.transform.SetParent(bossGo.transform, false);
            bodyGo.AddComponent<CapsuleCollider>();
            var bodyZone = bodyGo.AddComponent<EnemyHitZone>();
            bodyZone.owner = entity;
            bodyZone.isWeakPoint = false;

            var weights = new TaiyiBalanceWeightInteractable[3];
            var pedestals = new TaiyiCounterweightPedestal[3];
            for (int i = 0; i < 3; i++)
            {
                var wGo = new GameObject($"Weight_{i}");
                wGo.transform.SetParent(root.transform, false);
                wGo.transform.position = new Vector3((i - 1) * 4f, 9f, 2f);
                var w = wGo.AddComponent<TaiyiBalanceWeightInteractable>();
                w.arenaController = arena;
                weights[i] = w;

                var pGo = new GameObject($"Pedestal_{i}");
                pGo.transform.SetParent(root.transform, false);
                pGo.transform.position = new Vector3((i - 1) * 5f, 0f, 6f);
                pedestals[i] = pGo.AddComponent<TaiyiCounterweightPedestal>();
            }

            arena.boss = boss;
            arena.weights = weights;
            arena.pedestals = pedestals;
            arena.BindReferences();
            boss.EnsureInitialized();
            return (arena, boss, weakZone, bodyZone, weights, pedestals, player);
        }

        static void VerifySlamLanes(List<string> passed)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TaiyiBossSetupBuilder.BossPrefabPath);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var boss = instance.GetComponent<TaiyiBossController>();
            var local = UnityEngine.Object.Instantiate(boss.profile);
            boss.profile = local;
            var targets = new List<DummyDamageReceiver>();
            DummyDamageReceiver At(float z, float x = 0f)
            {
                var r = new GameObject("SlamProbe").AddComponent<DummyDamageReceiver>();
                r.transform.position = new Vector3(x, 0, z);
                r.RegisterInEditMode();
                targets.Add(r);
                return r;
            }
            var near = At(1.25f);
            var far = At(10.48f);
            var evade = At(8f);
            var beyond = At(10.55f);
            var guarded = At(5f);
            guarded.parryActive = true;
            var block = new MaterialPropertyBlock();
            var lane = boss.vfxController.slamTelegraphRenderer;
            void Begin(float duration)
            {
                boss.ResetEncounter();
                local.slamPropagationSeconds = duration;
                foreach (var r in targets) r.damageCount = r.parryCount = 0;
                evade.transform.position = Vector3.forward * 8f;
                boss.StartEncounter(evade.transform);
                StepUntilPhase(boss, TaiyiBossPhase.NormalSlam, 3f);
                evade.transform.position += Vector3.right * 1.80f;
                boss.TickBoss(local.slamWindupSeconds - 0.01f);
                Assert(lane.gameObject.activeSelf && targets.All(r => r.damageCount == 0), "落盘前应只有定向预警");
                boss.TickBoss(0.02f);
            }
            try
            {
                boss.EnsureInitialized();
                Assert(!ShaderUtil.ShaderHasError(lane.sharedMaterial.shader), "重砸预警 Shader 编译错误");
                Begin(0f);
                lane.GetPropertyBlock(block);
                Assert(near.damageCount == 1 && far.damageCount == 1 && guarded.parryCount == 1 &&
                    evade.damageCount == 0 && beyond.damageCount == 0 && block.GetFloat("_Impact") > 0.8f &&
                    block.GetFloat("_SlamFront") < 0, "默认重砸整带同步，带外不得命中");
                boss.TickBoss(0.28f);
                Assert(!lane.gameObject.activeSelf && far.damageCount == 1, "整带余光须消退且不可二次判伤");
                Begin(0.70f);
                Assert(near.damageCount == 0 && far.damageCount == 0, "裂波不可提前判伤");
                boss.TickBoss(0.36f);
                boss.vfxController.TickVfx(0.36f);
                lane.GetPropertyBlock(block);
                Assert(near.damageCount == 1 && guarded.parryCount == 1 && far.damageCount == 0 &&
                    Mathf.Abs(block.GetFloat("_SlamFront") - 0.37f / 0.70f) < 0.001f, "前沿与判伤不同步");
                near.transform.position = Vector3.forward * 9f;
                boss.TickBoss(0.35f);
                Assert(near.damageCount == 1 && far.damageCount == 1 && evade.damageCount == 0 &&
                    beyond.damageCount == 0 && guarded.parryCount == 1, "裂波需要跨帧连续、同目标仅结算一次");
                Begin(0.70f);
                boss.ResetEncounter();
                boss.TickBoss(0.8f);
                Assert(!lane.gameObject.activeSelf && far.damageCount == 0, "重置后残留裂波");
                passed.Add("DirectionalSlam+WaveFront+Evade+Parry+Cancel");
            }
            finally
            {
                foreach (var r in targets) { r.UnregisterInEditMode(); UnityEngine.Object.DestroyImmediate(r.gameObject); }
                UnityEngine.Object.DestroyImmediate(instance);
                UnityEngine.Object.DestroyImmediate(local);
            }
        }

        static void VerifyCommittedAttacks(List<string> passed)
        {
            var (arena, boss, weak, _, _, _, player) = CreateHarness();
            try
            {
                boss.StartEncounter(player.transform);
                StepUntilPhase(boss, TaiyiBossPhase.NormalSlam, 3f);
                var locked = boss.transform.rotation;
                player.transform.position = new Vector3(6f, 0f, 6f);
                boss.TickBoss(0.65f);
                bool held = Quaternion.Angle(locked, boss.transform.rotation) < 0.1f;
                StepUntilPhase(boss, TaiyiBossPhase.NormalBreathe, 4f);
                boss.TickBoss(0.4f);
                bool turned = Quaternion.Angle(locked, boss.transform.rotation) > 5f;
                StepUntilPhase(boss, TaiyiBossPhase.MechanicProjectile, 20f);
                var shot = StepUntilProjectileSpawned(boss, TaiyiProjectileKind.MechanismOrb, 3f);
                Assert(shot && !shot.IsFinished, "缺少待打断的巨弹");
                int breaks = 0;
                boss.BalanceBroken += (_, reason) => breaks++;
                Assert(boss.Entity.ReceiveHit("break-after-release", 45f, 20f, weak), "发射后弱点未受击");
                bool disarmed = (!shot || shot.IsFinished) && boss.Phase == TaiyiBossPhase.BreakStunned && breaks == 1;
                boss.ResetEncounter();
                player.transform.position = Vector3.forward * 8f;
                boss.StartEncounter(player.transform);
                var wave = StepUntilProjectileSpawned(boss, TaiyiProjectileKind.SweepWave, 12f);
                Assert(wave && !wave.IsFinished, "缺少待重置平扫波");
                boss.ResetEncounter();
                bool cleared = !wave || wave.IsFinished;
                Debug.Log($"[TaiyiCommit] held={held} reacquire={turned} interrupt={disarmed} reset={cleared}");
                Assert(held && turned && disarmed && cleared, "重砸锁向、收招后转向、巨弹打断或重置回收未满足");
                passed.Add("SlamLock+Reacquire+CancelOrb+ResetWave");
            }
            finally
            {
                CleanupAllProjectiles();
                UnityEngine.Object.DestroyImmediate(arena.gameObject);
            }
        }

        static void VerifyNormalCycleAndBalanceMitigation(List<string> passed)
        {
            var (_, boss, _, bodyZone, _, _, _) = CreateHarness();
            boss.StartEncounter();
            Assert(boss.Phase == TaiyiBossPhase.NormalBreathe, "开战应进入 NormalBreathe");

            // 0 砝码：50% 平衡减伤
            float hpBefore = boss.Entity.Combat.Health;
            Assert(boss.Entity.ReceiveHit("mit:0", 100f, 0f, bodyZone), "0砝码常规受击应生效");
            Assert(Mathf.Approximately(hpBefore - boss.Entity.Combat.Health, 50f), $"0砝码应减伤50%，实扣 {hpBefore - boss.Entity.Combat.Health}");

            // 推进：NormalBreathe -> NormalSlam -> NormalBreathe -> NormalSweep -> NormalBreathe -> MechanicCharge
            StepUntilPhase(boss, TaiyiBossPhase.NormalSlam, 5f);
            StepUntilPhase(boss, TaiyiBossPhase.NormalBreathe, 5f);
            StepUntilPhase(boss, TaiyiBossPhase.NormalSweep, 5f);
            StepUntilPhase(boss, TaiyiBossPhase.NormalBreathe, 5f);
            StepUntilPhase(boss, TaiyiBossPhase.MechanicCharge, 5f);
            Assert(boss.IsWeakPointExposed, "机制蓄力期胸口弱点应敞开");
            UnityEngine.Object.DestroyImmediate(boss.transform.parent.gameObject);
            passed.Add("NormalCycle+Mitigation");
        }

        static void VerifyWeakPointBreakAndWeightLimitAndSnap(List<string> passed)
        {
            var (arena, boss, weakZone, _, weights, pedestals, _) = CreateHarness();
            boss.StartEncounter();
            StepUntilPhase(boss, TaiyiBossPhase.MechanicCharge, 20f);

            // 弱点打断 -> 破衡短硬直 + 掉落第 1 枚砝码
            Assert(boss.Entity.ReceiveHit("break:1", 25f, 20f, weakZone), "蓄力期弱点命中应生效");
            Assert(boss.Phase == TaiyiBossPhase.BreakStunned, "弱点打断后应进入 BreakStunned");
            Assert(weights[0].State == TaiyiWeightState.Falling, "破衡应震落第1枚砝码");

            // 落地后抓取微缩，靠近空配重台自动吸附归位并恢复实体大小
            for (int i = 0; i < 40; i++) weights[0].TickWeight(0.1f);
            Assert(weights[0].State == TaiyiWeightState.Dropped, "砝码应稳定落地待拾");

            var handGo = new GameObject("Hand");
            handGo.transform.position = weights[0].transform.position;
            Assert(weights[0].TryGrabToHand(null, handGo.transform), "落地砝码应可被抓取");
            Assert(weights[0].State == TaiyiWeightState.HeldMiniature, "抓取后应微缩至掌中态");
            Assert(weights[0].transform.localScale.x < 0.25f, "微缩尺寸应远小于实体尺寸");

            // 移动到配重台0附近 -> 自动吸附归位
            handGo.transform.position = pedestals[0].SeatWorldPosition;
            weights[0].TickWeight(0.2f);
            weights[0].TickWeight(0.2f);
            Assert(weights[0].State == TaiyiWeightState.Seated, "靠近空配重台应自动吸附归位");
            Assert(Mathf.Approximately(weights[0].transform.localScale.x, 1f), "落座后应恢复实体尺寸");
            Assert(arena.SeatedCount == 1, "考场归位计数应为1");
            Assert(Mathf.Approximately(boss.CurrentDamageReduction, 0.30f), "1枚砝码归位后减伤应降至30%");

            // 连续破衡震落校验：场上最多存在 3 - 1 = 2 枚未归位砝码，第4次破衡不再刷出
            Assert(arena.OnBossBalanceBroken(boss, "test2", dropImmediately: true) != null, "第2枚应可掉落");
            Assert(arena.OnBossBalanceBroken(boss, "test3", dropImmediately: true) != null, "第3枚应可掉落");
            Assert(arena.OnBossBalanceBroken(boss, "test4", dropImmediately: true) == null, "已达上限不应重复刷出砝码");

            UnityEngine.Object.DestroyImmediate(handGo);
            UnityEngine.Object.DestroyImmediate(arena.gameObject);
            passed.Add("WeakBreak+ShrinkSnap+Cap");
        }

        static void VerifyParryReturnBreakAndSuppressionAndSeal(List<string> passed)
        {
            var (arena, boss, _, _, weights, pedestals, player) = CreateHarness();
            boss.StartEncounter();
            StepUntilPhase(boss, TaiyiBossPhase.MechanicCharge, 20f);
            StepUntilPhase(boss, TaiyiBossPhase.MechanicProjectile, 6f);

            var proj = StepUntilProjectileSpawned(boss, TaiyiProjectileKind.MechanismOrb, 3f);
            Assert(proj != null, "机制阶段2应在释放前摇后发射巨型射弹");
            string breakReason = null;
            boss.BalanceBroken += (_, reason) => breakReason = reason;
            Assert(proj.TryParryBack(player), "玩家举盾应可弹反巨型射弹");
            for (int i = 0; i < 60 && !proj.IsFinished; i++) proj.Advance(0.1f);
            Assert(boss.Phase == TaiyiBossPhase.BreakStunned && breakReason == "parry_return",
                $"弹反命中Boss应立即破衡进入BreakStunned且原因=parry_return，实为 phase={boss.Phase}, reason={breakReason}");

            // 3枚砝码全部归位 -> 触发考场大衡压制（血量 <= 30%，20s 彻底瘫痪）
            for (int i = 0; i < 3; i++)
            {
                if (weights[i].State == TaiyiWeightState.Suspended)
                    weights[i].DropImmediatelyToFloor(pedestals[i].SeatWorldPosition);
                else if (weights[i].State == TaiyiWeightState.Falling)
                    for (int k = 0; k < 40; k++) weights[i].TickWeight(0.1f);
                Assert(weights[i].TrySeatOnPedestal(pedestals[i]), $"第{i + 1}枚砝码应成功落座");
            }

            Assert(boss.Phase == TaiyiBossPhase.SuppressedParalyzed, "3砝码归位应触发考场大衡20s瘫痪");
            Assert(boss.Entity.Combat.Health <= boss.Entity.Combat.MaxHealth * 0.301f, "大衡压制血量应降至<=30%");

            // 20s 瘫痪窗内发动【封印符】一击终结
            bool sealedFlag = false;
            boss.BossConcluded += (_, bySeal) => sealedFlag = bySeal;
            var sealDef = ScriptableObject.CreateInstance<SealBossGlyphEffectDefinition>();
            var inst = sealDef.Begin(new GlyphEffectContext { body = player.transform.position, hand = player.transform.position, owner = player.transform });
            Assert(inst.IsComplete, "封印符应立即结算");
            Assert(boss.Phase == TaiyiBossPhase.Sealed && sealedFlag, "封印符应直接一击封印太仪·负衡偶");

            UnityEngine.Object.DestroyImmediate(sealDef);
            UnityEngine.Object.DestroyImmediate(arena.gameObject);
            passed.Add("ParryBreak+30%Suppress+SealFinisher");
        }

        static void VerifyHardKillWithoutWeights(List<string> passed)
        {
            var (arena, boss, _, bodyZone, _, _, _) = CreateHarness();
            boss.StartEncounter();
            bool? concludedBySeal = null;
            boss.BossConcluded += (_, bySeal) => concludedBySeal = bySeal;

            // 不放置任何砝码，硬打空血过关
            for (int i = 0; i < 40 && !boss.IsConcluded; i++)
                boss.Entity.ReceiveHit($"hard:{i}", 100f, 0f, bodyZone);

            Assert(boss.Phase == TaiyiBossPhase.Defeated, "硬打空血应正常进入 Defeated");
            Assert(concludedBySeal == false, "硬打过关不应误判为封印终结");
            UnityEngine.Object.DestroyImmediate(arena.gameObject);
            passed.Add("HardKillNoInvuln");
        }

        static void VerifyTimeScaleIntegration(UnityEngine.SceneManagement.Scene scene, List<string> passed)
        {
            var (arena, boss, _, _, weights, _, _) = CreateHarness();
            boss.RegisterToTimeManager();
            weights[0].RegisterToTimeManager();
            var tm = TimeManager.Instance;
            object penSource = new object();
            tm.PushRequest(scene, penSource, TimeScaleTargetMask.AllExceptPlayer, TimeScaleCategory.GlyphFocus, 0.1f);
            Assert(Mathf.Approximately(boss.TimeFix, 0.1f), $"画符心境时间下 Boss.TimeFix 应为 0.1，实为 {boss.TimeFix}");
            Assert(Mathf.Approximately(weights[0].TimeFix, 0.1f), $"画符心境时间下砝码 TimeFix 应为 0.1，实为 {weights[0].TimeFix}");
            tm.CancelRequest(penSource);
            Assert(Mathf.Approximately(boss.TimeFix, 1f), "取消心境时间后 Boss.TimeFix 应恢复 1.0");
            boss.UnregisterFromTimeManager();
            weights[0].UnregisterFromTimeManager();
            UnityEngine.Object.DestroyImmediate(arena.gameObject);
            passed.Add("TimeScale0.1x");
        }

        static void VerifySealSteleUnlockFlow(List<string> passed)
        {
            var go = new GameObject("SealStele");
            var stele = go.AddComponent<SealGlyphSteleInteractable>();
            var flow = ScriptableObject.CreateInstance<FlowNodeSO>();
            flow.flowId = "TEST_SEAL_LEARNED";
            stele.completionFlowNode = flow;

            string receivedVerb = null;
            void OnTrigger(WorldTriggerNotice n) => receivedVerb = n.Verb;
            using (EventCenter.Subscribe(WorldTriggerEvents.Triggered, OnTrigger))
            {
                try
                {
                    var ctx = InteractionContext.Scripted(null, go.transform.position);
                    Assert(stele.OnInteract(ctx), "封印符摹本石碑首次交互应成功");
                    Assert(stele.IsLearned, "交互后应标记已习得封印符");
                    Assert(receivedVerb == "GlyphLearned:SealBoss", $"应广播 GlyphLearned:SealBoss，实为 {receivedVerb}");
                    Assert(!stele.OnInteract(ctx), "重复交互应被门控拒绝");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(flow);
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
            passed.Add("SealSteleFlow");
        }

        static void VerifyBossPrefabAnchorsAnimatorAndProjectiles(List<string> passed)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TaiyiBossSetupBuilder.BossPrefabPath);
            Assert(prefab != null, $"缺少首领预制体：{TaiyiBossSetupBuilder.BossPrefabPath}");

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(TaiyiBossSetupBuilder.BossControllerPath);
            Assert(controller != null && controller.layers.Length > 0, $"缺少 AnimatorController：{TaiyiBossSetupBuilder.BossControllerPath}");

            var sm = controller.layers[0].stateMachine;
            string[] expectedStates =
            {
                "Idle", "SlamAttack", "SweepAttack", "Charge", "Shoot", "HitReact",
                "StunEnter", "StunHold", "StunRecover",
                "ParalyzeEnter", "ParalyzeHold",
                "Death", "DeathFromParalyzed"
            };
            var stateMap = sm.states.ToDictionary(s => s.state.name, s => s.state);
            foreach (string sName in expectedStates)
            {
                Assert(stateMap.ContainsKey(sName), $"AnimatorController 缺少状态 {sName}");
                Assert(stateMap[sName].motion is AnimationClip clip && clip.length > 0.1f, $"状态 {sName} 缺少有效 AnimationClip");
            }

            // 校验关键循环标志：仅 Idle / Charge / StunHold / ParalyzeHold 循环；其余 9 个状态严禁循环
            var loopStates = new HashSet<string> { "Idle", "StunHold", "ParalyzeHold" };
            foreach (string sName in expectedStates)
            {
                bool isLoop = ((AnimationClip)stateMap[sName].motion).isLooping;
                bool expectLoop = loopStates.Contains(sName);
                Assert(isLoop == expectLoop, $"{sName} 循环标志错误：expected={expectLoop}, actual={isLoop}");
            }

            // 校验关键过渡：Charge -> Shoot (Attack4)，AnyState -> StunEnter/ParalyzeEnter/Death/DeathFromParalyzed (canTransitionToSelf=false)
            Assert(stateMap["Charge"].transitions.Any(t => t.destinationState == stateMap["Shoot"] &&
                   t.conditions.Any(c => c.parameter == "Attack4")),
                "Charge 必须存在由 Attack4 触发至 Shoot 的直接过渡");
            Assert(!stateMap["Charge"].transitions.Any(t => t.destinationState == stateMap["Idle"] && t.hasExitTime),
                "Charge 不得在读条中自动 ExitTime 返回 Idle");
            Assert(stateMap["Idle"].transitions.Any(t => t.destinationState == stateMap["HitReact"] &&
                   t.conditions.Any(c => c.parameter == "Hit")),
                "Idle 必须存在 Hit -> HitReact 过渡");
            Assert(!sm.anyStateTransitions.Any(t => t.destinationState == stateMap["HitReact"]),
                "AnyState 不得直连 HitReact，避免攻击/蓄力被受击打断");
            Assert(stateMap["StunEnter"].transitions.Any(t => t.destinationState == stateMap["StunHold"]),
                "缺少 StunEnter -> StunHold 过渡");
            Assert(stateMap["StunHold"].transitions.Any(t => t.destinationState == stateMap["StunRecover"]),
                "缺少 StunHold -> StunRecover 过渡");
            Assert(stateMap["StunRecover"].transitions.Any(t => t.destinationState == stateMap["Idle"]),
                "缺少 StunRecover -> Idle 过渡");
            Assert(stateMap["ParalyzeEnter"].transitions.Any(t => t.destinationState == stateMap["ParalyzeHold"]),
                "缺少 ParalyzeEnter -> ParalyzeHold 过渡");
            Assert(stateMap["ParalyzeHold"].transitions.Any(t => t.destinationState == stateMap["DeathFromParalyzed"]),
                "缺少 ParalyzeHold -> DeathFromParalyzed 过渡");

            foreach (string anyTarget in new[] { "StunEnter", "ParalyzeEnter", "Death", "DeathFromParalyzed" })
            {
                var tr = sm.anyStateTransitions.FirstOrDefault(t => t.destinationState == stateMap[anyTarget]);
                Assert(tr != null && !tr.canTransitionToSelf, $"AnyState -> {anyTarget} 必须存在且 canTransitionToSelf=false");
            }

            // 实例化真实预制体校验世界坐标与尺度（不得被 2.25x 根缩放撑爆！）
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                inst.transform.position = Vector3.zero;
                inst.transform.rotation = Quaternion.identity;
                Physics.SyncTransforms();

                var boss = inst.GetComponent<TaiyiBossController>();
                Assert(boss != null && boss.profile != null && boss.animator != null, "首领预制体缺少核心组件或 Profile/Animator");
                Assert(boss.animator.runtimeAnimatorController == controller, "首领 Animator 必须绑定标准太一负衡偶.controller");
                Assert(!boss.animator.isHuman && !boss.animator.applyRootMotion,
                    "V4 天平必须使用 Generic 骨骼曲线和原地动画");
                Assert(!boss.mechanismRig || !boss.mechanismRig.enabled,
                    "V4 烘焙天平的旧程序化组件必须停用");

                var bodyTr = inst.transform.Find("Taiyi_BodyHitZone");
                Assert(bodyTr != null, "缺少 Taiyi_BodyHitZone");
                var bodyCol = bodyTr.GetComponent<CapsuleCollider>();
                float bodyWorldR = bodyCol.radius * bodyTr.lossyScale.y;
                float bodyWorldH = bodyCol.height * bodyTr.lossyScale.y;
                Assert(bodyTr.position.y >= 1.4f && bodyTr.position.y <= 3.0f, $"BodyHitZone 世界 Y 越界：{bodyTr.position.y:F2}m");
                Assert(bodyWorldR >= 0.6f && bodyWorldR <= 1.8f && bodyWorldH >= 3.0f && bodyWorldH <= 5.5f,
                    $"BodyHitZone 世界尺寸越界：r={bodyWorldR:F2}m, h={bodyWorldH:F2}m");

                Assert(boss.chestWeakPointZone != null, "缺少 chestWeakPointZone");
                var weakTr = boss.chestWeakPointZone.transform;
                var weakCol = weakTr.GetComponent<SphereCollider>();
                float weakWorldR = weakCol.radius * weakTr.lossyScale.y;
                Assert(weakTr.position.y >= 1.6f && weakTr.position.y <= 3.8f, $"ChestWeakPoint 世界 Y 越界：{weakTr.position.y:F2}m");
                Assert(weakWorldR >= 0.35f && weakWorldR <= 1.0f, $"ChestWeakPoint 世界半径越界：{weakWorldR:F2}m");
                Assert(boss.chestCoreRenderer != null && boss.chestCoreRenderer.sharedMaterial != null,
                    "ChestCoreRenderer 必须绑定有效 URP 材质");

                Assert(boss.projectileMuzzle != null, "缺少 projectileMuzzle");
                Vector3 muzzleW = boss.projectileMuzzle.position;
                Assert(muzzleW.y >= 1.0f && muzzleW.y <= 3.8f && Mathf.Abs(muzzleW.x) <= 2.5f && Mathf.Abs(muzzleW.z) <= 2.5f,
                    $"ProjectileMuzzle 世界坐标异常（疑受根缩放放大）：{muzzleW}");

                Assert(boss.slamTelegraphObject != null, "缺少 slamTelegraphObject");
                var teleTr = boss.slamTelegraphObject.transform;
                var teleMr = teleTr.GetComponent<MeshRenderer>();
                Assert(teleMr != null && teleMr.sharedMaterial != null, "SlamTelegraph 必须绑定持久化 URP 材质（严禁粉色丢失材质）");
                Assert(teleTr.position.y >= 0.01f && teleTr.position.y <= 0.12f, $"SlamTelegraph 世界高度未贴地：{teleTr.position.y:F3}m");
                Assert(Mathf.Abs(teleTr.lossyScale.z - boss.profile.slamLength) <= 0.2f &&
                       Mathf.Abs(teleTr.lossyScale.x - boss.profile.slamHalfWidth * 2f) <= 0.2f,
                    $"SlamTelegraph 世界尺度与 Profile 不符：actual={teleTr.lossyScale}, expected=({boss.profile.slamHalfWidth * 2f:F2}, 0.03, {boss.profile.slamLength:F2})");

                // 校验 URP 发光射弹预制体
                Assert(boss.mechanismProjectilePrefab != null && boss.sweepWavePrefab != null,
                    "Boss 预制体必须分别绑定 mechanismProjectilePrefab 与 sweepWavePrefab");
                VerifyProjectilePrefabVisuals(boss.mechanismProjectilePrefab, "MechanismOrb");
                VerifyProjectilePrefabVisuals(boss.sweepWavePrefab, "SweepWave");
                Assert(boss.profile.chainBreakClip && boss.profile.weightLandingClip &&
                       boss.profile.chainBreakClip != boss.profile.weightLandingClip,
                    "破衡断链与砝码触地须独立配置。");
                Assert(boss.profile.sweepHitClip && boss.profile.sweepHitClip != boss.profile.sweepBlockClip &&
                       boss.profile.sweepHitClip != boss.profile.sweepReleaseClip && boss.profile.sweepHitClip != boss.profile.sweepFlightClip,
                    "平扫实际损血应使用独立的受击声。");
                Assert(boss.profile.sweepBlockClip && boss.profile.sweepBlockClip != boss.profile.sweepReleaseClip &&
                       boss.profile.sweepBlockClip != boss.profile.sweepFlightClip,
                    "平扫格挡应使用独立的卸风声。");
                Assert(boss.profile.sweepReleaseClip && boss.profile.sweepFlightClip &&
                       boss.profile.sweepReleaseClip != boss.profile.sweepFlightClip &&
                       boss.profile.sweepFlightClip.length + .01f >= boss.profile.sweepWaveRange / boss.profile.sweepWaveSpeed,
                    "平扫离臂与掠风应独立，风声应覆盖最大常速飞行时间。");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(inst);
            }

            passed.Add("PrefabAnchors+GenericAnimator13States+URPProjectiles");
        }

        internal static void StepAnimatedBoss(TaiyiBossController boss, float dt)
        {
            // EditMode has no automatic Animator evaluation or LateUpdate. Animator.speed already carries TimeFix.
            boss.TickBoss(dt * boss.TimeFix, deferAnimatedRelease: true);
            boss.animator.Update(dt);
            boss.FlushAnimatedRelease();
        }

        static int StateHash(string name) => Animator.StringToHash("Base Layer." + name);

        static void VerifyRuntimeAnimatorStateTraversal(List<string> passed)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TaiyiBossSetupBuilder.BossPrefabPath);
            var bossInst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var playerGo = new GameObject("TempAnimCheckPlayer");
            var player = playerGo.AddComponent<DummyDamageReceiver>();
            var baked = new Mesh();
            try
            {
                playerGo.transform.position = new Vector3(0f, 0f, 6.2f);
                player.RegisterInEditMode();
                bossInst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var boss = bossInst.GetComponent<TaiyiBossController>();
                var animator = boss.animator;
                var skin = bossInst.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
                var bones = skin.bones;
                Assert(skin.sharedMesh && bones.Length == 76 && bones.All(bone => bone),
                    "V4 应有一个合并蒙皮和 76 根有效蒙皮骨");

                Transform FindBone(string name) => bones.Single(bone => bone.name == name);
                var beam = FindBone("Taiyi_BalanceBeam");
                var leftPan = FindBone("Taiyi_ScalePan_L");
                var rightPan = FindBone("Taiyi_ScalePan_R");
                var hangers = new[] { FindBone("Hanger_L"), FindBone("Hanger_R") };
                var pans = new[] { leftPan, rightPan };
                var weights = skin.sharedMesh.boneWeights;
                Assert(weights.Length == skin.sharedMesh.vertexCount, "V4 蒙皮权重未覆盖顶点");
                Assert(bones.Count(bone => bone.name.StartsWith("Chain_", StringComparison.Ordinal)) == 30,
                    "V4 应有左右各五路、每路三段独立悬链");
                Assert(boss.projectileMuzzle && boss.projectileMuzzle.IsChildOf(rightPan),
                    "机制巨弹发射口必须跟随右秤盘骨");

                int[] RigidVertices(Transform bone)
                {
                    int index = Array.IndexOf(bones, bone);
                    var vertices = Enumerable.Range(0, weights.Length)
                        .Where(i => weights[i].boneIndex0 == index && weights[i].weight0 > 0.5f).ToArray();
                    Assert(vertices.Length > 0 && vertices.All(i => weights[i].weight0 >= 0.999f),
                        $"V4 刚性悬挂零件没有绑定独立蒙皮顶点：{bone.name}");
                    return vertices;
                }

                RigidVertices(beam);
                foreach (var hanger in hangers)
                    RigidVertices(hanger);
                var panVertices = pans.Select(RigidVertices).ToArray();
                Assert(panVertices.All(indices => indices.Length >= 100), "左右秤盘都必须有可量测的蒙皮表面");

                var ends = new List<(Transform end, Vector3 endLocal, Transform pan, Vector3 panLocal)>();
                for (int side = 0; side < pans.Length; side++)
                {
                    string label = side == 0 ? "L" : "R";
                    for (int branch = 1; branch <= 5; branch++)
                    {
                        for (int link = 1; link <= 3; link++)
                            RigidVertices(FindBone($"Chain_{label}_{branch}_{link}"));
                        var endBone = FindBone($"Chain_{label}_{branch}_3");
                        Vector3 socket = 2f * endBone.position - endBone.parent.position;
                        ends.Add((endBone, endBone.InverseTransformPoint(socket), pans[side], pans[side].InverseTransformPoint(socket)));
                    }
                }

                boss.EnsureInitialized();
                animator.enabled = true;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.speed = 1f;
                animator.Rebind();
                animator.Update(0f);
                skin.BakeMesh(baked);
                float height = baked.bounds.size.y * Mathf.Abs(skin.transform.lossyScale.y);
                Assert(float.IsFinite(height) && height > 2f, $"V4 蒙皮参考高度无效：{height:F3} m");

                const float dt = 1f / 30f;
                var vertices = new List<Vector3>(skin.sharedMesh.vertexCount);
                var initialPan = pans.Select(pan => pan.position).ToArray();
                var initialBeam = beam.localRotation;
                float maxBeam = 0f, maxTilt = 0f, maxGap = 0f;
                float slamLow = float.PositiveInfinity, impactLow = float.PositiveInfinity;
                float sweepTravel = 0f, shootTravel = 0f;
                float maxDrop = 0f, maxLift = 0f;
                int samples = 0;
                var slam = StateHash("SlamAttack");
                var sweep = StateHash("SweepAttack");
                var shoot = StateHash("Shoot");
                var idle = StateHash("Idle");
                var stunEnter = StateHash("StunEnter");
                var stunHold = StateHash("StunHold");
                var stunRecover = StateHash("StunRecover");
                var paralyzeEnter = StateHash("ParalyzeEnter");
                var paralyzeHold = StateHash("ParalyzeHold");
                var deathParalyzed = StateHash("DeathFromParalyzed");

                (float left, float right) CaptureGeometry()
                {
                    skin.BakeMesh(baked);
                    baked.GetVertices(vertices);
                    var world = skin.localToWorldMatrix;
                    float FloorDistance(int i) => world.MultiplyPoint3x4(vertices[i]).y - bossInst.transform.position.y;
                    float floor = float.PositiveInfinity;
                    for (int i = 0; i < vertices.Count; i++)
                        floor = Mathf.Min(floor, FloorDistance(i));
                    var low = (left: panVertices[0].Min(FloorDistance), right: panVertices[1].Min(FloorDistance));
                    maxDrop = Mathf.Max(maxDrop, -floor);
                    maxLift = Mathf.Max(maxLift, floor);
                    maxBeam = Mathf.Max(maxBeam, Quaternion.Angle(beam.localRotation, initialBeam));
                    foreach (var end in ends)
                        maxGap = Mathf.Max(maxGap, Vector3.Distance(end.end.TransformPoint(end.endLocal), end.pan.TransformPoint(end.panLocal)));

                    for (int i = 0; i < pans.Length; i++)
                    {
                        maxTilt = Mathf.Max(maxTilt, Vector3.Angle(pans[i].up, Vector3.up));
                        Vector3 towardsPan = pans[i].position - hangers[i].position;
                        Assert(towardsPan.y < -0.015f * height,
                            $"秤盘 {pans[i].name} 跳到挂点上方：delta={towardsPan:F3}");
                    }

                    samples++;
                    return low;
                }

                int Step()
                {
                    int damageBefore = player.damageCount;
                    StepAnimatedBoss(boss, dt);
                    var low = CaptureGeometry();
                    int state = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
                    if (state == slam)
                        slamLow = Mathf.Min(slamLow, low.left);
                    if (player.damageCount > damageBefore)
                        impactLow = low.left;
                    if (state == sweep)
                        sweepTravel = Mathf.Max(sweepTravel, Vector3.Distance(rightPan.position, initialPan[1]));
                    if (state == shoot)
                        shootTravel = Mathf.Max(shootTravel, Vector3.Distance(rightPan.position, initialPan[1]));
                    return state;
                }

                void StepUntil(Func<bool> done, float maxSeconds, string message)
                {
                    for (int i = 0; i < Mathf.CeilToInt(maxSeconds / dt) && !done(); i++)
                        Step();
                    Assert(done(), message);
                }

                CaptureGeometry();
                boss.StartEncounter(playerGo.transform);
                StepUntil(() => boss.Phase == TaiyiBossPhase.NormalSweep, 12f, "实战未进入右盘横扫");
                Assert(slamLow < height * 0.035f && impactLow < height * 0.045f && player.damageCount == 1,
                    $"左盘重砸未按动画触地结算：最低={slamLow:F3}m，伤害同帧={impactLow:F3}m，伤害次数={player.damageCount}");
                StepUntil(() => boss.ActiveMechanismProjectile, 18f, "实战未由右盘发出巨弹");
                var projectile = boss.ActiveMechanismProjectile;
                Vector3 expectedMuzzle = boss.projectileMuzzle.position;
                expectedMuzzle.y = Mathf.Max(expectedMuzzle.y, boss.transform.position.y + 0.8f);
                float muzzleError = Vector3.Distance(projectile.transform.position, expectedMuzzle);
                Assert(projectile.Kind == TaiyiProjectileKind.MechanismOrb &&
                       (animator.GetCurrentAnimatorStateInfo(0).fullPathHash == shoot ||
                        animator.GetNextAnimatorStateInfo(0).fullPathHash == shoot) && muzzleError <= 0.01f,
                    $"真实巨弹须在 Shoot 的评估姿态从右盘口离开：误差={muzzleError:F4} m");
                Assert(sweepTravel > height * 0.035f && shootTravel > height * 0.035f,
                    $"V4 右盘未实际随横扫和发射摆动：sweep={sweepTravel:F3}m shoot={shootTravel:F3}m");
                passed.Add("V4AnimatorWeightedSuspension+LeftPanSlam+RightPanSweepAndRelease");

                CleanupAllProjectiles();
                boss.ResetEncounter();
                animator.Rebind();
                animator.Update(0f);
                boss.StartEncounter(playerGo.transform);
                StepUntil(() => boss.Phase == TaiyiBossPhase.MechanicCharge, 18f, "未进入可破衡的蓄力状态");
                Assert(boss.Entity.ReceiveHit("anim_check_break", boss.profile.chargeInterruptDamageThreshold + 5f, 20f, boss.chestWeakPointZone),
                    "蓄力弱点打断命中应生效");
                Assert(boss.Phase == TaiyiBossPhase.BreakStunned, "击破弱点应立即进入 BreakStunned");

                int stunEntries = 0, prev = 0, holdFrames = 0;
                bool recovered = false, returnedToIdle = false;
                for (int i = 0; i < Mathf.CeilToInt((boss.profile.breakStunSeconds + 4f) / dt) && !returnedToIdle; i++)
                {
                    int state = Step();
                    if (state == stunEnter && prev != stunEnter) stunEntries++;
                    if (state == stunHold && boss.Phase == TaiyiBossPhase.BreakStunned) holdFrames++;
                    if (state == stunRecover) recovered = true;
                    returnedToIdle = recovered && state == idle;
                    prev = state;
                }
                Assert(stunEntries == 1 && holdFrames >= FpsFrames(1f) && recovered && returnedToIdle,
                    $"破衡姿态必须完整经过进入、保持与恢复：enter={stunEntries} hold={holdFrames} recover={recovered} idle={returnedToIdle}");

                boss.TriggerGreatBalanceSuppression();
                bool sawEntry = false;
                int paralyzedFrames = 0;
                for (int i = 0; i < FpsFrames(3f); i++)
                {
                    int state = Step();
                    sawEntry |= state == paralyzeEnter;
                    if (state == paralyzeHold && boss.Phase == TaiyiBossPhase.SuppressedParalyzed)
                        paralyzedFrames++;
                }
                Assert(sawEntry && paralyzedFrames >= FpsFrames(1f), "大衡瘫痪不能跳过进入或持续保持");
                Assert(boss.ExecuteSealFinisher(playerGo.transform), "大衡瘫痪期应能执行封印终结");
                for (int i = 0; i < FpsFrames(4f); i++)
                {
                    int state = Step();
                    Assert(state != idle && state != stunRecover, "封印终结后太仪重新站起");
                }
                var final = animator.GetCurrentAnimatorStateInfo(0);
                Assert(final.fullPathHash == deathParalyzed && final.normalizedTime >= 0.99f, "封印应播完低姿倒地并停在末态");
                var finalPose = bones.Select(bone => (bone.position, bone.rotation)).ToArray();
                for (int i = 0; i < FpsFrames(0.5f); i++)
                    Step();
                Assert(bones.Select((bone, i) => Vector3.Distance(bone.position, finalPose[i].position) <= 0.001f &&
                        Quaternion.Angle(bone.rotation, finalPose[i].rotation) <= 0.1f).All(same => same),
                    "倒地末态仍在驱动骨骼");

                Assert(maxBeam > 4f && maxTilt < 30f && maxGap < 0.04f &&
                       maxDrop < 0.04f && maxLift < 0.04f,
                    $"V4 天平运动、重力或触地异常：beam={maxBeam:F1}° tilt={maxTilt:F1}° chainGap={maxGap:F3}m floor=-{maxDrop:F3}..+{maxLift:F3}m");
                Debug.Log($"[TaiyiBossChecks] V4 sampled={samples} height={height:F3}m leftSlam={slamLow:F3}m " +
                    $"damageLeftPan={impactLow:F3}m rightSweep={sweepTravel:F3}m rightShoot={shootTravel:F3}m " +
                    $"beam={maxBeam:F1}° tilt={maxTilt:F1}° chainGap={maxGap:F3}m floor=-{maxDrop:F3}..+{maxLift:F3}m muzzleError={muzzleError:F4}m");

                int FpsFrames(float seconds) => Mathf.RoundToInt(seconds / dt);
            }
            finally
            {
                player.UnregisterInEditMode();
                CleanupAllProjectiles();
                UnityEngine.Object.DestroyImmediate(baked);
                UnityEngine.Object.DestroyImmediate(bossInst);
                UnityEngine.Object.DestroyImmediate(playerGo);
            }

            passed.Add("RuntimeAnimator3StageStun+ParalyzeSealHold");
        }

        static void VerifyProjectilePrefabVisuals(TaiyiBossProjectile prefab, string label)
        {
            Assert(prefab != null, $"{label} 预制体为空");
            Assert(prefab.GetComponentsInChildren<Collider>(true).Length == 0, $"{label} 预制体不应自带物理 Collider");
            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            Assert(renderers.Length > 0 && renderers.All(r => r.sharedMaterial != null), $"{label} 预制体缺少有效 URP 材质");
            Assert(prefab.GetComponentInChildren<Light>(true) != null, $"{label} 预制体应包含点光源");
            Assert(prefab.GetComponentInChildren<TrailRenderer>(true) != null, $"{label} 预制体应包含拖尾渲染器");
        }

        static void VerifyRealProjectileFlightHitBlockAndParry(UnityEngine.SceneManagement.Scene scene, List<string> passed)
        {
            CleanupAllProjectiles();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TaiyiBossSetupBuilder.BossPrefabPath);
            Assert(prefab != null, "缺少首领预制体");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "TempArenaFloor";
            floor.transform.position = new Vector3(0f, -0.5f, 4f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);

            var playerGo = new GameObject("TempRealFlightPlayer");
            playerGo.transform.position = new Vector3(0f, 0f, 8.5f);
            var player = playerGo.AddComponent<DummyDamageReceiver>();
            player.RegisterInEditMode();

            var bossInst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            bossInst.transform.position = Vector3.zero;
            bossInst.transform.rotation = Quaternion.identity;
            Physics.SyncTransforms();

            var boss = bossInst.GetComponent<TaiyiBossController>();
            boss.target = playerGo.transform;
            boss.EnsureInitialized();

            try
            {
                // A. 校验 SweepWave 真实贴地飞行（举盾无伤格挡）：不撞 Boss 自身碰撞体、不撞地面
                boss.StartEncounter(playerGo.transform);
                StepUntilPhase(boss, TaiyiBossPhase.NormalSweep, 12f);
                player.damageCount = 0;
                player.totalDamage = 0f;
                player.parryCount = 0;

                var sweepWave1 = StepUntilProjectileSpawned(boss, TaiyiProjectileKind.SweepWave, 5f);
                Assert(sweepWave1 != null, "常态技2应生成真实 URP SweepWave");
                Assert(Mathf.Abs(sweepWave1.transform.position.y - 0.90f) <= 0.15f,
                    $"SweepWave 应贴平 ~0.9m 高度飞行，实为 Y={sweepWave1.transform.position.y:F2}m");

                // B. 举盾格挡 SweepWave -> 0 伤害 + 触发护盾格挡计数
                Vector3 waveStartPos = sweepWave1.transform.position;
                Vector3 waveStartFwd = sweepWave1.transform.forward;
                player.parryActive = true;
                int waveSteps = 0;
                for (int i = 0; i < 60 && !sweepWave1.IsFinished; i++)
                {
                    sweepWave1.Advance(0.05f);
                    waveSteps++;
                }
                string waveEndPos = sweepWave1 ? sweepWave1.transform.position.ToString("F2") : "destroyed";
                Assert(player.parryCount == 1 && player.damageCount == 0,
                    $"举盾格挡 SweepWave 应无伤拦截 (parry={player.parryCount}, dmg={player.damageCount}, steps={waveSteps}, start={waveStartPos:F2}, fwd={waveStartFwd:F2}, end={waveEndPos}, finished={sweepWave1.IsFinished}, active={player.isActiveAndEnabled})");

                // C. 机制技 MechanismOrb（无护盾）真实飞行 -> 命中玩家扣血
                player.parryActive = false;
                StepUntilPhase(boss, TaiyiBossPhase.MechanicCharge, 12f);
                StepUntilPhase(boss, TaiyiBossPhase.MechanicProjectile, 8f);
                var orbHit = StepUntilProjectileSpawned(boss, TaiyiProjectileKind.MechanismOrb, 3f);
                Assert(orbHit != null, "机制阶段2应发射真实 URP MechanismOrb");
                for (int i = 0; i < 60 && !orbHit.IsFinished; i++)
                    orbHit.Advance(0.05f);
                Assert(player.damageCount == 1 && Mathf.Approximately(player.totalDamage, boss.profile.mechanismProjectileDamage),
                    $"无盾时 MechanismOrb 应直飞命中玩家 (dmgCount={player.damageCount}, total={player.totalDamage})");

                // D. 机制技 MechanismOrb（举盾弹反）-> 实时飞行弹反回 Boss 胸口弱点并触发 BreakStunned
                string breakReason = null;
                boss.BalanceBroken += (_, r) => breakReason = r;

                StepUntilPhase(boss, TaiyiBossPhase.MechanicCharge, 25f);
                StepUntilPhase(boss, TaiyiBossPhase.MechanicProjectile, 8f);
                var orbParry = StepUntilProjectileSpawned(boss, TaiyiProjectileKind.MechanismOrb, 3f);
                Assert(orbParry != null, "第二轮机制阶段2应发射 MechanismOrb");

                player.parryActive = true;
                int parryBefore = player.parryCount;
                bool sawReturning = false;
                for (int i = 0; i < 120 && !orbParry.IsFinished; i++)
                {
                    orbParry.Advance(0.05f);
                    if (orbParry.IsReturning) sawReturning = true;
                }
                Assert(sawReturning && player.parryCount == parryBefore + 1, "举盾应触发 MechanismOrb 弹反折返");
                Assert(boss.Phase == TaiyiBossPhase.BreakStunned && breakReason == "parry_return",
                    $"弹反巨弹命中 Boss 胸口应触发 BreakStunned (phase={boss.Phase}, reason={breakReason})");

                // 在八角考场前沿验证真实弹体，其间玩家可在预警后横移。
                void ResetAtEdge()
                {
                    boss.ResetEncounter();
                    CleanupAllProjectiles();
                    playerGo.transform.position = Vector3.forward * 27.5f;
                    player.parryActive = false;
                    player.damageCount = 0;
                    player.totalDamage = 0f;
                    boss.StartEncounter(playerGo.transform);
                    StepUntilPhase(boss, TaiyiBossPhase.NormalSweep, 12f);
                }
                ResetAtEdge();
                var lane = boss.vfxController.sweepTelegraphObject.transform;
                var locked = lane.forward;
                var start = lane.position - locked * (lane.lossyScale.z * 0.5f);
                Assert(lane.gameObject.activeSelf && Mathf.Abs(lane.lossyScale.z - boss.profile.sweepWaveRange) < 0.01f,
                    "平扫预警应覆盖全射程");
                playerGo.transform.position += Vector3.right * 4f;
                var missed = StepUntilProjectileSpawned(boss, TaiyiProjectileKind.SweepWave, 3f);
                Assert(missed && Vector3.Angle(locked, missed.transform.forward) < 0.1f &&
                    Vector3.ProjectOnPlane(missed.transform.position - start, Vector3.up).magnitude < 0.01f,
                    "横移后平扫出射点与方向必须和原预警一致");
                for (int i = 0; i < 120 && !missed.IsFinished; i++) missed.Advance(0.05f);
                Assert(missed.IsFinished && player.damageCount == 0, "平扫不追踪横移玩家");
                ResetAtEdge();
                var far = StepUntilProjectileSpawned(boss, TaiyiProjectileKind.SweepWave, 3f);
                far.Advance(1f);
                Assert(player.damageCount == 0 && !far.IsFinished, "远处玩家不应被提前命中");
                for (int i = 0; i < 120 && !far.IsFinished; i++) far.Advance(0.05f);
                Assert(player.damageCount == 1 && Mathf.Approximately(player.totalDamage, boss.profile.sweepWaveDamage),
                    "远端平扫接触仅伤害一次");
                StepUntilPhase(boss, TaiyiBossPhase.MechanicProjectile, 16f);
                var returning = StepUntilProjectileSpawned(boss, TaiyiProjectileKind.MechanismOrb, 3f);
                player.parryActive = true;
                breakReason = null;
                for (int i = 0; i < 210 && returning && !returning.IsFinished; i++)
                {
                    boss.TickBoss(0.05f);
                    if (returning && !returning.IsFinished) returning.Advance(0.05f);
                }
                Assert(boss.Phase == TaiyiBossPhase.BreakStunned && breakReason == "parry_return",
                    "首领与弹体同时计时，远端弹反必须回到胸口");
                passed.Add("SweepLaneLock+27.5mDodgeHit+DualClockParry");
                // E. 校验 TimeManager 0.1x 同步缩放真实 Animator.speed
                var tm = TimeManager.Instance;
                object src = new object();
                boss.RegisterToTimeManager();
                tm.PushRequest(scene, src, TimeScaleTargetMask.AllExceptPlayer, TimeScaleCategory.GlyphFocus, 0.1f);
                Assert(Mathf.Approximately(boss.animator.speed, 0.1f), $"0.1x 心境时间下 Animator.speed 应为 0.1，实为 {boss.animator.speed}");
                tm.CancelRequest(src);
                Assert(Mathf.Approximately(boss.animator.speed, 1.0f), $"恢复正常时间后 Animator.speed 应恢复 1.0，实为 {boss.animator.speed}");
                boss.UnregisterFromTimeManager();
            }
            finally
            {
                player.UnregisterInEditMode();
                foreach (var p in UnityEngine.Object.FindObjectsByType<TaiyiBossProjectile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (p) UnityEngine.Object.DestroyImmediate(p.gameObject);
                UnityEngine.Object.DestroyImmediate(bossInst);
                UnityEngine.Object.DestroyImmediate(playerGo);
                UnityEngine.Object.DestroyImmediate(floor);
            }

            passed.Add("RealProjectileFlight+ShieldBlock+ParryBreak+AnimatorTimeScale");
        }

        static void CleanupAllProjectiles()
        {
            foreach (var p in UnityEngine.Object.FindObjectsByType<TaiyiBossProjectile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (p) UnityEngine.Object.DestroyImmediate(p.gameObject);
        }

        static TaiyiBossProjectile StepUntilProjectileSpawned(TaiyiBossController boss, TaiyiProjectileKind kind, float maxSeconds)
        {
            float elapsed = 0f;
            while (elapsed < maxSeconds)
            {
                var found = UnityEngine.Object.FindObjectsByType<TaiyiBossProjectile>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .FirstOrDefault(p => p && !p.IsFinished && p.Owner == boss && p.Kind == kind);
                if (found) return found;
                boss.TickBoss(0.05f);
                elapsed += 0.05f;
            }
            return UnityEngine.Object.FindObjectsByType<TaiyiBossProjectile>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(p => p && !p.IsFinished && p.Owner == boss && p.Kind == kind);
        }

        static void StepUntilPhase(TaiyiBossController boss, TaiyiBossPhase target, float maxSeconds)
        {
            float elapsed = 0f;
            while (elapsed < maxSeconds && boss.Phase != target)
            {
                boss.TickBoss(0.1f);
                elapsed += 0.1f;
            }
            Assert(boss.Phase == target, $"在 {maxSeconds}s 内未能进入目标阶段 {target}，当前为 {boss.Phase}");
        }

        static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
