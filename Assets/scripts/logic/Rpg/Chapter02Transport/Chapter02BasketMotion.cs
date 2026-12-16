using System;
using NarutoVR.SealCombat.Enemies;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>同一根衡梁驱动两个吊点，乘员只随篮平移，头部方向由追踪系统提供。</summary>
    [DisallowMultipleComponent]
    public sealed class Chapter02BasketMotion : MonoBehaviour
    {
        const string ReachHub = "CH02_REACH_HUB";
        const string DescendB = "CH02_B_DESCENT";
        const float SecondsA = 8f, SecondsB = 6f;
        public const float DepartureDelaySeconds = 2f;
        const float MaxVignetteAlpha = 0.90f;

        public LinearRpgController player;
        public BallastBasket ballast;
        public Transform beam, tipA, tipB, basketB;
        public BoxCollider passengerB;
        public GameObject comfortCurtain;
        public NavigationNode middleCheckpoint;
        public StoneCarrierProfile carrierProfile;
        public CombatRoomEncounter altarEncounter;
        public Transform upperStoneRecovery;
        [InspectorName("上层祭坛主线摹本（可选，未取前不启动 A 篮）")] public GlyphRubbingInteractable requiredUpperRubbing;
        [InspectorName("吊篮启动声")] public AudioClip departureClip;
        [InspectorName("启动音量"), Range(0f, 1f)] public float departureVolume = 1f;

        [InspectorName("吊篮停靠声")] public AudioClip dockingClip;
        [InspectorName("停靠音量"), Range(0f, 1f)] public float dockingVolume = 1f;

        // The load settles 0.68 s into the docking clip.
        const float DockingLeadSeconds = .68f;
        bool dockingCueReached;
        readonly InteractionAudioCuePlayer travelAudio = new();
        AudioSource travelSource;

        enum State { Upper, MovingA, Middle, MovingB, Bottom }
        State state;
        Quaternion initialBeam, uprightA, uprightB;
        Vector3 axis, passengerRootOffset;
        float swing, elapsed;
        CanvasGroup curtain;
        Image curtainBackdrop;
        Texture2D vignetteTex;
        Sprite vignetteSprite;
        bool initialized, restoreStone, rubbingBlockedNotified;
        bool departureCountdownActive;
        State pendingDeparture;
        float departureCountdownElapsed;
        readonly RaycastHit[] coincidentFloors = new RaycastHit[16];

        public bool IsMoving => state == State.MovingA || state == State.MovingB;
        public bool IsDepartureCountdownActive => departureCountdownActive;
        public float DepartureCountdownRemaining => departureCountdownActive
            ? Mathf.Max(0f, DepartureDelaySeconds - departureCountdownElapsed)
            : 0f;
        public bool AtMiddle => state == State.Middle;
        public bool AtBottom => state == State.Bottom;
        public bool PlayerInA => ballast && ContainsPlayer(ballast.passengerVolume, ballast.transform);
        public bool PlayerInB => ContainsPlayer(passengerB, basketB);
        public event Action BArrived;

        void Awake()
        {
            if (!player || !ballast || !ballast.slot || !ballast.passengerVolume || !beam || !tipA || !tipB ||
                !basketB || !passengerB || !middleCheckpoint || !carrierProfile || !carrierProfile.stone ||
                !comfortCurtain || !comfortCurtain.TryGetComponent(out curtain))
            {
                Debug.LogError("二章升降缺少玩家、衡梁吊点、乘员区、静态中层检查点、镇石或定目帘。", this);
                enabled = false;
                return;
            }
            var arm = tipA.position - beam.position;
            axis = Vector3.Cross(arm, Vector3.down).normalized;
            if (axis.sqrMagnitude < .9f || arm.y <= 0 || !tipA.IsChildOf(beam) || !tipB.IsChildOf(beam) ||
                !ballast.transform.IsChildOf(tipA) || !basketB.IsChildOf(tipB))
            {
                Debug.LogError("二章衡梁初始姿态或吊点父级无效。", this);
                enabled = false;
                return;
            }
            initialBeam = beam.rotation;
            uprightA = tipA.rotation;
            uprightB = tipB.rotation;
            swing = 2f * Mathf.Asin(Mathf.Clamp(arm.y / arm.magnitude, -1f, 1f)) * Mathf.Rad2Deg;
            curtain.interactable = curtain.blocksRaycasts = false;
            EnsurePeripheralVignette();
            ballast.PassengerTransport = this;
            SetCurtain(0f);
            initialized = true;
        }

        void OnDestroy()
        {
            if (vignetteSprite)
            {
                if (Application.isPlaying) Destroy(vignetteSprite);
                else DestroyImmediate(vignetteSprite);
                vignetteSprite = null;
            }
            if (vignetteTex)
            {
                if (Application.isPlaying) Destroy(vignetteTex);
                else DestroyImmediate(vignetteTex);
                vignetteTex = null;
            }
        }

        void EnsurePeripheralVignette()
        {
            if (!comfortCurtain) return;
            var images = comfortCurtain.GetComponentsInChildren<Image>(true);
            float bestArea = -1f;
            Image centerAccent = null;
            for (int i = 0; i < images.Length; i++)
            {
                var img = images[i];
                if (!img) continue;
                var rt = img.rectTransform;
                float area = Mathf.Abs(rt.rect.width * rt.rect.height);
                if (img.gameObject.name.Contains("遮景") || (curtainBackdrop == null && area > bestArea))
                {
                    if (curtainBackdrop != null && centerAccent == null) centerAccent = curtainBackdrop;
                    curtainBackdrop = img;
                    bestArea = area;
                }
                else
                {
                    centerAccent = img;
                }
            }

            if (centerAccent)
            {
                // Keep the center copper fixation dot crisp while leaving the central field clear
                var c = centerAccent.color;
                centerAccent.color = new Color(c.r, c.g, c.b, Mathf.Clamp(c.a, 0.50f, 0.62f));
                centerAccent.raycastTarget = false;
            }

            if (!curtainBackdrop) return;
            var backdropRt = curtainBackdrop.rectTransform;
            var rootScale = comfortCurtain.transform.localScale;
            float zDist = Mathf.Max(0.15f, Mathf.Abs(comfortCurtain.transform.localPosition.z));
            float rawW = Mathf.Abs(backdropRt.rect.width) > 1f ? Mathf.Abs(backdropRt.rect.width) : Mathf.Max(1f, Mathf.Abs(backdropRt.sizeDelta.x));
            float rawH = Mathf.Abs(backdropRt.rect.height) > 1f ? Mathf.Abs(backdropRt.rect.height) : Mathf.Max(1f, Mathf.Abs(backdropRt.sizeDelta.y));
            float halfW = Mathf.Max(0.25f, rawW * Mathf.Abs(rootScale.x) * 0.5f);
            float halfH = Mathf.Max(0.25f, rawH * Mathf.Abs(rootScale.y) * 0.5f);

            const int size = 128;
            if (!vignetteTex)
            {
                vignetteTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "BasketPeripheralVignetteTex",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    float wy = ((y + 0.5f) / size - 0.5f) * 2f * halfH;
                    for (int x = 0; x < size; x++)
                    {
                        float wx = ((x + 0.5f) / size - 0.5f) * 2f * halfW * 0.88f;
                        float angleDeg = Mathf.Atan2(Mathf.Sqrt(wx * wx + wy * wy), zDist) * Mathf.Rad2Deg;
                        float a = angleDeg <= 24f
                            ? 0f
                            : (angleDeg >= 43f
                                ? Mathf.Lerp(0.94f, 0.96f, Mathf.Clamp01((angleDeg - 43f) / 10f))
                                : Mathf.SmoothStep(0f, 0.94f, (angleDeg - 24f) / 19f));
                        pixels[y * size + x] = new Color32(8, 11, 14, (byte)Mathf.RoundToInt(a * 255f));
                    }
                }
                vignetteTex.SetPixels32(pixels);
                vignetteTex.Apply(false, true);
            }
            if (!vignetteSprite)
            {
                vignetteSprite = Sprite.Create(vignetteTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
                vignetteSprite.name = "BasketPeripheralVignette";
            }

            curtainBackdrop.sprite = vignetteSprite;
            curtainBackdrop.type = Image.Type.Simple;
            curtainBackdrop.color = Color.white;
            curtainBackdrop.raycastTarget = false;
        }

        void OnEnable()
        {
            if (!initialized) return;
            ballast.onDocked.AddListener(TryStartA);
            player.CheckpointRestored += RestoreStation;
            if (player.IsReady) RestoreStation();
        }

        void OnDisable()
        {
            travelAudio.Dispose();
            travelSource = null;
            if (!initialized) return;
            ClearDepartureCountdown();
            rubbingBlockedNotified = false;
            if (ballast) ballast.onDocked.RemoveListener(TryStartA);
            if (player)
            {
                player.CheckpointRestored -= RestoreStation;
                if (IsMoving && player.locomotion && player.locomotion.rigRoot && beam && tipA && tipB && ballast && basketB)
                {
                    bool a = state == State.MovingA;
                    MoveWithRider(a ? 0f : 1f, a);
                    state = a ? State.Upper : State.Middle;
                }
                player.Input.EndPassengerTransit(this);
            }
            if (curtain) SetCurtain(0f);
        }

        bool ContainsPlayer(BoxCollider volume, Transform basket)
        {
            if (!basket || !volume || !volume.enabled || !volume.gameObject.activeInHierarchy || !player) return false;
            var loc = player.locomotion;
            if (!loc || !loc.head || !loc.head.gameObject.activeInHierarchy || !loc.rigRoot) return false;
            var feet = loc.PlayerFloorPosition;
            var local = volume.transform.InverseTransformPoint(feet) - volume.center;
            var half = volume.size * .5f;
            var scale = volume.transform.lossyScale;
            float inset = Mathf.Max(.26f, loc.bodyRadius + loc.skin);
            float deckTolerance = Mathf.Max(.06f, 2f * loc.skin);
            if ((half.x - Mathf.Abs(local.x)) * Mathf.Abs(scale.x) < inset ||
                (half.z - Mathf.Abs(local.z)) * Mathf.Abs(scale.z) < inset ||
                Mathf.Abs(local.y + half.y) * Mathf.Abs(scale.y) > deckTolerance) return false;

            // A head or hand reaching across the rail does not establish a rider. The locomotion
            // floor probe follows room-scale and seated tracking, and ignores the player's own body.
            if (!loc.PreviewNavigationOrigin(out var floor) || Mathf.Abs(floor.point.y - feet.y) > deckTolerance)
                return false;
            if (floor.collider.transform.IsChildOf(basket)) return true;

            // At B's valley stop, the valley floor and the deck share the same plane. Raycast order
            // is undefined there. Accept the other support only when it is physically this basket
            // and its surface height matches the chosen floor to within 2 mm.
            const float sameHeight = .002f;
            int count = Physics.RaycastNonAlloc(floor.point + Vector3.up * .02f, Vector3.down,
                coincidentFloors, .02f + sameHeight, loc.floorLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var contact = coincidentFloors[i];
                if (contact.collider.transform.IsChildOf(basket) &&
                    Mathf.Abs(contact.point.y - floor.point.y) <= sameHeight &&
                    Vector3.Angle(contact.normal, Vector3.up) <= loc.maximumSlope) return true;
            }
            return false;
        }

        bool StageActive(string id) => player.CanAct && player.chapter && player.chapter.isActiveAndEnabled &&
            !player.StateCommitInProgress && !player.CampaignComplete &&
            player.StageAt(player.StageIndex).stageId == id;

        bool CanStartA() =>
            isActiveAndEnabled && initialized && state == State.Upper && StageActive(ReachHub) &&
            PlayerInA && (!requiredUpperRubbing || requiredUpperRubbing.IsTaken) &&
            ballast && ballast.Stone && ballast.Stone.State == BallastStone.Phase.Docked &&
            ballast.Stone.transform.parent == ballast.slot && player && !player.UiInputOwned &&
            player.locomotion && player.locomotion.rigRoot;

        bool CanStartB() =>
            isActiveAndEnabled && initialized && AtMiddle && StageActive(DescendB) &&
            PlayerInB && player && !player.UiInputOwned &&
            player.locomotion && player.locomotion.rigRoot;

        void TryStartA()
        {
            if (!CanStartA()) return;
            if (departureCountdownActive && pendingDeparture == State.MovingA) return;
            StartDepartureCountdown(State.MovingA, "压舱石已落槽，站稳 2 秒后启动垂降（离篮取消）");
        }

        public bool TryBeginB()
        {
            if (!CanStartB()) return false;
            if (departureCountdownActive && pendingDeparture == State.MovingB) return true;
            StartDepartureCountdown(State.MovingB, "B 篮即将垂降，站稳 2 秒后出发（离篮取消）");
            return true;
        }

        void StartDepartureCountdown(State travel, string message)
        {
            departureCountdownActive = true;
            pendingDeparture = travel;
            departureCountdownElapsed = 0f;
            if (player && !string.IsNullOrWhiteSpace(message))
                player.PublishInteractionFeedback(true, message);
        }

        void ClearDepartureCountdown()
        {
            departureCountdownActive = false;
            departureCountdownElapsed = 0f;
        }

        void CancelDepartureCountdown(string reason)
        {
            ClearDepartureCountdown();
            rubbingBlockedNotified = false;
            if (player && !string.IsNullOrWhiteSpace(reason))
                player.PublishInteractionFeedback(false, reason);
        }

        bool Begin(State travel)
        {
            ClearDepartureCountdown();
            rubbingBlockedNotified = false;
            if (!player.locomotion.rigRoot || player.UiInputOwned || !player.Input.TryBeginPassengerTransit(this)) return false;
            player.locomotion.ResetInput();
            if (player.skills) player.skills.CancelInputOnly();
            var basket = travel == State.MovingA ? ballast.transform : basketB;
            passengerRootOffset = player.locomotion.rigRoot.position - basket.position;
            state = travel;
            elapsed = 0f;
            dockingCueReached = false;
            PlayTravelCue(departureClip, departureVolume);
            return true;
        }

        void PlayTravelCue(AudioClip clip, float volume)
        {
            var cabin = state == State.MovingA ? ballast.passengerVolume : passengerB;
            if (!Application.isPlaying || !clip || volume <= 0f || !cabin) return;
            // Both baskets move with the beam. Emit only from the one carrying the player.
            travelSource = travelAudio.EnsureSource(null, cabin.transform);
            travelSource.Stop();
            travelSource.transform.SetParent(cabin.transform, false);
            travelSource.transform.localPosition = cabin.center;
            travelSource.dopplerLevel = 0f;
            travelSource.minDistance = 2f;
            travelAudio.PlayClip(clip, volume, travelSource, cabin.transform);
        }

        void Update()
        {
            if (departureCountdownActive)
            {
                bool valid = pendingDeparture == State.MovingA ? CanStartA() : CanStartB();
                if (!valid)
                {
                    bool stillInStage = pendingDeparture == State.MovingA
                        ? (state == State.Upper && StageActive(ReachHub) && ballast && ballast.Stone && ballast.Stone.State == BallastStone.Phase.Docked)
                        : (AtMiddle && StageActive(DescendB));
                    CancelDepartureCountdown(stillInStage
                        ? (pendingDeparture == State.MovingA ? "已离开吊篮，升降已取消" : "已离开 B 篮，垂降已取消")
                        : null);
                }
                else
                {
                    departureCountdownElapsed += Time.deltaTime;
                    if (departureCountdownElapsed >= DepartureDelaySeconds)
                    {
                        State travel = pendingDeparture;
                        ClearDepartureCountdown();
            rubbingBlockedNotified = false;
                        Begin(travel);
                    }
                }
            }
            else if (state == State.Upper && ballast.Stone && ballast.Stone.State == BallastStone.Phase.Docked)
            {
                if (PlayerInA && requiredUpperRubbing && !requiredUpperRubbing.IsTaken)
                {
                    if (!rubbingBlockedNotified && player)
                    {
                        rubbingBlockedNotified = true;
                        player.PublishInteractionFeedback(false, "请先前往朱砂祭坛取得【千钧符摹本】后再乘 A 篮下降");
                    }
                }
                else
                {
                    rubbingBlockedNotified = false;
                    // onDocked fires only once. A rider who stepped out before the stone settled may board later.
                    TryStartA();
                }
            }
            else if (rubbingBlockedNotified && (!PlayerInA || !requiredUpperRubbing || requiredUpperRubbing.IsTaken))
            {
                rubbingBlockedNotified = false;
            }

            if (AtMiddle && StageActive(ReachHub) && player.CurrentStageCheckpoint != middleCheckpoint)
                player.TryActivateStageCheckpoint(middleCheckpoint);

            if (!IsMoving || !player.CanAct || player.StateCommitInProgress) return;
            bool a = state == State.MovingA;
            float duration = a ? SecondsA : SecondsB;
            elapsed = Mathf.Min(elapsed + Time.deltaTime, duration);
            if (!dockingCueReached && elapsed >= duration - DockingLeadSeconds)
            {
                dockingCueReached = true;
                PlayTravelCue(dockingClip, dockingVolume);
            }
            float t = elapsed / duration;
            float fraction = Mathf.SmoothStep(0f, 1f, t);
            SetCurtain(Mathf.SmoothStep(0f, 1f, Mathf.Min(t, 1f - t) / .18f));
            MoveWithRider(a ? fraction : 1f - fraction, a);
            if (elapsed < duration) return;
            state = a ? State.Middle : State.Bottom;
            SetCurtain(0f);
            player.Input.EndPassengerTransit(this);
            Physics.SyncTransforms();
            if (a) player.TryActivateStageCheckpoint(middleCheckpoint);
            else BArrived?.Invoke();
        }

        void SetCurtain(float strength)
        {
            float clamped = Mathf.Clamp01(strength) * MaxVignetteAlpha;
            curtain.alpha = clamped;
            if (comfortCurtain.activeSelf != (clamped > 0.001f))
                comfortCurtain.SetActive(clamped > 0.001f);
        }

        void MoveWithRider(float fraction, bool rideA)
        {
            var basket = rideA ? ballast.transform : basketB;
            // Keep the boarding offset in world space while head and hands remain free in tracking space.
            SetPose(fraction);
            player.locomotion.rigRoot.position = basket.position + passengerRootOffset;
        }

        void SetPose(float fraction)
        {
            beam.rotation = Quaternion.AngleAxis(fraction * swing, axis) * initialBeam;
            tipA.rotation = uprightA;
            tipB.rotation = uprightB;
        }

        void RestoreStation()
        {
            if (travelSource) travelSource.Stop();
            ClearDepartureCountdown();
            rubbingBlockedNotified = false;
            player.Input.EndPassengerTransit(this);
            SetCurtain(0f);
            bool bottom = player.Model.Chapter.IsComplete(DescendB) &&
                player.CurrentStageCheckpoint && player.CurrentStageCheckpoint.nodeId == "CH02_B_VALLEY";
            bool middle = player.Model.Chapter.IsComplete(ReachHub) || player.CurrentStageCheckpoint == middleCheckpoint;
            state = bottom ? State.Bottom : middle ? State.Middle : State.Upper;
            SetPose(AtMiddle ? 1f : 0f);
            Physics.SyncTransforms();
            restoreStone = true;
        }

        void LateUpdate()
        {
            // Room checkpoint listeners release the old run's enemy and stone before this reconstruction.
            if (!restoreStone) return;
            restoreStone = false;
            if (!AtMiddle && !AtBottom && altarEncounter && altarEncounter.IsComplete && upperStoneRecovery)
                ballast.RestoreUpperCheckpointStone(carrierProfile.stone, upperStoneRecovery, player.locomotion.head, altarEncounter);
            else
                ballast.RestoreCheckpointStone(carrierProfile.stone, AtMiddle || AtBottom);
        }
    }
}
