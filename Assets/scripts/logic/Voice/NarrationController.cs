using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using NarutoVR.SealCombat.Events;

namespace NarutoVR.SealCombat
{
    public enum NarrationAdvanceMode
    {
        [InspectorName("自动继续（音频播完）")] AudioFinished = 0,
        [InspectorName("等待操作（可提前结束本句音频）")] Operation = 1,
        [InspectorName("音频和操作都完成")] AudioAndOperation = 2
    }

    [Serializable]
    public sealed class NarrationLine
    {
        [Header("一、本句内容")]
        [InspectorName("台词 ID"), Tooltip("作者指定的稳定标识，例如 FT02。移动句子时保留。旧对话可以留空。")]
        public string lineId;
        [NonSerialized] internal string legacyLineId;
        public string EffectiveLineId => string.IsNullOrEmpty(lineId) ? legacyLineId ?? string.Empty : lineId;
        [InspectorName("音频文件名"), Tooltip("Resources/Narration 下的音频名或相对路径，可带音频扩展名。仅等待操作模式可以留空。")]
        public string audioFileName;
        [InspectorName("说话者")]
        public string speaker;
        [TextArea(2, 6), InspectorName("台词正文")]
        public string text;
        [Header("二、推进条件")]
        [InspectorName("推进方式")] public NarrationAdvanceMode advanceMode;
        [InspectorName("到下一句的间隔（秒）"), Min(0), Tooltip("本句条件满足后再等这些秒数。0 表示立即继续；使用游戏时间，最后一句忽略此项。")]
        public float delayAfter;
        [InspectorName("下一句台词 ID（留空顺序推进，__END__提前结束）")]
        public string nextLineId;
        [Header("三、本句事件")]
        [InspectorName("本句开始")] public UnityEvent onStarted = new UnityEvent();
        [InspectorName("本句音频自然播完"), Tooltip("保留原事件语义；被操作提前打断、停止或重启不会触发。")]
        public UnityEvent onCompleted = new UnityEvent();
        [InspectorName("本句条件通过（开始句间等待）")] public UnityEvent onAdvanced = new UnityEvent();

        static string ResourcePath(string fileName)
        {
            string name = (fileName ?? "").Trim().Replace('\\', '/');
            switch (System.IO.Path.GetExtension(name).ToLowerInvariant())
            {
                case ".wav": case ".mp3": case ".ogg": case ".aif": case ".aiff":
                case ".flac": case ".xm": case ".mod": case ".it": case ".s3m":
                    name = name.Substring(0, name.LastIndexOf('.'));
                    break;
            }
            return "Narration/" + name;
        }

        internal static AudioClip LoadClip(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return null;
            var clip = Resources.Load<AudioClip>(ResourcePath(fileName));
            return clip && clip.loadState != AudioDataLoadState.Failed &&
                (clip.loadState != AudioDataLoadState.Unloaded || clip.LoadAudioData()) ? clip : null;
        }
    }

    [DisallowMultipleComponent, RequireComponent(typeof(AudioSource))]
    public sealed class NarrationController : MonoBehaviour
    {
        public const string EndToken = "__END__";

