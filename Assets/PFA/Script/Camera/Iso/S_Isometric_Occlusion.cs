using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class S_Isometric_Occlusion : MonoBehaviour
{
    private const int MaxWallPlanes = 8;
    private const float FaceTolerance = 0.025f;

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
    private static readonly int WallLimits = Shader.PropertyToID("_OcclusionWallLimits");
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
        public WallSection section;
        public bool blocked;
        public float fade;
    }

    private readonly struct WallSection
    {
        public readonly Vector4 Plane;
        public readonly Vector4 Limits;
        private readonly bool followsHit;

        public WallSection(Vector4 plane, Vector4 limits, bool followsHit = false)
        {
            Plane = plane;
            Limits = limits;
            this.followsHit = followsHit;
        }

        public bool Matches(WallSection other)
        {
            if (Plane == other.Plane && Limits == other.Limits)
                return true;

            return followsHit && other.followsHit &&
                Vector3.Dot((Vector3)Plane, (Vector3)other.Plane) > 0.999f &&
                Mathf.Abs(Plane.w - other.Plane.w) < 0.12f &&
                (Limits - other.Limits).sqrMagnitude < 1f;
        }
    }

    private sealed class WallMesh
    {
        private readonly Vector3[] vertices;
        private readonly int[] triangles;
        private readonly int[] weldedVertices;
        private readonly Dictionary<(int, int), List<int>> facesByEdge = new Dictionary<(int, int), List<int>>();
        private readonly Dictionary<int, WallSection> sections = new Dictionary<int, WallSection>();

        public readonly Mesh Mesh;
        public readonly Matrix4x4 LocalToWorld;

        public WallMesh(Mesh mesh, Matrix4x4 localToWorld)
        {
            Mesh = mesh;
            LocalToWorld = localToWorld;
            triangles = mesh.triangles;
            vertices = mesh.vertices;
            weldedVertices = new int[vertices.Length];

            // Les coutures UV peuvent dupliquer les sommets d'une même arête.
            var canonical = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = localToWorld.MultiplyPoint3x4(vertices[i]);
                Vector3Int key = Vector3Int.RoundToInt(vertices[i] * 1000f);
                if (!canonical.TryGetValue(key, out int vertex))
                {
                    vertex = i;
                    canonical.Add(key, vertex);
                }
                weldedVertices[i] = vertex;
            }

            for (int triangle = 0; triangle < triangles.Length / 3; triangle++)
            {
                for (int edge = 0; edge < 3; edge++)
                {
                    var key = Edge(triangle, edge);
                    if (!facesByEdge.TryGetValue(key, out List<int> faces))
                    {
                        faces = new List<int>(2);
                        facesByEdge.Add(key, faces);
                    }
                    faces.Add(triangle);
                }
            }
        }

        private (int, int) Edge(int triangle, int edge)
        {
            int a = weldedVertices[triangles[triangle * 3 + edge]];
            int b = weldedVertices[triangles[triangle * 3 + (edge + 1) % 3]];
            return a < b ? (a, b) : (b, a);
        }

        public WallSection GetSection(RaycastHit hit)
        {
            int seed = hit.triangleIndex;
            if (seed < 0 || seed >= triangles.Length / 3)
                return SectionAroundHit(hit);
            if (sections.TryGetValue(seed, out WallSection section))
                return section;

            Vector3 normal = hit.normal;
            float offset = Vector3.Dot(normal, hit.point);
            GetWallAxes(normal, out Vector3 horizontal, out Vector3 vertical);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            var pending = new List<int> { seed };
            var seen = new HashSet<int> { seed };

            for (int i = 0; i < pending.Count; i++)
            {
                int triangle = pending[i];
                for (int vertex = 0; vertex < 3; vertex++)
                {
                    Vector3 position = vertices[triangles[triangle * 3 + vertex]];
                    Vector2 uv = new Vector2(Vector3.Dot(position, horizontal), Vector3.Dot(position, vertical));
                    min = Vector2.Min(min, uv);
                    max = Vector2.Max(max, uv);

                    foreach (int candidate in facesByEdge[Edge(triangle, vertex)])
                    {
                        if (seen.Add(candidate) && IsOnPlane(candidate, normal, offset))
                            pending.Add(candidate);
                    }
                }
            }

            section = new WallSection(new Vector4(normal.x, normal.y, normal.z, -offset),
                new Vector4(min.x, min.y, max.x, max.y));
            foreach (int triangle in pending)
                sections[triangle] = section;
            return section;
        }

        private bool IsOnPlane(int triangle, Vector3 normal, float offset)
        {
            int start = triangle * 3;
            return Mathf.Abs(Vector3.Dot(normal, vertices[triangles[start]]) - offset) <= FaceTolerance &&
                Mathf.Abs(Vector3.Dot(normal, vertices[triangles[start + 1]]) - offset) <= FaceTolerance &&
                Mathf.Abs(Vector3.Dot(normal, vertices[triangles[start + 2]]) - offset) <= FaceTolerance;
        }
    }

    private readonly Dictionary<Renderer, FadingRenderer> fading = new Dictionary<Renderer, FadingRenderer>();
    private readonly Dictionary<MeshCollider, WallMesh> wallMeshes = new Dictionary<MeshCollider, WallMesh>();
    private readonly List<Renderer> complete = new List<Renderer>();
    private readonly List<Renderer> colliderRenderers = new List<Renderer>();
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private readonly Vector4[] wallPlanes = new Vector4[MaxWallPlanes];
    private readonly Vector4[] wallLimits = new Vector4[MaxWallPlanes];
    private readonly float[] wallOpacities = new float[MaxWallPlanes];
    private Camera sceneCamera;
    private int wallLayer;

    private void Awake()
    {
        sceneCamera = GetComponent<Camera>();
        wallLayer = LayerMask.NameToLayer("Wall");
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += FadeObstacles;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= FadeObstacles;
        RestoreAll();
        wallMeshes.Clear();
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

            WallSection? section = null;
            if (collider is MeshCollider mesh && ((!mesh.convex && obstacle.gameObject.layer == wallLayer) ||
                    System.Array.IndexOf(joinedWallMeshes, mesh) >= 0))
            {
                // Le rayon donne la face exacte, même aux arêtes où le sphere cast dévie sa normale.
                if (!collider.Raycast(ray, out RaycastHit face, distance))
                    continue;

                section = FindWallSection(mesh, face);
                if (obstacle.TryGetComponent(out MeshRenderer wallRenderer))
                {
                    AddBlocker(wallRenderer, section);
                    continue;
                }
            }

            obstacle.GetComponentsInChildren(false, colliderRenderers);
            if (colliderRenderers.Count == 0)
                AddBlocker(obstacle.GetComponentInParent<MeshRenderer>(), section);
            foreach (Renderer renderer in colliderRenderers)
                AddBlocker(renderer, section);
        }
    }

    private WallSection FindWallSection(MeshCollider collider, RaycastHit hit)
    {
        Mesh mesh = collider.sharedMesh;
        if (mesh == null || !mesh.isReadable)
            return SectionAroundHit(hit);

        Matrix4x4 localToWorld = collider.transform.localToWorldMatrix;
        if (!wallMeshes.TryGetValue(collider, out WallMesh geometry) ||
            geometry.Mesh != mesh || geometry.LocalToWorld != localToWorld)
        {
            geometry = new WallMesh(mesh, localToWorld);
            wallMeshes[collider] = geometry;
        }

        return geometry.GetSection(hit);
    }

    private static WallSection SectionAroundHit(RaycastHit hit)
    {
        Vector3 normal = hit.normal;
        GetWallAxes(normal, out Vector3 horizontal, out Vector3 vertical);
        float x = Vector3.Dot(hit.point, horizontal);
        float y = Vector3.Dot(hit.point, vertical);
        const float reach = 1.4f;
        return new WallSection(new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, hit.point)),
            new Vector4(x - reach, y - reach, x + reach, y + reach), followsHit: true);
    }

    private static void GetWallAxes(Vector3 normal, out Vector3 horizontal, out Vector3 vertical)
    {
        Vector3 reference = Mathf.Abs(normal.y) > 0.99f ? Vector3.forward : Vector3.up;
        horizontal = Vector3.Cross(reference, normal).normalized;
        vertical = Vector3.Cross(normal, horizontal);
    }

    private void AddBlocker(Renderer renderer, WallSection? section)
    {
        if (!(renderer is MeshRenderer) || !renderer.enabled || renderer.forceRenderingOff ||
            renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
        {
            return;
        }

        if (!fading.TryGetValue(renderer, out FadingRenderer state))
            state = BeginFade(renderer);
        if (state == null)
            return;

        if (!section.HasValue)
        {
            if (state.walls == null)
                state.blocked = true;
            return;
        }

        state.walls ??= new List<FadingWall>();
        WallSection hit = section.Value;
        foreach (FadingWall wall in state.walls)
        {
            if (wall.section.Matches(hit))
            {
                wall.section = hit;
                wall.blocked = true;
                return;
            }
        }

        if (state.walls.Count < MaxWallPlanes)
            state.walls.Add(new FadingWall { section = hit, blocked = true });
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

                wallPlanes[planeCount] = wall.section.Plane;
                wallLimits[planeCount] = wall.section.Limits;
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
                material.SetVectorArray(WallLimits, wallLimits);
                material.SetFloatArray(PlaneOpacities, wallOpacities);
            }
        }

        return true;
    }

    private float AdvanceFade(float fade, bool blocked) =>
        Mathf.MoveTowards(fade, blocked ? 1f : 0f, Time.unscaledDeltaTime / (blocked ? fadeOutTime : fadeInTime));

    private FadingRenderer BeginFade(Renderer renderer)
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

            var material = new Material(source) { shader = fadeShader, hideFlags = HideFlags.HideAndDontSave };
            foreach (LocalKeyword keyword in source.enabledKeywords)
            {
                LocalKeyword fadeKeyword = fadeShader.keywordSpace.FindKeyword(keyword.name);
                if (fadeKeyword.isValid)
                    material.EnableKeyword(fadeKeyword);
            }

            if (source.shader.name == "Universal Render Pipeline/Unlit")
                material.EnableKeyword("_OCCLUSION_UNLIT");

            if (!source.HasProperty(BaseMap) && source.HasProperty(MainTex))
            {
                material.SetTexture(BaseMap, source.GetTexture(MainTex));
                material.SetTextureScale(BaseMap, source.GetTextureScale(MainTex));
                material.SetTextureOffset(BaseMap, source.GetTextureOffset(MainTex));
            }

            if (!source.HasProperty(BaseColor) && source.HasProperty(ColorProperty))
                material.SetColor(BaseColor, source.GetColor(ColorProperty));

            cutout[i] = material;
            converted = true;
        }

        if (!converted)
            return null;

        var state = new FadingRenderer
        {
            original = original,
            cutout = cutout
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
