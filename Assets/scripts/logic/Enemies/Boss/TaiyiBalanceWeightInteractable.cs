using System;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.TimeScale;
using UnityEngine;

namespace NarutoVR.SealCombat.Enemies
{
    public enum TaiyiWeightState
    {
        [InspectorName("高悬横梁")] Suspended = 0,
        [InspectorName("断链坠落")] Falling = 1,
        [InspectorName("落地待拾")] Dropped = 2,
        [InspectorName("掌中微缩")] HeldMiniature = 3,
        [InspectorName("配重台落座")] Seated = 4
    }

    /// <summary>
    /// 【太仪·负衡偶】考场 3 枚巨型阶梯青铜砝码：
    /// 继承 InteractableBase（自动接入 ChapterFlowObject 与 HandPickupQuery），
    /// 支持破衡断链坠落、3m 隔空吸取/近距抓起、掌中瞬间微缩不遮视野、靠近空置配重台自动吸附归位与恢复实体尺寸。
    /// </summary>
    public sealed class TaiyiBalanceWeightInteractable : InteractableBase, ITimeScalable
    {
        [Header("四、砝码状态与微缩参数")]
        [InspectorName("砝码序号（0~2）"), Min(0)] public int weightIndex;
        [InspectorName("所属考场总控")] public TaiyiBossArenaController arenaController;
        [InspectorName("坠落目标安全点（可选）")] public Transform dropLandingAnchor;
        [InspectorName("悬吊铁链视觉根（坠落时隐藏）")] public GameObject chainVisualRoot;
        [InspectorName("落地拾取光柱标识（落地待拾时显示）")] public GameObject droppedBeaconVisual;
        [InspectorName("落地尘埃爆发粒子（可选）")] public ParticleSystem landImpactParticles;
        [InspectorName("掌中微缩比例"), Range(0.05f, 0.5f)] public float miniatureScaleRatio = 0.14f;
        [InspectorName("远距隔空吸取半径（米）"), Min(0.5f)] public float remotePullRadius = 3.2f;
        [InspectorName("坠落加速度（米/秒²）"), Min(1f)] public float fallGravity = 18f;
        [InspectorName("落地碰撞高度偏移（米）")] public float landingYOffset = 0.0f;

        Vector3 suspendedPosition;
        Quaternion suspendedRotation = Quaternion.identity;
        Vector3 fullWorldScale = Vector3.one;
        bool initialPoseCaptured;

        Vector3 landingPosition;
        float fallSpeed;
        AudioSource chainSource;
        AudioSource landingSource;
        Transform heldHandTransform;
        LinearRpgController holdingPlayer;

        public TaiyiWeightState State { get; private set; } = TaiyiWeightState.Suspended;
        public TaiyiCounterweightPedestal SeatedPedestal { get; private set; }

        public TimeScaleTargetMask TimeTargetCategory => TimeScaleTargetMask.SceneObject;
        public float TimeFix { get; private set; } = 1f;
        public TimeScaleCategory ActiveTimeCategory { get; private set; } = TimeScaleCategory.None;
        public object ActiveTimeSource { get; private set; }

        protected override bool IsBusy => State == TaiyiWeightState.Falling;
        protected override string InteractionVerb => "BossWeightGrabbed";

        void Awake()
        {
            CaptureInitialPose();
            nearReach = Mathf.Max(nearReach, remotePullRadius);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            CaptureInitialPose();
            RegisterToTimeManager();
        }

        protected override void OnDisable()
        {
            ReleaseDropSource(ref chainSource);
            ReleaseDropSource(ref landingSource);
            UnregisterFromTimeManager();
            base.OnDisable();
        }

        public void RegisterToTimeManager()
        {
            if (TimeManager.Instance is { } tm)
                tm.Register(this);
        }

        public void UnregisterFromTimeManager()
        {
            if (TimeManager.HasInstance && TimeManager.Instance is { } tm && tm)
                tm.Unregister(this);
            else
                ApplyTimeScale(TimeScaleSnapshot.Normal);
        }

        public void ApplyTimeScale(in TimeScaleSnapshot snapshot)
        {
            TimeFix = Mathf.Max(0f, snapshot.Scale);
            ActiveTimeCategory = snapshot.Category;
            ActiveTimeSource = snapshot.Source;
        }

        void CaptureInitialPose()
        {
            if (initialPoseCaptured) return;
            suspendedPosition = transform.position;
            suspendedRotation = transform.rotation;
            fullWorldScale = transform.localScale;
            initialPoseCaptured = true;
        }

        /// <summary>由考场总控在破衡时调用：震断铁链并坠落至安全区。</summary>
        public bool TriggerDropFromCeiling(Vector3 targetFloorPosition)
        {
            if (!BeginDrop(targetFloorPosition)) return false;
            // The chain visual is hidden on release. Leave the sound at the suspension point.
            var origin = chainVisualRoot ? chainVisualRoot.transform.position : suspendedPosition;
            PlayDropCue(ref chainSource, true, origin);
            return true;
        }

        bool BeginDrop(Vector3 targetFloorPosition)
        {
            CaptureInitialPose();
            if (State != TaiyiWeightState.Suspended) return false;
            landingPosition = targetFloorPosition + Vector3.up * landingYOffset;
            fallSpeed = 0f;
            State = TaiyiWeightState.Falling;
            if (chainVisualRoot) chainVisualRoot.SetActive(false);
            if (droppedBeaconVisual) droppedBeaconVisual.SetActive(false);
            return true;
        }

