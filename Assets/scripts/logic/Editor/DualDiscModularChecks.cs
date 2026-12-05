#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NeuGameMRTools.Runtime.Components;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEngine;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>双盘解谜拆分模块、事件总线、零轮询目标及首章兼容协调器确定性回归校验。</summary>
    public static class DualDiscModularChecks
    {
        const string ReportPath = "Logs/dual-disc-modular-checks.txt";

        [MenuItem("NarutoVR/检查/双盘模块化与事件驱动校验")]
        public static void RunBatch()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("请退出播放模式后运行双盘模块化与事件驱动校验。");

            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, DateTimeOffset.Now.ToString("o") + "\n");

            int passed = 0;
            Check("独立双盘模块 ConcentricDiscPuzzleInteractable 无 OpeningLeafPuzzle 依赖完成解谜、音效、FlowNode 与 WorldTriggerEvents", VerifyStandaloneDiscPuzzleAndAudio, ref passed);
            Check("独立铜叶模块 CopperLeafPickupInteractable 监听双盘 Solved 事件解锁并由 SnapZone.OnSnapCompleted 自动入匣", VerifyStandaloneCopperLeafEventFlow, ref passed);
            Check("独立腕匣校验 WristVerifierTrigger 边沿触发与 WorldTriggerChapterObjective 零 Update 轮询推进", VerifyWristVerifierAndZeroPollingObjective, ref passed);
            Check("向后兼容壳 OpeningLeafPuzzle 委托三子模块运行、防重复拾取注册及事件驱动盒盖显隐", VerifyOpeningLeafPuzzleCoordinator, ref passed);
            Check("OpeningTrialChapter 消除 Update VerifyWrist 轮询并按事件推进教学阶段", VerifyOpeningTrialChapterEventWiring, ref passed);

            File.AppendAllText(ReportPath, $"PASS TOTAL={passed}\nPASS END\n");
            Debug.Log($"双盘模块化与事件驱动校验通过：{passed} 项。报告：{ReportPath}");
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

        static void VerifyStandaloneDiscPuzzleAndAudio()
        {
            var root = new GameObject("StandaloneDiscRoot");
            var outerDisc = new GameObject("OuterDisc");
            var innerDisc = new GameObject("InnerDisc");
            var outerHandle = new GameObject("OuterHandle");
            var innerHandle = new GameObject("InnerHandle");
            var solvedFlow = ScriptableObject.CreateInstance<FlowNodeSO>();
            var audioProfile = ScriptableObject.CreateInstance<InteractableAudioProfile>();
            var dummyClip = AudioClip.Create("DualDiscSolvedDummy", 128, 1, 44100, false);
            var playerRoot = CreateReadyMockPlayer(out var rpg, out _, out string tempDir);

            List<WorldTriggerNotice> busNotices = new();
            IDisposable sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, busNotices.Add, root);

            try
            {
                outerDisc.transform.SetParent(root.transform, false);
                innerDisc.transform.SetParent(root.transform, false);
                outerHandle.transform.SetParent(outerDisc.transform, false);
                outerHandle.transform.position = new Vector3(0f, 0f, 0.30f);
                innerHandle.transform.SetParent(innerDisc.transform, false);
                innerHandle.transform.position = new Vector3(0f, 0f, 0.15f);

                solvedFlow.flowId = "flow.ch01.discs_solved";
                audioProfile.interactClips = new[] { dummyClip };
                audioProfile.interactVolume = 0.7f;

                var puzzle = root.AddComponent<ConcentricDiscPuzzleInteractable>();
                puzzle.managedByCoordinator = true;
                puzzle.rpg = rpg;
                puzzle.outerDisc = outerDisc.transform;
                puzzle.innerDisc = innerDisc.transform;
                puzzle.outerHandle = outerHandle.transform;
                puzzle.innerHandle = innerHandle.transform;
                puzzle.solvedFlowNode = solvedFlow;
                puzzle.audioProfile = audioProfile;
                puzzle.outerStartDegrees = 4f;
                puzzle.innerStartDegrees = -3f;
                puzzle.tolerance = 6f;
                puzzle.settleSeconds = 0.25f;

                int solvedEvents = 0;
                int restoredEvents = 0;
                puzzle.Solved += () => solvedEvents++;
                puzzle.StateRestored += _ => restoredEvents++;
                puzzle.RestoreFromProgress();

                Assert(!puzzle.IsSolved && restoredEvents == 1, "初始还原应保持未解并触发 StateRestored");
                Assert(puzzle.CanDemonstrate(outerHandle.transform) && !puzzle.CanDemonstrate(innerHandle.transform),
                    "外盘未齐前仅应引导外盘把手");

                var discsField = typeof(ConcentricDiscPuzzleInteractable).GetField("discs", BindingFlags.Instance | BindingFlags.NonPublic);
                var discs = (DiscAlignmentState)discsField.GetValue(puzzle);
                discs.Release();

                puzzle.TickPuzzle(0.15f);
                Assert(!puzzle.IsSolved && solvedEvents == 0, "不足 settleSeconds 不得提前结算");

                var checkMethod = typeof(ConcentricDiscPuzzleInteractable).GetMethod("CheckAlignment", BindingFlags.Instance | BindingFlags.NonPublic);
                checkMethod.Invoke(puzzle, new object[] { 0.20f });

                Assert(puzzle.IsSolved && solvedEvents == 1, "达标后应只结算一次并触发 Solved 事件");
                Assert(rpg.IsFlowDone(solvedFlow), "独立双盘结算应直接写入 FlowNodeSO");
                Assert(puzzle.AudioPlayCount == 1 && puzzle.LastPlayedClip == dummyClip, "应经统一共享播放器播放 InteractableAudioProfile 音效");
                Assert(busNotices.Count == 1 && busNotices[0].Source == puzzle &&
                    busNotices[0].Verb == WorldTriggerVerbs.Solved && busNotices[0].FlowId == "flow.ch01.discs_solved",
                    "必须向 WorldTriggerEvents 发布 Solved 与 FlowId");

                puzzle.outerStartDegrees = 45f;
                puzzle.innerStartDegrees = 20f;
                puzzle.RestoreFromProgress();
                Assert(puzzle.IsSolved && Mathf.Approximately(puzzle.OuterDegrees, 0f) && Mathf.Approximately(puzzle.InnerDegrees, 0f),
                    "RestoreFromProgress 应依据 FlowNodeSO 恢复已对齐双盘角度");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(root);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(solvedFlow);
                Obj.DestroyImmediate(audioProfile);
                Obj.DestroyImmediate(dummyClip);
                CleanupTempDir(tempDir);
            }
        }

        static void VerifyStandaloneCopperLeafEventFlow()
        {
            var discGo = new GameObject("DiscSource");
            var leafRoot = new GameObject("StandaloneLeaf");
            var leafObj = new GameObject("LeafMesh");
            var prizeRest = new GameObject("PrizeRest");
            var slotEntry = new GameObject("SlotEntry");
            var slotGo = new GameObject("WristSlot", typeof(SnapZone));
            var flowCollected = ScriptableObject.CreateInstance<FlowNodeSO>();
            var flowSeated = ScriptableObject.CreateInstance<FlowNodeSO>();
            var playerRoot = CreateReadyMockPlayer(out var rpg, out _, out string tempDir);

            List<WorldTriggerNotice> notices = new();
            IDisposable sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, notices.Add, leafRoot);

            try
            {
                flowCollected.flowId = "flow.ch01.leaf_collected";
                flowSeated.flowId = "flow.ch01.leaf_seated";

                var disc = discGo.AddComponent<ConcentricDiscPuzzleInteractable>();
                disc.managedByCoordinator = true;

                var slot = slotGo.GetComponent<SnapZone>();
                slotGo.transform.position = new Vector3(0.4f, 1.0f, 0.2f);
                slotEntry.transform.position = new Vector3(0.4f, 1.0f, 0.1f);
                prizeRest.transform.position = new Vector3(0f, 1.0f, 0f);
                leafObj.transform.position = prizeRest.transform.position;

                var leaf = leafRoot.AddComponent<CopperLeafPickupInteractable>();
                leaf.rpg = rpg;
                leaf.leaf = leafObj;
                leaf.prizeRest = prizeRest.transform;
                leaf.slotEntry = slotEntry.transform;
                leaf.slot = slot;
                leaf.unlockTriggerSource = disc;
                leaf.unlockTriggerVerb = WorldTriggerVerbs.Solved;
                leaf.collectedFlowNode = flowCollected;
                leaf.seatedFlowNode = flowSeated;
                leaf.autoCommitInventoryAndSeat = true;
                leaf.RestoreFromProgress();

                Assert(!leaf.CanDemonstrate(leafObj.transform), "双盘未发出 Solved 前铜叶不得开放引导与拾取");

                WorldTriggerEvents.Publish(disc, WorldTriggerVerbs.Solved, "flow.ch01.discs_solved");
                Assert(leaf.CanDemonstrate(leafObj.transform), "收到 WorldTriggerEvents.Solved 后铜叶应自动解锁");

                double now = Time.realtimeSinceStartupAsDouble;
                var obs = new PlayerHandObservation
                {
                    rightValid = true,
                    rightObserved = now,
                    rightTip = leafObj.transform.position,
                    pinchValid = true,
                    pinchDistance = 0.015f,
                    pinchSource = "test"
                };
                Assert(leaf.TryPickup(leafObj.transform, false, obs) && leaf.IsTaken, "解锁后铜叶应可独立拾取");
                Assert(rpg.IsFlowDone(flowCollected), "拾取后应记录 collectedFlowNode");
                Assert(notices.Any(n => n.Source == leaf && n.Verb == WorldTriggerVerbs.Collected),
                    "拾取后应发布 Collected 通用事件");

                // SnapZone.TrySnapObject 在非 PlayMode 会按契约拒绝，因此在 EditMode 直接激发 SnapZone.OnSnapCompleted 事件验证铜叶订阅链路
                FieldInfo onSnapCompletedField = typeof(SnapZone).GetField("OnSnapCompleted", BindingFlags.Instance | BindingFlags.NonPublic);
                (onSnapCompletedField?.GetValue(slot) as Action<GameObject>)?.Invoke(leafObj);

                Assert(leaf.IsSeated, "SnapZone.OnSnapCompleted 触发后独立铜叶组件应自动 Seat");
                Assert(rpg.IsFlowDone(flowSeated), "入匣后应记录 seatedFlowNode");
                Assert(notices.Any(n => n.Source == leaf && n.Verb == WorldTriggerVerbs.Seated),
                    "入匣后应发布 Seated 通用事件");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(discGo);
                Obj.DestroyImmediate(leafRoot);
                Obj.DestroyImmediate(leafObj);
                Obj.DestroyImmediate(prizeRest);
                Obj.DestroyImmediate(slotEntry);
                Obj.DestroyImmediate(slotGo);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(flowCollected);
                Obj.DestroyImmediate(flowSeated);
                CleanupTempDir(tempDir);
            }
        }

        static void VerifyWristVerifierAndZeroPollingObjective()
        {
            MethodInfo objectiveUpdate = typeof(WorldTriggerChapterObjective).GetMethod(
                "Update", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            Assert(objectiveUpdate == null, "WorldTriggerChapterObjective 不得声明 Update() 轮询方法");

            var verifierGo = new GameObject("WristVerifier");
            var wristGo = new GameObject("WristSlot", typeof(SnapZone));
            var objectiveGo = new GameObject("VerifyObjective");
            var reqLeafFlow = ScriptableObject.CreateInstance<FlowNodeSO>();
            var verifiedFlow = ScriptableObject.CreateInstance<FlowNodeSO>();
            var playerRoot = CreateReadyMockPlayer(out var rpg, out _, out string tempDir);

            try
            {
                reqLeafFlow.flowId = "flow.prereq.leaf_seated";
                verifiedFlow.flowId = "flow.ch01.wrist_verified";

                var wristSlot = wristGo.GetComponent<SnapZone>();
                wristGo.transform.position = new Vector3(1f, 0f, 0f);
                verifierGo.transform.position = Vector3.zero;

                var verifier = verifierGo.AddComponent<WristVerifierTrigger>();
                verifier.managedByCoordinator = true;
                verifier.rpg = rpg;
                verifier.wristSlot = wristSlot;
                verifier.verifyRadius = 0.20f;
                verifier.prerequisiteCondition = new FlowCondition { requiredFlows = new[] { reqLeafFlow } };
                verifier.verifiedFlowNode = verifiedFlow;

                var objective = objectiveGo.AddComponent<WorldTriggerChapterObjective>();
                objective.triggerSource = verifier;
                objective.verbFilter = WorldTriggerVerbs.Verified;
                objective.satisfiedByFlowNode = verifiedFlow;
                objective.checkFlowOnBegin = false;
                objective.ValidateObjective();

                int stateChanges = 0;
                objective.StateChanged += _ => stateChanges++;
                objective.Begin(rpg);
                Assert(!objective.IsComplete, "校验触发前事件目标不应完成");

                wristGo.transform.position = new Vector3(0.05f, 0f, 0f);
                Assert(!verifier.TickVerification() && !verifier.HasVerified && !objective.IsComplete,
                    "前置 FlowCondition 未满足时不得误触发 WristVerifierTrigger");

                rpg.MarkFlowCompleted(reqLeafFlow);
                int verifiedCount = 0;
                verifier.Verified += () => verifiedCount++;

                Assert(verifier.TickVerification() && verifier.HasVerified && verifiedCount == 1,
                    "满足前置进入半径应边沿触发 Verified 一次");
                Assert(objective.IsComplete && stateChanges == 1,
                    "WorldTriggerChapterObjective 应通过事件总线即时响应达成，无需任何 Update()");
                Assert(!verifier.TickVerification() && verifiedCount == 1,
                    "停留区内下一帧不得重复触发 Verified");
            }
            finally
            {
                Obj.DestroyImmediate(verifierGo);
                Obj.DestroyImmediate(wristGo);
                Obj.DestroyImmediate(objectiveGo);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(reqLeafFlow);
                Obj.DestroyImmediate(verifiedFlow);
                CleanupTempDir(tempDir);
            }
        }

        static void VerifyOpeningLeafPuzzleCoordinator()
        {
            var root = new GameObject("OpeningPuzzleRoot");
            var outerDisc = new GameObject("Outer");
            var innerDisc = new GameObject("Inner");
            var outerHandle = new GameObject("OuterH");
            var innerHandle = new GameObject("InnerH");
            var prizeRest = new GameObject("PrizeRest");
            var slotEntry = new GameObject("SlotEntry");
            var verifierPoint = new GameObject("Verifier");
            var leaf = new GameObject("Leaf");
            var lid = new GameObject("Lid");
            var slotGo = new GameObject("WristSlot", typeof(SnapZone));
            var stage = ScriptableObject.CreateInstance<RpgStageDefinition>();
            var playerRoot = CreateReadyMockPlayer(out var rpg, out _, out string tempDir);

            try
            {
                stage.stageId = "opening.COURT_PUZZLE";
                outerDisc.transform.SetParent(root.transform, false);
                innerDisc.transform.SetParent(root.transform, false);
                outerHandle.transform.SetParent(outerDisc.transform, false);
                innerHandle.transform.SetParent(innerDisc.transform, false);
                prizeRest.transform.SetParent(root.transform, false);
                slotEntry.transform.SetParent(root.transform, false);
                verifierPoint.transform.SetParent(root.transform, false);

                var puzzle = root.AddComponent<OpeningLeafPuzzle>();
                puzzle.rpg = rpg;
                puzzle.outerDisc = outerDisc.transform;
                puzzle.innerDisc = innerDisc.transform;
                puzzle.outerHandle = outerHandle.transform;
                puzzle.innerHandle = innerHandle.transform;
                puzzle.prizeRest = prizeRest.transform;
                puzzle.slotEntry = slotEntry.transform;
                puzzle.verifier = verifierPoint.transform;
                puzzle.leaf = leaf;
                puzzle.lid = lid;
                puzzle.slot = slotGo.GetComponent<SnapZone>();
                puzzle.solvedStage = stage;
                puzzle.Restore(Array.Empty<string>());

                Assert(puzzle.DiscModule && puzzle.LeafModule && puzzle.VerifierModule,
                    "OpeningLeafPuzzle 应自动组合三大独立子模块");
                Assert(lid.activeSelf, "未解谜前盒盖应保持显示");

                FieldInfo sourcesField = typeof(HandPickupQuery).GetField("Sources", BindingFlags.Static | BindingFlags.NonPublic);
                var sources = (List<IHandPickupSource>)sourcesField.GetValue(null);
                Assert(sources.Contains(puzzle) && !sources.Contains(puzzle.LeafModule),
                    "协调器接管拾取注册时不得向 HandPickupQuery 重复注册子模块");

                puzzle.Restore(new[] { "opening.COURT_PUZZLE" });
                Assert(!lid.activeSelf, "恢复已解阶段后事件应同步隐藏盒盖");
            }
            finally
            {
                Obj.DestroyImmediate(root);
                Obj.DestroyImmediate(leaf);
                Obj.DestroyImmediate(lid);
                Obj.DestroyImmediate(slotGo);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(stage);
                CleanupTempDir(tempDir);
            }
        }

        static void VerifyOpeningTrialChapterEventWiring()
        {
            string chapterPath = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", "Assets/scripts/logic/Rpg/OpeningTrialChapter.cs");
            string src = File.ReadAllText(chapterPath);
            int updateStart = src.IndexOf("void Update()", StringComparison.Ordinal);
            int tickHintsStart = src.IndexOf("void TickHints()", StringComparison.Ordinal);
            Assert(updateStart >= 0 && tickHintsStart > updateStart, "应能定位 OpeningTrialChapter.Update 区块");
            string updateBody = src.Substring(updateStart, tickHintsStart - updateStart);
            Assert(!updateBody.Contains("VerifyWrist") && !updateBody.Contains("VerifiesWrist"),
                "OpeningTrialChapter.Update 不得再残留 VerifyWrist/VerifiesWrist 轮询逻辑");
            Assert(src.Contains("case OpeningAction.VerifyWrist:") && src.Contains("puzzle.Verified += onWristVerified"),
                "OpeningTrialChapter.BeginLine 必须改为订阅 puzzle.Verified 事件");
        }

        static GameObject CreateReadyMockPlayer(out LinearRpgController rpg, out PlayerObj playerObj, out string tempDir)
        {
            tempDir = Path.Combine(Path.GetTempPath(), "narutovr-dualdisc-qa-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string savePath = Path.Combine(tempDir, "save.json");

            var root = new GameObject("MockDualDiscPlayer", typeof(LinearRpgController), typeof(SkillInputController));
            rpg = root.GetComponent<LinearRpgController>();
            playerObj = root.GetComponent<PlayerObj>();
            playerObj.Initialize(null);

            var stage = ScriptableObject.CreateInstance<RpgStageDefinition>();
            stage.stageId = "mock.stage.01";
            stage.hideFlags = HideFlags.DontSave;

            var navGo = new GameObject("MockNav");
            navGo.transform.SetParent(root.transform, false);
            var nav = navGo.AddComponent<NavigationNode>();
            nav.nodeId = "cp.mock.01";

            rpg.route = new[] { new StageCheckpoint { stage = stage, checkpoint = nav } };
            rpg.skills = root.GetComponent<SkillInputController>();
            playerObj.Model.Chapter.Configure(new[] { stage.stageId });

            var store = new RpgSaveStore(UnityRpgSaveJson.Instance, savePath, "dual-disc-qa", Array.Empty<string>());
            var coordinator = new CheckpointSaveCoordinator(store, UnityRpgSaveJson.Instance);

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo applyGrowth = typeof(LinearRpgController).GetMethod("ApplyGrowthChange", flags);
            var applyDel = (ProgressionController.CommitGrowth)
                Delegate.CreateDelegate(typeof(ProgressionController.CommitGrowth), rpg, applyGrowth);

            typeof(LinearRpgController).GetField("playerObject", flags)?.SetValue(rpg, playerObj);
            typeof(LinearRpgController).GetField("checkpoints", flags)?.SetValue(rpg, coordinator);
            typeof(LinearRpgController).GetProperty(nameof(LinearRpgController.Growth))?.SetValue(rpg, new ProgressionController(applyDel));
            typeof(LinearRpgController).GetField("initialized", flags)?.SetValue(rpg, true);
            typeof(LinearRpgController).GetField("startCalled", flags)?.SetValue(rpg, true);
            typeof(LinearRpgController).GetField("skillCatalogReady", flags)?.SetValue(rpg, true);
            typeof(LinearRpgController).GetField("stageEntered", flags)?.SetValue(rpg, true);
            typeof(LinearRpgController).GetField("usesSkillResources", flags)?.SetValue(rpg, false);

            return root;
        }

        static void CleanupTempDir(string dir)
        {
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }
}
#endif
