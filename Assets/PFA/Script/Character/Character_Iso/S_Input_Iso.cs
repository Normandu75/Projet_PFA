using Unity.VisualScripting;
using UnityEngine;

public class S_Input_Iso : MonoBehaviour
{
    private S_Isometric_Occlusion cameraOcclusion;

    void Start()
    {
        Camera camera = Camera.main;
        if (camera != null)
            camera.TryGetComponent(out cameraOcclusion);
    }

    void Update()
    {
        if (S_Camera_Controller.instance != null && S_Camera_Controller.instance.robotMode)
        {
            return;
        }

        if (cameraOcclusion == null || !cameraOcclusion.isActiveAndEnabled)
            S_Character_Controller.instance.SeeThroughWalls();
        S_Character_Controller.instance.PickUpRobotAlly();
        S_Camera_Controller.instance.RemoveMouseCursor();
        S_Field_Of_View.instance?.TriggerFlashLight();
    }

    void FixedUpdate()
    {
        S_Character_Controller controller = S_Character_Controller.instance;
        if (controller != null && !controller.UsesProceduralAnimation &&
            (S_Camera_Controller.instance == null || !S_Camera_Controller.instance.robotMode))
        {
            controller.Movement();
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.name == "Robot_Ally")
        {
            S_Character_Controller.instance.detected = true;
        }
    }
}
