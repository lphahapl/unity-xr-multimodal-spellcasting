using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NarutoVR.LoreBook
{
    public enum LoreBookReadingState
    {
        OnLectern = 0,
        GazePromptVisible = 1,
        AttachingToPlayer = 2,
        ReadingAttached = 3,
        ReturningToLectern = 4
    }

    /// <summary>
    /// 典籍阅读会话控制器：
    /// 1) 玩家凝视书本/书页超过 N 秒（gazeTriggerSeconds）自动弹出“看书”按键；
    /// 2) 触发看书后将典籍平滑拉近至舒适阅读距并挂载为玩家（PlayerAnchor）子物体，实现跟手移动与低眩晕死区转头；
    /// 3) 调度左右手/桌面射线与近捏对左右半区 LoreBookPageGrabber 的抓页、>90° 吸附、中途松手自然回落；
    /// 4) 提供“放回 / 采样 / 预设 / 跟随 / 点翻回退”工具栏与手势采样联动。
    /// </summary>
    public sealed class LoreBookReadingSession : MonoBehaviour
    {
        [Header("一、模块绑定")]
        public LoreBookController book;
        public LoreBookHandInputBridge inputBridge;
        public LoreBookGestureRecorder recorder;
        public Transform playerRootOverride;
        public Transform headTransformOverride;
        [InspectorName("经案可调倾角转轴（可选）")]
        public Transform lecternTiltPivot;

        public LoreBookReadingState State { get; private set; } = LoreBookReadingState.OnLectern;
        public float GazeDwellSeconds { get; private set; }
        public float CurrentBookPitchTiltDeg { get; private set; } = 36f;
        public bool IsGazingBook { get; private set; }
        public bool IsGrabbingPage => isGrabbingPage;
        public string ActiveGrabMode => grabWasNear ? "NearPinch" : "DistanceRay";
        public string ActiveGrabHandLabel => activeHandIsLeft ? "Left" : "Right";
        public Transform PlayerAnchor => playerAnchor;

        private sealed class WorldButton
        {
            public string id;
            public GameObject root;
            public BoxCollider collider;
            public Image bg;
            public Text label;
            public Action onClick;
            public bool hovered;
        }

        private readonly List<WorldButton> buttons = new List<WorldButton>();
        private Transform gazePromptRoot;
        private Image gazeProgressFill;
        private WorldButton readButton;

        private Transform toolbarRoot;
        private WorldButton returnButton;
        private WorldButton sampleButton;
        private WorldButton presetButton;
        private WorldButton followButton;
        private WorldButton tapFallbackButton;

        private Transform homeParent;
        private Vector3 homeLocalPosition;
        private Quaternion homeLocalRotation;
        private Vector3 homeLocalScale;
        private bool homeSaved;

        private Transform playerAnchor;
        private float anchorYawDeg;
        private float transitionTimer;
        private Vector3 transStartWorldPos;
        private Quaternion transStartWorldRot;
        private bool interactionClaimed;
        private long interactionClaimId;

        private bool isGrabbingPage;
        private bool activeHandIsLeft;
        private LoreBookPageGrabber activeGrabber;
        private bool grabWasNear;
        private float grabStartLocalX;
        private float grabStartTime;
        private float activeGrabV;
        private float tapTriggerCooldown;
        private bool initialized;

        public void InitializeSession()
        {
            if (!book) book = GetComponent<LoreBookController>();
            if (!inputBridge) inputBridge = GetComponent<LoreBookHandInputBridge>();
            if (!recorder) recorder = GetComponent<LoreBookGestureRecorder>();
            if (!book) return;

            book.InitializeBook();
            if (!lecternTiltPivot && book.transform.parent && book.transform.parent.name == "LecternCradlePivot")
            {
                lecternTiltPivot = book.transform.parent;
            }
            LoreBookGestureConfigSO cfg = book.ActiveConfig;
            float minTilt = Mathf.Min(cfg.minBookPitchTiltDeg, cfg.maxBookPitchTiltDeg);
            float maxTilt = Mathf.Max(cfg.minBookPitchTiltDeg, cfg.maxBookPitchTiltDeg);
            CurrentBookPitchTiltDeg = Mathf.Clamp(cfg.readingPitchTiltDeg, minTilt, maxTilt);
            SaveHomePoseIfNeeded();
            BuildWorldSpaceControls();
            initialized = true;
            RefreshToolbarLabels();
            UpdateUiVisibility();
        }

        private void Start()
        {
            if (!initialized)
            {
                InitializeSession();
            }
        }

        private void Update()
        {
            StepSession(Time.deltaTime);
        }

        private void OnDisable()
        {
            ReleaseRpgClaim();
        }

        /// <summary>推进一帧凝视、拉近/放回插值、输入采样与翻页交互（可由单元测试直接驱动）。</summary>
        public void StepSession(float dt)
        {
            if (!initialized) InitializeSession();
            if (!book) return;

            float safeDt = Mathf.Clamp(dt, 0.0005f, 0.05f);
            LoreBookGestureConfigSO cfg = book.ActiveConfig;
            if (tapTriggerCooldown > 0f) tapTriggerCooldown -= safeDt;

            if (inputBridge)
            {
                inputBridge.SampleInputs(cfg, safeDt);
            }

            HandleDesktopShortcuts(cfg);

            Transform head = ResolveHead();
            UpdateGazeAndPrompt(head, cfg, safeDt);
            UpdateAttachmentTransition(head, cfg, safeDt);

            if (State == LoreBookReadingState.ReadingAttached)
            {
                UpdatePlayerAnchorFollow(head, cfg, safeDt);
            }
            else if (State == LoreBookReadingState.OnLectern || State == LoreBookReadingState.GazePromptVisible)
            {
                UpdateLecternGazeTilt(head, cfg, safeDt);
            }

            ProcessHandAndButtonInteraction(cfg, safeDt);
            UpdateToolbarLabels();

            if (recorder && recorder.IsRecording && inputBridge)
            {
                LoreBookHandSample active = GetPreferredSample();
                recorder.RecordFrame(
                    false,
                    "",
                    active.label,
                    active.raySource,
                    active.pinchSource,
                    active.pinchDistance,
                    active.systemPinch,
                    active.systemPressed,
                    isGrabbingPage,
                    isGrabbingPage ? ActiveGrabMode : "",
                    book.IsTurning ? book.ActiveTurnSide.ToString() : "",
                    book.CurrentTurnAngleDeg,
                    book.IsSnapArmed);
            }
        }

        /// <summary>可选激活“拿近看”：将书设为玩家锚点子物体并平滑拉近至舒适阅读位。</summary>
        public void EnterReadingMode()
        {
            if (!book) return;
            SaveHomePoseIfNeeded();
            Transform head = ResolveHead();
            EnsurePlayerAnchor(head, book.ActiveConfig);
            CurrentBookPitchTiltDeg = ComputeGazeTargetPitchTiltDeg(head, book.ActiveConfig);

            if (inputBridge && inputBridge.rpgController && inputBridge.rpgController.IsReady && !interactionClaimed)
            {
                interactionClaimed = inputBridge.rpgController.Input.TryAcquireInteraction(this, out interactionClaimId);
            }

            transStartWorldPos = book.transform.position;
            transStartWorldRot = book.transform.rotation;
            transitionTimer = 0f;

            // 将书挂载为玩家节点下 LoreBookPlayerAnchor 的子物体，真正跟手跟随
            book.transform.SetParent(playerAnchor, true);
            State = LoreBookReadingState.AttachingToPlayer;
            book.PlayOpenSound();

            if (book.ActiveConfig.autoRecordOnReadingStart && recorder && !recorder.IsRecording)
            {
                recorder.StartRecording(book.ActiveConfig);
            }

            UpdateUiVisibility();
        }

        /// <summary>放回典籍：还原原始父节点与经案位姿，并自动保存采样。</summary>
        public void ReturnToLectern()
        {
            if (!book) return;
            if (isGrabbingPage)
            {
                book.ReleaseTurn();
                isGrabbingPage = false;
                activeGrabber = null;
            }
            ReleaseRpgClaim();

            if (recorder && recorder.IsRecording)
            {
                recorder.StopAndSave();
            }

            if (homeSaved)
            {
                transStartWorldPos = book.transform.position;
                transStartWorldRot = book.transform.rotation;
                transitionTimer = 0f;
                book.transform.SetParent(homeParent, true);
                book.transform.localScale = homeLocalScale;
                State = LoreBookReadingState.ReturningToLectern;
            }
            else
            {
                State = LoreBookReadingState.OnLectern;
            }

            GazeDwellSeconds = 0f;
            book.PlayCloseSound();
            UpdateUiVisibility();
        }

        /// <summary>允许直接调用（或由头显注视+捏合触发）按当前凝视强制跳过等待立即测试。</summary>
        public void ForceSetGazeSeconds(float seconds)
        {
            GazeDwellSeconds = Mathf.Max(0f, seconds);
            if (State == LoreBookReadingState.OnLectern && GazeDwellSeconds >= book.ActiveConfig.gazeTriggerSeconds)
            {
                State = LoreBookReadingState.GazePromptVisible;
                UpdateUiVisibility();
            }
            else if (State == LoreBookReadingState.GazePromptVisible && GazeDwellSeconds < book.ActiveConfig.gazeTriggerSeconds * 0.5f)
            {
                State = LoreBookReadingState.OnLectern;
                UpdateUiVisibility();
            }
        }

        private void UpdateGazeAndPrompt(Transform head, LoreBookGestureConfigSO cfg, float dt)
        {
            if (State != LoreBookReadingState.OnLectern && State != LoreBookReadingState.GazePromptVisible)
            {
                IsGazingBook = false;
                return;
            }

            bool looking = false;
            if (head && book.GazeCollider)
            {
                Ray headRay = new Ray(head.position, head.forward);
                if (book.GazeCollider.Raycast(headRay, out _, cfg.gazeMaxDistance))
                {
                    looking = true;
                }
                else
                {
                    Vector3 toBook = book.transform.position - head.position;
                    float dist = toBook.magnitude;
                    if (dist > 0.05f && dist <= cfg.gazeMaxDistance)
                    {
                        float angle = Vector3.Angle(head.forward, toBook / dist);
                        if (angle <= cfg.gazeConeAngleDeg)
                        {
                            looking = true;
                        }
                    }
                }
            }

            IsGazingBook = looking;
            if (looking)
            {
                if (!isGrabbingPage && !book.IsTurning)
                {
                    GazeDwellSeconds = Mathf.Min(cfg.gazeTriggerSeconds + 0.5f, GazeDwellSeconds + dt);
                }
                if (State == LoreBookReadingState.OnLectern && GazeDwellSeconds >= cfg.gazeTriggerSeconds)
                {
                    State = LoreBookReadingState.GazePromptVisible;
                    UpdateUiVisibility();
                }
            }
            else
            {
                GazeDwellSeconds = Mathf.Max(0f, GazeDwellSeconds - dt * cfg.gazeDecayMultiplier);
                if (State == LoreBookReadingState.GazePromptVisible && GazeDwellSeconds <= 0.01f)
                {
                    State = LoreBookReadingState.OnLectern;
                    UpdateUiVisibility();
                }
            }

            if (gazeProgressFill)
            {
                float ratio = Mathf.Clamp01(GazeDwellSeconds / Mathf.Max(0.1f, cfg.gazeTriggerSeconds));
                gazeProgressFill.fillAmount = ratio;
                gazeProgressFill.transform.parent.gameObject.SetActive(
                    (State == LoreBookReadingState.OnLectern && ratio > 0.05f) ||
                    State == LoreBookReadingState.GazePromptVisible);
            }

            if (gazePromptRoot && head)
            {
                Vector3 dirToHead = head.position - gazePromptRoot.position;
                if (dirToHead.sqrMagnitude > 0.001f)
                {
                    gazePromptRoot.rotation = Quaternion.LookRotation(-dirToHead.normalized, Vector3.up);
                }
            }
        }

        /// <summary>根据玩家头部俯仰目光计算理想书本倾角，并限制在 [minBookPitchTiltDeg, maxBookPitchTiltDeg]。</summary>
        public float ComputeGazeTargetPitchTiltDeg(Transform head, LoreBookGestureConfigSO cfg)
        {
            float minTilt = Mathf.Min(cfg.minBookPitchTiltDeg, cfg.maxBookPitchTiltDeg);
            float maxTilt = Mathf.Max(cfg.minBookPitchTiltDeg, cfg.maxBookPitchTiltDeg);
            if (!cfg.enableGazeAdaptiveTilt || !head)
            {
                return Mathf.Clamp(cfg.readingPitchTiltDeg, minTilt, maxTilt);
            }

            float gazeDownDeg = Mathf.Asin(Mathf.Clamp(-head.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            float idealTilt = 90f - gazeDownDeg - cfg.gazeTiltErgonomicOffsetDeg;
            return Mathf.Clamp(idealTilt, minTilt, maxTilt);
        }

        private void UpdateLecternGazeTilt(Transform head, LoreBookGestureConfigSO cfg, float dt)
        {
            if (!lecternTiltPivot || !cfg.enableGazeAdaptiveTilt || !cfg.adaptTiltOnLectern || !head) return;
            if (isGrabbingPage || book.IsTurning) return;

            Vector3 flatFwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            Vector3 flatToBook = Vector3.ProjectOnPlane(book.transform.position - head.position, Vector3.up);
            float horizDist = flatToBook.magnitude;
            bool facingNearLectern = horizDist > 0.05f && horizDist <= 1.6f && flatFwd.sqrMagnitude > 0.001f &&
                                     Vector3.Dot(flatFwd.normalized, flatToBook / horizDist) >= 0.55f;
            if (!IsGazingBook && !facingNearLectern) return;

            float minTilt = Mathf.Min(cfg.minBookPitchTiltDeg, cfg.maxBookPitchTiltDeg);
            float maxTilt = Mathf.Min(Mathf.Max(cfg.minBookPitchTiltDeg, cfg.maxBookPitchTiltDeg), 62f);
            float target = Mathf.Clamp(ComputeGazeTargetPitchTiltDeg(head, cfg), minTilt, maxTilt);
            float blend = 1f - Mathf.Exp(-cfg.bookTiltSmoothSpeed * dt);
            CurrentBookPitchTiltDeg = Mathf.Lerp(CurrentBookPitchTiltDeg, target, blend);
            lecternTiltPivot.localRotation = Quaternion.Euler(-CurrentBookPitchTiltDeg, 0f, 0f);
        }

        private void UpdateAttachmentTransition(Transform head, LoreBookGestureConfigSO cfg, float dt)
        {
            float duration = Mathf.Max(0.08f, cfg.attachTransitionSeconds);

            if (State == LoreBookReadingState.AttachingToPlayer)
            {
                transitionTimer += dt;
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(transitionTimer / duration));
                UpdatePlayerAnchorFollow(head, cfg, dt);

                float targetTilt = ComputeGazeTargetPitchTiltDeg(head, cfg);
                CurrentBookPitchTiltDeg = Mathf.Lerp(CurrentBookPitchTiltDeg, targetTilt, 1f - Mathf.Exp(-cfg.bookTiltSmoothSpeed * dt));

                Vector3 targetWorldPos = playerAnchor.TransformPoint(Vector3.zero);
                Quaternion targetWorldRot = playerAnchor.rotation * Quaternion.Euler(-CurrentBookPitchTiltDeg, 0f, 0f);

                book.transform.position = Vector3.Lerp(transStartWorldPos, targetWorldPos, u);
                book.transform.rotation = Quaternion.Slerp(transStartWorldRot, targetWorldRot, u);

                if (u >= 0.999f)
                {
                    book.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(-CurrentBookPitchTiltDeg, 0f, 0f));
                    State = LoreBookReadingState.ReadingAttached;
                    UpdateUiVisibility();
                }
            }
            else if (State == LoreBookReadingState.ReturningToLectern)
            {
                transitionTimer += dt;
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(transitionTimer / duration));

                Vector3 targetWorldPos = homeParent ? homeParent.TransformPoint(homeLocalPosition) : homeLocalPosition;
                Quaternion targetWorldRot = homeParent ? homeParent.rotation * homeLocalRotation : homeLocalRotation;

                book.transform.position = Vector3.Lerp(transStartWorldPos, targetWorldPos, u);
                book.transform.rotation = Quaternion.Slerp(transStartWorldRot, targetWorldRot, u);

                if (u >= 0.999f)
                {
                    book.transform.SetLocalPositionAndRotation(homeLocalPosition, homeLocalRotation);
                    book.transform.localScale = homeLocalScale;
                    State = LoreBookReadingState.OnLectern;
                    UpdateUiVisibility();
                }
            }
        }

        private void UpdatePlayerAnchorFollow(Transform head, LoreBookGestureConfigSO cfg, float dt)
        {
            if (!playerAnchor || !head) return;

            Vector3 flatFwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            float headYaw = Quaternion.LookRotation(flatFwd.normalized, Vector3.up).eulerAngles.y;

            float yawDiff = Mathf.DeltaAngle(anchorYawDeg, headYaw);
            if (cfg.lockTightlyToHead || Mathf.Abs(yawDiff) > cfg.followHeadYawDeadzoneDeg)
            {
                float targetYaw = cfg.lockTightlyToHead
                    ? headYaw
                    : headYaw - Mathf.Sign(yawDiff) * cfg.followHeadYawDeadzoneDeg * 0.55f;
                float blend = 1f - Mathf.Exp(-cfg.followSmoothSpeed * dt);
                anchorYawDeg = Mathf.LerpAngle(anchorYawDeg, targetYaw, cfg.lockTightlyToHead ? Mathf.Min(1f, blend * 2.2f) : blend);
            }

            Quaternion yawRot = Quaternion.Euler(0f, anchorYawDeg, 0f);
            Vector3 desiredWorldPos = head.position + (yawRot * Vector3.forward) * cfg.readingDistance + Vector3.up * cfg.readingVerticalOffset;
            float posBlend = 1f - Mathf.Exp(-cfg.followSmoothSpeed * 1.4f * dt);
            playerAnchor.position = Vector3.Lerp(playerAnchor.position, desiredWorldPos, posBlend);
            playerAnchor.rotation = yawRot;

            if (State == LoreBookReadingState.ReadingAttached && !isGrabbingPage && !book.IsTurning)
            {
                float targetTilt = ComputeGazeTargetPitchTiltDeg(head, cfg);
                float tiltBlend = 1f - Mathf.Exp(-cfg.bookTiltSmoothSpeed * dt);
                CurrentBookPitchTiltDeg = Mathf.Lerp(CurrentBookPitchTiltDeg, targetTilt, tiltBlend);
                book.transform.localRotation = Quaternion.Euler(-CurrentBookPitchTiltDeg, 0f, 0f);
            }
        }

        private void ProcessHandAndButtonInteraction(LoreBookGestureConfigSO cfg, float dt)
        {
            if (!inputBridge) return;

            LoreBookHandSample right = inputBridge.RightSample;
            LoreBookHandSample left = inputBridge.LeftSample;

            // 先重设全部按钮与抓取器悬停态
            for (int i = 0; i < buttons.Count; i++) buttons[i].hovered = false;
            if (book.LeftGrabber) book.LeftGrabber.SetHoverVisual(false);
            if (book.RightGrabber) book.RightGrabber.SetHoverVisual(false);

            // 若正在抓取翻页，则只围绕主动抓取那只手持续跟踪，直到松捏
            if (isGrabbingPage && activeGrabber)
            {
                LoreBookHandSample active = activeHandIsLeft ? left : right;
                UpdateActiveGrab(active, cfg, dt);
                return;
            }

            bool anyRayShown = false;
            Vector3 visOrigin = Vector3.zero;
            Vector3 visEnd = Vector3.zero;
            bool visHit = false;

            // 优先响应刚发起捏合的手，否则依次检测右手、左手
            if (TryHandleIdleHand(right, cfg, ref anyRayShown, ref visOrigin, ref visEnd, ref visHit))
            {
                inputBridge.UpdateRayVisual(anyRayShown, visOrigin, visEnd, visHit, false, false);
                return;
            }
            TryHandleIdleHand(left, cfg, ref anyRayShown, ref visOrigin, ref visEnd, ref visHit);
            inputBridge.UpdateRayVisual(anyRayShown, visOrigin, visEnd, visHit, false, false);
            RefreshButtonVisuals();
        }

        private bool TryHandleIdleHand(
            LoreBookHandSample sample,
            LoreBookGestureConfigSO cfg,
            ref bool anyRayShown,
            ref Vector3 visOrigin,
            ref Vector3 visEnd,
            ref bool visHit)
        {
            if (!sample.handValid) return false;

            // 1. 优先检验是否指向世界按钮（近点碰触或远射线）
            WorldButton hitBtn = FindHitButton(sample, cfg, out Vector3 btnHitPos);
            if (hitBtn != null)
            {
                hitBtn.hovered = true;
                RefreshButtonVisuals();
                if (sample.rayValid && !anyRayShown)
                {
                    anyRayShown = true;
                    visOrigin = sample.ray.origin;
                    visEnd = btnHitPos;
                    visHit = true;
                }
                if (sample.pinchJustPressed)
                {
                    hitBtn.onClick?.Invoke();
                    return true;
                }
            }

            // 2. 检验左右两半边页抓点（允许近手直接捏取或远射线抓取）
            if (!book.IsTurning)
            {
                if (TryFindGrabTarget(sample, cfg, out LoreBookPageGrabber grabber, out bool isNear, out Vector3 hitPos, out float localV))
                {
                    grabber.SetHoverVisual(true);
                    if (sample.rayValid && !anyRayShown)
                    {
                        anyRayShown = true;
                        visOrigin = sample.ray.origin;
                        visEnd = hitPos;
                        visHit = true;
                    }

                    if (sample.pinchJustPressed)
                    {
                        BeginPageGrab(sample, grabber, isNear, hitPos, localV, cfg);
                        return true;
                    }
                }
            }

            // 仅在真正命中图录按钮或翻页抓点时才展示射线，避免非阅读态在场景中常驻白射线
            return false;
        }

        private void BeginPageGrab(
            LoreBookHandSample sample,
            LoreBookPageGrabber grabber,
            bool isNear,
            Vector3 hitPos,
            float localV,
            LoreBookGestureConfigSO cfg)
        {
            if (!book.TryBeginTurn(grabber.side, localV)) return;

            isGrabbingPage = true;
            activeHandIsLeft = sample.isLeft;
            activeGrabber = grabber;
            grabWasNear = isNear;
            activeGrabV = localV;
            grabStartTime = Time.realtimeSinceStartup;
            Vector3 localHit = book.transform.InverseTransformPoint(hitPos);
            grabStartLocalX = localHit.x;

            if (recorder && recorder.IsRecording)
            {
                recorder.RecordFrame(
                    true, "GrabStart", sample.label, sample.raySource, sample.pinchSource,
                    sample.pinchDistance, sample.systemPinch, sample.systemPressed,
                    true, ActiveGrabMode, grabber.side.ToString(), 0f, false);
            }
        }

        private void UpdateActiveGrab(LoreBookHandSample active, LoreBookGestureConfigSO cfg, float dt)
        {
            if (book.TurnPhase != LoreBookTurnPhase.Dragging)
            {
                // 自动完成触发（超过 snapAutoCompleteAngleDeg）
                if (recorder && recorder.IsRecording && book.TurnPhase == LoreBookTurnPhase.SettlingForward)
                {
                    recorder.RecordFrame(
                        true, "TurnCommit", active.label, active.raySource, active.pinchSource,
                        active.pinchDistance, active.systemPinch, active.systemPressed,
                        false, ActiveGrabMode, activeGrabber.side.ToString(), book.CurrentTurnAngleDeg, book.IsSnapArmed);
                }
                isGrabbingPage = false;
                activeGrabber = null;
                inputBridge.UpdateRayVisual(false, Vector3.zero, Vector3.zero, false, false, false);
                return;
            }

            if (!active.pinchPressed)
            {
                float heldDuration = Time.realtimeSinceStartup - grabStartTime;
                bool shouldQuickTap = cfg.enableTapToTurnFallback && heldDuration < 0.25f && book.CurrentTurnAngleDeg < 14f;
                LoreBookSide side = activeGrabber.side;
                bool willCommit = shouldQuickTap || book.CurrentTurnAngleDeg > cfg.snapTriggerAngleDeg;

                if (shouldQuickTap)
                {
                    book.ForceSetSheetSplit(book.LeftSheetCount);
                    book.TryTapTurn(side);
                }
                else
                {
                    book.ReleaseTurn();
                }

                if (recorder && recorder.IsRecording)
                {
                    recorder.RecordFrame(
                        true,
                        willCommit ? "TurnCommit" : "DropFallback",
                        active.label, active.raySource, active.pinchSource,
                        active.pinchDistance, active.systemPinch, active.systemPressed,
                        false, ActiveGrabMode, side.ToString(), book.CurrentTurnAngleDeg, book.IsSnapArmed);
                }

                isGrabbingPage = false;
                activeGrabber = null;
                inputBridge.UpdateRayVisual(false, Vector3.zero, Vector3.zero, false, false, false);
                return;
            }

            float angle = activeGrabber.ComputeTurnAngleFromHand(
                active.ray, active.tipWorld, grabWasNear, grabStartLocalX);
            book.UpdateDragTurn(angle, dt, activeGrabV);

            Vector3 beamEnd = grabWasNear
                ? active.tipWorld
                : active.ray.origin + active.ray.direction * 0.65f;
            inputBridge.UpdateRayVisual(
                active.rayValid, active.ray.origin, beamEnd, true, true, book.IsSnapArmed);
        }

        private WorldButton FindHitButton(LoreBookHandSample sample, LoreBookGestureConfigSO cfg, out Vector3 hitPos)
        {
            hitPos = Vector3.zero;
            float bestScore = float.MaxValue;
            WorldButton best = null;

            for (int i = 0; i < buttons.Count; i++)
            {
                var btn = buttons[i];
                if (!btn.root || !btn.root.activeInHierarchy || !btn.collider || !btn.collider.enabled) continue;

                if (sample.tipValid)
                {
                    Vector3 closest = btn.collider.ClosestPoint(sample.tipWorld);
                    float dist = Vector3.Distance(closest, sample.tipWorld);
                    if (dist <= 0.045f && dist < bestScore)
                    {
                        bestScore = dist;
                        hitPos = closest;
                        best = btn;
                    }
                }

                if (sample.rayValid && btn.collider.Raycast(sample.ray, out RaycastHit hit, cfg.distanceGrabMaxRange))
                {
                    if (hit.distance < bestScore)
                    {
                        bestScore = hit.distance;
                        hitPos = hit.point;
                        best = btn;
                    }
                }
            }
            return best;
        }

        private bool TryFindGrabTarget(
            LoreBookHandSample sample,
            LoreBookGestureConfigSO cfg,
            out LoreBookPageGrabber chosen,
            out bool isNear,
            out Vector3 hitPos,
            out float localV)
        {
            chosen = null;
            isNear = false;
            hitPos = Vector3.zero;
            localV = 0.5f;

            // 先检测近距离直接捏取，再检测远距离射线抓页
            if (sample.tipValid)
            {
                float bestNearDist = float.MaxValue;
                CheckNear(book.RightGrabber, ref bestNearDist, ref chosen, ref hitPos, ref localV);
                CheckNear(book.LeftGrabber, ref bestNearDist, ref chosen, ref hitPos, ref localV);
                if (chosen != null)
                {
                    isNear = true;
                    return true;
                }
            }

            if (sample.rayValid)
            {
                float bestRayDist = float.MaxValue;
                CheckRay(book.RightGrabber, ref bestRayDist, ref chosen, ref hitPos, ref localV);
                CheckRay(book.LeftGrabber, ref bestRayDist, ref chosen, ref hitPos, ref localV);
                if (chosen != null)
                {
                    isNear = false;
                    return true;
                }
            }

            return false;

            void CheckNear(LoreBookPageGrabber g, ref float bestDist, ref LoreBookPageGrabber outG, ref Vector3 outP, ref float outV)
            {
                if (!g || !g.CanGrabNow) return;
                if (g.TryNearTouch(sample.tipWorld, cfg.nearGrabRadius, out Vector3 p, out float v))
                {
                    float d = Vector3.Distance(p, sample.tipWorld);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        outG = g;
                        outP = p;
                        outV = v;
                    }
                }
            }

            void CheckRay(LoreBookPageGrabber g, ref float bestDist, ref LoreBookPageGrabber outG, ref Vector3 outP, ref float outV)
            {
                if (!g || !g.CanGrabNow) return;
                if (g.TryRaycastHit(sample.ray, cfg.distanceGrabMaxRange, out Vector3 p, out float v))
                {
                    float d = Vector3.Distance(sample.ray.origin, p);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        outG = g;
                        outP = p;
                        outV = v;
                    }
                }
            }
        }

        private void HandleDesktopShortcuts(LoreBookGestureConfigSO cfg)
        {
            var keys = Keyboard.current;
            if (keys == null || tapTriggerCooldown > 0f) return;

            if (keys.eKey.wasPressedThisFrame &&
                (State == LoreBookReadingState.OnLectern || State == LoreBookReadingState.GazePromptVisible))
            {
                EnterReadingMode();
                tapTriggerCooldown = 0.25f;
            }
            else if (keys.rKey.wasPressedThisFrame &&
                (State == LoreBookReadingState.ReadingAttached || State == LoreBookReadingState.AttachingToPlayer))
            {
                ReturnToLectern();
                tapTriggerCooldown = 0.25f;
            }
            else if (keys.f9Key.wasPressedThisFrame)
            {
                ToggleSampling();
                tapTriggerCooldown = 0.25f;
            }
            else if (keys.f10Key.wasPressedThisFrame)
            {
                ToggleTapFallback();
                tapTriggerCooldown = 0.25f;
            }
            else if (keys.digit1Key.wasPressedThisFrame)
            {
                cfg.ApplyPreset(LoreBookGesturePreset.Standard);
                RefreshToolbarLabels();
            }
            else if (keys.digit2Key.wasPressedThisFrame)
            {
                cfg.ApplyPreset(LoreBookGesturePreset.RelaxedDistanceGrab);
                RefreshToolbarLabels();
            }
            else if (keys.digit3Key.wasPressedThisFrame)
            {
                cfg.ApplyPreset(LoreBookGesturePreset.StrictPrecision);
                RefreshToolbarLabels();
            }
        }

        private void ToggleSampling()
        {
            if (!recorder) return;
            if (recorder.IsRecording) recorder.StopAndSave();
            else recorder.StartRecording(book.ActiveConfig);
            RefreshToolbarLabels();
        }

        private void CyclePreset()
        {
            LoreBookGestureConfigSO cfg = book.ActiveConfig;
            int next = ((int)cfg.activePreset + 1) % 3;
            cfg.ApplyPreset((LoreBookGesturePreset)next);
            RefreshToolbarLabels();
        }

        private void HandlePrimaryPickOrReturn()
        {
            if (State == LoreBookReadingState.ReadingAttached || State == LoreBookReadingState.AttachingToPlayer)
            {
                ReturnToLectern();
            }
            else if (State == LoreBookReadingState.OnLectern || State == LoreBookReadingState.GazePromptVisible)
            {
                EnterReadingMode();
            }
        }

        private void ToggleFollowMode()
        {
            LoreBookGestureConfigSO cfg = book.ActiveConfig;
            if (State == LoreBookReadingState.ReadingAttached || State == LoreBookReadingState.AttachingToPlayer)
            {
                cfg.lockTightlyToHead = !cfg.lockTightlyToHead;
            }
            else
            {
                cfg.enableGazeAdaptiveTilt = !cfg.enableGazeAdaptiveTilt;
            }
            RefreshToolbarLabels();
        }

        private void ToggleTapFallback()
        {
            LoreBookGestureConfigSO cfg = book.ActiveConfig;
            cfg.enableTapToTurnFallback = !cfg.enableTapToTurnFallback;
            RefreshToolbarLabels();
        }

        private void SaveHomePoseIfNeeded()
        {
            if (homeSaved || !book) return;
            homeParent = book.transform.parent;
            homeLocalPosition = book.transform.localPosition;
            homeLocalRotation = book.transform.localRotation;
            homeLocalScale = book.transform.localScale;
            homeSaved = true;
        }

        private void EnsurePlayerAnchor(Transform head, LoreBookGestureConfigSO cfg)
        {
            Transform playerRoot = ResolvePlayerRoot(head);
            if (!playerAnchor)
            {
                Transform existing = playerRoot.Find("LoreBookPlayerAnchor");
                if (existing) playerAnchor = existing;
                else
                {
                    var go = new GameObject("LoreBookPlayerAnchor");
                    go.transform.SetParent(playerRoot, false);
                    playerAnchor = go.transform;
                }
            }
            else if (playerAnchor.parent != playerRoot)
            {
                playerAnchor.SetParent(playerRoot, false);
            }

            Vector3 flatFwd = head ? Vector3.ProjectOnPlane(head.forward, Vector3.up) : playerRoot.forward;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            anchorYawDeg = Quaternion.LookRotation(flatFwd.normalized, Vector3.up).eulerAngles.y;

            Vector3 refHeadPos = head ? head.position : playerRoot.position + Vector3.up * 1.58f;
            Quaternion yawRot = Quaternion.Euler(0f, anchorYawDeg, 0f);
            playerAnchor.position = refHeadPos + (yawRot * Vector3.forward) * cfg.readingDistance + Vector3.up * cfg.readingVerticalOffset;
            playerAnchor.rotation = yawRot;
        }

        private Transform ResolvePlayerRoot(Transform head)
        {
            if (playerRootOverride) return playerRootOverride;
            if (inputBridge && inputBridge.rpgController && inputBridge.rpgController.locomotion && inputBridge.rpgController.locomotion.rigRoot)
            {
                return inputBridge.rpgController.locomotion.rigRoot;
            }
            if (head) return head.root;
            return transform;
        }

        private Transform ResolveHead()
        {
            if (headTransformOverride) return headTransformOverride;
            if (inputBridge && inputBridge.headTransform) return inputBridge.headTransform;
            return Camera.main ? Camera.main.transform : null;
        }

        private LoreBookHandSample GetPreferredSample()
        {
            if (isGrabbingPage) return activeHandIsLeft ? inputBridge.LeftSample : inputBridge.RightSample;
            if (inputBridge.RightSample.handValid) return inputBridge.RightSample;
            if (inputBridge.LeftSample.handValid) return inputBridge.LeftSample;
            return default;
        }

        private void ReleaseRpgClaim()
        {
            if (interactionClaimed && inputBridge && inputBridge.rpgController)
            {
                inputBridge.rpgController.Input.ReleaseInteraction(this, interactionClaimId);
            }
            interactionClaimed = false;
            interactionClaimId = 0;
        }

        private void BuildWorldSpaceControls()
        {
            Transform existingUi = book.transform.Find("LoreBook_WorldUI");
            if (existingUi)
            {
                if (Application.isPlaying) Destroy(existingUi.gameObject);
                else DestroyImmediate(existingUi.gameObject);
            }
            buttons.Clear();

            Font font = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var uiRoot = new GameObject("LoreBook_WorldUI").transform;
            uiRoot.SetParent(book.transform, false);

            // 1. 经案凝视触发可选“拿近看”浮标（置于书页上方边缘外，不遮挡直接翻页）
            var gazeGo = new GameObject("GazeReadPrompt");
            gazeGo.transform.SetParent(uiRoot, false);
            gazeGo.transform.localPosition = new Vector3(0f, 0.11f, book.PageHeight * 0.5f + 0.095f);
            gazePromptRoot = gazeGo.transform;

            var ringBg = new GameObject("GazeRing", typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer), typeof(Image));
            ringBg.transform.SetParent(gazePromptRoot, false);
            ringBg.transform.localPosition = new Vector3(0f, 0.056f, 0f);
            ringBg.transform.localScale = Vector3.one * 0.0008f;
            var ringRect = ringBg.GetComponent<RectTransform>();
            ringRect.sizeDelta = new Vector2(180f, 18f);
            ringBg.GetComponent<Image>().color = new Color(0.11f, 0.14f, 0.14f, 0.86f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillGo.transform.SetParent(ringBg.transform, false);
            var fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(2f, 2f);
            fillRect.offsetMax = new Vector2(-2f, -2f);
            gazeProgressFill = fillGo.GetComponent<Image>();
            gazeProgressFill.type = Image.Type.Filled;
            gazeProgressFill.fillMethod = Image.FillMethod.Horizontal;
            gazeProgressFill.color = new Color(0.898f, 0.737f, 0.388f, 1f);

            readButton = CreateWorldButton(
                "ReadButton", gazePromptRoot, Vector3.zero,
                new Vector2(240f, 78f), 0.00075f, font, 28, "拿近看", EnterReadingMode);

            // 2. 底部操作条（书案直读与拿起跟读均可直接使用）
            var barGo = new GameObject("ReadingToolbar");
            barGo.transform.SetParent(uiRoot, false);
            barGo.transform.localPosition = new Vector3(0f, 0.025f, -(book.PageHeight * 0.5f + 0.062f));
            barGo.transform.localRotation = Quaternion.Euler(48f, 0f, 0f);
            toolbarRoot = barGo.transform;

            returnButton = CreateWorldButton("ReturnBtn", toolbarRoot, new Vector3(-0.175f, 0f, 0f), new Vector2(125f, 54f), 0.00062f, font, 22, "拿近看", HandlePrimaryPickOrReturn);
            sampleButton = CreateWorldButton("SampleBtn", toolbarRoot, new Vector3(-0.088f, 0f, 0f), new Vector2(140f, 54f), 0.00062f, font, 20, "采样:关", ToggleSampling);
            presetButton = CreateWorldButton("PresetBtn", toolbarRoot, new Vector3(0.004f, 0f, 0f), new Vector2(142f, 54f), 0.00062f, font, 20, "手势:标准", CyclePreset);
            followButton = CreateWorldButton("FollowBtn", toolbarRoot, new Vector3(0.095f, 0f, 0f), new Vector2(132f, 54f), 0.00062f, font, 20, "模式:稳持", ToggleFollowMode);
            tapFallbackButton = CreateWorldButton("TapFallbackBtn", toolbarRoot, new Vector3(0.184f, 0f, 0f), new Vector2(132f, 54f), 0.00062f, font, 20, "点翻:关", ToggleTapFallback);
        }

        private WorldButton CreateWorldButton(
            string id,
            Transform parent,
            Vector3 localPos,
            Vector2 sizePx,
            float scale,
            Font font,
            int fontSize,
            string initialLabel,
            Action onClick)
        {
            var go = new GameObject(id, typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer), typeof(Image), typeof(BoxCollider));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = Vector3.one * scale;

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = sizePx;

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            var img = go.GetComponent<Image>();
            img.color = new Color(0.114f, 0.161f, 0.153f, 0.94f);
            img.raycastTarget = false;

            var col = go.GetComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(sizePx.x, sizePx.y, 44f);

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;

            var txt = txtGo.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(0.890f, 0.867f, 0.816f, 1f);
            txt.text = initialLabel;
            txt.raycastTarget = false;

            var btn = new WorldButton
            {
                id = id,
                root = go,
                collider = col,
                bg = img,
                label = txt,
                onClick = onClick
            };
            buttons.Add(btn);
            return btn;
        }

        private void UpdateUiVisibility()
        {
            bool showGazePrompt = State == LoreBookReadingState.OnLectern || State == LoreBookReadingState.GazePromptVisible;
            if (gazePromptRoot)
            {
                gazePromptRoot.gameObject.SetActive(showGazePrompt);
            }
            if (readButton != null && readButton.root)
            {
                bool showRead = State == LoreBookReadingState.GazePromptVisible;
                readButton.root.SetActive(showRead);
                readButton.collider.enabled = showRead;
            }
            if (toolbarRoot)
            {
                bool showBar = State != LoreBookReadingState.ReturningToLectern;
                toolbarRoot.gameObject.SetActive(showBar);
            }
        }

        private void UpdateToolbarLabels()
        {
            RefreshToolbarLabels();
        }

        private void RefreshToolbarLabels()
        {
            if (!book) return;
            LoreBookGestureConfigSO cfg = book.ActiveConfig;
            bool attached = State == LoreBookReadingState.ReadingAttached || State == LoreBookReadingState.AttachingToPlayer;
            if (returnButton != null && returnButton.label)
            {
                returnButton.label.text = attached ? "放回" : "拿近看";
            }
            if (sampleButton != null && sampleButton.label)
            {
                sampleButton.label.text = recorder && recorder.IsRecording
                    ? $"采样:{recorder.SampleCount}"
                    : "采样:关";
            }
            if (presetButton != null && presetButton.label)
            {
                presetButton.label.text = cfg.activePreset switch
                {
                    LoreBookGesturePreset.RelaxedDistanceGrab => "手势:宽松",
                    LoreBookGesturePreset.StrictPrecision => "手势:精准",
                    _ => "手势:标准"
                };
            }
            if (followButton != null && followButton.label)
            {
                followButton.label.text = attached
                    ? (cfg.lockTightlyToHead ? "模式:紧跟" : "模式:稳持")
                    : (cfg.enableGazeAdaptiveTilt ? "随目:开" : "随目:关");
            }
            if (tapFallbackButton != null && tapFallbackButton.label)
            {
                tapFallbackButton.label.text = cfg.enableTapToTurnFallback ? "点翻:开" : "点翻:关";
            }
        }

        private void RefreshButtonVisuals()
        {
            Color idleCol = new Color(0.114f, 0.161f, 0.153f, 0.94f);
            Color hoverCol = new Color(0.722f, 0.573f, 0.298f, 0.98f);
            Color recordCol = new Color(0.55f, 0.18f, 0.12f, 0.96f);

            for (int i = 0; i < buttons.Count; i++)
            {
                var btn = buttons[i];
                if (!btn.bg) continue;
                if (btn == sampleButton && recorder && recorder.IsRecording)
                {
                    btn.bg.color = btn.hovered ? hoverCol : recordCol;
                }
                else
                {
                    btn.bg.color = btn.hovered ? hoverCol : idleCol;
                }
            }
        }
    }
}
