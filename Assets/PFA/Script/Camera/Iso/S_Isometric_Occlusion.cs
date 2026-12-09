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

    private readonly Dictionary<MeshCollider, WallMesh> walls = new Dictionary<MeshCollider, WallMesh>();
    private readonly HashSet<MeshRenderer> hiddenObjects = new HashSet<MeshRenderer>();
    private readonly List<MeshRenderer> colliderRenderers = new List<MeshRenderer>();
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private Camera sceneCamera;
    private int wallLayer;

    private void Awake()
    {
        sceneCamera = GetComponent<Camera>();
        wallLayer = LayerMask.NameToLayer("Wall");
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += HideObstacles;
        RenderPipelineManager.endCameraRendering += RestoreObstacles;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= HideObstacles;
        RenderPipelineManager.endCameraRendering -= RestoreObstacles;
        RestoreObstacles(default, sceneCamera);
        foreach (WallMesh wall in walls.Values)
            wall.Dispose();
        walls.Clear();
    }

    private void HideObstacles(ScriptableRenderContext context, Camera camera)
    {
        if (camera != sceneCamera || player == null ||
            (S_Camera_Controller.instance != null && S_Camera_Controller.instance.robotMode))
            return;

        foreach (WallMesh wall in walls.Values)
            wall.BeginCamera();

        // Trois points du personnage, avec le cadrage définitif de Cinemachine.
        CollectBlockers(player.position + Vector3.up * 0.65f);
        CollectBlockers(player.position + Vector3.up * 0.15f);
        CollectBlockers(player.position - Vector3.up * 0.4f);

        foreach (WallMesh wall in walls.Values)
            wall.ApplyCut(joinedWallDepth);
    }

    private void CollectBlockers(Vector3 point)
    {
        Vector3 viewport = sceneCamera.WorldToViewportPoint(point);
        if (viewport.z <= sceneCamera.nearClipPlane)
            return;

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

            if (collider is MeshCollider mesh && ((!mesh.convex && obstacle.gameObject.layer == wallLayer) ||
                System.Array.IndexOf(joinedWallMeshes, mesh) >= 0))
            {
                if (mesh.Raycast(ray, out RaycastHit face, distance))
                    CutWall(mesh, face);
                continue;
            }

            obstacle.GetComponentsInChildren(false, colliderRenderers);
            if (colliderRenderers.Count == 0)
                HideObject(obstacle.GetComponentInParent<MeshRenderer>());
            foreach (MeshRenderer renderer in colliderRenderers)
                HideObject(renderer);
        }
    }

    private void CutWall(MeshCollider collider, RaycastHit face)
    {
        if (!collider.TryGetComponent(out MeshFilter filter) ||
            !collider.TryGetComponent(out MeshRenderer renderer) || !CanHide(renderer))
            return;

        Mesh mesh = filter.sharedMesh;
        // L'index de la face physique doit désigner le même triangle que le maillage rendu.
        if (mesh == null || mesh != collider.sharedMesh || !mesh.isReadable)
            return;

        Matrix4x4 localToWorld = filter.transform.localToWorldMatrix;
        if (!walls.TryGetValue(collider, out WallMesh wall) ||
            wall.Source != mesh || wall.LocalToWorld != localToWorld)
        {
            wall?.Dispose();
            walls[collider] = wall = new WallMesh(filter, mesh, localToWorld);
        }

        wall.HideSection(face);
    }

    private static bool CanHide(MeshRenderer renderer) =>
        renderer != null && renderer.enabled && !renderer.forceRenderingOff &&
        renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly;

    private void HideObject(MeshRenderer renderer)
    {
        if (!CanHide(renderer))
            return;

        hiddenObjects.Add(renderer);
        renderer.forceRenderingOff = true;
    }

    private void RestoreObstacles(ScriptableRenderContext context, Camera camera)
    {
        if (camera != sceneCamera)
            return;

        foreach (MeshRenderer renderer in hiddenObjects)
        {
            if (renderer != null)
                renderer.forceRenderingOff = false;
        }
        hiddenObjects.Clear();

        foreach (WallMesh wall in walls.Values)
            wall.Restore();
    }

    private sealed class WallMesh
    {
        private const float FaceTolerance = 0.025f;

        public readonly Mesh Source;
        public readonly Matrix4x4 LocalToWorld;

        private readonly MeshFilter filter;
        private readonly Vector3[] vertices;
        private readonly int[] triangles;
        private readonly int[] weldedVertices;
        private readonly int[][] submeshIndices;
        private readonly List<int> remaining = new List<int>();
        private readonly Dictionary<(int, int), List<int>> facesByEdge = new Dictionary<(int, int), List<int>>();
        private readonly Dictionary<int, WallSection> sectionsByTriangle = new Dictionary<int, WallSection>();
        private readonly HashSet<WallSection> requested = new HashSet<WallSection>();
        private readonly HashSet<WallSection> applied = new HashSet<WallSection>();
        private Mesh cutMesh;
        private float appliedDepth;

        public WallMesh(MeshFilter filter, Mesh mesh, Matrix4x4 localToWorld)
        {
            this.filter = filter;
            Source = mesh;
            LocalToWorld = localToWorld;
            triangles = mesh.triangles;
            vertices = mesh.vertices;
            weldedVertices = new int[vertices.Length];
            submeshIndices = new int[mesh.subMeshCount][];
            for (int i = 0; i < submeshIndices.Length; i++)
            {
                if (mesh.GetTopology(i) == MeshTopology.Triangles)
                    submeshIndices[i] = mesh.GetIndices(i);
            }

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

        public void HideSection(RaycastHit hit)
        {
            int seed = hit.triangleIndex;
            if (seed < 0 || seed >= triangles.Length / 3)
                return;

            Vector3 normal = hit.normal;
            Vector3 point = hit.point;
            if (Mathf.Abs(normal.y) > 0.7f)
            {
                if (!TryFindWallFace(seed, point, out int side, out Vector3 sideNormal))
                    return;

                seed = side;
                normal = sideNormal;
                point = vertices[triangles[seed * 3]];
            }

            if (!sectionsByTriangle.TryGetValue(seed, out WallSection section))
                section = FindSection(seed, point, normal);
            requested.Add(section);
        }

        private bool TryFindWallFace(int seed, Vector3 hit, out int closestTriangle, out Vector3 closestNormal)
        {
            // Les rayons plongeants peuvent toucher le dessus d'un mur. Recherche son chant
            // vertical voisin sans regrouper tout le dessus du maillage dans la découpe.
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

        public void ApplyCut(float wallDepth)
        {
            if (requested.Count == 0 || filter == null || filter.sharedMesh != Source)
                return;

            if (cutMesh == null)
            {
                cutMesh = Instantiate(Source);
                cutMesh.hideFlags = HideFlags.HideAndDontSave;
                cutMesh.MarkDynamic();
            }

            if (wallDepth != appliedDepth || !applied.SetEquals(requested))
            {
                int triangle = 0;
                for (int submesh = 0; submesh < submeshIndices.Length; submesh++)
                {
                    int[] indices = submeshIndices[submesh];
                    if (indices == null)
                        continue;

                    remaining.Clear();
                    for (int i = 0; i < indices.Length; i += 3, triangle++)
                    {
                        int a = indices[i];
                        int b = indices[i + 1];
                        int c = indices[i + 2];
                        if (IsHidden(triangle, vertices[a], vertices[b], vertices[c], wallDepth))
                            continue;

                        remaining.Add(a);
                        remaining.Add(b);
                        remaining.Add(c);
                    }

                    cutMesh.SetTriangles(remaining, submesh, calculateBounds: false);
                }

                applied.Clear();
                applied.UnionWith(requested);
                appliedDepth = wallDepth;
            }

            filter.sharedMesh = cutMesh;
        }

        private bool IsHidden(int triangle, Vector3 a, Vector3 b, Vector3 c, float wallDepth)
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

        public void Restore()
        {
            if (cutMesh != null && filter != null && filter.sharedMesh == cutMesh)
                filter.sharedMesh = Source;
        }

        public void Dispose()
        {
            Restore();
            if (cutMesh != null)
                Destroy(cutMesh);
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
