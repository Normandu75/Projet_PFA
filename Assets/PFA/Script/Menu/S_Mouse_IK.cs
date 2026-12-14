using System;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.InputSystem;

public class S_Mouse_IK : MonoBehaviour
{
    [SerializeField] private Transform head;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private MultiAimConstraint headConstraint;
    [SerializeField, Range(0f, 60f)] private float maxVerticalAngle = 25f;
    [SerializeField, Min(0.1f)] private float trackingSpeed = 12f;

    private Quaternion initialHeadRotation;
    private Vector3 initialConstraintOffset;
    private Vector3 pitchOffsetAxis = Vector3.forward;
    private float currentPitch;
    private float targetPitch;
    private bool useMultiAimConstraint;

    private void Awake()
    {
        if (headConstraint == null)
        {
            headConstraint = FindHeadConstraint();
        }

        if (headConstraint != null && headConstraint.data.constrainedObject != null)
        {
            head = headConstraint.data.constrainedObject;
            MultiAimConstraintData data = headConstraint.data;
            initialConstraintOffset = data.offset;
            useMultiAimConstraint = true;
            return;
        }

        if (head == null)
        {
            head = FindHeadTransform(transform.root);
        }

        if (head == null)
        {
            head = FindHeadTransform(FindObjectsByType<Transform>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None));
        }

        if (head == null)
        {
            Debug.LogError(
                "S_Mouse_IK could not find a head transform. Assign the head or its Multi-Aim Constraint.",
                this);
            enabled = false;
            return;
        }

        initialHeadRotation = head.localRotation;
        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }
    }

    private void Update()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null || Screen.height <= 0)
        {
            return;
        }

        Vector2 mousePosition = mouse.position.ReadValue();
        float verticalPosition = targetCamera != null
            ? targetCamera.ScreenToViewportPoint(mousePosition).y
            : mousePosition.y / Screen.height;
        targetPitch = (Mathf.Clamp01(verticalPosition) - 0.5f) * 2f * maxVerticalAngle;
        currentPitch = Mathf.Lerp(
            currentPitch,
            targetPitch,
            1f - Mathf.Exp(-trackingSpeed * Time.unscaledDeltaTime));

        if (useMultiAimConstraint)
        {
            MultiAimConstraintData data = headConstraint.data;
            data.offset = initialConstraintOffset + pitchOffsetAxis * currentPitch;
            headConstraint.data = data;
        }
    }

    private void LateUpdate()
    {
        if (!useMultiAimConstraint && head != null)
        {
            head.localRotation = initialHeadRotation
                * Quaternion.AngleAxis(currentPitch, Vector3.forward);
        }
    }

    private static MultiAimConstraint FindHeadConstraint()
    {
        MultiAimConstraint[] constraints = FindObjectsByType<MultiAimConstraint>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (MultiAimConstraint constraint in constraints)
        {
            Transform constrainedObject = constraint.data.constrainedObject;
            if (constrainedObject != null
                && constrainedObject.name.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return constraint;
            }
        }

        return null;
    }

    private static Transform FindHeadTransform(Transform root)
    {
        return FindHeadTransform(root.GetComponentsInChildren<Transform>(true));
    }

    private static Transform FindHeadTransform(Transform[] transforms)
    {
        foreach (Transform candidate in transforms)
        {
            if (string.Equals(candidate.name, "head", StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        foreach (Transform candidate in transforms)
        {
            if (candidate.name.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return candidate;
            }
        }

        return null;
    }

}
