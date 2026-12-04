using UnityEngine;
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
        private static readonly int RobotOriginRange = Shader.PropertyToID("_RobotOriginRange");
        private static readonly int RobotDirectionCone = Shader.PropertyToID("_RobotDirectionCone");
        private static readonly int CharacterOriginRange = Shader.PropertyToID("_CharacterOriginRange");
        private static readonly int LightShadowIndices = Shader.PropertyToID("_LightShadowIndices");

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

            Camera camera = frameData.Get<UniversalCameraData>().camera;
            S_Robot_Vision vision = camera.GetComponent<S_Robot_Vision>();
            S_Field_Of_View fieldOfView = vision.RobotFieldOfView;
            Light beam = fieldOfView != null ? fieldOfView.Flashlight : null;
            bool hasBeam = fieldOfView != null && fieldOfView.isActiveAndEnabled && fieldOfView.isActive &&
                fieldOfView.viewRadius > 0f && fieldOfView.ViewAngle > 0f && EmitsLight(beam);
            Light halo = vision.CharacterHalo;
            bool hasHalo = EmitsLight(halo);

            using var builder = renderGraph.AddRasterRenderPass<PassData>("Robot vision", out var data, profilingSampler);
            data.material = material;
            data.properties = properties;
            data.robotOriginRange = hasBeam ? WithW(fieldOfView.ViewOrigin, fieldOfView.viewRadius) : Vector4.zero;
            if (hasBeam)
            {
                float halfAngle = fieldOfView.ViewAngle * 0.5f * Mathf.Deg2Rad;
                data.robotDirectionCone = WithW(fieldOfView.ViewDirection, Mathf.Cos(halfAngle));
            }
            else
            {
                data.robotDirectionCone = Vector4.zero;
            }

            data.characterOriginRange = hasHalo ? WithW(halo.transform.position, halo.range) : Vector4.zero;
            data.lightShadowIndices = new Vector4(-1f, -1f, 0f, 0f);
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
                context.cmd.DrawProcedural(Matrix4x4.identity, data.material, 0, MeshTopology.Triangles, 3, 1, block);
            });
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
