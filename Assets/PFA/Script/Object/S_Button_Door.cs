using UnityEngine;

public class S_Button_Door : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        S_Door_Controller controller = S_Door_Controller.instance;
        if (controller == null)
            return;

        Rigidbody actor = other.attachedRigidbody;
        bool isAlly = other.CompareTag("Ally") ||
            (actor != null && (actor.CompareTag("Ally") || actor.TryGetComponent(out S_Procedural_Robot_Movement _)));
        if (isAlly)
            controller.UnlockDoor(controller.buttonDoors.IndexOf(gameObject));
    }
}
