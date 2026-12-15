using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Cinemachine;
using UnityEngine.UI;

public class S_Camera_Controller : MonoBehaviour
{
    private const float OrbitStepDegrees = 45f;

    public static S_Camera_Controller instance;

    [Header("Player")]
    public Transform player;
    private GrenadeThrow playerGrenade;

    [Header("Camera")]
    public Transform cam;
    public Transform robotCam;
    [SerializeField] private Transform robotTarget;
    [SerializeField] private Canvas robotEnergyCanvasPrefab;
    private Slider healthBarSlider;
    private GameObject inventoryUI;

    [Header("Parameters")]
    public float distance;
    public float height;
    [SerializeField, Min(0.01f)] private float orbitStepDuration = 0.25f;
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
    private int pendingOrbitSteps;
    private float orbitStepStart;
    private float orbitStepTarget;
    private float orbitStepElapsed;
    private bool orbitStepInProgress;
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
    private bool quickSlotWasActive;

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

        playerGrenade = player.GetComponent<GrenadeThrow>();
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
        if (cameraOffset.sqrMagnitude < 0.0001f)
            cameraOffset = -cam.forward * Mathf.Max(1f, normalZoom);

        distance = new Vector3(
            cameraOffset.x,
            0f,
            cameraOffset.z
        ).magnitude;

        height = cameraOffset.y;

        ApplyOrbitRotation();
        if (robotFollower != null)
        {
            robotFollower.Configure(player, FindChildTransformIncludingInactive(player, "Robot_Pos"), cam);
            robotFollower.ConfigureEnergyBars(healthBarSlider, robotEnergyCanvasPrefab);
        }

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

    public bool TutorialActive { get; set; }
    public bool CanStartTutorial => isActiveAndEnabled && !robotMode &&
        !cameraSwitchInProgress && !TutorialActive && positionComposer != null;
    public CinemachinePositionComposer TutorialComposer => positionComposer;
    public float NormalTutorialReturnDistance => normalZoom;

    public void ResumeGameplayZoom(float distanceAtRelease)
    {
        currentZoom = distanceAtRelease;
        zoomVelocity = 0f;
    }

    private void Update()
    {
        if (TutorialActive) return;

        SwitchCamera();

        if (robotMode && robotFollower != null && cameraSwitchRoutine == null)
        {
            robotFollower.DrainBattery(Time.deltaTime);
            if (robotFollower.BatteryEmpty)
            {
                robotFollower.StopForPickup();
                RequestCameraSwitch(false);
            }
        }

        if (robotMode && (robotFollower == null || !robotFollower.BatteryEmpty))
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
        else if (!robotMode)
        {
            CameraRotation();
            if (Gamepad.current != null)
                AimRobotFollower(Gamepad.current.rightStick.ReadValue());
            CameraZoom();
        }
    }

    public void CameraRotation()
    {
        if (TutorialActive) return;
        if (cam == null || player == null || robotMode)
            return;

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null)
        {
            if (gamepad.rightShoulder.wasPressedThisFrame)
                pendingOrbitSteps++;
            if (gamepad.leftShoulder.wasPressedThisFrame)
                pendingOrbitSteps--;
        }

        if (!orbitStepInProgress)
        {
            if (pendingOrbitSteps == 0)
                return;

            int direction = pendingOrbitSteps > 0 ? 1 : -1;
            pendingOrbitSteps -= direction;
            orbitStepStart = orbitAngle;
            orbitStepTarget = orbitStepStart + direction * OrbitStepDegrees;
            orbitStepElapsed = 0f;
            orbitStepInProgress = true;
        }

        orbitStepElapsed += Time.deltaTime;
        float progress = Mathf.Clamp01(orbitStepElapsed / Mathf.Max(0.01f, orbitStepDuration));
        orbitAngle = Mathf.SmoothStep(orbitStepStart, orbitStepTarget, progress);
        if (progress >= 1f)
        {
            orbitAngle = Mathf.Repeat(orbitStepTarget, 360f);
            orbitStepInProgress = false;
        }

