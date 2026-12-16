#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>第二章墨家勾股直角坐标滑榫机关确定性检查（纯内存临时对象，不触碰任何已保存场景）。</summary>
    public static class Chapter02MohistPuzzleChecks
    {
        const string ReportPath = "Logs/ch02-mohist-puzzle-checks.txt";

        [MenuItem("NarutoVR/检查/第二章墨家勾股滑榫机关校验")]
        public static void RunBatch()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("请退出播放模式后运行墨家勾股滑榫机关校验。");

            Directory.CreateDirectory("Logs");
            var lines = new List<string>
            {
                $"=== Chapter02MohistPuzzleChecks ({DateTimeOffset.Now:yyyy-MM-ddTHH:mm:sszzz}) ==="
            };

            int passed = 0;
            void Check(string name, Action body)
            {
                body();
                passed++;
                lines.Add("PASS " + name);
                File.WriteAllLines(ReportPath, lines);
            }

            try
            {
                Check("内联 VR 磁吸参数默认值与 alwaysSnapNearestOnRelease (2.42->2, 2.65->3) 校验",
                    VerifyInlineVrSnapBehavior);
                Check("非勾股坐标拦截、(3,4) 解锁旋钮 90° 解谜、匣盖开启(>80°)与 CheckpointRestored 还原",
                    VerifyPythagorean34SolveLidAndCheckpoint);
                Check("对称勾股坐标 (4,3) 在独立机关实例上同样解锁并完成求解",
                    VerifySymmetric43PythagoreanSolve);
                Check("近手捏合滑动勾榫至刻度3、手腕射线远程推拉股榫至刻度4、旋钮扭转 90° 稳态解算",
                    VerifyPinchAndRayCartesianInteraction);

                lines.Add($"PASS TOTAL={passed}");
                lines.Add("PASS END");
                File.WriteAllLines(ReportPath, lines);
                Debug.Log($"[Chapter02MohistPuzzleChecks] PASS TOTAL={passed}. Report: {ReportPath}");
            }
            catch (Exception ex)
            {
                lines.Add("FAIL EXCEPTION: " + ex);
                File.WriteAllLines(ReportPath, lines);
                throw;
            }
        }

        static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException("断言失败：" + message);
        }

        static void VerifyInlineVrSnapBehavior()
        {
            var probeGo = new GameObject("TempInlineSnapProbe");
            try
            {
                var puzzle = probeGo.AddComponent<GouguTenonPuzzleInteractable>();
                Assert(Mathf.Approximately(puzzle.grabRadius, 0.12f), "默认 grabRadius 应为 0.12m");
                Assert(puzzle.enableRayTurn && Mathf.Approximately(puzzle.rayTurnMaxDistance, 2.2f),
                    "默认应启用手腕射线远程操作 (2.2m)");
                Assert(Mathf.Approximately(puzzle.tickSnapTolerance, 0.38f) &&
                       Mathf.Approximately(puzzle.tenonSnapCapture, 0.055f) &&
                       puzzle.alwaysSnapNearestOnRelease &&
                       Mathf.Approximately(puzzle.nearSlotDamping, 0.48f) &&
                       Mathf.Approximately(puzzle.dragPullStrength, 0.18f),
                    "滑榫内联 VR 磁吸默认参数应与规范一致");
                Assert(Mathf.Approximately(puzzle.knobTolerance, 10f) &&
                       Mathf.Approximately(puzzle.knobSnapCaptureDegrees, 22f),
                    "旋钮内联 VR 磁吸默认参数应为 10° 容差 / 22° 捕获角");

                // alwaysSnapNearestOnRelease = true 时半格手抖必吸附到最近整数刻度 (2.42 -> 2, 2.65 -> 3)
                Assert(puzzle.TrySnapTenonTickOnRelease(2.42f, 0.44f, out int snapDown) && snapDown == 2,
                    $"alwaysSnapNearestOnRelease=true 时 2.42 应吸附至刻度 2 (actual={snapDown})");
                Assert(puzzle.TrySnapTenonTickOnRelease(2.65f, 0.44f, out int snapUp) && snapUp == 3,
                    $"alwaysSnapNearestOnRelease=true 时 2.65 应吸附至刻度 3 (actual={snapUp})");
                Assert(puzzle.TrySnapTenonTickOnRelease(2.65f, 0.44f, out int partnerSnap,
                           (val, rad) => Mathf.Abs(val - 3f) <= rad ? 3 : (int?)null) && partnerSnap == 3,
                    "存在合法勾股配对刻度时应优先卡入刻度 3");

                // 关闭 alwaysSnapNearestOnRelease 且缩小捕获范围时，2.42 应拒绝吸附
                puzzle.alwaysSnapNearestOnRelease = false;
                puzzle.tickSnapTolerance = 0.25f;
                puzzle.tenonSnapCapture = 0.02f;
                Assert(!puzzle.TrySnapTenonTickOnRelease(2.42f, 0.44f, out _),
                    "关闭 alwaysSnapNearestOnRelease 且超出捕获半径时 2.42 不得强制吸附");

                // 动态增大 tenonSnapCapture 应扩大有效捕获半径并允许 2.58 吸附至 3
                float smallRadius = puzzle.GetEffectiveTenonSnapRadiusTicks(0.44f);
                puzzle.tenonSnapCapture = 0.038f;
                float largeRadius = puzzle.GetEffectiveTenonSnapRadiusTicks(0.44f);
                Assert(largeRadius > smallRadius, "增大 tenonSnapCapture 必须扩大有效吸附半径");
                Assert(puzzle.TrySnapTenonTickOnRelease(2.58f, 0.44f, out int widenedSnap) && widenedSnap == 3,
                    "扩大 tenonSnapCapture 后 2.58 应吸附至刻度 3");
            }
            finally
            {
                Obj.DestroyImmediate(probeGo);
            }
        }

        static void VerifyPythagorean34SolveLidAndCheckpoint()
        {
            var root = new GameObject("TempMohistPuzzleRoot_34");
            var gouGo = new GameObject("GouTenon");
            var guGo = new GameObject("GuTenon");
            var knobGo = new GameObject("CenterKnob");
            var lidGo = new GameObject("RewardLid");
            var indicatorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            indicatorGo.name = "StatusIndicator";

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            var lockedMat = new Material(shader);
            var alignedMat = new Material(shader);
            var solvedFlow = ScriptableObject.CreateInstance<FlowNodeSO>();
            var audioProfile = ScriptableObject.CreateInstance<InteractableAudioProfile>();
            var dummyClip = AudioClip.Create("MohistSolvedDummy34", 128, 1, 44100, false);
            var playerRoot = CreateReadyMockPlayer(out var rpg, out var stage, out string tempDir);

            List<WorldTriggerNotice> notices = new();
            IDisposable sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, notices.Add, root);

            try
            {
                gouGo.transform.SetParent(root.transform, false);
                guGo.transform.SetParent(root.transform, false);
                knobGo.transform.SetParent(root.transform, false);
                lidGo.transform.SetParent(root.transform, false);
                indicatorGo.transform.SetParent(root.transform, false);

                gouGo.transform.localPosition = new Vector3(0.22f, 0.98f, -0.22f);
                guGo.transform.localPosition = new Vector3(0.22f, 0.98f, -0.22f);
                knobGo.transform.localPosition = new Vector3(0.22f, 1.04f, -0.22f);
                lidGo.transform.localPosition = new Vector3(0f, 1.0f, 0.5f);

                solvedFlow.flowId = "flow.ch02.mohist_tenon_solved";
                audioProfile.interactClips = new[] { dummyClip };
                audioProfile.interactVolume = 0.7f;

                var puzzle = root.AddComponent<GouguTenonPuzzleInteractable>();
                puzzle.rpg = rpg;
                puzzle.gouTenon = gouGo.transform;
                puzzle.guTenon = guGo.transform;
                puzzle.centerKnob = knobGo.transform;
                puzzle.rewardLid = lidGo.transform;
                puzzle.statusRenderer = indicatorGo.GetComponent<Renderer>();
                puzzle.lockedIndicatorMat = lockedMat;
                puzzle.alignedIndicatorMat = alignedMat;
                puzzle.solvedFlowNode = solvedFlow;
                puzzle.audioProfile = audioProfile;
                puzzle.maxTick = 5;

                var ruler = root.AddComponent<GouguScaleRulerView>();
                ruler.puzzle = puzzle;
                puzzle.scaleRulerView = ruler;
                ruler.EnsureBuilt();
                Assert(root.GetComponentsInChildren<Renderer>(true).Length == 1, "台面刻度 UI 不得引入额外 Renderer");
                var coordTxt = root.transform.Find("Gougu_ScaleRulerCanvas/勾股读数边框/勾股读数底板/当前刻度读数")?.GetComponent<Text>();
                Assert(coordTxt != null, "台面刻度画布必须创建 当前刻度读数 Text");
                Assert(Mathf.Approximately(puzzle.gouRestLocalX, 0.22f) && Mathf.Approximately(puzzle.gouTargetLocalX, -0.22f),
                    "默认勾榫行程应为右下角原点 +0.22 -> -0.22");
                Assert(Mathf.Approximately(puzzle.guRestLocalZ, -0.22f) && Mathf.Approximately(puzzle.guTargetLocalZ, 0.22f),
                    "默认股榫行程应为右下角原点 -0.22 -> +0.22");

                int solvedEvents = 0;
                int unitySolvedEvents = 0;
                int restoredEvents = 0;
                puzzle.Solved += () => solvedEvents++;
                puzzle.onSolved.AddListener(() => unitySolvedEvents++);
                puzzle.StateRestored += _ => restoredEvents++;

                puzzle.RestoreFromProgress();

                Assert(!puzzle.IsSolved && !puzzle.IsPythagoreanMatch && !puzzle.IsKnobUnlocked,
                    "初始状态 (0,0) 应未解且旋钮锁定");
                Assert(restoredEvents >= 1, "RestoreFromProgress 应触发 StateRestored");
                Assert(puzzle.statusRenderer.sharedMaterial == lockedMat, "初始状态指示材质应为 lockedIndicatorMat");
                Assert(Quaternion.Angle(Quaternion.identity, lidGo.transform.localRotation) < 0.1f, "初始匣盖应关闭");

                // 1) 非勾股坐标 (0,0)、(2,3)、(3,3)、(5,5) 均须锁定旋钮并拦截旋转
                Vector2Int[] invalidCoords =
                {
                    new Vector2Int(0, 0),
                    new Vector2Int(2, 3),
                    new Vector2Int(3, 3),
                    new Vector2Int(5, 5)
                };
                for (int i = 0; i < invalidCoords.Length; i++)
                {
                    Vector2Int c = invalidCoords[i];
                    puzzle.SetCoordinateTicks(c.x, c.y);
                    Assert(!puzzle.IsPythagoreanMatch && !puzzle.IsKnobUnlocked,
                        $"非勾股坐标 ({c.x},{c.y}) 不得解锁旋钮");
                    Assert(puzzle.statusRenderer.sharedMaterial == lockedMat,
                        $"非勾股坐标 ({c.x},{c.y}) 指示材质应保持 lockedIndicatorMat");
                    Assert(!puzzle.SetKnobNormalized(1f) && !puzzle.IsSolved && Mathf.Approximately(puzzle.KnobDegrees, 0f),
                        $"非勾股坐标 ({c.x},{c.y}) 下 SetKnobNormalized(1f) 必须被拦截");
                }
                Assert(notices.Count == 0, "未解锁前不得派发 WorldTriggerEvents");

                // 2) 勾榫至 3、股榫至 0：勾边到位但未成勾股对
                puzzle.SetCoordinateTicks(3f, 0f);
                Assert(puzzle.GouTickValue == 3 && puzzle.GuTickValue == 0, "刻度值应分别为 (3,0)");
                Assert(puzzle.IsGouAligned && !puzzle.IsPythagoreanMatch && !puzzle.IsKnobUnlocked,
                    "(3,0) 时勾榫对位但旋钮仍须锁定");
                Assert(Mathf.Approximately(gouGo.transform.localPosition.x, -0.044f) &&
                       Mathf.Approximately(gouGo.transform.localPosition.y, 0.98f) &&
                       Mathf.Approximately(gouGo.transform.localPosition.z, -0.22f),
                    "勾榫滑动必须保留局部 Y/Z 并精确到达刻度 3 (-0.044m)");
                Assert(puzzle.CanDemonstrate(guGo.transform), "(3,0) 时应引导股榫");

                // 3) 股榫至 4 -> (3,4) 构成勾股对并解锁旋钮
                puzzle.SetCoordinateTicks(3f, 4f);
                Assert(puzzle.GouTickValue == 3 && puzzle.GuTickValue == 4, "刻度值应为 (3,4)");
                Assert(puzzle.IsPythagoreanMatch && puzzle.IsKnobUnlocked, "(3,4) 必须触发 IsPythagoreanMatch 并解锁旋钮");
                Assert(Mathf.Approximately(guGo.transform.localPosition.x, 0.22f) &&
                       Mathf.Approximately(guGo.transform.localPosition.y, 0.98f) &&
                       Mathf.Approximately(guGo.transform.localPosition.z, 0.132f),
                    "股榫滑动必须保留局部 X/Y 并精确到达刻度 4 (+0.132m)");
                Assert(puzzle.statusRenderer.sharedMaterial == alignedMat, "(3,4) 时指示材质应切换为 alignedIndicatorMat");
                Assert(puzzle.CanDemonstrate(knobGo.transform), "(3,4) 后应引导中央旋钮");
                Assert(coordTxt.text == "勾 3  ·  股 4", $"台面刻度读数应同步更新为 '勾 3  ·  股 4'，实际='{coordTxt.text}'");

                // 4) 旋钮旋转至 90 度 -> 结算求解、事件与音效
                bool unlockedAttempt = puzzle.SetKnobNormalized(1f);
                Assert(unlockedAttempt && puzzle.IsSolved, "(3,4) 后 SetKnobNormalized(1f) 应解锁并解开机关");
                Assert(Mathf.Approximately(puzzle.KnobDegrees, 90f) &&
                       Quaternion.Angle(Quaternion.Euler(0f, 90f, 0f), knobGo.transform.localRotation) < 0.1f,
                    "中央旋钮应旋转至 90°");
                Assert(solvedEvents == 1 && unitySolvedEvents == 1, "Solved 与 onSolved 应各触发一次");
                Assert(rpg.IsFlowDone(solvedFlow), "solvedFlowNode 应被标记完成");
                Assert(puzzle.AudioPlayCount == 1 && puzzle.LastPlayedClip == dummyClip, "应通过共享播放器播放音效");
                Assert(notices.Count == 1 && notices[0].Source == puzzle &&
                       notices[0].Verb == WorldTriggerVerbs.Solved &&
                       notices[0].FlowId == "flow.ch02.mohist_tenon_solved",
                    "必须向 WorldTriggerEvents 发布 Solved 与 FlowId");

                // 5) 推进匣盖开盖动画 > 80°
                Quaternion closedLidRot = Quaternion.identity;
                for (int i = 0; i < 20; i++)
                    puzzle.TickPuzzle(0.04f);
                float lidAngle = Quaternion.Angle(closedLidRot, lidGo.transform.localRotation);
                Assert(lidAngle > 80f, $"联动匣盖开盖角度应 > 80° (actual={lidAngle:F1}°)");

                // 6) 打乱姿态后触发 LinearRpgController.CheckpointRestored -> 恢复已解姿态
                puzzle.SetCoordinateTicks(0f, 0f);
                knobGo.transform.localRotation = Quaternion.identity;
                lidGo.transform.localRotation = Quaternion.identity;

                var checkpointField = typeof(LinearRpgController).GetField("CheckpointRestored", BindingFlags.Instance | BindingFlags.NonPublic);
                var checkpointDel = checkpointField?.GetValue(rpg) as Action;
                Assert(checkpointDel != null, "puzzle 应已订阅 rpg.CheckpointRestored");
                checkpointDel.Invoke();

                Assert(puzzle.IsSolved && puzzle.IsPythagoreanMatch && puzzle.GouTickValue == 3 && puzzle.GuTickValue == 4,
                    "CheckpointRestored 后应恢复已解状态与首个合法勾股对 (3,4)");
                Assert(Mathf.Approximately(gouGo.transform.localPosition.x, -0.044f) &&
                       Mathf.Approximately(guGo.transform.localPosition.z, 0.132f),
                    "CheckpointRestored 后双榫应恢复 (3,4) 坐标位置");
                Assert(Quaternion.Angle(Quaternion.Euler(0f, 90f, 0f), knobGo.transform.localRotation) < 0.1f,
                    "CheckpointRestored 后旋钮应恢复 90° 锁止姿态");
                float restoredLidAngle = Quaternion.Angle(closedLidRot, lidGo.transform.localRotation);
                Assert(restoredLidAngle > 80f,
                    $"CheckpointRestored 后匣盖应恢复打开姿态 (actual={restoredLidAngle:F1}°)");
                Assert(puzzle.statusRenderer.sharedMaterial == alignedMat,
                    "CheckpointRestored 后指示材质应恢复 alignedIndicatorMat");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(root);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(stage);
                Obj.DestroyImmediate(solvedFlow);
                Obj.DestroyImmediate(audioProfile);
                Obj.DestroyImmediate(dummyClip);
                Obj.DestroyImmediate(lockedMat);
                Obj.DestroyImmediate(alignedMat);
                CleanupTempDir(tempDir);
            }
        }

        static void VerifySymmetric43PythagoreanSolve()
        {
            var root = new GameObject("TempMohistPuzzleRoot_43");
            var gouGo = new GameObject("GouTenon");
            var guGo = new GameObject("GuTenon");
            var knobGo = new GameObject("CenterKnob");
            var lidGo = new GameObject("RewardLid");
            var solvedFlow = ScriptableObject.CreateInstance<FlowNodeSO>();
            var playerRoot = CreateReadyMockPlayer(out var rpg, out var stage, out string tempDir);

            List<WorldTriggerNotice> notices = new();
            IDisposable sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, notices.Add, root);

            try
            {
                gouGo.transform.SetParent(root.transform, false);
                guGo.transform.SetParent(root.transform, false);
                knobGo.transform.SetParent(root.transform, false);
                lidGo.transform.SetParent(root.transform, false);

                solvedFlow.flowId = "flow.ch02.mohist_tenon_43";

                var puzzle = root.AddComponent<GouguTenonPuzzleInteractable>();
                puzzle.rpg = rpg;
                puzzle.gouTenon = gouGo.transform;
                puzzle.guTenon = guGo.transform;
                puzzle.centerKnob = knobGo.transform;
                puzzle.rewardLid = lidGo.transform;
                puzzle.solvedFlowNode = solvedFlow;
                puzzle.maxTick = 5;
                puzzle.gouRestLocalX = 0f;
                puzzle.gouTargetLocalX = 0.50f;
                puzzle.guRestLocalZ = 0f;
                puzzle.guTargetLocalZ = 0.50f;
                puzzle.RestoreFromProgress();

                puzzle.SetCoordinateTicks(4f, 1f);
                Assert(!puzzle.IsPythagoreanMatch && !puzzle.IsKnobUnlocked, "(4,1) 不得解锁");
                Assert(!puzzle.SetKnobNormalized(1f), "(4,1) 时旋钮必须拦截");

                puzzle.SetCoordinateTicks(4f, 3f);
                Assert(puzzle.GouTickValue == 4 && puzzle.GuTickValue == 3, "对称坐标应读出 (4,3)");
                Assert(puzzle.IsPythagoreanMatch && puzzle.IsKnobUnlocked, "(4,3) 必须对称解锁旋钮");
                Assert(puzzle.SetKnobNormalized(1f) && puzzle.IsSolved, "(4,3) 后旋转旋钮 90° 应完成求解");
                Assert(notices.Count == 1 && notices[0].Verb == WorldTriggerVerbs.Solved,
                    "(4,3) 求解应派发 WorldTriggerVerbs.Solved");

                for (int i = 0; i < 20; i++)
                    puzzle.TickPuzzle(0.04f);
                float lidAngle = Quaternion.Angle(Quaternion.identity, lidGo.transform.localRotation);
                Assert(lidAngle > 80f, $"(4,3) 解开后联动匣盖应打开 > 80° (actual={lidAngle:F1}°)");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(root);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(stage);
                Obj.DestroyImmediate(solvedFlow);
                CleanupTempDir(tempDir);
            }
        }

        static void VerifyPinchAndRayCartesianInteraction()
        {
            var root = new GameObject("TempMohistRayPinchRoot");
            var gouGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gouGo.name = "GouTenon";
            var guGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            guGo.name = "GuTenon";
            var knobGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            knobGo.name = "CenterKnob";
            var lidGo = new GameObject("RewardLid");
            var indicatorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            indicatorGo.name = "StatusIndicator";

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            var lockedMat = new Material(shader);
            var alignedMat = new Material(shader);
            var unlockClip = AudioClip.Create("MohistTenonUnlockDummy", 128, 1, 44100, false);
            var solvedFlow = ScriptableObject.CreateInstance<FlowNodeSO>();
            var playerRoot = CreateReadyMockPlayer(out var rpg, out var stage, out string tempDir);

            List<WorldTriggerNotice> notices = new();
            IDisposable sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, notices.Add, root);

            try
            {
                gouGo.transform.SetParent(root.transform, false);
                gouGo.transform.localScale = new Vector3(0.10f, 0.08f, 0.14f);
                gouGo.transform.localPosition = new Vector3(0.22f, 0.98f, -0.34f);

                guGo.transform.SetParent(root.transform, false);
                guGo.transform.localScale = new Vector3(0.14f, 0.08f, 0.10f);
                guGo.transform.localPosition = new Vector3(0.34f, 0.98f, -0.22f);

                knobGo.transform.SetParent(root.transform, false);
                knobGo.transform.localScale = new Vector3(0.14f, 0.04f, 0.14f);
                knobGo.transform.localPosition = new Vector3(0.22f, 1.04f, -0.22f);

                lidGo.transform.SetParent(root.transform, false);
                lidGo.transform.localPosition = new Vector3(0f, 1.0f, 0.5f);

                indicatorGo.transform.SetParent(root.transform, false);
                indicatorGo.transform.localPosition = new Vector3(0.22f, 1.12f, -0.22f);

                Physics.SyncTransforms();

                solvedFlow.flowId = "flow.ch02.mohist_tenon_vr";

                var puzzle = root.AddComponent<GouguTenonPuzzleInteractable>();
                puzzle.managedByCoordinator = true;
                puzzle.rpg = rpg;
                puzzle.gouTenon = gouGo.transform;
                puzzle.guTenon = guGo.transform;
                puzzle.centerKnob = knobGo.transform;
                puzzle.rewardLid = lidGo.transform;
                puzzle.statusRenderer = indicatorGo.GetComponent<Renderer>();
                puzzle.lockedIndicatorMat = lockedMat;
                puzzle.alignedIndicatorMat = alignedMat;
                puzzle.tenonUnlockClip = unlockClip;
                puzzle.solvedFlowNode = solvedFlow;
                puzzle.maxTick = 5;
                puzzle.settleSeconds = 0.15f;

                int snapEvents = 0;
                puzzle.TenonSnapped += _ => snapEvents++;
                puzzle.RestoreFromProgress();

                // 0) 未满足勾股对时近手捏合旋钮 -> 必须被拦截
                Vector3 knobPt = knobGo.transform.position + Vector3.up * 0.04f;
                SetMockHands(rpg, default, MakePinchHand(knobPt, closed: true, Time.realtimeSinceStartupAsDouble, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);
                Assert(!puzzle.IsGripping && Mathf.Approximately(puzzle.KnobDegrees, 0f),
                    "非勾股坐标时捏合中央旋钮不得触发抓持或转动");

                SetMockHands(rpg, default, MakePinchHand(knobPt, closed: false, Time.realtimeSinceStartupAsDouble, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);

                // 1) 近手捏合勾榫沿局部 X 向左滑到刻度 3 附近 (-0.032m) -> 松手吸附到整数刻度 3 (-0.044m)
                Vector3 gouStart = gouGo.transform.position;
                Vector3 gouNearTick3 = root.transform.TransformPoint(new Vector3(-0.032f, 0.98f, -0.34f));
                SetMockHands(rpg, default, MakePinchHand(gouStart, closed: true, Time.realtimeSinceStartupAsDouble, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.IsGrippingGou, "近手捏合勾榫应抓取 GouTenon");

                SetMockHands(rpg, default, MakePinchHand(gouNearTick3, closed: true, Time.realtimeSinceStartupAsDouble, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);
                SetMockHands(rpg, default, MakePinchHand(gouNearTick3, closed: false, Time.realtimeSinceStartupAsDouble, "VR_RightPinch"));
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.GouTickValue == 3 && Mathf.Approximately(gouGo.transform.localPosition.x, -0.044f) && snapEvents == 1,
                    $"勾榫松手后应离散吸附至刻度 3 并触发 TenonSnapped (actualTick={puzzle.GouTickFloat:F2}, x={gouGo.transform.localPosition.x:F3})");
                Assert(puzzle.statusRenderer.sharedMaterial == lockedMat, "单榫就位时指示材质应保持 lockedIndicatorMat");

                // 2) 手腕射线远程拖拽股榫沿局部 Z 向上滑到刻度 4 附近 (+0.145m) -> 松手吸附到刻度 4 (+0.132m) 并解锁 (3,4)
                Vector3 wristOrigin = root.transform.TransformPoint(new Vector3(0.34f, 1.55f, -0.95f));
                Vector3 guAim0 = guGo.transform.position;
                Vector3 guAim1 = root.transform.TransformPoint(new Vector3(0.34f, 0.98f, 0.145f));

                // I03: 远程悬停即应点亮手腕射线与目标高亮
                var rayHover = MakePinchHand(wristOrigin, closed: false, Time.realtimeSinceStartupAsDouble, "VR_RightPinch");
                rayHover.rayValid = true;
                rayHover.rayOrigin = wristOrigin;
                rayHover.rayDirection = (guAim0 - wristOrigin).normalized;
                SetMockHands(rpg, default, rayHover);
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.RayVisible && puzzle.HoveredTargetName == "Gu",
                    $"I03 远指股榫悬停时应显示手腕射线 (RayVisible={puzzle.RayVisible}, target={puzzle.HoveredTargetName})");

                var rayGrab0 = MakePinchHand(wristOrigin, closed: true, Time.realtimeSinceStartupAsDouble, "VR_RightPinch");
                rayGrab0.rayValid = true;
                rayGrab0.rayOrigin = wristOrigin;
                rayGrab0.rayDirection = (guAim0 - wristOrigin).normalized;
                SetMockHands(rpg, default, rayGrab0);
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.IsGrippingGu && puzzle.RayVisible, "手腕射线瞄准股榫捏合应远程抓取 GuTenon 并保持射线可见");

                var rayGrab1 = MakePinchHand(wristOrigin, closed: true, Time.realtimeSinceStartupAsDouble, "VR_RightPinch");
                rayGrab1.rayValid = true;
                rayGrab1.rayOrigin = wristOrigin;
                rayGrab1.rayDirection = (guAim1 - wristOrigin).normalized;
                SetMockHands(rpg, default, rayGrab1);
                puzzle.TickPuzzle(0.02f);

                var rayRelease = MakePinchHand(wristOrigin, closed: false, Time.realtimeSinceStartupAsDouble, "VR_RightPinch");
                rayRelease.rayValid = true;
                rayRelease.rayOrigin = wristOrigin;
                rayRelease.rayDirection = (guAim1 - wristOrigin).normalized;
                SetMockHands(rpg, default, rayRelease);
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.GuTickValue == 4 && puzzle.IsPythagoreanMatch && puzzle.IsKnobUnlocked && snapEvents == 2,
                    $"手腕射线将股榫拖至刻度 4 松手后应吸附到 (3,4) 并解锁旋钮 (actual={puzzle.GouTickValue},{puzzle.GuTickValue})");
                Assert(puzzle.statusRenderer.sharedMaterial == alignedMat && puzzle.AudioPlayCount == 1 && puzzle.LastPlayedClip == unlockClip,
                    "(3,4) 解锁旋钮时应切换 alignedIndicatorMat 并播放解锁提示音");

                // 3) 近手捏合旋钮并扭转手腕 90 度 -> 松手磁吸并稳态结算
                var knobTwist0 = MakePinchHand(knobPt, closed: true, Time.realtimeSinceStartupAsDouble, "VR_RightPinch");
                knobTwist0.gripPoseValid = true;
                knobTwist0.gripPosition = knobPt;
                knobTwist0.gripRotation = Quaternion.Euler(0f, 0f, 0f);
                SetMockHands(rpg, default, knobTwist0);
                puzzle.TickPuzzle(0.02f);
                Assert(puzzle.IsGrippingKnob, "(3,4) 对位后捏合中央旋钮应抓取成功");

                var knobTwist1 = knobTwist0;
                knobTwist1.rightObserved = Time.realtimeSinceStartupAsDouble;
                knobTwist1.gripRotation = Quaternion.Euler(0f, 86f, 0f);
                SetMockHands(rpg, default, knobTwist1);
                puzzle.TickPuzzle(0.02f);

                var knobRelease = MakePinchHand(knobPt, closed: false, Time.realtimeSinceStartupAsDouble, "VR_RightPinch");
                SetMockHands(rpg, default, knobRelease);
                puzzle.TickPuzzle(0.02f);
                Assert(!puzzle.IsGripping && puzzle.IsKnobAligned, "旋钮转至目标磁吸范围并松手后应吸附对齐");

                for (int i = 0; i < 10; i++)
                    puzzle.TickPuzzle(0.03f);

                Assert(puzzle.IsSolved && notices.Count == 1 && notices[0].Verb == WorldTriggerVerbs.Solved,
                    "稳态保持后应完成求解并派发 WorldTriggerVerbs.Solved");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(root);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(stage);
                Obj.DestroyImmediate(solvedFlow);
                Obj.DestroyImmediate(lockedMat);
                Obj.DestroyImmediate(alignedMat);
                Obj.DestroyImmediate(unlockClip);
                CleanupTempDir(tempDir);
            }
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

        internal static GameObject CreateReadyMockPlayer(out LinearRpgController rpg, out RpgStageDefinition stage, out string tempDir)
        {
            tempDir = Path.Combine(Path.GetTempPath(), "narutovr-mohist-qa-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string savePath = Path.Combine(tempDir, "save.json");

            var root = new GameObject("MockMohistPlayer", typeof(LinearRpgController), typeof(SkillInputController));
            rpg = root.GetComponent<LinearRpgController>();
            var playerObj = root.GetComponent<PlayerObj>();
            playerObj.Initialize(null);

            stage = ScriptableObject.CreateInstance<RpgStageDefinition>();
            stage.stageId = "mock.stage.ch02";
            stage.hideFlags = HideFlags.DontSave;

            var navGo = new GameObject("MockNav");
            navGo.transform.SetParent(root.transform, false);
            var nav = navGo.AddComponent<NavigationNode>();
            nav.nodeId = "cp.mock.ch02";

            rpg.route = new[] { new StageCheckpoint { stage = stage, checkpoint = nav } };
            rpg.skills = root.GetComponent<SkillInputController>();
            playerObj.Model.Chapter.Configure(new[] { stage.stageId });

            var store = new RpgSaveStore(UnityRpgSaveJson.Instance, savePath, "mohist-qa", Array.Empty<string>());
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

        internal static void CleanupTempDir(string dir)
        {
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }
}
#endif
