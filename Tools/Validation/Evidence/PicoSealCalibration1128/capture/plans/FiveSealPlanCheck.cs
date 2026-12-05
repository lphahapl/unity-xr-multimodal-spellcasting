// From the PICO project root, in PowerShell:
// $csc = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
// $kit = 'D:/unity_hub/6000.3.10f1/Editor/Data'
// $capture = 'Tools/Validation/Evidence/PicoSealCalibration1128/capture'
// $exe = Join-Path (Get-Location).Path 'Library\SealCalibration1128\R2\FiveSealPlanCheck.exe'
// & $csc /nologo /r:System.Web.Extensions.dll "/out:$exe" (Resolve-Path "$capture/plans/FiveSealPlanCheck.cs").Path
// $env:MONO_PATH = "$kit/Managed/UnityEngine;$kit/Managed;$(Resolve-Path 'Library/SealCalibration1128/CaptureProject/Library/Bee/PlayerScriptAssemblies')"
// & "$kit/MonoBleedingEdge/bin/mono.exe" $exe
// Only the methods and static configuration fields of the Android managed input DLLs are read.
// No XR, Unity Editor or UnityEngine runtime APIs are invoked.
using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public static class FiveSealPlanCheck
{
    const string Evidence = "Tools/Validation/Evidence/PicoSealCalibration1128/capture/";
    const string Bee = "Library/SealCalibration1128/CaptureProject/Library/Bee/";
    const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static readonly string[] Three = { "律印", "规印", "衡印" };
    static readonly string[] Five = { "律印", "规印", "衡印", "矩印", "准印" };
    static readonly string[] Ordinary = { "Neutral", "Enter", "Hold", "Exit" };
    static readonly string[] Extended = { "Neutral", "Enter", "Hold", "Cover", "Reveal", "NearMiss", "Exit" };
    static readonly string[] UnderCover = { "Neutral", "PreCover", "CoveredEnter", "CoveredHold", "Reveal", "Exit" };

    public sealed class PlanInput { public string[] seals { get; set; } }
    static void Require(bool condition, string why) { if (!condition) throw new InvalidDataException(why); }
    static string Hash(byte[] data)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }
    static T Field<T>(object trial, string name) { return (T)trial.GetType().GetField(name).GetValue(trial); }
    static double R(double v) { return Math.Round(v, 3); }
    static void Add(Dictionary<string, int> counts, string id)
    {
        int old; counts.TryGetValue(id, out old); counts[id] = old + 1;
    }
    static bool LdcR8Occurs(MethodInfo method, double constant)
    {
        byte[] il = method.GetMethodBody().GetILAsByteArray(), operand = BitConverter.GetBytes(constant);
        for (int i=0; i+8 < il.Length; i++)
            if (il[i] == 0x23 && operand.SequenceEqual(il.Skip(i+1).Take(8))) return true;
        return false;
    }

    static object CheckPlan(Type type, string[] selected)
    {
        var build = type.GetMethod("BuildPlan", Statics);
        var next = type.GetMethod("NextPhase", Statics);
        var label = type.GetMethod("Label", Statics);
        var phaseType = type.GetNestedType("Phase", BindingFlags.NonPublic);
        var seconds = (double[])type.GetField("Seconds", Statics).GetValue(null);
        var durations = Enum.GetValues(phaseType).Cast<object>().ToDictionary(p => p.ToString(), p => seconds[Convert.ToInt32(p)]);
        var targets = selected.Concat(new[] { "natural-open", "fist" }).ToArray();
        int perRound = targets.Length * 2 + 1;
        var orders = new HashSet<string>();
        string summary = null;
        object result = null;
        for (int seed = 0; seed < 64; seed++)
        {
            var plan = ((IEnumerable)build.Invoke(null, new object[] { selected, seed })).Cast<object>().ToArray();
            Require(plan.Length == perRound * 3, "trial count");
            var windows = new Dictionary<string, int>();
            var intents = new Dictionary<string, int>();
            var standard = targets.ToDictionary(x => x, x => 0);
            var stable = targets.ToDictionary(x => x, x => 0.0);
            var rounds = new List<object>();
            double cueSeconds = 0, readySeconds = 0;
            var order = new List<string>();
            for (int round=1; round<=3; round++)
            {
                var block = plan.Skip((round-1)*perRound).Take(perRound).ToArray();
                double roundCue = 0;
                int roundWindows = 0;
                var seen = new HashSet<string>();
                for (int index = 0; index < block.Length; index++)
                {
                    var trial = block[index];
                    string name = Field<string>(trial,"target"), kind = Field<string>(trial,"trialKind");
                    int rep = Field<int>(trial,"repetition");
                    Require(Field<int>(trial,"round")==round && Field<string>(trial,"split")==(round==3?"holdout":"development"), "round or split");
                    Require(seen.Add(rep + "/" + name), "duplicate repetition");
                    string[] expected;
                    if (index == perRound-1)
                    {
                        Require(name=="衡印" && kind=="heng-covered-entry" && rep==3, "covered-entry position");
                        expected = UnderCover;
                    }
                    else
                    {
                        Require(kind=="standard" && targets.Contains(name) && rep==index/targets.Length+1, "standard trial");
                        standard[name]++;
                        expected = name=="衡印" && rep==2 ? Extended : Ordinary;
                    }
                    order.Add(name + "/" + rep);
                    object phase = Enum.Parse(phaseType,"Neutral");
                    for (int i=0; i<expected.Length; i++)
                    {
                        string key = phase.ToString();
                        Require(key==expected[i], name + " phase " + key);
                        double time = seconds[Convert.ToInt32(phase)];
                        Require(time > 0, "invalid duration");
                        string intended = (string)label.Invoke(null,new object[]{trial,phase});
                        Add(intents,intended);
                        Add(windows,key);
                        if (key=="Hold") stable[name] += time;
                        roundCue += time; roundWindows++;
                        if (key!="Exit") phase=next.Invoke(null,new object[]{trial,phase});
                    }
                }
                double ready=3.0 + (perRound-1)*.45;
                rounds.Add(new { round, split=round==3?"holdout":"development", trials=perRound, windows=roundWindows,
                                 promptedSeconds=R(roundCue), readySeconds=R(ready), idealSeconds=R(roundCue+ready) });
                cueSeconds+=roundCue; readySeconds+=ready;
            }
            orders.Add(string.Join("|",order));
            // Each standard target has two distinct attempts in each round. The additional covered-entry is not added to its standard hold.
            Require(standard.Values.All(n=>n==6) && stable.Values.All(n=>R(n)==14.4), "per-target ordinary holds");
            Require(windows["Cover"]==3 && windows["Reveal"]==6 && windows["NearMiss"]==3 &&
                    windows["PreCover"]==3 && windows["CoveredEnter"]==3 && windows["CoveredHold"]==3,"occlusion/control coverage");
            var data = new { selected, seedsChecked=64, rounds, perTargetStandardAttempts=standard, perTargetStandardHoldSeconds=stable,
                             perTargetFirstStandardExposures=3, additionalCoveredEntryHeng=3, windowsByPhase=windows,
                             windowsByIntent=intents, phaseSeconds=durations, perPersonTrials=plan.Length, perPersonWindows=windows.Values.Sum(),
                             perPersonHoldoutTrials=perRound, perPersonFirstStandardHoldoutExposures=targets.Length,
                             perPersonPromptedSeconds=R(cueSeconds), perPersonReadySeconds=R(readySeconds),
                             perPersonIdealSeconds=R(cueSeconds+readySeconds), threePeopleTrials=plan.Length*3,
                             threePeopleWindows=windows.Values.Sum()*3, threePeopleHoldoutTrials=perRound*3,
                             threePeopleIdealSeconds=R(3*(cueSeconds+readySeconds)) };
            // Compare totals in a stable key order, since the randomized target order changes dictionary insertion.
            string signature = string.Join("|", windows.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value)) + "/" +
                               string.Join("|", intents.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value)) + "/" +
                               R(cueSeconds) + "/" + R(readySeconds);
            Require(summary==null || summary==signature, "totals changed between seeds");
            summary=signature;
            if(seed==0) result=data;
        }
        Require(orders.Count==64,"randomized orders collapsed");
        return new { distinctTrialOrders=orders.Count, result };
    }

    public static int Main()
    {
        // IL2CPP's stripped BCL has a different System.Core public key. Use the compatible
        // host Mono HashSet/LINQ implementation for this isolated pure scheduling invocation.
        AppDomain.CurrentDomain.AssemblyResolve += (sender, eventArgs) =>
            new AssemblyName(eventArgs.Name).Name == "System.Core" ? typeof(Enumerable).Assembly : null;
        string planPath = Evidence+"plans/五印三人.json", sourcePath = Evidence+"source/R2/SealCalibrationSession.cs";
        string source = File.ReadAllText(sourcePath);
        Require(source.Contains("double readyFor = newRound ? 3.0 : 0.45;") &&
                source.Contains("bool newRound = index == 0 || trials[index].round != trials[index-1].round;"), "R2 readiness branch");
        Require(Hash(File.ReadAllBytes(sourcePath))=="eace4be8af052586b8ae6af93fa4efc28bf4e16bc5f8348902f866f8a717e9d5","R2 source hash");
        var config=Json.Deserialize<PlanInput>(File.ReadAllText(planPath));
        Require(config.seals!=null && config.seals.SequenceEqual(Five),"five-seal configuration");
        string apk="Builds/Pico/PicoSealCalibration1128-R2.apk";
        string apkSha=Hash(File.ReadAllBytes(apk));
        Require(apkSha=="6b7353f788eadb481bbd7528127b4221dfe1c5bbe0c165cd94141926c89daaca","signed APK hash");
        var stages=new List<object>();
        string expected=null;
        foreach (var rel in new[] {"PlayerScriptAssemblies/", "artifacts/Android/ManagedStripped/"})
        {
            string dll=Bee+rel+"NarutoVR.Game.Runtime.dll";
            byte[] bytes=File.ReadAllBytes(dll);
            string sha=Hash(bytes);
            Require(sha==(rel.StartsWith("Player") ? "e4ef9145a360ceb4bfb8a6aaec17a10cb00f57072b62b61bd2e825300aab234c" :
                       "adf8f1f562d4331c9b54b69913cb3cac2fcaf1b9add44ac4ea2875ef13de3245"),"R2 Android assembly hash");
            var assembly=Assembly.Load(bytes);
            Console.WriteLine("Checking " + rel + " " + sha);
            var type=assembly.GetType("SealCalibrationSession",true);
            var late=type.GetMethod("LateUpdate",BindingFlags.NonPublic|BindingFlags.Instance);
            Require(LdcR8Occurs(late,3.0)&&LdcR8Occurs(late,.45),"readiness constants not found in actual LateUpdate");
            var defaults=(string[])type.GetField("DefaultSeals",Statics).GetValue(null);
            Require(defaults.SequenceEqual(Three),"default scope");
            var plans=new { defaultThree=CheckPlan(type,defaults), fiveSeals=CheckPlan(type,config.seals) };
            string serialized=Json.Serialize(plans);
            Require(expected==null || expected==serialized,"stripped plan differs from unstripped");
            expected=serialized;
            stages.Add(new { dll, sha256=sha, moduleVersionId=type.Module.ModuleVersionId, seedsPerPlan=64 });
        }
        var report=new { result="PASS", scope="Offline execution of signed R2 Android build inputs; timing is the scheduled minimum with continuous tracking. Start latency, frame scheduling, instruction time, pauses, retries and player movements can add time. No player samples or XR runtime used.",
            apk, apkSha256=apkSha, configPath=planPath, configSha256=Hash(File.ReadAllBytes(planPath)),
            sourceSha256=Hash(File.ReadAllBytes(sourcePath)), assemblies=stages, seeds="0..63 per plan per assembly",
            readiness=new { atRoundStartSeconds=3.0, betweenTrialsSeconds=.45, bothHandsCurrentRequired=true },
            plans=Json.DeserializeObject(expected) };
        File.WriteAllText(Evidence+"evidence/R2/five-seal-check.json",Json.Serialize(report)+"\n",new UTF8Encoding(false));
        Console.WriteLine("PASS 2 Android DLLs x 2 plans x 64 seeds; five-seal-check.json");
        return 0;
    }
}
