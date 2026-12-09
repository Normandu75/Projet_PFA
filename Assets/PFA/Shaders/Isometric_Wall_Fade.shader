Shader "ProjetPFA/Isometric Wall Fade"
{
    Properties
    {
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Couleur", Color) = (1, 1, 1, 1)
        _Cutoff("Seuil alpha", Range(0, 1)) = 0.5
        _Smoothness("Lissage", Range(0, 1)) = 0.5
        _Metallic("Métallique", Range(0, 1)) = 0
        _MetallicGlossMap("Texture métallique", 2D) = "white" {}
        _SpecColor("Couleur spéculaire", Color) = (0.2, 0.2, 0.2, 1)
        _SpecGlossMap("Texture spéculaire", 2D) = "white" {}
        _BumpScale("Intensité des normales", Float) = 1
        [Normal] _BumpMap("Normales", 2D) = "bump" {}
        _Parallax("Parallaxe", Float) = 0.005
        _ParallaxMap("Hauteur", 2D) = "black" {}
        _OcclusionStrength("Occlusion ambiante", Float) = 1
        _OcclusionMap("Texture d'occlusion", 2D) = "white" {}
        [HDR] _EmissionColor("Émission", Color) = (0, 0, 0, 1)
        _EmissionMap("Texture d'émission", 2D) = "white" {}
        _DetailMask("Masque de détail", 2D) = "white" {}
        _DetailAlbedoMapScale("Intensité du détail", Float) = 1
        _DetailAlbedoMap("Texture de détail", 2D) = "linearGrey" {}
        _DetailNormalMapScale("Intensité des normales de détail", Float) = 1
        [Normal] _DetailNormalMap("Normales de détail", 2D) = "bump" {}
        [HideInInspector] _ClearCoatMask("_ClearCoatMask", Float) = 0
        [HideInInspector] _ClearCoatSmoothness("_ClearCoatSmoothness", Float) = 0
        [HideInInspector] _Surface("_Surface", Float) = 0
        [HideInInspector] _Cull("_Cull", Float) = 2
        _OcclusionOpacity("Opacité", Range(0, 1)) = 1
        [HideInInspector] _OcclusionWallDepth("Épaisseur du mur", Float) = 1.1
        [HideInInspector] _OcclusionPlaneCount("Nombre de murs", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "UniversalMaterialType" = "Lit" "RenderPipeline" = "UniversalPipeline" }
        ZWrite On
        ZTest LEqual
        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"

        #define MAX_WALL_PLANES 8
        float4 _OcclusionPlanes[MAX_WALL_PLANES];
        float4 _OcclusionWallLimits[MAX_WALL_PLANES];
        float _OcclusionPlaneOpacities[MAX_WALL_PLANES];
        float _OcclusionWallDepth;
        float _OcclusionPlaneCount;
        half _OcclusionOpacity;

        struct WallAttributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct WallVaryings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            float3 positionWS : TEXCOORD2;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        WallVaryings WallVertex(WallAttributes input)
        {
            WallVaryings output;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs position = GetVertexPositionInputs(input.positionOS);
            output.positionCS = position.positionCS;
            output.positionWS = position.positionWS;
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            return output;
        }

        void ApplyWallFade(float4 positionCS, float3 positionWS, float3 normalWS)
        {
            float alpha = _OcclusionOpacity;
            float3 surfaceNormal = NormalizeNormalPerPixel(normalWS);
            // Les limites suivent le pan sélectionné à l'intérieur du maillage.
            [loop] for (int i = 0; i < (int)_OcclusionPlaneCount; i++)
            {
                float depthIntoWall = -dot(_OcclusionPlanes[i], float4(positionWS, 1.0));
                float coverage = smoothstep(-0.15, -0.02, depthIntoWall)
                    * (1.0 - smoothstep(_OcclusionWallDepth, _OcclusionWallDepth + 0.14, depthIntoWall));
                float3 normal = _OcclusionPlanes[i].xyz;
                float3 reference = abs(normal.y) > 0.99 ? float3(0, 0, 1) : float3(0, 1, 0);
                float3 horizontal = normalize(cross(reference, normal));
                float3 vertical = cross(normal, horizontal);
                float2 uv = float2(dot(horizontal, positionWS), dot(vertical, positionWS));
                float4 limits = _OcclusionWallLimits[i];
                float2 margin = min(uv - limits.xy, limits.zw - uv);
                coverage *= smoothstep(-0.02, 0.0, min(margin.x, margin.y));
                coverage *= smoothstep(0.65, 0.95, abs(dot(surfaceNormal, normal)));
                alpha = min(alpha, lerp(1.0, _OcclusionPlaneOpacities[i], coverage));
            }

            // Découpe stable et cohérente entre la couleur, la profondeur et les normales.
            float threshold = frac(52.9829189 * frac(dot(floor(positionCS.xy),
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
            #pragma vertex LitPassVertex
            #pragma fragment WallLitFragment

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SPECULAR_SETUP
            #pragma multi_compile_local_fragment _ _OCCLUSION_UNLIT

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #ifndef REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
                #define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
            #endif
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            void WallLitFragment(Varyings input, out half4 color : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out uint renderingLayers : SV_Target1
                #endif
            )
            {
                ApplyWallFade(input.positionCS, input.positionWS, input.normalWS);

                #if defined(_OCCLUSION_UNLIT)
                    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                    half4 albedo = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
                    half alpha = Alpha(albedo.a, _BaseColor, _Cutoff);
                    #ifdef _ADDITIONAL_LIGHTS_VERTEX
                        half fog = input.fogFactorAndVertexLight.x;
                    #else
                        half fog = input.fogFactor;
                    #endif
                    fog = InitializeInputDataFog(float4(input.positionWS, 1.0), fog);
                    color = half4(MixFog(albedo.rgb * _BaseColor.rgb, fog), OutputAlpha(alpha, false));
                    #ifdef _WRITE_RENDERING_LAYERS
                        renderingLayers = EncodeMeshRenderingLayer();
                    #endif
                #else
                    // Le fondu supprime des pixels, puis URP éclaire normalement ceux qui restent.
                    LitPassFragment(input, color
                        #ifdef _WRITE_RENDERING_LAYERS
                            , renderingLayers
                        #endif
                    );
                #endif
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
            #pragma shader_feature_local_fragment _ALPHATEST_ON

            float WallDepth(WallVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                #if defined(_ALPHATEST_ON)
                    Alpha(SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap)).a, _BaseColor, _Cutoff);
                #endif
                ApplyWallFade(input.positionCS, input.positionWS, input.normalWS);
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
            #pragma shader_feature_local_fragment _ALPHATEST_ON

            half4 WallNormals(WallVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                #if defined(_ALPHATEST_ON)
                    Alpha(SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap)).a, _BaseColor, _Cutoff);
                #endif
                ApplyWallFade(input.positionCS, input.positionWS, input.normalWS);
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
            #pragma shader_feature_local_fragment _ALPHATEST_ON

            // Le recul de visibilité dépend de la caméra de jeu et ne modifie pas les ombres.
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
    }
}
