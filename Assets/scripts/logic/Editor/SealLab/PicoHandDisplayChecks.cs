using System;
using System.Collections.Generic;
using System.Linq;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealLab;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace NarutoVR.Editor
{
    public static class PicoHandDisplayChecks
    {
        [MenuItem("Tools/NarutoVR/Run PicoHandDisplay & GuiSeal Checks")]
        public static void Run()
        {
            VerifyProductionGuiAsset();
            VerifyDisplayHand(true);
            VerifyDisplayHand(false);
            Debug.Log("[PicoHandDisplayChecks] ALL CHECKS PASSED.");
        }

        static void VerifyProductionGuiAsset()
        {
            var gui = AssetDatabase.LoadAssetAtPath<SealProfile>("Assets/ScriptableObjects/手印识别配置/规印.asset");
            if (!gui) throw new Exception("Missing Assets/ScriptableObjects/手印识别配置/规印.asset");
            if (gui.holdSeconds < 0.099f) throw new Exception($"规印 holdSeconds too low: {gui.holdSeconds}");
            if (gui.pico == null || gui.pico.minimumCoverage < 0.85f)
                throw new Exception($"规印 pico.minimumCoverage too low: {gui.pico?.minimumCoverage}");

            string[] requiredEvidence =
            {
                "Both.WristDistance",
                "Both.IndexTipDistance",
                "Both.MiddleTipDistance",
                "Both.PalmAngle",
                "Both.IndexDirectionAngle",
            };
            foreach (var id in requiredEvidence)
            {
                bool present = gui.pico.evidence != null && gui.pico.evidence.Any(g => g?.anyOf != null && g.anyOf.Contains(id));
                if (!present) throw new Exception($"规印 pico.evidence missing required feature: {id}");
            }
            if (gui.pico.evidence != null && gui.pico.evidence.Any(g => g?.anyOf != null && g.anyOf.Contains("Both.ThumbTipDistance")))
                throw new Exception("规印 pico.evidence must not require Both.ThumbTipDistance (breaks gui-left-thumb-tip occlusion)");

            // Simulate an open-hand extend/retract sweep passing wrist distance + straight index curl,
            // but with open fingertips, opposite palm angle, and divergent index direction.
            var sweep = new List<SealFeature>();
            foreach (var r in gui.rules)
            {
                float val = r.featureId switch
                {
                    "Both.IndexTipDistance" => 0.28f,
                    "Both.ThumbTipDistance" => 0.25f,
                    "Both.MiddleTipDistance" => 0.30f,
                    "Both.PalmAngle" => 120f,
                    "Both.IndexDirectionAngle" => 15f,
                    _ => (r.min + r.max) * 0.5f,
                };
                sweep.Add(new SealFeature(r.featureId, "", val, true, true));
            }
            sweep.Add(new SealFeature(SealProfile.FourFingerLateralGapId, "", 0.2f, true, true));
            sweep.Add(new SealFeature(SealProfile.FourFingerAxisSpreadId, "", 5f, true, true));

            var sweepScore = SealScorer.Evaluate(gui, sweep, pico: true);
            if (sweepScore.passes)
                throw new Exception($"规印 extend/retract sweep falsely passed (score={sweepScore.score})");

            // Valid 规印 pose must still pass.
            var validPose = gui.rules.Select(r => new SealFeature(r.featureId, "", (r.min + r.max) * 0.5f, true, true)).ToList();
            validPose.Add(new SealFeature(SealProfile.FourFingerLateralGapId, "", 0.2f, true, true));
            validPose.Add(new SealFeature(SealProfile.FourFingerAxisSpreadId, "", 5f, true, true));
            var validScore = SealScorer.Evaluate(gui, validPose, pico: true);
            if (!validScore.passes)
                throw new Exception($"Valid 规印 pose rejected: {validScore.reason} (score={validScore.score}, cov={validScore.coverage})");

            // gui-left-thumb-tip occlusion regression: missing Both.ThumbTipDistance / L.Thumb.* must still pass valid pose and reject sweep.
            static List<SealFeature> WithLeftThumbTipOccluded(IEnumerable<SealFeature> src) => src
                .Select(f => f.id == "Both.ThumbTipDistance" || f.id.StartsWith("L.Thumb.", StringComparison.Ordinal)
                    ? new SealFeature(f.id, "", 0f, false, false)
                    : f)
                .ToList();

            var occludedValidScore = SealScorer.Evaluate(gui, WithLeftThumbTipOccluded(validPose), pico: true);
            if (!occludedValidScore.passes)
                throw new Exception($"gui-left-thumb-tip occluded valid 规印 pose rejected: {occludedValidScore.reason} (score={occludedValidScore.score}, cov={occludedValidScore.coverage})");

            var occludedSweepScore = SealScorer.Evaluate(gui, WithLeftThumbTipOccluded(sweep), pico: true);
            if (occludedSweepScore.passes)
                throw new Exception($"gui-left-thumb-tip occluded 规印 extend/retract sweep falsely passed (score={occludedSweepScore.score})");
        }

        static void VerifyDisplayHand(bool isLeft)
        {
            if (PicoHandDisplay.MapXRHandJointIndex(XRHandJointID.Wrist) != (int)HandJointId.HandWristRoot)
                throw new Exception($"XRHandJointID.Wrist mapped to {PicoHandDisplay.MapXRHandJointIndex(XRHandJointID.Wrist)}, expected {(int)HandJointId.HandWristRoot}");
            if (PicoHandDisplay.MapXRHandJointIndex(XRHandJointID.Palm) != (int)HandJointId.HandPalm)
                throw new Exception($"XRHandJointID.Palm mapped to {PicoHandDisplay.MapXRHandJointIndex(XRHandJointID.Palm)}, expected {(int)HandJointId.HandPalm}");
            if (PicoHandDisplay.MapXRHandJointIndex(XRHandJointID.ThumbMetacarpal) != 2 ||
                PicoHandDisplay.MapXRHandJointIndex(XRHandJointID.LittleTip) != 25)
                throw new Exception("XRHandJointID finger index mapping mismatch.");

            string prefabPath = "Packages/com.meta.xr.sdk.interaction/Runtime/UnityXR/Prefabs/Hands/" +
                (isLeft ? "UnityXRHandVisualLeft.prefab" : "UnityXRHandVisualRight.prefab");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (!prefab)
                throw new Exception($"Missing transparent HandVisual prefab at {prefabPath}");

            var instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var visual = instance.GetComponent<HandVisual>();
                if (!visual || !visual.Root)
                    throw new Exception($"HandVisual missing on {prefabPath}");

                var rig = new PicoHandDisplay.DisplayHand(visual, null, isLeft);
                rig.TakeOver();

                if (visual.enabled)
                    throw new Exception($"isLeft={isLeft}: TakeOver must disable Meta HandVisual.UpdateSkeleton");
                if (!visual.Root.gameObject.activeSelf)
                    throw new Exception($"isLeft={isLeft}: TakeOver must keep transparent HandVisual.Root active");
                if (!rig.Renderer || !rig.Renderer.sharedMaterial ||
                    !rig.Renderer.sharedMaterial.name.Contains("OculusHand", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"isLeft={isLeft}: Expected transparent OculusHand material, got {rig.Renderer?.sharedMaterial?.name}");

                // 1. Neutral open pose at a non-origin world transform -> verify 1:1 alignment (< 1mm)
                var poses = BuildNeutralPoses(isLeft, new Vector3(0.35f, 1.25f, 0.40f), Quaternion.Euler(18f, -35f, 12f));
                uint allMask = (1u << 26) - 1u;
                rig.Apply(poses, allMask, 1.0);

                if (!rig.IsVisible)
                    throw new Exception($"isLeft={isLeft}: transparent hand renderer did not enable after valid Apply");

                int[] checkJoints = { 0, 1, 5, 7, 10, 15, 20, 22, 25 };
                foreach (int j in checkJoints)
                {
                    float err = Vector3.Distance(rig.Bone(j).position, poses[j].position);
                    if (err > 1e-3f)
                        throw new Exception($"isLeft={isLeft}: joint {j} misaligned by {err * 1000f:F2} mm");
                }

                if (!rig.TryGetPalmPose(1.0, out var palmPose))
                    throw new Exception($"isLeft={isLeft}: TryGetPalmPose failed on valid frame");
                float palmErr = Vector3.Distance(palmPose.position, poses[0].position);
                if (palmErr > 1e-3f)
                    throw new Exception($"isLeft={isLeft}: TryGetPalmPose shifted from tracked palm by {palmErr * 1000f:F2} mm");

                // 2. Curled fist + 175-deg axial roll noise: positions remain 1:1 aligned, axial twist clamped <= 25 deg
                var fistPoses = (Pose[])poses.Clone();
                Vector3 cross = Vector3.Cross(poses[7].position - poses[1].position, poses[22].position - poses[1].position);
                Vector3 palmDir = (isLeft ? cross : -cross).normalized;
                Vector3 fingerDir = (poses[8].position - poses[7].position).normalized;
                Vector3 flexAxis = Vector3.Cross(fingerDir, palmDir).normalized;
                float l78 = Vector3.Distance(poses[7].position, poses[8].position);
                float l89 = Vector3.Distance(poses[8].position, poses[9].position);
                float l910 = Vector3.Distance(poses[9].position, poses[10].position);

                Quaternion q7 = Quaternion.AngleAxis(75f, flexAxis);
                Quaternion q8 = Quaternion.AngleAxis(150f, flexAxis);
                Quaternion q9 = Quaternion.AngleAxis(210f, flexAxis);
                fistPoses[7].rotation = q7 * poses[7].rotation;
                fistPoses[8].position = fistPoses[7].position + (q7 * fingerDir) * l78;
                fistPoses[8].rotation = q8 * poses[8].rotation;
                fistPoses[9].position = fistPoses[8].position + (q8 * fingerDir) * l89;
                fistPoses[9].rotation = q9 * poses[9].rotation;
                fistPoses[10].position = fistPoses[9].position + (q9 * fingerDir) * l910;

                rig.Apply(fistPoses, allMask, 1.01);
                Vector3 cleanUp = rig.Bone(7).rotation * Vector3.up;

                fistPoses[7].rotation = fistPoses[7].rotation * Quaternion.AngleAxis(175f, Vector3.forward);
                fistPoses[8].rotation = fistPoses[8].rotation * Quaternion.AngleAxis(175f, Vector3.forward);
                fistPoses[9].rotation = fistPoses[9].rotation * Quaternion.AngleAxis(175f, Vector3.forward);

                rig.Apply(fistPoses, allMask, 1.02);

                float curledTipErr = Vector3.Distance(rig.Bone(10).position, fistPoses[10].position);
                if (curledTipErr > 1e-3f)
                    throw new Exception($"isLeft={isLeft}: curled fingertip misaligned by {curledTipErr * 1000f:F2} mm");

                // Verify 175-deg axial roll did not flip index proximal's dorsal up-axis relative to clean curl
                Vector3 actualUp = rig.Bone(7).rotation * Vector3.up;
                float rollErr = Vector3.Angle(cleanUp, actualUp);
                if (rollErr > 25f)
                    throw new Exception($"isLeft={isLeft}: 175-deg axial roll noise leaked into finger bone ({rollErr:F1} deg)");

                // 3. Implausible 0.50x segment collapse must be rejected by PlausibleSegments (0.65f floor)
                var collapsePoses = (Pose[])poses.Clone();
                Vector3 seg12 = collapsePoses[13].position - collapsePoses[12].position;
                collapsePoses[13].position = collapsePoses[12].position + (Quaternion.AngleAxis(60f, flexAxis) * seg12) * 0.50f;
                Quaternion middleBeforeCollapse = rig.Bone(12).localRotation;
                Vector3 middlePosBeforeCollapse = rig.Bone(12).localPosition;
                rig.Apply(collapsePoses, allMask, 1.04);
                float middleDelta = Quaternion.Angle(middleBeforeCollapse, rig.Bone(12).localRotation);
                float middlePosDelta = Vector3.Distance(middlePosBeforeCollapse, rig.Bone(12).localPosition);
                if (middleDelta > 1e-3f || middlePosDelta > 1e-4f)
                    throw new Exception($"isLeft={isLeft}: 0.50x collapsed segment was not rejected (rot={middleDelta}, pos={middlePosDelta})");

                // 4. Single-joint occlusion (missing IndexIntermediate = 8) holds index cleanly without corrupting palm/wrist/other fingers
                Quaternion indexBeforeOcclude = rig.Bone(7).localRotation;
                Vector3 indexTipBeforeOcclude = rig.Bone(10).localPosition;
                uint occludedMask = allMask & ~(1u << 8);
                rig.Apply(poses, occludedMask, 1.06);
                if (Quaternion.Angle(indexBeforeOcclude, rig.Bone(7).localRotation) > 1e-3f ||
                    Vector3.Distance(indexTipBeforeOcclude, rig.Bone(10).localPosition) > 1e-4f)
                    throw new Exception($"isLeft={isLeft}: occluded index finger did not hold previous local pose");
                float wristErrAfterOcclude = Vector3.Distance(rig.Bone(1).position, poses[1].position);
                if (wristErrAfterOcclude > 1e-3f)
                    throw new Exception($"isLeft={isLeft}: wrist drifted during index occlusion ({wristErrAfterOcclude * 1000f:F2} mm)");

                // 5. Ballistic extrapolation during brief tracking loss, smooth reacquire, and grace limits
                rig.Apply(poses, allMask, 1.10);
                for (int k = 1; k <= 3; k++)
                {
                    var moved = BuildNeutralPoses(isLeft, new Vector3(0.35f + k * 0.03f, 1.25f, 0.40f), Quaternion.Euler(18f, -35f, 12f));
                    rig.Apply(moved, allMask, 1.10 + k * 0.015);
                }
                Vector3 beforeLoss = rig.Bone(1).position;
                rig.Expire(1.145 + 0.08, turnOrEdgeProtected: false);
                if (!rig.IsVisible)
                    throw new Exception($"isLeft={isLeft}: DisplayHand hid before NormalLostGraceSeconds during 80ms loss");
                if (rig.Bone(1).position.x <= beforeLoss.x + 0.01f)
                    throw new Exception($"isLeft={isLeft}: DisplayHand did not extrapolate wrist forward along velocity ({rig.Bone(1).position.x} vs {beforeLoss.x})");

                var resumed = BuildNeutralPoses(isLeft, new Vector3(0.50f, 1.25f, 0.40f), Quaternion.Euler(18f, -35f, 12f));
                rig.Apply(resumed, allMask, 1.23);
                rig.Apply(resumed, allMask, 1.30);
                float convergedErr = Vector3.Distance(rig.Bone(1).position, resumed[1].position);
                if (convergedErr > 1e-3f)
                    throw new Exception($"isLeft={isLeft}: DisplayHand did not converge 1:1 after reacquire ({convergedErr * 1000f:F2} mm)");

                rig.Expire(1.30 + 0.25, turnOrEdgeProtected: true);
                if (!rig.IsVisible)
                    throw new Exception($"isLeft={isLeft}: Turn-protected DisplayHand hid prematurely at 0.25s (< 0.35s)");
                rig.Expire(1.30 + 0.25, turnOrEdgeProtected: false);
                if (rig.IsVisible)
                    throw new Exception($"isLeft={isLeft}: Non-turn DisplayHand stayed visible at 0.25s (> 0.14s)");

                // 6. Release restores original HandVisual enabled state
                rig.Release();
                if (!visual.enabled)
                    throw new Exception($"isLeft={isLeft}: Release did not restore HandVisual.enabled");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        static Pose[] BuildNeutralPoses(bool isLeft, Vector3 worldOffset, Quaternion worldRotation)
        {
            var skeleton = isLeft ? HandSkeleton.DefaultLeftSkeleton : HandSkeleton.DefaultRightSkeleton;
            var poses = new Pose[26];
            poses[1] = new Pose(worldOffset, worldRotation);
            for (int i = 0; i < 26; i++)
            {
                if (i == 1) continue;
                int p = skeleton.joints[i].parent;
                if (p < 0 || p >= 26)
                {
                    var local = skeleton.joints[i].pose;
                    poses[i] = new Pose(worldOffset + worldRotation * local.position, worldRotation * local.rotation);
                }
                else
                {
                    var parentPose = poses[p];
                    var local = skeleton.joints[i].pose;
                    poses[i] = new Pose(parentPose.position + parentPose.rotation * local.position, parentPose.rotation * local.rotation);
                }
            }
            return poses;
        }
    }
}