        [Header("一、对话内容")]
        [InspectorName("逐句配置")] public List<NarrationLine> lines = new List<NarrationLine>();
        [Header("二、整段对话事件")]
        [InspectorName("对话开始（每轮一次）")] public UnityEvent onDialogueStarted = new UnityEvent();
        [InspectorName("对话全部完成"), Tooltip("最后一句条件通过后触发；主动停止不触发。")]
        public UnityEvent onDialogueCompleted = new UnityEvent();
        [Header("三、可选台本 SO 数据源")]
        [InspectorName("台本资产")] public NarrationScriptSO scriptAsset;
        [InspectorName("台本段落 ID")] public string scriptSectionId;
        /// <summary>一次播放中的一句。操作启动时捕获这个实例，完成时交回创建它的控制器。</summary>
        public sealed class Step
        {
            public NarrationController Target { get; }
            public long Generation { get; }
            public int Index { get; }
            public int DisplayNumber => Index + 1;
            public string LineId { get; }
            /// <summary>兼容旧的零基行号。作者标识见 LineId。</summary>
            public int Id => Index;
            public NarrationLine Line { get; }
            public bool AudioDone { get; internal set; }
            public bool OperationDone { get; internal set; }
            public string PlaybackError { get; internal set; }
            internal bool HasAudio, Loading, Advanced, BindingsOpen;
            internal Func<bool> OperationState;
            internal double DelayUntil;
            internal AudioClip Clip;
            internal Step(NarrationController target, long generation, int index, NarrationLine line)
            {
                Target = target;
                Generation = generation;
                Index = index;
                LineId = line.EffectiveLineId;
                Line = line;
            }
            internal bool Ready => Line.advanceMode == NarrationAdvanceMode.AudioFinished ? AudioDone :
                Line.advanceMode == NarrationAdvanceMode.Operation ? OperationDone : AudioDone && OperationDone;
        }
        /// <summary>开始操作监听时交付本句实例。失效通知覆盖推进、停止、重新播放、失败及禁用。</summary>
        public event Action<Step> StepStarted, StepEnded;
        /// <summary>接管播放故障的章节可用同一句句柄重试。未接管的对话沿用停止行为。</summary>
        public event Action<Step> PlaybackFailed;
        /// <summary>播放中或句间等待时可读取。检查此句是否仍可提交操作，请使用 CanCompleteOperation。</summary>
        public Step CurrentStep => step;
        public NarrationLine CurrentLine => step?.Line;
        public int CurrentLineIndex => step?.Id ?? -1;
        /// <summary>仅整段自然通过全部条件时为真，可据此重听最后一句。</summary>
        public bool DialogueCompleted { get; private set; }
        public bool IsPlaying => step != null;
        public AudioSource VoiceSource => voice ? voice : GetComponent<AudioSource>();
        public bool AudioCompleted => step != null && step.AudioDone;
        public bool OperationCompleted => step != null && step.OperationDone;
        public bool IsWaitingForNextLine => step != null && step.Advanced && sequence != null &&
            pendingNextIndex >= 0 && pendingNextIndex < sequence.Length;
        public float RemainingDelay => IsWaitingForNextLine ? (float)Math.Max(0, step.DelayUntil - Time.timeAsDouble) : 0;
        public string Status => step == null ? status : step.PlaybackError != null ? step.PlaybackError :
            IsWaitingForNextLine ? $"第 {index + 1} 句已通过；到下一句还剩 {RemainingDelay:F1} 秒" :
            $"第 {step.DisplayNumber} 句{(string.IsNullOrEmpty(step.LineId) ? "" : " · " + step.LineId)}；音频：{(step.AudioDone ? "完成" : "播放/加载中")}；操作：{(step.OperationDone ? "完成" : step.Line.advanceMode == NarrationAdvanceMode.AudioFinished ? "无需" : "等待操作")}";
        Step step;
        NarrationLine[] sequence;
        IDisposable operationSubscription;
        AudioSource voice;
        int index;
        int pendingNextIndex = -1;
        long generation;
        int callbackDepth;
        bool startPending;
        bool menuPaused;
        string status = "未开始";

        public void SetMenuPaused(bool paused)
        {
            if (menuPaused == paused) return;
            menuPaused = paused;
            if (!voice) voice = GetComponent<AudioSource>();
            if (voice && step != null && step.HasAudio && !step.AudioDone)
            {
                if (paused)
                {
                    if (voice.isPlaying) voice.Pause();
                }
                else
                {
                    voice.volume = NarutoVR.SealCombat.UI.GameSettingsService.VoiceGain;
                    voice.UnPause();
                }
            }
        }

        void Reset() => GetComponent<AudioSource>().playOnAwake = false;
        void OnEnable()
        {
            operationSubscription?.Dispose();
            operationSubscription = EventCenter.Subscribe(NarrationEvents.OperationCompleted, OnOperation, this);
        }
        void OnDisable()
        {
            StopDialogue(); operationSubscription?.Dispose(); operationSubscription = null;
        }

        /// <summary>从台本资产加载指定段落到 lines。</summary>
        public bool LoadFromScript(NarrationScriptSO asset, string sectionId = null)
        {
            if (!asset) return false;
            var section = asset.FindSection(sectionId);
            if (section == null) return false;
            var built = asset.BuildLines(sectionId);
            if (built.Count == 0) return false;
            if (lines == null) lines = new List<NarrationLine>();
            else lines.Clear();
            lines.AddRange(built);
            return true;
        }

