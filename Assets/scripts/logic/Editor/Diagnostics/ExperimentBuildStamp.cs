using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>构建前记录工作树指纹；不把git HEAD冒充未提交源码的版本。真包还以buildGUID及APK哈希确认。</summary>
    public sealed class ExperimentBuildStamp : IPreprocessBuildWithReport
    {
        [Serializable] sealed class Stamp
        {
            public string utc, commit, sourceSha256, meaning = "pre-build working-tree fingerprint; not proof of headset execution";
            public int files;
        }
        public int callbackOrder => -1000;
        public void OnPreprocessBuild(BuildReport report) => Generate();
        [MenuItem("NarutoVR/诊断/更新实验版本指纹")]
        public static void Generate()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            // 该实验实现仅部署在PICO分支；不向其他项目写入。
            if (!string.Equals(new DirectoryInfo(root).Name, "NarutoVR-PICO", StringComparison.OrdinalIgnoreCase)) return;
            var stamp = new Stamp { utc = DateTime.UtcNow.ToString("O"), commit = Commit(root) };
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (string folder in new[] { "Assets/scripts", "Assets/ScriptableObjects", "Assets/Scene", "ProjectSettings", "Packages" })
            {
                string source = Path.Combine(root, folder);
                if (!Directory.Exists(source)) continue;
                foreach (string path in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
                {
                    if (new FileInfo(path).Length > 32L * 1024 * 1024) continue;
                    byte[] name = Encoding.UTF8.GetBytes(path.Substring(root.Length + 1).Replace('\\', '/') + "\0");
                    hash.AppendData(name);
                    using var sha = SHA256.Create(); using var file = File.OpenRead(path);
                    hash.AppendData(sha.ComputeHash(file)); stamp.files++;
                }
            }
            stamp.sourceSha256 = BitConverter.ToString(hash.GetHashAndReset()).Replace("-", "").ToLowerInvariant();
            const string asset = "Assets/Resources/ExperimentBuildStamp.txt";
            string destination = Path.Combine(root, asset);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.WriteAllText(destination, JsonUtility.ToJson(stamp, true), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
        }
        static string Commit(string root)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo("git", "rev-parse HEAD")
                { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
                if (!process.WaitForExit(3000)) { process.Kill(); return "unknown: git timed out"; }
                return process.ExitCode == 0 ? process.StandardOutput.ReadToEnd().Trim() : "unknown: not a git checkout";
            }
            catch { return "unknown: git unavailable"; }
        }
    }
}
