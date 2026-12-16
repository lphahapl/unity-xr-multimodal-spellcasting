using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.Events;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 可复用训练房操作教学提示组件：
    /// - 挂入场景（或由 GameplayUIBootstrap 自动挂载）即可在进入第一章训练房苏醒后自动弹出视频+文字教学浮窗；
    /// - 内置「① 基本移动」与「② 结印施法」两套 PICO 实机录屏与操作要领，支持 Inspector 增删与自定义 VideoClip；
    /// - 支持运行时切换视角跟随开/关、关闭窗口，并播报「可随时打开准望匣查看完整教程」一句语音提示（优先走 NarrationScheduler 排队防重音，支持重听）。
    /// </summary>
    [AddComponentMenu("NarutoVR/UI/训练房操作教学提示组件")]
    public sealed class TrainingTutorialPrompt : MonoBehaviour
    {
        public const string DefaultMoveVideoResource = "Videos/Tutorial/Tutorial_MoveDemo";
        public const string DefaultSealVideoResource = "Videos/Tutorial/Tutorial_SealDemo";
        public const string DefaultZhunwangVoiceFile = "Chapter01/TUT_ZHUNWANG_HINT";
        public const string DefaultZhunwangVoiceSubtitle =
            "若之后忘了动作，随时抬起左腕点开准望匣，里面都能查看完整操作与结印教程。";

        [Header("一、触发条件（训练房首入自动弹出）")]
        [InspectorName("进入训练房自动弹出")]
        public bool autoOpenInTrainingRoom = true;

        [InspectorName("仅第一章训练房自动弹出"), Tooltip("开启时仅在 Chapter01_ThreeJinWhitebox（或训练房 Zone 0 内）自动弹出，其他关卡仍可手动调用 OpenTutorial 打开。")]
        public bool restrictAutoOpenToChapter01TrainingRoom = true;

        [InspectorName("等待苏醒序幕起身完成")]
        public bool waitForWakeUpPrelude = true;

        [Min(0f), InspectorName("苏醒后弹出延迟（秒）")]
        public float autoOpenDelaySeconds = 0.25f;

        [InspectorName("训练房北界 Z 阈值（米）"), Tooltip("读档位置已越过训练房北门或已进入后续阶段时不自动弹窗。")]
        public float trainingRoomMaxZ = 33.7f;

        [InspectorName("默认打开的主题 ID")]
        public string defaultTopicId = "move";

        [Header("二、浮窗跟随与空间定位")]
        [InspectorName("默认开启视角跟随")]
        public bool followHeadByDefault = true;

        [Range(0.65f, 2.5f), InspectorName("浮窗距离（米）")]
        public float followDistance = 1.08f;

        [Range(-0.25f, 0.45f), InspectorName("浮窗下沉偏移（米）")]
        public float followLowerMeters = 0.08f;

        [Range(0f, 45f), InspectorName("跟随死区角度（度）")]
        public float followDeadzoneDegrees = 10f;

        [Range(1f, 20f), InspectorName("跟随平滑速度")]
        public float followLerpSpeed = 6.5f;

        [Header("三、准望匣语音提示")]
        [InspectorName("首次弹出自动播报准望匣语音")]
        public bool playZhunwangHintOnAutoOpen = true;

        [InspectorName("语音文件（Resources/Narration 相对路径）")]
        public string zhunwangHintAudioFile = DefaultZhunwangVoiceFile;

        [InspectorName("语音说话者")]
        public string zhunwangHintSpeaker = "申屠师兄";

        [TextArea(2, 4), InspectorName("语音字幕正文")]
        public string zhunwangHintSubtitle = DefaultZhunwangVoiceSubtitle;

        [InspectorName("准望匣提醒标题")]
        public string zhunwangTipTitle = "【准望匣 · 随时查看教程】";

        [TextArea(2, 4), InspectorName("准望匣提醒说明")]
        public string zhunwangTipBody = "抬起左腕点开【准望匣】，随时查阅完整操作要领与全部术法手印教程。";

        [Min(5f), InspectorName("旁白队列等待超时（秒）")]
        public float voiceQueueTimeoutSeconds = 45f;

        [Header("四、教学主题清单（视频 + 文字）")]
        [InspectorName("教学主题列表")]
        public List<TrainingTutorialTopicData> topics = new();

        [Header("五、可选引用（留空自动查找）")]
        [InspectorName("RPG 总控")] public LinearRpgController rpg;
        [InspectorName("苏醒序幕")] public ThreeJinWakeUpPrelude wakePrelude;
        [InspectorName("试炼房控制器")] public ThreeJinZone0TrialController trialController;
        [InspectorName("旁白调度器")] public NarrationScheduler narrationScheduler;

        [Header("六、事件回调")]
        public UnityEvent onTutorialOpened = new();
        public UnityEvent onTutorialClosed = new();
        public UnityEvent<string> onTopicChanged = new();
        public UnityEvent<bool> onFollowHeadChanged = new();
        public UnityEvent onVoiceHintTriggered = new();

        bool _followHead = true;
        bool _followHeadInitialized;
        bool _autoOpenCompleted;
        bool _voiceHintTriggeredOnce;
        float _readyElapsed;
        AudioSource _fallbackVoiceSource;
        TrainingTutorialPanel _boundPanel;

        public bool FollowHead
        {
            get
            {
                EnsureFollowInitialized();
                return _followHead;
            }
        }
        public bool HasAutoOpened => _autoOpenCompleted;
        public bool HasTriggeredVoiceHint => _voiceHintTriggeredOnce;
        public bool IsTutorialOpen => _boundPanel != null && _boundPanel.IsOpen;
        public TrainingTutorialPanel ActivePanel => _boundPanel;

        public static TrainingTutorialPrompt FindActive() =>
            FindFirstObjectByType<TrainingTutorialPrompt>(FindObjectsInactive.Exclude);

        void Reset() => EnsureDefaultTopics();

        void Awake()
        {
            EnsureDefaultTopics();
            EnsureFollowInitialized();
            ResolveSceneReferences();
        }

        void EnsureFollowInitialized()
        {
            if (_followHeadInitialized) return;
            _followHeadInitialized = true;
            _followHead = followHeadByDefault;
        }

        void Update()
        {
            if (!Application.isPlaying || !autoOpenInTrainingRoom || _autoOpenCompleted)
                return;

            if (!IsEligibleForTrainingRoomAutoOpen())
                return;

            _readyElapsed += Time.unscaledDeltaTime;
            if (_readyElapsed < autoOpenDelaySeconds)
                return;

            _autoOpenCompleted = true;
            OpenTutorial(defaultTopicId, triggerVoiceHint: playZhunwangHintOnAutoOpen);
        }

        /// <summary>确保教学主题清单包含默认的「基本移动」与「结印施法」条目。</summary>
        public void EnsureDefaultTopics()
        {
            if (topics == null) topics = new List<TrainingTutorialTopicData>();
            if (topics.Count == 0)
                topics.AddRange(CreateDefaultTopics());
        }

        public static List<TrainingTutorialTopicData> CreateDefaultTopics() => new()
        {
            new TrainingTutorialTopicData
            {
                topicId = "move",
                tabLabel = "① 基本移动",
                headline = "左食指行走 · 握拳转向与闪避",
                videoResourcePath = DefaultMoveVideoResource,
                videoCaption = "PICO 实机录屏 · 移动演示",
                bodyText =
                    "①指向行走：抬左手伸【左食指】指向前路，即可连续行走。\n" +
                    "②握拳快跑：行进中收拢【左拳】提速，转动左拳平滑转向。\n" +
                    "③松手停稳：张开左手掌或自然放低手腕，立刻停步。\n" +
                    "④闪避与模式：战斗中【右手前推】后撤闪避；【设置】可切选点行走或传送。"
            },
            new TrainingTutorialTopicData
            {
                topicId = "seal",
                tabLabel = "② 结印施法",
                headline = "双手结印成术 · 掌心运法投掷",
                videoResourcePath = DefaultSealVideoResource,
                videoCaption = "PICO 实机录屏 · 结印演示",
                bodyText =
                    "①双手结印：按手印顺序合掌定势（如火球【律印】），右侧弹出候印卡。\n" +
                    "②掌心运法：成印后火核在右手掌心聚形，握持向前甩出命中目标。\n" +
                    "③语音口令：可在【系统设置】启用中文口令施法，与结印互补。\n" +
                    "④随时复习：抬左腕点开【准望匣】，可随时查阅全部术法手印教程。"
            }
        };

        /// <summary>判断当前是否满足“初入第一章训练房”的自动弹窗条件（不干扰中段读档或第二章）。</summary>
        public bool IsEligibleForTrainingRoomAutoOpen()
        {
            ResolveSceneReferences();
            if (!rpg || !rpg.IsReady || !rpg.CanAct)
                return false;

            if (restrictAutoOpenToChapter01TrainingRoom)
            {
                string sceneName = gameObject.scene.name ?? string.Empty;
                bool isChapter01Scene = sceneName.IndexOf("Chapter01", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        wakePrelude != null || trialController != null;
                if (!isChapter01Scene)
                    return false;
            }

            if (rpg.StageIndex > 0)
            {
                _autoOpenCompleted = true;
                return false;
            }

            if (rpg.locomotion && rpg.locomotion.PlayerFloorPosition.z >= trainingRoomMaxZ)
            {
                _autoOpenCompleted = true;
                return false;
            }

            if (trialController && trialController.IsComplete)
            {
                _autoOpenCompleted = true;
                return false;
            }

            if (waitForWakeUpPrelude && wakePrelude && wakePrelude.isActiveAndEnabled && !wakePrelude.IsComplete)
                return false;

            if (UIManager.HasInstance && UIManager.Instance.HasBlockingMenuOpen)
                return false;

            return true;
        }

        /// <summary>打开操作教学窗口（默认定位至指定主题，如 "move" 或 "seal"）。</summary>
        public TrainingTutorialPanel OpenTutorial(string topicId = null, bool triggerVoiceHint = false)
        {
            EnsureDefaultTopics();
            EnsureFollowInitialized();
            ResolveSceneReferences();

            var manager = EnsureUIManagerAndPanel(out var panel);
            if (!panel) return null;

            _boundPanel = panel;
            string initialTopic = string.IsNullOrWhiteSpace(topicId) ? defaultTopicId : topicId.Trim();

            var args = new TrainingTutorialPanelArgs
            {
                Topics = topics,
                InitialTopicId = initialTopic,
                FollowHead = _followHead,
                FollowDistance = followDistance,
                FollowLowerMeters = followLowerMeters,
                FollowDeadzoneDegrees = followDeadzoneDegrees,
                FollowLerpSpeed = followLerpSpeed,
                ZhunwangTipTitle = zhunwangTipTitle,
                ZhunwangTipBody = zhunwangTipBody,
                VoicePromptSubtitle = zhunwangHintSubtitle,
                OnTopicSelected = (idx, topic) => onTopicChanged?.Invoke(topic != null ? topic.topicId : idx.ToString()),
                OnFollowHeadChanged = HandlePanelFollowChanged,
                OnReplayVoiceRequested = () => PlayZhunwangHintVoice(forceImmediate: true),
                OnPanelClosed = HandlePanelClosed
            };

            if (manager)
                manager.Open(panel, args);
            else
                panel.Show(args);

            onTutorialOpened?.Invoke();

            if (triggerVoiceHint && !_voiceHintTriggeredOnce)
                PlayZhunwangHintVoice(forceImmediate: false);

            return panel;
        }

        public void CloseTutorial()
        {
            if (!_boundPanel)
                _boundPanel = UIManager.HasInstance ? UIManager.Instance.Get<TrainingTutorialPanel>() : null;
            if (!_boundPanel || !_boundPanel.IsOpen) return;

            if (UIManager.HasInstance)
                UIManager.Instance.Close(_boundPanel);
            else
                _boundPanel.Hide();
        }

        public void SetFollowHead(bool follow)
        {
            _followHeadInitialized = true;
            _followHead = follow;
            if (_boundPanel && _boundPanel.IsOpen)
                _boundPanel.SetFollowHead(follow, notifyCallback: false);
            onFollowHeadChanged?.Invoke(_followHead);
        }

        public void ToggleFollowHead() => SetFollowHead(!_followHead);

        public bool SelectTopic(string topicId)
        {
            if (!_boundPanel || !_boundPanel.IsOpen) return false;
            return _boundPanel.SelectTopic(topicId, notifyCallback: true);
        }

        /// <summary>
        /// 播放「随时打开准望匣查看完整教程」一句语音提示。
        /// 自动触发时默认走 NarrationScheduler 排队，避免与开场苏醒旁白重叠；
        /// 玩家主动点击「重听」或场景无调度器时立即播报，并在面板底栏同步反馈状态。
        /// </summary>
        public bool PlayZhunwangHintVoice(bool forceImmediate = false)
        {
            ResolveSceneReferences();
            _voiceHintTriggeredOnce = true;
            onVoiceHintTriggered?.Invoke();

            var line = new NarrationLine
            {
                lineId = "TUT_ZHUNWANG_HINT",
                audioFileName = zhunwangHintAudioFile,
                speaker = zhunwangHintSpeaker,
                text = zhunwangHintSubtitle,
                advanceMode = NarrationAdvanceMode.AudioFinished,
                delayAfter = 0f
            };

            if (narrationScheduler && narrationScheduler.isActiveAndEnabled)
            {
                var req = new NarrationRequest
                {
                    RequestId = "ch01.tutorial:ZHUNWANG_HINT",
                    Lines = new List<NarrationLine> { line },
                    Priority = forceImmediate ? NarrationPriority.Main : NarrationPriority.Side,
                    Policy = forceImmediate ? NarrationConflictPolicy.Preempt : NarrationConflictPolicy.Queue,
                    QueueTimeoutSeconds = voiceQueueTimeoutSeconds,
                    OnStarted = () =>
                    {
                        if (_boundPanel && _boundPanel.IsOpen)
                            _boundPanel.SetVoiceStatusMessage($"正在播报：「{zhunwangHintSubtitle}」", highlight: true);
                    },
                    OnFinished = () =>
                    {
                        if (_boundPanel && _boundPanel.IsOpen)
                            _boundPanel.SetVoiceStatusMessage($"语音提示：「{zhunwangHintSubtitle}」", highlight: false);
                    }
                };

                var result = narrationScheduler.Submit(req);
                if (result == NarrationScheduleResult.Started)
                {
                    if (_boundPanel && _boundPanel.IsOpen)
                        _boundPanel.SetVoiceStatusMessage($"正在播报：「{zhunwangHintSubtitle}」", highlight: true);
                    return true;
                }
                if (result == NarrationScheduleResult.Queued)
                {
                    if (_boundPanel && _boundPanel.IsOpen)
                        _boundPanel.SetVoiceStatusMessage("准望匣语音提示已排队，待开场旁白结束后自动播报。", highlight: false);
                    return true;
                }
            }

            return PlayDirectFallbackVoice();
        }

        /// <summary>加载并返回配置的准望匣提示音 AudioClip。</summary>
        public AudioClip ResolveZhunwangVoiceClip() => NarrationLine.LoadClip(zhunwangHintAudioFile);

        bool PlayDirectFallbackVoice()
        {
            var clip = ResolveZhunwangVoiceClip();
            if (!clip)
            {
                if (_boundPanel && _boundPanel.IsOpen)
                    _boundPanel.SetVoiceStatusMessage($"字幕提示：「{zhunwangHintSubtitle}」", highlight: true);
                return false;
            }

            if (!_fallbackVoiceSource)
            {
                _fallbackVoiceSource = gameObject.AddComponent<AudioSource>();
                _fallbackVoiceSource.playOnAwake = false;
                _fallbackVoiceSource.loop = false;
                _fallbackVoiceSource.spatialBlend = 0f;
                _fallbackVoiceSource.ignoreListenerPause = true;
            }

            _fallbackVoiceSource.Stop();
            _fallbackVoiceSource.clip = clip;
            _fallbackVoiceSource.volume = Mathf.Clamp01(GameSettingsService.VoiceGain);
            if (Application.isPlaying)
                _fallbackVoiceSource.Play();

            if (_boundPanel && _boundPanel.IsOpen)
                _boundPanel.SetVoiceStatusMessage($"正在播报：「{zhunwangHintSubtitle}」", highlight: true);
            return true;
        }

        void HandlePanelFollowChanged(bool follow)
        {
            _followHead = follow;
            onFollowHeadChanged?.Invoke(_followHead);
        }

        void HandlePanelClosed()
        {
            onTutorialClosed?.Invoke();
        }

        UIManager EnsureUIManagerAndPanel(out TrainingTutorialPanel panel)
        {
            UIManager manager = UIManager.HasInstance ? UIManager.Instance : FindFirstObjectByType<UIManager>();
            if (!manager && rpg)
                manager = GameplayUIBootstrap.EnsureForGameplay(rpg);

            panel = manager ? manager.Get<TrainingTutorialPanel>() : null;
            if (!panel)
                panel = FindFirstObjectByType<TrainingTutorialPanel>(FindObjectsInactive.Include);

            if (!panel)
            {
                var host = new GameObject("训练房操作教学");
                if (manager) host.transform.SetParent(manager.transform, false);
                else host.transform.SetParent(transform, false);
                panel = host.AddComponent<TrainingTutorialPanel>();
                if (manager) manager.Register(panel);
            }
            return manager;
        }

        void ResolveSceneReferences()
        {
            if (!rpg) rpg = LinearRpgController.ActiveInstance;
            if (!rpg) rpg = FindFirstObjectByType<LinearRpgController>();
            if (!wakePrelude) wakePrelude = FindFirstObjectByType<ThreeJinWakeUpPrelude>(FindObjectsInactive.Include);
            if (!trialController) trialController = FindFirstObjectByType<ThreeJinZone0TrialController>(FindObjectsInactive.Include);
            if (!narrationScheduler) narrationScheduler = FindFirstObjectByType<NarrationScheduler>(FindObjectsInactive.Exclude);
        }
    }
}
