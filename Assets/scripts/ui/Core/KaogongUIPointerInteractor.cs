using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 统一天工金石 VR 指针与近距直触交互器（服务于 UIManager 管理的 UIBase 栈）。
    /// 射线起点严格锚定右手手腕（hand.rightWrist），复用 WristRayPinchState + WristPointerState 数学防抖逻辑，
    /// 并与 PC 编辑器鼠标调试通道完全解耦。
    /// </summary>
    public sealed class KaogongUIPointerInteractor
    {
        readonly WristMenuSettings _settings = new();
        readonly WristRayPinchState _ray = new();
        readonly WristPointerState _pointer = new();
        readonly RaycastHit[] _occlusionHits = new RaycastHit[32];

        GameObject _root;
        LineRenderer _line;
        Transform _reticle;
        Image _reticleImage;
        Material _lineMaterial;
        bool _pinched;

        public bool PointerVisible { get; private set; }
        public string LastHoveredTargetId { get; private set; }
        internal bool IsPinchedForTest => _pinched;

        public void EnsureVisuals(Transform parent)
        {
            if (_root) return;
            _root = new GameObject("考工UI_通用指针") { hideFlags = HideFlags.DontSave };
            if (parent) _root.transform.SetParent(parent, false);

            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (shader)
            {
                _lineMaterial = new Material(shader) { name = "KaogongPointerMat", hideFlags = HideFlags.HideAndDontSave };
                SetLineColor(KaogongTheme.GoldInlay);
            }

            var lineGo = new GameObject("墨金射线") { hideFlags = HideFlags.DontSave };
            lineGo.transform.SetParent(_root.transform, false);
            _line = lineGo.AddComponent<LineRenderer>();
            _line.sharedMaterial = _lineMaterial;
            _line.useWorldSpace = true;
            _line.positionCount = 2;
            // 腕部起步较粗(2.2mm)、末梢收细(0.8mm)，视觉定位更聚焦
            _line.startWidth = 0.0022f;
            _line.endWidth = 0.0008f;
            _line.alignment = LineAlignment.View;
            _line.numCapVertices = 2;
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.sortingOrder = 140;

            var reticleSprite = KaogongUISprites.Get("Reticle_Fangyuan");
            if (reticleSprite)
            {
                var retRect = KaogongUIWidgetFactory.CreatePanelCanvas(_root.transform, "方圆准星", 260f, 260f, 145, 0.00012f, out _);
                var img = KaogongUIWidgetFactory.AddSolid("图", retRect, 130f, 130f, 240f, 240f, Color.white);
                img.sprite = reticleSprite;
                img.preserveAspect = true;
                _reticleImage = img;
                _reticle = retRect;
            }
            HidePointer();
        }

        public void Reset()
        {
            _ray.Reset();
            _pointer.Reset();
            _pinched = false;
            LastHoveredTargetId = null;
            HidePointer();
        }

        public void Dispose()
        {
            if (_root)
            {
                if (Application.isPlaying) Object.Destroy(_root);
                else Object.DestroyImmediate(_root);
                _root = null;
            }
            if (_lineMaterial)
            {
                if (Application.isPlaying) Object.Destroy(_lineMaterial);
                else Object.DestroyImmediate(_lineMaterial);
                _lineMaterial = null;
            }
            _line = null;
            _reticle = null;
            _reticleImage = null;
        }

        public void HidePointer()
        {
            PointerVisible = false;
            if (_line) _line.enabled = false;
            if (_reticle) _reticle.gameObject.SetActive(false);
        }

        public void Step(UIBase topPanel, PlayerHandObservation hand, double now, Transform ignoreRigRoot = null, bool allowActivation = true)
        {
            if (topPanel == null || !topPanel.IsOpen || !topPanel.HasFocus)
            {
                Reset();
                return;
            }

            bool rightFresh = PlayerHandObservation.Fresh(hand.rightValid, hand.rightObserved, now, _settings.maxAge);
            if (!rightFresh)
            {
                _ray.Reset();
                _pointer.Reset();
                _pinched = false;
                topPanel.NotifyHover(null, 0f);
                LastHoveredTargetId = null;
                HidePointer();
                return;
            }

            if (hand.PinchDown(_settings.pinchClose)) _pinched = true;
            else if (hand.PinchUp(_settings.pinchOpen) || !hand.pinchValid) _pinched = false;

            // 强制约束：逻辑求交与视觉显示起点优先锚定在手腕，而非指尖
            Vector3 wristOrigin = PlayerHandObservation.Finite(hand.rightWrist)
                ? hand.rightWrist
                : (PlayerHandObservation.Finite(hand.rayOrigin) ? hand.rayOrigin : Vector3.zero);
            if (PlayerHandObservation.Finite(wristOrigin) && wristOrigin != Vector3.zero)
                hand.rayOrigin = wristOrigin;

            FindTarget(topPanel, hand, ignoreRigRoot, out string hitId, out bool near, out float depth, out Vector3 point);

            string command;
            if (near && !string.IsNullOrEmpty(hitId))
            {
                _ray.Reset();
                command = _pointer.Step(hitId, true, depth, _pinched, hand.PinchUp(_settings.pinchOpen), hand.rightObserved, _settings.maxGap);
            }
            else
            {
                _pointer.Reset();
                command = _ray.Step(hitId, point, hand, now, _settings);
            }

            string hoverId = near ? _pointer.Hover : (hitId ?? _ray.Target);
            bool pressed = near ? _pointer.Pressed : _ray.Pressed;
            NotifyHoverTransition(topPanel, hoverId, pressed ? 1f : 0.38f);

            bool showRay = (hand.rayValid && !hand.rightClosed) || (near && !string.IsNullOrEmpty(hitId));
            if (showRay)
            {
                Vector3 origin = near ? point : wristOrigin;
                Vector3 end = !string.IsNullOrEmpty(hitId) ? point :
                    (!string.IsNullOrEmpty(_ray.Target) ? _ray.Point : origin + hand.rayDirection.normalized * _settings.rayDistance);
                ShowPointer(origin, end, pressed, !string.IsNullOrEmpty(hoverId));
            }
            else
            {
                HidePointer();
            }

            if (allowActivation && !string.IsNullOrEmpty(command))
            {
                _pointer.Reset();
                _ray.ClearTarget();
                topPanel.NotifyActivate(command);
            }
        }

        /// <summary>纯 PC 桌面调试通道：不干扰手部射线状态机（不会清零 _ray/_pointer/_pinched）。</summary>
        public bool StepDesktopMouseOnly(UIBase topPanel, bool allowActivation = true)
        {
            if (topPanel == null || !topPanel.IsOpen || !topPanel.HasFocus)
            {
                HidePointer();
                return false;
            }

            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse == null || !cam)
            {
                NotifyHoverTransition(topPanel, null, 0f);
                HidePointer();
                return false;
            }

            Vector2 screenPos = mouse.position.ReadValue();
            if (screenPos.x < 0 || screenPos.y < 0 || screenPos.x > Screen.width || screenPos.y > Screen.height)
            {
                NotifyHoverTransition(topPanel, null, 0f);
                HidePointer();
                return false;
            }

            var ray = cam.ScreenPointToRay(screenPos);
            string bestId = null;
            float bestDist = 10f;
            IReadOnlyList<WristUiTarget> targets = topPanel.Targets;
            for (int i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                if (target?.rect == null || !target.rect.gameObject.activeInHierarchy || !topPanel.IsTargetInteractable(target.id))
                    continue;
                if (WristMenuController.TryRay(target.rect, ray.origin, ray.direction, bestDist, out _, out float dist))
                {
                    bestDist = dist;
                    bestId = target.id;
                }
            }

            NotifyHoverTransition(topPanel, bestId, mouse.leftButton.isPressed ? 1f : 0.38f);
            HidePointer();

            if (allowActivation && !string.IsNullOrEmpty(bestId) && mouse.leftButton.wasPressedThisFrame)
            {
                topPanel.NotifyActivate(bestId);
                return true;
            }
            return !string.IsNullOrEmpty(bestId);
        }

        void NotifyHoverTransition(UIBase topPanel, string newHoverId, float progress)
        {
            if (!string.IsNullOrEmpty(newHoverId) && newHoverId != LastHoveredTargetId && UIManager.HasInstance)
                UIManager.Instance.PlayHoverCue();

            LastHoveredTargetId = newHoverId;
            topPanel.NotifyHover(newHoverId, progress);
        }

        void FindTarget(
            UIBase panel,
            PlayerHandObservation f,
            Transform ignoreRigRoot,
            out string id,
            out bool near,
            out float depth,
            out Vector3 point)
        {
            id = null;
            near = false;
            depth = 0f;
            point = default;

            IReadOnlyList<WristUiTarget> targets = panel.Targets;
            float nearest = float.PositiveInfinity;

            if (panel.SupportsNearPoke && !f.tipUnavailable)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    var target = targets[i];
                    if (target?.rect == null || !target.rect.gameObject.activeInHierarchy || !panel.IsTargetInteractable(target.id))
                        continue;
                    if (WristMenuController.TryPoke(target.rect, f.rightTip, out float z) && Mathf.Abs(z) < nearest)
                    {
                        nearest = Mathf.Abs(z);
                        id = target.id;
                        near = true;
                        depth = z;
                        point = f.rightTip;
                    }
                }
            }

            if (near || !f.rayValid || !PlayerHandObservation.Finite(f.rayOrigin) || !PlayerHandObservation.Finite(f.rayDirection))
                return;

            nearest = _settings.rayDistance;
            for (int i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                if (target?.rect == null || !target.rect.gameObject.activeInHierarchy || !panel.IsTargetInteractable(target.id))
                    continue;
                if (!WristMenuController.TryRay(target.rect, f.rayOrigin, f.rayDirection, nearest, out var p, out float dist))
                    continue;
                if (IsOccluded(f.rayOrigin, f.rayDirection, dist, ignoreRigRoot))
                    continue;

                nearest = dist;
                id = target.id;
                point = p;
            }
        }

        bool IsOccluded(Vector3 origin, Vector3 direction, float distance, Transform ignoreRigRoot)
        {
            int hits = Physics.RaycastNonAlloc(origin, direction.normalized, _occlusionHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (hits >= _occlusionHits.Length) return true;
            for (int i = 0; i < hits; i++)
            {
                if (!ignoreRigRoot || !_occlusionHits[i].transform.IsChildOf(ignoreRigRoot))
                    return true;
            }
            return false;
        }

        void ShowPointer(Vector3 start, Vector3 end, bool pressed, bool hasHit)
        {
            PointerVisible = true;
            if (_line && PlayerHandObservation.Finite(start) && PlayerHandObservation.Finite(end))
            {
                _line.enabled = true;
                _line.SetPosition(0, start);
                _line.SetPosition(1, end);
                Color idleColor = new Color(KaogongTheme.BronzeAged.r, KaogongTheme.BronzeAged.g, KaogongTheme.BronzeAged.b, 0.72f);
                SetLineColor(pressed ? KaogongTheme.Cinnabar : (hasHit ? KaogongTheme.GoldInlay : idleColor));
            }
            if (_reticle && PlayerHandObservation.Finite(end))
            {
                _reticle.gameObject.SetActive(hasHit);
                if (hasHit)
                {
                    var cam = Camera.main;
                    // 向相机前移 5mm，彻底消除与按钮平面的 Z-fighting 闪烁
                    Vector3 offsetPos = end;
                    Quaternion rot = Quaternion.identity;
                    if (cam)
                    {
                        Vector3 toCam = (cam.transform.position - end).normalized;
                        offsetPos = end + toCam * 0.005f;
                        rot = Quaternion.LookRotation((end - cam.transform.position).normalized, Vector3.up);
                    }
                    _reticle.SetPositionAndRotation(offsetPos, rot);
                    _reticle.localScale = Vector3.one * (pressed ? 0.000090f : 0.000125f);
                    if (_reticleImage) _reticleImage.color = pressed ? KaogongTheme.Cinnabar : KaogongTheme.GoldInlay;
                }
            }
        }

        void SetLineColor(Color color)
        {
            if (!_lineMaterial) return;
            if (_lineMaterial.HasProperty("_BaseColor")) _lineMaterial.SetColor("_BaseColor", color);
            if (_lineMaterial.HasProperty("_Color")) _lineMaterial.SetColor("_Color", color);
        }
    }
}
