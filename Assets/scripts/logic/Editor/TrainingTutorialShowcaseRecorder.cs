#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>
    /// 第一章训练房操作教学组件 PlayMode 实机演示录制器：
    /// 在真实 PlayMode 中打开 Chapter01_ThreeJinWhitebox.unity（绝不保存修改回正式关卡），
    /// 完整录制：
    ///   1) 苏醒进入训练房 -> 自动弹出「考工操作教学」浮窗，播放 PICO 基本移动实机视频；
    ///   2) 视角跟随：开 -> 玩家水平转头（+34° -> -24° -> 0°），直观演示浮窗丝滑跟随；
    ///   3) 切换「视角跟随：关」 -> 再次转头（+30° -> 0°），直观演示浮窗固定在空间中不动；
    ///   4) 切换「② 结印施法」页签 -> 播放 PICO 结印与火球投掷实机视频 + 触发「准望匣查看教程」语音提示；
    ///   5) 点击「我已知晓，开始训练」关闭教学窗口，回到训练房正常实景。
    /// 原始 1280x720 RGB24 帧流与逐帧遥测写入 Library/TrainingTutorialShowcase，供 FFmpeg 合成含语音 MP4。
    /// </summary>
    [InitializeOnLoad]
    public static class TrainingTutorialShowcaseRecorder
    {
        const string ActiveKey = "TrainingTutorialShowcaseRecorder.active";
        const string DoneKey = "TrainingTutorialShowcaseRecorder.done";
        const string ExitKey = "TrainingTutorialShowcaseRecorder.exit";
        const string OutDirKey = "TrainingTutorialShowcaseRecorder.outDir";
        const string Chapter01ScenePath = "Assets/Scene/Chapter01_ThreeJinWhitebox.unity";

        const int Width = 1280;
        const int Height = 720;
        const double TargetFps = 30.0;
        const double FrameInterval = 1.0 / TargetFps;

        static string ShowcaseRoot =>
            Path.Combine(Path.GetDirectoryName(Application.dataPath), "Library", "TrainingTutorialShowcase");

        static TrainingTutorialShowcaseRecorder()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        public static void RecordBatch()
        {
            try
            {
                string outDir = Path.Combine(ShowcaseRoot, "latest");
                if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
                Directory.CreateDirectory(outDir);

                var scene = EditorSceneManager.OpenScene(Chapter01ScenePath, OpenSceneMode.Single);
                if (!scene.IsValid())
                    throw new InvalidOperationException($"无法打开场景：{Chapter01ScenePath}");

                SessionState.SetString(OutDirKey, outDir);
                SessionState.SetBool(ActiveKey, true);
                SessionState.SetBool(DoneKey, false);
                SessionState.SetInt(ExitKey, 1);
                EditorApplication.EnterPlaymode();
            }
            catch (Exception ex)
            {
                Debug.LogError("[TrainingTutorialShowcaseRecorder] RecordBatch init failed: " + ex);
                SessionState.SetBool(ActiveKey, false);
                EditorApplication.Exit(1);
            }
        }

        static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;

            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                var host = new GameObject("[TrainingTutorialShowcaseDriver]");
                var driver = host.AddComponent<ShowcaseDriver>();
                driver.Begin(SessionState.GetString(OutDirKey, ShowcaseRoot));
            }
            else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(DoneKey, false))
            {
                int exitCode = SessionState.GetInt(ExitKey, 1);
                SessionState.SetBool(ActiveKey, false);
                SessionState.SetBool(DoneKey, false);
                EditorApplication.Exit(exitCode);
            }
        }

        sealed class ShowcaseDriver : MonoBehaviour
        {
            string _outDir;
            FileStream _rawStream;
            RenderTexture _rt;
            Texture2D _readTex;
            Camera _cam;
            GameObject _camGo;

            LinearRpgController _rpg;
            ThreeJinWakeUpPrelude _wake;
            TrainingTutorialPrompt _prompt;
            TrainingTutorialPanel _panel;

            Vector3 _baseEyePos;
            float _baseYaw;
            float _currentYawOffset;

            bool _running;
            bool _openedNoticed;
            bool _toggledFollowOff;
            bool _switchedToSeal;
            bool _voiceTriggered;
            bool _closedPanel;

            double _phaseStartWall;
            double _recordStartWall;
            double _nextCaptureWall;
            double _voiceTriggerRelSec = -1.0;
            int _frameIndex;
            string _stageTag = "boot";
            readonly List<string> _telemetry = new(1024);

            public void Begin(string outDir)
            {
                _outDir = outDir;
                Directory.CreateDirectory(_outDir);

                // 确保不读取本地中段旧档，始终从第一章训练房 Zone 0 出生点开局
                _rpg = Obj.FindFirstObjectByType<LinearRpgController>();
                if (_rpg)
                {
                    _rpg.autoLoad = false;
                    _rpg.saveFileName = "showcase-probe-tutorial.json";
                }

                _wake = Obj.FindFirstObjectByType<ThreeJinWakeUpPrelude>();
                if (_wake)
                {
                    _wake.blackoutHoldSeconds = 0.20f;
                    _wake.curtainFadeSeconds = 0.70f;
                    _wake.standUpDurationSeconds = 0.85f;
                }

                _prompt = Obj.FindFirstObjectByType<TrainingTutorialPrompt>(FindObjectsInactive.Include);
                if (_prompt)
                {
                    _prompt.autoOpenInTrainingRoom = true;
                    _prompt.autoOpenDelaySeconds = 0.15f;
                    _prompt.followHeadByDefault = true;
                    _prompt.followDistance = 1.04f;
                    _prompt.followLowerMeters = 0.04f;
                    _prompt.followDeadzoneDegrees = 6f;
                    _prompt.followLerpSpeed = 7.5f;
                    // 录制器会在切到结印页签时精准触发一次语音提示并记录时间戳供 FFmpeg 合流音轨
                    _prompt.playZhunwangHintOnAutoOpen = false;
                }

                _rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
                _rt.Create();
                _readTex = new Texture2D(Width, Height, TextureFormat.RGB24, false);

                _camGo = new GameObject("[ShowcaseCaptureCam]");
                _cam = _camGo.AddComponent<Camera>();
                _cam.clearFlags = CameraClearFlags.Skybox;
                _cam.fieldOfView = 58f;
                _cam.nearClipPlane = 0.08f;
                _cam.farClipPlane = 300f;
                _cam.depth = 50f;
                _cam.enabled = false;
                _cam.targetTexture = _rt;

                _rawStream = new FileStream(
                    Path.Combine(_outDir, "frames_1280x720_rgb24.raw"),
                    FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);

                _phaseStartWall = Time.realtimeSinceStartupAsDouble;
                _recordStartWall = _phaseStartWall;
                _nextCaptureWall = _phaseStartWall;
                _running = true;
            }

            void LateUpdate()
            {
                if (!_running) return;
                try
                {
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (now - _recordStartWall > 35.0)
                        throw new TimeoutException("Showcase recording timed out at stage " + _stageTag);

                    if (!_rpg) _rpg = LinearRpgController.ActiveInstance;
                    if (!_rpg) _rpg = Obj.FindFirstObjectByType<LinearRpgController>();
                    if (!_prompt) _prompt = TrainingTutorialPrompt.FindActive();
                    if (!_panel && UIManager.HasInstance) _panel = UIManager.Instance.Get<TrainingTutorialPanel>();

                    // 定位真实训练房玩家视点（面向北门校靶区）
                    if (_rpg && _rpg.locomotion && _baseEyePos == Vector3.zero)
                    {
                        Vector3 floor = _rpg.locomotion.PlayerFloorPosition;
                        _baseEyePos = floor + Vector3.up * 1.62f;
                        Transform head = _rpg.locomotion.head;
                        Vector3 fwd = head ? head.forward : Vector3.forward;
                        fwd.y = 0f;
                        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                        _baseYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                        _camGo.transform.SetPositionAndRotation(_baseEyePos, Quaternion.Euler(4f, _baseYaw, 0f));
                        _recordStartWall = now;
                        _nextCaptureWall = now;
                    }

                    if (_panel)
                    {
                        _panel.SetHeadTransformOverride(_camGo.transform);
                    }

                    // 屏蔽训练房中其余非主相机的多余音频干扰，保持干净录制
                    if (_rpg && _rpg.locomotion && _rpg.locomotion.head)
                    {
                        var headCam = _rpg.locomotion.head.GetComponent<Camera>();
                        if (headCam)
                        {
                            _cam.backgroundColor = headCam.backgroundColor;
                            _cam.clearFlags = headCam.clearFlags;
                            _cam.cullingMask = headCam.cullingMask;
                        }
                    }

                    // 剧本编排（总计约 21.5 秒，全部真实 1x 速度播放）
                    if (!_openedNoticed)
                    {
                        _stageTag = "01_wake_enter_room";
                        _currentYawOffset = 0f;
                        if (_panel && _panel.IsOpen)
                        {
                            _openedNoticed = true;
                            _phaseStartWall = now;
                            _panel.SnapInFrontOfHeadImmediate();
                        }
                    }
                    else
                    {
                        double t = now - _phaseStartWall;

                        if (t < 3.6)
                        {
                            // 阶段 A：在训练房自动弹出，播放「① 基本移动」PICO 实机演示视频
                            _stageTag = "02_move_video_playing";
                            _currentYawOffset = 0f;
                        }
                        else if (t < 8.4)
                        {
                            // 阶段 B：视角跟随=开 -> 水平转头 +34° -> -24° -> 回正，展示丝滑随行
                            _stageTag = "03_follow_on_head_turn";
                            double u = t - 3.6;
                            if (u < 1.5)
                                _currentYawOffset = Mathf.SmoothStep(0f, 34f, (float)(u / 1.5));
                            else if (u < 3.4)
                                _currentYawOffset = Mathf.SmoothStep(34f, -24f, (float)((u - 1.5) / 1.9));
                            else
                                _currentYawOffset = Mathf.SmoothStep(-24f, 0f, (float)((u - 3.4) / 1.4));
                        }
                        else if (t < 12.6)
                        {
                            // 阶段 C：关闭「视角跟随」-> 再次转头 +30° -> 回正，展示窗口定格在空间原位
                            _stageTag = "04_follow_off_pinned";
                            if (!_toggledFollowOff)
                            {
                                _toggledFollowOff = true;
                                _panel.NotifyActivate("toggle-follow");
                            }
                            double u = t - 8.4;
                            if (u < 0.7)
                                _currentYawOffset = 0f;
                            else if (u < 2.2)
                                _currentYawOffset = Mathf.SmoothStep(0f, 30f, (float)((u - 0.7) / 1.5));
                            else if (u < 3.7)
                                _currentYawOffset = Mathf.SmoothStep(30f, 0f, (float)((u - 2.2) / 1.5));
                            else
                                _currentYawOffset = 0f;
                        }
                        else if (t < 20.8)
                        {
                            // 阶段 D：重定位回正 + 切换「② 结印施法」页签播放结印+扔火球实机视频，同时播报准望匣一句语音提示
                            _stageTag = "05_seal_video_and_zhunwang_voice";
                            _currentYawOffset = 0f;
                            if (!_switchedToSeal)
                            {
                                _switchedToSeal = true;
                                _panel.NotifyActivate("recenter");
                                _panel.NotifyActivate("topic-1");
                            }
                            if (!_voiceTriggered && t >= 13.0)
                            {
                                _voiceTriggered = true;
                                _voiceTriggerRelSec = _frameIndex / TargetFps;
                                _prompt?.PlayZhunwangHintVoice(forceImmediate: true);
                            }
                        }
                        else if (t < 22.8)
                        {
                            // 阶段 E：点击「我已知晓，开始训练」关闭窗口，展示回到训练房实景
                            _stageTag = "06_closed_back_to_room";
                            _currentYawOffset = 0f;
                            if (!_closedPanel)
                            {
                                _closedPanel = true;
                                _panel.NotifyActivate("confirm-close");
                            }
                        }
                        else
                        {
                            Finish(exitCode: 0);
                            return;
                        }
                    }

                    // 更新录制相机姿态
                    if (_baseEyePos != Vector3.zero)
                    {
                        _camGo.transform.SetPositionAndRotation(
                            _baseEyePos,
                            Quaternion.Euler(3.5f, _baseYaw + _currentYawOffset, 0f));
                    }

                    // 固定 30fps 实录采样
                    if (_baseEyePos != Vector3.zero && now >= _nextCaptureWall)
                    {
                        CaptureFrame();
                        _nextCaptureWall += FrameInterval;
                        if (now - _nextCaptureWall > 0.25)
                            _nextCaptureWall = now + FrameInterval;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError("[TrainingTutorialShowcaseRecorder] Runtime error: " + ex);
                    Finish(exitCode: 1);
                }
            }

            void CaptureFrame()
            {
                _cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = _rt;
                _readTex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                _readTex.Apply(false, false);
                RenderTexture.active = prev;

                byte[] raw = _readTex.GetRawTextureData();
                _rawStream.Write(raw, 0, raw.Length);

                bool open = _panel && _panel.IsOpen;
                bool follow = _panel && _panel.FollowHead;
                string topic = _panel && _panel.CurrentTopic != null ? _panel.CurrentTopic.topicId : "";
                long vFrame = _panel && _panel.VideoPlayer ? _panel.VideoPlayer.frame : -1;
                double vTime = _panel && _panel.VideoPlayer ? _panel.VideoPlayer.time : 0.0;
                Vector3 pPos = _panel && _panel.PanelRoot ? _panel.PanelRoot.position : Vector3.zero;

                _telemetry.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "{{\"frame\":{0},\"t\":{1:F3},\"stage\":\"{2}\",\"open\":{3},\"follow\":{4},\"topic\":\"{5}\",\"yawOffset\":{6:F2},\"videoFrame\":{7},\"videoTime\":{8:F3},\"panelX\":{9:F3},\"panelZ\":{10:F3}",
                    _frameIndex,
                    _frameIndex / TargetFps,
                    _stageTag,
                    open ? "true" : "false",
                    follow ? "true" : "false",
                    topic,
                    _currentYawOffset,
                    vFrame,
                    vTime,
                    pPos.x,
                    pPos.z) + "}");

                _frameIndex++;
            }

            void Finish(int exitCode)
            {
                if (!_running) return;
                _running = false;
                try
                {
                    _rawStream?.Flush();
                    _rawStream?.Dispose();
                    _rawStream = null;

                    File.WriteAllLines(Path.Combine(_outDir, "telemetry.jsonl"), _telemetry, new UTF8Encoding(false));
                    File.WriteAllText(
                        Path.Combine(_outDir, "meta.json"),
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "{{\"width\":{0},\"height\":{1},\"fps\":{2:F1},\"frames\":{3},\"durationSec\":{4:F3},\"voiceTriggerSec\":{5:F3},\"exitCode\":{6}}}",
                            Width, Height, TargetFps, _frameIndex, _frameIndex / TargetFps, _voiceTriggerRelSec, exitCode),
                        new UTF8Encoding(false));
                }
                finally
                {
                    if (_rt) { _rt.Release(); Destroy(_rt); _rt = null; }
                    if (_readTex) { Destroy(_readTex); _readTex = null; }
                    if (_camGo) { Destroy(_camGo); _camGo = null; }

                    SessionState.SetInt(ExitKey, exitCode);
                    SessionState.SetBool(DoneKey, true);
                    EditorApplication.ExitPlaymode();
                }
            }
        }
    }
}
#endif
