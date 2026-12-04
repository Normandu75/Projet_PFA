
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(110)]
public class S_Field_Of_View : MonoBehaviour
{
    public static S_Field_Of_View instance;

    [Header("Lampe torche")]
    [Min(0f)] public float viewRadius = 40f;

    [Range(0, 360)]
    public float viewAngle;

    public Transform viewDirection;
    public bool isActive = true;

    [SerializeField] private Transform viewOrigin;
    [SerializeField] private Light flashlightLight;
    [SerializeField, Range(0f, 179f), Tooltip("À 0, la lampe utilise l’angle du champ de vision.")]
    private float flashlightAngle;
    [SerializeField] private bool useDedicatedFlashlightInput;

    public Light Flashlight => flashlightLight;
    public Vector3 ViewOrigin => viewOrigin != null ? viewOrigin.position : transform.position;
    public float ViewAngle => viewOrigin != null && viewAngle > 0f ? Mathf.Clamp(viewAngle, 1f, 179f) : viewAngle;

    public Vector3 ViewDirection =>
        viewDirection != null
            ? viewDirection.forward
            : transform.forward;

    [Header("Détection")]
    public LayerMask targetMask;

    [Tooltip("Layers qui bloquent la lumière.")]
    public LayerMask obstacleMask;

    [SerializeField, Min(0.02f)]
    private float detectionInterval = 0.1f;

    public List<Transform> visibleTargets =
        new List<Transform>();

    private readonly HashSet<EnemyAI> _visibleEnemies =
        new HashSet<EnemyAI>();

    private Coroutine detectionRoutine;
    private Transform observer;

    private void Awake()
    {
        if (instance == null)
            instance = this;

        S_Robot_Controller robotController =
            GetComponentInParent<S_Robot_Controller>();

        S_Control_Ally allyController =
            GetComponentInParent<S_Control_Ally>();

        S_Procedural_Robot_Movement proceduralRobot =
            GetComponentInParent<S_Procedural_Robot_Movement>();
        Transform observerRoot = proceduralRobot != null ? proceduralRobot.transform : transform.root;
        observer = robotController != null ? robotController.transform
            : allyController != null ? allyController.transform : observerRoot;

        if (flashlightLight == null)
        {
            GameObject lightObject = GameObject.Find("FlashLight");
            if (lightObject != null)
                flashlightLight = lightObject.GetComponent<Light>();
        }
    }

    private void OnEnable()
    {
        detectionRoutine =
            StartCoroutine(FindTargetsWithDelay());
    }

    private void OnDisable()
    {
        if (detectionRoutine != null)
        {
            StopCoroutine(detectionRoutine);
            detectionRoutine = null;
        }

        ClearDetectedEnemies();

        if (instance == this)
            instance = null;
    }

    private void Start()
    {
        SetFlashlightActive(isActive);
    }

    private void Update()
    {
        if (!useDedicatedFlashlightInput)
            return;

        if ((Keyboard.current != null && Keyboard.current.lKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.dpad.up.wasPressedThisFrame))
        {
            SetFlashlightActive(!isActive);
        }
    }

    private void LateUpdate()
    {
        if (viewOrigin == null || flashlightLight == null || flashlightLight.type != LightType.Spot)
            return;

        Transform axis = viewDirection != null ? viewDirection : transform;
        flashlightLight.transform.SetPositionAndRotation(ViewOrigin, axis.rotation);

        float range = Mathf.Max(0.01f, viewRadius);
        float angle = flashlightAngle > 0f ? Mathf.Clamp(flashlightAngle, 1f, 179f) : ViewAngle;
        bool emitting = isActive && viewRadius > 0f && angle > 0f;
        if (flashlightLight.enabled != emitting)
            flashlightLight.enabled = emitting;
        if (!emitting)
            return;

        if (flashlightLight.range != range)
            flashlightLight.range = range;
        if (flashlightLight.spotAngle != angle)
            flashlightLight.spotAngle = angle;
    }

    private IEnumerator FindTargetsWithDelay()
    {
        while (true)
        {
            FindVisibleTargets();

            yield return new WaitForSeconds(
                detectionInterval
            );
        }
    }

    private void FindVisibleTargets()
    {
        if (!isActive || viewRadius <= 0f || ViewAngle <= 0f)
        {
            ClearDetectedEnemies();
            return;
        }

        visibleTargets.Clear();

        HashSet<EnemyAI> currentlyVisibleEnemies =
            new HashSet<EnemyAI>();

        Vector3 origin = ViewOrigin;
        Collider[] targetsInRange = Physics.OverlapSphere(origin, viewRadius, targetMask);

        float halfAngle = ViewAngle * 0.5f;
        Vector3 forward = ViewDirection;
        foreach (Collider target in targetsInRange)
        {
            Transform targetTransform = target.transform;

            Vector3 directionToTarget = targetTransform.position - origin;
            if (Vector3.Angle(forward, directionToTarget) >= halfAngle)
                continue;

            float distanceToTarget =
                directionToTarget.magnitude;

            if (distanceToTarget > 0f &&
                Physics.Raycast(
                    origin,
                    directionToTarget / distanceToTarget,
                    distanceToTarget,
                    obstacleMask))
            {
                continue;
            }

            if (!visibleTargets.Contains(targetTransform))
                visibleTargets.Add(targetTransform);

            EnemyAI enemy =
                targetTransform.GetComponentInParent<EnemyAI>();

            if (enemy != null)
                currentlyVisibleEnemies.Add(enemy);
        }

        foreach (EnemyAI enemy in currentlyVisibleEnemies)
        {
            if (enemy != null &&
                !_visibleEnemies.Contains(enemy))
            {
                enemy.SetObservedBy(observer, true);
            }
        }

        foreach (EnemyAI enemy in _visibleEnemies)
        {
            if (enemy != null &&
                !currentlyVisibleEnemies.Contains(enemy))
            {
                enemy.SetObservedBy(observer, false);
            }
        }

        _visibleEnemies.Clear();
        _visibleEnemies.UnionWith(currentlyVisibleEnemies);
    }

    private void ClearDetectedEnemies()
    {
        foreach (EnemyAI enemy in _visibleEnemies)
        {
            if (enemy != null)
                enemy.SetObservedBy(observer, false);
        }

        _visibleEnemies.Clear();
        visibleTargets.Clear();
    }

    private void SetFlashlightActive(bool active)
    {
        isActive = active;

        if (flashlightLight != null)
            flashlightLight.enabled = isActive;

        if (!isActive)
            ClearDetectedEnemies();
    }

    public void TriggerFlashLight()
    {
        if (useDedicatedFlashlightInput || Gamepad.current == null)
            return;

        if (Gamepad.current.rightStickButton.wasPressedThisFrame)
        {
            SetFlashlightActive(!isActive);
        }
    }
}
