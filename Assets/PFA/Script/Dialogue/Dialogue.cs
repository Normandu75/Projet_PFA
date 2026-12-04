using UnityEngine;
using TMPro;
using System.Collections;
using UnityEngine.InputSystem;

public class Dialogue : MonoBehaviour
{
    public TextMeshProUGUI textComponent;
    public string[] lines;         //L'ensemble des lignes de dialogue
    public float textSpeed;         //Vitesse d'affichage du texte

    private int index;          //Index de la ligne de dialogue actuelle

    void Start()    
    {
        textComponent.text = string.Empty;
        StartDialogue();
    }

    void Update()       //Vérifie si le joueur a cliqué pour passer à la ligne suivante
    {
        if (Input.GetMouseButtonDown(0) || Gamepad.current.buttonSouth.wasPressedThisFrame)
        {
            if (textComponent.text == lines[index])
            {
                NextLine();
            }
            else
            {
                StopAllCoroutines();
                textComponent.text = lines[index];
            }
        }
    }

    void StartDialogue()     //Démarre le dialogue
    {        
        index = 0;
        StartCoroutine(TypeLine());
    }

    IEnumerator TypeLine()   //Affiche le texte caractère par caractère
    {
        foreach (char c in lines[index].ToCharArray())
        {
            textComponent.text += c;
            yield return new WaitForSeconds(textSpeed);
        }
    }

    void NextLine()    //Passe à la ligne suivante du dialogue
    {
        if (index < lines.Length - 1)
        {
            index++;
            textComponent.text = string.Empty;
            StartCoroutine(TypeLine());
        }
        else
        {
            textComponent.text = string.Empty;
            gameObject.SetActive(false);
        }
    }
}
