using UnityEngine;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>
    /// 第二章首领【太仪·负衡偶】考场机制战数值与节奏配置资产。
    /// </summary>
    [CreateAssetMenu(menuName = "NarutoVR/Enemies/太仪负衡偶首领配置", fileName = "TaiyiBossProfile")]
    public sealed class TaiyiBossProfile : ScriptableObject
    {
        [Header("一、生命与平衡减伤")]
        [InspectorName("最大生命值"), Min(100f)] public float maxHealth = 1200f;
        [InspectorName("初始韧性（供常规受击显示）"), Min(10f)] public float maxPoise = 300f;
        [InspectorName("按归位砝码数的平衡减伤（0/1/2/3枚）")]
        public float[] balanceDamageReductionBySeatedWeights = { 0.50f, 0.30f, 0.15f, 0.00f };
        [InspectorName("胸口朱砂弱点敞开时伤害倍率"), Min(1f)] public float exposedWeakPointMultiplier = 1.65f;
        [InspectorName("瘫痪期间全身易伤倍率"), Min(1f)] public float paralyzedDamageMultiplier = 1.50f;

        [Header("二、VR 减负正面扇区约束")]
        [InspectorName("正面活动扇区半角（度）"), Range(20f, 90f)] public float frontalSectorHalfAngleDeg = 60f;
        [InspectorName("面向玩家转身角速度（度/秒）"), Min(10f)] public float turnSpeedDegPerSec = 95f;
        [InspectorName("自动开战感应距离（米）"), Min(2f)] public float engageDistance = 18f;

        [Header("三、常态双招交替（与实际动画片段时长对齐）")]
        [InspectorName("招式间喘息时长（秒）"), Min(0.5f)] public float breatheSeconds = 2.4f;
        [InspectorName("技1·重砸前摇预警（秒）"), Min(0.3f)] public float slamWindupSeconds = 1.05f;
        [InspectorName("技1·重砸判定窗口（秒）"), Min(0.1f)] public float slamActiveSeconds = 0.30f;
        [InspectorName("技1·重砸收招（秒）"), Min(0.2f)] public float slamRecoverySeconds = 0.65f;
        [InspectorName("技1·重砸伤害"), Min(1f)] public float slamDamage = 28f;
        [InspectorName("技1·重砸预警带长度（米）"), Min(2f)] public float slamLength = 10.5f;
        [InspectorName("技1·重砸预警带半宽（米）"), Min(0.5f)] public float slamHalfWidth = 1.75f;
        [InspectorName("技1·重砸裂波传至末端（秒，0 为整带同时判伤）"), Min(0f)]
        [Tooltip("可选推进版。沿原预警带逐段判伤，传播时间最多占用现有收招时长。")]
        public float slamPropagationSeconds;

        [InspectorName("技2·平扫前摇（秒）"), Min(0.3f)] public float sweepWindupSeconds = 1.15f;
        [InspectorName("技2·平扫收招（秒）"), Min(0.2f)] public float sweepRecoverySeconds = 1.35f;
        [InspectorName("技2·平扫波速度（米/秒）"), Min(1f)] public float sweepWaveSpeed = 6.0f;
        [InspectorName("技2·平扫波伤害"), Min(1f)] public float sweepWaveDamage = 22f;
        [InspectorName("技2·平扫波碰撞半径（米）"), Min(0.2f)] public float sweepWaveRadius = 1.15f;
        [InspectorName("技2·平扫波最大射程（米）"), Min(4f)] public float sweepWaveRange = 18f;
        [InspectorName("平扫·离臂声（起点）")] public AudioClip sweepReleaseClip;
        [InspectorName("平扫·掠风声（波前）")] public AudioClip sweepFlightClip;
        [InspectorName("平扫·格挡卸风（接触点）")] public AudioClip sweepBlockClip;
        [InspectorName("平扫·气浪及身（损失生命）")] public AudioClip sweepHitClip;
        [InspectorName("平扫·音量"), Range(0f, 1f)] public float sweepAudioVolume = 1f;

        [Header("四、机制技【蓄力射弹】（两阶段两次破衡）")]
        [InspectorName("阶段1·蓄力读条时长（秒）"), Min(1f)] public float chargeDurationSeconds = 3.0f;
        [InspectorName("弱点打断伤害阈值"), Min(1f)] public float chargeInterruptDamageThreshold = 20f;
        [InspectorName("阶段2·发射前摇释放时刻（秒）"), Min(0f)] public float shootReleaseSeconds = 0.85f;
        [InspectorName("阶段2·巨型射弹速度（米/秒）"), Min(1f)] public float mechanismProjectileSpeed = 6.0f;
        [InspectorName("阶段2·巨型射弹半径（米）"), Min(0.1f)] public float mechanismProjectileRadius = 0.42f;
        [InspectorName("阶段2·巨型射弹射程（米）"), Min(4f)] public float mechanismProjectileRange = 24f;
        [InspectorName("阶段2·巨型射弹伤害"), Min(1f)] public float mechanismProjectileDamage = 34f;
        [InspectorName("弹反命中 Boss 伤害"), Min(1f)] public float parryReturnDamage = 120f;
        [InspectorName("破衡掉砝码短硬直时长（秒）"), Min(1f)] public float breakStunSeconds = 5.5f;
        [InspectorName("破衡·单环断裂")] public AudioClip chainBreakClip;
        [InspectorName("破衡·砝码触地")] public AudioClip weightLandingClip;
        [InspectorName("破衡·音量"), Range(0f, 1f)] public float weightDropVolume = 1f;

        [Header("五、考场大衡压制与终结")]
        [InspectorName("大衡压制所需砝码总数"), Min(1)] public int totalRequiredWeights = 3;
        [InspectorName("3砝码归位血量压制上限比例"), Range(0.05f, 0.9f)] public float suppressHealthCapRatio = 0.30f;
        [InspectorName("考场大衡彻底瘫痪时长（秒）"), Min(5f)] public float suppressParalyzeSeconds = 20.0f;

        [Header("六、世界事件动词（供 ChapterNarrationRouter / ObjectiveChapterFlow 订阅）")]
        [InspectorName("砝码归位事件动词")] public string weightSeatedVerb = "BossWeightSeated";
        [InspectorName("大衡压制事件动词")] public string arenaSuppressedVerb = "BossSuppressed";
        [InspectorName("常规击杀事件动词")] public string bossDefeatedVerb = "BossDefeated";
        [InspectorName("封印符终结事件动词")] public string bossSealedVerb = "BossSealed";

        public float GetBalanceDamageReduction(int seatedWeights)
        {
            if (balanceDamageReductionBySeatedWeights == null || balanceDamageReductionBySeatedWeights.Length == 0)
                return 0f;
            int idx = Mathf.Clamp(seatedWeights, 0, balanceDamageReductionBySeatedWeights.Length - 1);
            return Mathf.Clamp01(balanceDamageReductionBySeatedWeights[idx]);
        }
    }
}
