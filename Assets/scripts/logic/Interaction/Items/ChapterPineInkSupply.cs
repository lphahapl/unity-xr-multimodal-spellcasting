using System;
using NarutoVR.SealCombat.Items;
using NeuGameMRTools.Runtime.Components;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 章节醒神松墨补给管理器：负责发放、工具带收纳、检查点持久化与跨章交接。
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(366)]
    public sealed class ChapterPineInkSupply : MonoBehaviour, IRpgTravelEquipment
    {
        [InspectorName("RPG 总控")]
        public LinearRpgController player;
        [InspectorName("工具带交互")]
        public ToolBeltInteraction belt;
        [InspectorName("收纳袋口")]
        public ToolBeltSlot pocket;
        [InspectorName("松墨预制件")]
        public PineInkItem prefab;
        [InspectorName("默认回蓝效果")]
        public RestoreDuLiItemEffectSO fallbackRecovery;
        [InspectorName("防坠边界")]
        public Transform worldFallBoundary;

        public PineInkItem Item { get; private set; }
        public bool HasItem => Item != null;

        RpgPineInkCheckpoint pending;

        LinearRpgController ResolveOwner() => player ? player : (belt ? belt.player : null);

        bool BeltReady
        {
            get
            {
                if (!belt) return true;
                var owner = ResolveOwner();
                return belt.isActiveAndEnabled && belt.Initialised && owner && owner.IsReady;
            }
        }

        /// <summary>兼容 UnityEvent 的奖励发放入口。</summary>
        public void GrantFromReward() => TryGrant(null, out _);

        /// <summary>幂等发放一枚醒神松墨；已持有或待恢复时返回 false。</summary>
        public bool TryGrant(Transform spawnAnchor, out PineInkItem granted)
        {
            if (Item != null || pending != null)
            {
                granted = null;
                return false;
            }

            Vector3 position = spawnAnchor
                ? spawnAnchor.position
                : (pocket && pocket.opening ? pocket.opening.position : transform.position);
            Quaternion rotation = spawnAnchor
                ? spawnAnchor.rotation
                : (pocket && pocket.opening ? pocket.opening.rotation : transform.rotation);

            Spawn(position, rotation);

            if (spawnAnchor && Item.TryGetComponent<Rigidbody>(out var rb) && rb)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }

            if (!spawnAnchor && belt && belt.Initialised && pocket && pocket.opening && !pocket.SnappedObject)
                Item.TryDock(pocket, Quaternion.Euler(Item.stowEuler));

            granted = Item;
            return true;
        }

        public void CaptureEquipment(RpgCheckpointData checkpoint)
        {
            if (checkpoint == null) return;
            if (!Item)
            {
                checkpoint.pineInk = pending;
                return;
            }

            var slot = (Item.Dock ? Item.Dock : Item.IsHeld ? Item.PickupSource : null) as ToolBeltSlot;
            int index = slot && belt && belt.slots != null ? Array.IndexOf(belt.slots, slot) : -1;
            var r = Item.transform.rotation;
            if (index >= 0)
                r = Item.IsHeld ? Item.PickupRotation : Quaternion.Inverse(slot.opening.rotation) * slot.LandingPose.rotation;
            var p = Item.transform.position;

            checkpoint.pineInk = new RpgPineInkCheckpoint
            {
                owned = true,
                remainingSegments = Item.Remaining,
                pocket = index + 1,
                x = p.x, y = p.y, z = p.z,
                qx = r.x, qy = r.y, qz = r.z, qw = r.w
            };
        }

        public bool CaptureCarriedEquipment(RpgCheckpointData checkpoint)
        {
            if (checkpoint == null) return false;
            if (pending != null ? pending.pocket <= 0 : !Item || (!Item.Dock && !Item.IsHeld))
                return false;

            CaptureEquipment(checkpoint);
            var ink = checkpoint.pineInk;
            if (ink.pocket == 0)
            {
                ink.pocket = belt && belt.slots != null && pocket ? Array.IndexOf(belt.slots, pocket) + 1 : 0;
                if (ink.pocket == 0) throw new InvalidOperationException("所持松墨缺少可携带的袋口");
                var rotation = Quaternion.Euler(Item.stowEuler);
                ink.qx = rotation.x; ink.qy = rotation.y; ink.qz = rotation.z; ink.qw = rotation.w;
            }
            return true;
        }

        public void PrepareArrival(RpgCheckpointData checkpoint, Vector3 landing)
        {
            var ink = checkpoint?.pineInk;
            if (ink == null || !belt || belt.slots == null || !pocket ||
                ink.pocket < 1 || ink.pocket > belt.slots.Length ||
                !(belt.slots[ink.pocket - 1] is ToolBeltSlot slot) || !slot.opening)
                throw new InvalidOperationException("目标场景缺少松墨配置或原收纳口");

            ink.x = landing.x;
            ink.y = landing.y;
            ink.z = landing.z;
        }

        public void RestoreEquipment(RpgCheckpointData checkpoint)
        {
            Remove();
            pending = checkpoint?.pineInk != null && checkpoint.pineInk.owned ? checkpoint.pineInk : null;
            if (pending != null && BeltReady)
                RestorePending();
        }

        /// <summary>立即尝试应用待恢复的检查点松墨状态。</summary>
        public bool FlushPendingRestore()
        {
            if (pending == null || !BeltReady) return false;
            RestorePending();
            return true;
        }

        void LateUpdate() => FlushPendingRestore();

        void RestorePending()
        {
            var saved = pending;
            pending = null;
            var pos = new Vector3(saved.x, saved.y, saved.z);
            var rot = new Quaternion(saved.qx, saved.qy, saved.qz, saved.qw);
            var slot = saved.pocket > 0 && belt && belt.slots != null && saved.pocket <= belt.slots.Length
                ? belt.slots[saved.pocket - 1] as ToolBeltSlot
                : null;

            Spawn(pos, slot && slot.opening ? slot.opening.rotation * rot : rot);
            Item.RestoreRemaining(saved.remainingSegments);

            if (slot && slot.opening && !slot.SnappedObject)
            {
                Item.transform.position = slot.opening.position;
                if (Item.TryDock(slot, rot)) return;
                Item.transform.position = pos;
            }
            Item.DropInWorld();
        }

        void Spawn(Vector3 position, Quaternion rotation)
        {
            Item = prefab ? Instantiate(prefab, position, rotation) : CreateProceduralFallback(position, rotation);
            if (Item.gameObject.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(Item.gameObject, gameObject.scene);

            Item.interaction = belt;
            Item.home = pocket;
            Item.worldFallBoundary = worldFallBoundary;
            if (!Item.recovery && fallbackRecovery)
                Item.recovery = fallbackRecovery;
            if (belt) belt.RegisterItem(Item);
        }

        PineInkItem CreateProceduralFallback(Vector3 position, Quaternion rotation)
        {
            var root = new GameObject("醒神松墨锭");
            root.transform.SetPositionAndRotation(position, rotation);

            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(0.036f, 0.115f, 0.020f);

            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            root.AddComponent<SnapItem>();
            var item = root.AddComponent<PineInkItem>();

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material inkMat = CreateProceduralLitMaterial(litShader, "PineInk_FallbackCharcoal", new Color(0.082f, 0.086f, 0.094f, 1f), 0.05f, 0.25f);
            Material brassMat = CreateProceduralLitMaterial(litShader, "PineInk_FallbackBrass", new Color(0.48f, 0.36f, 0.20f, 1f), 0.80f, 0.55f);

            var sleeveGo = CreateVisualCube(
                "InkSleeve",
                root.transform,
                new Vector3(0f, -0.022f, 0f),
                new Vector3(0.030f, 0.056f, 0.018f),
                brassMat);
            item.sleeve = sleeveGo.transform;

            var segments = new Transform[3];
            for (int i = 0; i < segments.Length; i++)
            {
                var seg = CreateVisualCube(
                    $"InkSegment_{i + 1}",
                    root.transform,
                    new Vector3(0f, (i - 1) * 0.028f, 0f),
                    new Vector3(0.024f, 0.026f, 0.014f),
                    inkMat);
                segments[i] = seg.transform;
            }
            item.segments = segments;
            item.maxSegments = 3;
            item.recovery = fallbackRecovery;
            item.grip = root.transform;
            return item;
        }

        static GameObject CreateVisualCube(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = localPos;
            cube.transform.localScale = localScale;
            if (cube.TryGetComponent<Collider>(out var col) && col)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            if (mat && cube.TryGetComponent<Renderer>(out var renderer) && renderer)
                renderer.sharedMaterial = mat;
            return cube;
        }

        static Material CreateProceduralLitMaterial(Shader shader, string name, Color color, float metallic, float smoothness)
        {
            if (!shader) return null;
            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }

        void Remove()
        {
            if (!Item) return;
            if (belt) belt.UnregisterItem(Item);
            Item.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(Item.gameObject);
            else DestroyImmediate(Item.gameObject);
            Item = null;
        }

        void OnDestroy() => Remove();
    }
}
