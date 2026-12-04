using UnityEngine;
using UnityEngine.InputSystem;

public class ClonePickUp : MonoBehaviour
{
    [Header("Item Data Asset")]
    [SerializeField] private InventoryItem item;

    [Header("Quantity")]
    [SerializeField] private int amount = 1;

    [Header("UI")]
    [SerializeField] private PickupPanelUI pickupPanel;

    [SerializeField] private bool destroyAfterPickup = true;

    private bool playerInRange;
    private S_Procedural_Character_Animation playerAnimation;

    private void Start()
    {
        if (pickupPanel != null)
        {
            pickupPanel.SetItem(item, amount);
            pickupPanel.gameObject.SetActive(false);
        }
    }

    private void Update()
    {
        if (S_Camera_Controller.instance != null &&
            S_Camera_Controller.instance.robotMode)
        {
            return;
        }

        if (!playerInRange)
            return;

        if (Gamepad.current != null &&
            Gamepad.current.buttonSouth.wasPressedThisFrame)
        {
            Pickup();
        }

        else if (Keyboard.current != null &&
            Keyboard.current.vKey.wasPressedThisFrame)
        {
            Pickup();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        playerInRange = true;
        playerAnimation = other.GetComponentInParent<S_Procedural_Character_Animation>();

        if (pickupPanel != null)
        {
            pickupPanel.SetItem(item, amount);
            pickupPanel.gameObject.SetActive(true);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        playerInRange = false;
        playerAnimation = null;

        if (pickupPanel != null)
            pickupPanel.gameObject.SetActive(false);
    }

    private void Pickup()
    {
        if (InventoryManager.Instance == null || item == null)
            return;

        bool added = InventoryManager.Instance.AddItem(
            item,
            amount
        );

        if (added && playerAnimation != null)
            playerAnimation.PlayPickup(transform.position);

        if (added && destroyAfterPickup)
        {
            Destroy(gameObject);
        }
    }
}
