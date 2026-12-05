#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEngine;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>交互统一基类、容器配置、流程节点门控与旁白调度的确定性回归校验。</summary>
    public static class InteractionAndFlowRefactorChecks
    {
        const string ReportPath = "Logs/interaction-flow-refactor-checks.txt";

        sealed class TestProbeInteractable : InteractableBase
        {
            public readonly List<string> Trace = new();
            public int TryInteractCount;
            public bool NextTryInteractResult = true;
            public bool CoreCanInteract = true;
            public string CoreBlockReason = "核心条件阻断";

            protected override bool CanInteractCore(in InteractionContext context, out string reason)
            {
                if (!CoreCanInteract)
                {
                    reason = CoreBlockReason;
                    return false;
                }
                reason = null;
                return true;
            }

            public override bool TryInteract(in InteractionContext context)
            {
                TryInteractCount++;
                Trace.Add("TryInteract");
                return NextTryInteractResult;
            }

            public override string GetHoverPrompt(in InteractionContext context) =>
                string.IsNullOrWhiteSpace(hoverPrompt) ? base.GetHoverPrompt(context) : "提示:" + hoverPrompt;

            protected override void OnInteractionFeedback(in InteractionContext context, bool succeeded, string message)
            {
                Trace.Add($"Feedback:{succeeded}:{message}");
                base.OnInteractionFeedback(context, succeeded, message);
            }
        }

        [MenuItem("NarutoVR/检查/交互与旁白流程重构校验")]
        public static void RunBatch()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("请退出播放模式后运行交互与旁白流程重构校验。");

            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, DateTimeOffset.Now.ToString("o") + "\n");

            int passed = 0;
            Check("PlayerModel.CompleteFlow 与 IsFlowDone 统一主线与支线且不污染阶段奖励一致性", VerifyPlayerModelFlow, ref passed);
            Check("RpgSaveStore v2 往返及缺失 completedFlowIds 的旧版 v2 存档兼容", VerifySaveStoreFlowRoundtripAndLegacy, ref passed);
            Check("FlowCondition 顺序门控、一次性自阻断与阶段/流程组合条件", VerifyFlowConditionGates, ref passed);
            Check("InteractableBase 非虚模板方法 OnInteract 顺序、阻断隔离与悬停提示", VerifyInteractableBaseTemplate, ref passed);
            Check("LootContainerInteractable 与 ContainerConfigSO 开启、防连点与读档姿态恢复", VerifyLootContainer, ref passed);
            Check("NarrationScriptSO、NarrationController 分支跳转与 NarrationScheduler 并发调度", VerifyNarrationAndScheduler, ref passed);
            Check("WorldTriggerEvents 组件与父物体双索引匹配及动作过滤", VerifyWorldTriggerEventsFiltering, ref passed);
            Check("LootContainerInteractable -> WorldTriggerEvents -> ChapterNarrationRouter -> NarrationScheduler 端到端解耦链路", VerifyDecoupledContainerToNarrationRouter, ref passed);
            Check("ChapterNarrationRouter 流程门控、FlowCompleted/StageEntered 路由、playOnce 与 Dropped 重试保留", VerifyChapterNarrationRouterRoutingAndGates, ref passed);
            Check("WorldAreaTriggerEmitter 脚底区域判定与冷却发射", VerifyWorldAreaTriggerEmitter, ref passed);

            File.AppendAllText(ReportPath, $"PASS TOTAL={passed}\nPASS END\n");
            Debug.Log($"交互与旁白流程重构校验通过：{passed} 项。报告：{ReportPath}");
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

        static void VerifyPlayerModelFlow()
        {
            var model = new PlayerModel(new RpgPlayerState());
            model.Chapter.Configure(new[] { "stage.01", "stage.02" });
            Assert(model.ClaimStage("stage.01", 10, Array.Empty<string>()), "主线阶段 stage.01 应可正常领取");
            Assert(model.HasConsistentStageRewards(), "初始阶段奖励应一致");

            Assert(model.IsFlowDone("stage.01"), "IsFlowDone 应识别已完成的主线 stageId");
            Assert(!model.IsFlowDone("flow.side.chest"), "未完成的支线 flowId 应返回 false");

            Assert(model.CompleteFlow("flow.side.chest"), "支线 flowId 应可完成");
            Assert(model.CompleteFlow("flow.side.chest"), "重复完成同一 flowId 应保持幂等");
            Assert(model.CompletedFlows.Count == 1 && model.CompletedFlows[0] == "flow.side.chest", "CompletedFlows 不应产生重复项");
            Assert(model.IsFlowDone("flow.side.chest"), "IsFlowDone 应识别已完成的支线 flowId");
            Assert(!model.CompleteFlow("") && !model.CompleteFlow("  untrimmed ") && !model.CompleteFlow("ctrl\nchar"),
                "非法 flowId（空白/首尾空格/控制字符）必须被拒绝");
            Assert(model.HasConsistentStageRewards(), "支线流程完成不得破坏主线 HasConsistentStageRewards()");

            var fork = model.ForkGrowth();
            Assert(fork.IsFlowDone("flow.side.chest") && fork.IsFlowDone("stage.01"), "ForkGrowth 应保留主支线完成状态");
            Assert(fork.CompleteFlow("flow.side.note"), "Fork 上可新增流程完成");
            model.AdoptGrowth(fork);
            Assert(model.IsFlowDone("flow.side.note"), "AdoptGrowth 应同步 completedFlows");
        }

        static void VerifySaveStoreFlowRoundtripAndLegacy()
        {
            string dir = Path.Combine(Path.GetTempPath(), "narutovr-flow-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "save.json");
            try
            {
                var store = new RpgSaveStore(UnityRpgSaveJson.Instance, path, "flow-qa", new[] { "fireball" });

                var model = new PlayerModel(new RpgPlayerState());
                model.Chapter.Configure(new[] { "stage.01" });
                Assert(model.ClaimStage("stage.01", 5, Array.Empty<string>()), "主线 stage.01 完成");
                Assert(model.CompleteFlow("flow.chest.01"), "支线 flow.chest.01 完成");
                Assert(model.CompleteFlow("flow.narration.02"), "支线 flow.narration.02 完成");

                var exported = model.Export(model.Vitals.CaptureCheckpoint(0), "cp.01");
                Assert(store.TrySave(exported, out string saveErr), "保存含 completedFlowIds 的 v2 存档失败：" + saveErr);
                Assert(store.TryLoad(out var loaded, out string loadErr), "读取 v2 存档失败：" + loadErr);
                Assert(loaded.completedFlowIds != null &&
                       loaded.completedFlowIds.SequenceEqual(new[] { "flow.chest.01", "flow.narration.02" }),
                    "v2 往返应完整保留 completedFlowIds");

                var restored = new PlayerModel(new RpgPlayerState());
                restored.Chapter.Configure(new[] { "stage.01" });
                restored.RestoreGrowth(loaded);
                Assert(restored.IsFlowDone("stage.01") &&
                       restored.IsFlowDone("flow.chest.01") &&
                       restored.IsFlowDone("flow.narration.02"),
                    "RestoreGrowth 应恢复全部阶段与支线流程");

                // 构造缺失 completedFlowIds 字段的旧版 v2 JSON
                string legacyJson =
                    "{\"version\":2,\"profileId\":\"flow-qa\",\"progress\":{" +
                    "\"discoveredSkillIds\":[],\"unlockedSkillIds\":[],\"items\":[]," +
                    "\"skillLevels\":[],\"currency\":7,\"completedStageIds\":[\"stage.01\"]," +
                    "\"claimedRewardIds\":[\"reward.stage.01\"],\"checkpointId\":\"cp.01\"," +
                    "\"checkpoint\":{\"health\":100,\"mana\":100,\"manaRegenDelayRemaining\":0,\"cooldowns\":[]}}}";
                File.WriteAllText(path, legacyJson);
                Assert(store.TryLoad(out var legacyLoaded, out string legacyErr), "旧版 v2 存档应向后兼容加载：" + legacyErr);
                Assert(legacyLoaded.completedFlowIds != null && legacyLoaded.completedFlowIds.Count == 0,
                    "缺失 completedFlowIds 的旧版 v2 读取后应规范化为空列表");
                Assert(legacyLoaded.currency == 7 && legacyLoaded.completedStageIds.SequenceEqual(new[] { "stage.01" }),
                    "旧版 v2 其他字段应保持完整");
            }
            finally
            {
                foreach (string suffix in new[] { "", ".tmp", ".bak" })
                {
                    if (File.Exists(path + suffix))
                        File.Delete(path + suffix);
                }
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }

        static void VerifyFlowConditionGates()
        {
            var stage1 = ScriptableObject.CreateInstance<RpgStageDefinition>();
            var flow2 = ScriptableObject.CreateInstance<FlowNodeSO>();
            var flow3 = ScriptableObject.CreateInstance<FlowNodeSO>();
            try
            {
                stage1.stageId = "stage.01";
                flow2.flowId = "flow.02";
                flow3.flowId = "flow.03";

                var done = new HashSet<string>(StringComparer.Ordinal);
                bool IsDone(string id) => done.Contains(id);

                // flow 3 在 flow 2 完成前被阻断，且自身完成后一次性阻断，同时叠加 stage 1 门控
                var gateForFlow3 = new FlowCondition
                {
                    requiredStages = new[] { stage1 },
                    requiredFlows = new[] { flow2 },
                    blockedByFlows = new[] { flow3 },
                    unmetRequiredReason = "需先完成阶段1与节点2",
                    blockedReason = "节点3已触发过"
                };

                Assert(!gateForFlow3.IsSatisfied(IsDone, out string r1) && r1 == "需先完成阶段1与节点2",
                    "阶段1未完成时应拒绝并给出前置提示");

                done.Add("stage.01");
                Assert(!gateForFlow3.IsSatisfied(IsDone, out string r2) && r2 == "需先完成阶段1与节点2",
                    "仅完成阶段1、节点2未完成时仍应阻断节点3");

                done.Add("flow.02");
                Assert(gateForFlow3.IsSatisfied(IsDone, out string r3) && r3 == null,
                    "阶段1与节点2均完成后应放行节点3");

                done.Add("flow.03");
                Assert(!gateForFlow3.IsSatisfied(IsDone, out string r4) && r4 == "节点3已触发过",
                    "节点3自身完成后应被一次性自阻断");
            }
            finally
            {
                Obj.DestroyImmediate(stage1);
                Obj.DestroyImmediate(flow2);
                Obj.DestroyImmediate(flow3);
            }
        }

        static void VerifyInteractableBaseTemplate()
        {
            MethodInfo onInteractMethod = typeof(InteractableBase).GetMethod(
                nameof(InteractableBase.OnInteract),
                BindingFlags.Instance | BindingFlags.Public);
            Assert(onInteractMethod != null && !onInteractMethod.IsVirtual,
                "InteractableBase.OnInteract 必须是非虚模板方法");

            var go = new GameObject("TestProbeInteractable");
            var requiredFlow = ScriptableObject.CreateInstance<FlowNodeSO>();
            requiredFlow.flowId = "flow.gate.01";

            var playerRoot = CreateMockPlayerController(out var playerObj);
            try
            {
                var rpg = playerRoot.GetComponent<LinearRpgController>();
                var probe = go.AddComponent<TestProbeInteractable>();
                probe.defaultPlayer = rpg;
                probe.hoverPrompt = "开启测试机关";
                probe.successFeedback = "机关已开启";
                probe.failureFeedback = "机关启动失败";
                probe.flowCondition = new FlowCondition
                {
                    requiredFlows = new[] { requiredFlow },
                    unmetRequiredReason = "缺少前置节点"
                };

                var ctx = InteractionContext.Scripted(rpg, Vector3.zero);
                Assert(probe.GetHoverPrompt(ctx) == "提示:开启测试机关", "GetHoverPrompt 应支持虚重写与配置文案");

                // 1) 门控阻断：TryInteract 不得被调用，且必须调用 OnInteractionFeedback(false, reason)
                bool blockedOk = probe.OnInteract(ctx);
                Assert(!blockedOk, "未满足前置条件时 OnInteract 应返回 false");
                Assert(probe.TryInteractCount == 0, "门控阻断时不得调用 TryInteract");
                Assert(probe.Trace.SequenceEqual(new[] { "Feedback:False:缺少前置节点" }),
                    "门控阻断时必须走 OnInteractionFeedback(false, reason)");
                Assert(!probe.LastFeedbackSucceeded && probe.LastFeedbackMessage == "缺少前置节点",
                    "LastFeedback 状态应反映阻断原因");

                // 2) 解锁后成功：TryInteract 调用一次，OnInteractionFeedback(true, successMsg) 调用
                playerObj.Model.CompleteFlow("flow.gate.01");
                probe.Trace.Clear();
                var events = new List<(bool ok, string msg)>();
                probe.FeedbackPresented += (ok, msg) => events.Add((ok, msg));

                bool unlockedOk = probe.OnInteract(ctx);
                Assert(unlockedOk, "解锁后 OnInteract 应返回 true");
                Assert(probe.TryInteractCount == 1, "解锁后应调用 TryInteract");
                Assert(probe.Trace.SequenceEqual(new[] { "TryInteract", "Feedback:True:机关已开启" }),
                    "模板方法必须按 TryInteract -> OnInteractionFeedback(true, msg) 顺序执行");
                Assert(events.Count == 1 && events[0].ok && events[0].msg == "机关已开启",
                    "FeedbackPresented 应同步派发成功事件");

                // 3) 可交互但 TryInteract 返回 false：走失败反馈
                probe.Trace.Clear();
                probe.NextTryInteractResult = false;
                bool failedCore = probe.OnInteract(ctx);
                Assert(!failedCore && probe.TryInteractCount == 2, "TryInteract 返回 false 时 OnInteract 应返回 false");
                Assert(probe.Trace.SequenceEqual(new[] { "TryInteract", "Feedback:False:机关启动失败" }),
                    "TryInteract 失败时应调用 OnInteractionFeedback(false, failureFeedback)");
            }
            finally
            {
                Obj.DestroyImmediate(go);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(requiredFlow);
            }
        }

        static void VerifyLootContainer()
        {
            var containerGo = new GameObject("TestChest");
            var lidGo = new GameObject("ChestLid");
            var anchorGo = new GameObject("SpawnAnchor");
            var itemPrefab = new GameObject("LootItemPrefab");
            var config = ScriptableObject.CreateInstance<ContainerConfigSO>();
            var flowNode = ScriptableObject.CreateInstance<FlowNodeSO>();
            var playerRoot = CreateMockPlayerController(out var playerObj);

            var restoreGo = new GameObject("RestoredChest");
            var restoreLid = new GameObject("RestoredLid");
            var restoreAnchor = new GameObject("RestoredAnchor");
            var spawnedCleanup = new List<GameObject>();

            try
            {
                lidGo.transform.SetParent(containerGo.transform, false);
                anchorGo.transform.SetParent(containerGo.transform, false);
                restoreLid.transform.SetParent(restoreGo.transform, false);
                restoreAnchor.transform.SetParent(restoreGo.transform, false);

                flowNode.flowId = "flow.chest.reward01";
                config.openMode = ContainerOpenMode.HingeLid;
                config.openLocalEuler = new Vector3(-95f, 0f, 0f);
                config.openDuration = 0.5f;
                config.openPrompt = "打开宝箱";
                config.openedSuccessMessage = "宝箱已打开";
                config.alreadyOpenedMessage = "宝箱已经空了";
                config.spawnEntries = new[]
                {
                    new ContainerSpawnEntry
                    {
                        prefab = itemPrefab,
                        localPosition = new Vector3(0f, 0.1f, 0f),
                        localEulerAngles = Vector3.zero,
                        localScale = Vector3.one,
                        count = 1,
                        spawnDelaySeconds = 0f
                    }
                };

                var rpg = playerRoot.GetComponent<LinearRpgController>();
                var container = containerGo.AddComponent<LootContainerInteractable>();
                container.defaultPlayer = rpg;
                container.config = config;
                container.movingPart = lidGo.transform;
                container.spawnAnchor = anchorGo.transform;
                container.completionFlowNode = flowNode;

                var ctx = InteractionContext.Scripted(rpg);
                Assert(container.GetHoverPrompt(ctx) == "打开宝箱", "容器应使用 ContainerConfigSO.openPrompt");
                Assert(container.OnInteract(ctx), "首次开启容器应成功");
                Assert(container.State == ContainerState.Opening, "有开启时长时首次交互应进入 Opening");
                Assert(container.SpawnedInstances.Count == 1, "首次开启应生成恰好 1 个实例");
                spawnedCleanup.AddRange(container.SpawnedInstances);
                Assert(container.SpawnedInstances[0].transform.parent == anchorGo.transform,
                    "生成实例必须位于 spawnAnchor 下");

                // 动画进行中再次触发 OnInteract：必须拒绝，且生成数绝不能变成 2
                Assert(!container.OnInteract(ctx), "开启过程中连点 OnInteract 必须被拒绝");
                Assert(container.SpawnedInstances.Count == 1, "开启中连点不得重复生成");

                container.TickContainer(0.55f);
                Assert(container.State == ContainerState.Opened, "TickContainer 推进完毕后应进入 Opened");
                float angleErr = Quaternion.Angle(lidGo.transform.localRotation, Quaternion.Euler(-95f, 0f, 0f));
                Assert(angleErr < 0.05f, $"盖子局部旋转应到达 (-95,0,0)，当前角度误差={angleErr}");

                // 开启完成后再次触发 OnInteract：仍必须拒绝，生成数始终为 1
                Assert(!container.OnInteract(ctx), "开启完成后再次 OnInteract 必须被拒绝");
                Assert(container.SpawnedInstances.Count == 1, "开启后连点不得重复生成");

                // 从已保存的流程节点恢复：直接掀开盖子，但不重复生成内部物品
                Assert(playerObj.Model.CompleteFlow(flowNode.EffectiveId), "模拟存档已记录该箱子完成节点");
                var restored = restoreGo.AddComponent<LootContainerInteractable>();
                restored.defaultPlayer = rpg;
                restored.config = config;
                restored.movingPart = restoreLid.transform;
                restored.spawnAnchor = restoreAnchor.transform;
                restored.completionFlowNode = flowNode;
                restored.SyncStateFromFlow();

                Assert(restored.State == ContainerState.Opened, "读档恢复后容器状态应直接为 Opened");
                float restoredAngleErr = Quaternion.Angle(restoreLid.transform.localRotation, Quaternion.Euler(-95f, 0f, 0f));
                Assert(restoredAngleErr < 0.05f, "读档恢复后盖子应直接处于 (-95,0,0) 开启姿态");
                Assert(restored.SpawnedInstances.Count == 0, "读档恢复不得重复生成奖励物品");
                Assert(!restored.CanInteract(ctx, out _), "读档恢复为已开启后不应再允许交互");
            }
            finally
            {
                foreach (var spawned in spawnedCleanup)
                {
                    if (spawned)
                        Obj.DestroyImmediate(spawned);
                }
                Obj.DestroyImmediate(containerGo);
                Obj.DestroyImmediate(restoreGo);
                Obj.DestroyImmediate(itemPrefab);
                Obj.DestroyImmediate(config);
                Obj.DestroyImmediate(flowNode);
                Obj.DestroyImmediate(playerRoot);
            }
        }

        static void VerifyNarrationAndScheduler()
        {
            var script = ScriptableObject.CreateInstance<NarrationScriptSO>();
            var controllerGo = new GameObject("TestNarrationController");
            var schedulerGo = new GameObject("TestNarrationScheduler");
            try
            {
                script.scriptId = "ch01.test";
                script.sections = new List<NarrationSectionData>
                {
                    new NarrationSectionData
                    {
                        sectionId = "branch",
                        defaultPriority = NarrationPriority.Side,
                        defaultConflictPolicy = NarrationConflictPolicy.Queue,
                        lines = new List<NarrationLineData>
                        {
                            new NarrationLineData { lineId = "L1", text = "第一句", advanceMode = NarrationAdvanceMode.Operation, nextLineId = "L3" },
                            new NarrationLineData { lineId = "L2", text = "被跳过的第二句", advanceMode = NarrationAdvanceMode.Operation },
                            new NarrationLineData { lineId = "L3", text = "第三句", advanceMode = NarrationAdvanceMode.Operation, nextLineId = NarrationController.EndToken },
                            new NarrationLineData { lineId = "L4", text = "不会到达的第四句", advanceMode = NarrationAdvanceMode.Operation }
                        }
                    },
                    new NarrationSectionData
                    {
                        sectionId = "linear",
                        lines = new List<NarrationLineData>
                        {
                            new NarrationLineData { lineId = "A1", text = "顺序1", advanceMode = NarrationAdvanceMode.Operation },
                            new NarrationLineData { lineId = "A2", text = "顺序2", advanceMode = NarrationAdvanceMode.Operation }
                        }
                    }
                };

                var builtBranch = script.BuildLines("branch");
                Assert(builtBranch.Count == 4 && builtBranch[0].nextLineId == "L3" && builtBranch[2].nextLineId == "__END__",
                    "NarrationScriptSO.BuildLines 应完整构建段落台词与跳转字段");

                var controller = controllerGo.AddComponent<NarrationController>();
                MethodInfo updateMethod = typeof(NarrationController).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert(updateMethod != null, "需要 NarrationController.Update 进行确定性步进测试");

                // 1) nextLineId 跳转 L1 -> L3，再通过 __END__ 提前结束
                int completedCount = 0;
                controller.onDialogueCompleted.AddListener(() => completedCount++);
                Assert(controller.LoadFromScript(script, "branch"), "LoadFromScript 应加载 branch 段落");
                controller.StartDialogue();
                Assert(controller.IsPlaying && controller.CurrentLine.EffectiveLineId == "L1", "应从 L1 开始播放");

                Assert(controller.CompleteOperation(controller.CurrentStep), "完成 L1 操作");
                updateMethod.Invoke(controller, null);
                Assert(controller.IsPlaying && controller.CurrentLine.EffectiveLineId == "L3",
                    "nextLineId='L3' 应直接跳过 L2 跳转到 L3");

                Assert(controller.CompleteOperation(controller.CurrentStep), "完成 L3 操作");
                updateMethod.Invoke(controller, null);
                Assert(!controller.IsPlaying && controller.DialogueCompleted && completedCount == 1,
                    "nextLineId='__END__' 应跳过 L4 并干净结束对话");

                // 2) 默认顺序推进 A1 -> A2 -> 完成
                Assert(controller.LoadFromScript(script, "linear"), "LoadFromScript 应加载 linear 段落");
                controller.StartDialogue();
                Assert(controller.CurrentLine.EffectiveLineId == "A1", "linear 应从 A1 开始");
                Assert(controller.CompleteOperation(controller.CurrentStep), "完成 A1 操作");
                updateMethod.Invoke(controller, null);
                Assert(controller.IsPlaying && controller.CurrentLine.EffectiveLineId == "A2", "留空 nextLineId 应顺序推进到 A2");
                Assert(controller.JumpToLine(NarrationController.EndToken), "JumpToLine(__END__) 应干净结束");
                Assert(!controller.IsPlaying && controller.DialogueCompleted && completedCount == 2,
                    "JumpToLine(__END__) 应触发完成状态");

                // 3) NarrationScheduler：Main 抢占 Side、DropIfBusy 丢弃、Queue 排队与超时淘汰
                var scheduler = schedulerGo.AddComponent<NarrationScheduler>();
                bool sideStarted = false, sideFinished = false;
                var sideReq = new NarrationRequest
                {
                    RequestId = "side.1",
                    Lines = script.BuildLines("linear"),
                    Priority = NarrationPriority.Side,
                    Policy = NarrationConflictPolicy.DropIfBusy,
                    OnStarted = () => sideStarted = true,
                    OnFinished = () => sideFinished = true
                };
                Assert(scheduler.Submit(sideReq, 10.0) == NarrationScheduleResult.Started && sideStarted,
                    "空闲时 Side 请求应立即开始");
                Assert(scheduler.IsActive && scheduler.ActivePriority == NarrationPriority.Side,
                    "当前激活通道应为 Side");

                bool dropDropped = false;
                var dropReq = new NarrationRequest
                {
                    RequestId = "side.drop",
                    Lines = script.BuildLines("linear"),
                    Priority = NarrationPriority.Side,
                    Policy = NarrationConflictPolicy.DropIfBusy,
                    OnDropped = () => dropDropped = true
                };
                Assert(scheduler.Submit(dropReq, 10.1) == NarrationScheduleResult.Dropped && dropDropped,
                    "通道忙碌时 DropIfBusy 必须立即丢弃并回调 OnDropped");

                bool expiringDropped = false;
                var expiringQueueReq = new NarrationRequest
                {
                    RequestId = "side.expire",
                    Lines = script.BuildLines("linear"),
                    Priority = NarrationPriority.Side,
                    Policy = NarrationConflictPolicy.Queue,
                    QueueTimeoutSeconds = 2f,
                    OnDropped = () => expiringDropped = true
                };
                Assert(scheduler.Submit(expiringQueueReq, 10.0) == NarrationScheduleResult.Queued && scheduler.QueuedCount == 1,
                    "忙碌时 Queue 请求应进入等待队列");

                scheduler.Tick(11.0);
                Assert(!expiringDropped && scheduler.QueuedCount == 1, "未超时前不应丢弃排队请求");
                scheduler.Tick(12.5);
                Assert(expiringDropped && scheduler.QueuedCount == 0, "超过 QueueTimeoutSeconds 后应淘汰排队请求并回调 OnDropped");

                bool queuedStarted = false;
                var validQueueReq = new NarrationRequest
                {
                    RequestId = "side.queued",
                    Lines = script.BuildLines("linear"),
                    Priority = NarrationPriority.Side,
                    Policy = NarrationConflictPolicy.Queue,
                    QueueTimeoutSeconds = 5f,
                    OnStarted = () => queuedStarted = true
                };
                Assert(scheduler.Submit(validQueueReq, 13.0) == NarrationScheduleResult.Queued && scheduler.QueuedCount == 1,
                    "有效 Queue 请求应入队");

                bool mainStarted = false;
                var mainReq = new NarrationRequest
                {
                    RequestId = "main.preempt",
                    Lines = script.BuildLines("linear"),
                    Priority = NarrationPriority.Main,
                    Policy = NarrationConflictPolicy.Preempt,
                    OnStarted = () => mainStarted = true
                };
                Assert(scheduler.Submit(mainReq, 13.1) == NarrationScheduleResult.Started && mainStarted,
                    "Main + Preempt 必须抢占正在播放的 Side");
                Assert(!sideFinished && scheduler.ActivePriority == NarrationPriority.Main,
                    "被抢占的 Side 不得误报 OnFinished，且激活优先级升为 Main");

                // Main 自然播完后，Tick 应自动拉起仍在有效期内的排队 Side 请求
                Assert(scheduler.controller.JumpToLine(NarrationController.EndToken), "结束 Main 对话");
                scheduler.Tick(14.0);
                Assert(queuedStarted && scheduler.IsActive && scheduler.ActivePriority == NarrationPriority.Side && scheduler.QueuedCount == 0,
                    "Main 结束后 Tick 应自动补播有效队列中的 Side 请求");
            }
            finally
            {
                Obj.DestroyImmediate(script);
                Obj.DestroyImmediate(controllerGo);
                Obj.DestroyImmediate(schedulerGo);
            }
        }

        static void VerifyWorldTriggerEventsFiltering()
        {
            var script = CreateOperationNarrationScript("world.filter", ("comp", "COMP1"), ("obj", "OBJ1"));
            var sourceGoA = new GameObject("TriggerSourceA");
            var sourceGoB = new GameObject("TriggerSourceB");
            var schedulerGo = new GameObject("FilterScheduler");
            var routerGo = new GameObject("FilterRouter");

            try
            {
                var compA = sourceGoA.AddComponent<TestProbeInteractable>();
                var scheduler = schedulerGo.AddComponent<NarrationScheduler>();
                var router = routerGo.AddComponent<ChapterNarrationRouter>();
                router.scheduler = scheduler;
                router.defaultScript = script;
                router.rules = new List<NarrationTriggerRule>
                {
                    new NarrationTriggerRule
                    {
                        triggerSource = compA,
                        verbFilter = WorldTriggerVerbs.Opened,
                        playOnce = false,
                        cooldownSeconds = 0f,
                        sectionId = "comp",
                        overridePriority = true,
                        priority = NarrationPriority.Main,
                        overrideConflictPolicy = true,
                        conflictPolicy = NarrationConflictPolicy.Preempt
                    },
                    new NarrationTriggerRule
                    {
                        triggerSource = sourceGoA,
                        verbFilter = WorldTriggerVerbs.Interacted,
                        playOnce = false,
                        cooldownSeconds = 0f,
                        sectionId = "obj",
                        overridePriority = true,
                        priority = NarrationPriority.Main,
                        overrideConflictPolicy = true,
                        conflictPolicy = NarrationConflictPolicy.Preempt
                    }
                };
                router.RebuildIndex();

                WorldTriggerEvents.Publish(sourceGoB, WorldTriggerVerbs.Opened);
                Assert(router.FiredCount == 0, "无关物体触发事件必须被忽略");

                WorldTriggerEvents.Publish(compA, WorldTriggerVerbs.Cleared);
                Assert(router.FiredCount == 0, "verbFilter 不匹配时必须被忽略");

                WorldTriggerEvents.Publish(compA, WorldTriggerVerbs.Opened);
                Assert(router.FiredCount == 1 && scheduler.controller.CurrentLine.EffectiveLineId == "COMP1",
                    "组件引用规则应精确匹配组件发布源");

                WorldTriggerEvents.Publish(compA, WorldTriggerVerbs.Interacted);
                Assert(router.FiredCount == 2 && scheduler.controller.CurrentLine.EffectiveLineId == "OBJ1",
                    "父 GameObject 引用规则也应通过 SourceObject 匹配组件发布源");
            }
            finally
            {
                Obj.DestroyImmediate(routerGo);
                Obj.DestroyImmediate(schedulerGo);
                Obj.DestroyImmediate(sourceGoA);
                Obj.DestroyImmediate(sourceGoB);
                Obj.DestroyImmediate(script);
            }
        }

        static void VerifyDecoupledContainerToNarrationRouter()
        {
            var script = CreateOperationNarrationScript("decoupled.chest", ("chest", "CHEST1"));
            var config = ScriptableObject.CreateInstance<ContainerConfigSO>();
            var flowNode = ScriptableObject.CreateInstance<FlowNodeSO>();
            var playerRoot = CreateMockPlayerController(out _);
            var containerGo = new GameObject("DecoupledChest");
            var lidGo = new GameObject("Lid");
            var anchorGo = new GameObject("Anchor");
            var itemPrefab = new GameObject("RewardItem");
            var schedulerGo = new GameObject("DecoupledScheduler");
            var routerGo = new GameObject("DecoupledRouter");
            var spawnedCleanup = new List<GameObject>();

            try
            {
                lidGo.transform.SetParent(containerGo.transform, false);
                anchorGo.transform.SetParent(containerGo.transform, false);
                flowNode.flowId = "flow.chest.decoupled";
                config.openMode = ContainerOpenMode.Instant;
                config.spawnEntries = new[] { new ContainerSpawnEntry { prefab = itemPrefab, count = 1 } };

                var rpg = playerRoot.GetComponent<LinearRpgController>();
                var container = containerGo.AddComponent<LootContainerInteractable>();
                container.defaultPlayer = rpg;
                container.config = config;
                container.movingPart = lidGo.transform;
                container.spawnAnchor = anchorGo.transform;
                container.completionFlowNode = flowNode;

                var scheduler = schedulerGo.AddComponent<NarrationScheduler>();
                scheduler.rpg = rpg;
                var router = routerGo.AddComponent<ChapterNarrationRouter>();
                router.rpg = rpg;
                router.scheduler = scheduler;
                router.defaultScript = script;
                router.rules = new List<NarrationTriggerRule>
                {
                    new NarrationTriggerRule
                    {
                        triggerSource = container,
                        verbFilter = WorldTriggerVerbs.Opened,
                        sectionId = "chest",
                        playOnce = true
                    }
                };
                router.RebuildIndex();

                Assert(container.OnInteract(InteractionContext.Scripted(rpg)), "容器开启应成功");
                spawnedCleanup.AddRange(container.SpawnedInstances);
                Assert(router.FiredCount == 1, "容器开启应通过 WorldTriggerEvents 解耦路由到旁白");
                Assert(scheduler.IsActive && scheduler.controller.CurrentLine.EffectiveLineId == "CHEST1",
                    "NarrationScheduler 应被解耦路由器拉起播放 chest 段落");
            }
            finally
            {
                foreach (var spawned in spawnedCleanup)
                {
                    if (spawned)
                        Obj.DestroyImmediate(spawned);
                }
                Obj.DestroyImmediate(routerGo);
                Obj.DestroyImmediate(schedulerGo);
                Obj.DestroyImmediate(containerGo);
                Obj.DestroyImmediate(itemPrefab);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(flowNode);
                Obj.DestroyImmediate(config);
                Obj.DestroyImmediate(script);
            }
        }

        static void VerifyChapterNarrationRouterRoutingAndGates()
        {
            var script = CreateOperationNarrationScript("router.gates",
                ("flow3", "FLOW3_LINE"),
                ("stage1", "STAGE1_LINE"),
                ("retry", "RETRY_LINE"),
                ("busy", "BUSY_MAIN"));
            var flow2 = ScriptableObject.CreateInstance<FlowNodeSO>();
            var flow3 = ScriptableObject.CreateInstance<FlowNodeSO>();
            var stage1 = ScriptableObject.CreateInstance<RpgStageDefinition>();
            var playerRoot = CreateMockPlayerController(out var playerObj);
            var schedulerGo = new GameObject("RouterGateScheduler");
            var routerGo = new GameObject("RouterGateRouter");

            try
            {
                flow2.flowId = "flow.02";
                flow3.flowId = "flow.03";
                stage1.stageId = "stage.01";

                var rpg = playerRoot.GetComponent<LinearRpgController>();
                var scheduler = schedulerGo.AddComponent<NarrationScheduler>();
                scheduler.rpg = rpg;
                var router = routerGo.AddComponent<ChapterNarrationRouter>();
                router.rpg = rpg;
                router.scheduler = scheduler;
                router.defaultScript = script;
                router.rules = new List<NarrationTriggerRule>
                {
                    new NarrationTriggerRule
                    {
                        triggerFlow = flow3,
                        condition = new FlowCondition { requiredFlows = new[] { flow2 } },
                        sectionId = "flow3",
                        playOnce = true
                    },
                    new NarrationTriggerRule
                    {
                        triggerStage = stage1,
                        sectionId = "stage1",
                        playOnce = true,
                        overridePriority = true,
                        priority = NarrationPriority.Main,
                        overrideConflictPolicy = true,
                        conflictPolicy = NarrationConflictPolicy.Preempt
                    },
                    new NarrationTriggerRule
                    {
                        sectionId = "retry",
                        playOnce = true,
                        cooldownSeconds = 0f,
                        overridePriority = true,
                        priority = NarrationPriority.Side,
                        overrideConflictPolicy = true,
                        conflictPolicy = NarrationConflictPolicy.DropIfBusy
                    }
                };
                router.RebuildIndex();

                FieldInfo flowCompletedField = typeof(LinearRpgController).GetField("FlowCompleted", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert(flowCompletedField != null, "LinearRpgController.FlowCompleted 事件后备字段缺失");
                void EmitFlowCompleted(string id) => (flowCompletedField.GetValue(rpg) as Action<string>)?.Invoke(id);

                // 1) flow 2 未完成时，flow 3 路由必须被 FlowCondition 门控阻断
                EmitFlowCompleted("flow.03");
                Assert(router.FiredCount == 0, "flow 2 未完成时 flow 3 旁白规则必须被门控阻断");

                Assert(playerObj.Model.CompleteFlow("flow.02"), "标记 flow 2 完成");
                EmitFlowCompleted("flow.03");
                Assert(router.FiredCount == 1 && scheduler.controller.CurrentLine.EffectiveLineId == "FLOW3_LINE",
                    "flow 2 完成后 flow 3 路由应正常触发");

                // 2) StageEntered 路由
                EventCenter.Publish(PlayerEvents.StageEntered, new PlayerStageNotice(playerObj, stage1));
                Assert(router.FiredCount == 2 && scheduler.controller.CurrentLine.EffectiveLineId == "STAGE1_LINE",
                    "StageEntered 事件应触发匹配的阶段旁白规则");

                // 3) Dropped 不得锁定 playOnce 重试；真正播通后 playOnce 才锁定
                scheduler.StopAll();
                Assert(scheduler.Submit(new NarrationRequest
                {
                    RequestId = "busy.main",
                    Lines = script.BuildLines("busy"),
                    Priority = NarrationPriority.Main,
                    Policy = NarrationConflictPolicy.Preempt
                }, 10.0) == NarrationScheduleResult.Started, "前置占线 Main 应先启动");

                Assert(!router.TryExecuteRule(2, 10.1) && router.FiredCount == 2,
                    "通道忙碌导致 DropIfBusy 丢弃时，TryExecuteRule 应返回 false 且不计入 FiredCount");

                scheduler.StopAll();
                Assert(router.TryExecuteRule(2, 10.2) && router.FiredCount == 3 &&
                       scheduler.controller.CurrentLine.EffectiveLineId == "RETRY_LINE",
                    "先前被 Dropped 的 playOnce 规则在通道空闲后必须仍可重试播放");

                scheduler.StopAll();
                Assert(!router.TryExecuteRule(2, 10.3) && router.FiredCount == 3,
                    "真正播放过的 playOnce 规则第二次必须被锁定");
            }
            finally
            {
                Obj.DestroyImmediate(routerGo);
                Obj.DestroyImmediate(schedulerGo);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(stage1);
                Obj.DestroyImmediate(flow3);
                Obj.DestroyImmediate(flow2);
                Obj.DestroyImmediate(script);
            }
        }

        static void VerifyWorldAreaTriggerEmitter()
        {
            var playerRoot = CreateMockPlayerController(out var playerObj);
            var emitterGo = new GameObject("TestAreaEmitter");
            var reqFlow = ScriptableObject.CreateInstance<FlowNodeSO>();
            var received = new List<WorldTriggerNotice>();
            IDisposable sub = null;

            try
            {
                reqFlow.flowId = "flow.area.unlock";
                var rpg = playerRoot.GetComponent<LinearRpgController>();
                var emitter = emitterGo.AddComponent<WorldAreaTriggerEmitter>();
                emitter.rpg = rpg;
                var box = emitter.GetComponent<BoxCollider>();
                box.center = Vector3.zero;
                box.size = new Vector3(2f, 2f, 2f);
                emitter.verb = WorldTriggerVerbs.Entered;
                emitter.cooldownSeconds = 2f;
                emitter.condition = new FlowCondition { requiredFlows = new[] { reqFlow } };

                Assert(ReachAreaChapterObjective.ContainsFloor(box, new Vector3(0.5f, 0f, -0.5f)),
                    "盒体内脚底点必须判定为命中");
                Assert(!ReachAreaChapterObjective.ContainsFloor(box, new Vector3(3f, 0f, 0f)),
                    "盒体外脚底点必须判定为未命中");

                sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, n =>
                {
                    if (n.Source == emitter)
                        received.Add(n);
                }, emitter);

                Assert(!emitter.TryEmitNow(10.0) && received.Count == 0,
                    "FlowCondition 未满足时 TryEmitNow 不得发射事件");

                Assert(playerObj.Model.CompleteFlow("flow.area.unlock"), "完成区域触发前置节点");
                Assert(emitter.TryEmitNow(10.0) && received.Count == 1 && received[0].Verb == WorldTriggerVerbs.Entered,
                    "满足条件后首次 TryEmitNow 应发射 Entered 事件");

                Assert(!emitter.TryEmitNow(11.0) && received.Count == 1,
                    "2 秒冷却期内重复 TryEmitNow 必须被拒绝");

                Assert(emitter.TryEmitNow(12.0) && received.Count == 2,
                    "冷却期结束后 TryEmitNow 应可再次发射事件");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(emitterGo);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(reqFlow);
            }
        }

        static NarrationScriptSO CreateOperationNarrationScript(string scriptId, params (string sectionId, string lineId)[] entries)
        {
            var script = ScriptableObject.CreateInstance<NarrationScriptSO>();
            script.scriptId = scriptId;
            script.sections = new List<NarrationSectionData>();
            foreach (var (sectionId, lineId) in entries)
            {
                script.sections.Add(new NarrationSectionData
                {
                    sectionId = sectionId,
                    defaultPriority = NarrationPriority.Side,
                    defaultConflictPolicy = NarrationConflictPolicy.DropIfBusy,
                    lines = new List<NarrationLineData>
                    {
                        new NarrationLineData
                        {
                            lineId = lineId,
                            text = lineId,
                            advanceMode = NarrationAdvanceMode.Operation
                        }
                    }
                });
            }
            return script;
        }

        static GameObject CreateMockPlayerController(out PlayerObj playerObj)
        {
            var root = new GameObject("MockRpgPlayer", typeof(LinearRpgController));
            playerObj = root.GetComponent<PlayerObj>();
            playerObj.Initialize(null);
            var rpg = root.GetComponent<LinearRpgController>();
            FieldInfo field = typeof(LinearRpgController).GetField("playerObject", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(field != null, "LinearRpgController.playerObject 字段缺失");
            field.SetValue(rpg, playerObj);
            return root;
        }
    }
}
#endif
