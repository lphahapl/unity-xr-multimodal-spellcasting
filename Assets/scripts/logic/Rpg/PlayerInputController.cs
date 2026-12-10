using System;
using NarutoVR.SealLab;
using Oculus.Interaction.Input;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>玩家本次观测的世界坐标、来源、逐手时间戳与捏合通道；判定阈值由动作的使用方提供。</summary>
    public struct PlayerHandObservation
    {
        public bool tipUnavailable,systemPinch,systemPressed,pinchTransition;
        public string raySource,pinchSource;
        public bool PinchDown(float closeDistance)=>pinchValid && !pinchTransition && (systemPinch?systemPressed:pinchDistance<=closeDistance);
        public bool PinchUp(float openDistance)=>pinchValid && !pinchTransition && (systemPinch?!systemPressed:pinchDistance>=openDistance);
        public bool leftValid, leftClosed, rightValid, rightPointing, rightOpen, rightClosed, leftPointing, wristFacing;
        public double leftObserved, rightObserved;
        public Vector3 leftWrist, rightTip, rayOrigin, rayDirection, headPosition, headForward;
        public Vector3 rightWrist, rightPalmNormal;
        public bool rightIndexRayValid;
        public Vector3 rightIndexDirection;
        public bool gripPoseValid;
        public Vector3 gripPosition;
        public Quaternion gripRotation;
        public bool rightPalmValid;
        public Quaternion leftRotation, mountRotation;
        public bool mountValid;
        public bool rayValid, rayAnchorValid, pinchValid;
        public float pinchDistance;
        public string source;
        public static bool Fresh(bool valid, double observed, double now, double maxAge) => valid && double.IsFinite(observed) && now >= observed && now-observed <= maxAge;
        public static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    }

    /// <summary>单个玩家的手部采样、输入占用和跨帧请求代次。</summary>
    public sealed class PlayerInputController
    {
        const float PointingPinchClearDistance = .035f;
        readonly LinearRpgController player;
        UnityEngine.Object interactionOwner;
        UnityEngine.Object passengerTransitOwner;
        internal bool PassengerTransitActive => passengerTransitOwner;
        internal bool TryBeginPassengerTransit(UnityEngine.Object owner)
        {
            if (!owner || passengerTransitOwner) return false;
            passengerTransitOwner = owner;
            InvalidateRequests();
            return true;
        }
        internal void EndPassengerTransit(UnityEngine.Object owner)
        {
            if (!ReferenceEquals(owner, passengerTransitOwner)) return;
            passengerTransitOwner = null;
            InvalidateRequests();
        }
        long activeClaim, nextClaim;
        string observationSource;
        double inputReadyAt = double.NegativeInfinity;
        OfficialHandPoseDetector handPoses;
        readonly WristRayStabilizer leftNavRayStabilizer = new();
        readonly WristRayStabilizer leftInteractRayStabilizer = new();
        readonly WristRayStabilizer rightInteractRayStabilizer = new();
        public long Generation { get; private set; }
        public string HandPoseStatus => handPoses?.Status ?? "官方手形：等待初始化";
        public bool UiOwnsInput => (player.wristMenu && player.wristMenu.OwnsInput) ||
            (NarutoVR.SealCombat.UI.UIManager.HasInstance && NarutoVR.SealCombat.UI.UIManager.Instance.HasBlockingMenuOpen);
        public bool InteractionOwnsHand => interactionOwner;
        public HandPickupQuery Pickups { get; }
        public HeadTurnAndFovGuard TurnGuard { get; } = new();
        public PlayerHandObservation LeftPickupHand { get; internal set; }
        public PlayerHandObservation LatestHand { get; private set; }
        NarutoVR.SealLab.SealLab Tracking => player.handTracking ? player.handTracking : player.skills ? player.skills.lab : null;
        bool RightHandHeld => player.skills && player.skills.effects && player.skills.effects.HasRightHeldObject;
        internal bool RightHandBlocksMotionGesture => InteractionOwnsHand || (RightHandHeld && !player.skills.effects.HasRightThrowObject);
        internal NavigationHandInput SampleHands(double now)
        {
            if (player && player.locomotion && player.locomotion.head)
                TurnGuard.UpdateHead(player.locomotion.head.position, player.locomotion.head.rotation, now);
            var frame = Tracking ? Tracking.Frame : null;
            if (frame != null && frame.source != null)
            {
                if (observationSource != null && observationSource != frame.source) Invalidate();
                observationSource = frame.source;
            }
            var navigation = ReadNavigationFrame(frame, now);
            if (navigation.leftValid) TurnGuard.ObserveHand(true, navigation.leftWrist, now);
            if (navigation.rightValid) TurnGuard.ObserveHand(false, navigation.rightWrist, now);
            LatestHand = ReadHandFrame(navigation, frame, now);
            var left = ReadHandFrame(navigation, frame, now, true);
            Pickups.Evaluate(left, LatestHand, now);
            return navigation;
        }
        internal PlayerInputController(LinearRpgController player) { this.player = player; Pickups = new HandPickupQuery(player); }
        public bool IsCurrent(long generation) => generation == Generation && player && player.CanAct;
        internal void InvalidateRequests(bool clearMatch = false)
        {
            Generation++;
            if (player.skills) player.skills.AdvanceInputOwnership(clearMatch);
        }
        internal void Invalidate(UnityEngine.Object retainedInteraction = null)
        {
            InvalidateRequests();
            inputReadyAt = Time.realtimeSinceStartupAsDouble;
            if (!retainedInteraction || !ReferenceEquals(retainedInteraction, interactionOwner))
            {
                interactionOwner = null;
                activeClaim = 0;
            }
            LatestHand = LeftPickupHand = default;
            Pickups.Reset();
            TurnGuard.Reset();
            handPoses?.Reset();
            leftNavRayStabilizer.Reset();
            leftInteractRayStabilizer.Reset();
            rightInteractRayStabilizer.Reset();
        }

        public bool CanCast(out string reason) => CanCast(out reason, includeWristMenu: true);

        // Reading the spell ledger temporarily owns menu input. Its cells should still report
        // which spells will be ready when the player lowers the menu.
        internal bool CanCast(out string reason, bool includeWristMenu)
        {
            reason = player.StateCommitInProgress ? "玩家状态正在提交" : !player.CanAct ? "当前无法施法" : PassengerTransitActive ? "吊篮运行中" : player.GlyphBlocksCombat ? "墨规笔占用输入" : includeWristMenu && UiOwnsInput ? "正在操作教学界面；手部恢复中立后再施法" :
                InteractionOwnsHand ? "右手正在操作机关或持有物品" :
                player.locomotion && player.locomotion.NavigationActive ? "导航准备中：放下左手后再开始结印或吟唱" : null;
            return reason == null;
        }
        public bool CanMove(bool dodge, out string reason)
        {
            reason = MovementBlockReason;
            if (reason == null && dodge && (InteractionOwnsHand || RightHandHeld))
                reason = "右手正在持有物品，先释放或收起再闪避";
            return reason == null;
        }
        public bool CanInteract(out string reason)
        {
            reason = player.StateCommitInProgress ? "玩家状态正在提交" : !player.CanAct ? "角色当前不能操作物品" : PassengerTransitActive ? "吊篮运行中" : UiOwnsInput ? "腕部界面占用输入" :
                InteractionOwnsHand || RightHandHeld
                    ? "右手已持有物品" : null;
            return reason == null;
        }
        public bool CanCancel(out string reason)
        {
            reason = !player.IsReady ? "关卡未就绪" : PassengerTransitActive ? "吊篮运行中" : null;
            return reason == null;
        }
        public string MovementBlockReason
        {
            get
            {
                if (player.StateCommitInProgress) return "玩家状态正在提交";
                if (!player.IsReady || player.Player == null) return "关卡未就绪";
                if (player.InputPaused || Time.timeScale <= 0) return "游戏已暂停，恢复播放后才能移动";
                if (!player.Player.Alive) return "生命为零，点击「恢复检查点」后可继续移动";
                if (PassengerTransitActive) return "吊篮运行中，停稳后可移动";
                return UiOwnsInput ? "腕部界面占用输入，请先结束点击或拖动并关闭主菜单" : null;
            }
        }

        public bool TryAcquireInteraction(UnityEngine.Object claimant, out long claim)
        {
            claim = 0;
            if (!claimant || !CanInteract(out _)) return false;
            interactionOwner = claimant;
            activeClaim = claim = ++nextClaim;
            InvalidateRequests(true);
            return true;
        }
        public bool OwnsInteraction(UnityEngine.Object claimant, long claim) =>
            claim != 0 && claim == activeClaim && ReferenceEquals(interactionOwner, claimant);
        public void ReleaseInteraction(UnityEngine.Object claimant, long claim)
        {
            if (!OwnsInteraction(claimant, claim)) return;
            interactionOwner = null;
            activeClaim = 0;
            InvalidateRequests(true);
        }
        public NavigationHandInput ReadNavigationFrame(double now) => ReadNavigationFrame(Tracking ? Tracking.Frame : null, now);

        NavigationHandInput ReadNavigationFrame(SealFrame frame, double now)
        {
            var result = new NavigationHandInput();
            if (frame == null) { handPoses?.Reset(); return result; }
            if (handPoses == null) handPoses = new OfficialHandPoseDetector(player.handPoseSettings);
            bool picoLocalTracking = Tracking.PicoMatching;
            handPoses.Update(frame, Tracking.Features, now, player.locomotion.gestures.sampleMaxAge,
                player.locomotion.gestures.sampleMaxGap, inputReadyAt, picoLocalTracking, picoLocalTracking);
            result.leftPartialEvidence = picoLocalTracking;
            result.steamVrSprintTransition = Tracking.SteamVrSprintTransition;
            result.leftObserved = frame.left.observedAt; result.rightObserved = frame.right.observedAt;
            result.leftValid = Wrist(frame.left, now, picoLocalTracking, out result.leftWrist);
            result.rightValid = Wrist(frame.right, now, picoLocalTracking, out result.rightWrist);
            int index = (int)HandJointId.HandIndexTip;
            if (result.leftValid && frame.left.jointValid[index]) result.leftIndex = World(frame.left.joints[index].position);
            bool hasIndexTip = frame.left.jointValid[index];
            bool leftPoseReady = result.leftValid && (hasIndexTip || picoLocalTracking) && handPoses.Left.valid;
            result.leftPointing = leftPoseReady && hasIndexTip && handPoses.Left.pointing;
            result.leftNavigationPointing = leftPoseReady && hasIndexTip && handPoses.Left.navigationPointing;
            result.leftPoseUnconfirmed = !leftPoseReady;
            result.leftClosed = leftPoseReady && handPoses.Left.closed;
            result.leftOpen = leftPoseReady && (handPoses.Left.open || (picoLocalTracking && handPoses.Left.releaseOpen));
            result.leftClenching = leftPoseReady && picoLocalTracking && handPoses.Left.clenching;
            result.leftArmedFist = leftPoseReady && picoLocalTracking && handPoses.Left.armedFist;
            int indexBase = (int)HandJointId.HandIndex1;
            int middleBase = (int)HandJointId.HandMiddle1;
            if ((result.leftClosed || result.leftArmedFist) && frame.left.jointValid[indexBase] && frame.left.jointValid[middleBase])
            {
                Vector3 knuckles = (World(frame.left.joints[indexBase].position) + World(frame.left.joints[middleBase].position)) * .5f;
                Vector3 direction = knuckles - result.leftWrist;
                float length = direction.magnitude;
                if (RpgGestureState.Finite(direction) && length >= .02f && length <= .16f)
                    result.leftFistDirection = direction / length;
            }
            Quaternion origin = Tracking.recordingOrigin ? Tracking.recordingOrigin.rotation : Quaternion.identity;
            bool previewIndex = player.locomotion.PickingGround && result.leftValid && frame.left.jointValid[index] && !result.leftOpen;
            Vector3 fallbackIndexDir = default;
            bool hasFallbackIndexDir = false;
            if ((result.leftNavigationPointing || previewIndex) && frame.left.jointValid[indexBase])
            {
                Vector3 knuckle = World(frame.left.joints[indexBase].position);
                Vector3 direction = result.leftIndex - knuckle;
                float length = direction.magnitude;
                if (RpgGestureState.Finite(direction) && length >= .02f && length <= .16f)
                {
                    fallbackIndexDir = direction / length;
                    hasFallbackIndexDir = true;
                    int middle = (int)HandJointId.HandIndex2;
                    if (previewIndex && frame.left.jointValid[middle])
                    {
                        Vector3 joint = World(frame.left.joints[middle].position);
                        Vector3 proximal = joint - knuckle, distal = result.leftIndex - joint;
                        result.leftIndexAim = proximal.sqrMagnitude > .000025f && distal.sqrMagnitude > .000025f &&
                            Vector3.Dot(proximal.normalized, distal.normalized) >= .85f;
                    }
                }
            }
            bool wantLeftRay = result.leftValid && (result.leftNavigationPointing || result.leftIndexAim);
            if (wantLeftRay)
            {
                Vector3 rawRayDir;
                if (TryBuildWristRayDirection(frame.left, result.leftWrist, picoLocalTracking, origin, out rawRayDir, out _))
                {
                    result.leftRayValid = true;
                }
                else if (hasFallbackIndexDir)
                {
                    rawRayDir = fallbackIndexDir;
                    result.leftRayValid = true;
                }
                else
                {
                    rawRayDir = default;
                }
                if (result.leftRayValid)
                {
                    // Anchor all locomotion/teleport rays cleanly at the left wrist so index-finger
                    // curling or micro-tremor never shifts the ray or teleport landing reticle.
                    result.leftRayOrigin = result.leftWrist;
                    result.leftRayDirection = leftNavRayStabilizer.Filter(rawRayDir, result.leftWrist,
                        frame.left.observedAt, frame.source, player.locomotion.gestures.sampleMaxGap,
                        pinchValid: false, pinchOpen: true);
                }
                else
                {
                    leftNavRayStabilizer.Reset();
                }
            }
            else
            {
                leftNavRayStabilizer.Reset();
            }
            result.rightOpen = result.rightValid && handPoses.Right.open;
            result.rightMotionOwnedBySpell = player.skills.effects && player.skills.effects.RightMotionOwnedBySpell;
            result.bothHandsLow = result.leftValid && result.rightValid && Math.Abs(result.leftObserved - result.rightObserved) <= SealFeatureExtractor.MaximumHandSkew &&
                result.leftWrist.y < player.locomotion.head.position.y - player.lowHandsBelowHead && result.rightWrist.y < player.locomotion.head.position.y - player.lowHandsBelowHead;
            return result;
        }
        public PlayerHandObservation ReadWristMenuFrame(NavigationHandInput navigation) =>
            ReadHandFrame(navigation, Tracking ? Tracking.Frame : null, Time.realtimeSinceStartupAsDouble);

        PlayerHandObservation ReadHandFrame(NavigationHandInput navigation, SealFrame frame, double now, bool forLeft = false)
        {
            var f = new PlayerHandObservation { leftValid = navigation.leftValid, rightValid = navigation.rightValid,
                leftObserved = navigation.leftObserved, rightObserved = navigation.rightObserved,
                leftWrist = navigation.leftWrist, leftClosed = handPoses != null && handPoses.Left.valid && handPoses.Left.closed,
                leftPointing = navigation.leftPointing, rightOpen = navigation.rightOpen,
                rightPointing = handPoses != null && handPoses.Right.valid && handPoses.Right.pointing,
                rightClosed = handPoses != null && handPoses.Right.valid && handPoses.Right.closed,
                headPosition = player.locomotion.head.position, headForward = player.locomotion.head.forward };
            if (frame == null) return f;
            bool localEvidence = Tracking.PicoMatching;
            f.source = frame.source;
            int wrist = (int)HandJointId.HandWristRoot, index = (int)HandJointId.HandIndex1,
                pinky = (int)HandJointId.HandPinky1, tip = (int)HandJointId.HandIndexTip, thumb = (int)HandJointId.HandThumbTip;
            Quaternion origin = Tracking.recordingOrigin ? Tracking.recordingOrigin.rotation : Quaternion.identity;
            var leftHand=frame.left;
            f.leftValid=leftHand.connected && leftHand.tracked && leftHand.jointValid[wrist] && leftHand.observedAt > inputReadyAt &&
                PlayerHandObservation.Fresh(leftHand.fresh,leftHand.observedAt,now,player.handSampleMaxAge);
            if(f.leftValid){
                f.leftWrist=World(leftHand.joints[wrist].position);
                f.leftValid=PlayerHandObservation.Finite(f.leftWrist);
            }
            if (f.leftValid)
            {
                f.leftRotation = origin*frame.left.joints[wrist].rotation;
                if (frame.left.jointValid[index] && frame.left.jointValid[pinky])
                {
                    Vector3 normal = Vector3.Cross(World(frame.left.joints[index].position)-f.leftWrist, World(frame.left.joints[pinky].position)-f.leftWrist);
                    Vector3 fingers = (World(frame.left.joints[index].position) + World(frame.left.joints[pinky].position)) * .5f - f.leftWrist;
                    f.mountValid = normal.sqrMagnitude > .0000001f && fingers.sqrMagnitude > .0001f;
                    if (f.mountValid) f.mountRotation = Quaternion.LookRotation(fingers, -normal);
                    // Both dorsal/palmar conventions are accepted; vendor-specific wrist axes stay in this adapter.
                    f.wristFacing = normal.sqrMagnitude > .0000001f && Mathf.Abs(Vector3.Dot(normal.normalized,(f.headPosition-f.leftWrist).normalized)) >= .2f;
                }
                if (localEvidence && !f.mountValid && SealFeatureExtractor.TryPicoPalmAxes(leftHand, out var axis, out var palmNormal, out _))
                {
                    var worldNormal = origin * palmNormal;
                    f.mountRotation = Quaternion.LookRotation(origin * axis, -worldNormal);
                    f.mountValid = true;
                    f.wristFacing = Mathf.Abs(Vector3.Dot(worldNormal, (f.headPosition - f.leftWrist).normalized)) >= .2f;
                }
            }
            // Menu input needs only the joints used by each channel. Navigation's confidence
            // includes every finger and must not suppress a valid wrist when one tip is occluded.
            var hand=forLeft ? frame.left : frame.right;
            if (forLeft)
            {
                f.rightObserved = hand.observedAt;
                f.rightOpen = navigation.leftOpen;
                f.rightPointing = f.leftPointing;
                f.rightClosed = f.leftClosed;
            }
            f.rightValid=hand.connected && hand.tracked && hand.fresh && hand.jointValid[wrist] && hand.observedAt > inputReadyAt &&
                PlayerHandObservation.Fresh(true,hand.observedAt,now,player.handSampleMaxAge);
            f.tipUnavailable=true;
            if(!f.rightValid)return f;
            Vector3 wristWorld=World(hand.joints[wrist].position);
            if(!PlayerHandObservation.Finite(wristWorld)){f.rightValid=false;return f;}
            f.rightWrist = wristWorld;
            bool hasNormal = SealFeatureExtractor.PalmNormal(hand, forLeft, out var normalInTrackingSpace);
            if (!hasNormal && localEvidence && SealFeatureExtractor.TryPicoPalmAxes(hand, out _, out var alternateNormal, out _))
            {
                normalInTrackingSpace = forLeft ? alternateNormal : -alternateNormal;
                hasNormal = true;
            }
            if (hasNormal)
            {
                f.rightPalmNormal = origin * normalInTrackingSpace;
                f.rightPalmValid = PlayerHandObservation.Finite(f.rightPalmNormal) && f.rightPalmNormal.sqrMagnitude > .9f;
            }
            if(hand.jointValid[tip]){
                f.rightTip=World(hand.joints[tip].position);
                f.tipUnavailable=!PlayerHandObservation.Finite(f.rightTip);
                int joint = (int)HandJointId.HandIndex2;
                if (!f.tipUnavailable && hand.jointValid[joint] && hand.jointValid[index])
                {
                    var knuckle = World(hand.joints[joint].position);
                    var axis = f.rightTip - knuckle;
                    var proximal = knuckle - World(hand.joints[index].position);
                    // During fist debounce the pose may still say "pointing" after the fingertip has curled.
                    f.rightIndexRayValid = PlayerHandObservation.Finite(axis) && axis.sqrMagnitude > .000025f &&
                        Vector3.Dot(proximal.normalized, axis.normalized) >= .82f;
                    if (f.rightIndexRayValid) f.rightIndexDirection = axis.normalized;
                }
            }
            int middle=(int)HandJointId.HandMiddle1;
            bool hasIndex=hand.jointValid[index],hasMiddle=hand.jointValid[middle];
            if(hasIndex || hasMiddle){
                Vector3 basePoint=hasIndex && hasMiddle ? (hand.joints[index].position+hand.joints[middle].position)*.5f
                    : hand.joints[hasIndex?index:middle].position;
                Vector3 axis=World(basePoint)-wristWorld;
                if (f.rightPalmValid && axis.sqrMagnitude >= .0004f && axis.sqrMagnitude <= .0256f &&
                    Vector3.Cross(axis.normalized, f.rightPalmNormal).sqrMagnitude > .05f)
                {
                    // Knuckles remain a rigid pen anchor while fingertips curl or unpinch.
                    f.gripPosition = World(basePoint);
                    f.gripRotation = Quaternion.LookRotation(axis, -f.rightPalmNormal);
                    f.gripPoseValid = true;
                }
            }
            if (TryBuildWristRayDirection(hand, wristWorld, localEvidence, origin, out var wristRayDir, out var wristRaySource))
            {
                f.rayOrigin = wristWorld;
                f.rayDirection = wristRayDir;
                f.rayValid = true;
                f.raySource = wristRaySource;
            }
            if(!f.tipUnavailable && hand.jointValid[thumb]){
                f.pinchDistance=Vector3.Distance(f.rightTip,World(hand.joints[thumb].position));
                f.pinchValid=float.IsFinite(f.pinchDistance);
                if(f.pinchValid)f.pinchSource="骨骼·拇食指距离";
            }
            WristHandChannels.Apply(ref f,Tracking.recordingOrigin,wristWorld,player.handSampleMaxAge,
                Tracking.xrHandsSource,(forLeft ? Tracking.leftTrackedHand : Tracking.rightTrackedHand) as IHand,forLeft);
            var stabilizer = forLeft ? leftInteractRayStabilizer : rightInteractRayStabilizer;
            if (f.rayValid && PlayerHandObservation.Finite(f.rayDirection) && f.rayDirection.sqrMagnitude > .0001f)
            {
                // Keep all VR interaction rays anchored cleanly at the wrist and stabilized against
                // index-finger curl/pinch deflection.
                f.rayOrigin = wristWorld;
                bool pinchOpen = !f.pinchValid || f.PinchUp(.054f);
                f.rayDirection = stabilizer.Filter(f.rayDirection.normalized, wristWorld, f.rightObserved,
                    f.source, player.handSampleMaxAge, f.pinchValid, pinchOpen);
            }
            else
            {
                stabilizer.Reset();
            }
            if (localEvidence)
            {
                var shape = forLeft ? handPoses.Left : handPoses.Right;
                // A measured pinch or fist wins over a temporarily straight index ray.
                f.rightPointing = PicoIndexPointing(shape, f);
            }
            f.rayAnchorValid=f.rayValid;
            return f;
        }

        bool TryBuildWristRayDirection(HandSnapshot hand, Vector3 wristWorld, bool allowPalmFallback,
            Quaternion origin, out Vector3 direction, out string source)
        {
            direction = default;
            source = null;
            int index = (int)HandJointId.HandIndex1;
            int middle = (int)HandJointId.HandMiddle1;
            int ring = (int)HandJointId.HandRing1;
            bool hasIndex = hand.jointValid[index];
            bool hasMiddle = hand.jointValid[middle];
            bool hasRing = hand.jointValid[ring];
            if (hasIndex || hasMiddle || hasRing)
            {
                // Weight the rigid middle/ring metacarpals more heavily than the index knuckle so
                // curling or pinching the index finger introduces minimal aim deflection.
                Vector3 baseLocal;
                if (hasIndex && hasMiddle && hasRing)
                {
                    baseLocal = hand.joints[index].position * .25f + hand.joints[middle].position * .50f + hand.joints[ring].position * .25f;
                    source = "骨骼·腕掌心主轴";
                }
                else if (hasMiddle && hasRing)
                {
                    baseLocal = (hand.joints[middle].position + hand.joints[ring].position) * .5f;
                    source = "骨骼·腕到中无名指根";
                }
                else if (hasIndex && hasMiddle)
                {
                    baseLocal = (hand.joints[index].position + hand.joints[middle].position) * .5f;
                    source = "骨骼·腕到双指根";
                }
                else
                {
                    int chosen = hasMiddle ? middle : hasIndex ? index : ring;
                    baseLocal = hand.joints[chosen].position;
                    source = hasMiddle ? "骨骼·腕到中指根" : hasIndex ? "骨骼·腕到食指根" : "骨骼·腕到无名指根";
                }
                Vector3 axis = World(baseLocal) - wristWorld;
                float length = axis.magnitude;
                if (PlayerHandObservation.Finite(axis) && length >= .02f && length <= .16f)
                {
                    direction = axis / length;
                    return true;
                }
            }
            if (allowPalmFallback && SealFeatureExtractor.TryPicoPalmAxes(hand, out var palmForward, out _, out _))
            {
                Vector3 worldForward = origin * palmForward;
                if (PlayerHandObservation.Finite(worldForward) && worldForward.sqrMagnitude > .0004f)
                {
                    direction = worldForward.normalized;
                    source = "骨骼·腕掌平面主轴";
                    return true;
                }
            }
            return false;
        }

        sealed class WristRayStabilizer
        {
            const float StillSmoothSeconds = .042f;
            const float MovingSmoothSeconds = .008f;
            const float FastAngularSpeedDeg = 120f;
            const float MaxWristJumpMeters = .25f;
            const double PinchLockMaxSeconds = .28;
            const float PinchLockMaxWristTravel = .045f;
            const float PinchLockMaxAngleDeg = 18f;

            bool initialized;
            bool wasOpen;
            bool pinchLocked;
            double lastObserved = double.NegativeInfinity;
            double lastOpenAt = double.NegativeInfinity;
            double lockStartAt = double.NegativeInfinity;
            string lastSource;
            Vector3 lastWrist;
            Vector3 smoothDirection;
            Vector3 lockWrist;
            Vector3 lockedDirection;

            public void Reset()
            {
                initialized = wasOpen = pinchLocked = false;
                lastObserved = lastOpenAt = lockStartAt = double.NegativeInfinity;
                lastSource = null;
                lastWrist = smoothDirection = lockWrist = lockedDirection = default;
            }

            public Vector3 Filter(Vector3 rawDirection, Vector3 wristWorld, double observed, string source,
                double maxGap, bool pinchValid, bool pinchOpen)
            {
                Vector3 raw = rawDirection.normalized;
                if (!PlayerHandObservation.Finite(raw) || raw.sqrMagnitude < .5f)
                {
                    Reset();
                    return rawDirection;
                }
                bool discontinuous = !initialized || !double.IsFinite(observed) || observed < lastObserved ||
                    (observed - lastObserved > Math.Max(.05, maxGap)) || lastSource != source ||
                    Vector3.Distance(wristWorld, lastWrist) > MaxWristJumpMeters;
                if (discontinuous)
                {
                    initialized = true;
                    lastObserved = observed;
                    lastSource = source;
                    lastWrist = wristWorld;
                    smoothDirection = raw;
                    wasOpen = !pinchValid || pinchOpen;
                    pinchLocked = false;
                    if (wasOpen) lastOpenAt = observed;
                    return smoothDirection;
                }
                if (observed == lastObserved)
                    return pinchLocked ? lockedDirection : smoothDirection;

                float dt = Mathf.Clamp((float)(observed - lastObserved), .001f, .1f);
                lastObserved = observed;
                lastWrist = wristWorld;

                if (!pinchValid || pinchOpen)
                {
                    pinchLocked = false;
                    wasOpen = true;
                    lastOpenAt = observed;
                }
                else
                {
                    if (!pinchLocked && (wasOpen || (double.IsFinite(lastOpenAt) && observed - lastOpenAt <= .15)))
                    {
                        pinchLocked = true;
                        lockStartAt = observed;
                        lockWrist = wristWorld;
                        lockedDirection = smoothDirection;
                    }
                    wasOpen = false;
                    if (pinchLocked)
                    {
                        bool holdLock = (observed - lockStartAt <= PinchLockMaxSeconds) &&
                            Vector3.Distance(wristWorld, lockWrist) <= PinchLockMaxWristTravel &&
                            Vector3.Angle(lockedDirection, raw) <= PinchLockMaxAngleDeg;
                        if (holdLock)
                            return lockedDirection;
                        pinchLocked = false;
                    }
                }

                float angleError = Vector3.Angle(smoothDirection, raw);
                float angularSpeed = angleError / Mathf.Max(dt, .016f);
                float tau = Mathf.Lerp(StillSmoothSeconds, MovingSmoothSeconds, Mathf.Clamp01(angularSpeed / FastAngularSpeedDeg));
                float alpha = 1f - Mathf.Exp(-dt / Mathf.Max(.001f, tau));
                smoothDirection = Vector3.Slerp(smoothDirection, raw, alpha).normalized;
                return smoothDirection;
            }
        }
        internal static bool PicoIndexPointing(OfficialHandPoseDetector.Result shape, in PlayerHandObservation hand) =>
            shape.navigationPointing && hand.rightIndexRayValid && !shape.closed &&
            (!hand.pinchValid || hand.PinchUp(PointingPinchClearDistance));

        public ThrowGripSample ReadThrowGrip(bool left, HandThrowSettings settings, double now)
        {
            var tracking = Tracking;
            var frame = tracking ? tracking.Frame : null;
            if (frame == null || handPoses == null) return default;
            return ThrowGripSample.Read(left ? frame.left : frame.right, tracking.recordingOrigin, left ? handPoses.Left : handPoses.Right,
                settings, now, player.locomotion.gestures.sampleMaxAge, inputReadyAt, tracking.PicoMatching);
        }
        bool Wrist(HandSnapshot h, double now, bool allowLocalWrist, out Vector3 position)
        {
            position = default; int wrist = (int)HandJointId.HandWristRoot;
            if (h == null || !h.connected || !h.tracked || !h.fresh || (!allowLocalWrist && !h.highConfidence) || !h.jointValid[wrist] ||
                h.observedAt <= inputReadyAt || now - h.observedAt < 0 || now - h.observedAt > player.locomotion.gestures.sampleMaxAge) return false;
            position = World(h.joints[wrist].position); return float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z);
        }
        Vector3 World(Vector3 position) => Tracking.recordingOrigin ? Tracking.recordingOrigin.TransformPoint(position) : position;
    }
}
