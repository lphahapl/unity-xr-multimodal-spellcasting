using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.TimeScale
{
    /// <summary>
    /// 局部时间缩放集中仲裁器：在不改动全局 Time.timeScale 的前提下，按场景、目标掩码、类别优先级与抢占策略分发 TimeFix。
    /// </summary>
    [DefaultExecutionOrder(-200), DisallowMultipleComponent]
    public sealed class TimeManager : MonoBehaviour
    {
        sealed class TimeScaleRequest
        {
            public object Source;
            public Scene Scene;
            public TimeScaleTargetMask Targets;
            public TimeScaleCategory Category;
            public float Scale;
            public TimeScalePreemptionPolicy PreemptionPolicy;
            public double ExpiresAtUnscaled;
            public long SequenceOrder;
        }

        static TimeManager instance;
        static bool isQuitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            isQuitting = false;
        }

        public static bool HasInstance => instance != null;

        public static TimeManager Instance
        {
            get
            {
                if (isQuitting) return null;
                if (instance != null) return instance;

                instance = FindAnyObjectByType<TimeManager>();
                if (instance != null) return instance;

                var go = new GameObject("[TimeManager]");
                if (Application.isPlaying)
                    DontDestroyOnLoad(go);
                else
                    go.hideFlags = HideFlags.HideAndDontSave;
                instance = go.AddComponent<TimeManager>();
                return instance;
            }
        }

        readonly List<ITimeScalable> targets = new();
        readonly List<TimeScaleRequest> requests = new();
        readonly List<Scene> dirtyScenes = new();
        long nextSequence;

        /// <summary>当指定场景的活跃时间缩放请求集合发生变更时触发。</summary>
        public event Action<Scene> ActiveRequestsChanged;

        public int ActiveRequestCount => requests.Count;
        public int RegisteredTargetCount => targets.Count;

        void Awake()
        {
            if (instance != null && instance != this)
            {
                if (Application.isPlaying) Destroy(gameObject);
                else DestroyImmediate(gameObject);
                return;
            }

            instance = this;
            if (Application.isPlaying)
                DontDestroyOnLoad(gameObject);
            else
                gameObject.hideFlags = HideFlags.HideAndDontSave;
        }

        void Update() => TickAt(Time.unscaledTimeAsDouble);

        void OnApplicationQuit() => isQuitting = true;

        void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        /// <summary>提交或刷新一条局部时间缩放请求；durationSeconds &lt;= 0 表示持续到主动 CancelRequest。</summary>
        public void PushRequest(
            Scene scene,
            object source,
            TimeScaleTargetMask targetsMask,
            TimeScaleCategory category,
            float scale,
            float durationSeconds = -1f,
            TimeScalePreemptionPolicy preemption = TimeScalePreemptionPolicy.ByCategoryPriority)
        {
            PushRequestAt(scene, source, targetsMask, category, scale, durationSeconds, preemption,
                Time.unscaledTimeAsDouble);
        }

        /// <summary>使用显式单调时钟提交或刷新请求，便于编辑模式确定性测试。</summary>
        public void PushRequestAt(
            Scene scene,
            object source,
            TimeScaleTargetMask targetsMask,
            TimeScaleCategory category,
            float scale,
            float durationSeconds,
            TimeScalePreemptionPolicy preemption,
            double nowUnscaled)
        {
            if (source == null || !scene.IsValid() || targetsMask == TimeScaleTargetMask.None)
                return;
            if (!float.IsFinite(scale) || scale < 0f)
                return;
            if (source is UnityEngine.Object uo && !uo)
                return;

            double resolvedNow = double.IsFinite(nowUnscaled) ? nowUnscaled : Time.unscaledTimeAsDouble;
            double expiresAt = float.IsFinite(durationSeconds) && durationSeconds > 0f
                ? resolvedNow + durationSeconds
                : double.PositiveInfinity;

            dirtyScenes.Clear();
            PruneDeadAndExpiredRequests(resolvedNow, dirtyScenes);

            TimeScaleRequest existing = null;
            for (int i = 0; i < requests.Count; i++)
            {
                if (MatchesSource(requests[i].Source, source))
                {
                    existing = requests[i];
                    break;
                }
            }

            if (existing != null)
            {
                if (existing.Scene != scene)
                    MarkSceneDirty(existing.Scene);
                existing.Scene = scene;
                existing.Targets = targetsMask;
                existing.Category = category;
                existing.Scale = scale;
                existing.PreemptionPolicy = preemption;
                existing.ExpiresAtUnscaled = expiresAt;
                existing.SequenceOrder = ++nextSequence;
            }
            else
            {
                requests.Add(new TimeScaleRequest
                {
                    Source = source,
                    Scene = scene,
                    Targets = targetsMask,
                    Category = category,
                    Scale = scale,
                    PreemptionPolicy = preemption,
                    ExpiresAtUnscaled = expiresAt,
                    SequenceOrder = ++nextSequence
                });
            }

            MarkSceneDirty(scene);
            FlushDirtyScenes();
        }

        /// <summary>取消指定来源的时间缩放请求，并在同场物体上自动回退到次高优先级活跃请求或 1.0。</summary>
        public bool CancelRequest(object source)
        {
            if (source == null || requests.Count == 0)
                return false;

            dirtyScenes.Clear();
            bool removed = false;
            for (int i = requests.Count - 1; i >= 0; i--)
            {
                var req = requests[i];
                if (!MatchesSource(req.Source, source))
                    continue;
                MarkSceneDirty(req.Scene);
                requests.RemoveAt(i);
                removed = true;
            }

            if (removed)
                FlushDirtyScenes();
            return removed;
        }

        /// <summary>注册目标，并立即下发该物体当前应生效的时间缩放快照。</summary>
        public void Register(ITimeScalable target)
        {
            if (!IsAliveTarget(target))
                return;

            bool exists = false;
            for (int i = 0; i < targets.Count; i++)
            {
                if (ReferenceEquals(targets[i], target))
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
                targets.Add(target);

            TimeScaleSnapshot resolved = ResolveSnapshot(target);
            target.ApplyTimeScale(resolved);
        }

        /// <summary>注销目标；若对象仍存活且当前未归位，将其安全恢复为 1.0。</summary>
        public void Unregister(ITimeScalable target)
        {
            if (target == null)
                return;

            for (int i = targets.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(targets[i], target))
                    targets.RemoveAt(i);
            }

            if (IsAliveTarget(target) && !MatchesTargetState(target, TimeScaleSnapshot.Normal))
                target.ApplyTimeScale(TimeScaleSnapshot.Normal);
        }

        /// <summary>清理过期或失效请求并刷新受影响场景内的全部已注册物体。</summary>
        public void TickAt(double nowUnscaled)
        {
            PruneDeadTargets();
            if (requests.Count == 0 && dirtyScenes.Count == 0)
                return;

            dirtyScenes.Clear();
            PruneDeadAndExpiredRequests(nowUnscaled, dirtyScenes);
            if (dirtyScenes.Count > 0)
                FlushDirtyScenes();
        }

        /// <summary>按场景与目标类别仲裁当前最终生效的时间快照。</summary>
        public TimeScaleSnapshot ResolveSnapshot(ITimeScalable target)
        {
            if (!IsAliveTarget(target))
                return TimeScaleSnapshot.Normal;

            Scene scene = ResolveTargetScene(target);
            return ResolveSnapshot(scene, target.TimeTargetCategory);
        }

        /// <summary>在给定场景和类别掩码下执行一次完整仲裁。</summary>
        public TimeScaleSnapshot ResolveSnapshot(Scene scene, TimeScaleTargetMask targetCategory)
        {
            if (!scene.IsValid() || targetCategory == TimeScaleTargetMask.None || requests.Count == 0)
                return TimeScaleSnapshot.Normal;

            TimeScaleRequest forceWinner = null;
            TimeScaleRequest priorityWinner = null;
            TimeScaleRequest minWinner = null;
            TimeScaleRequest ignoreIfScaledCandidate = null;

            for (int i = 0; i < requests.Count; i++)
            {
                var req = requests[i];
                if (req.Scene != scene || (req.Targets & targetCategory) == 0)
                    continue;
                if (req.Source is UnityEngine.Object uo && !uo)
                    continue;

                switch (req.PreemptionPolicy)
                {
                    case TimeScalePreemptionPolicy.ForceOverride:
                        if (BeatsByPriority(req, forceWinner))
                            forceWinner = req;
                        break;

                    case TimeScalePreemptionPolicy.ByCategoryPriority:
                        if (BeatsByPriority(req, priorityWinner))
                            priorityWinner = req;
                        break;

                    case TimeScalePreemptionPolicy.TakeMinScale:
                        minWinner = PickSmallerScale(req, minWinner);
                        break;

                    case TimeScalePreemptionPolicy.IgnoreIfScaled:
                        if (BeatsForIgnorePolicy(req, ignoreIfScaledCandidate))
                            ignoreIfScaledCandidate = req;
                        break;
                }
            }

            if (forceWinner != null)
                return new TimeScaleSnapshot(forceWinner.Scale, forceWinner.Category, forceWinner.Source);

            TimeScaleRequest winner = priorityWinner;
            if (minWinner != null)
            {
                if (winner == null)
                    winner = minWinner;
                else
                    winner = PickSmallerScale(minWinner, winner);
            }

            if ((winner == null || Mathf.Approximately(winner.Scale, 1f)) && ignoreIfScaledCandidate != null)
                winner = ignoreIfScaledCandidate;

            return winner != null
                ? new TimeScaleSnapshot(winner.Scale, winner.Category, winner.Source)
                : TimeScaleSnapshot.Normal;
        }

        /// <summary>清空请求和注册表并销毁实例，仅供自动化测试隔离使用。</summary>
        public static void ResetAllForTests()
        {
            if (instance == null)
                return;

            for (int i = instance.targets.Count - 1; i >= 0; i--)
            {
                var target = instance.targets[i];
                if (IsAliveTarget(target) && !MatchesTargetState(target, TimeScaleSnapshot.Normal))
                    target.ApplyTimeScale(TimeScaleSnapshot.Normal);
            }

            instance.targets.Clear();
            instance.requests.Clear();
            instance.dirtyScenes.Clear();

            var go = instance.gameObject;
            instance = null;
            if (go)
            {
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
            }
        }

        void PruneDeadAndExpiredRequests(double nowUnscaled, List<Scene> affected)
        {
            for (int i = requests.Count - 1; i >= 0; i--)
            {
                var req = requests[i];
                bool deadSource = req.Source is UnityEngine.Object uo && !uo;
                bool expired = req.ExpiresAtUnscaled <= nowUnscaled;
                if (!deadSource && !expired)
                    continue;

                if (affected != null && req.Scene.IsValid() && !affected.Contains(req.Scene))
                    affected.Add(req.Scene);
                requests.RemoveAt(i);
            }
        }

        void PruneDeadTargets()
        {
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                if (!IsAliveTarget(targets[i]))
                    targets.RemoveAt(i);
            }
        }

        void FlushDirtyScenes()
        {
            PruneDeadTargets();
            for (int s = 0; s < dirtyScenes.Count; s++)
            {
                Scene scene = dirtyScenes[s];
                if (!scene.IsValid())
                    continue;

                for (int i = 0; i < targets.Count; i++)
                {
                    var target = targets[i];
                    if (!IsAliveTarget(target))
                        continue;
                    if (ResolveTargetScene(target) != scene)
                        continue;

                    TimeScaleSnapshot resolved = ResolveSnapshot(scene, target.TimeTargetCategory);
                    if (!MatchesTargetState(target, resolved))
                        target.ApplyTimeScale(resolved);
                }

                ActiveRequestsChanged?.Invoke(scene);
            }
            dirtyScenes.Clear();
        }

        void MarkSceneDirty(Scene scene)
        {
            if (scene.IsValid() && !dirtyScenes.Contains(scene))
                dirtyScenes.Add(scene);
        }

        static bool MatchesSource(object a, object b)
        {
            if (ReferenceEquals(a, b))
                return true;
            if (a is UnityEngine.Object ua && b is UnityEngine.Object ub)
                return ua == ub;
            return false;
        }

        static bool IsAliveTarget(ITimeScalable target)
        {
            if (target == null)
                return false;
            if (target is UnityEngine.Object uo)
                return uo != null;
            return true;
        }

        static Scene ResolveTargetScene(ITimeScalable target)
        {
            if (target is ITimeScalableSceneProvider provider)
                return provider.TimeTargetScene;
            if (target is Component comp && comp)
                return comp.gameObject.scene;
            return default;
        }

        static bool MatchesTargetState(ITimeScalable target, in TimeScaleSnapshot snapshot) =>
            Mathf.Approximately(target.TimeFix, snapshot.Scale) &&
            target.ActiveTimeCategory == snapshot.Category &&
            MatchesSource(target.ActiveTimeSource, snapshot.Source);

        static bool BeatsByPriority(TimeScaleRequest candidate, TimeScaleRequest current)
        {
            if (current == null) return true;
            if (candidate.Category != current.Category) return candidate.Category > current.Category;
            if (candidate.Scale < current.Scale - 1e-6f) return true;
            if (Mathf.Abs(candidate.Scale - current.Scale) <= 1e-6f)
                return candidate.SequenceOrder > current.SequenceOrder;
            return false;
        }

        static TimeScaleRequest PickSmallerScale(TimeScaleRequest candidate, TimeScaleRequest current)
        {
            if (current == null) return candidate;
            if (candidate.Scale < current.Scale - 1e-6f) return candidate;
            if (Mathf.Abs(candidate.Scale - current.Scale) <= 1e-6f)
            {
                if (candidate.Category != current.Category)
                    return candidate.Category > current.Category ? candidate : current;
                return candidate.SequenceOrder > current.SequenceOrder ? candidate : current;
            }
            return current;
        }

        static bool BeatsForIgnorePolicy(TimeScaleRequest candidate, TimeScaleRequest current)
        {
            if (current == null) return true;
            if (candidate.Category != current.Category) return candidate.Category > current.Category;
            if (candidate.Scale < current.Scale - 1e-6f) return true;
            if (Mathf.Abs(candidate.Scale - current.Scale) <= 1e-6f)
                return candidate.SequenceOrder < current.SequenceOrder;
            return false;
        }
    }
}
