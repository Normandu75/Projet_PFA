using UnityEngine;

public class Dialogue_Trigger : MonoBehaviour
{
    public Dialogue dialogue; 

    public int dialogueIndex; // Index du dialogue à jouer

    private bool hasTriggered = false; //déclenche le dialogue qu'une seule fois

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player") && !hasTriggered)  // Vérifie si le joueur entre dans le trigger et si le dialogue n'a pas encore été déclenché
        {
            hasTriggered = true;

            dialogue.PlayDialogue(dialogueIndex);
        }
    }
}
