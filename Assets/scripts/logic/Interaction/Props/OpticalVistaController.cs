using System;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.UI;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.Rpg
{
    public enum VistaPhase
    {
        Ground = 0,
        EnteringFadeOut = 1,
        Active = 2,
        SwitchingFadeOut = 3,
        ExitingFadeOut = 4
    }

    /// <summary>
    /// 墨经三镜折光高空观景控制器：
    /// 1) 不改动结印系统，直接读取 PlayerHandObservation 现成信号（捏合换机位、握拳平移转向、松掌退出）；
    /// 2) 通过 PassengerTransit 锁定地面行走与施法，使用 0.25s 帘黑切换机位并渲染铜鉴光圈；
    /// 3) 驱动 Z 字形三镜光路 LineRenderer 直观展示采集镜 -> 中继镜 -> 目镜反射路径。
    /// </summary>
    public sealed class OpticalVistaController : InteractableBase
    {
        [Header("四、折光观景配置与部件")]
        [InspectorName("折光观景配置 SO")] public OpticalVistaConfigSO config;
        [InspectorName("关联窥天铜鉴台")] public SightingScopeInteractable scope;
        [InspectorName("顶镜光路锚点（Collector）")] public Transform collectorLightAnchor;
        [InspectorName("中继镜光路锚点（Relay）")] public Transform relayLightAnchor;
        [InspectorName("目镜光路锚点（Eyepiece）")] public Transform eyepieceLightAnchor;
        [InspectorName("视野帘黑与滤镜（可选）")] public OpticalVistaCurtain curtain;
        [InspectorName("光路可视化线段（可选）")] public LineRenderer opticalRayLine;

        [Header("五、目镜提示与观景操作指引")]
        [InspectorName("中文字体（可选，缺省自动加载 NotoSansCJKsc）")] public Font uiFont;
        [InspectorName("启用目镜世界空间交互提示")] public bool showEyepieceWorldPrompt = true;
        [InspectorName("目镜提示可见距离（米）"), Min(1f)] public float eyepiecePromptShowDistance = 8.0f;
        [InspectorName("目镜提示标题")] public string eyepiecePromptTitle = "【折光目镜】";
        [InspectorName("目镜提示正文")] public string eyepiecePromptBody = "手腕射线点击 / 靠近捏合进入高空观景";
        [InspectorName("启用观景模式操作指引 HUD")] public bool showVistaControlGuide = true;

        LinearRpgController activePlayer;
        Vector3 savedRigPosition;
        Quaternion savedRigRotation = Quaternion.identity;

        float fadeTimer;
        bool relocatedAtPeak;
        int pendingPresetIndex;
        float exitHoldSeconds;
        bool wasPinchDown;
        bool wasFistHeld;
        Vector3 lastFistHandPos;
        double nextPinchAllowedAt = double.NegativeInfinity;
        double fistLockoutUntil = double.NegativeInfinity;
        bool pinchArmedClean;
        double pinchDownAt;
        Vector3 pinchDownPos;
        float beamPulseRemaining;

        GameObject eyepiecePromptCanvasGo;
        Text eyepiecePromptLabel;
        GameObject vistaGuideCanvasGo;
        Text vistaGuideLabel;

        public VistaPhase Phase { get; private set; } = VistaPhase.Ground;
        public bool IsInVista => Phase != VistaPhase.Ground;
        public int ActivePresetIndex { get; private set; }
        public float ManualYawOffset { get; private set; }
        public float ManualPitchOffset { get; private set; }
        public float CurtainAlpha { get; private set; }
        public float FilterStrength { get; private set; }
        public float ExitHoldProgress { get; private set; }
        public bool IsEyepiecePromptVisible => eyepiecePromptCanvasGo && eyepiecePromptCanvasGo.activeSelf;
        public bool IsVistaGuideVisible => vistaGuideCanvasGo && vistaGuideCanvasGo.activeSelf;
        public string CurrentVistaGuideText => vistaGuideLabel ? vistaGuideLabel.text : string.Empty;

        public event Action<int> PresetChanged;
        public event Action<bool> VistaStateChanged;

        protected override string InteractionVerb => "VistaEntered";

        protected override void OnDisable()
        {
            AbortVistaImmediate();
            SetEyepiecePromptActive(false);
            SetVistaGuideActive(false);
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            AbortVistaImmediate();
            DisposePromptAndGuideUi();
            base.OnDestroy();
        }

        void Update()
        {
            UpdateOpticalRay();
            UpdateEyepieceWorldPrompt();
            if (!IsInVista) return;

            var hand = activePlayer ? activePlayer.Input.LatestHand : default;
            TickVista(hand, Time.unscaledTimeAsDouble, Time.unscaledDeltaTime);
        }

        public override string GetHoverPrompt(in InteractionContext context)
        {
            if (IsInVista) return "正在高空观景中（捏合切机位｜握拳调视角｜张掌退出）";
            if (config && config.presets != null && config.presets.Length > 0)
            {
                int index = Mathf.Clamp(ActivePresetIndex, 0, config.presets.Length - 1);
                string label = string.IsNullOrWhiteSpace(config.presets[index].label)
                    ? $"机位 {index + 1}"
                    : config.presets[index].label;
                return $"【折光目镜】捏合 / 点击进入高空观景 · 启览「{label}」";
            }
            return "【折光目镜】捏合 / 点击进入高空观景";
        }

        protected override bool CanInteractCore(in InteractionContext context, out string reason)
        {
            if (IsInVista)
            {
                reason = "正在折光观景中";
                return false;
            }
            if (!config || config.presets == null || config.presets.Length == 0)
            {
                reason = "折光观景缺少有效预设配置";
                return false;
            }
            var player = ResolvePlayer(context);
            if (!player || !player.locomotion || !player.locomotion.rigRoot)
            {
                reason = "缺少玩家移动根节点，无法进入高空观景";
                return false;
            }
            if (player.Input.PassengerTransitActive)
            {
                reason = "当前正处于其他移动或乘载过渡中";
                return false;
            }
            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            if (!config || config.presets == null || config.presets.Length == 0)
                return false;

            var player = ResolvePlayer(context);
            if (!player || !player.locomotion || !player.locomotion.rigRoot)
                return false;
            if (!player.Input.TryBeginPassengerTransit(this))
                return false;

            activePlayer = player;
            Transform rigRoot = player.locomotion.rigRoot;
            savedRigPosition = rigRoot.position;
            savedRigRotation = rigRoot.rotation;

            ActivePresetIndex = Mathf.Clamp(ActivePresetIndex, 0, config.presets.Length - 1);
            ManualYawOffset = 0f;
            ManualPitchOffset = 0f;
            ExitHoldProgress = 0f;
            exitHoldSeconds = 0f;
            wasPinchDown = false;
            wasFistHeld = false;
            fistLockoutUntil = double.NegativeInfinity;
            pinchArmedClean = false;
            pinchDownAt = 0.0;
            pinchDownPos = Vector3.zero;
            nextPinchAllowedAt = double.NegativeInfinity;

            EnsureCurtain(player);
            EnsureOpticalRay();
            SetEyepiecePromptActive(false);
            EnsureVistaGuideHud(player);
            SetVistaGuideActive(false);

            Phase = VistaPhase.EnteringFadeOut;
            fadeTimer = 0f;
            relocatedAtPeak = false;
            CurtainAlpha = 0f;
            FilterStrength = 0f;
            curtain?.SetWeights(CurtainAlpha, FilterStrength);
            beamPulseRemaining = 0.45f;
            UpdateOpticalRay();
            VistaStateChanged?.Invoke(true);
            return true;
        }

        /// <summary>主动请求切换预设机位（触发半程帘黑）。</summary>
        public bool SelectPreset(int index)
        {
            if (!IsInVista || !config || config.presets == null || config.presets.Length == 0)
                return false;
            if (Phase == VistaPhase.ExitingFadeOut)
                return false;

            BeginPresetSwitch(((index % config.presets.Length) + config.presets.Length) % config.presets.Length);
            return true;
        }

        /// <summary>主动请求退出高空观景并回到地面原点。</summary>
        public bool RequestExitVista()
        {
            if (!IsInVista || Phase == VistaPhase.ExitingFadeOut)
                return false;

            Phase = VistaPhase.ExitingFadeOut;
            fadeTimer = 0f;
            relocatedAtPeak = false;
            ExitHoldProgress = 0f;
            exitHoldSeconds = 0f;
            return true;
        }

        /// <summary>推进观景过渡、帘黑权重、光路脉冲及零侵入 PICO 手势；供 Update 与测试确定性调用。</summary>
        public void TickVista(PlayerHandObservation hand, double now, float deltaTime)
        {
            float dt = Mathf.Max(0f, deltaTime);
            if (beamPulseRemaining > 0f)
            {
                beamPulseRemaining = Mathf.Max(0f, beamPulseRemaining - dt);
                UpdateOpticalRay();
            }

            if (!IsInVista) return;

            float halfSec = config ? Mathf.Max(0.05f, config.blackoutHalfSeconds) : 0.25f;
            float targetFilter = config ? Mathf.Clamp01(config.filterStrength) : 0.85f;

            switch (Phase)
            {
                case VistaPhase.EnteringFadeOut:
                    StepTwoStageCurtain(dt, halfSec, () =>
                    {
                        ApplyPresetRigAndScope(ActivePresetIndex);
                        FilterStrength = targetFilter;
                        PresetChanged?.Invoke(ActivePresetIndex);
                    }, () =>
                    {
                        CurtainAlpha = 0f;
                        FilterStrength = targetFilter;
                        Phase = VistaPhase.Active;
                    });
                    break;

                case VistaPhase.SwitchingFadeOut:
                    StepTwoStageCurtain(dt, halfSec, () =>
                    {
                        ActivePresetIndex = pendingPresetIndex;
                        ManualYawOffset = 0f;
                        ManualPitchOffset = 0f;
                        ApplyPresetRigAndScope(ActivePresetIndex);
                        FilterStrength = targetFilter;
                        PresetChanged?.Invoke(ActivePresetIndex);
                    }, () =>
                    {
                        CurtainAlpha = 0f;
                        FilterStrength = targetFilter;
                        Phase = VistaPhase.Active;
                    });
                    break;

                case VistaPhase.ExitingFadeOut:
                    StepTwoStageCurtain(dt, halfSec, () =>
                    {
                        RestoreGroundRigPose();
                        FilterStrength = 0f;
                    }, FinishExitVista);
                    break;

                case VistaPhase.Active:
                    CurtainAlpha = 0f;
                    FilterStrength = targetFilter;
                    ProcessVistaGestures(hand, now, dt);
                    break;
            }

            curtain?.SetWeights(CurtainAlpha, FilterStrength);
            RefreshVistaGuideHud();
        }

        /// <summary>立即完成当前进行中的帘黑过渡，便于测试在无多帧等待下验证状态切换。</summary>
        public void InstantCompleteForTest()
        {
            if (!IsInVista) return;
            float halfSec = config ? Mathf.Max(0.05f, config.blackoutHalfSeconds) : 0.25f;
            if (!relocatedAtPeak)
                TickVista(default, Time.unscaledTimeAsDouble, halfSec);
            if (IsInVista)
                TickVista(default, Time.unscaledTimeAsDouble, halfSec);
        }

        /// <summary>更新 3 段 Z 字形光路 LineRenderer（顶镜 Collector -> 中继镜 Relay -> 目镜 Eyepiece）。</summary>
        public void UpdateOpticalRay()
        {
            if (!opticalRayLine) return;

            Transform c = collectorLightAnchor ? collectorLightAnchor : (scope ? scope.collectorMirror : null);
            Transform r = relayLightAnchor ? relayLightAnchor : (scope ? scope.azimuthYoke : null);
            Transform e = eyepieceLightAnchor ? eyepieceLightAnchor : (scope ? scope.barrel : null);

            if (!c || !r || !e)
            {
                opticalRayLine.enabled = false;
                return;
            }

            opticalRayLine.enabled = true;
            opticalRayLine.useWorldSpace = true;
            opticalRayLine.positionCount = 3;
            opticalRayLine.SetPosition(0, c.position);
            opticalRayLine.SetPosition(1, r.position);
            opticalRayLine.SetPosition(2, e.position);

            float pulse = beamPulseRemaining > 0f ? 1f + 0.8f * (beamPulseRemaining / 0.45f) : 1f;
            opticalRayLine.widthMultiplier = 0.012f * pulse;
        }

        protected override bool PlayInteractionAudio(in InteractionContext context, bool succeeded)
        {
            if (config && config.audioProfile && PlayClipFromProfile(config.audioProfile, succeeded))
                return true;
            return base.PlayInteractionAudio(context, succeeded);
        }

        void StepTwoStageCurtain(float dt, float halfSec, Action onPeak, Action onFinished)
        {
            if (!relocatedAtPeak)
            {
                fadeTimer += dt;
                CurtainAlpha = Mathf.Clamp01(fadeTimer / halfSec);
                if (fadeTimer >= halfSec)
                {
                    relocatedAtPeak = true;
                    fadeTimer = 0f;
                    onPeak?.Invoke();
                }
            }
            else
            {
                fadeTimer += dt;
                CurtainAlpha = 1f - Mathf.Clamp01(fadeTimer / halfSec);
                if (fadeTimer >= halfSec)
                    onFinished?.Invoke();
            }
        }

        void ProcessVistaGestures(in PlayerHandObservation hand, double now, float dt)
        {
            // 1) Fist lockout vs clean PinchDown -> clean release preset cycle
            bool fistHeld = hand.rightClosed || hand.leftClosed;
            if (fistHeld)
            {
                fistLockoutUntil = now + 0.35;
                pinchArmedClean = false;
                wasPinchDown = false;
            }
            else
            {
                bool pinchNow = hand.PinchDown(.040f);
                bool pinchReleased = hand.PinchUp(.048f) || (!hand.PinchDown(.042f) && hand.pinchValid);

                if (!wasPinchDown && pinchNow && now >= fistLockoutUntil)
                {
                    pinchArmedClean = true;
                    pinchDownAt = now;
                    pinchDownPos = PlayerHandObservation.Finite(hand.rightTip) ? hand.rightTip : Vector3.zero;
                }

                if (!hand.pinchValid ||
                    (pinchNow && PlayerHandObservation.Finite(hand.rightTip) && pinchDownPos != Vector3.zero &&
                     Vector3.Distance(hand.rightTip, pinchDownPos) > 0.06f))
                {
                    pinchArmedClean = false;
                }

                bool triggerSwitch = !hand.PinchDown(.042f) && wasPinchDown && pinchArmedClean &&
                    now >= fistLockoutUntil && (now - pinchDownAt) <= 0.45 && now >= nextPinchAllowedAt;

                if (pinchNow)
                    wasPinchDown = true;
                else if (pinchReleased || !hand.pinchValid)
                    wasPinchDown = false;

                if (triggerSwitch && config && config.presets != null && config.presets.Length > 1)
                {
                    pinchArmedClean = false;
                    wasPinchDown = false;
                    nextPinchAllowedAt = now + Mathf.Max(0f, config.pinchCooldownSeconds);
                    BeginPresetSwitch((ActivePresetIndex + 1) % config.presets.Length);
                    PlayVistaSwitchClick();
                    ExitHoldProgress = 0f;
                    exitHoldSeconds = 0f;
                    return;
                }

                if (!hand.PinchDown(.042f))
                    pinchArmedClean = false;
            }

            // 2) Fist drag -> steer manual yaw / pitch without locking HMD look
            if (fistHeld && TryResolveFistPosition(hand, out Vector3 fistPos))
            {
                if (!wasFistHeld)
                {
                    wasFistHeld = true;
                    lastFistHandPos = fistPos;
                }
                else if (activePlayer && activePlayer.locomotion && activePlayer.locomotion.rigRoot && config)
                {
                    Transform basis = activePlayer.locomotion.head
                        ? activePlayer.locomotion.head
                        : activePlayer.locomotion.rigRoot;
                    Vector3 delta = fistPos - lastFistHandPos;
                    lastFistHandPos = fistPos;

                    float horiz = Vector3.Dot(delta, basis.right);
                    float vert = delta.y;
                    float speed = Mathf.Max(1f, config.manualDragSpeedDegPerMeter * GameSettingsService.VistaTurnSensitivity);

                    ManualYawOffset = Mathf.Clamp(ManualYawOffset + horiz * speed, -config.manualYawLimit, config.manualYawLimit);
                    ManualPitchOffset = Mathf.Clamp(ManualPitchOffset + vert * speed, -config.manualPitchLimit, config.manualPitchLimit);
                    ApplyPresetRigAndScope(ActivePresetIndex);
                }
            }
            else
            {
                wasFistHeld = false;
            }

            // 3) Open right palm hold -> exit vista
            if (hand.rightOpen && !fistHeld && !hand.PinchDown(.045f))
            {
                float holdReq = config ? Mathf.Max(0.05f, config.exitOpenPalmHoldSeconds) : 0.55f;
                exitHoldSeconds += dt;
                ExitHoldProgress = Mathf.Clamp01(exitHoldSeconds / holdReq);
                if (exitHoldSeconds >= holdReq)
                    RequestExitVista();
            }
            else
            {
                exitHoldSeconds = 0f;
                ExitHoldProgress = 0f;
            }
        }

        void BeginPresetSwitch(int targetIndex)
        {
            pendingPresetIndex = targetIndex;
            Phase = VistaPhase.SwitchingFadeOut;
            fadeTimer = 0f;
            relocatedAtPeak = false;
            wasPinchDown = false;
            wasFistHeld = false;
            pinchArmedClean = false;
            beamPulseRemaining = 0.45f;
            if (scope && config && config.presets != null && targetIndex >= 0 && targetIndex < config.presets.Length)
            {
                var preset = config.presets[targetIndex];
                scope.SetTargetAngles(preset.scopeYawDegrees, preset.scopePitchDegrees);
            }
        }

        void ApplyPresetRigAndScope(int index)
        {
            if (!config || config.presets == null || index < 0 || index >= config.presets.Length)
                return;

            var preset = config.presets[index];
            if (activePlayer && activePlayer.locomotion && activePlayer.locomotion.rigRoot)
            {
                Transform rigRoot = activePlayer.locomotion.rigRoot;
                Vector3 pitchOffset = Vector3.up * (ManualPitchOffset * 0.04f);
                rigRoot.position = preset.rigWorldPosition + pitchOffset;
                rigRoot.rotation = Quaternion.Euler(0f, preset.rigBaseYawDegrees + ManualYawOffset, 0f);
            }

            if (scope)
            {
                scope.SetTargetAngles(preset.scopeYawDegrees + ManualYawOffset, preset.scopePitchDegrees + ManualPitchOffset);
                scope.TickScope(10f);
            }
            UpdateOpticalRay();
        }

        void RestoreGroundRigPose()
        {
            if (activePlayer && activePlayer.locomotion && activePlayer.locomotion.rigRoot)
                activePlayer.locomotion.rigRoot.SetPositionAndRotation(savedRigPosition, savedRigRotation);
        }

        void FinishExitVista()
        {
            CurtainAlpha = 0f;
            FilterStrength = 0f;
            ExitHoldProgress = 0f;
            exitHoldSeconds = 0f;
            Phase = VistaPhase.Ground;
            curtain?.SetWeights(0f, 0f);
            SetVistaGuideActive(false);

            var player = activePlayer;
            activePlayer = null;
            if (player)
            {
                player.Input.EndPassengerTransit(this);
                if (config && config.completionFlowNode)
                    player.MarkFlowCompleted(config.completionFlowNode);
            }

            string flowId = config && config.completionFlowNode ? config.completionFlowNode.EffectiveId : null;
            WorldTriggerEvents.Publish(this, "VistaCompleted", flowId);
            VistaStateChanged?.Invoke(false);
        }

        void AbortVistaImmediate()
        {
            if (!IsInVista) return;
            RestoreGroundRigPose();
            CurtainAlpha = 0f;
            FilterStrength = 0f;
            ExitHoldProgress = 0f;
            exitHoldSeconds = 0f;
            Phase = VistaPhase.Ground;
            curtain?.Clear();
            SetVistaGuideActive(false);

            var player = activePlayer;
            activePlayer = null;
            if (player)
                player.Input.EndPassengerTransit(this);
            VistaStateChanged?.Invoke(false);
        }

        void EnsureCurtain(LinearRpgController player)
        {
            Camera headCam = player && player.locomotion && player.locomotion.head
                ? player.locomotion.head.GetComponent<Camera>()
                : null;

            if (!curtain && player)
                curtain = player.GetComponent<OpticalVistaCurtain>() ?? player.gameObject.AddComponent<OpticalVistaCurtain>();

            if (curtain)
            {
                if (config && config.overlayMaterial)
                    curtain.SetMaterial(config.overlayMaterial);
                if (headCam)
                    curtain.BindCamera(headCam, config ? config.overlayMaterial : null);
            }
        }

        void EnsureOpticalRay()
        {
            if (!opticalRayLine)
                opticalRayLine = GetComponent<LineRenderer>();
            if (opticalRayLine && config && config.lightBeamMaterial)
                opticalRayLine.sharedMaterial = config.lightBeamMaterial;
        }

        void PlayVistaSwitchClick()
        {
            var profile = config && config.audioProfile ? config.audioProfile : audioProfile;
            if (profile) PlayClipFromProfile(profile, true);
        }

        Font ResolveUiFont()
        {
            if (uiFont) return uiFont;
            uiFont = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
            if (!uiFont) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return uiFont;
        }

        void UpdateEyepieceWorldPrompt()
        {
            if (!showEyepieceWorldPrompt || IsInVista)
            {
                SetEyepiecePromptActive(false);
                return;
            }

            Transform anchor = eyepieceLightAnchor ? eyepieceLightAnchor : (scope && scope.barrel ? scope.barrel : interactionAnchor);
            if (!anchor)
            {
                SetEyepiecePromptActive(false);
                return;
            }

            var player = ResolvePlayer(defaultPlayer);
            Transform viewer = player && player.locomotion && player.locomotion.head
                ? player.locomotion.head
                : (Camera.main ? Camera.main.transform : null);

            if (viewer)
            {
                float dist = Vector3.Distance(viewer.position, anchor.position);
                if (dist > eyepiecePromptShowDistance)
                {
                    SetEyepiecePromptActive(false);
                    return;
                }
            }

            EnsureEyepiecePromptCanvas(anchor);
            if (!eyepiecePromptCanvasGo) return;

            eyepiecePromptCanvasGo.transform.position = anchor.position + Vector3.up * 0.28f;
            if (viewer)
            {
                Vector3 toViewer = viewer.position - eyepiecePromptCanvasGo.transform.position;
                toViewer.y = 0f;
                if (toViewer.sqrMagnitude > 0.001f)
                    eyepiecePromptCanvasGo.transform.rotation = Quaternion.LookRotation(-toViewer.normalized, Vector3.up);
            }

            if (eyepiecePromptLabel)
                eyepiecePromptLabel.text = $"{eyepiecePromptTitle}\n{eyepiecePromptBody}";
            SetEyepiecePromptActive(true);
        }

        void EnsureEyepiecePromptCanvas(Transform anchor)
        {
            if (eyepiecePromptCanvasGo) return;

            eyepiecePromptCanvasGo = new GameObject("折光目镜·世界交互提示");
            eyepiecePromptCanvasGo.transform.SetParent(transform, false);
            eyepiecePromptCanvasGo.transform.position = anchor.position + Vector3.up * 0.28f;
            eyepiecePromptCanvasGo.transform.localScale = Vector3.one * 0.00105f;

            var canvas = eyepiecePromptCanvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 40;
            var rt = canvas.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(540f, 132f);

            var bgGo = new GameObject("PanelBg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(eyepiecePromptCanvasGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = new Color(0.08f, 0.07f, 0.06f, 0.80f);
            bgImg.raycastTarget = false;

            var outline = bgGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.85f, 0.70f, 0.36f, 0.90f);
            outline.effectDistance = new Vector2(2f, -2f);

            var textGo = new GameObject("PromptText", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(bgGo.transform, false);
            var textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(18f, 10f);
            textRt.offsetMax = new Vector2(-18f, -10f);

            eyepiecePromptLabel = textGo.GetComponent<Text>();
            eyepiecePromptLabel.font = ResolveUiFont();
            eyepiecePromptLabel.fontSize = 28;
            eyepiecePromptLabel.lineSpacing = 1.18f;
            eyepiecePromptLabel.alignment = TextAnchor.MiddleCenter;
            eyepiecePromptLabel.color = new Color(0.99f, 0.95f, 0.82f, 1f);
            eyepiecePromptLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            eyepiecePromptLabel.verticalOverflow = VerticalWrapMode.Overflow;
            eyepiecePromptLabel.raycastTarget = false;
            eyepiecePromptLabel.text = $"{eyepiecePromptTitle}\n{eyepiecePromptBody}";
        }

        void EnsureVistaGuideHud(LinearRpgController player)
        {
            if (!showVistaControlGuide) return;
            Transform head = player && player.locomotion && player.locomotion.head
                ? player.locomotion.head
                : (Camera.main ? Camera.main.transform : null);
            if (!head) return;

            if (vistaGuideCanvasGo)
            {
                if (vistaGuideCanvasGo.transform.parent != head)
                    vistaGuideCanvasGo.transform.SetParent(head, false);
                return;
            }

            vistaGuideCanvasGo = new GameObject("折光观景·操作指引HUD");
            vistaGuideCanvasGo.transform.SetParent(head, false);
            vistaGuideCanvasGo.transform.localPosition = new Vector3(0.32f, 0.23f, 0.98f);
            vistaGuideCanvasGo.transform.localRotation = Quaternion.Euler(-6f, 14f, 0f);
            vistaGuideCanvasGo.transform.localScale = Vector3.one * 0.00058f;

            var canvas = vistaGuideCanvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 120;
            var rt = canvas.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(760f, 175f);

            var bgGo = new GameObject("GuideBg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(vistaGuideCanvasGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = new Color(0.06f, 0.06f, 0.05f, 0.78f);
            bgImg.raycastTarget = false;

            var outline = bgGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.88f, 0.72f, 0.36f, 0.88f);
            outline.effectDistance = new Vector2(2f, -2f);

            var textGo = new GameObject("GuideText", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(bgGo.transform, false);
            var textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(22f, 12f);
            textRt.offsetMax = new Vector2(-22f, -12f);

            vistaGuideLabel = textGo.GetComponent<Text>();
            vistaGuideLabel.font = ResolveUiFont();
            vistaGuideLabel.fontSize = 27;
            vistaGuideLabel.lineSpacing = 1.24f;
            vistaGuideLabel.alignment = TextAnchor.MiddleCenter;
            vistaGuideLabel.color = new Color(0.98f, 0.94f, 0.84f, 1f);
            vistaGuideLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            vistaGuideLabel.verticalOverflow = VerticalWrapMode.Overflow;
            vistaGuideLabel.raycastTarget = false;
        }

        void RefreshVistaGuideHud()
        {
            if (!showVistaControlGuide || Phase != VistaPhase.Active)
            {
                SetVistaGuideActive(false);
                return;
            }

            EnsureVistaGuideHud(activePlayer);
            if (!vistaGuideCanvasGo || !vistaGuideLabel) return;

            int count = config && config.presets != null ? config.presets.Length : 0;
            string presetLabel = count > 0
                ? (string.IsNullOrWhiteSpace(config.presets[Mathf.Clamp(ActivePresetIndex, 0, count - 1)].label)
                    ? $"机位 {ActivePresetIndex + 1}"
                    : config.presets[Mathf.Clamp(ActivePresetIndex, 0, count - 1)].label)
                : "高空观景";

            string statusLine = ExitHoldProgress > 0.05f
                ? $"正在退出观景… {Mathf.RoundToInt(ExitHoldProgress * 100f)}%"
                : "捏合轻点：切换机位  ｜  握拳拖动：微调视角  ｜  张开右掌保持：退出观景";

            vistaGuideLabel.text = count > 0
                ? $"【三镜折光观景】 当前机位：「{presetLabel}」（{ActivePresetIndex + 1}/{count}）\n{statusLine}"
                : $"【三镜折光观景】\n{statusLine}";
            SetVistaGuideActive(true);
        }

        void SetEyepiecePromptActive(bool active)
        {
            if (eyepiecePromptCanvasGo && eyepiecePromptCanvasGo.activeSelf != active)
                eyepiecePromptCanvasGo.SetActive(active);
        }

        void SetVistaGuideActive(bool active)
        {
            if (vistaGuideCanvasGo && vistaGuideCanvasGo.activeSelf != active)
                vistaGuideCanvasGo.SetActive(active);
        }

        void DisposePromptAndGuideUi()
        {
            if (eyepiecePromptCanvasGo)
            {
                if (Application.isPlaying) Destroy(eyepiecePromptCanvasGo);
                else DestroyImmediate(eyepiecePromptCanvasGo);
                eyepiecePromptCanvasGo = null;
                eyepiecePromptLabel = null;
            }
            if (vistaGuideCanvasGo)
            {
                if (Application.isPlaying) Destroy(vistaGuideCanvasGo);
                else DestroyImmediate(vistaGuideCanvasGo);
                vistaGuideCanvasGo = null;
                vistaGuideLabel = null;
            }
        }

        static bool TryResolveFistPosition(in PlayerHandObservation hand, out Vector3 position)
        {
            if (hand.rightClosed)
            {
                if (PlayerHandObservation.Finite(hand.rightWrist) && hand.rightWrist != Vector3.zero)
                { position = hand.rightWrist; return true; }
                if (PlayerHandObservation.Finite(hand.rightTip))
                { position = hand.rightTip; return true; }
            }
            if (hand.leftClosed && PlayerHandObservation.Finite(hand.leftWrist))
            {
                position = hand.leftWrist;
                return true;
            }
            position = Vector3.zero;
            return false;
        }
    }
}
