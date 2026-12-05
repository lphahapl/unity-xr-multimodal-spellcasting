using System;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// Tracks HMD yaw angular speed and wrist proximity to camera FOV edges so fast turns
    /// and peripheral dropouts do not immediately drop held objects, weapons, or hand visuals.
    /// </summary>
    public sealed class HeadTurnAndFovGuard
    {
        public const float FastTurnEnterDegPerSec = 90f;
        public const float FastTurnExitDegPerSec = 40f;
        public const double TurnTailGraceSeconds = 0.25;
        public const float FovEdgeAzimuthDeg = 48f;
        public const float FovEdgePitchDownDeg = -45f;
        public const float FovEdgeMinDepth = 0.15f;
        public const double EdgeMemorySeconds = 0.40;

        bool hasHead;
        Vector3 headPos;
        Quaternion headRot = Quaternion.identity;
        Vector3 prevFwdXZ = Vector3.forward;
        double lastHeadAt = double.NegativeInfinity;
        bool isTurning;
        double turnGraceUntil = double.NegativeInfinity;
        double leftEdgeUntil = double.NegativeInfinity;
        double rightEdgeUntil = double.NegativeInfinity;

        public float SmoothedYawSpeedDeg { get; private set; }

        public void Reset()
        {
            hasHead = false;
            headPos = Vector3.zero;
            headRot = Quaternion.identity;
            prevFwdXZ = Vector3.forward;
            lastHeadAt = double.NegativeInfinity;
            SmoothedYawSpeedDeg = 0f;
            isTurning = false;
            turnGraceUntil = double.NegativeInfinity;
            leftEdgeUntil = double.NegativeInfinity;
            rightEdgeUntil = double.NegativeInfinity;
        }

        public void UpdateHead(Vector3 headPosition, Quaternion headRotation, double now)
        {
            if (!IsFinite(headPosition) || !IsFinite(headRotation) || !double.IsFinite(now)) return;
            Vector3 fwd = headRotation * Vector3.forward;
            Vector3 fwdXZ = new Vector3(fwd.x, 0f, fwd.z);
            bool hasFwdXZ = fwdXZ.sqrMagnitude > 1e-6f;
            if (hasFwdXZ) fwdXZ.Normalize();

            if (hasHead && hasFwdXZ && prevFwdXZ.sqrMagnitude > 1e-6f)
            {
                double dt = now - lastHeadAt;
                if (dt > 0.001 && dt <= 0.25)
                {
                    float rawYaw = Vector3.Angle(prevFwdXZ, fwdXZ) / (float)dt;
                    float alpha = 1f - Mathf.Exp(-(float)dt / 0.04f);
                    SmoothedYawSpeedDeg = Mathf.Lerp(SmoothedYawSpeedDeg, rawYaw, alpha);
                    if (SmoothedYawSpeedDeg >= FastTurnEnterDegPerSec)
                    {
                        isTurning = true;
                        turnGraceUntil = now + TurnTailGraceSeconds;
                    }
                    else if (isTurning)
                    {
                        if (SmoothedYawSpeedDeg < FastTurnExitDegPerSec)
                            isTurning = false;
                        else
                            turnGraceUntil = now + TurnTailGraceSeconds;
                    }
                }
            }

            headPos = headPosition;
            headRot = Quaternion.Normalize(headRotation);
            if (hasFwdXZ) prevFwdXZ = fwdXZ;
            lastHeadAt = now;
            hasHead = true;
        }

        public void ObserveHand(bool isLeft, Vector3 worldWrist, double now)
        {
            if (!hasHead || !IsFinite(worldWrist) || !double.IsFinite(now)) return;
            Vector3 local = Quaternion.Inverse(headRot) * (worldWrist - headPos);
            bool nearEdge = local.z < FovEdgeMinDepth;
            if (!nearEdge)
            {
                float azimuth = Mathf.Abs(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg);
                float horiz = Mathf.Sqrt(local.x * local.x + local.z * local.z);
                float pitch = Mathf.Atan2(local.y, Mathf.Max(0.001f, horiz)) * Mathf.Rad2Deg;
                nearEdge = azimuth > FovEdgeAzimuthDeg || pitch < FovEdgePitchDownDeg;
            }

            if (nearEdge)
            {
                if (isLeft) leftEdgeUntil = now + EdgeMemorySeconds;
                else rightEdgeUntil = now + EdgeMemorySeconds;
            }
        }

        public bool IsFastTurning(double now) =>
            double.IsFinite(now) &&
            ((isTurning && double.IsFinite(lastHeadAt) && now <= lastHeadAt + TurnTailGraceSeconds) ||
             now <= turnGraceUntil);

        public bool IsHandNearFovEdge(bool isLeft, double now) =>
            double.IsFinite(now) && now <= (isLeft ? leftEdgeUntil : rightEdgeUntil);

        public bool IsTurnOrEdgeProtected(bool isLeft, double now) =>
            IsFastTurning(now) || IsHandNearFovEdge(isLeft, now);

        public bool TryComputeParkPosition(bool isLeft, out Vector3 parkPosition)
        {
            parkPosition = Vector3.zero;
            if (!hasHead) return false;
            Vector3 fwd = headRot * Vector3.forward;
            Vector3 fwdXZ = new Vector3(fwd.x, 0f, fwd.z);
            if (fwdXZ.sqrMagnitude <= 1e-6f) fwdXZ = prevFwdXZ.sqrMagnitude > 1e-6f ? prevFwdXZ : Vector3.forward;
            else fwdXZ.Normalize();
            Vector3 rightXZ = Vector3.Cross(Vector3.up, fwdXZ);
            if (rightXZ.sqrMagnitude <= 1e-6f) rightXZ = Vector3.right;
            else rightXZ.Normalize();

            parkPosition = headPos + rightXZ * (isLeft ? -0.28f : 0.28f) - Vector3.up * 0.30f + fwdXZ * 0.25f;
            return IsFinite(parkPosition);
        }

        static bool IsFinite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        static bool IsFinite(Quaternion q) =>
            float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w) &&
            q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 1e-6f;
    }
}
