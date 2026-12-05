using System;
using UnityEngine;

namespace NarutoVR.Interaction
{
    /// <summary>
    /// 驱动可翻阅《考工图录》古书模型：
    /// 1) 左右书页叠层随当前已翻进度动态增减物理厚度，并同步调整侧面纸纹密度；
    /// 2) 独立弯曲书页模型（BookPage_SingleLeaf）沿书脊轴心翻转，配合 CurlMid/CornerLift 形态键实现纸张拱曲与翻动效果；
    /// 3) 与外层平台建模的书脊封面（Hero_BookCoverSpine）与案台（Hero_LecternStand）彻底解耦。
    /// </summary>
    [ExecuteAlways]
    public class InteractiveTurnableBook : MonoBehaviour
    {
        [Header("书页叠层组件 (厚度可变)")]
        [SerializeField] private Transform leftStack;
        [SerializeField] private Renderer leftStackRenderer;
        [SerializeField] private Transform rightStack;
        [SerializeField] private Renderer rightStackRenderer;

        [Header("独立翻页模型与形态键")]
        [SerializeField] private Transform turningLeafPivot;
        [SerializeField] private SkinnedMeshRenderer turningLeafRenderer;
        [SerializeField] private int curlMidBlendShapeIndex = 0;
        [SerializeField] private int cornerLiftBlendShapeIndex = 1;

        [Header("页面图谱 (2页/对开页)")]
        [SerializeField] private Texture2D[] pageTextures = Array.Empty<Texture2D>();
        [SerializeField] private Texture2D paperEdgesAlbedo;

        [Header("厚度与翻阅控制")]
        [Min(0.005f)]
        [SerializeField] private float maxStackThickness = 0.042f;
        [SerializeField] private float stackBaseY = 0.0085f;
        [Range(0.04f, 0.35f)]
        [SerializeField] private float minStackScale = 0.08f;
        [Min(0)]
        [SerializeField] private int currentSpread = 1;
        [Range(0f, 1f)]
        [SerializeField] private float turnProgress = 0.28f;
        [SerializeField] private float turnSpeed = 2.4f;
        [Tooltip("是否在运行态开始时自动放平当前翻页；关闭则保持预览开启状态")]
        [SerializeField] private bool resetToFlatOnPlay = false;

        private MaterialPropertyBlock _leftFaceMpb;
        private MaterialPropertyBlock _leftEdgeMpb;
        private MaterialPropertyBlock _rightFaceMpb;
        private MaterialPropertyBlock _rightEdgeMpb;
        private MaterialPropertyBlock _leafFrontMpb;
        private MaterialPropertyBlock _leafBackMpb;

        private int _animDirection; // +1 next, -1 prev, 0 idle
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int SpineEdgeSideId = Shader.PropertyToID("_SpineEdgeSide");

        public int TotalSpreads => Mathf.Max(1, (pageTextures != null ? pageTextures.Length : 2) / 2);
        public int CurrentSpread => Mathf.Clamp(currentSpread, 0, Mathf.Max(0, TotalSpreads - 1));
        public float TurnProgress => turnProgress;

        private void Awake()
        {
            if (Application.isPlaying && resetToFlatOnPlay)
            {
                turnProgress = 0f;
            }
            ApplyBookState();
        }

        private void OnEnable()
        {
            ApplyBookState();
        }

        private void OnValidate()
        {
            currentSpread = Mathf.Clamp(currentSpread, 0, Mathf.Max(0, TotalSpreads - 1));
            turnProgress = Mathf.Clamp01(turnProgress);
            ApplyBookState();
        }

        private void Update()
        {
            if (!Application.isPlaying || _animDirection == 0) return;

            turnProgress += _animDirection * turnSpeed * Time.deltaTime;
            if (_animDirection > 0 && turnProgress >= 1f)
            {
                if (currentSpread + 1 < TotalSpreads) currentSpread++;
                turnProgress = 0f;
                _animDirection = 0;
            }
            else if (_animDirection < 0 && turnProgress <= 0f)
            {
                turnProgress = 0f;
                _animDirection = 0;
            }
            ApplyBookState();
        }

        [ContextMenu("翻到下一页")]
        public void TurnNextPage()
        {
            if (currentSpread + 1 >= TotalSpreads && turnProgress <= 0.001f) return;
            if (!Application.isPlaying)
            {
                if (currentSpread + 1 < TotalSpreads) currentSpread++;
                turnProgress = 0f;
                ApplyBookState();
                return;
            }
            _animDirection = 1;
        }

