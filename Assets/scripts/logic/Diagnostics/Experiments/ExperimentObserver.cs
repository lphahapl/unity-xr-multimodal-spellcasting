using System;
using System.Collections.Generic;
using System.IO;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using Lab = NarutoVR.SealLab.SealLab;

namespace NarutoVR.SealCombat.Diagnostics
{
    /// <summary>按本机计划显式启用的只读观察器。不创建技能、骨骼录制器或输入，不接管原生采集包。</summary>
    [DefaultExecutionOrder(1000)]
    public sealed class ExperimentObserver : MonoBehaviour
    {
        public static string PlanPath => Path.Combine(Application.persistentDataPath, "experiment-plan.json");
        public static ExperimentObserver Active { get; private set; }
        public string ExperimentId => journal?.Id ?? "";
        public string OutputPath => journal?.DirectoryPath ?? "";
        public string Prompt { get; private set; } = "";
        public string Status => journal?.Error ?? (journal?.IsOpen == true ? "记录中" : "已停止");
        public bool IsRecording => journal?.IsOpen == true;
        public int TrialNumber => journal?.TrialNumber ?? 0;
        public bool ShowCue => plan?.showCue == true;
        ExperimentPlan plan;
        ExperimentJournal journal;
        readonly List<IDisposable> subscriptions = new();
        readonly Dictionary<string, string> states = new();
        readonly Dictionary<string, ExperimentTraceTail> tails = new();
        SkillInputController[] skills = Array.Empty<SkillInputController>();
        GlyphBoard[] boards = Array.Empty<GlyphBoard>();
        GlyphPenController[] pens = Array.Empty<GlyphPenController>();
        EnemyController[] enemies = Array.Empty<EnemyController>();
        PassageGlyphRoad[] roads = Array.Empty<PassageGlyphRoad>();
        int trialIndex;
        double started, deadline, nextSample, nextDiscover;
        bool preparing = true, subscribed;
        DateTime captureStartUtc;
        static double Now => Time.realtimeSinceStartupAsDouble;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Active = null;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart() => StartFromPlan();