        /// <summary>从第一句开始。已经播放时重复调用不重置；重新播放使用 RestartDialogue。</summary>
        public void StartDialogue()
        {
            if (step != null || startPending || !isActiveAndEnabled) return;
            if ((lines == null || lines.Count == 0) && scriptAsset != null)
                LoadFromScript(scriptAsset, scriptSectionId);
            if (lines == null || lines.Count == 0) return;
            // 开始事件里要求重启时留到下一帧执行，避免开始事件递归调用自身。
            if (callbackDepth > 0) { startPending = true; return; }
            sequence = lines.ToArray();
            ++generation;
            pendingNextIndex = -1;
            DialogueCompleted = false;
            voice = GetComponent<AudioSource>();
            voice.loop = false;
            index = 0;
            StartLine(true);
        }

        public void RestartDialogue()
        {
            StopDialogue();
            StartDialogue();
        }

        /// <summary>跳转到指定台词 ID 继续播放；传入 __END__ 时干净结束本轮对话。</summary>
        public bool JumpToLine(string lineId)
        {
            if (!isActiveAndEnabled) return false;
            string target = lineId?.Trim();
            if (string.IsNullOrEmpty(target)) return false;

            if (string.Equals(target, EndToken, StringComparison.Ordinal))
            {
                StopDialogue();
                DialogueCompleted = true;
                status = "对话全部完成";
                Invoke(onDialogueCompleted, null);
                return true;
            }

            NarrationLine[] targetSequence = sequence;
            if (targetSequence == null || targetSequence.Length == 0)
            {
                if ((lines == null || lines.Count == 0) && scriptAsset != null)
                    LoadFromScript(scriptAsset, scriptSectionId);
                if (lines == null || lines.Count == 0) return false;
                targetSequence = lines.ToArray();
            }

            int targetIndex = -1;
            for (int i = 0; i < targetSequence.Length; i++)
            {
                var candidate = targetSequence[i];
                if (candidate != null && string.Equals(candidate.EffectiveLineId, target, StringComparison.Ordinal))
                {
                    targetIndex = i;
                    break;
                }
            }
            if (targetIndex < 0) return false;

            bool wasPlaying = step != null;
            StopDialogue();
            if (!this || !isActiveAndEnabled) return false;
            sequence = targetSequence;
            ++generation;
            pendingNextIndex = -1;
            DialogueCompleted = false;
            voice = GetComponent<AudioSource>();
            voice.loop = false;
            index = targetIndex;
            StartLine(!wasPlaying);
            return true;
        }

        public void StopDialogue()
        {
            // 句间等待属于这一轮对话；停止、重启或禁用时一并取消。
            var previous = step;
            StopAllCoroutines();
            if (voice && step != null)
            {
                voice.Stop();
                voice.clip = null;
            }
            step = null; sequence = null; pendingNextIndex = -1; startPending = false; status = "对话已停止";
            DialogueCompleted = false;
            EndStep(previous);
        }

        void StartLine(bool dialogueStart = false)
        {
            pendingNextIndex = -1;
            var line = sequence[index];
            if (line == null || !Enum.IsDefined(typeof(NarrationAdvanceMode), line.advanceMode))
            { Fail("本句配置为空或推进方式无效"); return; }
            var current = new Step(this, generation, index, line);
            step = current;
            if (string.IsNullOrWhiteSpace(line.audioFileName) && line.advanceMode == NarrationAdvanceMode.Operation)
                current.AudioDone = true; // 纯操作句没有音频，也不发出“音频自然播完”事件。
            else if (!PrepareAudio(current)) return;
            OpenLine(current, dialogueStart);
        }

        void OpenLine(Step current, bool dialogueStart)
        {
            var line = current.Line;
            current.BindingsOpen = true;
            NotifyStep(StepStarted, current, true);
            if (!IsCurrentStep(current)) return;
            if (dialogueStart && !Invoke(onDialogueStarted, current)) return;
            Invoke(line.onStarted, current);
        }

        bool PrepareAudio(Step current)
        {
            var clip = NarrationLine.LoadClip(current.Line.audioFileName);
            if (!clip || !voice || !voice.isActiveAndEnabled)
            {
                FailPlayback(current, "无法播放音频：" + current.Line.audioFileName); return false;
            }
            voice.clip = current.Clip = clip; current.HasAudio = true;
            voice.volume = NarutoVR.SealCombat.UI.GameSettingsService.VoiceGain;
            current.Loading = clip.loadState == AudioDataLoadState.Loading;
            if (!current.Loading && !menuPaused) voice.Play();
            return true;
        }

