using System;
using UnityEngine;

namespace NarutoVR.LoreBook
{
    public enum LoreBookTurnPhase
    {
        Idle = 0,
        Dragging = 1,
        SettlingBack = 2,
        SettlingForward = 3
    }

    /// <summary>
    /// 封装的物理典籍总控脚本：
    /// - 持有书文本 ScriptableObject（LoreBookDataSO）与每页厚度（pageThickness）；
    /// - 维护左半部分（leftSheetCount）与右半部分（rightSheetCount）张数并实时缩放书叠厚度；
    /// - 装配左右两侧远取翻页器（LoreBookPageGrabber）与首张吸附位；
    /// - 强制执行“圆心角严格大于 90° 才激活吸附，未过 90° 或中途松手自然回落”的物理规则。
    /// </summary>
    public sealed class LoreBookController : MonoBehaviour
    {
        [Header("一、书本配置与厚度")]
        [InspectorName("典籍内容 SO")]
        public LoreBookDataSO bookData;

        [InspectorName("手势与翻页物理 SO")]
        public LoreBookGestureConfigSO gestureConfig;

        [InspectorName("单张纸页厚度（米）"), Min(0.0002f)]
        public float pageThickness = 0.003f;

        [InspectorName("左半部分页（张）数")]
        [SerializeField] private int leftSheetCount = 1;

        [InspectorName("右半部分页（张）数")]
        [SerializeField] private int rightSheetCount = 7;

        [Header("二、音效资源")]
        public AudioClip openBookClip;
        public AudioClip closeBookClip;
        public AudioClip pageTurnClip;
        public AudioClip snapArmClip;

        [Header("三、子组件引用（可自动装配）")]
        [SerializeField] private LoreBookPageRenderer pageRenderer;
        [SerializeField] private LoreBookPageGrabber leftGrabber;
        [SerializeField] private LoreBookPageGrabber rightGrabber;
        [SerializeField] private LoreBookPageMesh turningSheetMesh;
        [SerializeField] private AudioSource audioSource;

        private Transform leftCoverTransform;
        private Transform rightCoverTransform;
        private Transform spineTransform;
        private Transform leftStackBlock;
        private Transform rightStackBlock;
        private Transform leftTopPageQuad;
        private Transform rightTopPageQuad;
        private Renderer leftTopPageRenderer;
        private Renderer rightTopPageRenderer;
        private Renderer leftStackBlockRenderer;
        private Renderer rightStackBlockRenderer;
        private Renderer turningSheetRenderer;
        private BoxCollider gazeCollider;

        private LoreBookGestureConfigSO runtimeConfig;
        private Material coverMat;
        private Material accentMat;
        private Material paperEdgeMat;
        private Material leftPageMat;
        private Material rightPageMat;
        private Material turnFrontMat;
        private Material turnBackMat;

        private bool geometryReady;
        private int activeSheetIndex = -1;
        private float angularVelocityDeg;
        private float activeGrabV = 0.4f;
        private bool suppressTurnSound;

        public int LeftSheetCount => leftSheetCount;
        public int RightSheetCount => rightSheetCount;
        public int TotalSheetCount => bookData ? bookData.TotalSheetCount : Mathf.Max(1, leftSheetCount + rightSheetCount);
        public float PageThickness => bookData ? bookData.ResolvePageThickness(pageThickness) : Mathf.Max(0.0002f, pageThickness);
        public float PageWidth => bookData ? bookData.pageWidth : 0.21f;
        public float PageHeight => bookData ? bookData.pageHeight : 0.29f;
        public float SpineHalfGap => (bookData ? bookData.spineGap : 0.008f) * 0.5f;
        public float CoverThickness => bookData ? bookData.coverThickness : 0.0045f;

        public LoreBookPageGrabber LeftGrabber => leftGrabber;
        public LoreBookPageGrabber RightGrabber => rightGrabber;
        public LoreBookPageMesh TurningSheetMesh => turningSheetMesh;
        public BoxCollider GazeCollider => gazeCollider;
        public Texture LeftPageTexture => leftPageMat && leftPageMat.HasProperty("_BaseMap") ? leftPageMat.GetTexture("_BaseMap") : null;
        public Texture RightPageTexture => rightPageMat && rightPageMat.HasProperty("_BaseMap") ? rightPageMat.GetTexture("_BaseMap") : null;

