using NarutoVR.SealCombat.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Enemies
{
    // 离臂声停在起点，风声使用飞行实体的位置。格挡或损血时由首领接管同一声源，保留接触后的风尾。
    internal sealed class TaiyiSweepAudio
    {
        readonly AudioSource release;
        readonly AudioSource wind;
        bool paused;
        float fadeSeconds;
        bool isBlock;
        AudioSource contact;
        double contactStart;
        float windGain;

        // 归一化距离。前 28 米按试听的波前包络近似，战区外继续衰减。
        static readonly AnimationCurve WindFalloff = new AnimationCurve(
            new Keyframe(0f, .97f), new Keyframe(.05f, .776f), new Keyframe(.0875f, .575f),
            new Keyframe(.15f, .381f), new Keyframe(.25f, .266f), new Keyframe(.45f, .209f),
            new Keyframe(.70f, .192f), new Keyframe(1f, 0f));

        public TaiyiSweepAudio(Transform wave, TaiyiBossProfile profile, float scale)
        {
            float gain = GameSettingsService.SfxGain * Mathf.Clamp01(profile.sweepAudioVolume);
            if (gain <= 0f) return;
            if (profile.sweepReleaseClip)
            {
                var origin = new GameObject("太仪平扫_离臂");
                Scene scene = wave.gameObject.scene;
                if (scene.IsValid() && scene.isLoaded && origin.scene != scene)
                    SceneManager.MoveGameObjectToScene(origin, scene);
                origin.transform.position = wave.position;
                release = CreateVoice(origin, profile.sweepReleaseClip, gain * .82f);
                release.minDistance = 10f;
                release.rolloffMode = AudioRolloffMode.Logarithmic;
            }
            if (profile.sweepFlightClip)
            {
                var front = new GameObject("太仪平扫_波前");
                front.transform.SetParent(wave, false);
                wind = CreateVoice(front, profile.sweepFlightClip, gain);
                wind.SetCustomCurve(AudioSourceCurveType.CustomRolloff, WindFalloff);
                wind.rolloffMode = AudioRolloffMode.Custom;
            }
            SetScale(scale);
        }

        static AudioSource CreateVoice(GameObject root, AudioClip clip, float gain)
        {
            var source = root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.maxDistance = 40f;
            source.volume = gain;
            source.clip = clip;
            return source;
        }

        bool started;

        public void SetScale(float scale)
        {
            bool stopClock = scale <= 0f;
            Sync(release);
            Sync(wind);
            paused = stopClock;
            if (!paused) started = true;

            void Sync(AudioSource source)
            {
                if (!source) return;
                if (stopClock)
                {
                    if (started && !paused) source.Pause();
                    return;
                }
                source.pitch = Mathf.Clamp(scale, .01f, 3f);
                if (!started) source.Play();
                else if (paused) source.UnPause();
            }
        }

        // 只延续声音，命中帧照常回收波体及碰撞。保留原掠风的相位与空间衰减。
        public bool BeginContact(TaiyiBossProfile profile, bool guarded)
        {
            if (!wind || !profile) return false;
            var clip = guarded ? profile.sweepBlockClip : profile.sweepHitClip;
            if (!clip) return false;
            isBlock = guarded;
            fadeSeconds = guarded ? .155f : .080f;
            float gain = GameSettingsService.SfxGain * Mathf.Clamp01(profile.sweepAudioVolume);
            if (gain <= 0f) return false;
            if (release) release.Stop();
            wind.transform.SetParent(null, true);
            windGain = wind.volume;
            contact = CreateVoice(wind.gameObject, clip, gain);
            contact.minDistance = 3f;
            contactStart = AudioSettings.dspTime;
            contact.Play();
            return true;
        }

        public bool TickContact()
        {
            if (!contact || !wind) return false;
            float elapsed = (float)(AudioSettings.dspTime - contactStart);
            if (wind.volume > 0f)
            {
                float t = Mathf.Clamp01(elapsed / fadeSeconds);
                float envelope = .5f + .5f * Mathf.Cos(Mathf.PI * t);
                wind.volume = windGain * (isBlock ? Mathf.Pow(envelope, .65f) : envelope);
                if (t >= 1f) wind.Stop();
            }
            return elapsed < fadeSeconds || contact.isPlaying;
        }

        public void Stop()
        {
            if (release)
            {
                release.Stop();
                Object.Destroy(release.gameObject);
            }
            if (wind)
            {
                wind.Stop();
                if (contact) contact.Stop();
                Object.Destroy(wind.gameObject);
            }
        }
    }
}
