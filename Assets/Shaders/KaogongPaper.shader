Shader "NarutoVR/Kaogong Paper"
{
    Properties
    {
        _BaseMap ("Page Albedo (RGB)", 2D) = "white" {}
        _BaseColor ("Paper Tint", Color) = (0.98, 0.96, 0.91, 1)
        _FiberNormal ("Xuan-Paper Fiber Normal", 2D) = "bump" {}
        _FiberScale ("Fiber Tiling", Range(1.0, 20.0)) = 4.5
        _FiberStrength ("Fiber Normal Strength", Range(0.0, 2.0)) = 0.55
        _Roughness ("Paper Matte Roughness", Range(0.4, 1.0)) = 0.90
        _TranslucencyColor ("Backlit Paper Warmth", Color) = (0.96, 0.85, 0.62, 1)
        _TranslucencyStrength ("Subsurface Translucency", Range(0.0, 1.2)) = 0.36
        _SpineAOStrength ("Spine Gutter AO", Range(0.0, 0.7)) = 0.30
        _SpineEdgeSide ("Spine Edge (-1=None, 0=UV.x0, 1=UV.x1)", Float) = -1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 posWS      : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float4 tangentWS  : TEXCOORD3;
                float  fogFactor  : TEXCOORD4;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_FiberNormal);
            SAMPLER(sampler_FiberNormal);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                float4 _FiberNormal_ST;
                float  _FiberScale;
                float  _FiberStrength;
                float  _Roughness;
                half4  _TranslucencyColor;
                float  _TranslucencyStrength;
                float  _SpineAOStrength;
                float  _SpineEdgeSide;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs vpos = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs vnrm = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);
                OUT.positionCS = vpos.positionCS;
                OUT.posWS      = vpos.positionWS;
                OUT.normalWS   = NormalizeNormalPerVertex(vnrm.normalWS);
                OUT.tangentWS  = float4(vnrm.tangentWS, IN.tangentOS.w * GetOddNegativeScale());
                OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor  = ComputeFogFactor(vpos.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb * _BaseColor.rgb;

                // Fine Xuan-paper fiber normal perturbation in tangent space
                float2 fiberUV = IN.uv * _FiberScale;
                half3 nrmTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_FiberNormal, sampler_FiberNormal, fiberUV), _FiberStrength);
                float3 N = normalize(IN.normalWS);
                float3 T = normalize(IN.tangentWS.xyz);
                float3 B = normalize(cross(N, T) * IN.tangentWS.w);
                float3 worldN = normalize(T * nrmTS.x + B * nrmTS.y + N * nrmTS.z);

                // Subtle book spine gutter AO (darken near spine seam uv.x=0 or uv.x=1)
                float spineAO = 1.0;
                if (_SpineEdgeSide > -0.5)
                {
                    float distToSpine = (_SpineEdgeSide < 0.5) ? IN.uv.x : (1.0 - IN.uv.x);
                    float gutter = smoothstep(0.0, 0.14, distToSpine);
                    spineAO = lerp(1.0 - _SpineAOStrength, 1.0, gutter);
                }

                float4 shadowCoord = TransformWorldToShadowCoord(IN.posWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 L = normalize(mainLight.direction);
                float3 V = normalize(GetWorldSpaceViewDir(IN.posWS));

                // Wrap diffuse for warm fibrous matte Xuan paper
                float NdotL = dot(worldN, L);
                float wrapDiff = saturate((NdotL + 0.25) / 1.25);

                // Subsurface warm backlit paper translucency
                float3 backDir = normalize(-L + worldN * 0.35);
                float transFactor = pow(saturate(dot(V, backDir)), 3.0) * _TranslucencyStrength;

                // Soft matte paper sheen (minimal specular)
                float3 H = normalize(L + V);
                float specPower = lerp(24.0, 4.0, _Roughness);
                float spec = pow(saturate(dot(worldN, H)), specPower) * (1.0 - _Roughness) * 0.12;

                half3 ambient = SampleSH(worldN) * 0.92;
                half3 direct = mainLight.color * mainLight.shadowAttenuation * wrapDiff;
                half3 translucent = _TranslucencyColor.rgb * mainLight.color * transFactor;

                half3 color = (albedo * (ambient + direct) + translucent + spec * mainLight.color) * spineAO;
                color = MixFog(color, IN.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, nrmWS, _LightDirection));
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
