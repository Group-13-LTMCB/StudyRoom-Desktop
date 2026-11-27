Shader "CozyFocus/StylizedWater"
{
    Properties
    {
        _DeepColor ("Deep Water Cyan", Color) = (0.310, 0.765, 0.969, 1)
        _ShallowColor ("Shallow Water Cyan", Color) = (0.702, 0.898, 0.988, 1)
        _FoamColor ("Foam Color", Color) = (0.98, 0.995, 1.0, 1)
        _FoamEmission ("Foam Emission", Range(0.0, 3.0)) = 0.65
        _ScrollSpeed ("Scroll Speed (XY)", Vector) = (-0.55, 0.0, 0, 0)
        _StreakTiling ("Streak Tiling (XY)", Vector) = (4.5, 9.0, 0, 0)
        _FoamThreshold ("Foam Cutoff", Range(0.2, 0.95)) = 0.64
        _EdgeSoftness ("Bank Edge Softness", Range(0.01, 0.45)) = 0.14
        _IsWaterfall ("Is Waterfall (0=Stream, 1=Waterfall)", Range(0.0, 1.0)) = 0.0
        _Alpha ("Opacity", Range(0.0, 1.0)) = 0.96
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }
        LOD 150

        Pass
        {
            Name "WaterForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _ShallowColor;
                half4 _FoamColor;
                half _FoamEmission;
                float4 _ScrollSpeed;
                float4 _StreakTiling;
                half _FoamThreshold;
                half _EdgeSoftness;
                half _IsWaterfall;
                half _Alpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float2 uv = input.uv;
                float2 scroll = _Time.y * _ScrollSpeed.xy;

                float2 flowUV1 = uv * _StreakTiling.xy + scroll;
                float2 flowUV2 = uv * (_StreakTiling.xy * float2(1.9, 1.45)) + scroll * 1.38 + float2(4.3, 2.1);
                float2 flowUV3 = uv * (_StreakTiling.xy * float2(3.1, 0.85)) + scroll * 0.82 + float2(9.1, 5.4);

                float n1 = Noise2D(flowUV1);
                float n2 = Noise2D(flowUV2);
                float n3 = Noise2D(flowUV3);
                float streak = n1 * 0.50 + n2 * 0.32 + n3 * 0.18;

                half3 baseWater;
                half foamMask = 0.0h;
                half edgeAlpha = 1.0h;

                if (_IsWaterfall > 0.5h)
                {
                    // Soft luminous cyan core + organic white flow ribbons
                    float centerDist = abs(uv.x * 2.0 - 1.0);
                    float centerGlow = 1.0 - centerDist * centerDist;
                    baseWater = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(centerGlow * 0.72 + n1 * 0.25));

                    // Organic varied vertical streaks (no repetitive sine stripes)
                    float ribbon = Noise2D(float2(uv.x * 11.0 + n3 * 0.7, uv.y * 2.4 + scroll.y));
                    float foamNoise = streak * 0.58 + ribbon * 0.42;
                    foamMask = smoothstep(_FoamThreshold - 0.08, _FoamThreshold + 0.16, foamNoise) * (0.45 + 0.55 * centerGlow);

                    // Bright frothy base splash where waterfall meets stream
                    float bottomSplash = smoothstep(0.24, 0.0, uv.y);
                    foamMask = saturate(foamMask + bottomSplash * (0.55 + 0.40 * n2));

                    float bottomFade = smoothstep(0.0, 0.07, uv.y);
                    edgeAlpha = smoothstep(0.0, _EdgeSoftness, uv.x) * smoothstep(0.0, _EdgeSoftness, 1.0 - uv.x) * bottomFade;
                }
                else
                {
                    float bankDist = min(uv.y, 1.0 - uv.y);
                    float depthFactor = smoothstep(0.06, 0.42, bankDist);
                    baseWater = lerp(_ShallowColor.rgb, _DeepColor.rgb, depthFactor);

                    float flowRibbon = Noise2D(float2(uv.x * 3.8 + scroll.x, uv.y * 9.5 + n1 * 0.8));
                    float currentSignal = streak * 0.55 + flowRibbon * 0.45;
                    foamMask = smoothstep(_FoamThreshold, _FoamThreshold + 0.14, currentSignal) * 0.65;

                    float bankFoam = smoothstep(0.16, 0.04, bankDist) * smoothstep(0.0, 0.06, bankDist);
                    foamMask = saturate(foamMask + bankFoam * (0.45 + 0.35 * n2));

                    edgeAlpha = smoothstep(0.0, _EdgeSoftness, uv.y) * smoothstep(0.0, _EdgeSoftness, 1.0 - uv.y);
                }

                half3 color = lerp(baseWater, _FoamColor.rgb, foamMask);
                color += _FoamColor.rgb * (foamMask * _FoamEmission);
                color = MixFog(color, input.fogFactor);

                half alpha = _Alpha * edgeAlpha;
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
