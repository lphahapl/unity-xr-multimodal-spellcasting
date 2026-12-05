using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using UnityEngine;

namespace NarutoVR.SealCombat.Diagnostics
{
    [Serializable] public sealed class ExperimentTrial
    {
        public string prompt = "", expectedKind = "", expectedId = "";
        public float preparationSeconds = 5, durationSeconds = 15;
    }
    [Serializable] public sealed class ExperimentPlan
    {
        public bool enabled, showCue = true;
        public string batchId = "", operatorNote = "", declaredTransport = "unknown", provenanceEvidence = "";
        public string dataRole = "unknown";
        public float sampleInterval = .5f;
        public int maxMegabytes = 8, maxMinutes = 30;
        public ExperimentTrial[] trials = Array.Empty<ExperimentTrial>();
    }
    [Serializable] public sealed class ExperimentManifest
    {
        public int schema = 1;
        public string experimentId, batchId, utc, platform, deviceModel, xrDevice, xrManufacturer, xrRuntime;
        public string execution, transport = "unknown", declaredTransport, provenanceEvidence;
        public string appVersion, buildGuid, unityVersion, package, persistentRoot, initialScene, sourceRevision;
        public string evidenceLevel = "runtime-observation", operatorNote;
        public string dataRole = "unknown", independence = "unverified";
        public ExperimentPlan plan;
    }
    [Serializable] public sealed class ExperimentRow
    {
        public int schema = 1, trial;
        public long seq;
        public string experimentId, utc, kind, subject, detail, source, sourceKey;
        public double time, receivedAt;
    }
    [Serializable] public sealed class ExperimentTrialResult
    {
        public int trial, samples, matches;
        public string prompt, expectedKind, expectedId, outcome, reason, utc;
        public double started, ended, elapsed, firstMatchLatency = -1;
    }
    [Serializable] public sealed class ExperimentLink
    {
        public string role, path, externalSessionId, evidence = "unknown";
    }

    /// <summary>实验写盘层。事件文件是恢复依据；结果文件只追加，每个试次只结束一次。不修改玩法状态。</summary>
    public sealed class ExperimentJournal : IDisposable
    {
        readonly List<ExperimentTrialResult> trials = new();
        readonly HashSet<string> eventKeys = new(), links = new();
        readonly HashSet<string> snapshots = new();
        readonly long limit;
        StreamWriter timeline, results;
        long bytes, sequence;
        double nextFlush, lastTime;
        ExperimentTrialResult current;
        bool stopped, closing;
        double activeUntil = double.PositiveInfinity;
        public string DirectoryPath { get; }
        public string Id { get; }
        public string Error { get; private set; }
        public bool IsOpen => !stopped && timeline != null;
        public int TrialNumber => current?.trial ?? 0;
        public ExperimentTrialResult Current => current;
        public static string Root(string persistentPath) => Path.Combine(persistentPath, "Diagnostics", "experiments");

