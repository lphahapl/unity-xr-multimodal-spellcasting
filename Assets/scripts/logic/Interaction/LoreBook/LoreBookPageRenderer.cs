using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.LoreBook
{
    /// <summary>
    /// 离线 UI 烘焙渲染器：使用 ScreenSpaceCamera + 单张非 MSAA 临时 RenderTexture，
    /// 预热中文字形并强制重建布局后拷贝至不可变 Texture2D 缓存。
    /// 每页仅渲染一次且各页互不覆盖，彻底避免曲面翻页网格 Z-Fighting 与延迟帧脏贴图问题。
    /// </summary>
    public sealed class LoreBookPageRenderer : MonoBehaviour
    {
        public const int TextureWidth = 512;
        public const int TextureHeight = 704;

        private readonly Dictionary<int, Texture2D> pageCache = new Dictionary<int, Texture2D>();
        private Font cjkFont;
        private Camera renderCamera;
        private Canvas renderCanvas;
        private RectTransform canvasRect;
        private RectTransform contentRect;
        private RenderTexture scratchRT;

        private Image bgImage;
        private Image[] outerBorderLines;
        private Image[] innerBorderLines;
        private Image accentRuleImage;
        private Image sealBgImage;
        private Image illustrationImage;
        private Text chapterText;
        private Text titleText;
        private Text bodyText;
        private Text footnoteText;
        private Text pageNumberText;
        private Text sealText;
        private Texture2D pageEdgeTexture;
        private bool initialized;

        public Texture2D PageEdgeTexture
        {
            get
            {
                if (!pageEdgeTexture)
                {
                    pageEdgeTexture = BuildPageEdgeTexture();
                }
                return pageEdgeTexture;
            }
        }

        private void Awake()
        {
            EnsureRig();
        }

        private void OnDestroy()
        {
            ClearCache();
            if (scratchRT)
            {
                scratchRT.Release();
                Destroy(scratchRT);
                scratchRT = null;
            }
            if (pageEdgeTexture)
            {
                Destroy(pageEdgeTexture);
                pageEdgeTexture = null;
            }
            if (renderCanvas && renderCanvas.gameObject)
            {
                Destroy(renderCanvas.gameObject);
                renderCanvas = null;
            }
            if (renderCamera && renderCamera.gameObject)
            {
                Destroy(renderCamera.gameObject);
                renderCamera = null;
            }
        }

        public void ClearCache()
        {
            foreach (var kv in pageCache)
            {
                if (kv.Value)
                {
                    Destroy(kv.Value);
                }
            }
            pageCache.Clear();
        }

        /// <summary>
        /// 获取指定逻辑页的只读 Texture2D；-1 为前封里，-2 为后封里，0..N-1 为正文页。
        /// </summary>
        public Texture2D GetOrRenderPage(LoreBookDataSO data, int logicalPageIndex)
        {
            if (!data)
            {
                return null;
            }
            EnsureRig();

            if (pageCache.TryGetValue(logicalPageIndex, out Texture2D existing) && existing)
            {
                return existing;
            }

            ApplyContentToCanvas(data, logicalPageIndex);

            // 预热当前页全部中文字形，确保首帧立即入字库图集
            WarmFontCharacters(chapterText);
            WarmFontCharacters(titleText);
            WarmFontCharacters(bodyText);
            WarmFontCharacters(footnoteText);
            WarmFontCharacters(pageNumberText);
            WarmFontCharacters(sealText);

            renderCamera.enabled = true;
            renderCamera.targetTexture = scratchRT;
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
            LayoutRebuilder.ForceRebuildLayoutImmediate(canvasRect);
            Canvas.ForceUpdateCanvases();
            renderCamera.Render();
            renderCamera.targetTexture = null;
            renderCamera.enabled = false;

            var tex = new Texture2D(TextureWidth, TextureHeight, TextureFormat.RGBA32, true)
            {
                name = $"LoreBookPage_{logicalPageIndex}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 4
            };

            RenderTexture prevActive = RenderTexture.active;
            RenderTexture.active = scratchRT;
            tex.ReadPixels(new Rect(0, 0, TextureWidth, TextureHeight), 0, 0, false);
            tex.Apply(true, false);
            RenderTexture.active = prevActive;

            pageCache[logicalPageIndex] = tex;
            return tex;
        }

        private static void WarmFontCharacters(Text txt)
        {
            if (!txt || !txt.font || string.IsNullOrEmpty(txt.text)) return;
            txt.font.RequestCharactersInTexture(txt.text, txt.fontSize, txt.fontStyle);
        }

        private void ApplyContentToCanvas(LoreBookDataSO data, int logicalPageIndex)
        {
            Color paper = data.paperColor;
            Color ink = data.inkColor;
            Color bronze = data.spineAccentColor;
            Color seal = data.sealColor;

            bgImage.color = paper;
            TintLines(outerBorderLines, bronze);
            TintLines(innerBorderLines, new Color(bronze.r, bronze.g, bronze.b, 0.55f));
            accentRuleImage.color = bronze;
            sealBgImage.color = new Color(seal.r, seal.g, seal.b, 0.14f);
            sealText.color = seal;
            chapterText.color = bronze;
            titleText.color = ink;
            bodyText.color = ink;
            footnoteText.color = new Color(ink.r, ink.g, ink.b, 0.72f);
            pageNumberText.color = new Color(ink.r, ink.g, ink.b, 0.72f);

            if (logicalPageIndex == -1)
            {
                chapterText.text = data.bookSubtitle;
                titleText.text = data.bookTitle;
                bodyText.text = string.IsNullOrEmpty(data.innerFrontCoverNote)
                    ? "考工藏卷"
                    : data.innerFrontCoverNote;
                footnoteText.text = "扉页 · 考工司监制";
                pageNumberText.text = "扉页";
                sealText.text = string.IsNullOrEmpty(data.authorSeal) ? "考工" : data.authorSeal;
                illustrationImage.gameObject.SetActive(false);
                return;
            }

            if (logicalPageIndex == -2)
            {
                chapterText.text = "卷尾";
                titleText.text = "考工跋语";
                bodyText.text = string.IsNullOrEmpty(data.innerBackCoverNote)
                    ? "卷终。"
                    : data.innerBackCoverNote;
                footnoteText.text = "后封里";
                pageNumberText.text = "终页";
                sealText.text = string.IsNullOrEmpty(data.authorSeal) ? "考工" : data.authorSeal;
                illustrationImage.gameObject.SetActive(false);
                return;
            }

            LoreBookPageData page = data.GetPage(logicalPageIndex);
            if (page == null)
            {
                chapterText.text = "余白";
                titleText.text = data.bookTitle;
                bodyText.text = "此页留白，待后世工匠补录。";
                footnoteText.text = "";
                pageNumberText.text = $"第 {logicalPageIndex + 1} 页";
                sealText.text = string.IsNullOrEmpty(data.authorSeal) ? "考工" : data.authorSeal;
                illustrationImage.gameObject.SetActive(false);
                return;
            }

            chapterText.text = string.IsNullOrEmpty(page.chapterTag) ? data.bookSubtitle : page.chapterTag;
            titleText.text = string.IsNullOrEmpty(page.pageTitle) ? data.bookTitle : page.pageTitle;
            bodyText.text = page.bodyText ?? "";
            footnoteText.text = page.footnote ?? "";
            pageNumberText.text = $"第 {logicalPageIndex + 1} / {Mathf.Max(1, data.pages.Count)} 页";
            sealText.text = string.IsNullOrEmpty(data.authorSeal) ? "考工" : data.authorSeal;

            if (page.illustration)
            {
                illustrationImage.sprite = page.illustration;
                illustrationImage.preserveAspect = true;
                illustrationImage.gameObject.SetActive(true);
            }
            else
            {
                illustrationImage.gameObject.SetActive(false);
            }
        }

        private void EnsureRig()
        {
            if (initialized && renderCamera && renderCanvas && scratchRT)
            {
                return;
            }
            initialized = true;

            cjkFont = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
            if (!cjkFont)
            {
                cjkFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            scratchRT = new RenderTexture(TextureWidth, TextureHeight, 16, RenderTextureFormat.ARGB32)
            {
                name = "LoreBook_ScratchPageRT",
                antiAliasing = 1,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            scratchRT.Create();

            var camGo = new GameObject("LoreBook_OffscreenPageCam");
            camGo.hideFlags = HideFlags.DontSave;
            camGo.transform.position = new Vector3(0f, -320f, -10f);
            camGo.transform.rotation = Quaternion.identity;

            renderCamera = camGo.AddComponent<Camera>();
            renderCamera.enabled = false;
            renderCamera.orthographic = true;
            renderCamera.orthographicSize = TextureHeight * 0.5f;
            renderCamera.aspect = (float)TextureWidth / TextureHeight;
            renderCamera.nearClipPlane = 0.1f;
            renderCamera.farClipPlane = 50f;
            renderCamera.clearFlags = CameraClearFlags.SolidColor;
            renderCamera.backgroundColor = new Color(0.89f, 0.867f, 0.816f, 1f);
            renderCamera.cullingMask = 1 << 5; // UI layer

            var canvasGo = new GameObject("LoreBook_OffscreenPageCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.hideFlags = HideFlags.DontSave;
            canvasGo.layer = 5;

            renderCanvas = canvasGo.GetComponent<Canvas>();
            renderCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            renderCanvas.worldCamera = renderCamera;
            renderCanvas.planeDistance = 10f;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;

            canvasRect = canvasGo.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(TextureWidth, TextureHeight);

            bgImage = CreateImage("Background", canvasRect, Color.white);
            Stretch(bgImage.rectTransform, 0f);

            outerBorderLines = CreateOutlineLines("OuterBorder", canvasRect, 18f, 3f);
            innerBorderLines = CreateOutlineLines("InnerBorder", canvasRect, 28f, 1.5f);

            contentRect = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup)).GetComponent<RectTransform>();
            contentRect.gameObject.layer = 5;
            contentRect.SetParent(canvasRect, false);
            Stretch(contentRect, 44f);
            var vlg = contentRect.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            chapterText = CreateText("Chapter", contentRect, 20, FontStyle.Bold, TextAnchor.MiddleLeft);
            chapterText.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;

            titleText = CreateText("Title", contentRect, 32, FontStyle.Bold, TextAnchor.UpperLeft);
            titleText.gameObject.AddComponent<LayoutElement>().preferredHeight = 76f;

            accentRuleImage = CreateImage("Rule", contentRect, Color.white);
            accentRuleImage.gameObject.AddComponent<LayoutElement>().preferredHeight = 3f;

            illustrationImage = CreateImage("Illustration", contentRect, Color.white);
            var illuLe = illustrationImage.gameObject.AddComponent<LayoutElement>();
            illuLe.preferredHeight = 140f;
            illustrationImage.gameObject.SetActive(false);

            bodyText = CreateText("Body", contentRect, 24, FontStyle.Normal, TextAnchor.UpperLeft);
            bodyText.lineSpacing = 1.24f;
            var bodyLe = bodyText.gameObject.AddComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;

            var footerGo = new GameObject("Footer", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            footerGo.layer = 5;
            var footerRect = footerGo.GetComponent<RectTransform>();
            footerRect.SetParent(contentRect, false);
            footerGo.AddComponent<LayoutElement>().preferredHeight = 42f;
            var hlg = footerGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            footnoteText = CreateText("Footnote", footerRect, 18, FontStyle.Normal, TextAnchor.MiddleLeft);
            footnoteText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            sealBgImage = CreateImage("Seal", footerRect, Color.red);
            var sealLe = sealBgImage.gameObject.AddComponent<LayoutElement>();
            sealLe.preferredWidth = 92f;
            sealLe.preferredHeight = 34f;
            sealText = CreateText("SealText", sealBgImage.rectTransform, 17, FontStyle.Bold, TextAnchor.MiddleCenter);
            Stretch(sealText.rectTransform, 2f);

            pageNumberText = CreateText("PageNum", footerRect, 19, FontStyle.Bold, TextAnchor.MiddleRight);
            pageNumberText.gameObject.AddComponent<LayoutElement>().preferredWidth = 122f;
        }

        private Image CreateImage(string name, RectTransform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = 5;
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private Image[] CreateOutlineLines(string name, RectTransform parent, float inset, float thickness)
        {
            var container = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            container.gameObject.layer = 5;
            container.SetParent(parent, false);
            Stretch(container, inset);

            var top = CreateImage("Top", container, Color.white);
            top.rectTransform.anchorMin = new Vector2(0f, 1f);
            top.rectTransform.anchorMax = new Vector2(1f, 1f);
            top.rectTransform.pivot = new Vector2(0.5f, 1f);
            top.rectTransform.sizeDelta = new Vector2(0f, thickness);

            var bottom = CreateImage("Bottom", container, Color.white);
            bottom.rectTransform.anchorMin = new Vector2(0f, 0f);
            bottom.rectTransform.anchorMax = new Vector2(1f, 0f);
            bottom.rectTransform.pivot = new Vector2(0.5f, 0f);
            bottom.rectTransform.sizeDelta = new Vector2(0f, thickness);

            var left = CreateImage("Left", container, Color.white);
            left.rectTransform.anchorMin = new Vector2(0f, 0f);
            left.rectTransform.anchorMax = new Vector2(0f, 1f);
            left.rectTransform.pivot = new Vector2(0f, 0.5f);
            left.rectTransform.sizeDelta = new Vector2(thickness, 0f);

            var right = CreateImage("Right", container, Color.white);
            right.rectTransform.anchorMin = new Vector2(1f, 0f);
            right.rectTransform.anchorMax = new Vector2(1f, 1f);
            right.rectTransform.pivot = new Vector2(1f, 0.5f);
            right.rectTransform.sizeDelta = new Vector2(thickness, 0f);

            return new[] { top, bottom, left, right };
        }

        private static void TintLines(Image[] lines, Color color)
        {
            if (lines == null) return;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i]) lines[i].color = color;
            }
        }

        private Text CreateText(string name, RectTransform parent, int size, FontStyle style, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.layer = 5;
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            var txt = go.GetComponent<Text>();
            txt.font = cjkFont;
            txt.fontSize = size;
            txt.fontStyle = style;
            txt.alignment = anchor;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.supportRichText = false;
            txt.raycastTarget = false;
            return txt;
        }

        private static void Stretch(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        private static Texture2D BuildPageEdgeTexture()
        {
            const int w = 32;
            const int h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = "LoreBook_PageEdgeStripes",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            var cols = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float t = (float)y / h;
                float band = Mathf.Sin(t * Mathf.PI * 2f * 4f);
                float shade = band > 0.72f ? 0.83f : (band < -0.72f ? 0.96f : 0.91f);
                var c = new Color(0.86f * shade, 0.82f * shade, 0.75f * shade, 1f);
                for (int x = 0; x < w; x++)
                {
                    cols[y * w + x] = c;
                }
            }
            tex.SetPixels(cols);
            tex.Apply(true, false);
            return tex;
        }
    }
}
