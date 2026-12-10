using System;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>
    /// 泛型模态面板基类：固定置于 ModalDialog 层并阻塞下层交互，
    /// 保证无论用户确认、取消还是切场中断，回调只安全触发一次。
    /// </summary>
    public abstract class UIModalBase<TResult> : UIBase
    {
        public override UILayer Layer => UILayer.ModalDialog;
        public override bool BlocksLowerLayers => true;
        public override bool PausesWorld => false;

        Action<TResult> _pendingCallback;
        bool _resultSubmitted;

        public void OpenModal(object args, Action<TResult> onCompleted)
        {
            _pendingCallback = onCompleted;
            _resultSubmitted = false;

            if (UIManager.HasInstance)
                UIManager.Instance.Open(this, args);
            else
                Show(args);
        }

        protected void SubmitResult(TResult result)
        {
            if (_resultSubmitted) return;
            _resultSubmitted = true;
            var cb = _pendingCallback;
            _pendingCallback = null;

            if (UIManager.HasInstance) UIManager.Instance.Close(this);
            else Hide();

            cb?.Invoke(result);
        }

        protected void CancelModal(TResult fallback = default)
        {
            SubmitResult(fallback);
        }

        protected override void OnBackRequested()
        {
            CancelModal();
        }

        protected override void OnHide()
        {
            base.OnHide();
            if (_resultSubmitted || _pendingCallback == null) return;
            _resultSubmitted = true;
            var cb = _pendingCallback;
            _pendingCallback = null;
            cb?.Invoke(default);
        }

        protected override void OnDestroy()
        {
            if (!_resultSubmitted && _pendingCallback != null)
            {
                _resultSubmitted = true;
                var cb = _pendingCallback;
                _pendingCallback = null;
                cb?.Invoke(default);
            }
            base.OnDestroy();
        }
    }
}
