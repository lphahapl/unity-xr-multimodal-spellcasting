using System;
using System.Collections.Generic;
using NarutoVR.SealLab;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using Unity.XR.OpenXR.Features.PICOSupport;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Hands;
using UnityEngine.XR.OpenXR;
using MetaHand = Oculus.Interaction.Input.Hand;
using Lab = NarutoVR.SealLab.SealLab;

namespace NarutoVR.SealCombat.Rpg
{
    // Drives the scene's existing transparent HandVisual directly from XRHandSubsystem on PICO,
    // bypassing FromOpenXRHandDataSource's in-place scale division of stale joints while keeping
    // 1:1 alignment with the tracked OpenXR skeleton. Gameplay keeps the original XR sources.
    [DisallowMultipleComponent]
    public sealed class PicoHandDisplay : MonoBehaviour
    {
        readonly List<XRHandSubsystem> subsystems = new();
        readonly HeadTurnAndFovGuard turnGuard = new();
        XRHandSubsystem subsystem;
        DisplayHand left;
        DisplayHand right;
        Transform head;
        double nextBind;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnableOnPico()
        {
            if (Application.platform != RuntimePlatform.Android ||
                OpenXRSettings.Instance?.GetFeature<PICOFeature>()?.enabled != true) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                Install(SceneManager.GetSceneAt(i));
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Install(scene);

        internal static int Install(Scene scene)
        {
            int count = 0;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var player in root.GetComponentsInChildren<LinearRpgController>(true))
            {
                var lab = player.handTracking ? player.handTracking : player.skills ? player.skills.lab : null;
                var source = lab ? lab.xrHandsSource : null;
                if (!player.isActiveAndEnabled || !source || !source.IsConfigured ||
                    source.TryGetComponent<PicoHandDisplay>(out _)) continue;

                var leftVisual = FindVisual(source, source.leftHand);
                var rightVisual = FindVisual(source, source.rightHand);
                if (!leftVisual || !rightVisual)
                {
                    Debug.LogWarning("[PICO Hand Display] Chapter transparent HandVisual missing.", source);
                    continue;
                }

                DisplayHand leftRig = null, rightRig = null;
                try
                {
                    leftRig = new DisplayHand(leftVisual, source.leftHand, true);
                    rightRig = new DisplayHand(rightVisual, source.rightHand, false);
                    var driver = source.gameObject.AddComponent<PicoHandDisplay>();
                    driver.left = leftRig;
                    driver.right = rightRig;
                    driver.head = player.locomotion ? player.locomotion.head : null;
                    leftRig.TakeOver();
                    rightRig.TakeOver();
                    count++;
                }
                catch (InvalidOperationException error)
                {
                    leftRig?.Release();
                    rightRig?.Release();
                    Debug.LogWarning("[PICO Hand Display] " + error.Message, source);
                }
            }
            return count;
        }

        static HandVisual FindVisual(SealXRHandsSource source, MetaHand hand)
        {
            foreach (var visual in source.GetComponentsInChildren<HandVisual>(true))
                if (visual.transform.parent == source.transform && visual.Hand == hand && visual.Root &&
                    visual.Root != visual.transform && visual.Root.IsChildOf(visual.transform))
                    return visual;
            return null;
        }

        // Unity XR Hands swaps Wrist (index 0) and Palm (index 1) relative to OpenXR / Meta HandJointId
        // (HandPalm = 0, HandWristRoot = 1). Always map through SealXRHandsSource.MetaJointIndex.
        internal static int MapXRHandJointIndex(XRHandJointID id) => SealXRHandsSource.MetaJointIndex(id);

        void Update()
        {
            if (left == null || right == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (head) turnGuard.UpdateHead(head.position, head.rotation, now);
            left.Expire(now, turnGuard.IsTurnOrEdgeProtected(true, now));
            right.Expire(now, turnGuard.IsTurnOrEdgeProtected(false, now));
            if (subsystem != null && subsystem.running || now < nextBind) return;
            nextBind = now + .5;
            Unbind();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var candidate in subsystems)
            {
                if (!candidate.running) continue;
                subsystem = candidate;
                subsystem.updatedHands += Updated;
                subsystem.trackingLost += Lost;
                return;
            }
        }

