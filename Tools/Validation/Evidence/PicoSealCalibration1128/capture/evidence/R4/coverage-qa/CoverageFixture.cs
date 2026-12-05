using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

internal static class CoverageFixture
{
    const double Duration = 6;
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;
    static readonly List<string> Rows = new List<string>();
    static readonly List<string> Hands = new List<string>();
    static void Assert(bool condition, string cause)
    {
        if (!condition) throw new InvalidOperationException(cause);
    }

    // Duration and data below are simulated. A row with an untracked hand is kept in the raw log.
    sealed class Run
    {
        internal readonly RgbTrialCoverage coverage;
        public readonly int attempt;
        public readonly double start;
        public int rawRows, missingLeft;

        public Run(RgbTrialCoverage gate = null, int attempt = 1, double start = 10, bool phases = true)
        {
            coverage = gate ?? new RgbTrialCoverage();
            this.attempt = attempt; this.start = start;
            coverage.Begin(7, attempt, start);
            if (phases) foreach (double t in new[] { 0.0, 1.5, 3, 4.5 }) coverage.Phase(start + t);
        }

        public void RecordHands(string caseId, Func<double, bool> keep = null, Func<double, bool> missingLeftAt = null)
        {
            for (int i = 0; i < 60 * Duration; i++)
            {
                double t = i / 60.0;
                if (keep != null && !keep(t)) continue;
                bool hasLeft = missingLeftAt == null || !missingLeftAt(t);
                if (!hasLeft) ++missingLeft;
                // Row emission is independent of pose validity.
                Hands.Add(string.Join("\t",caseId,attempt.ToString(CI),(start+t).ToString("R",CI),hasLeft ? "1" : "0","1"));
                coverage.JointRecorded(start+t); ++rawRows;
            }
        }

        public SealFrameStamp Stamp(double relative, bool mapped = true)
        {
            double time = start + relative;
            return new SealFrameStamp {
                streamId = "SYNTHETIC", sourceFrameId = relative.ToString("R", CI),
                xrTimeValid = true, xrTime = (long)(time*1000000000),
                sessionTimeBefore = time + .002, sessionTimeAfter = time + .003,
                convertedTimeValid = mapped, estimatedSessionCaptureTime = mapped ? time : 0,
                round=1, trial=7, attempt=attempt, jointActive=true,
                jointFile="synthetic-hand-log", jointSessionTime=time,
                phase=relative < 1.5 ? "Neutral" : relative < 3 ? "Enter" : relative < 4.5 ? "Hold" : "Exit"
            };
        }

        public void Images(int hz = 10, Func<double,bool> keep = null, bool accept = true,
                           bool commit = true, bool mapped = true)
        {
            for (int i = 0; i < hz*Duration; i++)
            {
                double t = i / (double)hz;
                if (keep != null && !keep(t)) continue;
                var s=Stamp(t,mapped);
                if (accept) coverage.Accepted(s);
                if (commit) coverage.Committed(s);
            }
        }
        public RgbTrialCoverage.Result Check(string id,string expected,double after=3,string error=null,string reasonHas=null)
        {
            var r=coverage.Check(start+Duration,start+Duration+after,error);
            Assert(r.result==expected,id+" expected "+expected+", got "+r.result+": "+r.reason);
            Assert(reasonHas==null || r.reason.IndexOf(reasonHas,StringComparison.OrdinalIgnoreCase)>=0,id+" reason: "+r.reason);
            Assert(r.jointRows==rawRows,id+" counted hands changed on close");
            Rows.Add(string.Join("\t",id,r.result,r.reason,r.trial.ToString(),r.attempt.ToString(),
                r.accepted.ToString(),r.committed.ToString(),r.jointRows.ToString(),missingLeft.ToString(),
                r.mapped.ToString(),r.arrivalOnly.ToString(),r.rgbMaxGap.ToString("R",CI),r.handMaxGap.ToString("R",CI)));
            return r;
        }
    }

