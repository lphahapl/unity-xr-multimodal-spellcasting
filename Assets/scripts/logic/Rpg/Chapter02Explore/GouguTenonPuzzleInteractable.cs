using System;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 第二章墨家勾股直角坐标滑榫机关：两条正交刻度槽（勾榫沿局部 X、股榫沿局部 Z，各自刻度 0..maxTick）
    /// 组成直角边坐标；当 (勾榫刻度, 股榫刻度) 落入勾股合法对（默认 (3,4) 或 (4,3)）时解锁角隅校矩旋钮，
    /// 旋钮转至目标角度后开匣并派发 FlowNodeSO 与 WorldTriggerEvents.Solved。
    /// 支持近手捏合/握持与手腕射线远程推转，并内置面向低精度 VR 手追的离散刻度与旋钮磁吸参数。
    /// </summary>
    public class GouguTenonPuzzleInteractable : QuestGestureCondition
    {
        enum PuzzleGrip { None, Gou, Gu, Knob }

        struct HandChannelState
        {
            public bool armed;
            public string pinchSource;
            public double lastObserved;
        }

        [Header("一、勾股滑榫核心引用与流程门控")]
        [InspectorName("RPG 总控")] public LinearRpgController rpg;
        [InspectorName("勾榫节点（沿局部 X 滑动）")] public Transform gouTenon;
        [InspectorName("股榫节点（沿局部 Z 滑动）")] public Transform guTenon;
        [InspectorName("中央校矩旋钮（绕局部 Y 旋转）")] public Transform centerKnob;
        [InspectorName("勾榫抓握锚点（可选）")] public Transform gouHandle;
        [InspectorName("股榫抓握锚点（可选）")] public Transform guHandle;
        [InspectorName("旋钮抓握锚点（可选）")] public Transform knobHandle;
        [InspectorName("前置与阻断流程条件")] public FlowCondition prerequisiteCondition = new();
        [InspectorName("解开后标记流程节点（可选）")] public FlowNodeSO solvedFlowNode;
        [InspectorName("需外部显式 EnablePuzzle 解锁")] public bool requireManualEnable;

        [Header("二、直角坐标刻度与勾股合法对")]
        [Min(1), InspectorName("坐标槽最大刻度数")] public int maxTick = 5;
        [Range(0.05f, 0.49f), InspectorName("整数刻度容差（刻度单位）")] public float tickSnapTolerance = 0.38f;
        [InspectorName("合法勾股直角边刻度对")] public Vector2Int[] validPythagoreanPairs = new[]
        {
            new Vector2Int(3, 4),
            new Vector2Int(4, 3)
        };

        [Header("三、滑榫与旋钮行程及 VR 磁吸参数")]
        [InspectorName("勾榫 0 刻度局部 X（米，右下原点）")] public float gouRestLocalX = 0.22f;
        [InspectorName("勾榫满刻度局部 X（米，向左）")] public float gouTargetLocalX = -0.22f;
        [InspectorName("股榫 0 刻度局部 Z（米，右下原点）")] public float guRestLocalZ = -0.22f;
        [InspectorName("股榫满刻度局部 Z（米，向后/上）")] public float guTargetLocalZ = 0.22f;
        [Min(0.002f), InspectorName("滑榫磁吸捕获距离（米）")] public float tenonSnapCapture = 0.055f;
        [InspectorName("滑榫松手必吸附最近刻度")] public bool alwaysSnapNearestOnRelease = true;
        [Range(0.10f, 1f), InspectorName("刻度槽/目标附近阻尼倍率")] public float nearSlotDamping = 0.48f;
        [Range(0f, 1f), InspectorName("滑榫拖拽磁吸牵引强度")] public float dragPullStrength = 0.18f;
        [InspectorName("旋钮起始角度（度）")] public float knobStartDegrees = 0f;
        [InspectorName("旋钮目标角度（度）")] public float knobTargetDegrees = 90f;
        [Range(1f, 25f), InspectorName("旋钮对齐容差（度）")] public float knobTolerance = 10f;
        [Range(0f, 45f), InspectorName("旋钮磁吸捕获角（度）")] public float knobSnapCaptureDegrees = 22f;
        [Min(0.05f), InspectorName("松手稳态保持时长（秒）")] public float settleSeconds = 0.25f;
        [Min(0f), InspectorName("滑动死区（米）")] public float slideJitterDeadzone = 0.002f;
        [Range(0f, 3f), InspectorName("旋钮转动死区（度）")] public float turnJitterDeadzone = 0.6f;

        [Header("四、抓取与射线参数")]
        [Min(0.005f), InspectorName("捏合抓握半径（米）")] public float grabRadius = 0.12f;
        [Min(0.001f), InspectorName("捏合闭合阈值（米）")] public float pinchClose = 0.038f;
        [Min(0.001f), InspectorName("捏合松开阈值（米）")] public float pinchOpen = 0.052f;
        [Min(0.005f), InspectorName("松手防漂移捏距阈值（米）")] public float releaseFreezePinch = 0.036f;
        [InspectorName("启用手腕/手部射线远程推转")] public bool enableRayTurn = true;
        [Min(0.2f), InspectorName("射线交互最大距离（米）")] public float rayTurnMaxDistance = 2.2f;

        [Header("五、状态指示、音效与生命周期")]
        [InspectorName("状态指示渲染器（可选）")] public Renderer statusRenderer;
        [InspectorName("未解锁指示材质（可选）")] public Material lockedIndicatorMat;
        [InspectorName("对位解锁指示材质（可选）")] public Material alignedIndicatorMat;
        [InspectorName("台面刻度读数视图（可选）")] public GouguScaleRulerView scaleRulerView;
        [InspectorName("解谜音效配置（可选）")] public InteractableAudioProfile audioProfile;
        [InspectorName("滑榫对位解锁提示音（可选）")] public AudioClip tenonUnlockClip;
        [InspectorName("反馈声源（可选）")] public AudioSource feedbackAudioSource;
        [InspectorName("解开后上报 RPG 交互提示")] public bool publishInteractionFeedback = true;
        [InspectorName("解开成功提示文案")] public string solvedFeedbackMessage = "勾股合榫，校矩已锁";
        [InspectorName("由外部协调器手动驱动与恢复")] public bool managedByCoordinator;

        [Header("六、联动匣盖（可选）")]
        [InspectorName("联动匣盖节点（可选）")] public Transform rewardLid;
        [InspectorName("匣盖铰链本地偏置")] public Vector3 lidHingeLocalOffset = Vector3.zero;
        [InspectorName("匣盖打开旋转角（度）")] public Vector3 lidOpenEuler = new Vector3(-102f, 0f, 0f);
        [InspectorName("匣盖打开上移偏置（本地）")] public Vector3 lidOpenLiftLocalOffset = Vector3.zero;
        [Min(0.05f), InspectorName("匣盖打开时长（秒）")] public float lidOpenDuration = 0.65f;

        [Header("七、Unity 事件出口")]
        public UnityEvent onSolved = new();
        public UnityEvent<bool> onStateRestored = new();

        public event Action Solved;
        public event Action<bool> StateRestored;
        public event Action<bool> TenonSnapped;

        public bool IsSolved { get; private set; }
        public float GouTickFloat => Mathf.Clamp01(gouNorm) * SafeMaxTick;
        public float GuTickFloat => Mathf.Clamp01(guNorm) * SafeMaxTick;
        public int GouTickValue => Mathf.RoundToInt(GouTickFloat);
        public int GuTickValue => Mathf.RoundToInt(GuTickFloat);

        public bool IsPythagoreanMatch =>
            IsNearIntegerTick(GouTickFloat, out int gx) &&
            IsNearIntegerTick(GuTickFloat, out int gy) &&
            IsValidPair(gx, gy);

        public bool IsGouAligned =>
            IsNearIntegerTick(GouTickFloat, out int gx) && HasValidPairWithX(gx);

        public bool IsGuAligned =>
            IsNearIntegerTick(GuTickFloat, out int gy) &&
            (IsGouAligned ? IsValidPair(GouTickValue, gy) : HasValidPairWithY(gy));

        public bool IsKnobUnlocked => IsPythagoreanMatch;
        public bool IsKnobAligned =>
            Mathf.Abs(Mathf.DeltaAngle(knobDegrees, knobTargetDegrees)) <= Mathf.Max(0.5f, knobTolerance);

        public bool IsGripping => grip != PuzzleGrip.None;
        public bool IsGrippingGou => grip == PuzzleGrip.Gou;
        public bool IsGrippingGu => grip == PuzzleGrip.Gu;
        public bool IsGrippingKnob => grip == PuzzleGrip.Knob;
        public float GouNormalized => gouNorm;
        public float GuNormalized => guNorm;
        public float KnobNormalized => knobNorm;
        public float KnobDegrees => knobDegrees;
        public int AudioPlayCount => audioCuePlayer.PlayCount;
        public AudioClip LastPlayedClip => audioCuePlayer.LastPlayedClip;
        public bool RayVisible => rayLine && rayLine.enabled;
        public string HoveredTargetName => hoveredTarget == PuzzleGrip.None ? null : hoveredTarget.ToString();

        readonly InteractionAudioCuePlayer audioCuePlayer = new();

        PuzzleGrip grip;
        bool manualEnabled;
        bool heldInLeft;
        bool heldByFist;
        bool heldByRay;
        bool reconfirmGrip;
        HandChannelState rightChannel = CreateFreshChannel();
        HandChannelState leftChannel = CreateFreshChannel();
        double trackingLostAt = double.NaN;
        long gripClaim;

        float gouNorm;
        float guNorm;
        float knobNorm;
        float knobDegrees;
        float settleTimer;
        bool lastUnlockedCueState;

        bool gouRestCaptured;
        bool guRestCaptured;
        Vector2 gouRestLocalYZ;
        Vector2 guRestLocalXY;

        float lastSlideCoord;
        float lastAngle;
        float lastOrbitRadius;
        bool hasLastGripYaw;
        float lastGripYaw;

        LinearRpgController subscribedRpg;
        bool lidPoseCaptured;
        Vector3 lidRestLocalPos;
        Quaternion lidRestLocalRot = Quaternion.identity;
        float lidOpenProgress;

        LineRenderer rayLine;
        Material rayMaterial;
        PuzzleGrip hoveredTarget;
        Renderer highlightedRenderer;
        MaterialPropertyBlock highlightBlock;

        int SafeMaxTick => Mathf.Max(1, maxTick);
        float GouCurrentLocalX => Mathf.Lerp(gouRestLocalX, gouTargetLocalX, gouNorm);
        float GuCurrentLocalZ => Mathf.Lerp(guRestLocalZ, guTargetLocalZ, guNorm);
        Transform GouHandle => gouHandle ? gouHandle : gouTenon;
        Transform GuHandle => guHandle ? guHandle : gouTenon;
        Transform KnobHandle => knobHandle ? knobHandle : centerKnob;

        bool IsUnlockActive
        {
            get
            {
                if (requireManualEnable && !manualEnabled) return false;
                if (prerequisiteCondition != null && prerequisiteCondition.HasRules &&
                    !prerequisiteCondition.IsSatisfied(rpg, out _))
                    return false;
                return true;
            }
        }

        static HandChannelState CreateFreshChannel() =>
            new HandChannelState { armed = true, lastObserved = double.NegativeInfinity };

        public override bool CanDemonstrate(Transform target)
        {
            if (IsSolved || !IsUnlockActive || grip != PuzzleGrip.None || !target)
                return false;
            if (!IsGouAligned)
                return target == GouHandle || target == gouTenon;
            if (!IsPythagoreanMatch)
                return target == GuHandle || target == guTenon;
            return target == KnobHandle || target == centerKnob;
        }

        protected virtual void Awake()
        {
            EnsureTenonRestCaptured();
            EnsureLidPoseCaptured();
        }

        protected virtual void OnEnable()
        {
            if (!managedByCoordinator)
            {
                SubscribeRpgEvents();
                RestoreFromProgress();
            }
        }

        protected virtual void Start()
        {
            if (!managedByCoordinator)
            {
                SubscribeRpgEvents();
                RestoreFromProgress();
            }
        }

        protected virtual void OnDisable()
        {
            UnsubscribeRpgEvents();
            DropTracking();
        }

        protected virtual void OnDestroy()
        {
            UnsubscribeRpgEvents();
            HideVisualRayAndHighlight();
            if (rayMaterial)
            {
                if (Application.isPlaying) Destroy(rayMaterial);
                else DestroyImmediate(rayMaterial);
                rayMaterial = null;
            }
            audioCuePlayer.Dispose();
        }

        protected virtual void LateUpdate()
        {
            if (!managedByCoordinator)
                TickPuzzle(Time.deltaTime);
        }

        public void EnablePuzzle() => manualEnabled = true;

        public void DisablePuzzle()
        {
            manualEnabled = false;
            DropTracking();
        }

        public void ResetInteractionState() => DropTracking();

        /// <summary>按当前 RPG 流程节点重建坐标滑榫、旋钮与匣盖状态，并触发 StateRestored。</summary>
        public void RestoreFromProgress()
        {
            if (!managedByCoordinator)
                SubscribeRpgEvents();
            bool solvedByFlow = rpg && solvedFlowNode && rpg.IsFlowDone(solvedFlowNode);
            Restore(solvedByFlow);
        }

        /// <summary>CheckpointRestored 兼容入口：依据当前流程进度恢复坐标滑榫、旋钮与匣盖。</summary>
        public void RestoreStateFromCheckpoint() => RestoreFromProgress();

        /// <summary>按指定已解提示恢复机关初始或已解姿态；已解且当前坐标非合法勾股对时回落至首个合法对（如 (3,4)）。</summary>
        public void Restore(bool solvedHint)
        {
            EnsureTenonRestCaptured();
            EnsureLidPoseCaptured();

            bool solvedByFlow = rpg && solvedFlowNode && rpg.IsFlowDone(solvedFlowNode);
            IsSolved = solvedHint || solvedByFlow;
            manualEnabled = false;
            settleTimer = 0f;
            DropTracking();
            ResetHandChannels();

            if (IsSolved)
            {
                if (!IsPythagoreanMatch)
                {
                    Vector2Int pair = GetDefaultValidPair();
                    int ticks = SafeMaxTick;
                    gouNorm = Mathf.Clamp01((float)pair.x / ticks);
                    guNorm = Mathf.Clamp01((float)pair.y / ticks);
                }
                knobNorm = 1f;
                knobDegrees = knobTargetDegrees;
                lidOpenProgress = 1f;
            }
            else
            {
                gouNorm = 0f;
                guNorm = 0f;
                knobNorm = 0f;
                knobDegrees = knobStartDegrees;
                lidOpenProgress = 0f;
            }

            ApplyTenonPoses();
            ApplyKnobPose();
            ApplyLidPose();
            UpdateStatusIndicator();
            scaleRulerView?.SyncFromPuzzle(this);
            lastUnlockedCueState = IsKnobUnlocked;

            StateRestored?.Invoke(IsSolved);
            onStateRestored?.Invoke(IsSolved);
        }

        /// <summary>以 0..maxTick 浮点刻度直接设置两根直角坐标滑榫，并刷新空间坐标与状态指示材质。</summary>
        public void SetCoordinateTicks(float xTick, float yTick)
        {
            int ticks = SafeMaxTick;
            SetTenonPositions(xTick / ticks, yTick / ticks);
        }

        /// <summary>确定性设置勾榫、股榫归一化行程（0..1 对应 0..maxTick 满刻度），保持非滑动轴向不变。</summary>
        public void SetTenonPositions(float gouNormalized, float guNormalized)
        {
            EnsureTenonRestCaptured();
            gouNorm = Mathf.Clamp01(gouNormalized);
            guNorm = Mathf.Clamp01(guNormalized);
            settleTimer = 0f;
            if (!IsSolved && !IsKnobUnlocked && knobNorm > 0f)
            {
                knobNorm = 0f;
                knobDegrees = knobStartDegrees;
                ApplyKnobPose();
            }
            ApplyTenonPoses();
            UpdateStatusIndicator();
            lastUnlockedCueState = IsKnobUnlocked;
        }

        /// <summary>确定性设置中央旋钮归一化转角（0..1，1 为目标锁死角度）；未满足勾股合法对时拦截并返回 false。</summary>
        public bool SetKnobNormalized(float t)
        {
            if (!IsKnobUnlocked)
                return false;

            knobNorm = Mathf.Clamp01(t);
            knobDegrees = Mathf.Lerp(knobStartDegrees, knobTargetDegrees, knobNorm);
            ApplyKnobPose();
            UpdateStatusIndicator();

            if (!IsSolved && knobNorm >= 1f - 1e-4f)
            {
                knobNorm = 1f;
                knobDegrees = knobTargetDegrees;
                ApplyKnobPose();
                CompleteSolve();
            }
            else
            {
                settleTimer = 0f;
            }
            return true;
        }

        /// <summary>计算以刻度为单位的有效磁吸捕获半径（综合刻度比例容差与物理捕获距离，上限 0.45 格防跨格跳变）。</summary>
        public float GetEffectiveTenonSnapRadiusTicks(float axisSpanMeters)
        {
            int ticks = SafeMaxTick;
            float tickWidthMeters = Mathf.Abs(axisSpanMeters) / ticks;
            float metersInTicks = tickWidthMeters > 1e-5f
                ? Mathf.Min(0.45f, Mathf.Max(0f, tenonSnapCapture) / tickWidthMeters)
                : 0f;
            return Mathf.Max(Mathf.Clamp(tickSnapTolerance, 0.05f, 0.49f), metersInTicks);
        }

        /// <summary>按当前 VR 磁吸参数结算滑榫松手后的离散目标刻度（优先吸附合法勾股配对刻度，开启 alwaysSnapNearestOnRelease 时必卡入最近刻度）。</summary>
        public bool TrySnapTenonTickOnRelease(
            float currentTick,
            float axisSpanMeters,
            out int snappedTick,
            Func<float, float, int?> preferredTickResolver = null)
        {
            int ticks = SafeMaxTick;
            float clamped = Mathf.Clamp(currentTick, 0f, ticks);
            float radius = GetEffectiveTenonSnapRadiusTicks(axisSpanMeters);

            if (preferredTickResolver != null)
            {
                int? preferred = preferredTickResolver(clamped, radius);
                if (preferred.HasValue)
                {
                    int candidate = Mathf.Clamp(preferred.Value, 0, ticks);
                    if (Mathf.Abs(clamped - candidate) <= radius)
                    {
                        snappedTick = candidate;
                        return true;
                    }
                }
            }

            int nearest = Mathf.Clamp(Mathf.RoundToInt(clamped), 0, ticks);
            if (alwaysSnapNearestOnRelease || Mathf.Abs(clamped - nearest) <= radius)
            {
                snappedTick = nearest;
                return true;
            }

            snappedTick = nearest;
            return false;
        }

        /// <summary>推进一次手部交互、刻度吸附、稳态解算与匣盖动画；供 LateUpdate 或测试确定性调用。</summary>
        public void TickPuzzle(float deltaTime)
        {
            TickLidAnimation(deltaTime);
            if (!gouTenon || !guTenon || !centerKnob) return;
            EnsureTenonRestCaptured();

            if (!rpg || !rpg.CanAct || rpg.UiInputOwned ||
                (grip != PuzzleGrip.None && !rpg.Input.OwnsInteraction(this, gripClaim)))
            {
                DropTracking();
                return;
            }

            var rightHand = rpg.Input.LatestHand;
            var leftHand = rpg.Input.LeftPickupHand;
            double now = Time.realtimeSinceStartupAsDouble;
            bool rightValid = IsHandUsable(rightHand, now, out Vector3 rightTip);
            bool leftValid = IsHandUsable(leftHand, now, out Vector3 leftTip);

            if (grip == PuzzleGrip.None)
            {
                UpdateIdleChannel(rightHand, rightValid, ref rightChannel);
                UpdateIdleChannel(leftHand, leftValid, ref leftChannel);

                bool rightStarted = TryConsumeIdleGrab(rightHand, rightValid, rightTip, isLeft: false, ref rightChannel);
                if (!rightStarted)
                    TryConsumeIdleGrab(leftHand, leftValid, leftTip, isLeft: true, ref leftChannel);

                if (grip == PuzzleGrip.None)
                    UpdateIdleVisualRay(rightHand, rightValid, rightTip, leftHand, leftValid, leftTip);
            }
            else
            {
                if (heldInLeft)
                {
                    UpdateIdleChannel(rightHand, rightValid, ref rightChannel);
                    TickActiveGrip(leftHand, leftValid, leftTip, now, ref leftChannel);
                }
                else
                {
                    UpdateIdleChannel(leftHand, leftValid, ref leftChannel);
                    TickActiveGrip(rightHand, rightValid, rightTip, now, ref rightChannel);
                }
            }

            CheckAlignment(deltaTime);
            scaleRulerView?.SyncFromPuzzle(this);
        }

        void ResetHandChannels()
        {
            rightChannel = CreateFreshChannel();
            leftChannel = CreateFreshChannel();
        }

        bool IsHandUsable(in PlayerHandObservation hand, double now, out Vector3 tip)
        {
            tip = default;
            if (!PlayerHandObservation.Fresh(hand.rightValid, hand.rightObserved, now, rpg.handSampleMaxAge))
                return false;
            return TryResolveHandPoint(hand, out tip);
        }

        bool TryResolveHandPoint(in PlayerHandObservation hand, out Vector3 point)
        {
            bool isFist = IsFistGrasping(hand);
            bool isPinching = hand.PinchDown(pinchOpen);
            if (!hand.tipUnavailable && PlayerHandObservation.Finite(hand.rightTip) && (!isFist || isPinching))
            {
                point = hand.rightTip;
                return true;
            }
            if (hand.gripPoseValid && PlayerHandObservation.Finite(hand.gripPosition))
            {
                point = hand.gripPosition;
                return true;
            }
            if (!hand.tipUnavailable && PlayerHandObservation.Finite(hand.rightTip))
            {
                point = hand.rightTip;
                return true;
            }
            if (PlayerHandObservation.Finite(hand.rightWrist))
            {
                point = hand.rightWrist;
                return true;
            }
            point = default;
            return false;
        }

        bool IsFistGrasping(in PlayerHandObservation hand) => hand.rightClosed && !hand.rightOpen;

        bool IsGraspDown(in PlayerHandObservation hand) => hand.PinchDown(pinchClose) || IsFistGrasping(hand);

        bool IsGraspReleased(in PlayerHandObservation hand, bool treatAsFist)
        {
            if (IsGraspDown(hand)) return false;
            if (treatAsFist)
                return hand.rightOpen || !hand.rightClosed;
            if (hand.pinchValid)
                return hand.PinchUp(pinchOpen);
            return hand.rightOpen || !hand.rightClosed;
        }

        void UpdateIdleChannel(in PlayerHandObservation hand, bool usable, ref HandChannelState channel)
        {
            if (!usable) return;

            bool hadGap = channel.lastObserved > double.NegativeInfinity &&
                (hand.rightObserved < channel.lastObserved ||
                 hand.rightObserved - channel.lastObserved > rpg.handSampleMaxAge);
            if (hadGap)
                channel.armed = true;

            channel.pinchSource = hand.pinchSource;
            channel.lastObserved = hand.rightObserved;

            if (IsGraspReleased(hand, treatAsFist: false))
                channel.armed = true;
        }

        bool TryConsumeIdleGrab(
            in PlayerHandObservation hand,
            bool usable,
            Vector3 tip,
            bool isLeft,
            ref HandChannelState channel)
        {
            if (!usable || !channel.armed || !IsGraspDown(hand))
                return false;

            channel.armed = false;
            if (IsSolved || !IsUnlockActive)
                return false;

            if (!TryResolveHandTarget(hand, tip, out PuzzleGrip requested, out Vector3 controlPoint, out bool viaRay))
                return false;

            if (requested == PuzzleGrip.Knob && !IsKnobUnlocked)
            {
                if (audioProfile && audioProfile.blockedClips != null && audioProfile.blockedClips.Length > 0)
                    audioCuePlayer.PlayFromProfile(audioProfile, false, feedbackAudioSource, transform);
                return false;
            }

            if (!TryGrip(requested))
                return false;

            heldInLeft = isLeft;
            heldByFist = IsFistGrasping(hand) && !hand.PinchDown(pinchClose);
            heldByRay = viaRay;
            settleTimer = 0f;

            InitGripTracking(requested, hand, controlPoint);
            trackingLostAt = double.NaN;
            reconfirmGrip = false;
            return true;
        }

        void InitGripTracking(PuzzleGrip target, in PlayerHandObservation hand, Vector3 controlPoint)
        {
            if (target == PuzzleGrip.Gou)
            {
                lastSlideCoord = WorldToFrameLocal(GouFrame, controlPoint).x;
            }
            else if (target == PuzzleGrip.Gu)
            {
                lastSlideCoord = WorldToFrameLocal(GuFrame, controlPoint).z;
            }
            else if (target == PuzzleGrip.Knob)
            {
                lastAngle = AngleAndRadius(controlPoint, out lastOrbitRadius);
                hasLastGripYaw = TryGetHandYaw(hand, out lastGripYaw);
            }
        }

        void TickActiveGrip(
            in PlayerHandObservation hand,
            bool usable,
            Vector3 tip,
            double now,
            ref HandChannelState channel)
        {
            if (!usable)
            {
                reconfirmGrip = true;
                if (double.IsNaN(trackingLostAt)) trackingLostAt = now;
                if (now - trackingLostAt <= 0.35f) return;
                DropTracking();
                return;
            }

            bool continuityBroken = channel.pinchSource != hand.pinchSource ||
                hand.rightObserved < channel.lastObserved ||
                hand.rightObserved - channel.lastObserved > rpg.handSampleMaxAge;
            if (continuityBroken)
            {
                reconfirmGrip = true;
                if (double.IsNaN(trackingLostAt)) trackingLostAt = now;
            }

            channel.pinchSource = hand.pinchSource;
            channel.lastObserved = hand.rightObserved;
            if (!double.IsNaN(trackingLostAt) && now - trackingLostAt > 0.35f)
            {
                DropTracking();
                return;
            }

            Vector3 controlPoint = heldByRay && TryIntersectActivePlane(hand, grip, out Vector3 rayPt) ? rayPt : tip;
            if (heldByRay)
                ShowVisualRay(ResolveRayOrigin(hand), controlPoint, grip, holding: true);
            else
                UpdateTargetHighlight(grip, holding: true, lockedKnob: false);

            if (reconfirmGrip)
            {
                if (!IsGraspDown(hand))
                {
                    if (IsGraspReleased(hand, heldByFist))
                        CommitRelease(ref channel);
                    return;
                }
                InitGripTracking(grip, hand, controlPoint);
                reconfirmGrip = false;
            }
            trackingLostAt = double.NaN;

            if (IsGraspReleased(hand, heldByFist))
            {
                CommitRelease(ref channel);
                return;
            }

            bool openingToRelease = !heldByFist && !hand.systemPinch && hand.pinchValid &&
                hand.pinchDistance >= Mathf.Max(releaseFreezePinch, pinchClose + 0.004f);

            if (grip == PuzzleGrip.Gou || grip == PuzzleGrip.Gu)
            {
                UpdateTenonSlide(controlPoint, openingToRelease);
            }
            else if (grip == PuzzleGrip.Knob)
            {
                if (!IsKnobUnlocked)
                {
                    CommitRelease(ref channel);
                    return;
                }
                UpdateKnobTurn(hand, controlPoint, openingToRelease);
            }
        }

        float ApplyDampedTickDelta(float currentTick, float rawDeltaTicks)
        {
            int ticks = SafeMaxTick;
            float clampedCurrent = Mathf.Clamp(currentTick, 0f, ticks);
            if (Mathf.Abs(rawDeltaTicks) > 0.75f)
                return rawDeltaTicks;

            int nearest = Mathf.Clamp(Mathf.RoundToInt(clampedCurrent), 0, ticks);
            float distToNearest = Mathf.Abs(clampedCurrent - nearest);
            float tol = Mathf.Clamp(tickSnapTolerance, 0.05f, 0.49f);
            if (distToNearest > tol)
                return rawDeltaTicks;

            float damped = rawDeltaTicks * Mathf.Clamp(nearSlotDamping, 0.10f, 1f);
            float pullFactor = Mathf.Clamp01(dragPullStrength) * (1f - distToNearest / tol);
            float pull = (nearest - clampedCurrent) * pullFactor;
            if (Mathf.Abs(rawDeltaTicks) > 1e-5f && Mathf.Sign(damped + pull) == Mathf.Sign(rawDeltaTicks))
                return damped + pull;
            return damped;
        }

        void UpdateTenonSlide(Vector3 controlPoint, bool freezeMotion)
        {
            bool isGou = grip == PuzzleGrip.Gou;
            Transform frame = isGou ? GouFrame : GuFrame;
            Vector3 local = WorldToFrameLocal(frame, controlPoint);
            float currCoord = isGou ? local.x : local.z;

            if (freezeMotion)
            {
                lastSlideCoord = currCoord;
                return;
            }

            float delta = currCoord - lastSlideCoord;
            if (Mathf.Abs(delta) < slideJitterDeadzone)
                return;

            float rest = isGou ? gouRestLocalX : guRestLocalZ;
            float target = isGou ? gouTargetLocalX : guTargetLocalZ;
            float span = target - rest;
            if (Mathf.Abs(span) <= 1e-5f)
                return;

            int ticks = SafeMaxTick;
            float currentTick = isGou ? GouTickFloat : GuTickFloat;
            float rawDeltaTicks = (delta / span) * ticks;
            float dampedTicks = ApplyDampedTickDelta(currentTick, rawDeltaTicks);
            float nextTick = Mathf.Clamp(currentTick + dampedTicks, 0f, ticks);
            float nextNorm = Mathf.Clamp01(nextTick / ticks);

            if (isGou) gouNorm = nextNorm;
            else guNorm = nextNorm;

            if (!IsSolved && !IsKnobUnlocked && knobNorm > 0f)
            {
                knobNorm = 0f;
                knobDegrees = knobStartDegrees;
                ApplyKnobPose();
            }

            lastSlideCoord = currCoord;
            ApplyTenonPoses();
            UpdateStatusIndicator();
            NotifyUnlockStateTransition();
        }

        void UpdateKnobTurn(in PlayerHandObservation hand, Vector3 controlPoint, bool freezeMotion)
        {
            float angle = AngleAndRadius(controlPoint, out float currRadius);
            bool hasCurrYaw = TryGetHandYaw(hand, out float currYaw);

            if (freezeMotion)
            {
                lastAngle = angle;
                lastOrbitRadius = currRadius;
                if (hasCurrYaw) { lastGripYaw = currYaw; hasLastGripYaw = true; }
                return;
            }

            bool canOrbit = currRadius >= 0.032f && lastOrbitRadius >= 0.032f;
            float orbitDelta = canOrbit ? Mathf.DeltaAngle(lastAngle, angle) : 0f;
            float twistDelta = hasCurrYaw && hasLastGripYaw ? Mathf.DeltaAngle(lastGripYaw, currYaw) : 0f;

            float delta;
            if (!canOrbit)
                delta = twistDelta;
            else if (currRadius < 0.080f && hasCurrYaw && hasLastGripYaw)
                delta = Mathf.Abs(twistDelta) >= Mathf.Abs(orbitDelta) ? twistDelta : orbitDelta;
            else
                delta = orbitDelta;

            if (Mathf.Abs(delta) < turnJitterDeadzone)
                return;

            float distToTarget = Mathf.Abs(Mathf.DeltaAngle(knobDegrees, knobTargetDegrees));
            if (distToTarget <= knobSnapCaptureDegrees && Mathf.Abs(delta) <= Mathf.Max(10f, knobSnapCaptureDegrees))
                delta *= Mathf.Clamp(nearSlotDamping, 0.10f, 1f);

            float minDeg = Mathf.Min(knobStartDegrees, knobTargetDegrees);
            float maxDeg = Mathf.Max(knobStartDegrees, knobTargetDegrees);
            knobDegrees = Mathf.Clamp(knobDegrees + delta, minDeg, maxDeg);
            float span = knobTargetDegrees - knobStartDegrees;
            knobNorm = Mathf.Abs(span) > 1e-4f ? Mathf.Clamp01((knobDegrees - knobStartDegrees) / span) : 1f;

            lastAngle = angle;
            lastOrbitRadius = currRadius;
            if (hasCurrYaw) { lastGripYaw = currYaw; hasLastGripYaw = true; }
            ApplyKnobPose();
        }

        void CommitRelease(ref HandChannelState channel)
        {
            if (grip == PuzzleGrip.Gou || grip == PuzzleGrip.Gu)
            {
                bool isGou = grip == PuzzleGrip.Gou;
                int ticks = SafeMaxTick;
                float currTick = isGou ? GouTickFloat : GuTickFloat;
                float spanMeters = Mathf.Abs(isGou ? (gouTargetLocalX - gouRestLocalX) : (guTargetLocalZ - guRestLocalZ));

                Func<float, float, int?> preferredResolver = (tickVal, radius) =>
                {
                    if (isGou && IsNearIntegerTick(GuTickFloat, out int fixedGu) &&
                        TryFindPartnerX(fixedGu, tickVal, radius, out int partnerX))
                        return partnerX;
                    if (!isGou && IsNearIntegerTick(GouTickFloat, out int fixedGou) &&
                        TryFindPartnerY(fixedGou, tickVal, radius, out int partnerY))
                        return partnerY;
                    return null;
                };

                if (TrySnapTenonTickOnRelease(currTick, spanMeters, out int snappedTick, preferredResolver))
                {
                    float snappedNorm = Mathf.Clamp01((float)snappedTick / ticks);
                    if (isGou) gouNorm = snappedNorm;
                    else guNorm = snappedNorm;
                    ApplyTenonPoses();
                    UpdateStatusIndicator();
                    TenonSnapped?.Invoke(isGou);
                    NotifyUnlockStateTransition();
                }
            }
            else if (grip == PuzzleGrip.Knob)
            {
                if (IsKnobUnlocked && Mathf.Abs(Mathf.DeltaAngle(knobDegrees, knobTargetDegrees)) <= knobSnapCaptureDegrees)
                {
                    knobDegrees = knobTargetDegrees;
                    knobNorm = 1f;
                    ApplyKnobPose();
                }
            }

            if (grip != PuzzleGrip.None)
                ReleaseGrip();
            channel.armed = true;
        }

        void CheckAlignment(float deltaTime)
        {
            if (IsSolved || !IsUnlockActive) return;
            if (grip != PuzzleGrip.None || !IsPythagoreanMatch || !IsKnobAligned)
            {
                settleTimer = 0f;
                return;
            }

            settleTimer += Mathf.Max(0f, deltaTime);
            if (settleTimer < settleSeconds)
                return;

            knobDegrees = knobTargetDegrees;
            knobNorm = 1f;
            ApplyKnobPose();
            CompleteSolve();
        }

        void CompleteSolve()
        {
            if (IsSolved) return;
            IsSolved = true;
            settleTimer = 0f;
            DropTracking();
            UpdateStatusIndicator();
            EnsureLidPoseCaptured();

            bool audioHandled = audioProfile &&
                audioCuePlayer.PlayFromProfile(audioProfile, true, feedbackAudioSource, transform);
            if (publishInteractionFeedback && rpg)
                rpg.PublishInteractionFeedback(true, solvedFeedbackMessage, audioHandled);

            Solved?.Invoke();
            onSolved?.Invoke();
            CommitFlowNotification(rpg, solvedFlowNode, WorldTriggerVerbs.Solved, publishEvenWithoutNode: true);
        }

        void UpdateStatusIndicator()
        {
            if (statusRenderer)
            {
                Material targetMat = (IsKnobUnlocked || IsSolved) ? alignedIndicatorMat : lockedIndicatorMat;
                if (targetMat && statusRenderer.sharedMaterial != targetMat)
                    statusRenderer.sharedMaterial = targetMat;
            }
            scaleRulerView?.SyncFromPuzzle(this);
        }

        void NotifyUnlockStateTransition()
        {
            bool nowUnlocked = IsKnobUnlocked;
            if (nowUnlocked && !lastUnlockedCueState && !IsSolved)
            {
                if (tenonUnlockClip)
                    audioCuePlayer.PlayClip(tenonUnlockClip, 0.85f, feedbackAudioSource, transform);
                else if (audioProfile)
                    audioCuePlayer.PlayFromProfile(audioProfile, true, feedbackAudioSource, transform);
            }
            lastUnlockedCueState = nowUnlocked;
        }

        void EnsureTenonRestCaptured()
        {
            if (!gouRestCaptured && gouTenon)
            {
                Vector3 p = gouTenon.localPosition;
                gouRestLocalYZ = new Vector2(p.y, p.z);
                gouRestCaptured = true;
            }
            if (!guRestCaptured && guTenon)
            {
                Vector3 p = guTenon.localPosition;
                guRestLocalXY = new Vector2(p.x, p.y);
                guRestCaptured = true;
            }
        }

        void ApplyTenonPoses()
        {
            EnsureTenonRestCaptured();
            if (gouTenon)
                gouTenon.localPosition = new Vector3(GouCurrentLocalX, gouRestLocalYZ.x, gouRestLocalYZ.y);
            if (guTenon)
                guTenon.localPosition = new Vector3(guRestLocalXY.x, guRestLocalXY.y, GuCurrentLocalZ);
        }

        void ApplyKnobPose()
        {
            if (centerKnob)
                centerKnob.localRotation = Quaternion.Euler(0f, knobDegrees, 0f);
        }

        void EnsureLidPoseCaptured()
        {
            if (lidPoseCaptured || !rewardLid) return;
            lidRestLocalPos = rewardLid.localPosition;
            lidRestLocalRot = rewardLid.localRotation;
            lidPoseCaptured = true;
        }

        void TickLidAnimation(float deltaTime)
        {
            if (!rewardLid) return;
            EnsureLidPoseCaptured();
            float target = IsSolved ? 1f : 0f;
            if (Mathf.Approximately(lidOpenProgress, target)) return;

            float step = Mathf.Max(0f, deltaTime) / Mathf.Max(0.05f, lidOpenDuration);
            lidOpenProgress = Mathf.MoveTowards(lidOpenProgress, target, step);
            ApplyLidPose();
        }

        void ApplyLidPose()
        {
            if (!rewardLid) return;
            EnsureLidPoseCaptured();
            float t = Mathf.Clamp01(lidOpenProgress);
            float eased = t * t * (3f - 2f * t);
            Vector3 hingeInParent = lidRestLocalPos + lidRestLocalRot * lidHingeLocalOffset;
            Quaternion rot = lidRestLocalRot * Quaternion.Euler(lidOpenEuler * eased);
            Vector3 pos = hingeInParent + rot * (-lidHingeLocalOffset) + lidRestLocalRot * (lidOpenLiftLocalOffset * eased);
            rewardLid.localPosition = pos;
            rewardLid.localRotation = rot;
        }

        bool IsNearIntegerTick(float tickFloat, out int rounded)
        {
            int ticks = SafeMaxTick;
            float clamped = Mathf.Clamp(tickFloat, 0f, ticks);
            rounded = Mathf.Clamp(Mathf.RoundToInt(clamped), 0, ticks);
            return Mathf.Abs(clamped - rounded) <= Mathf.Clamp(tickSnapTolerance, 0.01f, 0.49f);
        }

        bool IsValidPair(int x, int y)
        {
            if (validPythagoreanPairs == null) return false;
            for (int i = 0; i < validPythagoreanPairs.Length; i++)
            {
                if (validPythagoreanPairs[i].x == x && validPythagoreanPairs[i].y == y)
                    return true;
            }
            return false;
        }

        bool HasValidPairWithX(int x)
        {
            if (validPythagoreanPairs == null) return false;
            for (int i = 0; i < validPythagoreanPairs.Length; i++)
            {
                if (validPythagoreanPairs[i].x == x)
                    return true;
            }
            return false;
        }

        bool HasValidPairWithY(int y)
        {
            if (validPythagoreanPairs == null) return false;
            for (int i = 0; i < validPythagoreanPairs.Length; i++)
            {
                if (validPythagoreanPairs[i].y == y)
                    return true;
            }
            return false;
        }

        bool TryFindPartnerX(int fixedY, float currX, float radius, out int bestX)
        {
            bestX = -1;
            float bestDist = radius;
            if (validPythagoreanPairs == null) return false;
            for (int i = 0; i < validPythagoreanPairs.Length; i++)
            {
                if (validPythagoreanPairs[i].y != fixedY) continue;
                int candX = Mathf.Clamp(validPythagoreanPairs[i].x, 0, SafeMaxTick);
                float d = Mathf.Abs(currX - candX);
                if (d <= bestDist)
                {
                    bestDist = d;
                    bestX = candX;
                }
            }
            return bestX >= 0;
        }

        bool TryFindPartnerY(int fixedX, float currY, float radius, out int bestY)
        {
            bestY = -1;
            float bestDist = radius;
            if (validPythagoreanPairs == null) return false;
            for (int i = 0; i < validPythagoreanPairs.Length; i++)
            {
                if (validPythagoreanPairs[i].x != fixedX) continue;
                int candY = Mathf.Clamp(validPythagoreanPairs[i].y, 0, SafeMaxTick);
                float d = Mathf.Abs(currY - candY);
                if (d <= bestDist)
                {
                    bestDist = d;
                    bestY = candY;
                }
            }
            return bestY >= 0;
        }

        Vector2Int GetDefaultValidPair()
        {
            if (validPythagoreanPairs != null && validPythagoreanPairs.Length > 0)
            {
                Vector2Int p = validPythagoreanPairs[0];
                return new Vector2Int(Mathf.Clamp(p.x, 0, SafeMaxTick), Mathf.Clamp(p.y, 0, SafeMaxTick));
            }
            return new Vector2Int(Mathf.Min(3, SafeMaxTick), Mathf.Min(4, SafeMaxTick));
        }

        Transform GouFrame => gouTenon && gouTenon.parent ? gouTenon.parent : transform;
        Transform GuFrame => guTenon && guTenon.parent ? guTenon.parent : transform;
        Transform KnobFrame => centerKnob && centerKnob.parent ? centerKnob.parent : transform;

        static Vector3 WorldToFrameLocal(Transform frame, Vector3 worldPoint) =>
            frame ? frame.InverseTransformPoint(worldPoint) : worldPoint;

        float AngleAndRadius(Vector3 point, out float planarRadius)
        {
            Transform frame = KnobFrame;
            Vector3 local = WorldToFrameLocal(frame, point) - centerKnob.localPosition;
            planarRadius = new Vector2(local.x, local.z).magnitude;
            return Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        }

        bool TryGetHandYaw(in PlayerHandObservation hand, out float yawDeg)
        {
            yawDeg = 0f;
            Transform frame = KnobFrame;
            if (!hand.gripPoseValid || !centerKnob) return false;
            Vector3 worldFwd = hand.gripRotation * Vector3.forward;
            Vector3 localDir = frame ? frame.InverseTransformDirection(worldFwd) : worldFwd;
            Vector2 planar = new Vector2(localDir.x, localDir.z);
            if (planar.sqrMagnitude < 0.04f)
            {
                Vector3 worldRight = hand.gripRotation * Vector3.right;
                localDir = frame ? frame.InverseTransformDirection(worldRight) : worldRight;
                planar = new Vector2(localDir.x, localDir.z);
            }
            if (planar.sqrMagnitude < 0.01f) return false;
            yawDeg = Mathf.Atan2(planar.x, planar.y) * Mathf.Rad2Deg;
            return true;
        }

        bool TryResolveHandTarget(
            in PlayerHandObservation hand,
            Vector3 tip,
            out PuzzleGrip hit,
            out Vector3 controlPoint,
            out bool viaRay)
        {
            if (TryResolveGrabTarget(tip, out hit))
            {
                controlPoint = tip;
                viaRay = false;
                return true;
            }

            if (enableRayTurn && TryResolveRayTarget(hand, out hit, out Vector3 rayPoint))
            {
                controlPoint = rayPoint;
                viaRay = true;
                return true;
            }

            hit = PuzzleGrip.None;
            controlPoint = tip;
            viaRay = false;
            return false;
        }

        bool TryResolveGrabTarget(Vector3 tip, out PuzzleGrip hit)
        {
            float bestDist = grabRadius;
            hit = PuzzleGrip.None;

            float dKnob = DistanceToTarget(tip, KnobHandle, centerKnob);
            float dGou = DistanceToTarget(tip, GouHandle, gouTenon);
            float dGu = DistanceToTarget(tip, GuHandle, guTenon);

            if (IsKnobUnlocked && dKnob <= bestDist)
            {
                bestDist = dKnob;
                hit = PuzzleGrip.Knob;
            }
            if (dGou < bestDist || (!IsKnobUnlocked && dGou <= bestDist))
            {
                bestDist = dGou;
                hit = PuzzleGrip.Gou;
            }
            if (dGu < bestDist)
            {
                bestDist = dGu;
                hit = PuzzleGrip.Gu;
            }
            if (!IsKnobUnlocked && dKnob <= grabRadius && (hit == PuzzleGrip.None || dKnob + 1e-4f < bestDist))
            {
                hit = PuzzleGrip.Knob;
            }

            return hit != PuzzleGrip.None;
        }

        static float DistanceToTarget(Vector3 point, Transform handle, Transform body)
        {
            float best = float.PositiveInfinity;
            if (handle)
                best = Mathf.Min(best, Vector3.Distance(point, handle.position));
            if (body)
            {
                best = Mathf.Min(best, Vector3.Distance(point, body.position));
                var cols = body.GetComponentsInChildren<Collider>(false);
                for (int i = 0; i < cols.Length; i++)
                {
                    if (!cols[i] || !cols[i].enabled) continue;
                    Vector3 closest = cols[i].ClosestPoint(point);
                    best = Mathf.Min(best, Vector3.Distance(point, closest));
                }
            }
            return best;
        }

        bool TryResolveRayTarget(in PlayerHandObservation hand, out PuzzleGrip hit, out Vector3 hitPoint)
        {
            hit = PuzzleGrip.None;
            hitPoint = default;
            if (!TryValidateRay(hand, out Ray ray))
                return false;

            float bestRayDist = rayTurnMaxDistance;
            if (TryRaycastTarget(ray, KnobHandle, centerKnob, ref bestRayDist, out hitPoint))
                hit = PuzzleGrip.Knob;
            if (TryRaycastTarget(ray, GouHandle, gouTenon, ref bestRayDist, out Vector3 gouPt))
            {
                hit = PuzzleGrip.Gou;
                hitPoint = gouPt;
            }
            if (TryRaycastTarget(ray, GuHandle, guTenon, ref bestRayDist, out Vector3 guPt))
            {
                hit = PuzzleGrip.Gu;
                hitPoint = guPt;
            }
            if (hit != PuzzleGrip.None)
            {
                if (TryIntersectActivePlane(hand, hit, out Vector3 activePlanePt))
                    hitPoint = activePlanePt;
                return true;
            }

            Transform frame = KnobFrame;
            Vector3 planeOrigin = centerKnob ? centerKnob.position : (gouTenon ? gouTenon.position : transform.position);
            Vector3 planeNormal = frame ? frame.up : Vector3.up;
            if (!TryIntersectPlane(hand, planeOrigin, planeNormal, out Vector3 planePt))
                return false;

            float rayHitRadius = Mathf.Max(grabRadius, 0.14f);
            float bestDist = rayHitRadius;

            float dKnob = DistanceToTarget(planePt, KnobHandle, centerKnob);
            if (dKnob <= bestDist)
            {
                bestDist = dKnob;
                hit = PuzzleGrip.Knob;
            }
            float dGou = DistanceToTarget(planePt, GouHandle, gouTenon);
            if (dGou < bestDist)
            {
                bestDist = dGou;
                hit = PuzzleGrip.Gou;
            }
            float dGu = DistanceToTarget(planePt, GuHandle, guTenon);
            if (dGu < bestDist)
            {
                hit = PuzzleGrip.Gu;
            }

            if (hit == PuzzleGrip.None)
                return false;

            hitPoint = planePt;
            return true;
        }

        bool TryRaycastTarget(Ray ray, Transform handle, Transform body, ref float bestDist, out Vector3 hitPt)
        {
            hitPt = default;
            bool matched = false;
            Transform root = body ? body : handle;
            if (!root) return false;

            var cols = root.GetComponentsInChildren<Collider>(false);
            for (int i = 0; i < cols.Length; i++)
            {
                if (!cols[i] || !cols[i].enabled) continue;
                if (cols[i].Raycast(ray, out RaycastHit rh, bestDist) && rh.distance >= 0.05f && rh.distance < bestDist)
                {
                    bestDist = rh.distance;
                    hitPt = rh.point;
                    matched = true;
                }
            }
            return matched;
        }

        bool TryIntersectActivePlane(in PlayerHandObservation hand, PuzzleGrip target, out Vector3 hitWorld)
        {
            Transform frame = target == PuzzleGrip.Gou ? GouFrame : target == PuzzleGrip.Gu ? GuFrame : KnobFrame;
            Vector3 origin = target == PuzzleGrip.Gou && gouTenon ? gouTenon.position
                : target == PuzzleGrip.Gu && guTenon ? guTenon.position
                : centerKnob ? centerKnob.position : transform.position;
            Vector3 normal = frame ? frame.up : Vector3.up;
            return TryIntersectPlane(hand, origin, normal, out hitWorld);
        }

        bool TryValidateRay(in PlayerHandObservation hand, out Ray ray)
        {
            ray = default;
            if (!hand.rayValid) return false;
            if (!PlayerHandObservation.Finite(hand.rayOrigin) || !PlayerHandObservation.Finite(hand.rayDirection) ||
                hand.rayDirection.sqrMagnitude < 0.25f)
                return false;
            ray = new Ray(hand.rayOrigin, hand.rayDirection.normalized);
            return true;
        }

        bool TryIntersectPlane(in PlayerHandObservation hand, Vector3 planeOrigin, Vector3 planeNormal, out Vector3 hitWorld)
        {
            hitWorld = default;
            if (!TryValidateRay(hand, out Ray ray)) return false;

            float denom = Vector3.Dot(planeNormal, ray.direction);
            if (Mathf.Abs(denom) < 0.05f) return false;

            float t = Vector3.Dot(planeOrigin - ray.origin, planeNormal) / denom;
            if (t < 0.05f || t > rayTurnMaxDistance) return false;

            hitWorld = ray.origin + ray.direction * t;
            return true;
        }

        bool TryGrip(PuzzleGrip requested)
        {
            if (!rpg || !rpg.Input.TryAcquireInteraction(this, out long claim)) return false;
            gripClaim = claim;
            grip = requested;
            return true;
        }

        void ReleaseGrip()
        {
            if (rpg && gripClaim != 0) rpg.Input.ReleaseInteraction(this, gripClaim);
            gripClaim = 0;
            grip = PuzzleGrip.None;
            heldInLeft = false;
            heldByFist = false;
            heldByRay = false;
            hasLastGripYaw = false;
            reconfirmGrip = false;
            HideVisualRayAndHighlight();
        }

        void DropTracking()
        {
            ReleaseGrip();
            ResetHandChannels();
            trackingLostAt = double.NaN;
            HideVisualRayAndHighlight();
        }

        static readonly Color RayHoverColor = new Color(1.0f, 0.81f, 0.43f, 1f);
        static readonly Color RayActiveColor = new Color(0.49f, 0.93f, 1.0f, 1f);
        static readonly Color RayLockedColor = new Color(0.88f, 0.44f, 0.35f, 1f);

        static Vector3 ResolveRayOrigin(in PlayerHandObservation hand)
        {
            if (hand.rayValid && PlayerHandObservation.Finite(hand.rayOrigin)) return hand.rayOrigin;
            if (PlayerHandObservation.Finite(hand.rightWrist)) return hand.rightWrist;
            return hand.rightTip;
        }

        void UpdateIdleVisualRay(
            in PlayerHandObservation rightHand, bool rightValid, Vector3 rightTip,
            in PlayerHandObservation leftHand, bool leftValid, Vector3 leftTip)
        {
            if (IsSolved || !IsUnlockActive || !enableRayTurn)
            {
                HideVisualRayAndHighlight();
                return;
            }

            if (rightValid && !TryResolveGrabTarget(rightTip, out _) &&
                TryResolveRayTarget(rightHand, out PuzzleGrip rHit, out Vector3 rPt))
            {
                ShowVisualRay(ResolveRayOrigin(rightHand), rPt, rHit, holding: false);
                return;
            }
            if (leftValid && !TryResolveGrabTarget(leftTip, out _) &&
                TryResolveRayTarget(leftHand, out PuzzleGrip lHit, out Vector3 lPt))
            {
                ShowVisualRay(ResolveRayOrigin(leftHand), lPt, lHit, holding: false);
                return;
            }
            HideVisualRayAndHighlight();
        }

        void ShowVisualRay(Vector3 origin, Vector3 endPoint, PuzzleGrip target, bool holding)
        {
            bool lockedKnob = target == PuzzleGrip.Knob && !IsKnobUnlocked;
            if (!rayLine)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                if (shader)
                {
                    rayMaterial = new Material(shader) { name = "GouguWristRayMat" };
                    var go = new GameObject("勾股机关 · 手腕交互射线");
                    go.transform.SetParent(transform, false);
                    rayLine = go.AddComponent<LineRenderer>();
                    rayLine.useWorldSpace = true;
                    rayLine.positionCount = 2;
                    rayLine.shadowCastingMode = ShadowCastingMode.Off;
                    rayLine.receiveShadows = false;
                    rayLine.sharedMaterial = rayMaterial;
                }
            }
            if (rayLine && rayMaterial)
            {
                Color rayColor = lockedKnob ? RayLockedColor : holding ? RayActiveColor : RayHoverColor;
                rayMaterial.color = rayColor;
                rayLine.startColor = rayColor;
                rayLine.endColor = rayColor;
                rayLine.widthMultiplier = holding ? 0.011f : 0.007f;
                rayLine.SetPosition(0, origin);
                rayLine.SetPosition(1, endPoint);
                rayLine.enabled = true;
            }
            UpdateTargetHighlight(target, holding, lockedKnob);
        }

        void UpdateTargetHighlight(PuzzleGrip target, bool holding, bool lockedKnob)
        {
            hoveredTarget = target;
            Transform root = target == PuzzleGrip.Gou ? gouTenon
                : target == PuzzleGrip.Gu ? guTenon
                : target == PuzzleGrip.Knob ? centerKnob
                : null;
            Renderer nextRenderer = root ? root.GetComponentInChildren<Renderer>(false) : null;
            if (highlightedRenderer && highlightedRenderer != nextRenderer)
            {
                highlightedRenderer.SetPropertyBlock(null);
                highlightedRenderer = null;
            }
            if (!nextRenderer) return;
            highlightedRenderer = nextRenderer;
            highlightBlock ??= new MaterialPropertyBlock();
            highlightedRenderer.GetPropertyBlock(highlightBlock);
            Material mat = highlightedRenderer.sharedMaterial;
            Color baseCol = mat && mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor")
                : mat && mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
            Color tint = lockedKnob ? RayLockedColor : holding ? RayActiveColor : RayHoverColor;
            Color mixed = Color.Lerp(baseCol, tint, holding ? 0.45f : 0.30f);
            if (mat && mat.HasProperty("_BaseColor")) highlightBlock.SetColor("_BaseColor", mixed);
            if (mat && mat.HasProperty("_Color")) highlightBlock.SetColor("_Color", mixed);
            highlightBlock.SetColor("_EmissionColor", tint * (holding ? 0.45f : 0.25f));
            highlightedRenderer.SetPropertyBlock(highlightBlock);
        }

        void HideVisualRayAndHighlight()
        {
            hoveredTarget = PuzzleGrip.None;
            if (rayLine) rayLine.enabled = false;
            if (highlightedRenderer)
            {
                highlightedRenderer.SetPropertyBlock(null);
                highlightedRenderer = null;
            }
        }

        void SubscribeRpgEvents()
        {
            if (subscribedRpg == rpg) return;
            UnsubscribeRpgEvents();
            if (!rpg) return;
            subscribedRpg = rpg;
            subscribedRpg.CheckpointRestored += RestoreFromProgress;
        }

        void UnsubscribeRpgEvents()
        {
            if (!subscribedRpg) return;
            subscribedRpg.CheckpointRestored -= RestoreFromProgress;
            subscribedRpg = null;
        }
    }
}
