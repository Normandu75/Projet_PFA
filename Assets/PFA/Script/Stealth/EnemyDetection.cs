using UnityEngine;

public class EnemyDetection : MonoBehaviour
{
    [Header("Cône de détection")]
    [SerializeField] private Transform eyePoint;
    [SerializeField] private float viewAngle = 70f;
    [SerializeField] private float viewDistance = 12f;
    [SerializeField, Tooltip("Layers des colliders qui bloquent la ligne de vue.")] private LayerMask obstacleMask;
    

    private Transform player;

    [SerializeField] private AudioSource detectionSound;
    private bool playerWasDetected = false;

    public float ViewAngle => viewAngle;
    public float ViewDistance => viewDistance;
    public Vector3 EyePosition => eyePoint != null ? eyePoint.position : transform.position;
    public Transform Player => FindPlayer();
    public PlayerStealth PlayerCover
    {
        get
        {
            PlayerStealth cover = PlayerStealth.Instance;
            return cover != null && cover.transform == Player ? cover : null;
        }
    }

    private void Awake()
    {
        if (detectionSound == null)
            detectionSound = GetComponent<AudioSource>();
    }

    private Transform FindPlayer()
    {
        if (player != null)
            return player;

        if (PlayerStealth.Instance != null)
            player = PlayerStealth.Instance.transform;
        else
        {
            GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
            if (playerObject != null)
                player = playerObject.transform;
            else if (FindAnyObjectByType<S_HealthBar>() is S_HealthBar health)
                player = health.transform;
        }
        return player;
    }

    public bool IsPointInCone(Vector3 point)
    {
        Vector3 direction = point - EyePosition;
        direction.y = 0f;
        return direction.sqrMagnitude <= viewDistance * viewDistance &&
            Vector3.Angle(transform.forward, direction) <= viewAngle * 0.5f;
    }

    public bool HasLineOfSight(Vector3 point) =>
        !S_Physics_Extension.IsSightBlocked(EyePosition, point, obstacleMask);

    public void NotifyPlayerDetected()
    {
        if (playerWasDetected)
            return;

        playerWasDetected = true;
        if (detectionSound == null)
        {
            Debug.LogWarning($"EnemyDetection on {name} has no detection AudioSource assigned.", this);
            return;
        }

        if (detectionSound.clip == null)
        {
            Debug.LogWarning($"EnemyDetection on {name} has no detection audio clip assigned.", detectionSound);
            return;
        }

        detectionSound.Play();
    }

    public void NotifyPlayerLost()
    {
        playerWasDetected = false;
    }

    public Vector3 GetPlayerSightPoint(Transform target)
    {
        PlayerStealth cover = PlayerCover;
        return cover == null ? target.position :
            target.position + Vector3.up * (cover.IsCrouched ? -0.15f : 0.25f);
    }

    public bool CanSeePlayer(out Vector3 playerPosition)
    {
        playerPosition = default;
        Transform target = Player;
        PlayerStealth cover = PlayerCover;
        if (target == null || DecoyClone.IsActive || (cover != null && cover.IsHidden))
            return false;

        Vector3 sightPoint = GetPlayerSightPoint(target);
        if (!IsPointInCone(sightPoint) || !HasLineOfSight(sightPoint))
            return false;

        NotifyPlayerDetected();

        playerPosition = target.position;
        return true;
    }

    public bool CanSeeTarget(Transform target, out Vector3 targetPosition)
    {
        targetPosition = default;
        if (target == null || !IsPointInCone(target.position) || !HasLineOfSight(target.position))
            return false;

        targetPosition = target.position;
        return true;
    }
}
