using UnityEngine;

public class S_Energy_Ally : MonoBehaviour
{

    [Header("Energy Ally")]
    private float energyAlly;
    private S_Procedural_Robot_Movement robotMovement;
    public float energyAllyMax;
    public float energyDecreaseRate;
    
    [Header("UI Energy Ally")]
    public GameObject energyUI;

    public bool TryRestoreEnergy(float amount)
    {
        if (amount <= 0f || energyAllyMax <= 0f || energyAlly >= energyAllyMax)
            return false;

        float previousEnergy = energyAlly;
        energyAlly = Mathf.Min(energyAlly + amount, energyAllyMax);
        UpdateEnergyUI();

        return energyAlly > previousEnergy;
    }


    void Awake()
    {
        if (TryGetComponent(out S_Robot_Follow_Player follower) && follower.RequiresPickup)
        {
            if (energyUI != null)
                energyUI.SetActive(false);
            enabled = false;
            return;
        }

        energyAlly = energyAllyMax;
        robotMovement = GetComponentInParent<S_Procedural_Robot_Movement>();

        if (robotMovement == null)
            robotMovement = GetComponentInChildren<S_Procedural_Robot_Movement>();
        if (robotMovement == null)
            robotMovement = FindFirstObjectByType<S_Procedural_Robot_Movement>();
        if (robotMovement == null)
            Debug.LogError("S_Energy_Ally : S_Procedural_Robot_Movement introuvable.", this);

        if (energyUI == null)
        {
            foreach (GameObject obj in FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (obj.name == "Scrollbar")
                {
                    energyUI = obj;
                    break;
                }
            }
        }
    }

    // Update is called once per frame
    void Update()
    {
        bool robotMode = S_Camera_Controller.instance != null &&
                         S_Camera_Controller.instance.robotMode;

        if (energyUI != null)
            energyUI.SetActive(robotMode);

        if (robotMode)
        {
            if (robotMovement != null && robotMovement.HasMovementInput)
                energyAlly -= energyDecreaseRate * Time.deltaTime;

            energyAlly = Mathf.Clamp(energyAlly, 0, energyAllyMax);
            UpdateEnergyUI();

            if (energyAlly <= 0f)
            {
                Debug.Log("Énergie épuisée !");
            }
        }
    }

    private void UpdateEnergyUI()
    {
        if (energyUI == null)
            return;

        UnityEngine.UI.Scrollbar scrollbar =
            energyUI.GetComponent<UnityEngine.UI.Scrollbar>();

        if (scrollbar != null)
            scrollbar.size = energyAllyMax > 0f ? energyAlly / energyAllyMax : 0f;
    }
}
