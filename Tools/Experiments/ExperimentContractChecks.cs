using System;
using System.IO;
using System.Collections.Generic;
using NarutoVR.SealCombat;
using NarutoVR.SealCombat.Diagnostics;
using UnityEditor;
using UnityEngine;

// 此文件由run_contract_checks.py复制到隔离项目；不会导入正式游戏。
public static class ExperimentContractChecks
{
    static readonly List<string> results = new();
    static string output;
    static void Check(bool value, string label) { if (!value) throw new Exception(label); results.Add("PASS " + label); }
    public static void Run()
    {
        output = Environment.GetEnvironmentVariable("PICO_EXPERIMENT_EVIDENCE");
        try
        {
            foreach (string mode in new[] { "contract-pc-desktop", "contract-android-native" })
            {
                string root = ExperimentJournal.Root(Path.Combine(output, mode.Contains("pc") ? "pc" : "native", "files"));
                var manifest = new ExperimentManifest { execution = mode, evidenceLevel = "contract-simulation-in-unity-editor",
                    transport = "unknown", persistentRoot = Path.GetDirectoryName(Path.GetDirectoryName(root)),
                    batchId = "CONTRACT-1128-NOT-WORN", operatorNote = "Synthetic events; not streaming, not installed APK, not headset measurements" };
                using var journal = new ExperimentJournal(root, manifest);
                Check(journal.IsOpen, mode + ": write opens");
                journal.BeginTrial(new ExperimentTrial { prompt = "模拟成印事件", expectedKind = "seal-confirmed", expectedId = "衡印" }, 10, 20);
                journal.Record("sample", "fixture", "synthetic sample", 10.2);
                journal.Record("seal-confirmed", "衡印", "pre-trial history", 9, key: "old:1");
                journal.Record("seal-confirmed", "衡印", "synthetic event", 11, key: "session:1");
                journal.Record("seal-confirmed", "衡印", "duplicate", 11.1, key: "session:1");
                journal.Record("seal-confirmed", "衡印", "after-deadline", 21, key: "future:1");
                Check(journal.Current.matches == 1 && journal.Current.firstMatchLatency == 1, mode + ": dedupe/time window/latency");
                Check(journal.EndTrial(20) && !journal.EndTrial(20), mode + ": end exactly once");
                journal.BeginTrial(new ExperimentTrial { prompt = "没有任何观测样本", expectedKind = "activation_accepted" }, 30);
                journal.EndTrial(31);
                journal.BeginTrial(new ExperimentTrial { prompt = "有采样但预期事件没有出现", expectedKind = "activation_accepted" }, 40);
                journal.Record("sample", "fixture", "synthetic sample", 40.1); journal.EndTrial(41);
                journal.BeginTrial(new ExperimentTrial { prompt = "人工明确报告未触发", expectedKind = "activation_accepted" }, 50);
                journal.EndTrial(51, "operator-not-triggered", "SYNTHETIC operator report, not user measurement");
                journal.BeginTrial(new ExperimentTrial { prompt = "中途退出", expectedKind = "activation_accepted" }, 60);
                journal.Snapshot("config-test", "fixture", "{\"threshold\":0.5}", 60.2);
                journal.Snapshot("config-test", "fixture", "{\"threshold\":0.5}", 60.3);
                Check(journal.IsOpen, mode + ": snapshot write " + journal.Error);
                journal.Stop("simulated-pause", 61);
                string[] saved = File.ReadAllLines(Path.Combine(journal.DirectoryPath, "trials.jsonl"));
                Check(saved.Length == 5 && saved[0].Contains("observed") && saved[1].Contains("no-samples") &&
                    saved[2].Contains("unknown-not-observed") && saved[3].Contains("operator-not-triggered") && saved[4].Contains("interrupted"), mode + ": outcomes distinct");
                Check(Directory.GetFiles(Path.Combine(journal.DirectoryPath, "snapshots")).Length == 1, mode + ": snapshot dedupe");
                using var retry = new ExperimentJournal(root, manifest);
                Check(retry.Id != journal.Id, mode + ": retry has new ID and preserves prior attempt");
                retry.Stop("test-finished", 1);
            }
            using (var cap = new ExperimentJournal(Path.Combine(output, "capacity"), new ExperimentManifest(), 1))
            {
                cap.BeginTrial(new ExperimentTrial(), 0);
                for (int i = 0; i < 200 && cap.IsOpen; i++) cap.Record("sample", "", new string('x', 8192), i);
                Check(!cap.IsOpen && File.Exists(Path.Combine(cap.DirectoryPath, "closed.json")), "capacity stops without recursive close");
                Check(File.ReadAllLines(Path.Combine(cap.DirectoryPath, "trials.jsonl")).Length == 1, "capacity interruption commits once");
            }
            string forbidden = Path.Combine(output, "parent-is-file"); File.WriteAllText(forbidden, "fixture");
            using (var fail = new ExperimentJournal(forbidden, new ExperimentManifest()))
                Check(!fail.IsOpen && fail.Error != null, "IO failure does not throw into gameplay");
            string trace = Path.Combine(output, "tail.jsonl");
            var tail = new ExperimentTraceTail(trace); int accepted = 0, gaps = 0;
            string row = JsonUtility.ToJson(new SkillCastTrace.Entry { session = "synthetic", sequence = 1, stage = "activation_accepted", time = 1 });
            File.WriteAllText(trace, row);
            tail.Poll(x => accepted++, e => gaps++); Check(accepted == 0, "trace waits for complete line");
            File.AppendAllText(trace, "\n"); tail.Poll(x => accepted++, e => gaps++); tail.Poll(x => accepted++, e => gaps++);
            Check(accepted == 1 && gaps == 0, "trace does not reread complete line");
            File.AppendAllText(trace, "not json\n" + row + "\n"); tail.Poll(x => accepted++, e => gaps++);
            Check(accepted == 2 && gaps == 1, "trace preserves later rows after invalid line");
            var live = new ExperimentTraceTail(trace, true);
            live.Poll(x => accepted++, e => gaps++);
            File.AppendAllText(trace, row + "\n"); live.Poll(x => accepted++, e => gaps++);
            Check(live.InitialSkippedBytes > 0 && accepted == 3, "mid-session tail skips backlog and reads new events");
            File.WriteAllLines(Path.Combine(output, "unity-contract-results.txt"), results);
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            results.Add("FAIL " + e); File.WriteAllLines(Path.Combine(output, "unity-contract-results.txt"), results);
            Debug.LogException(e); EditorApplication.Exit(1);
        }
    }
}
