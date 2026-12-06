using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.TimeScale;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>悬锤（Plumb_Cord_And_Bob）阻尼双轴摆动交互体：支持交互轻拨与手部擦碰驱动。</summary>
    public class PlumbPendulumInteractable : InteractableBase, ITimeScalable
    {
        [Header("三、悬锤摆动参数")]
        [InspectorName("摆动枢轴（Plumb_Cord_And_Bob）")] public Transform pendulumPivot;
        [InspectorName("垂锤重心点（可选）")] public Transform bobPoint;
        [InspectorName("等效摆长（米）"), Min(0.05f)] public float cordLength = 0.85f;
        [InspectorName("重力加速度（米/秒²）"), Min(0.1f)] public float gravity = 9.81f;
        [InspectorName("角阻尼（1/秒）"), Min(0f)] public float angularDamping = 0.35f;
        [InspectorName("最大摆角（度）"), Range(1f, 80f)] public float maxAngleDegrees = 40f;
        [InspectorName("交互轻拨角速度（度/秒）"), Min(0f)] public float nudgeAngularSpeedDeg = 65f;
        [InspectorName("局部摆动平面轴 A")] public Vector3 swingAxisA = Vector3.right;
        [InspectorName("局部摆动平面轴 B")] public Vector3 swingAxisB = Vector3.forward;

        [Header("四、手部近距擦碰")]
        [InspectorName("启用手部擦碰摆动")] public bool enableHandBrush = true;
        [InspectorName("手部擦碰半径（米）"), Min(0.01f)] public float brushRadius = 0.20f;
        [InspectorName("手部擦碰冷却（秒）"), Min(0.05f)] public float brushCooldownSeconds = 0.35f;

        [Header("五、手部抓拉放摆")]
        [InspectorName("启用手部抓拉悬锤")] public bool enableHandGrab = true;
        [InspectorName("抓拉捕获半径（米）"), Min(0.05f)] public float grabRadius = 0.24f;
        [InspectorName("撒手最大初始角速度（度/秒）"), Min(30f)] public float maxReleaseAngularSpeedDeg = 240f;
        [InspectorName("抓持丢失宽限（秒）"), Min(0.05f)] public float grabTrackLostGraceSeconds = 0.28f;

        Quaternion restLocalRotation = Quaternion.identity;
        Transform capturedPivot;
        Vector2 anglesDeg;
        Vector2 angularVelocityDeg;
        double nextBrushTime = double.NegativeInfinity;

        bool isGrabbed;
        bool grabbedLeft;
        bool grabbedWithFist;
        long grabClaim;
        LinearRpgController grabPlayer;
        string grabPinchSource;
        double grabLostAt = double.NaN;
        Vector3 lastGrabHandWorldPos;
        Vector2 smoothedGrabAngVelDeg;
        bool prevLeftGraspActive;
        bool prevRightGraspActive;

        public Vector2 CurrentAnglesDeg => anglesDeg;
        public Vector2 AngularVelocityDeg => angularVelocityDeg;
        public bool IsGrabbed => isGrabbed;
        public TimeScaleTargetMask TimeTargetCategory => TimeScaleTargetMask.SceneObject;
        public float TimeFix { get; private set; } = 1f;
        public TimeScaleCategory ActiveTimeCategory { get; private set; } = TimeScaleCategory.None;
        public object ActiveTimeSource { get; private set; }

        protected override bool IsBusy => isGrabbed;
        protected override string InteractionVerb => "Swung";
        Transform TargetPivot => pendulumPivot ? pendulumPivot : transform;

        public void RegisterToTimeManager()
        {
            if (TimeManager.Instance is { } tm)
                tm.Register(this);
        }

        public void UnregisterFromTimeManager()
        {
            if (TimeManager.HasInstance)
                TimeManager.Instance.Unregister(this);
            else
                ApplyTimeScale(TimeScaleSnapshot.Normal);
        }

        public void ApplyTimeScale(in TimeScaleSnapshot snapshot)
        {
            TimeFix = Mathf.Max(0f, snapshot.Scale);
            ActiveTimeCategory = snapshot.Category;
            ActiveTimeSource = snapshot.Source;
        }

        protected virtual void Awake()
        {
            EnsureRestCaptured();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            RegisterToTimeManager();
        }

        protected override void OnDisable()
        {
            UnregisterFromTimeManager();
            if (isGrabbed)
                ReleaseGrab(playEffects: false);
            base.OnDisable();
        }

        protected virtual void Update()
        {
            var player = ResolvePlayer(defaultPlayer);
            double realtimeNow = Time.realtimeSinceStartupAsDouble;

            if (isGrabbed)
            {
                TickActiveGrab(player, Time.deltaTime, realtimeNow);
                return;
            }

            if (enableHandGrab)
                TryCheckDirectHandGrab(player, realtimeNow);

            if (isGrabbed)
                return;

            if (enableHandBrush)
                CheckHandBrush();
            TickPendulum(Time.deltaTime * TimeFix);
        }

        public override bool TryInteract(in InteractionContext context)
        {
            EnsureRestCaptured();
            ApplyImpulseFromOrigin(context.Origin, nudgeAngularSpeedDeg);
            return true;
        }

        public override bool TryPickup(Transform target, bool left, PlayerHandObservation hand)
        {
            if (!enableHandGrab || !registerWithHandPickup || !target || isGrabbed)
                return false;
            var anchor = InteractionAnchor;
            if (target != anchor && target != transform)
                return false;
            if (hand.pinchValid && !hand.PinchDown(.040f))
                return false;

            var player = ResolvePlayer(defaultPlayer);
            if (!player) player = ResolvePlayer(InteractionContext.Scripted(origin: anchor.position));
            if (player && !player.CanAct)
                return false;

            var probe = InteractionContext.FromHand(player, left, hand, anchor.position);
            if (!CanInteract(probe, out _))
                return false;

            Vector3 handPoint = ResolveGrabPoint(hand, GetBobWorldPosition());
            return TryBeginGrab(handPoint, left, player, hand.pinchSource, grabbedWithFist: false);
        }

        /// <summary>开始由指定世界点/手部抓拉悬锤；供 VR 手势与自动化测试调用。</summary>
        public bool TryBeginGrab(Vector3 handWorldPos, bool left = false, LinearRpgController player = null, string pinchSource = null) =>
            TryBeginGrab(handWorldPos, left, player, pinchSource, grabbedWithFist: false);

        bool TryBeginGrab(Vector3 handWorldPos, bool left, LinearRpgController player, string pinchSource, bool grabbedWithFist)
        {
            if (isGrabbed) return false;
            EnsureRestCaptured();

            var ownerPlayer = player ? player : ResolvePlayer(defaultPlayer);
            long newClaim = 0;
            if (ownerPlayer && !ownerPlayer.Input.TryAcquireInteraction(this, out newClaim))
                return false;

            isGrabbed = true;
            grabbedLeft = left;
            this.grabbedWithFist = grabbedWithFist;
            grabClaim = newClaim;
            grabPlayer = ownerPlayer;
            grabPinchSource = pinchSource;
            grabLostAt = double.NaN;
            smoothedGrabAngVelDeg = Vector2.zero;
            lastGrabHandWorldPos = handWorldPos;

            UpdateGrabPosition(handWorldPos, 0f);
            return true;
        }

        /// <summary>将抓持中的悬锤拉向手部世界坐标，受绳长与最大摆角锥约束。</summary>
        public void UpdateGrabPosition(Vector3 handWorldPos, float deltaTime)
        {
            if (!isGrabbed) return;
            EnsureRestCaptured();
            Transform pivot = TargetPivot;
            if (!pivot) return;

            Vector2 previousAngles = anglesDeg;
            Vector3 toHandWorld = handWorldPos - pivot.position;
            ResolveSwingAxes(pivot, out Vector3 localDown, out Vector3 axisA, out Vector3 axisB);

            Vector3 tangentA = Vector3.Cross(axisA, localDown);
            Vector3 tangentB = Vector3.Cross(axisB, localDown);
            tangentA = tangentA.sqrMagnitude > 1e-6f ? tangentA.normalized : Vector3.forward;
            tangentB = tangentB.sqrMagnitude > 1e-6f ? tangentB.normalized : Vector3.right;

            Transform parent = pivot.parent;
            Vector3 dirLocal = parent
                ? Quaternion.Inverse(restLocalRotation) * parent.InverseTransformDirection(toHandWorld)
                : Quaternion.Inverse(restLocalRotation) * toHandWorld;

            if (dirLocal.sqrMagnitude < 1e-6f)
                dirLocal = localDown;
            else
                dirLocal.Normalize();

            float dotDown = Mathf.Clamp(Vector3.Dot(dirLocal, localDown), -1f, 1f);
            float totalAngleDeg = Mathf.Acos(dotDown) * Mathf.Rad2Deg;
            if (totalAngleDeg > maxAngleDegrees)
            {
                Vector3 perp = dirLocal - localDown * dotDown;
                Vector3 perpDir = perp.sqrMagnitude > 1e-6f ? perp.normalized : tangentA;
                float rad = maxAngleDegrees * Mathf.Deg2Rad;
                dirLocal = localDown * Mathf.Cos(rad) + perpDir * Mathf.Sin(rad);
            }

            // Solve Euler factors matching AngleAxis(angles.x, axisA) * AngleAxis(angles.y, axisB) * localDown.
            float angleY = Mathf.Asin(Mathf.Clamp(Vector3.Dot(dirLocal, tangentB), -0.999f, 0.999f)) * Mathf.Rad2Deg;
            float angleX = Mathf.Atan2(Vector3.Dot(dirLocal, tangentA), Vector3.Dot(dirLocal, localDown)) * Mathf.Rad2Deg;
            Vector2 targetAngles = new Vector2(angleX, angleY);
            if (targetAngles.magnitude > maxAngleDegrees && targetAngles.magnitude > 1e-4f)
                targetAngles = targetAngles.normalized * maxAngleDegrees;

            anglesDeg = targetAngles;
            if (deltaTime > 1e-4f)
            {
                Vector2 rawVel = Vector2.ClampMagnitude((anglesDeg - previousAngles) / deltaTime, maxReleaseAngularSpeedDeg);
                float blend = 1f - Mathf.Exp(-14f * Mathf.Min(deltaTime, 0.1f));
                smoothedGrabAngVelDeg = Vector2.Lerp(smoothedGrabAngVelDeg, rawVel, blend);
                angularVelocityDeg = smoothedGrabAngVelDeg;
            }
            else
            {
                angularVelocityDeg = Vector2.zero;
            }

            pivot.localRotation = restLocalRotation * Quaternion.AngleAxis(anglesDeg.x, axisA) * Quaternion.AngleAxis(anglesDeg.y, axisB);
            lastGrabHandWorldPos = handWorldPos;
        }

        /// <summary>松开手部抓持，保留切向摆动角速度并切换回物理自由摆动。</summary>
        public void ReleaseGrab() => ReleaseGrab(playEffects: true);

        void ReleaseGrab(bool playEffects)
        {
            if (!isGrabbed) return;

            var ownerPlayer = grabPlayer;
            if (grabClaim != 0 && ownerPlayer)
                ownerPlayer.Input.ReleaseInteraction(this, grabClaim);

            isGrabbed = false;
            grabClaim = 0;
            grabPlayer = null;
            grabLostAt = double.NaN;
            nextBrushTime = Time.timeAsDouble + brushCooldownSeconds;

            angularVelocityDeg = Vector2.ClampMagnitude(smoothedGrabAngVelDeg, maxReleaseAngularSpeedDeg);
            if (anglesDeg.magnitude < 1.2f && angularVelocityDeg.magnitude < 12f)
                ApplyImpulseFromOrigin(lastGrabHandWorldPos, nudgeAngularSpeedDeg);

            if (playEffects)
            {
                if (audioProfile) PlayClipFromProfile(audioProfile, true);
                if (completionFlowNode && ownerPlayer)
                    ownerPlayer.MarkFlowCompleted(completionFlowNode);
                WorldTriggerEvents.Publish(this, InteractionVerb, completionFlowNode ? completionFlowNode.EffectiveId : null);
            }
        }

        internal void StepHand(bool left, in PlayerHandObservation hand, float deltaTime, double now)
        {
            if (!isGrabbed)
            {
                if (IsHandGrasping(hand) && TryBeginGrab(ResolveGrabPoint(hand, GetBobWorldPosition()), left, ResolvePlayer(defaultPlayer), hand.pinchSource, grabbedWithFist: !hand.PinchDown(.042f)))
                    return;
                TickPendulum(deltaTime);
                return;
            }

            UpdateGrabFromObservation(hand, deltaTime, now);
        }

        /// <summary>推进阻尼摆动积分；供 Update 及自动化测试确定性调用。</summary>
        public void TickPendulum(float deltaTime)
        {
            EnsureRestCaptured();
            Transform pivot = TargetPivot;
            if (!pivot) return;

            float remaining = Mathf.Max(0f, deltaTime);
            const float maxStep = 0.02f;
            float omegaSq = gravity / Mathf.Max(0.05f, cordLength);

            while (remaining > 0f)
            {
                float dt = Mathf.Min(remaining, maxStep);
                remaining -= dt;

                float ax = -omegaSq * Mathf.Sin(anglesDeg.x * Mathf.Deg2Rad) * Mathf.Rad2Deg - angularDamping * angularVelocityDeg.x;
                float ay = -omegaSq * Mathf.Sin(anglesDeg.y * Mathf.Deg2Rad) * Mathf.Rad2Deg - angularDamping * angularVelocityDeg.y;

                angularVelocityDeg.x += ax * dt;
                angularVelocityDeg.y += ay * dt;
                anglesDeg += angularVelocityDeg * dt;

                float mag = anglesDeg.magnitude;
                if (mag > maxAngleDegrees && mag > 0.0001f)
                {
                    Vector2 normal = anglesDeg / mag;
                    anglesDeg = normal * maxAngleDegrees;
                    float radialVel = Vector2.Dot(angularVelocityDeg, normal);
                    if (radialVel > 0f)
                        angularVelocityDeg -= normal * radialVel;
                }
            }

            ResolveSwingAxes(pivot, out _, out Vector3 axisA, out Vector3 axisB);
            pivot.localRotation = restLocalRotation * Quaternion.AngleAxis(anglesDeg.x, axisA) * Quaternion.AngleAxis(anglesDeg.y, axisB);
        }

        void EnsureRestCaptured()
        {
            Transform pivot = TargetPivot;
            if (!pivot || capturedPivot == pivot) return;
            restLocalRotation = pivot.localRotation;
            capturedPivot = pivot;
        }

        Vector3 GetBobWorldPosition()
        {
            if (bobPoint) return bobPoint.position;
            Transform pivot = TargetPivot;
            return pivot ? pivot.position - Vector3.up * cordLength : transform.position;
        }

        void ResolveSwingAxes(Transform pivot, out Vector3 localDown, out Vector3 axisA, out Vector3 axisB)
        {
            Transform parent = pivot ? pivot.parent : null;
            localDown = parent
                ? Quaternion.Inverse(restLocalRotation) * parent.InverseTransformDirection(Vector3.down)
                : Quaternion.Inverse(restLocalRotation) * Vector3.down;
            if (localDown.sqrMagnitude < 0.0001f)
                localDown = Vector3.down;
            localDown.Normalize();

            axisA = swingAxisA.sqrMagnitude > 0.0001f ? swingAxisA.normalized : Vector3.right;
            axisB = swingAxisB.sqrMagnitude > 0.0001f ? swingAxisB.normalized : Vector3.forward;

            // Guard against parent-space axes on rotated FBX pivots aligning with localDown.
            if (Mathf.Abs(Vector3.Dot(axisA, localDown)) > 0.85f)
            {
                Vector3 fallback = Vector3.Cross(localDown, axisB);
                axisA = fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.right;
            }
            if (Mathf.Abs(Vector3.Dot(axisB, localDown)) > 0.85f || Vector3.Cross(axisA, axisB).sqrMagnitude < 0.01f)
            {
                Vector3 fallback = Vector3.Cross(localDown, axisA);
                axisB = fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.forward;
            }
        }

        void ApplyImpulseFromOrigin(Vector3 origin, float speedDeg)
        {
            Transform pivot = TargetPivot;
            if (!pivot || speedDeg <= 0f) return;

            Transform parent = pivot.parent;
            Vector3 bobPos = GetBobWorldPosition();
            Vector3 pushWorld = Vector3.ProjectOnPlane(bobPos - origin, Vector3.up);
            if (pushWorld.sqrMagnitude < 0.0001f)
            {
                pushWorld = parent
                    ? Vector3.ProjectOnPlane(parent.forward + parent.right * 0.35f, Vector3.up)
                    : Vector3.forward + Vector3.right * 0.35f;
                if (pushWorld.sqrMagnitude < 0.0001f)
                    pushWorld = Vector3.forward;
            }

            Vector3 pushLocal = parent
                ? Quaternion.Inverse(restLocalRotation) * parent.InverseTransformDirection(pushWorld)
                : Quaternion.Inverse(restLocalRotation) * pushWorld;

            ResolveSwingAxes(pivot, out Vector3 localDown, out Vector3 axisA, out Vector3 axisB);
            Vector3 tangentA = Vector3.Cross(axisA, localDown);
            Vector3 tangentB = Vector3.Cross(axisB, localDown);

            Vector2 dir = new Vector2(Vector3.Dot(pushLocal, tangentA), Vector3.Dot(pushLocal, tangentB));
            if (dir.sqrMagnitude < 0.0001f)
                dir = new Vector2(1f, 0.35f);

            angularVelocityDeg += dir.normalized * speedDeg;
        }

        void TickActiveGrab(LinearRpgController player, float deltaTime, double now)
        {
            if (!player || !player.CanAct || player.UiInputOwned ||
                (grabClaim != 0 && !player.Input.OwnsInteraction(this, grabClaim)))
            {
                ReleaseGrab(playEffects: true);
                return;
            }

            PlayerHandObservation hand = grabbedLeft ? player.Input.LeftPickupHand : player.Input.LatestHand;
            UpdateGrabFromObservation(hand, deltaTime, now);
        }

        void UpdateGrabFromObservation(in PlayerHandObservation hand, float deltaTime, double now)
        {
            float maxAge = grabPlayer ? grabPlayer.handSampleMaxAge : 0.25f;
            bool fresh = PlayerHandObservation.Fresh(hand.rightValid, hand.rightObserved, now, maxAge);
            if (!fresh)
            {
                if (double.IsNaN(grabLostAt)) grabLostAt = now;
                if (now - grabLostAt > grabTrackLostGraceSeconds)
                    ReleaseGrab(playEffects: true);
                return;
            }

            grabLostAt = double.NaN;
            if (!string.IsNullOrEmpty(hand.pinchSource))
                grabPinchSource = hand.pinchSource;

            bool shouldRelease = grabbedWithFist
                ? (!hand.rightClosed && (!hand.pinchValid || hand.PinchUp(.054f)))
                : (hand.pinchValid ? hand.PinchUp(.054f) : !hand.rightClosed);
            if (hand.rightOpen && !hand.PinchDown(.040f))
                shouldRelease = true;

            if (shouldRelease)
            {
                ReleaseGrab(playEffects: true);
                return;
            }

            Vector3 handPoint = ResolveGrabPoint(hand, lastGrabHandWorldPos);
            UpdateGrabPosition(handPoint, deltaTime);
        }

        void TryCheckDirectHandGrab(LinearRpgController player, double now)
        {
            if (!player || !player.CanAct || player.UiInputOwned || !player.Input.CanInteract(out _))
            {
                prevLeftGraspActive = false;
                prevRightGraspActive = false;
                return;
            }

            Vector3 bobPos = GetBobWorldPosition();
            Transform pivot = TargetPivot;
            Vector3 pivotPos = pivot ? pivot.position : bobPos + Vector3.up * cordLength;
            Vector3 bobTop = Vector3.Lerp(bobPos, pivotPos, 0.45f);
            float effectiveRadius = Mathf.Max(grabRadius, 0.22f);

            float maxAge = player.handSampleMaxAge;
            PlayerHandObservation right = player.Input.LatestHand;
            bool rightFresh = PlayerHandObservation.Fresh(right.rightValid, right.rightObserved, now, maxAge);
            bool rightGrasp = rightFresh && IsHandGrasping(right);
            if (rightGrasp && !prevRightGraspActive)
            {
                Vector3 pt = ResolveGrabPoint(right, bobPos);
                if (PlayerHandObservation.Finite(pt) && DistancePointToSegment(pt, bobTop, bobPos) <= effectiveRadius &&
                    TryBeginGrab(pt, left: false, player, right.pinchSource, grabbedWithFist: !right.PinchDown(.042f)))
                {
                    prevRightGraspActive = true;
                    return;
                }
            }
            prevRightGraspActive = rightGrasp;

            PlayerHandObservation left = player.Input.LeftPickupHand;
            bool leftFresh = PlayerHandObservation.Fresh(left.rightValid, left.rightObserved, now, maxAge);
            bool leftGrasp = leftFresh && IsHandGrasping(left);
            if (leftGrasp && !prevLeftGraspActive)
            {
                Vector3 pt = ResolveGrabPoint(left, bobPos);
                if (PlayerHandObservation.Finite(pt) && DistancePointToSegment(pt, bobTop, bobPos) <= effectiveRadius &&
                    TryBeginGrab(pt, left: true, player, left.pinchSource, grabbedWithFist: !left.PinchDown(.042f)))
                {
                    prevLeftGraspActive = true;
                    return;
                }
            }
            prevLeftGraspActive = leftGrasp;
        }

        static bool IsHandGrasping(in PlayerHandObservation hand) =>
            hand.rightValid && (hand.PinchDown(.040f) || (hand.rightClosed && !hand.rightOpen));

        static Vector3 ResolveGrabPoint(in PlayerHandObservation hand, Vector3 fallback)
        {
            if (!hand.tipUnavailable && PlayerHandObservation.Finite(hand.rightTip) &&
                (!hand.pinchValid || hand.PinchDown(.054f)))
                return hand.rightTip;
            if (hand.gripPoseValid && PlayerHandObservation.Finite(hand.gripPosition))
                return hand.gripPosition;
            if (!hand.tipUnavailable && PlayerHandObservation.Finite(hand.rightTip))
                return hand.rightTip;
            if (PlayerHandObservation.Finite(hand.rightWrist))
                return hand.rightWrist;
            return fallback;
        }

        void CheckHandBrush()
        {
            var player = ResolvePlayer(defaultPlayer);
            if (!player || !player.CanAct) return;

            double now = Time.timeAsDouble;
            if (now < nextBrushTime) return;

            Vector3 bobPos = GetBobWorldPosition();
            Transform pivot = TargetPivot;
            Vector3 pivotPos = pivot ? pivot.position : bobPos + Vector3.up * cordLength;
            Vector3 bobTop = Vector3.Lerp(bobPos, pivotPos, 0.45f);
            float effectiveRadius = Mathf.Max(brushRadius, 0.22f);

            if (TryBrushWithObservation(player.Input.LatestHand, bobTop, bobPos, effectiveRadius, now) ||
                TryBrushWithObservation(player.Input.LeftPickupHand, bobTop, bobPos, effectiveRadius, now))
                return;
        }

        bool TryBrushWithObservation(in PlayerHandObservation hand, Vector3 segA, Vector3 segB, float radius, double now)
        {
            if (TryBrushPoint(hand.rightValid, hand.rightTip, segA, segB, radius, now))
                return true;
            if (TryBrushPoint(hand.rightValid, hand.rightWrist, segA, segB, radius, now))
                return true;
            return TryBrushPoint(hand.leftValid, hand.leftWrist, segA, segB, radius, now);
        }

        bool TryBrushPoint(bool valid, Vector3 point, Vector3 segA, Vector3 segB, float radius, double now)
        {
            if (!valid || !PlayerHandObservation.Finite(point)) return false;
            if (DistancePointToSegment(point, segA, segB) > radius) return false;

            nextBrushTime = now + brushCooldownSeconds;
            ApplyImpulseFromOrigin(point, nudgeAngularSpeedDeg * 0.7f);
            if (audioProfile) PlayClipFromProfile(audioProfile, true);
            WorldTriggerEvents.Publish(this, InteractionVerb, completionFlowNode ? completionFlowNode.EffectiveId : null);
            return true;
        }

        static float DistancePointToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.000001f) return Vector3.Distance(p, a);
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            return Vector3.Distance(p, a + ab * t);
        }
    }
}
