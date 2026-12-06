#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEngine;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>墨经三镜折光台与高空观景系统（配置 SO、帘黑转场、光路与零侵入 PICO 手势）确定性校验。</summary>
    public static class OpticalVistaChecks
    {
        const string ReportPath = "Logs/optical-vista-checks.txt";

        [MenuItem("NarutoVR/检查/三镜折光观景校验")]
        public static void RunBatch()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("请退出播放模式后运行三镜折光观景校验。");

            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, DateTimeOffset.Now.ToString("o") + "\n");

            int passed = 0;
            Check("三进折光观景配置 SO 加载、3 个预设与帘黑/材质字段校验", VerifyVistaConfigAsset, ref passed);
            Check("进入观景获取 PassengerTransit、0.25s 满黑后重定位与铜鉴滤镜激活", VerifyEnterAndCurtainTiming, ref passed);
            Check("PinchDown 边沿循环切换机位（含冷却）、同步镜筒角度与 Z 形三段光路", VerifyPinchCycleAndOpticalRay, ref passed);
            Check("rightClosed 握拳拖动限位微调偏航/俯仰而不锁死头显视线", VerifyFistSteeringClamped, ref passed);
            Check("rightOpen 保持退出 0.25s 帘黑、复位地面坐标、释放过渡锁与事件发布", VerifyOpenPalmExitAndCleanup, ref passed);
            Check("旧版 ThreeJinInteractionsChecks.VerifySightingScope 保持兼容可执行", VerifyLegacyScopeCheckIntact, ref passed);

            File.AppendAllText(ReportPath, $"PASS TOTAL={passed}\nPASS END\n");
            Debug.Log($"三镜折光观景校验通过：{passed} 项。报告：{ReportPath}");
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

        static void VerifyVistaConfigAsset()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<OpticalVistaConfigSO>("Assets/ScriptableObjects/观景配置/三进折光观景配置.asset");
            Assert(cfg != null, "三进折光观景配置.asset 必须存在");
            Assert(cfg.presets != null && cfg.presets.Length == 3, "应包含 3 个观景预设机位");
            Assert(cfg.presets[0].label == "全院全景" && cfg.presets[1].label == "天仪高阁" && cfg.presets[2].label == "二章断衡",
                "3 个预设标签必须为 全院全景 / 天仪高阁 / 二章断衡");
            Assert(Mathf.Approximately(cfg.blackoutHalfSeconds, 0.25f), "blackoutHalfSeconds 应为 0.25f");
            Assert(cfg.overlayMaterial != null && cfg.overlayMaterial.shader != null &&
                   cfg.overlayMaterial.shader.name == "NarutoVR/OpticalVistaOverlay",
                "overlayMaterial 必须使用 NarutoVR/OpticalVistaOverlay 着色器");
            Assert(cfg.lightBeamMaterial != null, "lightBeamMaterial 必须有效配置");
        }

        static void VerifyEnterAndCurtainTiming()
        {
            using var rig = CreateVistaHarness(out var vista, out var rpg, out var loco, out var rigRoot, out _, out _, out _, out _);

            Vector3 groundPos = new Vector3(1.5f, 0.2f, -3.0f);
            Quaternion groundRot = Quaternion.Euler(0f, 35f, 0f);
            rigRoot.SetPositionAndRotation(groundPos, groundRot);

            Assert(!rpg.Input.PassengerTransitActive, "进入前 PassengerTransitActive 应为 false");
            string hoverPrompt = vista.GetHoverPrompt(InteractionContext.Scripted(rpg));
            Assert(!string.IsNullOrEmpty(hoverPrompt) && hoverPrompt.Contains("折光目镜"),
                $"目镜悬停提示必须明确包含「折光目镜」，实际={hoverPrompt}");
            Assert(!vista.IsVistaGuideVisible, "进入观景前不得显示观景操作指引 HUD");
            Assert(vista.OnInteract(InteractionContext.Scripted(rpg)), "进入折光观景 OnInteract 应成功");
            Assert(vista.IsInVista && vista.Phase == VistaPhase.EnteringFadeOut, "交互后应进入 EnteringFadeOut");
            Assert(rpg.Input.PassengerTransitActive, "进入观景必须占用 PlayerInputController.PassengerTransitActive");

            // 仅推进 0.125s（未达 0.25s 满黑）：帘黑升至 0.5，绝对不能提前瞬移玩家！
            vista.TickVista(default, 10.0, 0.125f);
            Assert(Mathf.Approximately(vista.CurtainAlpha, 0.5f), $"0.125s 后 CurtainAlpha 应为 0.5（当前={vista.CurtainAlpha}）");
            Assert(Vector3.Distance(rigRoot.position, groundPos) < 0.001f, "未达满黑前不得重定位 rigRoot");

            // 再推进 0.125s（达到 0.25s 满黑）：CurtainAlpha==1.0，重定位到预设 0！
            vista.TickVista(default, 10.125, 0.125f);
            Assert(Mathf.Approximately(vista.CurtainAlpha, 1.0f), $"0.25s 满黑峰值 CurtainAlpha 应为 1.0（当前={vista.CurtainAlpha}）");
            Assert(Vector3.Distance(rigRoot.position, vista.config.presets[0].rigWorldPosition) < 0.01f,
                "达到 0.25s 满黑后应将 rigRoot 重定位至预设 0 坐标");

            // 再推进 0.25s 淡入：回到 0 帘黑，进入 Active，同时保留铜鉴滤镜强度 > 0
            vista.TickVista(default, 10.25, 0.25f);
            Assert(vista.Phase == VistaPhase.Active, "完成淡入后应进入 VistaPhase.Active");
            Assert(Mathf.Approximately(vista.CurtainAlpha, 0f) && vista.FilterStrength > 0.5f,
                "进入 Active 后 CurtainAlpha 应归零且 FilterStrength > 0");
            Assert(vista.curtain != null && Mathf.Approximately(vista.curtain.FilterStrength, vista.FilterStrength),
                "OpticalVistaCurtain 权重必须与控制器同步");
            Assert(vista.IsVistaGuideVisible, "进入 VistaPhase.Active 后必须显示观景操作指引 HUD");
            string guideText = vista.CurrentVistaGuideText;
            Assert(guideText.Contains("全院全景") && guideText.Contains("捏合") && guideText.Contains("握拳") && guideText.Contains("退出"),
                $"观景操作指引 HUD 必须展示当前机位与捏合/握拳/退出操作说明，实际={guideText}");
        }

        static void VerifyPinchCycleAndOpticalRay()
        {
            using var rig = CreateVistaHarness(out var vista, out var rpg, out _, out var rigRoot, out var scope, out var cAnchor, out var rAnchor, out var eAnchor);

            Assert(vista.OnInteract(InteractionContext.Scripted(rpg)), "进入观景应成功");
            vista.InstantCompleteForTest();
            Assert(vista.Phase == VistaPhase.Active && vista.ActivePresetIndex == 0, "初始激活预设应为 0");

            var ray = vista.opticalRayLine;
            Assert(ray != null && ray.enabled && ray.positionCount == 3, "Z 形光路 LineRenderer 应启用且包含 3 个顶点");
            Assert(Vector3.Distance(ray.GetPosition(0), cAnchor.position) < 0.001f &&
                   Vector3.Distance(ray.GetPosition(1), rAnchor.position) < 0.001f &&
                   Vector3.Distance(ray.GetPosition(2), eAnchor.position) < 0.001f,
                "3 段 Z 形光路端点必须严格对齐 Collector -> Relay -> Eyepiece 锚点");

            var pinch = new PlayerHandObservation { pinchValid = true, pinchDistance = 0.01f };
            var openPinch = new PlayerHandObservation { pinchValid = true, pinchDistance = 0.08f };

            // 1) 干净捏合点击（按下 -> <=0.45s 内松开，且未握拳）才触发切换 0 -> 1
            vista.TickVista(pinch, 20.0, 0.02f);
            Assert(vista.Phase == VistaPhase.Active, "捏合按下瞬间尚未松指，不得提前切台");
            vista.TickVista(openPinch, 20.15, 0.02f);
            Assert(vista.Phase == VistaPhase.SwitchingFadeOut, "干净捏合松开后应触发 SwitchingFadeOut");
            vista.InstantCompleteForTest();
            Assert(vista.ActivePresetIndex == 1, "首次干净捏合点击后应切至预设 1");
            Assert(vista.IsVistaGuideVisible && vista.CurrentVistaGuideText.Contains("天仪高阁"),
                $"切换预设 1 后操作指引 HUD 应同步显示「天仪高阁」，实际={vista.CurrentVistaGuideText}");
            Assert(Mathf.Approximately(scope.TargetYawDegrees, vista.config.presets[1].scopeYawDegrees),
                "SightingScopeInteractable 目标偏航角应同步为预设 1");
            Assert(Vector3.Distance(rigRoot.position, vista.config.presets[1].rigWorldPosition) < 0.01f,
                "rigRoot 应移动至预设 1 机位");

            // 冷却期内即使松开再捏合点击也不得连续跳台（nextPinchAllowedAt = 20.15 + 0.45 = 20.60）
            vista.TickVista(pinch, 20.25, 0.02f);
            vista.TickVista(openPinch, 20.35, 0.02f);
            Assert(vista.Phase == VistaPhase.Active && vista.ActivePresetIndex == 1, "冷却期内重复捏合点击不得切台");

            // 冷却期过后切 1 -> 2 -> 0
            vista.TickVista(pinch, 21.0, 0.02f);
            vista.TickVista(openPinch, 21.15, 0.02f);
            Assert(vista.Phase == VistaPhase.SwitchingFadeOut, "冷却期后捏合松指应切至预设 2");
            vista.InstantCompleteForTest();
            Assert(vista.ActivePresetIndex == 2, "冷却后 Pinch 点击应切至预设 2");

            vista.TickVista(pinch, 22.0, 0.02f);
            vista.TickVista(openPinch, 22.15, 0.02f);
            vista.InstantCompleteForTest();
            Assert(vista.ActivePresetIndex == 0, "预设 2 再 Pinch 点击应回环切回预设 0");

            // 握拳与捏合严格互斥：rightClosed == true 时即使 pinchDistance == 0.01f 也不得触发切台，且触发 0.35s 握拳后锁定
            var fistWithPinch = new PlayerHandObservation { rightClosed = true, pinchValid = true, pinchDistance = 0.01f };
            vista.TickVista(fistWithPinch, 23.0, 0.02f);
            vista.TickVista(openPinch, 23.10, 0.02f);
            Assert(vista.Phase == VistaPhase.Active && vista.ActivePresetIndex == 0,
                "握拳伴随近距捏合（rightClosed=true, pinchDistance=0.01f）绝不得触发 SwitchingFadeOut");
            vista.TickVista(pinch, 23.20, 0.02f);
            vista.TickVista(openPinch, 23.30, 0.02f);
            Assert(vista.Phase == VistaPhase.Active && vista.ActivePresetIndex == 0,
                "握拳锁定窗口（0.35s）内捏合点击不得切台");
        }

        static void VerifyFistSteeringClamped()
        {
            using var rig = CreateVistaHarness(out var vista, out var rpg, out var loco, out var rigRoot, out _, out _, out _, out _);

            Assert(vista.OnInteract(InteractionContext.Scripted(rpg)), "进入观景应成功");
            vista.InstantCompleteForTest();
            Quaternion initialHeadLocalRot = loco.head.localRotation;

            // 握拳起点 + 超大幅度向右上方拖动（10 米），验证限位在 ±manualYawLimit / ±manualPitchLimit
            var fistStart = new PlayerHandObservation { rightClosed = true, rightWrist = new Vector3(0f, 1.2f, 0.4f) };
            var fistDrag = new PlayerHandObservation { rightClosed = true, rightWrist = new Vector3(10f, 11.2f, 0.4f) };
            vista.TickVista(fistStart, 30.0, 0.02f);
            vista.TickVista(fistDrag, 30.05, 0.05f);

            Assert(Mathf.Approximately(vista.ManualYawOffset, vista.config.manualYawLimit),
                $"ManualYawOffset 应限位至 +{vista.config.manualYawLimit}°（当前={vista.ManualYawOffset}）");
            Assert(Mathf.Approximately(vista.ManualPitchOffset, vista.config.manualPitchLimit),
                $"ManualPitchOffset 应限位至 +{vista.config.manualPitchLimit}°（当前={vista.ManualPitchOffset}）");
            Assert(Quaternion.Angle(loco.head.localRotation, initialHeadLocalRot) < 0.01f,
                "手动转向仅旋转 rigRoot，不得覆盖或锁死 HMD 头显局部朝向");

            // 反向大幅拖动（-20 米）至负限位
            var fistBack = new PlayerHandObservation { rightClosed = true, rightWrist = new Vector3(-10f, -8.8f, 0.4f) };
            vista.TickVista(fistBack, 30.10, 0.05f);
            Assert(Mathf.Approximately(vista.ManualYawOffset, -vista.config.manualYawLimit) &&
                   Mathf.Approximately(vista.ManualPitchOffset, -vista.config.manualPitchLimit),
                "反向拖动应精确限位至负极限");
        }

        static void VerifyOpenPalmExitAndCleanup()
        {
            using var rig = CreateVistaHarness(out var vista, out var rpg, out _, out var rigRoot, out _, out _, out _, out _);

            Vector3 groundPos = new Vector3(-4.2f, 0.5f, 12.8f);
            Quaternion groundRot = Quaternion.Euler(0f, 112f, 0f);
            rigRoot.SetPositionAndRotation(groundPos, groundRot);

            var flowNode = ScriptableObject.CreateInstance<FlowNodeSO>();
            flowNode.flowId = "flow.vista.completed";
            var tempConfig = Obj.Instantiate(vista.config);
            tempConfig.completionFlowNode = flowNode;
            vista.config = tempConfig;

            var received = new List<WorldTriggerNotice>();
            IDisposable sub = EventCenter.Subscribe(WorldTriggerEvents.Triggered, n =>
            {
                if (n.Source == vista)
                    received.Add(n);
            }, vista);

            try
            {
                Assert(vista.OnInteract(InteractionContext.Scripted(rpg)), "进入观景应成功");
                vista.InstantCompleteForTest();
                Assert(vista.Phase == VistaPhase.Active && rpg.Input.PassengerTransitActive, "观景激活中");

                var openPalm = new PlayerHandObservation { rightOpen = true, rightClosed = false };
                vista.TickVista(openPalm, 40.0, 0.30f);
                Assert(vista.Phase == VistaPhase.Active && vista.ExitHoldProgress > 0.4f && vista.ExitHoldProgress < 1f,
                    "保持松掌未满时长不应提前退出");

                vista.TickVista(openPalm, 40.3, 0.30f); // 总计 0.60s >= 0.55s
                Assert(vista.Phase == VistaPhase.ExitingFadeOut, "松掌保持达标后应进入 ExitingFadeOut");

                vista.InstantCompleteForTest();
                Assert(vista.Phase == VistaPhase.Ground && !vista.IsInVista, "退出帘黑完毕后应回到 Ground");
                Assert(!rpg.Input.PassengerTransitActive, "退出观景必须释放 PassengerTransitActive");
                Assert(Vector3.Distance(rigRoot.position, groundPos) < 0.001f &&
                       Quaternion.Angle(rigRoot.rotation, groundRot) < 0.05f,
                    "退出观景必须精确恢复进入前的地面 rigRoot 位姿");
                Assert(Mathf.Approximately(vista.CurtainAlpha, 0f) && Mathf.Approximately(vista.FilterStrength, 0f),
                    "退出后帘黑与铜鉴滤镜均应归零");
                Assert(!vista.IsVistaGuideVisible, "退出观景回到地面后必须隐藏观景操作指引 HUD");
                Assert(received.Exists(n => n.Verb == "VistaCompleted" && n.FlowId == "flow.vista.completed"),
                    "退出观景应发布带 completionFlowNode ID 的 VistaCompleted 通用事件");
            }
            finally
            {
                sub?.Dispose();
                Obj.DestroyImmediate(tempConfig);
                Obj.DestroyImmediate(flowNode);
            }
        }

        static void VerifyLegacyScopeCheckIntact()
        {
            MethodInfo legacyMethod = typeof(ThreeJinInteractionsChecks).GetMethod(
                "VerifySightingScope",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert(legacyMethod != null, "ThreeJinInteractionsChecks.VerifySightingScope 方法必须保持存在");
            legacyMethod.Invoke(null, null);
        }

        sealed class VistaHarnessScope : IDisposable
        {
            public readonly List<GameObject> Objects = new();
            public void Dispose()
            {
                for (int i = Objects.Count - 1; i >= 0; i--)
                {
                    if (Objects[i])
                        Obj.DestroyImmediate(Objects[i]);
                }
            }
        }

        static VistaHarnessScope CreateVistaHarness(
            out OpticalVistaController vista,
            out LinearRpgController rpg,
            out RpgLocomotionController loco,
            out Transform rigRoot,
            out SightingScopeInteractable scope,
            out Transform collectorAnchor,
            out Transform relayAnchor,
            out Transform eyepieceAnchor)
        {
            var harness = new VistaHarnessScope();

            var playerRoot = new GameObject("MockVistaPlayer", typeof(LinearRpgController));
            harness.Objects.Add(playerRoot);
            var playerObj = playerRoot.GetComponent<PlayerObj>();
            playerObj.Initialize(null);
            rpg = playerRoot.GetComponent<LinearRpgController>();
            FieldInfo playerObjField = typeof(LinearRpgController).GetField("playerObject", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(playerObjField != null, "LinearRpgController.playerObject 字段缺失");
            playerObjField.SetValue(rpg, playerObj);

            var rigGo = new GameObject("PlayerRigRoot");
            var headGo = new GameObject("PlayerHeadCamera", typeof(Camera));
            var locoGo = new GameObject("PlayerLocomotion");
            harness.Objects.Add(rigGo);
            harness.Objects.Add(headGo);
            harness.Objects.Add(locoGo);
            headGo.transform.SetParent(rigGo.transform, false);
            loco = locoGo.AddComponent<RpgLocomotionController>();
            loco.rigRoot = rigGo.transform;
            loco.head = headGo.transform;
            rpg.locomotion = loco;
            rigRoot = rigGo.transform;

            var scopeGo = new GameObject("Hero_BronzeSightingScope");
            var yokeGo = new GameObject("Scope_AzimuthYoke");
            var collectorGo = new GameObject("Scope_CollectorMirror");
            var barrelGo = new GameObject("Scope_Barrel");
            harness.Objects.Add(scopeGo);
            yokeGo.transform.SetParent(scopeGo.transform, false);
            collectorGo.transform.SetParent(yokeGo.transform, false);
            barrelGo.transform.SetParent(yokeGo.transform, false);
            yokeGo.transform.localPosition = new Vector3(0f, 1.82f, 0f);
            collectorGo.transform.localPosition = new Vector3(0f, 0.52f, 0f);
            barrelGo.transform.localPosition = new Vector3(0f, -0.36f, -0.1f);

            scope = scopeGo.AddComponent<SightingScopeInteractable>();
            scope.azimuthYoke = yokeGo.transform;
            scope.collectorMirror = collectorGo.transform;
            scope.barrel = barrelGo.transform;

            collectorAnchor = collectorGo.transform;
            relayAnchor = yokeGo.transform;
            eyepieceAnchor = barrelGo.transform;

            vista = scopeGo.AddComponent<OpticalVistaController>();
            vista.defaultPlayer = rpg;
            vista.scope = scope;
            vista.collectorLightAnchor = collectorAnchor;
            vista.relayLightAnchor = relayAnchor;
            vista.eyepieceLightAnchor = eyepieceAnchor;
            vista.opticalRayLine = scopeGo.AddComponent<LineRenderer>();
            vista.config = AssetDatabase.LoadAssetAtPath<OpticalVistaConfigSO>("Assets/ScriptableObjects/观景配置/三进折光观景配置.asset");
            Assert(vista.config != null, "缺少三进折光观景配置.asset");

            return harness;
        }
    }
}
#endif
