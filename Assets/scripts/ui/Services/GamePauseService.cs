using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.TimeScale;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 局内局部时间暂停服务：
    /// 严禁修改全局 Time.timeScale = 0！
    /// 通过 TimeManager.SystemPause (100) 局部冻结敌人/投射物/机关，
    /// 并协调 LinearRpgController.SetMenuPaused 与 NarrationController.SetMenuPaused。
    /// </summary>
    public static class GamePauseService
    {
        static readonly HashSet<object> _tokens = new();
        static readonly object _timeScaleSource = new();
        static Scene _pausedScene;

        public static bool IsMenuPaused => _tokens.Count > 0;
        public static event Action<bool> PauseChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _tokens.Clear();
            _pausedScene = default;
            PauseChanged = null;
        }

        public static void AcquirePause(object token, Scene targetScene)
        {
            if (token == null) return;
            bool wasPaused = IsMenuPaused;
            if (!_tokens.Add(token)) return;
            if (wasPaused) return;

            _pausedScene = targetScene.IsValid() ? targetScene : SceneManager.GetActiveScene();
            ApplyPauseState(true);
        }

        public static void ReleasePause(object token)
        {
            if (token == null || !_tokens.Remove(token)) return;
            if (_tokens.Count > 0) return;
            ApplyPauseState(false);
        }

        public static void ReleaseAllForTransition()
        {
            bool wasPaused = IsMenuPaused;
            _tokens.Clear();
            if (wasPaused) ApplyPauseState(false);
        }

        static void ApplyPauseState(bool paused)
        {
            if (paused)
            {
                if (_pausedScene.IsValid() && TimeManager.Instance != null)
                {
                    TimeManager.Instance.PushRequest(
                        _pausedScene,
                        _timeScaleSource,
                        TimeScaleTargetMask.AllExceptPlayer,
                        TimeScaleCategory.SystemPause,
                        0f,
                        -1f,
                        TimeScalePreemptionPolicy.ForceOverride);
                }
            }
            else
            {
                if (TimeManager.HasInstance)
                    TimeManager.Instance.CancelRequest(_timeScaleSource);
            }

            if (Application.isPlaying)
            {
                var rpgs = UnityEngine.Object.FindObjectsByType<LinearRpgController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < rpgs.Length; i++)
                {
                    if (rpgs[i]) rpgs[i].SetMenuPaused(paused);
                }

                var narrations = UnityEngine.Object.FindObjectsByType<NarrationController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < narrations.Length; i++)
                {
                    if (narrations[i]) narrations[i].SetMenuPaused(paused);
                }
            }

            PauseChanged?.Invoke(paused);
        }
    }
}
