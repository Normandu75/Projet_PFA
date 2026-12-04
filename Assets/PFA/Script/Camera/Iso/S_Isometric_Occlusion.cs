using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class S_Isometric_Occlusion : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField] private Shader fadeShader;
    [SerializeField] private LayerMask obstacleLayers;
    [SerializeField, Range(0f, 1f)] private float blockedOpacity = 0.18f;
    [SerializeField, Min(0.01f)] private float fadeOutTime = 0.16f;
    [SerializeField, Min(0.01f)] private float fadeInTime = 0.26f;

    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorProperty = Shader.PropertyToID("_Color");
    private static readonly int Opacity = Shader.PropertyToID("_OcclusionOpacity");
    private static readonly int Window = Shader.PropertyToID("_OcclusionWindow");
    private static readonly int PlayerDepth = Shader.PropertyToID("_OcclusionPlayerDepth");

    private sealed class FadingRenderer
    {
        public Material[] original;
        public Material[] cutout;
        public float fade;
    }

    private readonly Dictionary<Renderer, FadingRenderer> fading = new Dictionary<Renderer, FadingRenderer>();
    private readonly HashSet<Renderer> blockers = new HashSet<Renderer>();
    private readonly List<Renderer> complete = new List<Renderer>();
    private readonly List<Renderer> colliderRenderers = new List<Renderer>();
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private Camera sceneCamera;

    private void Awake()
    {
        sceneCamera = GetComponent<Camera>();
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += FadeObstacles;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= FadeObstacles;
        RestoreAll();
    }

    private void FadeObstacles(ScriptableRenderContext context, Camera camera)
    {
        if (camera != sceneCamera)
            return;

        if (player == null || fadeShader == null ||
            (S_Camera_Controller.instance != null && S_Camera_Controller.instance.robotMode))
        {
            RestoreAll();
            return;
        }

        // L'orientation définitive de Cinemachine est disponible avant le culling de la caméra.
        blockers.Clear();
        CollectBlockers(player.position + Vector3.up * 0.65f);
        CollectBlockers(player.position + Vector3.up * 0.15f);
        CollectBlockers(player.position - Vector3.up * 0.4f);

        Vector3 focus = player.position + Vector3.up * 0.1f;
        Vector3 center = sceneCamera.WorldToViewportPoint(focus);
        Vector3 side = sceneCamera.WorldToViewportPoint(focus + sceneCamera.transform.right * 0.9f);
        Vector3 top = sceneCamera.WorldToViewportPoint(focus + sceneCamera.transform.up * 1.3f);
        Vector4 window = new Vector4(center.x, center.y,
            Mathf.Max(Mathf.Abs(side.x - center.x), 0.001f),
            Mathf.Max(Mathf.Abs(top.y - center.y), 0.001f));

        foreach (Renderer renderer in blockers)
        {
            if (!fading.ContainsKey(renderer))
                BeginFade(renderer);
        }

        foreach (KeyValuePair<Renderer, FadingRenderer> entry in fading)
        {
            Renderer renderer = entry.Key;
            FadingRenderer state = entry.Value;
            bool blocked = blockers.Contains(renderer);
            state.fade = Mathf.MoveTowards(state.fade, blocked ? 1f : 0f,
                Time.unscaledDeltaTime / (blocked ? fadeOutTime : fadeInTime));

            if (renderer == null || state.fade <= 0f)
            {
                Restore(renderer, state);
                complete.Add(renderer);
                continue;
            }

            float alpha = Mathf.SmoothStep(1f, blockedOpacity, state.fade);
            for (int i = 0; i < state.cutout.Length; i++)
            {
                Material material = state.cutout[i];
                if (material == state.original[i])
                    continue;

                material.SetFloat(Opacity, alpha);
                material.SetVector(Window, window);
                material.SetFloat(PlayerDepth, center.z);
            }
        }

        foreach (Renderer renderer in complete)
            fading.Remove(renderer);
        complete.Clear();
    }

    private void CollectBlockers(Vector3 point)
    {
        Vector3 viewport = sceneCamera.WorldToViewportPoint(point);
        if (viewport.z <= sceneCamera.nearClipPlane)
            return;

        // Le même rayon de projection fonctionne en perspective et en orthographique.
        Ray ray = sceneCamera.ViewportPointToRay(viewport);
        float distance = Vector3.Dot(point - ray.origin, ray.direction) - 0.08f;
        if (distance <= 0f)
            return;

        const float radius = 0.13f;
        int layers = obstacleLayers.value & sceneCamera.cullingMask;
        int count = Physics.SphereCastNonAlloc(ray, radius, hits, distance, layers, QueryTriggerInteraction.Ignore);
        RaycastHit[] results = hits;
        if (count == hits.Length)
        {
            results = Physics.SphereCastAll(ray, radius, distance, layers, QueryTriggerInteraction.Ignore);
            count = results.Length;
        }

        for (int i = 0; i < count; i++)
        {
            Transform obstacle = results[i].collider.transform;
            if (obstacle == player || obstacle.IsChildOf(player) || player.IsChildOf(obstacle))
                continue;

            obstacle.GetComponentsInChildren(false, colliderRenderers);
            if (colliderRenderers.Count == 0)
                AddBlocker(obstacle.GetComponentInParent<MeshRenderer>());
            foreach (Renderer renderer in colliderRenderers)
                AddBlocker(renderer);
        }
    }

    private void AddBlocker(Renderer renderer)
    {
        if (renderer is MeshRenderer && renderer.enabled && !renderer.forceRenderingOff &&
            renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly)
        {
            blockers.Add(renderer);
        }
    }

    private void BeginFade(Renderer renderer)
    {
        Material[] original = renderer.sharedMaterials;
        if (original.Length == 0)
            return;

        var cutout = (Material[])original.Clone();
        bool converted = false;
        for (int i = 0; i < original.Length; i++)
        {
            Material source = original[i];
            if (source == null || source.renderQueue >= (int)RenderQueue.Transparent)
                continue;

            var material = new Material(fadeShader) { hideFlags = HideFlags.HideAndDontSave };
            int texture = source.HasProperty(BaseMap) ? BaseMap : MainTex;
            if (source.HasProperty(texture))
            {
                material.SetTexture(BaseMap, source.GetTexture(texture));
                material.SetTextureScale(BaseMap, source.GetTextureScale(texture));
                material.SetTextureOffset(BaseMap, source.GetTextureOffset(texture));
            }

            int color = source.HasProperty(BaseColor) ? BaseColor : ColorProperty;
            if (source.HasProperty(color))
                material.SetColor(BaseColor, source.GetColor(color));

            cutout[i] = material;
            converted = true;
        }

        if (!converted)
            return;

        fading.Add(renderer, new FadingRenderer { original = original, cutout = cutout });
        renderer.sharedMaterials = cutout;
    }

    private static void Restore(Renderer renderer, FadingRenderer state)
    {
        if (renderer != null)
            renderer.sharedMaterials = state.original;

        for (int i = 0; i < state.cutout.Length; i++)
        {
            if (state.cutout[i] != state.original[i])
                Destroy(state.cutout[i]);
        }
    }

    private void RestoreAll()
    {
        foreach (KeyValuePair<Renderer, FadingRenderer> entry in fading)
            Restore(entry.Key, entry.Value);
        fading.Clear();
    }
}