        public ExperimentJournal(string root, ExperimentManifest manifest, int maxMegabytes = 8)
        {
            Id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N");
            DirectoryPath = Path.Combine(root, Id);
            limit = Math.Max(1, Math.Min(64, maxMegabytes)) * 1024L * 1024L;
            try
            {
                // 不自动删除旧证据。目录总量到限后拒绝新实验，先导出再由用户清理。
                if (Directory.Exists(root))
                {
                    long total = 0; int files = 0;
                    foreach (string path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                    {
                        if (++files > 20000 || (total += new FileInfo(path).Length) > 512L * 1024 * 1024)
                            throw new IOException("实验目录超过512MB或20000文件，请先导出并整理旧实验");
                    }
                }
                Directory.CreateDirectory(DirectoryPath);
                manifest.experimentId = Id; manifest.utc = DateTime.UtcNow.ToString("O");
                File.WriteAllText(Path.Combine(DirectoryPath, "manifest.json"), JsonUtility.ToJson(manifest, true), new UTF8Encoding(false));
                timeline = Open("timeline.jsonl"); results = Open("trials.jsonl");
                Record("experiment-start", "", "只有被记录的运行事实；不自动证明佩戴或串流传输", 0);
                Flush();
            }
            catch (Exception e) { Fail(e); }
        }
        StreamWriter Open(string name) => new(new FileStream(Path.Combine(DirectoryPath, name), FileMode.CreateNew,
            FileAccess.Write, FileShare.Read), new UTF8Encoding(false), 8192);

        public bool BeginTrial(ExperimentTrial trial, double now, double until = double.PositiveInfinity)
        {
            if (!IsOpen || current != null || trials.Count >= 256 || trial == null) return false;
            activeUntil = until;
            current = new ExperimentTrialResult { trial = trials.Count + 1, prompt = Cut(trial.prompt), expectedKind = Cut(trial.expectedKind),
                expectedId = Cut(trial.expectedId), started = now, outcome = "running" };
            Record("trial-start", current.expectedId, JsonUtility.ToJson(current), now); Flush();
            return IsOpen;
        }
        /// <summary>sourceKey 由来源会话+事件序号构成；重复投递不会重复命中。迟到或历史事件不归入当前试次。</summary>
        public void Record(string kind, string subject, string detail, double now, string source = "observer", string key = "", double received = -1)
        {
            if (!IsOpen || closing || double.IsNaN(now) || double.IsInfinity(now)) return;
            lastTime = Math.Max(lastTime, received < 0 ? now : received);
            bool belongs = current != null && now >= current.started && now <= activeUntil;
            if (!string.IsNullOrEmpty(key))
            {
                if (eventKeys.Contains(key)) return;
                if (eventKeys.Count >= 8192) { Stop("capacity-dedupe", lastTime); return; }
                eventKeys.Add(key);
            }
            var row = new ExperimentRow { experimentId = Id, seq = ++sequence, trial = belongs ? current.trial : 0,
                utc = DateTime.UtcNow.ToString("O"), time = now, receivedAt = lastTime, kind = Cut(kind), subject = Cut(subject),
                detail = Cut(detail), source = Cut(source), sourceKey = Cut(key) };
            try
            {
                string json = JsonUtility.ToJson(row);
                int size = Encoding.UTF8.GetByteCount(json) + 1;
                if (bytes + size > limit) { Stop("capacity-timeline", lastTime); return; }
                timeline.WriteLine(json); bytes += size;
                if (belongs)
                {
                    if (kind == "sample") current.samples++;
                    if (!string.IsNullOrEmpty(current.expectedKind) && kind == current.expectedKind &&
                        (string.IsNullOrEmpty(current.expectedId) || subject == current.expectedId))
                    {
                        current.matches++;
                        if (current.firstMatchLatency < 0) current.firstMatchLatency = now - current.started;
                    }
                }
                if (lastTime >= nextFlush) { Flush(); nextFlush = lastTime + 1; }
            }
            catch (Exception e) { Fail(e); }
        }
        public bool EndTrial(double now, string outcome = "auto", string reason = "")
        {
            if (!IsOpen || current == null) return false;
            // 自动缺失只说明没有观察到预期事件，不能证明玩家做了动作或玩法绝对未触发。
            var done = current;
            done.outcome = outcome == "auto" ? (done.matches > 0 ? "observed" : done.samples == 0 ? "no-samples" : "unknown-not-observed") : outcome;
            done.reason = Cut(reason); done.ended = now; done.elapsed = Math.Max(0, now - done.started); done.utc = DateTime.UtcNow.ToString("O");
            current = null; trials.Add(done);
            try { results.WriteLine(JsonUtility.ToJson(done)); results.Flush(); WriteSummary(); }
            catch (Exception e) { Fail(e); return false; }
            Record("trial-end", done.trial.ToString(), JsonUtility.ToJson(done), now); Flush();
            return true;
        }
        public void Link(string role, string path, string externalSessionId = "", string evidence = "unknown")
        {
            if (!IsOpen || string.IsNullOrWhiteSpace(path) || links.Count >= 256 || !links.Add(role + "|" + path)) return;
            try
            {
                File.AppendAllText(Path.Combine(DirectoryPath, "links.jsonl"), JsonUtility.ToJson(new ExperimentLink
                { role = Cut(role), path = Cut(path), externalSessionId = Cut(externalSessionId), evidence = Cut(evidence) }) + "\n", new UTF8Encoding(false));
            }
            catch (Exception e) { Fail(e); }
        }
        /// <summary>配置和已有拒识快照以内容哈希去重保存，避免引用的SO只留下进程内instanceID。</summary>
        public void Snapshot(string role, string name, string json, double now)
        {
            if (!IsOpen || json == null) return;
            byte[] data = Encoding.UTF8.GetBytes(json);
            if (data.Length > 262144) { Record("snapshot-gap", name, "单份快照超过256KB", now); return; }
            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
            if (snapshots.Contains(hash)) return;
            if (snapshots.Count >= 256 || bytes + data.Length > limit) { Stop("capacity-snapshots", now); return; }
            try
            {
                string folder = Path.Combine(DirectoryPath, "snapshots"); Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, hash + ".json"); File.WriteAllBytes(path, data);
                snapshots.Add(hash); bytes += data.Length;
                Link(role, path, evidence: "sha256=" + hash);
                Record("snapshot", name, role + ";sha256=" + hash, now);
            }
            catch (Exception e) { Fail(e); }
        }
        public void Flush() { try { timeline?.Flush(); results?.Flush(); } catch (Exception e) { Fail(e); } }
        public void Stop(string reason, double now)
        {
            if (!IsOpen || closing) return;
            closing = true;
            EndTrial(now, "interrupted", reason);
            if (Error != null) { CloseWriters(); return; }
            stopped = true;
            try
            {
                timeline?.Flush(); results?.Flush(); WriteSummary();
                File.WriteAllText(Path.Combine(DirectoryPath, "closed.json"), JsonUtility.ToJson(new ExperimentRow
                { experimentId = Id, kind = "closed", detail = reason, time = now, utc = DateTime.UtcNow.ToString("O") }));
            }
            catch (Exception e) { Error = e.Message; }
            CloseWriters();
        }
        void WriteSummary()
        {
            var text = new StringBuilder("# 实验 " + Id + "\n\n结果只代表事件观察；unknown 不等于失败，observed 不等于技能最终效果完成。\n\n");
            foreach (var t in trials)
                text.AppendLine($"- 试次 {t.trial}: {t.prompt.Replace('\n', ' ')} | {t.outcome} | {t.elapsed:F3}s | 样本 {t.samples} | 匹配 {t.matches} | 首次延迟 {t.firstMatchLatency:F3}s | {t.reason}");
            File.WriteAllText(Path.Combine(DirectoryPath, "summary.md"), text.ToString(), new UTF8Encoding(false));
        }
        void Fail(Exception e)
        {
            Error = e.GetType().Name + ": " + e.Message; stopped = true; CloseWriters();
            // 不在异常路径递归写日志；保留缺少closed.json供导出器识别中断。
        }
        void CloseWriters() { try { timeline?.Dispose(); } catch { } try { results?.Dispose(); } catch { } timeline = null; results = null; }
        static string Cut(string value) => string.IsNullOrEmpty(value) ? "" : value.Length <= 8192 ? value : value.Substring(0, 8192) + " [truncated]";
        public void Dispose() { if (IsOpen) Stop("disposed", lastTime); else CloseWriters(); }
    }
}
