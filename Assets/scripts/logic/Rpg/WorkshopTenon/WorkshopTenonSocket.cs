using NarutoVR.SealCombat.Items;
using NeuGameMRTools.Runtime.Components;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    public sealed class WorkshopTenonSocket : SnapZone
    {
        public WorkshopTenonObjective objective;
        public Transform mouth, align, bottom;
        [Min(.01f)] public float horizontalTolerance = .16f;
        public float minVerticalOffset = -.22f;
        [Min(.01f)] public float maxVerticalOffset = .30f;
        [Range(5f, 89f)] public float maxTiltDegrees = 55f;

        public bool TryInsert(GameItemBase item)
        {
            if (!item || !objective || !objective.Accepts(item) || !mouth || !align || !bottom) return false;
            var orientation = IndexedRotation(item.transform);
            align.rotation = bottom.rotation = orientation;
            return TrySnapObject(item.gameObject);
        }

        public bool IsWithinInsertionZone(GameItemBase item) =>
            item && mouth && align && bottom && MatchesPose(item.transform, out _);

        Quaternion IndexedRotation(Transform part)
        {
            var forward = Vector3.ProjectOnPlane(part.forward, mouth.up);
            if (forward.sqrMagnitude < .0001f) forward = Vector3.ProjectOnPlane(part.right, mouth.up);
            float yaw = Vector3.SignedAngle(mouth.forward, forward, mouth.up);
            return mouth.rotation * Quaternion.Euler(0, 90 * Mathf.Round(yaw / 90), 0);
        }

        bool MatchesPose(Transform candidate, out Quaternion rotation)
        {
            var p = mouth.InverseTransformPoint(candidate.position);
            rotation = IndexedRotation(candidate);
            return Mathf.Abs(p.x) <= horizontalTolerance &&
                   Mathf.Abs(p.z) <= horizontalTolerance &&
                   p.y >= minVerticalOffset && p.y <= maxVerticalOffset &&
                   Quaternion.Angle(candidate.rotation, rotation) <= maxTiltDegrees;
        }

        protected override bool TryPrepareSnap(GameObject candidate, Quaternion? requested, ref Pose target, out string reason)
        {
            reason = "工坊主榫须持至或轻落至插口附近";
            if (!objective || !objective.Accepts(candidate.GetComponent<GameItemBase>()) || !mouth || !bottom || !align || requested.HasValue)
                return false;
            if (!MatchesPose(candidate.transform, out var rotation)) return false;
            target = new Pose(bottom.position, rotation);
            reason = null;
            return true;
        }
    }
}
