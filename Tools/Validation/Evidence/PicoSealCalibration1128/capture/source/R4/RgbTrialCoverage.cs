using System;
using System.Collections.Generic;

// Completeness of the two recordings. A missing hand pose is an observation and is
// retained; the hand clock and image clock themselves must keep producing records.
internal sealed class RgbTrialCoverage
{
    public const double MaxGapSeconds = .75, MinImagesPerSecond = 4, DrainSeconds = 2;
    [Serializable] public sealed class Result
    {
        public string result, reason;
        public int trial, attempt, accepted, committed, jointRows, mapped, arrivalOnly;
        public double start, end, rgbMaxGap, handMaxGap, seconds;
    }
    readonly object gate = new object();
    readonly List<double> times = new List<double>();
    readonly List<double> phaseStarts = new List<double>();
    int trial, attempt, accepted, mapped, joints;
    double start, previousJoint, longestJointGap;

    public void Begin(int ordinal, int physicalAttempt, double at)
    {
        lock (gate)
        {
            trial=ordinal; attempt=physicalAttempt; start=previousJoint=at;
            accepted=mapped=joints=0; longestJointGap=0; times.Clear(); phaseStarts.Clear();
        }
    }
    public void Phase(double at) { lock (gate) phaseStarts.Add(at); }
    public void JointRecorded(double time)
    {
        lock(gate)
        {
            if(time<start || (joints>0 && time<=previousJoint)) return;
            longestJointGap=Math.Max(longestJointGap,time-previousJoint); previousJoint=time; ++joints;
        }
    }
    bool Matches(SealFrameStamp s) => s.jointActive && s.trial==trial && s.attempt==attempt;
    public void Accepted(SealFrameStamp s) { lock(gate) if(Matches(s)) ++accepted; }
    public void Committed(SealFrameStamp s)
    {
        lock(gate)
        {
            if(!Matches(s)) return;
            times.Add(s.convertedTimeValid ? s.estimatedSessionCaptureTime : s.sessionTimeAfter);
            if(s.convertedTimeValid) ++mapped;
        }
    }
    public Result Check(double end, double now, string writerError)
    {
        lock(gate)
        {
            var r=new Result {trial=trial,attempt=attempt,start=start,end=end,seconds=end-start,
                accepted=accepted,committed=times.Count,mapped=mapped,arrivalOnly=times.Count-mapped,jointRows=joints,
                handMaxGap=Math.Max(longestJointGap, end-previousJoint)};
            if(!string.IsNullOrEmpty(writerError)) return Finish(r,"failed","camera/writer: "+writerError);
            if(times.Count<accepted && now-end<DrainSeconds) return Finish(r,"draining","waiting for image commits");
            if(times.Count!=accepted) return Finish(r,"failed","image commits missing at end of trial");
            if(end<=start || joints==0 || r.handMaxGap>MaxGapSeconds) return Finish(r,"failed","hand log time coverage incomplete");
            var samples=times.FindAll(t=>t>=start && t<=end);
            samples.Sort();
            double prev=start;
            foreach(double t in samples) { r.rgbMaxGap=Math.Max(r.rgbMaxGap,t-prev); prev=t; }
            r.rgbMaxGap=Math.Max(r.rgbMaxGap,end-prev);
            if(samples.Count<Math.Ceiling(r.seconds*MinImagesPerSecond) || r.rgbMaxGap>MaxGapSeconds)
                return Finish(r,"failed","RGB sample density or time coverage incomplete");
            if(phaseStarts.Count==0) return Finish(r,"failed","missing phase log");
            for(int i=0;i<phaseStarts.Count;i++)
            {
                double from=phaseStarts[i], until=i+1<phaseStarts.Count?phaseStarts[i+1]:end;
                if(!samples.Exists(t=>t>=from && t<until)) return Finish(r,"failed","phase without committed RGB at "+from);
            }
            return Finish(r,"passed",mapped==times.Count ? "mapped camera and hand clocks" : "includes camera arrival times; exposure alignment unverified");
        }
    }
    static Result Finish(Result r,string state,string reason) { r.result=state; r.reason=reason; return r; }
}
