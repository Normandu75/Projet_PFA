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

        // Positif quand le fragment se trouve devant la surface visible.
        float DepthDifference(float4 positionCS)
        {
            float2 uv = positionCS.xy / GetScaledScreenParams().xy;
            float sceneDepth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                return positionCS.z - sceneDepth;
            #else
                return sceneDepth - positionCS.z;
            #endif
        }

        #define MASK_DEPTH_TOLERANCE 0.000002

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
            #define MAX_DOOR_LIGHTS 8

            CBUFFER_START(UnityPerMaterial)
                float4 _RobotOriginRange;
                float4 _RobotDirectionCone;
                float4 _CharacterOriginRange;
                float4 _LightShadowIndices;
                float4 _WaitingOriginRange;
                float4 _DoorLightOrigins[MAX_DOOR_LIGHTS];
                float _DoorLightCount;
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

            half RobotBeam(float3 positionWS)
            {
                float3 fromRobot = positionWS - _RobotOriginRange.xyz;
                float range = _RobotOriginRange.w;
                float distanceToRobot = length(fromRobot);
                float forwardDistance = dot(fromRobot, _RobotDirectionCone.xyz);

                // Rejet par le plan proche, la portée et l'ouverture du champ de vision.
                if (forwardDistance <= 0.0 || distanceToRobot >= range)
                    return 0.0h;

                float3 direction = fromRobot / max(distanceToRobot, 0.0001);
                float outer = _RobotDirectionCone.w;
                float angle = dot(direction, _RobotDirectionCone.xyz);
                if (angle <= outer)
                    return 0.0h;

                float angularFade = smoothstep(outer, lerp(outer, 1.0, 0.28), angle);
                float rangeFade = 1.0 - smoothstep(range * 0.80, range, distanceToRobot);
                return angularFade * rangeFade * LightVisibility(_LightShadowIndices.x, positionWS, -direction);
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

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.positionCS.xy / GetScaledScreenParams().xy;
                if (SAMPLE_TEXTURE2D_X(_ExemptionMask, sampler_PointClamp, UnityStereoTransformScreenSpaceTex(uv)).r > 0.0h)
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
                half visibility = max(RobotBeam(positionWS), CharacterHalo(positionWS));
                visibility = max(visibility, PointLightReveal(positionWS, _WaitingOriginRange));
                [loop] for (int i = 0; i < (int)_DoorLightCount; i++)
                    visibility = max(visibility, PointLightReveal(positionWS, _DoorLightOrigins[i]));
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

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MaskVertex
            #pragma fragment MaskFragment

            half MaskFragment(MaskVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(DepthDifference(input.positionCS) + MASK_DEPTH_TOLERANCE);
                return 1.0h;
            }
            ENDHLSL
        }

        Pass
        {
            Name "OccludingWallMask"
            ZWrite Off
            ZTest Always
            Cull Off
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MaskVertex
            #pragma fragment WallMaskFragment

            half4 WallMaskFragment(MaskVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                // Le filtre couvre la surface visible du pan, qui reste opaque.
                clip(MASK_DEPTH_TOLERANCE - abs(DepthDifference(input.positionCS)));
                return half4(1, 0, 0, 0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "OccludedCharacterMask"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend One One
            BlendOp Max
            ColorMask GB

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MaskVertex
            #pragma fragment CharacterMaskFragment

            half4 CharacterMaskFragment(MaskVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half visible = step(-MASK_DEPTH_TOLERANCE, DepthDifference(input.positionCS));
                // Écarte du filtre les pixels où une autre partie du personnage est déjà visible.
                return half4(0, 1.0h - visible, visible, 0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "IsometricOcclusionFilter"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment OcclusionFilterFragment
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_OcclusionMask);
            half _WallFilterOpacity;
            half4 _OccludedCharacterColor;

            half4 OcclusionFilterFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.positionCS.xy / GetScaledScreenParams().xy;
                half3 mask = SAMPLE_TEXTURE2D_X(_OcclusionMask, sampler_PointClamp, UnityStereoTransformScreenSpaceTex(uv)).rgb;
                clip(mask.r - 0.5h);

                // Réutilise la trame à l'écran du filtre d'occlusion.
                float grain = frac(52.9829189 * frac(dot(floor(input.positionCS.xy), float2(0.06711056, 0.00583715))));
                half pattern = lerp(0.65h, 1.0h, step(0.5, grain));
                half silhouette = mask.g * (1.0h - mask.b);
                half opacity = lerp(_WallFilterOpacity, _OccludedCharacterColor.a, silhouette) * pattern;
                return half4(_OccludedCharacterColor.rgb * silhouette, opacity);
            }
            ENDHLSL
        }
    }
}
