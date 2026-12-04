using UnityEngine;
using TMPro;
using System.Collections;
using UnityEngine.InputSystem;

public class Dialogue : MonoBehaviour
{
    public TextMeshProUGUI textComponent;
    public string[] lines;         //L'ensemble des lignes de dialogue
    public float textSpeed;         //Vitesse d'affichage du texte
    public string[] speakers;      //L'ensemble des personnages qui parlent

    public Color character1Color = Color.blue;
    public Color character2Color = Color.orange; 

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
            if (textComponent.text == GetColoredLine())
            {
                NextLine();
            }
            else
            {
                StopAllCoroutines();
                textComponent.text = GetColoredLine();
            }
        }
    }

    void StartDialogue()     //Démarre le dialogue
    {        
        index = 0;
        StartCoroutine(TypeLine());
    }

    string GetColoredLine()     //Affiche la ligne de dialogue actuelle avec la couleur appropriée pour le personnage qui parle
    {
        string colorHex = ColorUtility.ToHtmlStringRGB(speakers[index] == "Character1" ? character1Color : character2Color);

        return "<color=#" + colorHex + ">" +
            lines[index] +
            "</color>";
    }

    IEnumerator TypeLine()   //Affiche le texte caractère par caractère
    {
        string coloredLine = GetColoredLine();

        textComponent.text = string.Empty;

        textComponent.color = speakers[index] == "Character1" ? character1Color : character2Color;

        foreach (char c in lines[index].ToCharArray())
        {
            textComponent.text += c;
            yield return new WaitForSeconds(textSpeed);
        }

        textComponent.text = coloredLine; 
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
