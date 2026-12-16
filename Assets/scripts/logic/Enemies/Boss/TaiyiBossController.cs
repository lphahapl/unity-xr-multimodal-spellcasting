using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.TimeScale;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Enemies
{
    public enum TaiyiBossPhase
    {
        [InspectorName("待命休眠")] Dormant = 0,
        [InspectorName("常态·喘息")] NormalBreathe = 1,
        [InspectorName("常态技1·单侧秤盘重砸")] NormalSlam = 2,
        [InspectorName("常态技2·低速平扫波")] NormalSweep = 3,
        [InspectorName("机制阶段1·弱点蓄力")] MechanicCharge = 4,
        [InspectorName("机制阶段2·发射射弹")] MechanicProjectile = 5,
        [InspectorName("破衡短硬直")] BreakStunned = 6,
        [InspectorName("考场大衡压制·20秒瘫痪")] SuppressedParalyzed = 7,
        [InspectorName("常规击杀")] Defeated = 8,
        [InspectorName("封印符终结")] Sealed = 9
    }

    /// <summary>
    /// 第二章首领【太仪·负衡偶】运行时主控：
    /// - 继承 ChapterFlowObject 统一流程节点与世界事件广播；
    /// - 实现 IEnemyHitResponse 复用 EnemyObj / EnemyHitZone / SkillHitTarget 全套玩家法术受击通道；
    /// - 实现 ITimeScalable 接入 TimeManager 0.1x 心境时间缩放；
    /// - 按 V4 的 13 个 Generic 状态驱动，链条与双盘只由动画采样。
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(EnemyObj))]
    public sealed class TaiyiBossController : ChapterFlowObject, ITimeScalable, IEnemyHitResponse
    {
        [Header("三、首领配置与考场关联")]
        [InspectorName("首领战斗配置资产")] public TaiyiBossProfile profile;
        [InspectorName("关联考场总控（可选）")] public TaiyiBossArenaController arenaController;
        [InspectorName("玩家锁定目标（空则自动发现）")] public Transform target;
        [InspectorName("常规击杀流程节点（空则用基类完成节点）")] public FlowNodeSO defeatedFlowNode;
        [InspectorName("封印符终结流程节点（空则用基类完成节点）")] public FlowNodeSO sealedFlowNode;

        [Header("四、实体与骨骼锚点")]
        [InspectorName("动画控制器")] public Animator animator;
        [InspectorName("烘焙机构测量")] public TaiyiBalanceMechanismRig mechanismRig;
        [InspectorName("胸口朱砂弱点区（EnemyHitZone）")] public EnemyHitZone chestWeakPointZone;
        [InspectorName("胸口朱砂弱点发光渲染器")] public Renderer chestCoreRenderer;
        [InspectorName("右侧射弹发射口（空则自动估算）")] public Transform projectileMuzzle;
        [InspectorName("单侧秤盘重砸地面预警带（可选）")] public GameObject slamTelegraphObject;
        [InspectorName("机制技·青铜朱砂巨弹预制体")] public TaiyiBossProjectile mechanismProjectilePrefab;
        [InspectorName("常态技2·低速平扫波预制体")] public TaiyiBossProjectile sweepWavePrefab;
        [InspectorName("通用备用射弹预制体（兼容旧配置）")] public TaiyiBossProjectile projectilePrefab;
        [InspectorName("首领特效预警控制器（可选）")] public TaiyiBossVfxController vfxController;

        static readonly int HashAttack1 = Animator.StringToHash("Attack1");
        static readonly int HashAttack2 = Animator.StringToHash("Attack2");
        static readonly int HashAttack3 = Animator.StringToHash("Attack3");
        static readonly int HashAttack4 = Animator.StringToHash("Attack4");
        static readonly int HashHit = Animator.StringToHash("Hit");
        static readonly int HashEnterStun = Animator.StringToHash("EnterStun");
        static readonly int HashEnterParalyze = Animator.StringToHash("EnterParalyze");
        static readonly int HashDieStanding = Animator.StringToHash("DieStanding");
        static readonly int HashDieParalyzed = Animator.StringToHash("DieParalyzed");
        static readonly int HashStunned = Animator.StringToHash("Stunned");
        static readonly int HashParalyzed = Animator.StringToHash("Paralyzed");
        static readonly int HashDead = Animator.StringToHash("Dead");
        static readonly int HashFromKneel = Animator.StringToHash("FromKneel");
        static readonly int HashIdleState = Animator.StringToHash("Base Layer.Idle");
        static readonly int HashStunEnterState = Animator.StringToHash("Base Layer.StunEnter");
        static readonly int HashStunHoldState = Animator.StringToHash("Base Layer.StunHold");

        readonly List<CombatDamageReceiver> receivers = new();
        PlaybackSpeedTracker animatorSpeedTracker;

        EnemyObj entity;
        TaiyiBossProfile runtimeProfile;
        TaiyiBossProjectile activeMechanismProjectile;
        readonly List<TaiyiBossProjectile> activeWaves = new(2);
        MaterialPropertyBlock coreBlock;

        Vector3 homeForward = Vector3.forward;
        bool homeForwardCaptured;
        int normalCycleStep; // 0 -> Slam, 1 -> Sweep, 2 -> MechanicCharge
        float phaseTimer;
        bool slamImpactDelivered;
        bool slamFxPending;
        readonly HashSet<CombatDamageReceiver> slamContacts = new();
        float slamTravelSeconds, slamFront;
        string slamId;
        bool sweepWaveLaunched;
        bool sweepReleasePending;
        Vector3 sweepOrigin, sweepDirection, orbTarget;
        bool mechanismProjectileLaunched;
        bool releasePending;
        bool deferRelease;
        float mechanicShootElapsed;
        bool handlingParryReturn;
        float mechanicWeakDamageAccumulated;
        int seatedWeightCount;
        bool suppressedOnce;
        int attackSequence;
        float bossClock;
        float lastHitReactClock = -10f;

        public EnemyObj Entity => entity;
        public TaiyiBossPhase Phase { get; private set; } = TaiyiBossPhase.Dormant;
        public int SeatedWeightCount => seatedWeightCount;
        public float CurrentDamageReduction => Profile.GetBalanceDamageReduction(seatedWeightCount);
        public bool IsWeakPointExposed =>
            Phase == TaiyiBossPhase.MechanicCharge ||
            Phase == TaiyiBossPhase.MechanicProjectile ||
            Phase == TaiyiBossPhase.SuppressedParalyzed;
        public bool IsParalyzedForSeal => Phase == TaiyiBossPhase.SuppressedParalyzed;
        public bool IsConcluded => Phase == TaiyiBossPhase.Defeated || Phase == TaiyiBossPhase.Sealed;
        public bool CanReceiveHit => isActiveAndEnabled && !IsConcluded && entity && entity.Combat != null && !entity.Combat.Dead;
        public float PhaseRemainingSeconds => Mathf.Max(0f, phaseTimer);
        // A 版整带瞬击，B 版使用同一个进度驱动裂纹和判伤。负值表示无移动前沿。
        internal float SlamFront01 => slamTravelSeconds > 0f && slamImpactDelivered ? slamFront : -1f;
        internal float SlamAfterglow => Phase == TaiyiBossPhase.NormalSlam && slamImpactDelivered
            ? Mathf.Clamp01((phaseTimer - Profile.slamRecoverySeconds + slamTravelSeconds) / Mathf.Max(0.001f, Profile.slamActiveSeconds))
            : 0f;
        public float SlamWindupProgress
        {
            get
            {
                if (Phase != TaiyiBossPhase.NormalSlam) return 0f;
                float total = Profile.slamWindupSeconds + Profile.slamActiveSeconds + Profile.slamRecoverySeconds;
                return Mathf.Clamp01((total - phaseTimer) / Mathf.Max(0.05f, Profile.slamWindupSeconds));
            }
        }
        public float SweepWindupProgress
        {
            get
            {
                if (Phase != TaiyiBossPhase.NormalSweep) return 0f;
                float total = Profile.sweepWindupSeconds + Profile.sweepRecoverySeconds;
                return Mathf.Clamp01((total - phaseTimer) / Mathf.Max(0.05f, Profile.sweepWindupSeconds));
            }
        }
        public float ChargeProgress
        {
            get
            {
                if (Phase != TaiyiBossPhase.MechanicCharge) return 0f;
                return Mathf.Clamp01(1f - phaseTimer / Mathf.Max(0.05f, Profile.chargeDurationSeconds));
            }
        }
        public float ShootWindupProgress
        {
            get
            {
                if (Phase != TaiyiBossPhase.MechanicProjectile) return 0f;
                return Mathf.Clamp01(mechanicShootElapsed / Mathf.Max(0.05f, Profile.shootReleaseSeconds));
            }
        }
        public TaiyiBossProjectile ActiveMechanismProjectile => activeMechanismProjectile;
        public Vector3 WeakPointWorldPosition => chestWeakPointZone
            ? chestWeakPointZone.transform.position
            : transform.position + Vector3.up * 2.75f + transform.forward * 0.55f;

        public TimeScaleTargetMask TimeTargetCategory => TimeScaleTargetMask.Boss | TimeScaleTargetMask.Enemy;
        public float TimeFix { get; private set; } = 1f;
        public TimeScaleCategory ActiveTimeCategory { get; private set; } = TimeScaleCategory.None;
        public object ActiveTimeSource { get; private set; }

        public event Action<TaiyiBossPhase, TaiyiBossPhase> PhaseChanged;
        public event Action<TaiyiBossController, string> BalanceBroken;
        public event Action<TaiyiBossController, bool> BossConcluded; // bool = sealedByGlyph

        TaiyiBossProfile Profile
        {
            get
            {
                if (profile) return profile;
                if (!runtimeProfile) runtimeProfile = ScriptableObject.CreateInstance<TaiyiBossProfile>();
                return runtimeProfile;
            }
        }

        void Awake()
        {
            EnsureInitialized();
        }

        void OnEnable()
        {
            EnsureInitialized();
            RegisterToTimeManager();
        }

        void OnDisable()
        {
            UnregisterFromTimeManager();
            CancelFlights();
            SetSlamTelegraphActive(false);
        }

        void OnDestroy()
        {
            if (runtimeProfile)
            {
                if (Application.isPlaying) Destroy(runtimeProfile);
                else DestroyImmediate(runtimeProfile);
            }
        }

        public void EnsureInitialized()
        {
            if (!entity) entity = GetComponent<EnemyObj>();
            if (!animator) animator = GetComponentInChildren<Animator>();
            if (!mechanismRig) mechanismRig = GetComponent<TaiyiBalanceMechanismRig>();
            if (!vfxController) vfxController = GetComponent<TaiyiBossVfxController>();
            if (vfxController && !vfxController.boss) vfxController.boss = this;
            if (!homeForwardCaptured)
            {
                Vector3 fwd = transform.forward;
                fwd.y = 0f;
                homeForward = fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
                homeForwardCaptured = true;
            }

            if (entity)
            {
                entity.Initialize();
                if (!entity.CombatDefinition)
                {
                    var combatDef = ScriptableObject.CreateInstance<EnemyCombatDefinition>();
                    combatDef.maxHealth = Profile.maxHealth;
                    combatDef.maxPoise = Profile.maxPoise;
                    entity.CombatDefinition = combatDef;
                }
                if (entity.Combat == null)
                    entity.ResetCombat();
                entity.HitResponse = this;
                entity.DamageModifier = EvaluateIncomingDamage;
            }

            RefreshWeakPointVisuals();
        }

        public void RegisterToTimeManager()
        {
            if (TimeManager.Instance is { } tm)
                tm.Register(this);
        }

        public void UnregisterFromTimeManager()
        {
            if (TimeManager.HasInstance && TimeManager.Instance is { } tm && tm)
                tm.Unregister(this);
            else
                ApplyTimeScale(TimeScaleSnapshot.Normal);
        }

        public void ApplyTimeScale(in TimeScaleSnapshot snapshot)
        {
            TimeFix = Mathf.Max(0f, snapshot.Scale);
            ActiveTimeCategory = snapshot.Category;
            ActiveTimeSource = snapshot.Source;
            if (!animator) animator = GetComponentInChildren<Animator>();
            if (animator)
                animator.speed = animatorSpeedTracker.Adjust(animator.speed, TimeFix);
        }

        /// <summary>开始首领战（可由考场入口触发或自动距离感应触发）。</summary>
        public void StartEncounter(Transform playerTarget = null)
        {
            EnsureInitialized();
            if (IsConcluded) return;
            if (playerTarget) target = playerTarget;
            if (Phase == TaiyiBossPhase.Dormant)
            {
                normalCycleStep = 0;
                EnterPhase(TaiyiBossPhase.NormalBreathe, Mathf.Min(1.2f, Profile.breatheSeconds));
            }
        }

        public void ResetEncounter()
        {
            EnsureInitialized();
            seatedWeightCount = 0;
            suppressedOnce = false;
            normalCycleStep = 0;
            mechanicWeakDamageAccumulated = 0f;
            mechanismProjectileLaunched = false;
            mechanicShootElapsed = 0f;
            handlingParryReturn = false;
            CancelFlights();
            bossClock = 0f;
            lastHitReactClock = -10f;
            entity.ResetCombat();
            releasePending = false;
            sweepReleasePending = false;
            if (animator)
            {
                ResetAllTriggers();
                animator.SetBool(HashStunned, false);
                animator.SetBool(HashParalyzed, false);
                animator.SetBool(HashDead, false);
                animator.SetBool(HashFromKneel, false);
                if (animator.isActiveAndEnabled && animator.runtimeAnimatorController && animator.HasState(0, HashIdleState))
                    animator.Play(HashIdleState, 0, 0f);
            }
            SetSlamTelegraphActive(false);
            EnterPhase(TaiyiBossPhase.Dormant, 0f);
            vfxController?.ResetVfx();
        }

        /// <summary>由考场总控调用：更新已归位砝码数量并同步平衡态减伤。</summary>
        public void SetSeatedWeightCount(int count)
        {
            seatedWeightCount = Mathf.Clamp(count, 0, Profile.totalRequiredWeights);
        }

        /// <summary>3 枚砝码齐备：触发考场大衡压制（血量 ≤30%，20 秒彻底瘫痪，开放【封印符】终结）。</summary>
        public void TriggerGreatBalanceSuppression()
        {
            EnsureInitialized();
            if (IsConcluded || suppressedOnce) return;
            seatedWeightCount = Profile.totalRequiredWeights;
            suppressedOnce = true;
            CancelFlights();

            float capHp = entity.Combat.MaxHealth * Profile.suppressHealthCapRatio;
            entity.ClampHealthTo(capHp, "taiyi:great_balance_suppress");
            EnterPhase(TaiyiBossPhase.SuppressedParalyzed, Profile.suppressParalyzeSeconds);
        }

        /// <summary>由【封印符】成符后调用：若处于 20s 瘫痪窗内直接一击封印 Boss。</summary>
        public bool ExecuteSealFinisher(Transform caster = null)
        {
            EnsureInitialized();
            if (IsConcluded) return false;
            if (Phase != TaiyiBossPhase.SuppressedParalyzed) return false;

            if (!entity.ForceKill("taiyi:seal_glyph_finisher", caster)) return false;
            ConcludeBoss(sealedByGlyph: true);
            return true;
        }

        /// <summary>由机制射弹弹反命中 Boss 时回调：立即打破平衡掉落 1 枚砝码并结算反伤。</summary>
        internal void OnMechanismProjectileParriedBack(TaiyiBossProjectile projectile, Transform attacker)
        {
            // 上一次交战或已经被打断的弹体不可回写下一次蓄力。
            if (Phase != TaiyiBossPhase.MechanicProjectile || !projectile || activeMechanismProjectile != projectile) return;
            activeMechanismProjectile = null;

            string hitId = $"taiyi:parry:{++attackSequence}";
            handlingParryReturn = true;
            try
            {
                entity.ReceiveHit(hitId, Profile.parryReturnDamage, 100f, chestWeakPointZone, attacker);
            }
            finally
            {
                handlingParryReturn = false;
            }
            if (!IsConcluded && (Phase == TaiyiBossPhase.MechanicProjectile || Phase == TaiyiBossPhase.MechanicCharge))
                TriggerBalanceBreak("parry_return");
        }

        float EvaluateIncomingDamage(float rawDamage, EnemyHitZone zone)
        {
            if (rawDamage <= 0f) return 0f;
            bool hitWeak = zone && zone.isWeakPoint;

            // 瘫痪期间全身易伤，不享受平衡减伤
            if (Phase == TaiyiBossPhase.SuppressedParalyzed)
                return rawDamage * Profile.paralyzedDamageMultiplier * (hitWeak ? Profile.exposedWeakPointMultiplier : 1f);

            // 机制蓄力/射弹期命中敞开弱点：无视平衡减伤并享弱点倍率
            if (hitWeak && IsWeakPointExposed)
                return rawDamage * Profile.exposedWeakPointMultiplier;

            // 常态/其他情况：保留高自由度非无敌，按已归位砝码数递减平衡减伤（50% -> 30% -> 15% -> 0%）
            float mitigation = suppressedOnce ? 0f : Profile.GetBalanceDamageReduction(seatedWeightCount);
            return rawDamage * Mathf.Clamp01(1f - mitigation);
        }

        void IEnemyHitResponse.RespondToHit(EnemyVitalsNotice hit, bool newlyBroken, int revision, float staggerSeconds)
        {
            if (IsConcluded) return;
            if (hit.Dead)
            {
                ConcludeBoss(sealedByGlyph: false);
                return;
            }

            if (!handlingParryReturn && (Phase == TaiyiBossPhase.MechanicCharge || Phase == TaiyiBossPhase.MechanicProjectile))
            {
                if (hit.WeakPoint)
                {
                    var weakHitPos = hit.HitZone ? hit.HitZone.transform.position : transform.position + Vector3.up * 2.2f;
                    vfxController?.OnWeakPointHit(weakHitPos);
                    mechanicWeakDamageAccumulated += hit.HealthDamage;
                    if (mechanicWeakDamageAccumulated >= Profile.chargeInterruptDamageThreshold)
                    {
                        TriggerBalanceBreak("weakpoint_interrupt");
                        return;
                    }
                }
            }

            // 受击片长 26/30 秒。仅允许在空闲且来得及播完时进入，避免打断起身或延迟下一次预警。
            if (animator && animator.isActiveAndEnabled && animator.runtimeAnimatorController &&
                Phase == TaiyiBossPhase.NormalBreathe && phaseTimer >= 1f && bossClock - lastHitReactClock >= 1.10f &&
                !animator.IsInTransition(0) && animator.GetCurrentAnimatorStateInfo(0).fullPathHash == HashIdleState)
            {
                lastHitReactClock = bossClock;
                ResetAllTriggers();
                animator.SetTrigger(HashHit);
            }
        }

        void TriggerBalanceBreak(string reason)
        {
            if (IsConcluded) return;
            CancelFlights();
            mechanismProjectileLaunched = false;
            mechanicShootElapsed = 0f;
            mechanicWeakDamageAccumulated = 0f;
            // 先提交状态，再通知。回调可立即触发三砝码压制或终结，不得在回调后把角色拉回硬直。
            EnterPhase(TaiyiBossPhase.BreakStunned, Profile.breakStunSeconds);
            if (Phase != TaiyiBossPhase.BreakStunned) return;
            vfxController?.OnBalanceBroken();
            BalanceBroken?.Invoke(this, reason);
            if (Phase == TaiyiBossPhase.BreakStunned)
                arenaController?.OnBossBalanceBroken(this, reason);
        }

        void ConcludeBoss(bool sealedByGlyph)
        {
            if (IsConcluded) return;
            CancelFlights();
            mechanismProjectileLaunched = false;
            SetSlamTelegraphActive(false);
            EnterPhase(sealedByGlyph ? TaiyiBossPhase.Sealed : TaiyiBossPhase.Defeated, 0f);
            if (!IsConcluded) return;

            var node = sealedByGlyph
                ? (sealedFlowNode ? sealedFlowNode : completionFlowNode)
                : (defeatedFlowNode ? defeatedFlowNode : completionFlowNode);
            string verb = sealedByGlyph ? Profile.bossSealedVerb : Profile.bossDefeatedVerb;
            vfxController?.OnBossConcluded(sealedByGlyph);
            CommitFlowNotification(defaultPlayer, node, verb, publishEvenWithoutNode: true);
            BossConcluded?.Invoke(this, sealedByGlyph);
        }

        // Animator.speed 已乘 TimeFix。手动录制时 Animator.Update 必须用未乘倍率的帧长。
        void Update()
        {
            if (sweepTail != null && !sweepTail.TickContact()) StopSweepTail();
            TickBoss(Time.deltaTime * TimeFix, deferAnimatedRelease: true);
        }
        void LateUpdate() => FlushAnimatedRelease();

        /// <summary>纯逻辑步进，不依赖 Animator 和 LateUpdate。</summary>
        public void TickBoss(float dt) => TickBoss(dt, deferAnimatedRelease: false);

        /// <summary>手动动画步进时传 true，并在 Animator.Update 后调用 FlushAnimatedRelease。</summary>
        public void TickBoss(float dt, bool deferAnimatedRelease)
        {
            if (dt <= 0f || IsConcluded) return;
            deferRelease = deferAnimatedRelease;
            bossClock += dt;
            EnsureInitialized();
            ResolveTargetIfNeeded();

            if (Phase == TaiyiBossPhase.Dormant)
            {
                if (target && Vector3.Distance(transform.position, target.position) <= Profile.engageDistance)
                    StartEncounter(target);
                return;
            }

            // 预警亮起后不再追转，玩家可以沿预警边缘避开。
            if (Phase == TaiyiBossPhase.NormalBreathe || Phase == TaiyiBossPhase.MechanicCharge)
                FaceTargetWithinFrontalSector(dt);

            switch (Phase)
            {
                case TaiyiBossPhase.NormalBreathe:
                    phaseTimer -= dt;
                    if (phaseTimer <= 0f) AdvanceNormalCycle();
                    break;

                case TaiyiBossPhase.NormalSlam:
                    TickNormalSlam(dt);
                    break;

                case TaiyiBossPhase.NormalSweep:
                    TickNormalSweep(dt);
                    break;

                case TaiyiBossPhase.MechanicCharge:
                    phaseTimer -= dt;
                    if (phaseTimer <= 0f) BeginMechanismShoot();
                    break;

                case TaiyiBossPhase.MechanicProjectile:
                    TickMechanicProjectile(dt);
                    break;

                case TaiyiBossPhase.BreakStunned:
                    phaseTimer -= dt;
                    if (phaseTimer <= 0f)
                        EnterPhase(TaiyiBossPhase.NormalBreathe, Mathf.Max(1.45f, Profile.breatheSeconds * 0.72f));
                    break;

                case TaiyiBossPhase.SuppressedParalyzed:
                    phaseTimer -= dt;
                    if (phaseTimer <= 0f)
                        EnterPhase(TaiyiBossPhase.NormalBreathe, Profile.breatheSeconds);
                    break;
            }
        }

        void AdvanceNormalCycle()
        {
            int step = normalCycleStep % 3;
            normalCycleStep++;
            if (step == 0)
            {
                slamImpactDelivered = false;
                slamFront = 0f;
                slamTravelSeconds = Mathf.Clamp(Profile.slamPropagationSeconds, 0f, Profile.slamRecoverySeconds);
                slamContacts.Clear();
                float total = Profile.slamWindupSeconds + Profile.slamActiveSeconds + Profile.slamRecoverySeconds;
                EnterPhase(TaiyiBossPhase.NormalSlam, total);
                if (Phase == TaiyiBossPhase.NormalSlam) SetSlamTelegraphActive(true);
            }
            else if (step == 1)
            {
                sweepWaveLaunched = false;
                LockSweep();
                float total = Profile.sweepWindupSeconds + Profile.sweepRecoverySeconds;
                EnterPhase(TaiyiBossPhase.NormalSweep, total);
            }
            else
            {
                mechanicWeakDamageAccumulated = 0f;
                EnterPhase(TaiyiBossPhase.MechanicCharge, Profile.chargeDurationSeconds);
            }
        }

        void TickNormalSlam(float dt)
        {
            float total = Profile.slamWindupSeconds + Profile.slamActiveSeconds + Profile.slamRecoverySeconds;
            phaseTimer -= dt;
            float elapsed = total - phaseTimer;
            bool landed = !slamImpactDelivered && elapsed >= Profile.slamWindupSeconds;
            if (landed)
            {
                slamImpactDelivered = true;
                // 只将盘下爆点推迟到 Animator 采样之后，判伤始终由战斗时钟驱动。
                slamId = $"taiyi:slam:{++attackSequence}";
                slamFxPending = deferRelease;
            }
            if (slamImpactDelivered && slamFront < 1f)
            {
                float from = slamFront;
                slamFront = slamTravelSeconds > 0f
                    ? Mathf.Clamp01((elapsed - Profile.slamWindupSeconds) / slamTravelSeconds) : 1f;
                if (landed && !deferRelease)
                    PresentSlamImpact();
                // 扫过两帧之间的完整距离，低帧率下也不会跳过中间的玩家。
                EvaluateSlamStripDamage(from * Profile.slamLength, slamFront * Profile.slamLength);
                if (Phase != TaiyiBossPhase.NormalSlam) return;
            }
            if (slamImpactDelivered && (SlamAfterglow <= 0f || !vfxController || !vfxController.isActiveAndEnabled ||
                !vfxController.slamTelegraphRenderer))
                SetSlamTelegraphActive(false);
            if (phaseTimer <= 0f)
                EnterPhase(TaiyiBossPhase.NormalBreathe, Profile.breatheSeconds);
        }

        void PresentSlamImpact()
        {
            var pan = mechanismRig ? mechanismRig.scalePanLeft : null;
            var point = pan ? pan.position : transform.position + transform.forward * (Profile.slamLength * 0.45f);
            point.y = transform.position.y + 0.06f;
            vfxController?.OnSlamImpact(point);
        }

        void EvaluateSlamStripDamage(float near, float far)
        {
            CombatDamageReceiver.CopyActive(receivers);
            Vector3 origin = transform.position;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);

            for (int i = 0; i < receivers.Count; i++)
            {
                var r = receivers[i];
                if (!r || !r.CanReceiveDamage) continue;
                Vector3 delta = r.NavigationPosition - origin;
                float forwardDist = Vector3.Dot(delta, fwd);
                float lateralDist = Mathf.Abs(Vector3.Dot(delta, right));
                if (forwardDist < near || forwardDist > far || lateralDist > Profile.slamHalfWidth ||
                    !slamContacts.Add(r))
                    continue;
                if (r.HasFireCoreParry)
                {
                    r.PresentFireCoreParry();
                    continue;
                }
                var hit = new EnemyAttackHit(entity, r, slamId, 0, Profile.slamDamage, r.HitPosition);
                if (r.TryReceiveDamage(hit))
                    EventCenter.Publish(EnemyEvents.DamageAccepted, hit);
            }
        }

        void TickNormalSweep(float dt)
        {
            float total = Profile.sweepWindupSeconds + Profile.sweepRecoverySeconds;
            phaseTimer -= dt;
            float elapsed = total - phaseTimer;
            if (!sweepWaveLaunched && elapsed >= Profile.sweepWindupSeconds)
                QueueSweepRelease();
            if (phaseTimer <= 0f)
                EnterPhase(TaiyiBossPhase.NormalBreathe, Profile.breatheSeconds);
        }

        void BeginMechanismShoot()
        {
            mechanismProjectileLaunched = false;
            mechanicShootElapsed = 0f;
            activeMechanismProjectile = null;
            orbTarget = LockOrbTarget();
            float releaseDelay = Mathf.Max(0f, Profile.shootReleaseSeconds);
            float maxFlightWait = (Profile.mechanismProjectileRange / Mathf.Max(0.5f, Profile.mechanismProjectileSpeed)) + 1.5f;
            EnterPhase(TaiyiBossPhase.MechanicProjectile, releaseDelay + maxFlightWait);
            if (Phase == TaiyiBossPhase.MechanicProjectile && releaseDelay <= 0.001f)
                QueueAnimatedRelease();
        }

        void TickMechanicProjectile(float dt)
        {
            phaseTimer -= dt;
            mechanicShootElapsed += dt;

            if (!mechanismProjectileLaunched && mechanicShootElapsed >= Profile.shootReleaseSeconds)
                QueueAnimatedRelease();

            if (mechanismProjectileLaunched && (!activeMechanismProjectile || activeMechanismProjectile.IsFinished))
            {
                EnterPhase(TaiyiBossPhase.NormalBreathe, Profile.breatheSeconds);
                return;
            }

            if (phaseTimer <= 0f)
                EnterPhase(TaiyiBossPhase.NormalBreathe, Profile.breatheSeconds);
        }

        void QueueSweepRelease()
        {
            sweepReleasePending = true;
            if (!deferRelease) FlushAnimatedRelease();
        }

        internal void AllowReturnFlight(TaiyiBossProjectile shot, float seconds)
        {
            if (Phase == TaiyiBossPhase.MechanicProjectile && shot == activeMechanismProjectile)
                phaseTimer = Mathf.Max(phaseTimer, seconds + 0.25f);
        }

        void QueueAnimatedRelease()
        {
            releasePending = true;
            if (!deferRelease) FlushAnimatedRelease();
        }

        /// <summary>V4/V5 的发射点与平扫出波水平源跟随右盘。平扫按起势时右盘投影出波，巨弹使用本帧骨骼位置，打断后取消。</summary>
        public void FlushAnimatedRelease()
        {
            if (slamFxPending)
            {
                slamFxPending = false;
                if (Phase == TaiyiBossPhase.NormalSlam) PresentSlamImpact();
            }
            if (sweepReleasePending)
            {
                sweepReleasePending = false;
                if (Phase == TaiyiBossPhase.NormalSweep && !sweepWaveLaunched)
                {
                    sweepWaveLaunched = true;
                    var wave = SpawnProjectile(TaiyiProjectileKind.SweepWave);
                    activeWaves.Add(wave);
                    vfxController?.OnProjectileLaunched(TaiyiProjectileKind.SweepWave, wave ? wave.transform.position : (projectileMuzzle ? projectileMuzzle.position : transform.position + Vector3.up * 1.2f));
                }
            }
            if (!releasePending) return;
            releasePending = false;
            if (Phase != TaiyiBossPhase.MechanicProjectile || mechanismProjectileLaunched) return;
            mechanismProjectileLaunched = true;
            activeMechanismProjectile = SpawnProjectile(TaiyiProjectileKind.MechanismOrb);
            vfxController?.OnProjectileLaunched(TaiyiProjectileKind.MechanismOrb, activeMechanismProjectile ? activeMechanismProjectile.transform.position : (projectileMuzzle ? projectileMuzzle.position : transform.position + Vector3.up * 2f));
        }

        // 右盘横挥时自身会位移。平扫的地面起点与方向一起冻结，保证整条预警与实弹同线。
        void LockSweep()
        {
            var receiver = ResolveActiveReceiver();
            var aim = receiver ? receiver.NavigationPosition :
                (target ? target.position : transform.position + transform.forward * 8f);
            var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            var offset = projectileMuzzle ? projectileMuzzle.position - transform.position : forward * 1.55f;
            sweepOrigin = transform.position + forward * Mathf.Max(1.45f, Vector3.Dot(offset, forward))
                + right * Mathf.Clamp(Vector3.Dot(offset, right), -1.25f, 1.25f) + Vector3.up * 0.9f;
            var delta = Vector3.ProjectOnPlane(aim - sweepOrigin, Vector3.up);
            sweepDirection = Vector3.Dot(delta, forward) > 0.1f ? delta.normalized : forward;
            vfxController?.AlignAttackLane(sweepOrigin, sweepDirection, Profile.sweepWaveRange, Profile.sweepWaveRadius,
                TaiyiProjectileKind.SweepWave);
        }

        Vector3 OrbOrigin()
        {
            var origin = projectileMuzzle ? projectileMuzzle.position
                : transform.position + Vector3.up * 2.2f + transform.forward * 1.4f;
            origin.y = Mathf.Max(origin.y, transform.position.y + 0.80f);
            return origin;
        }

        Vector3 LockOrbTarget()
        {
            var receiver = ResolveActiveReceiver();
            if (!receiver) return target ? target.position + Vector3.up * 1.2f : OrbOrigin() + transform.forward * 8f;
            float height = Mathf.Clamp(receiver.HitPosition.y - receiver.NavigationPosition.y, 0.50f, 2.20f);
            return receiver.HitPosition - Vector3.up * Mathf.Clamp(height * 0.16f, 0f, 0.28f);
        }

        internal void RefreshOrbLane()
        {
            if (Phase != TaiyiBossPhase.MechanicProjectile || mechanismProjectileLaunched) return;
            var origin = OrbOrigin();
            vfxController?.AlignAttackLane(origin, (orbTarget - origin).normalized,
                Profile.mechanismProjectileRange, Profile.mechanismProjectileRadius, TaiyiProjectileKind.MechanismOrb);
        }

        TaiyiBossProjectile SpawnProjectile(TaiyiProjectileKind kind)
        {
            bool sweep = kind == TaiyiProjectileKind.SweepWave;
            Vector3 spawnPos = sweep ? sweepOrigin : OrbOrigin();
            Vector3 delta = sweep ? sweepDirection : orbTarget - spawnPos;
            Vector3 dir = delta.sqrMagnitude > 0.001f ? delta.normalized : transform.forward;

            TaiyiBossProjectile chosenPrefab = kind == TaiyiProjectileKind.MechanismOrb
                ? (mechanismProjectilePrefab ? mechanismProjectilePrefab : projectilePrefab)
                : (sweepWavePrefab ? sweepWavePrefab : projectilePrefab);

            TaiyiBossProjectile proj;
            if (chosenPrefab)
            {
                proj = Instantiate(chosenPrefab, spawnPos, Quaternion.LookRotation(dir, Vector3.up));
            }
            else
            {
                var go = GameObject.CreatePrimitive(kind == TaiyiProjectileKind.MechanismOrb ? PrimitiveType.Sphere : PrimitiveType.Cube);
                go.name = kind == TaiyiProjectileKind.MechanismOrb ? "太仪_机制青铜朱砂弹" : "太仪_常态平扫冲击波";
                if (go.TryGetComponent<Collider>(out var col))
                {
                    if (Application.isPlaying) Destroy(col);
                    else DestroyImmediate(col);
                }
                go.transform.position = spawnPos;
                go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                go.transform.localScale = kind == TaiyiProjectileKind.MechanismOrb
                    ? Vector3.one * (Profile.mechanismProjectileRadius * 2f)
                    : new Vector3(Profile.sweepWaveRadius * 2.2f, 0.35f, 0.7f);
                proj = go.AddComponent<TaiyiBossProjectile>();
            }
            SceneManager.MoveGameObjectToScene(proj.gameObject, gameObject.scene);

            string id = $"taiyi:{kind}:{++attackSequence}";
            if (kind == TaiyiProjectileKind.MechanismOrb)
            {
                proj.Launch(
                    this,
                    kind,
                    id,
                    dir,
                    Profile.mechanismProjectileSpeed,
                    Profile.mechanismProjectileRange,
                    Profile.mechanismProjectileDamage,
                    Profile.mechanismProjectileRadius,
                    WeakPointWorldPosition,
                    OnMechanismProjectileSettled);
            }
            else
            {
                proj.Launch(
                    this,
                    kind,
                    id,
                    dir,
                    Profile.sweepWaveSpeed,
                    Profile.sweepWaveRange,
                    Profile.sweepWaveDamage,
                    Profile.sweepWaveRadius,
                    WeakPointWorldPosition, OnWaveSettled);
            }
            return proj;
        }

        void OnWaveSettled(TaiyiBossProjectile wave, bool _) => activeWaves.Remove(wave);

        TaiyiSweepAudio sweepTail;

        internal bool BeginSweepContact(TaiyiSweepAudio audio, bool guarded)
        {
            if (!audio.BeginContact(profile, guarded)) return false;
            StopSweepTail();
            sweepTail = audio;
            return true;
        }

        void StopSweepTail()
        {
            sweepTail?.Stop();
            sweepTail = null;
        }

        void CancelFlights()
        {
            StopSweepTail();
            if (activeMechanismProjectile) activeMechanismProjectile.CancelFlight();
            activeMechanismProjectile = null;
            foreach (var wave in activeWaves)
                if (wave) wave.CancelFlight();
            activeWaves.Clear();
            releasePending = sweepReleasePending = false;
        }

        void OnMechanismProjectileSettled(TaiyiBossProjectile proj, bool parriedHitBoss)
        {
            if (activeMechanismProjectile != proj) return;
            activeMechanismProjectile = null;
            if (!parriedHitBoss && Phase == TaiyiBossPhase.MechanicProjectile && !IsConcluded)
                EnterPhase(TaiyiBossPhase.NormalBreathe, Profile.breatheSeconds);
        }

        void EnterPhase(TaiyiBossPhase next, float duration)
        {
            var prev = Phase;
            Phase = next;
            phaseTimer = Mathf.Max(0f, duration);
            if (prev == TaiyiBossPhase.NormalSlam && next != TaiyiBossPhase.NormalSlam)
            {
                slamFxPending = false;
                slamContacts.Clear();
                SetSlamTelegraphActive(false);
            }

            if (next != TaiyiBossPhase.MechanicProjectile)
            {
                releasePending = false;
                if (activeMechanismProjectile) activeMechanismProjectile.CancelFlight();
                activeMechanismProjectile = null;
            }
            if (next != TaiyiBossPhase.NormalSweep)
                sweepReleasePending = false;

            if (animator && prev != next)
            {
                // 所有触发先于外部回调提交，确保同帧更高优先级的终结、压制或重置最后生效。
                ResetAllTriggers();
                bool kneelingNow = false;
                if (next == TaiyiBossPhase.SuppressedParalyzed && animator.isActiveAndEnabled && animator.runtimeAnimatorController)
                {
                    var curState = animator.GetCurrentAnimatorStateInfo(0);
                    kneelingNow = curState.fullPathHash == HashStunHoldState ||
                                  (curState.fullPathHash == HashStunEnterState && curState.normalizedTime >= 0.65f);
                }
                animator.SetBool(HashFromKneel, kneelingNow);
                animator.SetBool(HashStunned, next == TaiyiBossPhase.BreakStunned);
                animator.SetBool(HashParalyzed, next == TaiyiBossPhase.SuppressedParalyzed);
                animator.SetBool(HashDead, IsConcluded);
                switch (next)
                {
                    case TaiyiBossPhase.NormalSlam: animator.SetTrigger(HashAttack1); break;
                    case TaiyiBossPhase.NormalSweep: animator.SetTrigger(HashAttack2); break;
                    case TaiyiBossPhase.MechanicCharge: animator.SetTrigger(HashAttack3); break;
                    case TaiyiBossPhase.MechanicProjectile: animator.SetTrigger(HashAttack4); break;
                    case TaiyiBossPhase.BreakStunned: animator.SetTrigger(HashEnterStun); break;
                    case TaiyiBossPhase.SuppressedParalyzed: animator.SetTrigger(HashEnterParalyze); break;
                    case TaiyiBossPhase.Sealed:
                    case TaiyiBossPhase.Defeated:
                        bool low = prev == TaiyiBossPhase.SuppressedParalyzed || prev == TaiyiBossPhase.BreakStunned;
                        animator.SetTrigger(low ? HashDieParalyzed : HashDieStanding);
                        break;
                }
            }

            RefreshWeakPointVisuals();
            if (prev != next)
            {
                vfxController?.OnPhaseChanged(prev, next);
                PhaseChanged?.Invoke(prev, next);
            }
        }

        void ResetAllTriggers()
        {
            if (!animator) return;
            animator.ResetTrigger(HashAttack1);
            animator.ResetTrigger(HashAttack2);
            animator.ResetTrigger(HashAttack3);
            animator.ResetTrigger(HashAttack4);
            animator.ResetTrigger(HashHit);
            animator.ResetTrigger(HashEnterStun);
            animator.ResetTrigger(HashEnterParalyze);
            animator.ResetTrigger(HashDieStanding);
            animator.ResetTrigger(HashDieParalyzed);
        }

        void FaceTargetWithinFrontalSector(float dt)
        {
            if (!target) return;
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.001f) return;

            float signedAngle = Vector3.SignedAngle(homeForward, toTarget.normalized, Vector3.up);
            float clampedAngle = Mathf.Clamp(signedAngle, -Profile.frontalSectorHalfAngleDeg, Profile.frontalSectorHalfAngleDeg);
            Quaternion desired = Quaternion.LookRotation(Quaternion.Euler(0f, clampedAngle, 0f) * homeForward, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, Profile.turnSpeedDegPerSec * dt);
        }

        void ResolveTargetIfNeeded()
        {
            if (target) return;
            var receiver = ResolveActiveReceiver();
            if (receiver)
                target = receiver.HitTransform;
        }

        CombatDamageReceiver ResolveActiveReceiver()
        {
            CombatDamageReceiver.CopyActive(receivers);
            CombatDamageReceiver fallback = null;
            for (int i = 0; i < receivers.Count; i++)
            {
                var r = receivers[i];
                if (!r || !r.CanReceiveDamage) continue;
                if (target && (r.HitTransform == target || r.transform == target || target.IsChildOf(r.transform)))
                    return r;
                if (!fallback) fallback = r;
            }
            return fallback;
        }

        void SetSlamTelegraphActive(bool active)
        {
            if (slamTelegraphObject && slamTelegraphObject.activeSelf != active)
                slamTelegraphObject.SetActive(active);
        }

        void RefreshWeakPointVisuals()
        {
            if (!chestCoreRenderer || !chestCoreRenderer.sharedMaterial) return;
            var block = coreBlock ??= new MaterialPropertyBlock();
            chestCoreRenderer.GetPropertyBlock(block);
            Color col = IsConcluded
                ? Color.black
                : (IsWeakPointExposed
                    ? new Color(1.0f, 0.22f, 0.08f, 1f) * 3.0f
                    : new Color(0.45f, 0.12f, 0.08f, 1f) * 0.6f);
            block.SetColor("_EmissionColor", col);
            chestCoreRenderer.SetPropertyBlock(block);
        }
    }
}
