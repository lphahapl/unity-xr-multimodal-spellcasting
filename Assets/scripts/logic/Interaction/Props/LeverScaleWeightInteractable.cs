using NarutoVR.SealCombat.Events;
using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>独立青铜砝码脚本：持有自身质量与自由抓放行为，松手按真实落点停在左盘、右钩或桌面任意位置，由天平脚本按实时重量连续算角。</summary>
    public class LeverScaleWeightInteractable : InteractableBase
    {
        [Header("三、砝码属性")]
        [InspectorName("所属天平控制器")] public LeverScaleBalanceController scale;
        [InspectorName("质量（kg）"), Min(0.01f)] public float massKg = 0.20f;
        [InspectorName("砝码名称")] public string weightLabel = "中砝码";

        [Header("四、自由抓放参数")]
        [InspectorName("启用手部抓取拖拽")] public bool enableHandDrag = true;
        [InspectorName("左秤盘放置半径（米）"), Min(0.05f)] public float panSnapRadius = 0.095f;
        [InspectorName("右秤钩挂接半径（米）"), Min(0.05f)] public float hangerSnapRadius = 0.095f;
        [InspectorName("左盘盘面允许自由偏移半径（米）"), Min(0.01f)] public float panSurfaceSpreadRadius = 0.035f;
        [InspectorName("桌面允许自由摆放半径（米）"), Min(0.10f)] public float tableFreeRestRadius = 0.22f;
        [InspectorName("近距直抓半径（米）"), Min(0.05f)] public float directGrabRadius = 0.18f;
        [InspectorName("抓持丢失宽限（秒）"), Min(0.05f)] public float grabTrackLostGraceSeconds = 0.28f;

        Transform initialParent;
        Vector3 initialWorldPosition;
        Quaternion initialWorldRotation = Quaternion.identity;
        bool tablePoseCaptured;
        bool isOnTable = true;

        Transform attachedCarrier;
        Vector3 carrierLocalOffset;

        bool isGrabbed;
        bool heldInLeft;
        bool grabbedWithFist;
        long grabClaim;
        LinearRpgController grabPlayer;
        double grabLostAt = double.NaN;
        Transform hoveredCarrier;
        Transform lastHoveredCarrier;
        double lastHoveredCarrierAt = double.NegativeInfinity;
        bool prevRightGraspActive;
        bool prevLeftGraspActive;
        LineRenderer dropIndicatorLine;
        Material dropIndicatorMat;

        public Transform AttachedCarrier => attachedCarrier;
        public Transform HoveredCarrier => hoveredCarrier;
        public bool IsGrabbed => isGrabbed;
        public bool IsOnLeftPan => scale && scale.leftPan && attachedCarrier == scale.leftPan;
        public bool IsOnRightHanger => scale && scale.rightHanger && attachedCarrier == scale.rightHanger;
        internal bool AllowProximityWeighing =>
            !isOnTable || (tablePoseCaptured && (transform.position - initialWorldPosition).sqrMagnitude > 0.0009f);

        protected override bool IsBusy => isGrabbed;
        protected override string InteractionVerb => "WeightMoved";

        protected virtual void Awake()
        {
            EnsureTablePoseCaptured();
            if (scale) scale.RegisterWeight(this);
        }

        protected virtual void Start()
        {
            EnsureTablePoseCaptured();
            if (scale) scale.RegisterWeight(this);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            EnsureTablePoseCaptured();
            if (scale) scale.RegisterWeight(this);
        }

        protected override void OnDisable()
        {
            if (isGrabbed)
                ReleaseGrab(playEffects: false);
            HideDropIndicator();
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            if (scale) scale.UnregisterWeight(this);
            if (dropIndicatorLine) Destroy(dropIndicatorLine.gameObject);
            if (dropIndicatorMat) Destroy(dropIndicatorMat);
            base.OnDestroy();
        }

        protected virtual void Update()
        {
            var player = ResolvePlayer(defaultPlayer);
            double now = Time.realtimeSinceStartupAsDouble;

            if (isGrabbed)
            {
                TickActiveGrab(player, Time.deltaTime, now);
                return;
            }

            if (enableHandDrag && scale)
                TryCheckDirectHandGrab(player, now);
        }

        public override string GetHoverPrompt(in InteractionContext context)
        {
            int grams = Mathf.RoundToInt(massKg * 1000f);
            if (isGrabbed)
            {
                if (scale && hoveredCarrier == scale.leftPan)
                    return $"{weightLabel}（{grams}g）：松手放到左秤盘";
                if (scale && hoveredCarrier == scale.rightHanger)
                    return $"{weightLabel}（{grams}g）：松手挂到右秤钩";
                return $"{weightLabel}（{grams}g）：松手放到石案";
            }

            return $"{weightLabel}（{grams}g）：捏住或握拳抓起";
        }

        protected override bool CanInteractCore(in InteractionContext context, out string reason)
        {
            if (!scale)
            {
                reason = "砝码未绑定天平控制器";
                return false;
            }
            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            // 非手部拖拽回退（脚本/桌面点按）：若未挂上右钩则放上右钩，否则放回桌面原位；不做离散多槽循环
            if (!scale) return false;
            EnsureTablePoseCaptured();
            if (IsOnRightHanger)
                PlaceOnTable();
            else
                PlaceOnRightHanger();
            return true;
        }

        /// <summary>直接将砝码放到左秤盘指定世界位置（或默认盘心）并通知天平实时重算重量。</summary>
        public void PlaceOnLeftPan(Vector3? dropWorldPos = null)
        {
            if (!scale || !scale.leftPan) return;
            Vector3 seatWorld = scale.GetLeftPanTargetWorldPosition();
            Vector3 worldOffset;
            if (dropWorldPos.HasValue)
            {
                worldOffset = Vector3.ProjectOnPlane(dropWorldPos.Value - seatWorld, Vector3.up);
                if (worldOffset.magnitude > panSurfaceSpreadRadius)
                    worldOffset = worldOffset.normalized * panSurfaceSpreadRadius;
            }
            else
            {
                int idx = scale.CountWeightsOnCarrier(scale.leftPan, this);
                worldOffset = new Vector3((idx % 2) * 0.024f - 0.012f, (idx / 2) * 0.03f, 0f);
            }

            PlaceOnCarrier(scale.leftPan, seatWorld + worldOffset, scale.UprightLeftPanWorldRotation);
        }

        /// <summary>直接将砝码挂到右秤钩并通知天平实时重算重量（多枚砝码平铺于秤篮底部，避免空中竖向叠罗汉）。</summary>
        public void PlaceOnRightHanger()
        {
            if (!scale || !scale.rightHanger) return;
            Vector3 seatWorld = scale.GetRightHangerTargetWorldPosition();
            int idx = scale.CountWeightsOnCarrier(scale.rightHanger, this);
            Vector3 worldOffset = idx switch
            {
                0 => Vector3.zero,
                1 => new Vector3(0.022f, 0f, 0.010f),
                2 => new Vector3(-0.022f, 0f, 0.010f),
                _ => new Vector3(0f, 0f, -0.020f)
            };
            PlaceOnCarrier(scale.rightHanger, seatWorld + worldOffset, scale.UprightRightHangerWorldRotation);
        }

        void PlaceOnCarrier(Transform carrier, Vector3 targetWorldPos, Quaternion uprightWorldRotation)
        {
            EnsureTablePoseCaptured();
            isOnTable = false;
            attachedCarrier = carrier;
            carrierLocalOffset = carrier.InverseTransformPoint(targetWorldPos);
            SyncToCarrier(uprightWorldRotation);
            scale.RecalculateSideMasses();
        }

        /// <summary>将砝码自由放置在桌面指定位置（缺省为初始桌面位置），立即从天平卸除质量。</summary>
        public void PlaceOnTable(Vector3? dropWorldPos = null)
        {
            EnsureTablePoseCaptured();
            isOnTable = true;
            attachedCarrier = null;
            if (transform.parent != initialParent)
                transform.SetParent(initialParent, true);

            if (dropWorldPos.HasValue)
            {
                Vector3 p = dropWorldPos.Value;
                Vector2 offsetXZ = new Vector2(p.x - initialWorldPosition.x, p.z - initialWorldPosition.z);
                if (offsetXZ.magnitude > tableFreeRestRadius)
                    offsetXZ = offsetXZ.normalized * tableFreeRestRadius;
                Vector3 resting = new Vector3(
                    initialWorldPosition.x + offsetXZ.x,
                    initialWorldPosition.y,
                    initialWorldPosition.z + offsetXZ.y);
                transform.SetPositionAndRotation(resting, initialWorldRotation);
            }
            else
            {
                transform.SetPositionAndRotation(initialWorldPosition, initialWorldRotation);
            }

            if (scale) scale.RecalculateSideMasses();
        }

        internal void SyncToCarrier(Quaternion uprightWorldRotation)
        {
            if (!attachedCarrier) return;
            transform.SetPositionAndRotation(attachedCarrier.TransformPoint(carrierLocalOffset), uprightWorldRotation);
        }

        public override bool TryPickup(Transform target, bool left, PlayerHandObservation hand)
        {
            if (!enableHandDrag)
                return base.TryPickup(target, left, hand);

            if (!registerWithHandPickup || !target || !scale || isGrabbed)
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

            Vector3 handPoint = ResolveGrabPoint(hand, transform.position);
            Quaternion handRot = ResolveGrabRotation(hand, transform.rotation);
            return TryBeginGrab(handPoint, handRot, left, player, grabbedWithFist: false, Time.realtimeSinceStartupAsDouble);
        }

        /// <summary>开始由指定世界位姿抓取砝码；立即解除对秤杆的重量贡献。</summary>
        public bool TryBeginGrab(Vector3 handWorldPos, Quaternion handRotation, bool left = false, LinearRpgController player = null) =>
            TryBeginGrab(handWorldPos, handRotation, left, player, grabbedWithFist: false, Time.realtimeSinceStartupAsDouble);

        bool TryBeginGrab(Vector3 handWorldPos, Quaternion handRotation, bool left, LinearRpgController player, bool grabbedWithFist, double now)
        {
            if (isGrabbed || !scale) return false;
            EnsureTablePoseCaptured();

            var ownerPlayer = player ? player : ResolvePlayer(defaultPlayer);
            long newClaim = 0;
            if (ownerPlayer && !ownerPlayer.Input.TryAcquireInteraction(this, out newClaim))
                return false;

            attachedCarrier = null;
            isOnTable = false;
            isGrabbed = true;
            heldInLeft = left;
            this.grabbedWithFist = grabbedWithFist;
            grabClaim = newClaim;
            grabPlayer = ownerPlayer;
            grabLostAt = double.NaN;
            hoveredCarrier = null;
            lastHoveredCarrier = null;
            lastHoveredCarrierAt = double.NegativeInfinity;

            scale.RecalculateSideMasses();
            UpdateGrabPose(handWorldPos, handRotation, 0f);
            return true;
        }

        /// <summary>更新持握中的砝码世界位姿并实时预览松手后是否落入左盘或右钩。</summary>
        public void UpdateGrabPose(Vector3 handWorldPos, Quaternion handRotation, float deltaTime)
        {
            if (!isGrabbed) return;
            Quaternion targetRot = handRotation;
            if (deltaTime > 1e-4f)
            {
                float rotBlend = 1f - Mathf.Exp(-18f * Mathf.Min(deltaTime, 0.1f));
                targetRot = Quaternion.Slerp(transform.rotation, handRotation, rotBlend);
            }
            transform.SetPositionAndRotation(handWorldPos, targetRot);
            hoveredCarrier = scale ? scale.ResolveCarrierAtPosition(handWorldPos, panSnapRadius, hangerSnapRadius, generousVerticalDrop: true) : null;
            if (hoveredCarrier)
            {
                lastHoveredCarrier = hoveredCarrier;
                lastHoveredCarrierAt = Time.realtimeSinceStartupAsDouble;
            }
            UpdateDropIndicatorVisual(hoveredCarrier);
        }

        /// <summary>松手释放砝码：在左盘/右钩范围内即承重放置，否则自由停在松手对应的桌面位置，不做离散循环切槽。</summary>
        public Transform ReleaseGrab(bool playEffects = true)
        {
            if (!isGrabbed) return attachedCarrier;

            var ownerPlayer = grabPlayer;
            if (grabClaim != 0 && ownerPlayer)
                ownerPlayer.Input.ReleaseInteraction(this, grabClaim);

            isGrabbed = false;
            grabClaim = 0;
            grabPlayer = null;
            grabLostAt = double.NaN;
            HideDropIndicator();

            Transform targetCarrier = scale
                ? scale.ResolveCarrierAtPosition(transform.position, panSnapRadius, hangerSnapRadius, generousVerticalDrop: true)
                : null;
            // 松手瞬间张指易产生 3~5cm 抖动：若 0.24s 内刚锁中秤盘/秤钩且仍在 1.45x 吸附圈内，则稳态落盘防误飞回桌面
            if (!targetCarrier && scale && lastHoveredCarrier &&
                Time.realtimeSinceStartupAsDouble - lastHoveredCarrierAt <= 0.24)
            {
                Vector3 seat = scale.GetCarrierTargetWorldPosition(lastHoveredCarrier);
                float maxR = (lastHoveredCarrier == scale.leftPan ? panSnapRadius : hangerSnapRadius) * 1.45f;
                float horiz = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(seat.x, seat.z));
                float dy = transform.position.y - seat.y;
                if (horiz <= maxR && dy >= -0.10f && dy <= 0.26f)
                    targetCarrier = lastHoveredCarrier;
            }
            lastHoveredCarrier = null;
            lastHoveredCarrierAt = double.NegativeInfinity;

            if (scale && targetCarrier == scale.leftPan)
                PlaceOnLeftPan(transform.position);
            else if (scale && targetCarrier == scale.rightHanger)
                PlaceOnRightHanger();
            else
                PlaceOnTable(transform.position);

            hoveredCarrier = attachedCarrier;

            if (playEffects)
            {
                if (audioProfile) PlayClipFromProfile(audioProfile, true);
                if (completionFlowNode && ownerPlayer)
                    ownerPlayer.MarkFlowCompleted(completionFlowNode);
                WorldTriggerEvents.Publish(this, InteractionVerb, completionFlowNode ? completionFlowNode.EffectiveId : null);
            }

            return attachedCarrier;
        }

        internal void StepHand(bool left, in PlayerHandObservation hand, float deltaTime, double now)
        {
            if (!isGrabbed)
            {
                if (IsHandGrasping(hand))
                {
                    Vector3 point = ResolveGrabPoint(hand, transform.position);
                    Quaternion rot = ResolveGrabRotation(hand, transform.rotation);
                    TryBeginGrab(point, rot, left, ResolvePlayer(defaultPlayer), grabbedWithFist: !hand.PinchDown(.042f), now);
                }
                return;
            }

            UpdateGrabFromObservation(hand, deltaTime, now);
        }

        void TickActiveGrab(LinearRpgController player, float deltaTime, double now)
        {
            if (!player || !player.CanAct || player.UiInputOwned ||
                (grabClaim != 0 && !player.Input.OwnsInteraction(this, grabClaim)))
            {
                ReleaseGrab(playEffects: true);
                return;
            }

            PlayerHandObservation hand = heldInLeft ? player.Input.LeftPickupHand : player.Input.LatestHand;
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
            bool shouldRelease = grabbedWithFist
                ? (!hand.rightClosed && (!hand.pinchValid || hand.PinchUp(.054f)))
                : (hand.pinchValid ? hand.PinchUp(.054f) : (!hand.rightClosed || hand.rightOpen));

            if (shouldRelease)
            {
                ReleaseGrab(playEffects: true);
                return;
            }

            UpdateGrabPose(ResolveGrabPoint(hand, transform.position), ResolveGrabRotation(hand, transform.rotation), deltaTime);
        }

        void TryCheckDirectHandGrab(LinearRpgController player, double now)
        {
            if (!player || !player.CanAct || player.UiInputOwned || !player.Input.CanInteract(out _))
            {
                prevRightGraspActive = false;
                prevLeftGraspActive = false;
                return;
            }

            Vector3 anchorPos = InteractionAnchor.position;
            float maxAge = player.handSampleMaxAge;

            PlayerHandObservation right = player.Input.LatestHand;
            bool rightFresh = PlayerHandObservation.Fresh(right.rightValid, right.rightObserved, now, maxAge);
            bool rightGrasp = rightFresh && IsHandGrasping(right);
            if (rightGrasp && !prevRightGraspActive)
            {
                Transform highlighted = player.Input.Pickups?.Highlighted(false);
                if (!highlighted || highlighted == InteractionAnchor || highlighted == transform)
                {
                    Vector3 pt = ResolveGrabPoint(right, anchorPos);
                    float dist = Mathf.Min(Vector3.Distance(pt, anchorPos), Vector3.Distance(pt, transform.position));
                    if (PlayerHandObservation.Finite(pt) && dist <= directGrabRadius &&
                        scale.IsClosestWeightToPoint(this, pt) &&
                        TryBeginGrab(pt, ResolveGrabRotation(right, transform.rotation), left: false, player, grabbedWithFist: !right.PinchDown(.042f), now))
                    {
                        prevRightGraspActive = true;
                        return;
                    }
                }
            }
            prevRightGraspActive = rightGrasp;

            PlayerHandObservation left = player.Input.LeftPickupHand;
            bool leftFresh = PlayerHandObservation.Fresh(left.rightValid, left.rightObserved, now, maxAge);
            bool leftGrasp = leftFresh && IsHandGrasping(left);
            if (leftGrasp && !prevLeftGraspActive)
            {
                Transform highlighted = player.Input.Pickups?.Highlighted(true);
                if (!highlighted || highlighted == InteractionAnchor || highlighted == transform)
                {
                    Vector3 pt = ResolveGrabPoint(left, anchorPos);
                    float dist = Mathf.Min(Vector3.Distance(pt, anchorPos), Vector3.Distance(pt, transform.position));
                    if (PlayerHandObservation.Finite(pt) && dist <= directGrabRadius &&
                        scale.IsClosestWeightToPoint(this, pt) &&
                        TryBeginGrab(pt, ResolveGrabRotation(left, transform.rotation), left: true, player, grabbedWithFist: !left.PinchDown(.042f), now))
                    {
                        prevLeftGraspActive = true;
                        return;
                    }
                }
            }
            prevLeftGraspActive = leftGrasp;
        }

        void UpdateDropIndicatorVisual(Transform carrier)
        {
            if (!scale || (!carrier || (carrier != scale.leftPan && carrier != scale.rightHanger)))
            {
                HideDropIndicator();
                return;
            }

            if (!dropIndicatorLine)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (!shader) return;
                dropIndicatorMat = new Material(shader) { color = new Color(1f, 0.80f, 0.30f, 0.92f) };
                var go = new GameObject($"{name}_DropTargetRing");
                go.transform.SetParent(scale.transform, false);
                dropIndicatorLine = go.AddComponent<LineRenderer>();
                dropIndicatorLine.sharedMaterial = dropIndicatorMat;
                dropIndicatorLine.useWorldSpace = true;
                dropIndicatorLine.loop = true;
                dropIndicatorLine.positionCount = 24;
                dropIndicatorLine.widthMultiplier = 0.004f;
                dropIndicatorLine.shadowCastingMode = ShadowCastingMode.Off;
                dropIndicatorLine.receiveShadows = false;
            }

            Vector3 center = scale.GetCarrierTargetWorldPosition(carrier);
            float radius = carrier == scale.leftPan ? 0.055f : 0.042f;
            dropIndicatorLine.enabled = true;
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                dropIndicatorLine.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 0.005f, Mathf.Sin(a) * radius));
            }
        }

        void HideDropIndicator()
        {
            if (dropIndicatorLine)
                dropIndicatorLine.enabled = false;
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

        static Quaternion ResolveGrabRotation(in PlayerHandObservation hand, Quaternion fallback) =>
            hand.gripPoseValid ? hand.gripRotation : fallback;

        void EnsureTablePoseCaptured()
        {
            if (tablePoseCaptured) return;
            initialParent = transform.parent;
            initialWorldPosition = transform.position;
            initialWorldRotation = transform.rotation;
            tablePoseCaptured = true;
        }
    }
}
