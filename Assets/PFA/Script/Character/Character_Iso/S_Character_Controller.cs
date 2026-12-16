using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody))]
public class S_Character_Controller : MonoBehaviour
{
    public const float TurnDuration = 0.40f;
    private const float LegTurnDelay = 0.085f;
    private const float SmallSteeringAngle = 4f;
    private const float NewTurnAngle = 35f;
    private const float CrateContactDistance = 0.07f;
    private const float MinPushAlignment = 0.25f;
    private const float CrateProbeGroundClearance = 0.12f;

    [System.Serializable]
    public class LayerDetectionEntry
    {
        public string label;
        public LayerMask layerMask;
        public List<GameObject> detectedObjects = new List<GameObject>();

        public void Clear()
        {
            detectedObjects.Clear();
        }

        public void Add(GameObject detectedObject)
        {
            if (!detectedObjects.Contains(detectedObject))
                detectedObjects.Add(detectedObject);
        }
    }

   public static S_Character_Controller instance;

    [Header("Movement")]
    public float speed = 6f;
    public bool canMove = true;
    public bool canRun = true;
    private bool isRunning;
    private Vector2 movementInput;

    public float walkSpeed = 6f;
    public float runSpeed = 12f;
    [SerializeField, Min(0.1f)] private float crouchSpeed = 0.935f;
    [SerializeField, Min(0.1f)] private float acceleration = 12f;
    [SerializeField, Min(0.1f)] private float deceleration = 16f;

    [Header("Rotation")]
    public float rotationSpeed = 720f;

    [Header("Components")]
    public Rigidbody rigidBody;
    public Camera cam;
    public GameObject target;
    public LayerMask MyLayerMask;
    public float detectionRadius;

    [Header("Overlap Sphere - Layer Detection")]
    [SerializeField]
    private List<LayerDetectionEntry> detectionLayers =     new List<LayerDetectionEntry>
    {
        new LayerDetectionEntry
        {
            label = "Ally"
        },
        new LayerDetectionEntry
        {
            label = "Enemy"
        }
    };

    [Header("See Through Walls")]
    public float sphereMaxScale = 4.23831606f;
    public float sphereScaleSpeed = 8f;

    [Header("Gamepad")]
    public float gamepadDeadzone = 0.2f;
    public bool detected;
    public bool pickedUp;

    private int allyLayer = -1;
    private S_Animation characterAnimation;
    private S_Procedural_Character_Animation proceduralAnimation;
    private GrenadeThrow grenade;
    private bool gamepadCrouch;
    private float movementYaw;
    private S_Pushable_Crate touchingCrate;
    private Vector3 crateContactNormal;
    private double crateContactTime = double.NegativeInfinity;
    private Vector3 pushSurfaceNormal;
    private BoxCollider bodyBox;
    private readonly RaycastHit[] crateProbeHits = new RaycastHit[12];

    public bool UsesProceduralAnimation =>
        proceduralAnimation != null && proceduralAnimation.isActiveAndEnabled;
    public bool IsCrouching { get; private set; }
    public float PlanarSpeed { get; private set; }
    public float TurnTime { get; private set; } = TurnDuration;
    public S_Pushable_Crate PushedCrate { get; private set; }
    public bool BlocksFlashlightToggle =>
        PushedCrate != null || (proceduralAnimation != null && proceduralAnimation.IsPickingUp);
    public Vector3 PushSurfaceNormal => pushSurfaceNormal;
    private PlayerStealth stealth;
    internal bool InventoryWheelOpen { get; set; }
    internal bool AcceptsGameplayInput =>
        canMove && !InventoryWheelOpen && (stealth == null || !stealth.ControlsLocked);
    internal bool AllowsMovement => AcceptsGameplayInput && !IsAimingGrenade;
    private bool IsAimingGrenade => grenade != null && grenade.IsAiming;

    public Vector3 MovementDirection => IsAimingGrenade ? Vector3.zero : SteeringDirection;

    internal Vector3 SteeringDirection
    {
        get
        {
            if (!AcceptsGameplayInput || cam == null)
                return Vector3.zero;

            Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return right * movementInput.x + forward * movementInput.y;
        }
    }
    
