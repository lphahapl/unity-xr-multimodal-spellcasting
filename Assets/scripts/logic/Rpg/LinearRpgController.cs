using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NarutoVR.SealLab;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.UI;
using Oculus.Interaction.Input;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    [Serializable]
    public struct StageCheckpoint
    {
        public RpgStageDefinition stage;
        public NavigationNode checkpoint;
        [Tooltip("本阶段内可以另行启用的静态安全落点。")] public NavigationNode alternateCheckpoint;
    }

    /// <summary>进度提交结果：拒绝、已写入磁盘，或本轮已生效但仍待保存重试。</summary>
    public enum ProgressCommitResult { Rejected, Saved, PendingSave }

    /// <summary>
    /// 单人 RPG 会话总控：连接技能、玩家、移动与章节，统一提交阶段奖励和检查点。
    /// 章节目标交给 RpgChapterFlow，识别、资源及效果分别由各自模块处理。
    /// </summary>
    [DefaultExecutionOrder(300), RequireComponent(typeof(PlayerObj))]
    public sealed partial class LinearRpgController : MonoBehaviour, ISkillActivationPolicy
    {
        public static LinearRpgController ActiveInstance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetActiveInstance() => ActiveInstance = null;

        [Header("一、场景与配置")]
        [InspectorName("技能输入控制器")] public SkillInputController skills;
        [InspectorName("异步技能资源清单"), Tooltip("设置时按技能 ID 异步装配；旧场景仍可使用技能控制器的直引目录。")]
        public SkillResourceManifest skillResources;
        [InspectorName("导航与闪避")] public RpgLocomotionController locomotion;
        [InspectorName("玩家手部观测来源")] public NarutoVR.SealLab.SealLab handTracking;
        [InspectorName("交互手部观测最长年龄（秒）"), Range(.05f,.3f)] public float handSampleMaxAge = .15f;
        [InspectorName("道具远取距离（米）"), Min(.15f)] public float pickupRayReach = 3f;
        [InspectorName("腕饰菜单与教学卡")] public WristMenuController wristMenu;
        [InspectorName("玩家基础定义")] public RpgPlayerDefinition playerDefinition;
        [InspectorName("阶段路线与检查点")] public StageCheckpoint[] route = Array.Empty<StageCheckpoint>();

        public int StageCount => route.Length;
        public RpgStageDefinition StageAt(int i) => route[i].stage;
        public NavigationNode CheckpointAt(int i) => route[i].checkpoint;
        public RpgStageDefinition[] stages => Array.ConvertAll(route, row => row.stage);
        public NavigationNode[] checkpointNodes => Array.ConvertAll(route, row => row.checkpoint);

        public void ConfigureRoute(RpgStageDefinition[] definitions, NavigationNode[] nodes)
        {
            if (definitions == null || nodes == null || definitions.Length != nodes.Length)
                throw new ArgumentException("阶段与检查点数量不一致");
            route = new StageCheckpoint[definitions.Length];
            for (int i = 0; i < route.Length; i++)
                route[i] = new StageCheckpoint { stage = definitions[i], checkpoint = nodes[i] };
        }
        [Header("二、操作阈值")]
        [InspectorName("放下双手：低于头部（米）"), Range(.3f, 1)] public float lowHandsBelowHead = .55f;
        [InspectorName("官方基础手形配置"), Tooltip("官方逐指状态引擎与阈值；原始Curl伸直约180度，不使用归零弯曲角。")]
        public BasicHandPoseSettings handPoseSettings;
        [Header("三、进度与存档")]
        [InspectorName("直接开场时读取默认存档"), Tooltip("关闭时从本场景第一检查点开局。通过章节传送门进入时继承出发玩家。")]
        public bool autoLoad = true;
        [InspectorName("默认读档来源"), Tooltip("用于直接开场自动读取和手动读取默认存档。正式存档属于其他场景时，会先进入该场景再恢复。")]
        public CampaignSaveSource defaultSaveSource = CampaignSaveSource.LatestCampaign;
        [InspectorName("存档文件名"), Tooltip("保存到Application.persistentDataPath；不接受目录或绝对路径。")]
        public string saveFileName = "linear-rpg-v2.json";
        [InspectorName("战斗由房间区域管理"), Tooltip("由房间管理战斗，不以练习靶推进关卡，禁用训练预警攻击；靶复位时间由训练设施自行配置。")]
        public bool roomControlsEncounter;
        /// <summary>必须显式绑定的章节实现；其 Owner 必须指回当前控制器。</summary>
        [InspectorName("章节流程（必填）")]
        public RpgChapterFlow chapter;

        PlayerObj playerObject;
        public PlayerObj Entity => playerObject;
        public RpgPlayerState Player => playerObject ? playerObject.State : null;
        public PlayerModel Model => playerObject ? playerObject.Model : null;
        public IPlayerReadModel PlayerView => Model;
        public ProgressionController Growth { get; private set; }
        /// <summary>导出最近一次检查点的独立副本。正在重试写盘时，返回更新的待保存检查点。</summary>
        public RpgProgressData CaptureProgressSnapshot() => checkpoints?.CaptureLatest();

        /// <summary>技能知识、解锁或章节许可变化的版本号，供界面刷新缓存。</summary>
        public int ProgressRevision { get; private set; }
        /// <summary>最新进度已在会话生效，但仍等待磁盘保存。</summary>
        public bool CheckpointSavePending => checkpoints?.Pending == true;
        internal IEnumerable<string> StartingSkills => playerDefinition
            ? playerDefinition.StartingSkillIds
            : Array.Empty<string>();
        /// <summary>是否已了解该技能；此状态不代表拥有永久施放资格。</summary>
        public bool IsSkillDiscovered(string id) => Model != null && (Model.IsDiscovered(id) || Model.HasStageGrant(id) ||
            (chapter && Array.IndexOf(chapter.InitialDiscoveries, id) >= 0));
        /// <summary>是否永久解锁该技能。</summary>
        public bool IsSkillUnlocked(string id) => Model?.IsUnlocked(id) == true;
        /// <summary>玩家目录中的技能，永久解锁或获得当前临时授权即可施放；度力和冷却在提交时检查。</summary>
        public bool IsSkillAvailable(string id) => Model != null && runtimeSkills != null && runtimeSkills.TryGet(id, out var skill) &&
            skill.castEnabled && Model.CanUseSkill(id);
        /// <summary>技能或章节许可变化时使教学界面的缓存失效。</summary>
        internal void RefreshProgress() => ProgressRevision++;

        /// <summary>完成可选流程节点时触发，参数为规范化后的流程节点 ID。</summary>
        public event Action<string> FlowCompleted;

        public bool IsFlowDone(string id) => !string.IsNullOrWhiteSpace(id) && Model != null && Model.IsFlowDone(id.Trim());
        public bool IsFlowDone(FlowNodeSO node) => node && IsFlowDone(node.EffectiveId);
        public bool IsFlowDone(RpgStageDefinition stage) => stage && IsFlowDone(stage.stageId);

        public ProgressCommitResult MarkFlowCompleted(FlowNodeSO node) =>
            node ? MarkFlowCompleted(node.EffectiveId) : ProgressCommitResult.Rejected;

        public ProgressCommitResult MarkFlowCompleted(string flowId)
        {
            if (string.IsNullOrWhiteSpace(flowId)) return ProgressCommitResult.Rejected;
            string normalized = flowId.Trim();
            bool wasDone = IsFlowDone(normalized);
            var result = ApplyGrowthChange(
                candidate => candidate.CompleteFlow(normalized),
                current => current.IsFlowDone(normalized));
            if (!wasDone && result != ProgressCommitResult.Rejected && FlowCompleted != null)
            {
                foreach (Action<string> listener in FlowCompleted.GetInvocationList())
                {
                    try { listener(normalized); }
                    catch (Exception error) { Debug.LogWarning("流程完成监听异常：" + error.Message, this); }
                }
            }
            return result;
        }

        internal bool LastInteractionAudioHandled { get; private set; }

        internal void PublishInteractionFeedback(bool succeeded, string message, bool audioHandled = false)
        {
            if (!string.IsNullOrWhiteSpace(message))
                Status = message;
            LastInteractionAudioHandled = audioHandled;
            try
            {
                RpgFeedbackSignals.Raise(Feedback, succeeded ? RpgActionCue.Progress : RpgActionCue.Blocked, this);
            }
            finally
            {
                LastInteractionAudioHandled = false;
            }
        }

        ProgressCommitResult ApplyGrowthChange(Func<PlayerModel, bool> change, Func<PlayerModel, bool> alreadyApplied)
        {
            if (!CanAct || committingPlayerState || CastTransactionActive) return ProgressCommitResult.Rejected;
            if (alreadyApplied?.Invoke(Model) == true)
                return CheckpointSavePending ? ProgressCommitResult.PendingSave : ProgressCommitResult.Saved;
            committingPlayerState = true;
            try
            {
                var candidate = Model.ForkGrowth();
                if (!change(candidate) || !ValidateGrowth(candidate)) return ProgressCommitResult.Rejected;
                Model.AdoptGrowth(candidate);
                ApplyUpgrades();
                skills.RefreshAvailableSkills();
                QueueCheckpoint(CaptureSaveCandidate());
                return PersistCheckpoint(false) ? ProgressCommitResult.Saved : ProgressCommitResult.PendingSave;
            }
            finally { committingPlayerState = false; }
        }
        bool committingPlayerState;
        internal bool StateCommitInProgress => committingPlayerState;
        bool publishingCastFeedback;
        bool PublishingCast => publishingCastFeedback || (skills && skills.effects && skills.effects.IsPublishingCast);
        bool CastTransactionActive => publishingCastFeedback || (skills && skills.effects && skills.effects.IsCastingTransaction) ||
            (Player?.CastInProgress ?? false);
        readonly Queue<Action> confirmedCastCommands = new();

        // 确认监听不直接嵌套结算。下一次命令阶段按顺序重验；读档、倒下和离开场景清除旧命令。
        void RunConfirmedCastCommands()
        {
            int count = confirmedCastCommands.Count;
            while (count-- > 0 && confirmedCastCommands.Count > 0)
                confirmedCastCommands.Dequeue().Invoke();
        }
        public string Status { get; private set; } = "等待初始化";
        public string StageName => StageCount > StageIndex && StageAt(StageIndex) ? StageAt(StageIndex).displayName : "未配置阶段";
        public string SavePath { get; private set; }
        public int StageIndex => Model?.Chapter.StageIndex ?? 0;
        public double GameTime { get; private set; }
        public bool HazardsEnabled { get; private set; }
        bool CanEnterInitialStage => isActiveAndEnabled && initialized && startCalled && (!usesSkillResources || skillCatalogReady);
        public bool IsReady => CanEnterInitialStage && stageEntered;
        public bool CanRetryInitialCheckpoint => CanEnterInitialStage && !stageEntered && initialLandingFailed && !committingPlayerState;
        public bool CanRetrySkillAssembly => isActiveAndEnabled && usesSkillResources && assemblyFailed && skillLoad == null;
        public bool CanAct => IsReady && Player != null && Player.Alive && !paused && Time.timeScale > 0;
        public bool LastCastCreatedProjectile { get; private set; }
        /// <summary>目标文字由当前章节解释，RPG 不区分首章或训练场。</summary>
        public string ObjectiveStatus => chapter ? chapter.ObjectiveText : "未配置章节流程";
        internal HeldProjectileStatus? HeldProjectile => skills && skills.effects ? skills.effects.HeldProjectile : null;
        internal float? AttackWarningSeconds => chapter ? chapter.AttackWarningSeconds : null;
        public bool CampaignComplete => Model?.Chapter.CampaignComplete == true;

        RuntimeSkillCatalog runtimeSkills;
        IRpgProgressConstraint[] progressConstraints = Array.Empty<IRpgProgressConstraint>();
        IRpgCheckpointMigration checkpointMigration;
        IRpgCheckpointEquipment[] checkpointEquipment = Array.Empty<IRpgCheckpointEquipment>();
        IRpgStageInteractionContinuity stageInteractionContinuity;
        public RpgSkillShop SkillShop { get; private set; }
        internal RpgItemInventory ItemInventory { get; private set; }
        CheckpointSaveCoordinator checkpoints;
        RpgProgressData initialCheckpoint;
        string initialStatus;
        bool initialLandingFailed;
        double retryLandingAt;
        CancellationTokenSource skillLoad;
        bool usesSkillResources, assemblyFailed, startCalled;
        // 这些标记必须和模型、目录、检查点协调器一起随脚本域重建。
        [NonSerialized] bool initialized, skillCatalogReady, stageEntered;
        [NonSerialized] bool entryPrepared, entryBlocked, readLocalSave;
        PlayerInputController input;
        public PlayerInputController Input => input ??= new PlayerInputController(this);
        internal bool InputPaused => paused;
        internal bool MenuPaused => menuPaused;
        string suspendedStatus;
        SkillCatalog originalCatalog;
        bool osAppPaused, menuPaused, wasNavigation, wasUi;
        bool paused => osAppPaused || menuPaused;

        internal void SetMenuPaused(bool value)
        {
            if (menuPaused == value) return;
            menuPaused = value;
            if (value)
            {
                confirmedCastCommands.Clear();
                if (GlyphPen) GlyphPen.CancelIndexControl();
                if (skills)
                {
                    skills.CancelInputOnly();
                    if (skills.effects) skills.effects.ResetPushInput();
                }
                if (locomotion) locomotion.ResetInput();
            }
            else
            {
                Input.InvalidateRequests();
            }
        }
        public bool UiInputOwned => Input.UiOwnsInput;
        internal GlyphPenController GlyphPen { get; set; }
        internal bool GlyphBlocksCombat => GlyphPen && GlyphPen.BlocksCombat;
        public string MovementBlockReason => Input.MovementBlockReason;
        string lastMovementGate;
        int sprintProbeRemaining;
        double nextSprintProbeAt;
        bool lastSprintProbeClosed;
        string lastSprintProbeStatus;
        public string LastDebugMove { get; private set; }
        long activationSequence, damageSequence;
        readonly string sessionId = Guid.NewGuid().ToString("N");
        public string HandPoseStatus => Input.HandPoseStatus;
        public event Action<RpgActionCue> Feedback;
        /// <summary>进度、角色和落点全部恢复后通知章节重建场景，不负责逐句台词续播。</summary>
        public event Action CheckpointRestored;

#if UNITY_EDITOR
        // Unity 在 Play 模式脚本重载时保留私有字符串。即使会话关闭了自动读档，也能恢复最近的安全检查点。
        string reloadCheckpoint;
        bool reloadWritePending, reloadWritesBlocked;

        [UnityEditor.InitializeOnLoadMethod]
        static void RegisterReloadCheckpoint()
        {
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                if (!Application.isPlaying) return;
                foreach (var rpg in FindObjectsByType<LinearRpgController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    rpg.PrepareForScriptReload();
            };
        }

        void PrepareForScriptReload()
        {
            if (!initialized || checkpoints == null) return;
            var snapshot = checkpoints.CaptureLatest() ?? initialCheckpoint;
            if (snapshot != null) reloadCheckpoint = JsonUtility.ToJson(snapshot);
            reloadWritePending = checkpoints.Pending;
            reloadWritesBlocked = checkpoints.WritesBlocked;
            if (!usesSkillResources && runtimeSkills != null)
            {
                // 普通组件启停复用直引目录；脚本域重载前释放旧域拥有的技能副本。
                if (skills) skills.catalog = originalCatalog;
                runtimeSkills.Dispose();
                runtimeSkills = null;
            }
        }
#endif

        /// <summary>校验接线、建立运行时技能副本和玩家，再创建新进度或读取磁盘检查点。</summary>
        void Awake()
        {
            originalCatalog = skills ? skills.catalog : null;
            usesSkillResources = skillResources;
            if (!PrepareSessionEntry()) return;
            if (usesSkillResources) { SuspendSkillCatalog(); return; }
            AssembleDirectSkills();
        }

        bool PrepareSessionEntry()
        {
            if (entryPrepared) return !entryBlocked;
            entryPrepared = true;
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(reloadCheckpoint)) return true;
#endif
            if (ClaimGateEntry() || PrepareSaveEntry(defaultSaveSource, autoLoad, out readLocalSave))
                return true;
            entryBlocked = true;
            if (skills)
            {
                skills.enabled = false;
                if (skills.effects) skills.effects.enabled = false;
            }
            return false;
        }

        void AssembleDirectSkills()
        {
            try
            {
                if (skills) skills.catalog = originalCatalog;
                ValidateSetup();
                runtimeSkills = new RuntimeSkillCatalog(originalCatalog);
                InitializeSession(ReadStartupCheckpoint(originalCatalog.skills.Select(s => s.skillId),
                    originalCatalog.skills.Select(CooldownGroup)));
            }
            catch (Exception e)
            {
                Status = "线性RPG初始化失败：" + e.Message;
                Debug.LogError(Status, this);
                if (skills) skills.enabled = false;
                enabled = false;
            }
        }

        /// <summary>资源失败后显式重试；禁用、已就绪或正在进行的会话不再发起第二次加载。</summary>
        public bool RetrySkillAssembly()
        {
            if (!usesSkillResources || !isActiveAndEnabled || skillCatalogReady || skillLoad != null) return false;
            var attempt = new CancellationTokenSource();
            skillLoad = attempt;
            assemblyFailed = false;
            Status = "正在按 ID 装配玩家技能";
            AssembleSkills(attempt);
            return true;
        }

        async void AssembleSkills(CancellationTokenSource attempt)
        {
            RuntimeSkillCatalog prepared = null;
            try
            {
                var requestedManifest = skillResources;
                // v2 只依赖业务 ID、冷却组及数值上限。先读快照，装配完成后才提交到当前玩家。
                (RpgProgressData progress, string diagnostic) checkpoint = default;
                if (!initialized)
                {
                    if (!requestedManifest) throw new InvalidOperationException("缺少技能资源清单");
                    if (requestedManifest.Validate() is string error) throw new InvalidOperationException(error);
                    checkpoint = ReadStartupCheckpoint(requestedManifest.entries.Select(entry => entry.id),
                        requestedManifest.entries.Select(entry => entry.cooldownGroup));
                }
                prepared = await RuntimeSkillCatalog.LoadAsync(requestedManifest, attempt.Token);
                if (!this || !isActiveAndEnabled || !ReferenceEquals(skillLoad, attempt)) return;
                if (!requestedManifest || requestedManifest != skillResources)
                    throw new InvalidOperationException("装配期间技能资源清单已更换");
                if (!skills || !skills.effects) throw new InvalidOperationException("缺少技能输入或效果组件");
                runtimeSkills = prepared;
                prepared = null;
                skills.catalog = runtimeSkills.Catalog;
                ValidateSetup();
                if (!initialized) { InitializeSession(checkpoint); suspendedStatus = Status; }
                else { ApplyUpgrades(); RefreshProgress(); Status = suspendedStatus ?? chapter.InitialStatus; }
                skills.effects.enabled = true;
                skills.enabled = true;
                skills.InitializeMatcher();
                skills.BeginFreshPlayerInput(paused);
                Input.Invalidate();
                // 首次进入前恢复阶段与位置。启停重装只替换资源，保留当前玩家进度与位置。
                skillCatalogReady = true;
                if (stageEntered) SyncStageSkills();
                else if (startCalled) EnterInitialStage();
            }
            catch (Exception e)
            {
                if (this && ReferenceEquals(skillLoad, attempt))
                {
                    SuspendSkillCatalog();
                    assemblyFailed = true;
                    Status = "技能装配失败，可重试：" + e.Message;
                    Debug.LogError(Status + "\n" + e, this);
                }
            }
            finally
            {
                prepared?.Dispose();
                if (ReferenceEquals(skillLoad, attempt)) skillLoad = null;
                attempt.Dispose();
            }
        }

        void SuspendSkillCatalog()
        {
            if (skillCatalogReady) suspendedStatus = Status;
            skillCatalogReady = false;
            if (initialized && wristMenu) wristMenu.ResetForWorldChange();
            if (skills)
            {
                skills.enabled = false;
                skills.DetachPlayerMatcher();
                if (skills.effects) { skills.effects.ClearAll(); skills.effects.enabled = false; }
                skills.catalog = null;
            }
            runtimeSkills?.Dispose();
            runtimeSkills = null;
        }

        (RpgProgressData progress, string diagnostic) ReadStartupCheckpoint(IEnumerable<string> skillIds, IEnumerable<string> cooldownGroups)
        {
            ValidateSaveFileName();
            SavePath = ActiveSaveSlotContext.ResolveSaveFilePath(saveFileName);
            var store = new RpgSaveStore(UnityRpgSaveJson.Instance, SavePath, "linear-rpg-player", skillIds,
                playerDefinition ? playerDefinition.maxHealth : 100, playerDefinition ? playerDefinition.maxMana : 100,
                cooldownGroups, AcceptsLocalSaveLocation);
            checkpoints = new CheckpointSaveCoordinator(store, UnityRpgSaveJson.Instance);
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(reloadCheckpoint))
            {
                var snapshot = JsonUtility.FromJson<RpgProgressData>(reloadCheckpoint);
                if (reloadWritesBlocked) checkpoints.BlockWrites();
                if (!store.ValidateLoadedProgress(snapshot, out var reason))
                    return (null, "脚本重载前的检查点无效：" + reason);
                if (reloadWritePending) checkpoints.Queue(snapshot, Time.realtimeSinceStartupAsDouble);
                return (snapshot, "已恢复脚本重载前的检查点");
            }
