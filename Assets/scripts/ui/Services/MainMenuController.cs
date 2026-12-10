using NarutoVR.SceneArt;
using UnityEngine;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>独立主菜单场景控制器：应用系统设置、注册加载蒙版、打开 MainMenuPanel，并在冷启动 HMD 首次定姿到达时自动置中。</summary>
    [DisallowMultipleComponent]
    public sealed class MainMenuController : MonoBehaviour
    {
        [SerializeField] SceneLoadingOverlay loadingOverlayPrefab;
        [SerializeField] Transform astrolabeOuterRing;
        [SerializeField] Transform astrolabeInnerRing;

        Vector3 _initialCamPos;
        Quaternion _initialCamRot;
        double _startedAt;
        bool _hasHeadPose;
        bool _autoRecentered;

        void Start()
        {
            GameSettingsService.ApplyCurrentToRuntime();
            if (loadingOverlayPrefab) SceneTransitionService.RegisterLoadingOverlay(loadingOverlayPrefab);

            if (UIManager.HasInstance)
            {
                UIManager.Instance.CollectAll();
                UIManager.Instance.Open<MainMenuPanel>();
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

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (astrolabeOuterRing) astrolabeOuterRing.Rotate(Vector3.up, 4.5f * dt, Space.Self);
            if (astrolabeInnerRing) astrolabeInnerRing.Rotate(Vector3.right, -6.0f * dt, Space.Self);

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
                        UIManager.Instance.RecenterTopPanel();
                    }
                }
                else
                {
                    _autoRecentered = true;
                }
            }
        }
    }
}
