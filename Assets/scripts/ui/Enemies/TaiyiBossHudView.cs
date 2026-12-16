using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>
    /// 【太仪·负衡偶】考场首领世界空间天工金石铭牌 HUD：
    /// 悬于首领上方约 5.65m，实时展示首领名讳、当前护衡减伤 / 破衡 / 封印阶段、
    /// 气血刻尺（含 30% 封印阈值高亮）与三枚砝码归位晶符，兼容 PlayMode XR 与 EditMode 录制步进。
    /// 仅使用 Canvas / Image / Text（CanvasRenderer），零 MeshRenderer / ShaderAudit 污染。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TaiyiBossHudView : MonoBehaviour
    {
        [Header("首领世界铭牌配置")]
        [InspectorName("关联首领主控")] public TaiyiBossController boss;
        [InspectorName("相对首领中心偏移 (m)")] public Vector3 worldOffset = new(0f, 5.65f, 0f);
        [InspectorName("画布逻辑宽 (px)")] public float panelWidth = 760f;
        [InspectorName("画布逻辑高 (px)")] public float panelHeight = 166f;
        [InspectorName("世界缩放")] public float worldScale = 0.0050f;

        static readonly string[] WeightGlyphs = { "甲", "乙", "丙" };
        static readonly Color IceBlueGlow = new(0.36f, 0.94f, 1.0f, 1f);
        static readonly Color PipIdleFill = new(0.10f, 0.14f, 0.14f, 0.88f);
        static readonly Color HpFillNormal = new(0.86f, 0.30f, 0.14f, 1f);
        static readonly Color HpFillSealReady = new(0.98f, 0.62f, 0.16f, 1f);
        static readonly Color TrackBg = new(0.08f, 0.10f, 0.10f, 0.92f);

        RectTransform _root;
        CanvasGroup _group;
        Image _hpFill;
        Image _phaseBadgeBg;
        Text _phaseBadgeText;
        Text _hpReadout;
        Text _weightHeaderText;
        readonly Image[] _pipBgs = new Image[3];
        readonly Image[] _pipBorders = new Image[3];
        readonly Text[] _pipLabels = new Text[3];
        Font _font;
        Camera _cachedCam;
        float _concludedElapsed;
        bool _built;

        void Awake()
        {
            if (!boss) boss = GetComponent<TaiyiBossController>();
            EnsureBuilt();
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            SyncFromBoss(null);
        }

        public void ResetHud()
        {
            _concludedElapsed = 0f;
            if (_group) _group.alpha = 1f;
            if (Application.isPlaying)
                SyncFromBoss(null);
            else if (_root)
                _root.gameObject.SetActive(false);
        }

        public void SyncFromBoss(Camera viewerOverride = null)
        {
            if (!boss) boss = GetComponent<TaiyiBossController>();
            EnsureBuilt();
            if (!_root) return;

            if (!boss || !boss.isActiveAndEnabled)
            {
                _root.gameObject.SetActive(false);
                return;
            }

            if (boss.IsConcluded)
            {
                float dt = Application.isPlaying ? Time.deltaTime : (1f / 30f);
                _concludedElapsed += dt;
                if (_concludedElapsed >= 2.8f)
                {
                    _root.gameObject.SetActive(false);
                    return;
                }
                if (_group)
                    _group.alpha = _concludedElapsed > 1.8f ? Mathf.Clamp01(1f - (_concludedElapsed - 1.8f) / 1.0f) : 1f;
            }
            else
            {
                _concludedElapsed = 0f;
                if (_group) _group.alpha = 1f;
            }

            if (!_root.gameObject.activeSelf)
                _root.gameObject.SetActive(true);

            // Compensate for root boss transform scale (e.g. 2.25x) so world size stays strictly panelWidth * worldScale
            float parentScale = Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.y));
            _root.localScale = Vector3.one * (Mathf.Max(0.0005f, worldScale) / parentScale);

            UpdateBillboardPose(viewerOverride);

            // Read live HP, mitigation & seated counterweight state
            var activeProfile = boss.profile;
            float fallbackMaxHp = activeProfile ? Mathf.Max(1f, activeProfile.maxHealth) : 1200f;
            float hp = boss.Entity && boss.Entity.Combat != null ? boss.Entity.Combat.Health : fallbackMaxHp;
            float maxHp = boss.Entity && boss.Entity.Combat != null && boss.Entity.Combat.MaxHealth > 0f
                ? boss.Entity.Combat.MaxHealth
                : fallbackMaxHp;
            float hpRatio = Mathf.Clamp01(hp / maxHp);
            int seated = boss.SeatedWeightCount;
            int required = activeProfile ? Mathf.Max(1, activeProfile.totalRequiredWeights) : 3;
            int mitPct = Mathf.RoundToInt(boss.CurrentDamageReduction * 100f);
            float sealRatio = activeProfile ? activeProfile.suppressHealthCapRatio : 0.30f;
            bool sealThresholdReached = hpRatio <= Mathf.Clamp01(sealRatio + 0.005f);

            if (_hpFill)
            {
                var r = _hpFill.rectTransform;
                var end = new Vector2(Mathf.Lerp(0.01f, 0.99f, hpRatio), 0.86f);
                if (r.anchorMax != end)
                {
                    r.anchorMin = new Vector2(0.01f, 0.14f);
                    r.anchorMax = end;
                    r.offsetMin = r.offsetMax = Vector2.zero;
                }
                _hpFill.color = sealThresholdReached ? HpFillSealReady : HpFillNormal;
            }

            if (_hpReadout)
                _hpReadout.text = $"{Mathf.CeilToInt(hp)} / {Mathf.CeilToInt(maxHp)}";

            UpdatePhaseBadge(boss.Phase, mitPct, seated, sealThresholdReached, boss.IsConcluded);

            if (_weightHeaderText)
                _weightHeaderText.text = $"砝码归位 {seated}/{required}";

            for (int i = 0; i < 3; i++)
            {
                bool active = i < seated;
                if (_pipBorders[i]) _pipBorders[i].color = active ? IceBlueGlow : KaogongTheme.BronzeAged;
                if (_pipBgs[i]) _pipBgs[i].color = active ? new Color(0.10f, 0.36f, 0.42f, 0.95f) : PipIdleFill;
                if (_pipLabels[i]) _pipLabels[i].color = active ? new Color(0.84f, 0.98f, 1.0f, 1f) : KaogongTheme.SilkMuted;
            }
        }

        public void UpdateBillboardPose(Camera viewerOverride = null)
        {
            if (!_root || !boss) return;
            _root.position = boss.transform.position + worldOffset;
            Camera viewer = viewerOverride != null && viewerOverride.gameObject.activeInHierarchy
                ? viewerOverride
                : null;
            if (!viewer)
            {
                if (!_cachedCam || !_cachedCam.isActiveAndEnabled) _cachedCam = Camera.main;
                viewer = _cachedCam;
            }
            if (viewer)
            {
                Vector3 fromEye = _root.position - viewer.transform.position;
                if (fromEye.sqrMagnitude > 0.00001f)
                {
                    Vector3 up = Vector3.Cross(Vector3.up, fromEye.normalized).sqrMagnitude > 0.0001f ? Vector3.up : Vector3.forward;
                    _root.rotation = Quaternion.LookRotation(fromEye, up);
                }
            }
        }

        void UpdatePhaseBadge(TaiyiBossPhase phase, int mitPct, int seated, bool sealReady, bool concluded)
        {
            if (!_phaseBadgeText || !_phaseBadgeBg) return;

            string text;
            Color badgeColor;
            Color textColor;

            if (concluded)
            {
                text = phase == TaiyiBossPhase.Sealed ? "考场大衡已定 · 封印完成" : "机关失能 · 战局已定";
                badgeColor = new Color(0.14f, 0.28f, 0.24f, 0.95f);
                textColor = KaogongTheme.GoldInlay;
            }
            else if (phase == TaiyiBossPhase.SuppressedParalyzed)
            {
                text = sealReady ? "大衡压制 · 速绘【封印符】！" : "大衡压制 · 攻核心削血至30%";
                badgeColor = new Color(0.10f, 0.30f, 0.38f, 0.95f);
                textColor = IceBlueGlow;
            }
            else if (phase == TaiyiBossPhase.BreakStunned)
            {
                text = "破衡硬直 · 携坠落砝码归台";
                badgeColor = new Color(0.32f, 0.20f, 0.08f, 0.95f);
                textColor = KaogongTheme.GoldInlay;
            }
            else if (phase == TaiyiBossPhase.MechanicCharge)
            {
                text = $"胸口弱点敞开 · 攻核打断 (减伤{mitPct}%)";
                badgeColor = new Color(0.38f, 0.14f, 0.10f, 0.95f);
                textColor = new Color(1.0f, 0.80f, 0.45f, 1f);
            }
            else
            {
                string weightTag = seated switch
                {
                    0 => "常衡护体",
                    1 => "一砝归位",
                    2 => "两砝归位",
                    _ => "三砝归位"
                };
                text = $"{weightTag} · 减伤{mitPct}%";
                badgeColor = new Color(0.12f, 0.16f, 0.15f, 0.92f);
                textColor = seated > 0 ? IceBlueGlow : KaogongTheme.JadeWarm;
            }

            _phaseBadgeText.text = text;
            _phaseBadgeText.color = textColor;
            _phaseBadgeBg.color = badgeColor;
        }

        public void EnsureBuilt()
        {
            if (_built && _root) return;

            var existing = transform.Find("Taiyi_BossHudCanvas");
            if (existing) DestroyImmediate(existing.gameObject);

            _font = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
            if (!_font) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var go = new GameObject("Taiyi_BossHudCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            go.transform.SetParent(transform, false);
            _root = (RectTransform)go.transform;
            _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0.5f);
            _root.pivot = new Vector2(0.5f, 0.5f);
            _root.sizeDelta = new Vector2(panelWidth, panelHeight);
            _root.localScale = Vector3.one * Mathf.Max(0.0005f, worldScale);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.pixelPerfect = false;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 5;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3.0f;
            scaler.referencePixelsPerUnit = 100f;

            _group = go.GetComponent<CanvasGroup>();

            // Frame background (KaogongUIAtlas Frame_Bronze_Main with lacquer fallback)
            var frameSprite = KaogongUISprites.Get("Frame_Bronze_Main");
            if (frameSprite)
            {
                var bg = MakeImage("青铜铭牌底框", _root, 0f, 0f, panelWidth, panelHeight, Color.white);
                bg.sprite = frameSprite;
                bg.type = Image.Type.Sliced;
                bg.pixelsPerUnitMultiplier = 1.65f;
            }
            else
            {
                MakeImage("青铜外框", _root, 0f, 0f, panelWidth, panelHeight, KaogongTheme.BronzeAged);
                MakeImage("玄漆底板", _root, 0f, 0f, panelWidth - 8f, panelHeight - 8f, KaogongTheme.LacquerDark);
            }

            // Subtle top gold filigree rule
            MakeImage("金饰细线", _root, 0f, panelHeight * 0.5f - 10f, panelWidth - 52f, 2f,
                new Color(KaogongTheme.GoldInlay.r, KaogongTheme.GoldInlay.g, KaogongTheme.GoldInlay.b, 0.65f));

            // Row 1: Title (left) + Phase & Mitigation pill (right)
            var title = MakeText("首领名讳", _root, -panelWidth * 0.5f + 165f, 44f, 260f, 44f,
                "太仪 · 负衡偶", 32, TextAnchor.MiddleLeft, KaogongTheme.GoldInlay);
            var outline = title.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.05f, 0.05f, 0.05f, 0.9f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var badgeHover = KaogongUISprites.Get("Button_Hover");
            _phaseBadgeBg = MakeImage("阶段护衡徽记", _root, 125f, 44f, 430f, 40f, new Color(0.12f, 0.16f, 0.15f, 0.92f));
            if (badgeHover)
            {
                _phaseBadgeBg.sprite = badgeHover;
                _phaseBadgeBg.type = Image.Type.Sliced;
                _phaseBadgeBg.pixelsPerUnitMultiplier = 2.0f;
            }
            _phaseBadgeText = MakeText("阶段护衡文字", _phaseBadgeBg.rectTransform, 0f, 0f, 410f, 38f,
                "常衡护体 · 减伤50%", 22, TextAnchor.MiddleCenter, KaogongTheme.JadeWarm);

            // Row 2: HP track + fill + numeric readout
            var trackSprite = KaogongUISprites.Get("Gauge_Track");
            var fillSprite = KaogongUISprites.Get("Gauge_Fill_Inner") ?? KaogongUISprites.Get("Gauge_Fill");
            var hpTrack = MakeImage("气血底槽", _root, -52f, -2f, 570f, 28f, TrackBg);
            if (trackSprite)
            {
                hpTrack.sprite = trackSprite;
                hpTrack.type = Image.Type.Sliced;
                hpTrack.pixelsPerUnitMultiplier = 2.0f;
                hpTrack.color = new Color(0.90f, 0.92f, 0.92f, 0.96f);
            }

            _hpFill = MakeImage("气血游标", hpTrack.rectTransform, 0f, 0f, 0f, 0f, HpFillNormal);
            _hpFill.rectTransform.anchorMin = new Vector2(0.01f, 0.14f);
            _hpFill.rectTransform.anchorMax = new Vector2(0.99f, 0.86f);
            _hpFill.rectTransform.offsetMin = _hpFill.rectTransform.offsetMax = Vector2.zero;
            if (fillSprite)
            {
                _hpFill.sprite = fillSprite;
                _hpFill.type = Image.Type.Sliced;
                _hpFill.pixelsPerUnitMultiplier = 2.0f;
            }

            _hpReadout = MakeText("气血读数", _root, 300f, -2f, 130f, 32f,
                "1200 / 1200", 22, TextAnchor.MiddleRight, KaogongTheme.JadeWarm);

            // Row 3: Counterweight progress pips (砝码归位 0/3 + 甲 乙 丙)
            _weightHeaderText = MakeText("砝码标题", _root, -225f, -46f, 200f, 34f,
                "砝码归位 0/3", 22, TextAnchor.MiddleLeft, KaogongTheme.SilkMuted);

            for (int i = 0; i < 3; i++)
            {
                float px = -65f + i * 112f;
                var border = MakeImage($"砝码框_{i}", _root, px, -46f, 94f, 34f, KaogongTheme.BronzeAged);
                var bg = MakeImage("内芯", border.rectTransform, 0f, 0f, 88f, 28f, PipIdleFill);
                var lbl = MakeText("铭文", border.rectTransform, 0f, 0f, 84f, 28f,
                    $"砝码{WeightGlyphs[i]}", 19, TextAnchor.MiddleCenter, KaogongTheme.SilkMuted);
                _pipBorders[i] = border;
                _pipBgs[i] = bg;
                _pipLabels[i] = lbl;
            }

            _root.gameObject.SetActive(false);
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

        void OnDisable()
        {
            if (_root) _root.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (_root && Application.isPlaying) Destroy(_root.gameObject);
        }
    }
}
