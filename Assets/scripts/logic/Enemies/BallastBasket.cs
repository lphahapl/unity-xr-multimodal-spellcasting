using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.Events;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>A 篮只接受该出生点在本轮持有的镇石。代表点进入篮体后开放符力，实际受力且抵达槽心才能入槽。</summary>
    [DisallowMultipleComponent]
    public sealed class BallastBasket : MonoBehaviour
    {
        [InspectorName("乘员空间")] public BoxCollider passengerVolume;
        [InspectorName("槽内石块中心")] public Transform slot;
        [InspectorName("承接半径（米）"), Range(.5f, 1.5f)] public float captureRadius = 1.05f;
        [InspectorName("镇石就位")] public UnityEvent onDocked = new();
        public bool Boarded { get; private set; }
        internal Chapter02BasketMotion PassengerTransport { get; set; }
        public BallastStone Stone { get; private set; }
        Transform player;
        StoneCarrierPost owner;
        CombatRoomEncounter encounter;
        bool requiresClear;
        Rigidbody waitingForRider;
        bool movingPastRider;
        BoxCollider slotSafetyBridge;
        Collider ignoredStoneHull;
        readonly Collider[] riderContacts = new Collider[24];

        void Awake() => EnsureSlotSafetyBridge();

        void EnsureSlotSafetyBridge()
        {
            if (slotSafetyBridge || !slot || !passengerVolume) return;
            // Cover the recessed 1.25m socket opening flush with the basket deck for the player's feet,
            // while ignoring collisions with the active stone so the stone still drops cleanly into the pit.
            var host = slot.parent && slot.parent.parent ? slot.parent.parent : transform;
            var deckPos = passengerVolume.transform.TransformPoint(passengerVolume.center - Vector3.up * (passengerVolume.size.y * .5f));
            var existing = host.Find("配重槽防陷踏板");
            if (existing && existing.TryGetComponent(out slotSafetyBridge))
            {
                slotSafetyBridge.size = new Vector3(1.248f, .02f, 1.248f);
                return;
            }
            var go = new GameObject("配重槽防陷踏板");
            go.layer = host.gameObject.layer;
            go.transform.SetParent(host, false);
            var worldPos = new Vector3(slot.position.x, deckPos.y - .01f, slot.position.z);
            go.transform.SetPositionAndRotation(worldPos, host.rotation);
            slotSafetyBridge = go.AddComponent<BoxCollider>();
            slotSafetyBridge.size = new Vector3(1.248f, .02f, 1.248f);
            EnsureFrontDeckVisualPatch();
        }

        void EnsureFrontDeckVisualPatch()
        {
            if (transform.Find("前甲板补板")) return;
            var art = transform.Find("CounterweightBasket");
            if (!art || transform.InverseTransformPoint(slot.position).x <= 1.3f) return;
            var mr = art.GetComponentInChildren<MeshRenderer>();
            if (!mr || mr.sharedMaterials.Length < 2 || !mr.sharedMaterials[1]) return;
            var patch = GameObject.CreatePrimitive(PrimitiveType.Cube);
            patch.name = "前甲板补板";
            if (patch.TryGetComponent<Collider>(out var col))
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            patch.layer = gameObject.layer;
            patch.transform.SetParent(transform, false);
            patch.transform.SetLocalPositionAndRotation(new Vector3(1f, -.025f, 0f), Quaternion.identity);
            patch.transform.localScale = new Vector3(1.26f, .05f, 1.26f);
            patch.GetComponent<MeshRenderer>().sharedMaterial = mr.sharedMaterials[1];
        }

        void SyncBridgeCollision()
        {
            EnsureSlotSafetyBridge();
            if (!slotSafetyBridge || !Stone) return;
            if (!Stone.TryGetComponent<BoxCollider>(out var stoneHull) || ignoredStoneHull == stoneHull) return;
            if (ignoredStoneHull) Physics.IgnoreCollision(slotSafetyBridge, ignoredStoneHull, false);
            Physics.IgnoreCollision(slotSafetyBridge, stoneHull, true);
            ignoredStoneHull = stoneHull;
        }


        internal bool TryBind(StoneCarrierPost source, BallastStone stone, Transform representative, CombatRoomEncounter room)
        {
            if (owner && owner != source) return false;
            if (Stone != stone) ResetBinding(source);
            owner = source;
            Stone = stone;
            player = representative;
            encounter = room;
            requiresClear = room;
            SyncBridgeCollision();
            return true;
        }
        internal void ResetBinding(StoneCarrierPost source)
        {
            if (owner && owner != source) return;
            EndCatch();
            if (Stone && Stone.State != BallastStone.Phase.Carried)
            {
                Stone.gameObject.SetActive(false);
                Destroy(Stone.gameObject);
            }
            Stone = null;
            owner = null;
            player = null;
            encounter = null;
            requiresClear = Boarded = false;
        }
        void OnDisable() => EndCatch();

        void EndCatch()
        {
            ReleaseWaitingStone();
            movingPastRider = false;
        }

        void ReleaseWaitingStone()
        {
            if (waitingForRider && Stone && Stone.State == BallastStone.Phase.Dropped)
                waitingForRider.isKinematic = false;
            waitingForRider = null;
        }

        // The actual stone can tumble before docking. Rotate the rider capsule into the stone's
        // *current physics frame* to test the full real collider at either its current or final pose.
        bool TouchesRider(BoxCollider hull, Vector3 bottom, Vector3 top, float radius)
        {
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, riderContacts,
                1 << hull.gameObject.layer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (riderContacts[i] == hull) return true;
            return count == riderContacts.Length;
        }

        bool WaitForSlot(BoxCollider hull, Rigidbody body, RpgLocomotionController loc)
        {
            float radius = Mathf.Max(.05f, loc.bodyRadius);
            Vector3 feet = loc.PlayerFloorPosition;
            float lower = radius + Mathf.Max(.005f, loc.skin);
            float height = Mathf.Max(loc.minimumBodyHeight, loc.head.position.y - feet.y + loc.headClearance);
            Vector3 bottom = feet + Vector3.up * lower;
            Vector3 top = feet + Vector3.up * Mathf.Max(lower, height - radius);
            Quaternion socketToStone = body.rotation * Quaternion.Inverse(slot.rotation);
            if (!TouchesRider(hull, body.position + socketToStone * (bottom - slot.position),
                body.position + socketToStone * (top - slot.position), radius)) return false;

            if (TryClearRiderFromSlot(hull, loc, feet, radius)) return false;

            if (TouchesRider(hull, bottom, top, radius))
            {
                // Tracking can move the player into the catch position after the stone has stopped.
                // Leave this approach dynamic until the stone exits the catch or the rider clears the socket.
                movingPastRider = true;
                ReleaseWaitingStone();
            }
            else if (!movingPastRider && !waitingForRider && !body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
                waitingForRider = body;
            }
            return true;
        }

        bool TryClearRiderFromSlot(BoxCollider hull, RpgLocomotionController loc, Vector3 feet, float radius)
        {
            if (!loc || !loc.rigRoot || !passengerVolume) return false;
            Vector3 outDir = Vector3.ProjectOnPlane(feet - slot.position, Vector3.up);
            if (outDir.sqrMagnitude < .0004f)
                outDir = Vector3.ProjectOnPlane(passengerVolume.transform.TransformPoint(passengerVolume.center) - slot.position, Vector3.up);
            if (outDir.sqrMagnitude < .0004f) outDir = -transform.right;
            outDir.Normalize();
            float clearRadius = Mathf.Max(hull.size.x, hull.size.z) * .55f + radius + Mathf.Max(.04f, loc.skin);
            float dist = clearRadius - Vector3.ProjectOnPlane(feet - slot.position, Vector3.up).magnitude;
            float stepDist = Mathf.Clamp(dist, .05f, 1.15f);
            float lower = radius + Mathf.Max(.005f, loc.skin);
            float height = Mathf.Max(loc.minimumBodyHeight, loc.head.position.y - feet.y + loc.headClearance);
            Vector3 toFrontDeck = Vector3.ProjectOnPlane(transform.TransformPoint(new Vector3(.85f, 0f, 0f)) - feet, Vector3.up);
            bool useFrontDeck = transform.InverseTransformPoint(slot.position).x > 1.3f && toFrontDeck.sqrMagnitude > .0004f;
            Vector3[] candidates = useFrontDeck
                ? new[] {
                    outDir * stepDist,
                    toFrontDeck,
                    -transform.right * stepDist,
                    -outDir * stepDist,
                    transform.forward * stepDist
                }
                : new[] {
                    outDir * stepDist,
                    -outDir * stepDist,
                    -transform.right * stepDist,
                    transform.forward * stepDist
                };
            foreach (var delta in candidates)
            {
                var candidateLocal = passengerVolume.transform.InverseTransformPoint(feet + delta) - passengerVolume.center;
                var half = passengerVolume.size * .5f;
                if (Mathf.Abs(candidateLocal.x) > half.x - radius || Mathf.Abs(candidateLocal.z) > half.z - radius) continue;
                Vector3 b = feet + delta + Vector3.up * lower;
                Vector3 t = feet + delta + Vector3.up * Mathf.Max(lower, height - radius);
                int hits = Physics.OverlapCapsuleNonAlloc(b, t, radius, riderContacts, loc.obstacleLayers, QueryTriggerInteraction.Ignore);
                if (hits == riderContacts.Length) continue;
                bool blocked = false;
                for (int i = 0; i < hits; i++)
                {
                    var col = riderContacts[i];
                    if (col && col != hull && !col.transform.IsChildOf(loc.rigRoot) && col != slotSafetyBridge) { blocked = true; break; }
                }
                if (blocked) continue;
                loc.rigRoot.position += delta;
                Physics.SyncTransforms();
                return !TouchesRider(hull, b, t, radius);
            }
            return false;
        }

        // 读回已完成运输的安全落点时，从同一工奴配置还原槽内实物；不重发一次性入槽事件。
        internal void RestoreCheckpointStone(BallastStone prefab, bool docked)
        {
            if (!docked)
            {
                if (!owner && Stone) ResetBinding(null);
                return;
            }
            if (Stone) return;
            Stone = Instantiate(prefab, slot.position, slot.rotation);
            Stone.Dock(slot);
            Boarded = true;
        }

        internal void RestoreUpperCheckpointStone(BallastStone prefab, Transform recovery, Transform representative,
            CombatRoomEncounter room)
        {
            if (Stone) return;
            var stone = Instantiate(prefab, recovery.position, recovery.rotation);
            stone.Drop();
            var hull = stone.GetComponent<BoxCollider>();
            stone.transform.position += Vector3.up * (recovery.position.y - hull.bounds.min.y + .025f);
            TryBind(null, stone, representative, room);
        }

        void FixedUpdate()
        {
            if (!Stone || Stone.State != BallastStone.Phase.Dropped || !passengerVolume ||
                !passengerVolume.enabled || !slot || !player || !player.gameObject.activeInHierarchy ||
                (requiresClear && (!encounter || !encounter.isActiveAndEnabled || !encounter.IsComplete)))
            {
                EndCatch();
                return;
            }
            SyncBridgeCollision();
            Stone.AllowGlyph();
            if (!Boarded)
            {
                bool inBasket;
                if (PassengerTransport)
                    inBasket = PassengerTransport.isActiveAndEnabled && PassengerTransport.PlayerInA;
                else
                {
                    var local = passengerVolume.transform.InverseTransformPoint(player.position) - passengerVolume.center;
                    var half = passengerVolume.size * .5f;
                    inBasket = Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
                }
                if (inBasket) Boarded = true;
            }
            Vector3 stoneOffset = Stone.transform.position - slot.position;
            float effectiveRadius = Mathf.Max(captureRadius, 1.30f);
            float horizontalSq = stoneOffset.x * stoneOffset.x + stoneOffset.z * stoneOffset.z;
            Vector3 localStone = transform.InverseTransformPoint(Stone.transform.position);
            bool verticalOk = Mathf.Abs(stoneOffset.y) <= .95f;
            bool inDeckInterior = verticalOk && localStone.x >= .80f && localStone.x <= 3.05f && Mathf.Abs(localStone.z) <= 1.15f;
            if (!verticalOk || (horizontalSq > effectiveRadius * effectiveRadius && !inDeckInterior))
            {
                if (verticalOk && localStone.x >= -.15f && localStone.x < .80f && Mathf.Abs(localStone.z) <= 1.05f &&
                    Stone.TryGetComponent<Rigidbody>(out var stoneRb) && !stoneRb.isKinematic)
                {
                    Vector3 localVel = transform.InverseTransformDirection(stoneRb.linearVelocity);
                    if (localVel.x > .08f && Mathf.Abs(localStone.z) > .04f)
                    {
                        float centering = -Mathf.Clamp(localStone.z * 28f, -24f, 24f);
                        stoneRb.AddForce(transform.forward * centering, ForceMode.Force);
                    }
                }
                EndCatch();
                return;
            }

            var loc = encounter && encounter.rpg ? encounter.rpg.locomotion : null;
            if (loc && loc.head && Stone.TryGetComponent<BoxCollider>(out var hull) &&
                Stone.TryGetComponent<Rigidbody>(out var body) && WaitForSlot(hull, body, loc)) return;
            waitingForRider = null;
            movingPastRider = false;
            Stone.Dock(slot);
            onDocked.Invoke();
        }
    }
}
