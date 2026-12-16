using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.UI
{
    public enum KaogongButtonStyle
    {
        Normal,
        Primary,
        Danger,
        Tab
    }

    /// <summary>天工金石圭牌按钮视觉引用与悬停/选中/禁用控制，支持多种视觉语义风格。</summary>
    public sealed class KaogongButtonWidget
    {
        public string id;
        public RectTransform rect;
        public Image background;
        public Image track;
        public RectTransform progressFill;
        public Image progressImage;
        public Text label;
        public Text caption;
        public bool interactable = true;
        public bool selected;
        public KaogongButtonStyle Style { get; private set; }

        readonly Sprite _normalSprite;
        readonly Sprite _hoverSprite;
        readonly Color _disabledColor;
        Color _normalLabelColor;
        Color _hoverLabelColor;
        Color _normalBgTint;
        Color _hoverBgTint;
        bool _hovered;

        public KaogongButtonWidget(
            string id,
            RectTransform rect,
            Image background,
            Image track,
            RectTransform progressFill,
            Image progressImage,
            Text label,
            Text caption,
            Sprite normalSprite,
            Sprite hoverSprite,
            KaogongButtonStyle style = KaogongButtonStyle.Normal)
        {
            this.id = id;
            this.rect = rect;
            this.background = background;
            this.track = track;
            this.progressFill = progressFill;
            this.progressImage = progressImage;
            this.label = label;
            this.caption = caption;
            _normalSprite = normalSprite;
            _hoverSprite = hoverSprite;
            _disabledColor = new Color(KaogongTheme.SilkMuted.r, KaogongTheme.SilkMuted.g, KaogongTheme.SilkMuted.b, 0.45f);
            SetStyle(style);
        }

        public void SetStyle(KaogongButtonStyle style)
        {
            Style = style;
            switch (style)
            {
                case KaogongButtonStyle.Primary:
                    _normalLabelColor = KaogongTheme.GoldInlay;
                    _hoverLabelColor = new Color(1f, 0.96f, 0.82f, 1f);
                    _normalBgTint = _normalSprite ? new Color(1f, 0.96f, 0.85f, 1f) : new Color(0.24f, 0.21f, 0.14f, 0.96f);
                    _hoverBgTint = _normalSprite ? Color.white : KaogongTheme.BronzeAged;
                    break;
                case KaogongButtonStyle.Danger:
                    _normalLabelColor = KaogongTheme.Cinnabar;
                    _hoverLabelColor = new Color(1f, 0.62f, 0.48f, 1f);
                    _normalBgTint = _normalSprite ? new Color(1f, 0.86f, 0.84f, 1f) : new Color(0.24f, 0.11f, 0.10f, 0.96f);
                    _hoverBgTint = _normalSprite ? new Color(1f, 0.78f, 0.74f, 1f) : new Color(0.45f, 0.16f, 0.14f, 0.98f);
                    break;
                case KaogongButtonStyle.Tab:
                    _normalLabelColor = KaogongTheme.SilkMuted;
                    _hoverLabelColor = KaogongTheme.GoldInlay;
                    _normalBgTint = _normalSprite ? new Color(0.84f, 0.88f, 0.88f, 0.85f) : new Color(0.11f, 0.13f, 0.13f, 0.90f);
                    _hoverBgTint = _normalSprite ? Color.white : KaogongTheme.BronzeAged;
                    break;
                default:
                    _normalLabelColor = KaogongTheme.JadeWarm;
                    _hoverLabelColor = KaogongTheme.GoldInlay;
                    _normalBgTint = _normalSprite ? Color.white : KaogongTheme.SlatePanel;
                    _hoverBgTint = _normalSprite ? Color.white : KaogongTheme.GoldInlay;
                    break;
            }
            ApplyVisuals(_hovered, 0f);
        }

        public void SetSelected(bool isSelected)
        {
            selected = isSelected;
            SetHover(false, 0f);
        }

        public void SetInteractable(bool value)
        {
            interactable = value;
            if (!value) _hovered = false;
            ApplyVisuals(_hovered, 0f);
        }

        public void SetHover(bool hovered, float progress)
        {
            _hovered = interactable && hovered;
            ApplyVisuals(_hovered, progress);
        }

        void ApplyVisuals(bool hovered, float progress)
        {
            bool activeHover = interactable && hovered;
            if (background)
            {
                if ((activeHover || selected) && _hoverSprite) background.sprite = _hoverSprite;
                else if (_normalSprite) background.sprite = _normalSprite;

                if (!interactable)
                    background.color = new Color(0.50f, 0.50f, 0.50f, 0.54f);
                else
                    background.color = (activeHover || selected) ? _hoverBgTint : _normalBgTint;
            }

            if (label)
                label.color = interactable ? ((activeHover || selected) ? _hoverLabelColor : _normalLabelColor) : _disabledColor;

            if (caption)
                caption.color = interactable ? KaogongTheme.SilkMuted : _disabledColor;

            if (rect)
                rect.localScale = Vector3.one * (activeHover ? 1.028f : 1f);

            if (track)
            {
                bool showTrack = activeHover && progress > 0.01f;
                if (track.gameObject.activeSelf != showTrack)
                    track.gameObject.SetActive(showTrack);
            }
            if (progressFill)
            {
                bool showProgress = activeHover && progress > 0.01f;
                if (progressFill.gameObject.activeSelf != showProgress)
                    progressFill.gameObject.SetActive(showProgress);
                if (showProgress)
                {
                    float clamped = Mathf.Clamp01(progress);
                    progressFill.anchorMax = new Vector2(Mathf.Lerp(0.02f, 0.98f, clamped), 0.82f);
                    if (progressImage)
                        progressImage.color = Style == KaogongButtonStyle.Danger ? KaogongTheme.Cinnabar : Color.white;
                }
            }
        }
    }

    public sealed class KaogongStepperWidget
    {
        public KaogongButtonWidget minusButton;
        public KaogongButtonWidget plusButton;
        public RectTransform fillRect;
        public Image fillImage;
        public Text valueText;

        public void SetNormalized(float normalized)
        {
            float v = Mathf.Clamp01(normalized);
            bool useFillAmount = fillImage && fillImage.sprite != null && fillImage.type == Image.Type.Filled;
            if (useFillAmount)
            {
                fillImage.fillAmount = v;
                if (fillRect) fillRect.anchorMax = new Vector2(0.97f, 0.78f);
            }
            else
            {
                if (fillImage) fillImage.fillAmount = 1f;
                if (fillRect) fillRect.anchorMax = new Vector2(Mathf.Lerp(0.03f, 0.97f, v), 0.78f);
            }
        }
    }

    public sealed class KaogongMiniGauge
    {
        public RectTransform fillRect;
        public Image fillImage;
        public Text valueText;

        public void SetNormalized(float normalized, string text = null)
        {
            float v = Mathf.Clamp01(normalized);
            bool useFillAmount = fillImage && fillImage.sprite != null && fillImage.type == Image.Type.Filled;
            if (useFillAmount)
            {
                fillImage.fillAmount = v;
                if (fillRect) fillRect.anchorMax = new Vector2(0.97f, 0.80f);
            }
            else if (fillRect)
            {
                fillRect.anchorMax = new Vector2(Mathf.Lerp(0.03f, 0.97f, v), 0.80f);
            }
            if (valueText && text != null) valueText.text = text;
        }
    }

    /// <summary>
    /// 统一天工金石 UI 控件工厂：复用 KaogongTheme、KaogongUIAtlas 九宫格与 NotoSansCJKsc-Regular。
    /// </summary>
    public static class KaogongUIWidgetFactory
    {
        static Font _cachedFont;

        public static Font ResolveFont(Font preferred = null)
        {
            if (preferred) return preferred;
            if (_cachedFont) return _cachedFont;
            _cachedFont = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
            if (!_cachedFont) _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return _cachedFont;
        }

        public static RectTransform CreatePanelCanvas(
            Transform parent,
            string name,
            float width,
            float height,
            int sortingOrder,
            float worldScale,
            out CanvasGroup canvasGroup)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            if (parent) go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height);
            rect.localScale = Vector3.one * Mathf.Max(0.0001f, worldScale);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.pixelPerfect = false;
            canvas.overrideSorting = true;
            canvas.sortingOrder = sortingOrder;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 2.5f;
            scaler.referencePixelsPerUnit = 100f;

            canvasGroup = go.GetComponent<CanvasGroup>();
            return rect;
        }

        public static RectTransform NewRect(string name, RectTransform parent, float x, float y, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, -y);
            return rect;
        }

        public static Image AddPlate(RectTransform parent, float width, float height, bool jadeStyle = false, float ppuMultiplier = 1.65f)
        {
            var shadow = AddSolid("背影衬底", parent, width * 0.5f + 4f, height * 0.5f + 6f, width - 16f, height - 16f,
                new Color(KaogongTheme.LacquerDark.r, KaogongTheme.LacquerDark.g, KaogongTheme.LacquerDark.b, 0.52f));
            shadow.rectTransform.localPosition += Vector3.forward * 1.2f;

            var sprite = KaogongUISprites.Get(jadeStyle ? "Frame_Jade_Plaque" : "Frame_Bronze_Main");
            if (sprite)
            {
                var mainImg = AddSliced("主框", parent, width * 0.5f, height * 0.5f, width, height, sprite, ppuMultiplier, Color.white);
                if (!jadeStyle)
                {
                    var rimColor = new Color(KaogongTheme.BronzeAged.r, KaogongTheme.BronzeAged.g, KaogongTheme.BronzeAged.b, 0.32f);
                    AddSolid("内框顶饰", parent, width * 0.5f, 22f, Mathf.Max(40f, width - 84f), 2f, rimColor);
                    AddSolid("内框底饰", parent, width * 0.5f, height - 22f, Mathf.Max(40f, width - 84f), 2f, rimColor);
                }
                return mainImg;
            }

            AddSolid("外青铜边", parent, width * 0.5f, height * 0.5f, width, height, KaogongTheme.BronzeAged);
            return AddSolid("内玄漆板", parent, width * 0.5f, height * 0.5f, width - 6f, height - 6f, KaogongTheme.LacquerDark);
        }

        public static RectTransform AddInsetCard(string name, RectTransform parent, float x, float y, float width, float height)
        {
            var card = NewRect(name, parent, x, y, width, height);
            AddSolid("青铜细框", card, width * 0.5f, height * 0.5f, width, height,
                new Color(KaogongTheme.BronzeAged.r, KaogongTheme.BronzeAged.g, KaogongTheme.BronzeAged.b, 0.52f));
            AddSolid("玄漆底面", card, width * 0.5f, height * 0.5f, width - 4f, height - 4f,
                new Color(0.068f, 0.092f, 0.088f, 0.88f));
            AddSolid("金镶顶线", card, width * 0.5f, 3f, Mathf.Max(20f, width - 36f), 2f,
                new Color(KaogongTheme.GoldInlay.r, KaogongTheme.GoldInlay.g, KaogongTheme.GoldInlay.b, 0.55f));
            AddSolid("金镶底线", card, width * 0.5f, height - 3f, Mathf.Max(20f, width - 36f), 2f,
                new Color(KaogongTheme.BronzeAged.r, KaogongTheme.BronzeAged.g, KaogongTheme.BronzeAged.b, 0.42f));
            return card;
        }

        public static Image AddSolid(string name, RectTransform parent, float x, float y, float width, float height, Color color)
        {
            var rect = NewRect(name, parent, x, y, width, height);
            var img = rect.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Image AddSliced(
            string name,
            RectTransform parent,
            float x,
            float y,
            float width,
            float height,
            Sprite sprite,
            float ppuMultiplier,
            Color tint)
        {
            var rect = NewRect(name, parent, x, y, width, height);
            var img = rect.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            if (sprite)
            {
                img.sprite = sprite;
                img.type = sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                img.pixelsPerUnitMultiplier = ppuMultiplier;
                img.color = tint;
            }
            else
            {
                img.color = KaogongTheme.SlatePanel;
            }
            return img;
        }

        public static void AddDivider(string name, RectTransform parent, float x, float y, float width, float height = 34f)
        {
            var divider = KaogongUISprites.Get("Divider_Gold");
            if (divider)
            {
                var rect = NewRect(name, parent, x, y, width, height);
                var img = rect.gameObject.AddComponent<Image>();
                img.sprite = divider;
                img.preserveAspect = true;
                img.raycastTarget = false;
                img.color = Color.white;
            }
            else
            {
                AddSolid(name, parent, x, y, width, 2f, KaogongTheme.BronzeAged);
            }
        }

        public static Text AddText(
            string name,
            RectTransform parent,
            float x,
            float y,
            float width,
            float height,
            string content,
            int fontSize,
            TextAnchor alignment,
            Color color,
            Font font = null)
        {
            var rect = NewRect(name, parent, x, y, width, height);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = ResolveFont(font);
            text.text = content ?? string.Empty;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            // NotoSansCJKsc 行高约为 fontSize 的 1.45 倍；使用 Overflow 避免边界盒微差导致整行汉字被静音裁掉
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        public static KaogongButtonWidget AddButton(
            RectTransform parent,
            string id,
            float x,
            float y,
            float width,
            float height,
            string label,
            string caption = null,
            int fontSize = 28,
            bool accentDanger = false) =>
            AddButton(parent, id, x, y, width, height, label, caption, fontSize,
                accentDanger ? KaogongButtonStyle.Danger : KaogongButtonStyle.Normal);

        public static KaogongButtonWidget AddButton(
            RectTransform parent,
            string id,
            float x,
            float y,
            float width,
            float height,
            string label,
            string caption,
            int fontSize,
            KaogongButtonStyle style)
        {
            var normal = KaogongUISprites.Get("Button_Normal");
            var hover = KaogongUISprites.Get("Button_Hover");
            var gaugeTrack = KaogongUISprites.Get("Gauge_Track");
            var gaugeFill = KaogongUISprites.Get("Gauge_Fill_Inner") ?? KaogongUISprites.Get("Gauge_Fill");

            var rect = NewRect("按钮 · " + id, parent, x, y, width, height);
            var bg = rect.gameObject.AddComponent<Image>();
            bg.raycastTarget = false;
            if (normal)
            {
                bg.sprite = normal;
                bg.type = Image.Type.Sliced;
                bg.pixelsPerUnitMultiplier = height < 90f ? 2.0f : 1.5f;
                bg.color = Color.white;
            }
            else
            {
                bg.color = KaogongTheme.SlatePanel;
            }

            bool hasCaption = !string.IsNullOrEmpty(caption);
            float labelY = hasCaption ? height * 0.34f : height * 0.49f;
            float labelH = hasCaption ? Mathf.Max(height * 0.48f, fontSize * 1.6f) : Mathf.Max(height - 16f, fontSize * 1.6f);
            float innerTextW = Mathf.Max(40f, width - 52f);
            float trackW = Mathf.Max(40f, width - 56f);
            var labelColor = style == KaogongButtonStyle.Danger ? KaogongTheme.Cinnabar : KaogongTheme.JadeWarm;
            var labelText = AddText("主文", rect, width * 0.5f, labelY, innerTextW, labelH, label, fontSize, TextAnchor.MiddleCenter, labelColor);

            Text captionText = null;
            if (hasCaption)
            {
                int capSize = Mathf.Max(18, fontSize - 8);
                float capH = Mathf.Max(height * 0.34f, capSize * 1.5f);
                captionText = AddText("副文", rect, width * 0.5f, height * 0.72f, innerTextW, capH, caption,
                    capSize, TextAnchor.MiddleCenter, KaogongTheme.SilkMuted);
            }

            var track = AddSliced("悬停底轨", rect, width * 0.5f, height - 13f, trackW, 6f, gaugeTrack, 2.2f, new Color(1f, 1f, 1f, 0.45f));
            track.gameObject.SetActive(false);
            var fillRect = NewRect("悬停进度", track.rectTransform, 0f, 0f, 0f, 0f);
            fillRect.anchorMin = new Vector2(0.02f, 0.18f);
            fillRect.anchorMax = new Vector2(0.02f, 0.82f);
            fillRect.pivot = Vector2.zero;
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            var fillImg = fillRect.gameObject.AddComponent<Image>();
            fillImg.raycastTarget = false;
            if (gaugeFill)
            {
                fillImg.sprite = gaugeFill;
                fillImg.color = Color.white;
            }
            else
            {
                fillImg.color = KaogongTheme.GoldInlay;
            }
            fillRect.gameObject.SetActive(false);

            return new KaogongButtonWidget(id, rect, bg, track, fillRect, fillImg, labelText, captionText, normal, hover, style);
        }

        public static KaogongMiniGauge AddMiniGauge(
            string name,
            RectTransform parent,
            string title,
            float x,
            float y,
            float width,
            Color fillColor,
            Color titleColor)
        {
            var row = NewRect(name, parent, x, y, width, 34f);
            AddText("项名", row, 46f, 17f, 90f, 32f, title, 21, TextAnchor.MiddleLeft, titleColor);

            var gaugeTrack = KaogongUISprites.Get("Gauge_Track");
            var gaugeFill = KaogongUISprites.Get("Gauge_Fill_Inner") ?? KaogongUISprites.Get("Gauge_Fill");
            float barW = Mathf.Max(100f, width - 200f);
            var track = AddSliced("槽", row, 94f + barW * 0.5f, 17f, barW, 18f, gaugeTrack, 2.0f, Color.white);
            var fillRect = NewRect("条", track.rectTransform, 0f, 0f, 0f, 0f);
            fillRect.anchorMin = new Vector2(0.03f, 0.20f);
            fillRect.anchorMax = new Vector2(0.97f, 0.80f);
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            var fillImg = fillRect.gameObject.AddComponent<Image>();
            fillImg.raycastTarget = false;
            if (gaugeFill)
            {
                fillImg.sprite = gaugeFill;
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Horizontal;
                fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            }
            fillImg.color = fillColor;

            var valueText = AddText("数值", row, width - 50f, 17f, 96f, 32f, "", 20, TextAnchor.MiddleRight, titleColor);
            return new KaogongMiniGauge
            {
                fillRect = fillRect,
                fillImage = fillImg,
                valueText = valueText
            };
        }

        public static KaogongStepperWidget AddStepperRow(
            RectTransform parent,
            string title,
            string minusId,
            string plusId,
            float centerX,
            float y,
            float rowWidth,
            out KaogongButtonWidget minusBtn,
            out KaogongButtonWidget plusBtn)
        {
            float leftX = centerX - rowWidth * 0.5f;
            AddText("设置项名称", parent, leftX + 140f, y, 270f, 52f, title, 25, TextAnchor.MiddleLeft, KaogongTheme.JadeWarm);

            minusBtn = AddButton(parent, minusId, leftX + 310f, y, 64f, 54f, "－", null, 28);
            var gaugeTrack = KaogongUISprites.Get("Gauge_Track");
            var gaugeFill = KaogongUISprites.Get("Gauge_Fill_Inner") ?? KaogongUISprites.Get("Gauge_Fill");

            var track = AddSliced("游标槽", parent, leftX + 462f, y, 212f, 24f, gaugeTrack, 1.8f, Color.white);
            var fillRect = NewRect("游标填充", track.rectTransform, 106f, 12f, 198f, 14f);
            fillRect.anchorMin = new Vector2(0.03f, 0.22f);
            fillRect.anchorMax = new Vector2(0.97f, 0.78f);
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            var fillImg = fillRect.gameObject.AddComponent<Image>();
            fillImg.raycastTarget = false;
            if (gaugeFill)
            {
                fillImg.sprite = gaugeFill;
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Horizontal;
                fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
                fillImg.color = KaogongTheme.GoldInlay;
            }
            else
            {
                fillImg.color = KaogongTheme.GoldInlay;
            }

            plusBtn = AddButton(parent, plusId, leftX + 614f, y, 64f, 54f, "＋", null, 28);
            var valueText = AddText("数值读数", parent, leftX + 706f, y, 96f, 52f, "", 24, TextAnchor.MiddleCenter, KaogongTheme.GoldInlay);

            return new KaogongStepperWidget
            {
                minusButton = minusBtn,
                plusButton = plusBtn,
                fillRect = fillRect,
                fillImage = fillImg,
                valueText = valueText
            };
        }
    }
}
