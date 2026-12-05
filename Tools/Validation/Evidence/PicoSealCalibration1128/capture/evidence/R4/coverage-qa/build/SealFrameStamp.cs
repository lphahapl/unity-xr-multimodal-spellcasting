using System;
[Serializable]
public struct SealFrameStamp
{
    public string streamId, sourceFrameId, xrTimeUnit, xrTimeMeaning, rowOrigin;
    public long xrTime, captureMonotonicNs;
    public bool xrTimeValid, convertedTimeValid;
    public double sessionTimeBefore, sessionTimeAfter, estimatedSessionCaptureTime, clockAnchorHalfWidthSeconds;
    public string cueId, phase, label, guideKey, jointFile;
    public int round, trial, attempt, leftVersion, rightVersion;
    public bool guideVisible, jointActive;
    public double jointSessionTime;
}
