using System;
using System.Collections.Generic;
using NarutoVR.SealLab;
using UnityEngine;

namespace NarutoVR.SealCombat
{
    /// <summary>只读玩家的已确认印序，把候选交给头部提示预制体。</summary>
    internal sealed class SealSequenceHintView : IDisposable
    {
        readonly SkillInputController source;
        readonly List<SkillSealHint> hints = new(3);
        SealHintPanel panel;
        SkillDefinition teachingSkill;
        double nextRefresh, awakeUntil = double.NegativeInfinity;

        public SealSequenceHintView(SkillInputController source)
        {
            this.source = source;
            source.SealConfirmed += Wake;
        }

        public void SetTeachingSkill(SkillDefinition skill)
        {
            if (teachingSkill == skill) return;
            teachingSkill = skill;
            nextRefresh = double.NegativeInfinity;
        }

        void Wake(string seal, double observed)
        {
            if (!source.SealHintsEnabled) return;
            awakeUntil = observed + source.Engine.HistoryLimitSeconds;
            nextRefresh = double.NegativeInfinity;
        }

        public void Refresh(double now)
        {
            var head = source.effects ? source.effects.head : null;
            if (!head) { Clear(); return; }
            if (panel && panel.transform.parent != head) panel.transform.SetParent(head, false);

            bool hasTeaching = teachingSkill != null;
            if (!source.SealHintsEnabled || (!hasTeaching && now > awakeUntil))
            {
                if (panel && panel.gameObject.activeSelf) panel.Retract(now);
            }
            else if (now >= nextRefresh)
            {
                nextRefresh = now + .05;
                source.Engine.GetSealHints(hints);
                if (hints.Count == 0 && hasTeaching)
                {
                    var seq = teachingSkill.GetSealSequence();
                    if (seq.Length > 0)
                        hints.Add(new SkillSealHint(teachingSkill, 0, seq.Length, seq[0], -1f));
                }
                if (!panel && hints.Count > 0)
                {
                    var prefab = source.sealHintsPrefab;
                    if (!prefab)
                    {
                        var asset = Resources.Load<GameObject>("UI/SealHintPanel");
                        if (asset) prefab = asset.GetComponent<SealHintPanel>();
                    }
                    if (!prefab)
                    {
                        Debug.LogError("结印候选面板缺少预制体 UI/SealHintPanel", source);
                        Dismiss();
                        return;
                    }
                    panel = UnityEngine.Object.Instantiate(prefab, head, false);
                    panel.name = "结印候选";
                }
                if (panel && (hints.Count != 0 || panel.gameObject.activeSelf))
                    panel.Present(hints, ResolveHintSprite, now);
            }
            if (panel && panel.gameObject.activeSelf) panel.Animate(now);
        }

        Sprite ResolveHintSprite(SkillSealHint hint)
        {
            if (hint.Skill)
            {
                var profiles = hint.Skill.GetSealProfiles();
                if (!string.IsNullOrEmpty(hint.NextSeal))
                {
                    if (hint.Matched >= 0 && hint.Matched < profiles.Length && profiles[hint.Matched] && profiles[hint.Matched].teachingSprite)
                        return profiles[hint.Matched].teachingSprite;
                    var nextProfile = source ? source.ResolveSealProfile(hint.NextSeal) : null;
                    if (nextProfile && nextProfile.teachingSprite)
                        return nextProfile.teachingSprite;
                    return Resources.Load<Sprite>("Teaching/Seals/" + hint.NextSeal);
                }
                if (hint.Skill.teachingSprite)
                    return hint.Skill.teachingSprite;
                if (profiles.Length > 0)
                {
                    int lastIndex = Mathf.Clamp(hint.Matched - 1, 0, profiles.Length - 1);
                    if (profiles[lastIndex] && profiles[lastIndex].teachingSprite)
                        return profiles[lastIndex].teachingSprite;
                    string lastSeal = profiles[lastIndex] ? profiles[lastIndex].sealName : null;
                    if (!string.IsNullOrEmpty(lastSeal))
                        return Resources.Load<Sprite>("Teaching/Seals/" + lastSeal);
                }
            }
            if (!string.IsNullOrEmpty(hint.NextSeal))
            {
                var fallbackProfile = source ? source.ResolveSealProfile(hint.NextSeal) : null;
                if (fallbackProfile && fallbackProfile.teachingSprite)
                    return fallbackProfile.teachingSprite;
                return Resources.Load<Sprite>("Teaching/Seals/" + hint.NextSeal);
            }
            return null;
        }

        public void Dismiss() => awakeUntil = double.NegativeInfinity;

        public void Clear()
        {
            teachingSkill = null;
            Dismiss();
            if (panel) panel.HideImmediately();
        }

        public void Dispose()
        {
            source.SealConfirmed -= Wake;
            if (panel) UnityEngine.Object.Destroy(panel.gameObject);
        }
    }
}
