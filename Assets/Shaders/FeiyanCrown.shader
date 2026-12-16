Shader "NarutoVR/Feiyan/Crown"
{
    Properties
    {
        [NoScaleOffset] _FlowNoise ("扰动", 2D) = "gray" {}
        [HideInInspector] _Crown ("时钟、尺度、触面、拖尾", Vector) = (0,1,0,0)
        [HideInInspector] _Cooling ("打空余焰进度", Range(0,1)) = 0
        [HideInInspector] _Coast ("滑行时差、剩余射程、已行米数、旋焰权重", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+4" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_FlowNoise); SAMPLER(sampler_FlowNoise);
            CBUFFER_START(UnityPerMaterial)
                float4 _Crown;
                float4 _Coast;
                float _Cooling;
            CBUFFER_END
            struct Input { float3 p: POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Data
            {
                float4 pos: SV_POSITION;
                float4 uv: TEXCOORD0;
                half4 life: TEXCOORD1;
                half2 braid: TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Data Vert(Input v)
            {
                Data o=(Data)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float t=_Crown.x, u=v.p.x, edge=v.p.y, id=v.p.z;
                bool impact=_Crown.z>.5;
                bool ember=id>=13;
                float seed=frac(id*.43537+.281);
                float varied=frac((id+1)*(id+4)*.11579);
                float theta=id*2.39996;
                float z,r,w,a,up=0;
                float swell=sin(u*10.-6.7*t+id*2.17);
                float peel=smoothstep(.02,.18,_Crown.w);
                if(ember)
                {
                    float p=impact ? saturate((t-.02*seed)/(.36+.44*varied)) : frac((t-_Coast.x)*(1.25+1.38*seed)+varied);
                    float e=p*(2.-p);
                    float len=(1-u)*(.022+.083*seed)*(1.25-.8*p);
                    r=impact ? e*(.48+seed*.91)-len : .29+.26*e+.15*varied;
                    z=impact ? .06+e*varied*.59 : .085-p*1.26+len;
                    theta+=impact ? -.48*e : t*1.85+e;
                    w=(.002+.009*varied)*(1-abs(u*2-1));
                    a=sin(p*3.141592)* (impact ? 1.2 : peel);
                    up=impact ? -p*p*.38 : .25*p*p;
                }
                else if(impact)
                {
                    // 焰冠先贴扁在表面，边缘翻向来路，薄片散开后逐渐烧穿。
                    float p=saturate(t/(.36+.265*seed));
                    float e=1-(1-p)*(1-p)*(1-p);
                    float v0=sin(u*3.14159);
                    float shutter=smoothstep(.04,.44,p);
                    r=.014+.275*v0*(1-e)+(.42+.40*seed)*u*(.33+e)+.042*swell*v0;
                    theta+=.66*v0 + .45*e*u + .26*swell*u;
                    z=.036+(.041+.11*seed)*v0 + (1.-e)*u*.52+e*u*u*(.23+varied*.90);
                    z+=u*(.15+.89*seed)*(1-p*.75);
                    w=(.028+.19*v0)*(.58+.76*varied)*(1-p*.71)*(1-smoothstep(.7,1,u));
                    a=(1.-smoothstep(.29,1,p))*smoothstep(-.03+.52*shutter,.07+.51*shutter,u)*(1.-smoothstep(.5,1.,u));
                    up=.26*e*e*u;
                }
                else
                {
                    // 旋转的弧焰在核头汇聚，越过肩部后逐渐拉开，末梢撕开。
                    float roll=.5-.5*cos(3.14159*saturate(u/.33));
                    float curl=smoothstep(.24,.82,u);
                    theta+=t*(2.0+seed*.84)+u*(2.2+1.64*varied)+.32*swell*curl;
                    r=.015+sqrt(roll)*(.363+.094*seed+.043*swell)+curl*(.125*swell-.104*varied);
                    z=.424-u*(.64+peel*(.61+seed*.6));
                    w=(.038+.16*roll)*(.66+varied*.65)*(1-.7*curl)*(1-smoothstep(.69,1,u));
                    a=smoothstep(.005,.23,u)*(1-smoothstep(.42,1,u))*lerp(.56,1,peel);
                    up=curl*(.12+.16*seed+.085*swell);
                }
                float2 ray=float2(cos(theta),sin(theta));
                float2 crosswise=float2(-ray.y,ray.x);
                float2 xy=ray*r + (crosswise+ray*(ember?.35:.44+.24*swell))*w*edge;
                xy.y+=up;
                float3 pos=float3(xy,z)*_Crown.y;
                // 复用原有 13 片，五片为弧焰，五片为其卷起的薄边，三片为核内短焰。
                // 同一瓣沿曲面绕过火核，在尾端失去约束。沿轴看到的是五个错开的弧面。
                float braid=impact ? 0. : _Coast.w;
                bool pilot=_Crown.z<-.5;
                if(!ember && braid>0.)
                {
                    float lane=id<5 ? id : (id<10 ? id-5 : id-10);
                    float strand=id<5 ? 0. : (id<10 ? 1. : 2.);
                    float key=frac(lane*.618034+.26);
                    float turn=frac(lane*.42369+.65);
                    float drift=t*(pilot?4.5:3.3);
                    float curl=smoothstep(.32,.94,u);
                    float shoulder=smoothstep(0.,.41,u);
                    float flutter=sin(u*14.-t*12.+key*6.28);
                    float slip=sin(u*8.-t*7.+turn*6.28);
                    float angle=lane*1.256637+drift+.29*key+(1.82+.55*key)*u
                        +.22*slip*curl+.067*flutter + (strand>1.5 ? .61 : 0.);
                    float2 n=float2(cos(angle),sin(angle)),b=float2(-n.y,n.x);
                    float az=.498-u*(1.17+.85*key)+.026*flutter*curl;
                    float spread=.46*sqrt(max(.0,1.-pow(saturate(abs(az)/.52),2.)));
                    float rad=lerp(spread,.25+.14*turn+slip*.094+flutter*.038,smoothstep(.34,.67,u));
                    rad*=smoothstep(.0,.105,u);
                    rad+=.023*flutter*shoulder;
                    float width=(.036+.116*smoothstep(.0,.23,u))*(.88+turn*.28+.15*slip)
                               *(1.-.70*curl)*(1.-smoothstep(.69,1.,u));
                    float across=strand<.5 ? edge : (strand<1.5 ? (.61+.38*edge+.15*flutter) : edge*.57);
                    float2 shell=n*rad+(b*(.94-.28*flutter)+n*(.42+.41*slip))*width*across;
                    shell.y+=curl*(.054+.109*key+.065*flutter);
                    if(strand>1.5){ shell*=.65;az*=.75; }
                    float tail=smoothstep(.08,1.,u);
                    float power=smoothstep(.02,.16,u)*(1.-smoothstep(.50,1.,u))*(1.-.34*tail);
                    power*=strand<.5 ? 1. : (strand<1.5 ? .68 : .44);
                    if(pilot)
                    {
                        shell*=.78+.065*slip;
                        az*=.84;
                    }
                    pos=lerp(pos,float3(shell,az)*_Crown.y,braid);
                    a=lerp(a,power,braid);
                    o.braid=half2(braid,strand);
                }
                if(braid>0. && !pilot)
                {
                    // 头部随离手距离展开，尾部不能超出本次发射走过的轨迹。
                    float travel=_Coast.z;
                    float inflate=.165+.835*smoothstep(.0,1.40,travel);
                    pos*=lerp(1.,inflate,braid);
                    if(pos.z<0.) pos.z*=lerp(1.,saturate((travel+.055)/(1.58*inflate)),braid);
                    a*=lerp(1.,smoothstep(-.065,.046,travel+pos.z),braid);
                    if(ember) a*=lerp(1.,smoothstep(.19,.65,travel),braid);
                }
                float erosion=0, lift=0, rollPhase=0;
                float extinction=smoothstep(0,.13,_Crown.y);
                UNITY_BRANCH if(_Cooling>0)
                {
                    // 保留每束弧焰原来的空间位置，前端比尾气多走一段。只消耗亮度，不收拢断面。
                    float c=_Cooling;
                    float advance=c*(1.46-.46*c);
                    if(ember)
                    {
                        // 两段式火星沿轴线整体漂移，三个截面保持平行。
                        pos.xy+=ray*(advance*(.054+.13*seed));
                        pos.z+=advance*(.17+.43*varied);
                        lift=c*c*(.08+.20*seed);
                        a*=1.-smoothstep(.18,.74+.26*varied,c);
                        erosion=c;
                    }
                    else
                    {
                        float wave,turn; sincos(5.2*u+3.7*c+id*2.17,wave,turn);
                        pos.xy+=ray*(advance*(.047+.094*varied+.04*turn));
                        pos.z+=advance*(.12+.25*seed+.14*(1.-u)+.046*turn);
                        lift=advance*(.047+.061*wave)+c*c*(.07+.14*seed);
                        rollPhase=advance*wave;
                        // u=1 是尾端，先断成暗红碎焰。靠前的宽褶在火芯散开后才变薄。
                        float tail=smoothstep(.20,.95,u);
                        float end=.79+.21*varied-.46*tail;
                        float spent=smoothstep(max(.01,end-.48),end,c);
                        a*=(1.-spent)*(1.-.58*smoothstep(.03,.86,c));
                        erosion=advance*(.28+.22*tail+.15*turn)+.48*spent;
                    }
                    extinction=(1.-smoothstep(.87,1.,c))*smoothstep(-.16,.32,_Coast.y-pos.z);
                }
                float3 world=TransformObjectToWorld(pos);
                world.y+=lift;
                o.pos=TransformWorldToHClip(world);
                o.uv=float4(u,edge,seed,varied);
                o.life=half4(a*smoothstep(.16,.53,distance(world,GetCameraPositionWS()))*extinction,ember?1:0,erosion,rollPhase);
                return o;
            }
            half4 Frag(Data i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 q=float2(i.uv.x*1.9-_Crown.x*1.38+i.uv.z,i.uv.y*.27+i.uv.w);
                q+=i.life.w*float2(.186,-.124);
                half n=SAMPLE_TEXTURE2D(_FlowNoise,sampler_FlowNoise,q).r;
                half f=SAMPLE_TEXTURE2D(_FlowNoise,sampler_FlowNoise,q*3.54+n*.27+_Crown.x*.19).r;
                half ridge=abs(i.uv.y+(n-.21)*.94+(f-.21)*.33);
                half heat=saturate(.49-.59*ridge+.9*n+.55*f-.28*i.uv.x+.19*max(0.,_Crown.z));
                half mask=(1-smoothstep(.22,1.,ridge))*smoothstep(.10,.39,heat);
                UNITY_BRANCH if(_Cooling>0)
                {
                    // 冷的薄沿先从低密度处断开；热的褶内留下深橙灯芯。沿用两次噪声采样。
                    half cooling=saturate(i.life.z);
                    half fuel=.78h*n+.66h*f+.25h*(1-ridge)+.065h*i.life.w;
                    half thickness=saturate(1.-abs(i.uv.y)*abs(i.uv.y));
                    half clouds=smoothstep(.42h*cooling,.42h*cooling+.19h,fuel);
                    mask*=lerp(1.,thickness*clouds,smoothstep(0.,.34,_Cooling));
                    heat=saturate(heat-(.15h+.18h*ridge)*cooling);
                }
                half3 color=lerp(half3(.23,.005,.001),half3(1.48,.094,.006),smoothstep(.14,.61,heat));
                color=lerp(color,half3(2.3,1.18,.22),smoothstep(.63,.98,heat));
                UNITY_BRANCH if(i.braid.x>0.)
                {
                    half s=i.uv.y;
                    half crease=abs(s-.21h+.51h*(n-.23h)+.24h*(f-.21h));
                    half bead=1.-smoothstep(.02h,.22h,crease);
                    half thread=i.braid.y>.5h && i.braid.y<1.5h ? 1.h : 0.h;
                    half eddy=saturate(.55h+.45h*sin(i.uv.x*23.+i.uv.w*5.+4.5*n+3.*f-_Crown.x*12.));
                    half fuel=saturate(.255h+.57h*n+.49h*f+.25h*bead+.22h*thread-.20h*i.uv.x+.14h*eddy);
                    half3 copper=lerp(half3(.24,.003,.0004),half3(1.62,.115,.004),smoothstep(.17h,.65h,fuel));
                    copper=lerp(copper,half3(2.36,1.26,.23),smoothstep(.63h,.98h,fuel));
                    half film=(1.-smoothstep(.23h,.98h,abs(s+.36h*(n-.23h)+.28h*(f-.21h))))*
                              smoothstep(.18h+.29h*i.uv.x,.71h,fuel+.18h*f);
                    film*=.89h+.11h*eddy;
                    mask=lerp(mask,film,i.braid.x);
                    color=lerp(color,copper,i.braid.x);
                }
                half a=saturate(i.life.x*lerp(mask,1-abs(i.uv.y)*.74,i.life.y));
                color=lerp(color,half3(2.0,.70,.09),i.life.y);
                color.gb*=1.-half2(.43,.71)*saturate(i.life.z);
                color.gb*=1.-.86*smoothstep(.54,.96,_Cooling);
                return half4(color*a,.87*a);
            }
            ENDHLSL
        }
    }
}
