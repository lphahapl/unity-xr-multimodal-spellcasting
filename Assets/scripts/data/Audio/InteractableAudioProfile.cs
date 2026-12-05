using System;
using UnityEngine;

namespace NarutoVR.Audio
{
    /// <summary>被交互物体的通用 3D 音效配置资产（触发、阻断、悬停及空间衰减）。</summary>
    [CreateAssetMenu(menuName = "NarutoVR/交互/交互音效配置", fileName = "默认交互音")]
    public sealed class InteractableAudioProfile : ScriptableObject
    {
        [Header("一、交互触发音效")]
        [InspectorName("成功交互音效列表")] public AudioClip[] interactClips = Array.Empty<AudioClip>();
        [InspectorName("成功交互音量"), Range(0f, 1f)] public float interactVolume = .8f;

        [Header("二、阻断与悬停音效")]
        [InspectorName("阻断音效列表")] public AudioClip[] blockedClips = Array.Empty<AudioClip>();
        [InspectorName("阻断音量"), Range(0f, 1f)] public float blockedVolume = .7f;
        [InspectorName("悬停音效列表")] public AudioClip[] hoverClips = Array.Empty<AudioClip>();
        [InspectorName("悬停音量"), Range(0f, 1f)] public float hoverVolume = .45f;

        [Header("三、音高抖动与 3D 空间衰减")]
        [InspectorName("随机音高变化幅度"), Range(0f, .15f)] public float pitchVariation = .03f;
        [InspectorName("空间混合（1=纯3D）"), Range(0f, 1f)] public float spatialBlend = 1f;
        [InspectorName("最小衰减距离（米）"), Min(.01f)] public float minDistance = .7f;
        [InspectorName("最大衰减距离（米）"), Min(.1f)] public float maxDistance = 14f;

        public bool HasInteractClip => HasAnyClip(interactClips);
        public bool HasBlockedClip => HasAnyClip(blockedClips);
        public bool HasHoverClip => HasAnyClip(hoverClips);

        public static AudioClip ChooseClip(AudioClip[] clips, AudioClip lastClip, System.Random random)
        {
            if (clips == null || clips.Length == 0) return null;

            int validCount = 0;
            AudioClip single = null;
            for (int i = 0; i < clips.Length; i++)
            {
                if (!clips[i]) continue;
                single = clips[i];
                validCount++;
            }
            if (validCount == 0) return null;
            if (validCount == 1) return single;

            int candidateCount = 0;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] && clips[i] != lastClip)
                    candidateCount++;

            bool avoidLast = candidateCount > 0;
            int poolSize = avoidLast ? candidateCount : validCount;
            int pick = (random ?? FallbackRandom).Next(poolSize);

            for (int i = 0; i < clips.Length; i++)
            {
                var c = clips[i];
                if (!c || (avoidLast && c == lastClip)) continue;
                if (pick-- == 0) return c;
            }
            return single;
        }

        public float NextPitch(System.Random random)
        {
            float variation = Mathf.Clamp(pitchVariation, 0f, .15f);
            if (variation <= 0f) return 1f;
            double offset = (random ?? FallbackRandom).NextDouble() * 2.0 - 1.0;
            return 1f + (float)offset * variation;
        }

        static readonly System.Random FallbackRandom = new();

        static bool HasAnyClip(AudioClip[] clips)
        {
            if (clips == null) return false;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i]) return true;
            return false;
        }
    }
}
