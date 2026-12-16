using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace NarutoVR.SealCombat
{
    /// <summary>无声调模糊拼音与手印先验混合匹配器，用于在流式中文 ASR 输出中容忍地方口音、平翘舌及同音字识别误差。</summary>
    public sealed class FuzzyPinyinMatcher
    {
        public readonly struct PhraseTarget
        {
            public readonly string Phrase;
            public readonly string[][] CharSyllables;

            public PhraseTarget(string phrase, string[][] charSyllables)
            {
                Phrase = phrase;
                CharSyllables = charSyllables;
            }

            public int Length => CharSyllables.Length;
        }

        static readonly (string a, string b)[] SimilarFinals =
        {
            ("ou", "o"), ("uo", "o"), ("uo", "ou"),
            ("ei", "ui"), ("ei", "ie"), ("ie", "ei"),
            ("ian", "an"), ("uan", "an"), ("an", "en"),
            ("in", "un"), ("vn", "un"), ("iu", "ou"),
            ("i", "u"), ("hu", "h")
        };

        readonly Dictionary<char, string[]> charPinyins = new();
        readonly PhraseTarget[] targets;
        readonly object priorityLock = new();
        HashSet<string> priorityPhrases = new(StringComparer.Ordinal);

        public string LastHeardText { get; private set; } = "";
        public float LastMatchScore { get; private set; }

        public IReadOnlyList<PhraseTarget> Targets => targets;

        public FuzzyPinyinMatcher(string charPinyinPath, IEnumerable<string> phrases)
        {
            if (string.IsNullOrWhiteSpace(charPinyinPath) || !File.Exists(charPinyinPath))
                throw new FileNotFoundException("缺少汉字拼音词典文件", charPinyinPath);
            if (phrases == null)
                throw new ArgumentNullException(nameof(phrases));

            foreach (string rawLine in File.ReadLines(charPinyinPath, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(rawLine)) continue;
                string[] parts = rawLine.Split(new[] { ' ', '\t', ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2 || parts[0].Length != 1) continue;
                char ch = parts[0][0];
                var list = new List<string>(parts.Length - 1);
                for (int i = 1; i < parts.Length; i++)
                {
                    string norm = NormalizeSyllable(parts[i]);
                    if (!string.IsNullOrEmpty(norm) && !list.Contains(norm))
                        list.Add(norm);
                }
                if (list.Count > 0)
                    charPinyins[ch] = list.ToArray();
            }

            var targetList = new List<PhraseTarget>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string rawPhrase in phrases)
            {
                string phrase = SkillPhrase.Normalize(rawPhrase);
                if (string.IsNullOrEmpty(phrase) || !seen.Add(phrase)) continue;
                var perChar = new string[phrase.Length][];
                for (int i = 0; i < phrase.Length; i++)
                    perChar[i] = LookupCharSyllables(phrase[i]);
                targetList.Add(new PhraseTarget(phrase, perChar));
            }
            targets = targetList.ToArray();
        }

        public void SetPriorityPhrases(IEnumerable<string> phrases)
        {
            var next = new HashSet<string>(StringComparer.Ordinal);
            if (phrases != null)
            {
                foreach (string raw in phrases)
                {
                    string normalized = SkillPhrase.Normalize(raw);
                    if (!string.IsNullOrEmpty(normalized))
                        next.Add(normalized);
                }
            }
            lock (priorityLock)
                priorityPhrases = next;
        }

        public string[] LookupCharSyllables(char ch)
        {
            if (charPinyins.TryGetValue(ch, out var syllables))
                return syllables;
            return new[] { char.ToLowerInvariant(ch).ToString() };
        }

        /// <summary>去除声调并折叠常见方言混淆音：平翘舌(zh/ch/sh->z/c/s)、f/h、n/l/r、前后鼻音(-ng->-n)。</summary>
        public static string NormalizeSyllable(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
            {
                char lower = char.ToLowerInvariant(c);
                if (lower == 'ü' || lower == 'v') sb.Append('u');
                else if (lower >= 'a' && lower <= 'z') sb.Append(lower);
            }
            if (sb.Length == 0) return "";
            string s = sb.ToString();

            // Dialectal initial folding.
            if (s.StartsWith("zh", StringComparison.Ordinal)) s = "z" + s.Substring(2);
            else if (s.StartsWith("ch", StringComparison.Ordinal)) s = "c" + s.Substring(2);
            else if (s.StartsWith("sh", StringComparison.Ordinal)) s = "s" + s.Substring(2);
            else if (s[0] == 'f') s = "h" + s.Substring(1);
            else if (s[0] == 'n') s = "l" + s.Substring(1);
            else if (s[0] == 'r' && s.Length > 1) s = "l" + s.Substring(1);

            // Specific Mandarin-dialectal normalization: fo/huo -> huo, fei -> hei (already hei).
            if (s == "ho") s = "huo";

            // Dialectal final folding (nasals).
            if (s.EndsWith("iang", StringComparison.Ordinal) || s.EndsWith("uang", StringComparison.Ordinal) ||
                s.EndsWith("iong", StringComparison.Ordinal))
                s = s.Substring(0, s.Length - 1);
            else if (s.EndsWith("ang", StringComparison.Ordinal) || s.EndsWith("eng", StringComparison.Ordinal) ||
                     s.EndsWith("ing", StringComparison.Ordinal))
                s = s.Substring(0, s.Length - 1);

            return s;
        }

        public static float SyllableSimilarity(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return 0f;
            if (string.Equals(a, b, StringComparison.Ordinal)) return 1f;

            int maxLen = Math.Max(a.Length, b.Length);
            int dist = Levenshtein(a, b);
            float baseSim = 1f - (float)dist / maxLen;

            // Bonus when initials match (or both empty) and finals fall in common accent confusion pairs.
            int initA = InitialLength(a), initB = InitialLength(b);
            string fa = a.Substring(initA), fb = b.Substring(initB);
            bool sameInitial = a.Substring(0, initA) == b.Substring(0, initB);
            if (sameInitial)
            {
                foreach (var pair in SimilarFinals)
                {
                    if ((fa == pair.a && fb == pair.b) || (fa == pair.b && fb == pair.a))
                        return Math.Max(baseSim, 0.80f);
                }
            }
            return baseSim;
        }

        public bool TryMatch(string rawText, bool isEndpoint, out string matchedPhrase, out float bestScore) =>
            TryMatch(rawText, isEndpoint, out matchedPhrase, out bestScore, out _);

        public bool TryMatch(string rawText, bool isEndpoint, out string matchedPhrase, out float bestScore, out int matchedEndIndex)
        {
            matchedPhrase = "";
            bestScore = 0f;
            matchedEndIndex = 0;
            string heard = SkillPhrase.Normalize(rawText ?? "");
            LastHeardText = heard;
            if (string.IsNullOrEmpty(heard))
            {
                LastMatchScore = 0f;
                return false;
            }

            // Fast exact containment check (prefers longest / latest match, or priority phrase).
            HashSet<string> priorities;
            lock (priorityLock)
                priorities = priorityPhrases;

            var heardSyllables = new string[heard.Length][];
            for (int i = 0; i < heard.Length; i++)
                heardSyllables[i] = LookupCharSyllables(heard[i]);

            float winningScore = -1f;
            bool winningIsPriority = false;
            int winningLength = 0;
            int winningEnd = -1;
            string winningPhrase = "";

            for (int t = 0; t < targets.Length; t++)
            {
                var target = targets[t];
                int L = target.Length;
                if (L == 0) continue;
                bool isPriority = priorities.Contains(target.Phrase);
                float baseThreshold = BaseThreshold(L);
                float fullThreshold = isPriority ? Math.Max(0.55f, baseThreshold - 0.12f) : baseThreshold;

                // 1) Exact string match inside heard chars -> immediate high confidence.
                int exactIdx = heard.LastIndexOf(target.Phrase, StringComparison.Ordinal);
                if (exactIdx >= 0)
                {
                    ConsiderCandidate(target.Phrase, 1f, isPriority, L, exactIdx + L,
                        ref winningPhrase, ref winningScore, ref winningIsPriority, ref winningLength, ref winningEnd);
                    continue;
                }

                // 2) Full-length fuzzy pinyin sliding window.
                if (heard.Length >= L)
                {
                    for (int start = 0; start <= heard.Length - L; start++)
                    {
                        float score = ScoreWindow(heardSyllables, start, target.CharSyllables, L);
                        if (score >= fullThreshold)
                        {
                            ConsiderCandidate(target.Phrase, score, isPriority, L, start + L,
                                ref winningPhrase, ref winningScore, ref winningIsPriority, ref winningLength, ref winningEnd);
                        }
                    }
                }

                // 3) Endpoint shortened prefix match for 3+ char phrases (never mid-stream!).
                if (isEndpoint && L >= 3)
                {
                    int prefixLen = L - 1;
                    // For priority phrases, allow strong 2-char core match on 3-char skills (e.g. 火球 -> 火球术).
                    // For non-priority 4+ char phrases, require L-1 chars with higher threshold.
                    float prefixThreshold = isPriority ? Math.Max(0.78f, baseThreshold) : Math.Max(0.84f, baseThreshold + 0.10f);
                    if ((L >= 4 || isPriority) && heard.Length >= prefixLen)
                    {
                        for (int start = 0; start <= heard.Length - prefixLen; start++)
                        {
                            float score = ScoreWindow(heardSyllables, start, target.CharSyllables, prefixLen);
                            if (score >= prefixThreshold)
                            {
                                // Slightly lower tie-break score than a full match of equal syllable quality.
                                float adjusted = score * 0.96f;
                                ConsiderCandidate(target.Phrase, adjusted, isPriority, prefixLen, start + prefixLen,
                                    ref winningPhrase, ref winningScore, ref winningIsPriority, ref winningLength, ref winningEnd);
                            }
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(winningPhrase))
            {
                matchedPhrase = winningPhrase;
                bestScore = winningScore;
                matchedEndIndex = winningEnd;
                LastMatchScore = winningScore;
                return true;
            }
            LastMatchScore = 0f;
            return false;
        }

        static float BaseThreshold(int phraseLength)
        {
            if (phraseLength <= 2) return 0.85f;
            if (phraseLength == 3) return 0.70f;
            return 0.65f;
        }

        static float ScoreWindow(string[][] heardSyllables, int heardStart, string[][] targetSyllables, int count)
        {
            float sum = 0f;
            for (int i = 0; i < count; i++)
            {
                string[] hs = heardSyllables[heardStart + i];
                string[] ts = targetSyllables[i];
                float bestPos = 0f;
                for (int hi = 0; hi < hs.Length; hi++)
                {
                    for (int ti = 0; ti < ts.Length; ti++)
                    {
                        float sim = SyllableSimilarity(hs[hi], ts[ti]);
                        if (sim > bestPos) bestPos = sim;
                        if (bestPos >= 0.999f) break;
                    }
                    if (bestPos >= 0.999f) break;
                }
                sum += bestPos;
            }
            return sum / count;
        }

        static void ConsiderCandidate(
            string phrase, float score, bool isPriority, int matchedLen, int endPos,
            ref string winPhrase, ref float winScore, ref bool winPriority, ref int winLen, ref int winEnd)
        {
            bool better = false;
            if (string.IsNullOrEmpty(winPhrase)) better = true;
            else if (Math.Abs(score - winScore) > 0.03f) better = score > winScore;
            else if (isPriority != winPriority) better = isPriority;
            else if (matchedLen != winLen) better = matchedLen > winLen;
            else if (Math.Abs(score - winScore) > 0.001f) better = score > winScore;
            else better = endPos > winEnd;

            if (better)
            {
                winPhrase = phrase;
                winScore = score;
                winPriority = isPriority;
                winLen = matchedLen;
                winEnd = endPos;
            }
        }

        static int InitialLength(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            char c = s[0];
            if (c == 'a' || c == 'e' || c == 'o' || c == 'i' || c == 'u') return 0;
            return 1;
        }

        static int Levenshtein(string a, string b)
        {
            int n = a.Length, m = b.Length;
            if (n == 0) return m;
            if (m == 0) return n;
            int[] prev = new int[m + 1];
            int[] curr = new int[m + 1];
            for (int j = 0; j <= m; j++) prev[j] = j;
            for (int i = 1; i <= n; i++)
            {
                curr[0] = i;
                for (int j = 1; j <= m; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int del = prev[j] + 1;
                    int ins = curr[j - 1] + 1;
                    int sub = prev[j - 1] + cost;
                    curr[j] = Math.Min(del, Math.Min(ins, sub));
                }
                var tmp = prev;
                prev = curr;
                curr = tmp;
            }
            return prev[m];
        }
    }
}
