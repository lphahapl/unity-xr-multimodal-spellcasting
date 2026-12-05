using System;
using NarutoVR.SealCombat.Events;
using UnityEngine;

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

        public VistaPhase Phase { get; private set; } = VistaPhase.Ground;
        public bool IsInVista => Phase != VistaPhase.Ground;
        public int ActivePresetIndex { get; private set; }
        public float ManualYawOffset { get; private set; }
        public float ManualPitchOffset { get; private set; }
        public float CurtainAlpha { get; private set; }
        public float FilterStrength { get; private set; }
        public float ExitHoldProgress { get; private set; }

        public event Action<int> PresetChanged;
        public event Action<bool> VistaStateChanged;

        protected override string InteractionVerb => "VistaEntered";

        protected override void OnDisable()
        {
            AbortVistaImmediate();
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            AbortVistaImmediate();
            base.OnDestroy();
        }

        void Update()
        {
            UpdateOpticalRay();
            if (!IsInVista) return;

            var hand = activePlayer ? activePlayer.Input.LatestHand : default;
            TickVista(hand, Time.unscaledTimeAsDouble, Time.unscaledDeltaTime);
        }

        public override string GetHoverPrompt(in InteractionContext context)
        {
            if (IsInVista) return "正在高空观景中";
            if (config && config.presets != null && config.presets.Length > 0)
            {
                int index = Mathf.Clamp(ActivePresetIndex, 0, config.presets.Length - 1);
                string label = string.IsNullOrWhiteSpace(config.presets[index].label)
                    ? $"机位 {index + 1}"
                    : config.presets[index].label;
                return $"俯身观镜：启览「{label}」";
            }
            return base.GetHoverPrompt(context);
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
                    float speed = Mathf.Max(1f, config.manualDragSpeedDegPerMeter);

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
