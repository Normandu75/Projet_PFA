using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class S_Robot_Vision : MonoBehaviour
{
    [SerializeField] private S_Field_Of_View robotFieldOfView;
    [SerializeField] private Light characterHalo;
    [SerializeField] private Transform characterWithoutShadow;

    [Header("Visibilité dans le noir")]
    [SerializeField, Range(0f, 1f), Tooltip("Part de la couleur du décor conservée en dehors du faisceau et du halo.")]
    private float shadowVisibility;
    [SerializeField] private Transform doorLightGroup;
    [SerializeField] private Transform buttonDoorGroup;
    [SerializeField, Tooltip("Les lumières d'alerte de ces ennemis révèlent le décor autour d'eux.")]
    private Transform enemyGroup;
    [SerializeField, Min(0f), Tooltip("Rayon de visibilité autour des voyants de porte, limité à la portée de chaque lumière.")]
    private float doorLightRevealRange = 2.5f;
    [Tooltip("Les Canvas et les modèles 3D de ces objets échappent au masque lorsqu'ils sont actifs.")]
    [SerializeField] private GameObject[] visibleInDarkness = System.Array.Empty<GameObject>();

    private readonly HashSet<Renderer> visibleRenderers = new HashSet<Renderer>();
    private readonly List<Light> doorLights = new List<Light>();
    private readonly List<Light> alertLights = new List<Light>();
    private readonly HashSet<Renderer> enemyRenderers = new HashSet<Renderer>();
    private WorldCanvasOverlay canvasOverlay;

    public S_Field_Of_View RobotFieldOfView => robotFieldOfView;
    public Light CharacterHalo => characterHalo;
    internal float ShadowVisibility => shadowVisibility;
    internal IReadOnlyList<Light> DoorLights => doorLights;
    internal IReadOnlyList<Light> AlertLights => alertLights;
    internal IReadOnlyCollection<Renderer> EnemyRenderers => enemyRenderers;
    internal float DoorLightRevealRange => doorLightRevealRange;
    internal IReadOnlyCollection<Renderer> VisibleRenderers => visibleRenderers;

    private void Awake()
    {
        if (characterWithoutShadow == null)
            return;

        foreach (SkinnedMeshRenderer mesh in characterWithoutShadow.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            mesh.shadowCastingMode = ShadowCastingMode.Off;
    }

    private void OnEnable()
    {
        if (doorLightGroup != null)
            doorLightGroup.GetComponentsInChildren(true, doorLights);

        if (buttonDoorGroup != null)
        {
            foreach (S_Button_Door button in buttonDoorGroup.GetComponentsInChildren<S_Button_Door>(true))
            {
                if (button.IndicatorLight != null)
                    doorLights.Add(button.IndicatorLight);
                if (button.IndicatorRenderer != null)
                    visibleRenderers.Add(button.IndicatorRenderer);
            }
        }

        if (enemyGroup != null)
        {
            foreach (EnemyAI enemy in enemyGroup.GetComponentsInChildren<EnemyAI>(true))
            {
                if (enemy.DetectionLight != null)
                    alertLights.Add(enemy.DetectionLight);
                foreach (Renderer renderer in enemy.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                        enemyRenderers.Add(renderer);
                }
            }
        }

        var worldCanvases = new HashSet<Canvas>();
        foreach (GameObject selected in visibleInDarkness)
        {
            if (selected == null)
                continue;

            foreach (Canvas canvas in selected.GetComponentsInChildren<Canvas>(true))
            {
                if (canvas.isRootCanvas && canvas.renderMode == RenderMode.WorldSpace)
                    worldCanvases.Add(canvas);
            }

            foreach (Renderer renderer in selected.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                    visibleRenderers.Add(renderer);
            }
        }

        if (worldCanvases.Count > 0)
            canvasOverlay = new WorldCanvasOverlay(GetComponent<Camera>(), worldCanvases);
    }

    private void OnDisable()
    {
        canvasOverlay?.Dispose();
        canvasOverlay = null;
        visibleRenderers.Clear();
        doorLights.Clear();
        alertLights.Clear();
        enemyRenderers.Clear();
    }
}
