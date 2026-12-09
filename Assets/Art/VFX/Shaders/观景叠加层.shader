Shader "NarutoVR/OpticalVistaOverlay"
{
    Properties
    {
        _CurtainAlpha ("帘黑不透明度", Range(0, 1)) = 0
        _CurtainColor ("帘黑底色", Color) = (0.02, 0.025, 0.028, 1)
        _FilterStrength ("铜鉴滤镜强度", Range(0, 1)) = 0
        _RimColor ("铜框边缘暗角色", Color) = (0.09, 0.07, 0.04, 1)
        _TintColor ("青铜镜面微染", Color) = (0.58, 0.76, 0.70, 0.10)
        _ReticleColor ("准星刻线色", Color) = (0.88, 0.74, 0.42, 0.50)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Overlay" "DisableBatching"="True" }
        Pass
        {
            Name "OpticalVistaOverlay"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _CurtainAlpha;
                half4 _CurtainColor;
                float _FilterStrength;
                half4 _RimColor;
                half4 _TintColor;
                half4 _ReticleColor;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half2 eyePosition : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = float4(input.positionOS.xy, 0.5, 1);
                output.eyePosition = input.positionOS.xy;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half2 p = input.eyePosition;
                half r = length(p);
                half filter = saturate((half)_FilterStrength);

                // Circular bronze aperture vignette + subtle center tint wash
                half vignette = smoothstep(0.68h, 1.06h, r);
                half outerRim = smoothstep(0.92h, 1.15h, r);
                half rimAlpha = saturate(0.72h * vignette + 0.28h * outerRim);

                // Delicate crosshairs and outer sight ring only near periphery so center stays crystal clear
                half inTickBand = smoothstep(0.42h, 0.45h, r) * (1.0h - smoothstep(0.74h, 0.78h, r));
                half crossX = (1.0h - smoothstep(0.002h, 0.0055h, abs(p.y))) * inTickBand;
                half crossY = (1.0h - smoothstep(0.002h, 0.0055h, abs(p.x))) * inTickBand;
                half ring = 1.0h - smoothstep(0.0025h, 0.006h, abs(r - 0.58h));
                half reticleMask = saturate(max(max(crossX, crossY), ring));

                half3 filterRgb = _TintColor.rgb;
                half filterAlpha = _TintColor.a * (1.0h - vignette * 0.6h);

                filterRgb = lerp(filterRgb, _RimColor.rgb, rimAlpha);
                filterAlpha = saturate(max(filterAlpha, rimAlpha * _RimColor.a));

                half reticleAlpha = reticleMask * _ReticleColor.a;
                filterRgb = lerp(filterRgb, _ReticleColor.rgb, reticleAlpha);
                filterAlpha = saturate(max(filterAlpha, reticleAlpha)) * filter;

                // Blend blackout curtain smoothly over top
                half curtain = saturate((half)_CurtainAlpha) * _CurtainColor.a;
                half3 finalRgb = lerp(filterRgb, _CurtainColor.rgb, curtain);
                half finalAlpha = saturate(curtain + filterAlpha * (1.0h - curtain));
                return half4(finalRgb, finalAlpha);
            }
            ENDHLSL
        }
    }
}
