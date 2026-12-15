using UnityEngine;
using UnityEngine.InputSystem;

public class GrenadeThrow : MonoBehaviour
{
    [Header("Grenade")]
    [SerializeField] private GameObject grenadePrefab;
    [SerializeField] private Transform throwPoint;

    [Header("Throw Force")]
    [SerializeField] private float minThrowForce = 4f;
    [SerializeField] private float maxThrowForce = 18f;
    [Tooltip("Vitesse à laquelle la force augmente quand LT est maintenu.")]
    [SerializeField] private float chargeSpeed = 8f;
    [Tooltip("Vitesse à laquelle la force redescend quand la visée est relâchée sans lancer.")]
    [SerializeField] private float dischargeSpeed = 12f;

    [Header("Trajectory")]
    [SerializeField] private LineRenderer lineRenderer;
    [SerializeField] private int trajectoryPoints = 30;
    [SerializeField] private float timeBetweenPoints = 0.08f;

    [Header("Input")]
    [SerializeField, Range(0f, 1f)] private float triggerDeadzone = 0.2f;

    private S_Character_Controller character;
    private Gamepad previousGamepad;
    private bool wasTriggerHeld;
    private bool throwOnTriggerRelease;
    private float currentThrowForce;
    private bool isAiming;
    private InventoryItem chargedItem;
    private int chargedSlot = -1;

    public bool IsAiming => isActiveAndEnabled && isAiming;
    public Vector3 AimDirection => throwPoint != null ? throwPoint.forward : transform.forward;
    internal bool HasGrenadeEquipped => GetEquippedGrenade(InventoryManager.Instance) != null;

    private void Awake()
    {
        character = GetComponent<S_Character_Controller>();
        ResetThrow();
    }

    private void Update()
    {
        Gamepad gamepad = Gamepad.current;
        bool sameGamepad = gamepad != null && gamepad == previousGamepad;
        bool triggerHeld = gamepad != null && gamepad.leftTrigger.ReadValue() > triggerDeadzone;
        bool triggerPressed = triggerHeld && (!sameGamepad || !wasTriggerHeld);
        bool triggerReleased = sameGamepad && wasTriggerHeld && !triggerHeld;
        previousGamepad = gamepad;
        wasTriggerHeld = triggerHeld;

        InventoryManager inventory = InventoryManager.Instance;
        InventoryItem item = GetEquippedGrenade(inventory);
        if (item == null || !CanAim())
        {
            ResetThrow();
            return;
        }

        int slotIndex = inventory.QuickSlotIndex;
        if (item != chargedItem || slotIndex != chargedSlot)
        {
            ResetThrow();
            chargedItem = item;
            chargedSlot = slotIndex;
        }

        if (triggerPressed)
            throwOnTriggerRelease = true;
        bool releaseThrow = triggerReleased && throwOnTriggerRelease && isAiming;
        if (!triggerHeld)
            throwOnTriggerRelease = false;

        Keyboard keyboard = Keyboard.current;
        bool aimHeld = triggerHeld || (keyboard != null && keyboard.hKey.isPressed);
        bool throwPressed = (gamepad != null && gamepad.rightTrigger.wasPressedThisFrame) ||
            (keyboard != null && keyboard.jKey.wasPressedThisFrame);

        if (aimHeld)
            currentThrowForce = Mathf.MoveTowards(currentThrowForce, maxThrowForce, chargeSpeed * Time.deltaTime);

        if ((releaseThrow || (aimHeld && throwPressed)) && TryThrowGrenade(inventory, slotIndex, item))
        {
            // Si RT a déjà lancé la grenade, relâcher LT ne consomme pas la suivante.
            ResetThrow();
            return;
        }

        isAiming = aimHeld;
        if (!aimHeld)
            currentThrowForce = Mathf.MoveTowards(currentThrowForce, minThrowForce, dischargeSpeed * Time.deltaTime);
    }

    private bool CanAim()
    {
        S_Camera_Controller cameraController = S_Camera_Controller.instance;
        return (character == null || character.AllowsMovement) &&
            (cameraController == null || !cameraController.robotMode) &&
            (PlayerStealth.Instance == null || !PlayerStealth.Instance.ControlsLocked);
    }

    private static InventoryItem GetEquippedGrenade(InventoryManager inventory)
    {
        if (inventory == null || inventory.GetQuickItemAmount() <= 0)
            return null;

        InventoryItem item = inventory.GetQuickItem();
        return item != null && item.itemType == InventoryItemType.Grenade ? item : null;
    }

    private void LateUpdate()
    {
        if (lineRenderer == null)
            return;

        lineRenderer.enabled = isAiming && throwPoint != null;
        if (!lineRenderer.enabled)
            return;

        Vector3 startPosition = throwPoint.position;
        Vector3 startVelocity = AimDirection * currentThrowForce;
        lineRenderer.positionCount = trajectoryPoints;
        for (int i = 0; i < trajectoryPoints; i++)
        {
            float time = i * timeBetweenPoints;
            Vector3 position = startPosition + startVelocity * time + 0.5f * Physics.gravity * time * time;
            lineRenderer.SetPosition(i, position);
        }
    }

    private bool TryThrowGrenade(InventoryManager inventory, int slotIndex, InventoryItem item)
    {
        GameObject prefab = grenadePrefab != null ? grenadePrefab : item.grenadePrefab;
        if (prefab == null || throwPoint == null)
        {
            Debug.LogError("[GRENADE] Grenade Prefab ou ThrowPoint manquant.", this);
            return false;
        }

        GameObject grenade = Instantiate(prefab, throwPoint.position, throwPoint.rotation);
        grenade.SetActive(true);
        Rigidbody body = grenade.GetComponentInChildren<Rigidbody>();
        if (body == null)
        {
            Debug.LogError("[GRENADE] Aucun Rigidbody trouvé sur le prefab.", this);
            Destroy(grenade);
            return false;
        }

        InventorySlotData slot = inventory.GetSlot(slotIndex);
        if (slot == null || slot.item != item || !inventory.RemoveItem(slotIndex, 1))
        {
            Destroy(grenade);
            return false;
        }

        body.isKinematic = false;
        body.useGravity = true;
        body.linearVelocity = AimDirection * currentThrowForce;
        return true;
    }

    private void OnDisable() => ResetThrow();

    private void ResetThrow()
    {
        isAiming = false;
        throwOnTriggerRelease = false;
        chargedItem = null;
        chargedSlot = -1;
        currentThrowForce = minThrowForce;
        if (lineRenderer != null)
            lineRenderer.enabled = false;
    }
}
