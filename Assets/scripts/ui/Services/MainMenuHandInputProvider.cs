using System;
using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Hands;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 独立主菜单场景的轻量化裸手输入提供器：
    /// 不依赖 LinearRpgController 与战斗手印目录，直接从 OpenXR XRHandSubsystem 采集右手腕部射线与捏合状态喂给 UIManager。
    /// 射线起点严格锚定于手腕（XRHandJointID.Wrist），绝不使用指尖。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenuHandInputProvider : MonoBehaviour
    {
        [SerializeField] Transform trackingOrigin;
        [SerializeField] Transform headCamera;
        [SerializeField] bool showHandVisuals = false;

        readonly List<XRHandSubsystem> _subsystems = new();
        XRHandSubsystem _subsystem;
        double _nextBind;

        readonly WristStabilizer _rayStabilizer = new();

        // 轻量化手腕定位环与捏合反馈视觉（纯 URP Unlit，0 Standard 着色器）
        GameObject _visualRoot;
        Transform _wristRing;
        Transform _pinchDot;
        Material _wristMat;
        Material _pinchMat;
        bool _visualsInitialized;

        void Awake()
        {
            if (!trackingOrigin) trackingOrigin = transform;
            if (!headCamera && Camera.main) headCamera = Camera.main.transform;
        }

        void OnDisable() => SetVisualsActive(false);

        void OnDestroy()
        {
            if (_visualRoot)
            {
                if (Application.isPlaying) Destroy(_visualRoot);
                else DestroyImmediate(_visualRoot);
                _visualRoot = null;
            }
            if (_wristMat) Destroy(_wristMat);
            if (_pinchMat) Destroy(_pinchMat);
        }

        /// <summary>
        /// 统一主菜单手腕射线计算（与局内 PlayerInputController.TryBuildWristRayDirection 对齐）：
        /// 起点恒定为手腕坐标 wristPos；方向采用刚性腕掌骨主轴，消除食指捏合时射线剧烈下栽的漂移。
        /// </summary>
        public static bool TryComputeWristRay(
            Vector3 wristPos,
            bool hasIndexProx, Vector3 indexProx,
            bool hasMiddleProx, Vector3 middleProx,
            bool hasRingProx, Vector3 ringProx,
            Quaternion wristWorldRotation,
            out Vector3 origin,
            out Vector3 direction)
        {
            origin = wristPos;
            direction = default;

            if (!PlayerHandObservation.Finite(wristPos))
                return false;

            if (hasIndexProx || hasMiddleProx || hasRingProx)
            {
                Vector3 knuckleAnchor;
                if (hasIndexProx && hasMiddleProx && hasRingProx)
                    knuckleAnchor = indexProx * 0.25f + middleProx * 0.50f + ringProx * 0.25f;
                else if (hasMiddleProx && hasRingProx)
                    knuckleAnchor = (middleProx + ringProx) * 0.5f;
                else if (hasIndexProx && hasMiddleProx)
                    knuckleAnchor = (indexProx + middleProx) * 0.5f;
                else
                    knuckleAnchor = hasMiddleProx ? middleProx : (hasIndexProx ? indexProx : ringProx);

                Vector3 axis = knuckleAnchor - wristPos;
                float len = axis.magnitude;
                if (PlayerHandObservation.Finite(axis) && len >= 0.02f && len <= 0.16f)
                {
                    direction = axis / len;
                    return true;
                }
            }

            Vector3 fallback = wristWorldRotation * Vector3.forward;
            if (PlayerHandObservation.Finite(fallback) && fallback.sqrMagnitude > 0.0004f)
            {
                direction = fallback.normalized;
                return true;
            }

            return false;
        }

        void Update()
        {
            if (!Application.isPlaying || !UIManager.HasInstance) return;
            if (!headCamera && Camera.main) headCamera = Camera.main.transform;

            double now = Time.realtimeSinceStartupAsDouble;
            if (_subsystem == null || !_subsystem.running)
            {
                if (now >= _nextBind)
                {
                    _nextBind = now + 0.5;
                    _subsystem = null;
                    SubsystemManager.GetSubsystems(_subsystems);
                    for (int i = 0; i < _subsystems.Count; i++)
                    {
                        if (_subsystems[i].running) { _subsystem = _subsystems[i]; break; }
                    }
                }
            }

            if (_subsystem == null || !_subsystem.running || !_subsystem.rightHand.isTracked)
            {
                _rayStabilizer.Reset();
                SetVisualsActive(false);
                return;
            }

            var right = _subsystem.rightHand;
            var wristJoint = right.GetJoint(XRHandJointID.Wrist);
            var indexTipJoint = right.GetJoint(XRHandJointID.IndexTip);
            var thumbTipJoint = right.GetJoint(XRHandJointID.ThumbTip);
            var indexBaseJoint = right.GetJoint(XRHandJointID.IndexProximal);
            var middleBaseJoint = right.GetJoint(XRHandJointID.MiddleProximal);
            var ringBaseJoint = right.GetJoint(XRHandJointID.RingProximal);

            bool hasWrist = TryGetPoseJoint(wristJoint, out var wristPose);
            bool hasIndexTip = TryGetPoseJoint(indexTipJoint, out var indexTipPose);
            bool hasThumbTip = TryGetPoseJoint(thumbTipJoint, out var thumbTipPose);
            bool hasIndexBase = TryGetPoseJoint(indexBaseJoint, out var indexBasePose);
            bool hasMiddleBase = TryGetPoseJoint(middleBaseJoint, out var middleBasePose);
            bool hasRingBase = TryGetPoseJoint(ringBaseJoint, out var ringBasePose);

            if (!hasWrist || !hasIndexTip || !hasThumbTip)
            {
                _rayStabilizer.Reset();
                SetVisualsActive(false);
                return;
            }

            Vector3 ToWorldPos(Vector3 p) => trackingOrigin ? trackingOrigin.TransformPoint(p) : p;
            Quaternion ToWorldRot(Quaternion q) => trackingOrigin ? trackingOrigin.rotation * q : q;

            Vector3 wristW = ToWorldPos(wristPose.position);
            Quaternion wristRotW = ToWorldRot(wristPose.rotation);
            Vector3 indexTipW = ToWorldPos(indexTipPose.position);
            Vector3 thumbTipW = ToWorldPos(thumbTipPose.position);
            Vector3 indexBaseW = hasIndexBase ? ToWorldPos(indexBasePose.position) : default;
            Vector3 middleBaseW = hasMiddleBase ? ToWorldPos(middleBasePose.position) : default;
            Vector3 ringBaseW = hasRingBase ? ToWorldPos(ringBasePose.position) : default;

            if (!TryComputeWristRay(
                wristW,
                hasIndexBase, indexBaseW,
                hasMiddleBase, middleBaseW,
                hasRingBase, ringBaseW,
                wristRotW,
                out Vector3 rayOrigin,
                out Vector3 rawRayDir))
            {
                _rayStabilizer.Reset();
                SetVisualsActive(false);
                return;
            }

            float pinchDistance = Vector3.Distance(thumbTipW, indexTipW);
            bool pinchValid = float.IsFinite(pinchDistance);
            bool pinchOpen = !pinchValid || pinchDistance >= 0.052f;
            Vector3 filteredDir = _rayStabilizer.Filter(rawRayDir, wristW, now, pinchValid, pinchOpen);

            // 检测握拳姿态（中/无名/小指全卷曲接近腕部），防止握拳时误触发主菜单点击
            bool rightClosed = IsFistCurled(right, wristW, ToWorldPos);

            var obs = new PlayerHandObservation
            {
                rightValid = true,
                rightObserved = now,
                rightWrist = wristW,
                rightTip = indexTipW,
                tipUnavailable = false,
                rightClosed = rightClosed,
                rayValid = true,
                rayAnchorValid = true,
                rayOrigin = rayOrigin,
                rayDirection = filteredDir,
                pinchValid = pinchValid,
                pinchDistance = pinchDistance,
                headPosition = headCamera ? headCamera.position : Vector3.zero,
                headForward = headCamera ? headCamera.forward : Vector3.forward,
                raySource = "mainmenu-wrist-ray",
                pinchSource = "mainmenu-xr-pinch",
                source = "MainMenuHandInputProvider"
            };

            UpdateHandVisuals(wristW, filteredDir, thumbTipW, indexTipW, pinchDistance, rightClosed);
            UIManager.Instance.StepHandInput(obs, now, trackingOrigin);
        }

        static bool TryGetPoseJoint(XRHandJoint joint, out Pose pose)
        {
            if ((joint.trackingState & XRHandJointTrackingState.Pose) == 0)
            {
                pose = default;
                return false;
            }
            return joint.TryGetPose(out pose);
        }

        static bool IsFistCurled(XRHand hand, Vector3 wristW, Func<Vector3, Vector3> toWorld)
        {
            bool hasMid = TryGetPoseJoint(hand.GetJoint(XRHandJointID.MiddleTip), out var midPose);
            bool hasRing = TryGetPoseJoint(hand.GetJoint(XRHandJointID.RingTip), out var ringPose);
            bool hasPinky = TryGetPoseJoint(hand.GetJoint(XRHandJointID.LittleTip), out var pinkyPose);
            if (!hasMid || !hasRing || !hasPinky) return false;

            float dMid = Vector3.Distance(toWorld(midPose.position), wristW);
            float dRing = Vector3.Distance(toWorld(ringPose.position), wristW);
            float dPinky = Vector3.Distance(toWorld(pinkyPose.position), wristW);
            return dMid < 0.095f && dRing < 0.092f && dPinky < 0.088f;
        }

        void UpdateHandVisuals(Vector3 wristW, Vector3 rayDir, Vector3 thumbTipW, Vector3 indexTipW, float pinchDistance, bool closed)
        {
            if (!showHandVisuals)
            {
                SetVisualsActive(false);
                return;
            }
            EnsureVisuals();
            if (!_visualRoot) return;
            _visualRoot.SetActive(true);

            if (_wristRing)
            {
                _wristRing.position = wristW;
                if (rayDir.sqrMagnitude > 0.001f)
                    _wristRing.rotation = Quaternion.LookRotation(rayDir, Vector3.up);
                Color wristTint = closed ? KaogongTheme.BronzeAged : KaogongTheme.GoldInlay;
                SetMatColor(_wristMat, wristTint);
            }

            if (_pinchDot)
            {
                Vector3 pinchCenter = (thumbTipW + indexTipW) * 0.5f;
                _pinchDot.position = pinchCenter;
                bool pinched = !closed && pinchDistance <= 0.032f;
                bool nearPinch = !closed && pinchDistance <= 0.055f;
                float scale = pinched ? 0.014f : (nearPinch ? 0.011f : 0.0085f);
                _pinchDot.localScale = Vector3.one * scale;
                SetMatColor(_pinchMat, pinched ? KaogongTheme.Cinnabar : (nearPinch ? KaogongTheme.GoldInlay : KaogongTheme.JadeAccent));
            }
        }

        void EnsureVisuals()
        {
            if (_visualsInitialized) return;
            _visualsInitialized = true;

            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (!shader) return;

            _visualRoot = new GameObject("主菜单手部定位标") { hideFlags = HideFlags.DontSave };
            _visualRoot.transform.SetParent(transform, false);

            _wristMat = new Material(shader) { name = "MainMenuWristMat", hideFlags = HideFlags.HideAndDontSave };
            _pinchMat = new Material(shader) { name = "MainMenuPinchMat", hideFlags = HideFlags.HideAndDontSave };
            SetMatColor(_wristMat, KaogongTheme.GoldInlay);
            SetMatColor(_pinchMat, KaogongTheme.JadeAccent);

            var wristGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wristGo.name = "腕部发射环";
            wristGo.transform.SetParent(_visualRoot.transform, false);
            wristGo.transform.localScale = new Vector3(0.056f, 0.004f, 0.056f);
            DestroyImmediate(wristGo.GetComponent<Collider>());
            var wMr = wristGo.GetComponent<MeshRenderer>();
            wMr.sharedMaterial = _wristMat;
            wMr.shadowCastingMode = ShadowCastingMode.Off;
            wMr.receiveShadows = false;
            _wristRing = wristGo.transform;

            var dotGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dotGo.name = "捏合指示点";
            dotGo.transform.SetParent(_visualRoot.transform, false);
            dotGo.transform.localScale = Vector3.one * 0.01f;
            DestroyImmediate(dotGo.GetComponent<Collider>());
            var dMr = dotGo.GetComponent<MeshRenderer>();
            dMr.sharedMaterial = _pinchMat;
            dMr.shadowCastingMode = ShadowCastingMode.Off;
            dMr.receiveShadows = false;
            _pinchDot = dotGo.transform;
        }

        void SetVisualsActive(bool active)
        {
            if (_visualRoot && _visualRoot.activeSelf != active)
                _visualRoot.SetActive(active);
        }

        static void SetMatColor(Material mat, Color color)
        {
            if (!mat) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        }

        sealed class WristStabilizer
        {
            const float StillSmoothSeconds = 0.042f;
            const float MovingSmoothSeconds = 0.008f;
            const float FastAngularSpeedDeg = 120f;
            const float MaxWristJumpMeters = 0.25f;
            const double PinchLockMaxSeconds = 0.28;
            const float PinchLockMaxWristTravel = 0.045f;
            const float PinchLockMaxAngleDeg = 18f;

            bool _initialized;
            bool _wasOpen;
            bool _pinchLocked;
            double _lastObserved = double.NegativeInfinity;
            double _lastOpenAt = double.NegativeInfinity;
            double _lockStartAt = double.NegativeInfinity;
            Vector3 _lastWrist;
            Vector3 _smoothDir;
            Vector3 _lockWrist;
            Vector3 _lockedDir;

            public void Reset()
            {
                _initialized = _wasOpen = _pinchLocked = false;
                _lastObserved = _lastOpenAt = _lockStartAt = double.NegativeInfinity;
                _lastWrist = _smoothDir = _lockWrist = _lockedDir = default;
            }

            public Vector3 Filter(Vector3 rawDir, Vector3 wristW, double observed, bool pinchValid, bool pinchOpen)
            {
                Vector3 raw = rawDir.normalized;
                if (!PlayerHandObservation.Finite(raw) || raw.sqrMagnitude < 0.5f)
                {
                    Reset();
                    return rawDir;
                }

                bool discontinuous = !_initialized || !double.IsFinite(observed) || observed < _lastObserved ||
                    (observed - _lastObserved > 0.12) || Vector3.Distance(wristW, _lastWrist) > MaxWristJumpMeters;
                if (discontinuous)
                {
                    _initialized = true;
                    _lastObserved = observed;
                    _lastWrist = wristW;
                    _smoothDir = raw;
                    _wasOpen = !pinchValid || pinchOpen;
                    _pinchLocked = false;
                    if (_wasOpen) _lastOpenAt = observed;
                    return _smoothDir;
                }

                float dt = Mathf.Clamp((float)(observed - _lastObserved), 0.001f, 0.1f);
                _lastObserved = observed;
                _lastWrist = wristW;

                if (!pinchValid || pinchOpen)
                {
                    _pinchLocked = false;
                    _wasOpen = true;
                    _lastOpenAt = observed;
                }
                else
                {
                    if (!_pinchLocked && (_wasOpen || (double.IsFinite(_lastOpenAt) && observed - _lastOpenAt <= 0.15)))
                    {
                        _pinchLocked = true;
                        _lockStartAt = observed;
                        _lockWrist = wristW;
                        _lockedDir = _smoothDir;
                    }
                    _wasOpen = false;
                    if (_pinchLocked)
                    {
                        bool hold = (observed - _lockStartAt <= PinchLockMaxSeconds) &&
                            Vector3.Distance(wristW, _lockWrist) <= PinchLockMaxWristTravel &&
                            Vector3.Angle(_lockedDir, raw) <= PinchLockMaxAngleDeg;
                        if (hold) return _lockedDir;
                        _pinchLocked = false;
                    }
                }

                float angleError = Vector3.Angle(_smoothDir, raw);
                float angularSpeed = angleError / Mathf.Max(dt, 0.016f);
                float tau = Mathf.Lerp(StillSmoothSeconds, MovingSmoothSeconds, Mathf.Clamp01(angularSpeed / FastAngularSpeedDeg));
                float alpha = 1f - Mathf.Exp(-dt / Mathf.Max(0.001f, tau));
                _smoothDir = Vector3.Slerp(_smoothDir, raw, alpha).normalized;
                return _smoothDir;
            }
        }
    }
}
