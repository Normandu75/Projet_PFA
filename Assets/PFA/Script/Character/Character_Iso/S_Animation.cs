using UnityEngine;

public class S_Animation : MonoBehaviour
{
    public static S_Animation instance;

    public Animator anim;
    public string currentAnim = "";

    void Awake()
    {
        instance = this;

        anim = GetComponentInChildren<Animator>();
    } 

    public void ChangeAnim(string animation, float crossfade = 0.2f, bool fixedTime = false)
    {
        if (anim == null || currentAnim == animation)
            return;

        currentAnim = animation;
        if (fixedTime)
            anim.CrossFadeInFixedTime("Base Layer." + animation, crossfade, 0);
        else
            anim.CrossFade(animation, crossfade);
    }
}
