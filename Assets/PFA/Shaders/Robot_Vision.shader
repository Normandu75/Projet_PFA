Shader "Hidden/ProjetPFA/RobotVision"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        struct MaskAttributes
        {
            float3 positionOS : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct MaskVaryings
        {
            float4 positionCS : SV_POSITION;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        MaskVaryings MaskVertex(MaskAttributes input)
        {
            MaskVaryings output;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.positionCS = TransformObjectToHClip(input.positionOS);
            return output;
        }

        half4 MaskFragment(MaskVaryings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.positionCS.xy / GetScaledScreenParams().xy;
            float depth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                clip(input.positionCS.z - depth + 0.000002);
            #else
                clip(depth - input.positionCS.z + 0.000002);
            #endif
            return half4(1, 1, 0, 0);
        }
        ENDHLSL

        Pass
        {
            Name "RobotVision"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend Zero SrcColor
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Fragment
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_ExemptionMask);
            #define MAX_POINT_LIGHTS 16
            #define MAX_ALERT_LIGHTS 8

            CBUFFER_START(UnityPerMaterial)
                float4 _RobotOriginRange;
                float4 _RobotDirectionCone;
                float4 _CharacterOriginRange;
                float4 _LightShadowIndices;
                float4 _WaitingOriginRange;
                float4 _PointLightOrigins[MAX_POINT_LIGHTS];
                float _PointLightCount;
                float4 _AlertLightOrigins[MAX_ALERT_LIGHTS];
                float4 _AlertLightDirections[MAX_ALERT_LIGHTS];
                float _AlertLightShadowIndices[MAX_ALERT_LIGHTS];
                float _AlertLightCount;
                float _ShadowVisibility;
            CBUFFER_END

            half LightVisibility(float shadowIndex, float3 positionWS, float3 towardLight)
            {
                #if defined(ADDITIONAL_LIGHT_CALCULATE_SHADOWS)
                // Avance légèrement vers la source pour éviter l'auto-ombrage sur les surfaces.
                if (shadowIndex >= 0.0)
                    return AdditionalLightRealtimeShadow((int)shadowIndex, positionWS + towardLight * 0.02, towardLight);
                #endif
                return 1.0h;
            }

            half SpotLightReveal(float3 positionWS, float4 originRange, float4 directionCone, float shadowIndex)
            {
                float3 fromLight = positionWS - originRange.xyz;
                float range = originRange.w;
                float distanceToLight = length(fromLight);
                float forwardDistance = dot(fromLight, directionCone.xyz);

                // Rejet par le plan proche, la portée et l'ouverture du champ de vision.
                if (forwardDistance <= 0.0 || distanceToLight >= range)
                    return 0.0h;

                float3 direction = fromLight / max(distanceToLight, 0.0001);
                float outer = directionCone.w;
                float angle = dot(direction, directionCone.xyz);
                if (angle <= outer)
                    return 0.0h;

                float angularFade = smoothstep(outer, lerp(outer, 1.0, 0.28), angle);
                float rangeFade = 1.0 - smoothstep(range * 0.80, range, distanceToLight);
                return angularFade * rangeFade * LightVisibility(shadowIndex, positionWS, -direction);
            }

            half CharacterHalo(float3 positionWS)
            {
                float3 towardLight = _CharacterOriginRange.xyz - positionWS;
                float range = _CharacterOriginRange.w;
                float distanceToLight = length(towardLight);
                if (distanceToLight >= range)
                    return 0.0h;

                float rangeFade = 1.0 - smoothstep(range * 0.65, range, distanceToLight);
                return rangeFade * LightVisibility(
                    _LightShadowIndices.y, positionWS, towardLight / max(distanceToLight, 0.0001));
            }

            half PointLightReveal(float3 positionWS, float4 originRange)
            {
                float range = originRange.w;
                float distanceToLight = distance(positionWS, originRange.xyz);
                if (distanceToLight >= range)
                    return 0.0h;

                return 1.0h - smoothstep(range * 0.65, range, distanceToLight);
            }

            half AlertLightReveal(float3 positionWS, int index)
            {
                float4 originRange = _AlertLightOrigins[index];
                float4 directionCone = _AlertLightDirections[index];
                float shadowIndex = _AlertLightShadowIndices[index];
                if (directionCone.w >= 0.0)
                    return SpotLightReveal(positionWS, originRange, directionCone, shadowIndex);

                half reveal = PointLightReveal(positionWS, originRange);
                if (reveal <= 0.0h)
                    return 0.0h;

                float3 towardLight = originRange.xyz - positionWS;
                towardLight /= max(length(towardLight), 0.0001);
                return reveal * LightVisibility(shadowIndex, positionWS, towardLight);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.positionCS.xy / GetScaledScreenParams().xy;
                half2 mask = SAMPLE_TEXTURE2D_X(_ExemptionMask, sampler_PointClamp, UnityStereoTransformScreenSpaceTex(uv)).rg;
                if (mask.r > 0.0h)
                    return 1.0h;

                float depth = SampleSceneDepth(uv);

                #if UNITY_REVERSED_Z
                    if (depth <= 0.0)
                        return 0.0h;
                #else
                    if (depth >= 1.0)
                        return 0.0h;
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
                #endif

                float3 positionWS = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                half visibility = max(SpotLightReveal(positionWS, _RobotOriginRange, _RobotDirectionCone,
                    _LightShadowIndices.x), CharacterHalo(positionWS));
                visibility = max(visibility, PointLightReveal(positionWS, _WaitingOriginRange));
                [loop] for (int i = 0; i < (int)_PointLightCount; i++)
                    visibility = max(visibility, PointLightReveal(positionWS, _PointLightOrigins[i]));
                // Le modèle de l'ennemi reste tributaire des autres sources de visibilité.
                if (mask.g > 0.0h)
                    return half4(visibility.xxx, 1.0h);

                [loop] for (int j = 0; j < (int)_AlertLightCount; j++)
                    visibility = max(visibility, AlertLightReveal(positionWS, j));

                half brightness = lerp(_ShadowVisibility, 1.0h, visibility);
                return half4(brightness, brightness, brightness, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "VisionExemptionMask"
            ZWrite Off
            ZTest Always
            Cull Off
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MaskVertex
            #pragma fragment MaskFragment
            ENDHLSL
        }

        Pass
        {
            Name "VisionEnemyMask"
            ZWrite Off
            ZTest Always
            Cull Off
            ColorMask G

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MaskVertex
            #pragma fragment MaskFragment
            ENDHLSL
        }
    }
}
