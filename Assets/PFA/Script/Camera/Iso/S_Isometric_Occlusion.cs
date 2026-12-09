using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class S_Isometric_Occlusion : MonoBehaviour
{
    private const int MaxWallPlanes = 8;

    [SerializeField] private Transform player;
    [SerializeField] private Shader fadeShader;
    [SerializeField] private LayerMask obstacleLayers;
    [SerializeField] private MeshCollider[] joinedWallMeshes = System.Array.Empty<MeshCollider>();
    [SerializeField, Min(0.1f)] private float joinedWallDepth = 1.1f;
    [SerializeField, Range(0f, 1f)] private float blockedOpacity = 0.18f;
    [SerializeField, Min(0.01f)] private float fadeOutTime = 0.16f;
    [SerializeField, Min(0.01f)] private float fadeInTime = 0.26f;

    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorProperty = Shader.PropertyToID("_Color");
    private static readonly int Opacity = Shader.PropertyToID("_OcclusionOpacity");
    private static readonly int WallDepth = Shader.PropertyToID("_OcclusionWallDepth");
    private static readonly int PlaneCount = Shader.PropertyToID("_OcclusionPlaneCount");
    private static readonly int Planes = Shader.PropertyToID("_OcclusionPlanes");
    private static readonly int PlaneOpacities = Shader.PropertyToID("_OcclusionPlaneOpacities");

    private sealed class FadingRenderer
    {
        public Material[] original;
        public Material[] cutout;
        public List<FadingWall> walls;
        public bool blocked;
        public float fade;
    }

    private sealed class FadingWall
    {
        public Vector4 plane;
        public bool blocked;
        public float fade;
    }

    private readonly Dictionary<Renderer, FadingRenderer> fading = new Dictionary<Renderer, FadingRenderer>();
    private readonly List<Renderer> complete = new List<Renderer>();
    private readonly List<Renderer> colliderRenderers = new List<Renderer>();
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private readonly Vector4[] wallPlanes = new Vector4[MaxWallPlanes];
    private readonly float[] wallOpacities = new float[MaxWallPlanes];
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

        foreach (FadingRenderer state in fading.Values)
        {
            state.blocked = false;
            if (state.walls != null)
            {
                foreach (FadingWall wall in state.walls)
                    wall.blocked = false;
            }
        }

        // L'orientation définitive de Cinemachine est disponible avant le culling de la caméra.
        CollectBlockers(player.position + Vector3.up * 0.65f);
        CollectBlockers(player.position + Vector3.up * 0.15f);
        CollectBlockers(player.position - Vector3.up * 0.4f);

        foreach (KeyValuePair<Renderer, FadingRenderer> entry in fading)
        {
            Renderer renderer = entry.Key;
            FadingRenderer state = entry.Value;
            if (renderer == null || !UpdateFade(state))
            {
                Restore(renderer, state);
                complete.Add(renderer);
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
            Collider collider = results[i].collider;
            Transform obstacle = collider.transform;
            if (obstacle == player || obstacle.IsChildOf(player) || player.IsChildOf(obstacle))
                continue;

            Vector4? wallPlane = null;
            if (collider is MeshCollider mesh && System.Array.IndexOf(joinedWallMeshes, mesh) >= 0)
            {
                // Le rayon donne le plan de la face du mur, même aux arêtes où le sphere cast dévie sa normale.
                if (!collider.Raycast(ray, out RaycastHit face, distance))
                    continue;

                Vector3 normal = face.normal;
                wallPlane = new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, face.point));
            }

            obstacle.GetComponentsInChildren(false, colliderRenderers);
            if (colliderRenderers.Count == 0)
                AddBlocker(obstacle.GetComponentInParent<MeshRenderer>(), wallPlane);
            foreach (Renderer renderer in colliderRenderers)
                AddBlocker(renderer, wallPlane);
        }
    }

    private void AddBlocker(Renderer renderer, Vector4? plane)
    {
        if (!(renderer is MeshRenderer) || !renderer.enabled || renderer.forceRenderingOff ||
            renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
        {
            return;
        }

        if (!fading.TryGetValue(renderer, out FadingRenderer state))
            state = BeginFade(renderer, plane.HasValue);
        if (state == null)
            return;

        if (!plane.HasValue)
        {
            state.walls = null;
            state.blocked = true;
            return;
        }

        if (state.walls == null)
        {
            state.blocked = true;
            return;
        }

        Vector4 equation = plane.Value;
        foreach (FadingWall wall in state.walls)
        {
            float alignment = wall.plane.x * equation.x + wall.plane.y * equation.y + wall.plane.z * equation.z;
            if (alignment > 0.999f && Mathf.Abs(wall.plane.w - equation.w) < 0.12f)
            {
                wall.blocked = true;
                return;
            }
        }

        if (state.walls.Count < MaxWallPlanes)
            state.walls.Add(new FadingWall { plane = equation, blocked = true });
    }

    private bool UpdateFade(FadingRenderer state)
    {
        float opacity = 1f;
        int planeCount = 0;
        if (state.walls == null)
        {
            state.fade = AdvanceFade(state.fade, state.blocked);
            if (state.fade <= 0f)
                return false;
            opacity = Mathf.SmoothStep(1f, blockedOpacity, state.fade);
        }
        else
        {
            for (int i = state.walls.Count - 1; i >= 0; i--)
            {
                FadingWall wall = state.walls[i];
                wall.fade = AdvanceFade(wall.fade, wall.blocked);
                if (wall.fade <= 0f)
                {
                    state.walls.RemoveAt(i);
                    continue;
                }

                wallPlanes[planeCount] = wall.plane;
                wallOpacities[planeCount] = Mathf.SmoothStep(1f, blockedOpacity, wall.fade);
                planeCount++;
            }

            if (planeCount == 0)
                return false;
        }

        for (int i = 0; i < state.cutout.Length; i++)
        {
            Material material = state.cutout[i];
            if (material == state.original[i])
                continue;

            material.SetFloat(Opacity, opacity);
            material.SetFloat(PlaneCount, planeCount);
            if (planeCount > 0)
            {
                material.SetFloat(WallDepth, joinedWallDepth);
                material.SetVectorArray(Planes, wallPlanes);
                material.SetFloatArray(PlaneOpacities, wallOpacities);
            }
        }

        return true;
    }

    private float AdvanceFade(float fade, bool blocked) =>
        Mathf.MoveTowards(fade, blocked ? 1f : 0f, Time.unscaledDeltaTime / (blocked ? fadeOutTime : fadeInTime));

    private FadingRenderer BeginFade(Renderer renderer, bool joinedWalls)
    {
        Material[] original = renderer.sharedMaterials;
        if (original.Length == 0)
            return null;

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
            return null;

        var state = new FadingRenderer
        {
            original = original,
            cutout = cutout,
            walls = joinedWalls ? new List<FadingWall>() : null
        };
        fading.Add(renderer, state);
        renderer.sharedMaterials = cutout;
        return state;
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
