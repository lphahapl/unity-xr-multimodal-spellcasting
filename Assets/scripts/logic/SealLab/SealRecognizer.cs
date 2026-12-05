using System;
using System.Collections.Generic;
using UnityEngine;

namespace NarutoVR.SealLab
{
    public enum SealRecognitionState { NoTracking, NoTemplates, Unknown, Ambiguous, Holding, Recognized }

    public sealed class SealRecognizer
    {
        private readonly SealPoseContinuation continuation;
        public SealRecognizer(double continuationSeconds = 0.240, bool lawOnly = false,
            float wristOffset = 0.024f, float tipOffset = 0.030f, float tipRms = 0.016f,
            double nonLawContinuationSeconds = 0.150)
        {
            continuation = new SealPoseContinuation(continuationSeconds, lawOnly, wristOffset, tipOffset, tipRms, nonLawContinuationSeconds);
        }

        public readonly List<SealScore> Scores = new();
        public SealProfile Candidate { get; private set; }
        public SealProfile Recognized { get; private set; }
        public SealRecognitionState State { get; private set; } = SealRecognitionState.NoTracking;
        public float HoldProgress { get; private set; }
        private double candidateSince;
        private double lastLeftTime = double.NegativeInfinity;
        private int lastLeftVersion;
        private double lastPicoPairAt = double.NegativeInfinity;

