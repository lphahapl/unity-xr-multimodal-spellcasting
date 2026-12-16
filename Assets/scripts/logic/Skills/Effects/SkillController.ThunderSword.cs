using System;
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace NarutoVR.SealCombat
{
    public sealed partial class SkillController
    {
        double nextSwordLightningAt = double.NegativeInfinity;

        PreparedSkillCast PrepareThunderSword(ThunderSwordEffectDefinition settings, SkillDefinition skill)
        {
            if (!skill || skill.leftHand || !float.IsFinite(skill.durationSeconds) || skill.durationSeconds <= 0)
            { Report("雷光剑需要右手和有效持续时间"); return null; }
            if (HasOccupiedHand || !RightHandActionAllowed || !WeaponAttacker || !TryGetSwordGrip(settings.picoGripGrace > 0, out _, out _, out _, out _, out _, out _))
            { Report("当前无法使用右手雷光剑"); return null; }
            return ThunderSwordCast.Prepare(this, settings, skill.durationSeconds, skill.aimProfile);
        }

        // Build a grip from the rigid palm bones, not the SDK wrist's arbitrary local +Z.
        // Blade exits the thumb/index side of the fist; curled fingertips cannot flip it.
        internal bool TryGetSwordGrip(bool useLocalWrist, out Pose pose, out double stamp, out bool hasPalm,
            out Pose wrist, out bool wristTracked, out int palmPair)
        {
            hasPalm = false;
            palmPair = 0;
            wristTracked = useLocalWrist ? TryGetWrist(false, out wrist, out stamp) && double.IsFinite(stamp) :
                TryGetRightWeaponWrist(out wrist, out stamp);
            if (!wristTracked && useLocalWrist && WristPoseOverride == null && lab && lab.isActiveAndEnabled)
            {
                double maxAge = Mathf.Max(0.04f, lab.staleAfterSeconds);
                if (lab.xrHandsSource && lab.xrHandsSource.TryGetRootPose(false, HandNow, maxAge, out wrist, out stamp))
                {
                    wristTracked = true;
                    pose = wrist;
                    return false;
                }
                if (TryGetExtHandGripPose(maxAge, out wrist, out stamp))
                {
                    wristTracked = true;
                    pose = wrist;
                    return false;
                }
            }
            pose = wrist;
            if (!wristTracked) return false;
            if (WristPoseOverride == null)
            {
                var hand = lab.Frame.right;
                bool Joint(HandJointId id, out Vector3 point)
                {
                    int i=(int)id; point=default;
                    if(i>=hand.jointValid.Length || i>=hand.joints.Length || !hand.jointValid[i] ||
                        !NarutoVR.SealLab.SealLab.FinitePose(hand.joints[i])) return false;
                    point=lab.recordingOrigin.TransformPoint(hand.joints[i].position); return true;
                }
                bool hasCenter = Joint(HandJointId.HandPalm, out var center);
                if (Joint(HandJointId.HandIndex1, out var index) && Joint(HandJointId.HandPinky1, out var pinky))
                {
                    Vector3 blade = index - pinky, fingers = (index + pinky) * .5f - wrist.position;
                    Vector3 normal = Vector3.Cross(blade, fingers);
                    if (blade.sqrMagnitude < .0001f || normal.sqrMagnitude < 1e-8f) return false;
                    pose = new Pose(hasCenter ? center : wrist.position + fingers * .5f, Quaternion.LookRotation(blade, normal));
                    palmPair = 0b1001;
                }
                else
                {
                    if (!useLocalWrist || !hasCenter ||
                        !SealLab.SealFeatureExtractor.TryPicoPalmAxes(hand, out var fingers, out var normal, out palmPair)) return false;
                    var axes = lab.recordingOrigin.rotation;
                    var blade = Vector3.Cross(fingers, normal);
                    pose = new Pose(center, axes * Quaternion.LookRotation(blade, normal));
                }
                hasPalm=true;
                return true;
            }
            pose.position += pose.rotation * new Vector3(0, 0, .04f);
            return true;
        }

        bool TryGetExtHandGripPose(double maxAge, out Pose worldPose, out double stamp)
        {
            worldPose = default;
            stamp = 0;
            foreach (var device in InputSystem.devices)
            {
                if (!(device is HandInteractionProfile.HandInteraction hand) || !hand.enabled ||
                    !hand.usages.Contains(CommonUsages.RightHand) ||
                    Math.Abs(hand.lastUpdateTime - HandNow) > maxAge) continue;
                var state = hand.devicePose.ReadValue();
                const UnityEngine.XR.InputTrackingState PoseMask =
                    UnityEngine.XR.InputTrackingState.Position | UnityEngine.XR.InputTrackingState.Rotation;
                if (!state.isTracked || (state.trackingState & PoseMask) != PoseMask) continue;
                var local = new Pose(state.position, state.rotation);
                var transformer = lab.xrHandsSource && lab.xrHandsSource.rightHand
                    ? lab.xrHandsSource.rightHand.TrackingToWorldTransformer
                    : null;
                Pose candidate = transformer != null
                    ? transformer.ToWorldPose(local)
                    : (lab.recordingOrigin
                        ? new Pose(lab.recordingOrigin.TransformPoint(local.position), lab.recordingOrigin.rotation * local.rotation)
                        : local);
                if (!NarutoVR.SealLab.SealLab.FinitePose(candidate)) continue;
                worldPose = candidate;
                stamp = hand.lastUpdateTime;
                return true;
            }
            return false;
        }

        internal bool TryApplySwordLightning(SkillHitResult hit, ThunderSwordEffectDefinition settings)
        {
            double now = Now;
            if (now < nextSwordLightningAt || !hit.CanTriggerLightning) return false;
            // Reserve before notifying enemies. Their damage listeners can re-enter skill code.
            double previous = nextSwordLightningAt;
            nextSwordLightningAt = now + settings.lightningCooldown;
            if (hit.Enemy.ReceiveHit("thunder-bolt:" + Guid.NewGuid().ToString("N"),
                settings.lightningDamage, settings.lightningPoise, null, WeaponAttacker)) return true;
            nextSwordLightningAt = previous;
            return false;
        }

        internal bool TryGetWeaponWavePreview(Vector3 origin, float radius, float reach, SkillAimProfile profile, out FireballAim aim)
        {
            aim = default;
            if (!RightHandActionAllowed || !TryGetAimRay(origin, profile, radius, reach, out var point, out var direction, out float distance)) return false;
            distance = Mathf.Min(reach,distance);
            Vector3 endpoint = origin + direction * distance;
            if (!WeaponOriginClear(origin,radius)) return false;
            bool blocked=false;
            float nearest = distance;
            int count=Physics.SphereCastNonAlloc(origin,radius,direction,throwSweeps,distance,WeaponHitMask,QueryTriggerInteraction.Collide);
            bool incomplete=count==throwSweeps.Length;
            if(incomplete) blocked=true;
            for(int i=0;i<count;i++)
            {
                var hit=throwSweeps[i];
                if(IgnoreThrowCollider(hit.collider) || hit.distance>nearest) continue;
                nearest=hit.distance; endpoint=origin+direction*nearest;
                blocked=incomplete || !new SkillHitTarget(hit.collider).IsTarget;
            }
            aim=new FireballAim(origin,direction,point,endpoint,blocked); return true;
        }

        internal bool WeaponOriginClear(Vector3 origin, float radius) =>
            WeaponOriginClear(origin, radius, radius, out _);

        bool WeaponOriginClear(Vector3 origin, float radius, float spawnRadius, out Collider blocker)
        {
            // The wrist can cross a thin wall while the headset stays on the near side.
            Vector3 from = WeaponAttacker.position;
            if (WeaponOverlapBlocked(from, radius, out blocker) || WeaponOverlapBlocked(origin, spawnRadius, out blocker)) return false;
            Vector3 delta = origin - from;
            float distance = delta.magnitude;
            if (distance < .001f) return true;
            int count = Physics.SphereCastNonAlloc(from, radius, delta / distance, throwSweeps, distance,
                WeaponHitMask, QueryTriggerInteraction.Ignore);
            if (count == throwSweeps.Length) return false;
            for (int i = 0; i < count; ++i)
                if (BlocksWeaponOrigin(throwSweeps[i].collider)) { blocker = throwSweeps[i].collider; return false; }
            return true;
        }

        bool WeaponOverlapBlocked(Vector3 point, float radius, out Collider blocker)
        {
            blocker = null;
            int count = Physics.OverlapSphereNonAlloc(point, radius, throwOverlaps, WeaponHitMask, QueryTriggerInteraction.Ignore);
            if (count == throwOverlaps.Length) return true;
            for (int i = 0; i < count; ++i)
                if (BlocksWeaponOrigin(throwOverlaps[i])) { blocker = throwOverlaps[i]; return true; }
            return false;
        }

        bool BlocksWeaponOrigin(Collider c) => !IgnoreThrowCollider(c) && !new SkillHitTarget(c).IsTarget;
    }
}