        public LoreBookTurnPhase TurnPhase { get; private set; } = LoreBookTurnPhase.Idle;
        public LoreBookSide ActiveTurnSide { get; private set; } = LoreBookSide.Right;
        public float CurrentTurnAngleDeg { get; private set; }
        public float CurrentWorldThetaDeg =>
            ActiveTurnSide == LoreBookSide.Right ? CurrentTurnAngleDeg : 180f - CurrentTurnAngleDeg;
        public bool IsTurning => TurnPhase != LoreBookTurnPhase.Idle;
        public bool IsSnapArmed { get; private set; }

        public float LeftStackTopY =>
            CoverThickness + Mathf.Max(0.0004f, DisplayedLeftSheets * PageThickness);
        public float RightStackTopY =>
            CoverThickness + Mathf.Max(0.0004f, DisplayedRightSheets * PageThickness);

        private int DisplayedLeftSheets
        {
            get
            {
                if (IsTurning && ActiveTurnSide == LoreBookSide.Left)
                {
                    return Mathf.Max(0, leftSheetCount - 1);
                }
                return leftSheetCount;
            }
        }

        private int DisplayedRightSheets
        {
            get
            {
                if (IsTurning && ActiveTurnSide == LoreBookSide.Right)
                {
                    return Mathf.Max(0, rightSheetCount - 1);
                }
                return rightSheetCount;
            }
        }

        public LoreBookGestureConfigSO ActiveConfig
        {
            get
            {
                if (!runtimeConfig)
                {
                    runtimeConfig = gestureConfig
                        ? Instantiate(gestureConfig)
                        : ScriptableObject.CreateInstance<LoreBookGestureConfigSO>();
                    runtimeConfig.name = (gestureConfig ? gestureConfig.name : "LoreBookGestureConfig") + "_Runtime";
                }
                return runtimeConfig;
            }
        }

        public event Action<LoreBookSide, int, int> OnPageTurnCommitted;

        private void Awake()
        {
            InitializeBook();
        }

        private void Start()
        {
            if (pageRenderer)
            {
                pageRenderer.ClearCache();
            }
            RefreshSpreadVisuals();
        }

        private void Update()
        {
            StepPhysics(Time.deltaTime);
        }

        private void OnDestroy()
        {
            if (runtimeConfig)
            {
                Destroy(runtimeConfig);
                runtimeConfig = null;
            }
            DestroyMat(ref coverMat);
            DestroyMat(ref accentMat);
            DestroyMat(ref paperEdgeMat);
            DestroyMat(ref leftPageMat);
            DestroyMat(ref rightPageMat);
            DestroyMat(ref turnFrontMat);
            DestroyMat(ref turnBackMat);
        }

        public void InitializeBook()
        {
            if (bookData)
            {
                pageThickness = bookData.ResolvePageThickness(pageThickness);
                int total = bookData.TotalSheetCount;
                leftSheetCount = Mathf.Clamp(
                    leftSheetCount <= 0 && rightSheetCount <= 0 ? bookData.initialLeftSheets : leftSheetCount,
                    0,
                    total);
                rightSheetCount = total - leftSheetCount;
            }
            EnsureBookGeometry();
            RefreshSpreadVisuals();
        }

        /// <summary>强制校准左右页叠张数（供章节初始化或测试复位使用）。</summary>
        public void ForceSetSheetSplit(int targetLeftSheets)
        {
            int total = TotalSheetCount;
            TurnPhase = LoreBookTurnPhase.Idle;
            IsSnapArmed = false;
            CurrentTurnAngleDeg = 0f;
            angularVelocityDeg = 0f;
            activeSheetIndex = -1;
            leftSheetCount = Mathf.Clamp(targetLeftSheets, 0, total);
            rightSheetCount = total - leftSheetCount;
            EnsureBookGeometry();
            if (turningSheetMesh)
            {
                turningSheetMesh.gameObject.SetActive(false);
            }
            if (leftGrabber) leftGrabber.SetSnapVisual(false, 0f);
            if (rightGrabber) rightGrabber.SetSnapVisual(false, 0f);
            RefreshSpreadVisuals();
        }

