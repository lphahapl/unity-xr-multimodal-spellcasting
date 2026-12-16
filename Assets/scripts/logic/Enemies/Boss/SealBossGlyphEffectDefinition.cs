using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>
    /// 【封印符】画符效果定义（继承标准 GlyphEffectDefinition）：
    /// 在【太仪·负衡偶】考场大衡压制 20 秒瘫痪窗内成符时，直接一击封印 Boss；
    /// 若 Boss 未处于瘫痪窗，则施加一次高额弱点震荡伤害，不浪费玩家画符操作。
    /// </summary>
    [CreateAssetMenu(menuName = "NarutoVR/Glyphs/封印符终结效果", fileName = "SealBossGlyphEffect")]
    public sealed class SealBossGlyphEffectDefinition : GlyphEffectDefinition
    {
        [Header("封印符判定参数")]
        [InspectorName("生效最大距离（米）"), Min(2f)] public float maxSealRange = 30f;
        [InspectorName("非瘫痪期退化冲击伤害"), Min(0f)] public float fallbackBurstDamage = 90f;

        public override bool AllowsEmptyHand => true;

        public override GlyphEffectInstance Begin(GlyphEffectContext context) =>
            new SealBossGlyphInstance(this, context);

        internal GlyphEffectInstance BeginForBoss(GlyphEffectContext context, TaiyiBossController boss) =>
            new SealBossGlyphInstance(this, context, boss, true);

        sealed class SealBossGlyphInstance : GlyphEffectInstance
        {
            readonly string statusText;

            public override bool IsComplete => true;
            public override string Status => statusText;

            public SealBossGlyphInstance(SealBossGlyphEffectDefinition def, GlyphEffectContext context, TaiyiBossController bound = null, bool useBinding = false)
            {
                Vector3 origin = context.bodyTracked || context.body != Vector3.zero ? context.body : context.hand;
                var boss = useBinding ? bound : FindTargetBoss(origin, def.maxSealRange);
                if (boss && (!boss.isActiveAndEnabled || boss.Phase == TaiyiBossPhase.Dormant || boss.IsConcluded ||
                    (boss.transform.position - origin).sqrMagnitude > def.maxSealRange * def.maxSealRange))
                    boss = null;
                if (!boss)
                {
                    statusText = "附近无可封印的镇守巨偶";
                    return;
                }

                if (boss.IsParalyzedForSeal && boss.ExecuteSealFinisher(context.owner))
                {
                    statusText = "【封印符】成！已一击封印太仪·负衡偶";
                    return;
                }

                if (boss.CanReceiveHit && def.fallbackBurstDamage > 0f)
                {
                    boss.Entity.ReceiveHit(
                        "glyph:seal_fallback:" + System.Guid.NewGuid().ToString("N"),
                        def.fallbackBurstDamage,
                        120f,
                        boss.chestWeakPointZone,
                        context.owner);
                    statusText = "太仪尚未彻底瘫痪，封印符化作重击震荡核心";
                }
                else
                {
                    statusText = "太仪当前无法承受封印";
                }
            }

            static TaiyiBossController FindTargetBoss(Vector3 origin, float maxRange)
            {
                var all = UnityEngine.Object.FindObjectsByType<TaiyiBossController>(FindObjectsSortMode.None);
                TaiyiBossController best = null;
                float bestSqr = maxRange * maxRange;
                for (int i = 0; i < all.Length; i++)
                {
                    var b = all[i];
                    if (!b || b.IsConcluded) continue;
                    float sqr = (b.transform.position - origin).sqrMagnitude;
                    if (sqr <= bestSqr)
                    {
                        bestSqr = sqr;
                        best = b;
                    }
                }
                return best;
            }

            public override void Tick(GlyphEffectContext context, float deltaTime) { }
            public override void End() { }
        }
    }
}
