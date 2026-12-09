using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class QuickItemController : MonoBehaviour
{
    [Header("Health")]
    [SerializeField] private S_HealthBar healthBar;

    [Header("Clone")]
    [SerializeField] private PlayerDecoyAbility playerDecoyAbility;

    private int cloneSlotIndex = -1;
    private DecoyClone activeClone;
    private Coroutine pendingClone;

    private void Update()
    {
        InventoryManager inventory = InventoryManager.Instance;

        if (inventory == null)
            return;

        // Le clone a disparu : retirer 1 objet.
        if (cloneSlotIndex >= 0 && activeClone == null)
        {
            FinishClone(inventory);
        }

        if ((S_Camera_Controller.instance != null && S_Camera_Controller.instance.robotMode) ||
            (PlayerStealth.Instance != null && PlayerStealth.Instance.ControlsLocked))
        {
            return;
        }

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

            case InventoryItemType.Battery:
                if (inventory.GetQuickItemAmount() > 0 &&
                    S_Camera_Controller.instance != null &&
                    S_Camera_Controller.instance.TryRechargeRobot(quickItem.energyAmount))
                {
                    inventory.RemoveQuickItem();
                }
                break;

            case InventoryItemType.Clone:
                UseClone(inventory);
                break;
        }
    }

    private void UseClone(InventoryManager inventory)
    {
        if (inventory.GetQuickItemAmount() <= 0)
            return;

        if (pendingClone != null || cloneSlotIndex >= 0 || DecoyClone.IsActive)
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
            pendingClone = StartCoroutine(ActivateAtWristContact(inventory, slotIndex, inventory.GetQuickItem()));
            return;
        }

        ActivateClone(slotIndex);
    }

    private IEnumerator ActivateAtWristContact(InventoryManager inventory, int slotIndex, InventoryItem item)
    {
        yield return new WaitForSeconds(S_Procedural_Character_Animation.CloneWristContactTime);
        pendingClone = null;

        if (inventory == null || inventory.QuickSlotIndex != slotIndex ||
            (S_Camera_Controller.instance != null && S_Camera_Controller.instance.robotMode))
            yield break;

        InventorySlotData slot = inventory.GetSlot(slotIndex);
        if (slot != null && !slot.IsEmpty && slot.item == item)
            ActivateClone(slotIndex);
    }

    private void ActivateClone(int slotIndex)
    {
        if (playerDecoyAbility == null || !playerDecoyAbility.ActivateClone())
            return;

        activeClone = playerDecoyAbility.ActiveClone;
        cloneSlotIndex = slotIndex;
    }

    private void OnDisable()
    {
        if (pendingClone == null)
            return;

        StopCoroutine(pendingClone);
        pendingClone = null;
    }

    private void FinishClone(InventoryManager inventory)
    {
        int slotIndex = cloneSlotIndex;

        cloneSlotIndex = -1;
        activeClone = null;

        InventorySlotData slot = inventory.GetSlot(slotIndex);

        if (slot == null ||
            slot.IsEmpty ||
            slot.item == null ||
            slot.item.itemType != InventoryItemType.Clone)
        {
            Debug.LogWarning(
                "Clone terminé : objet introuvable dans le slot."
            );
            return;
        }

        // Décrémente avec ton InventoryManager existant.
        inventory.RemoveItem(slotIndex, 1);
    }
}
