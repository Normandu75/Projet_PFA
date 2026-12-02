using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class S_Robot_Vision : MonoBehaviour
{
    [SerializeField] private S_Field_Of_View robotFieldOfView;
    [SerializeField] private Light characterHalo;

    public S_Field_Of_View RobotFieldOfView => robotFieldOfView;
    public Light CharacterHalo => characterHalo;
}