        /// <summary>只读取本进程 persistentDataPath 的开关。不存在、关闭或损坏时保持普通游戏行为。</summary>
        public static void StartFromPlan()
        {
            if (Active && Active.IsRecording || !File.Exists(PlanPath)) return;
            if (Active) { Destroy(Active.gameObject); Active = null; }
            try
            {
                if (new FileInfo(PlanPath).Length > 65536) throw new IOException("实验计划超过64KB");
                var options = JsonUtility.FromJson<ExperimentPlan>(File.ReadAllText(PlanPath));
                if (options == null || !options.enabled) return;
                if (options.trials == null || options.trials.Length > 256) throw new ArgumentException("试次必须为0到256个");
                foreach (var trial in options.trials)
                    if (trial == null || !float.IsFinite(trial.durationSeconds) || trial.durationSeconds <= 0 ||
                        trial.durationSeconds > 600 || !float.IsFinite(trial.preparationSeconds) || trial.preparationSeconds < 0 || trial.preparationSeconds > 600)
                        throw new ArgumentException("试次准备时间0–600秒，测试时间0–600秒且不能为0");
                var root = new GameObject("PICO实验记录（只读观察）");
                var observer = root.AddComponent<ExperimentObserver>();
                observer.Initialize(options);
            }
            catch (Exception e) { Debug.LogWarning("[实验记录] 未启动：" + e.Message); }
        }
        void Initialize(ExperimentPlan options)
        {
            if (Active && Active != this) { Destroy(gameObject); return; }
            Active = this; DontDestroyOnLoad(gameObject);
            plan = options; started = Now; captureStartUtc = DateTime.UtcNow;
            journal = new ExperimentJournal(ExperimentJournal.Root(Application.persistentDataPath), Manifest(options), options.maxMegabytes);
            if (!journal.IsOpen) { Debug.LogWarning("[实验记录] 写入失败：" + journal.Error); Destroy(gameObject); return; }
            journal.Record("clock-origin", "", "所有 time 是本进程 realtime；跨应用只用 batchId/外部session关联，不相减", Now);
            subscriptions.Add(EventCenter.Subscribe(PlayerEvents.SealConfirmed,
                x => journal.Record("seal-confirmed", x.SealName, "稳定成印通知；不等于技能释放", x.CapturedAt,
                    "event-center", "seal:" + ObjectId(x.Source) + ":" + x.SealName + ":" + x.CapturedAt.ToString("R"), Now), this));
            subscriptions.Add(EventCenter.Subscribe(PlayerEvents.StageEntered,
                x => Event("stage-entered", x.Stage ? x.Stage.name : "unknown", "关卡阶段事件"), this));
            subscriptions.Add(EventCenter.Subscribe(EnemyEvents.FirstPlayerDetected,
                x => Event("enemy-first-detected", ObjectId(x.Enemy), x.Enemy ? x.Enemy.DetectionReason : "destroyed"), this));
            subscriptions.Add(EventCenter.Subscribe(EnemyEvents.AttackStarted,
                x => Event("enemy-attack-started", ObjectId(x.Enemy), x.AttackId), this));
            subscriptions.Add(EventCenter.Subscribe(EnemyEvents.VitalsChanged,
                x => Event("enemy-vitals", ObjectId(x.Enemy), $"hit={x.HitId};hp={x.Health};poise={x.Poise};damage={x.HealthDamage};weak={x.WeakPoint}"), this));
            SceneManager.sceneLoaded += SceneLoaded; subscribed = true;
            deadline = Now + (plan.trials.Length > 0 ? plan.trials[0].preparationSeconds : 0);
            try { Discover(); } catch (Exception e) { Event("observer-error", "discover", e.Message); }
            // 中途开启实验时不重放整份旧日志；原件仍关联，可导出前序上下文。
            foreach (var skill in skills) if (skill && !string.IsNullOrEmpty(skill.CastTracePath)) AddTail(skill.CastTracePath, true);
            if (plan.showCue) gameObject.AddComponent<ExperimentCue>();
            Debug.Log("[实验记录] BEGIN " + ExperimentId + " path=" + OutputPath);
        }
        static ExperimentManifest Manifest(ExperimentPlan p)
        {
            var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            string model = SystemInfo.deviceModel ?? "unknown";
            bool picoHead = device.isValid && ((device.name ?? "").IndexOf("pico", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (device.manufacturer ?? "").IndexOf("pico", StringComparison.OrdinalIgnoreCase) >= 0);
            bool android = Application.platform == RuntimePlatform.Android && !Application.isEditor;
            string execution = android ? (model.IndexOf("pico", StringComparison.OrdinalIgnoreCase) >= 0 ? "pico-native" : "android-native-unverified") :
                device.isValid ? (picoHead ? "pc-pico-xr" : "pc-xr-unverified") : Application.isEditor ? "desktop-play-no-xr-observed" : "desktop-player-no-xr-observed";
            var stamp = Resources.Load<TextAsset>("ExperimentBuildStamp");
            return new ExperimentManifest { batchId = p.batchId, platform = Application.platform.ToString(), deviceModel = model,
                xrDevice = device.isValid ? device.name : "unknown", xrManufacturer = device.isValid ? device.manufacturer : "unknown",
                xrRuntime = XRSettings.loadedDeviceName, execution = execution, transport = android ? "local-native" : "unknown",
                declaredTransport = p.declaredTransport, provenanceEvidence = p.provenanceEvidence, appVersion = Application.version,
                buildGuid = Application.buildGUID, unityVersion = Application.unityVersion, package = Application.identifier,
                sourceRevision = stamp ? stamp.text : "unknown; build stamp absent", persistentRoot = Application.persistentDataPath,
                initialScene = SceneManager.GetActiveScene().path, plan = p, operatorNote = p.operatorNote, dataRole = p.dataRole };
        }
        void SceneLoaded(Scene scene, LoadSceneMode mode)
        { Event("scene-loaded", scene.path, mode.ToString()); nextDiscover = 0; states.Clear(); }
        void Discover()
        {
            skills = FindObjectsByType<SkillInputController>(FindObjectsSortMode.None);
            boards = FindObjectsByType<GlyphBoard>(FindObjectsSortMode.None);
            pens = FindObjectsByType<GlyphPenController>(FindObjectsSortMode.None);
            enemies = FindObjectsByType<EnemyController>(FindObjectsSortMode.None);
            roads = FindObjectsByType<PassageGlyphRoad>(FindObjectsSortMode.None);
            foreach (var skill in skills)
            {
                if (skill.catalog)
                {
                    journal.Snapshot("config-catalog", ObjectId(skill), JsonUtility.ToJson(skill.catalog), Now);
                    foreach (var definition in skill.catalog.skills) if (definition)
                    {
                        journal.Snapshot("config-skill", definition.skillId, JsonUtility.ToJson(definition), Now);
                        if (definition.effectDefinition) journal.Snapshot("config-effect", definition.skillId, JsonUtility.ToJson(definition.effectDefinition), Now);
                    }
                }
                if (skill.lab) foreach (var profile in skill.lab.profiles)
                    if (profile) journal.Snapshot("config-seal", profile.sealName, JsonUtility.ToJson(profile), Now);
            }
#if UNITY_EDITOR
            string rejections = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/GlyphRecognition"));
            if (Directory.Exists(rejections)) foreach (string file in Directory.EnumerateFiles(rejections, "last-*.json"))
                if (new FileInfo(file).Length <= 262144 && File.GetLastWriteTimeUtc(file) >= captureStartUtc)
                    journal.Snapshot("existing-glyph-rejection", file, File.ReadAllText(file), Now);
#endif
            nextDiscover = Now + 3;
        }
        void Update()
        {
            if (journal == null) return;
            if (!journal.IsOpen) { DisposeSubscriptions(); return; }
            double now = Now;
            if (now - started > Mathf.Clamp(plan.maxMinutes, 1, 120) * 60) { StopExperiment("time-limit"); return; }
            if (now >= nextDiscover)
            {
                nextDiscover = now + 3;
                try { Discover(); } catch (Exception e) { Event("observer-error", "discover", e.Message); }
            }
            if (now >= nextSample)
            {
                nextSample = now + (float.IsFinite(plan.sampleInterval) ? Mathf.Clamp(plan.sampleInterval, .2f, 10) : .5f);
                try { Sample(); } catch (Exception e) { Event("observer-error", "", e.GetType().Name + ":" + e.Message); }
            }
            if (plan.trials.Length == 0) { Prompt = "自由观察：使用 BeginManualTrial 或批注入口"; return; }
            if (trialIndex >= plan.trials.Length) { StopExperiment("plan-complete"); return; }
            var trial = plan.trials[trialIndex];
            Prompt = (preparing ? "准备：" : "现在测试：") + trial.prompt + $"（{Math.Max(0, deadline - now):F1}s）";
            if (now < deadline) return;
            if (preparing) { deadline = now + trial.durationSeconds; journal.BeginTrial(trial, now, deadline); preparing = false; Event("cue", trial.expectedId, trial.prompt); }
            else
            {
                journal.EndTrial(now, "auto", "自动窗口结束；未观察到不是已证实未触发"); trialIndex++; preparing = true;
                if (trialIndex < plan.trials.Length) deadline = now + plan.trials[trialIndex].preparationSeconds;
            }
        }
        void Sample()
        {
            var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            Change("xr-provenance", "head", $"valid={head.isValid};name={head.name};manufacturer={head.manufacturer};loader={XRSettings.loadedDeviceName};transport=unknown");
            journal.Record("sample", SceneManager.GetActiveScene().path, $"skills={skills.Length};boards={boards.Length};enemies={enemies.Length};dt={Time.unscaledDeltaTime:F4};focus={Application.isFocused}", Now);
            foreach (var s in skills)
            {
                if (!s) continue;
                Change("skill-gates", ObjectId(s), $"engine={s.Engine?.Status};gates={s.Engine?.ObservationDiagnostics};voiceBlock={s.LastVoiceBlock};tracking={s.lab?.TrackingSource};lab={s.lab?.Status}");
                if (s.lab)
                {
                    Change("seal-state", ObjectId(s), $"recognized={s.lab.Recognized?.sealName};candidate={s.lab.Candidate?.sealName};hold={s.lab.HoldProgress:F2};state={s.lab.RecognitionState}");
                    journal.Link("raw-bones", s.lab.RecordingPath, evidence: "same-process-recorder-path; does not prove frames");
                    var f = s.lab.Frame;
                    Change("hand-validity", ObjectId(s), f == null ? "no-frame" : $"source={f.source};left={f.left.tracked}/{f.left.fresh}/{f.left.highConfidence};right={f.right.tracked}/{f.right.fresh}/{f.right.highConfidence}");
                    foreach (var score in s.lab.Scores)
                        if (score.profile) Change("seal-score", score.profile.sealName, $"score={score.score:F4};coverage={score.coverage:F4};passes={score.passes};reason={score.reason};shapeRejected={score.fourFingerShapeRejected};picoMissing={score.picoEvidenceMissing}");
                }
                if (!string.IsNullOrEmpty(s.CastTracePath)) AddTail(s.CastTracePath, false);
            }
            foreach (var tail in tails.Values) tail.Poll(row =>
            {
                if (row.time < started) return;
                journal.Record(row.stage, row.skillId, row.detail + " | gates=" + row.gates, row.time,
                    tail.Path, row.session + ":" + row.sequence, Now);
            }, e => Event("trace-read-gap", tail.Path, e));
            foreach (var b in boards) if (b)
                Change(b.IsShowingSuccess ? "glyph-success-visible" : "glyph-state", ObjectId(b),
                    $"open={b.IsOpen};points={b.PointCount};strokes={b.StrokeCount};score={b.LastScore:F4};status={b.Status}");
            foreach (var p in pens) if (p) Change("glyph-pen", ObjectId(p), $"held={p.IsHeld};blocksCombat={p.BlocksCombat};status={p.Status}");
            foreach (var r in roads) if (r) Change(r.Progress >= 1 ? "passage-grown" : "passage-state", ObjectId(r), $"progress={r.Progress:F3};front={r.Front}");
            foreach (var enemy in enemies)
            {
                if (!enemy) continue;
                var a = enemy.Agent;
                string nav = a && a.enabled && a.isOnNavMesh ? $"path={a.pathStatus};pending={a.pathPending};remaining={a.remainingDistance:F2};speed={a.velocity.magnitude:F2};desired={a.desiredVelocity.magnitude:F2};stopped={a.isStopped}" : "agent-off-navmesh-or-disabled";
                Change("enemy-state", ObjectId(enemy), $"behaviour={enemy.CurrentBehaviour};target={enemy.HasTarget};reason={enemy.DetectionReason};status={enemy.Status};pos={enemy.transform.position};{nav}");
            }
            journal.Flush();
        }
        void Change(string kind, string subject, string detail)
        {
            string key = kind + ":" + subject;
            if (states.TryGetValue(key, out var old) && old == detail) return;
            if (states.Count >= 2048) states.Clear();
            states[key] = detail; Event(kind, subject, detail);
        }
        void AddTail(string path, bool startAtEnd)
        {
            if (tails.ContainsKey(path) || tails.Count >= 32) return;
            try
            {
                var tail = new ExperimentTraceTail(path, startAtEnd); tails.Add(path, tail);
                journal.Link("skill-casts", path, evidence: "same-process-controller-path");
                Event("trace-attached", path, "initialSkippedBytes=" + tail.InitialSkippedBytes + "; original retained");
            }
            catch (Exception e) { Event("trace-read-gap", path, e.Message); }
        }
        static string ObjectId(Component c) => c ? c.gameObject.scene.path + "/" + c.name + "#" + c.GetInstanceID() : "destroyed";
        void Event(string kind, string subject, string detail, double time = -1) => journal?.Record(kind, subject, detail, time < 0 ? Now : time);
        public void Annotate(string note) => Event("operator-note", "", note);
        public void BeginManualTrial(string prompt, string expectedKind, string expectedId)
        {
            if (plan?.trials.Length != 0) return; // 自动计划禁止人工插入试次，防止计时器结束了错误的试次。
            journal?.BeginTrial(new ExperimentTrial { prompt = prompt, expectedKind = expectedKind, expectedId = expectedId }, Now);
        }
        public void EndManualTrial(bool explicitlyNotTriggered, string note) => journal?.EndTrial(Now,
            explicitlyNotTriggered ? "operator-not-triggered" : "auto", note);
        public void LinkExternalCapture(string sessionDirectory, string originalSessionId) => journal?.Link("seal-calibration-session",
            sessionDirectory, originalSessionId, "operator-linked; independent process clock");
        public void StopExperiment(string reason = "operator-stop") { journal?.Stop(reason, Now); Prompt = "实验已结束"; DisposeSubscriptions(); }
        void OnApplicationPause(bool paused) { if (paused) StopExperiment("application-paused"); }
        void OnApplicationQuit() => StopExperiment("application-quit");
        void OnDisable() => StopExperiment("component-disabled");
        void OnDestroy() { journal?.Dispose(); if (Active == this) Active = null; }
        void DisposeSubscriptions()
        { foreach (var s in subscriptions) s.Dispose(); subscriptions.Clear(); if (subscribed) SceneManager.sceneLoaded -= SceneLoaded; subscribed = false; }
    }

