using System;
using System.Collections.Generic;
using NarutoVR.SealLab;
using Oculus.Interaction.Input;
using Oculus.Interaction.PoseDetection;

namespace NarutoVR.SealCombat
{
    /// <summary>
    /// Uses the actual Meta FeatureStateProvider (also used by FingerFeatureStateProvider),
    /// fed by the existing SDK FingerShapes snapshot extractor. No copied threshold algorithm,
    /// render-hand poses, native runtime activation, or changes to recorded Curl units.
    /// </summary>
    public sealed class OfficialHandPoseDetector
    {
        public readonly struct Result
        {
            public readonly bool pointing, navigationPointing, open, closed, valid, releaseOpen, clenching, armedFist;
            public readonly string detail;
            public Result(bool pointing, bool open, string detail, bool closed = false, bool valid = false, bool releaseOpen = false, bool navigationPointing = false, bool clenching = false, bool armedFist = false)
            {
                this.pointing = pointing; this.navigationPointing = navigationPointing; this.open = open;
                this.detail = detail; this.closed = closed; this.valid = valid; this.releaseOpen = valid && (open || releaseOpen);
                this.clenching = clenching; this.armedFist = armedFist;
            }
        }

        sealed class HandState
        {
            readonly FeatureStateProvider<FingerFeature, string>[] providers = new FeatureStateProvider<FingerFeature, string>[4];
            readonly float[] curls = new float[4];
            readonly float[] flexions = new float[4];
            readonly string[] states = new string[4];
            readonly string[] ids;
            readonly string[] flexIds;
            readonly BasicHandPoseSettings settings;
            readonly bool tuned; // PICO locomotion tuning applies to the left (navigation) hand only.
            double last = double.NegativeInfinity, epoch, pointSustainUntil = double.NegativeInfinity, navCandidateSince = double.NegativeInfinity;
            bool fistHeld, armedFistHeld, navHeld;
            float clock;
            int sequence;
            bool prepared;
            Result cached;
            public HandState(string prefix, BasicHandPoseSettings settings)
            {
                this.settings = settings; tuned = prefix == "L";
                // Match SealFeatureExtractor exactly. In SDK 207 Pinky and Max alias value 4;
                // Enum.ToString emits Max on this runtime. Never rename recorded feature IDs.
                ids = new string[4];
                flexIds = new string[4];
                for (int i = 0; i < 4; i++)
                {
                    string fingerName = ((HandFinger)(i + 1)).ToString();
                    ids[i] = $"{prefix}.{fingerName}.Curl";
                    flexIds[i] = $"{prefix}.{fingerName}.Flexion";
                }
                for (int i = 0; i < 4; i++)
                {
                    int slot = i;
                    providers[i] = new FeatureStateProvider<FingerFeature, string>(f => f == FingerFeature.Curl ? curls[slot] : (float?)null, f => (int)f, () => clock);
                }
                Reset("等待有效骨骼");
            }
            public void Reset(string reason)
            {
                if (!prepared || sequence != 0)
                    for (int i = 0; i < 4; i++) { providers[i].InitializeThresholds(settings.ForFinger(i + 1)); providers[i].LastUpdatedFrameId = 0; states[i] = null; }
                prepared = true; last = double.NegativeInfinity; sequence = 0; clock = 0;
                pointSustainUntil = double.NegativeInfinity; navCandidateSince = double.NegativeInfinity;
                fistHeld = armedFistHeld = navHeld = false;
                cached = new Result(false, false, reason);
            }
            // Real PICO fists leave ring/pinky around 241-247 deg and palm-up natural fists often settle
            // around Index>=244 / Middle>=235 / Ring>=230 / Pinky>=212 (with dorsal Flexion>=225).
            // Once held, any tracked finger staying above hold curl keeps it; semi-curled negatives have Flexion<225/Curl<244.
            // Palm-down poses often occlude fingertips (blocking 4-joint Curl); fall back to dorsal knuckle
            // Flexion when fingertips are occluded or partial-bent while no finger is extended open.
            bool PicoFist(string[] s, float[] c, int evidence, float[] fl, int flexEvidence, int opened)
            {
                if (opened > 0) return false;
                int tracked = 0;
                for (int i = 0; i < 4; i++) if ((evidence & (1 << i)) != 0) tracked++;
                if (tracked >= 3 && (evidence & 3) == 3)
                {
                    bool curlFist = true;
                    for (int i = 0; i < 4; i++)
                    {
                        if ((evidence & (1 << i)) == 0) continue;
                        if (fistHeld)
                        {
                            float minCurl = i == 3 ? Math.Min(settings.picoFistHoldCurl, 208f) : settings.picoFistHoldCurl;
                            if (c[i] < minCurl) { curlFist = false; break; }
                        }
                        else if (i == 0)
                        {
                            if (s[0] != "2" && c[0] < 244f) { curlFist = false; break; }
                        }
                        else if (i == 1)
                        {
                            if (s[1] != "2" && c[1] < settings.picoFistEntryCurl) { curlFist = false; break; }
                        }
                        else if (i == 2)
                        {
                            if (s[2] != "2" && c[2] < Math.Min(settings.picoFistEntryCurl, 230f)) { curlFist = false; break; }
                        }
                        else
                        {
                            bool pinkyOk = s[3] == "2" || c[3] >= Math.Min(settings.picoFistEntryCurl, 225f) ||
                                (c[3] >= 208f && (flexEvidence & 8) != 0 && fl[3] >= 225f);
                            if (!pinkyOk) { curlFist = false; break; }
                        }
                    }
                    if (curlFist) return true;
                }
                return PicoDorsalFist(s, c, evidence, fl, flexEvidence);
            }
            bool PicoDorsalFist(string[] s, float[] c, int evidence, float[] fl, int flexEvidence)
            {
                int flexTracked = 0;
                for (int i = 0; i < 4; i++) if ((flexEvidence & (1 << i)) != 0) flexTracked++;
                if (flexTracked < 3 || (flexEvidence & 3) != 3) return false;
                // Exclude open or straight-finger seals whenever Curl is present.
                float minCurlFloor = fistHeld ? 198f : 205f;
                for (int i = 0; i < 4; i++)
                    if ((evidence & (1 << i)) != 0 && (s[i] == "0" || c[i] < minCurlFloor)) return false;
                // Empirical LiveCompare0117 + Dec 1 PICO capture separation: natural-open Flexion ~186, tightest seal <=235.4,
                // real palm-down dorsal fist Index >=230, Middle >=240, Ring >=242, Pinky >=228.
                float indexMin = fistHeld ? 218f : 230f;
                float middleMin = fistHeld ? 228f : 240f;
                float ringMin = fistHeld ? 232f : 242f;
                float pinkyMin = fistHeld ? 215f : 228f;
                if (fl[0] < indexMin || fl[1] < middleMin) return false;
                if ((flexEvidence & (1 << 2)) != 0 && fl[2] < ringMin) return false;
                if ((flexEvidence & (1 << 3)) != 0 && fl[3] < pinkyMin) return false;
                return (flexEvidence & (1 << 2)) != 0 || (flexEvidence & (1 << 3)) != 0;
            }
            static bool IsLeftPalmDown(HandSnapshot hand)
            {
                if (SealFeatureExtractor.PalmNormal(hand, true, out var normal))
                    return normal.y <= -0.35f;
                if (SealFeatureExtractor.TryPicoPalmAxes(hand, out _, out var altNormal, out _))
                    return altNormal.y <= -0.35f;
                return false;
            }
            static bool PicoIndexStraight(string[] s, float[] c, int evidence, float[] fl, int flexEvidence) =>
                (s[0] == "0" && ((flexEvidence & 1) == 0 || fl[0] <= 198f)) ||
                ((flexEvidence & 1) != 0 && fl[0] <= 194f && ((evidence & 1) == 0 || c[0] <= 205f)) ||
                ((flexEvidence & 1) != 0 && fl[0] <= 184f && ((evidence & 1) == 0 || c[0] <= 214f));
            static bool PicoNavFingerBent(string[] s, float[] c, int evidence, float[] fl, int flexEvidence, int i)
            {
                if ((evidence & (1 << i)) != 0)
                {
                    if (s[i] == "2") return true;
                    if (c[i] >= 210f && ((evidence & 1) == 0 || c[i] - c[0] >= 24f)) return true;
                }
                if ((flexEvidence & (1 << i)) != 0 && fl[i] >= 225f && ((flexEvidence & 1) == 0 || fl[i] - fl[0] >= 24f))
                    return true;
                return false;
            }
            public Result Update(HandSnapshot hand, IReadOnlyList<SealFeature> features, double now, double maxAge, double maxGap, bool allowPartial)
            {
                if (hand == null || !hand.connected || !hand.tracked || !hand.fresh || (!allowPartial && !hand.highConfidence) || !hand.wristPosesValid ||
                    !double.IsFinite(now) || !double.IsFinite(hand.observedAt) || now < hand.observedAt || now - hand.observedAt > maxAge)
                { Reset("追踪无效或过期"); return cached; }
                if (hand.observedAt < last) { Reset("观测时间倒退，重新确认"); return cached; }
                if (hand.observedAt == last) return cached;
                if (hand.observedAt - last > maxGap && double.IsFinite(last)) Reset("数据间隔过长，重新确认");
                int evidence = 0, flexEvidence = 0;
                for (int i = 0; i < 4; i++)
                {
                    bool found = false, foundFlex = false;
                    if (features != null) foreach (var f in features)
                    {
                        if (!found && f.id == ids[i])
                        {
                            found = f.valid && f.highConfidence && float.IsFinite(f.value) && f.value >= 0 && f.value <= 360;
                            curls[i] = f.value;
                        }
                        else if (!foundFlex && f.id == flexIds[i])
                        {
                            foundFlex = f.valid && float.IsFinite(f.value) && f.value >= 0 && f.value <= 360;
                            flexions[i] = f.value;
                        }
                        if (found && foundFlex) break;
                    }
                    if (found) evidence |= 1 << i;
                    else if (!allowPartial) { Reset("特征失效：" + FingerName(i)); return cached; }
                    if (foundFlex) flexEvidence |= 1 << i;
                }
                if (!double.IsFinite(last)) epoch = hand.observedAt;
                clock = (float)(hand.observedAt - epoch); last = hand.observedAt; sequence++;
                bool pointing = true, open = true, closed = true, valid = true;
                int opened=0, folded=0;
                for (int i = 0; i < 4; i++)
                {
                    if ((evidence & (1 << i)) == 0)
                    {
                        if (providers[i].LastUpdatedFrameId != 0) providers[i].InitializeThresholds(settings.ForFinger(i + 1));
                        providers[i].LastUpdatedFrameId = 0;
                        states[i] = null;
                        pointing = open = closed = valid = false;
                        continue;
                    }
                    providers[i].LastUpdatedFrameId = sequence;
                    states[i] = providers[i].GetCurrentFeatureState(FingerFeature.Curl);
                    open &= states[i] == "0";
                    closed &= states[i] == "2";
                    valid &= states[i] != null;
                    pointing &= states[i] == (i == 0 ? "0" : "2");
                    if(states[i]=="0") opened++;
                    if(states[i]=="2") folded++;
                }
                bool navigationPointing = valid && states[0] == "0" && states[1] != "0" &&
                    (states[2] != "0" || states[3] != "0");
                bool clenching = false;
                bool armedFist = false;
                if (allowPartial)
                {
                    if (!tuned)
                    {
                        if (!valid)
                        {
                            navigationPointing = states[0] == "0" && Bent(states[1]) && (Bent(states[2]) || Bent(states[3]));
                            closed = states[0] == "2" && states[1] == "2" && folded >= 3 &&
                                (states[2] == null || states[2] == "2") && (states[3] == null || states[3] == "2");
                        }
                    }
                    else
                    {
                        // PICO left navigation hand: require clear index-vs-other finger contrast, flexion ceiling,
                        // and entry confirmation to reject relaxed chest/waist hands and open->fist transition flickers.
                        bool indexStraight = PicoIndexStraight(states, curls, evidence, flexions, flexEvidence);
                        bool b1 = PicoNavFingerBent(states, curls, evidence, flexions, flexEvidence, 1);
                        bool b2 = PicoNavFingerBent(states, curls, evidence, flexions, flexEvidence, 2);
                        bool b3 = PicoNavFingerBent(states, curls, evidence, flexions, flexEvidence, 3);
                        bool rawNav = indexStraight && ((b1 && (b2 || b3)) || ((evidence & 2) == 0 && b2 && b3));
                        if (rawNav)
                        {
                            if (navHeld) navigationPointing = true;
                            else
                            {
                                if (!double.IsFinite(navCandidateSince)) navCandidateSince = clock;
                                navigationPointing = clock - navCandidateSince >= settings.picoPointEntrySeconds;
                            }
                        }
                        else
                        {
                            navCandidateSince = double.NegativeInfinity;
                            navigationPointing = false;
                        }
                        bool anyBent = b1 || b2 || b3;
                        bool releaseCandidate = opened >= 3 && folded == 0;
                        if (navigationPointing) pointSustainUntil = clock + settings.picoPointSustainSeconds;
                        else if (indexStraight && anyBent && !releaseCandidate && clock <= pointSustainUntil) navigationPointing = true;
                        navHeld = navigationPointing;
                        if (!closed) closed = PicoFist(states, curls, evidence, flexions, flexEvidence, opened);
                        if (!closed && !navigationPointing && opened == 0 && IsLeftPalmDown(hand) &&
                            (evidence & 3) == 3 && (flexEvidence & 1) != 0 && (flexEvidence & 4) != 0)
                        {
                            armedFist = armedFistHeld || fistHeld
                                ? curls[0] >= 205f && flexions[0] >= 205f && curls[1] >= 212f && flexions[2] >= 215f
                                : curls[0] >= 222f && flexions[0] >= 213f && curls[1] >= 235f && flexions[2] >= 238f &&
                                  (flexEvidence & 8) != 0 && flexions[3] >= 240f;
                        }
                        clenching = opened == 0 && !navigationPointing && !closed && !armedFist &&
                            (evidence & 1) != 0 && curls[0] >= 200f &&
                            (((evidence & 2) != 0 && curls[1] >= 230f) || ((flexEvidence & 2) != 0 && flexions[1] >= 225f));
                    }
                    if (!valid) valid = navigationPointing || closed || armedFist || (opened >= 3 && folded == 0);
                    fistHeld = closed;
                    armedFistHeld = armedFist;
                }
                else armedFistHeld = false;
                cached = new Result(pointing, open, $"食{StateName(states[0])} 中{StateName(states[1])} 无{StateName(states[2])} 小{StateName(states[3])}", closed, valid, opened>=3 && folded==0, navigationPointing, clenching, armedFist);
                return cached;
            }
        }

