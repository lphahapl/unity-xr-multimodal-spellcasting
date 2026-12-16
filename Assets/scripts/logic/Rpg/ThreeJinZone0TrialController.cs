using System;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    public enum ThreeJinZone0Phase
    {
        WaitingWake = 0,
        Wrist = 1,
        Move = 2,
        Fire1 = 3,
        Fire2 = 4,
        Rest = 5,
        Shield = 6,
        Dodge = 7,
        Fight = 8,
        Exit = 9,
        Completed = 10
    }

    /// <summary>
    /// Zone 0 试炼室完整教学与门禁控制器（T01..T10）：
    /// 由 ThreeJinWakeUpPrelude 在 ROOM_WAKE 播毕后接管，通过 NarrationScheduler 驱动 T02..T10、
    /// 解锁校靶内闸与试炼室外门，并保留手动门闸与出界自动收口。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ThreeJinZone0TrialController : MonoBehaviour
    {
        [Header("一、核心与旁白引用")]
        [InspectorName("RPG 总控")] public LinearRpgController rpg;
        [InspectorName("旁白调度器")] public NarrationScheduler scheduler;
        [InspectorName("三进台本资产")] public NarrationScriptSO scriptAsset;

        [Header("二、Zone 0 室内交互与机关引用")]
        [InspectorName("收指停稳触发区")] public BoxCollider stopZoneArea;
        [InspectorName("主训练靶（5米）")] public SkillTrainingTarget primaryTarget;
        [InspectorName("第二面侧靶")] public SkillTrainingTarget secondaryTarget;
        [InspectorName("防御与闪避试炼器")] public OpeningDefenseDrill defenseDrill;
        [InspectorName("二号实战室遭遇")] public CombatRoomEncounter room2Encounter;
        [InspectorName("二号实战室单次入房触发器（可选）")] public TrialRoomEncounterTrigger room2EncounterTrigger;
        [InspectorName("校靶内闸（Z≈9.8m）")] public GameObject innerGate;
        [InspectorName("试炼室外门（Z≈34.0m）")] public GameObject outerGate;

        [Header("三、阶段参数")]
        [InspectorName("离室旁白段落 ID")] public string exitSectionId = "ROOM_EXIT";
        [InspectorName("出北门收口 Z 阈值")] public float zone0ExitZ = 34.0f;
        [InspectorName("调息恢复度力阈值"), Range(0.1f, 1f)] public float recoveredManaRatio = 0.95f;
        [InspectorName("停稳所需秒数"), Min(0.1f)] public float stopHoldDuration = 0.5f;
        [InspectorName("卡住提示延迟（秒）"), Min(5f)] public float idleHintDelaySeconds = 22f;

        ThreeJinZone0Phase phase = ThreeJinZone0Phase.WaitingWake;
        float phaseElapsed;
        float idleSilenceElapsed;
        float stopHoldTimer;
        bool hintPlayedInPhase;
        bool fightNarrationPlayed;
        bool initializedTargets;
        bool projectileSubscribed;
        bool wristSubscribed;
        bool encounterSubscribed;
        Action<SkillTrainingTarget> onProjectileHit;
        Action<bool> onWristTap;

        public ThreeJinZone0Phase CurrentPhase => phase;
        public bool IsComplete => phase == ThreeJinZone0Phase.Completed;

        void Awake()
        {
            InitializeTargets();
        }

        void OnEnable()
        {
            InitializeTargets();
            SubscribeRuntimeHooks();
        }

        void OnDisable()
        {
            UnsubscribeRuntimeHooks();
            if (defenseDrill) defenseDrill.StopDrill();
            if (rpg)
            {
                rpg.RequestEncounterCombat(this, false);
                if (rpg.skills) rpg.skills.ClearTeachingHintSkill();
            }
        }

        /// <summary>由 ThreeJinWakeUpPrelude 在 ROOM_WAKE 播毕后调用，正式进入 T02 腕匣教学。</summary>
        public void BeginTrialAfterWake()
        {
            if (phase != ThreeJinZone0Phase.WaitingWake) return;
            InitializeTargets();
            SubscribeRuntimeHooks();

            if (rpg && rpg.locomotion && rpg.locomotion.PlayerFloorPosition.z >= zone0ExitZ)
            {
                FinishTrial();
                return;
            }

            EnterPhase(ThreeJinZone0Phase.Wrist);
        }

        /// <summary>开启校靶内闸或试炼室外门（支持流程自动解锁与拉环手动安全阀）。</summary>
        public void OpenGate(bool isOuter, bool manual = false)
        {
            GameObject gate = isOuter ? outerGate : innerGate;
            if (gate && gate.activeSelf)
                gate.SetActive(false);

            if (!manual) return;

            if (!isOuter && phase < ThreeJinZone0Phase.Fight)
            {
                if (defenseDrill) defenseDrill.StopDrill();
                if (rpg)
                {
                    rpg.RequestEncounterCombat(this, false);
                    MarkTargetFlowIfConfigured(primaryTarget);
                    MarkTargetFlowIfConfigured(secondaryTarget);
                }
                EnterPhase(ThreeJinZone0Phase.Fight);
            }
            else if (isOuter && phase < ThreeJinZone0Phase.Exit)
            {
                if (defenseDrill) defenseDrill.StopDrill();
                if (rpg)
                {
                    rpg.RequestEncounterCombat(this, false);
                    MarkTargetFlowIfConfigured(primaryTarget);
                    MarkTargetFlowIfConfigured(secondaryTarget);
                    if (room2Encounter && room2Encounter.clearedFlowNode)
                        rpg.MarkFlowCompleted(room2Encounter.clearedFlowNode);
                }
                EnterPhase(ThreeJinZone0Phase.Exit);
            }
        }

        void MarkTargetFlowIfConfigured(SkillTrainingTarget target)
        {
            if (rpg && target && target.completionFlowNode)
                rpg.MarkFlowCompleted(target.completionFlowNode);
        }

        void InitializeTargets()
        {
            if (initializedTargets) return;
            initializedTargets = true;
            if (primaryTarget)
            {
                primaryTarget.gameObject.SetActive(true);
                primaryTarget.resetAfterSeconds = Mathf.Max(1.5f, primaryTarget.resetAfterSeconds);
                primaryTarget.ResetTarget();
            }
            if (secondaryTarget)
            {
                secondaryTarget.resetAfterSeconds = Mathf.Max(1.5f, secondaryTarget.resetAfterSeconds);
            }
        }

        void SubscribeRuntimeHooks()
        {
            if (!projectileSubscribed && rpg && rpg.skills && rpg.skills.effects)
            {
                onProjectileHit = OnProjectileHitTarget;
                rpg.skills.effects.ProjectileHitTarget += onProjectileHit;
                rpg.skills.effects.FireballTrainingHit += OnFireballTrainingHit;
                projectileSubscribed = true;
            }

            if (!wristSubscribed && rpg && rpg.wristMenu)
            {
                onWristTap = OnWristTapped;
                rpg.wristMenu.WristTapConfirmed += onWristTap;
                wristSubscribed = true;
            }

            if (!encounterSubscribed && room2Encounter)
            {
                room2Encounter.Cleared += OnRoom2Cleared;
                encounterSubscribed = true;
            }
        }

        void UnsubscribeRuntimeHooks()
        {
            if (projectileSubscribed && rpg && rpg.skills && rpg.skills.effects && onProjectileHit != null)
            {
                rpg.skills.effects.ProjectileHitTarget -= onProjectileHit;
                rpg.skills.effects.FireballTrainingHit -= OnFireballTrainingHit;
            }
            projectileSubscribed = false;

            if (wristSubscribed && rpg && rpg.wristMenu && onWristTap != null)
                rpg.wristMenu.WristTapConfirmed -= onWristTap;
            wristSubscribed = false;

            if (encounterSubscribed && room2Encounter)
                room2Encounter.Cleared -= OnRoom2Cleared;
            encounterSubscribed = false;
        }

        void Update() => Tick(Time.deltaTime);

        internal void Tick(float deltaTime)
        {
            if (!rpg || !rpg.CanAct) return;
            if (phase == ThreeJinZone0Phase.WaitingWake || phase == ThreeJinZone0Phase.Completed) return;
            if (deltaTime < 0f) deltaTime = 0f;

            if (rpg.locomotion && rpg.locomotion.PlayerFloorPosition.z >= zone0ExitZ)
            {
                FinishTrial();
                return;
            }

            phaseElapsed += deltaTime;
            if (!scheduler || (!scheduler.IsActive && scheduler.QueuedCount == 0))
                idleSilenceElapsed += deltaTime;
            else
                idleSilenceElapsed = 0f;

            // 若玩家通过拉环安全阀提前越过内闸进入通廊/二号实战室，自动转入 Fight 并启用遭遇。
            if (phase < ThreeJinZone0Phase.Fight &&
                ((room2Encounter && room2Encounter.PlayerInside) ||
                 (rpg.locomotion && rpg.locomotion.PlayerFloorPosition.z >= 11.0f)))
            {
                if (defenseDrill) defenseDrill.StopDrill();
                rpg.RequestEncounterCombat(this, false);
                OpenGate(isOuter: false, manual: false);
                EnterPhase(ThreeJinZone0Phase.Fight);
                return;
            }

            switch (phase)
            {
                case ThreeJinZone0Phase.Wrist:
                    if (rpg.wristMenu && rpg.wristMenu.State != null &&
                        (rpg.wristMenu.PanelOpen ||
                         (rpg.wristMenu.State.LauncherOpen && rpg.wristMenu.OpenTeachingFromLauncher())))
                    {
                        EnterPhase(ThreeJinZone0Phase.Move);
                    }
                    break;

                case ThreeJinZone0Phase.Move:
                    TickMovePhase(deltaTime);
                    TryPlayIdleHint("HINT_MOVE");
                    break;

                case ThreeJinZone0Phase.Fire1:
                case ThreeJinZone0Phase.Fire2:
                    TryPlayIdleHint("HINT_FIRE");
                    break;

                case ThreeJinZone0Phase.Rest:
                {
                    bool manaRecovered = phaseElapsed >= 3.5f && rpg.Player != null &&
                                         rpg.Player.Mana >= recoveredManaRatio * rpg.Player.MaxMana;
                    bool restNarrationDone = !scheduler || !scheduler.IsSectionActiveOrQueued("ROOM_REST");
                    if (((manaRecovered || phaseElapsed >= 12.0f) && restNarrationDone) ||
                        phaseElapsed >= 16.0f)
                    {
                        EnterPhase(ThreeJinZone0Phase.Shield);
                    }
                    else
                    {
                        TryPlayIdleHint("ROOM_REST");
                    }
                    break;
                }

                case ThreeJinZone0Phase.Shield:
                    if (TryPlayIdleHint("ROOM_SHIELD"))
                    {
                        if (rpg.skills) rpg.skills.SetTeachingHintSkill("buff.zi");
                        if (rpg.wristMenu) rpg.wristMenu.ShowTeachingForSkill("buff.zi");
                    }
                    break;

                case ThreeJinZone0Phase.Dodge:
                    TryPlayIdleHint("HINT_DODGE");
                    break;

                case ThreeJinZone0Phase.Fight:
                    if (!room2EncounterTrigger && room2Encounter && !room2Encounter.enabled)
                        room2Encounter.enabled = true;
                    if (!fightNarrationPlayed && room2Encounter &&
                        (room2Encounter.PlayerInside || room2Encounter.HasStarted))
                    {
                        fightNarrationPlayed = true;
                        phaseElapsed = 0f;
                        idleSilenceElapsed = 0f;
                        PlaySection("ROOM_FIGHT", NarrationPriority.Main, NarrationConflictPolicy.Preempt);
                    }
                    if (room2Encounter && room2Encounter.IsComplete)
                        OnRoom2Cleared();
                    else if (fightNarrationPlayed)
                        TryPlayIdleHint("HINT_FIGHT");
                    break;
            }
        }

        void TickMovePhase(float deltaTime)
        {
            if (!rpg.locomotion) return;
            Vector3 floor = rpg.locomotion.PlayerFloorPosition;
            bool insideMarker = IsInsideStopZone(floor);
            bool still = !rpg.locomotion.NavigationActive && !rpg.locomotion.ContinuousMotionActive;

            stopHoldTimer = insideMarker && still ? stopHoldTimer + deltaTime : 0f;
            if (stopHoldTimer >= stopHoldDuration)
                EnterPhase(ThreeJinZone0Phase.Fire1);
        }

        internal bool IsInsideStopZone(Vector3 floorPos)
        {
            if (!stopZoneArea || !stopZoneArea.enabled || !stopZoneArea.gameObject.activeInHierarchy)
                return Vector2.Distance(new Vector2(floorPos.x, floorPos.z), new Vector2(-0.9f, 1.05f)) <= 1.25f;

            Vector3 local = stopZoneArea.transform.InverseTransformPoint(floorPos) - stopZoneArea.center;
            Vector3 half = stopZoneArea.size * 0.5f;
            bool inXZ = Mathf.Abs(local.x) <= half.x + 0.10f && Mathf.Abs(local.z) <= half.z + 0.10f;
            float verticalTol = Mathf.Max(half.y, 1.0f) + 0.75f;
            return inXZ && Mathf.Abs(local.y) <= verticalTol;
        }

        void EnterPhase(ThreeJinZone0Phase next)
        {
            if (phase == next || phase == ThreeJinZone0Phase.Completed) return;
            phase = next;
            phaseElapsed = 0f;
            idleSilenceElapsed = 0f;
            stopHoldTimer = 0f;
            hintPlayedInPhase = false;

            switch (next)
            {
                case ThreeJinZone0Phase.Wrist:
                    PlaySection("ROOM_WRIST", NarrationPriority.Main, NarrationConflictPolicy.Preempt);
                    break;

                case ThreeJinZone0Phase.Move:
                    PlaySection("ROOM_MOVE", NarrationPriority.Main, NarrationConflictPolicy.Preempt);
                    break;

                case ThreeJinZone0Phase.Fire1:
                    if (primaryTarget)
                    {
                        primaryTarget.gameObject.SetActive(true);
                        primaryTarget.ResetTarget();
                    }
                    if (rpg && rpg.skills)
                        rpg.skills.SetTeachingHintSkill("fireball");
                    if (rpg && rpg.wristMenu)
                        rpg.wristMenu.ShowTeachingForSkill("fireball");
                    PlaySection("ROOM_FIRE", NarrationPriority.Main, NarrationConflictPolicy.Preempt);
                    break;

                case ThreeJinZone0Phase.Fire2:
                    if (secondaryTarget)
                    {
                        secondaryTarget.gameObject.SetActive(true);
                        secondaryTarget.ResetTarget();
                    }
                    if (rpg && rpg.skills)
                        rpg.skills.SetTeachingHintSkill("fireball");
                    PlaySection("ROOM_FIRE2", NarrationPriority.Main, NarrationConflictPolicy.Preempt);
                    break;

                case ThreeJinZone0Phase.Rest:
                    if (rpg && rpg.skills)
                        rpg.skills.ClearTeachingHintSkill();
                    PlaySection("ROOM_REST", NarrationPriority.Main, NarrationConflictPolicy.Preempt);
                    break;

                case ThreeJinZone0Phase.Shield:
                    if (rpg && rpg.skills)
                        rpg.skills.SetTeachingHintSkill("buff.zi");
                    if (rpg && rpg.wristMenu)
                        rpg.wristMenu.ShowTeachingForSkill("buff.zi");
                    PlaySection("ROOM_SHIELD", NarrationPriority.Main, NarrationConflictPolicy.Preempt);
                    if (defenseDrill)
                        defenseDrill.BeginShield(OnShieldAbsorbed);
                    else
                        EnterPhase(ThreeJinZone0Phase.Dodge);
                    break;

                case ThreeJinZone0Phase.Dodge:
                    if (rpg && rpg.skills)
                        rpg.skills.ClearTeachingHintSkill();
                    if (rpg && rpg.wristMenu && rpg.wristMenu.PanelOpen)
                        rpg.wristMenu.ClosePanel();
                    PlaySection("ROOM_DODGE", NarrationPriority.Main, NarrationConflictPolicy.Preempt);
                    if (rpg) rpg.RequestEncounterCombat(this, true);
                    if (defenseDrill)
                        defenseDrill.BeginRetreat(OnRetreatSucceeded);
                    else
                        OnRetreatSucceeded();
                    break;

                case ThreeJinZone0Phase.Fight:
                    fightNarrationPlayed = false;
                    if (rpg && rpg.skills)
                        rpg.skills.ClearTeachingHintSkill();
                    if (rpg && rpg.wristMenu && rpg.wristMenu.PanelOpen)
                        rpg.wristMenu.ClosePanel();
                    if (!room2EncounterTrigger && room2Encounter)
                        room2Encounter.enabled = true;
                    break;

                case ThreeJinZone0Phase.Exit:
                    if (rpg && rpg.skills)
                        rpg.skills.ClearTeachingHintSkill();
                    OpenGate(isOuter: true, manual: false);
                    PlaySection(string.IsNullOrWhiteSpace(exitSectionId) ? "ROOM_EXIT" : exitSectionId,
                        NarrationPriority.Main, NarrationConflictPolicy.Preempt);
                    break;
            }
        }

        void OnWristTapped(bool open)
        {
            if (phase != ThreeJinZone0Phase.Wrist || !open || !rpg || !rpg.wristMenu) return;
            rpg.wristMenu.OpenTeachingFromLauncher();
            EnterPhase(ThreeJinZone0Phase.Move);
        }

        void OnFireballTrainingHit(SkillTrainingTarget target)
        {
            if (!target || !rpg) return;
            if ((phase == ThreeJinZone0Phase.Fire1 && target == primaryTarget) ||
                (phase == ThreeJinZone0Phase.Fire2 && target == secondaryTarget))
            {
                // Manual gate bypasses complete the same flow IDs. Never infer learning from those IDs.
                if (!rpg.IsSkillAvailable("fireball") || rpg.IsSkillUnlocked("fireball")) return;
                if (rpg.Growth.GrantSkill("fireball") == ProgressCommitResult.Rejected)
                    Debug.LogWarning("火球术教学命中，但未能保存学习进度。", this);
            }
        }

        void OnProjectileHitTarget(SkillTrainingTarget hitTarget)
        {
            if (!hitTarget) return;
            if (phase == ThreeJinZone0Phase.Fire1 && (!primaryTarget || hitTarget == primaryTarget))
            {
                EnterPhase(ThreeJinZone0Phase.Fire2);
            }
            else if (phase == ThreeJinZone0Phase.Fire2 && (!secondaryTarget || hitTarget == secondaryTarget))
            {
                EnterPhase(ThreeJinZone0Phase.Rest);
            }
        }

        void OnShieldAbsorbed()
        {
            if (phase == ThreeJinZone0Phase.Shield)
                EnterPhase(ThreeJinZone0Phase.Dodge);
        }

        void OnRetreatSucceeded()
        {
            if (rpg) rpg.RequestEncounterCombat(this, false);
            OpenGate(isOuter: false, manual: false);
            if (phase == ThreeJinZone0Phase.Dodge)
                EnterPhase(ThreeJinZone0Phase.Fight);
        }

        /// <summary>由 TrialRoomEncounterTrigger 首次触发残机偶后回调：推进到 Fight 阶段并仅播报一次开战旁白。</summary>
        public void NotifyRoom2EncounterTriggeredByTrigger()
        {
            if (phase == ThreeJinZone0Phase.Completed)
                return;

            if (phase < ThreeJinZone0Phase.Fight)
            {
                if (defenseDrill) defenseDrill.StopDrill();
                if (rpg) rpg.RequestEncounterCombat(this, false);
                OpenGate(isOuter: false, manual: false);
                EnterPhase(ThreeJinZone0Phase.Fight);
            }

            if (!fightNarrationPlayed)
            {
                fightNarrationPlayed = true;
                phaseElapsed = 0f;
                idleSilenceElapsed = 0f;
                PlaySection("ROOM_FIGHT", NarrationPriority.Main, NarrationConflictPolicy.Preempt);
            }
        }

        void OnRoom2Cleared()
        {
            if (phase <= ThreeJinZone0Phase.Fight)
                EnterPhase(ThreeJinZone0Phase.Exit);
        }

        void FinishTrial()
        {
            phase = ThreeJinZone0Phase.Completed;
            if (defenseDrill) defenseDrill.StopDrill();
            if (room2EncounterTrigger)
                room2EncounterTrigger.MarkConsumedAndCloseEncounter();
            else if (room2Encounter)
                room2Encounter.CloseAsOneShotCleared();
            if (rpg)
            {
                rpg.RequestEncounterCombat(this, false);
                if (rpg.skills) rpg.skills.ClearTeachingHintSkill();
                MarkTargetFlowIfConfigured(primaryTarget);
                MarkTargetFlowIfConfigured(secondaryTarget);
                if (room2Encounter && room2Encounter.clearedFlowNode)
                    rpg.MarkFlowCompleted(room2Encounter.clearedFlowNode);
            }
            OpenGate(isOuter: false, manual: false);
            OpenGate(isOuter: true, manual: false);
        }

        void PlaySection(string sectionId, NarrationPriority prio, NarrationConflictPolicy policy)
        {
            if (!scheduler || !scriptAsset || string.IsNullOrWhiteSpace(sectionId)) return;
            scheduler.PlayScript(scriptAsset, sectionId, prio, policy);
        }

        bool TryPlayIdleHint(string hintSectionId)
        {
            if (hintPlayedInPhase || idleSilenceElapsed < idleHintDelaySeconds) return false;
            if (!scheduler || scheduler.IsActive || scheduler.QueuedCount > 0 || !rpg || rpg.UiInputOwned) return false;
            hintPlayedInPhase = true;
            PlaySection(hintSectionId, NarrationPriority.Side, NarrationConflictPolicy.DropIfBusy);
            return true;
        }
    }
}