    /// <summary>增量读取现有施法文件。只消费完整换行，单次最多128KB，不重录原始payload。</summary>
    public sealed class ExperimentTraceTail
    {
        public string Path { get; }
        public long InitialSkippedBytes { get; }
        long offset;
        readonly List<byte> pending = new();
        readonly byte[] buffer = new byte[8192];
        public ExperimentTraceTail(string path, bool startAtEnd = false)
        {
            Path = path;
            if (startAtEnd && File.Exists(path)) offset = new FileInfo(path).Length;
            InitialSkippedBytes = offset;
        }
        public void Poll(Action<SkillCastTrace.Entry> accept, Action<string> gap)
        {
            try
            {
                if (!File.Exists(Path)) return;
                using var file = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (file.Length < offset) { gap("source-truncated"); return; }
                file.Position = offset;
                int budget = 131072, count;
                while (budget > 0 && (count = file.Read(buffer, 0, Math.Min(budget, buffer.Length))) > 0)
                {
                    budget -= count; offset += count;
                    for (int i = 0; i < count; i++)
                    {
                        if (buffer[i] == 10)
                        {
                            string json = System.Text.Encoding.UTF8.GetString(pending.ToArray()).TrimStart('\uFEFF'); pending.Clear();
                            try { var row = JsonUtility.FromJson<SkillCastTrace.Entry>(json); if (row != null) accept(row); }
                            catch (Exception e) { gap("invalid-line:" + e.Message); }
                        }
                        else if (pending.Count < 65536) pending.Add(buffer[i]);
                        else { gap("line-exceeds-64KB"); offset = file.Length; pending.Clear(); return; }
                    }
                }
            }
            catch (Exception e) { gap(e.GetType().Name + ":" + e.Message); }
        }
    }
}