#endif
            return ReadPreparedSave(readLocalSave);
        }

        void InitializeSession((RpgProgressData progress, string diagnostic) checkpoint)
        {
            playerObject = GetComponent<PlayerObj>();
            if (!playerObject) throw new InvalidOperationException("缺少玩家实体组件");
            playerObject.Initialize(playerDefinition);
            Model.Chapter.Configure(stages.Select(stage => stage.stageId));
            var runtimeCatalog = runtimeSkills.Catalog;
            skills.catalog = runtimeCatalog;
            if (!Model.Discover(chapter.InitialDiscoveries))
                throw new InvalidOperationException("角色初始知识 ID 无效或超出上限");
            var initial = Model.Export(Player.CaptureCheckpoint(GameTime), CheckpointAt(0).nodeId);
            Status = chapter.InitialStatus;
            if (HasGateEntry)
            {
                initial = BuildGateCheckpoint(initial);
                Status = "已继承传送前的玩家状态，从本章起点进入";
            }
            else if (checkpoint.progress != null || checkpoint.diagnostic != null)
            {
                if (checkpoint.progress != null) checkpointMigration?.MigrateCheckpoint(checkpoint.progress);
                if (ValidateProgress(checkpoint.progress))
                { initial = checkpoint.progress; Status = checkpoint.diagnostic ?? "已读取检查点"; }
                else { checkpoints.BlockWrites(); Status = "读取失败，当前使用临时新角色，已禁止覆盖原存档：" + (checkpoint.diagnostic ?? "阶段、奖励或检查点不属于当前关卡"); }
            }
            initialCheckpoint = initial;
            initialStatus = Status;
            Growth = new ProgressionController(ApplyGrowthChange);
            skills.enableOpenHandCancel = false;
            skills.effects.BindVitals(Player);
            skills.ActivationPolicy = this;
            skills.HasSkillPermission = IsSkillAvailable;
            skills.RefreshAvailableSkills();
            skills.GestureInputBlocked = () => !Input.CanCast(out _);
            skills.LeftNavigationPoseActive = () => locomotion && locomotion.LeftNavigationPoseActive;
            skills.VoiceInputBlocked = () => !Input.CanCast(out _);
            skills.InputGeneration = () => Input.Generation;
            skills.ExclusiveInputBlocked = () => Input.PassengerTransitActive || UiInputOwned || GlyphBlocksCombat;
            skills.VoiceOwnershipDetail = () => UiInputOwned ? "腕部界面：" + wristMenu.OwnershipReason :
                Input.CanCast(out var reason) ? "输入已恢复" : reason;
            skills.CancelOverride = CancelCasting;
            skills.DeferVoiceUntilLateUpdate = true;
            skills.effects.GameClock = () => GameTime;
            skills.effects.RightHandActionPolicy = () => CanAct && !Input.PassengerTransitActive && skills.isActiveAndEnabled && !UiInputOwned && !Input.InteractionOwnsHand &&
                !locomotion.NavigationActive && !locomotion.EncounterSlideActive;
            skills.effects.ThrowGripProvider = (left, settings) => Input.ReadThrowGrip(left, settings, Time.realtimeSinceStartupAsDouble);
            locomotion.GameClock = () => GameTime;
            locomotion.encounterModesEnabled = true;
            locomotion.RefreshAuthoredMarkers();
            locomotion.LoadExplorationPreference();
            skills.effects.ProjectileLaunched += OnProjectileLaunched;
            locomotion.CancelRequested += CancelCasting;
            locomotion.Moved += OnMoved;
            if (!GetComponent<RpgDamageReceiver>()) gameObject.AddComponent<RpgDamageReceiver>();
            initialized = true;
#if UNITY_EDITOR
            reloadCheckpoint = null;
#endif
        }

        void Start()
        {
            if (Debug.isDebugBuild && File.Exists(Path.Combine(Application.persistentDataPath, "pico-sprint-trace.enable")))
                sprintProbeRemaining = 320;
            startCalled = true;
            GameSettingsService.ApplyCurrentToRuntime();
            GameplayUIBootstrap.EnsureForGameplay(this);
            if (CanEnterInitialStage) EnterInitialStage();
        }

        public bool RetryInitialCheckpoint() => CanRetryInitialCheckpoint && EnterInitialStage();

        bool EnterInitialStage()
        {
            if (stageEntered || committingPlayerState || !CanEnterInitialStage) return false;
            committingPlayerState = true;
            try
            {
                initialLandingFailed = !ApplyCheckpoint(initialCheckpoint, true);
                if (initialLandingFailed) retryLandingAt = Time.realtimeSinceStartupAsDouble + 1;
                else
                {
                    var landed = initialCheckpoint;
                    initialCheckpoint = null;
                    ReleasePreparedSave();
                    if (HasGateEntry || pendingInitialSlotSave)
                    {
                        if (HasGateEntry) ClearGateEntry();
                        pendingInitialSlotSave = false;
                        QueueCheckpoint(landed);
                        PersistCheckpoint(false);
                    }
                }
                return !initialLandingFailed;
            }
            finally { committingPlayerState = false; }
        }

        void LateUpdate()
        {
            if (!IsReady)
            {
                if (GlyphPen) { GlyphPen.CancelIndexControl(); GlyphPen.Finish(); }
                if (wristMenu && (wristMenu.RightHandStatusVisible ||
                    (wristMenu.PanelOpen && wristMenu.PanelKind == WristPanelKind.SkillStatus)))
                    wristMenu.ResetForWorldChange();
                if (CanRetryInitialCheckpoint && !paused && Time.timeScale > 0 && Time.realtimeSinceStartupAsDouble >= retryLandingAt)
                    RetryInitialCheckpoint();
                return;
            }
            RunConfirmedCastCommands();
            if (checkpoints.RetryDue(Time.realtimeSinceStartupAsDouble)) RunCheckpointCommand(() => PersistCheckpoint(true));
            if (!paused && Time.timeScale > 0) { GameTime += Time.deltaTime; Player.Tick(GameTime); }
            double sampleTime = Time.realtimeSinceStartupAsDouble;
            var frame = Input.SampleHands(sampleTime);
            if (UIManager.HasInstance && UIManager.Instance.HasBlockingMenuOpen)
                UIManager.Instance.StepHandInput(Input.LatestHand, sampleTime, locomotion ? locomotion.rigRoot : null);
            if (GlyphPen) GlyphPen.Observe(Input.LatestHand, sampleTime);
            if (wristMenu && wristMenu.isActiveAndEnabled)
                UpdateWristUi(frame,Input.LatestHand,paused || Time.timeScale <= 0 || Input.PassengerTransitActive || Input.InteractionOwnsHand || skills.effects.HasOccupiedHand || (!Player.Alive && !wristMenu.wornDevice),Time.realtimeSinceStartupAsDouble);
            else SyncWristOwnership(); // A menu disabled while active also returns gameplay ownership.
            var gate = MovementBlockReason;
            if (gate != lastMovementGate)
            {
                skills.TraceCast("movement_gate", gate ?? "移动输入已恢复");
                lastMovementGate = gate;
            }
            // Skip the whole locomotion recognizer: its low-hands cancellation runs before blockActions.
            bool movementProcessed = !UiInputOwned && !Input.PassengerTransitActive;
            double movementAt = Time.realtimeSinceStartupAsDouble;
            var movementOrigin = sprintProbeRemaining > 0 && locomotion.rigRoot ? locomotion.rigRoot.position : Vector3.zero;
            if (movementProcessed) ProcessMovementFrame(frame, gate != null, movementAt);
            if (sprintProbeRemaining > 0) TraceSprintProbe(frame, movementAt, movementProcessed, gate, movementOrigin);
            if (GlyphPen) GlyphPen.Advance(sampleTime);
            bool navigating = locomotion.NavigationActive;
            if (navigating != wasNavigation) { Input.InvalidateRequests(); skills.CancelInputOnly(); }
            wasNavigation = navigating;
            // Suppress release on death/pause only: a held fireball still owns forward push during navigation.
            skills.effects.PushInputSuppressed = !CanAct || Input.PassengerTransitActive || UiInputOwned || GlyphBlocksCombat;
            // A spawned projectile already owns the release gesture. Residual two-hand seal protection
            // must not clear its trajectory while hands separate (or the left hand goes out of view).
            skills.effects.ThrowInputSuppressed = !CanAct || Input.PassengerTransitActive || UiInputOwned || GlyphBlocksCombat || (locomotion.SealProtectionActive && !skills.effects.HasHeldObject);

        }

        void TraceSprintProbe(NavigationHandInput frame, double now, bool processed, string gate, Vector3 origin)
        {
            string status = gate ?? locomotion.Status;
            bool changed = status != lastSprintProbeStatus || frame.leftClosed != lastSprintProbeClosed;
            if (!changed && now < nextSprintProbeAt) return;
            // Don't burn the entire 320-entry budget sitting idle at spawn; sample idle every 2s, transitions immediately.
            nextSprintProbeAt = now + (status.StartsWith("移动停止：手部追踪中断", StringComparison.Ordinal) ? 2.0 : .15);
            lastSprintProbeStatus = status;
            lastSprintProbeClosed = frame.leftClosed;
            sprintProbeRemaining--;
            float distance = locomotion.rigRoot ? Vector3.Distance(origin, locomotion.rigRoot.position) : 0;
            float wristHeight = locomotion.head ? frame.leftWrist.y - locomotion.head.position.y : 0;
            skills.TraceCast("pico_sprint_probe", $"状态={status}；战斗={locomotion.EncounterCombat}；探索方式={locomotion.ExplorationModeName}；" +
                $"采纳移动={processed}；腕匣={UiInputOwned}；结印保护={locomotion.SealProtectionActive}；" +
                $"腕有效={frame.leftValid}；左腕相对头高={wristHeight:F3}m；腕观测年龄={(now - frame.leftObserved) * 1000:F1}ms；" +
                $"指向={frame.leftPointing || frame.leftNavigationPointing}；射线有效={frame.leftRayValid}；" +
                $"闭拳={frame.leftClosed}；张手={frame.leftOpen}；未确认={frame.leftPoseUnconfirmed}；" +
                $"拳水平量={Vector3.ProjectOnPlane(frame.leftFistDirection, Vector3.up).magnitude:F2}；" +
                $"距上次行走姿态={(now - locomotion.LastPointWalkAt) * 1000:F1}ms；位移={distance:F4}m；{Input.HandPoseStatus}",
                inputTime: frame.leftObserved);
        }

        internal void ProcessMovementFrame(NavigationHandInput frame, bool blocked, double now)
        {
            var pen = GlyphPen;
            bool drawingDodge = locomotion.EncounterCombat &&
                !locomotion.EncounterSlideActive && pen && pen.CanYieldDrawingToDodge && !skills.effects.HasOccupiedHand;
            locomotion.ProcessInput(frame, Input.RightHandBlocksMotionGesture, blocked, now, drawingDodge);
            if (drawingDodge && locomotion.EncounterSlideActive) pen.Finish();
        }

        // Let a confirmed wrist press interrupt pending navigation, never a held spell.
        // The tap observer still receives approach samples so contact can be confirmed without
        // reserving input in advance; all resets belong to the actual ownership transition.
        public void UpdateWristUi(NavigationHandInput frame,PlayerHandObservation ui,bool hardBlocked,double now)
        {
            if (!IsReady) return;
            bool confirmed=wristMenu.PrepareWristTap(ui,hardBlocked,now);
            bool sealBusy=!confirmed && !UiInputOwned && !wristMenu.PanelOpen && !wristMenu.State.LauncherOpen && (locomotion.SealProtectionActive ||
                (frame.leftValid && frame.rightValid && Vector3.Distance(frame.leftWrist,frame.rightWrist)<locomotion.gestures.sealEnterDistance));
            string blocked = hardBlocked ? (Input.InteractionOwnsHand || (skills && skills.effects && skills.effects.HasOccupiedHand) ? "手上有持有物" : "角色当前不能行动") :
                !confirmed && locomotion.NavigationActive ? "导航操作中" : sealBusy ? "双手处于结印保护范围" : null;
            wristMenu.Tick(ui,this,blocked!=null,now,blocked);
            SyncWristOwnership();
        }

        void SyncWristOwnership()
        {
            bool owns=UiInputOwned;
            if(owns==wasUi)return;
            Input.InvalidateRequests();
            wasUi=owns;
            if(skills){skills.CancelInputOnly();skills.InvalidateEarlierVoice();}
            locomotion.ResetInput();
        }

        public bool DebugCast(string skillId) => IsReady && runtimeSkills.TryGet(skillId, out var skill) && skills.effects.TryCast(skill);

        SkillCastResult ISkillActivationPolicy.TryActivate(SkillDefinition skill) => TryActivate(skill);
        string ISkillActivationPolicy.ActivationStatus => Status;

        SkillCastResult TryActivate(SkillDefinition skill)
        {
            if (PublishingCast) { confirmedCastCommands.Enqueue(() => TryActivate(skill)); return SkillCastResult.Rejected(SkillCastFailure.Deferred, "已排到下个命令阶段"); }
            if (CastTransactionActive || committingPlayerState) return SkillCastResult.Rejected(SkillCastFailure.Busy, "上一个玩家命令尚未结束");
            if (!IsReady || !CanAct) return Deny(Player != null && !Player.Alive ? SkillCastFailure.Dead : SkillCastFailure.NotReady, "当前无法施法");
            if (!skill || !skills.ConfiguredSkills.Contains(skill)) return Deny(SkillCastFailure.InvalidRequest, "技能不属于当前玩家");
            if (!Input.CanCast(out var blocked)) return Deny(SkillCastFailure.InputBlocked, blocked);
            if (!IsSkillAvailable(skill.skillId))
                return Deny(SkillCastFailure.NotPermitted, $"{skill.displayName}尚未解锁，也未获得临时授权");
            string request = sessionId + ":cast:" + (++activationSequence);
            int previousProjectile = skills.effects.HeldProjectileInstanceId;
            var result = skills.effects.CommitCast(skill, Player, request, skill.manaCost, GameTime,
                () => CanAct && Input.CanCast(out _) && IsSkillAvailable(skill.skillId));
            bool accepted = result.Confirmed;
            LastCastCreatedProjectile = accepted && skills.effects.HeldProjectileInstanceId != 0 &&
                skills.effects.HeldProjectileInstanceId != previousProjectile;
            Status = accepted ? $"{skill.displayName}已施放，消耗 {skill.manaCost:0.#} 度力" : result.Detail;
            publishingCastFeedback = accepted;
            try { RpgFeedbackSignals.Raise(Feedback, accepted ? RpgActionCue.CastReady : RpgActionCue.Blocked, this); }
            finally { publishingCastFeedback = false; }
            return result;

            SkillCastResult Deny(SkillCastFailure failure, string detail)
            {
                Reject(detail);
                return SkillCastResult.Rejected(failure,detail);
            }
        }

        public void CancelCasting()
        {
            if (GlyphBlocksCombat) return;
            if (committingPlayerState) return;
            if (PublishingCast) { confirmedCastCommands.Enqueue(CancelCasting); return; }
            if (!Input.CanCancel(out _)) return;
            Input.Invalidate();
            bool pendingCast = skills.PendingBeforeVoiceCancel || skills.Engine?.HasPendingCast == true;
            skills.CancelInputOnly();
            bool released = skills.effects.CancelUnreleased();
            locomotion.CancelPendingNavigation();
            if (!pendingCast && !released) return;
            Status = "已取消施法并收起手中法宝。度力和冷却按已使用的术式结算。";
            RpgFeedbackSignals.Raise(Feedback, RpgActionCue.Cancelled, this);
        }

        public bool DebugMove(bool dodge, Vector2 direction)
        {
            if (committingPlayerState) return false;
            bool moved = !Input.CanMove(dodge, out string reason) ? Reject(reason) : dodge
                ? locomotion.TryDebugDodge(direction, Time.realtimeSinceStartupAsDouble)
                : locomotion.TryDebugStep(direction, Time.realtimeSinceStartupAsDouble);
            LastDebugMove = reason ?? locomotion.Status;
            skills?.TraceCast("movement_debug", LastDebugMove);
            return moved;
        }

        public bool ReceiveDamage(string hitId, float amount) => ReceiveDamage(hitId, amount, null);

        internal bool ReceiveDamage(string hitId, float amount, out PlayerDamageResult result) =>
            ReceiveDamage(hitId, amount, null, out result);

        internal bool ReceiveDamage(string hitId, float amount, EnemyAttackHit? attack) =>
            ReceiveDamage(hitId, amount, attack, out _);

        bool ReceiveDamage(string hitId, float amount, EnemyAttackHit? attack, out PlayerDamageResult damage)
        {
            damage = default;
            if (PublishingCast)
            {
                confirmedCastCommands.Enqueue(() => ReceiveDamage(hitId, amount, attack));
                return false;
            }
            bool canAct = CanAct && !committingPlayerState && !CastTransactionActive;
            if (canAct && attack.HasValue && locomotion && locomotion.TryAvoidEnemyHit(Player, hitId, amount, GameTime))
                return false;
            bool accepted = canAct && playerObject.TryReceiveDamage(hitId, amount, GameTime, out damage, attack?.TryPlayHealthHit);
            if (skills && skills.enableCastTrace)
            {
                float after = Player?.Health ?? 0;
                string source = "直接伤害";
                if (attack is EnemyAttackHit hit && hit.Source)
                {
                    var attacks = hit.Source.Attacks;
                    string move = attacks != null && hit.AttackIndex >= 0 && hit.AttackIndex < attacks.Length
                        ? attacks[hit.AttackIndex]?.displayName : null;
                    source = $"{hit.Source.name}/{move ?? hit.AttackIndex.ToString()}";
                }
                string outcome = accepted ? "已结算" : playerObject && playerObject.HasReceivedDamage(hitId) ? "重复命中" :
                    canAct ? "未接受" : "玩家不可行动";
                skills.TraceCast(accepted ? "player_damage" : "player_damage_rejected",
                    $"来源={source} 结果={outcome} 原始={amount:0.##} 护盾吸收={damage.Absorbed:0.##} " +
                    $"HP={after + damage.HealthLost:0.##}→{after:0.##} hitId={hitId}");
            }
            if (!accepted) return false;
            if (damage.Absorbed > 0) skills.effects.PresentShieldHit(damage.Absorbed);
            Status = $"受到 {damage.Requested:0} 伤害，护盾吸收 {damage.Absorbed:0}，生命损失 {damage.HealthLost:0}";
            RpgFeedbackSignals.Raise(Feedback, RpgActionCue.Damage, this);
            if (!Player.Alive)
            {
                confirmedCastCommands.Clear();
                skills.CancelInputOnly(); skills.effects.ClearOnPlayerDeath(); locomotion.ResetInput();
                Status = "角色已倒下。恢复检查点后重试；头部追踪保持正常。";
            }
            return true;
        }
        public void DebugDamage(float amount) => ReceiveDamage(sessionId + ":debug-hit:" + (++damageSequence), amount);

        /// <summary>安全刷出已排队的待写检查点，不因菜单暂停或玩家倒下而拒刷，也不覆写未提交状态。</summary>
        public bool FlushPendingCheckpoint() => !CheckpointSavePending || PersistCheckpoint(true);

        /// <summary>捕获当前阶段、技能和角色资源；正式写盘成功后才更新最后成功快照。</summary>
        public bool SaveCheckpoint()
        {
            if (PublishingCast) { confirmedCastCommands.Enqueue(() => SaveCheckpoint()); return false; }
            return RunCheckpointCommand(SaveCurrentState);
        }

        bool SaveCurrentState()
        {
            if (!CanAct) return Reject("仅存活且未暂停时可保存检查点");
            var candidate = CaptureSaveCandidate();
            QueueCheckpoint(candidate);
            return PersistCheckpoint(false);
        }

        /// <summary>复制当前进度，补入章节检查点与资源，避免保存快照继续跟随会话变化。</summary>
        RpgProgressData CaptureSaveCandidate()
        {
            var snapshot = Player.CaptureCheckpoint(GameTime);
            foreach (var equipment in checkpointEquipment) equipment.CaptureEquipment(snapshot);
            return Model.Export(snapshot, CurrentStageCheckpoint.nodeId);
        }

        /// <summary>排队保存最新快照；后来的有效进度覆盖更早快照，避免重试把玩家回滚。</summary>
        void QueueCheckpoint(RpgProgressData candidate)
        {
            StampSaveScene(candidate);
            checkpoints.Queue(candidate, Time.realtimeSinceStartupAsDouble);
            RefreshProgress();
        }

        /// <summary>校验并持久化快照；失败保留诊断与待重试状态，不假报保存成功。</summary>
        bool PersistCheckpoint(bool retry)
        {
            if (!CheckpointSavePending) return true;
            if (!checkpoints.TryWrite(Time.realtimeSinceStartupAsDouble, out string reason))
            {
                if (retry) return false;
                return Reject(checkpoints.WritesBlocked ? reason : "进度在本次游戏中已生效，等待存档：" + reason);
            }
            RefreshProgress();
            WriteActiveSlotMetadata();
            Status = "检查点已保存（固定节点、角色进度、HP/MP和剩余CD）；临时效果与敌人血量不保存";
            RpgFeedbackSignals.Raise(Feedback, RpgActionCue.Progress, this);
            return true;
        }

        /// <summary>
        /// 从磁盘或本轮待保存状态恢复；先验证进度和落点，再替换角色状态并通知章节。
        /// 恢复的是阶段检查点，阶段内未保存的目标与临时效果会重置。
        /// </summary>
        public bool RestoreCheckpoint()
        {
            if (PublishingCast) { confirmedCastCommands.Enqueue(() => RestoreCheckpoint()); return false; }
            return RunCheckpointCommand(RestoreSavedState);
        }

        /// <summary>按 Inspector 指定来源读档，必要时进入该存档所属场景。</summary>
        public bool LoadDefaultSave() => LoadSelectedSave(defaultSaveSource);

        [ContextMenu("运行时读取默认存档")]
        void LoadDefaultSaveFromInspector()
        {
            if (Application.isPlaying) LoadDefaultSave();
        }

        NavigationNode activeAlternateCheckpoint;
        NavigationNode AlternateCheckpointAt(int stage) => stage >= 0 && stage < route.Length ? route[stage].alternateCheckpoint : null;
        public NavigationNode CurrentStageCheckpoint => !CampaignComplete && activeAlternateCheckpoint &&
            activeAlternateCheckpoint == AlternateCheckpointAt(StageIndex) ? activeAlternateCheckpoint : SaveNode(StageIndex, CampaignComplete);

        /// <summary>抵达阶段内另一个实体安全落点。保存角色完整快照，仍然保留本阶段的目标和奖励。</summary>
        public bool TryActivateStageCheckpoint(NavigationNode node)
        {
            if (!node || !CanAct || CampaignComplete || node != AlternateCheckpointAt(StageIndex)) return false;
            if (node == activeAlternateCheckpoint) return true;
            return RunCheckpointCommand(() =>
            {
                activeAlternateCheckpoint = node;
                return SaveCurrentState();
            });
        }

        bool RunCheckpointCommand(Func<bool> command)
        {
            if (!IsReady || committingPlayerState || CastTransactionActive) return false;
            committingPlayerState = true;
            try { return command(); }
            finally { committingPlayerState = false; }
        }

        bool RestoreSavedState()
        {
            if (paused || Time.timeScale <= 0) return Reject("暂停时不能恢复检查点");
            if (!checkpoints.TryReadForRestore(out var restored, out string reason)) return Reject(reason);
            if (TryRouteForeignCheckpoint(restored, out bool scheduled)) return scheduled;
            checkpointMigration?.MigrateCheckpoint(restored);
            return ApplyCheckpoint(restored, false);
        }

        bool ApplyCheckpoint(RpgProgressData restored, bool initial)
        {
            if (!ValidateProgress(restored) || restored.checkpoint.health <= 0) return Reject("检查点无效或生命为零，未改变当前状态");
            NavigationNode node = FindCheckpoint(restored.checkpointId);
            if (!locomotion.TryPrepareCheckpointLanding(node, out var delta))
            {
                string reason = "检查点落地失败：" + locomotion.Status;
                if (!initial) return Reject(reason);
                Status = reason + "；等待落点可用";
                return false;
            }
            // Entry grants also apply to checkpoints written before a chapter introduced a skill.
            var unlocked = restored.unlockedSkillIds;
            if (chapter.entrySkills.Length > 0)
            {
                unlocked = unlocked.Union(chapter.entrySkills.Select(skill => skill.skillId)).ToList();
                if (unlocked.Count > RpgDataRules.MaximumEntries) return Reject("本章入场术法超过存档上限");
            }
            if (!Player.RestoreCheckpoint(restored.checkpoint, GameTime, out string error)) return Reject(error);
            confirmedCastCommands.Clear();
            Input.Invalidate();
            restored.unlockedSkillIds = unlocked;
            Model.RestoreGrowth(restored);
            activeAlternateCheckpoint = !CampaignComplete && node == AlternateCheckpointAt(StageIndex) ? node : null;
            checkpoints.SetRestored(restored); ApplyUpgrades();
            RefreshProgress();
            skills.CancelInputOnly(); skills.effects.ClearAll(); locomotion.ResetInput();
            locomotion.CommitCheckpointLanding(node, delta);
            foreach (var equipment in checkpointEquipment) equipment.RestoreEquipment(restored.checkpoint);
            stageEntered = true;
            SyncStageSkills();
            ApplyStage();
            Status = initial ? initialStatus : "已恢复检查点；阶段目标重置，临时效果已清理";
            RpgFeedbackSignals.Raise(Feedback, RpgActionCue.Progress, this);
            if (CheckpointRestored != null)
                foreach (Action listener in CheckpointRestored.GetInvocationList())
                    try { listener(); } catch (Exception listenerError) { Debug.LogWarning("检查点恢复监听异常：" + listenerError, this); }
            return true;
        }

        /// <summary>把手动推进请求交给已绑定章节；RPG 不自行判定训练靶或教学条件。</summary>
        public bool TryAdvanceStage()
        {
            if (!IsReady) return false;
            if (PublishingCast)
            {
                int requestedStage = StageIndex;
                confirmedCastCommands.Enqueue(() => { if (requestedStage == StageIndex) TryAdvanceStage(); });
                return false;
            }
            if (CastTransactionActive || committingPlayerState) return false;
            if (!CanAct || !chapter || !chapter.isActiveAndEnabled) return Reject("章节当前不能推进");
            return chapter.TryAdvanceStage(out string reason) || Reject(reason);
        }

        /// <summary>只接受当前章节的有效完成请求，统一结算阶段奖励并保存检查点。</summary>
        public bool CompleteChapterObjective(RpgChapterFlow source) => CompleteChapterObjective(source, null);

        internal bool CompleteChapterObjective(RpgChapterFlow source, NavigationNode travelTo)
        {
            if (source != chapter || !source || !source.isActiveAndEnabled || source.Owner != this || !CanAct || committingPlayerState || CastTransactionActive || CampaignComplete || !source.ObjectiveMet) return false;
            committingPlayerState = true;
            try { return CommitStage(StageAt(StageIndex), travelTo); }
            finally { committingPlayerState = false; }
        }

        /// <summary>统一发放一次阶段奖励、更新技能和阶段，然后保存；章节不得自行重复结算。</summary>
        bool CommitStage(RpgStageDefinition stage, NavigationNode travelTo)
        {
            var next = Model.ForkGrowth();
            if (!next.ClaimStage(stage.stageId, stage.rewardCurrency, stage.EffectiveUnlockSkillIds)) return Reject("此阶段奖励已领取或进度已达上限");
            if (!ValidateGrowth(next)) return Reject("阶段奖励或检查点不符合当前章节");
            if (travelTo && !locomotion.TryRestoreCheckpoint(travelTo))
                return Reject("下一检查点被阻挡，阶段与奖励保持原样：" + locomotion.Status);
            Model.AdoptGrowth(next);
            activeAlternateCheckpoint = null;
            SyncStageSkills();
            confirmedCastCommands.Clear();
            skills.CancelInputOnly(); skills.effects.ClearAll(); locomotion.ResetInput();
            if (chapter.RestoreVitalsOnStageComplete) Player.Respawn(GameTime);
            QueueCheckpoint(CaptureSaveCandidate());
            if (!CampaignComplete)
            {
                ApplyStage(stageInteractionContinuity?.RetainInteractionAfter(stage));
            }
            else
            {
                HazardsEnabled = false;
                SetEncounterCombat(false);
                chapter.RefreshStageGuidance();
            }
            PersistCheckpoint(false);
            Status = (CampaignComplete ? "全部线性试炼完成" : "进入「" + StageName + "」") + $"；获得 {stage.rewardCurrency} 货币" +
                (Status.StartsWith("检查点已保存", StringComparison.Ordinal) ? "；进度已保存" : "；" + Status);
            return true;
        }

        readonly HashSet<UnityEngine.Object> combatSources = new();

        // The stage/training controls share the session's request. Each room and drill owns its own.
        public void SetEncounterCombat(bool combat) => RequestEncounterCombat(this, combat);

        internal void RequestEncounterCombat(UnityEngine.Object source, bool requested)
        {
            if (requested)
            {
                if (!initialized || !source || !isActiveAndEnabled) return;
                combatSources.Add(source);
            }
            else combatSources.Remove(source);

            bool combat = combatSources.Count > 0;
            if (!locomotion || locomotion.EncounterCombat == combat) return;
            bool carryDrawingWrist = combat && GlyphPen && GlyphPen.CanYieldDrawingToDodge &&
                MovementBlockReason == null && !skills.effects.HasOccupiedHand;
            locomotion.SetEncounterCombat(combat, carryDrawingWrist);
            if (skills) skills.TraceCast("locomotion_mode", combat ? "进入战斗" : "进入探索");
        }
        void OnProjectileLaunched() => locomotion.NotifyProjectileLaunched(Time.realtimeSinceStartupAsDouble);
        public void ToggleHazards()
        {
            if (!IsReady) return;
            if (roomControlsEncounter) { HazardsEnabled = false; Status = "战斗房间模式不启用练习区预警攻击"; return; }
            HazardsEnabled = !HazardsEnabled; Status = HazardsEnabled ? "攻击预警已开启" : "攻击预警已关闭";
        }

        RpgStageDefinition skillStage;

        RpgStageDefinition CurrentSkillStage => IsReady && chapter && chapter.isActiveAndEnabled && !CampaignComplete
            ? StageAt(StageIndex) : null;

        internal void SyncStageSkills()
        {
            if (skillStage == CurrentSkillStage)
            {
                if (skills) skills.RefreshAvailableSkills(); // Same-stage restore can replace permanent unlocks.
                return;
            }
            ExitSkillStage();
            // 退出事件的监听器可能在同一帧停用章节。
            var next = CurrentSkillStage;
            if (!next || skillStage) return;
            Model.SetStageGrants(chapter.StageSkillGrants(StageIndex));
            skillStage = next;
            skills.RefreshAvailableSkills();
            RefreshProgress();
            EventCenter.Publish(PlayerEvents.StageEntered, new PlayerStageNotice(Entity, next));
        }

        void ExitSkillStage()
        {
            if (!skillStage) return;
            var previous = skillStage;
            skillStage = null;
            Model?.SetStageGrants(Array.Empty<string>());
            if (skills) skills.RefreshAvailableSkills();
            RefreshProgress();
            EventCenter.Publish(PlayerEvents.StageExited, new PlayerStageNotice(Entity, previous));
        }

        /// <summary>通知当前章节重建阶段目标，再设置通用战斗模式及训练预警开关。</summary>
        void ApplyStage(UnityEngine.Object retainedInteraction = null)
        {
            Input.Invalidate(retainedInteraction);
            chapter.OnStageEntered();
            chapter.RefreshStageGuidance();
            if (!roomControlsEncounter) SetEncounterCombat(!CampaignComplete && StageAt(StageIndex).startsInCombat);
            HazardsEnabled = !roomControlsEncounter && !CampaignComplete && StageAt(StageIndex).enableHazards;
        }
        /// <summary>由技能副本管理器按各自 ID 重建等级效果，不在会话中识别具体术式。</summary>
        void ApplyUpgrades() => runtimeSkills?.ApplyLevels(Model.SkillLevel);
        void OnMoved(Vector3 delta)
        {
            if (!skills) return;
            if (wristMenu && !locomotion.ContinuousMotionActive) wristMenu.ResetForWorldChange();
            skills.CancelInputOnly();
            if (skills.effects) skills.effects.ResetPushInput();
        }
        static string CooldownGroup(SkillDefinition s) => string.IsNullOrEmpty(s.cooldownGroup) ? s.skillId : s.cooldownGroup;
        /// <summary>通关优先使用章节专属终点，其余情况使用对应阶段的检查点。</summary>
        NavigationNode SaveNode(int stage, bool complete) => complete && chapter && chapter.FinalCheckpoint
            ? chapter.FinalCheckpoint : CheckpointAt(stage);
        NavigationNode FindCheckpoint(string id) => chapter && chapter.FinalCheckpoint && chapter.FinalCheckpoint.nodeId == id
            ? chapter.FinalCheckpoint : checkpointNodes.FirstOrDefault(n => n && n.nodeId == id) ??
                route.Select(row => row.alternateCheckpoint).FirstOrDefault(n => n && n.nodeId == id);
        bool Reject(string reason) { Status = reason; RpgFeedbackSignals.Raise(Feedback, RpgActionCue.Blocked, this); return false; }
        /// <summary>验证顺序阶段、奖励、技能和落点，再调用扩展模块校验，不自行解释物品或商店规则。</summary>
        bool ValidateProgress(RpgProgressData p)
        {
            if (p == null || !checkpoints.Validate(p, out _) || p.checkpoint.health <= 0) return false;
            var candidate = new PlayerModel(Player);
            candidate.Chapter.CopyRoute(Model.Chapter);
            candidate.RestoreGrowth(p);
            if (!ValidateGrowth(candidate)) return false;
            int stage = candidate.Chapter.StageIndex;
            bool complete = candidate.Chapter.CampaignComplete;
            var alternate = complete ? null : AlternateCheckpointAt(stage);
            return SaveNode(stage, complete).nodeId == p.checkpointId || (alternate && alternate.nodeId == p.checkpointId);
        }

        bool ValidateGrowth(PlayerModel candidate)
        {
            if (!candidate.HasConsistentStageRewards() ||
                !SaveNode(candidate.Chapter.StageIndex, candidate.Chapter.CampaignComplete)) return false;
            bool IsUnknown(string id) => !runtimeSkills.TryGet(id, out _);
            if (candidate.DiscoveredSkills.Any(IsUnknown) || candidate.UnlockedSkills.Any(IsUnknown)) return false;
            for (int i = 0; i < candidate.Chapter.CompletedStages.Count; ++i)
                if (StageAt(i).EffectiveUnlockSkillIds.Any(id => !candidate.IsUnlocked(id))) return false;
            return progressConstraints.All(module => module.ValidateProgress(candidate));
        }

        /// <summary>检查通用必需接线，再调用章节专属校验；缺少章节时直接拒绝初始化。</summary>
        void ValidateSetup()
        {
            if (handTracking && skills) skills.BindPlayerTracking(handTracking);
            if (!handPoseSettings || handPoseSettings.Validate() is string) throw new InvalidOperationException("缺少或无效的官方基础手形配置");
            if (!skills || !skills.catalog || !skills.effects || !skills.lab || !locomotion || !locomotion.head) throw new InvalidOperationException("缺少技能、效果、骨骼或导航接线");
            var errors = skills.catalog.Validate(); if (errors.Count != 0) throw new InvalidOperationException(string.Join("；", errors));
            if (!chapter) throw new InvalidOperationException("必须配置章节流程");
            checkpointEquipment = GetComponents<IRpgCheckpointEquipment>();
            checkpointMigration = GetComponents<IRpgCheckpointMigration>().SingleOrDefault();
            stageInteractionContinuity = GetComponents<IRpgStageInteractionContinuity>().SingleOrDefault();
            if (stages.Length == 0 || checkpointNodes.Length != stages.Length) throw new InvalidOperationException("阶段或检查点配置不完整");
            var ids = new HashSet<string>();
            foreach (var stage in stages)
            {
                if (!stage || string.IsNullOrWhiteSpace(stage.stageId)) throw new InvalidOperationException("路线缺少有效的阶段资产或 ID");
                if (!ids.Add(stage.stageId)) throw new InvalidOperationException("路线阶段 ID 重复：" + stage.stageId);
                if (stage.rewardCurrency < 0 || stage.unlockSkillIds == null ||
                    (stage.unlockSkills != null && stage.unlockSkills.Any(s => !s || string.IsNullOrWhiteSpace(s.skillId))) ||
                    stage.EffectiveUnlockSkillIds.Any(id => !skills.catalog.skills.Any(s => s.skillId == id)))
                    throw new InvalidOperationException("阶段奖励无效或含未知技能：" + stage.stageId);
            }
            for (int i = 0; i < StageCount; i++)
                if (!CheckpointAt(i)) throw new InvalidOperationException("阶段缺少检查点：" + StageAt(i).stageId);
            if (playerDefinition && playerDefinition.startingSkills == null)
                throw new InvalidOperationException("玩家起始技能列表缺失");
            var startingIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in StartingSkills)
                if (!startingIds.Add(id) || !skills.catalog.skills.Any(skill => skill.skillId == id))
                    throw new InvalidOperationException("玩家起始永久技能含空引用、重复技能或目录未收录的技能：" + id);
            var entryIds = new HashSet<string>(StringComparer.Ordinal);
            if (chapter.entrySkills == null || chapter.entrySkills.Any(skill => !skill || !skill.castEnabled || !entryIds.Add(skill.skillId) ||
                !skills.catalog.skills.Any(known => known.skillId == skill.skillId)))
                throw new InvalidOperationException("章节入场术法含空引用、重复或目录未收录的技能");
            if (chapter.InitialDiscoveries == null || chapter.InitialDiscoveries.Distinct().Count() != chapter.InitialDiscoveries.Length ||
                chapter.InitialDiscoveries.Any(id => !skills.catalog.skills.Any(skill => skill.skillId == id)))
                throw new InvalidOperationException("章节初始知识包含未知或重复技能 ID");
            chapter.ValidateChapter(this);
            if (wristMenu && wristMenu.teachingCatalog) wristMenu.teachingCatalog.Validate(skills.catalog.skills.Select(skill => skill.skillId));
            progressConstraints = GetComponentsInChildren<IRpgProgressConstraint>(true)
                .Where(module => ((Component)module).GetComponentInParent<LinearRpgController>(true) == this)
                .ToArray();
            SkillShop = progressConstraints.OfType<RpgSkillShop>().SingleOrDefault();
            ItemInventory = progressConstraints.OfType<RpgItemInventory>().SingleOrDefault();
            foreach (var module in progressConstraints) module.ValidateConfiguration(this);
            ValidateSaveFileName();
        }

        void ValidateSaveFileName()
        {
            if (string.IsNullOrWhiteSpace(saveFileName) || Path.GetFileName(saveFileName) != saveFileName || Path.IsPathRooted(saveFileName) || saveFileName is "." or "..") throw new InvalidOperationException("存档只能指定文件名");
        }

        public static bool PointerPoseNearHand(Pose aim,Vector3 wrist) => NarutoVR.SealLab.SealLab.FinitePose(aim) &&
            RpgGestureState.Finite(wrist) && Vector3.Distance(aim.position,wrist)<=.3f;
        void OnApplicationPause(bool value)
        {
            if (value && GlyphPen) GlyphPen.Finish();
            confirmedCastCommands.Clear();
            Input.Invalidate();
            if (wristMenu) wristMenu.ResetForWorldChange();
            osAppPaused = value;
            if (!initialized) return;
            if (skills) { skills.CancelInputOnly(); if (skills.effects) skills.effects.ClearAll(); }
            if (locomotion) locomotion.ResetInput();
        }
        void OnDisable()
        {
            if (ActiveInstance == this) ActiveInstance = null;
            input?.Pickups.Reset();
            if (GlyphPen) { GlyphPen.CancelIndexControl(); GlyphPen.Finish(); }
            ExitSkillStage();
            confirmedCastCommands.Clear();
            Input.Invalidate();
            if (usesSkillResources)
            {
                var loading = skillLoad;
                skillLoad = null;
                loading?.Cancel();
                SuspendSkillCatalog();
                if (locomotion) locomotion.ResetInput();
                return;
            }
            if (!initialized) return;
            if (wristMenu) wristMenu.ResetForWorldChange();
            // Scene shutdown does not guarantee sibling component destruction order.
            // Use Unity's alive-object checks before touching native Behaviour properties.
            if (skills)
            {
                skills.CancelInputOnly();
                if (skills.effects) { skills.effects.ClearAll(); skills.effects.enabled = false; }
                skills.enabled = false;
            }
            if (locomotion) locomotion.ResetInput();
        }
        void OnEnable()
        {
            if (!PrepareSessionEntry()) return;
            ActiveInstance = this;
            Input.Invalidate();
            if (usesSkillResources) { RetrySkillAssembly(); return; }
            if (!initialized)
            {
                // 编辑器恢复已运行场景时不会再次调用 Awake 和 Start。
                AssembleDirectSkills();
                if (!initialized) return;
                skills.InitializeMatcher();
                skills.BeginFreshPlayerInput(paused);
                if (startCalled) EnterInitialStage();
            }
            SyncStageSkills();
            if (skills) { if (skills.effects) skills.effects.enabled = true; skills.enabled = true; }
            if (locomotion) locomotion.ResetInput();
        }
        void OnDestroy()
        {
            input?.Pickups.Dispose();
            if (locomotion) { locomotion.CancelRequested -= CancelCasting; locomotion.Moved -= OnMoved; locomotion.GameClock = null; }
            if (skills)
            {
                skills.enabled = false;
                skills.GestureInputBlocked = null; skills.VoiceInputBlocked = null; skills.CancelOverride = null;
                skills.LeftNavigationPoseActive = null;
                if (ReferenceEquals(skills.ActivationPolicy,this)) skills.ActivationPolicy = null;
                skills.HasSkillPermission = null;
                skills.ExclusiveInputBlocked = null; skills.VoiceOwnershipDetail = null;
                skills.DeferVoiceUntilLateUpdate = false;
                skills.InputGeneration = null;
                skills.catalog = originalCatalog;
                if (skills.effects) { skills.effects.ProjectileLaunched -= OnProjectileLaunched; skills.effects.ClearAll(); skills.effects.enabled = false; skills.effects.GameClock = null; skills.effects.ThrowGripProvider = null; skills.effects.RightHandActionPolicy = null; }
            }
            runtimeSkills?.Dispose();
        }
    }
}
