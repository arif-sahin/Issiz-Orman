Shader "IssizOrman/StylizedTreeOcclusionDither"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1, 1, 1, 1)
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.08
        _OcclusionFade("Occlusion Fade", Range(0.0, 1.0)) = 0.0
        _TrunkKeepHeight("Solid Trunk Height (World Meters)", Float) = 1.35
        _FadeTransitionBand("Canopy Transition Band (Meters)", Float) = 0.60
        _CanopyMinOpacity("Ghost Canopy Opacity", Range(0.0, 0.5)) = 0.07
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "AlphaTest"
        }
        LOD 200

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _Smoothness;
                float  _OcclusionFade;
                float  _TrunkKeepHeight;
                float  _FadeTransitionBand;
                float  _CanopyMinOpacity;
            CBUFFER_END

            static const float kBayer4x4[16] = {
                 0.0 / 16.0,  8.0 / 16.0,  2.0 / 16.0, 10.0 / 16.0,
                12.0 / 16.0,  4.0 / 16.0, 14.0 / 16.0,  6.0 / 16.0,
                 3.0 / 16.0, 11.0 / 16.0,  1.0 / 16.0,  9.0 / 16.0,
                15.0 / 16.0,  7.0 / 16.0, 13.0 / 16.0,  5.0 / 16.0
            };

            // Keeps tree trunk & roots (heightAboveRoot <= _TrunkKeepHeight) 100% solid,
            // while smoothly screen-door dithering ONLY the overhanging upper canopy.
            void ApplyTreeCanopyDither(float heightAboveRoot, float2 screenPixel)
            {
                if (_OcclusionFade <= 0.005)
                    return;

                float band = max(0.15, _FadeTransitionBand);
                float canopyMask = saturate((heightAboveRoot - _TrunkKeepHeight) / band);
                float targetOpacity = lerp(1.0, _CanopyMinOpacity, _OcclusionFade * canopyMask);
                if (targetOpacity >= 0.995)
                    return;

                int2 p = int2(fmod(abs(screenPixel), 4.0));
                float threshold = kBayer4x4[p.y * 4 + p.x];
                clip(targetOpacity - threshold - 0.001);
            }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS      : SV_POSITION;
                float2 uv              : TEXCOORD0;
                float3 positionWS      : TEXCOORD1;
                float3 normalWS        : TEXCOORD2;
                float  heightAboveRoot : TEXCOORD3;
                float  fogFactor       : TEXCOORD4;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.heightAboveRoot = posInputs.positionWS.y - unity_ObjectToWorld._m13;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                ApplyTreeCanopyDither(IN.heightAboveRoot, IN.positionCS.xy);

                half4 texCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 albedo = texCol.rgb * _BaseColor.rgb;
                half3 normalWS = normalize(IN.normalWS);

                // Main directional light + ambient SH matching stylized URP/Lit
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half NdotL = saturate(dot(normalWS, mainLight.direction));
                half3 lit = albedo * (SampleSH(normalWS) + mainLight.color * (NdotL * mainLight.shadowAttenuation));

                // Additional point/spot lights (campfires, hearths, altar blue flame — Forward+ & Forward compatible)
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = IN.positionWS;
                    inputData.normalWS = normalWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light addLight = GetAdditionalLight(lightIndex, IN.positionWS);
                        half addNdotL = saturate(dot(normalWS, addLight.direction));
                        lit += albedo * addLight.color * (addNdotL * addLight.distanceAttenuation * addLight.shadowAttenuation);
                    LIGHT_LOOP_END
                #endif

                lit = MixFog(lit, IN.fogFactor);
                return half4(lit, 1.0);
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
            #pragma target 3.0
            #pragma vertex vertDepth
            #pragma fragment fragDepth

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS      : SV_POSITION;
                float  heightAboveRoot : TEXCOORD0;
            };

            Varyings vertDepth(Attributes IN)
            {
                Varyings OUT;
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(positionWS);
                OUT.heightAboveRoot = positionWS.y - unity_ObjectToWorld._m13;
                return OUT;
            }

            half fragDepth(Varyings IN) : SV_TARGET
            {
                ApplyTreeCanopyDither(IN.heightAboveRoot, IN.positionCS.xy);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vertDepthNormals
            #pragma fragment fragDepthNormals

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS      : SV_POSITION;
                float3 normalWS        : TEXCOORD0;
                float  heightAboveRoot : TEXCOORD1;
            };

            Varyings vertDepthNormals(Attributes IN)
            {
                Varyings OUT;
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(positionWS);
                OUT.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(IN.normalOS));
                OUT.heightAboveRoot = positionWS.y - unity_ObjectToWorld._m13;
                return OUT;
            }

            half4 fragDepthNormals(Varyings IN) : SV_TARGET
            {
                ApplyTreeCanopyDither(IN.heightAboveRoot, IN.positionCS.xy);
                return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}
