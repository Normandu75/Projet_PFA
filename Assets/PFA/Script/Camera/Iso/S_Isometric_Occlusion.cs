using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class S_Isometric_Occlusion : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField] private LayerMask obstacleLayers;
    [SerializeField] private MeshCollider[] joinedWallMeshes = System.Array.Empty<MeshCollider>();
    [SerializeField, Min(0.1f)] private float joinedWallDepth = 1.1f;

    [SerializeField, Range(0f, 1f)] private float wallFilterOpacity = 0.24f;
    [SerializeField] private Color silhouetteColor = new Color(0.82f, 0.88f, 0.92f, 0.70f);

    private static readonly IComparer<RaycastHit> HitDistanceComparer =
        Comparer<RaycastHit>.Create((first, second) => first.distance.CompareTo(second.distance));

    private readonly Dictionary<MeshCollider, WallMesh> walls = new Dictionary<MeshCollider, WallMesh>();
    private readonly HashSet<MeshRenderer> blockingObjects = new HashSet<MeshRenderer>();
    private readonly List<WallPanel> blockingPanels = new List<WallPanel>();
    private readonly List<MeshRenderer> colliderRenderers = new List<MeshRenderer>();
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private SkinnedMeshRenderer[] playerMeshes;
    private int wallLayer;

    internal IReadOnlyCollection<MeshRenderer> BlockingObjects => blockingObjects;
    internal IReadOnlyList<WallPanel> BlockingPanels => blockingPanels;
    internal IReadOnlyList<SkinnedMeshRenderer> PlayerMeshes => playerMeshes;
    internal float WallFilterOpacity => wallFilterOpacity;
    internal Color SilhouetteColor => silhouetteColor;

    internal readonly struct WallPanel
    {
        public readonly Mesh Mesh;
        public readonly Matrix4x4 LocalToWorld;

        public WallPanel(Mesh mesh, Matrix4x4 localToWorld)
        {
            Mesh = mesh;
            LocalToWorld = localToWorld;
        }
    }

    private void Awake()
    {
        wallLayer = LayerMask.NameToLayer("Wall");
        if (player != null)
            playerMeshes = player.GetComponentsInChildren<SkinnedMeshRenderer>(true);
    }

    private void OnDisable()
    {
        foreach (WallMesh wall in walls.Values)
            wall.Dispose();
        walls.Clear();
        blockingObjects.Clear();
        blockingPanels.Clear();
    }

    internal bool CollectOccluders(Camera camera)
    {
        if (player == null || !player.gameObject.activeInHierarchy || playerMeshes == null || playerMeshes.Length == 0 ||
            (S_Camera_Controller.instance != null && S_Camera_Controller.instance.robotMode))
            return false;

        blockingObjects.Clear();
        blockingPanels.Clear();
        foreach (WallMesh wall in walls.Values)
            wall.BeginCamera();

        // Trois points du personnage, avec le cadrage définitif de Cinemachine.
        CollectBlockers(camera, player.position + Vector3.up * 0.65f);
        CollectBlockers(camera, player.position + Vector3.up * 0.15f);
        CollectBlockers(camera, player.position - Vector3.up * 0.4f);

        foreach (WallMesh wall in walls.Values)
        {
            Mesh mask = wall.GetMaskMesh(joinedWallDepth);
            if (mask != null)
                blockingPanels.Add(new WallPanel(mask, wall.LocalToWorld));
        }

        return blockingPanels.Count > 0 || blockingObjects.Count > 0;
    }

    private void CollectBlockers(Camera camera, Vector3 point)
    {
        Vector3 viewport = camera.WorldToViewportPoint(point);
        if (viewport.z <= camera.nearClipPlane)
            return;

        Ray ray = camera.ViewportPointToRay(viewport);
        float distance = Vector3.Dot(point - ray.origin, ray.direction) - 0.08f;
        if (distance <= 0f)
            return;

        int layers = obstacleLayers.value & camera.cullingMask;
        int count = Physics.RaycastNonAlloc(ray, hits, distance, layers, QueryTriggerInteraction.Ignore);
        RaycastHit[] results = hits;
        if (count == hits.Length)
        {
            results = Physics.RaycastAll(ray, distance, layers, QueryTriggerInteraction.Ignore);
            count = results.Length;
        }

        System.Array.Sort(results, 0, count, HitDistanceComparer);
        for (int i = 0; i < count; i++)
        {
            Collider collider = results[i].collider;
            Transform obstacle = collider.transform;
            if (obstacle == player || obstacle.IsChildOf(player) || player.IsChildOf(obstacle))
                continue;

            if (collider is MeshCollider mesh && ((!mesh.convex && obstacle.gameObject.layer == wallLayer) ||
                System.Array.IndexOf(joinedWallMeshes, mesh) >= 0))
            {
                if (SelectWall(mesh, results[i]))
                    return;
                continue;
            }

            obstacle.GetComponentsInChildren(false, colliderRenderers);
            bool selected = colliderRenderers.Count == 0 && SelectObject(obstacle.GetComponentInParent<MeshRenderer>());
            foreach (MeshRenderer renderer in colliderRenderers)
                selected |= SelectObject(renderer);

            if (selected)
                return;
        }
    }

    private bool SelectWall(MeshCollider collider, RaycastHit face)
    {
        if (!collider.TryGetComponent(out MeshFilter filter) ||
            !collider.TryGetComponent(out MeshRenderer renderer) || !CanMask(renderer))
            return false;

        Mesh mesh = filter.sharedMesh;
        // L'index de la face physique doit désigner le même triangle que le maillage rendu.
        if (mesh == null || mesh != collider.sharedMesh || !mesh.isReadable)
            return false;

        Matrix4x4 localToWorld = filter.transform.localToWorldMatrix;
        if (!walls.TryGetValue(collider, out WallMesh wall) ||
            wall.Source != mesh || wall.LocalToWorld != localToWorld)
        {
            wall?.Dispose();
            walls[collider] = wall = new WallMesh(mesh, localToWorld);
        }

        return wall.SelectSection(face);
    }

    private static bool CanMask(MeshRenderer renderer) =>
        renderer != null && renderer.enabled && !renderer.forceRenderingOff &&
        renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly;

    private bool SelectObject(MeshRenderer renderer)
    {
        if (!CanMask(renderer))
            return false;

        blockingObjects.Add(renderer);
        return true;
    }

    private sealed class WallMesh
    {
        private const float FaceTolerance = 0.025f;

        public readonly Mesh Source;
        public readonly Matrix4x4 LocalToWorld;

        private readonly Vector3[] vertices;
        private readonly int[] triangles;
        private readonly int[] weldedVertices;
        private readonly List<int> selectedIndices = new List<int>();
        private readonly Dictionary<(int, int), List<int>> facesByEdge = new Dictionary<(int, int), List<int>>();
        private readonly Dictionary<int, WallSection> sectionsByTriangle = new Dictionary<int, WallSection>();
        private readonly HashSet<WallSection> requested = new HashSet<WallSection>();
        private readonly HashSet<WallSection> applied = new HashSet<WallSection>();
        private Mesh maskMesh;
        private float appliedDepth;

        public WallMesh(Mesh mesh, Matrix4x4 localToWorld)
        {
            Source = mesh;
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

        public void BeginCamera() => requested.Clear();

        public bool SelectSection(RaycastHit hit)
        {
            int seed = hit.triangleIndex;
            if (seed < 0 || seed >= triangles.Length / 3)
                return false;

            Vector3 normal = hit.normal;
            Vector3 point = hit.point;
            if (Mathf.Abs(normal.y) > 0.7f)
            {
                if (!TryFindWallFace(seed, point, out int side, out Vector3 sideNormal))
                    return false;

                seed = side;
                normal = sideNormal;
                point = vertices[triangles[seed * 3]];
            }

            if (!sectionsByTriangle.TryGetValue(seed, out WallSection section))
                section = FindSection(seed, point, normal);
            requested.Add(section);
            return true;
        }

        private bool TryFindWallFace(int seed, Vector3 hit, out int closestTriangle, out Vector3 closestNormal)
        {
            // Les rayons plongeants peuvent toucher le dessus d'un mur. Recherche son chant
            // vertical voisin sans regrouper tout le dessus du maillage dans le masque.
            closestTriangle = -1;
            closestNormal = Vector3.zero;
            float closestDistance = float.PositiveInfinity;
            for (int edge = 0; edge < 3; edge++)
            {
                foreach (int candidate in facesByEdge[Edge(seed, edge)])
                {
                    int start = candidate * 3;
                    Vector3 a = vertices[triangles[start]];
                    Vector3 b = vertices[triangles[start + 1]];
                    Vector3 c = vertices[triangles[start + 2]];
                    Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                    if (Mathf.Abs(normal.y) > 0.7f || normal == Vector3.zero)
                        continue;

                    float distance = Mathf.Abs(Vector3.Dot(hit - a, normal));
                    if (distance < closestDistance)
                    {
                        closestTriangle = candidate;
                        closestNormal = Vector3.Dot(hit - a, normal) > 0f ? -normal : normal;
                        closestDistance = distance;
                    }
                }
            }
            return closestTriangle >= 0;
        }

        private WallSection FindSection(int seed, Vector3 point, Vector3 normal)
        {
            float offset = Vector3.Dot(normal, point);
            Vector3 reference = Mathf.Abs(normal.y) > 0.99f ? Vector3.forward : Vector3.up;
            Vector3 horizontal = Vector3.Cross(reference, normal).normalized;
            Vector3 vertical = Vector3.Cross(normal, horizontal);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            var pending = new List<int> { seed };
            var seen = new HashSet<int> { seed };

            for (int i = 0; i < pending.Count; i++)
            {
                int triangle = pending[i];
                for (int edge = 0; edge < 3; edge++)
                {
                    Vector3 position = vertices[triangles[triangle * 3 + edge]];
                    Vector2 uv = new Vector2(Vector3.Dot(position, horizontal), Vector3.Dot(position, vertical));
                    min = Vector2.Min(min, uv);
                    max = Vector2.Max(max, uv);

                    foreach (int candidate in facesByEdge[Edge(triangle, edge)])
                    {
                        if (seen.Add(candidate) && IsOnPlane(candidate, normal, offset))
                            pending.Add(candidate);
                    }
                }
            }

            var section = new WallSection(normal, offset, horizontal, vertical, min, max);
            foreach (int triangle in pending)
                sectionsByTriangle[triangle] = section;
            return section;
        }

        private bool IsOnPlane(int triangle, Vector3 normal, float offset)
        {
            int start = triangle * 3;
            return Mathf.Abs(Vector3.Dot(normal, vertices[triangles[start]]) - offset) <= FaceTolerance &&
                Mathf.Abs(Vector3.Dot(normal, vertices[triangles[start + 1]]) - offset) <= FaceTolerance &&
                Mathf.Abs(Vector3.Dot(normal, vertices[triangles[start + 2]]) - offset) <= FaceTolerance;
        }

        private (int, int) Edge(int triangle, int edge)
        {
            int a = weldedVertices[triangles[triangle * 3 + edge]];
            int b = weldedVertices[triangles[triangle * 3 + (edge + 1) % 3]];
            return a < b ? (a, b) : (b, a);
        }

        public Mesh GetMaskMesh(float wallDepth)
        {
            if (requested.Count == 0)
                return null;

            if (maskMesh == null)
            {
                // Ce maillage sert uniquement à dessiner le filtre dans une texture séparée.
                maskMesh = new Mesh
                {
                    name = "Isometric wall mask",
                    hideFlags = HideFlags.HideAndDontSave,
                    indexFormat = Source.indexFormat,
                    vertices = Source.vertices,
                    bounds = Source.bounds
                };
                maskMesh.MarkDynamic();
            }

            if (wallDepth != appliedDepth || !applied.SetEquals(requested))
            {
                selectedIndices.Clear();
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i];
                    int b = triangles[i + 1];
                    int c = triangles[i + 2];
                    if (!IsSelected(i / 3, vertices[a], vertices[b], vertices[c], wallDepth))
                        continue;

                    selectedIndices.Add(a);
                    selectedIndices.Add(b);
                    selectedIndices.Add(c);
                }
                maskMesh.SetTriangles(selectedIndices, 0, calculateBounds: false);
                applied.Clear();
                applied.UnionWith(requested);
                appliedDepth = wallDepth;
            }

            return maskMesh;
        }

        private bool IsSelected(int triangle, Vector3 a, Vector3 b, Vector3 c, float wallDepth)
        {
            if (sectionsByTriangle.TryGetValue(triangle, out WallSection front) && requested.Contains(front))
                return true;

            foreach (WallSection section in requested)
            {
                if (section.CoversBackOrCap(a, b, c, wallDepth))
                    return true;
            }
            return false;
        }

        public void Dispose()
        {
            if (maskMesh != null)
                Destroy(maskMesh);
        }

        private sealed class WallSection
        {
            private readonly Vector3 normal;
            private readonly float offset;
            private readonly Vector3 horizontal;
            private readonly Vector3 vertical;
            private readonly Vector2 min;
            private readonly Vector2 max;

            public WallSection(Vector3 normal, float offset, Vector3 horizontal, Vector3 vertical, Vector2 min, Vector2 max)
            {
                this.normal = normal;
                this.offset = offset;
                this.horizontal = horizontal;
                this.vertical = vertical;
                this.min = min;
                this.max = max;
            }

            public bool CoversBackOrCap(Vector3 a, Vector3 b, Vector3 c, float wallDepth)
            {
                Vector3 faceNormal = Vector3.Cross(b - a, c - a).normalized;
                bool back = Vector3.Dot(faceNormal, normal) < -0.95f &&
                    offset - Vector3.Dot(normal, a) > FaceTolerance;
                bool cap = Mathf.Abs(Vector3.Dot(faceNormal, vertical)) > 0.95f;
                return (back || cap) && Contains(a, wallDepth) && Contains(b, wallDepth) && Contains(c, wallDepth);
            }

            private bool Contains(Vector3 point, float wallDepth)
            {
                float depth = offset - Vector3.Dot(normal, point);
                if (depth < -FaceTolerance || depth > wallDepth + FaceTolerance)
                    return false;

                float x = Vector3.Dot(horizontal, point);
                float y = Vector3.Dot(vertical, point);
                return x >= min.x - FaceTolerance && x <= max.x + FaceTolerance &&
                    y >= min.y - FaceTolerance && y <= max.y + FaceTolerance;
            }
        }
    }
}
