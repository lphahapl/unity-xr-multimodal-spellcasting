using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealLab;
using Oculus.Interaction.Input;
using UnityEngine;

namespace NarutoVR.SealCombat.Diagnostics
{
    /// <summary>
    /// Evaluates raw SealFrame + SealFeature snapshots through the exact OfficialHandPoseDetector
    /// and PICO locomotion state rules, producing complete per-frame capture records.
    /// </summary>
    public sealed class LocomotionCaptureEvaluator
    {
        public const double SampleMaxAge = 0.15;
        public const double SampleMaxGap = 0.18;
        public const float DefaultDropBelowHead = 0.65f;
        public const float PicoDropBelowHead = 0.78f;
        public const float LowHandsBelowHead = 0.55f;
        public const float PicoPointToFistSeconds = 1.00f;
        public const float PicoWalkGraceSeconds = 0.22f;
        public const float PicoClenchBridgeSeconds = 0.38f;
        public const float PicoSprintArmSeconds = 0.06f;

        readonly OfficialHandPoseDetector detector;
        readonly RpgGestureState gestureState = new(new RpgGestureSettings());
        readonly SealFeatureExtractor extractor = new();
        readonly List<SealFeature> extractedFeatures = new(64);
        readonly string[] leftCurlIds = new string[4];
        readonly string[] leftFlexIds = new string[4];
        readonly string[] rightCurlIds = new string[4];
        readonly string[] rightFlexIds = new string[4];

        double lastPointAt = double.NegativeInfinity;
        double walkStartedAt = double.NegativeInfinity;
        bool walking;
        bool lastWalkWasSprint;
        Vector3 walkHeading = Vector3.forward;

        public OfficialHandPoseDetector.Result LeftResult => detector.Left;
        public OfficialHandPoseDetector.Result RightResult => detector.Right;
        public bool SealProtectionActive => gestureState.SealProtectionActive;
        public bool LeftRayValid { get; private set; }
        public Vector3 LeftRayOrigin { get; private set; }
        public Vector3 LeftRayDirection { get; private set; }
        public bool RightRayValid { get; private set; }
        public Vector3 RightRayOrigin { get; private set; }
        public Vector3 RightRayDirection { get; private set; }

        public LocomotionCaptureEvaluator(BasicHandPoseSettings settings)
        {
            if (!settings) throw new ArgumentNullException(nameof(settings));
            detector = new OfficialHandPoseDetector(settings);
            for (int i = 0; i < 4; i++)
            {
                string finger = ((HandFinger)(i + 1)).ToString();
                leftCurlIds[i] = $"L.{finger}.Curl";
                leftFlexIds[i] = $"L.{finger}.Flexion";
                rightCurlIds[i] = $"R.{finger}.Curl";
                rightFlexIds[i] = $"R.{finger}.Flexion";
            }
        }

        public void Reset()
        {
            detector.Reset();
            gestureState.Reset();
            lastPointAt = double.NegativeInfinity;
            walkStartedAt = double.NegativeInfinity;
            walking = false;
            lastWalkWasSprint = false;
            walkHeading = Vector3.forward;
            LeftRayValid = RightRayValid = false;
        }

