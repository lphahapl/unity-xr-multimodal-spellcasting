using System;
using UnityEngine;

namespace NarutoVR.SealCombat
{
    public sealed partial class SkillController
    {
        ShieldRuntimeEffect shieldRuntime;

        internal ShieldRuntimeEffect ShieldRuntime => shieldRuntime ??= new ShieldRuntimeEffect(this);
        internal bool CanParryFireCore => shieldRuntime != null && shieldRuntime.CanParryFireCore;
        internal void PresentFireCoreParry() => shieldRuntime?.PresentFireCoreParry(Now);

        sealed class ShieldCast
        {
            public readonly string DisplayName;
            public readonly float Capacity, Duration;
            public readonly float ParrySeconds;
            public readonly GameObject Visual;
            public readonly MeshRenderer BodyPrefab;
            public readonly MeshRenderer WristPulsePrefab;
            public bool Refreshing { get; private set; }

            public ShieldCast(ShieldEffectDefinition definition, SkillDefinition skill)
            {
                DisplayName = skill.displayName;
                Capacity = definition.capacity;
                ParrySeconds = definition.fireCoreParrySeconds;
                Duration = float.IsFinite(skill.durationSeconds) ? Mathf.Max(.1f, skill.durationSeconds) : 10;
                Visual = definition.visualPrefab;
                BodyPrefab = definition.bodyPrefab;
                WristPulsePrefab = definition.wristPulsePrefab;
            }

            public bool Arm(SkillController owner)
            {
                Refreshing = owner.BuffRemaining > 0;
                owner.Vitals.SetShield(Capacity, owner.Now + Duration);
                return true;
            }
        }

        PreparedSkillCast PrepareShield(ShieldEffectDefinition definition, SkillDefinition skill)
        {
            var cast = new ShieldCast(definition, skill);
            return new PreparedSkillCast(() => cast.Arm(this), () => PresentShield(cast), null);
        }

        /// <summary>护盾配置的执行入口，设置容量与到期时间；成功次数由外层 TryCast 统一统计。</summary>
        void PresentShield(ShieldCast cast)
        {
            ShieldRuntime.Present(
                cast.DisplayName,
                cast.Capacity,
                cast.Duration,
                cast.Refreshing,
                cast.ParrySeconds,
                cast.Visual,
                cast.BodyPrefab,
                cast.WristPulsePrefab,
                Now);
        }
    }

    /// <summary>护盾运行态呈现与弹反窗口生命周期管理，与 SkillController 主干解耦。</summary>
    internal sealed class ShieldRuntimeEffect : ISkillEffectLifetime
    {
        static readonly int ShieldPulseId = Shader.PropertyToID("_Pulse");

        readonly SkillController owner;
        readonly MaterialPropertyBlock shieldProperties = new();

        GameObject buffObject;
        MeshRenderer bodyShield;
        MeshRenderer activeBodyPrefab;
        GameObject activeShieldPrefab;
        MeshRenderer activeWristPulsePrefab;
        ShieldWristPulse shieldPulse;
        double bodyPulseAt;
        double parryOpenedAt;
        float parrySeconds;
        float lastShieldCapacity;

        public ShieldRuntimeEffect(SkillController owner)
        {
            this.owner = owner;
        }

        public bool IsAlive => owner && (owner.ShieldPoints > 0 || (shieldPulse != null && shieldPulse.IsPlaying));
        public bool IsPulsePlaying => shieldPulse != null && shieldPulse.IsPlaying;
        public bool IsBreaking => shieldPulse != null && shieldPulse.IsBreaking;
        public GameObject BuffObject => buffObject;
        public MeshRenderer BodyShield => bodyShield;
        public float LastShieldCapacity => lastShieldCapacity;
        public bool CanParryFireCore => owner && owner.isActiveAndEnabled && parrySeconds > 0 && owner.ShieldPoints > 0 &&
            owner.Now >= parryOpenedAt && owner.Now <= parryOpenedAt + parrySeconds;

        public void Present(
            string displayName,
            float capacity,
            float duration,
            bool refreshing,
            float parryWindowSeconds,
            GameObject visualPrefab,
            MeshRenderer bodyPrefab,
            MeshRenderer wristPulsePrefab,
            double now)
        {
            parryOpenedAt = now;
            parrySeconds = parryWindowSeconds;
            lastShieldCapacity = capacity;

            if (activeShieldPrefab != visualPrefab)
            {
                SkillController.FreePrepared(buffObject);
                buffObject = null;
                activeShieldPrefab = visualPrefab;
            }

            if (activeBodyPrefab != bodyPrefab)
            {
                if (bodyShield) SkillController.FreePrepared(bodyShield.gameObject);
                bodyShield = null;
                activeBodyPrefab = bodyPrefab;
            }

            if (activeWristPulsePrefab != wristPulsePrefab)
            {
                shieldPulse?.Dispose();
                shieldPulse = null;
                activeWristPulsePrefab = wristPulsePrefab;
            }

            // 护盾数值已经生效后，纯视觉创建失败只记录告警。
            try
            {
                CreateBuffVisual(now);
                PlayShieldPulse(ShieldPulseKind.Cast, 1f, now);
            }
            catch (Exception error)
            {
                Debug.LogWarning("护盾已生效，但视觉创建失败：" + error.Message, owner);
            }

            owner.Report($"{displayName}：{(refreshing ? "已刷新" : "已获得")}护盾 {owner.ShieldPoints:0}，持续 {duration:0.#} 秒");
        }

