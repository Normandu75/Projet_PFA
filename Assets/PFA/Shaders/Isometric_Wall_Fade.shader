Shader "ProjetPFA/Isometric Wall Fade"
{
    Properties
    {
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Couleur", Color) = (1, 1, 1, 1)
        _OcclusionOpacity("Opacité", Range(0, 1)) = 1
        [HideInInspector] _OcclusionWallDepth("Épaisseur du mur", Float) = 1.1
        [HideInInspector] _OcclusionPlaneCount("Nombre de murs", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" }
        ZWrite On
        ZTest LEqual
        Cull Back

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        #define MAX_WALL_PLANES 8
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _OcclusionPlanes[MAX_WALL_PLANES];
            float4 _OcclusionWallLimits[MAX_WALL_PLANES];
            float _OcclusionPlaneOpacities[MAX_WALL_PLANES];
            float _OcclusionWallDepth;
            float _OcclusionPlaneCount;
            half4 _BaseColor;
            half _OcclusionOpacity;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            float3 positionWS : TEXCOORD2;
            half fogFactor : TEXCOORD3;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings WallVertex(Attributes input)
        {
            Varyings output;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs position = GetVertexPositionInputs(input.positionOS);
            output.positionCS = position.positionCS;
            output.positionWS = position.positionWS;
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.fogFactor = ComputeFogFactor(output.positionCS.z);
            return output;
        }

        void ApplyWallFade(Varyings input)
        {
            float alpha = _OcclusionOpacity;
            float3 surfaceNormal = NormalizeNormalPerPixel(input.normalWS);
            // Les limites suivent le pan sélectionné à l'intérieur du maillage.
            [loop] for (int i = 0; i < (int)_OcclusionPlaneCount; i++)
            {
                float depthIntoWall = -dot(_OcclusionPlanes[i], float4(input.positionWS, 1.0));
                float coverage = smoothstep(-0.15, -0.02, depthIntoWall)
                    * (1.0 - smoothstep(_OcclusionWallDepth, _OcclusionWallDepth + 0.14, depthIntoWall));
                float3 normal = _OcclusionPlanes[i].xyz;
                float3 reference = abs(normal.y) > 0.99 ? float3(0, 0, 1) : float3(0, 1, 0);
                float3 horizontal = normalize(cross(reference, normal));
                float3 vertical = cross(normal, horizontal);
                float2 uv = float2(dot(horizontal, input.positionWS), dot(vertical, input.positionWS));
                float4 limits = _OcclusionWallLimits[i];
                float2 margin = min(uv - limits.xy, limits.zw - uv);
                coverage *= smoothstep(-0.02, 0.0, min(margin.x, margin.y));
                coverage *= smoothstep(0.65, 0.95, abs(dot(surfaceNormal, normal)));
                alpha = min(alpha, lerp(1.0, _OcclusionPlaneOpacities[i], coverage));
            }

            // Découpe stable et cohérente entre la couleur, la profondeur et les normales.
            float threshold = frac(52.9829189 * frac(dot(floor(input.positionCS.xy),
                float2(0.06711056, 0.00583715))));
            clip(alpha - threshold);
        }
        ENDHLSL

        Pass
        {
            Name "WallFade"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WallVertex
            #pragma fragment WallFragment
            #pragma multi_compile_fog
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half3 DiffuseLight(Light light, half3 normalWS)
            {
                return light.color * saturate(dot(normalWS, light.direction)) * light.distanceAttenuation;
            }

            half4 WallFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ApplyWallFade(input);

                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                half3 illumination = SampleSH(normalWS) + DiffuseLight(GetMainLight(), normalWS);
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = input.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        illumination += DiffuseLight(GetAdditionalLight(lightIndex, input.positionWS), normalWS);
                    LIGHT_LOOP_END
                #endif

                half3 surface = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                return half4(MixFog(surface * illumination, input.fogFactor), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WallVertex
            #pragma fragment WallDepth

            float WallDepth(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ApplyWallFade(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WallVertex
            #pragma fragment WallNormals

            half4 WallNormals(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ApplyWallFade(input);
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            // Le recul de visibilité dépend de la caméra de jeu et ne modifie pas les ombres.
            #define Attributes WallShadowAttributes
            #define Varyings WallShadowVaryings
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            #undef Attributes
            #undef Varyings
            ENDHLSL
        }
    }
}
