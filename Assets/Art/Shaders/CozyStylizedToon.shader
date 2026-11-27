Shader "CozyFocus/StylizedToon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _ShadowTint ("Shadow Tint", Color) = (0.72, 0.76, 0.68, 1)
        _Wrap ("Half-Lambert Wrap", Range(0.0, 1.0)) = 0.55
        _ShadeThreshold ("Shade Threshold", Range(-0.5, 0.5)) = 0.05
        _ShadeSmoothness ("Shade Smoothness", Range(0.02, 1.0)) = 0.48
        _ShadowStrength ("Cast Shadow Strength", Range(0.0, 1.0)) = 0.42
        _AmbientBoost ("Flat Ambient Lift", Range(0.0, 1.0)) = 0.30
        _RimColor ("Subtle Rim Color", Color) = (1, 1, 0.95, 1)
        _RimStrength ("Subtle Rim Strength", Range(0.0, 0.5)) = 0.08
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)

        [Toggle(_USE_VERTEX_SWAY)] _UseSway ("Enable Cloth Sway", Float) = 0
        _SwayAmp ("Sway Amplitude", Float) = 0.035
        _SwaySpeed ("Sway Speed", Float) = 2.0
        _SwayPinY ("Pin Above Local Y", Float) = 0.45
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }
        LOD 200

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma shader_feature_local _USE_VERTEX_SWAY
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadowTint;
                half _Wrap;
                half _ShadeThreshold;
                half _ShadeSmoothness;
                half _ShadowStrength;
                half _AmbientBoost;
                half4 _RimColor;
                half _RimStrength;
                half4 _EmissionColor;
                float _SwayAmp;
                float _SwaySpeed;
                float _SwayPinY;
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
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float3 ApplyClothSway(float3 posOS)
            {
                #if defined(_USE_VERTEX_SWAY)
                    float weight = saturate((_SwayPinY - posOS.y) * 1.35);
                    float wave = sin(_Time.y * _SwaySpeed + posOS.x * 3.5);
                    posOS.z += wave * _SwayAmp * weight;
                    posOS.x += cos(_Time.y * (_SwaySpeed * 0.7) + posOS.y * 2.0) * (_SwayAmp * 0.35) * weight;
                #endif
                return posOS;
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 posOS = ApplyClothSway(input.positionOS.xyz);
                VertexPositionInputs posInputs = GetVertexPositionInputs(posOS);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb;

                half3 normalWS = normalize(input.normalWS);
                half3 viewDirWS = normalize(GetWorldSpaceViewDir(input.positionWS));
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half ndotl = dot(normalWS, mainLight.direction);
                half wrapped = ndotl * (1.0h - _Wrap) + _Wrap;
                half toonRamp = smoothstep(_ShadeThreshold - _ShadeSmoothness, _ShadeThreshold + _ShadeSmoothness, wrapped);
                half castShadow = lerp(1.0h, (half)mainLight.shadowAttenuation, _ShadowStrength);
                half lightFactor = toonRamp * castShadow;

                half3 shadeCol = lerp(_ShadowTint.rgb, mainLight.color, lightFactor);
                half3 ambient = SampleSH(normalWS) * _AmbientBoost;

                half rim = pow(1.0h - saturate(dot(normalWS, viewDirWS)), 3.0h) * _RimStrength;
                half3 finalColor = albedo * (shadeCol + ambient) + _RimColor.rgb * rim + _EmissionColor.rgb;
                finalColor = MixFog(finalColor, input.fogFactor);

                return half4(finalColor, 1.0h);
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
            #pragma target 2.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma shader_feature_local _USE_VERTEX_SWAY
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadowTint;
                half _Wrap;
                half _ShadeThreshold;
                half _ShadeSmoothness;
                half _ShadowStrength;
                half _AmbientBoost;
                half4 _RimColor;
                half _RimStrength;
                half4 _EmissionColor;
                float _SwayAmp;
                float _SwaySpeed;
                float _SwayPinY;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 posOS = input.positionOS.xyz;
                #if defined(_USE_VERTEX_SWAY)
                    float weight = saturate((_SwayPinY - posOS.y) * 1.35);
                    posOS.z += sin(_Time.y * _SwaySpeed + posOS.x * 3.5) * _SwayAmp * weight;
                #endif
                float3 posWS = TransformObjectToWorld(posOS);
                float3 normWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - posWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, lightDir));
                output.positionCS = ApplyShadowClamping(posCS);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
