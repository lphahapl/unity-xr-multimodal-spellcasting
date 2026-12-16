using System.Collections.Generic;
using NarutoVR.SealCombat.Items;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>章节补给容器的发放类型。</summary>
    public enum SupplyRewardKind
    {
        [InspectorName("仅按配置生成预制件")] PrefabOnly = 0,
        [InspectorName("行旅干粮补给")] ChapterRation = 1,
        [InspectorName("醒神松墨补给")] ChapterPineInk = 2
    }

    /// <summary>
    /// 章节补给箱/置物架交互体：继承通用容器，按需桥接干粮袋或醒神松墨发放。
    /// </summary>
    public sealed class SupplyRewardContainerInteractable : LootContainerInteractable
    {
        [Header("四、章节补给桥接")]
        [InspectorName("补给奖励类型")]
        public SupplyRewardKind rewardKind = SupplyRewardKind.PrefabOnly;
        [InspectorName("干粮补给管理器")]
        public ChapterRationSupply rationSupply;
        [InspectorName("松墨补给管理器")]
        public ChapterPineInkSupply pineInkSupply;

        readonly List<GameItemBase> registeredBeltItems = new();
        bool supplyGrantAttempted;

        protected override void OnDisable()
        {
            UnregisterSpawnedBeltItems();
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            UnregisterSpawnedBeltItems();
            base.OnDestroy();
        }

        public override bool TryInteract(in InteractionContext context)
        {
            supplyGrantAttempted = false;
            if (!base.TryInteract(context))
                return false;

            if (!supplyGrantAttempted &&
                (rewardKind == SupplyRewardKind.ChapterPineInk || rewardKind == SupplyRewardKind.ChapterRation))
            {
                GrantSupplyAtAnchor();
            }

            return true;
        }

        protected override GameObject SpawnEntryInstance(ContainerSpawnEntry entry, int copyIndex, in InteractionContext context)
        {
            if (rewardKind == SupplyRewardKind.ChapterPineInk && pineInkSupply != null)
            {
                if (supplyGrantAttempted) return null;
                return GrantPineInkAtAnchor();
            }

            if (rewardKind == SupplyRewardKind.ChapterRation && rationSupply != null)
            {
                if (!supplyGrantAttempted)
                    GrantRationAtAnchor();

                if (entry != null && entry.prefab)
                {
                    GameObject spawned = base.SpawnEntryInstance(entry, copyIndex, context);
                    RegisterRationContainerEntry(spawned);
                    return spawned;
                }

                return rationSupply.interaction && rationSupply.interaction.pouch
                    ? rationSupply.interaction.pouch.gameObject
                    : null;
            }

            return base.SpawnEntryInstance(entry, copyIndex, context);
        }

        void RegisterRationContainerEntry(GameObject spawned)
        {
            if (!spawned || !rationSupply || !rationSupply.interaction || !rationSupply.interaction.sharedBelt)
                return;

            if (spawned.TryGetComponent<GameItemBase>(out var item) && item)
            {
                rationSupply.interaction.sharedBelt.RegisterItem(item);
                if (!registeredBeltItems.Contains(item))
                    registeredBeltItems.Add(item);
            }
        }

        void UnregisterSpawnedBeltItems()
        {
            var belt = rationSupply && rationSupply.interaction ? rationSupply.interaction.sharedBelt : null;
            if (belt)
            {
                for (int i = 0; i < registeredBeltItems.Count; i++)
                {
                    var item = registeredBeltItems[i];
                    if (item)
                        belt.UnregisterItem(item);
                }
            }
            registeredBeltItems.Clear();
        }

        GameObject GrantSupplyAtAnchor()
        {
            if (rewardKind == SupplyRewardKind.ChapterPineInk)
                return GrantPineInkAtAnchor();
            if (rewardKind == SupplyRewardKind.ChapterRation)
                return GrantRationAtAnchor();
            return null;
        }

        GameObject GrantPineInkAtAnchor()
        {
            supplyGrantAttempted = true;
            if (!pineInkSupply) return null;

            Transform placeholder = transform.Find("PineInkDisplayPlaceholder");
            if (placeholder) placeholder.gameObject.SetActive(false);

            Transform anchor = spawnAnchor ? spawnAnchor : transform;
            if (pineInkSupply.TryGrant(anchor, out var ink) && ink)
            {
                if (ink.TryGetComponent<Rigidbody>(out var rb) && rb)
                {
                    rb.isKinematic = true;
                    rb.useGravity = false;
                }
                return ink.gameObject;
            }
            return null;
        }

        GameObject GrantRationAtAnchor()
        {
            supplyGrantAttempted = true;
            if (!rationSupply) return null;

            Transform anchor = spawnAnchor ? spawnAnchor : transform;
            if (rationSupply.TryGrantInContainer(anchor) && rationSupply.interaction && rationSupply.interaction.pouch)
            {
                var pouch = rationSupply.interaction.pouch;
                pouch.transform.position = anchor.position + Vector3.up * 0.06f;
                pouch.SetUseSize(displayMultiplier: 1.45f);
                return pouch.gameObject;
            }
            return null;
        }
    }
}
