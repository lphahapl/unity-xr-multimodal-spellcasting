using System.IO;
using UnityEngine;

namespace NarutoVR.SealLab
{
    public static class SealRuleAB
    {
        public static bool UseV2 { get; private set; }
        public static bool LawOnly { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ReadAtStartup() => ReadDirectory(Application.persistentDataPath);

        internal static void ReadDirectory(string directory)
        {
            LawOnly = File.Exists(Path.Combine(directory, "pico-law-only.enable"));
            UseV2 = !LawOnly && File.Exists(Path.Combine(directory, "pico-rule-v2.enable"));
            Debug.Log("[PICO Seal A/B] mode=" + (LawOnly ? "C law only 421b63efa7de" : UseV2 ? "B frozen f84ff67dff70" : "A current"));
        }

#if UNITY_EDITOR
        public static void ReadForOfflineCheck(string directory) => ReadDirectory(directory);
#endif
    }
}
