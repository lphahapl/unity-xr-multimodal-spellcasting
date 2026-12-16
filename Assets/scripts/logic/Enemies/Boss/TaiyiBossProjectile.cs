using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.TimeScale;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Enemies
{
    public enum TaiyiProjectileKind
    {
        [InspectorName("常态技2·低速平扫波（举盾无伤格挡）")] SweepWave = 0,
        [InspectorName("机制技·青铜朱砂巨弹（举盾弹反破衡）")] MechanismOrb = 1
    }

    /// <summary>
    /// 【太仪·负衡偶】首领射弹与低速平扫波：
    /// 复用 CombatDamageReceiver.HasFireCoreParry 判定护盾格挡/弹反；完整支持 ITimeScalable 局部时间缩放。
    /// </summary>
    public sealed class TaiyiBossProjectile : MonoBehaviour, ITimeScalable
    {
        [Header("一、基础碰撞配置")]
        [InspectorName("碰撞掩码")] public LayerMask collisionMask = Physics.DefaultRaycastLayers;

        [Header("二、MasterMagicFX 与动态视觉组件（可选）")]
        [InspectorName("常态发射特效根")] public GameObject outgoingVfxRoot;
        [InspectorName("弹反折返特效根")] public GameObject parryReturnVfxRoot;
        [InspectorName("旋转青铜骨架根")] public Transform spinVisualRoot;
        [InspectorName("点光源")] public Light glowLight;
        [InspectorName("拖尾渲染器")] public TrailRenderer trailRenderer;
        [InspectorName("命中爆散预制体 (PlayMode)")] public GameObject hitBurstPrefab;
        [InspectorName("弹反爆散预制体 (PlayMode)")] public GameObject parryBurstPrefab;

        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly List<CombatDamageReceiver> receivers = new();

        TaiyiBossController owner;
        TaiyiProjectileKind kind;
        string attackId;
        float damage;
        float speed;
        float remainingDistance;
        float radius;
        Vector3 returnTargetPoint;
        CombatDamageReceiver parryingPlayer;
        bool returning;
        bool finished;
        TaiyiSweepAudio sweepAudio;
        Action<TaiyiBossProjectile, bool> onSettled;

        public TaiyiBossController Owner => owner;
        public bool IsReturning => returning;
        public bool IsFinished => finished;
        public TaiyiProjectileKind Kind => kind;

        public TimeScaleTargetMask TimeTargetCategory => TimeScaleTargetMask.Boss | TimeScaleTargetMask.Projectile;
        public float TimeFix { get; private set; } = 1f;
        public TimeScaleCategory ActiveTimeCategory { get; private set; } = TimeScaleCategory.None;
        public object ActiveTimeSource { get; private set; }

        void OnEnable() => RegisterToTimeManager();
        void OnDisable()
        {
            StopSweepAudio();
            UnregisterFromTimeManager();
        }

        void StopSweepAudio()
        {
            sweepAudio?.Stop();
            sweepAudio = null;
        }

        public void RegisterToTimeManager()
        {
            if (TimeManager.Instance is { } tm)
                tm.Register(this);
        }

        public void UnregisterFromTimeManager()
        {
            if (TimeManager.HasInstance)
                TimeManager.Instance.Unregister(this);
            else
                ApplyTimeScale(TimeScaleSnapshot.Normal);
        }

        public void ApplyTimeScale(in TimeScaleSnapshot snapshot)
        {
            TimeFix = Mathf.Max(0f, snapshot.Scale);
            ActiveTimeCategory = snapshot.Category;
            ActiveTimeSource = snapshot.Source;
            sweepAudio?.SetScale(TimeFix);
        }

        public void Launch(
            TaiyiBossController boss,
            TaiyiProjectileKind projectileKind,
            string id,
            Vector3 direction,
            float moveSpeed,
            float maxDistance,
            float hitDamage,
            float hitRadius,
            Vector3 bossReturnAnchor,
            Action<TaiyiBossProjectile, bool> settledCallback = null)
        {
            StopSweepAudio();
            owner = boss;
            kind = projectileKind;
            attackId = string.IsNullOrWhiteSpace(id) ? "taiyi:proj" : id;
            speed = Mathf.Max(0.5f, moveSpeed);
            remainingDistance = Mathf.Max(0.5f, maxDistance);
            damage = Mathf.Max(0f, hitDamage);
            radius = Mathf.Max(0.08f, hitRadius);
            returnTargetPoint = bossReturnAnchor;
            onSettled = settledCallback;
            returning = false;
            finished = false;
            if (outgoingVfxRoot) outgoingVfxRoot.SetActive(true);
            if (parryReturnVfxRoot) parryReturnVfxRoot.SetActive(false);
            if (direction.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            if (Application.isPlaying && isActiveAndEnabled && kind == TaiyiProjectileKind.SweepWave && boss && boss.profile)
                sweepAudio = new TaiyiSweepAudio(transform, boss.profile, TimeFix);
        }

        /// <summary>外部测试或护盾直接触发弹反（等价于玩家举【衡印】挡回）。</summary>
        public bool TryParryBack(CombatDamageReceiver player = null)
        {
            if (finished || returning) return false;
            if (kind == TaiyiProjectileKind.SweepWave)
            {
                if (player && owner && owner.isActiveAndEnabled && sweepAudio != null && owner.BeginSweepContact(sweepAudio, guarded: true))
                    sweepAudio = null;
                player?.PresentFireCoreParry();
                Settle(parriedHitBoss: false);
                return true;
            }

            Vector3 back = (owner ? owner.WeakPointWorldPosition : returnTargetPoint) - transform.position;
            if (back.sqrMagnitude <= 0.0001f)
                back = -transform.forward;

            returning = true;
            parryingPlayer = player;
            transform.rotation = Quaternion.LookRotation(back.normalized, Vector3.up);
            remainingDistance = back.magnitude + radius + 2.5f;
            speed = Mathf.Max(speed * 1.45f, 10f);
            if (owner) owner.AllowReturnFlight(this, remainingDistance / speed);
            if (outgoingVfxRoot) outgoingVfxRoot.SetActive(false);
            if (parryReturnVfxRoot) parryReturnVfxRoot.SetActive(true);
            if (glowLight) glowLight.color = new Color(0.28f, 0.94f, 1.0f);
            if (trailRenderer)
            {
                trailRenderer.Clear();
                var g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(0.32f, 0.96f, 1.0f), 0f), new GradientColorKey(new Color(0.16f, 0.48f, 0.95f), 1f) },
                    new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
                trailRenderer.colorGradient = g;
            }
            SpawnOneShotBurst(parryBurstPrefab, transform.position);
            player?.PresentFireCoreParry();
            return true;
        }

        void Update() => Advance(Time.deltaTime * TimeFix);

        public void Advance(float deltaTime)
        {
            if (finished || deltaTime <= 0f) return;
            if (spinVisualRoot)
            {
                float spinRate = kind == TaiyiProjectileKind.MechanismOrb ? 240f : 0f;
                if (spinRate > 0f) spinVisualRoot.Rotate(new Vector3(0.45f, 1f, 0.25f) * (spinRate * deltaTime), Space.Self);
            }
            if (!Application.isPlaying)
                SimulateChildParticles(deltaTime);
            if (!owner || owner.IsConcluded)
            {
                Settle(parriedHitBoss: false);
                return;
            }

            Vector3 start = transform.position;
            Vector3 dir = transform.forward;
            float step = Mathf.Min(remainingDistance, speed * deltaTime);

            if (returning)
            {
                Vector3 toBoss = owner.WeakPointWorldPosition - start;
                float distToBoss = toBoss.magnitude;
                if (distToBoss <= step + radius + 0.9f)
                {
                    transform.position = owner.WeakPointWorldPosition;
                    owner.OnMechanismProjectileParriedBack(this, parryingPlayer ? parryingPlayer.HitTransform : null);
                    Settle(parriedHitBoss: true);
                    return;
                }
                dir = toBoss / Mathf.Max(0.0001f, distToBoss);
                transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                transform.position = start + dir * step;
                remainingDistance -= step;
                if (remainingDistance <= 0.0001f)
                    Settle(parriedHitBoss: false);
                return;
            }

            // 1. 检测玩家 CombatDamageReceiver（兼容无 Body Collider 的 XR Rig）
            CombatDamageReceiver.CopyActive(receivers);
            float nearestPlayer = float.PositiveInfinity;
            CombatDamageReceiver hitReceiver = null;
            for (int i = 0; i < receivers.Count; i++)
            {
                var r = receivers[i];
                if (!r || !r.CanReceiveDamage) continue;
                Vector3 target = ResolvePlayerTargetPoint(r);
                float checkRadius = radius + 0.25f;
                if (r.HasFireCoreParry)
                {
                    float height = Mathf.Clamp(r.HitPosition.y - r.NavigationPosition.y, 0.65f, 2.2f);
                    target = r.HitPosition - Vector3.up * (height * 0.5f - 0.10f);
                    checkRadius = radius + Mathf.Max(0.95f, height * 0.5f + 0.25f);
                }
                Vector3 offset = target - start;
                float along = Vector3.Dot(offset, dir);
                float disc = checkRadius * checkRadius - (offset - dir * along).sqrMagnitude;
                if (disc < 0f) continue;
                float reach = Mathf.Sqrt(disc);
                float contact = Mathf.Max(0f, along - reach);
                if (along + reach < 0f || contact > step || contact >= nearestPlayer) continue;
                nearestPlayer = contact;
                hitReceiver = r;
            }

            // 2. 检测场景障碍（SweepWave 宽幅但贴地 0.9m 飞行，墙体检测半径收紧防误撞平坦地面）
            float wallCastRadius = kind == TaiyiProjectileKind.SweepWave
                ? Mathf.Min(0.30f, radius * 0.30f)
                : Mathf.Min(0.28f, radius * 0.60f);
            float nearestWall = float.PositiveInfinity;
            int count = Physics.SphereCastNonAlloc(start, wallCastRadius, dir, hits, step, collisionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (!h.collider || h.collider.transform.IsChildOf(owner.transform)) continue;
                if (CombatDamageReceiver.FromCollider(h.collider) != null) continue;
                if (h.distance < nearestWall) nearestWall = h.distance;
            }

            if (hitReceiver && nearestPlayer <= nearestWall)
            {
                transform.position = start + dir * nearestPlayer;
                if (hitReceiver.HasFireCoreParry)
                {
                    TryParryBack(hitReceiver);
                    return;
                }
                DeliverDamage(hitReceiver);
                Settle(parriedHitBoss: false);
                return;
            }

            if (nearestWall <= step)
            {
                transform.position = start + dir * nearestWall;
                Settle(parriedHitBoss: false);
                return;
            }

            transform.position = start + dir * step;
            remainingDistance -= step;
            if (remainingDistance <= 0.0001f)
                Settle(parriedHitBoss: false);
        }

        Vector3 ResolvePlayerTargetPoint(CombatDamageReceiver receiver)
        {
            Vector3 hitPos = receiver.HitPosition;
            float height = Mathf.Clamp(hitPos.y - receiver.NavigationPosition.y, 0.50f, 2.20f);
            if (kind == TaiyiProjectileKind.SweepWave)
                return new Vector3(hitPos.x, receiver.NavigationPosition.y + Mathf.Min(height * 0.65f, 1.15f), hitPos.z);

            // MechanismOrb 瞄准玩家胸口高度（对头显 1.65m 约落于 1.37m，对测试桩 1.4m 约落于 1.18m）
            return hitPos - Vector3.up * Mathf.Clamp(height * 0.16f, 0f, 0.28f);
        }

        bool TryPlaySweepHit()
        {
            if (!this || finished || !owner || !owner.isActiveAndEnabled || !owner.profile || !owner.profile.sweepHitClip)
                return false;
            // 音效静音同样占用本次受击声，避免回退到通用音效。
            if (UI.GameSettingsService.SfxGain <= 0f || owner.profile.sweepAudioVolume <= 0f) return true;
            if (sweepAudio == null || !owner.BeginSweepContact(sweepAudio, guarded: false)) return false;
            sweepAudio = null;
            return true;
        }

        void DeliverDamage(CombatDamageReceiver receiver)
        {
            if (!receiver || !receiver.CanReceiveDamage) return;
            var hit = new EnemyAttackHit(owner ? owner.Entity : null, receiver, attackId, (int)kind, damage, transform.position,
                kind == TaiyiProjectileKind.SweepWave ? TryPlaySweepHit : null);
            try
            {
                if (receiver.TryReceiveDamage(hit))
                    EventCenter.Publish(EnemyEvents.DamageAccepted, hit);
            }
            catch (Exception error)
            {
                Debug.LogWarning("太仪射弹命中回调异常：" + error, receiver);
            }
        }

        // 取消不算命中，也不允许旧弹体的结算回调切换新一轮的阶段。
        internal void CancelFlight()
        {
            if (finished) return;
            onSettled = null;
            Settle(false);
        }

        void Settle(bool parriedHitBoss)
        {
            if (finished) return;
            finished = true;
            StopSweepAudio();
            var cb = onSettled;
            onSettled = null;
            SpawnOneShotBurst(parriedHitBoss && parryBurstPrefab ? parryBurstPrefab : hitBurstPrefab, transform.position);
            cb?.Invoke(this, parriedHitBoss);
            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
        }

        void SpawnOneShotBurst(GameObject prefab, Vector3 worldPos)
        {
            if (!Application.isPlaying || !prefab) return;
            var fx = Instantiate(prefab, worldPos, transform.rotation);
            SceneManager.MoveGameObjectToScene(fx, gameObject.scene);
            Destroy(fx, 3.0f);
        }

        void SimulateChildParticles(float dt)
        {
            if (dt <= 0f) return;
            GameObject activeRoot = returning && parryReturnVfxRoot ? parryReturnVfxRoot : outgoingVfxRoot;
            if (!activeRoot || !activeRoot.activeInHierarchy) return;
            var systems = activeRoot.GetComponentsInChildren<ParticleSystem>(false);
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i]) systems[i].Simulate(dt, false, false, false);
            }
        }
    }
}
