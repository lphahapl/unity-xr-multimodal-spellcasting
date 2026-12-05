using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using NarutoVR.SealLab;
using Lab = NarutoVR.SealLab.SealLab;

// Calibration-only scene. A cue is the intended action, independent of classifier output.
[DefaultExecutionOrder(320)]
public sealed class SealCalibrationSession : MonoBehaviour
{
    static readonly string[] AllSeals = { "规印", "矩印", "准印", "绳印", "衡印", "律印" };
    static readonly string[] DefaultSeals = { "律印", "规印", "衡印" };
    const string Open = "natural-open", Fist = "fist";
    const string Standard = "standard", CoveredEntry = "heng-covered-entry";
    const int Rounds = 3;
    enum Phase { Neutral, Enter, Hold, Cover, Reveal, NearMiss, Exit, PreCover, CoveredEnter, CoveredHold }
    static readonly double[] Seconds = { 2, 2.6, 2.4, 2.0, 2.0, 2.4, 1.8, 3.0, 2.6, 2.4 };
    static readonly Phase[] CoveredPhases = { Phase.Neutral, Phase.PreCover, Phase.CoveredEnter, Phase.CoveredHold, Phase.Reveal, Phase.Exit };
    [Serializable] public sealed class Options { public string[] seals; }
    [Serializable] public sealed class Trial { public int round, repetition; public string target, split, trialKind; }
    [Serializable] sealed class SessionInfo
    {
        public string utc, platform, device, package, build, appVersion, engine, source, inputMeaning;
        public int seed, protocolVersion;
        public string[] requested;
        public List<Trial> trials;
    }
    [Serializable] sealed class EventRow
    {
        public string utc, action, target, label, phase, file, featureFile, split, trialKind;
        public double time;
        public int trial, round, repetition, attempt, rows, leftValid, rightValid, bothValid;
    }
    [Serializable] sealed class FeatureRow
    {
        public string label;
        public double time;
        public int leftVersion, rightVersion;
        public List<SealFeature> features;
    }