        public bool CanStartTurnFrom(LoreBookSide sourceSide)
        {
            if (IsTurning)
            {
                return false;
            }
            return sourceSide == LoreBookSide.Right ? rightSheetCount > 0 : leftSheetCount > 0;
        }

        /// <summary>
        /// 从指定侧顶层掀起一张物理纸页（支持左半部分回翻或右半部分前翻）。
        /// </summary>
        public bool TryBeginTurn(LoreBookSide sourceSide, float grabVNormalized = 0.4f)
        {
            if (!CanStartTurnFrom(sourceSide))
            {
                return false;
            }
            EnsureBookGeometry();

            ActiveTurnSide = sourceSide;
            TurnPhase = LoreBookTurnPhase.Dragging;
            CurrentTurnAngleDeg = 0f;
            angularVelocityDeg = 0f;
            IsSnapArmed = false;
            activeGrabV = Mathf.Clamp01(grabVNormalized);
            suppressTurnSound = false;

            // 第 s 张纸页的正面（2*s）恒朝右侧，背面（2*s+1）恒朝左侧
            activeSheetIndex = sourceSide == LoreBookSide.Right ? leftSheetCount : leftSheetCount - 1;

            // 先把来源叠显示张数减 1 并刷新下方露出的页码，再激活弯曲纸页
            RefreshSpreadVisuals();

            if (pageRenderer && bookData)
            {
                Texture2D frontTex = pageRenderer.GetOrRenderPage(bookData, activeSheetIndex * 2);
                Texture2D backTex = pageRenderer.GetOrRenderPage(bookData, activeSheetIndex * 2 + 1);
                SetTexture(turnFrontMat, frontTex, Color.white);
                SetTexture(turnBackMat, backTex, Color.white);
            }

            if (turningSheetMesh)
            {
                turningSheetMesh.gameObject.SetActive(true);
                turningSheetMesh.UpdateBend(
                    CurrentWorldThetaDeg,
                    LeftStackTopY,
                    RightStackTopY,
                    0f,
                    ActiveConfig.pageBendStrength,
                    activeGrabV);
            }

            return true;
        }

        /// <summary>
        /// 抓取拖动期间更新翻页圆心角，严格检验 >90° 吸附阈值并实时弯曲网格。
        /// </summary>
        public void UpdateDragTurn(float targetTurnAngleDeg, float dt, float grabVNormalized)
        {
            if (TurnPhase != LoreBookTurnPhase.Dragging)
            {
                return;
            }

            activeGrabV = Mathf.Clamp01(grabVNormalized);
            float clamped = Mathf.Clamp(targetTurnAngleDeg, 0f, 180f);
            float safeDt = Mathf.Max(0.001f, dt);
            float prev = CurrentTurnAngleDeg;

            // 轻微顺滑抗手抖
            float smooth = 1f - Mathf.Exp(-24f * safeDt);
            CurrentTurnAngleDeg = Mathf.Lerp(prev, clamped, smooth);
            float worldVel = ((ActiveTurnSide == LoreBookSide.Right ? CurrentTurnAngleDeg : 180f - CurrentTurnAngleDeg)
                            - (ActiveTurnSide == LoreBookSide.Right ? prev : 180f - prev)) / safeDt;
            angularVelocityDeg = Mathf.Clamp(worldVel, -540f, 540f);

            EvaluateSnapState();

            if (turningSheetMesh)
            {
                turningSheetMesh.UpdateBend(
                    CurrentWorldThetaDeg,
                    LeftStackTopY,
                    RightStackTopY,
                    angularVelocityDeg,
                    ActiveConfig.pageBendStrength,
                    activeGrabV);
            }

            // 拖至贴近目标侧（>= 160°）且已激活吸附时直接顺势合拢完成翻页
            if (IsSnapArmed && CurrentTurnAngleDeg >= ActiveConfig.snapAutoCompleteAngleDeg)
            {
                BeginSettleForward();
            }
        }

