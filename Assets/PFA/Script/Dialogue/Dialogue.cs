using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class Dialogue : MonoBehaviour
{
    public TextMeshProUGUI textComponent;
    public DialogueSequence[] dialogues;
    public float textSpeed;
    public Color character1Color = Color.blue;
    public Color character2Color = new Color(1f, 0.5f, 0f);
    private DialogueSequence sequence;
    private int line;
    private Coroutine typing;
    private float previousScale;
    public bool IsPlaying => sequence != null;

    public bool CanPlay(int id)
    {
        if (IsPlaying || !enabled || !textComponent || dialogues == null ||
            id < 0 || id >= dialogues.Length) return false;
        var item = dialogues[id];
        return item != null && item.lines != null && item.lines.Length > 0 &&
            item.speakers != null && item.lines.Length == item.speakers.Length &&
            (transform.parent == null || transform.parent.gameObject.activeInHierarchy);
    }

    public void PlayDialogue(int dialogueIndex) => TryPlay(dialogueIndex);

    public bool TryPlay(int id)
    {
        if (!CanPlay(id)) return false;
        gameObject.SetActive(true);
        sequence = dialogues[id];
        S_Field_Of_View.instance?.SetFlashlightToggleBlocked(this, true);
        previousScale = Time.timeScale;
        Time.timeScale = 0f;
        line = 0;
        ShowLine();
        return true;
    }

    private void ShowLine()
    {
        textComponent.color = sequence.speakers[line] == "Character1" ? character1Color : character2Color;
        textComponent.text = sequence.lines[line] ?? string.Empty;
        textComponent.maxVisibleCharacters = int.MaxValue;
        textComponent.ForceMeshUpdate();
        int length = textComponent.textInfo.characterCount;
        if (textSpeed > 0 && length > 0)
            typing = StartCoroutine(Reveal(length));
    }

    private IEnumerator Reveal(int length)
    {
        for (int i = 1; i <= length; i++)
        {
            textComponent.maxVisibleCharacters = i;
            yield return new WaitForSecondsRealtime(textSpeed);
        }
        typing = null;
    }

    private void Update()
    {
        if (!IsPlaying) return;
        bool advance = (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame);
        if (!advance) return;
        if (typing != null)
        {
            StopCoroutine(typing);
            typing = null;
            textComponent.maxVisibleCharacters = int.MaxValue;
        }
        else if (++line < sequence.lines.Length) ShowLine();
        else Close();
    }

    public void Close()
    {
        if (!IsPlaying) return;
        FinishDialogue();
        gameObject.SetActive(false);
    }

    private void OnDisable() => FinishDialogue();

    private void FinishDialogue()
    {
        if (!IsPlaying) return;
        if (typing != null) StopCoroutine(typing);
        typing = null;
        sequence = null;
        S_Field_Of_View.instance?.SetFlashlightToggleBlocked(this, false);
        Time.timeScale = previousScale;
        if (textComponent) textComponent.text = string.Empty;
    }
}

[System.Serializable]
public class DialogueSequence
{
    public string[] lines;
    public string[] speakers;
}
