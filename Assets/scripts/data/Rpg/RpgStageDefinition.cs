using System;
using System.Collections.Generic;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>通用阶段身份、目标说明和完成奖励；训练设施参数由 TrainingTargetGroup 持有。</summary>
    [CreateAssetMenu(menuName = "NarutoVR/线性RPG/试炼阶段")]
    public class RpgStageDefinition : ScriptableObject
    {
        [Header("一、阶段身份与目标")]
        [InspectorName("稳定阶段标识")] public string stageId;
        [InspectorName("阶段名称")] public string displayName;
        [InspectorName("阶段说明"), TextArea(2, 5)] public string instructions;
        [InspectorName("开启预警范围攻击")] public bool enableHazards;
        [InspectorName("阶段开始进入战斗移动")] public bool startsInCombat = true;
        [Header("二、首次通关奖励")]
        [InspectorName("奖励货币"), Min(0)] public int rewardCurrency = 40;
        [InspectorName("解锁技能（SO 引用）")] public SkillDefinition[] unlockSkills = Array.Empty<SkillDefinition>();
        [InspectorName("解锁技能标识（兼容旧配置）")] public string[] unlockSkillIds = Array.Empty<string>();

        public string[] EffectiveUnlockSkillIds => MergeSkillIds(unlockSkills, unlockSkillIds);

        internal static string[] MergeSkillIds(SkillDefinition[] definitions, string[] legacyIds)
        {
            var ids = new List<string>();
            if (definitions != null)
            {
                for (int i = 0; i < definitions.Length; i++)
                {
                    var skill = definitions[i];
                    if (skill && !string.IsNullOrWhiteSpace(skill.skillId) && !ids.Contains(skill.skillId))
                        ids.Add(skill.skillId);
                }
            }
            if (legacyIds != null)
            {
                for (int i = 0; i < legacyIds.Length; i++)
                {
                    string id = legacyIds[i];
                    if (!string.IsNullOrWhiteSpace(id) && !ids.Contains(id))
                        ids.Add(id);
                }
            }
            return ids.ToArray();
        }
    }
}
