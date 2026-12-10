using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

public sealed class S_Robot_Vision_Renderer_Feature : ScriptableRendererFeature
{
    [SerializeField] private Shader shader;

    private Material material;
    private VisibilityPass pass;

    public override void Create()
    {
        CoreUtils.Destroy(material);
        material = shader != null ? CoreUtils.CreateEngineMaterial(shader) : null;
        pass = material != null ? new VisibilityPass(material) : null;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        Camera camera = renderingData.cameraData.camera;
        if (pass == null || !Application.isPlaying || camera.cameraType != CameraType.Game ||
            !camera.TryGetComponent(out S_Robot_Vision vision) || !vision.isActiveAndEnabled)
        {
            return;
        }

        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(material);
        material = null;
        pass = null;
    }

    private sealed class VisibilityPass : ScriptableRenderPass
    {
        private const int MaxPointLights = 16; // Doit correspondre à MAX_POINT_LIGHTS dans Robot_Vision.shader.
        private const int MaxAlertLights = 8; // Doit correspondre à MAX_ALERT_LIGHTS dans Robot_Vision.shader.

        private static readonly int RobotOriginRange = Shader.PropertyToID("_RobotOriginRange");
        private static readonly int RobotDirectionCone = Shader.PropertyToID("_RobotDirectionCone");
        private static readonly int CharacterOriginRange = Shader.PropertyToID("_CharacterOriginRange");
        private static readonly int WaitingOriginRange = Shader.PropertyToID("_WaitingOriginRange");
        private static readonly int PointLightOrigins = Shader.PropertyToID("_PointLightOrigins");
        private static readonly int PointLightShadowIndices = Shader.PropertyToID("_PointLightShadowIndices");
        private static readonly int PointLightCount = Shader.PropertyToID("_PointLightCount");
        private static readonly int AlertLightOrigins = Shader.PropertyToID("_AlertLightOrigins");
        private static readonly int AlertLightDirections = Shader.PropertyToID("_AlertLightDirections");
        private static readonly int AlertLightShadowIndices = Shader.PropertyToID("_AlertLightShadowIndices");
        private static readonly int AlertLightCount = Shader.PropertyToID("_AlertLightCount");
        private static readonly int ShadowVisibility = Shader.PropertyToID("_ShadowVisibility");
        private static readonly int LightShadowIndices = Shader.PropertyToID("_LightShadowIndices");
        private static readonly int ExemptionMask = Shader.PropertyToID("_ExemptionMask");

        private readonly Material material;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

        private sealed class PassData
        {
            public Material material;
            public MaterialPropertyBlock properties;
            public Vector4 robotOriginRange;
            public Vector4 robotDirectionCone;
            public Vector4 characterOriginRange;
            public Vector4 lightShadowIndices;
            public Vector4 waitingOriginRange;
            public readonly Vector4[] pointLightOrigins = new Vector4[MaxPointLights];
            public readonly Light[] pointLights = new Light[MaxPointLights];
            public readonly float[] pointLightShadowIndices = new float[MaxPointLights];
            public int pointLightCount;
            public readonly Light[] alertLights = new Light[MaxAlertLights];
            public readonly Vector4[] alertLightOrigins = new Vector4[MaxAlertLights];
            public readonly Vector4[] alertLightDirections = new Vector4[MaxAlertLights];
            public readonly float[] alertLightShadowIndices = new float[MaxAlertLights];
            public int alertLightCount;
            public float shadowVisibility;
            public TextureHandle exemptionMask;
        }

        private sealed class ExemptionPassData
        {
            public Material material;
            public IReadOnlyCollection<Renderer> renderers;
            public IReadOnlyCollection<Renderer> enemyRenderers;
            public IReadOnlyCollection<Renderer> grenadeModels;
            public int cullingMask;
        }