    void Awake()
    {
        allyLayer = LayerMask.NameToLayer("Ally");
        if (allyLayer < 0)
            Debug.LogWarning("La layer 'Ally' n'existe pas dans les paramètres du projet.", this);

        InitializeDetectionLayerMasks();

        if (instance == null)
        {
            instance = this;
        }
        else
        {
            DontDestroyOnLoad(gameObject);
        }

        rigidBody = GetComponent<Rigidbody>();
        bodyBox = GetComponent<BoxCollider>();
        // Certaines scènes ont encore un override qui bloque la chute vers le sol.
        rigidBody.constraints &= ~RigidbodyConstraints.FreezePositionY;
        cam = Camera.main;
        target = GameObject.Find("See_Thrg_Wall");
        characterAnimation = GetComponentInChildren<S_Animation>(true);
        proceduralAnimation = GetComponent<S_Procedural_Character_Animation>();
        grenade = GetComponent<GrenadeThrow>();
        stealth = GetComponent<PlayerStealth>();
    }

    void Start()
    {
        if (characterAnimation == null)
        {
            Debug.LogError("S_Character_Controller : S_Animation est introuvable sur le personnage.", this);
            return;
        }

        characterAnimation.ChangeAnim("Idle", fixedTime: UsesProceduralAnimation);
    }

    void Update()
    {
        movementInput = ReadMovementInput();
        if (UsesProceduralAnimation)
            ReadCrouchInput();
        run();
        UpdateAnimation();
        Detection();
    }

    private void UpdateAnimation()
    {
        if (characterAnimation == null)
            return;

        if (UsesProceduralAnimation)
        {
            bool scriptedStep = stealth != null && stealth.ControlsLocked && stealth.StepSpeed > 0.12f;
            bool stopped = !scriptedStep && (!AllowsMovement || movementInput == Vector2.zero || PlanarSpeed < 0.12f);
            string gait = stopped ? "Idle" :
                !scriptedStep && PlanarSpeed > (walkSpeed + runSpeed) * 0.5f ? "Run" : "Walking";
            characterAnimation.ChangeAnim(gait, stopped ? 0.10f : 0.18f, fixedTime: true);
            return;
        }

        if (!AllowsMovement || cam == null || movementInput.sqrMagnitude < 0.001f)
        {
            characterAnimation.ChangeAnim("Idle");
            return;
        }

        if (isRunning)
        {
            characterAnimation.ChangeAnim("Run");
            return;
        }

        string animation;
        if (Mathf.Abs(movementInput.y) >= Mathf.Abs(movementInput.x))
            animation = movementInput.y >= 0f ? "Walking" : "Back_Walk";
        else
            animation = movementInput.x >= 0f ? "Right_Walk" : "Left_Walk";

        characterAnimation.ChangeAnim(animation);
    }

    void FixedUpdate()
    {
        Movement();
        if (!IsAimingGrenade)
            return;

        Vector3 direction = SteeringDirection;
        if (direction.sqrMagnitude > 0.001f)
            TurnTowardsMovement(direction, Time.fixedDeltaTime);
        else
            TurnTime = TurnDuration;
    }

    public void run()
    {
        if (!AllowsMovement || !canRun || cam == null || (UsesProceduralAnimation && IsCrouching) ||
            movementInput.sqrMagnitude < 0.001f)
        {
            isRunning = false;
        }
        else if (Gamepad.current != null &&
                 Gamepad.current.leftStickButton.wasPressedThisFrame)
        {
            isRunning = !isRunning;
        }
    
        Keyboard keyboard = Keyboard.current;
        bool sprintHeld = UsesProceduralAnimation && AllowsMovement && canRun &&
            keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
        speed = UsesProceduralAnimation && IsCrouching
            ? crouchSpeed
            : isRunning || sprintHeld ? runSpeed : walkSpeed;
    }

    private void ReadCrouchInput()
    {
        Gamepad gamepad = Gamepad.current;
        if (gamepad == null)
            gamepadCrouch = false;
        else if (AllowsMovement && gamepad.rightStickButton.wasPressedThisFrame)
            gamepadCrouch = !gamepadCrouch;

        Keyboard keyboard = Keyboard.current;
        IsCrouching = gamepadCrouch || (keyboard != null && keyboard.leftCtrlKey.isPressed);
    }