        public LocomotionCaptureRecord Evaluate(
            SealFrame frame,
            IReadOnlyList<SealFeature> preExtractedFeatures,
            Transform origin,
            Vector3 headPos,
            Vector3 headForward,
            float leftPinchStrength,
            float rightPinchStrength,
            bool picoMode,
            double now)
        {
            var record = new LocomotionCaptureRecord
            {
                timestamp = now,
                utc = DateTime.UtcNow.ToString("O")
            };

            if (frame == null)
            {
                Reset();
                record.locomotionState = "untracked";
                return record;
            }

            IReadOnlyList<SealFeature> features = preExtractedFeatures;
            if (features == null)
            {
                extractor.Extract(frame, extractedFeatures, picoMode);
                features = extractedFeatures;
            }

            detector.Update(frame, features, now, SampleMaxAge, SampleMaxGap,
                double.NegativeInfinity, picoMode, picoMode);

            Quaternion originRot = origin ? origin.rotation : Quaternion.identity;
            Vector3 normHeadFwd = headForward.sqrMagnitude > 1e-6f ? headForward.normalized : Vector3.forward;

            LeftRayValid = RightRayValid = false;
            FillHand(record.left, frame.left, true, features, leftCurlIds, leftFlexIds,
                detector.Left, origin, originRot, headPos, normHeadFwd, leftPinchStrength, picoMode, now,
                out Vector3 leftWristWorld, out Vector3 leftIndexTipWorld, out Vector3 leftRayOrigin, out Vector3 leftRayDir, out bool leftAim);
            LeftRayValid = leftAim;
            LeftRayOrigin = leftRayOrigin;
            LeftRayDirection = leftRayDir;

            FillHand(record.right, frame.right, false, features, rightCurlIds, rightFlexIds,
                detector.Right, origin, originRot, headPos, normHeadFwd, rightPinchStrength, picoMode, now,
                out Vector3 rightWristWorld, out _, out Vector3 rightRayOrigin, out Vector3 rightRayDir, out bool rightAim);
            RightRayValid = rightAim;
            RightRayOrigin = rightRayOrigin;
            RightRayDirection = rightRayDir;

            bool leftTracked = record.left.tracked;
            bool rightTracked = record.right.tracked;
            bool bothHandsLow = leftTracked && rightTracked &&
                Math.Abs(frame.left.observedAt - frame.right.observedAt) <= SealFeatureExtractor.MaximumHandSkew &&
                record.left.wristBelowHead > LowHandsBelowHead &&
                record.right.wristBelowHead > LowHandsBelowHead;

            var navInput = new NavigationHandInput
            {
                leftObserved = frame.left != null ? frame.left.observedAt : 0,
                rightObserved = frame.right != null ? frame.right.observedAt : 0,
                leftValid = leftTracked,
                rightValid = rightTracked,
                leftWrist = leftWristWorld,
                leftIndex = leftIndexTipWorld,
                rightWrist = rightWristWorld,
                leftPartialEvidence = picoMode,
                leftPointing = leftTracked && detector.Left.valid && detector.Left.pointing,
                leftNavigationPointing = leftTracked && detector.Left.valid && detector.Left.navigationPointing,
                leftClosed = leftTracked && detector.Left.valid && detector.Left.closed,
                leftOpen = leftTracked && detector.Left.valid && (detector.Left.open || (picoMode && detector.Left.releaseOpen)),
                leftPoseUnconfirmed = !(leftTracked && detector.Left.valid),
                leftArmedFist = leftTracked && detector.Left.valid && picoMode && detector.Left.armedFist,
                leftRayValid = leftAim,
                leftRayOrigin = leftRayOrigin,
                leftRayDirection = leftRayDir,
                rightOpen = rightTracked && detector.Right.valid && detector.Right.open,
                bothHandsLow = bothHandsLow
            };

            if ((navInput.leftClosed || navInput.leftArmedFist) && frame.left.jointValid[(int)HandJointId.HandIndex1] && frame.left.jointValid[(int)HandJointId.HandMiddle1])
            {
                Vector3 knuckles = (World(origin, frame.left.joints[(int)HandJointId.HandIndex1].position) +
                    World(origin, frame.left.joints[(int)HandJointId.HandMiddle1].position)) * 0.5f;
                Vector3 fistDir = knuckles - leftWristWorld;
                float len = fistDir.magnitude;
                if (Finite(fistDir) && len >= 0.02f && len <= 0.16f)
                    navInput.leftFistDirection = fistDir / len;
            }

            gestureState.Process(navInput, normHeadFwd, false, false, now);

            float dropLimit = picoMode ? PicoDropBelowHead : DefaultDropBelowHead;
            bool raised = leftTracked && record.left.wristBelowHead <= dropLimit;
            bool leftPoseReady = leftTracked && detector.Left.valid;
            bool fistPose = leftPoseReady && detector.Left.closed;
            bool openStop = leftPoseReady && (detector.Left.open || (picoMode && detector.Left.releaseOpen));
            bool clenching = leftPoseReady && picoMode && detector.Left.clenching;
            bool armedFist = leftPoseReady && picoMode && detector.Left.armedFist;
            bool hasPointPose = leftPoseReady && (detector.Left.pointing || (picoMode && detector.Left.navigationPointing));

            // Match PlayerInputController.ReadNavigationFrame: when leftNavigationPointing passes,
            // any valid 2-16cm HandIndex1->HandIndexTip vector drives locomotion without Dot>=0.85f gating.
            Vector3 poseRayDir = leftRayDir;
            bool poseRayOk = leftAim;
            if (!poseRayOk && hasPointPose && frame.left.jointValid[(int)HandJointId.HandIndexTip] &&
                frame.left.jointValid[(int)HandJointId.HandIndex1])
            {
                Vector3 j1 = World(origin, frame.left.joints[(int)HandJointId.HandIndex1].position);
                Vector3 d = leftIndexTipWorld - j1;
                float len = d.magnitude;
                if (Finite(d) && len >= 0.02f && len <= 0.16f)
                {
                    poseRayDir = d / len;
                    poseRayOk = true;
                }
            }
            if (poseRayOk && hasPointPose)
            {
                LeftRayValid = true;
                LeftRayOrigin = leftWristWorld;
                LeftRayDirection = poseRayDir;
            }

            Vector3 pointHeading = Vector3.zero;
            bool hasHorizontalPoint = poseRayOk && TryHorizontal(poseRayDir, out pointHeading);
            bool navigationReady = raised && hasPointPose && hasHorizontalPoint;

            bool sealProtected = gestureState.SealProtectionActive || bothHandsLow;
            bool freshLeft = leftTracked && (now - frame.left.observedAt <= SampleMaxAge);

            bool navigationActive = false;
            bool sprint = false;
            bool graceWalk = false;
            if (sealProtected)
            {
                lastPointAt = double.NegativeInfinity;
                walkStartedAt = double.NegativeInfinity;
                walking = false;
                lastWalkWasSprint = false;
            }
            else if (!freshLeft)
            {
                if (!picoMode) lastPointAt = double.NegativeInfinity;
                walkStartedAt = double.NegativeInfinity;
                walking = false;
                lastWalkWasSprint = false;
            }
            else
            {
                float pointToFist = picoMode ? Math.Max((float)SampleMaxGap, PicoPointToFistSeconds) : (float)SampleMaxGap;
                bool sprintFist = fistPose || armedFist;
                sprint = raised && sprintFist && (now - lastPointAt <= pointToFist);
                if (!sprint && navigationReady)
                    walkHeading = pointHeading;
                float graceWindow = clenching ? Math.Max(PicoWalkGraceSeconds, PicoClenchBridgeSeconds) : PicoWalkGraceSeconds;
                graceWalk = !sprint && !navigationReady && picoMode && raised && walking && !openStop &&
                    (now - lastPointAt <= graceWindow) && Finite(walkHeading) && walkHeading.sqrMagnitude > 0.5f;

                if (sprint || navigationReady || graceWalk)
                {
                    bool running = sprint || (graceWalk && lastWalkWasSprint);
                    if (sprint && TryHorizontal(navInput.leftFistDirection, out Vector3 fistHeading))
                        walkHeading = fistHeading;
                    if (!graceWalk)
                    {
                        if (!walking) walkStartedAt = now;
                        if (sprint || !picoMode || now - walkStartedAt >= PicoSprintArmSeconds)
                            lastPointAt = frame.left.observedAt;
                    }
                    walking = true;
                    lastWalkWasSprint = running;
                    navigationActive = true;
                }
                else
                {
                    if (!raised || openStop || (!picoMode && (!leftPoseReady || hasPointPose)))
                        lastPointAt = double.NegativeInfinity;
                    walkStartedAt = double.NegativeInfinity;
                    walking = false;
                    lastWalkWasSprint = false;
                }
            }

            record.navigationReady = navigationReady;
            record.navigationActive = navigationActive;
            record.fistPose = fistPose;
            record.openStop = openStop;
            record.locomotionState = ClassifyState(leftTracked, sealProtected, raised, openStop, navigationActive, lastWalkWasSprint, fistPose);
            return record;
        }

