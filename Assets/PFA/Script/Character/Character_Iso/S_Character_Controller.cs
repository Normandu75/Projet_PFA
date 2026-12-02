using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody))]
public class S_Character_Controller : MonoBehaviour
{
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
    [SerializeField, Min(0.1f)] private float crouchSpeed = 0.85f;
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
    private Vector3 planarVelocity;
    private float pendingOrbit;
    private bool gamepadCrouch;

    public bool UsesProceduralAnimation =>
        proceduralAnimation != null && proceduralAnimation.isActiveAndEnabled;
    public bool IsCrouching { get; private set; }
    public float PlanarSpeed { get; private set; }
    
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
        cam = Camera.main;
        target = GameObject.Find("See_Thrg_Wall");
        characterAnimation = GetComponentInChildren<S_Animation>(true);
        proceduralAnimation = GetComponent<S_Procedural_Character_Animation>();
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
            bool stopped = !canMove || movementInput == Vector2.zero || PlanarSpeed < 0.12f;
            string gait = stopped ? "Idle" :
                PlanarSpeed > (walkSpeed + runSpeed) * 0.5f ? "Run" : "Walking";
            characterAnimation.ChangeAnim(gait, stopped ? 0.10f : 0.18f, fixedTime: true);
            return;
        }

        if (!canMove || cam == null || movementInput.sqrMagnitude < 0.001f)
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
    }

    public void run()
    {
        if (!canMove || !canRun || cam == null || (UsesProceduralAnimation && IsCrouching) ||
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
        bool sprintHeld = UsesProceduralAnimation && canMove && canRun &&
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
        else if (canMove && gamepad.rightStickButton.wasPressedThisFrame)
            gamepadCrouch = !gamepadCrouch;

        Keyboard keyboard = Keyboard.current;
        IsCrouching = gamepadCrouch || (keyboard != null && keyboard.leftCtrlKey.isPressed);
    }

    public void AddCameraOrbit(float degrees)
    {
        if (UsesProceduralAnimation && canMove && movementInput.sqrMagnitude < 0.001f)
            pendingOrbit += degrees;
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
        if (UsesProceduralAnimation)
        {
            MoveProcedurally();
            return;
        }

        if (!canMove || cam == null)
            return;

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
        float orbit = pendingOrbit;
        pendingOrbit = 0f;
        if (!canMove || cam == null)
        {
            planarVelocity = Vector3.zero;
            PlanarSpeed = 0f;
            SetPlanarVelocity(Vector3.zero);
            return;
        }

        Vector3 recoil = proceduralAnimation.RecoilVelocity;
        bool recoiling = recoil.sqrMagnitude > 0.001f;
        Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 direction = right * movementInput.x + forward * movementInput.y;
        bool moving = direction.sqrMagnitude > 0.001f;
        if (!moving || recoiling)
        {
            planarVelocity = Vector3.zero;
        }
        else
        {
            float rate = planarVelocity.sqrMagnitude < speed * speed ? acceleration : deceleration;
            planarVelocity = Vector3.MoveTowards(planarVelocity, direction * speed, rate * dt);
        }

        if (!recoiling && (moving || orbit != 0f))
        {
            Quaternion rotation = moving
                ? Quaternion.LookRotation(direction, Vector3.up)
                : Quaternion.AngleAxis(orbit, Vector3.up) * rigidBody.rotation;
            rigidBody.MoveRotation(Quaternion.RotateTowards(rigidBody.rotation, rotation, rotationSpeed * dt));
        }

        if (recoiling && rigidBody.SweepTest(recoil.normalized, out RaycastHit hit,
                recoil.magnitude * dt + 0.015f, QueryTriggerInteraction.Ignore))
        {
            recoil = recoil.normalized * Mathf.Max(0f, hit.distance - 0.015f) / dt;
        }

        PlanarSpeed = planarVelocity.magnitude;
        SetPlanarVelocity(planarVelocity + (recoiling ? recoil : Vector3.zero));
    }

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
