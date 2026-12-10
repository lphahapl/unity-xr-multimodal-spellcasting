using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    public enum ExplorationMovement
    {
        [InspectorName("食指指向行走／握拳快跑")] PointWalk,
        [InspectorName("选点自动行走")] AutoWalk,
        [InspectorName("选点传送")] Teleport
    }

    public enum CombatMovement
    {
        [InspectorName("食指指向行走／握拳快跑")] PointWalk,
        [InspectorName("战斗节点传送")] NodeTeleport
    }

    public sealed partial class RpgLocomotionController
    {
        internal const string ExplorationPreference = "NarutoVR.ExplorationMovement";
        internal const string CombatPreference = "NarutoVR.CombatMovement";
        [SerializeField, InspectorName("默认战斗移动")] CombatMovement defaultCombatMovement;
        CombatMovement? selectedCombatMovement;
        public CombatMovement CombatMode => selectedCombatMovement ?? defaultCombatMovement;
        internal bool UsingCombatNodes => UsesEncounterModes && EncounterCombat && CombatMode == CombatMovement.NodeTeleport;
        public string CombatModeName => CombatMode == CombatMovement.NodeTeleport ? "战斗节点传送" : "食指行走／握拳快跑";
        public string CombatHint => CombatMode == CombatMovement.NodeTeleport
            ? "左食指指向战斗落点，金圈填满后传送。空着的右手从胸前快推可闪避。"
            : "左食指指向行走，走动中握左拳快跑并转动拳头转向，张手即停；空着的右手从胸前快推可闪避。";

        [SerializeField, InspectorName("默认探索移动")] ExplorationMovement defaultExplorationMovement;
        [InspectorName("探索快跑倍率"), Range(1f, 4f)] public float sprintMultiplier = 1.8f;
        [InspectorName("PICO / SteamVR 从指向转握拳窗口（秒）"), Range(.18f, 1.5f)]
        public float picoPointToFistSeconds = 1.25f;
        [InspectorName("PICO / SteamVR 手形单帧抖动容忍（秒）"), Range(0f, .35f), Tooltip("行走或快跑中，指向/握拳判定短暂丢失（未确认、中指或小指抖动）时延续上一方向的最长时间；手张开、手腕放低或追踪失效仍立即停止。")]
        public float picoWalkGraceSeconds = .30f;
        [InspectorName("PICO 指向转握拳过渡桥接（秒）"), Range(.18f, .55f), Tooltip("行走中食指主动卷向握拳（其余手指仍收拢、未张手）时的最长衔接时间，消除 0.25-0.32s 握拳过程中的停顿卡顿；张手或放低腕部仍立即停止。")]
        public float picoClenchBridgeSeconds = .45f;
        [InspectorName("PICO 起步后解锁快跑最短时长（秒）"), Range(0f, .20f), Tooltip("防止极短偶发指向瞬间武装快跑窗口；已稳定步行超过此时间后再握拳即可无缝快跑。")]
        public float picoSprintArmSeconds = .06f;
        [InspectorName("选点传送最大高差（米）"), Min(.35f), Tooltip("允许选点传送跨上或跨下台阶、高台的最大高度差；仍要求落点可站立且无墙体遮挡。")]
        public float teleportMaxVerticalDelta = 2.6f;
        bool lastWalkWasSprint;
        double walkStartedAt = double.NegativeInfinity;
        double lastGroundPointAt = double.NegativeInfinity;
        ExplorationMovement? selectedMovement;
        public ExplorationMovement ExplorationMode => selectedMovement ?? defaultExplorationMovement;
        public string ExplorationModeName => ExplorationMode switch {
            ExplorationMovement.Teleport => "选点传送", ExplorationMovement.AutoWalk => "选点自动行走", _ => "食指行走／握拳快跑"
        };
        public string ExplorationHint => ExplorationMode switch {
            ExplorationMovement.Teleport => "伸出左食指看引导线，指向想去的地面，收拢其余手指，落点圆环填满即传送。",
            ExplorationMovement.AutoWalk => "伸出左食指看引导线，指向想去的地面，收拢其余手指。落点圆环填满后可松手，角色会走到落点。",
            _ => "左食指指向行走，行走中握左拳快跑并转动拳头转向，张手即停。"
        };
        internal bool PickingGround => UsesEncounterModes && !EncounterCombat && ExplorationMode != ExplorationMovement.PointWalk;
        bool aimingAtGround, autoWalking, groundGuideVisible;
        Vector3 groundGuideEnd;
        RaycastHit aimFloor;
        Vector3 autoDestination, walkHeading;
        double lastPointAt = double.NegativeInfinity;
        internal double LastPointWalkAt => lastPointAt;
        readonly object groundTarget = new();

        float appliedUserHeightOffset;

        internal void SetUserHeightOffset(float offsetMeters)
        {
            float clamped = Mathf.Clamp(offsetMeters, -0.30f, 0.30f);
            float delta = clamped - appliedUserHeightOffset;
            if (Mathf.Abs(delta) < 0.0001f) return;
            appliedUserHeightOffset = clamped;
            rigFloorOffset -= delta;
            if (rigRoot) rigRoot.position += Vector3.up * delta;
        }

        internal void LoadExplorationPreference()
        {
            int saved = PlayerPrefs.GetInt(ExplorationPreference, (int)defaultExplorationMovement);
            SetExplorationMode(System.Enum.IsDefined(typeof(ExplorationMovement), saved) ? (ExplorationMovement)saved : defaultExplorationMovement);
            int combat = PlayerPrefs.GetInt(CombatPreference, (int)defaultCombatMovement);
            SetCombatMode(System.Enum.IsDefined(typeof(CombatMovement), combat) ? (CombatMovement)combat : defaultCombatMovement);
        }
        public void SetExplorationMode(ExplorationMovement mode)
        {
            if (!System.Enum.IsDefined(typeof(ExplorationMovement), mode) || mode == ExplorationMode) return;
            selectedMovement = mode;
            if (!EncounterCombat) { ResetInput(); needNeutral = true; }
        }
        public void CycleExplorationMode()
        {
            SetExplorationMode(ExplorationMode switch {
                ExplorationMovement.Teleport => ExplorationMovement.PointWalk,
                ExplorationMovement.PointWalk => ExplorationMovement.AutoWalk, _ => ExplorationMovement.Teleport
            });
            PlayerPrefs.SetInt(ExplorationPreference, (int)ExplorationMode);
            PlayerPrefs.Save();
        }

        public void SetCombatMode(CombatMovement mode)
        {
            if (!System.Enum.IsDefined(typeof(CombatMovement), mode) || mode == CombatMode) return;
            selectedCombatMovement = mode;
            if (EncounterCombat) { ResetInput(); needNeutral = true; RefreshAuthoredMarkers(); }
        }

        public void CycleCombatMode()
        {
            SetCombatMode(CombatMode == CombatMovement.PointWalk ? CombatMovement.NodeTeleport : CombatMovement.PointWalk);
            PlayerPrefs.SetInt(CombatPreference, (int)CombatMode);
            PlayerPrefs.Save();
        }

        void StopExploration()
        {
            lastPointAt = double.NegativeInfinity;
            walkStartedAt = double.NegativeInfinity;
            lastGroundPointAt = double.NegativeInfinity;
            lastWalkWasSprint = autoWalking = aimingAtGround = groundGuideVisible = false;
            EndWalkStride();
            walking = false;
        }

        void ProcessWalkingInput(NavigationHandInput hand, bool fresh, float dt, double now)
        {
            CandidateNode = null;
            debugCandidates.Clear();
            if (!EncounterCombat) motionReason = "探索中";
            if (SealProtectionActive || hand.bothHandsLow)
            {
                StopExploration();
                rayState.Suspend();
                Status = "移动停止：手部追踪中断、结印或双手放低";
                return;
            }
            if (!fresh)
            {
                if (hand.leftPartialEvidence)
                {
                    lastWalkWasSprint = autoWalking = aimingAtGround = groundGuideVisible = false;
                    walkStartedAt = double.NegativeInfinity;
                    EndWalkStride();
                    walking = false;
                }
                else StopExploration();
                rayState.Suspend();
                Status = "移动停止：手部追踪中断、结印或双手放低";
                return;
            }
            if (PickingGround)
            {
                if (autoWalking)
                {
                    groundGuideVisible = false;
                    if (rayState.NeedsRelease)
                        rayState.Process(null, !hand.leftPoseUnconfirmed, !rawInput.leftPointing && !rawInput.leftNavigationPointing,
                            hand.leftObserved, now, rayNavigation, gestures);
                    AdvanceAutoWalk(dt);
                }
                else PickGround(hand, now);
                return;
            }
            bool raised = hand.leftWrist.y >= head.position.y - EffectiveNavigationDropBelowHead(hand);
            // A valid wrist can keep reporting while finger classification crosses Neutral.
            // The gesture transition has a separate budget from the maximum tracking gap.
            bool preserveSprintTransition = hand.leftPartialEvidence || hand.steamVrSprintTransition;
            float pointToFist = preserveSprintTransition ? Mathf.Max(gestures.sampleMaxGap, picoPointToFistSeconds) : gestures.sampleMaxGap;
            bool sprintFist = hand.leftClosed || (hand.leftPartialEvidence && hand.leftArmedFist);
            bool sprint = raised && sprintFist && now - lastPointAt <= pointToFist;
            bool pointing = false;
            if (!sprint && hand.leftPointing && hand.leftRayValid)
            {
                if (TryHorizontal(hand.leftRayDirection, out var pointHeading) ||
                    (head && TryHorizontal(head.forward, out pointHeading)))
                {
                    pointing = true;
                    walkHeading = pointHeading;
                }
            }
            // PICO/SteamVR only: a one-sample classification flick (pointing<->fist, middle/ring jitter)
            // must not stutter the walk. Extend to picoClenchBridgeSeconds when actively curling into a fist or sprinting.
            float graceWindow = hand.leftPartialEvidence && (hand.leftClenching || lastWalkWasSprint)
                ? Mathf.Max(picoWalkGraceSeconds, picoClenchBridgeSeconds)
                : picoWalkGraceSeconds;
            bool graceWalk = !sprint && !pointing && preserveSprintTransition && raised && walking && !hand.leftOpen &&
                now - lastPointAt <= graceWindow && RpgGestureState.Finite(walkHeading) && walkHeading.sqrMagnitude > .5f;
            if (!sprint && !pointing && !graceWalk)
            {
                // 张手或放低手腕必须立即清空 lastPointAt（防止张手停下后再握拳误起跑）；其余非张手瞬时抖动保留快跑窗口
                if (!raised || hand.leftOpen || (!preserveSprintTransition && (hand.leftPoseUnconfirmed || hand.leftPointing)))
                    lastPointAt = double.NegativeInfinity;
                walkStartedAt = double.NegativeInfinity;
                EndWalkStride();
                walking = false;
                lastWalkWasSprint = false;
                Status = !hand.leftPartialEvidence ? "等待左食指水平指向" :
                    !raised ? "移动停止：左腕过低" : hand.leftClosed ? "快跑需要先沿左食指走，再握拳" :
                    hand.leftPoseUnconfirmed ? "左手形证据不足，等待有效指向或握拳" :
                    hand.leftPointing ? "左食指缺少有效水平指向" : "等待左食指水平指向";
                return;
            }
            bool running = sprint || (graceWalk && lastWalkWasSprint);
            if (sprint && TryHorizontal(hand.leftFistDirection, out var fistHeading))
                walkHeading = fistHeading;
            if (!graceWalk)
            {
                if (!walking) walkStartedAt = now;
                if (sprint || !preserveSprintTransition || now - walkStartedAt >= picoSprintArmSeconds)
                    lastPointAt = hand.leftObserved;
            }
            lastWalkWasSprint = running;
            float pitch = Mathf.Abs(Mathf.Asin(Mathf.Clamp(head.forward.y, -1, 1)) * Mathf.Rad2Deg);
            float t = Mathf.InverseLerp(pitchSlowStart, Mathf.Max(pitchSlowStart + 1, pitchSlowEnd), pitch);
            float floorPitchFactor = Mathf.Max(0.75f, minimumPitchFactor);
            pitchFactor = pitchSlowsWalk ? Mathf.Lerp(1, floorPitchFactor, Mathf.SmoothStep(0, 1, t)) : 1;
            WalkStep(walkHeading * (dt * Mathf.Max(.05f, exploreSpeed) * pitchFactor * (running ? Mathf.Max(1, sprintMultiplier) : 1)),
                running ? "握拳快跑" : "沿食指方向行走");
        }

        bool WalkStep(Vector3 step, string status)
        {
            if (step.sqrMagnitude > 0) MovementStarting?.Invoke();
            walking = true;
            if (step == Vector3.zero) { EndWalkStride(); Status = "等待连续移动采样"; return false; }
            if (!TrySmoothStep(step, out var travel, out var reason))
            {
                EndWalkStride();
                Status = "移动停止：" + reason;
                return false;
            }
            if (!EncounterCombat && walking && movedThisAction) ExplorationTravelled?.Invoke(new Vector2(travel.x, travel.z).magnitude);
            Status = status;
            return true;
        }

        bool FirstGroundSurface(Vector3 origin, Vector3 direction, out RaycastHit landing)
        {
            landing = default;
            if (!RpgGestureState.Finite(origin) || !RpgGestureState.Finite(direction))
                return false;
            // Measure reach from the player on the floor, allowing for the raised hand's longer, slanted ray.
            float rayLength = offNodeRange + Vector3.Distance(origin, ExpectedFloor);
            int count = Physics.RaycastNonAlloc(origin, direction, smoothHits, rayLength,
                floorLayers.value | obstacleLayers.value, QueryTriggerInteraction.Ignore);
            if (count == smoothHits.Length) return false;
            for (int i = 0; i < count; i++)
                if (!Ignored(smoothHits[i].collider) && (!landing.collider || smoothHits[i].distance < landing.distance)) landing = smoothHits[i];
            return landing.collider;
        }

        bool CanLandAt(RaycastHit landing)
        {
            if ((floorLayers.value & (1 << landing.collider.gameObject.layer)) == 0 ||
                Vector3.Angle(landing.normal, Vector3.up) > maximumSlope) return false;
            if (!SmoothFloor(ExpectedFloor, Mathf.Max(0.06f, skin * 2f), out var from, out _) &&
                !TryFloor(ExpectedFloor, floorLayers, out from, out _)) return false;
            Vector3 delta = landing.point - from.point;
            if (delta.sqrMagnitude < nodeTolerance * nodeTolerance || delta.sqrMagnitude > offNodeRange * offNodeRange) return false;
            if (ExplorationMode == ExplorationMovement.Teleport)
            {
                float maxVert = Mathf.Max(maximumFloorStep, teleportMaxVerticalDelta);
                if (Mathf.Abs(delta.y) > maxVert) return false;
                if (!ClearCapsule(landing, from.point, obstacleLayers, out _)) return false;
                return Visible(from.point, landing.point, obstacleLayers) &&
                       TorsoVisible(from.point, landing.point, obstacleLayers);
            }
            if (Mathf.Abs(delta.y) > maximumFloorStep) return false;
            return TrySmoothLeg(from, from.point, delta, 0f, out _, out _, out _, stepUpLimit: maximumFloorStep);
        }

        bool TorsoVisible(Vector3 from, Vector3 to, int obstacles)
        {
            float torsoHeight = Mathf.Clamp((head.position.y - from.y) * 0.56f, 0.55f, 1.05f);
            Vector3 start = from + Vector3.up * torsoHeight;
            Vector3 delta = to + Vector3.up * torsoHeight - start;
            float distance = delta.magnitude;
            if (distance <= .005f) return true;
            int count = Physics.RaycastNonAlloc(start, delta / distance, smoothHits, distance, obstacles, QueryTriggerInteraction.Ignore);
            if (count == smoothHits.Length) return false;
            for (int i = 0; i < count; i++) if (!Ignored(smoothHits[i].collider)) return false;
            return true;
        }

        internal bool TryGetGroundAimGuide(out Vector3 origin, out Vector3 end)
        {
            origin = filteredInput.leftRayOrigin;
            end = groundGuideEnd;
            return isActiveAndEnabled && PickingGround && groundGuideVisible;
        }

        bool UpdateGroundAimGuide(NavigationHandInput hand, out RaycastHit hit)
        {
            hit = default;
            groundGuideVisible = hand.leftRayValid && (hand.leftPointing || hand.leftIndexAim) &&
                !hand.leftOpen && hand.leftWrist.y >= head.position.y - EffectiveNavigationDropBelowHead(hand) &&
                RpgGestureState.Finite(hand.leftRayOrigin) && RpgGestureState.Finite(hand.leftRayDirection) &&
                hand.leftRayDirection.sqrMagnitude > .0001f;
            if (!groundGuideVisible) return false;
            bool contact = FirstGroundSurface(hand.leftRayOrigin, hand.leftRayDirection, out hit);
            groundGuideEnd = contact ? hit.point :
                hand.leftRayOrigin + hand.leftRayDirection.normalized * Mathf.Min(3f, offNodeRange);
            return contact;
        }

        bool SameGroundAim(Vector3 origin, RaycastHit hit)
        {
            if (!aimingAtGround || !aimFloor.collider) return false;
            Vector3 offset = hit.point - aimFloor.point;
            if (Mathf.Abs(Vector3.Dot(offset, aimFloor.normal)) > targetFloorTolerance) return false;
            float distance = offset.magnitude;
            if (distance <= rayNavigation.hitRadius) return true;
            // At a shallow angle a small wrist pitch change projects far along the floor.
            return distance <= 1f && Vector3.Angle(aimFloor.point - origin, hit.point - origin) <= 2.2f;
        }

        void PickGround(NavigationHandInput hand, double now)
        {
            bool contact = UpdateGroundAimGuide(hand, out var hit);
            if (rayNavigation == null || !rayNavigation.Valid) { aimingAtGround = false; rayState.Suspend(); Status = "探索选点配置无效"; return; }
            // On PICO, tolerate a brief <=0.10s finger-curl flicker during active dwell as long as
            // the hand is still raised, not open/fist, and emitting a valid wrist aim ray.
            bool picoDwellBridge = hand.leftPartialEvidence && !hand.leftPointing && hand.leftIndexAim &&
                !hand.leftOpen && !hand.leftClosed && aimingAtGround && rayState.IsTracking(groundTarget) &&
                now - lastGroundPointAt <= .10;
            bool pointingConfirmed = (hand.leftPointing && !hand.leftPoseUnconfirmed) || picoDwellBridge;
            if (hand.leftPointing && !hand.leftPoseUnconfirmed)
                lastGroundPointAt = now;
            else if (hand.leftOpen || hand.leftClosed || !hand.leftRayValid)
                lastGroundPointAt = double.NegativeInfinity;
            bool hasHit = contact && pointingConfirmed && CanLandAt(hit);
            if (hasHit && !SameGroundAim(hand.leftRayOrigin, hit))
            {
                rayState.Suspend();
                aimFloor = hit;
            }
            aimingAtGround = hasHit;
            selectedRayFloor = hasHit ? aimFloor : default;
            bool evidence = (!hand.leftPoseUnconfirmed || picoDwellBridge) && (!pointingConfirmed || hand.leftRayValid);
            bool confirm = rayState.Process(hasHit ? groundTarget : null, evidence, !pointingConfirmed, hand.leftObserved, now,
                rayNavigation, gestures, countPreparationTowardsDwell: true);
            Status = rayState.Status;
            if (!confirm) return;
            aimingAtGround = false;
            lastGroundPointAt = double.NegativeInfinity;
            // Recheck the displayed point in case an obstacle or a moving floor changed during dwell.
            if (!FirstGroundSurface(hand.leftRayOrigin, (aimFloor.point - hand.leftRayOrigin).normalized, out hit) ||
                Vector3.Distance(hit.point, aimFloor.point) > .02f || !CanLandAt(hit))
            {
                rayState.Reset();
                Status = "落点已改变，请重新指向";
                return;
            }
            CommitExplorationLanding(hit.point);
        }

        void CommitExplorationLanding(Vector3 point)
        {
            if (ExplorationMode == ExplorationMovement.Teleport)
            {
                Translate(point - PlayerFloorPosition, PlayerMovementKind.Navigation);
                Status = "已传送至所选落点";
                RpgFeedbackSignals.Raise(Feedback, RpgActionCue.Moved, this);
            }
            else
            {
                autoDestination = point;
                MovementStarting?.Invoke();
                autoWalking = true;
                Status = "已选定自动行走终点";
            }
        }

        void AdvanceAutoWalk(float dt)
        {
            Vector3 delta = Vector3.ProjectOnPlane(autoDestination - PlayerFloorPosition, Vector3.up);
            if (delta.magnitude <= .012f) { StopExploration(); Status = "已到达所选落点"; return; }
            if (dt <= 0) { EndWalkStride(); Status = "等待下一帧继续自动行走"; return; }
            var step = Vector3.ClampMagnitude(delta, dt * Mathf.Max(.05f, exploreSpeed));
            if (!WalkStep(step, "正在走向所选落点") ||
                Vector3.ProjectOnPlane(autoDestination - PlayerFloorPosition, Vector3.up).sqrMagnitude >= delta.sqrMagnitude)
            {
                StopExploration();
                Status = "自动行走已中止，请重新选点";
            }
        }
    }
}
