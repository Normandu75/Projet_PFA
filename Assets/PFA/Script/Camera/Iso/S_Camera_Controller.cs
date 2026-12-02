
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Cinemachine;
using UnityEngine.UI;

public class S_Camera_Controller : MonoBehaviour
{
    public static S_Camera_Controller instance;

    [Header("Player")]
    public Transform player;

    [Header("Camera")]
    public Transform cam;
    public Transform robotCam;
    [SerializeField] private Transform robotTarget;
    private Slider healthBarSlider;
    private GameObject inventoryUI;

    [Header("Parameters")]
    public float distance;
    public float height;
    public float rotationSpeed = 90f;
    public float orbitAngle;
    public bool robotMode;
    public GameObject Quick;

    [Header("Camera Switch")]
    [SerializeField, Range(0f, 180f)] private float maxSurfaceNormalAngle = 20f;
    [SerializeField, Min(0.1f)] private float surfaceCheckDistance = 3f;
    [SerializeField] Image image;
    [SerializeField, Min(0.01f)] private float cameraFadeDuration = 0.25f;

    [Header("Camera Smoothing")]
    [SerializeField] private Vector3 cameraDamping =
        new Vector3(0.35f, 0.45f, 0.35f);

    [Header("Camera Zoom")]
    [SerializeField] private float targetZoom = 4f;
    [SerializeField] private float zoomSmoothTime = 0.2f;

    private float normalZoom;
    private float currentZoom;
    private float zoomVelocity;

    private Vector3 cameraOffset;
    private CinemachinePositionComposer positionComposer;
    private CinemachineBrain cameraBrain;

    private Rigidbody robotRigidbody;
    private Collider robotCollider;
    private S_Robot_Controller robotController;
    private S_CamController_Robot robotCameraController;
    private S_Robot_Follow_Player robotFollower;
    private S_Procedural_Robot_Movement robotMovement;
    private int surfaceLayerMask;
    private Coroutine cameraSwitchRoutine;
    private bool cameraSwitchInProgress;

    public bool IsProceduralRobotMode => robotTarget != null
        && (robotTarget.GetComponent<S_Procedural_Animation>() != null
            || robotTarget.GetComponent<S_Procedural_Robot_Movement>() != null);

    public Transform RobotMovementReference => robotCameraController != null
        ? robotCameraController.orientation
        : null;