        public VisibilityPass(Material material)
        {
            this.material = material;
            profilingSampler = new ProfilingSampler("Robot vision");
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            if (!resources.cameraDepthTexture.IsValid() || !resources.activeColorTexture.IsValid())
                return;

            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            S_Robot_Vision vision = cameraData.camera.GetComponent<S_Robot_Vision>();
            S_Field_Of_View fieldOfView = vision.RobotFieldOfView;
            Light beam = fieldOfView != null ? fieldOfView.Flashlight : null;
            bool hasBeam = fieldOfView != null && fieldOfView.isActiveAndEnabled && fieldOfView.isActive &&
                fieldOfView.viewRadius > 0f && EmitsLight(beam) && beam.type == LightType.Spot;
            Light halo = vision.CharacterHalo;
            bool hasHalo = EmitsLight(halo);
            TextureHandle exemptionMask = RenderVisibilityMask(renderGraph, cameraData.cameraTargetDescriptor,
                resources.cameraDepthTexture, vision, cameraData.camera.cullingMask);

            using var builder = renderGraph.AddRasterRenderPass<PassData>("Robot vision", out var data, profilingSampler);
            data.material = material;
            data.properties = properties;
            data.robotOriginRange = hasBeam ? WithW(fieldOfView.ViewOrigin, fieldOfView.viewRadius) : Vector4.zero;
            if (hasBeam)
            {
                float halfAngle = beam.spotAngle * 0.5f * Mathf.Deg2Rad;
                data.robotDirectionCone = WithW(fieldOfView.ViewDirection, Mathf.Cos(halfAngle));
            }
            else
            {
                data.robotDirectionCone = Vector4.zero;
            }

            data.characterOriginRange = hasHalo ? WithW(halo.transform.position, halo.range) : Vector4.zero;
            Light waiting = fieldOfView != null ? fieldOfView.WaitingLight : null;
            data.waitingOriginRange = EmitsLight(waiting)
                ? WithW(waiting.transform.position, waiting.range) : Vector4.zero;
            data.pointLightCount = 0;
            CollectPointLights(Grenade.ActiveLights, float.PositiveInfinity, data);
            CollectPointLights(vision.DoorLights, vision.DoorLightRevealRange, data);
            CollectAlertLights(vision.AlertLights, data);
            data.shadowVisibility = vision.ShadowVisibility;
            data.lightShadowIndices = new Vector4(-1f, -1f, 0f, 0f);
            data.exemptionMask = exemptionMask;
            builder.UseTexture(exemptionMask, AccessFlags.Read);
            builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);

            if (resources.additionalShadowsTexture.IsValid() && FindShadowIndices(frameData.Get<UniversalLightData>(),
                    hasBeam ? beam : null, hasHalo ? halo : null, data))
                builder.UseTexture(resources.additionalShadowsTexture, AccessFlags.Read);

