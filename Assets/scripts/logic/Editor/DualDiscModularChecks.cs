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
            Check("右闲左手捏合及握拳抓持双盘外环（独立双手通道）", VerifyLeftHandAndFistOuterRingGrab, ref passed);
            Check("真实 A1_Outer/A1_Inner 缩放下距外把手 90°/180° 处抓取外环旋转外盘且内盘可独立抓取", VerifyScaledOuterRingArbitraryAngleGrab, ref passed);
            Check("首次追踪起手及 >0.2s 追踪中断恢复后抓持外环不被防抖锁定", VerifyFreshTrackingAndGapRecoveryGrab, ref passed);
            Check("内方盘中心提耳手腕扭转与手腕射线远程旋盘独立转动内环", VerifyInnerDiscCentralTwistAndWristRayTurn, ref passed);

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
            var lid = new GameObject("A1_Lid");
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
                lid.transform.SetParent(root.transform, false);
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
                puzzle.rewardLid = lid.transform;
                puzzle.solvedFlowNode = solvedFlow;
                puzzle.audioProfile = audioProfile;
                puzzle.outerStartDegrees = 45f;
                puzzle.innerStartDegrees = 20f;
                puzzle.tolerance = 6f;
                puzzle.settleSeconds = 0.25f;

                int solvedEvents = 0;
                int restoredEvents = 0;
                puzzle.Solved += () => solvedEvents++;
                puzzle.StateRestored += _ => restoredEvents++;
                puzzle.RestoreFromProgress();

                Assert(!puzzle.IsSolved && restoredEvents == 1, "初始还原应保持未解并触发 StateRestored");
                Assert(Quaternion.Angle(lid.transform.localRotation, Quaternion.identity) < 0.1f, "未解谜前盒盖应处于关闭姿态");
                Assert(puzzle.CanDemonstrate(outerHandle.transform) && !puzzle.CanDemonstrate(innerHandle.transform),
                    "外盘未齐前仅应引导外盘把手");

                puzzle.outerStartDegrees = 4f;
                puzzle.innerStartDegrees = -3f;
                puzzle.RestoreFromProgress();
                Assert(!puzzle.CanDemonstrate(outerHandle.transform) && puzzle.CanDemonstrate(innerHandle.transform),
                    "外盘已入容差后应切换引导内盘把手");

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

                for (int i = 0; i < 40; i++)
                    puzzle.TickPuzzle(0.02f);
                Assert(Quaternion.Angle(lid.transform.localRotation, Quaternion.Euler(puzzle.lidOpenEuler)) < 1.0f,
                    "双盘解开后联动盒盖应平滑翻开至目标开盖角度");

                puzzle.outerStartDegrees = 45f;
                puzzle.innerStartDegrees = 20f;
                puzzle.RestoreFromProgress();
                Assert(puzzle.IsSolved && Mathf.Approximately(puzzle.OuterDegrees, 0f) && Mathf.Approximately(puzzle.InnerDegrees, 0f),
                    "RestoreFromProgress 应依据 FlowNodeSO 恢复已对齐双盘角度");
                Assert(Quaternion.Angle(lid.transform.localRotation, Quaternion.Euler(puzzle.lidOpenEuler)) < 1.0f,
                    "RestoreFromProgress 恢复已解状态时盒盖应直接处于打开姿态");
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
            OpeningLeafPuzzle puzzle = null;

            try
            {
                stage.stageId = "opening.COURT_PUZZLE";
                outerDisc.transform.SetParent(root.transform, false);
                innerDisc.transform.SetParent(root.transform, false);
                lid.transform.SetParent(root.transform, false);
                outerHandle.transform.SetParent(outerDisc.transform, false);
                innerHandle.transform.SetParent(innerDisc.transform, false);
                prizeRest.transform.SetParent(root.transform, false);
                slotEntry.transform.SetParent(root.transform, false);
                verifierPoint.transform.SetParent(root.transform, false);

                puzzle = root.AddComponent<OpeningLeafPuzzle>();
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

                // EditMode 下 AddComponent 不会自动触发 Awake/OnEnable，显式调用双方 OnEnable 以验证拾取注册去重。
                InvokeLifecycleMethod(puzzle, "OnEnable");
                InvokeLifecycleMethod(puzzle.LeafModule, "OnEnable");

                FieldInfo sourcesField = typeof(HandPickupQuery).GetField("Sources", BindingFlags.Static | BindingFlags.NonPublic);
                var sources = (List<IHandPickupSource>)sourcesField.GetValue(null);
                Assert(sources.Contains(puzzle) && !sources.Contains(puzzle.LeafModule),
                    "协调器接管拾取注册时不得向 HandPickupQuery 重复注册子模块");

                puzzle.Restore(new[] { "opening.COURT_PUZZLE" });
                Assert(!lid.activeSelf, "恢复已解阶段后事件应同步隐藏盒盖");
            }
            finally
            {
                if (puzzle)
                    InvokeLifecycleMethod(puzzle, "OnDisable");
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
            string rootDir = Path.GetDirectoryName(Application.dataPath) ?? "";
            string chapterPath = Path.Combine(rootDir, "Assets/scripts/logic/Rpg/OpeningTrialChapter.cs");
            if (!File.Exists(chapterPath))
                chapterPath = Path.Combine(rootDir, "Assets/scripts/logic/Rpg/Deprecated/OpeningTrialChapter.cs");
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

        static void VerifyLeftHandAndFistOuterRingGrab()
        {
            var playerRoot = CreateReadyMockPlayer(out var rpg, out _, out string tempDir);
            var root = CreateRealScaleDiscPuzzle(rpg, out var puzzle);

            try
            {
                float startOuter = puzzle.OuterDegrees;
                float startInner = puzzle.InnerDegrees;
                double now = Time.realtimeSinceStartupAsDouble;

                // 1) 右手保持追踪且空闲，左手捏合外盘环缘 (-0.18, 0.04, 0) 并顺时针拖转
                Vector3 grabPos = root.transform.TransformPoint(new Vector3(-0.18f, 0.04f, 0f));
                Vector3 dragPos = root.transform.TransformPoint(new Vector3(-0.12f, 0.04f, 0.134f));
                SetMockHands(rpg,
                    MakePinchHand(grabPos, closed: true, now, "VR_LeftPinch"),
                    MakePinchHand(root.transform.TransformPoint(new Vector3(0.60f, 0.25f, 0f)), closed: false, now, "VR_RightPinch"));

                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.IsGripping && rpg.Input.InteractionOwnsHand,
                    "右手空闲追踪时，左手捏合外盘环缘必须成功抓取");

                now = Time.realtimeSinceStartupAsDouble;
                SetMockHands(rpg,
                    MakePinchHand(dragPos, closed: true, now, "VR_LeftPinch"),
                    MakePinchHand(root.transform.TransformPoint(new Vector3(0.60f, 0.25f, 0f)), closed: false, now, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);

                float outerDelta = Mathf.DeltaAngle(startOuter, puzzle.OuterDegrees);
                float innerDelta = Mathf.DeltaAngle(startInner, puzzle.InnerDegrees);
                Assert(Mathf.Abs(outerDelta) > 5f,
                    $"左手拖动外环后 OuterDegrees 应明显变化（起={startOuter:F2} 现={puzzle.OuterDegrees:F2}）");
                Assert(Mathf.Abs(innerDelta - outerDelta) < 0.05f,
                    $"方圆仪外环联动规则：转动外盘应等量带动内盘（outerDelta={outerDelta:F2}, innerDelta={innerDelta:F2}）");

                // 松开左手并验证左手握拳（tipUnavailable + rightClosed）同样可抓转外环
                now = Time.realtimeSinceStartupAsDouble;
                SetMockHands(rpg,
                    MakePinchHand(dragPos, closed: false, now, "VR_LeftPinch"),
                    MakePinchHand(root.transform.TransformPoint(new Vector3(0.60f, 0.25f, 0f)), closed: false, now, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);
                Assert(!puzzle.IsGripping, "左手张开捏合后应释放双盘");

                float midOuter = puzzle.OuterDegrees;
                float midInner = puzzle.InnerDegrees;
                now = Time.realtimeSinceStartupAsDouble;
                SetMockHands(rpg,
                    MakeFistHand(root.transform.TransformPoint(new Vector3(0.18f, 0.04f, 0f)), closed: true, now),
                    MakePinchHand(root.transform.TransformPoint(new Vector3(0.60f, 0.25f, 0f)), closed: false, now, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.IsGripping, "PICO 握拳（rightClosed 且 tipUnavailable）应能直接抓起外盘");

                now = Time.realtimeSinceStartupAsDouble;
                SetMockHands(rpg,
                    MakeFistHand(root.transform.TransformPoint(new Vector3(0.12f, 0.04f, -0.134f)), closed: true, now),
                    MakePinchHand(root.transform.TransformPoint(new Vector3(0.60f, 0.25f, 0f)), closed: false, now, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);
                float fistOuterDelta = Mathf.DeltaAngle(midOuter, puzzle.OuterDegrees);
                float fistInnerDelta = Mathf.DeltaAngle(midInner, puzzle.InnerDegrees);
                Assert(Mathf.Abs(fistOuterDelta) > 5f,
                    "握拳拖拽外盘环缘必须带动 OuterDegrees 旋转");
                Assert(Mathf.Abs(fistInnerDelta - fistOuterDelta) < 0.05f,
                    $"握拳转动外环应等量带动内盘（outerDelta={fistOuterDelta:F2}, innerDelta={fistInnerDelta:F2}）");
            }
            finally
            {
                Obj.DestroyImmediate(root);
                Obj.DestroyImmediate(playerRoot);
                CleanupTempDir(tempDir);
            }
        }

        static void VerifyScaledOuterRingArbitraryAngleGrab()
        {
            var playerRoot = CreateReadyMockPlayer(out var rpg, out _, out string tempDir);
            var root = CreateRealScaleDiscPuzzle(rpg, out var puzzle);

            try
            {
                // 即使按 Chapter01ThreeJinWhiteboxBuilder 的 outerHandle(z=0.36)/innerHandle(z=0.16) 偏移配置 + 1.15x 缩放，
                // 在距 outerHandle 90° 与 180° 处的实际青铜外环 (r=0.18m) 抓取也必须旋转 Outer 而非 Inner。
                Vector3 outerHandleLocal = root.transform.InverseTransformPoint(puzzle.outerHandle.position);
                float baseHandleAngle = Mathf.Atan2(outerHandleLocal.x, outerHandleLocal.z);

                foreach (float angleOffsetDeg in new[] { 90f, 180f })
                {
                    float startOuter = puzzle.OuterDegrees;
                    float startInner = puzzle.InnerDegrees;
                    float rad = baseHandleAngle + angleOffsetDeg * Mathf.Deg2Rad;
                    float radNext = rad + 35f * Mathf.Deg2Rad;

                    Vector3 grabPt = root.transform.TransformPoint(new Vector3(Mathf.Sin(rad) * 0.18f, 0.04f, Mathf.Cos(rad) * 0.18f));
                    Vector3 dragPt = root.transform.TransformPoint(new Vector3(Mathf.Sin(radNext) * 0.18f, 0.04f, Mathf.Cos(radNext) * 0.18f));

                    double now = Time.realtimeSinceStartupAsDouble;
                    SetMockHands(rpg, default, MakePinchHand(grabPt, closed: true, now, "VR_RightPinch"));
                    puzzle.TickPuzzle(0.02f);
                    Assert(puzzle.IsGripping, $"距 outerHandle {angleOffsetDeg:0}° 外环 (r=0.18m) 必须成功抓取");

                    now = Time.realtimeSinceStartupAsDouble;
                    SetMockHands(rpg, default, MakePinchHand(dragPt, closed: true, now, "VR_RightPinch"));
                    puzzle.TickPuzzle(0.02f);
                    float outerDelta = Mathf.DeltaAngle(startOuter, puzzle.OuterDegrees);
                    float innerDelta = Mathf.DeltaAngle(startInner, puzzle.InnerDegrees);
                    Assert(Mathf.Abs(outerDelta) > 10f &&
                           Mathf.Abs(innerDelta - outerDelta) < 0.05f,
                        $"距 outerHandle {angleOffsetDeg:0}° 处抓取拖动必须转动外盘并等量联动内盘 (Outer {startOuter:F1}->{puzzle.OuterDegrees:F1}, Inner {startInner:F1}->{puzzle.InnerDegrees:F1})");

                    now = Time.realtimeSinceStartupAsDouble;
                    SetMockHands(rpg, default, MakePinchHand(dragPt, closed: false, now, "VR_RightPinch"));
                    puzzle.TickPuzzle(0.02f);
                }

                // 在内方盘真实半径内 (r=0.055m) 抓取拖动应正确旋转 Inner 而非 Outer
                float beforeOuter = puzzle.OuterDegrees;
                float beforeInner = puzzle.InnerDegrees;
                double tInner = Time.realtimeSinceStartupAsDouble;
                SetMockHands(rpg, default, MakePinchHand(root.transform.TransformPoint(new Vector3(0.055f, 0.04f, 0f)), closed: true, tInner, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);
                tInner = Time.realtimeSinceStartupAsDouble;
                SetMockHands(rpg, default, MakePinchHand(root.transform.TransformPoint(new Vector3(0.03f, 0.04f, 0.046f)), closed: true, tInner, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);
                Assert(Mathf.Abs(Mathf.DeltaAngle(beforeInner, puzzle.InnerDegrees)) > 10f &&
                       Mathf.Approximately(puzzle.OuterDegrees, beforeOuter),
                    $"内盘范围内抓取必须只转动内盘 (Inner {beforeInner:F1}->{puzzle.InnerDegrees:F1}, Outer {beforeOuter:F1}->{puzzle.OuterDegrees:F1})");
            }
            finally
            {
                Obj.DestroyImmediate(root);
                Obj.DestroyImmediate(playerRoot);
                CleanupTempDir(tempDir);
            }
        }

        static void VerifyFreshTrackingAndGapRecoveryGrab()
        {
            var playerRoot = CreateReadyMockPlayer(out var rpg, out _, out string tempDir);
            var root = CreateRealScaleDiscPuzzle(rpg, out var puzzle);

            try
            {
                // 1) 全新首次追踪即刻捏合（pinchSource 从 null 直接跳变有效且无前置松手帧）
                Vector3 ringPt = root.transform.TransformPoint(new Vector3(0f, 0.04f, -0.18f));
                double t0 = Time.realtimeSinceStartupAsDouble;
                SetMockHands(rpg, MakePinchHand(ringPt, closed: true, t0, "FirstSource"), default);
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.IsGripping, "首次追踪即刻捏合外环（pinchSource 首次出现）不得被锁定");

                // 2) 松开释放 -> 超过 0.22s 的追踪断流且切换 pinchSource 后再次捏合，应立即可抓
                t0 = Time.realtimeSinceStartupAsDouble;
                SetMockHands(rpg, MakePinchHand(ringPt, closed: false, t0, "FirstSource"), default);
                puzzle.TickPuzzle(0.02f);
                Assert(!puzzle.IsGripping, "松手后应清空抓持状态");

                double gapStart = Time.realtimeSinceStartupAsDouble;
                while (Time.realtimeSinceStartupAsDouble - gapStart < 0.22) { }

                double tAfterGap = Time.realtimeSinceStartupAsDouble;
                SetMockHands(rpg, MakePinchHand(ringPt, closed: true, tAfterGap, "RecoveredSource"), default);
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.IsGripping, "超过 0.2s 追踪中断并切换通道后，重新捏合外环必须立即可抓");
            }
            finally
            {
                Obj.DestroyImmediate(root);
                Obj.DestroyImmediate(playerRoot);
                CleanupTempDir(tempDir);
            }
        }

        static void VerifyInnerDiscCentralTwistAndWristRayTurn()
        {
            var playerRoot = CreateReadyMockPlayer(out var rpg, out _, out string tempDir);
            var root = CreateRealScaleDiscPuzzle(rpg, out var puzzle);

            try
            {
                // 1) 在内方盘正中提耳 (r=0.008m) 捏合并旋转手腕 gripRotation -> 必须独立旋转内环而不动外环
                float startOuter = puzzle.OuterDegrees;
                float startInner = puzzle.InnerDegrees;
                Vector3 centerHandlePt = root.transform.TransformPoint(new Vector3(0.008f, 0.055f, 0f));

                double t = Time.realtimeSinceStartupAsDouble;
                var pinchTwist0 = MakePinchHand(centerHandlePt, closed: true, t, "VR_RightPinch");
                pinchTwist0.gripPoseValid = true;
                pinchTwist0.gripPosition = centerHandlePt;
                pinchTwist0.gripRotation = Quaternion.Euler(0f, 0f, 0f);
                SetMockHands(rpg, default, pinchTwist0);
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.IsGrippingInner, "捏合内方盘中心提耳 (r=0.008m) 必须精确命中内环 (DiscGrip.Inner)");

                t = Time.realtimeSinceStartupAsDouble;
                var pinchTwist1 = pinchTwist0;
                pinchTwist1.rightObserved = t;
                pinchTwist1.gripRotation = Quaternion.Euler(0f, 40f, 0f);
                SetMockHands(rpg, default, pinchTwist1);
                puzzle.TickPuzzle(0.02f);

                float innerTwistDelta = Mathf.DeltaAngle(startInner, puzzle.InnerDegrees);
                Assert(Mathf.Abs(innerTwistDelta) > 20f && Mathf.Approximately(puzzle.OuterDegrees, startOuter),
                    $"中心提耳手腕扭转必须独立转动内环（Inner {startInner:F1}->{puzzle.InnerDegrees:F1}, Outer {startOuter:F1}->{puzzle.OuterDegrees:F1}）");

                // 释放右手
                t = Time.realtimeSinceStartupAsDouble;
                var releaseHand = MakePinchHand(centerHandlePt, closed: false, t, "VR_RightPinch");
                SetMockHands(rpg, default, releaseHand);
                puzzle.TickPuzzle(0.02f);
                Assert(!puzzle.IsGripping, "松开捏合后应释放内环");

                // 2) 手位于盘外 0.70m 处，用手腕射线指向内方盘 (r=0.05m) 捏合并扫转 -> 必须远程独立转动内环
                float beforeRayOuter = puzzle.OuterDegrees;
                float beforeRayInner = puzzle.InnerDegrees;
                Vector3 wristOrigin = root.transform.TransformPoint(new Vector3(0f, 0.45f, -0.70f));
                Vector3 aimPt0 = root.transform.TransformPoint(new Vector3(0.05f, 0.04f, 0f));
                Vector3 aimPt1 = root.transform.TransformPoint(new Vector3(0.01f, 0.04f, 0.05f));

                t = Time.realtimeSinceStartupAsDouble;
                var rayGrab0 = MakePinchHand(wristOrigin, closed: true, t, "VR_RightPinch");
                rayGrab0.rayValid = true;
                rayGrab0.rayOrigin = wristOrigin;
                rayGrab0.rayDirection = (aimPt0 - wristOrigin).normalized;
                SetMockHands(rpg, default, rayGrab0);
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.IsGrippingInner, "手腕射线瞄准内方盘捏合必须命中内环");

                t = Time.realtimeSinceStartupAsDouble;
                var rayGrab1 = MakePinchHand(wristOrigin, closed: true, t, "VR_RightPinch");
                rayGrab1.rayValid = true;
                rayGrab1.rayOrigin = wristOrigin;
                rayGrab1.rayDirection = (aimPt1 - wristOrigin).normalized;
                SetMockHands(rpg, default, rayGrab1);
                puzzle.TickPuzzle(0.02f);

                float rayInnerDelta = Mathf.DeltaAngle(beforeRayInner, puzzle.InnerDegrees);
                Assert(Mathf.Abs(rayInnerDelta) > 15f && Mathf.Approximately(puzzle.OuterDegrees, beforeRayOuter),
                    $"手腕射线扫转内方盘必须独立转动内环（Inner {beforeRayInner:F1}->{puzzle.InnerDegrees:F1}, Outer {beforeRayOuter:F1}->{puzzle.OuterDegrees:F1}）");
            }
            finally
            {
                Obj.DestroyImmediate(root);
                Obj.DestroyImmediate(playerRoot);
                CleanupTempDir(tempDir);
            }
        }

        static GameObject CreateRealScaleDiscPuzzle(LinearRpgController rpg, out ConcentricDiscPuzzleInteractable puzzle)
        {
            var root = new GameObject("RealScaleDiscAltar");
            GameObject outerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/机关/同心规仪/同心规仪_外环.prefab");
            GameObject innerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/机关/同心规仪/同心规仪_内环.prefab");
            Assert(outerPrefab != null && innerPrefab != null, "缺少 A1_Outer.prefab 或 A1_Inner.prefab");

            var outerDisc = (GameObject)PrefabUtility.InstantiatePrefab(outerPrefab, root.transform);
            var innerDisc = (GameObject)PrefabUtility.InstantiatePrefab(innerPrefab, root.transform);
            outerDisc.transform.localPosition = Vector3.zero;
            outerDisc.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            outerDisc.transform.localScale = Vector3.one * 1.15f;

            innerDisc.transform.localPosition = new Vector3(0f, 0.018f, 0f);
            innerDisc.transform.localRotation = Quaternion.Euler(0f, 20f, 0f);
            innerDisc.transform.localScale = Vector3.one * 1.15f;

            var outerHandle = new GameObject("OuterDisc_Handle");
            outerHandle.transform.SetParent(outerDisc.transform, false);
            outerHandle.transform.localPosition = new Vector3(0f, 0.04f, 0.36f);

            var innerHandle = new GameObject("InnerDisc_Handle");
            innerHandle.transform.SetParent(innerDisc.transform, false);
            innerHandle.transform.localPosition = new Vector3(0f, 0.04f, 0.16f);

            puzzle = root.AddComponent<ConcentricDiscPuzzleInteractable>();
            puzzle.managedByCoordinator = true;
            puzzle.rpg = rpg;
            puzzle.outerDisc = outerDisc.transform;
            puzzle.innerDisc = innerDisc.transform;
            puzzle.outerHandle = outerHandle.transform;
            puzzle.innerHandle = innerHandle.transform;
            puzzle.outerStartDegrees = 45f;
            puzzle.innerStartDegrees = 20f;
            puzzle.grabRadius = 0.16f;
            puzzle.tolerance = 8f;
            puzzle.RestoreFromProgress();
            return root;
        }

        static void SetMockHands(LinearRpgController rpg, PlayerHandObservation left, PlayerHandObservation right)
        {
            typeof(PlayerInputController).GetProperty(nameof(PlayerInputController.LeftPickupHand))?.SetValue(rpg.Input, left);
            typeof(PlayerInputController).GetProperty(nameof(PlayerInputController.LatestHand))?.SetValue(rpg.Input, right);
        }

        static PlayerHandObservation MakePinchHand(Vector3 tipWorld, bool closed, double observedAt, string pinchSource) =>
            new PlayerHandObservation
            {
                rightValid = true,
                rightObserved = observedAt,
                rightTip = tipWorld,
                rightWrist = tipWorld - Vector3.forward * 0.10f,
                rightOpen = !closed,
                rightClosed = false,
                pinchValid = true,
                pinchDistance = closed ? 0.015f : 0.075f,
                pinchSource = pinchSource
            };

        static PlayerHandObservation MakeFistHand(Vector3 palmWorld, bool closed, double observedAt) =>
            new PlayerHandObservation
            {
                rightValid = true,
                rightObserved = observedAt,
                tipUnavailable = true,
                gripPoseValid = true,
                gripPosition = palmWorld,
                gripRotation = Quaternion.identity,
                rightWrist = palmWorld - Vector3.forward * 0.06f,
                rightClosed = closed,
                rightOpen = !closed,
                pinchValid = false
            };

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

        static void InvokeLifecycleMethod(Component target, string methodName)
        {
            MethodInfo mi = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert(mi != null, $"{target.GetType().Name} 缺少方法 {methodName}");
            mi.Invoke(target, null);
        }

        static void CleanupTempDir(string dir)
        {
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }
}
#endif
