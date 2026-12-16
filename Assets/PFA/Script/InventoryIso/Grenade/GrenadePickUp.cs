using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class GrenadePickUp : MonoBehaviour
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
        if (pickupPanel != null)
        {
            // Envoie les informations du Data Asset au panel
            pickupPanel.SetItem(item, amount);

            // Cache l'UI au départ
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

        if (playerColliders.Count == 0)
            return;

        // Bouton A Xbox / Button South
        if (Gamepad.current != null &&
            Gamepad.current.buttonSouth.wasPressedThisFrame)
        {
            Pickup();
        }
        else if (Input.GetKeyDown(KeyCode.V))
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
        playerAnimation = null;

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

        if (added && playerAnimation != null)
            playerAnimation.PlayPickup(transform.position);

        if (added && pickupAudio != null && pickupAudio.clip != null)
            AudioSource.PlayClipAtPoint(pickupAudio.clip, transform.position, pickupAudio.volume);

        if (added && destroyAfterPickup)
        {
            Destroy(gameObject);
        }
    }
}