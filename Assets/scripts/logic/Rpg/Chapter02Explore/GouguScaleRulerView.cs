using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 【校矩双榫机关台】台面直角坐标刻度 (0..5) 与实时对位读数面板（I02）：
    /// 纯 WorldSpace Canvas + Image/Text（零 MeshRenderer 污染），与物理滑榫行程自动对齐。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GouguScaleRulerView : MonoBehaviour
    {
        [InspectorName("关联勾股机关")] public GouguTenonPuzzleInteractable puzzle;
        [InspectorName("台面画布局部高度 (m)")] public float tabletopLocalY = 0.912f;

        const float UnitsPerMeter = 1000f;
        const float CanvasSizePx = 980f;

        static readonly Color PlaqueBg = new(0.07f, 0.09f, 0.10f, 0.90f);
        static readonly Color BronzeBorder = new(0.66f, 0.52f, 0.28f, 0.95f);
        static readonly Color GoldText = new(0.95f, 0.83f, 0.52f, 1f);
        static readonly Color IdleTickColor = new(0.76f, 0.72f, 0.62f, 0.88f);
        static readonly Color IdleBadgeBg = new(0.09f, 0.11f, 0.12f, 0.86f);
        static readonly Color ActiveTickCyan = new(0.36f, 0.94f, 1.0f, 1f);
        static readonly Color ActiveBadgeFill = new(0.08f, 0.30f, 0.36f, 0.95f);
        static readonly Color SolvedGold = new(0.98f, 0.78f, 0.26f, 1f);
        static readonly Color SolvedBadgeFill = new(0.24f, 0.22f, 0.08f, 0.96f);

        RectTransform _root;
        Font _font;
        Image[] _gouTickMarks;
        Image[] _gouBadges;
        Text[] _gouLabels;
        Image[] _guTickMarks;
        Image[] _guBadges;
        Text[] _guLabels;
        readonly Image[] _knobFrameBars = new Image[4];
        Image _plaqueBorder;
        Text _coordText;
        Text _statusText;
        float _cachedGouRest, _cachedGouTarget, _cachedGuRest, _cachedGuTarget;
        int _cachedMaxTick;
        bool _built;

        void Awake()
        {
            if (!puzzle) puzzle = GetComponent<GouguTenonPuzzleInteractable>();
            EnsureBuilt();
            SyncFromPuzzle(puzzle);
        }

        public void SyncFromPuzzle(GouguTenonPuzzleInteractable target)
        {
            if (target) puzzle = target;
            if (!puzzle) puzzle = GetComponent<GouguTenonPuzzleInteractable>();
            if (!puzzle) return;

            int ticks = Mathf.Max(1, puzzle.maxTick);
            if (!_built || !_root || _cachedMaxTick != ticks ||
                !Mathf.Approximately(_cachedGouRest, puzzle.gouRestLocalX) ||
                !Mathf.Approximately(_cachedGouTarget, puzzle.gouTargetLocalX) ||
                !Mathf.Approximately(_cachedGuRest, puzzle.guRestLocalZ) ||
                !Mathf.Approximately(_cachedGuTarget, puzzle.guTargetLocalZ))
            {
                EnsureBuilt();
            }

            if (!_built || !_root) return;

            int gx = Mathf.Clamp(puzzle.GouTickValue, 0, ticks);
            int gy = Mathf.Clamp(puzzle.GuTickValue, 0, ticks);
            bool gouOk = puzzle.IsGouAligned;
            bool guOk = puzzle.IsGuAligned;
            bool unlocked = puzzle.IsKnobUnlocked;
            bool solved = puzzle.IsSolved;

            for (int i = 0; i <= ticks; i++)
            {
                bool activeX = i == gx;
                if (_gouTickMarks[i])
                    _gouTickMarks[i].color = activeX ? (solved || gouOk ? SolvedGold : ActiveTickCyan) : IdleTickColor;
                if (_gouBadges[i])
                    _gouBadges[i].color = activeX ? (solved || gouOk ? SolvedBadgeFill : ActiveBadgeFill) : IdleBadgeBg;
                if (_gouLabels[i])
                    _gouLabels[i].color = activeX ? (solved || gouOk ? SolvedGold : ActiveTickCyan) : GoldText;

                bool activeY = i == gy;
                if (_guTickMarks[i])
                    _guTickMarks[i].color = activeY ? (solved || guOk ? SolvedGold : ActiveTickCyan) : IdleTickColor;
                if (_guBadges[i])
                    _guBadges[i].color = activeY ? (solved || guOk ? SolvedBadgeFill : ActiveBadgeFill) : IdleBadgeBg;
                if (_guLabels[i])
                    _guLabels[i].color = activeY ? (solved || guOk ? SolvedGold : ActiveTickCyan) : GoldText;
            }

            for (int i = 0; i < _knobFrameBars.Length; i++)
            {
                if (_knobFrameBars[i])
                    _knobFrameBars[i].color = solved ? SolvedGold : (unlocked ? ActiveTickCyan : new Color(0.55f, 0.45f, 0.25f, 0.55f));
            }

            if (_plaqueBorder)
                _plaqueBorder.color = solved ? SolvedGold : (unlocked ? ActiveTickCyan : BronzeBorder);

            if (_coordText)
                _coordText.text = $"勾 {gx}  ·  股 {gy}";

            if (_statusText)
            {
                if (solved)
                {
                    _statusText.text = "勾股合榫 · 校矩已锁";
                    _statusText.color = SolvedGold;
                }
                else if (unlocked)
                {
                    _statusText.text = "已合勾股！请顺势旋动右下角旋钮";
                    _statusText.color = ActiveTickCyan;
                }
                else
                {
                    _statusText.text = "请推拉双榫至 勾3·股4 或 勾4·股3";
                    _statusText.color = IdleTickColor;
                }
            }
        }

        public void EnsureBuilt()
        {
            if (!puzzle) puzzle = GetComponent<GouguTenonPuzzleInteractable>();
            if (!puzzle) return;

            var existing = transform.Find("Gougu_ScaleRulerCanvas");
            if (existing) DestroyImmediate(existing.gameObject);

            _font = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
            if (!_font) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            int ticks = Mathf.Max(1, puzzle.maxTick);
            _cachedMaxTick = ticks;
            _cachedGouRest = puzzle.gouRestLocalX;
            _cachedGouTarget = puzzle.gouTargetLocalX;
            _cachedGuRest = puzzle.guRestLocalZ;
            _cachedGuTarget = puzzle.guTargetLocalZ;

            var go = new GameObject("Gougu_ScaleRulerCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            _root = (RectTransform)go.transform;
            _root.anchorMin = _root.anchorMax = _root.pivot = new Vector2(0.5f, 0.5f);
            _root.sizeDelta = new Vector2(CanvasSizePx, CanvasSizePx);
            _root.localPosition = new Vector3(0f, tabletopLocalY, 0f);
            // +90 around X maps local +X -> +X, local +Y -> +Z, and -local Z (Canvas front) -> +Y (upward).
            _root.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _root.localScale = Vector3.one / UnitsPerMeter;

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.pixelPerfect = false;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 2;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3.0f;
            scaler.referencePixelsPerUnit = 100f;

            float gouZ = puzzle.gouTenon ? puzzle.gouTenon.localPosition.z : -0.38f;
            float guX = puzzle.guTenon ? puzzle.guTenon.localPosition.x : 0.38f;
            Vector3 knobPos = puzzle.centerKnob ? puzzle.centerKnob.localPosition : new Vector3(0.38f, 0.88f, -0.38f);

            // Subtle guide rails beside the two slots
            float gouMidPx = (_cachedGouRest + _cachedGouTarget) * 0.5f * UnitsPerMeter;
            float gouSpanPx = Mathf.Abs(_cachedGouRest - _cachedGouTarget) * UnitsPerMeter + 24f;
            MakeImage("勾轴刻度线", _root, gouMidPx, (gouZ + 0.095f) * UnitsPerMeter, gouSpanPx, 3f, BronzeBorder);

            float guMidPx = (_cachedGuRest + _cachedGuTarget) * 0.5f * UnitsPerMeter;
            float guSpanPx = Mathf.Abs(_cachedGuRest - _cachedGuTarget) * UnitsPerMeter + 24f;
            MakeImage("股轴刻度线", _root, (guX - 0.095f) * UnitsPerMeter, guMidPx, 3f, guSpanPx, BronzeBorder);

            _gouTickMarks = new Image[ticks + 1];
            _gouBadges = new Image[ticks + 1];
            _gouLabels = new Text[ticks + 1];
            _guTickMarks = new Image[ticks + 1];
            _guBadges = new Image[ticks + 1];
            _guLabels = new Text[ticks + 1];

            for (int i = 0; i <= ticks; i++)
            {
                float t = i / (float)ticks;
                float gxPx = Mathf.Lerp(_cachedGouRest, _cachedGouTarget, t) * UnitsPerMeter;
                float gyRailPx = (gouZ + 0.118f) * UnitsPerMeter;
                _gouTickMarks[i] = MakeImage($"勾刻线_{i}", _root, gxPx, (gouZ + 0.095f) * UnitsPerMeter, 4f, 16f, IdleTickColor);
                _gouBadges[i] = MakeImage($"勾数徽_{i}", _root, gxPx, gyRailPx + 18f, 44f, 40f, IdleBadgeBg);
                _gouLabels[i] = MakeText($"勾数_{i}", _gouBadges[i].rectTransform, 0f, 0f, 42f, 38f, i.ToString(), 28, TextAnchor.MiddleCenter, GoldText);

                float gzPx = Mathf.Lerp(_cachedGuRest, _cachedGuTarget, t) * UnitsPerMeter;
                float gxRailPx = (guX - 0.125f) * UnitsPerMeter;
                _guTickMarks[i] = MakeImage($"股刻线_{i}", _root, (guX - 0.095f) * UnitsPerMeter, gzPx, 16f, 4f, IdleTickColor);
                _guBadges[i] = MakeImage($"股数徽_{i}", _root, gxRailPx - 20f, gzPx, 44f, 40f, IdleBadgeBg);
                _guLabels[i] = MakeText($"股数_{i}", _guBadges[i].rectTransform, 0f, 0f, 42f, 38f, i.ToString(), 28, TextAnchor.MiddleCenter, GoldText);
            }

            // Axis title tags
            MakeText("勾轴铭", _root, _cachedGouTarget * UnitsPerMeter - 82f, (gouZ + 0.136f) * UnitsPerMeter, 86f, 36f,
                "勾(X)", 24, TextAnchor.MiddleRight, GoldText);
            MakeText("股轴铭", _root, (guX - 0.145f) * UnitsPerMeter, _cachedGuTarget * UnitsPerMeter + 36f, 86f, 36f,
                "股(Z)", 24, TextAnchor.MiddleCenter, GoldText);

            // Hollow 4-bar corner knob highlight frame (does not obscure 3D bronze knob)
            float kx = knobPos.x * UnitsPerMeter;
            float kz = knobPos.z * UnitsPerMeter;
            const float halfK = 74f;
            _knobFrameBars[0] = MakeImage("旋钮框_上", _root, kx, kz + halfK, halfK * 2f + 6f, 5f, BronzeBorder);
            _knobFrameBars[1] = MakeImage("旋钮框_下", _root, kx, kz - halfK, halfK * 2f + 6f, 5f, BronzeBorder);
            _knobFrameBars[2] = MakeImage("旋钮框_左", _root, kx - halfK, kz, 5f, halfK * 2f + 6f, BronzeBorder);
            _knobFrameBars[3] = MakeImage("旋钮框_右", _root, kx + halfK, kz, 5f, halfK * 2f + 6f, BronzeBorder);

            // Quiet top-left quadrant live readout card
            _plaqueBorder = MakeImage("勾股读数边框", _root, -165f, 215f, 410f, 134f, BronzeBorder);
            var plaqueInner = MakeImage("勾股读数底板", _plaqueBorder.rectTransform, 0f, 0f, 400f, 124f, PlaqueBg);
            _coordText = MakeText("当前刻度读数", plaqueInner.rectTransform, 0f, 22f, 380f, 48f,
                "勾 0  ·  股 0", 36, TextAnchor.MiddleCenter, GoldText);
            _statusText = MakeText("对位提示", plaqueInner.rectTransform, 0f, -28f, 380f, 36f,
                "请推拉双榫至 勾3·股4 或 勾4·股3", 22, TextAnchor.MiddleCenter, IdleTickColor);

            _built = true;
        }

        Image MakeImage(string name, RectTransform parent, float x, float y, float w, float h, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(w, h);
            r.anchoredPosition = new Vector2(x, y);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        Text MakeText(string name, RectTransform parent, float x, float y, float w, float h, string content, int size, TextAnchor align, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(w, h);
            r.anchoredPosition = new Vector2(x, y);
            var txt = go.GetComponent<Text>();
            txt.font = _font;
            txt.text = content;
            txt.fontSize = size;
            txt.alignment = align;
            txt.color = color;
            txt.raycastTarget = false;
            txt.supportRichText = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            return txt;
        }
    }
}