        /// <summary>
        /// 用户中途突然松手（或丢失手部追踪超过宽限期）：
        /// 圆心角 <= 90° 自然回落到 0° 原位；圆心角 > 90° 触发第一张吸附并顺势落向 180°。
        /// </summary>
        public void ReleaseTurn()
        {
            if (TurnPhase != LoreBookTurnPhase.Dragging)
            {
                return;
            }

            if (CurrentTurnAngleDeg > ActiveConfig.snapTriggerAngleDeg)
            {
                BeginSettleForward();
            }
            else
            {
                BeginSettleBack();
            }
        }

        /// <summary>
        /// 可选回退：仅当配置启用 enableTapToTurnFallback 时，允许点击/轻捏直接引导完整翻页。
        /// </summary>
        public bool TryTapTurn(LoreBookSide sourceSide)
        {
            if (!ActiveConfig.enableTapToTurnFallback)
            {
                return false;
            }
            if (!TryBeginTurn(sourceSide, 0.35f))
            {
                return false;
            }

            // 直接设定初始向上越脊速度，由物理循环完整滑过弯曲拱峰落到 180°
            IsSnapArmed = true;
            TurnPhase = LoreBookTurnPhase.SettlingForward;
            CurrentTurnAngleDeg = 4f;
            angularVelocityDeg = ActiveTurnSide == LoreBookSide.Right ? 260f : -260f;
            GetDestinationGrabber().SetSnapVisual(true, 1f);
            return true;
        }

        /// <summary>推进松手回落/吸附物理（可由 Update 自动调用，也可由测试帧精确步进）。</summary>
        public void StepPhysics(float dt)
        {
            if (TurnPhase != LoreBookTurnPhase.SettlingBack && TurnPhase != LoreBookTurnPhase.SettlingForward)
            {
                return;
            }

            float clampedDt = Mathf.Clamp(dt, 0.0005f, 0.04f);
            LoreBookGestureConfigSO cfg = ActiveConfig;

            // 以“来源侧翻开角 turnAngleDeg ∈ [0..180]”积分力矩与阻尼
            float turnVel = ActiveTurnSide == LoreBookSide.Right ? angularVelocityDeg : -angularVelocityDeg;
            float cosAngle = Mathf.Cos(CurrentTurnAngleDeg * Mathf.Deg2Rad);

            if (TurnPhase == LoreBookTurnPhase.SettlingBack)
            {
                // 重力把未过 90° 的页片拉回 0°；禁止任何正速度越过 90°
                float gravityTorque = -cfg.releaseGravityAccelDeg * Mathf.Max(0.22f, Mathf.Abs(cosAngle));
                float accel = gravityTorque - cfg.releaseAngularDamping * turnVel;
                turnVel = Mathf.Min(turnVel + accel * clampedDt, -35f);
                CurrentTurnAngleDeg += turnVel * clampedDt;

                angularVelocityDeg = ActiveTurnSide == LoreBookSide.Right ? turnVel : -turnVel;

                if (CurrentTurnAngleDeg <= 0.5f)
                {
                    CancelTurnAtOrigin();
                    return;
                }
            }
            else
            {
                // 过 90° 后重力顺坡滑落 + 目标侧第一张吸附力
                float gravityTorque = cfg.releaseGravityAccelDeg * Mathf.Max(0.22f, Mathf.Abs(cosAngle));
                float pullTorque = cfg.releaseSnapPullAccelDeg;
                float accel = gravityTorque + pullTorque - cfg.releaseAngularDamping * turnVel;
                turnVel = Mathf.Max(turnVel + accel * clampedDt, 65f);
                CurrentTurnAngleDeg += turnVel * clampedDt;

                angularVelocityDeg = ActiveTurnSide == LoreBookSide.Right ? turnVel : -turnVel;
                GetDestinationGrabber().SetSnapVisual(true, Mathf.InverseLerp(90f, 180f, CurrentTurnAngleDeg));

                if (CurrentTurnAngleDeg >= 179.5f)
                {
                    CommitTurnAtDestination();
                    return;
                }
            }

            if (turningSheetMesh)
            {
                turningSheetMesh.UpdateBend(
                    CurrentWorldThetaDeg,
                    LeftStackTopY,
                    RightStackTopY,
                    angularVelocityDeg,
                    cfg.pageBendStrength,
                    activeGrabV);
            }
        }

