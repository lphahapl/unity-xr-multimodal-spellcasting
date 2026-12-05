using System;
using System.Collections.Generic;
using System.IO;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace NarutoVR.SealCombat
{
    /// <summary>管理一次雷光剑施放：握持与挥动识别、剑波，以及可在收剑后继续消散的视觉。</summary>
    internal sealed class ThunderSwordCast : IReleasableHandEffect
    {
        readonly SkillController owner;
        readonly ThunderSwordEffectDefinition settings;
        readonly SkillAimProfile aimProfile;
        readonly string castId = "thunder-sword:" + Guid.NewGuid().ToString("N");
        readonly List<SkillProjectile> waves = new();
        readonly SkillVisualBursts visuals;
        ThunderSwordAimPreview preview;
        ThunderSwordBladeTrail bladeTrail;
        readonly double expires;
        GameObject sword;
        MeleeHitDetector melee;
        SkillStrike strike;
        int swingNumber;
        double previousTime = double.NaN, unavailableSince = double.NaN, anchorTime;
        double nextSwing, closeUntil, armedAt;
        Vector3 previousTip, previousWorldTip, previousWrist, previousHead, anchor, anchorWorldTip, strokeDirection;
        Vector3 anchorHand, anchorWorldHand;
        Quaternion previousRigRotation;
        double lastLocalPalmAt = double.NegativeInfinity, lastObservedAt = double.NegativeInfinity;
        Pose localPalm;
        PicoHandDisplay displayHand;
        Renderer[] swordRenderers;
        Pose logicSwordPose;
        Vector3 logicBladeTip;
        double logicSwordSampleAt;
        int poseTraceRemaining;
        int measuredPalmPair;
        float GripGrace => Mathf.Min(settings.picoGripGrace, settings.sampleGap);
        bool needsRearm, released, cancelled, previousPalm, verticalWave;
        readonly HeadTurnAndFovGuard turnGuard = new();
        const int GripHistoryCapacity = 4;
        const float MaxExtrapolatedLinearSpeed = 4.5f;
        const float MaxExtrapolatedAngularDegPerSec = 720f;
        readonly Pose[] gripHistoryPose = new Pose[GripHistoryCapacity];
        readonly double[] gripHistoryTime = new double[GripHistoryCapacity];
        int gripHistoryCount, gripHistoryHead;
        Pose lastMeasuredGrip;
        double lastMeasuredGripAt = double.NegativeInfinity;
        Vector3 smoothedGripVel;
        Vector3 smoothedGripAngAxis = Vector3.up;
        float smoothedGripAngSpeedDeg;
        bool inExtrapolatedOrParkedState;
        bool resumedFromTurnProtection;

        ThunderSwordCast(SkillController owner, ThunderSwordEffectDefinition settings, float duration, SkillAimProfile aimProfile)
        {
            this.aimProfile = aimProfile;
            this.owner = owner;
            this.settings = Object.Instantiate(settings);
            this.settings.hideFlags = HideFlags.HideAndDontSave;
            visuals = new SkillVisualBursts(owner.gameObject.scene);
            expires = Now + duration;
        }

        double Now => owner.Now;
        public bool IsAlive => !cancelled && (!released || waves.Count > 0 || visuals.IsAlive);

        public static PreparedSkillCast Prepare(SkillController owner, ThunderSwordEffectDefinition settings, float duration, SkillAimProfile aimProfile)
        {
            var cast = new ThunderSwordCast(owner, settings, duration, aimProfile);
            try
            {
                cast.sword = Object.Instantiate(settings.swordPrefab, owner.StagingRoot);
                cast.sword.SetActive(false);
                cast.melee = cast.sword.GetComponentInChildren<MeleeHitDetector>(true);
                Pose grip = default, wrist = default;
                double stamp = 0;
                bool hasPalm = false;
                int palmPair = 0;
                return new PreparedSkillCast(
                    () => owner.RightHandActionAllowed && owner.TryGetSwordGrip(cast.GripGrace > 0, out grip, out stamp,
                        out hasPalm, out wrist, out _, out palmPair) && owner.TryRegisterRightHandEffect(cast),
                    () =>
                    {
                        try
                        {
                            cast.sword.transform.SetParent(null, true);
                            if (cast.melee)
                            {
                                cast.melee.HitResolved += cast.OnMeleeHit;
                                if (settings.surfaceMark) cast.melee.SurfaceTouched += cast.OnSurfaceTouched;
                            }
                            cast.CreatePresentation();
                            if (cast.GripGrace > 0 && hasPalm) grip = cast.UpdateObservedGrip(grip, wrist, stamp);
                            cast.measuredPalmPair = palmPair;
                            cast.Sample(grip, stamp, cast.Now, hasPalm);
                            if (!cast.sword) return;
                            owner.SetActivationAudioAnchor(cast.sword.transform);
                            cast.sword.SetActive(true);
                            cast.BindRenderGrip();
                        }
                        catch { cast.Cancel(); throw; }
                    }, cast.Cancel);
            }
            catch { cast.Cancel(); throw; }
        }

        void CreatePresentation()
        {
            try
            {
                if (aimProfile || settings.showWavePreview) preview = new ThunderSwordAimPreview(owner.gameObject.scene);
            }
            catch (Exception e) { Debug.LogWarning("雷光剑瞄准提示创建失败：" + e.Message, owner); }
            try { bladeTrail = new ThunderSwordBladeTrail(owner.gameObject.scene, settings.bladeTrailMaterial, settings.bladeTrailLifetime); }
            catch (Exception e) { Debug.LogWarning("雷光剑刃轨创建失败：" + e.Message, owner); }
        }

        void BindRenderGrip()
        {
            if (!owner.lab || !owner.lab.PicoMatching || GripGrace <= 0 ||
                sword.GetComponentInChildren<Collider>(true) || sword.GetComponentInChildren<Rigidbody>(true) ||
                !owner.lab.xrHandsSource.TryGetComponent(out displayHand)) return;
            swordRenderers = sword.GetComponentsInChildren<Renderer>(true);
            Application.onBeforeRender += RenderGrip;
            if (Debug.isDebugBuild && File.Exists(Path.Combine(Application.persistentDataPath, "pico-sword-pose.enable")))
                poseTraceRemaining = 300;
        }

        // XR Hands updates through its default-order callback. Read the visible rig only
        // after its XR Hands subscriber has applied that callback's joints.
        [BeforeRenderOrder(100)]
        void RenderGrip()
        {
            if (released || cancelled || !displayHand || !sword) return;
            Pose palm = default;
            double now = Time.realtimeSinceStartupAsDouble;
            bool hasVisualPalm = displayHand.TryGetPalmPose(false, out palm);
            double graceWindow = Math.Max(settings.BallisticHoldSeconds, settings.TurnTrackingHideDelay) + 0.05;
            bool allowLogicFallback = inExtrapolatedOrParkedState && double.IsFinite(logicSwordSampleAt) &&
                now - logicSwordSampleAt <= graceWindow;
            bool visible = sword.activeSelf && owner.RightHandActionAllowed && (hasVisualPalm || allowLogicFallback);
            if (visible)
            {
                bool preferVisualPalm = hasVisualPalm &&
                    (!inExtrapolatedOrParkedState || double.IsNaN(unavailableSince) ||
                     now - unavailableSince <= settings.BallisticHoldSeconds);
                if (preferVisualPalm) PresentVisualPalm(palm, now);
                else
                {
                    sword.transform.SetPositionAndRotation(logicSwordPose.position, logicSwordPose.rotation);
                    TraceRenderPose(now, false, default, logicSwordPose);
                }
            }
            else TraceRenderPose(now, false, default, default);
            foreach (var renderer in swordRenderers)
                if (renderer) renderer.forceRenderingOff = !visible;
        }

        static readonly Quaternion VisualPalmToBlade = Quaternion.LookRotation(Vector3.right, Vector3.down);

        void PresentVisualPalm(Pose palm, double stamp)
        {
            // The display palm's +Z points along the fingers. The sword exits along its +X.
            Pose model = SwordPose(new Pose(palm.position, palm.rotation * VisualPalmToBlade));
            sword.transform.SetPositionAndRotation(model.position, model.rotation);
            TraceRenderPose(stamp, true, palm, model);
        }

        void TraceRenderPose(double stamp, bool visible, Pose palm, Pose model)
        {
            if (poseTraceRemaining <= 0) return;
            poseTraceRemaining--;
            var render = visible
                ? $"palm={palm.position.ToString("F4")} palmRotation={palm.rotation.ToString("F4")} " +
                    $"renderGrip={model.position.ToString("F4")} renderTip={BladeTip(model).ToString("F4")}"
                : "palm=unavailable";
            Debug.Log($"[PICO Sword Pose] frame={Time.frameCount} time={stamp:F5} dtMs={Time.unscaledDeltaTime * 1000:F1} " +
                $"logicAt={logicSwordSampleAt:F5} sampleAgeMs={(stamp - logicSwordSampleAt) * 1000:F1} " +
                $"logicGrip={logicSwordPose.position.ToString("F4")} logicTip={logicBladeTip.ToString("F4")} " +
                $"visible={visible} wholeGripMissing={double.IsFinite(unavailableSince)} swing={swingNumber} {render}", owner);
        }

        GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            var instance = Object.Instantiate(prefab, position, rotation);
            if (instance.scene != owner.gameObject.scene)
                SceneManager.MoveGameObjectToScene(instance, owner.gameObject.scene);
            instance.SetActive(true);
            return instance;
        }

        public void Tick(double now)
        {
            visuals.Tick(now);
            if (released) return;
            if (now >= expires || !sword || !owner.WeaponAttacker) { ReleaseHand(); return; }
            turnGuard.UpdateHead(owner.WeaponAttacker.position, owner.WeaponAttacker.rotation, now);
            bool adaptive = GripGrace > 0;
            if (!owner.RightHandActionAllowed)
            {
                if (sword.activeSelf) sword.SetActive(false);
                preview?.Hide();
                ResetSamples();
                lastLocalPalmAt = double.NegativeInfinity;
                unavailableSince = double.NaN;
                inExtrapolatedOrParkedState = false;
                resumedFromTurnProtection = false;
                return;
            }

            bool fullGrip = owner.TryGetSwordGrip(adaptive, out var grip, out var stamp, out bool hasPalm,
                out var wrist, out bool wristTracked, out int palmPair);
            bool estimated = !fullGrip && adaptive && wristTracked && stamp >= lastLocalPalmAt &&
                stamp - lastLocalPalmAt <= GripGrace;
            if (!fullGrip && !estimated)
            {
                if (double.IsNaN(unavailableSince)) unavailableSince = now;
                double lostAge = Math.Max(0.0, now - unavailableSince);
                bool turnProtected = turnGuard.IsTurnOrEdgeProtected(false, now);
                if (turnProtected) resumedFromTurnProtection = true;
                float hideDelay = (turnProtected || resumedFromTurnProtection)
                    ? Mathf.Max(settings.trackingHideDelay, settings.TurnTrackingHideDelay)
                    : settings.trackingHideDelay;

                if (adaptive && double.IsFinite(lastMeasuredGripAt) && lostAge <= settings.BallisticHoldSeconds)
                {
                    Pose extGrip = ExtrapolateGrip(now);
                    Pose extModel = SwordPose(extGrip);
                    sword.transform.SetPositionAndRotation(extModel.position, extModel.rotation);
                    logicSwordPose = extModel;
                    logicSwordSampleAt = now;
                    logicBladeTip = BladeTip(extModel);
                    inExtrapolatedOrParkedState = true;
                    if (!sword.activeSelf) sword.SetActive(true);
                    bladeTrail?.Sample(melee && melee.bladeBase ? melee.bladeBase.position : extModel.position + extModel.rotation * Vector3.forward * settings.trailBaseOffset,
                        melee && melee.bladeTip ? melee.bladeTip.position : logicBladeTip, now);
                    if (melee && strike != null && now <= closeUntil)
                        melee.Sample(strike, owner.WeaponOwnerRoot, owner.WeaponHitMask, owner.playerLayers);
                    return;
                }

                preview?.Hide();
                if (adaptive && (turnProtected || resumedFromTurnProtection) && lostAge <= hideDelay)
                {
                    if (turnGuard.TryComputeParkPosition(false, out var parkPos))
                    {
                        float blend = 1f - Mathf.Exp(-Mathf.Max(Time.unscaledDeltaTime, 0.01f) / 0.10f);
                        Vector3 parkedPos = Vector3.Lerp(sword.transform.position, parkPos, blend);
                        sword.transform.position = parkedPos;
                        logicSwordPose = new Pose(parkedPos, sword.transform.rotation);
                        logicSwordSampleAt = now;
                        logicBladeTip = BladeTip(logicSwordPose);
                        inExtrapolatedOrParkedState = true;
                    }
                    if (!sword.activeSelf) sword.SetActive(true);
                    return;
                }

                inExtrapolatedOrParkedState = false;
                if (!adaptive || lostAge > Math.Max(settings.BallisticHoldSeconds, settings.BridgeSwingMaxGap))
                    ResetSamples(adaptive);
                if (lostAge >= hideDelay && sword.activeSelf) sword.SetActive(false);
                return;
            }

            turnGuard.ObserveHand(false, wrist.position, now);
            bool pairChanged = adaptive && fullGrip && hasPalm && stamp > lastObservedAt && palmPair != measuredPalmPair;
            if (adaptive && fullGrip && hasPalm)
            {
                grip = UpdateObservedGrip(grip, wrist, stamp);
                if (stamp > lastObservedAt) measuredPalmPair = palmPair;
            }
            if (estimated)
            {
                grip = FromWrist(wrist);
                hasPalm = true;
            }
            if (!sword.activeSelf) sword.SetActive(true);
            double lossDuration = double.IsFinite(unavailableSince) ? Math.Max(0.0, now - unavailableSince) : double.NaN;
            inExtrapolatedOrParkedState = false;
            bool shortResume = adaptive && double.IsFinite(lossDuration) &&
                (lossDuration <= 0.40 || resumedFromTurnProtection);
            if (!adaptive || stamp > lastObservedAt)
            {
                unavailableSince = double.NaN;
                resumedFromTurnProtection = false;
            }
            Sample(grip, stamp, now, hasPalm, estimated, shortResume, pairChanged);
        }

        Pose UpdateObservedGrip(Pose grip, Pose wrist, double stamp)
        {
            if (stamp > lastLocalPalmAt)
            {
                Quaternion inverse = Quaternion.Inverse(wrist.rotation);
                var observed = new Pose(inverse * (grip.position - wrist.position), inverse * grip.rotation);
                // Suppress tiny movement in the palm-to-wrist offset. The measured wrist still moves every frame.
                if (stamp - lastLocalPalmAt > GripGrace ||
                    (observed.position - localPalm.position).sqrMagnitude > .000001f ||
                    Quaternion.Angle(observed.rotation, localPalm.rotation) > .8f)
                    localPalm = observed;
                lastLocalPalmAt = stamp;
            }
            return FromWrist(wrist);
        }

        Pose FromWrist(Pose wrist) => new Pose(wrist.position + wrist.rotation * localPalm.position, wrist.rotation * localPalm.rotation);

        void UpdatePreview(Vector3 waveOrigin, double now)
        {
            if (preview?.IsAvailable == true && (!aimProfile || aimProfile.showReticle) &&
                owner.TryGetWeaponWavePreview(waveOrigin, settings.waveRadius, settings.waveSpeed * settings.waveLifetime, aimProfile, out var aim))
                preview.Show(aim, WaveRotation(aim.direction), now >= Math.Max(armedAt, nextSwing), aimProfile);
            else preview?.Hide();
        }

        void ResetSamples(bool preserveRearm = false)
        {
            previousTime = double.NaN;
            if (!preserveRearm) needsRearm = false;
            strike = null;
            if (melee) melee.ResetTracking();
            bladeTrail?.Clear();
        }

        void Sample(Pose gripPose, double stamp, double now, bool hasPalm, bool estimated = false, bool shortResume = false, bool pairChanged = false)
        {
            Pose model = SwordPose(gripPose);
            Vector3 grip = model.position;
            Quaternion rotation = model.rotation;
            sword.transform.SetPositionAndRotation(grip, rotation);
            logicSwordPose = model;
            logicSwordSampleAt = stamp;
            logicBladeTip = BladeTip(model);
            if (hasPalm != previousPalm) ResetSamples();
            previousPalm = hasPalm;
            Vector3 waveOrigin = grip + rotation * Vector3.forward * settings.waveOriginOffset;
            if (GripGrace > 0 ? stamp <= lastObservedAt : stamp == previousTime)
            {
                UpdatePreview(waveOrigin, now);
                bladeTrail?.Tick(now);
                return;
            }

            lastObservedAt = stamp;

            // Measure motion relative to the player's position, without using gaze rotation.
            // Room movement and snap turns must never create a swing through world geometry.
            Vector3 head = owner.WeaponAttacker.position;
            var root = owner.WeaponOwnerRoot;
            Quaternion rig = root && root != owner.WeaponAttacker ? root.rotation : Quaternion.identity;
            Quaternion toLocal = Quaternion.Inverse(rig);
            Vector3 worldTip = grip + rotation * Vector3.forward * settings.bladeReach;
            Vector3 tip = toLocal * (worldTip - head);
            Vector3 hand = toLocal * (gripPose.position - head);
            double dt = stamp - previousTime;
            bool gap = pairChanged || !(dt > 0 && dt <= settings.sampleGap) || (hand - previousWrist).sqrMagnitude > settings.wristJump * settings.wristJump ||
                (tip - previousTip).sqrMagnitude > settings.tipJump * settings.tipJump || (head - previousHead).sqrMagnitude > settings.headJump * settings.headJump ||
                Quaternion.Angle(previousRigRotation, rig) > settings.rigJump;
            bool fired = false;
            if (gap)
            {
                if (TryBridgeSwing(tip, worldTip, hand, gripPose.position, rig, head, stamp, now, pairChanged))
                {
                    nextSwing = now + settings.waveInterval;
                    closeUntil = now + settings.contactWindow;
                    strike = new SkillStrike(castId + ":" + ++swingNumber, settings.directDamage, settings.directPoise, owner.WeaponAttacker);
                    fired = true;
                }
                else
                {
                    // A basis switch or short dropout recovery seeds geometry without triggering spurious swings.
                    bool reseed = pairChanged || shortResume;
                    ResetSamples(reseed);
                    anchor = tip;
                    anchorWorldTip = worldTip;
                    anchorHand = hand;
                    anchorWorldHand = gripPose.position;
                    anchorTime = stamp;
                    if (!reseed) armedAt = now + settings.rearmDelay;
                }
            }
            else if (Recognize(tip, worldTip, hand, gripPose.position, rig, stamp, now, (float)dt))
            {
                nextSwing = now + settings.waveInterval;
                closeUntil = now + settings.contactWindow;
                strike = new SkillStrike(castId + ":" + ++swingNumber, settings.directDamage, settings.directPoise, owner.WeaponAttacker);
                fired = true;
            }
            RecordGripMotion(gripPose, stamp);
            previousTip = tip;
            previousWorldTip = worldTip;
            previousWrist = hand;
            previousHead = head;
            previousRigRotation = rig;
            previousTime = stamp;
            bladeTrail?.Sample(melee && melee.bladeBase ? melee.bladeBase.position : grip + rotation * Vector3.forward * settings.trailBaseOffset,
                melee && melee.bladeTip ? melee.bladeTip.position : worldTip, now);
            UpdatePreview(waveOrigin, now);
            if (now > closeUntil) strike = null;
            if (melee) melee.Sample(strike, owner.WeaponOwnerRoot, owner.WeaponHitMask, owner.playerLayers);
            if (fired && !released && !cancelled)
            {
                owner.PlayAudio(settings.audioProfile, SkillAudioCue.Swing, grip);
                PlaySlash(grip, rotation, rig * strokeDirection, now);
                LaunchWave(waveOrigin);
            }
        }

        void RecordGripMotion(Pose gripPose, double stamp)
        {
            if (double.IsFinite(lastMeasuredGripAt) && stamp <= lastMeasuredGripAt + 1e-5) return;
            lastMeasuredGrip = gripPose;
            lastMeasuredGripAt = stamp;
            gripHistoryPose[gripHistoryHead] = gripPose;
            gripHistoryTime[gripHistoryHead] = stamp;
            gripHistoryHead = (gripHistoryHead + 1) % GripHistoryCapacity;
            if (gripHistoryCount < GripHistoryCapacity) gripHistoryCount++;

            int bestIdx = -1;
            for (int i = 0; i < gripHistoryCount; i++)
            {
                int idx = (gripHistoryHead - 1 - i + GripHistoryCapacity) % GripHistoryCapacity;
                double span = stamp - gripHistoryTime[idx];
                if (span >= 0.008 && span <= 0.12) bestIdx = idx;
            }
            if (bestIdx < 0)
            {
                smoothedGripVel = Vector3.zero;
                smoothedGripAngSpeedDeg = 0f;
                return;
            }
            float spanSec = (float)(stamp - gripHistoryTime[bestIdx]);
            Vector3 vel = (gripPose.position - gripHistoryPose[bestIdx].position) / spanSec;
            if (vel.sqrMagnitude > MaxExtrapolatedLinearSpeed * MaxExtrapolatedLinearSpeed)
                vel = vel.normalized * MaxExtrapolatedLinearSpeed;
            smoothedGripVel = vel;

            Quaternion qDelta = Quaternion.Normalize(gripPose.rotation) * Quaternion.Inverse(Quaternion.Normalize(gripHistoryPose[bestIdx].rotation));
            qDelta.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            float absDegPerSec = Mathf.Abs(angle) / spanSec;
            if (absDegPerSec > 0.5f && axis.sqrMagnitude > 1e-6f)
            {
                smoothedGripAngAxis = angle >= 0f ? axis.normalized : -axis.normalized;
                smoothedGripAngSpeedDeg = Mathf.Min(absDegPerSec, MaxExtrapolatedAngularDegPerSec);
            }
            else
            {
                smoothedGripAngSpeedDeg = 0f;
            }
        }

        Pose ExtrapolateGrip(double now)
        {
            float t = Mathf.Clamp((float)(now - lastMeasuredGripAt), 0f, settings.BallisticHoldSeconds);
            float lambda = settings.BallisticDamping;
            float effT = lambda > 1e-4f ? (1f - Mathf.Exp(-lambda * t)) / lambda : t;
            Vector3 pos = lastMeasuredGrip.position + smoothedGripVel * effT;
            Quaternion rot = smoothedGripAngSpeedDeg > 0.5f
                ? Quaternion.AngleAxis(smoothedGripAngSpeedDeg * effT, smoothedGripAngAxis) * lastMeasuredGrip.rotation
                : lastMeasuredGrip.rotation;
            return new Pose(pos, rot);
        }

        bool TryBridgeSwing(Vector3 tip, Vector3 worldTip, Vector3 hand, Vector3 worldHand,
            Quaternion rig, Vector3 head, double stamp, double now, bool pairChanged)
        {
            if (GripGrace <= 0 || pairChanged || double.IsNaN(previousTime)) return false;
            double bridgeDt = stamp - previousTime;
            if (!(bridgeDt > 0 && bridgeDt <= settings.BridgeSwingMaxGap)) return false;
            if ((head - previousHead).sqrMagnitude > settings.headJump * settings.headJump ||
                Quaternion.Angle(previousRigRotation, rig) > settings.rigJump) return false;
            if (needsRearm || now < Math.Max(armedAt, nextSwing)) return false;
            if (smoothedGripVel.magnitude < 0.8f) return false;

            bool useAnchor = stamp - anchorTime <= settings.swingWindow;
            Vector3 refTip = useAnchor ? anchor : previousTip;
            Vector3 refWorldTip = useAnchor ? anchorWorldTip : previousWorldTip;
            Vector3 refHand = useAnchor ? anchorHand : previousWrist;
            Vector3 refWorldHand = useAnchor ? anchorWorldHand : previousHead + previousRigRotation * previousWrist;
            double refTime = useAnchor ? anchorTime : previousTime;

            float elapsed = (float)(stamp - refTime);
            if (elapsed < settings.minSwingTime) return false;
            Vector3 travel = tip - refTip;
            Vector3 handTravel = hand - refHand;
            Vector3 horizontal = Vector3.ProjectOnPlane(owner.WeaponAttacker.right, Vector3.up).normalized;
            Vector3 worldTravel = rig * handTravel;
            float x = Mathf.Abs(Vector3.Dot(worldTravel, horizontal));
            float y = Mathf.Abs(worldTravel.y);
            if (travel.magnitude < settings.swingDistance ||
                travel.magnitude < settings.minSwingSpeed * elapsed ||
                Mathf.Max(x, y) < settings.minimumHandTravel) return false;
            if (Vector3.Dot(worldTip - refWorldTip, rig * travel.normalized) < settings.swingDistance) return false;
            if (Vector3.Dot(worldHand - refWorldHand, rig * handTravel.normalized) < settings.minimumHandTravel) return false;

            if (y > x * settings.directionHysteresis) verticalWave = true;
            else if (x > y * settings.directionHysteresis) verticalWave = false;
            needsRearm = true;
            strokeDirection = travel.normalized;
            return true;
        }

        Pose SwordPose(Pose grip) => new Pose(grip.position + grip.rotation * settings.gripOffset,
            grip.rotation * Quaternion.Euler(settings.gripEuler));
        Vector3 BladeTip(Pose model) => melee && melee.bladeTip ? melee.bladeTip.position :
            model.position + model.rotation * Vector3.forward * settings.bladeReach;

        bool Recognize(Vector3 tip, Vector3 worldTip, Vector3 hand, Vector3 worldHand,
            Quaternion rig, double stamp, double now, float dt)
        {
            Vector3 step = tip - previousTip;
            bool slow = step.magnitude < settings.minSwingSpeed * settings.rearmSpeedRatio * dt;
            bool reversed = needsRearm && Vector3.Dot(step.normalized, strokeDirection) < settings.reverseDot;
            if (slow || reversed) needsRearm = false;
            if (slow || reversed || now < Math.Max(armedAt, nextSwing) || stamp - anchorTime > settings.swingWindow)
            {
                anchor = previousTip;
                anchorWorldTip = previousWorldTip;
                anchorHand = previousWrist;
                anchorWorldHand = previousHead + previousRigRotation * previousWrist;
                anchorTime = previousTime;
            }
            Vector3 handTravel = hand - anchorHand;
            Vector3 horizontal = Vector3.ProjectOnPlane(owner.WeaponAttacker.right, Vector3.up).normalized;
            Vector3 worldTravel = rig * handTravel;
            float x = Mathf.Abs(Vector3.Dot(worldTravel, horizontal)), y = Mathf.Abs(worldTravel.y);
            if (handTravel.magnitude >= settings.minimumHandTravel * settings.previewTravelRatio)
            {
                if (y > x * settings.directionHysteresis) verticalWave = true;
                else if (x > y * settings.directionHysteresis) verticalWave = false;
            }
            if (slow || needsRearm || now < Math.Max(armedAt, nextSwing)) return false;
            float elapsed = (float)(stamp - anchorTime);
            Vector3 travel = tip - anchor;
            if (elapsed < settings.minSwingTime || travel.magnitude < settings.swingDistance ||
                travel.magnitude < settings.minSwingSpeed * elapsed || Mathf.Max(x,y) < settings.minimumHandTravel) return false;
            // Leaning the head past a stationary blade changes its head-relative position.
            if (Vector3.Dot(worldTip - anchorWorldTip, rig * travel.normalized) < settings.swingDistance) return false;
            if (Vector3.Dot(worldHand - anchorWorldHand, rig * handTravel.normalized) < settings.minimumHandTravel) return false;
            needsRearm = true;
            strokeDirection = travel.normalized;
            return true;
        }

        Quaternion WaveRotation(Vector3 direction)
        {
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, direction);
            if (up.sqrMagnitude < .001f) up = Vector3.ProjectOnPlane(owner.WeaponAttacker.up, direction);
            if (up.sqrMagnitude < .001f) up = Vector3.ProjectOnPlane(Vector3.forward, direction);
            // Imported arc is in local XY, with its opening toward -Y. Tip it into the
            // travel plane so the concave side faces the caster (-direction), then choose X/Y span.
            return Quaternion.LookRotation(direction, up) * Quaternion.AngleAxis(verticalWave ? 90 : 0, Vector3.forward) *
                Quaternion.AngleAxis(90, Vector3.right);
        }

        /// <summary>让弧光落在剑刃与实际挥动组成的平面；沿剑轴挥动时使用握姿的上方向。</summary>
        void PlaySlash(Vector3 grip, Quaternion rotation, Vector3 travel, double now)
        {
            Vector3 forward = rotation * Vector3.forward;
            Vector3 up = Vector3.Cross(forward, travel);
            if (up.sqrMagnitude < .0001f) up = rotation * Vector3.up;
            visuals.Play(settings.slashPrefab, grip + forward * settings.slashOffset,
                Quaternion.LookRotation(forward, up), now, settings.slashVisualLifetime);
        }

        /// <summary>近战只在成功直击后生成火花；未命中和重复接触不产生反馈。</summary>
        void OnMeleeHit(SkillHitResult hit)
        {
            if (!released && !cancelled && hit.DirectApplied)
                owner.PlayAudio(settings.audioProfile, SkillAudioCue.Impact, hit.Point);
            if (!released && !cancelled) PlayImpact(hit.Point);
        }

        /// <summary>用本次挥动方向确定剑痕长轴；后续采样延长同一道剑痕。</summary>
        void OnSurfaceTouched(SkillStrike swing, SurfaceContact surface)
        {
            if (!released && !cancelled) owner.StampSurface(surface, settings.surfaceMark, previousRigRotation * strokeDirection, swing);
        }

        /// <summary>由已结算的接触通知视觉层；此方法不会再调用伤害逻辑。</summary>
        void PlayImpact(Vector3 point)
        {
            if (!cancelled) visuals.Play(settings.impactPrefab, point, Quaternion.identity,
                Now, settings.impactVisualLifetime);
        }

        void LaunchWave(Vector3 origin)
        {
            if (!owner.TryGetWeaponWavePreview(origin, settings.waveRadius, settings.waveSpeed * settings.waveLifetime,
                aimProfile, out var aim)) return;
            var direction = aim.direction;
            var go = Spawn(settings.wavePrefab, origin, WaveRotation(direction));
            if (released || cancelled) { Remove(ref go); return; }
            if (!go.TryGetComponent<SkillProjectile>(out var wave)) wave = go.AddComponent<SkillProjectile>();
            wave.speed = settings.waveSpeed;
            wave.radius = settings.waveRadius;
            wave.lifetime = settings.waveLifetime;
            wave.damage = settings.directDamage;
            wave.poiseDamage = settings.directPoise;
            wave.GameClock = owner.GameClock;
            wave.Strike = strike;
            // 剑波保留发射瞬间的长轴，飞行中转头或换向不会改变落痕方向。
            Vector3 waveSpan = go.transform.right;
            if (settings.surfaceMark) wave.MarkSurface = hit => owner.StampSurface(hit, settings.surfaceMark, waveSpan);
            wave.StrikeResolved = OnWaveHit;
            wave.SurfaceHit = PlayImpact;
            wave.WorldHit = point => owner.PlayAudio(settings.audioProfile, SkillAudioCue.Impact, point);
            waves.Add(wave);
            owner.PlayAudio(settings.audioProfile, SkillAudioCue.Released, origin);
            wave.Initialize(direction, owner.WeaponOwnerRoot, owner.WeaponHitMask, owner.playerLayers, null, OnWaveFinished);
        }

        void OnWaveFinished(SkillProjectile wave) => waves.Remove(wave);

        void OnWaveHit(SkillHitResult hit)
        {
            if (!cancelled && hit.DirectApplied)
                owner.PlayAudio(settings.audioProfile, SkillAudioCue.Impact, hit.Point);
            if (cancelled || !hit.CanTriggerLightning || !owner.TryApplySwordLightning(hit, settings)) return;
            if (cancelled) return; // Enemy callbacks can synchronously clear the caster.
            owner.PlayAudio(settings.audioProfile, SkillAudioCue.Lightning, hit.Point);
            visuals.Play(settings.lightningPrefab, hit.Point, Quaternion.identity,
                Now, settings.lightningVisualLifetime);
        }

        public void ReleaseHand()
        {
            if (released) return;
            released = true;
            if (swordRenderers != null) Application.onBeforeRender -= RenderGrip;
            ResetSamples();
            if (melee)
            {
                melee.HitResolved -= OnMeleeHit;
                melee.SurfaceTouched -= OnSurfaceTouched;
            }
            preview?.Dispose();
            bladeTrail?.Dispose();
            if (sword)
            {
                owner.StopHeldAudio(sword.transform);
                if (!cancelled) owner.PlayAudio(settings.audioProfile, SkillAudioCue.Ended, sword.transform.position);
            }
            Remove(ref sword);
            owner.ReleaseRightHandEffect(this);
        }

        public void Cancel()
        {
            if (cancelled) return;
            cancelled = true;
            ReleaseHand();
            for (int i = waves.Count - 1; i >= 0; --i)
            {
                var wave = waves[i];
                waves.RemoveAt(i);
                if (wave) wave.Finish();
            }
            visuals.Clear();
            if (Application.isPlaying) Object.Destroy(settings); else Object.DestroyImmediate(settings);
        }

        static void Remove(ref GameObject obj)
        {
            if (!obj) return;
            var doomed = obj;
            obj = null;
            doomed.SetActive(false);
            if (Application.isPlaying) Object.Destroy(doomed); else Object.DestroyImmediate(doomed);
        }
    }
}