        void Updated(XRHandSubsystem source, XRHandSubsystem.UpdateSuccessFlags flags, XRHandSubsystem.UpdateType phase)
        {
            // Single phase: do not mix pose and joint validity from two different observations.
            if (phase != XRHandSubsystem.UpdateType.BeforeRender) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if ((flags & XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints) != 0)
            {
                left.Read(source.leftHand, now);
                if (left.IsVisible) turnGuard.ObserveHand(true, left.Bone(1).position, now);
            }
            if ((flags & XRHandSubsystem.UpdateSuccessFlags.RightHandJoints) != 0)
            {
                right.Read(source.rightHand, now);
                if (right.IsVisible) turnGuard.ObserveHand(false, right.Bone(1).position, now);
            }
        }

        void Lost(XRHand hand)
        {
            // Allow Expire() to hide after StaleSeconds rather than flickering off on a 1-frame dropout.
        }

        void Unbind()
        {
            if (subsystem == null) return;
            subsystem.updatedHands -= Updated;
            subsystem.trackingLost -= Lost;
            subsystem = null;
        }

        void OnEnable()
        {
            left?.TakeOver();
            right?.TakeOver();
            nextBind = 0;
        }

        void OnDisable()
        {
            Unbind();
            left?.Release();
            right?.Release();
        }

        void OnDestroy()
        {
            left?.Release();
            right?.Release();
        }

        /// <summary>World-space visual palm. Use only to seat visible held meshes.</summary>
        public bool TryGetPalmPose(bool isLeft, out Pose pose)
        {
            var hand = isLeft ? left : right;
            if (hand != null) return hand.TryGetPalmPose(Time.realtimeSinceStartupAsDouble, out pose);
            pose = default;
            return false;
        }

        internal sealed class DisplayHand
        {
            const int JointCount = 26;
            const int Palm = 0;
            const int Wrist = 1;
            const double RecoverSeconds = .06;
            internal const double NormalLostGraceSeconds = .14;
            internal const double TurnProtectedLostGraceSeconds = .35;
            const double BallisticStartAge = .020;
            const double MaxBallisticSeconds = .14;
            const float BallisticDamping = 10f;
            const float MaxLinearVel = 4.5f;
            const float MaxAngularVelDeg = 720f;
            const double ReacquireBlendSeconds = .05;
            const int MotionHistoryCapacity = 4;
            const float MaxFingerAxialTwistDegrees = 10f;
            static readonly int[] FingerStarts = {2, 6, 11, 16, 21};
            static readonly (int a, int b)[] ScaleSegments = {(7, 22), (7, 8), (12, 13), (17, 18), (22, 23)};
            static readonly int WristScalePropertyId = Shader.PropertyToID("_WristScale");

            readonly HandVisual original;
            readonly MetaHand trackingHand;
            readonly Transform root;
            readonly SkinnedMeshRenderer skin;
            readonly MaterialPropertyBlockEditor materialEditor;
            readonly Transform[] bones = new Transform[JointCount];
            readonly Pose[] input = new Pose[JointCount];
            readonly Vector3[] longitudinalAxis = new Vector3[JointCount];
            readonly Quaternion[] authoredLocalRotation = new Quaternion[JointCount];
            readonly Vector3[] authoredPosition = new Vector3[JointCount];
            readonly float[] segmentLengths = new float[JointCount];
            readonly Quaternion[] recoveryRotation = new Quaternion[JointCount];
            readonly Vector3[] recoveryPosition = new Vector3[JointCount];
            readonly double[] recoveryStart = new double[5];
            readonly bool[] digitVisible = new bool[5];
            readonly float[] measures = new float[ScaleSegments.Length];
            readonly float[] reference = new float[ScaleSegments.Length];
            readonly Vector3[] wristHistoryPos = new Vector3[MotionHistoryCapacity];
            readonly Quaternion[] wristHistoryRot = new Quaternion[MotionHistoryCapacity];
            readonly double[] wristHistoryTime = new double[MotionHistoryCapacity];

            ITrackingToWorldTransformer trackingSpace;
            Quaternion wristToPalm = Quaternion.identity;
            Quaternion visualPalmRotation = Quaternion.identity;
            bool hasWristBasis;
            bool originalWasEnabled, originalRootWasActive, takingOver, hasScale;
            double lastWrist = double.NegativeInfinity;
            float scale = 1f;
            int wristHistoryCount, wristHistoryHead;
            bool extrapolating;
            double activeGrace = NormalLostGraceSeconds;
            Vector3 lastWristPos;
            Quaternion lastWristRot = Quaternion.identity;
            Vector3 linearVel;
            Vector3 angularAxis = Vector3.up;
            float angularSpeedDeg;
            Vector3 reacquireFromPos;
            Quaternion reacquireFromRot = Quaternion.identity;
            double reacquireStart = double.NegativeInfinity;

