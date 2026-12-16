using NarutoVR.SceneArt;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 独立主菜单场景控制器：应用系统设置、注册加载蒙版、打开 MainMenuPanel（非对称偏左构图以留出右侧天仪景深），
    /// 并驱动“人定而景动”的墨家微动氛围（同心规仪、星壳天仪、松枝悬帷、豆灯暖火、存档光氛联动与全景氛围音）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenuController : MonoBehaviour
    {
        [Header("核心界面与过渡")]
        [SerializeField] SceneLoadingOverlay loadingOverlayPrefab;
        [SerializeField, Range(-35f, 35f)] float initialMenuYawOffsetDeg = -13f;
        [SerializeField, Range(0.8f, 2.2f)] float initialMenuDistance = 1.38f;
        [SerializeField] float initialMenuLowerMeters = 0.08f;

        [Header("天仪机关微动")]
        [SerializeField] Transform astrolabeOuterRing;
        [SerializeField] Transform astrolabeInnerRing;
        [SerializeField] Transform starShellCore;

        [Header("风曳与灯火微动")]
        [SerializeField] Transform[] swayTargets;
        [SerializeField] Light lampLight;
        [SerializeField] Transform lampFlame;
        [SerializeField] float baseLampIntensity = 1.95f;

        [Header("光氛与背景声景")]
        [SerializeField] Light keySunLight;
        [SerializeField] AudioSource ambientAudio;

        Vector3 _initialCamPos;
        Quaternion _initialCamRot;
        double _startedAt;
        bool _hasHeadPose;
        bool _autoRecentered;
        bool _isChapter2Mood;

        Quaternion[] _swayBaseRotations;
        Vector3 _flameBaseScale;
        bool _capturedMenuBasePose;
        Vector3 _menuBasePos;
        Quaternion _menuBaseRot;
        float _hoverCalmWeight;
        float _envClock;

        void Start()
        {
            GameSettingsService.ApplyCurrentToRuntime();
            if (loadingOverlayPrefab) SceneTransitionService.RegisterLoadingOverlay(loadingOverlayPrefab);

            ApplyProgressAtmosphere();
            CacheInitialTransforms();

            if (UIManager.HasInstance)
            {
                UIManager.Instance.CollectAll();
                var panel = UIManager.Instance.Open<MainMenuPanel>();
                PlaceMainPanelLeftOfAstrolabe(panel);
            }

            if (ambientAudio)
            {
                ambientAudio.volume = 0.24f * GameSettingsService.MusicGain;
                if (!ambientAudio.isPlaying && ambientAudio.clip)
                    ambientAudio.Play();
            }

            var cam = Camera.main;
            if (cam)
            {
                _initialCamPos = cam.transform.position;
                _initialCamRot = cam.transform.rotation;
                _hasHeadPose = true;
            }
            _startedAt = Time.realtimeSinceStartupAsDouble;
        }

        void ApplyProgressAtmosphere()
        {
            var latest = SaveSlotCatalog.FindMostRecentValidSlot(
                Application.persistentDataPath,
                UnityRpgSaveJson.Instance,
                CampaignSceneCatalog.ResolveChapter);
            _isChapter2Mood = latest?.meta?.chapterId == CampaignSceneCatalog.Chapter02Id;

            if (_isChapter2Mood)
            {
                // 进度至第二章「断衡悬道」：主菜单自然转为暮金崖岚
                RenderSettings.fogColor = new Color(0.29f, 0.26f, 0.24f, 1f);
                if (keySunLight)
                {
                    keySunLight.color = new Color(1.0f, 0.72f, 0.44f, 1f);
                    keySunLight.intensity = 1.42f;
                }
            }
        }

        void CacheInitialTransforms()
        {
            if (swayTargets != null && swayTargets.Length > 0)
            {
                _swayBaseRotations = new Quaternion[swayTargets.Length];
                for (int i = 0; i < swayTargets.Length; i++)
                    _swayBaseRotations[i] = swayTargets[i] ? swayTargets[i].localRotation : Quaternion.identity;
            }
            if (lampFlame)
                _flameBaseScale = lampFlame.localScale;
        }

        void PlaceMainPanelLeftOfAstrolabe(MainMenuPanel panel)
        {
            if (!panel) return;
            var cam = Camera.main;
            if (!cam) return;
            panel.EnsureBuilt();

            Vector3 fwd = cam.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 angledFwd = Quaternion.Euler(0f, initialMenuYawOffsetDeg, 0f) * fwd;

            Vector3 pos = cam.transform.position + angledFwd * initialMenuDistance - Vector3.up * initialMenuLowerMeters;
            Vector3 look = pos - cam.transform.position;
            Quaternion rot = look.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(look.normalized, Vector3.up) : Quaternion.identity;
            panel.SetPanelPose(new Pose(pos, rot));

            if (panel.PanelRoot)
            {
                _menuBasePos = panel.PanelRoot.position;
                _menuBaseRot = panel.PanelRoot.rotation;
                _capturedMenuBasePose = true;
            }
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _envClock += dt;

            if (astrolabeOuterRing) astrolabeOuterRing.Rotate(Vector3.up, 4.2f * dt, Space.Self);
            if (astrolabeInnerRing) astrolabeInnerRing.Rotate(new Vector3(0.35f, 1f, 0.25f).normalized, -6.8f * dt, Space.Self);
            if (starShellCore) starShellCore.Rotate(new Vector3(-0.22f, 0.96f, 0.16f).normalized, 2.8f * dt, Space.Self);

            if (swayTargets != null && _swayBaseRotations != null)
            {
                for (int i = 0; i < swayTargets.Length; i++)
                {
                    var t = swayTargets[i];
                    if (!t) continue;
                    float sway = Mathf.Sin(_envClock * (0.72f + i * 0.17f) + i * 1.4f) * 1.15f;
                    t.localRotation = _swayBaseRotations[i] * Quaternion.Euler(sway * 0.45f, 0f, sway);
                }
            }

            if (lampLight || lampFlame)
            {
                float pulse = 1f + 0.085f * Mathf.Sin(_envClock * 5.2f) + 0.04f * Mathf.Sin(_envClock * 11.7f);
                if (lampLight) lampLight.intensity = baseLampIntensity * pulse;
                if (lampFlame) lampFlame.localScale = new Vector3(_flameBaseScale.x, _flameBaseScale.y * pulse, _flameBaseScale.z);
            }

            if (ambientAudio)
                ambientAudio.volume = 0.24f * GameSettingsService.MusicGain;

            if (!_autoRecentered && _hasHeadPose && UIManager.HasInstance)
            {
                double elapsed = Time.realtimeSinceStartupAsDouble - _startedAt;
                if (elapsed <= 3.0)
                {
                    var cam = Camera.main;
                    if (cam && (Vector3.Distance(cam.transform.position, _initialCamPos) > 0.04f ||
                                Quaternion.Angle(cam.transform.rotation, _initialCamRot) > 4f))
                    {
                        _autoRecentered = true;
                        PlaceMainPanelLeftOfAstrolabe(UIManager.Instance.Get<MainMenuPanel>());
                    }
                }
                else
                {
                    _autoRecentered = true;
                }
            }

            // 主菜单极其柔和的悬浮呼吸（±3.5 mm），射线指向按钮时自动平滑停稳
            if (_capturedMenuBasePose && UIManager.HasInstance)
            {
                var main = UIManager.Instance.Get<MainMenuPanel>();
                if (main && main.IsOpen && UIManager.Instance.TopPanel == main && !main.IsStackHidden && main.PanelRoot)
                {
                    if (Vector3.Distance(main.PanelRoot.position, _menuBasePos) > 0.05f)
                    {
                        _menuBasePos = main.PanelRoot.position;
                        _menuBaseRot = main.PanelRoot.rotation;
                    }
                    bool hovering = !string.IsNullOrEmpty(UIManager.Instance.Interactor.LastHoveredTargetId);
                    _hoverCalmWeight = Mathf.MoveTowards(_hoverCalmWeight, hovering ? 0f : 1f, dt * 4f);
                    float floatY = Mathf.Sin(_envClock * 1.14f) * 0.0035f * _hoverCalmWeight;
                    main.PanelRoot.SetPositionAndRotation(_menuBasePos + Vector3.up * floatY, _menuBaseRot);
                }
            }
        }
    }
}
