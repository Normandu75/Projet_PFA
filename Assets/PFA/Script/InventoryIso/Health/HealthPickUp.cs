using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class HealthPickup : MonoBehaviour
{
    [Header("Item Data Asset")]
    [SerializeField] private InventoryItem item;

    [Header("Quantity")]
    [SerializeField] private int amount = 1;

    [Header("UI")]
    [SerializeField] private PickupPanelUI pickupPanel;

    [Header("Interaction")]
    [SerializeField] private bool destroyAfterPickup = true;
    [SerializeField] private AudioSource pickupAudio;

    private readonly HashSet<Collider> playerColliders = new HashSet<Collider>();
    private S_Procedural_Character_Animation playerAnimation;

    private void Start()
    {
        // Cache l'UI au démarrage
        if (pickupPanel != null)
            pickupPanel.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (S_Camera_Controller.instance != null &&
            S_Camera_Controller.instance.robotMode)
        {
            return;
        }

        if (playerColliders.Count == 0)
            return;

        if ((Gamepad.current != null &&
        Gamepad.current.buttonSouth.wasPressedThisFrame) ||
        (Keyboard.current != null &&
         Keyboard.current.vKey.wasPressedThisFrame))
        {
            Pickup();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isActiveAndEnabled || !other.CompareTag("Player") ||
            !playerColliders.Add(other) || playerColliders.Count != 1)
        {
            return;
        }
           
        playerAnimation = other.GetComponentInParent<S_Procedural_Character_Animation>();
        S_Field_Of_View.instance?.SetFlashlightToggleBlocked(this, true);

        if (pickupPanel != null)
        {
            // Envoie le Data Asset + quantité au panel
            pickupPanel.SetItem(item, amount);

            pickupPanel.gameObject.SetActive(true);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (playerColliders.Remove(other) && playerColliders.Count == 0)
        {
            S_Field_Of_View.instance?.SetFlashlightToggleBlocked(this, false);
            HidePickupPanel();
        }
    }

    private void OnDisable()
    {
        playerColliders.Clear();
        S_Field_Of_View.instance?.SetFlashlightToggleBlocked(this, false);
        HidePickupPanel();
    }

    private void HidePickupPanel()
    {
        if (pickupPanel != null)
            pickupPanel.gameObject.SetActive(false);
    }

    private void Pickup()
    {
        if (InventoryManager.Instance == null)
            return;

        bool added = InventoryManager.Instance.AddItem(
            item,
            amount
        );
        if (added && pickupAudio != null && pickupAudio.clip != null)
            AudioSource.PlayClipAtPoint(pickupAudio.clip, transform.position, pickupAudio.volume);
        if (added && playerAnimation != null)
            playerAnimation.PlayPickup(transform.position);

        if (added && destroyAfterPickup)
            Destroy(gameObject);

            Debug.Log(pickupAudio);
    }
}