            internal DisplayHand(HandVisual original, MetaHand trackingHand, bool isLeft)
            {
                if (!original || !original.Root)
                    throw new InvalidOperationException("Transparent HandVisual is missing its root hierarchy.");
                this.original = original;
                this.trackingHand = trackingHand;
                root = original.Root;
                skin = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (!skin)
                    throw new InvalidOperationException("Transparent HandVisual is missing its SkinnedMeshRenderer.");
                materialEditor = root.GetComponentInChildren<MaterialPropertyBlockEditor>(true);

                var joints = original.Joints;
                if (joints == null || joints.Count < JointCount)
                    throw new InvalidOperationException("Transparent HandVisual does not expose 26 OpenXR joint transforms.");
                for (int i = 0; i < JointCount; i++)
                {
                    bones[i] = joints[i];
                    if (!bones[i])
                        throw new InvalidOperationException($"Transparent HandVisual bone missing at index {i}.");
                }

                float bindScale = root.lossyScale.x;
                if (!float.IsFinite(bindScale) || bindScale < 1e-4f) bindScale = 1f;

                for (int i = 0; i < JointCount; i++)
                {
                    authoredPosition[i] = bones[i].localPosition;
                    authoredLocalRotation[i] = bones[i].localRotation;
                    if (i >= 2 && i != 5 && i != 10 && i != 15 && i != 20 && i != 25)
                    {
                        var segment = bones[i + 1].position - bones[i].position;
                        segmentLengths[i] = segment.magnitude / bindScale;
                        longitudinalAxis[i] = segment.sqrMagnitude > 1e-8f
                            ? bones[i].InverseTransformDirection(segment.normalized).normalized
                            : Vector3.forward;
                    }
                    else
                    {
                        longitudinalAxis[i] = Vector3.forward;
                    }
                }

                for (int i = 0; i < ScaleSegments.Length; i++)
                {
                    var (a, b) = ScaleSegments[i];
                    reference[i] = Vector3.Distance(bones[a].position, bones[b].position) / bindScale;
                    if (reference[i] < .005f)
                        throw new InvalidOperationException("Transparent HandVisual has a degenerate bind segment.");
                }

                if (TryPalmBasis(bones[Wrist].position, bones[7].position, bones[22].position, out var bindPalm))
                    wristToPalm = Quaternion.Inverse(bones[Wrist].rotation) * bindPalm;
            }

            internal void TakeOver()
            {
                if (takingOver || !original || !root) return;
                originalWasEnabled = original.enabled;
                originalRootWasActive = root.gameObject.activeSelf;
                original.enabled = false;
                root.gameObject.SetActive(true);
                if (skin) skin.enabled = false;
                takingOver = true;
            }

            internal void Release()
            {
                Hide();
                if (!takingOver || !original || !root) return;
                root.gameObject.SetActive(originalRootWasActive);
                original.enabled = originalWasEnabled;
                takingOver = false;
            }

            internal void Expire(double now, bool turnOrEdgeProtected = false)
            {
                activeGrace = turnOrEdgeProtected ? TurnProtectedLostGraceSeconds : NormalLostGraceSeconds;
                if (skin && skin.enabled && !double.IsNegativeInfinity(lastWrist))
                {
                    double lostAge = now - lastWrist;
                    if (lostAge > activeGrace)
                    {
                        Hide();
                    }
                    else if (lostAge > BallisticStartAge)
                    {
                        extrapolating = true;
                        float t = Mathf.Clamp((float)lostAge, 0f, (float)MaxBallisticSeconds);
                        float effT = (1f - Mathf.Exp(-BallisticDamping * t)) / BallisticDamping;
                        Vector3 pos = lastWristPos + linearVel * effT;
                        Quaternion rot = angularSpeedDeg > 0.5f
                            ? Quaternion.AngleAxis(angularSpeedDeg * effT, angularAxis) * lastWristRot
                            : lastWristRot;
                        root.SetPositionAndRotation(pos, rot);
                        visualPalmRotation = rot * wristToPalm;
                    }
                }
                if (original && original.ForceOffVisibility && skin) skin.enabled = false;
            }

