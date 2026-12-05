using System;
using UnityEngine;

namespace NarutoVR.Audio
{
    /// <summary>脚步声配置资产：定义主脚步音频、随机变奏、音量、步距与空间衰减参数。</summary>
    [CreateAssetMenu(menuName = "NarutoVR/音频/脚步音效配置", fileName = "默认脚步音")]
    public sealed class FootstepAudioProfile : ScriptableObject
    {
        [InspectorName("脚步音频")]
        public AudioClip clip;
        [InspectorName("额外变奏（可选）")]
        public AudioClip[] variations = Array.Empty<AudioClip>();
        [InspectorName("脚步音量"), Range(0, 1)]
        public float volume = .22f;
        [InspectorName("单步间距（米）"), Min(.15f)]
        public float stepDistance = .55f;
        [InspectorName("音高微随机"), Range(0, .15f)]
        public float pitchVariation = 0f;
        [InspectorName("最小空间衰减距离（米）"), Min(.01f)]
        public float minDistance = .7f;
        [InspectorName("最大空间衰减距离（米）"), Min(.1f)]
        public float maxDistance = 18f;

        public bool HasClips => clip || (variations != null && Array.Exists(variations, v => v));

        /// <summary>从主音频与变奏中选择下一声，尽量避开刚播过的同一片段。</summary>
        public AudioClip ChooseClip(AudioClip lastClip, System.Random random)
        {
            AudioClip fallback = clip, pick = null;
            int count = 0;
            if (clip && clip != lastClip)
            {
                pick = clip;
                count = 1;
            }
            if (variations != null)
            {
                foreach (var v in variations)
                {
                    if (!v || v == clip) continue;
                    if (!fallback) fallback = v;
                    if (v != lastClip && (random == null || random.Next(++count) == 0))
                        pick = v;
                }
            }
            return pick ? pick : fallback;
        }

        /// <summary>返回单步播放音高；pitchVariation 为 0 时固定返回 1。</summary>
        public float NextPitch(System.Random random)
        {
            float span = Mathf.Clamp(pitchVariation, 0f, .15f);
            if (span <= 0f || random == null) return 1f;
            return 1f + (float)(random.NextDouble() * 2.0 - 1.0) * span;
        }
    }
}
