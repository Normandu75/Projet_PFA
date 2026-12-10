
using System.Collections.Generic;
using UnityEngine;

public class Grenade : MonoBehaviour
{
    [Header("Destruction")]
    [Min(0f)]
    [SerializeField] private float destroyDelay = 5f;

    [Header("Leurre")]
    [SerializeField] private float distractionRadius = 8f;
    [SerializeField] private LayerMask enemyLayers = ~0;

    private static readonly HashSet<Renderer> activeModels = new();
    private static readonly HashSet<Light> activeLights = new();
    internal static IReadOnlyCollection<Renderer> ActiveModels => activeModels;
    internal static IReadOnlyCollection<Light> ActiveLights => activeLights;

    private readonly HashSet<EnemyAI> affectedEnemies = new();
    private MeshRenderer[] models;
    private Light[] lights;

    private void Awake()
    {
        models = GetComponentsInChildren<MeshRenderer>(true);
        lights = GetComponentsInChildren<Light>(true);
        if (models.Length == 0)
            return;

        Bounds bounds = models[0].bounds;
        for (int i = 1; i < models.Length; i++)
            bounds.Encapsulate(models[i].bounds);

        // Le diamètre du halo vaut deux fois la largeur du modèle à son échelle de jeu.
        float width = Mathf.Max(bounds.size.x, bounds.size.z);
        if (width <= 0f)
            return;

        foreach (Light light in lights)
        {
            if (light.type == LightType.Point)
                light.range = width;
        }
    }

    private void OnEnable()
    {
        activeModels.UnionWith(models);
        activeLights.UnionWith(lights);
    }

    private void OnDisable()
    {
        activeModels.ExceptWith(models);
        activeLights.ExceptWith(lights);
    }

    private void Start()
    {
        Destroy(gameObject, destroyDelay);
    }

    private void Update()
    {
        Collider[] colliders = Physics.OverlapSphere(
            transform.position,
            distractionRadius,
            enemyLayers,
            QueryTriggerInteraction.Collide
        );

        foreach (Collider col in colliders)
        {
            EnemyAI enemy = col.GetComponentInParent<EnemyAI>();

            if (enemy == null || !affectedEnemies.Add(enemy))
                continue;

            enemy.InvestigateDecoy(transform);
        }
    }

    private void OnDestroy()
    {
        foreach (EnemyAI enemy in affectedEnemies)
        {
            if (enemy != null)
                enemy.StopInvestigatingDecoy(transform);
        }

        affectedEnemies.Clear();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(
            transform.position,
            distractionRadius
        );
    }
}
