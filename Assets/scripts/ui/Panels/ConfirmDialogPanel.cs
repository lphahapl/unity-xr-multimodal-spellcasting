using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.UI
{
    /// <summary>通用天工金石模态二次确认弹窗（继承 UIModalBase&lt;bool&gt;）。</summary>
    public sealed class ConfirmDialogPanel : UIModalBase<bool>
    {
        const float Width = 860f;
        const float Height = 460f;

        Text _title;
        Text _message;
        KaogongButtonWidget _confirmBtn;
        KaogongButtonWidget _cancelBtn;

        protected override void OnBuild()
        {
            ClearTargets();
            _panelRoot = KaogongUIWidgetFactory.CreatePanelCanvas(transform, "确认弹窗画布", Width, Height, (int)Layer * 10, 0.00072f, out _canvasGroup);
            viewRoot = _panelRoot.gameObject;

            var scrim = KaogongUIWidgetFactory.AddSolid("模态背景遮罩", _panelRoot, Width * 0.5f, Height * 0.5f, 1560f, 1040f,
                new Color(KaogongTheme.LacquerDark.r, KaogongTheme.LacquerDark.g, KaogongTheme.LacquerDark.b, 0.44f));
            scrim.rectTransform.localPosition += Vector3.forward * 14f;

            KaogongUIWidgetFactory.AddPlate(_panelRoot, Width, Height);

            _title = KaogongUIWidgetFactory.AddText("标题", _panelRoot, Width * 0.5f, 64f, Width - 100f, 56f, "请确认", 36, TextAnchor.MiddleCenter, KaogongTheme.GoldInlay);
            KaogongUIWidgetFactory.AddDivider("分割线", _panelRoot, Width * 0.5f, 108f, Width - 120f);
            _message = KaogongUIWidgetFactory.AddText("正文", _panelRoot, Width * 0.5f, 224f, Width - 140f, 170f, "", 27, TextAnchor.MiddleCenter, KaogongTheme.JadeWarm);

            _cancelBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "cancel", 252f, 382f, 260f, 78f, "取消", null, 28, KaogongButtonStyle.Normal);
            _confirmBtn = KaogongUIWidgetFactory.AddButton(_panelRoot, "confirm", 608f, 382f, 260f, 78f, "确认", null, 28, KaogongButtonStyle.Primary);

            RegisterTarget("cancel", _cancelBtn.rect, _cancelBtn);
            RegisterTarget("confirm", _confirmBtn.rect, _confirmBtn);
        }

        protected override void OnShow(object args)
        {
            var data = args as ConfirmDialogArgs ?? new ConfirmDialogArgs
            {
                title = "请确认",
                message = "确认执行此操作？",
                confirmLabel = "确认",
                cancelLabel = "取消"
            };

            if (_title)
            {
                _title.text = string.IsNullOrEmpty(data.title) ? "请确认" : data.title;
                _title.color = data.isDanger ? KaogongTheme.Cinnabar : KaogongTheme.GoldInlay;
            }
            if (_message)
            {
                _message.text = data.message ?? string.Empty;
                _message.color = KaogongTheme.JadeWarm;
            }
            if (_confirmBtn != null)
            {
                _confirmBtn.SetStyle(data.isDanger ? KaogongButtonStyle.Danger : KaogongButtonStyle.Primary);
                if (_confirmBtn.label)
                    _confirmBtn.label.text = string.IsNullOrEmpty(data.confirmLabel) ? "确认" : data.confirmLabel;
            }
            if (_cancelBtn != null)
            {
                bool showCancel = !data.hideCancel;
                _cancelBtn.rect.gameObject.SetActive(showCancel);
                SetTargetInteractable("cancel", showCancel);
                if (_cancelBtn.label)
                    _cancelBtn.label.text = string.IsNullOrEmpty(data.cancelLabel) ? "取消" : data.cancelLabel;

                _confirmBtn.rect.anchoredPosition = showCancel ? new Vector2(608f, -382f) : new Vector2(Width * 0.5f, -382f);
            }
        }

        protected override void OnTargetActivated(string id)
        {
            if (id == "confirm") SubmitResult(true);
            else if (id == "cancel") SubmitResult(false);
        }
    }
}
