using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

public static class OptionalPlanCheck
{
    public static int Main()
    {
        var type = typeof(SealCalibrationSession);
        var next = type.GetMethod("NextPhase", BindingFlags.Static | BindingFlags.NonPublic);
        var phases = type.GetNestedType("Phase", BindingFlags.NonPublic);
        foreach (var selected in new[] { new[] { "矩印", "准印" }, new[] { "矩印" }, new[] { "准印" } })
        for (int seed = 0; seed < 64; ++seed)
        {
            var plan = SealCalibrationSession.BuildPlan(selected, seed);
            int expected = (selected.Length + 2) * 6;
            if (plan.Count != expected || plan.Any(t => t.trialKind != "standard")) return 1;
            int windows = 0;
            for (int r = 1; r <= 3; ++r)
            foreach (var label in selected.Concat(new[] { "natural-open", "fist" }))
            {
                var matching = plan.Where(t => t.round == r && t.target == label).ToList();
                if (matching.Count != 2 || matching[0].repetition != 1 || matching[1].repetition != 2 ||
                    matching.Any(t => t.split != (r == 3 ? "holdout" : "development"))) return 2;
            }
            foreach (var trial in plan)
            {
                object p = Enum.Parse(phases, "Neutral");
                foreach (var name in new[] { "Neutral", "Enter", "Hold", "Exit" })
                {
                    if (p.ToString() != name) return 3;
                    ++windows;
                    if (name != "Exit") p = next.Invoke(null, new[] { (object)trial, p });
                }
            }
            if (seed == 63) Console.WriteLine("PASS " + string.Join("+", selected) + " seeds=64 trials=" + plan.Count +
                " windows=" + windows + " holdout=" + plan.Count(t => t.split == "holdout"));
        }
        return 0;
    }
}
