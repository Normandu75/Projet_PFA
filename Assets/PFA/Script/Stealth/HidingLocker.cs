using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class HidingLocker : MonoBehaviour
{
    [Header("Points de passage")]
    [SerializeField] private Transform entryPoint;
    [Tooltip("Point intérieur orienté vers la sortie.")]
    public Transform hidePoint;

    [Header("Porte")]
    [SerializeField] private Transform doorHinge;
    [SerializeField] private Transform doorHandle;
    [SerializeField, Range(-150f, 150f)] private float openingAngle = -88f;
    [SerializeField] private Animator doorAnimator;
    [SerializeField] private GameObject brokenVFXPrefab;

    [SerializeField] private LayerMask exitObstacles = 7169;

    private readonly HashSet<Collider> playerContacts = new HashSet<Collider>();
    private PlayerStealth occupant;
    private Quaternion closedRotation;

    public bool IsOccupied => occupant != null;
    public bool IsBroken { get; private set; }
    public Vector3 EntryPosition => entryPoint != null ? entryPoint.position : transform.position;
    public Quaternion EntryRotation => entryPoint != null ? entryPoint.rotation : transform.rotation;
    public Vector3 Position => hidePoint != null ? hidePoint.position : transform.position;
    public Quaternion ExitRotation => hidePoint != null ? hidePoint.rotation : transform.rotation;
    public Vector3 HandlePosition => doorHandle != null ? doorHandle.position : EntryPosition;
    public float DoorOpening { get; private set; }
    public bool CanEnter => isActiveAndEnabled && !IsBroken && !IsOccupied &&
        entryPoint != null && hidePoint != null && doorHinge != null && playerContacts.Count > 0;

    private void Awake()
    {
        if (doorHinge != null)
            closedRotation = doorHinge.localRotation;
    }

    private void OnDisable()
    {
        playerContacts.Clear();
        if (PlayerStealth.Instance != null)
            PlayerStealth.Instance.RemoveNearbyLocker(this);
        if (occupant != null)
            occupant.CancelLocker(this);
    }

    private void OnTriggerEnter(Collider other)
    {
        PlayerStealth player = PlayerStealth.Instance;
        if (player == null || other.isTrigger || other.attachedRigidbody != player.Body)
            return;

        if (playerContacts.Add(other))
            player.AddNearbyLocker(this);
    }

    private void OnTriggerExit(Collider other)
    {
        if (playerContacts.Remove(other) && playerContacts.Count == 0 && PlayerStealth.Instance != null)
            PlayerStealth.Instance.RemoveNearbyLocker(this);
    }

    internal void Reserve(PlayerStealth player)
    {
        occupant = player;
    }

    internal void Release()
    {
        occupant = null;
        SetDoorOpening(IsBroken ? 1f : 0f);
    }

    internal bool IsExitObstructed(Vector3 bodyPosition, Vector3 halfExtents)
    {
        return Physics.CheckBox(bodyPosition, halfExtents, ExitRotation, exitObstacles,
            QueryTriggerInteraction.Ignore);
    }

    internal void SetDoorOpening(float opening)
    {
        DoorOpening = Mathf.Clamp01(opening);
        if (doorHinge != null)
            doorHinge.localRotation = closedRotation * Quaternion.Euler(0f, openingAngle * DoorOpening, 0f);
    }

    public void Break()
    {
        if (IsBroken)
            return;

        IsBroken = true;
        if (doorAnimator != null)
            doorAnimator.SetTrigger("Break");
        if (brokenVFXPrefab != null)
            Instantiate(brokenVFXPrefab, transform.position, transform.rotation);

        if (occupant != null)
            occupant.ExitLocker();
        if (occupant == null || !occupant.IsTransitioning)
            SetDoorOpening(1f);
    }
}
