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
    /// <summary>三进新增物理机关（悬锤/杠杆秤/窥天筒/水车）与醒神松墨/补给容器回归校验。</summary>
    public static class ThreeJinInteractionsChecks
    {
        const string ReportPath = "Logs/threejin-interactions-checks.txt";

        [MenuItem("NarutoVR/检查/三进新增交互校验")]
        public static void RunBatch()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("请退出播放模式后运行三进新增交互校验。");

            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, DateTimeOffset.Now.ToString("o") + "\n");

            int passed = 0;
            Check("PlumbPendulumInteractable 轻拨起摆、阻尼振荡与 Swung 事件", VerifyPlumbPendulum, ref passed);
            Check("PlumbPendulumInteractable 手部抓拉-撒手切向自由摆动与阻尼衰减", VerifyPlumbGrabPullRelease, ref passed);
            Check("PlumbRopeChainDriver 7 骨骼蒙皮麻绳 Verlet 柔性弯折与铜锤跟随校验", VerifyPlumbMultiBoneRopeDriver, ref passed);
            Check("LeverScaleBalanceController 与砝码/刻度钩杠杆力矩、垂向保平、定衡节点与 Balanced 事件", VerifyLeverScale, ref passed);
            Check("LeverScaleBalanceController 三砝码无虚重等臂（0.10+0.20==0.30）与不等重比例倾转校验", VerifyThreeWeightEqualArmBalance, ref passed);
            Check("LeverScaleWeightInteractable 手部抓取-悬空卸力-拖放吸附（左盘/右钩/石案）", VerifyWeightGrabDragDrop, ref passed);
            Check("SightingScopeInteractable 预设循环、限位平滑转向与 Aimed 事件", VerifySightingScope, ref passed);
            Check("WaterwheelRotator 按 RPM 与传动比驱动水车与齿轮", VerifyWaterwheelRotator, ref passed);
            Check("PineInkItem、ChapterPineInkSupply、SupplyRewardContainerInteractable 与 v2 存档兼容", VerifyPineInkAndSupplyContainer, ref passed);

            File.AppendAllText(ReportPath, $"PASS TOTAL={passed}\nPASS END\n");
            Debug.Log($"三进新增交互校验通过：{passed} 项。报告：{ReportPath}");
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

        static void VerifyPlumbPendulum()
        {
            var go = new GameObject("PlumbPendulum");
            var pivot = new GameObject("Plumb_Cord_And_Bob");
            var bob = new GameObject("BobPoint");
            var received = new List<WorldTriggerNotice>();
            IDisposable sub = null;

            try
            {
                pivot.transform.SetParent(go.transform, false);
                bob.transform.SetParent(pivot.transform, false);
                bob.transform.localPosition = new Vector3(0f, -0.85f, 0f);

                var pendulum = go.AddComponent<PlumbPendulumInteractable>();
                pendulum.pendulumPivot = pivot.transform;
                pendulum.bobPoint = bob.transform;
                pendulum.enableHandBrush = false;
                pendulum.cordLength = 0.85f;
                pendulum.angularDamping = 0.8f;
                pendulum.nudgeAngularSpeedDeg = 65f;

                sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, n =>
                {
                    if (n.Source == pendulum)
                        received.Add(n);
                }, pendulum);

                var ctx = InteractionContext.Scripted(origin: new Vector3(0f, -0.85f, -1f));
                Assert(pendulum.OnInteract(ctx), "悬锤 OnInteract 应返回 true");
                Assert(pendulum.AngularVelocityDeg.magnitude > 50f, "交互后应获得起摆角速度");
                Assert(received.Count == 1 && received[0].Verb == "Swung", "悬锤应发布 Swung 通用触发事件");

                pendulum.TickPendulum(0.20f);
                float peakAngle = pendulum.CurrentAnglesDeg.magnitude;
                Assert(peakAngle > 1f && peakAngle <= pendulum.maxAngleDegrees, $"推进后应产生明显摆角（当前={peakAngle:F2}°）");

                float initialEnergy = pendulum.CurrentAnglesDeg.sqrMagnitude + pendulum.AngularVelocityDeg.sqrMagnitude * 0.05f;
                for (int i = 0; i < 150; i++)
                    pendulum.TickPendulum(0.02f);
                float dampedEnergy = pendulum.CurrentAnglesDeg.sqrMagnitude + pendulum.AngularVelocityDeg.sqrMagnitude * 0.05f;
                Assert(dampedEnergy < initialEnergy * 0.5f, "阻尼摆动 3 秒后机械能应显著衰减");

                // 补充验证：模拟 Blender -90° X 旋转枢纽与父空间轴向时仍能双轴摆动
                var rotatedRoot = new GameObject("RotatedPlumbRoot");
                rotatedRoot.transform.SetParent(go.transform, false);
                var rotatedPivot = new GameObject("RotatedPivot");
                rotatedPivot.transform.SetParent(rotatedRoot.transform, false);
                rotatedPivot.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                var rotatedBob = new GameObject("RotatedBob");
                rotatedBob.transform.SetParent(rotatedPivot.transform, false);
                rotatedBob.transform.localPosition = new Vector3(0f, 0f, -0.85f);
                var rotatedPendulum = rotatedPivot.AddComponent<PlumbPendulumInteractable>();
                rotatedPendulum.pendulumPivot = rotatedPivot.transform;
                rotatedPendulum.bobPoint = rotatedBob.transform;
                rotatedPendulum.enableHandBrush = false;
                rotatedPendulum.swingAxisA = Vector3.right;
                rotatedPendulum.swingAxisB = Vector3.forward; // parent-space forward aligns with localDown on -90X pivot
                Assert(rotatedPendulum.OnInteract(InteractionContext.Scripted(origin: new Vector3(0f, -0.85f, -1f))),
                    "旋转枢纽悬锤交互应成功");
                rotatedPendulum.TickPendulum(0.15f);
                Assert(rotatedPendulum.CurrentAnglesDeg.magnitude > 0.5f &&
                       Vector3.Angle(Vector3.down, rotatedBob.transform.position - rotatedPivot.transform.position) > 0.5f,
                    "即使 FBX 枢纽带 -90° X 旋转，前后轻拨仍应产生真实离垂摆角");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(go);
            }
        }

        static void VerifyPlumbMultiBoneRopeDriver()
        {
            var root = new GameObject("PlumbMultiBoneRopeTest");
            Mesh ropeMesh = null;
            try
            {
                var pivot = new GameObject("Plumb_Cord_And_Bob");
                pivot.transform.SetParent(root.transform, false);
                pivot.transform.position = new Vector3(0f, 1.10f, 0f);

                var bobAnchor = new GameObject("PlumbBobAnchor");
                bobAnchor.transform.SetParent(pivot.transform, false);
                bobAnchor.transform.localPosition = new Vector3(0f, -0.26f, 0f);

                var plumb = pivot.AddComponent<PlumbPendulumInteractable>();
                plumb.pendulumPivot = pivot.transform;
                plumb.bobPoint = bobAnchor.transform;
                plumb.cordLength = 0.26f;
                plumb.enableHandBrush = false;

                var ropeRoot = new GameObject("PlumbRope_SkinnedRoot");
                ropeRoot.transform.SetParent(root.transform, false);
                ropeRoot.transform.position = pivot.transform.position;

                const int boneCount = 7;
                const float ropeLen = 0.20f;
                var bones = new Transform[boneCount];
                for (int i = 0; i < boneCount; i++)
                {
                    var b = new GameObject($"RopeBone_{i}");
                    b.transform.SetParent(ropeRoot.transform, false);
                    b.transform.localPosition = new Vector3(0f, -(i / (float)(boneCount - 1)) * ropeLen, 0f);
                    bones[i] = b.transform;
                }

                ropeMesh = PlumbRopeChainDriver.BuildProceduralRopeMesh(boneCount, ropeLen);
                Assert(ropeMesh != null && ropeMesh.vertexCount > 30 && ropeMesh.bindposes.Length == boneCount && ropeMesh.boneWeights.Length == ropeMesh.vertexCount,
                    "BuildProceduralRopeMesh 必须生成有效顶点、7 根 bindposes 与完整 boneWeights");

                var smrGo = new GameObject("RopeSMR");
                smrGo.transform.SetParent(ropeRoot.transform, false);
                var smr = smrGo.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = ropeMesh;
                smr.bones = bones;
                smr.rootBone = bones[0];

                var bobVisual = new GameObject("PlumbBob_Visual");
                bobVisual.transform.SetParent(ropeRoot.transform, false);

                var driver = pivot.AddComponent<PlumbRopeChainDriver>();
                driver.pendulum = plumb;
                driver.topAnchor = ropeRoot.transform;
                driver.bobAnchor = bobAnchor.transform;
                driver.bobVisual = bobVisual.transform;
                driver.ropeBones = bones;
                driver.ropeLength = ropeLen;
                driver.InitializeChain();

                // 轻拨后推进多帧，验证顶部骨骼固定不动、末端骨骼随锤摆动、中间骨骼自然弯折跟随
                Assert(plumb.OnInteract(InteractionContext.Scripted(origin: new Vector3(0f, 0.85f, -0.8f))), "悬锤轻拨应成功");
                for (int i = 0; i < 15; i++)
                {
                    plumb.TickPendulum(0.02f);
                    driver.StepSimulation(0.02f);
                }

                Assert(Vector3.Distance(driver.GetBoneWorldPosition(0), ropeRoot.transform.position) < 0.001f,
                    "第 0 根顶骨必须牢牢锚定在挂环位置");
                float midLateral = new Vector2(driver.GetBoneWorldPosition(3).x, driver.GetBoneWorldPosition(3).z).magnitude;
                float endLateral = new Vector2(driver.GetBoneWorldPosition(boneCount - 1).x, driver.GetBoneWorldPosition(boneCount - 1).z).magnitude;
                Assert(midLateral > 0.002f && endLateral > midLateral,
                    $"多骨绳链在摆动中应由顶到底平滑偏摆（mid={midLateral:F4}, end={endLateral:F4}）");
                Assert(Vector3.Distance(bobVisual.transform.position, driver.GetBoneWorldPosition(boneCount - 1)) < 0.002f,
                    "铜锤视觉节点必须紧贴末端绳骨");
            }
            finally
            {
                if (ropeMesh) Obj.DestroyImmediate(ropeMesh);
                Obj.DestroyImmediate(root);
            }
        }

        static void VerifyLeverScale()
        {
            var scaleRoot = new GameObject("PlumbScale");
            var beamGo = new GameObject("Scale_Beam");
            var leftPanGo = new GameObject("Scale_Pan");
            var rightHangerGo = new GameObject("Scale_RightHanger");
            var weightGo = new GameObject("Weight_Medium");
            var hangerInteractGo = new GameObject("RightHangerInteractable");
            var tableGo = new GameObject("TableSurface");
            var flowNode = ScriptableObject.CreateInstance<FlowNodeSO>();
            var playerRoot = CreateMockPlayerController(out _);
            var received = new List<WorldTriggerNotice>();
            IDisposable sub = null;

            try
            {
                flowNode.flowId = "flow.scale.calibrated";
                beamGo.transform.SetParent(scaleRoot.transform, false);
                leftPanGo.transform.SetParent(scaleRoot.transform, false);
                rightHangerGo.transform.SetParent(scaleRoot.transform, false);
                tableGo.transform.SetParent(scaleRoot.transform, false);
                weightGo.transform.SetParent(tableGo.transform, false);
                hangerInteractGo.transform.SetParent(rightHangerGo.transform, false);

                leftPanGo.transform.localPosition = new Vector3(-0.274f, -0.05f, 0f);
                rightHangerGo.transform.localPosition = new Vector3(0.26f, -0.05f, 0f);

                var rpg = playerRoot.GetComponent<LinearRpgController>();
                var scale = scaleRoot.AddComponent<LeverScaleBalanceController>();
                scale.rpg = rpg;
                scale.scaleBeam = beamGo.transform;
                scale.leftPan = leftPanGo.transform;
                scale.rightHanger = rightHangerGo.transform;
                scale.leftArmLength = 0.274f;
                scale.rightNotchDistances = new[] { 0.14f, 0.274f, 0.38f, 0.50f };
                scale.activeNotchIndex = 0; // 先置于 0.14m（失衡）
                scale.leftPanTareMass = 0.25f;
                scale.balanceToleranceDegrees = 2.5f;
                scale.balanceHoldSeconds = 0.6f;
                scale.calibratedFlowNode = flowNode;

                var weight = weightGo.AddComponent<LeverScaleWeightInteractable>();
                weight.scale = scale;
                weight.massKg = 0.25f;
                weight.weightLabel = "中砝码";
                scale.RegisterWeight(weight);

                var hangerInteract = hangerInteractGo.AddComponent<LeverScaleHangerInteractable>();
                hangerInteract.scale = scale;

                int balancedEventCount = 0;
                scale.Balanced += _ => balancedEventCount++;
                sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, n =>
                {
                    if (n.Source == scale)
                        received.Add(n);
                }, scale);

                // 1) 空右钩：左盘基准负荷应使秤杆向左倾（正角）
                for (int i = 0; i < 40; i++)
                    scale.TickBalance(0.02f);
                Assert(scale.BeamAngleDegrees > 5f && !scale.IsBalanced,
                    $"仅左盘基准负荷时应明显左倾且未定衡（当前={scale.BeamAngleDegrees:F2}°）");
                Assert(Vector3.Angle(leftPanGo.transform.up, Vector3.up) < 0.05f, "左倾时左秤盘仍应保持世界垂向水平");
                Assert(Vector3.Angle(rightHangerGo.transform.up, Vector3.up) < 0.05f, "左倾时右秤钩仍应保持世界垂向水平");

                // 2) 将 0.25kg 砝码挂到右秤钩（0.14m 刻度）：0.25*0.274 > 0.25*0.14，仍未平
                var ctx = InteractionContext.Scripted(rpg);
                Assert(weight.OnInteract(ctx), "砝码首次交互应成功");
                Assert(weight.IsOnRightHanger && Mathf.Approximately(scale.RightTotalMass, 0.25f),
                    "首次交互应将砝码挂至右秤钩并由天平实时计入右总质量");
                for (int i = 0; i < 40; i++)
                    scale.TickBalance(0.02f);
                Assert(!scale.IsBalanced && scale.BeamAngleDegrees > 2.5f, "0.14m 刻度右力矩不足时不应定衡");

                // 3) 拨动右秤钩至 0.274m 刻度：m_L * L_L == m_R * L_R
                Assert(hangerInteract.OnInteract(ctx), "右秤钩步进刻度交互应成功");
                Assert(scale.ActiveNotchIndex == 1 && Mathf.Approximately(scale.CurrentRightArmLength, 0.274f),
                    "步进一次后应切换至 0.274m 刻度");
                Assert(Mathf.Abs(scale.NetTorque) < 0.0001f, "力矩相等时净力矩应为 0");

                for (int i = 0; i < 100; i++)
                    scale.TickBalance(0.02f);

                Assert(scale.IsBalanced && Mathf.Abs(scale.BeamAngleDegrees) <= scale.balanceToleranceDegrees,
                    $"力矩平衡并保持超过 {scale.balanceHoldSeconds}s 后应判定定衡（当前={scale.BeamAngleDegrees:F2}°）");
                Assert(Vector3.Angle(leftPanGo.transform.up, Vector3.up) < 0.05f &&
                       Vector3.Angle(rightHangerGo.transform.up, Vector3.up) < 0.05f,
                    "定衡全过程中左盘与右秤钩必须维持垂向水平");
                Assert(balancedEventCount == 1, "定衡事件应精确触发一次");
                Assert(received.Count == 1 && received[0].Verb == "Balanced" && received[0].FlowId == "flow.scale.calibrated",
                    "定衡后应发布 Balanced 通用事件并携带 calibratedFlowNode ID");

                FieldInfo markedField = typeof(LeverScaleBalanceController).GetField("hasMarkedFlow", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert(markedField != null && (bool)markedField.GetValue(scale),
                    "定衡后应已执行 calibratedFlowNode 流程标记路径");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(scaleRoot);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(flowNode);
            }
        }

        static void VerifySightingScope()
        {
            var go = new GameObject("SightingScope");
            var yoke = new GameObject("Scope_AzimuthYoke");
            var barrel = new GameObject("Scope_Barrel");
            var received = new List<WorldTriggerNotice>();
            IDisposable sub = null;

            try
            {
                yoke.transform.SetParent(go.transform, false);
                barrel.transform.SetParent(yoke.transform, false);

                var scope = go.AddComponent<SightingScopeInteractable>();
                scope.azimuthYoke = yoke.transform;
                scope.barrel = barrel.transform;
                scope.minYaw = -40f;
                scope.maxYaw = 40f;
                scope.minPitch = -15f;
                scope.maxPitch = 20f;
                scope.slewSpeedDegPerSec = 90f;
                scope.presets = new[]
                {
                    new ScopePreset { label = "靶标一", yawDegrees = 20f, pitchDegrees = -10f },
                    new ScopePreset { label = "超限靶标", yawDegrees = 80f, pitchDegrees = 50f }
                };

                sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, n =>
                {
                    if (n.Source == scope)
                        received.Add(n);
                }, scope);

                var ctx = InteractionContext.Scripted();
                Assert(scope.OnInteract(ctx), "首次交互窥天筒应切换到预设 0");
                Assert(scope.ActivePresetIndex == 0 && received.Count == 1 && received[0].Verb == "Aimed",
                    "首次交互应发布 Aimed 事件");

                scope.TickScope(0.1f);
                Assert(scope.CurrentYawDegrees > 0f && scope.CurrentYawDegrees < 20f, "平滑转向途中应处于中间角度");
                scope.TickScope(1.0f);
                Assert(Mathf.Approximately(scope.CurrentYawDegrees, 20f) && Mathf.Approximately(scope.CurrentPitchDegrees, -10f),
                    "足够时间后应精确到达预设 0 角度");

                Assert(scope.OnInteract(ctx), "第二次交互窥天筒应切换到预设 1");
                scope.TickScope(2.0f);
                Assert(Mathf.Approximately(scope.CurrentYawDegrees, 40f) && Mathf.Approximately(scope.CurrentPitchDegrees, 20f),
                    "超限预设必须被限位在 [minYaw, maxYaw] 与 [minPitch, maxPitch]");
                Assert(received.Count == 2 && received[1].Verb == "Aimed", "第二次交互应再次发布 Aimed 事件");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(go);
            }
        }

        static void VerifyWaterwheelRotator()
        {
            var go = new GameObject("BronzeWaterwheel");
            var rotor = new GameObject("Waterwheel_Rotor");
            var gear = new GameObject("Waterwheel_DriveGear");

            try
            {
                rotor.transform.SetParent(go.transform, false);
                gear.transform.SetParent(go.transform, false);

                var rotator = go.AddComponent<WaterwheelRotator>();
                rotator.wheelRotor = rotor.transform;
                rotator.driveGear = gear.transform;
                rotator.localAxis = Vector3.right;
                rotator.rpm = 10f; // 60 deg/s
                rotator.gearRatio = 2f; // 120 deg/s

                rotator.TickRotation(0.5f); // rotor +30 deg, gear +60 deg
                Assert(Mathf.Approximately(rotator.AccumulatedRotorDegrees, 30f),
                    $"10 RPM 推进 0.5s 应累计旋转 30°（当前={rotator.AccumulatedRotorDegrees:F2}°）");
                float rotorAngle = Quaternion.Angle(rotor.transform.localRotation, Quaternion.AngleAxis(30f, Vector3.right));
                float gearAngle = Quaternion.Angle(gear.transform.localRotation, Quaternion.AngleAxis(60f, Vector3.right));
                Assert(rotorAngle < 0.05f && gearAngle < 0.05f,
                    "水车转轮与传动齿轮必须按 RPM 与 gearRatio 精确绕局部轴旋转");
            }
            finally
            {
                Obj.DestroyImmediate(go);
            }
        }

        static void VerifyPineInkAndSupplyContainer()
        {
            var supplyGo = new GameObject("PineInkSupply");
            var containerGo = new GameObject("PineInkRewardChest");
            var lidGo = new GameObject("ChestLid");
            var anchorGo = new GameObject("SpawnAnchor");
            var recovery = ScriptableObject.CreateInstance<RestoreDuLiItemEffectSO>();
            var config = ScriptableObject.CreateInstance<ContainerConfigSO>();
            var flowNode = ScriptableObject.CreateInstance<FlowNodeSO>();
            var playerRoot = CreateMockPlayerController(out var playerObj);
            string dir = Path.Combine(Path.GetTempPath(), "narutovr-pineink-qa-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string savePath = Path.Combine(dir, "save.json");

            try
            {
                lidGo.transform.SetParent(containerGo.transform, false);
                anchorGo.transform.SetParent(containerGo.transform, false);
                recovery.amount = 25f;
                flowNode.flowId = "flow.supply.pineink";
                config.openMode = ContainerOpenMode.Instant;

                var rpg = playerRoot.GetComponent<LinearRpgController>();
                var supply = supplyGo.AddComponent<ChapterPineInkSupply>();
                supply.player = rpg;
                supply.fallbackRecovery = recovery;

                var container = containerGo.AddComponent<SupplyRewardContainerInteractable>();
                container.defaultPlayer = rpg;
                container.config = config;
                container.movingPart = lidGo.transform;
                container.spawnAnchor = anchorGo.transform;
                container.completionFlowNode = flowNode;
                container.rewardKind = SupplyRewardKind.ChapterPineInk;
                container.pineInkSupply = supply;

                // 1) 通过 SupplyRewardContainerInteractable 发放，且防重发
                var ctx = InteractionContext.Scripted(rpg);
                Assert(container.OnInteract(ctx), "补给容器首次交互应成功");
                Assert(supply.HasItem && supply.Item != null, "应通过 ChapterPineInkSupply 成功发放 PineInkItem");
                Assert(!container.OnInteract(ctx), "补给容器二次交互必须被拒绝");
                Assert(!supply.TryGrant(anchorGo.transform, out var dup) && dup == null, "TryGrant 幂等不得重复发放");

                var ink = supply.Item;
                int changedEvents = 0;
                ink.RemainingChanged += _ => changedEvents++;

                // 2) BreakOne 恢复度力并减少分段
                playerObj.State.Respawn(100f, 40f, 0.0);
                Assert(ink.Remaining == 3, "新发放松墨应有 3 截");
                Assert(ink.BreakOne(playerObj.State), "BreakOne 应成功");
                Assert(ink.Remaining == 2 && changedEvents == 1, "BreakOne 后剩余截数应为 2 并触发 RemainingChanged");
                Assert(Mathf.Approximately(playerObj.State.Mana, 65f), $"BreakOne 应恢复 25 点度力（当前={playerObj.State.Mana}）");
                Assert(!ink.segments[2].gameObject.activeSelf && ink.segments[1].gameObject.activeSelf && ink.segments[0].gameObject.activeSelf,
                    "第 3 截视觉应隐藏，前 2 截保留显示");

                // 3) RestoreRemaining 同步分段视觉
                ink.RestoreRemaining(1);
                Assert(ink.Remaining == 1 && !ink.segments[1].gameObject.activeSelf && ink.segments[0].gameObject.activeSelf,
                    "RestoreRemaining(1) 应仅激活第 1 截");

                // 4) RpgPineInkCheckpoint + RpgSaveStore v2 往返及缺失 pineInk 的旧版 v2 兼容
                var cp = playerObj.Model.Vitals.CaptureCheckpoint(0.0);
                supply.CaptureEquipment(cp);
                Assert(cp.pineInk != null && cp.pineInk.owned && cp.pineInk.remainingSegments == 1,
                    "CaptureEquipment 应保存 owned=true 且 remainingSegments=1");

                playerObj.Model.CompleteFlow("flow.scale.calibrated");
                var exported = playerObj.Model.Export(cp, "cp.threejin");
                var store = new RpgSaveStore(UnityRpgSaveJson.Instance, savePath, "threejin-qa", new[] { "fireball" });
                Assert(store.TrySave(exported, out string saveErr), "保存含 pineInk 的 v2 存档失败：" + saveErr);
                Assert(store.TryLoad(out var loaded, out string loadErr), "读取含 pineInk 的 v2 存档失败：" + loadErr);
                Assert(loaded.checkpoint.pineInk != null && loaded.checkpoint.pineInk.owned && loaded.checkpoint.pineInk.remainingSegments == 1,
                    "v2 往返应完整保留 RpgPineInkCheckpoint");
                Assert(loaded.completedFlowIds.Contains("flow.scale.calibrated"),
                    "v2 往返应保留 completedFlowIds");

                // 缺失 pineInk 与 completedFlowIds 的旧版 v2 JSON
                string legacyJson =
                    "{\"version\":2,\"profileId\":\"threejin-qa\",\"progress\":{" +
                    "\"discoveredSkillIds\":[],\"unlockedSkillIds\":[],\"items\":[]," +
                    "\"skillLevels\":[],\"currency\":3,\"completedStageIds\":[]," +
                    "\"claimedRewardIds\":[],\"checkpointId\":\"cp.old\"," +
                    "\"checkpoint\":{\"health\":100,\"mana\":80,\"manaRegenDelayRemaining\":0,\"cooldowns\":[]}}}";
                File.WriteAllText(savePath, legacyJson);
                Assert(store.TryLoad(out var legacyLoaded, out string legacyErr), "缺失 pineInk 的旧版 v2 应向后兼容：" + legacyErr);
                Assert(legacyLoaded.checkpoint.pineInk == null || !legacyLoaded.checkpoint.pineInk.owned,
                    "缺失 pineInk 的旧版 v2 恢复后不应误发松墨");
                supply.RestoreEquipment(legacyLoaded.checkpoint);
                Assert(!supply.HasItem, "使用旧版 v2 检查点恢复后不应持有松墨");
            }
            finally
            {
                Obj.DestroyImmediate(supplyGo);
                Obj.DestroyImmediate(containerGo);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(recovery);
                Obj.DestroyImmediate(config);
                Obj.DestroyImmediate(flowNode);
                foreach (string suffix in new[] { "", ".tmp", ".bak" })
                {
                    if (File.Exists(savePath + suffix))
                        File.Delete(savePath + suffix);
                }
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }

        static void VerifyPlumbGrabPullRelease()
        {
            var go = new GameObject("PlumbPendulumGrab");
            var pivot = new GameObject("Plumb_Cord_And_Bob");
            var bob = new GameObject("BobPoint");
            var received = new List<WorldTriggerNotice>();
            IDisposable sub = null;

            try
            {
                pivot.transform.SetParent(go.transform, false);
                pivot.transform.position = new Vector3(0f, 1.50f, 0f);
                bob.transform.SetParent(pivot.transform, false);
                bob.transform.localPosition = new Vector3(0f, -0.75f, 0f);

                var pendulum = go.AddComponent<PlumbPendulumInteractable>();
                pendulum.pendulumPivot = pivot.transform;
                pendulum.bobPoint = bob.transform;
                pendulum.interactionAnchor = bob.transform;
                pendulum.cordLength = 0.75f;
                pendulum.maxAngleDegrees = 35f;
                pendulum.angularDamping = 0.65f;
                pendulum.enableHandBrush = false;

                sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, n =>
                {
                    if (n.Source == pendulum)
                        received.Add(n);
                }, pendulum);

                double t = 10.0;
                PlayerHandObservation PinchAt(Vector3 pos, bool closed, double ts) => new PlayerHandObservation
                {
                    rightValid = true,
                    rightObserved = ts,
                    rightTip = pos,
                    gripPoseValid = true,
                    gripPosition = pos,
                    gripRotation = Quaternion.identity,
                    pinchValid = true,
                    pinchDistance = closed ? 0.015f : 0.075f,
                    pinchSource = "test"
                };

                // 1) Pinch near bob -> begins grab
                pendulum.StepHand(left: false, PinchAt(bob.transform.position, true, t), 0.02f, t);
                Assert(pendulum.IsGrabbed, "手部近距捏合应进入悬锤抓拉状态");

                // 2) Pull out sideways & forward over several steps to inject tangential velocity + large angle
                for (int i = 1; i <= 10; i++)
                {
                    t += 0.02;
                    float frac = i / 10f;
                    Vector3 handPos = pivot.transform.position + new Vector3(0.45f * frac, -0.62f, 0.25f * frac);
                    pendulum.StepHand(false, PinchAt(handPos, true, t), 0.02f, t);
                }
                float heldAngle = pendulum.CurrentAnglesDeg.magnitude;
                Assert(heldAngle > 15f && heldAngle <= pendulum.maxAngleDegrees + 0.05f,
                    $"抓拉后摆角应在 (15°, {pendulum.maxAngleDegrees}°] 内（当前={heldAngle:F2}°）");
                Assert(pendulum.AngularVelocityDeg.magnitude > 5f, "平滑移动手部抓拉应累积有效切向角速度");

                // 3) Release pinch -> transitions to free swinging + publishes Swung
                t += 0.02;
                Vector3 releasePos = pivot.transform.position + new Vector3(0.55f, -0.60f, 0.30f);
                pendulum.StepHand(false, PinchAt(releasePos, false, t), 0.02f, t);
                Assert(!pendulum.IsGrabbed, "松开捏合后必须退出抓持状态");
                Assert(received.Count == 1 && received[0].Verb == "Swung", "松手放摆应发布 Swung 事件");

                // 4) Free swing should oscillate and damp
                float peakEnergy = pendulum.CurrentAnglesDeg.sqrMagnitude + pendulum.AngularVelocityDeg.sqrMagnitude * 0.05f;
                float minAngle = pendulum.CurrentAnglesDeg.magnitude;
                for (int i = 0; i < 40; i++)
                {
                    pendulum.TickPendulum(0.02f);
                    minAngle = Mathf.Min(minAngle, pendulum.CurrentAnglesDeg.magnitude);
                }
                Assert(minAngle < heldAngle * 0.85f, "撒手后悬锤应在重力驱动下向竖直平衡位摆回");

                for (int i = 0; i < 160; i++)
                    pendulum.TickPendulum(0.02f);
                float dampedEnergy = pendulum.CurrentAnglesDeg.sqrMagnitude + pendulum.AngularVelocityDeg.sqrMagnitude * 0.05f;
                Assert(dampedEnergy < peakEnergy * 0.5f, "撒手自由摆动 4 秒后阻尼机械能应显著衰减");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(go);
            }
        }

        static void VerifyWeightGrabDragDrop()
        {
            var scaleRoot = new GameObject("PlumbScaleGrabTest");
            var beamGo = new GameObject("Scale_Beam");
            var leftPanGo = new GameObject("Scale_Pan");
            var rightHangerGo = new GameObject("Scale_RightHanger");
            var tableGo = new GameObject("TableRest");
            var weightGo = new GameObject("Weight_Medium");
            var anchorGo = new GameObject("PickupHandleAnchor");
            var received = new List<WorldTriggerNotice>();
            IDisposable sub = null;

            try
            {
                beamGo.transform.SetParent(scaleRoot.transform, false);
                leftPanGo.transform.SetParent(scaleRoot.transform, false);
                rightHangerGo.transform.SetParent(scaleRoot.transform, false);
                tableGo.transform.SetParent(scaleRoot.transform, false);
                weightGo.transform.SetParent(tableGo.transform, false);
                anchorGo.transform.SetParent(weightGo.transform, false);

                leftPanGo.transform.localPosition = new Vector3(-0.274f, 0.85f, 0f);
                rightHangerGo.transform.localPosition = new Vector3(0.274f, 0.85f, 0f);
                tableGo.transform.localPosition = new Vector3(0f, 0.85f, -0.35f);

                var scale = scaleRoot.AddComponent<LeverScaleBalanceController>();
                scale.scaleBeam = beamGo.transform;
                scale.leftPan = leftPanGo.transform;
                scale.rightHanger = rightHangerGo.transform;
                scale.leftArmLength = 0.274f;
                scale.rightNotchDistances = new[] { 0.14f, 0.274f, 0.36f, 0.44f };
                scale.activeNotchIndex = 1; // 0.274m
                scale.leftPanTareMass = 0.25f;

                var weight = weightGo.AddComponent<LeverScaleWeightInteractable>();
                weight.scale = scale;
                weight.massKg = 0.25f;
                weight.weightLabel = "中砝码";
                weight.interactionAnchor = anchorGo.transform;
                weight.panSnapRadius = 0.22f;
                weight.hangerSnapRadius = 0.22f;
                scale.RegisterWeight(weight);

                sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, n =>
                {
                    if (n.Source == weight)
                        received.Add(n);
                }, weight);

                PlayerHandObservation PinchAt(Vector3 pos, bool closed, double ts) => new PlayerHandObservation
                {
                    rightValid = true,
                    rightObserved = ts,
                    rightTip = pos,
                    gripPoseValid = true,
                    gripPosition = pos,
                    gripRotation = Quaternion.identity,
                    pinchValid = true,
                    pinchDistance = closed ? 0.015f : 0.075f,
                    pinchSource = "test"
                };

                // 1) Grab from table, carry to RightHanger, confirm torque is 0 while midair, release onto RightHanger
                double t = 20.0;
                weight.StepHand(true, PinchAt(weightGo.transform.position, true, t), 0.02f, t);
                Assert(weight.IsGrabbed && weight.AttachedCarrier == null, "抓起砝码时应脱离承载并进入手持状态");
                Assert(Mathf.Approximately(scale.RightTorque, 0f), "悬空拿持期间右力矩必须保持为 0");

                t += 0.30;
                Vector3 hangerDrop = scale.GetRightHangerTargetWorldPosition() + new Vector3(0.03f, 0.02f, 0f);
                weight.StepHand(true, PinchAt(hangerDrop, true, t), 0.30f, t);
                Assert(weight.HoveredCarrier == rightHangerGo.transform,
                    $"拖近右秤钩时应预览承重区为 rightHanger（当前={weight.HoveredCarrier}）");

                t += 0.02;
                weight.StepHand(true, PinchAt(hangerDrop, false, t), 0.02f, t);
                Assert(!weight.IsGrabbed && weight.IsOnRightHanger && Mathf.Approximately(scale.RightTotalMass, 0.25f),
                    "在右秤钩松手后砝码应挂接至右秤钩并计入右总质量");
                Assert(Mathf.Abs(scale.NetTorque) < 0.0001f, "挂上右钩后净力矩应实时变为 0");
                for (int i = 0; i < 90; i++)
                    scale.TickBalance(0.02f);
                Assert(scale.IsBalanced, "自由拖放挂上右秤钩后秤杆应平滑回中并定衡");

                // 2) Lift off RightHanger -> torque must detach immediately in midair -> drop onto LeftPan
                t += 0.10;
                weight.StepHand(false, PinchAt(weightGo.transform.position, true, t), 0.02f, t);
                Assert(weight.IsGrabbed && weight.AttachedCarrier == null, "从右钩抓起时应立即脱离右钩");
                Assert(Mathf.Approximately(scale.RightTorque, 0f), "从右钩抬起悬空后右力矩必须立即卸除");
                for (int i = 0; i < 40; i++)
                    scale.TickBalance(0.02f);
                Assert(scale.BeamAngleDegrees > 5f, "悬空卸力后秤杆应实时左倾回摆");

                t += 0.30;
                Vector3 panDrop = scale.GetLeftPanTargetWorldPosition() + new Vector3(-0.02f, 0.03f, 0f);
                weight.StepHand(false, PinchAt(panDrop, true, t), 0.30f, t);
                Assert(weight.HoveredCarrier == leftPanGo.transform, "拖近左秤盘时应预览承重区为 leftPan");

                t += 0.02;
                weight.StepHand(false, PinchAt(panDrop, false, t), 0.02f, t);
                Assert(!weight.IsGrabbed && weight.IsOnLeftPan && Mathf.Approximately(scale.LeftTotalMass, 0.50f),
                    "在左秤盘松手后砝码应落在左秤盘并实时累加左总质量");
                Assert(scale.LeftTorque > 0.13f, "放入左秤盘后 LeftTorque 应立即叠加该砝码质量");

                // 3) Lift and release over table -> stays freely at dropped XZ on table surface (no discrete snap-back)
                t += 0.10;
                weight.StepHand(false, PinchAt(weightGo.transform.position, true, t), 0.02f, t);
                t += 0.30;
                Vector3 farTablePos = tableGo.transform.position + new Vector3(0.08f, 0.12f, -0.20f);
                weight.StepHand(false, PinchAt(farTablePos, true, t), 0.30f, t);
                Assert(weight.HoveredCarrier == null, "拖离两秤盘时不应预览任意秤盘承重区");
                t += 0.02;
                weight.StepHand(false, PinchAt(farTablePos, false, t), 0.02f, t);
                Assert(weight.AttachedCarrier == null &&
                       Mathf.Approximately(scale.LeftLoadedMass, 0f) &&
                       Mathf.Approximately(scale.RightLoadedMass, 0f) &&
                       Mathf.Abs(weightGo.transform.position.y - tableGo.transform.position.y) < 0.005f &&
                       Mathf.Abs(weightGo.transform.position.x - farTablePos.x) < 0.005f,
                    "在石案上方松手应停留在松手对应的桌面位置（不再离散瞬移回原点）且秤盘卸重");
                Assert(received.Count == 3, $"三次拖放均应发布 WeightMoved 事件（实际={received.Count}）");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(scaleRoot);
            }
        }

        static void VerifyThreeWeightEqualArmBalance()
        {
            var scaleRoot = new GameObject("PlumbScaleEqualArm");
            var beamGo = new GameObject("Scale_Beam");
            var leftPanGo = new GameObject("Scale_Pan");
            var rightHangerGo = new GameObject("Scale_RightHanger");
            var smallGo = new GameObject("Weight_Small");
            var mediumGo = new GameObject("Weight_Medium");
            var largeGo = new GameObject("Weight_Large");

            try
            {
                beamGo.transform.SetParent(scaleRoot.transform, false);
                leftPanGo.transform.SetParent(scaleRoot.transform, false);
                rightHangerGo.transform.SetParent(scaleRoot.transform, false);
                smallGo.transform.SetParent(scaleRoot.transform, false);
                mediumGo.transform.SetParent(scaleRoot.transform, false);
                largeGo.transform.SetParent(scaleRoot.transform, false);

                leftPanGo.transform.localPosition = new Vector3(-0.274f, 0.85f, 0f);
                rightHangerGo.transform.localPosition = new Vector3(0.274f, 0.85f, 0f);
                // 模拟实际场景中砝码初始停在石案上（紧邻右挂钩下方约 0.10m）
                smallGo.transform.localPosition = new Vector3(0.28f, 0.75f, 0f);
                mediumGo.transform.localPosition = new Vector3(0.36f, 0.75f, 0f);
                largeGo.transform.localPosition = new Vector3(0.44f, 0.75f, 0f);

                var scale = scaleRoot.AddComponent<LeverScaleBalanceController>();
                scale.scaleBeam = beamGo.transform;
                scale.leftPan = leftPanGo.transform;
                scale.rightHanger = rightHangerGo.transform;
                scale.leftArmLength = 0.274f;
                scale.rightNotchDistances = new[] { 0.137f, 0.1827f, 0.274f, 0.411f };
                scale.activeNotchIndex = 2;
                scale.leftPanTareMass = 0f;

                LeverScaleWeightInteractable AddW(GameObject go, float m, string lbl)
                {
                    var w = go.AddComponent<LeverScaleWeightInteractable>();
                    w.scale = scale;
                    w.massKg = m;
                    w.weightLabel = lbl;
                    scale.RegisterWeight(w);
                    return w;
                }

                var small = AddW(smallGo, 0.10f, "小砝码");
                var medium = AddW(mediumGo, 0.20f, "中砝码");
                var large = AddW(largeGo, 0.30f, "大砝码");

                // 1) 空盘静态停在桌面：不得误计重，秤杆稳居 0° 且未定衡
                for (int i = 0; i < 40; i++) scale.TickBalance(0.02f);
                Assert(Mathf.Approximately(scale.LeftLoadedMass, 0f) && Mathf.Approximately(scale.RightLoadedMass, 0f),
                    "桌面静置的砝码不得被误计入秤盘质量");
                Assert(Mathf.Abs(scale.BeamAngleDegrees) < 0.05f && !scale.IsBalanced,
                    $"空盘状态应水平归零且不触发定衡（当前={scale.BeamAngleDegrees:F2}°）");

                // 2) 不等重：左盘小砝码(0.10) vs 右钩大砝码(0.30) -> 右侧更重应右倾（负角）
                small.PlaceOnLeftPan();
                large.PlaceOnRightHanger();
                for (int i = 0; i < 60; i++) scale.TickBalance(0.02f);
                Assert(scale.BeamAngleDegrees < -10f && !scale.IsBalanced,
                    $"左轻(0.10)右重(0.30)应明显右倾（当前={scale.BeamAngleDegrees:F2}°）");

                // 3) 等臂等重：左盘补入中砝码(0.10+0.20=0.30) vs 右钩大砝码(0.30) -> 归平 0° 并定衡
                medium.PlaceOnLeftPan();
                Assert(Mathf.Abs(scale.NetTorque) < 0.0001f, "0.10+0.20 与 0.30 在等臂刻度下净力矩必须为 0");
                for (int i = 0; i < 100; i++) scale.TickBalance(0.02f);
                Assert(scale.IsBalanced && Mathf.Abs(scale.BeamAngleDegrees) < 0.2f,
                    $"左(0.10+0.20)右(0.30)等臂配平后应稳归 0° 并定衡（当前={scale.BeamAngleDegrees:F2}°）");
            }
            finally
            {
                Obj.DestroyImmediate(scaleRoot);
            }
        }

        static GameObject CreateMockPlayerController(out PlayerObj playerObj)
        {
            var root = new GameObject("MockThreeJinPlayer", typeof(LinearRpgController));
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