        void Update()
        {
            if (menuPaused) return;
            if (startPending)
            {
                startPending = false; StartDialogue(); return;
            }
            var current = step;
            if (current == null || current.Advanced || current.PlaybackError != null) return;
            if (AudioListener.pause && voice && !voice.ignoreListenerPause) return;
            if (current.HasAudio && !current.AudioDone)
            {
                if (!voice || !voice.enabled || voice.clip != current.Clip || current.Clip.loadState == AudioDataLoadState.Failed)
                { FailPlayback(current, "音频来源被禁用、更换或加载失败"); return; }
                if (current.Loading)
                {
                    if (current.Clip.loadState != AudioDataLoadState.Loading)
                    { current.Loading = false; voice.Play(); }
                }
                else if (!voice.isPlaying)
                {
                    // 先记完成，再通知外部；下一帧不会重复发出音频完成事件。
                    current.AudioDone = true;
                    if (!Invoke(current.Line.onCompleted, current)) return;
                }
            }
            // 事件只记录操作结果；统一在这里推进一次，防止重复通知跳过多句。
            if (!IsCurrentStep(current) || !ReadOperationState(current) || !current.Ready) return;
            current.Advanced = true;
            if (voice) { voice.Stop(); voice.clip = null; }
            EndStep(current);
            if (!IsCurrent(current)) return;
            if (!Invoke(current.Line.onAdvanced, current)) return;
            int nextIndex = ResolveNextIndex(current.Line);
            if (nextIndex >= 0 && nextIndex < sequence.Length)
            {
                pendingNextIndex = nextIndex;
                StartCoroutine(ContinueAfterDelay(current, nextIndex));
            }
            else
            {
                StopDialogue(); DialogueCompleted = true; status = "对话全部完成";
                Invoke(onDialogueCompleted, null);
            }
        }

        int ResolveNextIndex(NarrationLine currentLine)
        {
            if (sequence == null) return 0;
            string target = currentLine?.nextLineId?.Trim();
            if (string.IsNullOrEmpty(target)) return index + 1;
            if (string.Equals(target, EndToken, StringComparison.Ordinal)) return sequence.Length;
            for (int i = 0; i < sequence.Length; i++)
            {
                if (i == index) continue;
                var candidate = sequence[i];
                if (candidate != null && string.Equals(candidate.EffectiveLineId, target, StringComparison.Ordinal))
                    return i;
            }
            if (index >= 0 && index < sequence.Length && sequence[index] != null &&
                string.Equals(sequence[index].EffectiveLineId, target, StringComparison.Ordinal))
                Debug.LogWarning($"旁白台词 {target} 的 nextLineId 指向自身，已结束本轮对话以避免死循环。", this);
            else
                Debug.LogWarning($"旁白未找到目标台词 ID：{target}，已结束本轮对话。", this);
            return sequence.Length;
        }

        /// <summary>本句条件通过后只开一次协程。等完间隔再开始下一句，不需要单独计时组件。</summary>
        IEnumerator ContinueAfterDelay(Step current, int nextIndex)
        {
            // Inspector 限制非负；脚本传入非法数值时按 0 处理，避免永远等不到下一句。
            float remaining = float.IsFinite(current.Line.delayAfter) ? Mathf.Max(0, current.Line.delayAfter) : 0;
            current.DelayUntil = Time.timeAsDouble + remaining;
            while (remaining > 0f)
            {
                if (!menuPaused)
                    remaining -= Time.deltaTime;
                current.DelayUntil = Time.timeAsDouble + Mathf.Max(0f, remaining);
                yield return null;
            }
            if (!IsCurrent(current)) yield break;
            pendingNextIndex = -1;
            index = nextIndex;
            StartLine();
        }

        /// <summary>Inspector 即时按钮。定时器、动画和异步操作应在启动时捕获 Step 并发布该实例。</summary>
        public void PublishCurrentOperation()
        {
            if (IsCurrentStep(step)) NarrationEvents.PublishOperation(step);
        }

        /// <summary>直接完成按下按钮时的当前句，保留已有 Inspector 绑定。</summary>
        public void CompleteCurrentOperation() => CompleteOperation(step);

