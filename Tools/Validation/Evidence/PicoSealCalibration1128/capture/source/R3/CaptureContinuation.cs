using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;

// An operator-authorized upgrade can start a new recording clock at the first
// unfinished trial. The source session is opened read-only and remains immutable.
public sealed class CaptureContinuation
{
    const string TicketName = "seal-capture-continuation.json";

    [Serializable] sealed class Ticket
    {
        public string wearer, parentSessionId, parentManifestSha256, parentEventsSha256, parentAppVersion;
        public int completed, firstTrial, previousAttempts, seed;
    }
    [Serializable] sealed class Header
    {
        public string package, appVersion;
        public string[] requested;
        public int seed, protocolVersion;
        public SealCalibrationSession.Trial[] trials;
    }
    [Serializable] sealed class Entry
    {
        public string action;
        public int trial, attempt;
    }

    readonly string ticketPath;
    readonly Ticket ticket;
    CaptureContinuation(string path, Ticket value) { ticketPath = path; ticket = value; }
    public int Seed => ticket.seed;
    public int Completed => ticket.completed;
    public int PreviousAttempts => ticket.previousAttempts;

    static string Digest(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException("续场校验未通过：" + message);
    }
    public static CaptureContinuation Load(string recordingDir, string appFiles, string[] requested)
    {
        var path = Path.Combine(appFiles, TicketName);
        if (!File.Exists(path)) return null;
        var t = JsonUtility.FromJson<Ticket>(File.ReadAllText(path));
        Require(t != null && t.wearer == "P01" && t.parentSessionId != null &&
                Regex.IsMatch(t.parentSessionId, @"\Anative-[0-9]{8}-[0-9]{6}-[a-f0-9]{8}\z"), "原场编号");
        var parent = Path.Combine(recordingDir, t.parentSessionId);
        var meta = Path.Combine(parent, "session.json");
        var journal = Path.Combine(parent, "events.jsonl");
        Require(Digest(meta) == t.parentManifestSha256 && Digest(journal) == t.parentEventsSha256, "原始文件指纹");
        var h = JsonUtility.FromJson<Header>(File.ReadAllText(meta));
        Require(h.package == "com.narutovr.pico.sealcapture" && h.appVersion == "1.1.0" &&
                h.appVersion == t.parentAppVersion && h.protocolVersion == 2 && h.seed == t.seed &&
                h.requested.SequenceEqual(requested), "版本、次序或意图");
        var plan = SealCalibrationSession.BuildPlan(requested, h.seed);
        Require(h.trials.Length == plan.Count && plan.Count == 45 && t.completed >= 0 &&
                t.completed < plan.Count && t.firstTrial == t.completed + 1, "原试次范围");
        for (int i = 0; i < plan.Count; i++)
        {
            var a = h.trials[i]; var b = plan[i];
            Require(a.target == b.target && a.repetition == b.repetition && a.round == b.round &&
                    a.trialKind == b.trialKind && a.split == b.split, "原提示 " + (i + 1));
        }
        var closed = new HashSet<int>();
        int attempts = 0;
        string last = "";
        foreach (var line in File.ReadLines(journal))
        {
            if (String.IsNullOrWhiteSpace(line)) continue;
            var e = JsonUtility.FromJson<Entry>(line);
            last = e.action;
            if (last == "trial-complete") Require(closed.Add(e.trial), "重复完成记录");
            if (e.trial == t.firstTrial) attempts = Math.Max(attempts, e.attempt);
        }
        Require(closed.SetEquals(Enumerable.Range(1, t.completed)) && attempts == t.previousAttempts, "闭合试次或尝试编号");
        Require(last == "session-open" || last == "trial-complete" || last == "aborted-pause" ||
                last == "aborted-close" || last == "aborted-clock-gap", "原场仍在记录");
        return new CaptureContinuation(path, t);
    }
    public void Commit(string newSessionDirectory)
    {
        // Moves just the one-use instruction into the newly-created child as its provenance.
        File.Move(ticketPath, Path.Combine(newSessionDirectory, "segment.json"));
    }
}
