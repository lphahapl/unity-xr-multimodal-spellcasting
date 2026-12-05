using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace NarutoVR.SealCombat.Diagnostics
{
    /// <summary>
    /// High-frequency buffered JSONL writer for locomotion capture sessions.
    /// Flushes every ~30 records and on trial end / pause / destroy.
    /// </summary>
    public sealed class LocomotionCaptureLogger : IDisposable
    {
        public const string SubdirectoryName = "locomotion-capture";
        public const int DefaultFlushIntervalFrames = 30;

        StreamWriter writer;
        int unflushedCount;
        readonly int flushInterval;

        public string FilePath { get; private set; } = "";
        public string RelativePath { get; private set; } = "";
        public int WrittenCount { get; private set; }
        public string LastError { get; private set; } = "";
        public bool IsOpen => writer != null;

        public LocomotionCaptureLogger(int flushIntervalFrames = DefaultFlushIntervalFrames)
        {
            flushInterval = Math.Max(1, flushIntervalFrames);
        }

        public bool Start(string persistentDataRoot, DateTime? localNow = null)
        {
            Dispose();
            if (string.IsNullOrWhiteSpace(persistentDataRoot))
            {
                LastError = "persistentDataPath 为空";
                return false;
            }
            try
            {
                var stamp = (localNow ?? DateTime.Now).ToString("yyyyMMdd_HHmmss");
                string dir = Path.Combine(persistentDataRoot, SubdirectoryName);
                Directory.CreateDirectory(dir);
                string fileName = $"session_{stamp}.jsonl";
                string candidate = Path.Combine(dir, fileName);
                for (int suffix = 1; File.Exists(candidate) && suffix < 100; suffix++)
                {
                    fileName = $"session_{stamp}_{suffix:D2}.jsonl";
                    candidate = Path.Combine(dir, fileName);
                }
                FilePath = candidate;
                RelativePath = SubdirectoryName + "/" + fileName;
                var stream = new FileStream(FilePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                writer = new StreamWriter(stream, new UTF8Encoding(false), 16384);
                WrittenCount = 0;
                unflushedCount = 0;
                LastError = "";
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Dispose();
                return false;
            }
        }

        public bool Write(LocomotionCaptureRecord record)
        {
            if (writer == null || record == null) return false;
            try
            {
                string line = JsonUtility.ToJson(record);
                writer.WriteLine(line);
                WrittenCount++;
                unflushedCount++;
                if (unflushedCount >= flushInterval) Flush();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        public void Flush()
        {
            if (writer == null) return;
            try
            {
                writer.Flush();
                unflushedCount = 0;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
        }

        public void Dispose()
        {
            if (writer == null) return;
            try
            {
                writer.Flush();
                writer.Dispose();
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            finally
            {
                writer = null;
                unflushedCount = 0;
            }
        }
    }
}