        public void PlayOpenSound() => PlayClip(openBookClip);
        public void PlayCloseSound() => PlayClip(closeBookClip);

        private void BeginSettleBack()
        {
            TurnPhase = LoreBookTurnPhase.SettlingBack;
            IsSnapArmed = false;
            float turnVel = ActiveTurnSide == LoreBookSide.Right ? angularVelocityDeg : -angularVelocityDeg;
            // 未到 90° 松手立即剥夺前进惯性，避免回弹假动作越线
            turnVel = Mathf.Clamp(turnVel, -ActiveConfig.maxReleaseCarryVelocityDeg, 0f);
            angularVelocityDeg = ActiveTurnSide == LoreBookSide.Right ? turnVel : -turnVel;
            GetDestinationGrabber().SetSnapVisual(false, 0f);
        }

        private void BeginSettleForward()
        {
            bool wasArmed = IsSnapArmed;
            TurnPhase = LoreBookTurnPhase.SettlingForward;
            IsSnapArmed = true;
            if (!wasArmed && !suppressTurnSound)
            {
                PlayClip(snapArmClip);
            }
            float turnVel = ActiveTurnSide == LoreBookSide.Right ? angularVelocityDeg : -angularVelocityDeg;
            turnVel = Mathf.Clamp(turnVel, 40f, ActiveConfig.maxReleaseCarryVelocityDeg);
            angularVelocityDeg = ActiveTurnSide == LoreBookSide.Right ? turnVel : -turnVel;
            GetDestinationGrabber().SetSnapVisual(true, Mathf.InverseLerp(90f, 180f, CurrentTurnAngleDeg));
        }

        private void EvaluateSnapState()
        {
            bool wasArmed = IsSnapArmed;
            IsSnapArmed = CurrentTurnAngleDeg > ActiveConfig.snapTriggerAngleDeg;
            float progress = IsSnapArmed
                ? Mathf.InverseLerp(ActiveConfig.snapTriggerAngleDeg, 180f, CurrentTurnAngleDeg)
                : 0f;
            GetDestinationGrabber().SetSnapVisual(IsSnapArmed, progress);

            if (!wasArmed && IsSnapArmed)
            {
                PlayClip(snapArmClip);
            }
        }

        private LoreBookPageGrabber GetDestinationGrabber()
        {
            return ActiveTurnSide == LoreBookSide.Right ? leftGrabber : rightGrabber;
        }

        private void CancelTurnAtOrigin()
        {
            TurnPhase = LoreBookTurnPhase.Idle;
            IsSnapArmed = false;
            CurrentTurnAngleDeg = 0f;
            angularVelocityDeg = 0f;
            activeSheetIndex = -1;
            if (turningSheetMesh)
            {
                turningSheetMesh.gameObject.SetActive(false);
            }
            if (leftGrabber) leftGrabber.SetSnapVisual(false, 0f);
            if (rightGrabber) rightGrabber.SetSnapVisual(false, 0f);
            RefreshSpreadVisuals();
        }

        private void CommitTurnAtDestination()
        {
            LoreBookSide completedFrom = ActiveTurnSide;
            if (completedFrom == LoreBookSide.Right)
            {
                leftSheetCount = Mathf.Min(TotalSheetCount, leftSheetCount + 1);
                rightSheetCount = TotalSheetCount - leftSheetCount;
            }
            else
            {
                leftSheetCount = Mathf.Max(0, leftSheetCount - 1);
                rightSheetCount = TotalSheetCount - leftSheetCount;
            }

            TurnPhase = LoreBookTurnPhase.Idle;
            IsSnapArmed = false;
            CurrentTurnAngleDeg = 0f;
            angularVelocityDeg = 0f;
            activeSheetIndex = -1;

            if (turningSheetMesh)
            {
                turningSheetMesh.gameObject.SetActive(false);
            }
            if (leftGrabber) leftGrabber.SetSnapVisual(false, 0f);
            if (rightGrabber) rightGrabber.SetSnapVisual(false, 0f);

            RefreshSpreadVisuals();
            PlayClip(pageTurnClip);
            OnPageTurnCommitted?.Invoke(completedFrom, leftSheetCount, rightSheetCount);
        }

