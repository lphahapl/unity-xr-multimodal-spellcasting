using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>复用首章的世界空间 Canvas；文本分页只在换台词时计算。</summary>
    public sealed class OpeningSubtitlePresenter
    {
        readonly Text label;
        readonly List<string> pages = new List<string>();
        readonly List<int> pageEnds = new List<int>();
        AudioSource voice;
        AudioClip clip;
        float timedDuration, timedElapsed;
        int visiblePage = -1;

        public OpeningSubtitlePresenter(Text label, Transform head)
        {
            this.label = label;
            var canvas = label.canvas;
            if (head && canvas && canvas.renderMode == RenderMode.WorldSpace)
            {
                var panel = canvas.transform;
                panel.SetParent(head, true);
                panel.SetLocalPositionAndRotation(new Vector3(0f, -.34f, 1.15f), Quaternion.identity);
            }
            label.rectTransform.sizeDelta = new Vector2(760f, 68f);
            label.alignment = TextAnchor.MiddleCenter;
            label.fontSize = 28;
            label.resizeTextForBestFit = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.supportRichText = false;
            label.raycastTarget = false;
            label.text = string.Empty;
        }

        public void Clear()
        {
            voice = null;
            clip = null;
            timedDuration = 0f;
            timedElapsed = 0f;
            pages.Clear();
            pageEnds.Clear();
            Display(-1);
        }

        public void Begin(AudioSource source, string speaker, string text)
        {
            Clear();
            if (!source || !source.clip || string.IsNullOrWhiteSpace(text)) return;
            voice = source;
            clip = source.clip;
            BuildPages(speaker, text);
        }

        /// <summary>无语音文件时的字幕定时降级，复用同一分页与字号排版逻辑。</summary>
        public void BeginTimed(string speaker, string text, float durationSeconds)
        {
            Clear();
            if (string.IsNullOrWhiteSpace(text) || durationSeconds <= 0f) return;
            timedDuration = durationSeconds;
            timedElapsed = 0f;
            BuildPages(speaker, text);
        }

        void BuildPages(string speaker, string text)
        {
            string name = (speaker ?? string.Empty).Replace('\n', ' ').Replace('\r', ' ').Trim();
            int qualifier = name.IndexOfAny(new[] { '（', '(' });
            if (qualifier > 0) name = name.Substring(0, qualifier).TrimEnd();
            string prefix = (name.Length > 0 ? name : "旁白") + "：";
            string body = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
            int[] offsets = StringInfo.ParseCombiningCharacters(body);
            // 用实际字体预量整行；Unicode 字素可避免截断扩展汉字或组合符号。
            var settings = label.GetGenerationSettings(label.rectTransform.rect.size);
            float width = label.rectTransform.rect.width * label.pixelsPerUnit;
            int charBudget = Mathf.Max(1, 22 - new StringInfo(prefix).LengthInTextElements);
            int start = 0;
            while (start < offsets.Length)
            {
                int end = start;
                int pause = -1;
                while (end < offsets.Length && end - start < charBudget)
                {
                    int limit = end + 1 < offsets.Length ? offsets[end + 1] : body.Length;
                    string candidate = prefix + body.Substring(offsets[start], limit - offsets[start]);
                    if (end > start && label.cachedTextGeneratorForLayout.GetPreferredWidth(candidate, settings) > width - 2f)
                        break;
                    if ("，。；：！？、,.!?:;…".IndexOf(body[offsets[end]]) >= 0 || char.IsWhiteSpace(body[offsets[end]]))
                        pause = end + 1;
                    end++;
                }
                if (end < offsets.Length && pause > start) end = pause;
                int stop = end < offsets.Length ? offsets[end] : body.Length;
                string part = body.Substring(offsets[start], stop - offsets[start]).Trim();
                if (part.Length > 0)
                {
                    pages.Add(prefix + part);
                    pageEnds.Add(end);
                }
                start = end;
            }
        }

        public void Tick(bool paused)
        {
            bool subtitlesEnabled = NarutoVR.SealCombat.UI.GameSettingsService.Current.subtitlesEnabled;
            if (label)
            {
                int targetSize = NarutoVR.SealCombat.UI.GameSettingsService.Current.subtitleLargeFont ? 34 : 28;
                if (label.fontSize != targetSize) label.fontSize = targetSize;
            }
            if (!subtitlesEnabled || paused || pages.Count == 0)
            {
                Display(-1);
                return;
            }
            if (timedDuration > 0f)
            {
                timedElapsed += Time.deltaTime;
                if (timedElapsed >= timedDuration)
                {
                    Clear();
                    return;
                }
                int timedPage = 0;
                float progress = (timedElapsed / timedDuration) * pageEnds[pageEnds.Count - 1];
                while (timedPage < pageEnds.Count - 1 && progress >= pageEnds[timedPage])
                    timedPage++;
                Display(timedPage);
                return;
            }
            if (!voice || !clip || voice.clip != clip || !voice.isPlaying ||
                (AudioListener.pause && !voice.ignoreListenerPause))
            {
                Display(-1);
                return;
            }
            // WAV 只含整句，没有逐词时间码。按页中字素数分配录音样本。
            long position = (long)voice.timeSamples * pageEnds[pageEnds.Count - 1];
            int page = 0;
            while (page < pageEnds.Count - 1 && position >= (long)pageEnds[page] * clip.samples)
                page++;
            Display(page);
        }

        void Display(int page)
        {
            if (visiblePage == page) return;
            visiblePage = page;
            if (label) label.text = page < 0 ? string.Empty : pages[page];
        }
    }
}
