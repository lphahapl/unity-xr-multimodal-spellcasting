using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    [CreateAssetMenu(menuName = "NarutoVR/线性RPG/玩家定义", fileName = "玩家基础属性")]
    public sealed class RpgPlayerDefinition : ScriptableObject
    {
        [Header("玩家基础属性")]
        [InspectorName("生命上限"), Tooltip("运行态生命上限；不从存档读取上限。"), Range(1, 10000)]
        public float maxHealth = 100;
        [InspectorName("能量上限"), Tooltip("施法消耗的能量上限。"), Range(1, 10000)]
        public float maxMana = 100;
        [InspectorName("每秒恢复能量"), Tooltip("存活且恢复等待结束后，每个游戏秒恢复的能量。"), Range(0, 10000)]
        public float manaRegen = 5;
        [InspectorName("恢复等待秒数"), Tooltip("成功消耗能量后等待多久开始恢复；暂停不推进游戏时钟。"), Range(0, 86400)]
        public float regenDelay = 2;

        [Header("起始技能")]
        [InspectorName("起始永久技能"), Tooltip("将技能定义资产拖入列表。创建新角色时永久解锁，已有存档沿用已保存的技能。")]
        public SkillDefinition[] startingSkills = System.Array.Empty<SkillDefinition>();

        [Header("受击反馈")]
        [InspectorName("视口边缘提示强度"), Range(0, 1), Tooltip("实际损失生命时在视野边缘显示短暂朱砂色。设为 0 可关闭。")]
        public float hitVignetteIntensity = 1;
        [InspectorName("本体受击音效")]
        public AudioClip hitClip;
        [InspectorName("护盾吸收音效")]
        public AudioClip shieldHitClip;
        [InspectorName("受击音量"), Range(0, 1)]
        public float hitVolume = .85f;

        internal IEnumerable<string> StartingSkillIds => startingSkills.Select(skill => skill ? skill.skillId : null);

        public RpgPlayerState CreateState() => new RpgPlayerState(maxHealth, maxMana, manaRegen, regenDelay);
    }
}
