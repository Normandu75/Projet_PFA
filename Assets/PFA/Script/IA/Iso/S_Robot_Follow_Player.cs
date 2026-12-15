using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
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

    [Header("Suivi à proximité")]
    [SerializeField, Min(0.55f), Tooltip("Distance de suivi autour du personnage, en mètres.")]
    private float followRadius = 0.85f;
    [SerializeField, Min(0.1f), Tooltip("Vitesse maximale du robot lorsqu'il rejoint sa position de suivi.")]
    private float followCatchUpSpeed = 4.5f;
    [SerializeField, Min(0.01f)] private float followSmoothTime = 0.1f;

    [Header("Obstacles du suivi")]
    [SerializeField, Tooltip("Sans sélection, utilise les layers Default, Object, Ground et Wall.")]
    private LayerMask followObstacleLayers;
    [SerializeField, Min(0.05f), Tooltip("Rayon du robot utilisé pour garder ses pattes à distance des obstacles.")]
    private float followObstacleRadius = 0.27f;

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
    [SerializeField, Min(0.001f), Tooltip("Échelle du Canvas créé à partir du prefab partagé.")]
    private float worldEnergyScale = 0.006f;
    [SerializeField, Min(0f), Tooltip("Temps d'affichage en secondes après la récupération du robot.")]
    private float pickupDisplayDuration = 1.5f;

    private Scrollbar spawnedScreenBar;
    private Canvas spawnedWorldCanvas;
    private WorldCanvasOverlay energyOverlay;
    private bool legacyScreenBarAnchored;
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
    internal bool HasScreenEnergyBar => requirePickup ? energyBar != null : legacyScreenBarAnchored;

    private const float FollowClearance = 0.03f;
    private const float FollowRepathInterval = 0.075f;
    private const float NavMeshSampleDistance = 0.35f;
    private const float FollowSlotTolerance = 0.16f;
    private static readonly float[] FollowSlotAngles = { 0f, 35f, -35f, 70f, -70f, 105f, -105f };
    private readonly Vector3[] followCorners = new Vector3[12];
    private readonly RaycastHit[] followCastHits = new RaycastHit[16];
    private readonly Collider[] followOverlaps = new Collider[16];
    private readonly List<Collider> companionColliders = new List<Collider>();
    private Rigidbody body;
    private Collider[] robotColliders;
    private S_Procedural_Robot_Movement robotMovement;
    private Transform player;
    private Transform orbitCamera;
    private float followAnchorDistance;
    private float followHeight;
    private float followHeightAboveNavMesh;
    private bool following;
    private bool initialized;
    private bool attached;
    private RigidbodyInterpolation controlledInterpolation;
    private CollisionDetectionMode controlledCollisionMode;
    private NavMeshQueryFilter followNavFilter;
    private NavMeshPath followPath;
    private float nextFollowRepath;
    private Vector3 followWaypoint;
    private Vector3 followVelocity;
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
        if (followObstacleLayers.value == 0)
            followObstacleLayers = LayerMask.GetMask("Default", "Object", "Ground", "Wall");

        followNavFilter.areaMask = NavMesh.AllAreas;
        if (TryGetComponent(out NavMeshAgent agent))
        {
            followNavFilter.agentTypeID = agent.agentTypeID;
            followNavFilter.areaMask = agent.areaMask;
            // Le chemin vient du NavMesh. Le Rigidbody garde le contrôle de la pose.
            agent.enabled = false;
        }
        followPath = new NavMeshPath();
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
            AttachToPlayer(placeAtFollowSlot: true);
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
        energyOverlay?.Dispose();
        energyOverlay = null;
    }

    private void OnDestroy()
    {
        if (spawnedWorldCanvas != null)
            Destroy(spawnedWorldCanvas.gameObject);
        if (spawnedScreenBar != null)
            Destroy(spawnedScreenBar.gameObject);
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

    internal void ConfigureEnergyBars(Slider healthBar, Canvas canvasPrefab)
    {
        if (!requirePickup)
        {
            if (healthBar != null && TryGetComponent(out S_Energy_Ally legacyBattery) && legacyBattery.isActiveAndEnabled &&
                legacyBattery.energyUI != null && legacyBattery.energyUI.TryGetComponent(out Scrollbar legacyBar))
            {
                PlaceEnergyBarUnderHealth(legacyBar, healthBar);
                legacyScreenBarAnchored = true;
            }
            return;
        }

        if (energyBar == null && healthBar != null && canvasPrefab != null)
        {
            Scrollbar template = canvasPrefab.GetComponentInChildren<Scrollbar>(true);
            if (template != null)
                energyBar = spawnedScreenBar = Instantiate(template, healthBar.transform, false);
        }

        if (energyBar != null && healthBar != null &&
            (spawnedScreenBar != null || energyBar.transform.parent != healthBar.transform))
        {
            PlaceEnergyBarUnderHealth(energyBar, healthBar);
        }

        if (canvasPrefab == null || (worldEnergyCanvas != null && worldEnergyBar != null))
            return;

        worldEnergyCanvas = spawnedWorldCanvas = Instantiate(canvasPrefab);
        if (spawnedWorldCanvas.gameObject.scene != gameObject.scene)
            SceneManager.MoveGameObjectToScene(spawnedWorldCanvas.gameObject, gameObject.scene);
        worldEnergyBar = spawnedWorldCanvas.GetComponentInChildren<Scrollbar>(true);
    }

    private static void PlaceEnergyBarUnderHealth(Scrollbar bar, Slider healthBar)
    {
        RectTransform rect = (RectTransform)bar.transform;
        rect.SetParent(healthBar.transform, false);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.right;
        rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(0f, 22f);
        rect.anchoredPosition3D = new Vector3(0f, -8f, 0f);

        if (bar.handleRect != null && bar.handleRect.parent is RectTransform fillArea)
            fillArea.sizeDelta = new Vector2(fillArea.sizeDelta.x, -8f);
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
            UpdateWorldEnergyAnchor();

        SetEnergyBar(energyBar, showScreenBar, charge);
        SetEnergyBar(worldEnergyBar, showWorldBar, charge);
    }

    private void UpdateWorldEnergyAnchor()
    {
        Transform anchor = worldEnergyCanvas.transform;
        anchor.position = transform.position + worldEnergyOffset;
        if (spawnedWorldCanvas != null)
            anchor.localScale = Vector3.one * worldEnergyScale;

        Camera camera = Camera.main;
        if (energyOverlay != null && energyOverlay.ProjectionCamera != camera)
        {
            energyOverlay.Dispose();
            energyOverlay = null;
        }

        if (camera == null)
            return;

        anchor.rotation = camera.transform.rotation;
        if (energyOverlay == null && worldEnergyCanvas.renderMode == RenderMode.WorldSpace)
        {
            // La jauge créée à l'exécution doit passer au-dessus du masque de vision.
            worldEnergyCanvas.worldCamera = camera;
            energyOverlay = new WorldCanvasOverlay(camera, new[] { worldEnergyCanvas });
        }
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

        Vector3 start = transform.position;
        float dt = Time.deltaTime;
        Vector3 position = dt > 0f ? MoveAlongFollowPath(start, GetFollowPosition(), dt) : start;
        MovementVelocity = dt > 0f ? (position - start) / dt : Vector3.zero;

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
        followAnchorDistance = Mathf.Max(0.1f, Vector3.ProjectOnPlane(offset, Vector3.up).magnitude);
        if (player.TryGetComponent(out Collider playerCollider))
            followHeightAboveNavMesh = Mathf.Max(0f, player.position.y + followHeight - playerCollider.bounds.min.y);
        Vector3 forward = orbitCamera.forward;
        SetFollowYaw(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg);
    }

    private Vector3 GetFollowPosition()
    {
        if (Time.time >= nextFollowRepath)
        {
            nextFollowRepath = Time.time + FollowRepathInterval;
            followWaypoint = FindFollowWaypoint(transform.position);
        }
        return followWaypoint;
    }

    private Vector3 FollowOrigin => player.position + Vector3.up * followHeight;

    private Vector3 FindFollowWaypoint(Vector3 start)
    {
        Vector3 origin = FollowOrigin;
        Vector3 forward = Vector3.ProjectOnPlane(orbitCamera.forward, Vector3.up).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, forward) * cameraSideOffset;
        Vector3 preferredDirection = (forward * followAnchorDistance + side).normalized;
        Vector3 currentOffset = Vector3.ProjectOnPlane(start - origin, Vector3.up);
        Vector3 navHeight = Vector3.up * followHeightAboveNavMesh;
        bool onNavMesh = NavMesh.SamplePosition(start - navHeight, out NavMeshHit navStart,
            NavMeshSampleDistance, followNavFilter);
        bool startBlocked = IsFollowPositionBlocked(start);

        foreach (float angle in FollowSlotAngles)
        {
            Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * preferredDirection;
            if (currentOffset.sqrMagnitude > followRadius * followRadius * 0.25f)
            {
                // De courtes étapes latérales gardent la trajectoire autour du personnage.
                direction = Vector3.RotateTowards(currentOffset.normalized, direction, 35f * Mathf.Deg2Rad, 0f);
            }

            Vector3 slot = origin + direction * followRadius;
            Vector3 waypoint = slot;
            if (onNavMesh && !TryGetNavFollowWaypoint(navStart.position, slot, navHeight, origin, currentOffset, out waypoint))
                continue;

            if (IsFollowPositionBlocked(waypoint))
                continue;

            Vector3 stepOffset = Vector3.ProjectOnPlane(waypoint - start, Vector3.up);
            float innerRadius = followRadius * 0.7f;
            if (currentOffset.sqrMagnitude >= innerRadius * innerRadius && stepOffset.sqrMagnitude > 0.0001f)
            {
                float closestPoint = Mathf.Clamp01(-Vector3.Dot(currentOffset, stepOffset) / stepOffset.sqrMagnitude);
                if ((currentOffset + stepOffset * closestPoint).sqrMagnitude < innerRadius * innerRadius)
                    continue;
            }

            ClipFollowPath(origin, waypoint, out RaycastHit separation);
            if (separation.collider != null)
                continue;

            if (startBlocked || (ClipFollowPath(start, waypoint, out _) - waypoint).sqrMagnitude < 0.0001f)
                return waypoint;
        }

        return start;
    }

    private bool TryGetNavFollowWaypoint(Vector3 from, Vector3 slot, Vector3 navHeight, Vector3 origin,
        Vector3 currentOffset, out Vector3 waypoint)
    {
        waypoint = default;
        if (!NavMesh.SamplePosition(slot - navHeight, out NavMeshHit destination, NavMeshSampleDistance, followNavFilter))
            return false;

        Vector3 projectedSlot = destination.position + navHeight;
        Vector3 slotOffset = Vector3.ProjectOnPlane(projectedSlot - origin, Vector3.up);
        if (Mathf.Abs(slotOffset.magnitude - followRadius) > FollowSlotTolerance)
            return false;

        if ((from - destination.position).sqrMagnitude < 0.0025f)
        {
            waypoint = projectedSlot;
            return true;
        }

        if (!NavMesh.CalculatePath(from, destination.position, followNavFilter, followPath) ||
            followPath.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        int cornerCount = followPath.GetCornersNonAlloc(followCorners);
        if (cornerCount < 1 || cornerCount == followCorners.Length)
            return false;

        float maxRadius = Mathf.Max(followRadius + FollowSlotTolerance, currentOffset.magnitude);
        float maxRadiusSquared = maxRadius * maxRadius;
        for (int i = 1; i < cornerCount; i++)
        {
            if (Vector3.ProjectOnPlane(followCorners[i] - origin, Vector3.up).sqrMagnitude > maxRadiusSquared)
                return false;
        }

        waypoint = projectedSlot;
        for (int i = 1; i < cornerCount - 1; i++)
        {
            if ((followCorners[i] - from).sqrMagnitude < 0.0025f)
                continue;

            waypoint = followCorners[i] + navHeight;
            break;
        }
        return true;
    }

    private Vector3 MoveAlongFollowPath(Vector3 start, Vector3 target, float dt)
    {
        if ((target - start).sqrMagnitude < 0.000004f)
        {
            followVelocity = Vector3.zero;
            return start;
        }

        if (IsFollowPositionBlocked(start) && !IsFollowPositionBlocked(target))
        {
            // Un objet mobile a pu pénétrer le volume du robot depuis le dernier déplacement.
            Vector3 clearPosition = ClipFollowPath(target, start, out _);
            float escapeDistance = 2f * followObstacleRadius + FollowClearance;
            if ((clearPosition - start).sqrMagnitude <= escapeDistance * escapeDistance &&
                !IsFollowPositionBlocked(clearPosition))
            {
                followVelocity = Vector3.zero;
                return clearPosition;
            }
        }

        Vector3 step = Vector3.SmoothDamp(start, target, ref followVelocity, followSmoothTime, followCatchUpSpeed, dt);
        Vector3 position = ClipFollowPath(start, step, out RaycastHit hit);
        if (hit.collider != null)
        {
            Vector3 slide = Vector3.ProjectOnPlane(step - position, hit.normal);
            position = ClipFollowPath(position, position + slide, out _);
        }

        if (IsFollowPositionBlocked(position))
            position = start;
        if ((position - step).sqrMagnitude > 0.000001f)
            followVelocity = (position - start) / dt;
        return position;
    }

    private Vector3 FollowProbeCenter(Vector3 position) =>
        position + Vector3.up * (followObstacleRadius + 2f * FollowClearance);

    private Vector3 ClipFollowPath(Vector3 start, Vector3 target, out RaycastHit nearest)
    {
        nearest = default;
        Vector3 displacement = target - start;
        float distance = displacement.magnitude;
        if (distance < 0.0001f)
            return start;

        var ray = new Ray(FollowProbeCenter(start), displacement / distance);
        RaycastHit[] results = followCastHits;
        int count = Physics.SphereCastNonAlloc(ray, followObstacleRadius, results, distance,
            followObstacleLayers, QueryTriggerInteraction.Ignore);
        if (count == results.Length)
        {
            results = Physics.SphereCastAll(ray, followObstacleRadius, distance,
                followObstacleLayers, QueryTriggerInteraction.Ignore);
            count = results.Length;
        }

        float nearestDistance = distance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit candidate = results[i];
            if (candidate.distance > nearestDistance || !IsFollowObstacle(candidate.collider))
                continue;

            nearest = candidate;
            nearestDistance = candidate.distance;
        }

        return nearest.collider == null
            ? target
            : start + ray.direction * Mathf.Max(0f, nearestDistance - FollowClearance);
    }

    private bool IsFollowPositionBlocked(Vector3 position)
    {
        Vector3 center = FollowProbeCenter(position);
        Collider[] results = followOverlaps;
        int count = Physics.OverlapSphereNonAlloc(center, followObstacleRadius, results,
            followObstacleLayers, QueryTriggerInteraction.Ignore);
        if (count == results.Length)
        {
            results = Physics.OverlapSphere(center, followObstacleRadius,
                followObstacleLayers, QueryTriggerInteraction.Ignore);
            count = results.Length;
        }

        for (int i = 0; i < count; i++)
        {
            if (IsFollowObstacle(results[i]))
                return true;
        }

        return false;
    }

    private bool IsFollowObstacle(Collider obstacle) =>
        obstacle != null && !obstacle.transform.IsChildOf(player) && !obstacle.transform.IsChildOf(transform);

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

    private void AttachToPlayer(bool placeAtFollowSlot = false)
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
        nextFollowRepath = 0f;
        followVelocity = Vector3.zero;
        MovementVelocity = Vector3.zero;
        Vector3 position = transform.position;
        if (placeAtFollowSlot)
        {
            Vector3 spawn = FindFollowWaypoint(FollowOrigin);
            float minSpawnDistance = followRadius - FollowSlotTolerance;
            if (Vector3.ProjectOnPlane(spawn - FollowOrigin, Vector3.up).sqrMagnitude >=
                minSpawnDistance * minSpawnDistance)
            {
                position = spawn;
            }
        }
        followWaypoint = position;
        transform.SetPositionAndRotation(position, GetFollowRotation());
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
