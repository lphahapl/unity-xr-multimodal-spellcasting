using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NarutoVR.SealCombat.UI;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 多档案槽目录管理（纯 C#，复用 RpgSaveStore v2 校验与 .tmp/.bak 原子机制）。
    /// 槽位隔离存放在 rootDir/Saves/slot-{1..3}/，同时只读探测根目录遗留旧档。
    /// </summary>
    public static class SaveSlotCatalog
    {
        public const int SlotCount = 3;
        public const string SavesFolderName = "Saves";
        public const string MetaFileName = "slot-meta.json";
        public const string DefaultProfileId = "linear-rpg-player";

        public static readonly string[] KnownSaveFileNames =
        {
            "ch01-threejin-whitebox.json",
            "kaogong-chapter01-v2.json",
            "chapter02-suspended-path.json"
        };

        public readonly struct ChapterResolution
        {
            public readonly string ChapterId;
            public readonly string ChapterName;
            public readonly string ScenePath;
            public readonly string SaveFileName;
            public readonly string CheckpointName;

            public ChapterResolution(string chapterId, string chapterName, string scenePath, string saveFileName, string checkpointName)
            {
                ChapterId = chapterId;
                ChapterName = chapterName;
                ScenePath = scenePath;
                SaveFileName = saveFileName;
                CheckpointName = checkpointName;
            }
        }

        public static string GetSlotDirectory(string rootDir, int slotIndex)
        {
            if (string.IsNullOrWhiteSpace(rootDir))
                throw new ArgumentException("存档根目录不能为空。", nameof(rootDir));
            if (slotIndex < 1 || slotIndex > SlotCount)
                throw new ArgumentOutOfRangeException(nameof(slotIndex), $"槽位号必须在 1..{SlotCount} 范围内。");
            return Path.Combine(Path.GetFullPath(rootDir), SavesFolderName, $"slot-{slotIndex}");
        }

        public static string GetSlotFilePath(string rootDir, int slotIndex, string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                throw new ArgumentException("存档文件名不能为空。", nameof(fileName));
            return Path.Combine(GetSlotDirectory(rootDir, slotIndex), Path.GetFileName(fileName));
        }

        public static List<SaveSlotSummary> ListSlots(
            string rootDir,
            IRpgSaveJson codec,
            Func<string, string, string, ChapterResolution> chapterResolver)
        {
            if (codec == null) throw new ArgumentNullException(nameof(codec));
            var list = new List<SaveSlotSummary>(SlotCount);
            for (int i = 1; i <= SlotCount; i++)
                list.Add(InspectSlot(rootDir, i, codec, chapterResolver));
            return list;
        }

        public static SaveSlotSummary InspectSlot(
            string rootDir,
            int slotIndex,
            IRpgSaveJson codec,
            Func<string, string, string, ChapterResolution> chapterResolver)
        {
            string slotDir = GetSlotDirectory(rootDir, slotIndex);
            var summary = new SaveSlotSummary
            {
                slotIndex = slotIndex,
                slotDirectory = slotDir,
                isEmpty = true
            };

            if (!Directory.Exists(slotDir))
                return summary;

            SaveSlotMetaData storedMeta = ReadSlotMeta(slotDir, codec);
            var candidates = new List<(RpgProgressData snapshot, string filePath, string fileName, long ticks, string diagnostic)>();
            string firstError = null;

            foreach (string fileName in KnownSaveFileNames)
            {
                string filePath = Path.Combine(slotDir, fileName);
                if (!File.Exists(filePath) && !File.Exists(filePath + ".bak")) continue;

                var inspector = RpgSaveStore.InspectLocation(codec, filePath, DefaultProfileId);
                if (inspector.TryLoad(out var snapshot, out string diag, out string readCopy))
                {
                    long ticks = snapshot.savedUtcTicks > 0
                        ? snapshot.savedUtcTicks
                        : File.GetLastWriteTimeUtc(readCopy).Ticks;
                    candidates.Add((snapshot, filePath, fileName, ticks, diag));
                }
                else
                {
                    firstError ??= diag;
                }
            }

            if (candidates.Count == 0)
            {
                if (firstError != null)
                {
                    summary.isEmpty = false;
                    summary.isCorrupted = true;
                    summary.diagnostic = firstError;
                }
                return summary;
            }

            candidates.Sort((a, b) => b.ticks.CompareTo(a.ticks));
            var best = candidates[0];
            summary.isEmpty = false;
            summary.isCorrupted = false;
            summary.diagnostic = best.diagnostic;
            summary.saveFilePath = best.filePath;
            summary.saveFileName = best.fileName;
            summary.meta = BuildMetaFromSnapshot(slotIndex, best.snapshot, best.fileName, best.ticks, storedMeta, chapterResolver);
            return summary;
        }

        public static SaveSlotSummary FindMostRecentValidSlot(
            string rootDir,
            IRpgSaveJson codec,
            Func<string, string, string, ChapterResolution> chapterResolver)
        {
            var slots = ListSlots(rootDir, codec, chapterResolver);
            SaveSlotSummary best = null;
            foreach (var slot in slots)
            {
                if (slot == null || slot.isEmpty || slot.isCorrupted || slot.meta == null) continue;
                if (best == null || slot.meta.savedUtcTicks > best.meta.savedUtcTicks)
                    best = slot;
            }
            return best;
        }

        public static SaveSlotSummary DetectLegacySave(
            string rootDir,
            IRpgSaveJson codec,
            Func<string, string, string, ChapterResolution> chapterResolver)
        {
            if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir) || codec == null)
                return null;

            string fullRoot = Path.GetFullPath(rootDir);
            var candidates = new List<(RpgProgressData snapshot, string filePath, string fileName, long ticks, string diag)>();

            foreach (string fileName in KnownSaveFileNames)
            {
                string filePath = Path.Combine(fullRoot, fileName);
                if (!File.Exists(filePath) && !File.Exists(filePath + ".bak")) continue;
                var inspector = RpgSaveStore.InspectLocation(codec, filePath, DefaultProfileId);
                if (inspector.TryLoad(out var snapshot, out string diag, out string readCopy))
                {
                    long ticks = snapshot.savedUtcTicks > 0
                        ? snapshot.savedUtcTicks
                        : File.GetLastWriteTimeUtc(readCopy).Ticks;
                    candidates.Add((snapshot, filePath, fileName, ticks, diag));
                }
            }

            if (candidates.Count == 0) return null;
            candidates.Sort((a, b) => b.ticks.CompareTo(a.ticks));
            var best = candidates[0];
            return new SaveSlotSummary
            {
                slotIndex = 0,
                isEmpty = false,
                isLegacy = true,
                diagnostic = best.diag,
                slotDirectory = fullRoot,
                saveFilePath = best.filePath,
                saveFileName = best.fileName,
                meta = BuildMetaFromSnapshot(0, best.snapshot, best.fileName, best.ticks, null, chapterResolver)
            };
        }

        public static bool ImportLegacyToSlot(
            string rootDir,
            int targetSlot,
            IRpgSaveJson codec,
            Func<string, string, string, ChapterResolution> chapterResolver,
            out string reason)
        {
            reason = null;
            var legacy = DetectLegacySave(rootDir, codec, chapterResolver);
            if (legacy == null)
            {
                reason = "未发现可导入的历史本地档案。";
                return false;
            }

            string targetDir = GetSlotDirectory(rootDir, targetSlot);
            Directory.CreateDirectory(targetDir);

            int copied = 0;
            foreach (string fileName in KnownSaveFileNames)
            {
                string src = Path.Combine(Path.GetFullPath(rootDir), fileName);
                if (!File.Exists(src)) continue;
                var inspector = RpgSaveStore.InspectLocation(codec, src, DefaultProfileId);
                if (!inspector.TryLoad(out var snapshot, out _, out _)) continue;
                string dst = Path.Combine(targetDir, fileName);
                File.Copy(src, dst, true);
                if (File.Exists(src + ".bak"))
                    File.Copy(src + ".bak", dst + ".bak", true);
                copied++;
                if (fileName == legacy.saveFileName && legacy.meta != null)
                {
                    legacy.meta.slotIndex = targetSlot;
                    WriteSlotMeta(rootDir, targetSlot, codec, legacy.meta);
                }
            }

            if (copied == 0)
            {
                reason = "历史本地档案未通过格式校验，导入已取消。";
                return false;
            }
            return true;
        }

        public static bool LoadSlotSnapshot(
            string rootDir,
            int slotIndex,
            string fileName,
            IRpgSaveJson codec,
            out RpgProgressData snapshot,
            out string reason)
        {
            snapshot = null;
            if (codec == null) { reason = "缺少序列化编解码器"; return false; }
            string path = slotIndex >= 1 && slotIndex <= SlotCount
                ? GetSlotFilePath(rootDir, slotIndex, fileName)
                : Path.Combine(Path.GetFullPath(rootDir), Path.GetFileName(fileName));

            var inspector = RpgSaveStore.InspectLocation(codec, path, DefaultProfileId);
            return inspector.TryLoad(out snapshot, out reason);
        }

        public static void ClearSlotForNewGame(string rootDir, int slotIndex) => DeleteSlot(rootDir, slotIndex);

        public static void DeleteSlot(string rootDir, int slotIndex)
        {
            string slotDir = GetSlotDirectory(rootDir, slotIndex);
            if (!Directory.Exists(slotDir)) return;

            foreach (string file in Directory.GetFiles(slotDir))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".json.bak", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".json.tmp", StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(file);
                }
            }
        }

        public static bool WriteSlotMeta(string rootDir, int slotIndex, IRpgSaveJson codec, SaveSlotMetaData meta)
        {
            if (codec == null || meta == null) return false;
            if (slotIndex < 1 || slotIndex > SlotCount) return false;
            try
            {
                string slotDir = GetSlotDirectory(rootDir, slotIndex);
                Directory.CreateDirectory(slotDir);
                meta.slotIndex = slotIndex;
                string target = Path.Combine(slotDir, MetaFileName);
                string temp = target + ".tmp";
                string json = codec.Serialize(meta);
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(target)) File.Replace(temp, target, null);
                else File.Move(temp, target);
                return true;
            }
            catch
            {
                return false;
            }
        }

        static SaveSlotMetaData ReadSlotMeta(string slotDir, IRpgSaveJson codec)
        {
            string metaPath = Path.Combine(slotDir, MetaFileName);
            if (!File.Exists(metaPath)) return null;
            try
            {
                string json = File.ReadAllText(metaPath, Encoding.UTF8);
                return codec.Deserialize<SaveSlotMetaData>(json);
            }
            catch
            {
                return null;
            }
        }

        static SaveSlotMetaData BuildMetaFromSnapshot(
            int slotIndex,
            RpgProgressData snapshot,
            string fileName,
            long ticks,
            SaveSlotMetaData storedMeta,
            Func<string, string, string, ChapterResolution> chapterResolver)
        {
            var resolved = chapterResolver != null
                ? chapterResolver(snapshot.scenePath, snapshot.checkpointId, fileName)
                : new ChapterResolution("unknown", "未知章节", snapshot.scenePath, fileName, snapshot.checkpointId);

            int leafCount = 0;
            if (snapshot.items != null)
            {
                foreach (var item in snapshot.items)
                {
                    if (item != null && !string.IsNullOrEmpty(item.itemId) &&
                        item.itemId.StartsWith("leaf.", StringComparison.OrdinalIgnoreCase))
                    {
                        leafCount++;
                    }
                }
            }

            float maxHp = storedMeta != null && storedMeta.maxHealth > 0 ? storedMeta.maxHealth : 100f;
            float maxMp = storedMeta != null && storedMeta.maxMana > 0 ? storedMeta.maxMana : 100f;
            return new SaveSlotMetaData
            {
                slotIndex = slotIndex,
                chapterId = resolved.ChapterId,
                chapterDisplayName = resolved.ChapterName,
                scenePath = !string.IsNullOrEmpty(snapshot.scenePath) ? snapshot.scenePath : resolved.ScenePath,
                saveFileName = !string.IsNullOrEmpty(resolved.SaveFileName) ? resolved.SaveFileName : fileName,
                checkpointId = snapshot.checkpointId,
                checkpointDisplayName = !string.IsNullOrEmpty(resolved.CheckpointName) ? resolved.CheckpointName : snapshot.checkpointId,
                savedUtcTicks = ticks,
                health = snapshot.checkpoint != null ? snapshot.checkpoint.health : maxHp,
                maxHealth = maxHp,
                mana = snapshot.checkpoint != null ? snapshot.checkpoint.mana : maxMp,
                maxMana = maxMp,
                unlockedSkillCount = snapshot.unlockedSkillIds != null ? snapshot.unlockedSkillIds.Count : 0,
                collectedLeafCount = leafCount,
                currency = snapshot.currency
            };
        }
    }
}
