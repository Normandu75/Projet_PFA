using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class S_Robot_Vision : MonoBehaviour
{
    [SerializeField] private S_Field_Of_View robotFieldOfView;
    [SerializeField] private Light characterHalo;
    [SerializeField] private Transform characterWithoutShadow;

    public S_Field_Of_View RobotFieldOfView => robotFieldOfView;
    public Light CharacterHalo => characterHalo;

    private void Awake()
    {
        if (characterWithoutShadow == null)
            return;

        foreach (SkinnedMeshRenderer mesh in characterWithoutShadow.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            mesh.shadowCastingMode = ShadowCastingMode.Off;
    }
}
