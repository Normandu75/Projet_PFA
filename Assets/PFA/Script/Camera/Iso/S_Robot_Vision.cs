using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class S_Robot_Vision : MonoBehaviour
{
    [SerializeField] private S_Field_Of_View robotFieldOfView;
    [SerializeField] private Light characterHalo;
    [SerializeField] private Transform characterWithoutShadow;
    [SerializeField] private Camera pickupCanvasCamera;

    private Camera sceneCamera;

    public S_Field_Of_View RobotFieldOfView => robotFieldOfView;
    public Light CharacterHalo => characterHalo;

    private void Awake()
    {
        sceneCamera = GetComponent<Camera>();
        if (characterWithoutShadow == null)
            return;

        foreach (SkinnedMeshRenderer mesh in characterWithoutShadow.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            mesh.shadowCastingMode = ShadowCastingMode.Off;
    }

    private void OnEnable()
    {
        if (pickupCanvasCamera != null)
            RenderPipelineManager.beginCameraRendering += SynchronizePickupCanvasCamera;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= SynchronizePickupCanvasCamera;
    }

    private void SynchronizePickupCanvasCamera(ScriptableRenderContext context, Camera camera)
    {
        if (camera != sceneCamera || pickupCanvasCamera == null)
            return;

        // Cinemachine a déjà mis à jour la projection de la caméra principale.
        pickupCanvasCamera.orthographic = camera.orthographic;
        pickupCanvasCamera.orthographicSize = camera.orthographicSize;
        pickupCanvasCamera.fieldOfView = camera.fieldOfView;
        pickupCanvasCamera.nearClipPlane = camera.nearClipPlane;
        pickupCanvasCamera.farClipPlane = camera.farClipPlane;
        pickupCanvasCamera.aspect = camera.aspect;
        pickupCanvasCamera.projectionMatrix = camera.projectionMatrix;
    }
}