            // Le shader multiplie la couleur déjà rendue dans le tampon.
            builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
            builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
            {
                MaterialPropertyBlock block = data.properties;
                block.SetVector(RobotOriginRange, data.robotOriginRange);
                block.SetVector(RobotDirectionCone, data.robotDirectionCone);
                block.SetVector(CharacterOriginRange, data.characterOriginRange);
                block.SetVector(LightShadowIndices, data.lightShadowIndices);
                block.SetVector(WaitingOriginRange, data.waitingOriginRange);
                block.SetFloat(PointLightCount, data.pointLightCount);
                if (data.pointLightCount > 0)
                {
                    block.SetVectorArray(PointLightOrigins, data.pointLightOrigins);
                    block.SetFloatArray(PointLightShadowIndices, data.pointLightShadowIndices);
                }
                block.SetFloat(AlertLightCount, data.alertLightCount);
                if (data.alertLightCount > 0)
                {
                    block.SetVectorArray(AlertLightOrigins, data.alertLightOrigins);
                    block.SetVectorArray(AlertLightDirections, data.alertLightDirections);
                    block.SetFloatArray(AlertLightShadowIndices, data.alertLightShadowIndices);
                }
                block.SetFloat(ShadowVisibility, data.shadowVisibility);
                block.SetTexture(ExemptionMask, (Texture)data.exemptionMask);
                context.cmd.DrawProcedural(Matrix4x4.identity, data.material, 0, MeshTopology.Triangles, 3, 1, block);
            });
        }

        private TextureHandle RenderVisibilityMask(RenderGraph graph, RenderTextureDescriptor descriptor,
            TextureHandle depth, S_Robot_Vision vision, int cullingMask)
        {
            IReadOnlyCollection<Renderer> grenadeModels = Grenade.ActiveModels;
            if (vision.VisibleRenderers.Count == 0 && vision.EnemyRenderers.Count == 0 && grenadeModels.Count == 0)
                return descriptor.dimension == TextureDimension.Tex2DArray
                    ? graph.defaultResources.blackTextureArrayXR
                    : graph.defaultResources.blackTexture;

            descriptor.graphicsFormat = GraphicsFormat.R8G8_UNorm;
            descriptor.depthStencilFormat = GraphicsFormat.None;
            descriptor.msaaSamples = 1;
            TextureHandle mask = UniversalRenderer.CreateRenderGraphTexture(graph, descriptor, "Masque de visibilité", true);
            using var builder = graph.AddRasterRenderPass<ExemptionPassData>("Masque de visibilité", out var data);
            data.material = material;
            data.renderers = vision.VisibleRenderers;
            data.enemyRenderers = vision.EnemyRenderers;
            data.grenadeModels = grenadeModels;
            data.cullingMask = cullingMask;
            builder.UseTexture(depth, AccessFlags.Read);
            builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
            builder.SetRenderFunc(static (ExemptionPassData data, RasterGraphContext context) =>
            {
                DrawMask(context.cmd, data.material, data.renderers, 1, data.cullingMask);
                DrawMask(context.cmd, data.material, data.grenadeModels, 1, data.cullingMask);
                DrawMask(context.cmd, data.material, data.enemyRenderers, 2, data.cullingMask);
            });
            return mask;
        }

        private static void DrawMask(RasterCommandBuffer cmd, Material material,
            IReadOnlyCollection<Renderer> renderers, int shaderPass, int cullingMask)
        {
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || renderer.forceRenderingOff ||
                    !renderer.gameObject.activeInHierarchy || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                    (cullingMask & (1 << renderer.gameObject.layer)) == 0)
                    continue;

                Mesh mesh = renderer is SkinnedMeshRenderer skinned
                    ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null)
                    continue;

                for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    cmd.DrawRenderer(renderer, material, submesh, shaderPass);
            }
        }

        private static void CollectPointLights(IReadOnlyCollection<Light> lights, float revealRange, PassData data)
        {
            if (revealRange <= 0f)
                return;

            foreach (Light light in lights)
            {
                if (data.pointLightCount == MaxPointLights)
                    break;
                if (!EmitsLight(light) || light.type != LightType.Point)
                    continue;

                int index = data.pointLightCount++;
                data.pointLights[index] = light;
                data.pointLightOrigins[index] = WithW(light.transform.position, Mathf.Min(light.range, revealRange));
                data.pointLightShadowIndices[index] = -1f;
            }
        }

        private static void CollectAlertLights(IReadOnlyList<Light> lights, PassData data)
        {
            data.alertLightCount = 0;
            foreach (Light light in lights)
            {
                if (!EmitsLight(light) || (light.type != LightType.Spot && light.type != LightType.Point))
                    continue;

                int index = data.alertLightCount++;
                data.alertLights[index] = light;
                data.alertLightOrigins[index] = WithW(light.transform.position, light.range);
                float cone = light.type == LightType.Spot ? Mathf.Cos(light.spotAngle * 0.5f * Mathf.Deg2Rad) : -1f;
                data.alertLightDirections[index] = WithW(light.transform.forward, cone);
                data.alertLightShadowIndices[index] = -1f;
                if (data.alertLightCount == MaxAlertLights)
                    break;
            }
        }

        private static bool EmitsLight(Light light) =>
            light != null && light.isActiveAndEnabled && light.intensity > 0f && light.range > 0f;

        private static Vector4 WithW(Vector3 vector, float w) =>
            new Vector4(vector.x, vector.y, vector.z, w);

        private static bool FindShadowIndices(UniversalLightData lights, Light beam, Light halo, PassData data)
        {
            // Les deux renderers du projet sont Forward. L'atlas URP utilise l'ordre des lumières
            // visibles en excluant la lumière principale, y compris les lumières sans ombres.
            bool usesAtlas = false;
            int additionalIndex = 0;
            for (int i = 0; i < lights.visibleLights.Length && additionalIndex < lights.additionalLightsCount; i++)
            {
                if (i == lights.mainLightIndex)
                    continue;

                Light light = lights.visibleLights[i].light;
                if (light != null && light.shadows != LightShadows.None)
                {
                    if (light == beam)
                    {
                        data.lightShadowIndices.x = additionalIndex;
                        usesAtlas = true;
                    }
                    if (light == halo)
                    {
                        data.lightShadowIndices.y = additionalIndex;
                        usesAtlas = true;
                    }
                    for (int j = 0; j < data.pointLightCount; j++)
                    {
                        if (data.pointLights[j] != light)
                            continue;

                        data.pointLightShadowIndices[j] = additionalIndex;
                        usesAtlas = true;
                    }
                    for (int j = 0; j < data.alertLightCount; j++)
                    {
                        if (data.alertLights[j] != light)
                            continue;

                        data.alertLightShadowIndices[j] = additionalIndex;
                        usesAtlas = true;
                    }
                }

                additionalIndex++;
            }

            return usesAtlas;
        }
    }
}
