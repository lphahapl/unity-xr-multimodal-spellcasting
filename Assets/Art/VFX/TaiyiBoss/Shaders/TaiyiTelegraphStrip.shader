Shader "NarutoVR/太仪考场预警带"
{
    Properties
    {
        [HDR] _BaseColor ("底区颜色", Color) = (0.85, 0.14, 0.05, 0.24)
        [HDR] _FillColor ("充能填充色", Color) = (1.0, 0.28, 0.07, 0.68)
        [HDR] _BorderColor ("边线刻度色", Color) = (1.0, 0.72, 0.24, 0.95)
        _Progress ("蓄力进度", Range(0, 1)) = 0.35
        _Urgency ("临击急迫脉冲", Range(0, 1)) = 0.0
        _Style ("样式：0定向重砸 / 1横扫轨迹 / 2大衡封印阵 / 3机关弹", Float) = 0
        _Impact ("落盘余光", Range(0, 1)) = 0
        _SlamFront ("裂纹前沿（负数为整带）", Float) = -1
        _TimeOffset ("手动时间偏移", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "TaiyiTelegraph"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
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
                half4 _FillColor;
                half4 _BorderColor;
                float _Progress;
                float _Urgency;
                float _Style;
                float _Impact;
                float _SlamFront;
                float _TimeOffset;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posOS : TEXCOORD0;
                float3 normalOS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = vp.positionCS;
                output.posOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                // Restrict crisp decal rendering to horizontal top/bottom planes of the box anchor
                float topMask = smoothstep(0.35, 0.75, abs(input.normalOS.y));
                if (topMask <= 0.001) return half4(0, 0, 0, 0);

                float2 uv = saturate(input.posOS.xz + 0.5);
                float t = _Time.y + _TimeOffset;
                float prog = saturate(_Progress);
                float pulse = 0.85 + 0.15 * sin(t * (6.0 + _Urgency * 16.0));


                half3 rgb = _BaseColor.rgb;
                float alpha = 0.0;

                // 攻击只画盒体上表面。锁定两侧边线和端点，近处窄、远处保留抗闪烁宽度。
                float side = min(uv.x, 1.0 - uv.x);
                float along = min(uv.y, 1.0 - uv.y);
                float aa = clamp(fwidth(uv.x), 0.003, 0.035);
                float rail = 1.0 - smoothstep(0.012, 0.012 + aa, side);
                if (_Style < 0.5)
                {
                    // 重砸的长轴没有行进前沿。整条矩形从第一帧到触地均保持同一边界。
                    float end = 1.0 - smoothstep(0.004, 0.011, along);
                    float tick = (1.0 - smoothstep(0.022, 0.065, abs(frac(uv.y * 14.0) - 0.5)))
                                 * (1.0 - smoothstep(0.08, 0.095, side));
                    float closing = 1.0 - smoothstep(0.003, 0.003 + aa, abs(side - lerp(0.04, 0.42, prog * prog)));
                    float rim = saturate(max(rail, end) + tick + closing * (0.25 + 0.45 * prog));
                    rgb = lerp(_BaseColor.rgb, _FillColor.rgb, prog * prog);
                    rgb = lerp(rgb, half3(1.0, 0.18, 0.055), rim);
                    alpha = saturate(_BaseColor.a * 0.57 + 0.13 * prog + rim * (0.69 + 0.13 * _Urgency));
                    if (_Impact > 0.0)
                    {
                        // 固定的断续裂线与刻度同步闪现，余光衰减时不再出现预警底色。
                        float2 cell = float2(uv.x * 3.5, uv.y * 10.5);
                        float2 skew = cell + float2(0.13, -0.24) * cell.yx;
                        float2 shard = abs(frac(skew * 0.61) - 0.5) + 0.27 * abs(frac(skew * 2.24) - 0.5);
                        float2 split = abs(frac(skew + shard.yx * 0.67 + 0.07 * abs(frac(skew.yx * 4.7) - 0.5)) - 0.5);
                        float cracks = 1.0 - smoothstep(0.006, 0.035, min(split.x, split.y * 1.35));
                        float heat = saturate(cracks + rail + end + tick);
                        rgb = lerp(half3(1.0, 0.105, 0.018), half3(1.65, 0.60, 0.14), heat);
                        alpha = (0.36 + heat * 0.64) * _Impact;
                        if (_SlamFront >= 0.0)
                        {
                            // 正值为已扫过的距离。只有经过的地面才显出热裂，前方始终保留边界。
                            float delta = _SlamFront - uv.y;
                            float crest = 1.0 - smoothstep(0.001, 0.026, abs(delta));
                            float wake = 1.0 - smoothstep(0.035, 0.21, delta);
                            float waiting = (1.0 - step(0, delta)) * (0.115 + 0.52 * max(rail, end));
                            rgb = lerp(half3(0.88, 0.12, 0.035), rgb, step(0, delta));
                            rgb = lerp(rgb, half3(1.6, 0.68, 0.22), crest);
                            alpha = saturate(waiting + step(0, delta) * wake * (0.25 + heat * 0.68) + crest) * _Impact;
                        }
                    }
                    alpha *= step(0.5, input.normalOS.y);
                }
                else if (_Style < 1.5 || _Style > 2.5)
                {
                    // 轨迹的中部留空。横扫用朝前的铜色断纹，机关弹只标一根朱砂准线。
                    bool sweep = _Style < 1.5;
                    float fromAxis = abs(uv.x - 0.5);
                    float path = frac(uv.y * 12.0 + fromAxis * 0.68 - prog * 2.0);
                    float feather = (1.0 - smoothstep(0.012, 0.064, abs(path - 0.5)))
                                  * (1.0 - smoothstep(0.26, 0.34, fromAxis));
                    float axis = 1.0 - smoothstep(0.008, 0.01 + aa, fromAxis);
                    float marks = sweep ? feather : axis;
                    float dashes = smoothstep(0.08, 0.16, frac(uv.y * 24.0 - prog * 3.0));
                    float lines = max(rail * (sweep ? 0.55 + dashes * 0.45 : 0.40), marks);
                    rgb = sweep ? half3(1.0, 0.56, 0.095) : half3(1.0, 0.135, 0.05);
                    rgb += marks * _Urgency * half3(0.24, 0.18, 0.09);
                    alpha = (0.055 + lines * (0.61 + prog * 0.29)) * step(0.5, input.normalOS.y);
                }
                else
                {
                    // Style 2: Great Balance Suppression Restraint Array (circular Mohist seal rings + 8 spokes)
                    float2 p = (uv - 0.5) * 2.0;
                    float r = length(p);
                    float a = atan2(p.y, p.x);

                    float outerRing = 1.0 - smoothstep(0.0, 0.028, abs(r - 0.92));
                    float midRing = 1.0 - smoothstep(0.0, 0.022, abs(r - 0.70));
                    float innerRing = 1.0 - smoothstep(0.0, 0.018, abs(r - 0.44));
                    float spokes = (1.0 - smoothstep(0.0, 0.035, abs(sin((a + t * 0.35) * 4.0)))) * step(0.44, r) * step(r, 0.92);
                    float tickRing = (1.0 - smoothstep(0.0, 0.02, abs(r - 0.81))) * step(0.25, frac((a - t * 0.5) * 3.82));

                    float discFill = smoothstep(0.95, 0.25, r) * _BaseColor.a;
                    float lineMask = saturate(outerRing + midRing * 0.9 + innerRing * 0.85 + spokes * 0.65 + tickRing * 0.75);

                    rgb = lerp(_BaseColor.rgb, _BorderColor.rgb * (1.0 + _Urgency * 0.3), lineMask);
                    alpha = saturate((discFill + lineMask * _BorderColor.a) * pulse * prog) * topMask;
                }

                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
