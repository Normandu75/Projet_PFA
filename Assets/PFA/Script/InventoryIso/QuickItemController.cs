using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class QuickItemController : MonoBehaviour
{
    [Header("Health")]
    [SerializeField] private S_HealthBar healthBar;

    [Header("Battery")]
    [SerializeField, Min(0f)] private float batteryUseRange = 3f;

    [Header("Clone")]
    [SerializeField] private PlayerDecoyAbility playerDecoyAbility;

    private S_Character_Controller character;
    private Coroutine pendingClone;

    private void Awake()
    {
        character = GetComponent<S_Character_Controller>();
        if (healthBar == null)
            healthBar = GetComponent<S_HealthBar>();
        if (playerDecoyAbility == null)
            playerDecoyAbility = GetComponent<PlayerDecoyAbility>();
    }

    private bool CanUseItem =>
        (character == null || character.AllowsMovement) &&
        (S_Camera_Controller.instance == null || !S_Camera_Controller.instance.robotMode) &&
        (PlayerStealth.Instance == null || !PlayerStealth.Instance.ControlsLocked);

    private void Update()
    {
        InventoryManager inventory = InventoryManager.Instance;

        if (inventory == null || !CanUseItem)
            return;

        InventoryItem quickItem = inventory.GetQuickItem();

        if (quickItem == null)
            return;

        // Les grenades sont gérées séparément.
        if (quickItem.itemType == InventoryItemType.Grenade)
            return;

        bool useItem =
            (Keyboard.current != null &&
             Keyboard.current.fKey.wasPressedThisFrame) ||

            (Mouse.current != null &&
             Mouse.current.forwardButton.wasPressedThisFrame) ||

            (Gamepad.current != null &&
             Gamepad.current.buttonWest.wasPressedThisFrame);

        if (!useItem)
            return;

        switch (quickItem.itemType)
        {
            case InventoryItemType.Health:
                if (healthBar != null)
                    inventory.UseQuickItem(healthBar);
                break;

            case InventoryItemType.Clone:
                UseClone(inventory, quickItem);
                break;

            case InventoryItemType.Battery:
                UseBattery(inventory, quickItem);
                break;
        }
    }

    private void UseBattery(InventoryManager inventory, InventoryItem item)
    {
        if (inventory.GetQuickItemAmount() <= 0 || item.energyAmount <= 0)
            return;

        S_Camera_Controller cameraController = S_Camera_Controller.instance;
        if (cameraController != null && cameraController.UsesRobotPickup)
        {
            if (cameraController.TryRechargeRobot(item.energyAmount))
                inventory.RemoveQuickItem();
            return;
        }

        float useRangeSqr = batteryUseRange * batteryUseRange;
        S_Energy_Ally[] allies =
            FindObjectsByType<S_Energy_Ally>(FindObjectsSortMode.None);

        S_Energy_Ally nearestAlly = null;
        float nearestDistanceSqr = useRangeSqr;

        foreach (S_Energy_Ally ally in allies)
        {
            float distanceSqr =
                (ally.transform.position - transform.position).sqrMagnitude;

            if (distanceSqr <= nearestDistanceSqr)
            {
                nearestAlly = ally;
                nearestDistanceSqr = distanceSqr;
            }
        }

        if (nearestAlly != null && nearestAlly.TryRestoreEnergy(item.energyAmount))
            inventory.RemoveQuickItem();
    }

    private void UseClone(InventoryManager inventory, InventoryItem item)
    {
        if (inventory.GetQuickItemAmount() <= 0)
            return;

        if (pendingClone != null || DecoyClone.IsActive)
            return;

        if (playerDecoyAbility == null)
        {
            Debug.LogWarning(
                "Player Decoy Ability non assigné."
            );
            return;
        }

        int slotIndex = inventory.QuickSlotIndex;
        S_Procedural_Character_Animation animation =
            playerDecoyAbility.GetComponent<S_Procedural_Character_Animation>();

        if (animation != null && animation.isActiveAndEnabled)
        {
            animation.PlayCloneGesture();
            pendingClone = StartCoroutine(ActivateAtWristContact(inventory, slotIndex, item));
            return;
        }

        ActivateClone(inventory, slotIndex, item);
    }

    private IEnumerator ActivateAtWristContact(InventoryManager inventory, int slotIndex, InventoryItem item)
    {
        yield return new WaitForSeconds(S_Procedural_Character_Animation.CloneWristContactTime);
        pendingClone = null;

        if (inventory == null || inventory.QuickSlotIndex != slotIndex || !CanUseItem)
            yield break;

        InventorySlotData slot = inventory.GetSlot(slotIndex);
        if (slot != null && !slot.IsEmpty && slot.item == item)
            ActivateClone(inventory, slotIndex, item);
    }

    private void ActivateClone(InventoryManager inventory, int slotIndex, InventoryItem item)
    {
        if (playerDecoyAbility == null || !playerDecoyAbility.ActivateClone())
            return;

        CloneInventoryConsumption consumption =
            playerDecoyAbility.ActiveClone.gameObject.AddComponent<CloneInventoryConsumption>();
        consumption.Initialize(inventory, slotIndex, item);
    }

    private void OnDisable()
    {
        if (pendingClone == null)
            return;

        StopCoroutine(pendingClone);
        pendingClone = null;
    }
}