        private void PlayClip(AudioClip clip)
        {
            if (audioSource && clip)
            {
                audioSource.PlayOneShot(clip, 0.85f);
            }
        }

        /// <summary>
        /// 同步更新左右页叠厚度、书口纹理平铺、两侧首张页面内容以及两侧抓页碰撞体高度。
        /// </summary>
        public void RefreshSpreadVisuals()
        {
            if (!geometryReady)
            {
                return;
            }

            float w = PageWidth;
            float h = PageHeight;
            float halfGap = SpineHalfGap;
            float covT = CoverThickness;
            float t = PageThickness;

            int dispLeft = DisplayedLeftSheets;
            int dispRight = DisplayedRightSheets;
            float leftStackH = Mathf.Max(0.0004f, dispLeft * t);
            float rightStackH = Mathf.Max(0.0004f, dispRight * t);

            leftStackBlock.localPosition = new Vector3(-(halfGap + w * 0.5f), covT + leftStackH * 0.5f, 0f);
            leftStackBlock.localScale = new Vector3(w, leftStackH, h);

            rightStackBlock.localPosition = new Vector3(halfGap + w * 0.5f, covT + rightStackH * 0.5f, 0f);
            rightStackBlock.localScale = new Vector3(w, rightStackH, h);

            leftTopPageQuad.localPosition = new Vector3(-(halfGap + w * 0.5f), covT + leftStackH + 0.0003f, 0f);
            rightTopPageQuad.localPosition = new Vector3(halfGap + w * 0.5f, covT + rightStackH + 0.0003f, 0f);

            if (paperEdgeMat && paperEdgeMat.HasProperty("_BaseMap"))
            {
                float avgSheets = Mathf.Max(2f, Mathf.Max(dispLeft, dispRight) * 1.5f);
                paperEdgeMat.SetTextureScale("_BaseMap", new Vector2(1f, avgSheets));
            }

            // 左侧顶页：第 dispLeft 张纸的背面 = 2*dispLeft - 1；为 0 时显示前封里 (-1)
            // 右侧顶页：第 dispRight 对应的张号 = (IsTurning && Right ? leftSheetCount + 1 : leftSheetCount)
            int leftLogicalIndex = dispLeft > 0 ? (dispLeft * 2 - 1) : -1;
            int rightSheetIdx = (IsTurning && ActiveTurnSide == LoreBookSide.Right)
                ? leftSheetCount + 1
                : leftSheetCount;
            int rightLogicalIndex = rightSheetIdx < TotalSheetCount ? (rightSheetIdx * 2) : -2;

            if (pageRenderer && bookData)
            {
                SetTexture(leftPageMat, pageRenderer.GetOrRenderPage(bookData, leftLogicalIndex), bookData.paperColor);
                SetTexture(rightPageMat, pageRenderer.GetOrRenderPage(bookData, rightLogicalIndex), bookData.paperColor);
            }

            UpdateGrabberLayout(leftGrabber, LoreBookSide.Left, covT + leftStackH);
            UpdateGrabberLayout(rightGrabber, LoreBookSide.Right, covT + rightStackH);
        }

        private void UpdateGrabberLayout(LoreBookPageGrabber grabber, LoreBookSide side, float topY)
        {
            if (!grabber || !grabber.grabCollider)
            {
                return;
            }

            float w = PageWidth;
            float h = PageHeight;
            float halfGap = SpineHalfGap;
            float pad = ActiveConfig.grabColliderPadding;
            float sign = side == LoreBookSide.Right ? 1f : -1f;

            grabber.transform.localPosition = Vector3.zero;
            grabber.grabCollider.center = new Vector3(sign * (halfGap + w * 0.5f + pad * 0.35f), topY + 0.004f, 0f);
            grabber.grabCollider.size = new Vector3(w + pad, 0.042f, h + pad * 2f);

            if (grabber.firstSheetSnapAnchor)
            {
                grabber.firstSheetSnapAnchor.localPosition = new Vector3(sign * (halfGap + w), topY + 0.001f, 0f);
            }
            if (grabber.snapEdgeVisual)
            {
                grabber.snapEdgeVisual.transform.localPosition = new Vector3(sign * (halfGap + w - 0.003f), topY + 0.0012f, 0f);
                grabber.snapEdgeVisual.transform.localScale = new Vector3(0.006f, 0.0022f, h * 0.94f);
            }
        }