    Lab lab;
    Text ui;
    AudioSource speaker;
    AudioClip cue, coveredStartCue;
    readonly SealRecording recorder = new SealRecording();
    readonly SealFrame sample = new SealFrame();
    readonly FeatureRow values = new FeatureRow();
    StreamWriter journal, features;
    List<Trial> trials;
    string folder, featureFile, label, message;
    int index, attempt, leftValid, rightValid, bothValid;
    bool active, done, paused, initialized;
    double phaseStart, readySince = -1, lastFrameTime = -1, nextPaint;
    Phase phase;
    static double Clock => Time.realtimeSinceStartupAsDouble;
    static StreamWriter NewText(string path) =>
        new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));

    public static List<Trial> BuildPlan(string[] seals, int seed)
    {
        if (seals == null || seals.Length == 0) throw new ArgumentException("至少选一个印");
        var selected = new HashSet<string>();
        foreach (string s in seals)
            if (Array.IndexOf(AllSeals, s) < 0 || !selected.Add(s)) throw new ArgumentException("未知或重复的印名：" + s);
        var rng = new System.Random(seed);
        var result = new List<Trial>();
        for (int r = 1; r <= Rounds; r++)
        {
            string split = r == Rounds ? "holdout" : "development";
            for (int repetition = 1; repetition <= 2; repetition++)
            {
                var block = new List<string>(seals) { Open, Fist };
                for (int i = block.Count - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (block[i], block[j]) = (block[j], block[i]);
                }
                if (result.Count > 0 && result[result.Count - 1].target == block[0])
                    (block[0], block[1]) = (block[1], block[0]);
                foreach (var s in block) result.Add(new Trial { round = r, repetition = repetition, target = s,
                    split = split, trialKind = Standard });
            }
            if (selected.Contains("衡印"))
                result.Add(new Trial { round = r, repetition = 3, target = "衡印", split = split, trialKind = CoveredEntry });
        }
        return result;
    }

    public static string ValidateProtocol()
    {
        for (int seed = 0; seed < 64; seed++)
        {
            var plan = BuildPlan(AllSeals, seed);
            if (plan.Count != 51) throw new Exception("Expected 48 standard plus 3 covered-entry trials");
            var block = new HashSet<string>();
            for (int i = 0; i < plan.Count; ++i)
            {
                var t = plan[i];
                int slot = i % 17;
                if (t.round != 1 + i / 17 || t.split != (i >= 34 ? "holdout" : "development"))
                    throw new Exception("Invalid round or split");
                if (slot == 16)
                {
                    if (t.trialKind != CoveredEntry || t.target != "衡印" || t.repetition != 3)
                        throw new Exception("Missing pre-occluded first formation");
                    continue;
                }
                if (slot % 8 == 0) block.Clear();
                if (!block.Add(t.target) || t.repetition != 1 + slot / 8 || t.trialKind != Standard ||
                    (i > 0 && t.target == plan[i-1].target))
                    throw new Exception("Invalid trial order or split");
                if (Label(t, Phase.Enter) == Label(t, Phase.Hold) || Label(t, Phase.Exit) == Label(t, Phase.Hold) ||
                    Label(t, Phase.Neutral) != "none" ||
                    ((t.target == Fist || t.target == Open) && !Label(t, Phase.Hold).StartsWith("none/")))
                    throw new Exception("Invalid intention labels");
            }
        }
        var defaults = BuildPlan(DefaultSeals, 1128);
        if (defaults.Count != 33 || defaults.FindAll(t => t.split == "holdout").Count != 11 ||
            BuildPlan(new[] { "律印" }, 1128).Count != 18)
            throw new Exception("Unexpected default holdout or optional selection");
        int windows = 0;
        foreach (var t in defaults)
        {
            var p = Phase.Neutral;
            while (true)
            {
                windows++;
                if (p == Phase.Exit) break;
                p = NextPhase(t, p);
            }
        }
        if (windows != 147 || Label(defaults[0], Phase.Cover) == Label(defaults[0], Phase.Hold) ||
            Label(defaults[10], Phase.PreCover) == Label(defaults[10], Phase.CoveredEnter) ||
            !Label(defaults[0], Phase.NearMiss).StartsWith("near_miss/")) throw new Exception("Missing Heng controls");
        return "protocol 2: default 3 seals, 33 trials, 147 windows, round 3 has 11 holdout; 3 independent heng-covered-entry trials";
    }

    static string Label(Trial t, Phase p)
    {
        if (p == Phase.Neutral) return "none";
        if (p == Phase.Enter) return "entry/" + t.target;
        if (p == Phase.Exit) return "exit/" + t.target;
        if (p == Phase.PreCover) return "covered-neutral/衡印";
        if (p == Phase.CoveredEnter) return "covered-entry/衡印";
        if (p == Phase.CoveredHold) return "covered-hold/衡印";
        if (p == Phase.Cover) return "covered/衡印";
        if (p == Phase.Reveal) return "revealed/衡印";
        if (p == Phase.NearMiss) return "near_miss/左食指指地";
        return t.target == Open || t.target == Fist ? "none/" + t.target : t.target;
    }
    static Phase NextPhase(Trial t, Phase p)
    {
        if (t.trialKind == CoveredEntry)
            return CoveredPhases[Array.IndexOf(CoveredPhases, p) + 1];
        if (p == Phase.Hold && (t.target != "衡印" || t.repetition != 2)) return Phase.Exit;
        return (Phase)((int)p + 1);
    }
    static string Display(string s) => s == Fist ? "双手自然握拳" : s == Open ? "双手自然张开" : s;
    static bool Current(HandSnapshot h, double now) =>
        Lab.IsCurrentHand(h, now, Lab.DefaultStaleAfterSeconds);

    void Start()
    {
        try
        {
            lab = GetComponent<Lab>();
            var view = GetComponent<SealLabView>();
            ui = view.statusText;
            if (!ui || !lab || !lab.xrHandsSource || !lab.xrHandsSource.IsConfigured)
                throw new InvalidOperationException("场景缺少头显文字或直接追踪的双手来源");
            view.statusText = null; // Keep the existing hand visual, own just the cue text.
            ui.fontSize = 42;
            ui.alignment = TextAnchor.MiddleCenter;
            ui.supportRichText = true;
            ui.color = Color.white;
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.spatialBlend = 0;
            var tone = new float[1600];
            for (int i = 0; i < tone.Length; i++)
                tone[i] = .18f * Mathf.Sin(i * 2 * Mathf.PI * 740 / 16000) * Mathf.Sin(i * Mathf.PI / tone.Length);
            cue = AudioClip.Create("换动作", tone.Length, 1, 16000, false);
            cue.SetData(tone, 0);
            // A low/high double tone uniquely marks first formation with the hand already covered.
            var doubleTone = new float[4000];
            for (int n = 0; n < 1440; n++)
            {
                float envelope = .18f * Mathf.Sin(n * Mathf.PI / 1440);
                doubleTone[n] = envelope * Mathf.Sin(n * 2 * Mathf.PI * 540 / 16000);
                doubleTone[2560 + n] = envelope * Mathf.Sin(n * 2 * Mathf.PI * 990 / 16000);
            }
            coveredStartCue = AudioClip.Create("遮挡起形", doubleTone.Length, 1, 16000, false);
            coveredStartCue.SetData(doubleTone, 0);
            string config = Path.Combine(Application.persistentDataPath, "seal-capture-plan.json");
            string[] requested = File.Exists(config) ? JsonUtility.FromJson<Options>(File.ReadAllText(config))?.seals : DefaultSeals;
            int seed = Guid.NewGuid().GetHashCode();
            trials = BuildPlan(requested, seed);
            folder = Path.Combine(lab.RecordingDirectory, "native-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(folder);
            using (var w = NewText(Path.Combine(folder, "session.json")))
                w.Write(JsonUtility.ToJson(new SessionInfo { utc = DateTime.UtcNow.ToString("o"), platform = Application.platform.ToString(),
                    device = SystemInfo.deviceModel, package = Application.identifier, build = Application.buildGUID,
                    engine = Application.unityVersion, appVersion = Application.version, source = lab.TrackingSource,
                    protocolVersion = 2, seed = seed, requested = requested, trials = trials,
                    inputMeaning = "prompt-clock intent; source on each raw frame; standard repetition 1 is first exposure that round; heng-covered-entry begins under cover" }, true));
            journal = NewText(Path.Combine(folder, "events.jsonl"));
            initialized = true;
            Event("session-open");
            Debug.Log("PICO_SEAL_CAPTURE_WAIT " + folder);
        }
        catch (Exception e) { Fail(e); }
    }

    void LateUpdate()
    {
        if (!initialized || done || paused) return;
        try
        {
            double now = Clock;
            var frame = lab.Frame;
            if (!active)
            {
                bool both = frame != null && Current(frame.left, now) && Current(frame.right, now);
                if (!both) readySince = -1;
                else if (readySince < 0) readySince = now;
                // First cue waits for the headset and both hands; restart a paused trial from neutral.
                bool newRound = index == 0 || trials[index].round != trials[index-1].round;
                double readyFor = newRound ? 3.0 : 0.45;
                if (readySince < 0 || now - readySince < readyFor)
                {
                    Paint($"第 {trials[index].round} / 3 轮\n双手放到视野内，自然放松\n跟随文字动作，提示音表示换步\n" +
                          (both ? $"准备 {Math.Ceiling(readyFor - (now - readySince))} 秒" : "等待左右手追踪"), now);
                    return;
                }
                BeginTrial(now);
                return;
            }
            if (now - phaseStart > Seconds[(int)phase] + 0.8)
            {
                EndTrial("aborted-clock-gap");
                return;
            }
            if (frame != null && frame.time >= phaseStart && frame.time > lastFrameTime)
                Record(frame);
            if (now - phaseStart >= Seconds[(int)phase])
            {
                Event("phase-end");
                if (phase == Phase.Exit)
                {
                    EndTrial("trial-complete");
                    index++;
                    attempt = 0;
                    if (index == trials.Count)
                    {
                        Event("session-complete");
                        done = true;
                        ui.text = "三轮采集已保存\n可以摘下头显";
                        journal.Dispose(); journal = null;
                        Debug.Log("PICO_SEAL_CAPTURE_COMPLETE " + folder);
                    }
                    return;
                }
                StartPhase(NextPhase(trials[index], phase), now);
            }
            PaintCue(now);
        }
        catch (Exception e) { Fail(e); }
    }

    void BeginTrial(double now)
    {
        attempt++;
        recorder.Start(folder);
        featureFile = Path.GetFileNameWithoutExtension(recorder.Path) + ".features.jsonl";
        features = NewText(Path.Combine(folder, featureFile));
        active = true;
        lastFrameTime = -1;
        phase = Phase.Neutral;
        label = Label(trials[index], phase);
        Event("trial-start");
        StartPhase(Phase.Neutral, now);
        Debug.Log("PICO_SEAL_CAPTURE_TRIAL " + (index + 1) + "/" + trials.Count + " " + trials[index].target);
        PaintCue(now);
    }

    void StartPhase(Phase next, double now)
    {
        phase = next; phaseStart = now; label = Label(trials[index], phase);
        leftValid = rightValid = bothValid = 0;
        nextPaint = 0;
        speaker.PlayOneShot(phase == Phase.CoveredEnter ? coveredStartCue : cue);
        Event("cue");
    }
    void PaintCue(double now)
    {
        var trial = trials[index];
        string target = Display(trial.target);
        if (trial.trialKind == CoveredEntry)
        {
            string instruction = phase switch
            {
                Phase.Neutral => "左手自然放松\n右手放在旁边",
                Phase.PreCover => "左手继续放松，暂不摆印\n右手轻挡左手食指根附近",
                Phase.CoveredEnter => "右手保持原位\n现在开始摆左手衡印",
                Phase.CoveredHold => "保持衡印\n右手继续轻挡",
                Phase.Reveal => "移开右手\n左手继续保持衡印",
                _ => "松开衡印\n双手回到自然位置"
            };
            Paint($"第 {trial.round} / 3 轮　　第 {index + 1} / {trials.Count} 次\n先遮再摆　{Array.IndexOf(CoveredPhases, phase) + 1} / 6\n\n" +
                $"<size=46>{instruction}</size>\n\n剩余 {Math.Max(0, Seconds[(int)phase] - (now - phaseStart)):0.0} 秒", now);
            return;
        }
        string action = phase == Phase.Neutral ? "双手自然放松，暂不摆印" :
            phase == Phase.Enter ? "现在摆出　" + target :
            phase == Phase.Hold ? "保持　" + target :
            phase == Phase.Cover ? "保持左手衡印\n用右手轻挡左手指尖" :
            phase == Phase.Reveal ? "移开右手\n左手继续保持衡印" :
            phase == Phase.NearMiss ? "松开衡印\n左手食指指向地面" : "现在松开，回到自然手位";
        Paint($"第 {trial.round} / 3 轮　　第 {index + 1} / {trials.Count} 次\n\n<size=52>{action}</size>\n\n" +
            (phase == Phase.Neutral ? "下一动作　" + target + "\n" : "") +
            $"剩余 {Math.Max(0, Seconds[(int)phase] - (now - phaseStart)):0.0} 秒", now);
    }
    void Paint(string text, double now)
    {
        if (now < nextPaint) return;
        nextPaint = now + .12;
        ui.text = text;
    }
    void Record(SealFrame frame)
    {
        sample.time = frame.time; sample.source = frame.source; sample.skeleton = frame.skeleton;
        sample.label = label; sample.left = frame.left; sample.right = frame.right;
        recorder.Write(sample);
        values.time = frame.time; values.label = label; values.leftVersion = frame.left.version;
        values.rightVersion = frame.right.version; values.features = lab.Features;
        features.WriteLine(JsonUtility.ToJson(values));
        if (recorder.FrameCount % 30 == 0) features.Flush();
        bool l = Current(frame.left, frame.time), r = Current(frame.right, frame.time);
        if (l) leftValid++;
        if (r) rightValid++;
        if (l && r) bothValid++;
        lastFrameTime = frame.time;
    }
    void Event(string action)
    {
        var t = index < trials.Count ? trials[index] : null;
        journal.WriteLine(JsonUtility.ToJson(new EventRow { action = action, time = Clock, utc = DateTime.UtcNow.ToString("o"),
            trial = t != null ? index + 1 : 0, round = t?.round ?? 0, repetition = t?.repetition ?? 0,
            attempt = attempt, split = t?.split ?? "", target = t?.target ?? "", trialKind = t?.trialKind ?? "", phase = active ? phase.ToString() : "",
            label = active ? label : "", file = active ? Path.GetFileName(recorder.Path) : "", featureFile = active ? featureFile : "",
            rows = active ? recorder.FrameCount : 0, leftValid = leftValid, rightValid = rightValid, bothValid = bothValid }));
        journal.Flush();
    }
    void EndTrial(string reason)
    {
        recorder.Dispose();
        features?.Dispose(); features = null;
        Event(reason);
        active = false; readySince = -1; nextPaint = 0;
    }
    void OnApplicationPause(bool value)
    {
        paused = value; readySince = -1;
        if (!value || !initialized || done || !active) return;
        try { EndTrial("aborted-pause"); } catch (Exception e) { Fail(e); }
    }
    void Fail(Exception e)
    {
        done = true;
        message = "采集已停止\n" + e.Message;
        if (ui) ui.text = message;
        Debug.LogError("PICO_SEAL_CAPTURE_ERROR " + e);
    }
    void OnDestroy()
    {
        try { if (active && journal != null) EndTrial("aborted-close"); }
        finally { recorder.Dispose(); features?.Dispose(); journal?.Dispose(); if (cue) Destroy(cue); if (coveredStartCue) Destroy(coveredStartCue); }
    }
}
