using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat
{
    // 单个共享曲面，局部 +Z 是弹体前方，接触后使用命中预制体的表面外法线。
    internal sealed class FeiyanCrown : MonoBehaviour
    {
        static readonly int State = Shader.PropertyToID("_Crown");
        static readonly int Cooling = Shader.PropertyToID("_Cooling");
        static readonly int Coast = Shader.PropertyToID("_Coast");
        static Mesh geometry;
        static Material surface;
        MeshRenderer mesh;
        MaterialPropertyBlock block;
        bool burst, seed;
        float elapsed;

        // 只在飞炎的连印火种上加一层微型旋焰。保留原来的位置来源、显隐和释放路径。
        internal static FeiyanCrown AddSeed(GameObject flame)
        {
            var part=new GameObject("飞炎·聚焰",typeof(MeshFilter),typeof(MeshRenderer));
            part.layer=flame.layer;
            part.transform.SetParent(flame.transform,false);
            part.transform.localPosition=Vector3.up*.014f;
            part.transform.localRotation=Quaternion.LookRotation(Vector3.down,Vector3.forward);
            part.transform.localScale=Vector3.one*.095f;
            var actor=Bind(part,false);
            if(!actor){Destroy(part);return null;}
            actor.seed=true;
            actor.SampleSeed(0);
            return actor;
        }

        internal void SampleSeed(float t)
        {
            float unfurl=Mathf.SmoothStep(.55f,1f,Mathf.Clamp01(t/.16f));
            Sample(t,unfurl,.55f,0,new Vector4(0,0,1.5f,1));
        }

        void OnEnable()
        {
            if(seed && mesh)SampleSeed(0);
        }

        internal static FeiyanCrown Bind(GameObject host, bool impact)
        {
            if (!surface) surface = Resources.Load<Material>("FeiyanCrown");
            if (!surface) return null;
            if (!geometry) geometry = Build();
            if (!host.TryGetComponent<FeiyanCrown>(out var actor)) actor=host.AddComponent<FeiyanCrown>();
            actor.burst=impact;
            actor.block ??= new MaterialPropertyBlock();
            if (!actor.mesh)
            {
                var part=host;
                if (impact)
                {
                    part=new GameObject("飞炎·溅焰");
                    part.layer=host.layer;
                    part.transform.SetParent(host.transform,false);
                    part.AddComponent<MeshFilter>();
                    part.AddComponent<MeshRenderer>();
                }
                part.GetComponent<MeshFilter>().sharedMesh=geometry;
                actor.mesh=part.GetComponent<MeshRenderer>();
                actor.mesh.sharedMaterial=surface;
                actor.mesh.localBounds=impact ? new Bounds(Vector3.forward*.75f, new Vector3(3.5f,3.6f,2f))
                     : new Bounds(Vector3.back*.78f,new Vector3(3.4f,3.4f,3.7f));
                actor.mesh.shadowCastingMode=ShadowCastingMode.Off;
                actor.mesh.receiveShadows=false;
                actor.mesh.lightProbeUsage=LightProbeUsage.Off;
                actor.mesh.reflectionProbeUsage=ReflectionProbeUsage.Off;
            }
            actor.Sample(0,1,0);
            return actor;
        }

        void OnDisable()
        {
            // 池中也可能有同预制体但无飞炎扩展的旧式施法，禁止重播上次的余焰。
            if (mesh) mesh.enabled=false;
        }

        void LateUpdate()
        {
            if (seed && mesh) SampleSeed(elapsed+Time.deltaTime);
            if (burst && mesh && mesh.enabled) Sample(elapsed+Time.deltaTime,1,0);
        }

        internal void Sample(float t,float scale,float tail,float cooling=0f,Vector4 coast=default)
        {
            elapsed=t;
            mesh.enabled=burst ? t < .83f : cooling<1f;
            block.SetVector(State,new Vector4(t,scale,burst?1:seed?-1:0,tail));
            block.SetFloat(Cooling,burst ? 0f : cooling);
            if (!burst) block.SetVector(Coast,coast);
            mesh.SetPropertyBlock(block);
        }

        static Mesh Build()
        {
            const int lobes=13, stars=36, steps=28;
            var v=new Vector3[(lobes*(steps+1)+stars*3)*2];
            var indices=new int[(lobes*steps+stars*2)*6];
            int n=0,k=0;
            for(int l=0;l<lobes+stars;++l)
            {
                int count=l<lobes?steps:2;
                for(int i=0;i<=count;++i)
                {
                    v[n++]=new Vector3((float)i/count,-1,l);
                    v[n++]=new Vector3((float)i/count,1,l);
                    if(i==0)continue;
                    indices[k++]=n-4;indices[k++]=n-3;indices[k++]=n-2;
                    indices[k++]=n-2;indices[k++]=n-3;indices[k++]=n-1;
                }
            }
            var result=new Mesh {name="飞炎·卷焰与火星", hideFlags=HideFlags.HideAndDontSave};
            result.vertices=v;
            result.triangles=indices;
            result.bounds=new Bounds(Vector3.zero,Vector3.one*4);
            result.UploadMeshData(true);
            return result;
        }
    }
}