        ApplyOrbitRotation();
    }

    private void ApplyOrbitRotation()
    {
        // Position Composer fait tourner la position autour de la cible avec cette orientation.
        Vector3 offset = Quaternion.AngleAxis(orbitAngle, Vector3.up) * cameraOffset;
        cam.rotation = Quaternion.LookRotation(-offset, Vector3.up);
    }

    private void AimRobotFollower(Vector2 input)
    {
        if (robotFollower == null || robotFollower.IsWaiting || cam == null)
            return;

        S_Character_Controller controller = S_Character_Controller.instance;
        float deadzone = controller != null ? controller.gamepadDeadzone : 0.2f;
        if (input.sqrMagnitude <= deadzone * deadzone)
            return;

        // La caméra rendue peut encore mélanger les deux vues pendant le fondu.
        Vector3 forward = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
        Vector3 direction = right * input.x + forward * input.y;
        if (direction.sqrMagnitude > 0.001f)
            robotFollower.SetFollowYaw(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
    }

    private void CameraZoom()
    {
        if (positionComposer == null)
            return;

        // LT sert à la grenade lorsqu'elle est équipée.
        bool grenadeEquipped = playerGrenade != null && playerGrenade.isActiveAndEnabled &&
            playerGrenade.HasGrenadeEquipped;
        bool zoomGamepad = Gamepad.current != null
            && !grenadeEquipped && Gamepad.current.leftTrigger.ReadValue() > 0.1f;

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
        if (TutorialActive) return;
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
            if (cameraSwitchRoutine != null || (PlayerStealth.Instance != null && PlayerStealth.Instance.IsTransitioning))
                return;

            if (!CanSwitchCamera())
                return;

            RequestCameraSwitch(!robotMode);
        }
    }

    private void RequestCameraSwitch(bool useRobotCamera)
    {
        Transform ventExit = !useRobotCamera && robotFollower != null && robotFollower.RequiresPickup
            ? robotFollower.FindVentExit()
            : null;
        if (image == null)
            ApplyCameraMode(useRobotCamera, ventExit);
        else
        {
            cameraSwitchInProgress = true;
            UpdateCharacterMovementAvailability();
            cameraSwitchRoutine = StartCoroutine(SwitchCameraWithFade(useRobotCamera, ventExit));
        }
    }

    private IEnumerator SwitchCameraWithFade(bool useRobotCamera, Transform ventExit)
    {
        quickSlotWasActive = Quick != null && Quick.activeSelf;
        if (Quick != null)
            Quick.SetActive(false);

        yield return FadeScreen(1f, cameraFadeDuration);

        if (CanSwitchCamera())
        {
            ApplyCameraMode(useRobotCamera, ventExit);
            // Laisse Cinemachine afficher la nouvelle caméra sous l'écran noir.
            yield return null;
            while (cameraBrain != null && cameraBrain.isActiveAndEnabled && cameraBrain.IsBlending)
                yield return null;
        }

        yield return FadeScreen(0f, cameraFadeDuration);
        FinishCameraSwitch();
    }

    private void OnDisable()
    {
        if (cameraSwitchRoutine == null)
            return;

        StopCoroutine(cameraSwitchRoutine);
        if (image != null)
        {
            Color screenColor = image.color;
            screenColor.a = 0f;
            image.color = screenColor;
        }

        FinishCameraSwitch();
    }

    private void FinishCameraSwitch()
    {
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

    private void ApplyCameraMode(bool useRobotCamera, Transform ventExit)
    {
        if (robotController != null)
        {
            robotController.SetRobotMode(useRobotCamera);
        }
        else if (robotFollower == null)
        {
            if (robotRigidbody != null)
                robotRigidbody.isKinematic = !useRobotCamera;

            if (robotCollider != null)
                robotCollider.isTrigger = !useRobotCamera;
        }

        SetCameraMode(useRobotCamera, ventExit);
    }

    public bool UsesRobotPickup => robotFollower != null && robotFollower.RequiresPickup;

    public bool TryRechargeRobot(int percentage) =>
        !robotMode && !cameraSwitchInProgress && robotFollower != null &&
        robotFollower.TryRecharge(percentage);

    private bool CanSwitchCamera()
    {
        if (robotFollower != null && robotFollower.RequiresPickup)
            return robotMode || !robotFollower.BatteryEmpty;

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

    private void SetCameraMode(bool useRobotCamera, Transform ventExit = null)
    {
        bool returningToPlayer = robotMode && !useRobotCamera;
        robotMode = useRobotCamera;

        if (robotFollower != null)
        {
            if (returningToPlayer && robotFollower.RequiresPickup)
                robotFollower.WaitForPickup(ventExit);
            else if (robotMode && robotFollower.IsWaiting)
                robotFollower.ResumeRobotControl();
            else
                robotFollower.SetFollowing(!robotMode);
            if (returningToPlayer && robotCameraController != null)
                robotCameraController.RestoreFollowOrientation();
        }

        if (cam != null)
            cam.gameObject.SetActive(!robotMode);

        if (robotCam != null)
            robotCam.gameObject.SetActive(robotMode);

        if (healthBarSlider != null)
            healthBarSlider.gameObject.SetActive(
                !robotMode || (robotFollower != null && robotFollower.HasScreenEnergyBar));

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

        if (robotFollower == null)
            AlignRobotWithPlayer();
        else if (robotMode && robotCameraController != null)
            robotCameraController.AlignWithHeading(robotFollower.FollowHeading);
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

        Quaternion playerHeading =
            Quaternion.LookRotation(direction.normalized, Vector3.up);

        Quaternion robotRotation =
        playerHeading * S_Robot_Follow_Player.FollowRotation;

        robotTarget.rotation = robotRotation;

        if (robotRigidbody != null)
            robotRigidbody.rotation = robotRotation;
            
        if (robotCameraController != null)
            robotCameraController.AlignWithHeading(direction);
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
