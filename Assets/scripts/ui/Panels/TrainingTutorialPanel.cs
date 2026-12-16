using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>单条操作教学主题的数据模型（由 TrainingTutorialPrompt 传入面板展示）。</summary>
    [Serializable]
    public sealed class TrainingTutorialTopicData
    {
        [InspectorName("主题 ID")]
        public string topicId = "move";

        [InspectorName("页签标题")]
        public string tabLabel = "① 基本移动";

        [InspectorName("主题副标题")]
        public string headline = "左手食指行走 · 握拳转向与闪避";

        [TextArea(4, 10), InspectorName("操作要领正文")]
        public string bodyText = string.Empty;

        [InspectorName("视频直引（优先）"), Tooltip("可选：直接拖入 VideoClip；留空则按下方 Resources 路径加载。")]
        public VideoClip videoClip;

        [InspectorName("视频 Resources 路径"), Tooltip("相对 Assets/Resources 的无扩展名路径，如 Videos/Tutorial/Tutorial_MoveDemo")]
        public string videoResourcePath = string.Empty;

        [InspectorName("视频脚标说明")]
        public string videoCaption = "PICO 实机录屏循环演示";

        public VideoClip ResolveVideoClip()
        {
            if (videoClip) return videoClip;
            if (string.IsNullOrWhiteSpace(videoResourcePath)) return null;
            return Resources.Load<VideoClip>(videoResourcePath.Trim());
        }
    }

    /// <summary>打开 TrainingTutorialPanel 时携带的运行时参数。</summary>
    public sealed class TrainingTutorialPanelArgs
    {
        public IReadOnlyList<TrainingTutorialTopicData> Topics;
        public string InitialTopicId;
        public bool FollowHead = true;
        public float FollowDistance = 1.08f;
        public float FollowLowerMeters = 0.08f;
        public float FollowDeadzoneDegrees = 10f;
        public float FollowLerpSpeed = 6.5f;
        public string ZhunwangTipTitle = "【准望匣 · 随时查看教程】";
        public string ZhunwangTipBody = "若之后忘了动作，随时抬起左腕点开【准望匣】，里面可查看完整操作与结印教程。";
        public string VoicePromptSubtitle = "若之后忘了动作，随时抬起左腕点开准望匣，里面都能查看完整操作与结印教程。";
        public Action<int, TrainingTutorialTopicData> OnTopicSelected;
        public Action<bool> OnFollowHeadChanged;
        public Action OnReplayVoiceRequested;
        public Action OnPanelClosed;
    }

    /// <summary>
    /// 训练房操作教学浮窗面板（继承 UIBase）：
    /// - 保持世界正常运转（PausesWorld = false），确保 VideoPlayer、旁白音频与头部追踪原速运行；
    /// - 占用 SystemMenu 层级并阻断下层误触，防止点击按钮时误触发走步或火球施法；
    /// - 支持「视角跟随：开 / 关」平滑切换、重定位、多主题视频与图文切换、暂停/继续播放、重听准望匣语音提示与关闭。
    /// </summary>
    public sealed class TrainingTutorialPanel : UIBase
    {
        const float Width = 1260f;
        const float Height = 820f;
        const float PanelWorldScale = 0.00084f;
        const int MaxTopicButtons = 4;

        public override UILayer Layer => UILayer.SystemMenu;
        public override UIAnchorMode AnchorMode => UIAnchorMode.WorldPinned;
        public override bool PausesWorld => false;
        public override bool BlocksLowerLayers => true;
        public override bool AllowBackDismiss => true;

        readonly List<TrainingTutorialTopicData> _topics = new();
        readonly KaogongButtonWidget[] _topicButtons = new KaogongButtonWidget[MaxTopicButtons];

        TrainingTutorialPanelArgs _args;
        int _selectedTopicIndex = -1;
        bool _followHead = true;
        float _followDistance = 1.08f;
        float _followLowerMeters = 0.08f;
        float _followDeadzoneDegrees = 10f;
        float _followLerpSpeed = 6.5f;
        bool _videoUserPaused;
        bool _followPoseInitialized;
        float _followAnchorYaw;
        Transform _headOverride;

        KaogongButtonWidget _followButton;
        KaogongButtonWidget _recenterButton;
        KaogongButtonWidget _closeButton;
        KaogongButtonWidget _playPauseButton;
        KaogongButtonWidget _replayVoiceButton;
        KaogongButtonWidget _confirmCloseButton;

        Text _modeBadgeText;
        Text _topicHeadlineText;
        Text _topicBodyText;
        Text _zhunwangTitleText;
        Text _zhunwangBodyText;
        Text _videoPlaceholderText;
        Text _videoStatusText;
        Text _voiceStatusText;

        RawImage _videoRawImage;
        RectTransform _videoProgressFill;
        VideoPlayer _videoPlayer;
        RenderTexture _videoTexture;

        public bool FollowHead => _followHead;
        public int SelectedTopicIndex => _selectedTopicIndex;
        public TrainingTutorialTopicData CurrentTopic =>
            _selectedTopicIndex >= 0 && _selectedTopicIndex < _topics.Count ? _topics[_selectedTopicIndex] : null;
        public VideoPlayer VideoPlayer => _videoPlayer;
        public VideoClip ActiveVideoClip => _videoPlayer ? _videoPlayer.clip : null;
        public bool IsVideoPaused => _videoUserPaused;

        /// <summary>供录制器与自动化测试指定头部追踪参考点；正常游戏留空自动解析 Camera.main 或玩家头部。</summary>
        public void SetHeadTransformOverride(Transform headTransform) => _headOverride = headTransform;

        protected override void OnBuild()
        {
            ClearTargets();
            _panelRoot = KaogongUIWidgetFactory.CreatePanelCanvas(
                transform, "训练房教学画布", Width, Height, (int)Layer * 10 + 4, PanelWorldScale, out _canvasGroup);
            viewRoot = _panelRoot.gameObject;
            KaogongUIWidgetFactory.AddPlate(_panelRoot, Width, Height);

            // ── 顶栏：标题 + 跟随开关 + 重定位 + 关闭 ──
            KaogongUIWidgetFactory.AddText(
                "标题", _panelRoot, 269f, 64f, 410f, 54f,
                "考 工 操 作 教 学", 38, TextAnchor.MiddleLeft, KaogongTheme.GoldInlay);

            _followButton = KaogongUIWidgetFactory.AddButton(
                _panelRoot, "toggle-follow", 730f, 64f, 228f, 54f,
                "视角跟随：开", null, 22, KaogongButtonStyle.Tab);
            _recenterButton = KaogongUIWidgetFactory.AddButton(
                _panelRoot, "recenter", 924f, 64f, 136f, 54f,
                "重定位", null, 22, KaogongButtonStyle.Tab);
            _closeButton = KaogongUIWidgetFactory.AddButton(
                _panelRoot, "close", 1090f, 64f, 152f, 54f,
                "关闭", null, 22, KaogongButtonStyle.Danger);

            RegisterTarget("toggle-follow", _followButton.rect, _followButton);
            RegisterTarget("recenter", _recenterButton.rect, _recenterButton);
            RegisterTarget("close", _closeButton.rect, _closeButton);

            KaogongUIWidgetFactory.AddDivider("顶分界", _panelRoot, Width * 0.5f, 106f, Width - 140f, 24f);

            // ── 主题页签行（最多支持 4 项动态布局，默认 2 项：基本移动 / 结印施法） ──
            for (int i = 0; i < MaxTopicButtons; i++)
            {
                string id = $"topic-{i}";
                var btn = KaogongUIWidgetFactory.AddButton(
                    _panelRoot, id, 230f + i * 260f, 148f, 240f, 52f,
                    $"主题 {i + 1}", null, 23, KaogongButtonStyle.Tab);
                _topicButtons[i] = btn;
                RegisterTarget(id, btn.rect, btn);
            }

            _modeBadgeText = KaogongUIWidgetFactory.AddText(
                "状态徽章", _panelRoot, 982f, 148f, 408f, 44f,
                "跟随模式 · 实机视频演练", 20, TextAnchor.MiddleRight, KaogongTheme.JadeAccent);

            // ── 主体左栏：实机视频播放卡 ──
            var videoCard = KaogongUIWidgetFactory.AddInsetCard("视频演练框", _panelRoot, 394f, 428f, 648f, 468f);
            KaogongUIWidgetFactory.AddSolid(
                "视频青铜内框", videoCard, 324f, 196f, 616f, 348f,
                new Color(KaogongTheme.BronzeAged.r, KaogongTheme.BronzeAged.g, KaogongTheme.BronzeAged.b, 0.72f));
            KaogongUIWidgetFactory.AddSolid(
                "视频玄漆底", videoCard, 324f, 196f, 608f, 342f,
                new Color(0.045f, 0.062f, 0.060f, 1f));

            var rawRect = KaogongUIWidgetFactory.NewRect("视频画面", videoCard, 324f, 196f, 608f, 342f);
            _videoRawImage = rawRect.gameObject.AddComponent<RawImage>();
            _videoRawImage.color = Color.white;
            _videoRawImage.raycastTarget = false;

            _videoPlaceholderText = KaogongUIWidgetFactory.AddText(
                "视频载入提示", videoCard, 324f, 196f, 520f, 56f,
                "正在载入实机演示视频…", 24, TextAnchor.MiddleCenter, KaogongTheme.SilkMuted);

            // 视频进度条
            var progressTrack = KaogongUIWidgetFactory.AddSolid(
                "视频进度槽", videoCard, 324f, 386f, 608f, 12f,
                new Color(0.16f, 0.20f, 0.19f, 0.92f));
            _videoProgressFill = KaogongUIWidgetFactory.NewRect("视频进度条", progressTrack.rectTransform, 0f, 0f, 0f, 0f);
            _videoProgressFill.anchorMin = new Vector2(0f, 0.12f);
            _videoProgressFill.anchorMax = new Vector2(0.02f, 0.88f);
            _videoProgressFill.pivot = Vector2.zero;
            _videoProgressFill.offsetMin = _videoProgressFill.offsetMax = Vector2.zero;
            var progImg = _videoProgressFill.gameObject.AddComponent<Image>();
            progImg.color = KaogongTheme.GoldInlay;
            progImg.raycastTarget = false;

            // 播放控制栏
            _playPauseButton = KaogongUIWidgetFactory.AddButton(
                videoCard, "toggle-play", 116f, 430f, 184f, 46f,
                "暂停演示", null, 20, KaogongButtonStyle.Tab);
            RegisterTarget("toggle-play", _playPauseButton.rect, _playPauseButton);

            _videoStatusText = KaogongUIWidgetFactory.AddText(
                "视频进度读数", videoCard, 424f, 430f, 404f, 40f,
                "PICO 实机录屏循环演示 · 00:00 / 00:00", 19, TextAnchor.MiddleRight, KaogongTheme.SilkMuted);

            // ── 主体右栏：文字操作要领 + 准望匣提醒牌 ──
            var textCard = KaogongUIWidgetFactory.AddInsetCard("操作要领框", _panelRoot, 962f, 428f, 456f, 468f);
            textCard.gameObject.AddComponent<RectMask2D>();
            _topicHeadlineText = KaogongUIWidgetFactory.AddText(
                "主题副标题", textCard, 228f, 34f, 412f, 40f,
                string.Empty, 22, TextAnchor.MiddleLeft, KaogongTheme.GoldInlay);
            KaogongUIWidgetFactory.AddSolid(
                "要领细分割", textCard, 228f, 60f, 412f, 2f,
                new Color(KaogongTheme.BronzeAged.r, KaogongTheme.BronzeAged.g, KaogongTheme.BronzeAged.b, 0.48f));

            _topicBodyText = KaogongUIWidgetFactory.AddText(
                "操作要领正文", textCard, 228f, 204f, 412f, 266f,
                string.Empty, 19, TextAnchor.UpperLeft, KaogongTheme.JadeWarm);
            _topicBodyText.lineSpacing = 1.15f;

            var tipCard = KaogongUIWidgetFactory.AddInsetCard("准望匣提醒牌", textCard, 228f, 404f, 416f, 102f);
            _zhunwangTitleText = KaogongUIWidgetFactory.AddText(
                "准望匣标题", tipCard, 208f, 24f, 380f, 28f,
                "【准望匣 · 随时查看教程】", 19, TextAnchor.MiddleLeft, KaogongTheme.JadeAccent);
            _zhunwangBodyText = KaogongUIWidgetFactory.AddText(
                "准望匣说明", tipCard, 208f, 66f, 380f, 54f,
                "抬起左腕点开【准望匣】，随时查阅完整操作要领与全部术法手印教程。",
                17, TextAnchor.UpperLeft, KaogongTheme.JadeWarm);
            _zhunwangBodyText.lineSpacing = 1.16f;

            // ── 底栏：语音状态 + 重听提示 + 关闭进入训练 ──
            KaogongUIWidgetFactory.AddDivider("底分界", _panelRoot, Width * 0.5f, 684f, Width - 140f, 24f);

            _voiceStatusText = KaogongUIWidgetFactory.AddText(
                "语音提示状态", _panelRoot, 342f, 748f, 540f, 68f,
                string.Empty, 19, TextAnchor.MiddleLeft, KaogongTheme.SilkMuted);
            _voiceStatusText.lineSpacing = 1.15f;

            _replayVoiceButton = KaogongUIWidgetFactory.AddButton(
                _panelRoot, "replay-voice", 756f, 748f, 232f, 64f,
                "重听准望匣提示", null, 21, KaogongButtonStyle.Normal);
            _confirmCloseButton = KaogongUIWidgetFactory.AddButton(
                _panelRoot, "confirm-close", 1044f, 748f, 296f, 68f,
                "我已知晓，开始训练", null, 24, KaogongButtonStyle.Primary);

            RegisterTarget("replay-voice", _replayVoiceButton.rect, _replayVoiceButton);
            RegisterTarget("confirm-close", _confirmCloseButton.rect, _confirmCloseButton);

            EnsureVideoComponents();
        }

        protected override void OnShow(object args)
        {
            _args = args as TrainingTutorialPanelArgs;
            _topics.Clear();
            if (_args?.Topics != null)
            {
                for (int i = 0; i < _args.Topics.Count && _topics.Count < MaxTopicButtons; i++)
                {
                    if (_args.Topics[i] != null)
                        _topics.Add(_args.Topics[i]);
                }
            }

            if (_topics.Count == 0)
            {
                var defaults = TrainingTutorialPrompt.CreateDefaultTopics();
                for (int i = 0; i < defaults.Count && _topics.Count < MaxTopicButtons; i++)
                    _topics.Add(defaults[i]);
            }

            _followHead = _args == null || _args.FollowHead;
            _followDistance = _args != null ? Mathf.Clamp(_args.FollowDistance, 0.65f, 2.5f) : 1.08f;
            _followLowerMeters = _args != null ? Mathf.Clamp(_args.FollowLowerMeters, -0.3f, 0.5f) : 0.08f;
            _followDeadzoneDegrees = _args != null ? Mathf.Clamp(_args.FollowDeadzoneDegrees, 0f, 45f) : 10f;
            _followLerpSpeed = _args != null ? Mathf.Clamp(_args.FollowLerpSpeed, 1f, 20f) : 6.5f;

            if (_zhunwangTitleText)
                _zhunwangTitleText.text = _args != null && !string.IsNullOrWhiteSpace(_args.ZhunwangTipTitle)
                    ? _args.ZhunwangTipTitle
                    : "【准望匣 · 随时查看教程】";
            if (_zhunwangBodyText)
                _zhunwangBodyText.text = _args != null && !string.IsNullOrWhiteSpace(_args.ZhunwangTipBody)
                    ? _args.ZhunwangTipBody
                    : "若之后忘了动作，随时抬起左腕点开【准望匣】，里面可查看完整操作与结印教程。";

            SetVoiceStatusMessage(_args != null && !string.IsNullOrWhiteSpace(_args.VoicePromptSubtitle)
                ? $"语音提示：「{_args.VoicePromptSubtitle}」"
                : "随时抬起左腕点开【准望匣】可重温操作与结印教程。");

            LayoutTopicTabs();
            SnapInFrontOfHeadImmediate();
            UpdateFollowVisuals();

            int initialIndex = FindTopicIndex(_args?.InitialTopicId);
            SelectTopic(initialIndex >= 0 ? initialIndex : 0, notifyCallback: false);
        }

        protected override void OnHide()
        {
            StopVideoPlayback();
            _followPoseInitialized = false;
            var closedCb = _args?.OnPanelClosed;
            closedCb?.Invoke();
        }

        protected override void OnDestroy()
        {
            StopVideoPlayback();
            if (_videoTexture)
            {
                _videoTexture.Release();
                if (Application.isPlaying) Destroy(_videoTexture);
                else DestroyImmediate(_videoTexture);
                _videoTexture = null;
            }
            base.OnDestroy();
        }

        protected override void OnTick(float unscaledDt)
        {
            UpdateHeadFollow(unscaledDt);
            UpdateVideoProgressVisual();
        }

        protected override void OnTargetActivated(string id)
        {
            if (string.IsNullOrEmpty(id)) return;

            if (id.StartsWith("topic-", StringComparison.Ordinal))
            {
                if (int.TryParse(id.Substring(6), out int idx))
                    SelectTopic(idx, notifyCallback: true);
                return;
            }

            switch (id)
            {
                case "toggle-follow":
                    SetFollowHead(!_followHead, notifyCallback: true);
                    break;
                case "recenter":
                    SnapInFrontOfHeadImmediate();
                    break;
                case "toggle-play":
                    ToggleVideoPlayback();
                    break;
                case "replay-voice":
                    _args?.OnReplayVoiceRequested?.Invoke();
                    break;
                case "close":
                case "confirm-close":
                    CloseSelf();
                    break;
            }
        }

        public void SetFollowHead(bool follow, bool notifyCallback = true)
        {
            if (_followHead == follow)
            {
                UpdateFollowVisuals();
                return;
            }
            _followHead = follow;
            if (_followHead)
                CaptureCurrentYawFromHead();
            UpdateFollowVisuals();
            if (notifyCallback)
                _args?.OnFollowHeadChanged?.Invoke(_followHead);
        }

        public bool SelectTopic(string topicId, bool notifyCallback = true)
        {
            int idx = FindTopicIndex(topicId);
            if (idx < 0) return false;
            SelectTopic(idx, notifyCallback);
            return true;
        }

        public void SelectTopic(int index, bool notifyCallback = true)
        {
            EnsureBuilt();
            if (_topics.Count == 0) return;
            index = Mathf.Clamp(index, 0, _topics.Count - 1);
            _selectedTopicIndex = index;
            var topic = _topics[index];

            for (int i = 0; i < MaxTopicButtons; i++)
            {
                var btn = _topicButtons[i];
                if (btn == null) continue;
                bool active = i < _topics.Count;
                btn.SetSelected(active && i == index);
                btn.SetStyle(active && i == index ? KaogongButtonStyle.Primary : KaogongButtonStyle.Tab);
            }

            if (_topicHeadlineText) _topicHeadlineText.text = topic.headline ?? string.Empty;
            if (_topicBodyText) _topicBodyText.text = topic.bodyText ?? string.Empty;

            _videoUserPaused = false;
            LoadTopicVideo(topic);
            UpdatePlayPauseLabel();

            if (notifyCallback)
                _args?.OnTopicSelected?.Invoke(index, topic);
        }

        public void ToggleVideoPlayback()
        {
            if (!_videoPlayer || !_videoPlayer.clip) return;
            _videoUserPaused = !_videoUserPaused;
            if (Application.isPlaying)
            {
                if (_videoUserPaused) _videoPlayer.Pause();
                else _videoPlayer.Play();
            }
            UpdatePlayPauseLabel();
        }

        public void SetVoiceStatusMessage(string message, bool highlight = false)
        {
            if (!_voiceStatusText) return;
            _voiceStatusText.text = message ?? string.Empty;
            _voiceStatusText.color = highlight ? KaogongTheme.GoldInlay : KaogongTheme.SilkMuted;
        }

        public void SnapInFrontOfHeadImmediate()
        {
            var head = ResolveHeadTransform();
            if (!head) return;
            PlaceInFrontOfHead(head, _followDistance, _followLowerMeters);
            _followAnchorYaw = ExtractFlatYaw(head.forward);
            _followPoseInitialized = true;
        }

        /// <summary>供单元测试直接步进一次视角跟随计算，无需依赖完整 PlayMode 帧循环。</summary>
        internal void StepFollowForTest(float dt) => UpdateHeadFollow(dt);

        void CloseSelf()
        {
            if (UIManager.HasInstance)
                UIManager.Instance.Close(this);
            else
                Hide();
        }

        void EnsureVideoComponents()
        {
            if (!_videoTexture)
            {
                _videoTexture = new RenderTexture(960, 540, 0, RenderTextureFormat.ARGB32)
                {
                    name = "TrainingTutorialVideoRT",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                _videoTexture.Create();
                ClearVideoTexture();
            }

            if (_videoRawImage)
                _videoRawImage.texture = _videoTexture;

            if (!_videoPlayer)
            {
                _videoPlayer = GetComponent<VideoPlayer>();
                if (!_videoPlayer) _videoPlayer = gameObject.AddComponent<VideoPlayer>();
                _videoPlayer.playOnAwake = false;
                _videoPlayer.isLooping = true;
                _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
                _videoPlayer.targetTexture = _videoTexture;
                _videoPlayer.aspectRatio = VideoAspectRatio.FitInside;
                _videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
                _videoPlayer.skipOnDrop = true;
                _videoPlayer.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
                _videoPlayer.prepareCompleted += OnVideoPrepared;
            }
        }

        void OnVideoPrepared(VideoPlayer vp)
        {
            if (!this || !IsOpen || _videoUserPaused || !Application.isPlaying) return;
            vp.Play();
            if (_videoPlaceholderText)
                _videoPlaceholderText.gameObject.SetActive(false);
        }

        void LoadTopicVideo(TrainingTutorialTopicData topic)
        {
            EnsureVideoComponents();
            ClearVideoTexture();

            var clip = topic?.ResolveVideoClip();
            if (!_videoPlayer) return;

            _videoPlayer.Stop();
            _videoPlayer.clip = clip;

            if (!clip)
            {
                if (_videoPlaceholderText)
                {
                    _videoPlaceholderText.text = "当前主题未绑定演示视频\n请按右侧文字要领操作";
                    _videoPlaceholderText.gameObject.SetActive(true);
                }
                if (_videoStatusText)
                    _videoStatusText.text = string.IsNullOrWhiteSpace(topic?.videoCaption) ? "文字教学模式" : topic.videoCaption;
                SetProgressFill(0f);
                return;
            }

            if (_videoPlaceholderText)
            {
                _videoPlaceholderText.text = "正在载入实机演示视频…";
                _videoPlaceholderText.gameObject.SetActive(true);
            }

            if (Application.isPlaying)
            {
                _videoPlayer.Prepare();
            }
            UpdateVideoProgressVisual();
        }

        void StopVideoPlayback()
        {
            if (_videoPlayer)
            {
                _videoPlayer.Stop();
            }
        }

        void ClearVideoTexture()
        {
            if (!_videoTexture) return;
            var prev = RenderTexture.active;
            RenderTexture.active = _videoTexture;
            GL.Clear(true, true, new Color(0.055f, 0.075f, 0.072f, 1f));
            RenderTexture.active = prev;
        }

        void LayoutTopicTabs()
        {
            int count = Mathf.Clamp(_topics.Count, 1, MaxTopicButtons);
            const float startX = 72f;
            const float maxRowWidth = 684f;
            const float gap = 16f;
            float tabW = Mathf.Clamp((maxRowWidth - gap * (count - 1)) / count, 150f, 326f);

            for (int i = 0; i < MaxTopicButtons; i++)
            {
                var btn = _topicButtons[i];
                if (btn == null) continue;
                bool visible = i < _topics.Count;
                btn.rect.gameObject.SetActive(visible);
                SetTargetInteractable($"topic-{i}", visible);
                if (!visible) continue;

                float centerX = startX + tabW * 0.5f + i * (tabW + gap);
                btn.rect.sizeDelta = new Vector2(tabW, 52f);
                btn.rect.anchoredPosition = new Vector2(centerX, -148f);
                if (btn.label)
                {
                    btn.label.rectTransform.sizeDelta = new Vector2(Mathf.Max(60f, tabW - 36f), 44f);
                    btn.label.text = string.IsNullOrWhiteSpace(_topics[i].tabLabel)
                        ? $"主题 {i + 1}"
                        : _topics[i].tabLabel;
                }
            }
        }

        void UpdateFollowVisuals()
        {
            if (_followButton != null)
            {
                if (_followButton.label)
                    _followButton.label.text = _followHead ? "视角跟随：开" : "视角跟随：关";
                _followButton.SetStyle(_followHead ? KaogongButtonStyle.Primary : KaogongButtonStyle.Tab);
                _followButton.SetSelected(_followHead);
            }

            if (_modeBadgeText)
            {
                _modeBadgeText.text = _followHead
                    ? "当前状态：视角跟随开启（转头自动随行）"
                    : "当前状态：空间固定（可自由环顾训练房）";
                _modeBadgeText.color = _followHead ? KaogongTheme.JadeAccent : KaogongTheme.GoldInlay;
            }
        }

        void UpdatePlayPauseLabel()
        {
            if (_playPauseButton?.label)
                _playPauseButton.label.text = _videoUserPaused ? "继续播放" : "暂停演示";
        }

        void UpdateVideoProgressVisual()
        {
            if (!_videoPlayer || !_videoPlayer.clip)
                return;

            double len = _videoPlayer.length > 0.01 ? _videoPlayer.length : _videoPlayer.clip.length;
            double cur = Math.Max(0.0, _videoPlayer.time);
            float norm = len > 0.01 ? Mathf.Clamp01((float)(cur / len)) : 0f;
            SetProgressFill(norm);

            if (_videoPlaceholderText && _videoPlaceholderText.gameObject.activeSelf &&
                (_videoPlayer.frame > 0 || (_videoPlayer.isPlaying && cur > 0.02)))
            {
                _videoPlaceholderText.gameObject.SetActive(false);
            }

            if (_videoStatusText)
            {
                string caption = CurrentTopic != null && !string.IsNullOrWhiteSpace(CurrentTopic.videoCaption)
                    ? CurrentTopic.videoCaption
                    : "实机录屏循环演示";
                string stateTag = _videoUserPaused ? "已暂停" : caption;
                _videoStatusText.text = $"{stateTag} · {FormatTime(cur)} / {FormatTime(len)}";
            }
        }

        void SetProgressFill(float normalized)
        {
            if (!_videoProgressFill) return;
            float clamped = Mathf.Clamp01(normalized);
            _videoProgressFill.anchorMax = new Vector2(Mathf.Lerp(0.01f, 1f, clamped), 0.88f);
        }

        void UpdateHeadFollow(float unscaledDt)
        {
            if (!_followHead || !_panelRoot) return;
            var head = ResolveHeadTransform();
            if (!head) return;

            float headYaw = ExtractFlatYaw(head.forward);
            if (!_followPoseInitialized)
            {
                _followAnchorYaw = headYaw;
                _followPoseInitialized = true;
            }

            float yawDelta = Mathf.DeltaAngle(_followAnchorYaw, headYaw);
            if (Mathf.Abs(yawDelta) > _followDeadzoneDegrees)
            {
                float excess = Mathf.Sign(yawDelta) * (Mathf.Abs(yawDelta) - _followDeadzoneDegrees);
                _followAnchorYaw = Mathf.Repeat(_followAnchorYaw + excess + 360f, 360f);
            }

            Vector3 targetDir = Quaternion.Euler(0f, _followAnchorYaw, 0f) * Vector3.forward;
            Vector3 targetPos = head.position + targetDir * _followDistance - Vector3.up * _followLowerMeters;
            Vector3 look = targetPos - head.position;
            Quaternion targetRot = look.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(look.normalized, Vector3.up)
                : Quaternion.identity;

            float dt = Mathf.Clamp(unscaledDt, 0f, 0.25f);
            float t = 1f - Mathf.Exp(-_followLerpSpeed * dt);
            Vector3 nextPos = Vector3.Lerp(_panelRoot.position, targetPos, t);
            Quaternion nextRot = Quaternion.Slerp(_panelRoot.rotation, targetRot, t);
            SetPanelPose(new Pose(nextPos, nextRot));
        }

        void CaptureCurrentYawFromHead()
        {
            var head = ResolveHeadTransform();
            if (!head || !_panelRoot) return;
            Vector3 toPanel = _panelRoot.position - head.position;
            toPanel.y = 0f;
            _followAnchorYaw = toPanel.sqrMagnitude > 0.001f
                ? ExtractFlatYaw(toPanel.normalized)
                : ExtractFlatYaw(head.forward);
            _followPoseInitialized = true;
        }

        Transform ResolveHeadTransform()
        {
            if (_headOverride) return _headOverride;
            if (Camera.main) return Camera.main.transform;
            var rpg = LinearRpgController.ActiveInstance;
            if (rpg && rpg.locomotion && rpg.locomotion.head)
                return rpg.locomotion.head;
            return null;
        }

        int FindTopicIndex(string topicId)
        {
            if (string.IsNullOrWhiteSpace(topicId)) return -1;
            string needle = topicId.Trim();
            for (int i = 0; i < _topics.Count; i++)
            {
                if (string.Equals(_topics[i]?.topicId, needle, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        static float ExtractFlatYaw(Vector3 forward)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) return 0f;
            forward.Normalize();
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        static string FormatTime(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0.0)
                return "00:00";
            int total = Mathf.FloorToInt((float)seconds);
            return $"{total / 60:D2}:{total % 60:D2}";
        }
    }
}
