using UnityEngine;

namespace NarutoVR.LoreBook
{
    /// <summary>
    /// 物理翻动纸页网格组件：以书脊为根，沿页宽保持弧长守恒地实时弯曲与剥离，
    /// 正反面分属两个独立子网格（背面 UV 水平镜像纠正，避免透视文字倒反）。
    /// 仅在弯曲更新时就地写入预分配顶点数组，无每帧 GC 分配。
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class LoreBookPageMesh : MonoBehaviour
    {
        public const int Columns = 20;
        public const int Rows = 10;

        private Mesh mesh;
        private Vector3[] vertices;
        private Vector3[] normals;
        private Vector2[] uvs;
        private int[] frontTris;
        private int[] backTris;
        private float pageWidth = 0.21f;
        private float pageHeight = 0.29f;
        private float spineHalfGap = 0.004f;
        private float archHeight = 0.028f;
        private bool meshReady;

        /// <summary>当前翻动页实时最高点（局部 Y，供单测检验页片真实拱起弯曲）。</summary>
        public float MaxLocalY { get; private set; }

        public void Initialize(float width, float height, float halfGap, float maxArchHeight)
        {
            pageWidth = Mathf.Max(0.08f, width);
            pageHeight = Mathf.Max(0.10f, height);
            spineHalfGap = Mathf.Max(0.001f, halfGap);
            archHeight = Mathf.Max(0.005f, maxArchHeight);

            if (!meshReady)
            {
                BuildMesh();
            }
            UpdateBend(0f, 0.005f, 0.005f, 0f, 1f, 0.4f);
        }

        private void BuildMesh()
        {
            meshReady = true;
            int vertsPerSide = (Columns + 1) * (Rows + 1);
            int totalVerts = vertsPerSide * 2;

            vertices = new Vector3[totalVerts];
            normals = new Vector3[totalVerts];
            uvs = new Vector2[totalVerts];

            for (int row = 0; row <= Rows; row++)
            {
                float v = (float)row / Rows;
                for (int col = 0; col <= Columns; col++)
                {
                    float u = (float)col / Columns;
                    int idx = row * (Columns + 1) + col;
                    uvs[idx] = new Vector2(u, v);
                    // 背面（Submesh 1）翻过 180° 落至左侧后：外侧 edge (u=1) 位于最左、书脊 (u=0) 位于最右，
                    // 故背面贴图横坐标取 (1 - u) 才能保证左侧阅读文字从左向右正显。
                    uvs[vertsPerSide + idx] = new Vector2(1f - u, v);
                }
            }

            int triIndexCount = Columns * Rows * 6;
            frontTris = new int[triIndexCount];
            backTris = new int[triIndexCount];
            int k = 0;
            for (int row = 0; row < Rows; row++)
            {
                for (int col = 0; col < Columns; col++)
                {
                    int i00 = row * (Columns + 1) + col;
                    int i01 = (row + 1) * (Columns + 1) + col;
                    int i10 = row * (Columns + 1) + (col + 1);
                    int i11 = (row + 1) * (Columns + 1) + (col + 1);

                    // +Y 法线朝上顺时针绕序
                    frontTris[k] = i00;
                    frontTris[k + 1] = i01;
                    frontTris[k + 2] = i11;
                    frontTris[k + 3] = i00;
                    frontTris[k + 4] = i11;
                    frontTris[k + 5] = i10;

                    int b00 = vertsPerSide + i00;
                    int b01 = vertsPerSide + i01;
                    int b10 = vertsPerSide + i10;
                    int b11 = vertsPerSide + i11;

                    // 背面反向绕序（0° 时朝 -Y，翻到 180° 时朝 +Y）
                    backTris[k] = b00;
                    backTris[k + 1] = b11;
                    backTris[k + 2] = b01;
                    backTris[k + 3] = b00;
                    backTris[k + 4] = b10;
                    backTris[k + 5] = b11;

                    k += 6;
                }
            }

            mesh = new Mesh
            {
                name = "LoreBook_TurningSheetMesh"
            };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.subMeshCount = 2;
            mesh.SetTriangles(frontTris, 0);
            mesh.SetTriangles(backTris, 1);

            var mf = GetComponent<MeshFilter>();
            mf.sharedMesh = mesh;
        }

        /// <summary>
        /// 更新翻动纸页网格弯曲姿态。
        /// worldThetaDeg：0° 平铺右侧书叠，90° 竖立书脊上方，180° 平铺左侧书叠。
        /// </summary>
        public void UpdateBend(
            float worldThetaDeg,
            float leftStackTopY,
            float rightStackTopY,
            float angularVelocityDeg,
            float bendStrength,
            float grabVNormalized)
        {
            if (!meshReady)
            {
                BuildMesh();
            }

            float thetaDeg = Mathf.Clamp(worldThetaDeg, 0f, 180f);
            float thetaRad = thetaDeg * Mathf.Deg2Rad;
            float archFactor = Mathf.Sin(thetaRad); // 在 90° 时最大，0° 与 180° 贴平归零
            float baseHingeX = Mathf.Lerp(spineHalfGap, -spineHalfGap, thetaDeg / 180f);
            float baseHingeY = Mathf.Lerp(rightStackTopY, leftStackTopY, thetaDeg / 180f) + 0.0007f;

            float ds = pageWidth / Columns;
            float velSignLag = -Mathf.Clamp(angularVelocityDeg / 260f, -1f, 1f) * 0.34f * bendStrength * archFactor;
            float spineStiffnessArch = (archHeight / Mathf.Max(0.10f, pageWidth)) * 1.15f * archFactor * bendStrength;
            float vGrab = Mathf.Clamp01(grabVNormalized);
            float maxY = float.NegativeInfinity;

            int vertsPerSide = (Columns + 1) * (Rows + 1);
            const float halfPaperOffset = 0.00018f;

            for (int row = 0; row <= Rows; row++)
            {
                float v = (float)row / Rows;
                float z = (v - 0.5f) * pageHeight;

                // 抓取行（手指捏住处）先导剥离，减小该行拖尾滞后并形成自然页角掀弯
                float grabWeight = 1f - Mathf.Abs(v - vGrab);
                float lagScale = Mathf.Lerp(1.18f, 0.58f, grabWeight);

                float curX = baseHingeX;
                float curY = baseHingeY;

                for (int col = 0; col <= Columns; col++)
                {
                    float u = (float)col / Columns;
                    // 靠近书脊处先呈轻微拱背，外沿随角速度产生柔韧拖尾弯曲
                    float spineLift = Mathf.Sin(u * Mathf.PI) * spineStiffnessArch;
                    float tailLag = (u * u) * velSignLag * lagScale;
                    float edgePeel = (u * u) * grabWeight * 0.10f * archFactor * bendStrength * Mathf.Sign(Mathf.Abs(velSignLag) > 0.001f ? velSignLag : -1f);
                    float localAngle = Mathf.Clamp(thetaRad + spineLift + tailLag - edgePeel * 0.25f, -0.08f, Mathf.PI + 0.08f);

                    Vector3 normal = new Vector3(-Mathf.Sin(localAngle), Mathf.Cos(localAngle), 0f).normalized;
                    Vector3 centerPos = new Vector3(curX, curY, z);

                    int idx = row * (Columns + 1) + col;
                    vertices[idx] = centerPos + normal * halfPaperOffset;
                    normals[idx] = normal;

                    vertices[vertsPerSide + idx] = centerPos - normal * halfPaperOffset;
                    normals[vertsPerSide + idx] = -normal;

                    if (centerPos.y > maxY)
                    {
                        maxY = centerPos.y;
                    }

                    if (col < Columns)
                    {
                        curX += ds * Mathf.Cos(localAngle);
                        curY += ds * Mathf.Sin(localAngle);
                    }
                }
            }

            MaxLocalY = maxY;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (mesh)
            {
                Destroy(mesh);
                mesh = null;
            }
        }
    }
}
