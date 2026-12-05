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

        bool supplyGrantAttempted;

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
                    return base.SpawnEntryInstance(entry, copyIndex, context);

                return rationSupply.interaction && rationSupply.interaction.pouch
                    ? rationSupply.interaction.pouch.gameObject
                    : null;
            }

            return base.SpawnEntryInstance(entry, copyIndex, context);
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
                return rationSupply.interaction.pouch.gameObject;
            return null;
        }
    }
}
