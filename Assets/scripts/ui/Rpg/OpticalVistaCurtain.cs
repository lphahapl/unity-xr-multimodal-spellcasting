using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>折光观景立体全屏帘黑过渡与铜鉴光圈滤镜覆盖层（Single-Pass Instanced Stereo Quad）。</summary>
    [DisallowMultipleComponent]
    public sealed class OpticalVistaCurtain : MonoBehaviour
    {
        static readonly int CurtainAlphaId = Shader.PropertyToID("_CurtainAlpha");
        static readonly int FilterStrengthId = Shader.PropertyToID("_FilterStrength");

        Camera view;
        Material overlayMaterial;
        MeshRenderer quadRenderer;
        Mesh quadMesh;
        MaterialPropertyBlock properties;
        bool subscribed;

        public float CurtainAlpha { get; private set; }
        public float FilterStrength { get; private set; }
        public bool HasQuad => quadRenderer;

        public void BindCamera(Camera targetCamera, Material material = null)
        {
            if (material) overlayMaterial = material;
            if (!targetCamera) return;
            if (view != targetCamera || !quadRenderer)
            {
                view = targetCamera;
                EnsureQuad();
            }
            else if (overlayMaterial && quadRenderer.sharedMaterial != overlayMaterial)
            {
                quadRenderer.sharedMaterial = overlayMaterial;
            }
        }

        public void SetMaterial(Material material)
        {
            if (!material) return;
            overlayMaterial = material;
            if (quadRenderer) quadRenderer.sharedMaterial = material;
        }

        public void SetWeights(float curtainAlpha, float filterStrength)
        {
            CurtainAlpha = Mathf.Clamp01(curtainAlpha);
            FilterStrength = Mathf.Clamp01(filterStrength);

            bool active = CurtainAlpha > 0.001f || FilterStrength > 0.001f;
            SetRenderSubscription(active);

            if (quadRenderer)
            {
                properties ??= new MaterialPropertyBlock();
                properties.SetFloat(CurtainAlphaId, CurtainAlpha);
                properties.SetFloat(FilterStrengthId, FilterStrength);
                quadRenderer.SetPropertyBlock(properties);
                if (!active) quadRenderer.enabled = false;
            }
        }

        public void Clear()
        {
            SetWeights(0f, 0f);
        }

        void SetRenderSubscription(bool subscribe)
        {
            if (subscribe == subscribed) return;
            subscribed = subscribe;
            if (subscribe)
            {
                RenderPipelineManager.beginCameraRendering += BeginCamera;
                RenderPipelineManager.endCameraRendering += EndCamera;
            }
            else
            {
                RenderPipelineManager.beginCameraRendering -= BeginCamera;
                RenderPipelineManager.endCameraRendering -= EndCamera;
            }
        }

        void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (quadRenderer)
                quadRenderer.enabled = camera == view && (CurtainAlpha > 0.001f || FilterStrength > 0.001f);
        }

        void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (quadRenderer && camera == view)
                quadRenderer.enabled = false;
        }

        bool EnsureQuad()
        {
            if (!view || !overlayMaterial) return false;
            if (quadRenderer && quadRenderer.transform.parent == view.transform)
            {
                quadRenderer.sharedMaterial = overlayMaterial;
                return true;
            }

            ReleaseQuad();
            var surface = new GameObject("折光观景·视野帘黑与滤镜");
            surface.transform.SetParent(view.transform, false);
            surface.transform.localPosition = Vector3.forward * Mathf.Max(1f, view.nearClipPlane + .1f);
            for (int layer = 0; layer < 32; layer++)
                if ((view.cullingMask & (1 << layer)) != 0) { surface.layer = layer; break; }

            var filter = surface.AddComponent<MeshFilter>();
            quadMesh = MakeFullscreenQuad();
            filter.sharedMesh = quadMesh;

            quadRenderer = surface.AddComponent<MeshRenderer>();
            quadRenderer.enabled = false;
            quadRenderer.sharedMaterial = overlayMaterial;
            quadRenderer.shadowCastingMode = ShadowCastingMode.Off;
            quadRenderer.receiveShadows = false;
            quadRenderer.lightProbeUsage = LightProbeUsage.Off;
            quadRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            quadRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            quadRenderer.allowOcclusionWhenDynamic = false;
            properties ??= new MaterialPropertyBlock();
            return true;
        }

        static Mesh MakeFullscreenQuad()
        {
            var mesh = new Mesh
            {
                name = "折光观景·双眼全屏片",
                vertices = new[]
                {
                    new Vector3(-1f, -1f, 0f),
                    new Vector3(1f, -1f, 0f),
                    new Vector3(1f, 1f, 0f),
                    new Vector3(-1f, 1f, 0f)
                },
                triangles = new[] { 0, 2, 1, 0, 3, 2 }
            };
            mesh.UploadMeshData(true);
            return mesh;
        }

        void ReleaseQuad()
        {
            if (quadRenderer)
            {
                quadRenderer.enabled = false;
                if (Application.isPlaying) Destroy(quadRenderer.gameObject);
                else DestroyImmediate(quadRenderer.gameObject);
            }
            if (quadMesh)
            {
                if (Application.isPlaying) Destroy(quadMesh);
                else DestroyImmediate(quadMesh);
            }
            quadRenderer = null;
            quadMesh = null;
        }

        void OnDisable()
        {
            SetRenderSubscription(false);
            CurtainAlpha = 0f;
            FilterStrength = 0f;
            ReleaseQuad();
        }

        void OnDestroy()
        {
            SetRenderSubscription(false);
            ReleaseQuad();
        }
    }
}
