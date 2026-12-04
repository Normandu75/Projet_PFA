using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
public sealed class S_Pushable_Crate : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float pushSpeed = 0.85f;
    [SerializeField, Min(1f)] private float maximumPushForce = 420f;

    private Rigidbody body;
    private BoxCollider box;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        box = GetComponent<BoxCollider>();
    }

    public float Push(Vector3 direction, float desiredSpeed, float deltaTime)
    {
        float speed = Mathf.Min(desiredSpeed, pushSpeed);
        float forwardSpeed = Vector3.Dot(body.linearVelocity, direction);
        float force = Mathf.Clamp((speed - forwardSpeed) * body.mass / deltaTime, 0f, maximumPushForce);
        body.AddForce(direction * force, ForceMode.Force);

        // Garde le joueur au contact sans lui donner sa vitesse de course contre la caisse.
        return Mathf.Min(speed, Mathf.Max(0f, forwardSpeed) + 0.2f);
    }

    public Vector3 GetPalmTarget(Vector3 shoulder, Vector3 surfaceNormal)
    {
        Vector3 localPoint = transform.InverseTransformPoint(shoulder - Vector3.up * 0.28f);
        Vector3 localNormal = transform.InverseTransformDirection(surfaceNormal);
        Vector3 halfSize = box.size * 0.5f;
        int faceAxis = Mathf.Abs(localNormal.x) > Mathf.Abs(localNormal.z) ? 0 : 2;

        // Les paumes restent sur la face touchée sans glisser hors de ses bords.
        for (int axis = 0; axis < 3; axis++)
        {
            float limit = halfSize[axis] * 0.8f;
            localPoint[axis] = Mathf.Clamp(localPoint[axis], box.center[axis] - limit, box.center[axis] + limit);
        }

        localPoint[faceAxis] = box.center[faceAxis] + Mathf.Sign(localNormal[faceAxis]) * halfSize[faceAxis];
        return transform.TransformPoint(localPoint) + surfaceNormal * 0.04f;
    }
}
