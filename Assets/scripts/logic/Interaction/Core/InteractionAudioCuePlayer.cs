using NarutoVR.Audio;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>共享 3D 交互音效播放助手：统一处理 InteractableAudioProfile 选音、随机音高、空间衰减及运行时声源回收。</summary>
    internal sealed class InteractionAudioCuePlayer
    {
        GameObject runtimeRoot;
        AudioSource runtimeSource;
        readonly System.Random random = new();

        public int PlayCount { get; private set; }
        public AudioClip LastPlayedClip { get; private set; }

        public AudioSource EnsureSource(AudioSource explicitSource, Transform anchor)
        {
            if (explicitSource) return explicitSource;
            if (runtimeSource) return runtimeSource;

            runtimeRoot = new GameObject("交互声源");
            if (anchor) runtimeRoot.transform.SetParent(anchor, false);
            runtimeSource = runtimeRoot.AddComponent<AudioSource>();
            runtimeSource.playOnAwake = false;
            runtimeSource.loop = false;
            runtimeSource.spatialBlend = 1f;
            return runtimeSource;
        }

        public bool PlayFromProfile(InteractableAudioProfile profile, bool succeeded, AudioSource overrideSource, Transform anchor)
        {
            if (!profile) return false;
            AudioClip[] clips = succeeded ? profile.interactClips : profile.blockedClips;
            float volume = succeeded ? profile.interactVolume : profile.blockedVolume;
            if (volume <= 0f) return false;

            AudioClip clip = InteractableAudioProfile.ChooseClip(clips, LastPlayedClip, random);
            if (!clip) return false;

            AudioSource source = EnsureSource(overrideSource, anchor);
            if (!source) return false;

            source.spatialBlend = Mathf.Clamp01(profile.spatialBlend);
            source.minDistance = Mathf.Max(0.01f, profile.minDistance);
            source.maxDistance = Mathf.Max(source.minDistance + 0.01f, profile.maxDistance);
            source.pitch = profile.NextPitch(random);
            source.PlayOneShot(clip, Mathf.Clamp01(volume) * NarutoVR.SealCombat.UI.GameSettingsService.SfxGain);
            LastPlayedClip = clip;
            PlayCount++;
            return true;
        }

        public bool PlayClip(AudioClip clip, float volume, AudioSource overrideSource, Transform anchor)
        {
            if (!clip || volume <= 0f) return false;
            AudioSource source = EnsureSource(overrideSource, anchor);
            if (!source) return false;

            source.PlayOneShot(clip, Mathf.Clamp01(volume) * NarutoVR.SealCombat.UI.GameSettingsService.SfxGain);
            LastPlayedClip = clip;
            PlayCount++;
            return true;
        }

        public void Dispose()
        {
            if (!runtimeRoot) return;
            if (Application.isPlaying) Object.Destroy(runtimeRoot);
            else Object.DestroyImmediate(runtimeRoot);
            runtimeRoot = null;
            runtimeSource = null;
        }
    }
}