        /// <summary>生成或重新校验完整书本硬件几何、材质与左右抓取器。</summary>
        public void EnsureBookGeometry()
        {
            if (geometryReady && leftGrabber && rightGrabber && turningSheetMesh)
            {
                return;
            }

            geometryReady = true;

            if (!pageRenderer)
            {
                pageRenderer = GetComponent<LoreBookPageRenderer>();
                if (!pageRenderer) pageRenderer = gameObject.AddComponent<LoreBookPageRenderer>();
            }
            if (!audioSource)
            {
                audioSource = GetComponent<AudioSource>();
                if (!audioSource)
                {
                    audioSource = gameObject.AddComponent<AudioSource>();
                    audioSource.spatialBlend = 0.65f;
                    audioSource.playOnAwake = false;
                }
            }

            // 清理并重建轻量子层级（保持预制体或场景内重复构建幂等）
            Transform visualRoot = transform.Find("BookGeometry");
            if (visualRoot)
            {
                if (Application.isPlaying) Destroy(visualRoot.gameObject);
                else DestroyImmediate(visualRoot.gameObject);
            }

            var rootGo = new GameObject("BookGeometry");
            rootGo.transform.SetParent(transform, false);

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? litShader;

            Color covCol = bookData ? bookData.coverColor : new Color(0.145f, 0.112f, 0.088f, 1f);
            Color accCol = bookData ? bookData.spineAccentColor : new Color(0.722f, 0.573f, 0.298f, 1f);
            Color papCol = bookData ? bookData.paperColor : new Color(0.89f, 0.867f, 0.816f, 1f);

            coverMat = MakeMat(litShader, covCol, 0.18f);
            accentMat = MakeMat(litShader, accCol, 0.55f);
            paperEdgeMat = MakeMat(litShader, papCol, 0.05f);
            if (pageRenderer.PageEdgeTexture && paperEdgeMat.HasProperty("_BaseMap"))
            {
                paperEdgeMat.SetTexture("_BaseMap", pageRenderer.PageEdgeTexture);
            }

            leftPageMat = MakeMattePaperMat(litShader);
            rightPageMat = MakeMattePaperMat(litShader);
            turnFrontMat = MakeMattePaperMat(litShader);
            turnBackMat = MakeMattePaperMat(litShader);

            float w = PageWidth;
            float h = PageHeight;
            float halfGap = SpineHalfGap;
            float covT = CoverThickness;
            float overhang = bookData ? bookData.coverOverhang : 0.009f;

            // 1. 书壳与书脊
            float covW = w + overhang;
            float covH = h + overhang * 2f;
            leftCoverTransform = CreateBlock("LeftCover", rootGo.transform,
                new Vector3(-(halfGap + covW * 0.5f), covT * 0.5f, 0f),
                new Vector3(covW, covT, covH), coverMat);
            rightCoverTransform = CreateBlock("RightCover", rootGo.transform,
                new Vector3(halfGap + covW * 0.5f, covT * 0.5f, 0f),
                new Vector3(covW, covT, covH), coverMat);
            spineTransform = CreateBlock("SpineBridge", rootGo.transform,
                new Vector3(0f, covT * 0.45f, 0f),
                new Vector3(halfGap * 2.2f, covT * 0.9f, covH), accentMat);

            // 2. 左右页叠厚度块与顶面正文平面
            leftStackBlock = CreateBlock("LeftPageStack", rootGo.transform, Vector3.zero, Vector3.one, paperEdgeMat);
            rightStackBlock = CreateBlock("RightPageStack", rootGo.transform, Vector3.zero, Vector3.one, paperEdgeMat);
            leftStackBlockRenderer = leftStackBlock.GetComponent<Renderer>();
            rightStackBlockRenderer = rightStackBlock.GetComponent<Renderer>();

            leftTopPageQuad = CreateTopQuad("LeftTopPage", rootGo.transform, w, h, leftPageMat);
            rightTopPageQuad = CreateTopQuad("RightTopPage", rootGo.transform, w, h, rightPageMat);
            leftTopPageRenderer = leftTopPageQuad.GetComponent<Renderer>();
            rightTopPageRenderer = rightTopPageQuad.GetComponent<Renderer>();

            // 3. 物理翻页曲面网格
            var turnGo = new GameObject("TurningSheet");
            turnGo.transform.SetParent(rootGo.transform, false);
            turningSheetMesh = turnGo.AddComponent<LoreBookPageMesh>();
            turningSheetRenderer = turnGo.GetComponent<MeshRenderer>();
            turningSheetRenderer.sharedMaterials = new[] { turnFrontMat, turnBackMat };
            turningSheetMesh.Initialize(w, h, halfGap, bookData ? bookData.spineArchHeight : 0.032f);
            turnGo.SetActive(false);

            // 4. 左右独立远取翻页抓取器与第一张吸附点
            leftGrabber = CreateGrabber("LeftPageGrabber", rootGo.transform, LoreBookSide.Left, unlitShader, accCol);
            rightGrabber = CreateGrabber("RightPageGrabber", rootGo.transform, LoreBookSide.Right, unlitShader, accCol);

            // 5. 凝视探测整书碰撞盒
            gazeCollider = rootGo.AddComponent<BoxCollider>();
            gazeCollider.isTrigger = true;
            gazeCollider.center = new Vector3(0f, covT + 0.02f, 0f);
            gazeCollider.size = new Vector3((w + overhang) * 2f + halfGap * 2f, 0.09f, h + overhang * 2f);
        }

