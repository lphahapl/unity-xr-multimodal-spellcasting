Shader "NarutoVR/Seal/SpiralFire"
{
    Properties
    {
        [NoScaleOffset] _FlowNoise ("火舌扰动", 2D) = "gray" {}
        [HideInInspector] _Flow ("时间、喷距、接触距离、回卷量", Vector) = (0,0,0,0)
        [HideInInspector] _RiseOS ("世界上方", Vector) = (0,1,0,0)
        [HideInInspector] _Release ("落点余焰进度", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+3" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_FlowNoise); SAMPLER(sampler_FlowNoise);
            CBUFFER_START(UnityPerMaterial)
                float4 _Flow;
                float4 _RiseOS;
                float _Release;
            CBUFFER_END
            struct InData
            {
                float3 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct OutData
            {
                float4 position : SV_POSITION;
                float4 uv : TEXCOORD0;
                half2 glow : TEXCOORD1;
                half4 gas : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "DragonRoll.hlsl"
            OutData Vert(InData v)
            {
                OutData o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float u = v.vertex.x, side = v.vertex.y, id = v.vertex.z;
                float seed = frac(id * .618034);
                UNITY_BRANCH if (_Flow.y > 0)
                {
                    DragonVertex(u,side,id,o);
                    return o;
                }
                o.gas=0;
                bool spark = id >= 8;
                bool thread = id >= 5;
                float t = _Flow.x;
                float a = id * 2.40;
                float width, r, z;
                float strength = 1;
                if (spark)
                {
                    float scatter = frac(id * id * .173);
                    float p = frac(t * 4.6 * (.68 + .52*scatter) + scatter);
                    float d = (1-u)*(.028 + seed*.064);
                    z = .08 - p*.79 + d;
                    r = .30 + .16*p - d * (.22 + scatter*.48);
                    width = (.007 + seed*.012) * (1.0 - .97*abs(2*u-1));
                    strength = sin(3.14159*p) * smoothstep(0,.5,u);
                    a += 1.5*p;
                }
                else
                {
                    // 前端紧抱火核，随后剥离为短尾。出手时不向腕后延伸。
                    float p = u*1.07;
                    float swirl = sin(13*p + id - t*12);
                    float peel = smoothstep(.02,.12,t);
                    a += (3.45 + 1.56*seed)*p + t*7 + .13*swirl;
                    z = .31 - p*(.45 + peel*(.36+.28*seed));
                    float cap = (p-.39)/.61;
                    r = sqrt(saturate(1-cap*cap)) * (.316 + .034*swirl + (thread ? .085 : .015));
                    r *= smoothstep(0,.19,u);
                    width = (thread ? .019 : .105 + .04*seed) * (1 + .21*swirl) * (1-.74*u) * (1-smoothstep(.69,.97,u));
                    strength = smoothstep(.01,.21,u) * (1-smoothstep(.53,1,u));
                }
                float2 radial = float2(cos(a),sin(a));
                float2 tangent = float2(-radial.y,radial.x);
                float2 xy = radial*r + (tangent + radial*(thread ? .14 : .57))*side*width;
                float3 worldPos = TransformObjectToWorld(float3(xy,z));
                o.position = TransformWorldToHClip(worldPos);
                float nearFade = smoothstep(.23,.62,distance(worldPos,GetCameraPositionWS()));
                o.uv = float4(u,side,seed,t);
                o.glow = half2(nearFade * strength * smoothstep(0,.055,t), spark ? 2 : (thread ? 1 : 0));
                return o;
            }
            half4 Frag(OutData i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                UNITY_BRANCH if (_Flow.y > 0) return DragonFragment(i);
                float2 field = float2(i.uv.x*1.85 - i.uv.w*1.4, i.uv.y*.15 + i.uv.z);
                half noise = SAMPLE_TEXTURE2D(_FlowNoise, sampler_FlowNoise, field).r;
                half fold = abs(i.uv.y + .32h * (noise-.32h));
                half fine = step(.5h,i.glow.y);
                half spark = step(1.5h,i.glow.y);
                half heat = saturate(1.0h-fold + noise*.68h);
                half density = (1-smoothstep(.35h,1.h,fold)) * saturate(.16h+noise*2.8h);
                half3 c = lerp(half3(1.2,.042,.008),half3(1.72,.45,.03),heat);
                c = lerp(c,half3(2.0,1.38,.42),saturate((heat-.86h)*5.h + .56h*fine));
                half alpha = saturate(i.glow.x * lerp(density, 1-smoothstep(.15h,.98h,fold),spark) * .94h);
                return half4(c * alpha,alpha*.83h);
            }
            ENDHLSL
        }
    }
}
