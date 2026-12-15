using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public sealed class S_Enemy_Door_Blocker : MonoBehaviour
{
    private const float Clearance = 0.02f;
    private static readonly HashSet<S_Enemy_Door_Blocker> activeDoors = new();

    private BoxCollider panel;
    private Vector3 closedCenter;
    private Vector3 closedSize;
    private Quaternion worldToPanel;
    private int depthAxis;

    private void Awake()
    {
        panel = GetComponent<BoxCollider>();
        Transform panelTransform = panel.transform;
        Vector3 scale = panelTransform.lossyScale;

        // Le seuil reste au sol pendant que le panneau se lève.
        closedCenter = panelTransform.TransformPoint(panel.center);
        closedSize = Vector3.Scale(panel.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        worldToPanel = Quaternion.Inverse(panelTransform.rotation);
        depthAxis = closedSize.x < closedSize.z ? 0 : 2;
    }

    private void OnEnable() => activeDoors.Add(this);

    private void OnDisable() => activeDoors.Remove(this);

    internal static bool Separates(Vector3 first, Vector3 second)
    {
        foreach (S_Enemy_Door_Blocker door in activeDoors)
        {
            if (door.panel == null || !door.panel.enabled)
                continue;

            Vector3 from = door.worldToPanel * (first - door.closedCenter);
            Vector3 to = door.worldToPanel * (second - door.closedCenter);
            float startSide = from[door.depthAxis];
            float endSide = to[door.depthAxis];
            if ((startSide < 0f) == (endSide < 0f))
                continue;

            float crossing = startSide / (startSide - endSide);
            Vector3 point = from + (to - from) * crossing;
            if (new Bounds(Vector3.zero, door.closedSize).Contains(point))
                return true;
        }

        return false;
    }

    internal static bool TryLimitStep(Vector3 start, Vector3 target, NavMeshAgent agent, out Vector3 position)
    {
        position = target;
        Vector3 step = target - start;
        float distance = step.magnitude;
        if (activeDoors.Count == 0 || distance < 0.0001f)
            return false;

        Vector3 direction = step / distance;
        Vector3 bodyCenter = start + Vector3.up * (agent.height * 0.5f - agent.baseOffset);
        Vector3 padding = new Vector3(agent.radius * 2f, agent.height, agent.radius * 2f);
        float nearest = float.PositiveInfinity;
        foreach (S_Enemy_Door_Blocker door in activeDoors)
        {
            if (door.panel == null || !door.panel.enabled)
                continue;

            Bounds volume = new Bounds(Vector3.zero, door.closedSize + padding);
            Vector3 localStart = door.worldToPanel * (bodyCenter - door.closedCenter);
            Vector3 localDirection = door.worldToPanel * direction;
            if (volume.Contains(localStart))
            {
                // Un ennemi placé dans le seuil peut sortir du côté où il se trouve.
                if (localStart[door.depthAxis] * localDirection[door.depthAxis] < 0f)
                    nearest = 0f;
            }
            else if (volume.IntersectRay(new Ray(localStart, localDirection), out float hitDistance))
            {
                nearest = Mathf.Min(nearest, hitDistance);
            }
        }

        if (nearest > distance)
            return false;

        position = start + direction * Mathf.Max(0f, nearest - Clearance);
        return true;
    }
}