    public float RobotCameraYaw => robotCameraController != null
        ? robotCameraController.Yaw
        : 0f;

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
        }
        else if (instance != this)
        {
            Destroy(gameObject);
            return;
        }

        // Recherche du personnage et de la caméra
        player = FindTransformIncludingInactive("Character_Iso");
        cam = FindTransformIncludingInactive("Follow Camera");
        surfaceLayerMask = LayerMask.GetMask("Ground", "Wall");

        if (player == null || cam == null)
        {
            Debug.LogError(
                "S_Camera_Controller : Character_Iso ou Follow Camera introuvable."
            );
            enabled = false;
            return;
        }

        BlackScreen();

        Camera mainCamera = Camera.main;
        if (mainCamera != null)
            cameraBrain = mainCamera.GetComponent<CinemachineBrain>();

        if (cameraBrain == null)
        {
            CinemachineBrain[] brains =
                FindObjectsByType<CinemachineBrain>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None
                );
            if (brains.Length > 0)
                cameraBrain = brains[0];
        }

        S_HealthBar healthBar = player.GetComponent<S_HealthBar>();
        if (healthBar != null)
            healthBarSlider = healthBar.healthBarSlider;

        Transform inventoryTransform =
            FindTransformIncludingInactive("UI_Inventory");
        if (inventoryTransform != null)
            inventoryUI = inventoryTransform.gameObject;

        // Recherche du Cinemachine Position Composer
        positionComposer =
            cam.GetComponent<CinemachinePositionComposer>();

        if (positionComposer == null)
        {
            positionComposer =
                cam.GetComponentInChildren<CinemachinePositionComposer>(true);
        }

        if (positionComposer != null)
        {
            Debug.Log("Cinemachine Position Composer trouvé !");

            // Camera Smoothing
            positionComposer.Damping = cameraDamping;

            // Distance initiale
            normalZoom = positionComposer.CameraDistance;
            currentZoom = normalZoom;
        }
        else
        {
            Debug.LogWarning(
                "Cinemachine Position Composer introuvable sur Follow Camera."
            );
        }

        // Recherche du robot
        if (robotTarget == null)
        {
            robotTarget =
                FindTransformIncludingInactive("Robot_Procedural");
        }

        if (robotTarget != null)
        {
            robotRigidbody = robotTarget.GetComponent<Rigidbody>();
            robotCollider = robotTarget.GetComponent<Collider>();
            robotController = robotTarget.GetComponent<S_Robot_Controller>();
            robotMovement = robotTarget.GetComponent<S_Procedural_Robot_Movement>();

            robotCameraController =
                robotTarget.GetComponentInChildren<S_CamController_Robot>(true);

            if (robotTarget.GetComponent<S_Procedural_Robot_Movement>() != null)
            {
                robotFollower =
                    robotTarget.GetComponent<S_Robot_Follow_Player>();

                if (robotFollower == null)
                {
                    robotFollower =
                        robotTarget.gameObject.AddComponent<S_Robot_Follow_Player>();
                }

                robotFollower.Configure(
                    player,
                    FindChildTransformIncludingInactive(player, "Robot_Pos")
                );
            }
        }

        if (robotCam == null)
        {
            robotCam =
                FindChildTransformIncludingInactive(
                    robotTarget,
                    "Camera_Robot_Ally"
                )
                ?? FindTransformIncludingInactive("Camera_Robot_Ally");
        }

        if (robotCameraController != null)
            robotCameraController.ConfigureCamera(robotCam);

        cameraOffset = cam.position - player.position;

        distance = new Vector3(
            cameraOffset.x,
            0f,
            cameraOffset.z
        ).magnitude;

        height = cameraOffset.y;

        SetCameraMode(false);
    }

    void Start()
    {
        if (Quick == null)
        {
            Transform quickSlot = FindTransformIncludingInactive("Quick Slot");
            if (quickSlot != null)
                Quick = quickSlot.gameObject;
        }
    }

    private void Update()
    {
        SwitchCamera();

        if (robotMode)
        {
            if (robotCameraController != null)
            {
                Vector2 gamepadLook = Gamepad.current != null
                    ? Gamepad.current.rightStick.ReadValue()
                    : Vector2.zero;

                Vector2 mouseLook = Mouse.current != null
                    ? Mouse.current.delta.ReadValue()
                    : Vector2.zero;

                robotCameraController.SetLookInput(
                    gamepadLook,
                    mouseLook
                );

                robotCameraController.MoveCamera();
            }
        }
        else
        {
            CameraRotation();
            CameraZoom();
        }
    }

    public void CameraRotation()
    {
        if (cam == null || player == null)
            return;

        float cameraRotation = 0f;

        // Rotation clavier Q / E
        if (Keyboard.current != null)
        {
            if (Keyboard.current.eKey.isPressed)
                cameraRotation = 1f;
            else if (Keyboard.current.qKey.isPressed)
                cameraRotation = -1f;
        }

        // Rotation manette LB / RB
        if (Gamepad.current != null)
        {
            if (Gamepad.current.rightShoulder.isPressed)
                cameraRotation = 1f;
            else if (Gamepad.current.leftShoulder.isPressed)
                cameraRotation = -1f;

            if (robotFollower != null)
            {
                S_Character_Controller characterController =
                    S_Character_Controller.instance;
                float gamepadDeadzone =
                    characterController != null
                        ? characterController.gamepadDeadzone
                        : 0.2f;
                Vector2 robotAimInput = Gamepad.current.rightStick.ReadValue();

                if (robotAimInput.sqrMagnitude > gamepadDeadzone * gamepadDeadzone)
                {
                    Transform movementCamera =
                        characterController != null && characterController.cam != null
                            ? characterController.cam.transform
                            : Camera.main != null
                                ? Camera.main.transform
                                : cam;

                    Vector3 cameraForward = movementCamera.forward;
                    Vector3 cameraRight = movementCamera.right;
                    cameraForward.y = 0f;
                    cameraRight.y = 0f;
                    cameraForward.Normalize();
                    cameraRight.Normalize();

                    Vector3 robotDirection =
                        cameraRight * robotAimInput.x +
                        cameraForward * robotAimInput.y;

                    if (robotDirection.sqrMagnitude > 0.001f)
                    {
                        float targetYaw =
                            Mathf.Atan2(robotDirection.x, robotDirection.z)
                            * Mathf.Rad2Deg;

                        robotFollower.SetFollowYaw(targetYaw);
                    }
                }
            }
        }

        float cameraRotationDelta =
            cameraRotation * rotationSpeed * Time.deltaTime;

        orbitAngle += cameraRotationDelta;
        if (S_Character_Controller.instance != null)
            S_Character_Controller.instance.AddCameraOrbit(cameraRotationDelta);

        // Rotation autour du personnage
        Quaternion orbitRotation =
            Quaternion.Euler(0f, orbitAngle, 0f);

        Vector3 rotatedOffset =
            orbitRotation * cameraOffset;

        // Avec Position Composer, on modifie
        // l'orientation de la caméra virtuelle.
        // Cinemachine gère ensuite son suivi.
        cam.rotation = Quaternion.LookRotation(
            -rotatedOffset.normalized,
            Vector3.up
        );
    }

    private void CameraZoom()
    {
        if (positionComposer == null)
            return;

        // Zoom LT manette
        bool zoomGamepad = Gamepad.current != null
            && Gamepad.current.leftTrigger.ReadValue() > 0.1f;

        // Zoom Z clavier
        bool zoomKeyboard = Keyboard.current != null
            && Keyboard.current.zKey.isPressed;

        bool isZooming = zoomGamepad || zoomKeyboard;

        float desiredZoom = isZooming
            ? targetZoom
            : normalZoom;

        desiredZoom = Mathf.Max(0.1f, desiredZoom);

        // Zoom progressif
        currentZoom = Mathf.SmoothDamp(
            currentZoom,
            desiredZoom,
            ref zoomVelocity,
            Mathf.Max(0.01f, zoomSmoothTime)
        );

        positionComposer.CameraDistance = currentZoom;
    }

    public void SwitchCamera()
    {
        bool switchRequested =
            Keyboard.current != null
            && Keyboard.current.iKey.wasPressedThisFrame;

        if (Gamepad.current != null)
        {
            switchRequested |=
                Gamepad.current.dpad.down.wasPressedThisFrame;
        }

        if (switchRequested)
        {
            if (cameraSwitchRoutine != null)
                return;

            if (!CanSwitchCamera())
                return;

            bool useRobotCamera = !robotMode;
            if (image == null)
                ApplyCameraMode(useRobotCamera);
            else
            {
                cameraSwitchInProgress = true;
                UpdateCharacterMovementAvailability();
                cameraSwitchRoutine =
                    StartCoroutine(SwitchCameraWithFade(useRobotCamera));
            }
        }
    }

    private IEnumerator SwitchCameraWithFade(bool useRobotCamera)
    {
        bool quickSlotWasActive = Quick != null && Quick.activeSelf;
        if (Quick != null)
            Quick.SetActive(false);

        ApplyCameraMode(useRobotCamera);
        yield return FadeScreen(1f, cameraFadeDuration);

        while (cameraBrain != null && cameraBrain.IsBlending)
            yield return null;

        yield return FadeScreen(0f, cameraFadeDuration);

        if (Quick != null)
            Quick.SetActive(quickSlotWasActive);

        cameraSwitchInProgress = false;
        UpdateCharacterMovementAvailability();
        cameraSwitchRoutine = null;
    }

    private IEnumerator FadeScreen(float targetAlpha, float duration)
    {
        Color screenColor = image.color;
        float startAlpha = screenColor.a;
        float elapsed = 0f;
        duration = Mathf.Max(0.01f, duration);

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            screenColor.a = Mathf.Lerp(startAlpha, targetAlpha, elapsed / duration);
            image.color = screenColor;
            yield return null;
        }

        screenColor.a = targetAlpha;
        image.color = screenColor;
    }

    private void ApplyCameraMode(bool useRobotCamera)
    {
        if (robotController != null)
        {
            robotController.SetRobotMode(useRobotCamera);
        }
        else
        {
            if (robotRigidbody != null)
                robotRigidbody.isKinematic = !useRobotCamera;

            if (robotCollider != null)
                robotCollider.isTrigger = !useRobotCamera;
        }

        SetCameraMode(useRobotCamera);
    }

    private bool CanSwitchCamera()
    {
        if (robotMovement == null || player == null)
            return true;

        Vector3 playerSurfaceNormal = Vector3.up;
        Vector3 rayOrigin = player.position + Vector3.up * 0.25f;
        if (surfaceLayerMask != 0
            && Physics.Raycast(
                rayOrigin,
                Vector3.down,
                out RaycastHit hit,
                surfaceCheckDistance,
                surfaceLayerMask,
                QueryTriggerInteraction.Ignore))
        {
            playerSurfaceNormal = hit.normal;
        }

        float angle = Vector3.Angle(
            playerSurfaceNormal,
            robotMovement.SurfaceNormal);
        if (angle <= maxSurfaceNormalAngle)
            return true;

        Debug.Log(
            $"Changement de caméra impossible : le robot et le personnage sont sur des surfaces différentes ({angle:F0}°).",
            this);
        return false;
    }

    private void SetCameraMode(bool useRobotCamera)
    {
        robotMode = useRobotCamera;

        if (robotFollower != null)
            robotFollower.SetFollowing(!robotMode);

        if (cam != null)
            cam.gameObject.SetActive(!robotMode);

        if (robotCam != null)
            robotCam.gameObject.SetActive(robotMode);

        if (healthBarSlider != null)
            healthBarSlider.gameObject.SetActive(!robotMode);

        if (inventoryUI != null)
            inventoryUI.SetActive(!robotMode);

        if (S_Character_Controller.instance != null)
        {
            UpdateCharacterMovementAvailability();

            if (robotMode)
                S_Character_Controller.instance.pickedUp = false;
        }

        if (robotController != null)
            robotController.SetRobotMode(robotMode);

        AlignRobotWithPlayer();
    }

    private void UpdateCharacterMovementAvailability()
    {
        if (S_Character_Controller.instance != null)
        {
            S_Character_Controller.instance.canMove =
                !robotMode && !cameraSwitchInProgress;
        }
    }

    private Transform FindTransformIncludingInactive(string objectName)
    {
        Transform[] transforms =
            FindObjectsByType<Transform>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        foreach (Transform candidate in transforms)
        {
            if (candidate.name == objectName)
                return candidate;
        }

        return null;
    }

    private Transform FindChildTransformIncludingInactive(
        Transform root,
        string objectName
    )
    {
        if (root == null)
            return null;

        foreach (
            Transform candidate in
            root.GetComponentsInChildren<Transform>(true)
        )
        {
            if (candidate.name == objectName)
                return candidate;
        }

        return null;
    }

    public bool IsRobotCameraController(
        S_CamController_Robot candidate
    )
    {
        return candidate != null
            && robotTarget != null
            && candidate.transform.IsChildOf(robotTarget);
    }

    public void RemoveMouseCursor()
    {
        Cursor.visible = false;
    }
    private void AlignRobotWithPlayer()
    {
        if (player == null || robotTarget == null)
            return;

        Vector3 direction =
            Vector3.ProjectOnPlane(player.forward, Vector3.up);

        if (direction.sqrMagnitude < 0.0001f)
            return;

        if (robotFollower != null)
            robotFollower.SetFollowYaw(
                Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg
            );

        Quaternion playerHeading =
            Quaternion.LookRotation(direction.normalized, Vector3.up);

        Quaternion robotRotation =
        playerHeading * S_Robot_Follow_Player.FollowRotation;

        robotTarget.rotation = robotRotation;

        if (robotRigidbody != null)
            robotRigidbody.rotation = robotRotation;
            
        if (robotCameraController != null)
            robotCameraController.AlignWithPlayer(player);
    }

    private void BlackScreen()
    {
        if (image == null)
        {
            Transform blackScreen =
                FindTransformIncludingInactive("Black_Screen");
            if (blackScreen != null)
                image = blackScreen.GetComponent<Image>();
        }

        if (image == null)
        {
            Debug.LogWarning(
                "S_Camera_Controller : Image Black_Screen introuvable, le changement de caméra sera instantané.",
                this
            );
            return;
        }

        image.gameObject.SetActive(true);
        image.raycastTarget = false;

        Color screenColor = image.color;
        screenColor.a = 0f;
        image.color = screenColor;
    }
}
