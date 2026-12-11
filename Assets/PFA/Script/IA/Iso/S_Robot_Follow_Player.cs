using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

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

    [Header("Récupération du Robot Ally")]
    [SerializeField] private bool requirePickup;
    [SerializeField] private Vector3 pickupBoxSize = new Vector3(2.4f, 2f, 2.4f);
    [SerializeField, Min(1f)] private float batteryDuration = 30f;
    [SerializeField] private bool coloredHaloOnly;
    [SerializeField] private Color waitingLightColor = new Color(0.35f, 0.8f, 1f);
    [SerializeField, Min(0f)] private float waitingLightIntensity = 3f;
    [SerializeField, Min(0f)] private float waitingLightRange = 2.5f;

    [Header("Jauge d'énergie")]
    [SerializeField, Tooltip("Barre affichée dans le HUD en vue robot.")]
    private Scrollbar energyBar;
    [SerializeField] private Scrollbar worldEnergyBar;
    [SerializeField, Tooltip("Canvas World Space de la jauge. Son Rect Transform permet de régler sa taille.")]
    private Canvas worldEnergyCanvas;
    [SerializeField, Tooltip("Décalage en mètres par rapport au robot, selon les axes du monde.")]
    private Vector3 worldEnergyOffset = new Vector3(0f, 0.9f, 0f);
    [SerializeField, Min(0f), Tooltip("Temps d'affichage en secondes après la récupération du robot.")]
    private float pickupDisplayDuration = 1.5f;

    private const float RechargeDuration = 1f;
    private const float RechargeDisplayTime = 0.6f;
    private float chargeStart;
    private float chargeTarget;
    private float elapsedRecharge;
    private float displayRemaining;
    public bool IsRecharging { get; private set; }

    [Header("Sorties des conduits")]
    [SerializeField] private BoxCollider ventBox;
    [SerializeField] private Transform ventSpawn;
    [SerializeField] private BoxCollider ventBox2;
    [SerializeField] private Transform ventSpawn2;

    private bool waiting;
    private bool pickupArmed;
    private float energy;
    private Light waitingLight;
    private S_Field_Of_View fieldOfView;
    private bool beamWasEnabled;

    public bool RequiresPickup => requirePickup;
    public bool IsWaiting => waiting;
    public bool BatteryEmpty => requirePickup && energy <= 0f;
    internal bool HasScreenEnergyBar => requirePickup && energyBar != null;

    private readonly List<Collider> companionColliders = new List<Collider>();
    private Rigidbody body;
    private Collider[] robotColliders;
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
        robotColliders = GetComponentsInChildren<Collider>(true);
        robotMovement = GetComponent<S_Procedural_Robot_Movement>();

        // Les scènes existantes peuvent encore contenir l'agent de navigation.
        if (TryGetComponent(out NavMeshAgent agent))
            agent.enabled = false;
    }

    private void Start()
    {
        energy = batteryDuration;
        initialized = true;
        if (coloredHaloOnly)
        {
            fieldOfView = GetComponentInChildren<S_Field_Of_View>(true);
            if (fieldOfView != null)
                fieldOfView.SetFlashlightSuppressed(true);
            EnableRobotHalo();
        }

        UpdateEnergyBar();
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

        SetEnergyBar(energyBar, false, 0f);
        SetEnergyBar(worldEnergyBar, false, 0f);
    }

    public void DrainBattery(float deltaTime)
    {
        if (requirePickup && !IsRecharging)
            energy = Mathf.Max(0f, energy - deltaTime);
    }

    public void StopForPickup()
    {
        if (body.isKinematic)
            return;

        controlledCollisionMode = body.collisionDetectionMode;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        body.isKinematic = true;
    }

    public void WaitForPickup(Transform ventExit)
    {
        StopForPickup();
        if (ventExit == null)
            ventExit = FindVentExit();
        if (ventExit != null)
        {
            Quaternion rotation = ventExit.rotation * FollowRotation;
            body.position = ventExit.position;
            body.rotation = rotation;
            transform.SetPositionAndRotation(ventExit.position, rotation);
        }
        waiting = true;
        pickupArmed = !PlayerInsidePickupBox();
        if (!coloredHaloOnly)
            fieldOfView = GetComponentInChildren<S_Field_Of_View>(true);
        if (fieldOfView != null && !coloredHaloOnly)
        {
            beamWasEnabled = fieldOfView.enabled;
            fieldOfView.SetFlashlightSuppressed(true);
            fieldOfView.enabled = false;
        }

        EnableRobotHalo();
    }

    private void EnableRobotHalo()
    {
        if (waitingLight == null)
        {
            var lightObject = new GameObject("Robot Waiting Light");
            lightObject.transform.SetParent(transform, false);
            waitingLight = lightObject.AddComponent<Light>();
            waitingLight.type = LightType.Point;
        }
        UpdateWaitingLight();
        waitingLight.enabled = true;
        if (fieldOfView != null)
            fieldOfView.WaitingLight = waitingLight;
    }

    public void ResumeRobotControl()
    {
        EndWait();
        robotMovement?.ResetSurfaceTracking();
        ReleaseToRobotMode(body.position);
    }

    private void EndWait()
    {
        waiting = false;
        if (coloredHaloOnly)
            return;

        if (waitingLight != null)
            waitingLight.enabled = false;
        if (fieldOfView != null)
        {
            fieldOfView.SetFlashlightSuppressed(false);
            fieldOfView.enabled = beamWasEnabled;
        }
    }

    private void UpdateWaitingLight()
    {
        waitingLight.transform.position = transform.position + Vector3.up * 0.25f;
        waitingLight.color = waitingLightColor;
        waitingLight.range = Mathf.Max(0.01f, waitingLightRange);
        waitingLight.intensity = waitingLightIntensity;
    }

    private bool PlayerInsidePickupBox()
    {
        if (player == null)
            return false;
        foreach (Collider hit in Physics.OverlapBox(PickupBoxCenter, pickupBoxSize * 0.5f,
            Quaternion.identity, 1 << player.gameObject.layer, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform == player || hit.transform.IsChildOf(player))
                return true;
        }
        return false;
    }

    private Vector3 PickupBoxCenter => transform.position + Vector3.up * 0.5f;

    private void OnDrawGizmosSelected()
    {
        if (requirePickup)
            Gizmos.DrawWireCube(PickupBoxCenter, pickupBoxSize);
    }

    public Transform FindVentExit()
    {
        Transform exit = FindVentExit(ventBox, ventSpawn, "ventBox", "ventSpawn");
        return exit != null ? exit : FindVentExit(ventBox2, ventSpawn2, "ventBox_2", "ventSpawn_2");
    }

    private Transform FindVentExit(BoxCollider volume, Transform exit, string boxName, string spawnName)
    {
        if (volume == null)
        {
            GameObject boxObject = GameObject.Find(boxName);
            if (boxObject != null && boxObject.scene == gameObject.scene)
                volume = boxObject.GetComponent<BoxCollider>();
        }
        if (volume == null || !volume.enabled || !volume.gameObject.activeInHierarchy)
            return null;

        Vector3 position = body.position;
        bool overlaps = (volume.ClosestPoint(position) - position).sqrMagnitude <= 0.000001f;
        foreach (Collider shape in robotColliders)
        {
            if (overlaps)
                break;
            if (shape == null || !shape.enabled || !shape.gameObject.activeInHierarchy ||
                shape.attachedRigidbody != body || shape.isTrigger)
                continue;

            overlaps = Physics.ComputePenetration(
                volume, volume.transform.position, volume.transform.rotation,
                shape, shape.transform.position, shape.transform.rotation, out _, out _);
        }
        if (!overlaps)
            return null;

        if (exit != null)
            return exit;
        GameObject spawnObject = GameObject.Find(spawnName);
        return spawnObject != null && spawnObject.scene == gameObject.scene ? spawnObject.transform : null;
    }

    public bool TryRecharge(int percentage)
    {
        if (!requirePickup || !isActiveAndEnabled || IsRecharging ||
            energy >= batteryDuration || percentage <= 0 || !PlayerInsidePickupBox())
            return false;

        chargeStart = energy;
        chargeTarget = Mathf.Min(batteryDuration, energy + batteryDuration * (percentage / 100f));
        elapsedRecharge = 0f;
        IsRecharging = true;
        pickupArmed = true;
        UpdateEnergyBar();
        return true;
    }

    private void UpdateRecharge()
    {
        displayRemaining = Mathf.Max(0f, displayRemaining - Time.unscaledDeltaTime);
        if (!IsRecharging)
            return;

        elapsedRecharge += Time.unscaledDeltaTime;
        energy = Mathf.Lerp(chargeStart, chargeTarget, elapsedRecharge / RechargeDuration);
        if (elapsedRecharge >= RechargeDuration)
        {
            IsRecharging = false;
            displayRemaining = Mathf.Max(displayRemaining, RechargeDisplayTime);
        }
    }

    private void UpdateEnergyBar()
    {
        bool robotView = S_Camera_Controller.instance != null && S_Camera_Controller.instance.robotMode;
        bool hasWorldBar = worldEnergyBar != null && worldEnergyCanvas != null;
        bool showTemporarily = IsRecharging || displayRemaining > 0f;
        bool showWorldBar = requirePickup && hasWorldBar && !robotView && (waiting || showTemporarily);
        bool showScreenBar = requirePickup && (robotView || (!hasWorldBar && showTemporarily));
        float charge = batteryDuration > 0f ? Mathf.Clamp01(energy / batteryDuration) : 0f;

        if (showWorldBar)
        {
            Transform anchor = worldEnergyCanvas.transform;
            anchor.position = transform.position + worldEnergyOffset;
            Camera camera = Camera.main;
            if (camera != null)
                anchor.rotation = camera.transform.rotation;
        }

        SetEnergyBar(energyBar, showScreenBar, charge);
        SetEnergyBar(worldEnergyBar, showWorldBar, charge);
    }

    private static void SetEnergyBar(Scrollbar bar, bool visible, float charge)
    {
        if (bar == null)
            return;

        if (bar.gameObject.activeSelf != visible)
            bar.gameObject.SetActive(visible);
        if (visible)
            bar.size = charge;
    }

    private void LateUpdate()
    {
        UpdateRecharge();
        if (waitingLight != null && waitingLight.enabled)
            UpdateWaitingLight();

        if (waiting)
        {
            if (!PlayerInsidePickupBox())
                pickupArmed = true;
            else if (pickupArmed && !BatteryEmpty && !IsRecharging)
            {
                EndWait();
                SetFollowing(true);
                displayRemaining = Mathf.Max(displayRemaining, pickupDisplayDuration);
            }
        }

        if (!IsFollowing)
        {
            UpdateEnergyBar();
            return;
        }

        Vector3 position = GetFollowPosition();
        float dt = Time.deltaTime;
        MovementVelocity = dt > 0f ? (position - previousPosition) / dt : Vector3.zero;
        previousPosition = position;

        if (dt > 0f)
            currentYaw = Mathf.SmoothDampAngle(currentYaw, followYaw, ref yawVelocity, yawSmoothTime);

        transform.SetPositionAndRotation(position, GetFollowRotation());
        UpdateEnergyBar();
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
        if (!body.isKinematic)
        {
            controlledCollisionMode = body.collisionDetectionMode;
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
