using UnityEngine;
using TMPro;
using System.Collections;
using UnityEngine.InputSystem;

public class Dialogue : MonoBehaviour
{
    public TextMeshProUGUI textComponent;
    public DialogueSequence[] dialogues;         //L'ensemble des lignes de dialogue
    public float textSpeed;         //Vitesse d'affichage du texte

    public Color character1Color = Color.blue;
    public Color character2Color = Color.orange; 

    private int index;          //Index de la ligne de dialogue actuelle
    private DialogueSequence currentDialogue;
    private bool isTyping;

    private float previousTimeScale; // Variable pour gérer la pause


    void Update()       //Vérifie si le joueur a cliqué pour passer à la ligne suivante
    {
        if (Input.GetMouseButtonDown(0) || Gamepad.current.buttonSouth.wasPressedThisFrame)
        {
            if (currentDialogue == null)
                return;

            if (isTyping)
            {
                StopAllCoroutines();
                textComponent.text = GetColoredLine();
                isTyping = false;
            }
            else
            {
                NextLine();
            }
        }
    }

    public void PlayDialogue(int dialogueIndex)

    {
        if (dialogueIndex < 0 || dialogueIndex >= dialogues.Length)
        
           return;

        currentDialogue = dialogues[dialogueIndex];

        if (currentDialogue.lines.Length == 0||
            currentDialogue.speakers.Length != currentDialogue.lines.Length)

        {
            currentDialogue = null;
            return;
        }



        StopAllCoroutines();

        previousTimeScale = Time.timeScale;

        Time.timeScale = 0f;

        gameObject.SetActive(true);

        index = 0;
        textComponent.text = string.Empty;

        StartCoroutine(TypeLine());
    }

    string GetColoredLine()     //Affiche la ligne de dialogue actuelle avec la couleur appropriée pour le personnage qui parle
    {
        string colorHex = ColorUtility.ToHtmlStringRGB(
            currentDialogue.speakers[index] == "Character1" ? character1Color : character2Color); 

        return "<color=#" + colorHex + ">" +  // Ajoute la couleur appropriée au texte
            currentDialogue.lines[index] +
            "</color>";
    }

    IEnumerator TypeLine()   //Affiche le texte caractère par caractère
    {
        isTyping = true;

        string colorHex = ColorUtility.ToHtmlStringRGB(
            currentDialogue.speakers[index] == "Character1"   // Vérifie quel personnage parle pour déterminer la couleur du texte
            ? character1Color
            : character2Color
        );

        textComponent.text = "<color=#" + colorHex + ">";  // Ajoute la couleur appropriée au texte

        foreach (char c in currentDialogue.lines[index].ToCharArray())
        {
            textComponent.text += c;

            // Continue même lorsque le jeu est en pause
            yield return new WaitForSecondsRealtime(textSpeed);
        }

        textComponent.text += "</color>"; 

        isTyping = false;

    }

    void NextLine()    //Passe à la ligne suivante du dialogue
    {
        if (currentDialogue == null)
            return;

        if (index < currentDialogue.lines.Length - 1)
        {
            index++;
            textComponent.text = string.Empty;
            StartCoroutine(TypeLine());
        }
        else
        {
            textComponent.text = string.Empty;
            currentDialogue = null;

            Time.timeScale = previousTimeScale; // Désactive la pause
            gameObject.SetActive(false);
        }
    }
}

[System.Serializable]
public class DialogueSequence
{
    public string[] lines;
    public string[] speakers;
}
