#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEngine;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>
    /// 第二章重制（含谷底与太仪）旁白台本加载与 V3 白盒装配助手。
    /// </summary>
    public static class Chapter02V2NarrationInstaller
    {
        public const string MasterCsvRelativePath = "docs/architecture/第二章重制旁白/01_第二章重制旁白总表_审核版.csv";
        public const string ImportCsvRelativePath = "docs/architecture/第二章重制旁白/02_Unity旁白导入_第二章重制.csv";
        public const string ResourcesAudioFolder = "Assets/Resources/Narration/Chapter02V2";
        public const int ExpectedLineCount = 56;

        static readonly Regex CsvTokenRegex = new Regex(
            @"\G(?:""((?:[^""]|"""")*)""|([^"",\r\n]*))(,|\r\n|\r|\n|\z)",
            RegexOptions.Compiled);

        /// <summary>从审核版 21 列总表加载二章重制旁白，并可校验音频与 4 列导入表一致性。</summary>
        public static NarrationLine[] LoadV2ScriptLines(bool validateAudioFiles = true)
        {
            string repoRoot = Directory.GetParent(Application.dataPath).FullName;
            string masterPath = Path.Combine(repoRoot, MasterCsvRelativePath.Replace('/', Path.DirectorySeparatorChar));
            string importPath = Path.Combine(repoRoot, ImportCsvRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(masterPath))
                throw new FileNotFoundException($"缺少二章重制旁白总表：{masterPath}");

            List<List<string>> rows = ParseCsv(File.ReadAllText(masterPath));
            if (rows.Count < 2)
                throw new InvalidDataException($"二章重制旁白总表无有效数据：{masterPath}");

            var header = rows[0];
            int colLineId = FindColumn(header, "lineId");
            int colAudio = FindColumn(header, "audioFileName");
            int colSpeaker = FindColumn(header, "speaker");
            int colText = FindColumn(header, "text");
            int colAdvance = FindColumn(header, "advanceMode");
            int colDelay = FindColumn(header, "delayAfter");
            int colReviewStatus = FindColumn(header, "reviewStatus");

            var lines = new List<NarrationLine>(ExpectedLineCount);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int r = 1; r < rows.Count; r++)
            {
                var row = rows[r];
                if (row.Count == 0 || string.IsNullOrWhiteSpace(row[0])) continue;
                string lineId = Cell(row, colLineId);
                if (string.IsNullOrEmpty(lineId)) continue;
                if (!seen.Add(lineId))
                    throw new InvalidDataException($"二章重制旁白编号重复 {lineId}");

                string audioFile = Cell(row, colAudio);
                string speaker = Cell(row, colSpeaker);
                string text = Cell(row, colText);
                string advanceRaw = Cell(row, colAdvance);
                string delayRaw = Cell(row, colDelay);
                string reviewStatus = Cell(row, colReviewStatus);

                float delay = 0f;
                if (!string.IsNullOrEmpty(delayRaw) &&
                    !float.TryParse(delayRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out delay))
                    throw new InvalidDataException($"第 {r + 1} 行 ({lineId}) delayAfter 非法：{delayRaw}");

                if (validateAudioFiles)
                {
                    string wavFullPath = Path.Combine(repoRoot, "Assets", "Resources", "Narration",
                        audioFile.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(wavFullPath))
                    {
                        if (string.Equals(reviewStatus, "待录", StringComparison.Ordinal))
                            Debug.Log($"[Chapter02V2NarrationInstaller] 台词 {lineId} 标为「待录」，暂未发现 WAV，运行时将自动走字幕降级：{audioFile}");
                        else
                            throw new FileNotFoundException($"缺少二章重制音频文件 ({lineId})：{wavFullPath}");
                    }
                }

                lines.Add(new NarrationLine
                {
                    lineId = lineId,
                    audioFileName = audioFile,
                    speaker = speaker,
                    text = text,
                    advanceMode = ParseAdvanceMode(advanceRaw),
                    delayAfter = Mathf.Max(0f, delay)
                });
            }

            if (lines.Count != ExpectedLineCount)
                throw new InvalidDataException($"二章重制旁白条数应为 {ExpectedLineCount}，实测为 {lines.Count}。");

            foreach (var id in new[] { "AL03", "AL04", "HT_AL", "AD01", "BDN03", "BDN04", "BDN05", "VB01", "VB02", "TY01", "TY02", "TY03", "TY04", "TY05", "TY06" })
                if (!lines.Exists(line => line.lineId == id && line.audioFileName == $"Chapter02V2/{id}.wav"))
                    throw new InvalidDataException($"二章缺少旁白或音频路径错误 {id}");

            if (File.Exists(importPath))
            {
                var imported = NarrationTable.Read(importPath, Array.Empty<NarrationLine>());
                if (imported.Count != lines.Count)
                    throw new InvalidDataException($"4 列导入表条数 ({imported.Count}) 与 21 列总表 ({lines.Count}) 不一致。");
                for (int i = 0; i < lines.Count; i++)
                {
                    if (!string.Equals(imported[i].audioFileName, lines[i].audioFileName, StringComparison.Ordinal) ||
                        !string.Equals(imported[i].text, lines[i].text, StringComparison.Ordinal))
                        throw new InvalidDataException($"第 {i + 1} 条 ({lines[i].lineId}) 导入表与总表不一致。");
                }
            }

            return lines.ToArray();
        }

        /// <summary>向目标 Chapter02Narration 注入重制台本并绑定可选 V3 白盒交互/区域引用。</summary>
        public static NarrationLine[] ApplyToNarration(
            Chapter02Narration narration,
            BoxCollider exploreArea = null,
            BoxCollider daisArea = null,
            BoxCollider overlookArea = null,
            GlyphHeavyBody pinningStone = null,
            LootContainerInteractable supplyChest = null,
            ChapterStakeSupply stake = null,
            BoxCollider stakeArea = null,
            BoxCollider eastDeckArea = null,
            BoxCollider roomArea = null,
            GouguTenonPuzzleInteractable puzzle = null,
            CopperLeafPickupInteractable leaf = null,
            bool validateAudioFiles = true)
        {
            if (!narration) throw new ArgumentNullException(nameof(narration));
            NarrationLine[] lines = LoadV2ScriptLines(validateAudioFiles);
            narration.Script = lines;
            narration.ConfigureV3Bindings(
                exploreArea: exploreArea,
                daisArea: daisArea,
                overlookArea: overlookArea,
                pinningStone: pinningStone,
                supplyChest: supplyChest,
                stake: stake,
                stakeArea: stakeArea,
                eastDeckArea: eastDeckArea,
                roomArea: roomArea,
                puzzle: puzzle,
                leaf: leaf);
            EditorUtility.SetDirty(narration);
            return lines;
        }

        [MenuItem("Tools/NarutoVR/第二章/校验二章重制旁白与音频资产")]
        public static void ValidateV2NarrationAssets()
        {
            NarrationLine[] lines = LoadV2ScriptLines(validateAudioFiles: true);
            Debug.Log($"[Chapter02V2NarrationInstaller] PASS: validated {lines.Length} lines & Chapter02V2 WAV assets.");
        }

        static NarrationAdvanceMode ParseAdvanceMode(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return NarrationAdvanceMode.AudioFinished;
            if (raw.Contains("音频和操作")) return NarrationAdvanceMode.AudioAndOperation;
            if (raw.Contains("等待操作")) return NarrationAdvanceMode.Operation;
            return NarrationAdvanceMode.AudioFinished;
        }

        static int FindColumn(List<string> header, string name)
        {
            for (int i = 0; i < header.Count; i++)
                if (string.Equals(header[i]?.Trim().TrimStart('\uFEFF'), name, StringComparison.OrdinalIgnoreCase))
                    return i;
            throw new InvalidDataException($"CSV 缺少列：{name}");
        }

        static string Cell(List<string> row, int index) =>
            index >= 0 && index < row.Count ? (row[index] ?? string.Empty).Trim() : string.Empty;

        static List<List<string>> ParseCsv(string content)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            int pos = 0;
            while (pos <= content.Length)
            {
                Match m = CsvTokenRegex.Match(content, pos);
                if (!m.Success)
                    throw new InvalidDataException($"CSV 解析失败（字符偏移 {pos}）。");
                row.Add(m.Groups[1].Success ? m.Groups[1].Value.Replace("\"\"", "\"") : m.Groups[2].Value);
                pos += m.Length;
                string delim = m.Groups[3].Value;
                if (delim == ",") continue;
                rows.Add(row);
                if (pos >= content.Length) break;
                row = new List<string>();
            }
            return rows;
        }
    }
}
#endif
