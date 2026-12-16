using UnityEngine;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>
    /// 【太仪·负衡偶】考场首领视觉特效与预警控制器：
    /// 统一驱动定向重砸全带、横扫与机关弹路径预警、胸口浑天仪蓄力环、右盘炮口聚能、
    /// MasterMagicFX 命中/弹反/破衡爆发与大衡 3 路配重光束阵，并兼容 EditMode 确定性步进。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TaiyiBossVfxController : MonoBehaviour
    {
        [Header("一、主控与预警渲染器")]
        [InspectorName("关联首领主控")] public TaiyiBossController boss;
        [InspectorName("重砸直线预警渲染器")] public Renderer slamTelegraphRenderer;
        [InspectorName("远程路径预警物体")] public GameObject sweepTelegraphObject;
        [InspectorName("远程路径预警渲染器")] public Renderer sweepTelegraphRenderer;

        [Header("二、蓄力与锚点常驻特效")]
        [InspectorName("胸口浑天仪蓄力特效根")] public Transform chestChargeVisualRoot;
        [InspectorName("胸口朱砂核心点光源")] public Light chestChargeLight;
        [InspectorName("右盘炮口蓄力特效根")] public Transform muzzleChargeVisualRoot;
        [InspectorName("左盘重砸红光根")] public Transform leftPanGlowRoot;

        [Header("三、考场大衡压制与封印终结")]
        [InspectorName("大衡压制地面阵盘物体")] public GameObject restraintArrayObject;
        [InspectorName("大衡压制阵盘渲染器")] public Renderer restraintArrayRenderer;
        [InspectorName("配重台连线光束 (最多3路)")] public LineRenderer[] pedestalConduitBeams = System.Array.Empty<LineRenderer>();
        [InspectorName("封印终结光柱与阵环根")] public GameObject sealFinisherRoot;
        [InspectorName("封印光柱渲染器")] public Renderer sealPillarRenderer;
        [InspectorName("封印双旋阵环")] public Transform[] sealRings = System.Array.Empty<Transform>();

        [Header("四、MasterMagicFX 池化爆发特效根")]
        [InspectorName("重砸触地爆散")] public GameObject slamImpactFxRoot;
        [InspectorName("巨弹炮口激发")] public GameObject orbMuzzleFxRoot;
        [InspectorName("平扫波口激发")] public GameObject sweepMuzzleFxRoot;
        [InspectorName("破衡失衡爆散")] public GameObject breakBurstFxRoot;
        [InspectorName("失衡眩晕环绕特效")] public GameObject stunLoopFxRoot;
        [InspectorName("封印终结圣光爆发")] public GameObject sealBurstFxRoot;

        [Header("五、首领考场实时血条与砝码 HUD")]
        [InspectorName("首领世界血条与砝码UI")] public TaiyiBossHudView hudView;

        static readonly int PropStyle = Shader.PropertyToID("_Style");
        static readonly int PropImpact = Shader.PropertyToID("_Impact");
        static readonly int PropFront = Shader.PropertyToID("_SlamFront");
        static readonly int PropProgress = Shader.PropertyToID("_Progress");
        static readonly int PropUrgency = Shader.PropertyToID("_Urgency");
        static readonly int PropTimeOffset = Shader.PropertyToID("_TimeOffset");
        static readonly int PropOpacity = Shader.PropertyToID("_Opacity");
        static readonly int PropBaseColor = Shader.PropertyToID("_BaseColor");

        MaterialPropertyBlock propBlock;
        float vfxClock;
        float slamBurstTimer;
        float muzzleBurstTimer;
        bool muzzleBurstIsOrb;
        float breakBurstTimer;
        float sealBurstTimer;
        float sealFinisherTimer;
        bool sealFinisherPlayed;

        MaterialPropertyBlock Block => propBlock ??= new MaterialPropertyBlock();

        void Awake()
        {
            if (!boss) boss = GetComponent<TaiyiBossController>();
            ResetVfx();
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            float dt = Time.deltaTime * (boss ? boss.TimeFix : 1f);
            TickVfx(dt);
        }

        public void ResetVfx()
        {
            vfxClock = 0f;
            slamBurstTimer = 0f;
            muzzleBurstTimer = 0f;
            breakBurstTimer = 0f;
            sealBurstTimer = 0f;
            sealFinisherTimer = 0f;
            sealFinisherPlayed = false;

            SetGroupActive(sweepTelegraphObject, false);
            SetGroupActive(chestChargeVisualRoot, false);
            SetGroupActive(muzzleChargeVisualRoot, false);
            SetGroupActive(leftPanGlowRoot, false);
            SetGroupActive(restraintArrayObject, false);
            SetGroupActive(sealFinisherRoot, false);
            SetGroupActive(slamImpactFxRoot, false);
            SetGroupActive(orbMuzzleFxRoot, false);
            SetGroupActive(sweepMuzzleFxRoot, false);
            SetGroupActive(breakBurstFxRoot, false);
            SetGroupActive(stunLoopFxRoot, false);
            SetGroupActive(sealBurstFxRoot, false);

            if (pedestalConduitBeams != null)
            {
                for (int i = 0; i < pedestalConduitBeams.Length; i++)
                    if (pedestalConduitBeams[i]) pedestalConduitBeams[i].enabled = false;
            }
            if (chestChargeLight) chestChargeLight.intensity = 0f;
            hudView?.ResetHud();
        }

        public void OnPhaseChanged(TaiyiBossPhase prev, TaiyiBossPhase next)
        {
            if (next == TaiyiBossPhase.NormalSlam && slamTelegraphRenderer)
                ApplyTelegraphParams(slamTelegraphRenderer, 0f, 0f);
            if (next == TaiyiBossPhase.MechanicProjectile && boss) boss.RefreshOrbLane();
            SetGroupActive(sweepTelegraphObject, next == TaiyiBossPhase.NormalSweep || next == TaiyiBossPhase.MechanicProjectile);
            SetGroupActive(leftPanGlowRoot, next == TaiyiBossPhase.NormalSlam);

            bool showChestCharge = next == TaiyiBossPhase.MechanicCharge ||
                                   next == TaiyiBossPhase.MechanicProjectile ||
                                   next == TaiyiBossPhase.SuppressedParalyzed;
            SetGroupActive(chestChargeVisualRoot, showChestCharge, restartParticles: prev != next && showChestCharge);

            bool showMuzzleCharge = next == TaiyiBossPhase.MechanicProjectile || next == TaiyiBossPhase.NormalSweep;
            SetGroupActive(muzzleChargeVisualRoot, showMuzzleCharge, restartParticles: showMuzzleCharge);

            bool stunActive = next == TaiyiBossPhase.BreakStunned;
            SetGroupActive(stunLoopFxRoot, stunActive, restartParticles: stunActive);

            bool suppressed = next == TaiyiBossPhase.SuppressedParalyzed;
            SetGroupActive(restraintArrayObject, suppressed, restartParticles: suppressed);
            UpdatePedestalConduits(suppressed);

            if (next != TaiyiBossPhase.Sealed && next != TaiyiBossPhase.Defeated)
            {
                sealFinisherPlayed = false;
                sealFinisherTimer = 0f;
                SetGroupActive(sealFinisherRoot, false);
            }
        }

        public void OnSlamImpact(Vector3 groundWorldPos)
        {
            SetGroupActive(leftPanGlowRoot, false);
            if (slamTelegraphRenderer && boss)
                ApplyTelegraphParams(slamTelegraphRenderer, 1f, 0f, boss.SlamAfterglow);
            PlayOneShotGroup(slamImpactFxRoot, groundWorldPos, ref slamBurstTimer, 0.55f);
        }

        public void OnProjectileLaunched(TaiyiProjectileKind kind, Vector3 muzzleWorldPos)
        {
            SetGroupActive(muzzleChargeVisualRoot, false);
            SetGroupActive(sweepTelegraphObject, false);
            muzzleBurstIsOrb = kind == TaiyiProjectileKind.MechanismOrb;
            PlayOneShotGroup(muzzleBurstIsOrb ? orbMuzzleFxRoot : sweepMuzzleFxRoot, muzzleWorldPos, ref muzzleBurstTimer, 1.1f);
        }

        public void OnWeakPointHit(Vector3 hitWorldPos)
        {
            if (chestChargeLight)
                chestChargeLight.intensity = 6.5f;
        }

        public void OnBalanceBroken()
        {
            SetGroupActive(sweepTelegraphObject, false);
            SetGroupActive(muzzleChargeVisualRoot, false);
            SetGroupActive(leftPanGlowRoot, false);
            Vector3 burstPos = boss ? boss.WeakPointWorldPosition : transform.position + Vector3.up * 2.4f;
            PlayOneShotGroup(breakBurstFxRoot, burstPos, ref breakBurstTimer, 1.6f);
        }

        public void OnBossConcluded(bool sealedByGlyph)
        {
            SetGroupActive(sweepTelegraphObject, false);
            SetGroupActive(chestChargeVisualRoot, false);
            SetGroupActive(muzzleChargeVisualRoot, false);
            SetGroupActive(leftPanGlowRoot, false);
            SetGroupActive(restraintArrayObject, false);
            SetGroupActive(stunLoopFxRoot, false);
            UpdatePedestalConduits(false);
            if (chestChargeLight) chestChargeLight.intensity = 0f;

            if (sealedByGlyph && !sealFinisherPlayed)
            {
                sealFinisherPlayed = true;
                sealFinisherTimer = 2.6f;
                if (sealFinisherRoot)
                {
                    sealFinisherRoot.transform.position = transform.position;
                    SetGroupActive(sealFinisherRoot, true, restartParticles: true);
                }
                PlayOneShotGroup(sealBurstFxRoot, transform.position + Vector3.up * 1.8f, ref sealBurstTimer, 2.2f);
            }
        }

        public void TickVfx(float dt, Camera viewerOverride = null)
        {
            if (dt < 0f) dt = 0f;
            vfxClock += dt;
            if (!boss) return;
            hudView?.SyncFromBoss(viewerOverride);

            var phase = boss.Phase;

            // 重砸两侧刻度同步收紧，命中帧整带一起亮，避免误读成行进波。
            if (phase == TaiyiBossPhase.NormalSlam && slamTelegraphRenderer && slamTelegraphRenderer.gameObject.activeSelf)
            {
                float prog = boss.SlamWindupProgress;
                float urg = Mathf.InverseLerp(0.72f, 1.0f, prog);
                ApplyTelegraphParams(slamTelegraphRenderer, prog, urg, boss.SlamAfterglow);
            }

            // 复用原地面特效与材质。巨弹仅跟随动画更新出射点，不更新锁定目标。
            if (phase == TaiyiBossPhase.NormalSweep || phase == TaiyiBossPhase.MechanicProjectile)
            {
                bool sweep = phase == TaiyiBossPhase.NormalSweep;
                float prog = sweep ? boss.SweepWindupProgress : boss.ShootWindupProgress;
                if (!sweep && prog < 1f) boss.RefreshOrbLane();
                bool activeWindup = prog < 0.999f;
                if (sweepTelegraphObject && sweepTelegraphObject.activeSelf != activeWindup)
                    sweepTelegraphObject.SetActive(activeWindup);
                if (activeWindup && sweepTelegraphRenderer)
                    ApplyTelegraphParams(sweepTelegraphRenderer, prog, Mathf.InverseLerp(0.72f, 1.0f, prog));
            }

            // 3. Chest charge rotation + light pulse
            if (chestChargeVisualRoot && chestChargeVisualRoot.gameObject.activeSelf)
            {
                for (int i = 0; i < chestChargeVisualRoot.childCount; i++)
                {
                    Transform ch = chestChargeVisualRoot.GetChild(i);
                    if (!ch.GetComponent<ParticleSystem>())
                        ch.Rotate(0f, (i % 2 == 0 ? 110f : -145f) * dt, 35f * dt, Space.Self);
                }
                if (!Application.isPlaying) SimulateGroupParticles(chestChargeVisualRoot.gameObject, dt);
            }
            if (chestChargeLight)
            {
                float targetIntensity = phase switch
                {
                    TaiyiBossPhase.MechanicCharge => Mathf.Lerp(2.4f, 5.2f, boss.ChargeProgress),
                    TaiyiBossPhase.MechanicProjectile => 4.8f,
                    TaiyiBossPhase.SuppressedParalyzed => 3.0f + 1.2f * Mathf.Sin(vfxClock * 7f),
                    TaiyiBossPhase.Sealed or TaiyiBossPhase.Defeated => 0f,
                    _ => 1.1f
                };
                chestChargeLight.intensity = Mathf.Lerp(chestChargeLight.intensity, targetIntensity, Mathf.Clamp01(dt * 12f));
            }

            // 4. Muzzle charge ring rotation
            if (muzzleChargeVisualRoot && muzzleChargeVisualRoot.gameObject.activeSelf)
            {
                muzzleChargeVisualRoot.Rotate(Vector3.forward, 260f * dt, Space.Self);
                if (!Application.isPlaying) SimulateGroupParticles(muzzleChargeVisualRoot.gameObject, dt);
            }

            // 5. Left pan glow & embers during slam windup (keep leftPanGlowRoot scale untouched at 1/leftPanScale)
            if (leftPanGlowRoot && leftPanGlowRoot.gameObject.activeSelf)
            {
                if (leftPanGlowRoot.childCount > 0)
                {
                    float s = Mathf.Lerp(0.75f, 1.20f, boss.SlamWindupProgress);
                    leftPanGlowRoot.GetChild(0).localScale = new Vector3(0.46f * s, 0.22f * s, 0.46f * s);
                }
                if (!Application.isPlaying) SimulateGroupParticles(leftPanGlowRoot.gameObject, dt);
            }

            // 6. Break stunned sparks
            if (stunLoopFxRoot && stunLoopFxRoot.activeSelf && !Application.isPlaying)
                SimulateGroupParticles(stunLoopFxRoot, dt);

            // 7. Restraint array + 3 pedestal conduits during SuppressedParalyzed
            if (restraintArrayObject && restraintArrayObject.activeSelf)
            {
                if (restraintArrayRenderer)
                    ApplyTelegraphParams(restraintArrayRenderer, 1f, 0.5f + 0.5f * Mathf.Sin(vfxClock * 4f));
                UpdatePedestalConduits(true);
                if (!Application.isPlaying) SimulateGroupParticles(restraintArrayObject, dt);
            }

            // 8. Seal Finisher VFX pillar + spinning concentric rings
            if (sealFinisherRoot && sealFinisherRoot.activeSelf)
            {
                sealFinisherTimer -= dt;
                float norm = 1f - Mathf.Clamp01(sealFinisherTimer / 2.6f);
                float fade = norm < 0.15f ? norm / 0.15f : (norm > 0.72f ? Mathf.Clamp01((1f - norm) / 0.28f) : 1f);

                if (sealRings != null)
                {
                    for (int i = 0; i < sealRings.Length; i++)
                    {
                        Transform r = sealRings[i];
                        if (!r) continue;
                        r.Rotate(Vector3.up, (i % 2 == 0 ? 180f : -220f) * dt, Space.Self);
                        Vector3 lp = r.localPosition;
                        lp.y = (0.35f + i * 1.45f) + Mathf.Sin(norm * Mathf.PI) * 0.65f;
                        r.localPosition = lp;
                        float rScale = Mathf.Lerp(1.18f, 0.76f, norm) * fade;
                        r.localScale = new Vector3(rScale, 1f, rScale);
                    }
                }
                if (sealPillarRenderer)
                {
                    var blk = Block;
                    sealPillarRenderer.GetPropertyBlock(blk);
                    blk.SetFloat(PropOpacity, fade * 0.92f);
                    sealPillarRenderer.SetPropertyBlock(blk);
                    float w = Mathf.Lerp(1.25f, 0.22f, norm);
                    sealPillarRenderer.transform.localScale = new Vector3(w, 4.2f, w);
                }
                if (!Application.isPlaying) SimulateGroupParticles(sealFinisherRoot, dt);
                if (sealFinisherTimer <= 0f)
                    SetGroupActive(sealFinisherRoot, false);
            }

            // 9. Pooled burst countdowns & EditMode simulation
            TickOneShotGroup(slamImpactFxRoot, ref slamBurstTimer, dt);
            TickOneShotGroup(muzzleBurstIsOrb ? orbMuzzleFxRoot : sweepMuzzleFxRoot, ref muzzleBurstTimer, dt);
            TickOneShotGroup(breakBurstFxRoot, ref breakBurstTimer, dt);
            TickOneShotGroup(sealBurstFxRoot, ref sealBurstTimer, dt);
        }

        internal void AlignAttackLane(Vector3 origin, Vector3 direction, float range, float radius, TaiyiProjectileKind kind)
        {
            if (!sweepTelegraphObject || !sweepTelegraphRenderer) return;
            var lane = sweepTelegraphObject.transform;
            Vector3 span = Vector3.ProjectOnPlane(direction, Vector3.up) * range;
            if (span.sqrMagnitude < 0.0001f) return;
            var center = origin + span * 0.5f;
            center.y = transform.position.y + 0.048f;
            lane.SetPositionAndRotation(center, Quaternion.LookRotation(span, Vector3.up));
            var parentScale = lane.parent ? lane.parent.lossyScale : Vector3.one;
            // 与投射物的球形扫掠及普通玩家半径一致。
            lane.localScale = new Vector3((radius + 0.25f) * 2f / parentScale.x, 0.025f / parentScale.y,
                span.magnitude / parentScale.z);
            var block = Block;
            sweepTelegraphRenderer.GetPropertyBlock(block);
            block.SetFloat(PropStyle, kind == TaiyiProjectileKind.SweepWave ? 1f : 3f);
            block.SetFloat(PropProgress, 0f);
            block.SetFloat(PropUrgency, 0f);
            sweepTelegraphRenderer.SetPropertyBlock(block);
        }

        void ApplyTelegraphParams(Renderer r, float progress, float urgency, float impact = 0f)
        {
            var blk = Block;
            r.GetPropertyBlock(blk);
            blk.SetFloat(PropProgress, Mathf.Clamp01(progress));
            blk.SetFloat(PropUrgency, Mathf.Clamp01(urgency));
            blk.SetFloat(PropImpact, impact);
            if (r == slamTelegraphRenderer) blk.SetFloat(PropFront, impact > 0f && boss ? boss.SlamFront01 : -1f);
            blk.SetFloat(PropTimeOffset, vfxClock);
            r.SetPropertyBlock(blk);
        }

        void UpdatePedestalConduits(bool active)
        {
            if (pedestalConduitBeams == null) return;
            var pedestals = boss && boss.arenaController ? boss.arenaController.pedestals : null;
            Vector3 bossTarget = boss ? boss.WeakPointWorldPosition : transform.position + Vector3.up * 2.2f;

            for (int i = 0; i < pedestalConduitBeams.Length; i++)
            {
                LineRenderer lr = pedestalConduitBeams[i];
                if (!lr) continue;
                bool show = active && pedestals != null && i < pedestals.Length && pedestals[i] && pedestals[i].IsOccupied;
                lr.enabled = show;
                if (!show) continue;

                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.SetPosition(0, pedestals[i].SeatWorldPosition + Vector3.up * 0.35f);
                lr.SetPosition(1, bossTarget);
            }
        }

        void PlayOneShotGroup(GameObject root, Vector3? worldPos, ref float timer, float duration)
        {
            if (!root) return;
            if (worldPos.HasValue) root.transform.position = worldPos.Value;
            SetGroupActive(root, true, restartParticles: true);
            timer = duration;
        }

        void TickOneShotGroup(GameObject root, ref float timer, float dt)
        {
            if (!root || !root.activeSelf) return;
            timer -= dt;
            if (!Application.isPlaying) SimulateGroupParticles(root, dt);
            if (timer <= 0f)
                root.SetActive(false);
        }

        static void SetGroupActive(Component c, bool active, bool restartParticles = false)
        {
            if (c) SetGroupActive(c.gameObject, active, restartParticles);
        }

        static void SetGroupActive(GameObject go, bool active, bool restartParticles = false)
        {
            if (!go) return;
            if (go.activeSelf != active)
                go.SetActive(active);
            if (active && restartParticles)
            {
                var systems = go.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < systems.Length; i++)
                {
                    if (!systems[i]) continue;
                    systems[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    systems[i].Play(false);
                }
            }
        }

        static void SimulateGroupParticles(GameObject go, float dt)
        {
            if (!go || dt <= 0f) return;
            var systems = go.GetComponentsInChildren<ParticleSystem>(false);
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i])
                    systems[i].Simulate(dt, false, false, false);
            }
        }
    }
}
