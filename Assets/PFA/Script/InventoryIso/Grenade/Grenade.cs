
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
    private MeshRenderer body;
    private Collider bodyCollider;
    private Transform decoyTarget;
    private Light[] lights;
    private float? haloHeight;

    private void Awake()
    {
        body = GetComponentInChildren<MeshRenderer>(true);
        bodyCollider = body != null ? body.GetComponent<Collider>() : null;
        decoyTarget = bodyCollider != null ? bodyCollider.transform : transform;
        lights = GetComponentsInChildren<Light>(true);

        Camera camera = Camera.main;
        if (camera == null || !camera.TryGetComponent(out S_Robot_Vision vision) || vision.CharacterHalo == null)
            return;

        Light characterHalo = vision.CharacterHalo;
        foreach (Light light in lights)
        {
            if (light.type == LightType.Point)
                light.range = characterHalo.range;
        }

        Collider characterBody = characterHalo.GetComponentInParent<Collider>();
        if (characterBody != null && characterBody.enabled)
            haloHeight = characterHalo.transform.position.y - characterBody.bounds.min.y;

        PositionHalo();
    }

    private void OnEnable()
    {
        if (body != null)
            activeModels.Add(body);
        activeLights.UnionWith(lights);
    }

    private void OnDisable()
    {
        if (body != null)
            activeModels.Remove(body);
        activeLights.ExceptWith(lights);
    }

    private void LateUpdate()
    {
        PositionHalo();
    }

    private void PositionHalo()
    {
        if (!haloHeight.HasValue || bodyCollider == null || !bodyCollider.enabled)
            return;

        // À la même hauteur au-dessus du sol, la même portée donne le même disque.
        Bounds bounds = bodyCollider.bounds;
        Vector3 position = bounds.center;
        position.y = bounds.min.y + haloHeight.Value;
        foreach (Light light in lights)
        {
            if (light != null && light.type == LightType.Point)
                light.transform.position = position;
        }
    }

    private void Start()
    {
        Destroy(gameObject, destroyDelay);
    }

    private void Update()
    {
        Collider[] colliders = Physics.OverlapSphere(
            decoyTarget.position,
            distractionRadius,
            enemyLayers,
            QueryTriggerInteraction.Collide
        );

        foreach (Collider col in colliders)
        {
            EnemyAI enemy = col.GetComponentInParent<EnemyAI>();

            if (enemy == null || !affectedEnemies.Add(enemy))
                continue;

            enemy.InvestigateDecoy(decoyTarget);
        }
    }

    private void OnDestroy()
    {
        foreach (EnemyAI enemy in affectedEnemies)
        {
            if (enemy != null)
                enemy.StopInvestigatingDecoy(decoyTarget);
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
