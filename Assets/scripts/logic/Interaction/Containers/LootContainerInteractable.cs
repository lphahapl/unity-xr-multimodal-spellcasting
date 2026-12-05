using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Items;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Rpg
{
    public enum ContainerState
    {
        Closed = 0,
        Opening = 1,
        Opened = 2
    }

    /// <summary>可开启容器交互体（箱匣/柜屉）：开启后驱动活动部件并就地生成实体预制件，供玩家直接取用。</summary>
    public class LootContainerInteractable : InteractableBase
    {
        struct PendingSpawn
        {
            public ContainerSpawnEntry Entry;
            public int CopyIndex;
            public float RemainingDelay;
        }

        struct StabilizedBody
        {
            public Rigidbody Body;
            public bool OriginalKinematic;
            public float RemainingSeconds;
        }

        [Header("三、容器配置与部件")]
        [InspectorName("容器静态配置")] public ContainerConfigSO config;
        [InspectorName("活动部件（盖子/抽屉）")] public Transform movingPart;
        [InspectorName("内部生成锚点")] public Transform spawnAnchor;
        [InspectorName("生成物父节点（可选）")] public Transform spawnedParent;
        [InspectorName("开启音效源（可选）")] public AudioSource audioSource;
        [InspectorName("刚体防穿模稳定时长（秒）"), Min(0f)] public float stabilizeRigidbodySeconds = 0.35f;

        readonly List<PendingSpawn> pendingSpawns = new();
        readonly List<StabilizedBody> stabilizingBodies = new();
        readonly List<GameObject> spawnedInstances = new();

        ContainerState state = ContainerState.Closed;
        InteractionContext lastOpenContext;
        LinearRpgController subscribedPlayer;
        Vector3 closedLocalPosition;
        Quaternion closedLocalRotation = Quaternion.identity;
        bool closedPoseCaptured;
        float openElapsed;

        public ContainerState State => state;
        public bool IsOpened => state == ContainerState.Opened;
        public IReadOnlyList<GameObject> SpawnedInstances => spawnedInstances;
        public event Action<LootContainerInteractable> Opened;

        protected override bool IsBusy => state == ContainerState.Opening;
        protected override string InteractionVerb => WorldTriggerVerbs.Opened;

        protected override string DefaultSuccessMessage =>
            config && !string.IsNullOrWhiteSpace(config.openedSuccessMessage)
                ? config.openedSuccessMessage
                : base.DefaultSuccessMessage;

        protected override string DefaultFailureMessage =>
            config && !string.IsNullOrWhiteSpace(config.alreadyOpenedMessage)
                ? config.alreadyOpenedMessage
                : base.DefaultFailureMessage;

        protected virtual void Awake()
        {
            EnsureClosedPoseCaptured();
        }

        protected virtual void Start()
        {
            SubscribeCheckpointRestored();
            SyncFromSavedFlow();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            SubscribeCheckpointRestored();
            SyncFromSavedFlow();
        }

        protected override void OnDisable()
        {
            UnsubscribeCheckpointRestored();
            base.OnDisable();
        }

        protected virtual void Update()
        {
            TickContainer(Time.deltaTime);
        }

        public override string GetHoverPrompt(in InteractionContext context)
        {
            if (config && !string.IsNullOrWhiteSpace(config.openPrompt))
                return config.openPrompt;
            return base.GetHoverPrompt(context);
        }

        protected override bool PlayInteractionAudio(in InteractionContext context, bool succeeded)
        {
            if (config && config.audioProfile && PlayClipFromProfile(config.audioProfile, succeeded, audioSource))
                return true;

            if (config)
            {
                AudioClip legacyClip = succeeded ? config.openSound : config.blockedSound;
                if (legacyClip && PlayLegacyClip(legacyClip, 0.8f, audioSource))
                    return true;
            }

            return base.PlayInteractionAudio(context, succeeded);
        }

        protected override bool CanInteractCore(in InteractionContext context, out string reason)
        {
            if (!config)
            {
                reason = "容器缺少配置资产";
                return false;
            }
            if (state != ContainerState.Closed)
            {
                reason = AlreadyOpenedReason();
                return false;
            }
            var player = ResolvePlayer(context);
            if (completionFlowNode && player && player.IsFlowDone(completionFlowNode))
            {
                reason = AlreadyOpenedReason();
                return false;
            }
            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            if (!config || state != ContainerState.Closed)
                return false;

            EnsureClosedPoseCaptured();
            lastOpenContext = context;

            QueueOrSpawnEntries(context);

            if (config.openMode == ContainerOpenMode.Instant || config.openDuration <= 0f)
            {
                ApplyPose(1f);
                state = ContainerState.Opened;
                Opened?.Invoke(this);
            }
            else
            {
                openElapsed = 0f;
                state = ContainerState.Opening;
            }

            return true;
        }

        /// <summary>推进容器开启动画、延迟生成与刚体稳定计时；可供外部测试确定性驱动。</summary>
        public void TickContainer(float deltaTime)
        {
            float dt = Mathf.Max(0f, deltaTime);

            TickStabilizingBodies(dt);
            TickPendingSpawns(dt);

            if (state != ContainerState.Opening)
                return;

            float duration = config ? Mathf.Max(0f, config.openDuration) : 0f;
            if (duration <= 0f)
            {
                ApplyPose(1f);
                state = ContainerState.Opened;
                Opened?.Invoke(this);
                return;
            }

            openElapsed += dt;
            float t = Mathf.Clamp01(openElapsed / duration);
            float eased = Mathf.SmoothStep(0f, 1f, t);
            ApplyPose(eased);

            if (t >= 1f)
            {
                state = ContainerState.Opened;
                Opened?.Invoke(this);
            }
        }

        /// <summary>立即完成正在进行的开启动画与待生成条目。</summary>
        public void CompleteOpenImmediately()
        {
            EnsureClosedPoseCaptured();
            FlushPendingSpawns();
            FlushStabilizingBodies();

            if (state == ContainerState.Opening || state == ContainerState.Opened)
            {
                ApplyPose(1f);
                if (state == ContainerState.Opening)
                {
                    state = ContainerState.Opened;
                    Opened?.Invoke(this);
                }
            }
        }

        /// <summary>根据存档中关联流程节点的状态同步开启姿态；已开启过的容器只同步外观，不重复生成物品。</summary>
        public void SyncStateFromFlow() => SyncFromSavedFlow();

        protected virtual GameObject SpawnEntryInstance(ContainerSpawnEntry entry, int copyIndex, in InteractionContext context)
        {
            if (entry == null || !entry.prefab)
                return null;

            Transform anchor = spawnAnchor ? spawnAnchor : transform;
            Transform parent = spawnedParent ? spawnedParent : anchor;
            GameObject instance = Instantiate(entry.prefab, parent);
            if (instance.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(instance, gameObject.scene);

            Vector3 scale = entry.localScale == Vector3.zero ? Vector3.one : entry.localScale;
            if (parent == anchor)
            {
                instance.transform.localPosition = entry.localPosition;
                instance.transform.localRotation = Quaternion.Euler(entry.localEulerAngles);
            }
            else
            {
                instance.transform.SetPositionAndRotation(
                    anchor.TransformPoint(entry.localPosition),
                    anchor.rotation * Quaternion.Euler(entry.localEulerAngles));
            }
            instance.transform.localScale = scale;

            StabilizeSpawnedRigidbodies(instance);
            spawnedInstances.Add(instance);
            return instance;
        }

        void QueueOrSpawnEntries(in InteractionContext context)
        {
            pendingSpawns.Clear();
            if (config.spawnEntries == null || config.spawnEntries.Length == 0)
                return;

            for (int i = 0; i < config.spawnEntries.Length; i++)
            {
                var entry = config.spawnEntries[i];
                if (entry == null || !entry.prefab)
                    continue;

                int count = Mathf.Max(1, entry.count);
                float delay = Mathf.Max(0f, entry.spawnDelaySeconds);
                for (int copy = 0; copy < count; copy++)
                {
                    if (delay <= 0f)
                        SpawnEntryInstance(entry, copy, context);
                    else
                        pendingSpawns.Add(new PendingSpawn
                        {
                            Entry = entry,
                            CopyIndex = copy,
                            RemainingDelay = delay
                        });
                }
            }
        }

        void TickPendingSpawns(float dt)
        {
            if (pendingSpawns.Count == 0)
                return;

            for (int i = 0; i < pendingSpawns.Count;)
            {
                var item = pendingSpawns[i];
                item.RemainingDelay -= dt;
                if (item.RemainingDelay <= 0f)
                {
                    pendingSpawns.RemoveAt(i);
                    SpawnEntryInstance(item.Entry, item.CopyIndex, lastOpenContext);
                    continue;
                }
                pendingSpawns[i] = item;
                i++;
            }
        }

        void FlushPendingSpawns()
        {
            if (pendingSpawns.Count == 0)
                return;

            var remaining = new List<PendingSpawn>(pendingSpawns);
            pendingSpawns.Clear();
            for (int i = 0; i < remaining.Count; i++)
                SpawnEntryInstance(remaining[i].Entry, remaining[i].CopyIndex, lastOpenContext);
        }

        void StabilizeSpawnedRigidbodies(GameObject instance)
        {
            if (stabilizeRigidbodySeconds <= 0f)
                return;

            var bodies = instance.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < bodies.Length; i++)
            {
                var rb = bodies[i];
                if (!rb || rb.isKinematic)
                    continue;

                bool originalKinematic = rb.isKinematic;
                rb.isKinematic = true;
                stabilizingBodies.Add(new StabilizedBody
                {
                    Body = rb,
                    OriginalKinematic = originalKinematic,
                    RemainingSeconds = stabilizeRigidbodySeconds
                });
            }
        }

        void TickStabilizingBodies(float dt)
        {
            if (stabilizingBodies.Count == 0)
                return;

            for (int i = 0; i < stabilizingBodies.Count;)
            {
                var item = stabilizingBodies[i];
                if (!item.Body)
                {
                    stabilizingBodies.RemoveAt(i);
                    continue;
                }

                item.RemainingSeconds -= dt;
                if (item.RemainingSeconds <= 0f)
                {
                    item.Body.isKinematic = item.OriginalKinematic;
                    stabilizingBodies.RemoveAt(i);
                    continue;
                }

                stabilizingBodies[i] = item;
                i++;
            }
        }

        void FlushStabilizingBodies()
        {
            for (int i = 0; i < stabilizingBodies.Count; i++)
            {
                var item = stabilizingBodies[i];
                if (item.Body)
                    item.Body.isKinematic = item.OriginalKinematic;
            }
            stabilizingBodies.Clear();
        }

        void EnsureClosedPoseCaptured()
        {
            if (closedPoseCaptured || !movingPart)
                return;

            closedLocalPosition = movingPart.localPosition;
            closedLocalRotation = movingPart.localRotation;
            closedPoseCaptured = true;
        }

        void ApplyPose(float normalizedT)
        {
            EnsureClosedPoseCaptured();
            if (!movingPart || !config)
                return;

            float t = Mathf.Clamp01(normalizedT);
            switch (config.openMode)
            {
                case ContainerOpenMode.HingeLid:
                    movingPart.localPosition = closedLocalPosition;
                    movingPart.localRotation = closedLocalRotation * Quaternion.Euler(config.openLocalEuler * t);
                    break;
                case ContainerOpenMode.SlideDrawer:
                    movingPart.localPosition = closedLocalPosition + config.openLocalOffset * t;
                    movingPart.localRotation = closedLocalRotation;
                    break;
                case ContainerOpenMode.Instant:
                    movingPart.localPosition = closedLocalPosition;
                    movingPart.localRotation = closedLocalRotation * Quaternion.Euler(config.openLocalEuler * t);
                    break;
            }
        }

        void SubscribeCheckpointRestored()
        {
            var player = ResolvePlayer(defaultPlayer);
            if (subscribedPlayer == player)
                return;
            UnsubscribeCheckpointRestored();
            subscribedPlayer = player;
            if (subscribedPlayer)
                subscribedPlayer.CheckpointRestored += OnCheckpointRestored;
        }

        void UnsubscribeCheckpointRestored()
        {
            if (!subscribedPlayer)
                return;
            subscribedPlayer.CheckpointRestored -= OnCheckpointRestored;
            subscribedPlayer = null;
        }

        void SyncFromSavedFlow()
        {
            var player = ResolvePlayer(defaultPlayer);
            if (!completionFlowNode || !player || !player.IsFlowDone(completionFlowNode))
                return;

            ApplyOpenedPoseWithoutSpawning();
        }

        void OnCheckpointRestored()
        {
            var player = ResolvePlayer(defaultPlayer);
            if (!completionFlowNode || !player)
                return;

            if (player.IsFlowDone(completionFlowNode))
            {
                ApplyOpenedPoseWithoutSpawning();
                return;
            }

            if (state != ContainerState.Closed)
            {
                pendingSpawns.Clear();
                FlushStabilizingBodies();
                for (int i = 0; i < spawnedInstances.Count; i++)
                {
                    if (spawnedInstances[i])
                        Destroy(spawnedInstances[i]);
                }
                spawnedInstances.Clear();
                ApplyPose(0f);
                state = ContainerState.Closed;
            }
        }

        void ApplyOpenedPoseWithoutSpawning()
        {
            EnsureClosedPoseCaptured();
            pendingSpawns.Clear();
            ApplyPose(1f);
            state = ContainerState.Opened;
        }

        string AlreadyOpenedReason() =>
            config && !string.IsNullOrWhiteSpace(config.alreadyOpenedMessage)
                ? config.alreadyOpenedMessage
                : "容器已经开启";
    }
}