    private Vector2 ReadMovementInput()
    {
        Vector2 keyboardInput = Vector2.zero;
        Keyboard keyboard = Keyboard.current;

        if (keyboard != null)
        {
            keyboardInput = new Vector2(
                (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1f : 0f) -
                (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1f : 0f),
                (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1f : 0f) -
                (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1f : 0f)
            );
        }

        Vector2 gamepadInput = Gamepad.current != null
            ? Gamepad.current.leftStick.ReadValue()
            : Vector2.zero;

        // Évite qu'une petite dérive du joystick empêche l'arrêt.
        if (gamepadInput.sqrMagnitude <= gamepadDeadzone * gamepadDeadzone)
            gamepadInput = Vector2.zero;

        Vector2 input = gamepadInput.sqrMagnitude > keyboardInput.sqrMagnitude
            ? gamepadInput
            : keyboardInput;

        return Vector2.ClampMagnitude(input, 1f);
    }

    private void InitializeDetectionLayerMasks()
    {
        foreach (LayerDetectionEntry entry in detectionLayers)
        {
            if (entry == null || entry.layerMask.value != 0)
                continue;

            int layer = LayerMask.NameToLayer(entry.label);
            if (layer >= 0)
            {
                entry.layerMask = 1 << layer;
            }
            else
            {
                Debug.LogWarning(
                    $"La layer '{entry.label}' n'existe pas dans les paramètres du projet.",
                    this
                );
            }
        }
    }

   public void Movement()
    {
        if (stealth != null && stealth.ControlsLocked)
        {
            PushedCrate = null;
            PlanarSpeed = stealth.StepSpeed;
            TurnTime = TurnDuration;
            return;
        }

        if (!AllowsMovement || cam == null)
        {
            if (IsAimingGrenade || UsesProceduralAnimation)
            {
                PushedCrate = null;
                PlanarSpeed = 0f;
                if (!IsAimingGrenade)
                    TurnTime = TurnDuration;
                SetPlanarVelocity(Vector3.zero);
            }
            return;
        }

        if (UsesProceduralAnimation)
        {
            MoveProcedurally();
            return;
        }

        Vector3 cameraForward = cam.transform.forward;
        Vector3 cameraRight = cam.transform.right;

        cameraForward.y = 0f;
        cameraRight.y = 0f;

        cameraForward.Normalize();
        cameraRight.Normalize();

        Vector3 moveDirection =
            cameraRight * movementInput.x +
            cameraForward * movementInput.y;

        if (moveDirection.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation =
                Quaternion.LookRotation(moveDirection.normalized, Vector3.up);

            rigidBody.MoveRotation(
                Quaternion.RotateTowards(
                    rigidBody.rotation,
                    targetRotation,
                    rotationSpeed * Time.fixedDeltaTime
                )
            );
        }

        Vector3 velocity = Vector3.ClampMagnitude(moveDirection, 1f) * speed;

        rigidBody.MovePosition(
            rigidBody.position + velocity * Time.fixedDeltaTime
        );
    }

    private void MoveProcedurally()
    {
        float dt = Time.fixedDeltaTime;
        PushedCrate = null;

        Vector3 recoil = proceduralAnimation.RecoilVelocity;
        bool recoiling = recoil.sqrMagnitude > 0.001f;
        Vector3 direction = MovementDirection;
        bool moving = direction.sqrMagnitude > 0.001f;
        Vector3 planarVelocity = Vector3.zero;
        if (moving && !recoiling)
        {
            float targetSpeed = direction.magnitude * speed;
            float rate = PlanarSpeed < targetSpeed ? acceleration : deceleration;
            Vector3 heading = direction.normalized;
            float requestedSpeed = Mathf.MoveTowards(PlanarSpeed, targetSpeed, rate * dt);
            PushedCrate = FindPushableCrate(heading, out pushSurfaceNormal);
            if (PushedCrate != null)
                requestedSpeed = Mathf.Min(targetSpeed, PushedCrate.Push(heading));
            planarVelocity = heading * requestedSpeed;
            TurnTowardsMovement(direction, dt);
        }
        else
        {
            TurnTime = TurnDuration;
        }

        if (recoiling && rigidBody.SweepTest(recoil.normalized, out RaycastHit hit,
                recoil.magnitude * dt + 0.015f, QueryTriggerInteraction.Ignore))
        {
            recoil = recoil.normalized * Mathf.Max(0f, hit.distance - 0.015f) / dt;
        }

        PlanarSpeed = PushedCrate != null
            ? Mathf.Clamp(Vector3.Dot(rigidBody.linearVelocity, direction.normalized), 0f, planarVelocity.magnitude)
            : planarVelocity.magnitude;
        SetPlanarVelocity(planarVelocity + (recoiling ? recoil : Vector3.zero));
    }