        static string ClassifyState(bool leftTracked, bool sealProtected, bool raised, bool openStop,
            bool navigationActive, bool isSprint, bool fistPose)
        {
            if (!leftTracked) return "untracked";
            if (sealProtected) return "seal_protection";
            if (!raised) return "low_wrist";
            if (openStop) return "open_stop";
            if (navigationActive) return isSprint ? "sprint" : "walk";
            if (fistPose) return "fist_no_entry";
            return "idle";
        }

        static void FillHand(
            HandCaptureData dst,
            HandSnapshot hand,
            bool isLeft,
            IReadOnlyList<SealFeature> features,
            string[] curlIds,
            string[] flexIds,
            OfficialHandPoseDetector.Result pose,
            Transform origin,
            Quaternion originRot,
            Vector3 headPos,
            Vector3 headForward,
            float externalPinchStrength,
            bool picoMode,
            double now,
            out Vector3 wristWorld,
            out Vector3 indexTipWorld,
            out Vector3 rayOrigin,
            out Vector3 rayDirection,
            out bool aimValid)
        {
            wristWorld = default;
            indexTipWorld = default;
            rayOrigin = default;
            rayDirection = default;
            aimValid = false;

            dst.detectorValid = pose.valid;
            dst.detectorPointing = pose.pointing;
            dst.detectorNavPointing = pose.navigationPointing;
            dst.detectorOpen = pose.open;
            dst.detectorReleaseOpen = pose.releaseOpen;
            dst.detectorClosed = pose.closed;
            dst.detectorDetail = pose.detail ?? "";

            int wristIdx = (int)HandJointId.HandWristRoot;
            bool tracked = hand != null && hand.connected && hand.tracked && hand.fresh &&
                hand.jointValid != null && hand.jointValid[wristIdx] &&
                double.IsFinite(hand.observedAt) && now >= hand.observedAt && now - hand.observedAt <= SampleMaxAge;

            if (tracked)
            {
                wristWorld = World(origin, hand.joints[wristIdx].position);
                tracked = Finite(wristWorld);
            }
            dst.tracked = tracked;

            if (!tracked) return;

            dst.wristPos = new[] { wristWorld.x, wristWorld.y, wristWorld.z };
            dst.wristBelowHead = headPos.y - wristWorld.y;

            int idx1 = (int)HandJointId.HandIndex1;
            int idx2 = (int)HandJointId.HandIndex2;
            int idxTip = (int)HandJointId.HandIndexTip;
            if (hand.jointValid[idxTip])
            {
                indexTipWorld = World(origin, hand.joints[idxTip].position);
                if (Finite(indexTipWorld) && hand.jointValid[idx1])
                {
                    Vector3 j1 = World(origin, hand.joints[idx1].position);
                    Vector3 overall = indexTipWorld - j1;
                    float len = overall.magnitude;
                    if (Finite(overall) && len >= 0.02f && len <= 0.16f)
                    {
                        bool straight = true;
                        if (hand.jointValid[idx2])
                        {
                            Vector3 j2 = World(origin, hand.joints[idx2].position);
                            Vector3 prox = j2 - j1;
                            Vector3 dist = indexTipWorld - j2;
                            straight = prox.sqrMagnitude > 0.000025f && dist.sqrMagnitude > 0.000025f &&
                                Vector3.Dot(prox.normalized, dist.normalized) >= 0.85f;
                        }
                        if (straight)
                        {
                            aimValid = true;
                            rayOrigin = wristWorld;
                            int mid1 = (int)HandJointId.HandMiddle1;
                            Vector3 palmBase = hand.jointValid[mid1]
                                ? (World(origin, hand.joints[idx1].position) + World(origin, hand.joints[mid1].position)) * 0.5f
                                : j1;
                            Vector3 palmAxis = palmBase - wristWorld;
                            float palmLen = palmAxis.magnitude;
                            rayDirection = Finite(palmAxis) && palmLen >= 0.02f && palmLen <= 0.16f
                                ? palmAxis / palmLen
                                : overall / len;
                        }
                    }
                }
            }
            dst.aimValid = aimValid;

            bool hasNormal = SealFeatureExtractor.PalmNormal(hand, isLeft, out Vector3 localNormal);
            if (!hasNormal && picoMode && SealFeatureExtractor.TryPicoPalmAxes(hand, out _, out Vector3 altNormal, out _))
            {
                localNormal = isLeft ? altNormal : -altNormal;
                hasNormal = true;
            }
            if (hasNormal)
            {
                Vector3 worldNormal = originRot * localNormal;
                if (Finite(worldNormal) && worldNormal.sqrMagnitude > 0.9f)
                {
                    worldNormal.Normalize();
                    dst.palmValid = true;
                    dst.palmNormalWorld = new[] { worldNormal.x, worldNormal.y, worldNormal.z };
                    dst.palmDotHeadForward = Vector3.Dot(worldNormal, headForward);
                    dst.palmDotUp = Vector3.Dot(worldNormal, Vector3.up);
                }
            }

            if (features != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    foreach (var f in features)
                    {
                        if (!dst.curlValid[i] && f.id == curlIds[i])
                        {
                            bool ok = f.valid && f.highConfidence && float.IsFinite(f.value) && f.value >= 0f && f.value <= 360f;
                            dst.curlValid[i] = ok;
                            dst.curl[i] = ok ? f.value : 0f;
                        }
                        else if (!dst.flexionValid[i] && f.id == flexIds[i])
                        {
                            bool ok = f.valid && float.IsFinite(f.value) && f.value >= 0f && f.value <= 360f;
                            dst.flexionValid[i] = ok;
                            dst.flexion[i] = ok ? f.value : 0f;
                        }
                        if (dst.curlValid[i] && dst.flexionValid[i]) break;
                    }
                }
            }

