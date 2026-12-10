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
        private const int MaxDoorLights = 8; // Doit correspondre à MAX_DOOR_LIGHTS dans Robot_Vision.shader.

        private static readonly int RobotOriginRange = Shader.PropertyToID("_RobotOriginRange");
        private static readonly int RobotDirectionCone = Shader.PropertyToID("_RobotDirectionCone");
        private static readonly int CharacterOriginRange = Shader.PropertyToID("_CharacterOriginRange");
        private static readonly int WaitingOriginRange = Shader.PropertyToID("_WaitingOriginRange");
        private static readonly int DoorLightOrigins = Shader.PropertyToID("_DoorLightOrigins");
        private static readonly int DoorLightCount = Shader.PropertyToID("_DoorLightCount");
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
            public readonly Vector4[] doorLightOrigins = new Vector4[MaxDoorLights];
            public int doorLightCount;
            public float shadowVisibility;
            public TextureHandle exemptionMask;
        }

        private sealed class ExemptionPassData
        {
            public Material material;
            public IReadOnlyCollection<Renderer> renderers;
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
            TextureHandle exemptionMask = RenderExemptionMask(renderGraph, cameraData.cameraTargetDescriptor,
                resources.cameraDepthTexture, vision.VisibleRenderers, cameraData.camera.cullingMask);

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
            data.doorLightCount = 0;
            if (vision.DoorLightRevealRange > 0f)
            {
                foreach (Light light in vision.DoorLights)
                {
                    if (!EmitsLight(light) || light.type != LightType.Point)
                        continue;

                    data.doorLightOrigins[data.doorLightCount++] = WithW(light.transform.position,
                        Mathf.Min(light.range, vision.DoorLightRevealRange));
                    if (data.doorLightCount == MaxDoorLights)
                        break;
                }
            }
            data.shadowVisibility = vision.ShadowVisibility;
            data.lightShadowIndices = new Vector4(-1f, -1f, 0f, 0f);
            data.exemptionMask = exemptionMask;
            builder.UseTexture(exemptionMask, AccessFlags.Read);
            builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);

            if (resources.additionalShadowsTexture.IsValid())
            {
                data.lightShadowIndices = FindShadowIndices(frameData.Get<UniversalLightData>(),
                    hasBeam ? beam : null, hasHalo ? halo : null);
                if (data.lightShadowIndices.x >= 0f || data.lightShadowIndices.y >= 0f)
                    builder.UseTexture(resources.additionalShadowsTexture, AccessFlags.Read);
            }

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
                block.SetFloat(DoorLightCount, data.doorLightCount);
                if (data.doorLightCount > 0)
                    block.SetVectorArray(DoorLightOrigins, data.doorLightOrigins);
                block.SetFloat(ShadowVisibility, data.shadowVisibility);
                block.SetTexture(ExemptionMask, (Texture)data.exemptionMask);
                context.cmd.DrawProcedural(Matrix4x4.identity, data.material, 0, MeshTopology.Triangles, 3, 1, block);
            });
        }

        private TextureHandle RenderExemptionMask(RenderGraph graph, RenderTextureDescriptor descriptor,
            TextureHandle depth, IReadOnlyCollection<Renderer> renderers, int cullingMask)
        {
            if (renderers.Count == 0)
                return descriptor.dimension == TextureDimension.Tex2DArray
                    ? graph.defaultResources.blackTextureArrayXR
                    : graph.defaultResources.blackTexture;

            descriptor.graphicsFormat = GraphicsFormat.R8_UNorm;
            descriptor.depthStencilFormat = GraphicsFormat.None;
            descriptor.msaaSamples = 1;
            TextureHandle mask = UniversalRenderer.CreateRenderGraphTexture(graph, descriptor, "Vision - objets visibles", true);
            using var builder = graph.AddRasterRenderPass<ExemptionPassData>("Vision - objets visibles", out var data);
            data.material = material;
            data.renderers = renderers;
            data.cullingMask = cullingMask;
            builder.UseTexture(depth, AccessFlags.Read);
            builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
            builder.SetRenderFunc(static (ExemptionPassData data, RasterGraphContext context) =>
            {
                foreach (Renderer renderer in data.renderers)
                {
                    if (renderer == null || !renderer.enabled || renderer.forceRenderingOff ||
                        !renderer.gameObject.activeInHierarchy || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                        (data.cullingMask & (1 << renderer.gameObject.layer)) == 0)
                    {
                        continue;
                    }

                    Mesh mesh = renderer is SkinnedMeshRenderer skinned
                        ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh == null)
                        continue;

                    for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                        context.cmd.DrawRenderer(renderer, data.material, submesh, 1);
                }
            });
            return mask;
        }

        private static bool EmitsLight(Light light) =>
            light != null && light.isActiveAndEnabled && light.intensity > 0f && light.range > 0f;

        private static Vector4 WithW(Vector3 vector, float w) =>
            new Vector4(vector.x, vector.y, vector.z, w);

        private static Vector4 FindShadowIndices(UniversalLightData lights, Light beam, Light halo)
        {
            // Les deux renderers du projet sont Forward. L'atlas URP utilise l'ordre des lumières
            // visibles en excluant la lumière principale, y compris les lumières sans ombres.
            Vector4 indices = new Vector4(-1f, -1f, 0f, 0f);
            int additionalIndex = 0;
            for (int i = 0; i < lights.visibleLights.Length && additionalIndex < lights.additionalLightsCount; i++)
            {
                if (i == lights.mainLightIndex)
                    continue;

                Light light = lights.visibleLights[i].light;
                if (light != null && light.shadows != LightShadows.None)
                {
                    if (light == beam)
                        indices.x = additionalIndex;
                    if (light == halo)
                        indices.y = additionalIndex;
                }

                additionalIndex++;
            }

            return indices;
        }
    }
}
