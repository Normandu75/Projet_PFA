
using UnityEngine;

public class PlayerDecoyAbility : MonoBehaviour
{
    [Header("Clone")]
    [SerializeField] private GameObject clonePrefab;
    [SerializeField] private float cloneDuration = 6f;

    private DecoyClone activeClone;

    public DecoyClone ActiveClone => activeClone;

    private void Awake()
    {
        // Les anciens personnages de scène ont la capacité, mais pas le contrôleur du raccourci.
        if (TryGetComponent<S_Character_Controller>(out _) && !TryGetComponent<QuickItemController>(out _))
            gameObject.AddComponent<QuickItemController>();
    }

    public bool ActivateClone()
    {
        if (TryGetComponent(out PlayerStealth stealth) && stealth.ControlsLocked)
            return false;

        // Un clone est déjà actif.
        if (DecoyClone.IsActive || activeClone != null)
            return false;

        if (clonePrefab == null)
        {
            Debug.LogWarning("Clone Prefab non assigné.");
            return false;
        }

        GameObject cloneObject = Instantiate(
            clonePrefab,
            transform.position,
            transform.rotation
        );

        DecoyClone clone = cloneObject.GetComponent<DecoyClone>();

        if (clone == null)
        {
            Debug.LogError("Le prefab ne contient pas DecoyClone.");
            Destroy(cloneObject);
            return false;
        }

        activeClone = clone;

        Collider[] playerColliders = GetComponentsInChildren<Collider>();
        foreach (Collider cloneCollider in clone.GetComponentsInChildren<Collider>())
        {
            if (!cloneCollider.enabled || cloneCollider.isTrigger)
                continue;

            foreach (Collider playerCollider in playerColliders)
            {
                if (playerCollider.enabled && !playerCollider.isTrigger)
                    Physics.IgnoreCollision(cloneCollider, playerCollider);
            }
        }

        // Active le clone pendant sa durée de vie.
        clone.Activate(cloneDuration);

        return true;
    }
}