            dst.pinchStrength = ResolvePinchStrength(hand, origin, externalPinchStrength);
        }

        static float ResolvePinchStrength(HandSnapshot hand, Transform origin, float externalPinchStrength)
        {
            if (float.IsFinite(externalPinchStrength) && externalPinchStrength > 0f)
                return Mathf.Clamp01(externalPinchStrength);
            int thumbTip = (int)HandJointId.HandThumbTip;
            int indexTip = (int)HandJointId.HandIndexTip;
            if (hand != null && hand.jointValid[thumbTip] && hand.jointValid[indexTip])
            {
                Vector3 a = World(origin, hand.joints[thumbTip].position);
                Vector3 b = World(origin, hand.joints[indexTip].position);
                if (Finite(a) && Finite(b))
                    return Mathf.Clamp01(Mathf.InverseLerp(0.065f, 0.015f, Vector3.Distance(a, b)));
            }
            return 0f;
        }

        static Vector3 World(Transform origin, Vector3 localPos) =>
            origin ? origin.TransformPoint(localPos) : localPos;

        static bool Finite(Vector3 v) =>
            float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        static bool TryHorizontal(Vector3 dir, out Vector3 horizontal)
        {
            horizontal = new Vector3(dir.x, 0f, dir.z);
            float sq = horizontal.sqrMagnitude;
            if (sq <= 0.01f) { horizontal = Vector3.zero; return false; }
            horizontal /= Mathf.Sqrt(sq);
            return true;
        }
    }
}
