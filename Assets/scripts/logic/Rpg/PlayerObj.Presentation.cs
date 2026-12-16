using System;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Events;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    public sealed partial class PlayerObj
    {
        LinearRpgController session;
        RpgLocomotionController movement;
        FootstepPlayer footsteps;
        float footstepGain = 1;
        public event Action<Vector3> FootstepPlayed;
        public event Action<PlayerDamageResult> DamageSettled;
        public AudioClip LastPlayedDamageClip { get; private set; }
        public int DamageSoundCount { get; private set; }

        AudioSource hitSource;
        IDisposable damageSoundSubscription;

        void OnEnable()
        {
            damageSoundSubscription = EventCenter.Subscribe(PlayerEvents.DamageSettled, PlayDamageSound, this);
            BindPlayerPresentation();
        }
        void PlayDamageSound(PlayerDamageNotice notice)
        {
            if (notice.Player != this || notice.HealthHitSoundHandled) return;
            var def = Definition ? Definition : (session ? session.playerDefinition : null);
            if (!def) return;
            var damage = notice.Result;
            var clip = damage.HealthLost > 0 ? def.hitClip : damage.Absorbed > 0 ? def.shieldHitClip : null;
            if (!clip || def.hitVolume <= 0) return;
            if (!hitSource)
            {
                hitSource = gameObject.AddComponent<AudioSource>();
                hitSource.playOnAwake = false;
                hitSource.spatialBlend = 0;
            }
            LastPlayedDamageClip = clip;
            DamageSoundCount++;
            hitSource.PlayOneShot(clip, def.hitVolume);
        }
        void BindPlayerPresentation()
        {
            if (!isActiveAndEnabled || !IsInitialized || !Application.isPlaying) return;
            session = GetComponent<LinearRpgController>();
            if (!session) return;
            if (!GetComponent<PlayerHitVignette>()) gameObject.AddComponent<PlayerHitVignette>();
            var target = session.chapter && session.chapter.UsesExplorationFootsteps ? session.locomotion : null;
            if (movement == target) return;
            UnbindMovement();
            if (!target) return;
            movement = target;
            footsteps = movement.GetComponent<FootstepPlayer>();
            if (!footsteps) return;
            footsteps.UseReportedTravel(true);
            footsteps.SetGain(footstepGain);
            footsteps.Stepped += ForwardFootstep;
            movement.MovementCommitted += OnMovement;
        }

        void OnMovement(MovementResult result)
        {
            if (!footsteps) return;
            if (result.Kind != PlayerMovementKind.Walk) { footsteps.ResetTracking(); return; }
            float distance = session && session.CanAct && !session.UiInputOwned ?
                new Vector2(result.Delta.x, result.Delta.z).magnitude : 0;
            footsteps.ReportTravel(distance, result.Feet, result.Right);
        }
        void ForwardFootstep(Vector3 feet) => FootstepPlayed?.Invoke(feet);
        internal void SetFootstepGain(float gain)
        {
            footstepGain = gain;
            if (footsteps) footsteps.SetGain(gain);
        }
        void PresentDamage(string hitId, PlayerDamageResult damage, Func<bool> tryPlayHealthHit)
        {
            bool handled = false;
            if (damage.HealthLost > 0 && tryPlayHealthHit != null)
            {
                try { handled = tryPlayHealthHit(); }
                catch (Exception error) { Debug.LogException(error, this); }
            }
            EventCenter.Publish(PlayerEvents.DamageSettled, new PlayerDamageNotice(this, hitId, damage, handled));
            if (DamageSettled == null) return;
            foreach (Action<PlayerDamageResult> listener in DamageSettled.GetInvocationList())
                try { listener(damage); } catch (Exception error) { Debug.LogException(error, this); }
        }
        void OnDisable()
        {
            damageSoundSubscription?.Dispose();
            damageSoundSubscription = null;
            if (hitSource) hitSource.Stop();
            UnbindMovement();
        }
        void UnbindMovement()
        {
            if (movement) movement.MovementCommitted -= OnMovement;
            if (footsteps) { footsteps.Stepped -= ForwardFootstep; footsteps.ResetTracking(); }
            movement = null;
            footsteps = null;
        }
    }
}
