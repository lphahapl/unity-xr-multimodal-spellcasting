using System;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 统一系统设置服务：
    /// 1. 原样兼容既有 5 个 PlayerPrefs 键（保证旧回归与准望匣一致性）；
    /// 2. 管理音画分轨、字幕与 VR 舒适校准项并实时广播生效。
    /// </summary>
    public static class GameSettingsService
    {
        // 与既有系统完全一致的 5 个偏好键
        public const string ExplorationKey = "NarutoVR.ExplorationMovement";
        public const string CombatKey = "NarutoVR.CombatMovement";
        public const string AimAssistKey = "NarutoVR.SkillAim.AssistEnabled";
        public const string RightHandStatusKey = "NarutoVR.SkillStatus.RightHandEnabled";
        public const string SealHintsKey = "NarutoVR.SealHints.Enabled";

        // 新增统一设置键
        public const string MasterVolumeKey = "NarutoVR.Settings.MasterVolume";
        public const string MusicVolumeKey = "NarutoVR.Settings.MusicVolume";
        public const string SfxVolumeKey = "NarutoVR.Settings.SfxVolume";
        public const string VoiceVolumeKey = "NarutoVR.Settings.VoiceVolume";
        public const string SubtitlesEnabledKey = "NarutoVR.Settings.SubtitlesEnabled";
        public const string SubtitleLargeFontKey = "NarutoVR.Settings.SubtitleLargeFont";
        public const string HitVignetteKey = "NarutoVR.Settings.HitVignette";
        public const string HeightOffsetKey = "NarutoVR.Settings.HeightOffset";
        public const string VistaTurnSensitivityKey = "NarutoVR.Settings.VistaTurnSensitivity";
        public const string VoiceCastKey = "NarutoVR.Settings.VoiceCastEnabled";

        static GameSettingsData _current;
        static bool _loaded;

        public static event Action<GameSettingsData> Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _current = null;
            _loaded = false;
            Changed = null;
        }

        public static GameSettingsData Current
        {
            get
            {
                if (!_loaded || _current == null) Load();
                return _current;
            }
        }

        public static float MusicGain => Mathf.Clamp01(Current.musicVolume);
        public static float SfxGain => Mathf.Clamp01(Current.sfxVolume);
        public static float VoiceGain => Mathf.Clamp01(Current.voiceVolume);
        public static float VistaTurnSensitivity => Mathf.Clamp(Current.vistaTurnSensitivity, 0.20f, 1.50f);

        public static GameSettingsData Load()
        {
            _current = new GameSettingsData
            {
                explorationMode = PlayerPrefs.GetInt(ExplorationKey, 0),
                combatMode = PlayerPrefs.GetInt(CombatKey, 0),
                aimAssistEnabled = PlayerPrefs.GetInt(AimAssistKey, 1) != 0,
                rightHandStatusEnabled = PlayerPrefs.GetInt(RightHandStatusKey, 1) != 0,
                sealHintsEnabled = PlayerPrefs.GetInt(SealHintsKey, 1) != 0,

                masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, 1f)),
                musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, 0.8f)),
                sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumeKey, 1f)),
                voiceVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(VoiceVolumeKey, 1f)),
                subtitlesEnabled = PlayerPrefs.GetInt(SubtitlesEnabledKey, 1) != 0,
                subtitleLargeFont = PlayerPrefs.GetInt(SubtitleLargeFontKey, 0) != 0,
                hitVignetteEnabled = PlayerPrefs.GetInt(HitVignetteKey, 1) != 0,
                heightOffsetMeters = Mathf.Clamp(PlayerPrefs.GetFloat(HeightOffsetKey, 0f), -0.30f, 0.30f),
                vistaTurnSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(VistaTurnSensitivityKey, 0.60f), 0.20f, 1.50f),
                voiceCastEnabled = PlayerPrefs.GetInt(VoiceCastKey, 1) != 0
            };
            _loaded = true;
            return _current;
        }

        public static void UpdateAndSave(Action<GameSettingsData> mutator)
        {
            var data = Current;
            mutator?.Invoke(data);
            Clamp(data);
            SaveToPrefs(data);
            ApplyToRuntime(data);
            Changed?.Invoke(data);
        }

        public static void ResetToDefaults()
        {
            _current = GameSettingsData.CreateDefault();
            _loaded = true;
            SaveToPrefs(_current);
            ApplyToRuntime(_current);
            Changed?.Invoke(_current);
        }

        public static void ApplyCurrentToRuntime() => ApplyToRuntime(Current);

        static void Clamp(GameSettingsData d)
        {
            d.explorationMode = Mathf.Clamp(d.explorationMode, 0, 2);
            d.combatMode = Mathf.Clamp(d.combatMode, 0, 1);
            d.masterVolume = Mathf.Clamp01(d.masterVolume);
            d.musicVolume = Mathf.Clamp01(d.musicVolume);
            d.sfxVolume = Mathf.Clamp01(d.sfxVolume);
            d.voiceVolume = Mathf.Clamp01(d.voiceVolume);
            d.heightOffsetMeters = Mathf.Clamp(d.heightOffsetMeters, -0.30f, 0.30f);
            d.vistaTurnSensitivity = Mathf.Clamp(d.vistaTurnSensitivity, 0.20f, 1.50f);
        }

        static void SaveToPrefs(GameSettingsData d)
        {
            PlayerPrefs.SetInt(ExplorationKey, d.explorationMode);
            PlayerPrefs.SetInt(CombatKey, d.combatMode);
            PlayerPrefs.SetInt(AimAssistKey, d.aimAssistEnabled ? 1 : 0);
            PlayerPrefs.SetInt(RightHandStatusKey, d.rightHandStatusEnabled ? 1 : 0);
            PlayerPrefs.SetInt(SealHintsKey, d.sealHintsEnabled ? 1 : 0);

            PlayerPrefs.SetFloat(MasterVolumeKey, d.masterVolume);
            PlayerPrefs.SetFloat(MusicVolumeKey, d.musicVolume);
            PlayerPrefs.SetFloat(SfxVolumeKey, d.sfxVolume);
            PlayerPrefs.SetFloat(VoiceVolumeKey, d.voiceVolume);
            PlayerPrefs.SetInt(SubtitlesEnabledKey, d.subtitlesEnabled ? 1 : 0);
            PlayerPrefs.SetInt(SubtitleLargeFontKey, d.subtitleLargeFont ? 1 : 0);
            PlayerPrefs.SetInt(HitVignetteKey, d.hitVignetteEnabled ? 1 : 0);
            PlayerPrefs.SetFloat(HeightOffsetKey, d.heightOffsetMeters);
            PlayerPrefs.SetFloat(VistaTurnSensitivityKey, d.vistaTurnSensitivity);
            PlayerPrefs.SetInt(VoiceCastKey, d.voiceCastEnabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        static void ApplyToRuntime(GameSettingsData d)
        {
            AudioListener.volume = d.masterVolume;
            SkillAimProfile.AssistEnabled = d.aimAssistEnabled;

            if (!Application.isPlaying) return;

            var players = UnityEngine.Object.FindObjectsByType<LinearRpgController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                var rpg = players[i];
                if (!rpg) continue;

                if (rpg.locomotion)
                {
                    if (Enum.IsDefined(typeof(ExplorationMovement), d.explorationMode))
                        rpg.locomotion.SetExplorationMode((ExplorationMovement)d.explorationMode);
                    if (Enum.IsDefined(typeof(CombatMovement), d.combatMode))
                        rpg.locomotion.SetCombatMode((CombatMovement)d.combatMode);
                    rpg.locomotion.SetUserHeightOffset(d.heightOffsetMeters);
                }
                if (rpg.wristMenu)
                    rpg.wristMenu.SetRightHandStatusEnabled(d.rightHandStatusEnabled);
                if (rpg.skills)
                    rpg.skills.SetSealHintsEnabled(d.sealHintsEnabled);
            }
        }
    }
}
