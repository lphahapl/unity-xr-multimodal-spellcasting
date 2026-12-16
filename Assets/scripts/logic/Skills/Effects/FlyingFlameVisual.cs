using UnityEngine;

namespace NarutoVR.SealCombat
{
    /// <summary>玩家掌火出手时已有完整火核，短尾与持续喷流区分。共用的其他弹体保持原有成形过程。</summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MeshRenderer))]
    public sealed class FlyingFlameVisual : MonoBehaviour
    {
        const float LaunchTailLength = 2.62f, FlightTailLength = 1.85f;
        static readonly int Shape = Shader.PropertyToID("_FlameShape");
        static readonly int Coast = Shader.PropertyToID("_Coast");
        MaterialPropertyBlock properties;
        MeshRenderer body;
        Vector3 releasePosition;
        float age;
        bool sealProjectile;
        SealFlameFlow mantle;
        FeiyanCrown crown;
        SkillProjectile source;
        double startClock;
        float flightAge, cooling;
        Vector4 coast;

        void OnEnable()
        {
            body = GetComponent<MeshRenderer>();
            properties ??= new MaterialPropertyBlock();
            releasePosition = transform.position;
            age = 0;
            coast = Vector4.zero;
            flightAge = cooling = 0;
            sealProjectile = false;
            if (mantle) mantle.gameObject.SetActive(false);
            // The mesh is expanded in the shader. Include the wake in stereo culling.
            body.localBounds = new Bounds(new Vector3(0, .10f, -.92f), new Vector3(2.8f, 2.9f, 4.6f));
            SetShape(Application.isPlaying ? 0 : .62f, Application.isPlaying ? 0 : FlightTailLength);
        }

        // Seal casts have already shown the ignition at the hand before release.
        internal void LaunchFormed()
        {
            sealProjectile = true;
            coast = new Vector4(0, 0, 0, 1);
            // 散开的前焰超出普通尾流包围盒；只扩大渲染剔除范围。
            body.localBounds = new Bounds(new Vector3(0, .15f, -.30f), new Vector3(4.2f, 4.6f, 5.8f));
            if (!mantle) mantle = SealFlameFlow.Attach(gameObject, false, 0f);
            if (mantle)
            {
                mantle.gameObject.SetActive(true);
                crown = FeiyanCrown.Bind(mantle.gameObject, false);
            }
            if (TryGetComponent(out source))
            {
                source.ImpactCreated -= PlayContact;
                source.ImpactCreated += PlayContact;
                startClock = source.GameClock?.Invoke() ?? 0;
            }
            age = .24f;
            SetShape(age, 0);
        }

        internal static void PlayContact(GameObject impact)
        {
            if (impact) FeiyanCrown.Bind(impact, true);
        }

        void OnDisable()
        {
            if (source) source.ImpactCreated -= PlayContact;
            source = null;
        }

        internal void SampleFlight(float elapsed, float lifetime, float travelled)
        {
            age = .24f + elapsed;
            // 末段不缩放火团。用同一时钟在 60 ms 内让流向尾部的粒子停止再循环，
            // 之后各团随弹体向前飘散。录像取样没有 SkillProjectile，用已行路程还原速度。
            float window = Mathf.Min(.36f, Mathf.Max(.01f, lifetime*.4f));
            cooling = 1f - Mathf.Clamp01((lifetime-elapsed)/window);
            float dt = window * cooling;
            float brake = Mathf.Min(dt, .06f);
            float speed = source ? source.speed : travelled * Mathf.Abs(transform.lossyScale.x) / Mathf.Max(.001f,elapsed);
            // z 是实际走过的米数。出手时不预支尾焰；抵达耗散窗之前把弧焰放回 R03 的散焰。
            float flight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(window+.15f,window+.50f,lifetime-elapsed));
            coast = new Vector4(dt - brake * (1f - brake / .12f), Mathf.Max(0f,lifetime-elapsed) * speed,
                travelled * Mathf.Abs(transform.lossyScale.x), flight);
            SetShape(age,TailLength(travelled));
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            float travelled = Mathf.Max(0, -transform.InverseTransformPoint(releasePosition).z);
            if (source && sealProjectile)
            {
                flightAge = source.GameClock != null ? (float)(source.GameClock()-startClock)
                    : flightAge + Time.deltaTime * source.TimeFix;
                SampleFlight(flightAge,source.lifetime,travelled);
                return;
            }
            age += Time.deltaTime;
            SetShape(age, TailLength(travelled));
        }

        internal float TailLength(float travelled)
        {
            // 玩家缩放为 0.7，出手后约 0.08 秒脱离手印，稳定尾长约 0.60 m。
            if (sealProjectile)
            {
                float release = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.32f, .48f, age));
                return Mathf.Min(travelled, Mathf.Lerp(1.05f, .86f, release));
            }
            float detach = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.32f, .64f, age));
            return Mathf.Min(travelled, Mathf.Lerp(LaunchTailLength, FlightTailLength, detach));
        }

        void SetShape(float seconds, float tail)
        {
            if (sealProjectile && crown) crown.Sample(Mathf.Max(0f,seconds-.24f),1f,tail,cooling,coast);
            else if (sealProjectile && mantle) mantle.Sample(Mathf.Max(0f, seconds - .24f));
            float inflate = 1 - Mathf.Exp(-11f * Mathf.Max(0, seconds - .025f));
            float headRadius = Mathf.Lerp(.032f, sealProjectile ? .625f : .50f, inflate);
            body.GetPropertyBlock(properties);
            properties.SetVector(Shape, new Vector4(seconds, headRadius, tail, sealProjectile ? cooling : 0f));
            properties.SetVector(Coast,coast);
            body.SetPropertyBlock(properties);
        }
    }

}