        readonly HandState left, right;
        string source;
        public Result Left { get; private set; }
        public Result Right { get; private set; }
        public string Status => $"左：{(Left.pointing ? "指向通过" : "指向未通过")} [{Left.detail}]\n右：{(Right.open ? "张掌通过" : "张掌未通过")} [{Right.detail}]";
        public OfficialHandPoseDetector(BasicHandPoseSettings settings)
        {
            if (!settings) throw new ArgumentNullException(nameof(settings));
            string error = settings.Validate(); if (error != null) throw new ArgumentException(error, nameof(settings));
            left = new HandState("L", settings); right = new HandState("R", settings); Reset();
        }
        public void Reset()
        {
            left.Reset("等待重新确认"); right.Reset("等待重新确认");
            Left = Right = new Result(false, false, "等待重新确认"); source = null;
        }
        public void Update(SealFrame frame, IReadOnlyList<SealFeature> features, double now, double maxAge, double maxGap,
            double acceptObservationsAfter = double.NegativeInfinity, bool leftPartialEvidence = false, bool rightPartialEvidence = false)
        {
            if (frame == null || !double.IsFinite(maxAge) || !double.IsFinite(maxGap) || maxAge <= 0 || maxGap <= 0) { Reset(); return; }
            if (source != frame.source) { Reset(); source = frame.source; }
            Left = left.Update(frame.left?.observedAt > acceptObservationsAfter ? frame.left : null, features, now, maxAge, maxGap, leftPartialEvidence);
            Right = right.Update(frame.right?.observedAt > acceptObservationsAfter ? frame.right : null, features, now, maxAge, maxGap, rightPartialEvidence);
        }
        static bool Bent(string state) => state == "1" || state == "2";
        static string FingerName(int i) => i == 0 ? "食指" : i == 1 ? "中指" : i == 2 ? "无名指" : "小指";
        static string StateName(string state) => state == "0" ? "伸直" : state == "1" ? "半弯" : state == "2" ? "收拢" : "确认中";
    }
}