            internal void Hide()
            {
                if (skin) skin.enabled = false;
                lastWrist = double.NegativeInfinity;
                hasWristBasis = false;
                extrapolating = false;
                reacquireStart = double.NegativeInfinity;
                wristHistoryCount = wristHistoryHead = 0;
                linearVel = Vector3.zero;
                angularSpeedDeg = 0f;
                Array.Clear(digitVisible, 0, digitVisible.Length);
            }

            internal void Read(XRHand hand, double now)
            {
                if (!trackingHand || !trackingHand.Started)
                {
                    Hide();
                    return;
                }
                if (!hand.isTracked) return;
                trackingSpace ??= trackingHand.TrackingToWorldTransformer;
                if (trackingSpace == null) return;
                uint mask = 0;
                for (int i = 0; i < JointCount; i++)
                {
                    var id = XRHandJointIDUtility.FromIndex(i);
                    int target = MapXRHandJointIndex(id);
                    if (target < 0 || target >= JointCount) continue;
                    var joint = hand.GetJoint(id);
                    if ((joint.trackingState & XRHandJointTrackingState.Pose) == 0 ||
                        !joint.TryGetPose(out var pose) || !Lab.FinitePose(pose)) continue;
                    input[target] = trackingSpace.ToWorldPose(pose);
                    if (Lab.FinitePose(input[target])) mask |= 1u << target;
                }
                Apply(input, mask, now);
            }

            void RecordWristMotion(Pose wrist, double now)
            {
                if (wristHistoryCount > 0)
                {
                    int prevIdx = (wristHistoryHead - 1 + MotionHistoryCapacity) % MotionHistoryCapacity;
                    if (now <= wristHistoryTime[prevIdx] + 1e-5)
                        return;
                }
                wristHistoryPos[wristHistoryHead] = wrist.position;
                wristHistoryRot[wristHistoryHead] = Quaternion.Normalize(wrist.rotation);
                wristHistoryTime[wristHistoryHead] = now;
                wristHistoryHead = (wristHistoryHead + 1) % MotionHistoryCapacity;
                if (wristHistoryCount < MotionHistoryCapacity) wristHistoryCount++;

                int bestIdx = -1;
                for (int i = 0; i < wristHistoryCount; i++)
                {
                    int idx = (wristHistoryHead - 1 - i + MotionHistoryCapacity) % MotionHistoryCapacity;
                    double span = now - wristHistoryTime[idx];
                    if (span >= 0.008 && span <= 0.12)
                        bestIdx = idx;
                }
                if (bestIdx >= 0)
                {
                    float dt = (float)(now - wristHistoryTime[bestIdx]);
                    Vector3 v = (wrist.position - wristHistoryPos[bestIdx]) / dt;
                    if (v.sqrMagnitude > MaxLinearVel * MaxLinearVel) v = v.normalized * MaxLinearVel;
                    linearVel = v;

                    Quaternion qDelta = Quaternion.Normalize(wrist.rotation) * Quaternion.Inverse(wristHistoryRot[bestIdx]);
                    qDelta.ToAngleAxis(out float angle, out Vector3 axis);
                    if (angle > 180f) angle -= 360f;
                    float absDegPerSec = Mathf.Abs(angle) / dt;
                    if (absDegPerSec > 0.5f && axis.sqrMagnitude > 1e-6f)
                    {
                        angularAxis = angle >= 0f ? axis.normalized : -axis.normalized;
                        angularSpeedDeg = Mathf.Min(absDegPerSec, MaxAngularVelDeg);
                    }
                    else
                    {
                        angularSpeedDeg = 0f;
                    }
                }
                else
                {
                    linearVel = Vector3.zero;
                    angularSpeedDeg = 0f;
                }
            }

