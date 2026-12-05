#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.Editor;
using NarutoVR.SealCombat.Diagnostics;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealLab;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Editor
{
    public static class LocomotionCaptureChecks
    {
        [MenuItem("Tools/NarutoVR/运行移动采集检查")]
        public static void Menu() => Debug.Log("[移动采集检查] 全部通过：" + Run() + " 项。");

        public static void RunBatch()
        {
            int count = Run();
            Debug.Log("[移动采集检查] Batch PASS: " + count + " 项。");
        }

        public static int Run()
        {
            if (Application.isPlaying) throw new InvalidOperationException("请在编辑模式运行移动采集检查。");
            int passed = 0;
            CheckDefaultTrials(); passed++;
            CheckEvaluatorAndPoses(); passed++;
            CheckLoggerFlushAndSchema(); passed++;
            CheckSessionStateMachine(); passed++;
            CheckSceneCreationAndWiring(); passed++;
            return passed;
        }

        static void CheckDefaultTrials()
        {
            var trials = LocomotionCaptureTrials.CreateDefault();
            string[] expectedLabels =
            {
                "idle_chest",
                "idle_waist",
                "idle_semi_curled",
                "walk_palm_up",
                "walk_palm_down",
                "sprint_point_to_fist_up",
                "sprint_point_to_fist_down",
                "stop_open_hand"
            };
            Require(trials.Length == expectedLabels.Length, $"试次总数应为 8，实际为 {trials.Length}");
            for (int i = 0; i < expectedLabels.Length; i++)
            {
                Require(trials[i].index == i + 1, $"试次序号错误：{trials[i].index}");
                Require(trials[i].label == expectedLabels[i], $"试次 {i + 1} 标签错误：{trials[i].label}");
                Require(!string.IsNullOrWhiteSpace(trials[i].title), $"试次 {i + 1} 标题为空");
                Require(!string.IsNullOrWhiteSpace(trials[i].instruction), $"试次 {i + 1} 指导语为空");
                Require(trials[i].prepSeconds > 0f && trials[i].recordSeconds > 0f, $"试次 {i + 1} 时长无效");
            }
        }

        static void CheckEvaluatorAndPoses()
        {
            var settings = OfficialHandPoseSetup.EnsureProfile();
            var eval = new LocomotionCaptureEvaluator(settings);
            Vector3 headPos = new(0f, 1.65f, 0f);
            Vector3 headFwd = Vector3.forward;

            double t = 10.0;
            LocomotionCaptureRecord rec = null;

            // 1) walk_palm_up: straight index, curled others, palm up (+Y)
            for (int i = 0; i < 4; i++, t += 0.025)
            {
                var (frame, feats) = BuildFrame(t, palmUp: true, dropBelowHead: 0.30f, straightIndex: true,
                    new[] { 178f, 236f, 244f, 248f }, new[] { 184f, 238f, 242f, 245f }, thumbPinchDist: 0.08f);
                rec = eval.Evaluate(frame, feats, null, headPos, headFwd, 0f, 0f, picoMode: true, now: t);
            }
            Require(rec.left.tracked && rec.left.aimValid && rec.left.palmValid, "walk_palm_up 应追踪有效且 aimValid/palmValid 为真");
            Require(rec.left.palmDotUp > 0.9f, $"掌心朝上 palmDotUp 应 > 0.9，实际 {rec.left.palmDotUp:F2}");
            Require(rec.navigationReady && rec.navigationActive && rec.locomotionState == "walk",
                $"walk_palm_up 应进入 walk，实际 state={rec.locomotionState}, ready={rec.navigationReady}, active={rec.navigationActive}");

            // 2) walk_palm_down: palm down (-Y), occluded Curl=204 but straight Flexion=188
            for (int i = 0; i < 3; i++, t += 0.025)
            {
                var (frame, feats) = BuildFrame(t, palmUp: false, dropBelowHead: 0.35f, straightIndex: true,
                    new[] { 204f, 224f, 226f, 228f }, new[] { 188f, 236f, 240f, 240f }, thumbPinchDist: 0.08f);
                rec = eval.Evaluate(frame, feats, null, headPos, headFwd, 0f, 0f, picoMode: true, now: t);
            }
            Require(rec.left.palmDotUp < -0.9f, $"掌心朝下 palmDotUp 应 < -0.9，实际 {rec.left.palmDotUp:F2}");
            Require(rec.navigationActive && rec.locomotionState == "walk",
                $"walk_palm_down(PICO背侧Flexion伸直) 应维持 walk，实际 state={rec.locomotionState}");

            // 3) sprint_point_to_fist_down: dorsal flexion fist after walking
            for (int i = 0; i < 3; i++, t += 0.025)
            {
                var (frame, feats) = BuildFrame(t, palmUp: false, dropBelowHead: 0.35f, straightIndex: false,
                    new[] { 218f, 222f, 214f, float.NaN }, new[] { 239f, 250f, 260f, 248f }, thumbPinchDist: 0.05f);
                rec = eval.Evaluate(frame, feats, null, headPos, headFwd, 0f, 0f, picoMode: true, now: t);
            }
            Require(rec.fistPose && rec.navigationActive && rec.locomotionState == "sprint",
                $"sprint_point_to_fist_down 应进入 sprint，实际 state={rec.locomotionState}, fist={rec.fistPose}");
            Require(rec.left.flexionValid[3] && !rec.left.curlValid[3], "小指Curl缺失时应准确标记 curlValid[3]=false 且 flexionValid[3]=true");

            // 4) stop_open_hand: all open
            for (int i = 0; i < 4; i++, t += 0.025)
            {
                var (frame, feats) = BuildFrame(t, palmUp: false, dropBelowHead: 0.30f, straightIndex: true,
                    new[] { 179f, 180f, 181f, 182f }, new[] { 182f, 184f, 184f, 185f }, thumbPinchDist: 0.09f);
                rec = eval.Evaluate(frame, feats, null, headPos, headFwd, 0f, 0f, picoMode: true, now: t);
            }
            Require(rec.openStop && !rec.navigationActive && rec.locomotionState == "open_stop",
                $"stop_open_hand 应触发 open_stop，实际 state={rec.locomotionState}, openStop={rec.openStop}");

            // 5) idle_waist: wrist below head (> 0.90m)
            t += 0.025;
            var (lowFrame, lowFeats) = BuildFrame(t, palmUp: false, dropBelowHead: 1.05f, straightIndex: true,
                new[] { 178f, 236f, 244f, 248f }, new[] { 184f, 238f, 242f, 245f }, thumbPinchDist: 0.015f);
            rec = eval.Evaluate(lowFrame, lowFeats, null, headPos, headFwd, 0f, 0f, picoMode: true, now: t);
            Require(Mathf.Abs(rec.left.wristBelowHead - 1.05f) < 0.01f, "wristBelowHead 数值应准确记录");
            Require(!rec.navigationReady && !rec.navigationActive && rec.locomotionState == "low_wrist",
                $"idle_waist 应为 low_wrist，实际 state={rec.locomotionState}");
            Require(rec.left.pinchStrength > 0.9f, $"拇食指距 1.5cm 时 pinchStrength 应 > 0.9，实际 {rec.left.pinchStrength:F2}");
        }

        static void CheckLoggerFlushAndSchema()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "NarutoVR_CaptureCheck_" + Guid.NewGuid().ToString("N"));
            try
            {
                string filePath;
                using (var logger = new LocomotionCaptureLogger(30))
                {
                    Require(logger.Start(tempRoot, new DateTime(2026, 12, 1, 19, 45, 0)), "日志打开失败：" + logger.LastError);
                    filePath = logger.FilePath;
                    Require(logger.RelativePath.StartsWith("locomotion-capture/session_20261201_194500", StringComparison.Ordinal),
                        "保存路径格式不正确：" + logger.RelativePath);

                    for (int i = 0; i < 35; i++)
                    {
                        var rec = new LocomotionCaptureRecord
                        {
                            timestamp = 100.0 + i * 0.011,
                            utc = "2026-12-01T11:45:00Z",
                            trialIndex = 4,
                            attempt = 1,
                            label = "walk_palm_up",
                            trialPhase = "record",
                            phaseRemainingSeconds = 5.0 - i * 0.011,
                            navigationReady = true,
                            navigationActive = true,
                            locomotionState = "walk"
                        };
                        rec.left.tracked = true;
                        rec.left.aimValid = true;
                        rec.left.wristPos = new[] { -0.2f, 1.3f, 0.3f };
                        rec.left.wristBelowHead = 0.35f;
                        rec.left.palmNormalWorld = new[] { 0f, 1f, 0f };
                        rec.left.palmValid = true;
                        rec.left.palmDotUp = 1f;
                        rec.left.curl = new[] { 180f, 240f, 245f, 248f };
                        rec.left.curlValid = new[] { true, true, true, true };
                        rec.left.flexion = new[] { 185f, 238f, 242f, 244f };
                        rec.left.flexionValid = new[] { true, true, true, true };
                        rec.left.pinchStrength = 0.1f;
                        Require(logger.Write(rec), "写入记录失败");
                    }
                    Require(logger.WrittenCount == 35, "已写入计数应为 35");
                }

                string[] lines = File.ReadAllLines(filePath);
                Require(lines.Length == 35, $"JSONL 应有 35 行，实际 {lines.Length}");
                var parsed = JsonUtility.FromJson<LocomotionCaptureRecord>(lines[34]);
                Require(parsed.trialIndex == 4 && parsed.label == "walk_palm_up" && parsed.trialPhase == "record", "JSONL 反序列化试次字段异常");
                Require(parsed.left.tracked && parsed.left.aimValid && Mathf.Approximately(parsed.left.palmDotUp, 1f), "JSONL 反序列化左手字段异常");
                Require(parsed.left.curl.Length == 4 && parsed.left.flexion.Length == 4 && parsed.navigationActive && parsed.locomotionState == "walk",
                    "JSONL 反序列化数组/检测器字段异常");
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        static void CheckSessionStateMachine()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "NarutoVR_SessionCheck_" + Guid.NewGuid().ToString("N"));
            var go = new GameObject("TempCaptureSessionCheck");
            LocomotionCaptureSession session = null;
            try
            {
                double clock = 100.0;
                session = go.AddComponent<LocomotionCaptureSession>();
                session.autoStartOnBegin = false;
                session.handPoseSettings = OfficialHandPoseSetup.EnsureProfile();
                session.ClockOverride = () => clock;
                Require(session.BeginSession(tempRoot), "BeginSession 失败");
                Require(session.Phase == LocomotionCapturePhase.Prep && session.CurrentTrialNumber == 1, "起始应为试次 1 Prep");

                clock += 4.1;
                session.AdvanceStateMachine(clock);
                Require(session.Phase == LocomotionCapturePhase.Record && session.CurrentTrialNumber == 1, "倒计时结束后应进入试次 1 Record");

                session.TogglePause();
                Require(session.IsPaused, "TogglePause 应暂停");
                double rem = session.RemainingSeconds;
                clock += 5.0;
                session.AdvanceStateMachine(clock);
                Require(session.Phase == LocomotionCapturePhase.Record && Math.Abs(session.RemainingSeconds - rem) < 0.01, "暂停期间计时不应流逝");
                session.TogglePause();

                session.RetryCurrentTrial();
                Require(session.Phase == LocomotionCapturePhase.Prep && session.CurrentAttempt == 2 && session.CurrentTrialNumber == 1,
                    "RetryCurrentTrial 应回到当前试次 Prep 并递增 attempt");

                for (int i = 0; i < 8; i++)
                    session.SkipCurrentTrial();
                Require(session.Phase == LocomotionCapturePhase.Completed, "跳过全部 8 个试次后应进入 Completed");
            }
            finally
            {
                if (session) session.EndSession();
                UnityEngine.Object.DestroyImmediate(go);
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        static void CheckSceneCreationAndWiring()
        {
            string appIdBefore = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            string productBefore = PlayerSettings.productName;

            PicoLocomotionCaptureBuild.CreateOrRefreshScene(restorePreviousScenes: true);
            Require(File.Exists(PicoLocomotionCaptureBuild.ScenePath), "采集场景文件未生成：" + PicoLocomotionCaptureBuild.ScenePath);

            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene(PicoLocomotionCaptureBuild.ScenePath, OpenSceneMode.Single);
            try
            {
                var roots = scene.GetRootGameObjects();
                var origins = roots.SelectMany(g => g.GetComponentsInChildren<XROrigin>(true)).ToArray();
                Require(origins.Length == 1 && origins[0].Camera, "采集场景必须包含唯一 XROrigin 与主相机");

                var sources = roots.SelectMany(g => g.GetComponentsInChildren<SealXRHandsSource>(true)).ToArray();
                Require(sources.Length == 1 && sources[0].IsConfigured, "采集场景必须包含已配置好的 SealXRHandsSource");

                var visuals = roots.SelectMany(g => g.GetComponentsInChildren<HandVisual>(true)).ToArray();
                Require(visuals.Length == 2, $"采集场景应包含左右手 2 个 HandVisual，实际 {visuals.Length}");

                var sessions = roots.SelectMany(g => g.GetComponentsInChildren<LocomotionCaptureSession>(true)).ToArray();
                Require(sessions.Length == 1, "采集场景必须包含唯一 LocomotionCaptureSession");
                var s = sessions[0];
                Require(s.xrHandsSource == sources[0] && s.recordingOrigin && s.headTransform && s.handPoseSettings && s.handPoseSettings.Validate() == null,
                    "LocomotionCaptureSession 引用或配置无效");
                Require(s.trials != null && s.trials.Length == 8, "场景中的默认试次应为 8 个");

                var huds = roots.SelectMany(g => g.GetComponentsInChildren<LocomotionCaptureHud>(true)).ToArray();
                Require(huds.Length == 1 && huds[0].session == s && huds[0].headTransform, "LocomotionCaptureHud 接线无效");

                var rpgControllers = roots.SelectMany(g => g.GetComponentsInChildren<LinearRpgController>(true)).ToArray();
                Require(rpgControllers.Length == 0, "轻量采集场景不得包含 LinearRpgController 等主游戏逻辑");
            }
            finally
            {
                if (setup.Length > 0 && setup.All(item => !string.IsNullOrEmpty(item.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }

            Require(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) == appIdBefore &&
                    PlayerSettings.productName == productBefore,
                "创建场景不得修改 ProjectSettings 包名或产品名");
        }

        static (SealFrame frame, List<SealFeature> features) BuildFrame(
            double t, bool palmUp, float dropBelowHead, bool straightIndex,
            float[] curls, float[] flexions, float thumbPinchDist)
        {
            var frame = new SealFrame { time = t, source = "OpenXR / XR Hands / PICO" };
            Vector3 headPos = new(0f, 1.65f, 0f);
            Vector3 lw = new(-0.22f, headPos.y - dropBelowHead, 0.30f);
            Vector3 rw = new(0.22f, headPos.y - 0.35f, 0.30f);

            void FillHand(HandSnapshot h, Vector3 wrist, bool isLeft)
            {
                h.connected = h.tracked = h.fresh = h.highConfidence = h.wristPosesValid = true;
                h.observedAt = t;
                h.version = (int)Math.Round(t * 1000.0);
                for (int i = 0; i < h.jointValid.Length; i++) h.jointValid[i] = true;
                for (int i = 0; i < 5; i++) h.fingerConfidence[i] = true;

                h.joints[(int)HandJointId.HandWristRoot] = new Pose(wrist, Quaternion.identity);
                // For left hand: Cross(index1 - wrist, pinky1 - wrist) = palmNormal.
                // palmUp: index1 at (0,0,+0.08), pinky1 at (+0.04,0,+0.08) -> Cross((0,0,1), (1,0,1)) = (0,+1,0).
                // palmDown: swap X sign -> pinky1 at (-0.04,0,+0.08) -> Cross = (0,-1,0).
                float xSign = (isLeft == palmUp) ? 1f : -1f;
                Vector3 idx1 = wrist + new Vector3(0f, 0f, 0.08f);
                Vector3 pinky1 = wrist + new Vector3(0.04f * xSign, 0f, 0.08f);
                h.joints[(int)HandJointId.HandIndex1] = new Pose(idx1, Quaternion.identity);
                h.joints[(int)HandJointId.HandPinky1] = new Pose(pinky1, Quaternion.identity);
                h.joints[(int)HandJointId.HandMiddle1] = new Pose(wrist + new Vector3(0.015f * xSign, 0f, 0.085f), Quaternion.identity);

                Vector3 idx2 = idx1 + Vector3.forward * 0.035f;
                Vector3 idxTip = straightIndex ? idx2 + Vector3.forward * 0.035f : idx2 + Vector3.down * 0.035f;
                h.joints[(int)HandJointId.HandIndex2] = new Pose(idx2, Quaternion.identity);
                h.joints[(int)HandJointId.HandIndexTip] = new Pose(idxTip, Quaternion.identity);
                h.joints[(int)HandJointId.HandThumbTip] = new Pose(idxTip + Vector3.right * thumbPinchDist, Quaternion.identity);
            }

            FillHand(frame.left, lw, true);
            FillHand(frame.right, rw, false);

            var feats = new List<SealFeature>(16);
            for (int i = 0; i < 4; i++)
            {
                string finger = ((HandFinger)(i + 1)).ToString();
                bool cOk = float.IsFinite(curls[i]);
                feats.Add(new SealFeature("L." + finger + ".Curl", "deg", cOk ? curls[i] : 0f, cOk, cOk));
                feats.Add(new SealFeature("R." + finger + ".Curl", "deg", 180f, true, true));

                bool fOk = float.IsFinite(flexions[i]);
                feats.Add(new SealFeature("L." + finger + ".Flexion", "deg", fOk ? flexions[i] : 0f, fOk, fOk));
                feats.Add(new SealFeature("R." + finger + ".Flexion", "deg", 182f, true, true));
            }
            return (frame, feats);
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("[移动采集检查] " + message);
        }
    }
}
#endif
