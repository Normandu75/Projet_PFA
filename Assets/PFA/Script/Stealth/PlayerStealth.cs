using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-10)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class PlayerStealth : MonoBehaviour
{
    [SerializeField] private TMP_Text interactionPrompt;
    [SerializeField, Min(0.1f)] private float lockerStepSpeed = 2.5f;

    private static readonly WaitForFixedUpdate PhysicsStep = new WaitForFixedUpdate();
    private readonly HashSet<HidingLocker> nearbyLockers = new HashSet<HidingLocker>();
    private S_Character_Controller movement;
    private BoxCollider bodyCollider;
    private HidingLocker activeLocker;
    private Coroutine transition;
    private Vector3 entryPosition;
    private Vector3 insidePosition;
    private bool wasKinematic;
    private bool doorClosed;
    private float promptBlockedUntil;

    public static PlayerStealth Instance { get; private set; }

    internal Rigidbody Body { get; private set; }
    public HidingLocker CurrentLocker => doorClosed ? activeLocker : null;
    public HidingLocker EnteringLocker => IsEntering ? activeLocker : null;
    public bool IsHidden => CurrentLocker != null && !CurrentLocker.IsBroken;
    public bool ControlsLocked => activeLocker != null;
    public bool IsEntering { get; private set; }
    public bool IsTransitioning => transition != null;
    public bool LockerCrouch { get; private set; }
    public bool IsCrouched => LockerCrouch || (movement != null && movement.IsCrouching);
    public float StepSpeed { get; private set; }
    public float DoorReach { get; private set; }
    public Vector3 DoorHandlePosition => activeLocker != null ? activeLocker.HandlePosition : transform.position;

    private void Awake()
    {
        Instance = this;
        Body = GetComponent<Rigidbody>();
        movement = GetComponent<S_Character_Controller>();
        bodyCollider = GetComponent<BoxCollider>();
        SetPrompt(null);
    }

    private void OnEnable()
    {
        Instance = this;
    }

    private void OnDisable()
    {
        if (activeLocker != null)
            CancelLocker(activeLocker);
        if (Instance == this)
            Instance = null;
        SetPrompt(null);
    }

    private void Update()
    {
        if (movement == null || !movement.canMove || IsTransitioning)
        {
            SetPrompt(null);
            return;
        }

        bool interact = (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);

        if (ControlsLocked)
        {
            if (interact)
                ExitLocker();
            SetPrompt(IsTransitioning ? null :
                Time.time < promptBlockedUntil ? "Sortie obstruée" : "[E / B]  Sortir");
            return;
        }

        HidingLocker nearby = FindClosestLocker();
        SetPrompt(nearby != null ? "[E / B]  Se cacher" : null);
        if (interact && nearby != null)
            EnterLocker(nearby);
    }

    internal void AddNearbyLocker(HidingLocker locker) => nearbyLockers.Add(locker);
    internal void RemoveNearbyLocker(HidingLocker locker) => nearbyLockers.Remove(locker);

    private HidingLocker FindClosestLocker()
    {
        HidingLocker closest = null;
        float closestDistance = float.PositiveInfinity;
        foreach (HidingLocker locker in nearbyLockers)
        {
            if (locker == null || !locker.CanEnter)
                continue;

            float distance = (locker.EntryPosition - Body.position).sqrMagnitude;
            if (distance < closestDistance)
            {
                closestDistance = distance;
                closest = locker;
            }
        }
        return closest;
    }

    public void EnterLocker(HidingLocker locker)
    {
        if (locker == null || !locker.CanEnter || ControlsLocked)
            return;

        Vector3 position = Body.position;
        Vector3 entry = locker.EntryPosition;
        entry.y = position.y;
        Vector3 toEntry = entry - position;
        if (toEntry.sqrMagnitude > 0.0025f && Body.SweepTest(toEntry, out _,
                toEntry.magnitude, QueryTriggerInteraction.Ignore))
        {
            return;
        }

        entryPosition = entry;
        insidePosition = locker.Position;
        insidePosition.y = position.y;
        activeLocker = locker;
        activeLocker.Reserve(this);
        wasKinematic = Body.isKinematic;
        if (!wasKinematic)
        {
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Body.isKinematic = true;
        }

        IsEntering = true;
        transition = StartCoroutine(EnterRoutine(locker));
        SetPrompt(null);
    }

    public void ExitLocker()
    {
        if (!ControlsLocked || IsTransitioning)
            return;

        Vector3 halfExtents = bodyCollider != null
            ? Vector3.Scale(bodyCollider.size * 0.46f, transform.lossyScale)
            : new Vector3(0.45f, 0.9f, 0.45f);
        if (activeLocker.IsExitObstructed(entryPosition, halfExtents))
        {
            promptBlockedUntil = Time.time + 0.8f;
            return;
        }

        doorClosed = false;
        transition = StartCoroutine(ExitRoutine(activeLocker));
    }

    private IEnumerator EnterRoutine(HidingLocker locker)
    {
        yield return MoveTo(entryPosition, locker.EntryRotation, 0.24f);
        yield return Blend(0.16f, weight => DoorReach = weight);
        yield return Blend(0.32f, weight =>
        {
            locker.SetDoorOpening(weight);
            DoorReach = 1f - weight;
        });

        LockerCrouch = true;
        yield return MoveTo(insidePosition, locker.EntryRotation, PassageDuration());
        yield return MoveTo(insidePosition, locker.ExitRotation, 0.28f);
        yield return Blend(0.30f, weight => locker.SetDoorOpening(1f - weight));

        IsEntering = false;
        doorClosed = true;
        transition = null;
    }

    private IEnumerator ExitRoutine(HidingLocker locker)
    {
        float initialOpening = locker.DoorOpening;
        yield return Blend(0.28f, weight => locker.SetDoorOpening(Mathf.Lerp(initialOpening, 1f, weight)));
        yield return MoveTo(entryPosition, locker.ExitRotation, PassageDuration());
        LockerCrouch = false;
        if (!locker.IsBroken)
            yield return Blend(0.30f, weight => locker.SetDoorOpening(1f - weight));

        FinishLocker();
    }

    private float PassageDuration() =>
        Vector3.Distance(entryPosition, insidePosition) / Mathf.Max(0.1f, lockerStepSpeed);

    private IEnumerator MoveTo(Vector3 position, Quaternion rotation, float duration)
    {
        Vector3 start = Body.position;
        Quaternion startRotation = Body.rotation;
        Vector3 previous = start;
        yield return Blend(duration, weight =>
        {
            Vector3 next = Vector3.Lerp(start, position, weight);
            StepSpeed = Vector3.Distance(previous, next) / Time.fixedDeltaTime;
            previous = next;
            Body.MovePosition(next);
            Body.MoveRotation(Quaternion.Slerp(startRotation, rotation, weight));
        });
        StepSpeed = 0f;
    }

    private static IEnumerator Blend(float duration, Action<float> sample)
    {
        for (float time = 0f; time < duration; time += Time.fixedDeltaTime)
        {
            sample(Mathf.SmoothStep(0f, 1f, time / duration));
            yield return PhysicsStep;
        }
        sample(1f);
        yield return PhysicsStep;
    }

    internal void CancelLocker(HidingLocker locker)
    {
        if (activeLocker != locker)
            return;

        if (transition != null)
            StopCoroutine(transition);
        Body.position = entryPosition;
        Body.rotation = locker.ExitRotation;
        FinishLocker();
    }

    private void FinishLocker()
    {
        activeLocker.Release();
        activeLocker = null;
        Body.isKinematic = wasKinematic;
        transition = null;
        doorClosed = false;
        IsEntering = false;
        LockerCrouch = false;
        DoorReach = 0f;
        StepSpeed = 0f;
        promptBlockedUntil = 0f;
    }

    private void SetPrompt(string text)
    {
        if (interactionPrompt == null)
            return;

        bool visible = !string.IsNullOrEmpty(text);
        if (visible && interactionPrompt.text != text)
            interactionPrompt.text = text;
        if (interactionPrompt.gameObject.activeSelf != visible)
            interactionPrompt.gameObject.SetActive(visible);
    }
}
