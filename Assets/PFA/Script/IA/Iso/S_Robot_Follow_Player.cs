using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(Rigidbody))]
[DisallowMultipleComponent, DefaultExecutionOrder(100)]
public class S_Robot_Follow_Player : MonoBehaviour
{
    public static readonly Quaternion FollowRotation =
        Quaternion.Euler(0f, 90f, 0f)
        * Quaternion.Euler(-90f, 0f, 0f);

    [SerializeField, Min(0.01f)] private float yawSmoothTime = 0.12f;
    [SerializeField, Tooltip("Décalage horizontal dans le repère de la caméra isométrique. Une valeur positive décale le robot vers la droite.")]
    private float cameraSideOffset;

    private readonly List<Collider> companionColliders = new List<Collider>();
    private Rigidbody body;
    private S_Procedural_Robot_Movement robotMovement;
    private Transform player;
    private Transform orbitCamera;
    private float followDistance;
    private float followHeight;
    private bool following;
    private bool initialized;
    private bool attached;
    private RigidbodyInterpolation controlledInterpolation;
    private CollisionDetectionMode controlledCollisionMode;
    private Vector3 previousPosition;
    private float followYaw;
    private float currentYaw;
    private float yawVelocity;

    public bool IsFollowing => following && isActiveAndEnabled && player != null && orbitCamera != null;
    public Vector3 MovementVelocity { get; private set; }
    public Vector3 FollowHeading => Quaternion.AngleAxis(currentYaw, Vector3.up) * Vector3.forward;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        robotMovement = GetComponent<S_Procedural_Robot_Movement>();

        // Les scènes existantes peuvent encore contenir l'agent de navigation.
        if (TryGetComponent(out NavMeshAgent agent))
            agent.enabled = false;
    }

    private void Start()
    {
        initialized = true;
        if (IsFollowing)
            AttachToPlayer();
    }

    private void OnEnable()
    {
        if (initialized && IsFollowing)
            AttachToPlayer();
    }

    private void OnDisable()
    {
        if (attached && body != null)
            ReleaseToRobotMode(transform.position);
    }

    private void LateUpdate()
    {
        if (!IsFollowing)
            return;

        Vector3 position = GetFollowPosition();
        float dt = Time.deltaTime;
        MovementVelocity = dt > 0f ? (position - previousPosition) / dt : Vector3.zero;
        previousPosition = position;

        if (dt > 0f)
            currentYaw = Mathf.SmoothDampAngle(currentYaw, followYaw, ref yawVelocity, yawSmoothTime);

        transform.SetPositionAndRotation(position, GetFollowRotation());
    }

    public void Configure(Transform playerTransform, Transform anchor, Transform isometricCamera)
    {
        player = playerTransform;
        orbitCamera = isometricCamera;
        if (player == null || orbitCamera == null)
            return;

        Vector3 offset = anchor != null ? anchor.position - player.position : Vector3.forward;
        followHeight = offset.y;
        followDistance = Vector3.ProjectOnPlane(offset, Vector3.up).magnitude;
        Vector3 forward = orbitCamera.forward;
        SetFollowYaw(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg);
    }

    private Vector3 GetFollowPosition()
    {
        Vector3 forward = Vector3.ProjectOnPlane(orbitCamera.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        return player.position + forward * followDistance + right * cameraSideOffset + Vector3.up * followHeight;
    }

    public void SetFollowing(bool shouldFollow)
    {
        if (following == shouldFollow)
            return;

        following = shouldFollow;
        if (initialized && IsFollowing)
            AttachToPlayer();
        else if (attached)
            ReleaseToRobotMode(FindControlPosition());
    }

    public void SetFollowYaw(float yaw)
    {
        followYaw = Mathf.DeltaAngle(0f, yaw);
    }

    private void AttachToPlayer()
    {
        controlledInterpolation = body.interpolation;
        controlledCollisionMode = body.collisionDetectionMode;

        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        body.interpolation = RigidbodyInterpolation.None;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        body.isKinematic = true;
        body.useGravity = false;
        foreach (Collider collider in GetComponentsInChildren<Collider>(true))
        {
            if (collider.attachedRigidbody != body || collider.isTrigger ||
                (collider is MeshCollider mesh && !mesh.convex))
            {
                continue;
            }

            collider.isTrigger = true;
            companionColliders.Add(collider);
        }

        if (robotMovement != null)
            robotMovement.ResetSurfaceTracking();

        currentYaw = followYaw;
        yawVelocity = 0f;
        previousPosition = GetFollowPosition();
        MovementVelocity = Vector3.zero;
        transform.SetPositionAndRotation(previousPosition, GetFollowRotation());
        attached = true;
    }

    private Vector3 FindControlPosition()
    {
        int obstacleLayers = LayerMask.GetMask("Ground", "Wall", "Object");
        Vector3 position = transform.position;
        Vector3 offset = Vector3.zero;

        // À la reprise du contrôle, libère le robot si le point d'ancrage chevauche le décor.
        if (player != null)
        {
            Vector3 fromPlayer = Vector3.ProjectOnPlane(position - player.position, Vector3.up);
            if (Physics.Linecast(position - fromPlayer, position, out RaycastHit wall,
                    LayerMask.GetMask("Wall"), QueryTriggerInteraction.Ignore))
            {
                offset = wall.point - position - fromPlayer.normalized * 0.02f;
            }
        }

        for (int pass = 0; pass < 3; pass++)
        {
            bool adjusted = false;
            foreach (Collider shape in companionColliders)
            {
                if (shape == null || !shape.enabled || !shape.gameObject.activeInHierarchy)
                    continue;

                Bounds bounds = shape.bounds;
                Collider[] blockers = Physics.OverlapBox(bounds.center + offset, bounds.extents,
                    Quaternion.identity, obstacleLayers, QueryTriggerInteraction.Ignore);
                foreach (Collider blocker in blockers)
                {
                    if (blocker.attachedRigidbody == body || !Physics.ComputePenetration(
                            shape, shape.transform.position + offset, shape.transform.rotation,
                            blocker, blocker.transform.position, blocker.transform.rotation,
                            out Vector3 direction, out float distance))
                    {
                        continue;
                    }

                    offset += direction * (distance + 0.01f);
                    adjusted = true;
                }
            }

            if (!adjusted)
                break;
        }

        return position + offset;
    }

    private void ReleaseToRobotMode(Vector3 position)
    {
        // Repart de la pose affichée, sans récupérer l'ancienne vitesse.
        body.position = position;
        body.rotation = transform.rotation;
        foreach (Collider collider in companionColliders)
        {
            if (collider != null)
                collider.isTrigger = false;
        }

        companionColliders.Clear();
        body.isKinematic = false;
        body.useGravity = true;
        body.collisionDetectionMode = controlledCollisionMode;
        body.interpolation = controlledInterpolation;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;

        MovementVelocity = Vector3.zero;
        attached = false;
    }

    private Quaternion GetFollowRotation() =>
        Quaternion.AngleAxis(currentYaw, Vector3.up) * FollowRotation;
}
