using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat
{
    // 以 +Z 为喷流方向。外焰沿真实三维曲面缠绕，双眼共用一张网格，不使用面向相机的贴片。
    internal sealed class SealFlameFlow : MonoBehaviour
    {
        static readonly int Flow = Shader.PropertyToID("_Flow");
        static readonly int Release = Shader.PropertyToID("_Release");
        const float AfterglowSeconds = .34f;
        static Mesh ribbons, plume;
        static Material material;
        Light strikeLight;
        static readonly int Up = Shader.PropertyToID("_RiseOS");
        MeshRenderer surface;
        MaterialPropertyBlock block;
        float age, reach, contact, pulse, releaseAge;
        bool jet, confirmed, detached;
        ParticleSystem[] layers;
        // 粒子修剪只在主线程串行执行，按活跃粒子峰值复用一份缓冲区。
        static ParticleSystem.Particle[] scratch;
        int targetId;

        internal static SealFlameFlow Attach(GameObject owner, bool sustained, float range)
        {
            if (!material) material = Resources.Load<Material>("SealFlameFlow");
            if (!material) return null;
            if (sustained && !plume) plume = BuildPlume();
            if (!sustained && !ribbons) ribbons = BuildRibbons();
            var child = new GameObject(sustained ? "龙火·回旋焰脊" : "飞炎·流火外壳");
            child.layer = owner.layer;
            child.transform.SetParent(owner.transform, false);
            // 两个原特效的缩放不同，新增焰层统一按米计算。
            child.transform.localScale = Vector3.one / Mathf.Max(0.001f, Mathf.Abs(owner.transform.localScale.x));
            child.AddComponent<MeshFilter>().sharedMesh = sustained ? plume : ribbons;
            var mesh = child.AddComponent<MeshRenderer>();
            mesh.sharedMaterial = material;
            mesh.shadowCastingMode = ShadowCastingMode.Off;
            mesh.receiveShadows = false;
            mesh.lightProbeUsage = LightProbeUsage.Off;
            mesh.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mesh.localBounds = sustained ? new Bounds(Vector3.forward * (range * .5f), new Vector3(2.3f, 2.3f, range + .8f))
                                         : new Bounds(Vector3.back * .26f, new Vector3(1.2f, 1.2f, 1.6f));
            var effect = child.AddComponent<SealFlameFlow>();
            effect.surface = mesh;
            effect.block = new MaterialPropertyBlock();
            effect.jet = sustained;
            effect.reach = range;
            effect.contact = range;
            if (sustained)
            {
                effect.layers = owner.GetComponentsInChildren<ParticleSystem>(true);
                // 喷口由立体轴芯表现，旧喷流的平面粒子在离开近眼区后再淡入。
                // 只调整运行时副本，保留原来的中远段颜色、速度、发射率和寿命。
                foreach (var layer in effect.layers)
                {
                    if (layer.TryGetComponent(out ParticleSystemRenderer renderer))
                        renderer.maxParticleSize = Mathf.Min(.04f, renderer.maxParticleSize);
                    var colour = layer.colorOverLifetime;
                    if (!colour.enabled || colour.color.mode != ParticleSystemGradientMode.Gradient) continue;
                    var source = colour.color.gradient;
                    var softStart = new Gradient();
                    softStart.SetKeys(source.colorKeys, new[]
                    {
                        new GradientAlphaKey(0,0), new GradientAlphaKey(0,.14f),
                        new GradientAlphaKey(source.Evaluate(.29f).a,.29f),
                        new GradientAlphaKey(source.Evaluate(.6f).a,.6f),
                        new GradientAlphaKey(source.Evaluate(1).a,1)
                    });
                    colour.color = softStart;
                }
                // 只在有效接触时点亮一盏无阴影的局部灯，不改环境光、曝光或目标材质。
                var reflector = new GameObject("承焰反光");
                reflector.transform.SetParent(child.transform, false);
                effect.strikeLight = reflector.AddComponent<Light>();
                effect.strikeLight.type = LightType.Point;
                effect.strikeLight.color = new Color(1f,.45f,.13f);
                effect.strikeLight.range = 1.17f;
                effect.strikeLight.shadows = LightShadows.None;
                effect.strikeLight.enabled = false;
            }
            effect.Sample(0f);
            return effect;
        }

        void OnEnable()
        {
            pulse = age = releaseAge = 0f;
            confirmed = false;
            targetId = 0;
            contact = reach;
            if (surface) Sample(0f);
        }

        // 最近表面每帧更新。只在这个目标第一次实际接受伤害时点亮焰冠。
        internal void SetSurface(float distance, bool confirmedHit, int id = 1)
        {
            contact = Mathf.Clamp(distance, 0f, reach);
            if (id != targetId || id == 0)
            {
                targetId = id;
                confirmed = false;
                pulse = 0f;
            }
            if (confirmed || !confirmedHit || id == 0 || contact < .28f) return;
            confirmed = true;
            pulse = 1f;
        }

        void LateUpdate()
        {
            if (jet) StepJet(Time.deltaTime);
        }

        // 余焰只保留曲面及衰减反光，没有发射器、触发器或技能脚本。
        internal SealFlameFlow ReleaseJet()
        {
            if (!jet || detached || !confirmed || !isActiveAndEnabled) return null;
            var tail = Instantiate(this, transform.position, transform.rotation);
            tail.name = "龙火·落点余焰";
            tail.transform.localScale = transform.lossyScale;
            tail.surface = tail.GetComponent<MeshRenderer>();
            tail.block = new MaterialPropertyBlock();
            tail.strikeLight = tail.GetComponentInChildren<Light>(true);
            tail.jet = tail.detached = tail.confirmed = true;
            tail.reach = reach;
            tail.contact = contact;
            tail.pulse = Mathf.Min(pulse, .48f);
            tail.Sample(age);
            if (strikeLight) strikeLight.enabled = false;
            confirmed = false;
            pulse = 0f;
            return tail;
        }

        internal void StepJet(float dt)
        {
            if (detached)
            {
                releaseAge += dt;
                if (releaseAge >= AfterglowSeconds)
                {
                    SkillController.FreePrepared(gameObject);
                    return;
                }
            }
            else if (contact < reach)
            {
                // 龙火四层使用世界空间模拟。删除已经穿过最近表面的粒子中心。
                Vector3 forward = transform.forward;
                Vector3 end = transform.position + contact * forward;
                foreach (var layer in layers)
                {
                    if (!layer || layer.main.simulationSpace != ParticleSystemSimulationSpace.World) continue;
                    int live = layer.particleCount;
                    if (live == 0) continue;
                    if (scratch == null || scratch.Length < live)
                        scratch = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(Mathf.Max(64, live))];
                    int count = layer.GetParticles(scratch);
                    bool changed = false;
                    for (int i = 0; i < count; i++)
                    {
                        if (Vector3.Dot(scratch[i].position - end, forward) <= 0f) continue;
                        scratch[i].remainingLifetime = -1f;
                        changed = true;
                    }
                    if (changed) layer.SetParticles(scratch, count);
                }
            }
            pulse = Mathf.MoveTowards(pulse, confirmed ? .48f : 0f, dt * 3.6f);
            Sample(age + dt);
        }

        internal void Sample(float seconds)
        {
            age = seconds;
            block.SetVector(Flow, new Vector4(age, jet ? reach : 0f, contact, pulse));
            if (jet)
            {
                float fade = detached ? Mathf.Clamp(releaseAge / AfterglowSeconds,.001f,1f) : 0f;
                block.SetFloat(Release, fade);
                block.SetVector(Up, transform.InverseTransformDirection(Vector3.up));
                if (strikeLight)
                {
                    strikeLight.enabled = confirmed && contact > .44f && pulse > 0 && fade < .74f;
                    if (strikeLight.enabled)
                    {
                        strikeLight.transform.localPosition = Vector3.forward * (contact - .33f);
                        strikeLight.intensity = (.32f + 1.45f * pulse * pulse) *
                            (1f + .088f * Mathf.Sin(age * 21f)) * (1-Mathf.SmoothStep(0,1,fade/.74f));
                    }
                }
            }
            surface.SetPropertyBlock(block);
        }

        // 轴芯、18 个独立翻涌单元、沿接触面回折的焰舌、压亮层和火星。
        // 网格只生成一次。不同单元的生命周期、位置与形变在 DragonRoll.hlsl 中计算。
        static Mesh BuildPlume()
        {
            var points = new System.Collections.Generic.List<Vector3>(3000);
            var indices = new System.Collections.Generic.List<int>(13500);
            void Patches(int first, int end, int length, int width)
            {
                for (int id = first; id < end; ++id)
                for (int row = 0; row <= length; ++row)
                for (int col = 0; col <= width; ++col)
                {
                    int i = points.Count;
                    points.Add(new Vector3((float)row/length, 2f*col/width-1f,id));
                    if (row==0 || col==0) continue;
                    int j = i-width-1;
                    indices.Add(j-1); indices.Add(j); indices.Add(i-1);
                    indices.Add(i-1); indices.Add(j); indices.Add(i);
                }
            }
            Patches(0,4,36,4);
            Patches(4,22,10,5);
            Patches(22,34,9,5);
            Patches(34,38,6,4);
            Patches(38,70,2,1);
            var mesh = new Mesh { name = "龙火·翻涌与折返", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(points);
            mesh.SetTriangles(indices, 0);
            mesh.bounds = new Bounds(Vector3.forward, Vector3.one * 4f);
            mesh.UploadMeshData(true);
            return mesh;
        }

        static Mesh BuildRibbons()
        {
            const int length = 36, width = 1;
            const int count = 20;
            var points = new Vector3[8 * (length + 1) * (width + 1) + 12 * 6];
            var indices = new int[(8 * length * width + 12 * 2) * 6];
            int v = 0, k = 0;
            for (int strip = 0; strip < count; ++strip)
            {
                int steps = strip < 8 ? length : 2;
                int across = strip < 8 ? width : 1;
                for (int t = 0; t <= steps; ++t)
                for (int s = 0; s <= across; ++s)
                {
                    points[v++] = new Vector3((float)t / steps, 2f*s/across-1f, strip);
                    if (t == 0 || s == 0) continue;
                    int prev = v-2-across;
                    indices[k++] = prev-1; indices[k++] = prev; indices[k++] = v-2;
                    indices[k++] = v-2; indices[k++] = prev; indices[k++] = v-1;
                }
            }
            var mesh = new Mesh { name = "术火·共享曲面", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = points;
            mesh.triangles = indices;
            mesh.bounds = new Bounds(Vector3.forward * .5f, Vector3.one * 4f);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