        private LoreBookPageGrabber CreateGrabber(
            string objName,
            Transform parent,
            LoreBookSide side,
            Shader unlitShader,
            Color accentColor)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(parent, false);
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;

            var anchor = new GameObject("FirstSheetSnapAnchor").transform;
            anchor.SetParent(go.transform, false);

            var edgeGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            edgeGo.name = "FirstSheetSnapVisual";
            edgeGo.transform.SetParent(go.transform, false);
            var col = edgeGo.GetComponent<Collider>();
            if (col)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            var rend = edgeGo.GetComponent<MeshRenderer>();
            rend.sharedMaterial = MakeTransparentMat(unlitShader, accentColor);

            var grabber = go.AddComponent<LoreBookPageGrabber>();
            grabber.Configure(this, side, box, anchor, rend, accentColor);
            return grabber;
        }

        private static Transform CreateBlock(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var c = go.GetComponent<Collider>();
            if (c)
            {
                if (Application.isPlaying) Destroy(c);
                else DestroyImmediate(c);
            }
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        private static Transform CreateTopQuad(string name, Transform parent, float width, float height, Material mat)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);

            float hw = width * 0.5f;
            float hh = height * 0.5f;
            var mesh = new Mesh { name = name + "_QuadMesh" };
            mesh.vertices = new[]
            {
                new Vector3(-hw, 0f, -hh),
                new Vector3(-hw, 0f,  hh),
                new Vector3( hw, 0f,  hh),
                new Vector3( hw, 0f, -hh)
            };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f)
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();

            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        private static Material MakeMat(Shader shader, Color color, float smoothness)
        {
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }

        private static Material MakeMattePaperMat(Shader shader)
        {
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_SpecularHighlights"))
            {
                mat.SetFloat("_SpecularHighlights", 0f);
                mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            }
            if (mat.HasProperty("_EnvironmentReflections"))
            {
                mat.SetFloat("_EnvironmentReflections", 0f);
                mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            }
            return mat;
        }

        private static Material MakeTransparentMat(Shader unlitShader, Color color)
        {
            var mat = new Material(unlitShader);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.renderQueue = 3000;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            return mat;
        }

        private static void SetTexture(Material mat, Texture tex, Color fallbackColor)
        {
            if (!mat) return;
            if (tex)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            }
            else
            {
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", fallbackColor);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", fallbackColor);
            }
        }

        private static void DestroyMat(ref Material mat)
        {
            if (mat)
            {
                if (Application.isPlaying) Destroy(mat);
                else DestroyImmediate(mat);
                mat = null;
            }
        }
    }
}
