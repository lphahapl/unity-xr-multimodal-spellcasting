using System;
using UnityEngine;

namespace NarutoVR.SealLab
{
    // A recent, confirmed BothHands seal may stay active briefly while its visible shape remains consistent.
    // This class never creates a recognition or advances the entry timer.
    internal sealed class SealPoseContinuation
    {
        private readonly double maximumAgeSeconds;
        private readonly double nonLawMaximumAgeSeconds;
        private readonly bool lawOnly;
        private readonly float maximumWristOffset;
        private const float MaximumWristAngle = 28f;
        private readonly float maximumTipOffset;
        private readonly float maximumTipRmsSquared;
        private const double MinimumVelocityDt = 0.005;
        private const double MaximumVelocityDt = 0.150;
        private const float ReleaseWristSeparationFromAnchor = 0.012f;
        private const float ReleaseWristSeparationSpeed = 0.30f;
        private const float ReleaseFingerOpeningFromAnchor = 0.010f;
        private const float ReleaseFingerOpeningSpeed = 0.22f;
        private const float ReleaseTipOffsetFromAnchor = 0.014f;
        private const float ReleaseTipSpeed = 0.30f;
        private static readonly int[] Tips = { 5, 10, 15, 20, 25 };

        public SealPoseContinuation(double maximumAgeSeconds = 0.240, bool lawOnly = false,
            float maximumWristOffset = 0.024f, float maximumTipOffset = 0.030f, float maximumTipRms = 0.016f,
            double nonLawMaximumAgeSeconds = 0.150)
        {
            this.maximumAgeSeconds = maximumAgeSeconds;
            this.nonLawMaximumAgeSeconds = Math.Min(maximumAgeSeconds, nonLawMaximumAgeSeconds);
            this.lawOnly = lawOnly;
            this.maximumWristOffset = maximumWristOffset;
            this.maximumTipOffset = maximumTipOffset;
            this.maximumTipRmsSquared = maximumTipRms * maximumTipRms;
        }

        private readonly Vector3[,] localTips = new Vector3[2, 5];
        private readonly bool[,] measured = new bool[2, 5];
        private readonly Vector3[,] previousLocalTips = new Vector3[2, 5];
        private readonly bool[,] previousMeasured = new bool[2, 5];
        private readonly Vector3[,] scratchLocalTips = new Vector3[2, 5];
        private readonly bool[,] scratchMeasured = new bool[2, 5];
        private SealProfile anchor;
        private Vector3 relativeWrist;
        private Quaternion relativeRotation;
        private double lastConfirmed;
        private Vector3 previousRelativeWrist;
        private double previousObserved;
        private bool hasPrevious;

        internal void Clear()
        {
            anchor = null;
            hasPrevious = false;
        }

        private static bool CanMeasure(HandSnapshot hand, int joint) =>
            hand != null && hand.connected && hand.tracked && hand.fresh &&
            hand.jointValid[joint] && SealLab.FinitePose(hand.joints[joint]);

        internal void Remember(SealProfile profile, SealFrame frame, double observed)
        {
            if (maximumAgeSeconds <= 0 || !profile || profile.handMode != SealHandMode.BothHands ||
                (lawOnly && !profile.extendedPoseContinuation) ||
                !CanMeasure(frame?.left, 1) || !CanMeasure(frame.right, 1))
            {
                Clear();
                return;
            }

            var left = frame.left.joints[1];
            var right = frame.right.joints[1];
            var inverseLeft = Quaternion.Inverse(left.rotation);
            relativeWrist = inverseLeft * (right.position - left.position);
            relativeRotation = inverseLeft * right.rotation;
            previousRelativeWrist = relativeWrist;
            for (int side = 0; side < 2; side++)
            {
                var hand = side == 0 ? frame.left : frame.right;
                var wrist = hand.joints[1];
                var inverseWrist = Quaternion.Inverse(wrist.rotation);
                for (int i = 0; i < Tips.Length; i++)
                {
                    int tip = Tips[i];
                    bool ok = CanMeasure(hand, tip);
                    measured[side, i] = ok;
                    previousMeasured[side, i] = ok;
                    if (ok)
                    {
                        var local = inverseWrist * (hand.joints[tip].position - wrist.position);
                        localTips[side, i] = local;
                        previousLocalTips[side, i] = local;
                    }
                }
            }
            lastConfirmed = observed;
            previousObserved = observed;
            hasPrevious = true;
            anchor = profile;
        }

