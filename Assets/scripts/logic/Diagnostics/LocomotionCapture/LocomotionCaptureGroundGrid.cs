using UnityEngine;

namespace NarutoVR.SealCombat.Diagnostics
{
    /// <summary>
    /// Renders a clean, zero-asset-bloat ground reference grid around origin for VR spatial grounding.
    /// </summary>
    public sealed class LocomotionCaptureGroundGrid : MonoBehaviour
    {
        public Material lineMaterial;
        [Range(4, 30)] public int halfExtentMeters = 12;
        [Range(0.5f, 4f)] public float stepMeters = 1f;

        void Start()
        {
            Material mat = lineMaterial ? lineMaterial : new Material(Shader.Find("Sprites/Default"));
            int count = Mathf.FloorToInt(halfExtentMeters / stepMeters);
            float extent = count * stepMeters;

            for (int i = -count; i <= count; i++)
            {
                float offset = i * stepMeters;
                bool major = i == 0 || i % 4 == 0;
                Color c = i == 0 ? new Color(0.25f, 0.72f, 0.95f, 0.65f) :
                          major ? new Color(0.26f, 0.34f, 0.48f, 0.5f) :
                                  new Color(0.16f, 0.21f, 0.30f, 0.35f);
                float width = i == 0 ? 0.018f : major ? 0.012f : 0.007f;

                CreateGridLine($"GridX_{i}", new Vector3(-extent, 0.002f, offset), new Vector3(extent, 0.002f, offset), mat, width, c);
                CreateGridLine($"GridZ_{i}", new Vector3(offset, 0.002f, -extent), new Vector3(offset, 0.002f, extent), mat, width, c);
            }
        }

        void CreateGridLine(string name, Vector3 a, Vector3 b, Material mat, float width, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = 2;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = mat;
            lr.startColor = color;
            lr.endColor = color;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
        }
    }
}
