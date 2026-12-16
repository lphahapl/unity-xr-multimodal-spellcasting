using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 《考工律度》统一 UI 管理器（基于 Campus_Monopoly UIManager 本地化改造）。
    /// 保留原有 Register / Unregister / Get&lt;T&gt; / IsOpen&lt;T&gt; / RefreshAll 契约，
    /// 扩展 VR 面板栈路由、动态层级深度分配、模态焦点隔离、世界局部暂停令牌联动及裸手腕部射线/桌面键鼠输入分发。
    /// 不依赖手柄 Menu 键（纯裸手项目）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIManager : MonoBehaviour
    {
        public static UIManager Instance => _instance;
        public static bool HasInstance => _instance != null;
        private static UIManager _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _instance = null;

        readonly Dictionary<Type, UIBase> _panels = new();
        readonly List<UIBase> _menuStack = new();
        readonly KaogongUIPointerInteractor _interactor = new();

        KaogongUIAudioBank _audioBank;
        AudioSource _cueAudio;
        AudioClip _acceptedClip, _rejectedClip, _hoverFallbackClip;
        bool _pauseAcquired;
        bool _subscribedSceneEvent;
        int _lastHandStepFrame = -10;
        double _lastHandValidAt = double.NegativeInfinity;
        double _inputGuardUntil = double.NegativeInfinity;
        double _nextHoverCueAt = double.NegativeInfinity;

        public bool HasBlockingMenuOpen => _menuStack.Count > 0;
        public UIBase TopPanel => _menuStack.Count > 0 ? _menuStack[_menuStack.Count - 1] : null;
        public KaogongUIPointerInteractor Interactor => _interactor;

        internal void BindForEditModeTest()
        {
            _instance = this;
            CollectAll();
        }

        internal void ReleaseForEditModeTest()
        {
            CloseAllMenus();
            _interactor.Dispose();
            if (_instance == this) _instance = null;
        }

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Debug.LogError("[UIManager] 场景里有多个 UIManager，只保留一个", this);
                Destroy(gameObject);
                return;
            }
            _instance = this;
            CollectAll();
            EnsureAudio();
            _interactor.EnsureVisuals(transform);

            if (!_subscribedSceneEvent)
            {
                SceneManager.activeSceneChanged += OnActiveSceneChanged;
                _subscribedSceneEvent = true;
            }
        }

        void OnDestroy()
        {
            if (_subscribedSceneEvent)
            {
                SceneManager.activeSceneChanged -= OnActiveSceneChanged;
                _subscribedSceneEvent = false;
            }
            ReleasePauseIfHeld();
            _interactor.Dispose();
            if (_acceptedClip) Destroy(_acceptedClip);
            if (_rejectedClip) Destroy(_rejectedClip);
            if (_hoverFallbackClip) Destroy(_hoverFallbackClip);
            if (_instance == this) _instance = null;
        }

        void Update()
        {
            if (!Application.isPlaying) return;
            float dt = Time.unscaledDeltaTime;

            for (int i = _menuStack.Count - 1; i >= 0; i--)
            {
                var panel = _menuStack[i];
                if (!panel || !panel.IsOpen)
                {
                    _menuStack.RemoveAt(i);
                    continue;
                }
                panel.TickUI(dt);
            }

            // 仅桌面调试：ESC 键关闭当前栈顶或切出局内暂停；绝不使用手柄 Menu 键。
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (_menuStack.Count > 0) Back();
                else if (CanOpenGameplayPause()) OpenPauseMenu();
            }

            // 仅当超两帧未收到 LateUpdate 裸手步进且最近 0.25s 无有效追踪手部时，走独立桌面鼠标通道；
            // 绝不再向 _interactor.Step 传 default 观测，避免帧间误清空手部捏合状态！
            double now = Time.realtimeSinceStartupAsDouble;
            if (_menuStack.Count > 0 &&
                Time.frameCount - _lastHandStepFrame > 1 &&
                now - _lastHandValidAt > 0.25)
            {
                _interactor.StepDesktopMouseOnly(TopPanel, now >= _inputGuardUntil);
            }
        }

        public void StepHandInput(PlayerHandObservation hand, double now, Transform ignoreRigRoot = null)
        {
            _lastHandStepFrame = Time.frameCount;
            if (hand.rightValid) _lastHandValidAt = now;

            if (_menuStack.Count == 0)
            {
                _interactor.Reset();
                return;
            }
            _interactor.Step(TopPanel, hand, now, ignoreRigRoot, now >= _inputGuardUntil);
        }

        public void CollectAll()
        {
            var all = FindObjectsByType<UIBase>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var ui in all) Register(ui);
        }

        public void Register(UIBase ui)
        {
            if (ui == null) return;
            Type t = ui.GetType();
            if (_panels.TryGetValue(t, out var old) && old != null && old != ui)
                Debug.LogError($"[UIManager] {t.Name} 注册了两次，后来的覆盖先前的", ui);
            _panels[t] = ui;
        }

        public void Unregister(UIBase ui)
        {
            if (ui == null) return;
            Type t = ui.GetType();
            if (_panels.TryGetValue(t, out var cur) && cur == ui)
                _panels.Remove(t);
            _menuStack.Remove(ui);
            SyncFocusAndPause();
        }

        public T Get<T>() where T : UIBase
        {
            if (_panels.TryGetValue(typeof(T), out var ui) && ui != null) return ui as T;
            Debug.LogWarning($"[UIManager] 没找到 {typeof(T).Name}，检查它是否挂在场景里");
            return null;
        }

        public bool IsOpen<T>() where T : UIBase
        {
            if (!_panels.TryGetValue(typeof(T), out var ui) || ui == null) return false;
            return ui.IsOpen;
        }

        /// <summary>把所有注册过的界面挨个重画一遍，用来做开局初始化。幂等，随时可以再调。</summary>
        public void RefreshAll()
        {
            foreach (var ui in _panels.Values)
            {
                if (ui == null) continue;
                ui.Refresh();
            }
        }

        public T Open<T>(object args = null) where T : UIBase
        {
            var panel = Get<T>();
            if (!panel) return null;
            Open(panel, args);
            return panel;
        }

        public void Open(UIBase panel, object args = null)
        {
            if (!panel) return;
            if (panel.Layer < UILayer.SystemMenu)
            {
                panel.Show(args);
                return;
            }

            bool wasAlreadyTop = TopPanel == panel && panel.IsOpen;
            _menuStack.Remove(panel);
            _menuStack.Add(panel);
            PlacePanelForOpen(panel, _menuStack.Count - 1);
            panel.Show(args);
            SyncFocusAndPause();
            _inputGuardUntil = Time.realtimeSinceStartupAsDouble + 0.15;
            if (!wasAlreadyTop) PlayOpenCue();
        }

        public void Close<T>() where T : UIBase
        {
            if (_panels.TryGetValue(typeof(T), out var panel) && panel)
                Close(panel);
        }

        public void Close(UIBase panel)
        {
            if (!panel) return;
            _menuStack.Remove(panel);
            panel.Hide();
            SyncFocusAndPause();
            _inputGuardUntil = Time.realtimeSinceStartupAsDouble + 0.15;
        }

        public void Back()
        {
            var top = TopPanel;
            if (!top) return;
            top.RequestBack();
        }

        public void RecenterTopPanel()
        {
            var top = TopPanel;
            if (!top) return;
            int idx = Mathf.Max(0, _menuStack.Count - 1);
            PlacePanelForOpen(top, idx);
        }

        public void CloseAllMenus()
        {
            for (int i = _menuStack.Count - 1; i >= 0; i--)
            {
                var panel = _menuStack[i];
                if (panel && panel.IsOpen) panel.Hide();
            }
            _menuStack.Clear();
            _interactor.Reset();
            SyncFocusAndPause();
        }

        public void CloseAllForSceneChange()
        {
            for (int i = _menuStack.Count - 1; i >= 0; i--)
            {
                var panel = _menuStack[i];
                if (panel && panel.CloseOnSceneChange && panel.IsOpen)
                {
                    panel.Hide();
                    _menuStack.RemoveAt(i);
                }
            }
            _interactor.Reset();
            SyncFocusAndPause();
        }

        public void Confirm(ConfirmDialogArgs args, Action<bool> onResult)
        {
            var modal = FindFirstModal<bool>();
            if (modal != null)
                modal.OpenModal(args, onResult);
            else
                onResult?.Invoke(false);
        }

        public bool OpenPauseMenu()
        {
            var pausePanel = FindPanelByLayer(UILayer.SystemMenu, mustPauseWorld: true);
            if (!pausePanel) return false;
            Open(pausePanel);
            return true;
        }

        public bool OpenSettingsFromGameplay()
        {
            foreach (var ui in _panels.Values)
            {
                if (ui && ui.GetType().Name == "SettingsPanel")
                {
                    Open(ui, true);
                    return true;
                }
            }
            return false;
        }

        UIModalBase<T> FindFirstModal<T>()
        {
            foreach (var ui in _panels.Values)
            {
                if (ui is UIModalBase<T> modal) return modal;
            }
            return null;
        }

        UIBase FindPanelByLayer(UILayer layer, bool mustPauseWorld)
        {
            foreach (var ui in _panels.Values)
            {
                if (ui && ui.Layer == layer && (!mustPauseWorld || ui.PausesWorld))
                    return ui;
            }
            return null;
        }

        bool CanOpenGameplayPause() => LinearRpgController.ActiveInstance != null || FindFirstObjectByType<LinearRpgController>() != null;

        void PlacePanelForOpen(UIBase panel, int stackIndex)
        {
            var cam = Camera.main;
            if (!cam) return;

            if (panel.AnchorMode == UIAnchorMode.WorldPinned || panel.AnchorMode == UIAnchorMode.FrontOfHead)
            {
                bool inGameplay = LinearRpgController.ActiveInstance != null || FindFirstObjectByType<LinearRpgController>() != null;
                float dist;
                float lower;
                if (panel.Layer == UILayer.ModalDialog)
                {
                    dist = inGameplay ? 0.78f : 1.14f;
                    lower = 0.04f;
                }
                else
                {
                    dist = (inGameplay ? 0.92f : 1.32f) - Mathf.Min(stackIndex, 3) * 0.03f;
                    lower = 0.10f;
                }
                panel.EnsureBuilt();
                panel.PlaceInFrontOfHead(cam.transform, dist, lower);
            }
        }

        void SyncFocusAndPause()
        {
            bool blocked = false;
            bool occludedBySystemMenu = false;
            bool needPause = false;
            for (int i = _menuStack.Count - 1; i >= 0; i--)
            {
                var panel = _menuStack[i];
                if (!panel || !panel.IsOpen) continue;
                panel.SetSortingOrder((int)panel.Layer * 10 + i * 4);
                panel.SetFocus(!blocked);
                panel.SetStackHidden(occludedBySystemMenu);
                if (panel.BlocksLowerLayers)
                {
                    blocked = true;
                    if (panel.Layer == UILayer.SystemMenu)
                        occludedBySystemMenu = true;
                }
                if (panel.PausesWorld) needPause = true;
            }

            if (needPause && !_pauseAcquired)
            {
                _pauseAcquired = true;
                GamePauseService.AcquirePause(this, gameObject.scene);
            }
            else if (!needPause && _pauseAcquired)
            {
                ReleasePauseIfHeld();
            }

            if (_menuStack.Count == 0)
                _interactor.Reset();
        }

        void ReleasePauseIfHeld()
        {
            if (!_pauseAcquired) return;
            _pauseAcquired = false;
            GamePauseService.ReleasePause(this);
        }

        void OnActiveSceneChanged(Scene _, Scene __) => CloseAllForSceneChange();

        // 设置、存档和确认框覆盖主菜单时，主菜单仍在栈内。游戏内同名面板沿用原声。
        internal bool UsesMainMenuCues => IsOpen<MainMenuPanel>();
        int _lastMenuClickFrame = -1;

        public void PlayCue(bool accepted)
        {
            if (!Application.isPlaying) return;
            EnsureAudio();
            if (!_cueAudio) return;
            if (UsesMainMenuCues)
            {
                // 激活按钮和它的回调可能在同一帧请求反馈。复用一条声道，快点时不堆叠尾音。
                if (_lastMenuClickFrame == Time.frameCount) return;
                var click = _audioBank && _audioBank.confirmClip ? _audioBank.confirmClip : _acceptedClip;
                if (!click) return;
                _lastMenuClickFrame = Time.frameCount;
                _cueAudio.volume = 0.22f * GameSettingsService.SfxGain;
                _cueAudio.clip = click;
                _cueAudio.Play();
                return;
            }
            var clip = accepted
                ? (_audioBank && _audioBank.confirmClip ? _audioBank.confirmClip : _acceptedClip)
                : (_audioBank && _audioBank.backClip ? _audioBank.backClip : _rejectedClip);
            if (!clip) return;
            _cueAudio.volume = 0.28f * GameSettingsService.SfxGain;
            _cueAudio.PlayOneShot(clip);
        }

        public void PlayOpenCue()
        {
            if (!Application.isPlaying || UsesMainMenuCues) return;
            EnsureAudio();
            if (!_cueAudio) return;
            var clip = _audioBank && _audioBank.openClip ? _audioBank.openClip : _acceptedClip;
            if (!clip) return;
            _cueAudio.volume = 0.26f * GameSettingsService.SfxGain;
            _cueAudio.PlayOneShot(clip);
        }

        public void PlayHoverCue()
        {
            if (!Application.isPlaying || UsesMainMenuCues) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < _nextHoverCueAt) return;
            _nextHoverCueAt = now + 0.09;

            EnsureAudio();
            if (!_cueAudio) return;
            var clip = _audioBank && _audioBank.hoverClip ? _audioBank.hoverClip : _hoverFallbackClip;
            if (!clip) return;
            _cueAudio.volume = 0.12f * GameSettingsService.SfxGain;
            _cueAudio.PlayOneShot(clip);
        }

        void EnsureAudio()
        {
            if (!_audioBank)
                _audioBank = Resources.Load<KaogongUIAudioBank>("KaogongUI/KaogongUIAudioBank");

            if (_cueAudio || !Application.isPlaying) return;
            _cueAudio = gameObject.AddComponent<AudioSource>();
            _cueAudio.playOnAwake = false;
            _cueAudio.loop = false;
            _cueAudio.spatialBlend = 0f;
            _acceptedClip = CreateTone("UI确认音", true);
            _rejectedClip = CreateTone("UI返回音", false);
            _hoverFallbackClip = CreateHoverTone("UI悬停轻响");
        }

        static AudioClip CreateTone(string name, bool accepted)
        {
            const int sampleRate = 24000;
            float duration = accepted ? 0.10f : 0.08f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[count];
            float f0 = accepted ? 640f : 310f;
            float f1 = accepted ? 860f : 230f;
            float slope = (f1 - f0) / duration;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float phase = 2f * Mathf.PI * (f0 * t + 0.5f * slope * t * t);
                float env = Mathf.Clamp01(t / 0.008f) * Mathf.Pow(Mathf.Clamp01((duration - t) / duration), 2f);
                samples[i] = env * Mathf.Sin(phase) * 0.45f;
            }
            var clip = AudioClip.Create(name, count, 1, sampleRate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(samples, 0);
            return clip;
        }

        static AudioClip CreateHoverTone(string name)
        {
            const int sampleRate = 24000;
            const float duration = 0.045f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Clamp01(t / 0.004f) * Mathf.Pow(Mathf.Clamp01((duration - t) / duration), 2.5f);
                samples[i] = env * Mathf.Sin(2f * Mathf.PI * 980f * t) * 0.25f;
            }
            var clip = AudioClip.Create(name, count, 1, sampleRate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