        internal bool Matches(SealProfile profile, SealFrame frame, double now, double observed)
        {
            if (!profile || profile != anchor || (lawOnly && !profile.extendedPoseContinuation))
                return false;

            bool isLaw = profile.extendedPoseContinuation;
            double ageLimit = isLaw ? maximumAgeSeconds : nonLawMaximumAgeSeconds;
            if (ageLimit <= 0 || observed < lastConfirmed || now - lastConfirmed > ageLimit ||
                !CanMeasure(frame?.left, 1) || !CanMeasure(frame.right, 1))
                return false;

            var left = frame.left.joints[1];
            var right = frame.right.joints[1];
            var inverseLeft = Quaternion.Inverse(left.rotation);
            var currentRelativeWrist = inverseLeft * (right.position - left.position);
            if (Vector3.Distance(relativeWrist, currentRelativeWrist) > maximumWristOffset ||
                Quaternion.Angle(relativeRotation, inverseLeft * right.rotation) > MaximumWristAngle)
                return false;

            double dt = observed - previousObserved;
            bool checkVelocity = hasPrevious && dt >= MinimumVelocityDt && dt <= MaximumVelocityDt;
            if (checkVelocity)
            {
                float wristSepFromAnchor = currentRelativeWrist.magnitude - relativeWrist.magnitude;
                float wristSepRate = (currentRelativeWrist.magnitude - previousRelativeWrist.magnitude) / (float)dt;
                if (wristSepFromAnchor > ReleaseWristSeparationFromAnchor && wristSepRate > ReleaseWristSeparationSpeed)
                    return false;
            }

            for (int side = 0; side < 2; side++)
            {
                var hand = side == 0 ? frame.left : frame.right;
                var wrist = hand.joints[1];
                var inverseWrist = Quaternion.Inverse(wrist.rotation);
                int visible = 0, openingCount = 0, speedCount = 0;
                bool indexVisible = false;
                float squaredSum = 0f, radialDeltaSum = 0f, radialRateSum = 0f, tipSpeedSqSum = 0f;
                for (int i = 0; i < Tips.Length; i++)
                {
                    int tip = Tips[i];
                    bool canTip = CanMeasure(hand, tip);
                    scratchMeasured[side, i] = canTip;
                    if (!canTip) continue;
                    var current = inverseWrist * (hand.joints[tip].position - wrist.position);
                    scratchLocalTips[side, i] = current;

                    if (checkVelocity && previousMeasured[side, i])
                    {
                        float stepSpeed = (current - previousLocalTips[side, i]).magnitude / (float)dt;
                        tipSpeedSqSum += stepSpeed * stepSpeed;
                        speedCount++;
                    }

                    if (!measured[side, i]) continue;
                    float squaredOffset = (current - localTips[side, i]).sqrMagnitude;
                    if (squaredOffset > maximumTipOffset * maximumTipOffset) return false;
                    squaredSum += squaredOffset;
                    visible++;
                    if (tip == 10) indexVisible = true;

                    if (checkVelocity && previousMeasured[side, i])
                    {
                        float currentLen = current.magnitude;
                        radialDeltaSum += currentLen - localTips[side, i].magnitude;
                        radialRateSum += (currentLen - previousLocalTips[side, i].magnitude) / (float)dt;
                        openingCount++;
                    }
                }
                if (visible < 3 || !indexVisible || squaredSum > visible * maximumTipRmsSquared)
                    return false;

                if (checkVelocity && openingCount > 0)
                {
                    float avgRadialDelta = radialDeltaSum / openingCount;
                    float avgRadialRate = radialRateSum / openingCount;
                    if (avgRadialDelta > ReleaseFingerOpeningFromAnchor && avgRadialRate > ReleaseFingerOpeningSpeed)
                        return false;
                }

                if (checkVelocity && !isLaw && speedCount > 0)
                {
                    float rmsTipOffset = Mathf.Sqrt(squaredSum / visible);
                    float rmsTipSpeed = Mathf.Sqrt(tipSpeedSqSum / speedCount);
                    if (rmsTipOffset > ReleaseTipOffsetFromAnchor && rmsTipSpeed > ReleaseTipSpeed)
                        return false;
                }
            }

            previousRelativeWrist = currentRelativeWrist;
            previousObserved = observed;
            hasPrevious = true;
            for (int side = 0; side < 2; side++)
            for (int i = 0; i < Tips.Length; i++)
            {
                previousMeasured[side, i] = scratchMeasured[side, i];
                if (scratchMeasured[side, i])
                    previousLocalTips[side, i] = scratchLocalTips[side, i];
            }
            return true;
        }
    }
}
