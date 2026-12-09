Shader "Hidden/ProjetPFA/RobotVision"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings MaskVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                return output;
            }

            half MaskFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.positionCS.xy / GetScaledScreenParams().xy;
                float depth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    clip(input.positionCS.z - depth + 0.000002);
                #else
                    clip(depth - input.positionCS.z + 0.000002);
                #endif
                return 1.0h;
            }
            ENDHLSL
        }
    }
}
