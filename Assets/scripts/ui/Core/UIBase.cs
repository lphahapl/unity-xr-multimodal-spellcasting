using System.Collections.Generic;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.EventSystems;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 《考工律度》统一 VR UI 面板基类（基于 Campus_Monopoly UIBase 本地化改造）。
    /// 保留原有 Show/Hide/Refresh/IsOpen/isPointerIn/viewRoot 契约，扩展 VR 空间锚定、
    /// 层级栈调度、动态目标注册、CanvasGroup 无缩放淡入、栈遮挡隐藏与裸手交互回调。
    /// </summary>
    public class UIBase : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public bool IsOpen { get; private set; }
        /// <summary>鼠标或射线是否处于面板上方。</summary>
        public bool isPointerIn;

        [Tooltip("界面的视觉根（拖场景里那个物体）。不填 = 由 OnBuild 创建 _panelRoot 或直接控制脚本所在物体")]
        [SerializeField] protected GameObject viewRoot;

        public virtual UILayer Layer => UILayer.SystemMenu;
        public virtual UIAnchorMode AnchorMode => UIAnchorMode.WorldPinned;
        public virtual bool PausesWorld => false;
        public virtual bool BlocksLowerLayers => false;
        public virtual bool SupportsNearPoke => false;
        public virtual bool AllowBackDismiss => true;
        public virtual bool CloseOnSceneChange => true;
        public bool HasFocus { get; private set; } = true;
        public bool IsStackHidden { get; private set; }

        public virtual IReadOnlyList<WristUiTarget> Targets => _registeredTargets;
        public virtual RectTransform PanelRoot => _panelRoot;
        public int CurrentSortingOrder => _panelRoot && _panelRoot.TryGetComponent<Canvas>(out var canvas) ? canvas.sortingOrder : 0;

        protected readonly List<WristUiTarget> _registeredTargets = new();
        readonly HashSet<string> _disabledTargets = new(System.StringComparer.Ordinal);
        readonly Dictionary<string, KaogongButtonWidget> _buttonWidgets = new(System.StringComparer.Ordinal);

        protected RectTransform _panelRoot;
        protected CanvasGroup _canvasGroup;
        protected bool _built;
        float _fadeProgress = 1f;
        const float FadeDurationSeconds = 0.14f;

        /// <summary>
        /// 视觉根现在是不是真的显示着。
        /// 尚未构建过画布且未指定 viewRoot 时返回 false，避免活跃宿主节点被误判为已打开。
        /// </summary>
        protected virtual bool IsVisible =>
            viewRoot != null ? viewRoot.activeInHierarchy : (_built && gameObject.activeInHierarchy);

        protected virtual void Awake()
        {
            IsOpen = viewRoot != null && viewRoot.activeInHierarchy;
            if (Application.isPlaying && UIManager.HasInstance)
                UIManager.Instance.Register(this);
        }

        protected virtual void OnDestroy()
        {
            // 注销，避免 UIManager 字典里留下已销毁的引用
            if (UIManager.HasInstance)
                UIManager.Instance.Unregister(this);
        }

        public virtual void EnsureBuilt()
        {
            if (_built && _panelRoot) return;
            OnBuild();
            _built = true;
        }

        /// <summary>打开。封死核心状态流转，子类重写 OnShow。</summary>
        public void Show() => Show(null);

        /// <summary>带参数打开界面并触发构建与无缩放淡入。</summary>
        public void Show(object args)
        {
            if (!gameObject.activeSelf && Application.isPlaying)
                gameObject.SetActive(true);
            EnsureBuilt();
            bool wasOpen = IsOpen;
            IsOpen = true;
            IsStackHidden = false;
            if (viewRoot != null && viewRoot != gameObject) viewRoot.SetActive(true);
            else if (!gameObject.activeSelf) gameObject.SetActive(true);

            if (!wasOpen)
            {
                _fadeProgress = 0f;
                ApplyCanvasGroupFade();
            }

            SetFocus(true);
            OnShow(args);
            OnShow();
        }

        public void Hide()
        {
            if (!IsOpen) return;
            IsOpen = false;
            IsStackHidden = false;
            isPointerIn = false;
            NotifyHover(null, 0f);
            OnHide();
            if (viewRoot != null && viewRoot != gameObject) viewRoot.SetActive(false);
            else if (gameObject.activeSelf && Application.isPlaying) gameObject.SetActive(false);
        }

        /// <summary>
        /// 把界面上的显示重画一遍。数据没变也可以叫，幂等。
        /// 基类默认什么都不做 —— 纯静态的界面不需要重写。
        /// UIManager.RefreshAll() 会挨个调。
        /// </summary>
        public virtual void Refresh() { }

        /// <summary>初始化为隐藏状态，同时重置打开标记，不触发 OnHide。</summary>
        protected void StartHidden()
        {
            IsOpen = false;
            IsStackHidden = false;
            if (viewRoot != null && viewRoot != gameObject) viewRoot.SetActive(false);
        }

        public void SetSortingOrder(int order)
        {
            if (_panelRoot && _panelRoot.TryGetComponent<Canvas>(out var canvas))
            {
                canvas.overrideSorting = true;
                canvas.sortingOrder = order;
            }
        }

        internal void SetStackHidden(bool hidden)
        {
            if (IsStackHidden == hidden) return;
            IsStackHidden = hidden;
            if (!IsOpen) return;

            if (hidden)
                NotifyHover(null, 0f);
            else
                _fadeProgress = Mathf.Min(_fadeProgress, 0.25f);

            if (viewRoot != null && viewRoot != gameObject)
                viewRoot.SetActive(!hidden);
            ApplyCanvasGroupFade();
        }

        public void SetFocus(bool focused)
        {
            if (HasFocus == focused) return;
            HasFocus = focused;
            ApplyCanvasGroupFade();
            if (focused) OnFocus();
            else
            {
                NotifyHover(null, 0f);
                OnBlur();
            }
        }

        public void TickUI(float unscaledDt)
        {
            if (!IsOpen || IsStackHidden) return;
            if (_fadeProgress < 1f)
            {
                _fadeProgress = Mathf.Min(1f, _fadeProgress + Mathf.Max(0f, unscaledDt) / FadeDurationSeconds);
                ApplyCanvasGroupFade();
            }
            OnTick(unscaledDt);
        }

        public void NotifyHover(string id, float progress)
        {
            foreach (var kv in _buttonWidgets)
            {
                bool hit = HasFocus && !IsStackHidden && !string.IsNullOrEmpty(id) && kv.Key == id && IsTargetInteractable(kv.Key);
                kv.Value.SetHover(hit, hit ? progress : 0f);
            }
            OnTargetHovered(id, progress);
        }

        public void NotifyActivate(string id)
        {
            if (!HasFocus || IsStackHidden || string.IsNullOrEmpty(id) || !IsTargetInteractable(id)) return;
            PlayCue(true);
            OnTargetActivated(id);
        }

        public void RequestBack()
        {
            if (!AllowBackDismiss) return;
            PlayCue(false);
            OnBackRequested();
        }

        public virtual void SetPanelPose(Pose pose)
        {
            if (_panelRoot) _panelRoot.SetPositionAndRotation(pose.position, pose.rotation);
            else if (viewRoot) viewRoot.transform.SetPositionAndRotation(pose.position, pose.rotation);
            else transform.SetPositionAndRotation(pose.position, pose.rotation);
        }

        public void PlaceInFrontOfHead(Transform head, float distance, float lowerMeters)
        {
            if (!head) return;
            Vector3 fwd = head.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 pos = head.position + fwd * distance - Vector3.up * lowerMeters;
            Vector3 look = pos - head.position;
            Quaternion rot = look.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(look.normalized, Vector3.up) : Quaternion.identity;
            SetPanelPose(new Pose(pos, rot));
        }

        protected void RegisterTarget(string id, RectTransform rect, KaogongButtonWidget widget = null)
        {
            if (string.IsNullOrEmpty(id) || !rect) return;
            for (int i = 0; i < _registeredTargets.Count; i++)
            {
                if (_registeredTargets[i].id == id)
                {
                    _registeredTargets[i].rect = rect;
                    if (widget != null) _buttonWidgets[id] = widget;
                    return;
                }
            }
            _registeredTargets.Add(new WristUiTarget(id, rect));
            if (widget != null) _buttonWidgets[id] = widget;
        }

        public void SetTargetInteractable(string id, bool interactable)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (interactable) _disabledTargets.Remove(id);
            else _disabledTargets.Add(id);

            if (_buttonWidgets.TryGetValue(id, out var widget) && widget != null)
                widget.SetInteractable(interactable);
        }

        public bool IsTargetInteractable(string id)
        {
            if (string.IsNullOrEmpty(id) || _disabledTargets.Contains(id)) return false;
            var targets = Targets;
            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                if (t != null && t.id == id)
                    return t.rect && t.rect.gameObject.activeInHierarchy;
            }
            return false;
        }

        protected void ClearTargets()
        {
            _registeredTargets.Clear();
            _buttonWidgets.Clear();
            _disabledTargets.Clear();
        }

        protected void PlayCue(bool accepted)
        {
            if (UIManager.HasInstance)
                UIManager.Instance.PlayCue(accepted);
        }

        void ApplyCanvasGroupFade()
        {
            if (!_canvasGroup) return;
            float baseAlpha = Mathf.SmoothStep(0f, 1f, _fadeProgress);
            _canvasGroup.alpha = IsStackHidden ? 0f : (HasFocus ? baseAlpha : baseAlpha * 0.42f);
            _canvasGroup.interactable = HasFocus && !IsStackHidden;
            _canvasGroup.blocksRaycasts = HasFocus && !IsStackHidden;
        }

        protected virtual void OnBuild() { }
        protected virtual void OnShow() { }
        protected virtual void OnShow(object args) { }
        protected virtual void OnHide() { }
        protected virtual void OnFocus() { }
        protected virtual void OnBlur() { }
        protected virtual void OnTick(float unscaledDt) { }
        protected virtual void OnTargetHovered(string id, float progress) { }
        protected virtual void OnTargetActivated(string id) { }
        protected virtual void OnBackRequested()
        {
            if (UIManager.HasInstance) UIManager.Instance.Close(this);
            else Hide();
        }

        public void OnPointerEnter(PointerEventData eventData) => isPointerIn = true;
        public void OnPointerExit(PointerEventData eventData) => isPointerIn = false;

        protected virtual void OnDisable()
        {
            isPointerIn = false;
        }
    }
}