        /// <summary>瞬间落地（便于确定性测试或快速跳过坠落过程）。</summary>
        public bool DropImmediatelyToFloor(Vector3 targetFloorPosition)
        {
            // Instant placement reconstructs state without a real fall.
            if (!BeginDrop(targetFloorPosition)) return false;
            transform.position = landingPosition;
            State = TaiyiWeightState.Dropped;
            if (droppedBeaconVisual) droppedBeaconVisual.SetActive(true);
            return true;
        }

        protected override bool CanInteractCore(in InteractionContext context, out string reason)
        {
            if (State != TaiyiWeightState.Dropped)
            {
                reason = State == TaiyiWeightState.Suspended ? "砝码仍高悬于横梁，需先破衡震落" : "砝码当前不可拾取";
                return false;
            }
            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            return TryGrabToHand(context.Player, null);
        }

        public bool TryGrabToHand(LinearRpgController player, Transform handAnchor = null)
        {
            CaptureInitialPose();
            if (State != TaiyiWeightState.Dropped) return false;
            holdingPlayer = player ? player : ResolveFlowPlayer();
            heldHandTransform = handAnchor ? handAnchor : (holdingPlayer ? holdingPlayer.transform : null);
            State = TaiyiWeightState.HeldMiniature;
            if (droppedBeaconVisual) droppedBeaconVisual.SetActive(false);
            transform.localScale = fullWorldScale * miniatureScaleRatio;
            if (heldHandTransform)
                transform.position = heldHandTransform.position + heldHandTransform.forward * 0.14f;
            return true;
        }

        public bool TrySeatOnPedestal(TaiyiCounterweightPedestal pedestal)
        {
            if (!pedestal || pedestal.IsOccupied) return false;
            if (State != TaiyiWeightState.HeldMiniature && State != TaiyiWeightState.Dropped) return false;
            if (!pedestal.TrySeatWeight(this)) return false;

            State = TaiyiWeightState.Seated;
            SeatedPedestal = pedestal;
            heldHandTransform = null;
            transform.localScale = fullWorldScale;
            transform.SetPositionAndRotation(pedestal.SeatWorldPosition, pedestal.SeatWorldRotation);
            arenaController?.NotifyWeightSeated(this, pedestal, holdingPlayer);
            return true;
        }

        public void ResetToSuspended()
        {
            CaptureInitialPose();
            if (chainSource) chainSource.Stop();
            if (landingSource) landingSource.Stop();
            State = TaiyiWeightState.Suspended;
            SeatedPedestal = null;
            heldHandTransform = null;
            holdingPlayer = null;
            fallSpeed = 0f;
            transform.SetPositionAndRotation(suspendedPosition, suspendedRotation);
            transform.localScale = fullWorldScale;
            if (chainVisualRoot) chainVisualRoot.SetActive(true);
            if (droppedBeaconVisual) droppedBeaconVisual.SetActive(false);
        }

        void PlayDropCue(ref AudioSource source, bool chain, Vector3 point)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || !arenaController || !arenaController.boss) return;
            var profile = arenaController.boss.profile;
            if (!profile) return;
            var clip = chain ? profile.chainBreakClip : profile.weightLandingClip;
            float gain = Mathf.Clamp01(profile.weightDropVolume) * UI.GameSettingsService.SfxGain;
            if (!clip || gain <= 0f) return;

            // Neither hiding the links nor taking the weight into a hand should move the sound.
            if (!source)
            {
                var anchor = new GameObject(chain ? "太仪_单环断链" : "太仪_砝码触地");
                anchor.transform.SetParent(arenaController.transform, false);
                source = anchor.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 12f;
                source.maxDistance = 40f;
            }
            source.transform.position = point;
            source.clip = clip;
            source.volume = gain;
            source.Play();
        }

        static void ReleaseDropSource(ref AudioSource source)
        {
            if (!source) return;
            source.Stop();
            Destroy(source.gameObject);
            source = null;
        }

        void Update() => TickWeight(Time.deltaTime * TimeFix);

        public void TickWeight(float scaledDeltaTime)
        {
            if (scaledDeltaTime <= 0f) return;

            if (State == TaiyiWeightState.Falling)
            {
                fallSpeed += fallGravity * scaledDeltaTime;
                Vector3 pos = transform.position;
                pos.x = Mathf.MoveTowards(pos.x, landingPosition.x, 4f * scaledDeltaTime);
                pos.z = Mathf.MoveTowards(pos.z, landingPosition.z, 4f * scaledDeltaTime);
                pos.y -= fallSpeed * scaledDeltaTime;
                if (pos.y <= landingPosition.y)
                {
                    pos = landingPosition;
                    State = TaiyiWeightState.Dropped;
                    if (droppedBeaconVisual) droppedBeaconVisual.SetActive(true);
                    PlayDropCue(ref landingSource, false, pos);
                    if (landImpactParticles) landImpactParticles.Play(true);
                }
                transform.position = pos;
                return;
            }

            if (State == TaiyiWeightState.HeldMiniature)
            {
                if (heldHandTransform)
                {
                    Vector3 targetPos = heldHandTransform.position + heldHandTransform.forward * 0.14f;
                    transform.position = Vector3.Lerp(transform.position, targetPos, Mathf.Clamp01(scaledDeltaTime * 18f));
                    transform.rotation = heldHandTransform.rotation;
                }

                if (arenaController)
                {
                    var pedestal = arenaController.FindNearestAvailablePedestal(transform.position);
                    if (pedestal && pedestal.IsWithinSnapRange(transform.position))
                        TrySeatOnPedestal(pedestal);
                }
            }
        }
    }
}