    public static int Main()
    {
        CultureInfo.CurrentCulture=CI;
        Rows.Add("case\tresult\treason\ttrial\tattempt\taccepted\tcommitted\thandRows\tleftMissing\tmapped\tarrivalOnly\trgbMaxGap\thandMaxGap");
        Hands.Add("syntheticCase\tattempt\ttime\tleftPoseAvailable\trightPoseAvailable");
        foreach (int hz in new[]{8,10})
        {
            string id="both-"+hz+"hz";
            var run=new Run(); run.RecordHands(id); run.Images(hz); run.Check(id,"passed");
        }
        var first=new Run(); first.RecordHands("first-image-only"); first.Images(10,t=>t==0);
        first.Check("first-image-only","failed",reasonHas:"RGB");
        var gap=new Run(); gap.RecordHands("1.5s-rgb-gap"); gap.Images(10,t=>t<2 || t>=3.5);
        gap.Check("1.5s-rgb-gap","failed",reasonHas:"RGB");
        var tracking=new Run(); tracking.RecordHands("400ms-left-untracked",null,t=>t>=2 && t<2.4); tracking.Images();
        Assert(tracking.missingLeft==24,"400ms should retain 24 raw rows at 60Hz");
        tracking.Check("400ms-left-untracked","passed");
        var partial=new Run(); partial.RecordHands("400ms-only-hand-rows"); partial.Images(10,t=>t<2 || t>=2.4);
        partial.Check("400ms-only-hand-rows","passed");
        var handGap=new Run(); handGap.RecordHands("1.5s-missing-hand-clock",t=>t<2 || t>=3.5); handGap.Images();
        handGap.Check("1.5s-missing-hand-clock","failed",reasonHas:"hand");
        var dropped=new Run(); dropped.RecordHands("writer-rejected-all");
        dropped.Images(10,null,accept:false,commit:false); dropped.Check("writer-rejected-all","failed",reasonHas:"RGB");
        var drain=new Run(); drain.RecordHands("writer-slow"); drain.Images(10,null,accept:true,commit:false);
        drain.Check("accepted-without-commit","draining",after:.5,reasonHas:"commit");
        drain.Check("commit-deadline-exceeded","failed",after:3,reasonHas:"commit");
        var late=new Run(); late.RecordHands("commit-arrives"); late.Images(10,null,accept:true,commit:false);
        late.Check("late-commit-in-flight","draining",after:.2);
        late.Images(10,null,accept:false,commit:true);
        late.Check("late-commit-saved","passed",after:1.1);
        var disk=new Run(); disk.RecordHands("writer-error"); disk.Images();
        disk.Check("writer-error","failed",error:"disk full",reasonHas:"disk full");
        var none=new Run(); none.Images(); none.Check("no-session-hand-rows","failed",reasonHas:"hand");
        var noPhase=new Run(phases:false); noPhase.RecordHands("no-phase-log"); noPhase.Images();
        noPhase.Check("no-phase-log","failed",reasonHas:"phase");
        var phase=new Run(phases:false);
        foreach(double offset in new[]{0.0,1.5,2,2.4,4.5}) phase.coverage.Phase(phase.start+offset);
        phase.RecordHands("missing-whole-short-phase"); phase.Images(10,t=>t<2 || t>=2.4);
        phase.Check("missing-whole-short-phase","failed",reasonHas:"phase");
        var unclocked=new Run(); unclocked.RecordHands("arrival-clock"); unclocked.Images(8,mapped:false);
        var mixed=unclocked.Check("arrival-clock","passed");
        Assert(mixed.arrivalOnly==48 && mixed.mapped==0,"unknown exposure clock must stay distinguishable");
        var old=new Run(); old.RecordHands("retry-first"); old.Images(10,t=>t<.2);
        old.Check("first-attempt-preserved","failed");
        var retry=new Run(old.coverage,attempt:2,start:18); retry.RecordHands("retry-second");
        for (int i=0;i<60;i++) { var s=old.Stamp(i*.1); retry.coverage.Committed(s); retry.coverage.Accepted(s); }
        retry.Images();
        var closed=retry.Check("second-attempt-only","passed");
        Assert(closed.committed==60 && closed.accepted==60 && old.rawRows==360,"late first-attempt frames contaminated retry");
        var foreign=new Run(); foreign.RecordHands("foreign-activity");
        for(int i=0;i<60;i++) {
            var s=foreign.Stamp(i*.1); s.trial=8;
            foreign.coverage.Accepted(s); foreign.coverage.Committed(s);
            s.trial=7; s.jointActive=false;
            foreign.coverage.Accepted(s); foreign.coverage.Committed(s);
        }
        var filtered=foreign.Check("other-trial-and-ready","failed");
        Assert(filtered.committed==0 && filtered.accepted==0,"foreign frames counted");
        File.WriteAllLines("synthetic-hands.tsv",Hands);
        File.WriteAllLines("cases.tsv",Rows);
        Console.WriteLine("PASS "+(Rows.Count-1)+" coverage checks, retained "+(Hands.Count-1)+" synthetic hand rows");
        return 0;
    }
}