    private S_Pushable_Crate FindPushableCrate(Vector3 heading, out Vector3 surfaceNormal)
    {
        surfaceNormal = Vector3.zero;
        // Le sweep anticipe le premier contact. Les contacts physiques prennent le relais
        // si la caisse et le joueur se touchent déjà.
        if (TryGetPushHit(heading, out RaycastHit hit) &&
            hit.rigidbody != null && hit.rigidbody.TryGetComponent(out S_Pushable_Crate hitCrate) &&
            hitCrate.isActiveAndEnabled && Vector3.Dot(heading, -hit.normal) > MinPushAlignment)
        {
            surfaceNormal = hit.normal;
            return hitCrate;
        }

        if (touchingCrate != null && touchingCrate.isActiveAndEnabled &&
            Time.fixedTimeAsDouble - crateContactTime <= Time.fixedDeltaTime * 1.5 &&
            Vector3.Dot(heading, -crateContactNormal) > MinPushAlignment)
        {
            surfaceNormal = crateContactNormal;
            return touchingCrate;
        }

        return null;
    }

    private bool TryGetPushHit(Vector3 heading, out RaycastHit nearest)
    {
        if (bodyBox == null || !bodyBox.enabled || bodyBox.isTrigger)
            return rigidBody.SweepTest(heading, out nearest, CrateContactDistance, QueryTriggerInteraction.Ignore);

        Vector3 scale = bodyBox.transform.lossyScale;
        Vector3 halfSize = Vector3.Scale(bodyBox.size,
            new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z))) * 0.5f;
        // Garde le gabarit horizontal du corps et relève le bas de la sonde au-dessus du pied.
        float lift = Mathf.Min(CrateProbeGroundClearance * 0.5f, halfSize.y * 0.5f);
        halfSize.y -= lift;
        Quaternion rotation = rigidBody.rotation;
        Vector3 center = rigidBody.position + rotation * Vector3.Scale(bodyBox.center, scale)
            + rotation * Vector3.up * lift;

        RaycastHit[] hits = crateProbeHits;
        int count = Physics.BoxCastNonAlloc(center, halfSize, heading, hits, rotation,
            CrateContactDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == hits.Length)
        {
            hits = Physics.BoxCastAll(center, halfSize, heading, rotation,
                CrateContactDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            count = hits.Length;
        }

        nearest = default;
        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.distance >= nearestDistance || hit.rigidbody == rigidBody ||
                hit.collider.transform.IsChildOf(transform) || Physics.GetIgnoreLayerCollision(gameObject.layer,
                    hit.collider.gameObject.layer) || Physics.GetIgnoreCollision(bodyBox, hit.collider) ||
                Mathf.Abs(hit.normal.y) > 0.65f)
            {
                continue;
            }

            nearest = hit;
            nearestDistance = hit.distance;
        }

        return nearest.collider != null;
    }

    private void OnCollisionEnter(Collision collision) => RememberCrateContact(collision);

    private void OnCollisionStay(Collision collision) => RememberCrateContact(collision);

    private void RememberCrateContact(Collision collision)
    {
        if (!UsesProceduralAnimation || collision.rigidbody == null ||
            !collision.rigidbody.TryGetComponent(out S_Pushable_Crate crate))
            return;

        Vector3 heading = MovementDirection.normalized;
        double now = Time.fixedTimeAsDouble;
        float bestAlignment = crateContactTime == now
            ? Mathf.Max(MinPushAlignment, Vector3.Dot(heading, -crateContactNormal))
            : MinPushAlignment;
        for (int i = 0; i < collision.contactCount; i++)
        {
            Vector3 normal = collision.GetContact(i).normal;
            if (Mathf.Abs(normal.y) > 0.65f)
                continue;
            float alignment = Vector3.Dot(heading, -normal);
            if (alignment <= bestAlignment)
                continue;

            touchingCrate = crate;
            crateContactNormal = normal;
            crateContactTime = now;
            bestAlignment = alignment;
        }
    }

    private void TurnTowardsMovement(Vector3 direction, float dt)
    {
        float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        float currentYaw = rigidBody.rotation.eulerAngles.y;
        float remaining = Mathf.DeltaAngle(currentYaw, targetYaw);
        bool newTarget = Mathf.Abs(Mathf.DeltaAngle(movementYaw, targetYaw)) > NewTurnAngle;
        bool turnFinished = TurnTime >= TurnDuration;
        movementYaw = targetYaw;

        if ((turnFinished || newTarget) && Mathf.Abs(remaining) > SmallSteeringAngle)
            TurnTime = 0f;

        float previous = LegTurnProgress(TurnTime);
        TurnTime = Mathf.Min(TurnTime + dt, TurnDuration);
        float next = LegTurnProgress(TurnTime);
        // Avance sur la courbe depuis l'orientation réelle, même si le cap change en cours de virage.
        float fraction = previous >= 1f
            ? 1f - Mathf.Exp(-28f * dt)
            : (next - previous) / (1f - previous);
        if (fraction > 0f && remaining != 0f)
            rigidBody.MoveRotation(Quaternion.Euler(0f, currentYaw + remaining * fraction, 0f));
    }

    private static float LegTurnProgress(float time) =>
        Mathf.SmoothStep(0f, 1f, (time - LegTurnDelay) / (TurnDuration - LegTurnDelay));

    private void SetPlanarVelocity(Vector3 velocity)
    {
        velocity.y = rigidBody.linearVelocity.y;
        rigidBody.linearVelocity = velocity;
    }
    public void SeeThroughWalls()
    {
        if (target == null || cam == null)
        {
            return;
        }

        Vector3 toPlayer = transform.position - cam.transform.position;

        float distanceToPlayer = toPlayer.magnitude;
        
        bool playerIsBlocked = false;

        if (distanceToPlayer > 0.001f)
        {
            RaycastHit[] hits = Physics.RaycastAll( cam.transform.position, toPlayer.normalized, distanceToPlayer, MyLayerMask);

            foreach (RaycastHit hit in hits)
            {
                Transform hitTransform = hit.collider.transform;

                if (!hitTransform.IsChildOf(transform) && !hitTransform.IsChildOf(target.transform) && hitTransform != transform && hitTransform != target.transform)
                {
                    playerIsBlocked = true;
                    break;
                }
            }
        }

        float targetScale = playerIsBlocked ? sphereMaxScale : 0f;
        float newScale = Mathf.MoveTowards( target.transform.localScale.x, targetScale, sphereScaleSpeed * Time.deltaTime);

        target.transform.localScale = Vector3.one * newScale;
    }

    public void PickUpRobotAlly()
    {
        if (detected)
        {
            if ((Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame) ||
                (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame))
                pickedUp = true;

            if (!pickedUp)
                return;

            GameObject robot = GameObject.Find("Robot_Ally");
            Transform robotPos = GameObject.Find("Robot_Pos")?.transform;

            if (robot == null || robotPos == null)
                return;

            robot.transform.position = robotPos.position;
            robot.transform.rotation = transform.rotation;
        }
    }

    private void Detection()
    {
        int combinedLayerMask = allyLayer >= 0 ? 1 << allyLayer : 0;

        foreach (LayerDetectionEntry entry in detectionLayers)
        {
            if (entry == null)
                continue;

            entry.Clear();
            combinedLayerMask |= entry.layerMask.value;
        }

        Collider[] hits = Physics.OverlapSphere(
            transform.position,
            detectionRadius,
            combinedLayerMask
        );

        detected = false;
        foreach (Collider hit in hits)
        {
            int hitLayerMask = 1 << hit.gameObject.layer;
            if (allyLayer >= 0 && hit.gameObject.layer == allyLayer)
                detected = true;

            foreach (LayerDetectionEntry entry in detectionLayers)
            {
                if (entry != null &&
                    (entry.layerMask.value & hitLayerMask) != 0)
                {
                    entry.Add(hit.gameObject);
                }
            }
        }

        if (!detected)
            pickedUp = false;
    }
}
