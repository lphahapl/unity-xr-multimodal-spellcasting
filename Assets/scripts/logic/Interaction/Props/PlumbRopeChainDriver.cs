using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 悬锤 6–8 根骨骼蒙皮麻绳链驱动器：
    /// 结合 Verlet 柔性约束与 PlumbPendulumInteractable 的摆动/抓拉状态，
    /// 使绳体在重力、抓拉与摆动惯性下自然弯折拉直，末端铜锤同步贴合切向垂挂。
    /// </summary>
    public class PlumbRopeChainDriver : MonoBehaviour
    {
        [Header("一、骨骼链与锚点引用")]
        [InspectorName("悬锤摆动交互体")] public PlumbPendulumInteractable pendulum;
        [InspectorName("顶部固定挂环")] public Transform topAnchor;
        [InspectorName("垂锤目标锚点（PlumbBobAnchor）")] public Transform bobAnchor;
        [InspectorName("铜锤视觉节点（跟随末端骨骼）")] public Transform bobVisual;
        [InspectorName("铜锤顶部挂孔相对铜锤视觉原点的本地偏置")] public Vector3 bobVisualTopOffset = Vector3.zero;
        [InspectorName("绳索骨骼链（由顶到底 6~8 根）")] public Transform[] ropeBones;

        [Header("二、柔性绳物理参数")]
        [InspectorName("绳段总长（米）"), Min(0.05f)] public float ropeLength = 0.20f;
        [InspectorName("重力加速度（米/秒²）"), Min(0.1f)] public float gravity = 9.81f;
        [InspectorName("速度阻尼"), Range(0.80f, 0.999f)] public float damping = 0.94f;
        [InspectorName("末端跟随刚度"), Range(0.1f, 1f)] public float endFollowWeight = 0.92f;
        [InspectorName("约束迭代次数"), Range(2, 16)] public int constraintIterations = 8;

        Vector3[] currPos;
        Vector3[] prevPos;
        bool initialized;

        public int BoneCount => ropeBones != null ? ropeBones.Length : 0;
        public bool IsInitialized => initialized;

        public Vector3 GetBoneWorldPosition(int index)
        {
            if (ropeBones == null || index < 0 || index >= ropeBones.Length || !ropeBones[index])
                return transform.position;
            return ropeBones[index].position;
        }

        protected virtual void Awake()
        {
            InitializeChain();
        }

        protected virtual void OnEnable()
        {
            InitializeChain();
        }

        protected virtual void LateUpdate()
        {
            StepSimulation(Time.deltaTime);
        }

        /// <summary>按当前顶部锚点与末端挂点重置所有绳骨位置。</summary>
        public void InitializeChain()
        {
            if (ropeBones == null || ropeBones.Length < 2)
            {
                initialized = false;
                return;
            }

            int n = ropeBones.Length;
            if (currPos == null || currPos.Length != n)
            {
                currPos = new Vector3[n];
                prevPos = new Vector3[n];
            }

            Vector3 start = ResolveTopWorldPos();
            Vector3 end = ResolveTargetEndWorldPos(start);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                Vector3 p = Vector3.Lerp(start, end, t);
                currPos[i] = p;
                prevPos[i] = p;
            }

            initialized = true;
            ApplyBoneTransforms();
        }

        /// <summary>推进一帧绳骨 Verlet 物理与约束求解；供 LateUpdate 与自动化校验确定性调用。</summary>
        public void StepSimulation(float deltaTime)
        {
            if (ropeBones == null || ropeBones.Length < 2) return;
            if (!initialized || currPos == null || currPos.Length != ropeBones.Length)
                InitializeChain();

            int n = ropeBones.Length;
            float dt = Mathf.Clamp(deltaTime, 0.0001f, 0.04f);
            float segLen = Mathf.Max(0.005f, ropeLength / (n - 1));
            Vector3 start = ResolveTopWorldPos();
            Vector3 targetEnd = ResolveTargetEndWorldPos(start);

            // 1. 顶部锚点固定
            currPos[0] = start;
            prevPos[0] = start;

            // 2. 中间骨骼 Verlet 积分（重力 + 惯性阻尼）
            Vector3 gravStep = Vector3.down * (gravity * dt * dt);
            for (int i = 1; i < n; i++)
            {
                Vector3 vel = (currPos[i] - prevPos[i]) * damping;
                prevPos[i] = currPos[i];
                currPos[i] += vel + gravStep;
            }

            // 3. 末端骨骼柔和追踪悬锤位置（抓拉时紧跟手部，自由摆动时耦合摆锤惯性）
            float follow = pendulum && pendulum.IsGrabbed ? 1f : endFollowWeight;
            currPos[n - 1] = Vector3.Lerp(currPos[n - 1], targetEnd, follow);

            // 4. 长度约束迭代（松弛保持定长绳索）
            int iters = Mathf.Clamp(constraintIterations, 2, 16);
            for (int it = 0; it < iters; it++)
            {
                currPos[0] = start;
                if (pendulum && pendulum.IsGrabbed)
                    currPos[n - 1] = targetEnd;

                for (int i = 0; i < n - 1; i++)
                {
                    Vector3 delta = currPos[i + 1] - currPos[i];
                    float dist = delta.magnitude;
                    if (dist < 1e-5f)
                    {
                        delta = Vector3.down * segLen;
                        dist = segLen;
                    }
                    float diff = (dist - segLen) / dist;

                    bool pinA = i == 0;
                    bool pinB = (i + 1 == n - 1) && pendulum && pendulum.IsGrabbed;
                    if (pinA && pinB) continue;
                    if (pinA)
                    {
                        currPos[i + 1] -= delta * diff;
                    }
                    else if (pinB)
                    {
                        currPos[i] += delta * diff;
                    }
                    else
                    {
                        Vector3 corr = delta * (0.5f * diff);
                        currPos[i] += corr;
                        currPos[i + 1] -= corr;
                    }
                }
            }

            currPos[0] = start;
            ApplyBoneTransforms();
        }

        Vector3 ResolveTopWorldPos()
        {
            if (topAnchor) return topAnchor.position;
            if (pendulum && pendulum.pendulumPivot) return pendulum.pendulumPivot.position;
            return transform.position;
        }

        Vector3 ResolveTargetEndWorldPos(Vector3 topWorld)
        {
            if (bobAnchor)
            {
                Vector3 toBob = bobAnchor.position - topWorld;
                if (toBob.sqrMagnitude > 1e-6f)
                {
                    // 绳末端挂在铜锤上端环口，按 ropeLength 沿枢轴到垂锤方向定位
                    return topWorld + toBob.normalized * ropeLength;
                }
            }
            return topWorld + Vector3.down * ropeLength;
        }

        void ApplyBoneTransforms()
        {
            int n = ropeBones.Length;
            Vector3 refForward = topAnchor ? topAnchor.forward : transform.forward;
            if (refForward.sqrMagnitude < 1e-4f) refForward = Vector3.forward;

            for (int i = 0; i < n; i++)
            {
                Transform bone = ropeBones[i];
                if (!bone) continue;

                Vector3 downDir;
                if (i < n - 1)
                    downDir = currPos[i + 1] - currPos[i];
                else
                    downDir = currPos[i] - currPos[i - 1];

                if (downDir.sqrMagnitude < 1e-6f)
                    downDir = Vector3.down;
                else
                    downDir.Normalize();

                Vector3 upAxis = -downDir;
                Vector3 fwd = Vector3.ProjectOnPlane(refForward, upAxis);
                if (fwd.sqrMagnitude < 1e-4f)
                    fwd = Vector3.ProjectOnPlane(Vector3.right, upAxis);
                fwd.Normalize();

                bone.SetPositionAndRotation(currPos[i], Quaternion.LookRotation(fwd, upAxis));
            }

            if (bobVisual && n >= 2)
            {
                Vector3 endDir = currPos[n - 1] - currPos[n - 2];
                if (endDir.sqrMagnitude < 1e-6f) endDir = Vector3.down;
                else endDir.Normalize();

                Vector3 upAxis = -endDir;
                Vector3 fwd = Vector3.ProjectOnPlane(refForward, upAxis);
                if (fwd.sqrMagnitude < 1e-4f)
                    fwd = Vector3.ProjectOnPlane(Vector3.right, upAxis);
                fwd.Normalize();

                Quaternion rot = Quaternion.LookRotation(fwd, upAxis);
                bobVisual.SetPositionAndRotation(currPos[n - 1] - rot * bobVisualTopOffset, rot);
            }
        }

        /// <summary>
        /// 生成沿 -Y 方向（0 -> -ropeLength）带平滑骨骼权重的蒙皮圆柱麻绳 Mesh；
        /// 骨骼位于 Y = 0, -L/(N-1), ..., -L，可直接供 SkinnedMeshRenderer 与 AssetDatabase 持久化复用。
        /// </summary>
        public static Mesh BuildProceduralRopeMesh(int boneCount, float length, float radius = 0.0055f, int radialSides = 8, int ringsPerSegment = 2)
        {
            int bones = Mathf.Clamp(boneCount, 4, 12);
            int sides = Mathf.Max(6, radialSides);
            int rings = (bones - 1) * Mathf.Max(1, ringsPerSegment) + 1;
            int vertCount = rings * (sides + 1);

            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var weights = new BoneWeight[vertCount];

            for (int r = 0; r < rings; r++)
            {
                float vFrac = r / (float)(rings - 1);
                float y = -vFrac * length;
                float boneFloat = vFrac * (bones - 1);
                int b0 = Mathf.Clamp(Mathf.FloorToInt(boneFloat), 0, bones - 1);
                int b1 = Mathf.Clamp(b0 + 1, 0, bones - 1);
                float w1 = b0 == b1 ? 0f : Mathf.Clamp01(boneFloat - b0);
                float w0 = 1f - w1;

                // 微微上粗下细，贴合真实编织麻绳垂坠质感
                float ringRadius = radius * Mathf.Lerp(1.06f, 0.90f, vFrac);
                for (int s = 0; s <= sides; s++)
                {
                    float uFrac = s / (float)sides;
                    float theta = uFrac * Mathf.PI * 2f;
                    float cx = Mathf.Cos(theta);
                    float sz = Mathf.Sin(theta);
                    int idx = r * (sides + 1) + s;

                    vertices[idx] = new Vector3(cx * ringRadius, y, sz * ringRadius);
                    normals[idx] = new Vector3(cx, 0f, sz);
                    uvs[idx] = new Vector2(uFrac, vFrac * 4f);
                    weights[idx] = new BoneWeight
                    {
                        boneIndex0 = b0,
                        weight0 = w0,
                        boneIndex1 = b1,
                        weight1 = w1
                    };
                }
            }

            int quadCount = (rings - 1) * sides;
            var triangles = new int[quadCount * 6];
            int ti = 0;
            for (int r = 0; r < rings - 1; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int i0 = r * (sides + 1) + s;
                    int i1 = i0 + 1;
                    int i2 = (r + 1) * (sides + 1) + s;
                    int i3 = i2 + 1;

                    triangles[ti++] = i0;
                    triangles[ti++] = i1;
                    triangles[ti++] = i2;

                    triangles[ti++] = i1;
                    triangles[ti++] = i3;
                    triangles[ti++] = i2;
                }
            }

            var bindposes = new Matrix4x4[bones];
            for (int b = 0; b < bones; b++)
            {
                float by = -(b / (float)(bones - 1)) * length;
                bindposes[b] = Matrix4x4.TRS(new Vector3(0f, -by, 0f), Quaternion.identity, Vector3.one);
            }

            var mesh = new Mesh { name = $"PlumbRope_{bones}Bone" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.boneWeights = weights;
            mesh.bindposes = bindposes;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }
    }
}