            internal void Apply(Pose[] poses, uint mask, double now)
            {
                if (!Has(mask, Wrist)) return;
                var wrist = poses[Wrist];
                if (extrapolating)
                {
                    reacquireFromPos = root.position;
                    reacquireFromRot = root.rotation;
                    reacquireStart = now;
                    extrapolating = false;
                }
                float delta = !double.IsNegativeInfinity(lastWrist) ? Mathf.Clamp((float)(now - lastWrist), 0f, .05f) : 0f;
                lastWrist = now;
                lastWristPos = wrist.position;
                lastWristRot = wrist.rotation;
                RecordWristMotion(wrist, now);

                UpdateScale(poses, mask, delta);

                // Place root and wrist 1:1 on the tracked OpenXR wrist pose (zero lag, zero offset) while solving palm/digits.
                root.SetPositionAndRotation(wrist.position, wrist.rotation);
                bones[Wrist].SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

                if (Has(mask, Palm))
                {
                    var palmParent = bones[Palm].parent;
                    Vector3 palmLocalPos = palmParent
                        ? palmParent.InverseTransformPoint(poses[Palm].position)
                        : Quaternion.Inverse(wrist.rotation) * (poses[Palm].position - wrist.position) / scale;
                    Quaternion palmLocalRot = palmParent
                        ? Quaternion.Inverse(palmParent.rotation) * poses[Palm].rotation
                        : Quaternion.Inverse(wrist.rotation) * poses[Palm].rotation;
                    bones[Palm].SetLocalPositionAndRotation(palmLocalPos, palmLocalRot);
                }

                UpdateVisualPalmBasis(poses, mask, wrist);

                bool anyDigit = false;
                for (int i = 0; i < FingerStarts.Length; i++)
                {
                    int end = i + 1 < FingerStarts.Length ? FingerStarts[i + 1] : JointCount;
                    anyDigit |= UpdateDigit(i, FingerStarts[i], end, poses, mask, now);
                }

                double reacquireElapsed = now - reacquireStart;
                if (reacquireElapsed >= 0.0 && reacquireElapsed < ReacquireBlendSeconds)
                {
                    float u = Mathf.Clamp01((float)(reacquireElapsed / ReacquireBlendSeconds));
                    float smooth = u * u * (3f - 2f * u);
                    Pose blended = new Pose(
                        Vector3.Lerp(reacquireFromPos, wrist.position, smooth),
                        Quaternion.Slerp(reacquireFromRot, wrist.rotation, smooth));
                    root.SetPositionAndRotation(blended.position, blended.rotation);
                    visualPalmRotation = blended.rotation * wristToPalm;
                }

                if (skin)
                    skin.enabled = takingOver && (!original || !original.ForceOffVisibility) && (anyDigit || skin.enabled);
            }

            void UpdateVisualPalmBasis(Pose[] poses, uint mask, Pose wrist)
            {
                bool chordPlausible = Has(mask, 7) && Has(mask, 22) &&
                    Vector3.Distance(wrist.position, poses[7].position) > .03f &&
                    Vector3.Distance(wrist.position, poses[22].position) > .03f;
                if (chordPlausible)
                {
                    float chordRatio = Vector3.Distance(poses[7].position, poses[22].position) / (reference[0] * scale);
                    chordPlausible = chordRatio >= .65f && chordRatio <= 1.45f;
                }
                if (chordPlausible && TryPalmBasis(wrist.position, poses[7].position, poses[22].position, out var palm))
                {
                    wristToPalm = Quaternion.Inverse(wrist.rotation) * palm;
                    visualPalmRotation = palm;
                    hasWristBasis = true;
                }
                else if (hasWristBasis)
                {
                    visualPalmRotation = wrist.rotation * wristToPalm;
                }
                else if (Has(mask, Palm))
                {
                    visualPalmRotation = poses[Palm].rotation;
                }
                else
                {
                    visualPalmRotation = wrist.rotation * wristToPalm;
                }
            }

            void UpdateScale(Pose[] poses, uint mask, float delta)
            {
                int count = 0;
                for (int i = 0; i < ScaleSegments.Length; i++)
                {
                    var (a, b) = ScaleSegments[i];
                    if (!Has(mask, a) || !Has(mask, b)) continue;
                    float ratio = Vector3.Distance(poses[a].position, poses[b].position) / reference[i];
                    if (ratio >= .65f && ratio <= 1.45f) measures[count++] = ratio;
                }
                if (count >= 3)
                {
                    Array.Sort(measures, 0, count);
                    float target = measures[count / 2];
                    scale = hasScale ? Mathf.Lerp(scale, target, 1f - Mathf.Exp(-delta / 1.5f)) : target;
                    hasScale = true;
                }
                float parentScale = root.parent ? root.parent.lossyScale.x : 1f;
                if (!float.IsFinite(parentScale) || parentScale < 1e-4f) parentScale = 1f;
                root.localScale = (scale / parentScale) * Vector3.one;
                if (materialEditor)
                {
                    materialEditor.MaterialPropertyBlock.SetFloat(WristScalePropertyId, scale);
                    materialEditor.UpdateMaterialPropertyBlock();
                }
            }