        /// <summary>检查操作是否属于仍在监听的本轮、本句；句间等待期间即已失效。</summary>
        public bool IsCurrentStep(Step expected) => IsCurrent(expected) && expected.BindingsOpen;
        public bool CanCompleteOperation(Step expected) => IsCurrentStep(expected) &&
            expected.Line.advanceMode != NarrationAdvanceMode.AudioFinished && expected.OperationState == null && !expected.OperationDone;
        /// <summary>连续目标从自己的实时状态决定能否推进。绑定时读取一次，每帧在推进前再读。</summary>
        public bool BindOperationState(Step expected, Func<bool> read)
        {
            if (read == null || !IsCurrentStep(expected) || expected.OperationState != null ||
                expected.Line.advanceMode == NarrationAdvanceMode.AudioFinished) return false;
            expected.OperationState = read;
            return ReadOperationState(expected);
        }

        public bool RefreshOperationState(Step expected) =>
            IsCurrentStep(expected) && expected.OperationState != null && ReadOperationState(expected);

        bool ReadOperationState(Step current)
        {
            var read = current.OperationState;
            if (read == null) return true;
            bool met;
            try { met = read(); }
            catch (Exception error)
            {
                if (IsCurrentStep(current)) Fail("读取操作目标失败：" + error.Message);
                return false;
            }
            if (!IsCurrentStep(current)) return false;
            current.OperationDone = met;
            return true;
        }
        public bool CompleteOperation(Step expected)
        {
            if (!CanCompleteOperation(expected)) return false;
            expected.OperationDone = true;
            return true;
        }

        /// <summary>重听当前提示前更换操作监听。本句的音轨、顺序、播放轮次和已满足条件继续保留。</summary>
        public bool RefreshOperationBinding()
        {
            var previous = step;
            if (!IsCurrentStep(previous) || previous.PlaybackError != null) return false;
            bool latched = previous.OperationState == null && previous.OperationDone;
            EndStep(previous);
            if (!IsCurrent(previous)) return false;
            var refreshed = new Step(this, previous.Generation, previous.Index, previous.Line)
            {
                HasAudio = previous.HasAudio,
                Clip = previous.Clip,
                Loading = previous.Loading,
                AudioDone = previous.AudioDone,
                OperationDone = latched,
                BindingsOpen = true
            };
            step = refreshed;
            NotifyStep(StepStarted, refreshed, true);
            return IsCurrentStep(refreshed);
        }
        void OnOperation(NarrationOperationNotice notice)
        {
            if (notice.Target == this) CompleteOperation(notice.Step);
        }
        void EndStep(Step previous)
        {
            if (previous == null || !previous.BindingsOpen) return;
            previous.BindingsOpen = false;
            previous.OperationState = null;
            NotifyStep(StepEnded, previous, false);
        }
        void NotifyStep(Action<Step> listeners, Step current, bool starting)
        {
            if (listeners == null) return;
            ++callbackDepth;
            try
            {
                foreach (Action<Step> listener in listeners.GetInvocationList())
                {
                    if (starting && !IsCurrentStep(current)) break;
                    try { listener(current); }
                    catch (Exception error)
                    {
                        Debug.LogException(error, this);
                        if (starting && IsCurrentStep(current)) StopDialogue();
                    }
                }
            }
            finally { --callbackDepth; }
        }
        // 外部事件可能停止或重启对话；回到本方法后不得继续推进原来的句子。
        bool IsCurrent(Step current) => this && isActiveAndEnabled && current != null && ReferenceEquals(step, current);
        bool Invoke(UnityEvent callback, Step current)
        {
            ++callbackDepth;
            try { callback?.Invoke(); }
            catch (Exception error)
            {
                if (current != null && IsCurrent(current)) StopDialogue();
                Debug.LogException(error, this); return false;
            }
            finally { --callbackDepth; }
            return IsCurrent(current);
        }
        public bool RetryPlayback(Step expected)
        {
            if (!IsCurrent(expected) || expected.PlaybackError == null) return false;
            if (!PrepareAudio(expected)) return false;
            expected.PlaybackError = null;
            if (!expected.BindingsOpen) OpenLine(expected, expected.Index == 0);
            return IsCurrent(expected);
        }

        void FailPlayback(Step current, string reason)
        {
            if (PlaybackFailed == null) { Fail(reason); return; }
            if (voice) { voice.Stop(); voice.clip = null; }
            current.PlaybackError = $"旁白第 {current.DisplayNumber} 句：{reason}。";
            NotifyStep(PlaybackFailed, current, false);
            Debug.LogWarning(current.PlaybackError, this);
        }

        void Fail(string reason)
        {
            string message = $"旁白第 {index + 1} 句：{reason}。";
            StopDialogue(); status = message; Debug.LogError(message, this);
        }
    }
}
