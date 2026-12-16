using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>指挥时的金石刻度、腕部游标和落点。所有笔画共用一个动态网格和召唤配置材质。</summary>
    internal sealed class EliteCommandEtching
    {
        static readonly Color32 Gold = new(255,179,48,255);
        static readonly Color32 Light = new(255,240,164,255);
        static readonly Color32 Red = new(235,74,27,255);
        static readonly Color32 Jade = new(96,241,213,255);
        readonly List<Vector3> points = new(1536);
        readonly List<Color32> colors = new(1536);
        readonly List<int> triangles = new(2304);
        readonly Mesh mesh;
        readonly MeshRenderer display;
        readonly Transform origin;
        readonly List<Vector3> arrivals = new(4);

        public EliteCommandEtching(Transform parent)
        {
            var go = new GameObject("指挥 · 量度光刻");
            go.layer = parent.gameObject.layer;
            origin = go.transform;
            origin.SetParent(parent,false);
            origin.localPosition = Vector3.up * .09f;
            mesh = new Mesh { name = "精英指挥光刻" };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            display = go.AddComponent<MeshRenderer>();
            display.shadowCastingMode = ShadowCastingMode.Off;
            display.receiveShadows = false;
            display.lightProbeUsage = LightProbeUsage.Off;
            display.reflectionProbeUsage = ReflectionProbeUsage.Off;
            display.enabled = false;
        }

        public void Dispose()
        {
            if (!mesh) return;
            if (Application.isPlaying) Object.Destroy(mesh);
            else Object.DestroyImmediate(mesh);
        }

        public void Hide()
        {
            arrivals.Clear();
            display.enabled = false;
        }

        static Vector3 Radial(float angle) => new(Mathf.Sin(angle),0,Mathf.Cos(angle));
        void Stroke(Vector3 a, Vector3 b, Vector3 normal, float width, Color32 tint)
        {
            Vector3 side = Vector3.Cross(normal, b-a).normalized * (width * .5f);
            int n = points.Count;
            points.Add(a-side); points.Add(a+side); points.Add(b+side); points.Add(b-side);
            colors.Add(tint); colors.Add(tint); colors.Add(tint); colors.Add(tint);
            triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
            triangles.Add(n); triangles.Add(n+2); triangles.Add(n+3);
        }

        void Ring(Vector3 center, float radius, float width, int steps, float phase, Color32 tint, bool upright = false)
        {
            var normal = upright ? Vector3.forward : Vector3.up;
            var axis = upright ? Vector3.up : Vector3.forward;
            var last = center+(Mathf.Cos(phase)*axis+Mathf.Sin(phase)*Vector3.right)*radius;
            for (int i=1;i<=steps;i++)
            {
                float angle = phase + 2*Mathf.PI*i/steps;
                var next = center+(Mathf.Cos(angle)*axis+Mathf.Sin(angle)*Vector3.right)*radius;
                Stroke(last,next,normal,width,tint);
                last = next;
            }
        }

        void Begin()
        {
            points.Clear(); colors.Clear(); triangles.Clear();
        }
        void Draw()
        {
            mesh.Clear(false);
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles,0);
            display.enabled = points.Count != 0;
        }

        public void Command(Material mat, float t, float radius, int count, float waveRadius, EliteCommandPose pose)
        {
            if (display.sharedMaterial != mat) display.sharedMaterial = mat;
            Begin();
            var up = Vector3.up;
            float push = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.65f,.87f,t));
            float scale = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.05f,.35f,t));
            for (int i=0;i<48;i++)
            {
                var r = Radial(i*Mathf.PI/24f);
                bool major = i%4==0;
                Stroke(r*radius*.91f, r*radius*(major ? .79f : .86f), up,major ? .035f : .019f,i<48*t?Light:Gold);
            }
            for(int i=0;i<3;i++)
            {
                var r=Radial(2*Mathf.PI*i/3 + t*1.8f);
                Ring(r*radius,.075f,.032f,4,t*3,Red);
            }
            // 预告按计划方位绘制，兑现以后以导航实际落地位置为准。
            for(int i=0;i<count;i++)
            {
                float angle=2*Mathf.PI*i/count;
                Vector3 end=origin.InverseTransformDirection(Radial(angle))*waveRadius;
                Vector3 center=end*Mathf.Lerp(.06f,1,scale);
                Ring(center,.31f*scale,.032f,12,angle,Red);
                Ring(center,.20f*scale,.026f,4,angle+t*2,Light);
                if(push>0)
                {
                    var ray=end*push;
                    Stroke(ray*.79f,ray,up,.068f,Light);
                    Ring(center+up*(push*.55f),.23f,.025f,12,angle,Gold);
                }
            }
            if (pose != null && pose.RightHand && pose.LeftHand)
            {
                float w=scale*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.81f,.97f,t)));
                if (w>.03f)
                {
                    var hand=origin.InverseTransformPoint(pose.RightHand.position)+Vector3.forward*.09f;
                    Ring(hand,w*.19f,w*.017f,20,0,Gold,true);
                    Ring(hand,w*.125f,w*.017f,4,t*3,Light,true);
                    Ring(origin.InverseTransformPoint(pose.LeftHand.position)+Vector3.forward*.08f,w*.12f,w*.016f,6,-t*3,Jade,true);
                    for(int i=0;i<9;i++)
                    {
                        float u=Mathf.Repeat(i/9f+t*1.7f,1);
                        var dot=Vector3.Lerp(Radial(i*2.4f)*radius, hand, u);
                        Stroke(dot,dot+up*(w*.078f),Vector3.forward,.023f,i%2==0?Gold:Light);
                    }
                }
            }
            Draw();
        }

        public void RecordArrivals(EnemyLease[] born)
        {
            arrivals.Clear();
            foreach (var child in born)
                if (child.Controller && child.Owner && child.Owner.IsCurrent(child) && !child.Defeated)
                    arrivals.Add(child.Controller.transform.position);
        }

        public void Arrival(float t)
        {
            Begin();
            foreach(var world in arrivals)
            {
                var center=origin.InverseTransformPoint(world)+Vector3.up*.07f;
                float width=.055f*(1-t);
                Ring(center,.26f+.51f*t,width,20,0,Gold);
                for(int i=0;i<8;i++)
                {
                    var r=Radial(i*Mathf.PI/4);
                    var foot=center+r*(.29f+t*.19f)+Vector3.up*t*.93f;
                    Stroke(foot,foot+Vector3.up*(1-t)*(i%2==0 ? .84f : .46f),r,width,i%2==0?Light:Red);
                }
            }
            Draw();
        }
    }
}
