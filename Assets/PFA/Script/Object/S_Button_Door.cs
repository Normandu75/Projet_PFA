using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class S_Button_Door : MonoBehaviour
{
    [SerializeField] private Light indicatorLight;
    [SerializeField] private MeshRenderer indicatorRenderer;
    [SerializeField] private Color lockedColor = new Color(1f, 0.06f, 0.035f);
    [SerializeField] private Color unlockedColor = new Color(0.1f, 1f, 0.22f);

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private S_Door_Controller controller;
    private BoxCollider triggerVolume;
    private Collider[] robotColliders;
    private int doorIndex;
    private bool unlocked;

    internal Light IndicatorLight => indicatorLight;
    internal MeshRenderer IndicatorRenderer => indicatorRenderer;

    internal void Bind(S_Door_Controller owner, int index, Collider[] allyColliders, bool isUnlocked)
    {
        controller = owner;
        doorIndex = index;
        robotColliders = allyColliders;
        triggerVolume = GetComponent<BoxCollider>();
        SetUnlocked(isUnlocked);
    }

    private void FixedUpdate()
    {
        if (unlocked || controller == null || !controller.isActiveAndEnabled ||
            triggerVolume == null || !triggerVolume.enabled || robotColliders == null)
            return;

        Transform volumeTransform = triggerVolume.transform;
        // Teste les volumes même si PhysX n'a pas émis d'entrée (téléportation,
        // reprise du contrôle ou collider du robot déjà à l'intérieur).
        foreach (Collider shape in robotColliders)
        {
            if (shape == null || !shape.enabled || shape.isTrigger || !shape.gameObject.activeInHierarchy)
                continue;

            Transform shapeTransform = shape.transform;
            if (Physics.ComputePenetration(triggerVolume, volumeTransform.position, volumeTransform.rotation,
                shape, shapeTransform.position, shapeTransform.rotation, out _, out _))
            {
                controller.UnlockDoor(doorIndex);
                return;
            }
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!unlocked && controller != null && controller.isActiveAndEnabled && controller.IsRobotCollider(other))
            controller.UnlockDoor(doorIndex);
    }

    internal void SetUnlocked(bool value)
    {
        unlocked = value;
        Color color = value ? unlockedColor : lockedColor;
        if (indicatorLight != null)
            indicatorLight.color = color;

        if (indicatorRenderer != null)
        {
            var properties = new MaterialPropertyBlock();
            indicatorRenderer.GetPropertyBlock(properties);
            properties.SetColor(BaseColor, color);
            indicatorRenderer.SetPropertyBlock(properties);
        }
    }
}
