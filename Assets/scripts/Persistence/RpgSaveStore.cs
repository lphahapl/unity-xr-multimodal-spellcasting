using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace NarutoVR.SealCombat.Rpg
{
    public interface IRpgSaveJson
    {
        string Serialize<T>(T value);
        T Deserialize<T>(string json);
    }

    /// <summary>按明确路径读写版本化 JSON，校验数据并保留有效备份；同一路径只允许单线程写入。</summary>
    public sealed class RpgSaveStore
    {
        internal bool HasSaveFiles => File.Exists(path) || File.Exists(path + ".bak");
        /// <summary>版本 2 使用通用物品与技能了解记录，不自动迁移旧铜叶格式。</summary>
        public const int CurrentVersion = 2;
        const int MaximumFileBytes = 1024 * 1024;
        readonly IRpgSaveJson jsonCodec;
        readonly string path, profileId;
        readonly HashSet<string> knownSkills, knownCooldownGroups;
        readonly float maxHealth, maxMana;
        readonly Func<RpgProgressData, bool> acceptsLocation;
        bool routeInspection;
        [Serializable] sealed class VersionHeader { public int version = 0; }

        /// <summary>注入保存路径、档案身份、技能/冷却白名单和资源上限，不读取具体章节规则。</summary>
        public RpgSaveStore(IRpgSaveJson jsonCodec, string path, string profileId, IEnumerable<string> knownSkills,
            float maxHealth = 100, float maxMana = 100, IEnumerable<string> knownCooldownGroups = null,
            Func<RpgProgressData, bool> acceptsLocation = null)
        {
            this.jsonCodec = jsonCodec ?? throw new ArgumentNullException(nameof(jsonCodec));
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("必须明确指定存档文件路径。", nameof(path));
            if (!RpgDataRules.ValidId(profileId)) throw new ArgumentException("档案ID无效。", nameof(profileId));
            if (knownSkills == null) throw new ArgumentNullException(nameof(knownSkills));
            if (!RpgDataRules.InRange(maxHealth, 1, RpgDataRules.MaximumStat) || !RpgDataRules.InRange(maxMana, 1, RpgDataRules.MaximumStat))
                throw new ArgumentOutOfRangeException(nameof(maxHealth));
            this.path = Path.GetFullPath(path); this.profileId = profileId;
            this.acceptsLocation = acceptsLocation;
            this.knownSkills = new HashSet<string>(knownSkills, StringComparer.Ordinal);
            this.knownCooldownGroups = knownCooldownGroups == null
                ? new HashSet<string>(this.knownSkills, StringComparer.Ordinal)
                : new HashSet<string>(knownCooldownGroups, StringComparer.Ordinal);
            foreach (string id in this.knownSkills) if (!RpgDataRules.ValidId(id)) throw new ArgumentException("技能白名单包含无效ID。");
            foreach (string id in this.knownCooldownGroups) if (!RpgDataRules.ValidId(id)) throw new ArgumentException("冷却组白名单包含无效ID。");
            this.maxHealth = maxHealth; this.maxMana = maxMana;
        }

        /// <summary>优先读取主文件，损坏时尝试有效备份；未知较新版本不回退也不覆盖。</summary>
        public bool TryLoad(out RpgProgressData progress, out string reason)
            => TryLoad(out progress, out reason, out _);

        // The destination scene owns its catalogue. Inspect portable v2 data first without applying
        // the outgoing scene's skill whitelist; the actual destination validates it again before use.
        internal static RpgSaveStore InspectLocation(IRpgSaveJson codec, string path, string profileId,
            Func<RpgProgressData, bool> acceptsLocation = null)
            => new RpgSaveStore(codec, path, profileId, Array.Empty<string>(), acceptsLocation: acceptsLocation) { routeInspection = true };

        /// <summary>返回实际通过校验的副本，兼容没有保存时间的旧档。</summary>
        public bool TryLoad(out RpgProgressData progress, out string reason, out string readPath)
        {
            progress = null; readPath = null;
            if (Read(path, out var primary, out bool future, out string primaryReason))
            { progress = primary.progress; readPath = path; reason = null; return true; }
            if (future) { reason = primaryReason; return false; }
            if (Read(path + ".bak", out var backup, out bool backupFuture, out string backupReason))
            { progress = backup.progress; readPath = path + ".bak"; reason = "主存档不可用，已从备份恢复：" + primaryReason; return true; }
            reason = backupFuture ? backupReason : "存档与备份均不可用。主文件：" + primaryReason + "；备份：" + backupReason;
            return false;
        }

        /// <summary>校验快照后写临时文件并复读，再原子替换主文件；失败保留已有文件。</summary>
        public bool TrySave(RpgProgressData progress, out string reason)
        {
            if (routeInspection) { reason = "读取归属时不允许保存"; return false; }
            string temporary = path + ".tmp";
            try
            {
                // Refuse all writes while either persisted copy belongs to a newer format.
                bool primaryValid = Read(path, out var existing, out bool future, out reason);
                if (future || DifferentProfile(existing)) return false;
                Read(path + ".bak", out var existingBackup, out future, out string backupReason);
                if (future || DifferentProfile(existingBackup)) { reason = backupReason; return false; }
                if (!Validate(progress, out reason) || !ValidateLocation(progress, out reason)) return false;
                var envelope = new SaveEnvelope { profileId = profileId, progress = progress };
                string json = jsonCodec.Serialize(envelope);
                if (Encoding.UTF8.GetByteCount(json) > MaximumFileBytes) { reason = "存档超过大小上限"; return false; }
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (!Read(temporary, out _, out _, out reason) || File.ReadAllText(temporary, Encoding.UTF8) != json)
                { reason = "临时存档复读校验失败：" + reason; return false; }
                if (File.Exists(path))
                {
                    // File.Replace is atomic on the target filesystem. If unsupported, fail without deleting the old file.
                    // A corrupt primary must never overwrite the last known-good .bak.
                    File.Replace(temporary, path, primaryValid ? path + ".bak" : null);
                }
                else File.Move(temporary, path);
                reason = null;
                return true;
            }
            catch (Exception ex)
            { reason = "保存失败，保留原存档与备份：" + ex.GetType().Name + "：" + ex.Message; return false; }
        }

        /// <summary>检查格式层的标识、白名单、重复项和数值范围；模块专属关系由会话另行验证。</summary>
        public bool Validate(RpgProgressData progress, out string reason) => Validate(progress, false, out reason);

        const string LegacyLeft = "shield.left", HengWard = "buff.zi";
        bool IsLegacySkill(string id) =>
            (id == LegacyLeft && knownSkills.Contains(HengWard)) ||
            (id == RetiredWard && knownSkills.Contains(VoiceWard));

        const string RetiredWard = "buff.hidden", VoiceWard = "buff.voice", RetiredWardGroup = "shield.hidden";

        bool Validate(RpgProgressData progress, bool readOldWard, out string reason)
        {
            reason = "进度字段缺失或超出合法范围";
            if (progress == null || progress.currency < 0 || progress.currency > RpgDataRules.MaximumCurrency ||
                !ValidIds(progress.discoveredSkillIds, knownSkills, readOldWard) || !ValidIds(progress.unlockedSkillIds, knownSkills, readOldWard) || !ValidIds(progress.completedStageIds, null) ||
                (progress.completedFlowIds != null && !ValidIds(progress.completedFlowIds, null)) ||
                !ValidIds(progress.claimedRewardIds, null) ||
                (!string.IsNullOrEmpty(progress.checkpointId) && !RpgDataRules.ValidId(progress.checkpointId)) ||
                progress.skillLevels == null || progress.skillLevels.Count > RpgDataRules.MaximumEntries) return false;
            if (progress.items == null || progress.items.Count > RpgDataRules.MaximumEntries) return false;
            var items = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in progress.items)
                if (item == null || !RpgDataRules.ValidId(item.itemId) || !items.Add(item.itemId)) return false;
            var levels = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in progress.skillLevels)
                if (item == null || !RpgDataRules.ValidId(item.skillId) || !(knownSkills.Contains(item.skillId) || (readOldWard && IsLegacySkill(item.skillId))) ||
                    !progress.unlockedSkillIds.Contains(item.skillId) || !levels.Add(item.skillId) ||
                    item.level < 0 || item.level > RpgDataRules.MaximumSkillLevel) return false;
            if (!RpgSaveMapper.ValidateCheckpoint(progress.checkpoint, maxHealth, maxMana, out reason)) return false;
            foreach (var cd in progress.checkpoint.cooldowns)
                if (!knownCooldownGroups.Contains(cd.group) && !(readOldWard && cd.group == RetiredWardGroup)) { reason = "存档包含未知冷却组：" + cd.group; return false; }
            reason = null; return true;
        }

        bool ValidIds(List<string> ids, HashSet<string> whitelist, bool readOldWard = false)
        {
            if (ids == null || ids.Count > RpgDataRules.MaximumEntries) return false;
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in ids)
                if (!RpgDataRules.ValidId(id) || !unique.Add(id) || (whitelist != null && !whitelist.Contains(id) && !(readOldWard && IsLegacySkill(id)))) return false;
            return true;
        }

        bool DifferentProfile(SaveEnvelope envelope) => envelope != null &&
            RpgDataRules.ValidId(envelope.profileId) && envelope.profileId != profileId;

        bool ValidateLocation(RpgProgressData progress, out string reason)
        {
            if (progress != null && (acceptsLocation == null || acceptsLocation(progress)))
            { reason = null; return true; }
            reason = "检查点的所属场景与存档槽不符";
            return false;
        }

        bool Read(string file, out SaveEnvelope envelope, out bool future, out string reason)
        {
            envelope = null; future = false;
            try
            {
                if (!File.Exists(file)) { reason = "文件不存在"; return false; }
                if (new FileInfo(file).Length > MaximumFileBytes) { reason = "文件超过大小上限"; return false; }
                string json = File.ReadAllText(file, Encoding.UTF8);
                // 独立头部不使用 DTO 的默认版本，避免缺失 version 的文件被当成当前格式。
                var header = jsonCodec.Deserialize<VersionHeader>(json);
                if (header == null) { reason = "缺少存档版本"; return false; }
                if (header.version > CurrentVersion)
                { future = true; reason = "存档版本较新（" + header.version + "），请升级游戏；禁止覆盖"; return false; }
                if (header.version != CurrentVersion) { reason = "不支持的存档版本：" + header.version; return false; }
                envelope = jsonCodec.Deserialize<SaveEnvelope>(json);
                if (envelope == null) { reason = "JSON内容为空或无效"; return false; }
                if (envelope.profileId != profileId) { reason = "存档档案ID不匹配"; return false; }
                if (envelope.progress != null && envelope.progress.completedFlowIds == null)
                    envelope.progress.completedFlowIds = new List<string>();
                if (!ValidateLocation(envelope.progress, out reason)) return false;
                if (routeInspection)
                {
                    var data = envelope.progress;
                    if (data?.discoveredSkillIds == null || data.unlockedSkillIds == null || data.checkpoint?.cooldowns == null)
                    { reason = "进度缺少技能或检查点"; return false; }
                    var shape = new RpgSaveStore(jsonCodec, path, profileId,
                        data.discoveredSkillIds.Concat(data.unlockedSkillIds), RpgDataRules.MaximumStat,
                        RpgDataRules.MaximumStat, data.checkpoint.cooldowns.Select(cd => cd?.group));
                    return shape.Validate(data, out reason);
                }
                return ValidateLoadedProgress(envelope.progress, out reason);
            }
            catch (Exception ex)
            { reason = "读取或校验失败：" + ex.GetType().Name; return false; }
        }

        internal bool ValidateLoadedProgress(RpgProgressData progress, out string reason)
        {
            if (Validate(progress, out reason)) return true;
            // Clamp finite over-cap health left by earlier test definitions so existing player saves still load.
            if (progress?.checkpoint != null &&
                RpgDataRules.InRange(progress.checkpoint.health, maxHealth, RpgDataRules.MaximumStat) &&
                progress.checkpoint.health > maxHealth)
            {
                progress.checkpoint.health = maxHealth;
                if (Validate(progress, out reason)) return true;
            }
            if (!Validate(progress, true, out reason)) return false;
            if (!knownSkills.Contains(LegacyLeft) && knownSkills.Contains(HengWard))
                MergeWard(progress, LegacyLeft, HengWard);
            if (!knownSkills.Contains(VoiceWard) || knownSkills.Contains(RetiredWard))
                return Validate(progress, out reason);
            MergeWard(progress, RetiredWard, VoiceWard);
            var oldTimer = progress.checkpoint.cooldowns.Find(c => c.group == RetiredWardGroup);
            if (oldTimer != null)
            {
                var current = progress.checkpoint.cooldowns.Find(c => c.group == "shield");
                if (current == null) oldTimer.group = "shield";
                else { current.remainingSeconds = Math.Max(current.remainingSeconds, oldTimer.remainingSeconds); progress.checkpoint.cooldowns.Remove(oldTimer); }
            }
            return Validate(progress, out reason);
        }

        static void MergeWard(RpgProgressData progress, string oldId, string newId)
        {
            void Replace(List<string> skills)
            {
                if (skills.Remove(oldId) && !skills.Contains(newId)) skills.Add(newId);
            }
            Replace(progress.discoveredSkillIds);
            Replace(progress.unlockedSkillIds);
            var oldLevel = progress.skillLevels.Find(s => s.skillId == oldId);
            if (oldLevel == null) return;
            var current = progress.skillLevels.Find(s => s.skillId == newId);
            if (current == null) oldLevel.skillId = newId;
            else { current.level = Math.Max(current.level, oldLevel.level); progress.skillLevels.Remove(oldLevel); }
        }
    }
}