        [ContextMenu("翻回上一页")]
        public void TurnPrevPage()
        {
            if (currentSpread <= 0 && turnProgress <= 0.001f) return;
            if (!Application.isPlaying)
            {
                if (turnProgress > 0.05f) turnProgress = 0f;
                else if (currentSpread > 0) currentSpread--;
                ApplyBookState();
                return;
            }
            if (turnProgress <= 0.01f && currentSpread > 0)
            {
                currentSpread--;
                turnProgress = 0.99f;
            }
            _animDirection = -1;
        }

        [ContextMenu("预览翻页状态 (30%)")]
        public void PreviewMidTurn()
        {
            turnProgress = 0.30f;
            ApplyBookState();
        }

        public void SetSpread(int spreadIndex)
        {
            currentSpread = Mathf.Clamp(spreadIndex, 0, Mathf.Max(0, TotalSpreads - 1));
            turnProgress = 0f;
            ApplyBookState();
        }

        public void SetTurnProgress(float progress)
        {
            turnProgress = Mathf.Clamp01(progress);
            ApplyBookState();
        }

        public void ConfigureReferences(
            Transform left, Renderer leftRen,
            Transform right, Renderer rightRen,
            Transform leafPivot, SkinnedMeshRenderer leafRen,
            Texture2D[] pages, Texture2D edgeAlbedo,
            int initialSpread = 1, float initialTurnProgress = 0.28f)
        {
            leftStack = left;
            leftStackRenderer = leftRen;
            rightStack = right;
            rightStackRenderer = rightRen;
            turningLeafPivot = leafPivot;
            turningLeafRenderer = leafRen;
            if (turningLeafRenderer) turningLeafRenderer.updateWhenOffscreen = true;
            pageTextures = pages ?? Array.Empty<Texture2D>();
            paperEdgesAlbedo = edgeAlbedo;
            currentSpread = Mathf.Clamp(initialSpread, 0, Mathf.Max(0, TotalSpreads - 1));
            turnProgress = Mathf.Clamp01(initialTurnProgress);
            ResolveBlendShapeIndices();
            ApplyBookState();
        }

        private void ResolveBlendShapeIndices()
        {
            if (!turningLeafRenderer || !turningLeafRenderer.sharedMesh) return;
            var mesh = turningLeafRenderer.sharedMesh;
            int curlIdx = mesh.GetBlendShapeIndex("CurlMid");
            if (curlIdx < 0)
            {
                for (int i = 0; i < mesh.blendShapeCount; i++)
                {
                    if (mesh.GetBlendShapeName(i).Contains("CurlMid")) { curlIdx = i; break; }
                }
            }
            int cornerIdx = mesh.GetBlendShapeIndex("CornerLift");
            if (cornerIdx < 0)
            {
                for (int i = 0; i < mesh.blendShapeCount; i++)
                {
                    if (mesh.GetBlendShapeName(i).Contains("CornerLift")) { cornerIdx = i; break; }
                }
            }
            if (curlIdx >= 0) curlMidBlendShapeIndex = curlIdx;
            if (cornerIdx >= 0) cornerLiftBlendShapeIndex = cornerIdx;
        }

        public void ApplyBookState()
        {
            EnsurePropertyBlocks();
            int spreads = TotalSpreads;
            float t = Mathf.Clamp01((Mathf.Clamp(currentSpread, 0, spreads - 1) + turnProgress) / spreads);
            float leftRatio = Mathf.Lerp(minStackScale, 1f, t);
            float rightRatio = Mathf.Lerp(minStackScale, 1f, 1f - t);

            if (leftStack) leftStack.localScale = new Vector3(1f, leftRatio, 1f);
            if (rightStack) rightStack.localScale = new Vector3(1f, rightRatio, 1f);

            float leftTopY = maxStackThickness * leftRatio;
            float rightTopY = maxStackThickness * rightRatio;

            if (turningLeafPivot)
            {
                float baseTop = Mathf.Lerp(rightTopY, leftTopY, turnProgress);
                turningLeafPivot.localPosition = new Vector3(0f, stackBaseY + baseTop + 0.003f, 0f);
                // Blender +X maps to Unity -X: negative Z rotation sweeps -X up through +Y toward +X!
                turningLeafPivot.localRotation = Quaternion.Euler(0f, 0f, -turnProgress * 180f);
                turningLeafPivot.gameObject.SetActive(pageTextures != null && pageTextures.Length > 0);
            }

            if (turningLeafRenderer && turningLeafRenderer.sharedMesh)
            {
                int bsCount = turningLeafRenderer.sharedMesh.blendShapeCount;
                float curlWeight = Mathf.Sin(turnProgress * Mathf.PI) * 100f;
                float cornerWeight = turnProgress < 0.08f ? (1f - turnProgress / 0.08f) * 35f : 0f;
                if (curlMidBlendShapeIndex >= 0 && curlMidBlendShapeIndex < bsCount)
                    turningLeafRenderer.SetBlendShapeWeight(curlMidBlendShapeIndex, curlWeight);
                if (cornerLiftBlendShapeIndex >= 0 && cornerLiftBlendShapeIndex < bsCount)
                    turningLeafRenderer.SetBlendShapeWeight(cornerLiftBlendShapeIndex, cornerWeight);
            }

            ApplyPageTextures(leftRatio, rightRatio);
        }

