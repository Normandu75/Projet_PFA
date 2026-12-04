using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public sealed class S_Proximity_Door : MonoBehaviour
{
    [SerializeField] private Rigidbody doorPanel;
    [SerializeField, Min(0.1f)] private float liftHeight = 2.5f;
    [SerializeField, Min(0.05f)] private float travelDuration = 0.7f;
    [SerializeField, Min(0f)] private float closeDelay = 0.65f;

    private readonly HashSet<Collider> playerColliders = new HashSet<Collider>();
    private Vector3 closedPosition;
    private float openness;
    private float closeTimer;

    private void Awake()
    {
        if (doorPanel != null)
            closedPosition = transform.InverseTransformPoint(doorPanel.position);
    }

    private void OnTriggerEnter(Collider other)
    {
        TrackPlayer(other);
    }

    private void OnTriggerStay(Collider other)
    {
        TrackPlayer(other);
    }

    private void TrackPlayer(Collider other)
    {
        Rigidbody actor = other.attachedRigidbody;
        if (isActiveAndEnabled && actor != null && actor.CompareTag("Player"))
            playerColliders.Add(other);
    }

    private void OnTriggerExit(Collider other)
    {
        playerColliders.Remove(other);
    }

    private void FixedUpdate()
    {
        if (doorPanel == null)
            return;

        playerColliders.RemoveWhere(static collider =>
            collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy);

        float dt = Time.fixedDeltaTime;
        closeTimer = playerColliders.Count > 0 ? closeDelay : Mathf.Max(0f, closeTimer - dt);
        bool shouldOpen = playerColliders.Count > 0 || closeTimer > 0f;
        float next = Mathf.MoveTowards(openness, shouldOpen ? 1f : 0f, dt / travelDuration);
        if (next == openness)
            return;

        openness = next;
        float height = Mathf.SmoothStep(0f, liftHeight, openness);
        doorPanel.MovePosition(transform.TransformPoint(closedPosition + Vector3.up * height));
    }

    private void OnDisable()
    {
        playerColliders.Clear();
        closeTimer = 0f;
    }
}