            bool UpdateDigit(int digit, int start, int end, Pose[] poses, uint mask, double now)
            {
                uint chain = ((1u << (end - start)) - 1u) << start;
                if ((mask & chain) != chain || !PlausibleSegments(start, end, poses))
                {
                    // Hold the entire previous finger in its parents' local coordinates.
                    digitVisible[digit] = false;
                    return false;
                }
                if (!digitVisible[digit])
                {
                    recoveryStart[digit] = (skin && skin.enabled) ? now : now - RecoverSeconds;
                    for (int i = start; i < end; i++)
                    {
                        recoveryRotation[i] = bones[i].localRotation;
                        recoveryPosition[i] = bones[i].localPosition;
                    }
                    digitVisible[digit] = true;
                }
                float blend = Mathf.Clamp01((float)((now - recoveryStart[digit]) / RecoverSeconds));
                for (int i = start; i < end; i++)
                {
                    var bone = bones[i];
                    var parent = bone.parent;
                    Vector3 targetPos = parent ? parent.InverseTransformPoint(poses[i].position) : authoredPosition[i];
                    Quaternion targetRot;
                    if (i + 1 >= end)
                    {
                        targetRot = authoredLocalRotation[i];
                    }
                    else
                    {
                        Quaternion rawLocal = parent
                            ? Quaternion.Inverse(parent.rotation) * poses[i].rotation
                            : poses[i].rotation;
                        if (digit == 0 && i == start)
                        {
                            // Thumb metacarpal legitimately rolls axially during opposition.
                            targetRot = rawLocal;
                        }
                        else
                        {
                            targetRot = ClampAxialTwist(authoredLocalRotation[i], rawLocal, longitudinalAxis[i], MaxFingerAxialTwistDegrees);
                        }
                    }

                    bone.localPosition = Vector3.Lerp(recoveryPosition[i], targetPos, blend);
                    bone.localRotation = Quaternion.Slerp(recoveryRotation[i], targetRot, blend);
                }
                return true;
            }

            static Quaternion ClampAxialTwist(Quaternion authored, Quaternion rawLocal, Vector3 axis, float maxTwistDegrees)
            {
                Quaternion delta = Quaternion.Inverse(authored) * rawLocal;
                if (delta.w < 0f) delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);
                Vector3 vec = new Vector3(delta.x, delta.y, delta.z);
                Vector3 proj = Vector3.Project(vec, axis);
                Quaternion twist = new Quaternion(proj.x, proj.y, proj.z, delta.w);
                float sqrMag = twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w;
                twist = sqrMag > 1e-8f ? Quaternion.Normalize(twist) : Quaternion.identity;
                Quaternion swing = delta * Quaternion.Inverse(twist);
                Quaternion clampedTwist = Quaternion.RotateTowards(Quaternion.identity, twist, maxTwistDegrees);
                return authored * (swing * clampedTwist);
            }

            bool PlausibleSegments(int start, int end, Pose[] poses)
            {
                for (int i = start; i < end - 1; i++)
                {
                    float ratio = Vector3.Distance(poses[i].position, poses[i + 1].position) / (segmentLengths[i] * scale);
                    bool isTip = i == end - 2;
                    float minRatio = isTip ? .50f : .65f;
                    float maxRatio = isTip ? 2.80f : 1.75f;
                    if (ratio < minRatio || ratio > maxRatio) return false;
                }
                return true;
            }

            static bool Has(uint mask, int index) => (mask & (1u << index)) != 0;

            static bool TryPalmBasis(Vector3 wrist, Vector3 index, Vector3 little, out Quaternion basis)
            {
                var forward = (index + little) * .5f - wrist;
                var normal = Vector3.Cross(index - wrist, little - wrist);
                bool usable = forward.sqrMagnitude > .0001f && normal.sqrMagnitude > .0000001f;
                basis = usable ? Quaternion.LookRotation(forward, -normal) : Quaternion.identity;
                return usable;
            }

            internal bool TryGetPalmPose(double now, out Pose pose)
            {
                pose = default;
                if (!IsVisible || now - lastWrist > activeGrace) return false;
                pose = new Pose(bones[Palm].position, visualPalmRotation);
                return true;
            }

            internal Transform Bone(int index) => bones[index];
            internal SkinnedMeshRenderer Renderer => skin;
            internal bool IsVisible => skin && skin.enabled;
        }
    }
}