        private void ApplyPageTextures(float leftRatio, float rightRatio)
        {
            if (pageTextures == null || pageTextures.Length == 0) return;
            int n = pageTextures.Length;
            int spread = Mathf.Clamp(currentSpread, 0, Mathf.Max(0, TotalSpreads - 1));

            Texture2D texLeft = pageTextures[Mathf.Clamp(spread * 2, 0, n - 1)];
            Texture2D texTurnFront = pageTextures[Mathf.Clamp(spread * 2 + 1, 0, n - 1)];
            Texture2D texTurnBack = pageTextures[Mathf.Clamp((spread + 1) * 2, 0, n - 1)];
            Texture2D texRight = pageTextures[Mathf.Clamp((spread + 1) * 2 + 1, 0, n - 1)];

            // Turning flat (t=0): right side shows texTurnFront -> when turning (t>0.01), underlying right stack reveals texRight!
            Texture2D rightStackFaceTex = turnProgress > 0.01f ? texRight : texTurnFront;

            if (leftStackRenderer)
            {
                if (texLeft) _leftFaceMpb.SetTexture(BaseMapId, texLeft);
                _leftFaceMpb.SetFloat(SpineEdgeSideId, 1f);
                ApplySlotBlock(leftStackRenderer, 0, _leftFaceMpb);

                if (paperEdgesAlbedo) _leftEdgeMpb.SetTexture(BaseMapId, paperEdgesAlbedo);
                _leftEdgeMpb.SetVector(BaseMapStId, new Vector4(1f, Mathf.Max(0.25f, leftRatio), 0f, 0f));
                _leftEdgeMpb.SetFloat(SpineEdgeSideId, -1f);
                ApplySlotBlock(leftStackRenderer, 1, _leftEdgeMpb);
            }

            if (rightStackRenderer)
            {
                if (rightStackFaceTex) _rightFaceMpb.SetTexture(BaseMapId, rightStackFaceTex);
                _rightFaceMpb.SetFloat(SpineEdgeSideId, 0f);
                ApplySlotBlock(rightStackRenderer, 0, _rightFaceMpb);

                if (paperEdgesAlbedo) _rightEdgeMpb.SetTexture(BaseMapId, paperEdgesAlbedo);
                _rightEdgeMpb.SetVector(BaseMapStId, new Vector4(1f, Mathf.Max(0.25f, rightRatio), 0f, 0f));
                _rightEdgeMpb.SetFloat(SpineEdgeSideId, -1f);
                ApplySlotBlock(rightStackRenderer, 1, _rightEdgeMpb);
            }

            if (turningLeafRenderer)
            {
                if (texTurnFront) _leafFrontMpb.SetTexture(BaseMapId, texTurnFront);
                _leafFrontMpb.SetFloat(SpineEdgeSideId, 0f);
                ApplySlotBlock(turningLeafRenderer, 0, _leafFrontMpb);

                if (texTurnBack) _leafBackMpb.SetTexture(BaseMapId, texTurnBack);
                _leafBackMpb.SetFloat(SpineEdgeSideId, 1f);
                ApplySlotBlock(turningLeafRenderer, 1, _leafBackMpb);
            }
        }

        private static void ApplySlotBlock(Renderer r, int slot, MaterialPropertyBlock mpb)
        {
            if (r == null || r.sharedMaterials == null || slot >= r.sharedMaterials.Length) return;
            r.SetPropertyBlock(mpb, slot);
        }

        private void EnsurePropertyBlocks()
        {
            _leftFaceMpb ??= new MaterialPropertyBlock();
            _leftEdgeMpb ??= new MaterialPropertyBlock();
            _rightFaceMpb ??= new MaterialPropertyBlock();
            _rightEdgeMpb ??= new MaterialPropertyBlock();
            _leafFrontMpb ??= new MaterialPropertyBlock();
            _leafBackMpb ??= new MaterialPropertyBlock();
        }
    }
}