        public void Tick(double now)
        {
            if (!owner) return;
            if (lastShieldCapacity > 0 && owner.ShieldPoints == 0)
            {
                EndShieldPresentation();
                shieldPulse?.Stop();
                owner.Report("护盾持续时间已结束");
            }
            UpdateBuffVisual(now);
        }

        public void PresentHit(float absorbed, double now)
        {
            if (!owner || absorbed <= 0) return;
            bool broken = owner.ShieldPoints <= 0;
            float strength = absorbed / Mathf.Max(1f, lastShieldCapacity);
            if (broken)
            {
                EndShieldPresentation();
                owner.Report("护盾已被击破");
            }
            else
            {
                owner.Report($"护盾吸收 {absorbed:0} 点伤害，剩余 {owner.ShieldPoints:0}");
            }
            PlayShieldPulse(broken ? ShieldPulseKind.Break : ShieldPulseKind.Impact, strength, now);
        }

        public void PresentFireCoreParry(double now) => PlayShieldPulse(ShieldPulseKind.Impact, 1f, now);

        public void StopPulse() => shieldPulse?.Stop();

        public void Cancel() => Clear(false);

        public void Clear(bool keepBreakAfterglow)
        {
            owner?.Vitals.ClearShield();
            EndShieldPresentation();
            if (!keepBreakAfterglow)
            {
                shieldPulse?.Dispose();
                shieldPulse = null;
            }
        }

        public void EndShieldPresentation()
        {
            parrySeconds = 0;
            lastShieldCapacity = 0;
            if (bodyShield) SkillController.FreePrepared(bodyShield.gameObject);
            bodyShield = null;
            SkillController.FreePrepared(buffObject);
            buffObject = null;
        }

        internal void SetBuffObjectForTest(GameObject instance) => buffObject = instance;

        void CreateBuffVisual(double now)
        {
            if (!owner) return;
            if (!bodyShield && activeBodyPrefab)
                bodyShield = UnityEngine.Object.Instantiate(activeBodyPrefab, owner.transform);

            if (buffObject || !activeShieldPrefab) return;
            buffObject = UnityEngine.Object.Instantiate(activeShieldPrefab);
            buffObject.name = "自身加持_青纹护腕";
            SkillController.DisableVisualColliders(buffObject);
            UpdateBuffVisual(now);
        }

        internal void UpdateBuffVisual(double now)
        {
            if (!owner) return;
            if (bodyShield && owner.head)
            {
                var eye = owner.head.position;
                float height = owner.playerRoot ? Mathf.Clamp(eye.y - owner.playerRoot.position.y, .65f, 2.2f) : 1.65f;
                bodyShield.transform.position = eye - Vector3.up * (height * .5f - .10f);
                bodyShield.transform.rotation = Quaternion.identity;
                bodyShield.transform.localScale = activeBodyPrefab.transform.localScale * Mathf.Max(1.75f, height + .45f);
                shieldProperties.SetFloat(ShieldPulseId, Mathf.Clamp01(1 - (float)(now - bodyPulseAt) / .45f));
                bodyShield.SetPropertyBlock(shieldProperties);
            }
            if (!buffObject && shieldPulse?.IsPlaying != true) return;
            bool tracked = owner.TryGetLeftWristForVisual(out Pose wrist);
            if (buffObject)
            {
                buffObject.SetActive(tracked);
                if (tracked) buffObject.transform.SetPositionAndRotation(wrist.position, wrist.rotation);
            }
            shieldPulse?.UpdatePose(now, tracked, wrist, owner.head);
        }

        void PlayShieldPulse(ShieldPulseKind kind, float strength, double now)
        {
            if (!owner) return;
            try
            {
                bodyPulseAt = now;
                if (shieldPulse == null && activeWristPulsePrefab)
                    shieldPulse = ShieldWristPulse.Create(owner.gameObject, activeWristPulsePrefab);
                shieldPulse?.Play(kind, strength, now);
                UpdateBuffVisual(now);
            }
            catch (Exception error)
            {
                Debug.LogWarning("护盾瞬态反馈失败：" + error.Message, owner);
            }
        }
    }
}
