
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
    public float BeamAngle => viewOrigin != null && flashlightAngle > 0f
        ? Mathf.Clamp(flashlightAngle, 1f, 179f) : ViewAngle;
    public bool IsEmitting => isActiveAndEnabled && isActive && !flashlightSuppressed && viewRadius > 0f && BeamAngle > 0f &&
        (flashlightLight == null || (flashlightLight.isActiveAndEnabled && flashlightLight.intensity > 0f));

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

    private readonly HashSet<EnemyAI> _visibleEnemies = new HashSet<EnemyAI>();
    private readonly HashSet<EnemyAI> _illuminatedEnemies = new HashSet<EnemyAI>();
    private readonly HashSet<Object> flashlightToggleBlockers = new HashSet<Object>();

    private Coroutine detectionRoutine;
    private bool IsFlashlightToggleBlocked =>
        flashlightToggleBlockers.Count > 0 ||
        (S_Character_Controller.instance != null &&
         S_Character_Controller.instance.BlocksFlashlightToggle);

    private void Awake()
    {
        if (flashlightLight == null)
        {
            GameObject lightObject = GameObject.Find("FlashLight");
            if (lightObject != null)
                flashlightLight = lightObject.GetComponent<Light>();
        }
    }

    private void OnEnable()
    {
        if (instance == null)
            instance = this;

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
        if (!useDedicatedFlashlightInput || flashlightSuppressed || IsFlashlightToggleBlocked)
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
        float angle = BeamAngle;
        bool emitting = isActive && !flashlightSuppressed && viewRadius > 0f && angle > 0f;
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
        if (!IsEmitting)
        {
            ClearDetectedEnemies();
            return;
        }

        visibleTargets.Clear();

        _illuminatedEnemies.Clear();
        Vector3 origin = ViewOrigin;
        // Le détecteur du prefab Enemy est un collider trigger.
        Collider[] targetsInRange = Physics.OverlapSphere(origin, viewRadius, targetMask, QueryTriggerInteraction.Collide);
        float coneDot = Mathf.Cos(BeamAngle * 0.5f * Mathf.Deg2Rad);
        foreach (Collider target in targetsInRange)
        {
            if (!IsTargetLit(target, origin, coneDot))
                continue;

            if (!visibleTargets.Contains(target.transform))
                visibleTargets.Add(target.transform);

            EnemyAI enemy = target.GetComponentInParent<EnemyAI>();
            if (enemy != null)
                _illuminatedEnemies.Add(enemy);
        }

        foreach (EnemyAI enemy in _illuminatedEnemies)
        {
            if (!_visibleEnemies.Contains(enemy))
                enemy.SetObservedBy(this, true);
        }

        foreach (EnemyAI enemy in _visibleEnemies)
        {
            if (enemy != null && !_illuminatedEnemies.Contains(enemy))
                enemy.SetObservedBy(this, false);
        }

        _visibleEnemies.Clear();
        _visibleEnemies.UnionWith(_illuminatedEnemies);
    }

    internal bool IsIlluminating(EnemyAI enemy, Collider[] targets)
    {
        if (!IsEmitting || !_visibleEnemies.Contains(enemy))
            return false;

        Vector3 origin = ViewOrigin;
        float coneDot = Mathf.Cos(BeamAngle * 0.5f * Mathf.Deg2Rad);
        foreach (Collider target in targets)
        {
            if (IsTargetLit(target, origin, coneDot))
                return true;
        }
        return false;
    }

    private bool IsTargetLit(Collider target, Vector3 origin, float coneDot)
    {
        if (target == null || !target.enabled || !target.gameObject.activeInHierarchy ||
            (targetMask.value & (1 << target.gameObject.layer)) == 0)
            return false;

        Bounds bounds = target.bounds;
        return IsPointLit(bounds.center, origin, coneDot) ||
            IsPointLit(bounds.center + Vector3.up * (bounds.extents.y * 0.75f), origin, coneDot);
    }

    private bool IsPointLit(Vector3 point, Vector3 origin, float coneDot)
    {
        Vector3 offset = point - origin;
        float distance = offset.magnitude;
        if (distance > viewRadius)
            return false;
        if (distance < 0.001f)
            return true;

        Vector3 direction = offset / distance;
        return Vector3.Dot(ViewDirection, direction) >= coneDot &&
            !S_Physics_Extension.IsSightBlocked(origin, point, obstacleMask);
    }

    private void ClearDetectedEnemies()
    {
        foreach (EnemyAI enemy in _visibleEnemies)
        {
            if (enemy != null)
                enemy.SetObservedBy(this, false);
        }

        _visibleEnemies.Clear();
        visibleTargets.Clear();
    }

    public Light WaitingLight { get; set; }
    private bool flashlightSuppressed;

    public void SetFlashlightSuppressed(bool suppressed)
    {
        flashlightSuppressed = suppressed;
        SetFlashlightActive(isActive);
    }

    public void SetFlashlightToggleBlocked(Object blocker, bool blocked)
    {
        if (blocker == null)
            return;

        if (blocked)
            flashlightToggleBlockers.Add(blocker);
        else
            flashlightToggleBlockers.Remove(blocker);
    }

    private void SetFlashlightActive(bool active)
    {
        isActive = active;

        if (flashlightLight != null)
            flashlightLight.enabled = isActive && !flashlightSuppressed;

        if (!isActive || flashlightSuppressed)
            ClearDetectedEnemies();
    }

    public void TriggerFlashLight()
    {
        if (!isActiveAndEnabled || flashlightSuppressed || IsFlashlightToggleBlocked ||
            useDedicatedFlashlightInput || Gamepad.current == null)
            return;

        if (Gamepad.current.rightStickButton.wasPressedThisFrame)
        {
            SetFlashlightActive(!isActive);
        }
    }
}
