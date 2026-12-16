Shader "NarutoVR/太仪机巧流光"
{
    Properties
    {
        [HDR] _BaseColor ("主色", Color) = (1.0, 0.34, 0.08, 1.0)
        [HDR] _SecondaryColor ("高光副色", Color) = (1.0, 0.78, 0.28, 1.0)
        _FlowSpeed ("流动速度", Float) = 2.4
        _BandScale ("条纹密度", Float) = 6.0
        _RimPower ("菲涅尔锐度", Range(0.2, 8.0)) = 2.2
        _Opacity ("整体透明", Range(0, 1)) = 0.88
        _Mode ("模式：0流光壳/光束 1软粒子 2地面冲击波环", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+15" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "TaiyiEnergyFlow"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _SecondaryColor;
                float _FlowSpeed;
                float _BandScale;
                float _RimPower;
                float _Opacity;
                float _Mode;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = vp.positionCS;
                output.posWS = vp.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float t = _Time.y * _FlowSpeed;
                float a = _Opacity * input.color.a * _BaseColor.a;
                half3 tint = _BaseColor.rgb * input.color.rgb;

                if (_Mode > 1.5)
                {
                    // Mode 2: Expanding radial ground shockwave ring
                    float r = length(input.uv * 2.0 - 1.0);
                    float ring = (1.0 - smoothstep(0.0, 0.16, abs(r - 0.72))) * step(r, 0.98);
                    float inner = (1.0 - smoothstep(0.0, 0.28, abs(r - 0.56))) * 0.45;
                    half3 c = lerp(tint, _SecondaryColor.rgb * input.color.rgb, saturate(ring));
                    return half4(c * (1.2 + ring), saturate(a * (ring + inner)));
                }
                else if (_Mode > 0.5)
                {
                    // Mode 1: Soft radial spark / dust particle
                    float r = length(input.uv * 2.0 - 1.0);
                    float falloff = pow(saturate(1.0 - r), 1.65);
                    float hot = saturate(1.0 - r * 2.4);
                    half3 c = lerp(tint, _SecondaryColor.rgb * input.color.rgb, hot * 0.75);
                    return half4(c * (1.0 + hot * 0.9), a * falloff);
                }

                // Mode 0: Flowing energy shell / trail / beam
                float3 vDir = GetWorldSpaceNormalizeViewDir(input.posWS);
                float ndotv = abs(dot(normalize(input.normalWS), vDir));
                float rim = pow(saturate(1.0 - ndotv), _RimPower);
                float wave1 = 0.5 + 0.5 * sin(input.uv.x * _BandScale * 6.28318 + sin(input.uv.y * 11.0 - t) * 1.4 - t * 2.2);
                float wave2 = 0.5 + 0.5 * sin(input.uv.y * _BandScale * 4.5 + t * 1.7);
                float streak = pow(saturate(wave1 * 0.65 + wave2 * 0.35), 2.5);

                half3 col = lerp(tint, _SecondaryColor.rgb * input.color.rgb, saturate(rim * 0.65 + streak * 0.55));
                float finalAlpha = a * saturate(0.16 + rim * 0.65 + streak * 0.65);
                return half4(col * (1.0 + streak * 0.5), finalAlpha);
            }
            ENDHLSL
        }
    }
}
