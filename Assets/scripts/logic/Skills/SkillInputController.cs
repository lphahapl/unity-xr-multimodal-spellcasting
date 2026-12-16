using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SealLab;
using NarutoVR.SealCombat.Events;
using UnityEngine;
using UnityEngine.UI;
using Lab = NarutoVR.SealLab.SealLab;

namespace NarutoVR.SealCombat
{
    /// <summary>连接骨骼、语音、匹配器与效果执行器，并管理输入生命周期；界面由 SkillTestView 展示。</summary>
    [DefaultExecutionOrder(400)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "NarutoVR.SealCombat", "Assembly-CSharp", "SkillTestController")]
    public sealed class SkillInputController : MonoBehaviour
    {
        [Header("一、共享配置与场景接线")]
        [InspectorName("技能目录")] public SkillCatalog catalog;
        [SerializeField, InspectorName("独立场景骨骼来源"), UnityEngine.Serialization.FormerlySerializedAs("lab")]
        Lab configuredLab;
        Lab playerTracking, localLab;
        public Lab lab
        {
            get
            {
                if (playerTracking) return playerTracking;
                if (configuredLab) return configuredLab;
                if (!localLab) TryGetComponent(out localLab);
                return localLab;
            }
            set => configuredLab = value;
        }
        internal void BindPlayerTracking(Lab source)
        {
            if (configuredLab && configuredLab != source)
                throw new InvalidOperationException("技能与玩家指定了不同的手部观测来源：" + configuredLab.name + " / " + source.name);
            playerTracking = source;
        }
        [InspectorName("效果执行器")] public SkillController effects;
        [InspectorName("中文语音接收器")] public SkillVoiceReceiver voice;
        [InspectorName("中文界面")] public SkillTestView view;
        // 兼容旧场景与编辑器工具的序列化字段；新配置由 catalog 和 view 持有。
        [HideInInspector] public Text statusText;
        [HideInInspector] public Font chineseFont;
        [HideInInspector] public bool showDesktopControls = true;
        [Header("二、免手操作与取消")]
        [InspectorName("模拟口令倒计时（秒）"), Range(1,15)] public float simulatedDelay = 5;
        [InspectorName("启用张开双手取消")] public bool enableOpenHandCancel = true;
        [InspectorName("取消保持时间（秒）"), Range(.2f,2)] public float cancelHold = .5f;
        [InspectorName("取消双腕最小距离（米）"), Range(.2f,.8f)] public float cancelDistance = .35f;
        [Header("三、等待中的失败诊断")]
        [InspectorName("打印缺少印的特征原因")] public bool logFeatureFailures = true;
        [InspectorName("诊断间隔（秒）"), Min(.5f)] public float diagnosticInterval = 2;

        [Header("四、施法链条日志")]
        [InspectorName("自动记录施法链条")] public bool enableCastTrace = true;
        [InspectorName("状态采样间隔（秒）"), Min(.2f)] public float castTraceInterval = .5f;
        SkillCastTrace castTrace;
        double nextCastSnapshot, nextVoiceSnapshot, nextThrowSnapshot;
        int hengProbeRemaining;
        double lastHengProbeAt = double.NegativeInfinity;
        long castAttempt;
        string activatingSkill;
        public SkillMatchEngine Engine { get; private set; }
        const string SealHintsPreference = "NarutoVR.SealHints.Enabled";
        SealSequenceHintView sealHintView;
        string teachingHintSkillId;
        [InspectorName("结印候选面板预制体（可选）")] public SealHintPanel sealHintsPrefab;
        public bool SealHintsEnabled { get; private set; } = true;
        public void SetSealHintsEnabled(bool enabled)
        {
            SealHintsEnabled = enabled;
            PlayerPrefs.SetInt(SealHintsPreference, enabled ? 1 : 0);
            PlayerPrefs.Save();
            if (!enabled) sealHintView?.Dismiss();
        }
        internal void SetTeachingHintSkill(string skillId)
        {
            teachingHintSkillId = string.IsNullOrWhiteSpace(skillId) ? null : skillId.Trim();
            SyncTeachingHint();
        }
        internal void ClearTeachingHintSkill()
        {
            teachingHintSkillId = null;
            sealHintView?.SetTeachingSkill(null);
        }
        void SyncTeachingHint()
        {
            if (sealHintView == null) return;
            SkillDefinition found = null;
            if (!string.IsNullOrEmpty(teachingHintSkillId))
            {
                foreach (var skill in AvailableSkills)
                    if (skill && string.Equals(skill.skillId, teachingHintSkillId, StringComparison.OrdinalIgnoreCase))
                    { found = skill; break; }
                if (!found)
                {
                    foreach (var skill in ConfiguredSkills)
                        if (skill && string.Equals(skill.skillId, teachingHintSkillId, StringComparison.OrdinalIgnoreCase))
                        { found = skill; break; }
                }
            }
            sealHintView.SetTeachingSkill(found);
        }
        public event Action<string,double> SealConfirmed;
        [InspectorName("稳定成印时（印名）")] public UnityEngine.Events.UnityEvent<string> onSealConfirmed = new();
        readonly Dictionary<string, SealProfile> sealProfilesByName = new(StringComparer.Ordinal);
        Lab cachedProfileLab;
        SkillCatalog cachedProfileCatalog;

        internal SealProfile ResolveSealProfile(string sealName)
        {
            if (string.IsNullOrWhiteSpace(sealName)) return null;
            var currentLab = lab;
            if (cachedProfileLab != currentLab || cachedProfileCatalog != catalog ||
                (currentLab && currentLab.profiles != null && sealProfilesByName.Count == 0 && currentLab.profiles.Count > 0))
                RebuildSealProfileLookup(currentLab);
            return sealProfilesByName.TryGetValue(sealName, out var found) ? found : null;
        }

        void RebuildSealProfileLookup(Lab currentLab)
        {
            cachedProfileLab = currentLab;
            cachedProfileCatalog = catalog;
            sealProfilesByName.Clear();
            if (currentLab && currentLab.profiles != null)
            {
                foreach (var profile in currentLab.profiles)
                    if (profile && !string.IsNullOrWhiteSpace(profile.sealName))
                        sealProfilesByName.TryAdd(profile.sealName, profile);
            }
            if (catalog && catalog.skills != null)
            {
                foreach (var skill in catalog.skills)
                {
                    if (!skill) continue;
                    foreach (var profile in skill.GetSealProfiles())
                        if (profile && !string.IsNullOrWhiteSpace(profile.sealName))
                            sealProfilesByName.TryAdd(profile.sealName, profile);
                }
            }
        }

        readonly List<(string seal, double at)> recentConfirmedSeals = new();
        readonly SortedSet<string> voicePrioritySet = new(StringComparer.Ordinal);
        string voicePrioritySignature = "";

        void ForwardSeal(string seal, double capturedAt)
        {
            if (!string.IsNullOrEmpty(seal))
            {
                recentConfirmedSeals.Add((seal, capturedAt));
                if (recentConfirmedSeals.Count > 8) recentConfirmedSeals.RemoveAt(0);
            }
            var profile = ResolveSealProfile(seal);
            if (effects && profile && profile.confirmationPrefab)
                effects.PlaySealConfirmation(profile.confirmationPrefab, profile.handMode);
            EventCenter.Publish(PlayerEvents.SealConfirmed, new SealConfirmedNotice(this, seal, capturedAt));
            SealConfirmed?.Invoke(seal, capturedAt);
            onSealConfirmed.Invoke(seal);
        }

        void UpdateVoiceGesturePrior(double now)
        {
            if (!voice || Engine == null) return;
            for (int i = recentConfirmedSeals.Count - 1; i >= 0; i--)
                if (now - recentConfirmedSeals[i].at > 8.5)
                    recentConfirmedSeals.RemoveAt(i);

            voicePrioritySet.Clear();
            if (Engine.HasPendingCast)
                voicePrioritySet.Add(Engine.CancelPhrase);

            var active = Engine.ActiveRecipes;
            for (int r = 0; r < active.Count; r++)
            {
                var recipe = active[r];
                if (recipe.Mode != SkillTriggerMode.VoiceAndGesture || string.IsNullOrEmpty(recipe.Phrase) || recipe.Seals == null || recipe.Seals.Count == 0)
                    continue;
                bool candidate = recipe.Id == Engine.PendingSkillId;
                if (!candidate && recentConfirmedSeals.Count > 0)
                {
                    double cutoff = now - Math.Max(1.0, recipe.Window);
                    for (int i = 0; i < recentConfirmedSeals.Count; i++)
                    {
                        if (recentConfirmedSeals[i].at >= cutoff && recipe.Seals.Contains(recentConfirmedSeals[i].seal))
                        { candidate = true; break; }
                    }
                }
                if (!candidate && lab && lab.Scores != null)
                {
                    for (int s = 0; s < lab.Scores.Count; s++)
                    {
                        var score = lab.Scores[s];
                        if (score != null && score.passes && score.profile && recipe.Seals.Contains(score.profile.sealName))
                        { candidate = true; break; }
                    }
                }
                if (candidate) voicePrioritySet.Add(recipe.Phrase);
            }

            string signature = voicePrioritySet.Count == 0 ? "" : string.Join("|", voicePrioritySet);
            if (signature == voicePrioritySignature) return;
            voicePrioritySignature = signature;
            voice.SetPriorityPhrases(voicePrioritySet);
        }

        void ClearVoiceGesturePrior()
        {
            recentConfirmedSeals.Clear();
            if (!string.IsNullOrEmpty(voicePrioritySignature))
            {
                voicePrioritySignature = "";
                if (voice) voice.SetPriorityPhrases(Array.Empty<string>());
            }
        }
        public string CastTracePath => castTrace?.Path;
        public void TraceCast(string stage, string detail, string skillId = "", double inputTime = 0, string payload = "")
        {
            if(!enableCastTrace || !Application.isPlaying) return;
            try {
                if(castTrace==null) {
                    string directory=Application.isEditor ? System.IO.Path.Combine(Application.dataPath,"../Logs/skill-casts") : System.IO.Path.Combine(Application.persistentDataPath,"Diagnostics/skill-casts");
                    castTrace=new SkillCastTrace(directory);
                    castTrace.Write(new SkillCastTrace.Entry { stage="session_start", time=Time.realtimeSinceStartupAsDouble,
                        frame=Time.frameCount, detail="场景="+gameObject.scene.path+"；追踪="+(lab?lab.TrackingSource:"无") });
                }
                castTrace.Write(new SkillCastTrace.Entry { stage=stage, detail=detail, skillId=skillId,
                    time=Time.realtimeSinceStartupAsDouble, inputTime=inputTime, frame=Time.frameCount,
                    epoch=Engine?.Epoch??0, attempt=string.IsNullOrEmpty(activatingSkill)?0:castAttempt,
                    gates=Engine?.ObservationDiagnostics, payload=payload });
            } catch(Exception) { /* 诊断失败时继续处理输入与效果。 */ }
        }
        /// <summary>为本次输入记录尝试编号，并交给玩家的技能控制器。</summary>
        bool ActivateTraced(SkillDefinition skill)
        {
            ++castAttempt; activatingSkill=skill.skillId;
            TraceCast("activation_request",skill.displayName,skill.skillId);
            try {
                var result=effects.Cast(skill);
                bool accepted=result.Confirmed;
                TraceCast(accepted?"activation_accepted":"activation_rejected", accepted ? ActivationDetail(true) : result.Failure+" "+result.Detail,skill.skillId);
                return accepted;
            } catch(Exception e) { TraceCast("activation_exception",e.ToString(),skill.skillId); throw; }
            finally { activatingSkill=null; }
        }
        string ActivationDetail(bool accepted)
        {
            try { return ActivationPolicy!=null?ActivationPolicy.ActivationStatus:effects.Status; }
            catch(Exception e) { return "激活结果="+accepted+"；诊断状态读取失败："+e.Message; }
        }
        void EffectReport(string text) { TraceCast("effect_message",text,activatingSkill??""); Report(text); }
        void TraceVoiceTransport(string reason,string phrase) { TraceCast("voice_transport",reason+"；"+phrase); }
        void TraceFlame(string stage, string detail, string id) => TraceCast(stage, detail, id);
        void TraceThrow(HandThrowObservation observation)
        {
            if(observation.eventType=="spawn" && effects)
                TraceCast("throw_configuration","shotId="+observation.shotId+"；生成时冻结的三路投掷配置",activatingSkill??"",payload:JsonUtility.ToJson(effects.ActiveThrowSettings));
            double now=Time.realtimeSinceStartupAsDouble;
            bool frequent=observation.eventType=="frame"||observation.eventType=="warming_up"||observation.eventType=="suppressed"||observation.eventType=="tracking_lost"||observation.eventType=="sample_skew";
            if(frequent && now<nextThrowSnapshot) return;
            nextThrowSnapshot=now+.25;
            TraceCast("throw_"+observation.eventType,observation.status,activatingSkill??"",observation.observed,JsonUtility.ToJson(observation));
        }
        public IReadOnlyList<SkillDefinition> ConfiguredSkills => catalog ? catalog.skills : Array.Empty<SkillDefinition>();
        public IReadOnlyList<SkillRecipeInfo> Recipes => Engine?.ActiveRecipes ?? Array.Empty<SkillRecipeInfo>();
        public IReadOnlyList<SkillDefinition> AvailableSkills => Engine?.Skills ?? Array.Empty<SkillDefinition>();
        internal Func<string, bool> HasSkillPermission { get; set; }
        public string LastMessage { get; private set; } = "等待初始化";
        public IEnumerable<string> RecentMessages => messages;
        public int VoiceEventCount { get; private set; }
        ISkillActivationPolicy activationPolicy;
        public ISkillActivationPolicy ActivationPolicy
        {
            get => activationPolicy;
            set { activationPolicy = value; if (effects) effects.GameplayPolicy = value; }
        }
        public Func<bool> GestureInputBlocked { get; set; }
        internal Func<bool> LeftNavigationPoseActive { get; set; }
        public string LastVoiceBlock { get; private set; } = "无";
        public Func<string> VoiceOwnershipDetail { get; set; }
        public Func<bool> VoiceInputBlocked { get; set; }
        // 本地界面独占输入时连取消口令也会拦截，其权限高于普通导航占用。
        public Func<bool> ExclusiveInputBlocked { get; set; }
        double voiceNotBefore = double.NegativeInfinity;
        double firstPlayerHandObservationAfter = double.NegativeInfinity;
        internal void AdvanceInputOwnership(bool clearMatch)
        {
            double boundary = InputNow;
            voiceNotBefore = firstPlayerHandObservationAfter = boundary;
            if (clearMatch) Engine?.Cancel(boundary);
        }
        public void InvalidateEarlierVoice() { voiceNotBefore = InputNow; RejectDeferredVoice("腕部界面切换使已排队口令失效"); }
        public Action CancelOverride { get; set; }
        internal bool PendingBeforeVoiceCancel { get; private set; }
        public bool DeferVoiceUntilLateUpdate { get; set; }
        /// <summary>输入使用单调实时时钟，测试可注入固定时钟；暂停游戏时间不影响输入新鲜度判断。</summary>
        public Func<double> InputClock { get; set; }
        public Func<long> InputGeneration { get; set; }
        long CurrentInputGeneration => InputGeneration?.Invoke() ?? 0;
        private double InputNow => InputClock?.Invoke() ?? Time.realtimeSinceStartupAsDouble;
        private readonly Queue<(string phrase, double endedAt, long generation)> deferredVoice = new();
        public string ScheduledPhrase => scheduledPhrase;
        public double ScheduledAt => scheduledAt;
        public string CancelPhrase => Engine?.CancelPhrase ?? SkillPhrase.Normalize(catalog ? catalog.cancelPhrase : SkillPhrase.DefaultCancel);
        private SealFrame previous;
        private readonly Queue<string> messages = new();
        private string scheduledPhrase;
        private long scheduledGeneration;
        private string[] voicePhrases=Array.Empty<string>();
        private double scheduledAt, nextDiagnostic, openSince=-1, lastCancelFrame=-1;
        private bool cancelLatched, applicationPaused, inputSuspended;
        SkillTestView ConfiguredView => view ? view : GetComponent<SkillTestView>();

        bool LeftHandBusy => (LeftNavigationPoseActive?.Invoke() ?? false) || (effects && effects.HasLeftHeldObject);
        internal bool IsCurrentSealHeld(SkillDefinition skill, bool afterRecognition) =>
            isActiveAndEnabled && !applicationPaused && !inputSuspended && !cancelLatched &&
            !(GestureInputBlocked?.Invoke() ?? false) && !(ExclusiveInputBlocked?.Invoke() ?? false) &&
            lab && Engine != null && Engine.IsCurrentSealHeld(skill, lab.Frame, lab.Scores, InputNow,
                firstPlayerHandObservationAfter, LeftHandBusy, afterRecognition);

        public List<string> ConfigurationErrors() => ConfigurationErrors(catalog);

        public List<string> ConfigurationErrors(SkillCatalog definitions)
        {
            var issues = MatcherConfigurationErrors(definitions);
            var configuredView = ConfiguredView;
            if (configuredView) issues.AddRange(configuredView.ConfigurationErrors(definitions ? definitions.skills : ConfiguredSkills));
            return issues;
        }

        internal List<string> MatcherConfigurationErrors(SkillCatalog definitions)
        {
            var issues=definitions?definitions.Validate():new List<string>();
            IReadOnlyList<SkillDefinition> recipes=definitions?definitions.skills:ConfiguredSkills;
            if(!lab||!effects)issues.Add("请配置骨骼实验台和效果执行器");
            if(recipes==null||recipes.Count==0)issues.Add("技能列表为空");
            if(definitions&&definitions.matching!=null&&lab && definitions.matching.capacity<Math.Ceiling(definitions.matching.historySeconds*lab.EffectiveMaximumSampleRate)+2)
                issues.Add("缓存容量不足以覆盖当前采样频率和历史时长，请增加目录中的容量");
            return issues;
        }
        /// <summary>完成配置校验、创建匹配器并连接激活回调和语音事件。</summary>
        private void Start()
        {
            if (Engine != null) return; // 异步 RPG 装配方已绑定本玩家的匹配器。
            try { InitializeMatcher(); }
            catch (Exception e) { Report("配置未通过："+e.Message); enabled=false; }
        }

        internal void InitializeMatcher()
        {
            TraceCast("controller_start","初始化技能目录与接线");
            var errors=MatcherConfigurationErrors(catalog);
            if(errors.Count>0)throw new InvalidOperationException(string.Join("；",errors));
            bool traceHeng = lab.PicoMatching;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            traceHeng |= lab.TrackingSource.IndexOf("SteamVR", StringComparison.OrdinalIgnoreCase) >= 0;
#endif
            if (Debug.isDebugBuild && traceHeng && File.Exists(Path.Combine(Application.persistentDataPath, "pico-heng-trace.enable")))
                hengProbeRemaining = 160;
            lab.recordOnStart=false;lab.SetTestMode(true);
            effects.BindDefinitions(ConfiguredSkills);
            BuildMatcher(SelectAvailableSkills());
            effects.CurrentSealHeld = IsCurrentSealHeld;
            view = ConfiguredView;
            if (view) view.Bind(this);
            if (Application.isPlaying) sealHintView ??= new SealSequenceHintView(this);
            SyncTeachingHint();
            Subscribe();
            Report($"技能训练已启动：{Recipes.Count} 个有效配方。取消口令：{Engine.CancelPhrase}。");
        }

        IReadOnlyList<SkillDefinition> SelectAvailableSkills() => ConfiguredSkills
            .Where(skill => skill && skill.castEnabled && (HasSkillPermission == null || HasSkillPermission(skill.skillId))).ToArray();

        internal void RefreshAvailableSkills()
        {
            if (Engine == null) return;
            var available = SelectAvailableSkills();
            if (available.SequenceEqual(AvailableSkills)) return;
            scheduledPhrase = null;
            RejectDeferredVoice("可用技能变更，已清除排队口令");
            AdvanceInputOwnership(false);
            var prior = Engine;
            BuildMatcher(available);
            Engine.BeginAfterPermissionChange(prior, firstPlayerHandObservationAfter);
            if (voice && isActiveAndEnabled) voice.ConfigurePhrases(voicePhrases);
        }

        void BuildMatcher(IReadOnlyList<SkillDefinition> available)
        {
            sealHintView?.Clear();
            if (effects) effects.SetSequenceCharge(null);
            if (Engine != null) Engine.SealConfirmed -= ForwardSeal;
            Engine=new SkillMatchEngine(available,catalog.matching,catalog.cancelPhrase);
            Engine.Log=Report;Engine.TryActivate=ActivateTraced;
            Engine.CastConditionWaitChanged = skill => { if (effects) effects.SetPendingMouthCondition(skill); };
            Engine.IsCastConditionMet = skill => effects && effects.IsMouthConditionMet(skill, false);
            Engine.SealConfirmed += ForwardSeal;
            Engine.Tick(InputNow);
            voicePhrases=Engine.SpokenPhrases.Append(Engine.CancelPhrase).ToArray();
            SyncTeachingHint();
        }

        // 调用方先停用组件，OnDisable 已退订传输和表现。本次装配之后只接纳新输入。
        internal void DetachPlayerMatcher()
        {
            teachingHintSkillId = null;
            sealHintView?.Clear();
            if (effects) effects.CurrentSealHeld = null;
            if (Engine != null) Engine.SealConfirmed -= ForwardSeal;
            Engine=null;
            voicePhrases=Array.Empty<string>();
            previous=null;
        }

        internal void BeginFreshPlayerInput(bool paused)
        {
            applicationPaused=inputSuspended=paused;
            InvalidateEarlierVoice();
            firstPlayerHandObservationAfter = InputNow;
            Engine.Reset(firstPlayerHandObservationAfter);
            previous=lab ? lab.Frame : null;
        }
        /// <summary>在骨骼采样之后统一处理语音队列、输入占用、取消姿势和新手印证据。</summary>
        private void LateUpdate()
        {
            if(Engine==null)return;
            if(applicationPaused||Time.timeScale<=0)
            {
                if(!inputSuspended)ResetInputLifecycle();inputSuspended=true;return;
            }
            if(inputSuspended){ResetInputLifecycle();inputSuspended=false;}
            while(deferredVoice.Count>0)
            {
                var input=deferredVoice.Dequeue();
                if (input.generation == CurrentInputGeneration) ProcessVoice(input.phrase,input.endedAt);
                else RejectVoice(input.phrase,input.endedAt,"输入占用已变化，旧口令已丢弃");
            }
            // 处理语音及取消回调可能推进输入时钟，
            // 因此随后重新取 Tick 时间，避免旧缓存时间被误判为时钟回退。
            double now=InputNow;
            Engine.Tick(now);
            var frame = lab.Frame;
            // 一只手先恢复时也交给匹配器。每个模板只可使用归还输入后实际观测到的所需手。
            if(frame!=previous && frame!=null && (double.IsNegativeInfinity(firstPlayerHandObservationAfter) ||
                frame.left?.observedAt > firstPlayerHandObservationAfter || frame.right?.observedAt > firstPlayerHandObservationAfter))
            {
                previous=frame;
                if(lastCancelFrame<0||now-lastCancelFrame>lab.staleAfterSeconds)openSince=-1;
                lastCancelFrame=now;
                bool exclusive = ExclusiveInputBlocked?.Invoke() ?? false;
                bool open=enableOpenHandCancel && !exclusive && frame.left?.observedAt > firstPlayerHandObservationAfter &&
                    frame.right?.observedAt > firstPlayerHandObservationAfter && OpenCancelPose();
                if(open)
                {
                    if(openSince<0)openSince=now;
                    if(!cancelLatched&&now-openSince>=cancelHold){Cancel();cancelLatched=true;}
                }
                else {openSince=-1;cancelLatched=false;}
                Engine.Observe(frame, lab.Scores, cancelLatched || exclusive || (GestureInputBlocked?.Invoke() ?? false),
                    effects && effects.HasHeldObject, firstPlayerHandObservationAfter, LeftHandBusy);
            }
            if (effects) effects.SetSequenceCharge(Engine.PendingSequenceCharge);
            UpdateVoiceGesturePrior(now);
            if(now>=nextCastSnapshot) {
                nextCastSnapshot=now+Math.Max(.2,castTraceInterval);
                TraceCast("match_snapshot",$"状态={Engine.Status}；截止={Engine.PendingDeadline:F3}；帧间隔={Time.unscaledDeltaTime:F4}；追踪={(lab?lab.TrackingSource:"无")}",Engine.PendingSkillId,lab.Frame?.time??0);
                RecordHengProbe(frame);
            }
            sealHintView?.Refresh(now);
            if(voice && now>=nextVoiceSnapshot) { nextVoiceSnapshot=now+2; TraceCast("voice_health",voice.BuildDebugDetails()); }
            if(scheduledPhrase!=null&&now>=scheduledAt)
            {
                string phrase=scheduledPhrase;scheduledPhrase=null;
                if (scheduledGeneration == CurrentInputGeneration) { Report("【模拟口令】"+phrase); ReceiveVoice(phrase,now); }
                else RejectVoice(phrase,now,"输入占用已变化，旧模拟口令已丢弃");
            }
            if(logFeatureFailures&&now>=nextDiagnostic&&!string.IsNullOrEmpty(Engine.PendingSkillId))
            {
                nextDiagnostic=now+Math.Max(.5,diagnosticInterval);
                var pending=Recipes.First(r=>r.Id==Engine.PendingSkillId);
                var expected = Engine.NextSeal(pending.Id);
                var expectedProfile = ResolveSealProfile(expected);
                var score=lab.Scores.FirstOrDefault(s=>s.profile && (expectedProfile ? s.profile == expectedProfile : s.profile.sealName == expected));
                if(score!=null)Debug.Log($"[技能等待] 本次有效阈值 {Math.Max(pending.Floor,score.profile.threshold-pending.Discount)*100:F1} 分；实际触发门槛：\n"+Engine.ObservationDiagnostics+"\n以下为基础模板明细：\n"+SealTestDiagnostics.Explain(score),this);
                else Report($"等待 {expected}，但骨骼实验台中未找到该模板的评分，请检查印模板接线。");
            }
        }
        void RecordHengProbe(SealFrame frame)
        {
            if (hengProbeRemaining <= 0 || frame?.left == null || !frame.left.fresh ||
                !frame.left.tracked || frame.left.observedAt <= lastHengProbeAt) return;
            var score = lab.Scores.FirstOrDefault(item => item.profile && item.profile.enableDiagnosticProbe);
            if (score == null) return;
            lastHengProbeAt = frame.left.observedAt;
            hengProbeRemaining--;
            TraceCast("pico_heng_features", SealTestDiagnostics.Explain(score), "buff.zi", frame.left.observedAt);
        }

        private bool OpenCancelPose()
        {
            var f=lab.Frame;
            if(!f.left.connected||!f.right.connected||!f.left.tracked||!f.left.fresh||!f.right.tracked||!f.right.fresh||
                Math.Abs(f.left.observedAt-f.right.observedAt)>SealFeatureExtractor.MaximumHandSkew)return false;
            bool Feature(string id,Func<float,bool> predicate)=>lab.Features.Any(x=>x.id==id&&x.valid&&x.highConfidence&&predicate(x.value));
            if(!Feature("Both.WristDistance",v=>v>=cancelDistance))return false;
            foreach(var side in new[]{"L.","R."})foreach(var finger in new[]{"Index","Middle","Ring"})
                if(!Feature(side+finger+".Curl",v=>v<25))return false;
            return true;
        }
        void RejectVoice(string phrase, double endedAt, string reason)
        {
            LastVoiceBlock = $"{phrase}：{reason}";
            TraceCast("voice_rejected",LastVoiceBlock,inputTime:endedAt);
        }
        void RejectDeferredVoice(string reason)
        {
            while (deferredVoice.Count>0) { var v=deferredVoice.Dequeue(); RejectVoice(v.phrase,v.endedAt,reason); }
        }
        /// <summary>拒绝独占界面期间或输入时间屏障之前的口令，并记录具体拦截原因。</summary>
        bool VoiceGate(string phrase,double endedAt,string stage)
        {
            // A fresh cancel is allowed to release an existing spell even while a UI owns new casts.
            // Pause and timestamp barriers still apply; opening a menu must not replay stale commands.
            bool cancel=Engine!=null && SkillPhrase.Normalize(phrase)==Engine.CancelPhrase;
            string reason=Engine==null?"技能系统未初始化":!isActiveAndEnabled?"技能组件未启用":
                applicationPaused?"应用已暂停":inputSuspended?"输入暂停中":Time.timeScale<=0?"游戏时间暂停":
                !cancel && (ExclusiveInputBlocked?.Invoke()??false)?(VoiceOwnershipDetail?.Invoke()??"腕部菜单独占输入"):
                endedAt<=voiceNotBefore?$"口令早于输入切换屏障（词尾 {endedAt:F3}，屏障 {voiceNotBefore:F3}）":null;
            if(reason==null)return true;
            RejectVoice(phrase,endedAt,stage+"："+reason);return false;
        }
        /// <summary>语音事件入口，校验输入所有权后立即处理或延迟到本帧 LateUpdate。</summary>
        public void ReceiveVoice(string phrase,double endedAt)
        {
            TraceCast("voice_received",phrase,inputTime:endedAt);
            if(!VoiceGate(phrase,endedAt,"接收"))return;
            if(DeferVoiceUntilLateUpdate)
            {
                if(deferredVoice.Count<32) { deferredVoice.Enqueue((phrase,endedAt,CurrentInputGeneration)); TraceCast("voice_queued",phrase,inputTime:endedAt); }
                else RejectVoice(phrase,endedAt,"口令队列已满");
                return;
            }
            ProcessVoice(phrase,endedAt);
        }
        private void ProcessVoice(string phrase,double endedAt)
        {
            if(!VoiceGate(phrase,endedAt,"处理"))return;
            TraceCast("voice_processing",phrase,inputTime:endedAt);
            VoiceEventCount++;
            if(SkillPhrase.Normalize(phrase)==Engine.CancelPhrase)
            {
                bool pending=Engine.HasPendingCast;long epoch=Engine.Epoch;
                Engine.Voice(phrase,endedAt,InputNow);
                if(Engine.LastVoiceRejection!=null) RejectVoice(phrase,endedAt,Engine.LastVoiceRejection);
                if (Engine.Epoch != epoch)
                {
                    if (CancelOverride == null) FinishCancel(pending);
                    else
                    {
                        // Voice() already cleared the matcher. Preserve the actual pre-cancel state for RPG feedback.
                        PendingBeforeVoiceCancel = pending;
                        try { CancelOverride(); }
                        finally { PendingBeforeVoiceCancel = false; }
                    }
                }
                return;
            }
            if (!NarutoVR.SealCombat.UI.GameSettingsService.Current.voiceCastEnabled)
            { RejectVoice(phrase, endedAt, "离线语音口令已在设置中关闭"); return; }
            if(VoiceInputBlocked?.Invoke()??false) { RejectVoice(phrase,endedAt,VoiceOwnershipDetail?.Invoke()??"动作仲裁占用"); return; }
            Engine.Voice(phrase,endedAt,InputNow);
            if(Engine.LastVoiceRejection!=null) RejectVoice(phrase,endedAt,Engine.LastVoiceRejection);
        }
        public void ScheduleVoice(string phrase)
        {
            if(Engine==null||!isActiveAndEnabled||applicationPaused||inputSuspended||Time.timeScale<=0)return;
            string normalized=SkillPhrase.Normalize(phrase);
            if(!voicePhrases.Contains(normalized)){Report("模拟口令不在当前技能目录中");return;}
            scheduledPhrase=normalized;scheduledAt=InputNow+Math.Max(1,simulatedDelay);
            scheduledGeneration=CurrentInputGeneration;
            Report($"模拟口令将在 {Math.Max(1,simulatedDelay):F0} 秒后输入：{normalized}。可以先摆印。");
        }
        /// <summary>优先调用玩法注入的取消策略；训练场采用自身的待输入与效果取消流程。</summary>
        public void Cancel()
        {
            if (Engine==null || !isActiveAndEnabled) return;
            if(CancelOverride!=null){CancelOverride();return;}
            scheduledPhrase=null;bool pending=Engine?.HasPendingCast == true;
            Engine?.Cancel(InputNow);FinishCancel(pending);
        }
        /// <summary>清除尚未提交的匹配证据，已生效效果由各自的生命周期继续管理。</summary>
        public void CancelInputOnly()
        {
            scheduledPhrase=null;RejectDeferredVoice("取消施法清除了队列");Engine?.Cancel(InputNow);ResetCancelGesture();
        }
        private void FinishCancel(bool wasPending)
        {
            scheduledPhrase=null;
            ClearVoiceGesturePrior();
            if(!wasPending&&effects)effects.CancelLatest();
            Report(wasPending?"已取消待匹配技能；旧输入作废，请重新结印或念咒。":"已取消输入，并收起当前可取消效果。");
        }
        private void Report(string text)
        {
            TraceCast("status",text,Engine?.PendingSkillId??"");
            LastMessage=text;messages.Enqueue(text);while(messages.Count>4)messages.Dequeue();
            Debug.Log("[技能测试] "+text,this);
        }
        private void ResetCancelGesture(){openSince=lastCancelFrame=-1;cancelLatched=false;previous=null;ClearVoiceGesturePrior();}
        private void Subscribe()
        {
            if(effects){effects.Message-=EffectReport;effects.Message+=EffectReport;effects.ThrowObserved-=TraceThrow;effects.ThrowObserved+=TraceThrow;
                effects.FlameTrace-=TraceFlame;effects.FlameTrace+=TraceFlame;}
            if(voice){voice.Diagnostic-=TraceVoiceTransport;voice.Diagnostic+=TraceVoiceTransport;voice.PhraseReceived-=ReceiveVoice;voice.PhraseReceived+=ReceiveVoice;voice.ConfigurePhrases(voicePhrases);voice.ConfigureNativeCatalog(catalog);}
        }
        private void OnEnable()
        {
            SealHintsEnabled = PlayerPrefs.GetInt(SealHintsPreference, 1) != 0;
            if (Engine != null) { ResetInputLifecycle(); Subscribe(); }
        }
        /// <summary>清理排队口令和取消手势状态，使恢复后的输入从新的时间边界开始。</summary>
        private void ResetInputLifecycle()
        {
            sealHintView?.Clear();
            SyncTeachingHint();
            TraceCast("input_reset","暂停、恢复或重新启用：清除旧输入与临时效果");
            firstPlayerHandObservationAfter = InputNow;
            scheduledPhrase=null;RejectDeferredVoice("输入生命周期重置");ResetCancelGesture();Engine?.Reset(firstPlayerHandObservationAfter);effects?.ClearAll();
        }
        private void OnApplicationPause(bool paused){applicationPaused=inputSuspended=paused;ResetInputLifecycle();}
        private void OnDisable()
        {
            teachingHintSkillId = null;
            sealHintView?.Clear();
            scheduledPhrase=null;deferredVoice.Clear();ResetCancelGesture();
            if(voice){voice.Diagnostic-=TraceVoiceTransport;voice.PhraseReceived-=ReceiveVoice;voice.ConfigurePhrases(null);voice.ConfigureNativeCatalog(null);}
            if(effects){effects.ClearAll();effects.Message-=EffectReport;effects.ThrowObserved-=TraceThrow;effects.FlameTrace-=TraceFlame;}
            Engine?.Reset(InputNow);
            TraceCast("session_end","组件停用或退出Play");castTrace?.Dispose();castTrace=null;
        }
        private void OnDestroy() => sealHintView?.Dispose();
    }
}