        public void Reset()
        {
            Candidate = Recognized = null; HoldProgress = 0; State = SealRecognitionState.NoTracking;
            lastLeftTime = lastPicoPairAt = double.NegativeInfinity;
            Scores.Clear(); continuation.Clear();
        }
        public void Update(IReadOnlyList<SealProfile> profiles, IReadOnlyList<SealFeature> features,
            double now, bool bothHandsAvailable, float minimumMargin, HandSnapshot left = null, double staleAfterSeconds = SealLab.DefaultStaleAfterSeconds,
            bool pico = false, SealFrame pairFrame = null)
        {
            bool leftReady = SealLab.IsCurrentHand(left, now, staleAfterSeconds);
            bool newLeft = leftReady && left.observedAt > lastLeftTime && (double.IsNegativeInfinity(lastLeftTime) || left.version != lastLeftVersion);
            if (newLeft)
            {
                if (Candidate && Candidate.handMode == SealHandMode.LeftOnly && left.observedAt - lastLeftTime > staleAfterSeconds)
                    Reject(SealRecognitionState.NoTracking);
                lastLeftTime = left.observedAt;
                lastLeftVersion = left.version;
            }
            else if (leftReady)
                leftReady = left.version == lastLeftVersion && left.observedAt == lastLeftTime;

            double pairedAt = pico && bothHandsAvailable && pairFrame?.left != null && pairFrame.right != null ?
                Math.Min(pairFrame.left.observedAt, pairFrame.right.observedAt) : double.NegativeInfinity;
            bool newPair = pairedAt > lastPicoPairAt && pairedAt <= now;
            if (newPair)
            {
                if (Candidate && Candidate.handMode == SealHandMode.BothHands && pairedAt - lastPicoPairAt > staleAfterSeconds)
                    Reject(SealRecognitionState.NoTracking);
                lastPicoPairAt = pairedAt;
            }

            Scores.Clear(); int enabledCount = 0;
            bool trackingAvailable = bothHandsAvailable;
            foreach (var profile in profiles)
            {
                var score = SealScorer.Evaluate(profile, features, pico);
                Scores.Add(score);
                if (!profile || profile.ValidateRules() != null) continue;
                enabledCount++;
                bool available = profile.handMode == SealHandMode.LeftOnly
                    ? leftReady && (left.highConfidence || profile.allowLowConfidence || score.picoApplied)
                    : bothHandsAvailable && (!score.picoApplied || double.IsFinite(pairedAt) && now - pairedAt <= staleAfterSeconds);
                trackingAvailable |= available;
                if (available && score.picoApplied && Candidate == profile && !score.picoEvidenceMissing &&
                    !score.fourFingerShapeRejected && score.reason != "Required feature missing" &&
                    score.coverage >= score.picoMinimumCoverage && score.details.TrueForAll(detail => !detail.rule.required || detail.available) &&
                    score.score >= profile.threshold - score.picoReleaseMargin)
                    score.passes = true;

                if (!available)
                {
                    score.passes = false;
                    score.reason = profile.handMode == SealHandMode.LeftOnly ? "等待有效的左手观测" : "等待同步的双手观测";
                }
            }
            Scores.Sort((a, b) => b.score.CompareTo(a.score));
            if (!trackingAvailable) { Reject(SealRecognitionState.NoTracking); return; }
            if (enabledCount == 0) { Reject(SealRecognitionState.NoTemplates); return; }
            SealScore best = null, second = null;
            foreach (var score in Scores)
            {
                if (!score.passes) continue;
                if (best == null) best = score;
                else { second = score; break; }
            }
            if (best == null)
            {
                if (pico && Recognized && Recognized.handMode == SealHandMode.BothHands && pairFrame != null)
                {
                    bool one = Recognized.handMode == SealHandMode.LeftOnly;
                    double time = one ? lastLeftTime : pairedAt;
                    bool current = one ? leftReady : bothHandsAvailable && leftReady && SealLab.IsCurrentHand(pairFrame.right, now, staleAfterSeconds);
                    if (current && continuation.Matches(Recognized, pairFrame, now, time))
                    {
                        foreach (var prior in Scores)
                            if (prior.profile == Recognized) { prior.picoContinuingPose = true; break; }
                        return;
                    }
                }
                Reject(SealRecognitionState.Unknown); return;
            }
            if (second != null && best.score - second.score < Mathf.Clamp01(minimumMargin))
            { Reject(SealRecognitionState.Ambiguous); return; }
            if (best.profile.handMode == SealHandMode.LeftOnly && !newLeft && Candidate != best.profile)
            { Reject(SealRecognitionState.Unknown); return; }
            if (best.picoApplied && best.profile.handMode == SealHandMode.BothHands && !newPair) return;
            double observed = best.profile.handMode == SealHandMode.LeftOnly ? lastLeftTime : best.picoApplied ? pairedAt : now;
            if (Candidate != best.profile || observed < candidateSince)
            { Candidate = best.profile; candidateSince = observed; Recognized = null; }
            float holdSeconds = best.holdSeconds >= 0 ? best.holdSeconds : Candidate.holdSeconds;
            HoldProgress = holdSeconds <= 0 ? 1 : Mathf.Clamp01((float)((observed - candidateSince) / holdSeconds));
            if (HoldProgress >= 1)
            {
                Recognized = Candidate; State = SealRecognitionState.Recognized;
                if (pico && (best.profile.handMode == SealHandMode.LeftOnly ? newLeft : newPair))
                    continuation.Remember(Candidate, pairFrame, observed);
            }
            else { Recognized = null; State = SealRecognitionState.Holding; }
        }
        private void Reject(SealRecognitionState state)
        { continuation.Clear(); Candidate = Recognized = null; HoldProgress = 0; State = state; }

        public static string StateText(SealRecognitionState state) => state switch
        {
            SealRecognitionState.NoTracking => "等待所需手部的有效追踪",
            SealRecognitionState.NoTemplates => "没有启用的模板，请先生成并确认模板",
            SealRecognitionState.Unknown => "未知手势：没有模板达到判定条件",
            SealRecognitionState.Ambiguous => "无法区分：两个达标印的得分过于接近",
            SealRecognitionState.Holding => "候选达标，等待保持时间",
            SealRecognitionState.Recognized => "已识别",
            _ => "未知状态"
        };

        public static string HudName(SealProfile profile) => profile ? profile.sealName : "未识别";
    }
}
