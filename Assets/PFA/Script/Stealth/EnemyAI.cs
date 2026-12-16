using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(EnemyDetection))]
public class EnemyAI : MonoBehaviour
{
    // =====================================================================
    // RÉFÉRENCES
    // =====================================================================
    [Header("Références")]
    [SerializeField] private Animator animator;
    [SerializeField] private Transform alertLaunchPoint;
    private int _currentPatrolIndex = 0;
    // =====================================================================
    // Clone
    // =====================================================================
    [Header("Clone")]
    private Transform _cloneTarget;
    private Vector3 _cloneLastPosition;
    private bool _isDistractedByClone;
    [SerializeField] private float cloneStoppingDistance = 1.5f;
    // =====================================================================
    // PATROUILLE
    // =====================================================================
    [Header("Patrouille")]
    [SerializeField] private List<PatrolWaypoint> waypoints;
    // =====================================================================
    // DÉTECTION
    // =====================================================================
    [Header("Détection")]
    [Tooltip("Rayon de détection du joueur debout, même hors du cône.")]
    [SerializeField, Min(0.1f)] private float detectionRadius = 3f;
    [SerializeField, Range(0.1f, 1f)] private float crouchedDetectionRadius = 0.62f;
    [Tooltip("Autorise la vision au-delà du rayon de proximité, dans le cône d'EnemyDetection.")]
    [SerializeField] private bool detectBeyondProximity = true;
    [SerializeField] private bool showDetectionGizmo = true;
    private Transform _activeDecoy;
    private float _decoyStoppingDistance = 1.5f;
    private float _defaultStoppingDistance;
    private bool HasActiveDecoy =>
    _isInvestigatingDecoy && _activeDecoy != null;

    // =====================================================================
    // POURSUITE / ATTAQUE
    // =====================================================================
    [Header("Poursuite / Attaque")]
    [SerializeField] private float attackRange = 1.5f;
    [Tooltip("Temps de préparation avant de déclencher l'attaque.")]
    [SerializeField] private float attackAnimDuration = 1f;
    [SerializeField] private int attackDamage = 10;
    [SerializeField] private float attackCooldown = 1f;
    [Header("Rotation")]
    [SerializeField] private float detectionRotationSpeed = 720f;
    [SerializeField] private float attackRotationSpeed = 720f;
    [Tooltip(
        "Distance supplémentaire que le joueur peut parcourir " +
        "pendant la préparation de l'attaque."
    )]
    [SerializeField] private float attackMoveTolerance = 1f;
    [Tooltip("Temps passé à fouiller la dernière position recherchée.")]
    [SerializeField] private float loseTargetTime = 3f;
    private float attackTimer;
    private float attackCooldownTimer;
    private bool isPreparingAttack;
    private Transform attackTarget;

    // =====================================================================
    // DEBUG
    // =====================================================================
    [Header("Debug — forcer un état en Play Mode")]
    [SerializeField] private bool debugForceRoaming;
    [SerializeField] private bool debugForceChasing;

    // =====================================================================
    // LECTURE SEULE
    // =====================================================================
    [Header("Lecture seule")]
    [SerializeField] private EnemyState currentStateReadOnly;
    [SerializeField] private Light detectionLight;
    internal Light DetectionLight => detectionLight;

    // =====================================================================
    // BARRE D'ATTAQUE
    // =====================================================================
    [Header("Barre d'attaque")]
    [SerializeField] private Slider attackProgressBar;

    // =====================================================================
    // BARRE DE DÉTECTION
    // =====================================================================
    [Header("Barre de détection")]
    [SerializeField] private Slider detectionProgressBar;
    [Tooltip("Affiche la jauge si son objet et son composant Slider sont actifs.")]
    [SerializeField] private bool showDetectionSlider = true;
    [Header("Vitesses de détection")]
    [SerializeField, Min(0.01f)] private float flashlightDetectionTime = 3f;
    [SerializeField, Min(0.01f)] private float visionDetectionTime = 1.5f;
    [SerializeField, Min(0f)] private float suspicionHoldTime = 0.45f;
    [SerializeField, Min(0.01f)] private float detectionDecayTime = 2f;
    [SerializeField, Range(0.05f, 0.95f)] private float suspicionThreshold = 0.3f;
    private readonly HashSet<S_Field_Of_View> illuminatingBeams = new HashSet<S_Field_Of_View>();
    private Collider[] flashlightTargets;
    private float detectionProgress;
    private float lastExposureTime;
    private Vector3 suspicionPosition;
    private Graphic detectionFill;
    private CanvasGroup detectionSliderCanvas;

    // LUMIÈRE 
    [Header("Lumière de vision")]
    [SerializeField]
    private Color chasingLightColor =
        new Color(1f, 0.25f, 0.25f);
    // [SerializeField]
    // // private Color roamingLightColor =
    // //     new Color();
    [SerializeField] private float lightIntensity = 3f;

    // =====================================================================
    // VARIABLES INTERNES
    // =====================================================================
    private NavMeshAgent _agent;
    private bool applyAgentPosition;
    private bool stoppedAtDoor;
    private EnemyDetection _detection;
    private EnemyState _state = EnemyState.Roaming;
    private Transform _chaseTarget;
    private Vector3 _lastKnownPlayerPosition;
    private Coroutine _behaviourRoutine;
    private Coroutine _decoyRoutine;
    private bool _isInvestigatingDecoy;
    private HidingLocker witnessedLocker;
    private float investigationTimeLeft;
    private bool reachedInvestigationPoint;
    private float lockerCheckTime;
    private bool _prevDebugRoaming;
    private bool _prevDebugChasing;
    // =====================================================================
    // UNITY
    // =====================================================================
    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        _defaultStoppingDistance = _agent.stoppingDistance;
        if (TryGetComponent(out Rigidbody body))
        {
            // Le NavMesh pilote la pose, y compris pendant la fermeture d'une porte.
            body.useGravity = false;
            body.isKinematic = true;
        }
        _detection = GetComponent<EnemyDetection>();
        flashlightTargets = GetComponentsInChildren<Collider>(true);
        if (alertLaunchPoint == null)
            alertLaunchPoint = transform;
    }
    private void OnEnable()
    {
        applyAgentPosition = _agent.updatePosition;
        if (applyAgentPosition)
            _agent.updatePosition = false;

        EnemyManager.Instance?.Register(this);
    }
    private void OnDisable()
    {
        EnemyManager.Instance?.Unregister(this);
        StopBehaviourRoutine();
        if (applyAgentPosition && _agent != null)
        {
            if (_agent.isOnNavMesh)
                _agent.nextPosition = transform.position;
            _agent.updatePosition = true;
        }
        if (detectionSliderCanvas != null)
            detectionSliderCanvas.alpha = 0f;
    }
    private void Start()
    {
        if (detectionProgressBar != null)
        {
            if (!detectionProgressBar.TryGetComponent(out detectionSliderCanvas))
                detectionSliderCanvas = detectionProgressBar.gameObject.AddComponent<CanvasGroup>();
            detectionSliderCanvas.interactable = false;
            detectionSliderCanvas.blocksRaycasts = false;
            detectionProgressBar.minValue = 0f;
            detectionProgressBar.maxValue = 1f;
            detectionProgressBar.interactable = false;
            if (detectionProgressBar.fillRect != null)
                detectionFill = detectionProgressBar.fillRect.GetComponent<Graphic>();
        }

        ConfigureAttackProgressBar();
        StartPatrol();
    }

    private void Update()
    {
        UpdateAgentPosition();
        attackCooldownTimer = Mathf.Max(0f, attackCooldownTimer - Time.deltaTime);
        if (HasActiveDecoy)
            return;

        HandleDebugToggles();
        if (DecoyClone.IsActive)
        {
            if (!_isDistractedByClone)
                CheckForClone();
        }
        else if (_isDistractedByClone)
        {
            EndCloneDistraction();
        }

        switch (_state)
        {
            case EnemyState.Roaming:
            case EnemyState.Surveillance:
                UpdateDetectionProgress();
                break;
            case EnemyState.Chasing:
                TickChasing();
                break;
            case EnemyState.Distracted:
                TickInvestigation();
                break;
            case EnemyState.BreakingLocker:
                TickLockerInvestigation();
                break;
        }

        UpdateDetectionBar();
    }

    private void UpdateAgentPosition()
    {
        stoppedAtDoor = false;
        if (!applyAgentPosition || !_agent.isOnNavMesh)
            return;

        stoppedAtDoor = S_Enemy_Door_Blocker.TryLimitStep(
            transform.position, _agent.nextPosition, _agent, out Vector3 position);
        if (stoppedAtDoor)
        {
            _agent.nextPosition = position;
            _agent.velocity = Vector3.zero;
        }

        transform.position = position;
    }

    private void LateUpdate()
    {
        Camera mainCamera = Camera.main;
        if (mainCamera == null)
            return;
        FaceBarToCamera(attackProgressBar, mainCamera);
        if (detectionSliderCanvas != null && detectionSliderCanvas.alpha > 0f)
            FaceBarToCamera(detectionProgressBar, mainCamera);
    }
    private void FaceBarToCamera(Slider bar, Camera cam)
    {
        if (bar == null || !bar.gameObject.activeSelf)
            return;
        Canvas canvas = bar.GetComponentInParent<Canvas>();
        if (canvas != null && canvas.renderMode == RenderMode.WorldSpace)
            canvas.transform.LookAt(canvas.transform.position + cam.transform.forward, cam.transform.up);
    }

    // =====================================================================
    // DEBUG
    // =====================================================================
    private void HandleDebugToggles()
    {
        if (debugForceRoaming && !_prevDebugRoaming)
        {
            debugForceChasing = false;
            ReturnToPatrol();
        }
        else if (debugForceChasing && !_prevDebugChasing)
        {
            debugForceRoaming = false;
            Transform player = _detection.Player;
            if (player != null)
                BeginChase(player);
        }
        _prevDebugRoaming = debugForceRoaming;
        _prevDebugChasing = debugForceChasing;
    }

    private bool IsTargetInDetectionRadius(Transform target, out Vector3 targetPosition)
    {
        targetPosition = target != null ? target.position : Vector3.zero;
        return target != null &&
            (targetPosition - transform.position).sqrMagnitude <= detectionRadius * detectionRadius &&
            _detection.HasLineOfSight(targetPosition);
    }

    // =====================================================================
    // PATROUILLE
    // =====================================================================
    private void StartPatrol()
    {
        ResetDetectionProgress();
        StopBehaviourRoutine();
        ResetAttackProgressBar();
        _chaseTarget = null;
        witnessedLocker = null;
        _agent.stoppingDistance = _defaultStoppingDistance;
        SetAgentMovement(true, true);
        SetState(EnemyState.Roaming);
        _behaviourRoutine = StartCoroutine(PatrolRoutine());
    }
    private IEnumerator PatrolRoutine()
    {
        if (waypoints == null || waypoints.Count == 0)
        {
            Debug.LogWarning(
                $"[EnemyAI] {name} n'a aucun waypoint."
            );
            _behaviourRoutine = null;
            yield break;
        }
        while (_state == EnemyState.Roaming)
        {
            if (_currentPatrolIndex >= waypoints.Count)
                _currentPatrolIndex = 0;
            PatrolWaypoint wp =
                waypoints[_currentPatrolIndex];
            if (wp == null)
            {
                _currentPatrolIndex++;
                if (_currentPatrolIndex >= waypoints.Count)
                    _currentPatrolIndex = 0;
                yield return null;
                continue;
            }
            SetAgentMovement(true, true);
            if (!_agent.isOnNavMesh)
            {
                yield return null;
                continue;
            }
            _agent.ResetPath();
            bool destinationSet =
                _agent.SetDestination(
                    wp.transform.position
                );
            if (!destinationSet)
            {
                Debug.LogWarning(
                    $"[EnemyAI] {name} ne peut pas définir la destination " +
                    $"vers {wp.name}."
                );
                yield return null;
                continue;
            }
            while (_state == EnemyState.Roaming)
            {
                if (_agent.pathPending)
                {
                    yield return null;
                    continue;
                }
                if (_agent.pathStatus ==
                    NavMeshPathStatus.PathInvalid)
                {
                    Debug.LogWarning(
                        $"[EnemyAI] {name} chemin invalide vers {wp.name}."
                    );
                    break;
                }
                if (stoppedAtDoor || _agent.remainingDistance <=
                    _agent.stoppingDistance + 0.15f)
                {
                    break;
                }
                yield return null;
            }
            if (_state != EnemyState.Roaming)
                yield break;
            if (wp.waitTime > 0f)
            {
                yield return new WaitForSeconds(
                    wp.waitTime
                );
            }
            _currentPatrolIndex++;
            if (_currentPatrolIndex >= waypoints.Count)
                _currentPatrolIndex = 0;
        }
        _behaviourRoutine = null;
    }
    private void SetAgentMovement(bool moving, bool automaticRotation)
    {
        if (_agent.isOnNavMesh)
            _agent.isStopped = !moving;
        _agent.updateRotation = automaticRotation;
    }
    private void RotateTowardsPosition(
        Vector3 targetPosition,
        float rotationSpeed)
    {
        Vector3 direction =
            targetPosition - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;
        Quaternion targetRotation =
            Quaternion.LookRotation(direction);
        transform.rotation =
            Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            );
    }
    private void ReturnToPatrol()
    {
        if (!HasActiveDecoy)
            StartPatrol();
    }

    // =====================================================================
    // LEURRE / DISTRACTION
    // =====================================================================
   public void InvestigateDecoy(Transform decoy)
    {
        if (decoy == null || HasActiveDecoy)
            return;
        if (!_agent.isOnNavMesh)
            return;
        StopBehaviourRoutine();
        if (_decoyRoutine != null)
        {
            StopCoroutine(_decoyRoutine);
            _decoyRoutine = null;
        }
        // La grenade interrompt la poursuite et le soupçon.
        ResetAttackProgressBar();
        ResetDetectionProgress();
        // La grenade est prioritaire sur le clone.
        _isDistractedByClone = false;
        _cloneTarget = null;
        // Annule la poursuite du joueur.
        _chaseTarget = null;
        _activeDecoy = decoy;
        _isInvestigatingDecoy = true;
        witnessedLocker = null;
        SetState(EnemyState.Distracted);
        // Arrête l'ancien déplacement.
        _agent.isStopped = false;
        _agent.updateRotation = true;
        _agent.ResetPath();
        _decoyRoutine = StartCoroutine(
            InvestigateDecoyRoutine()
        );
    }
    private IEnumerator InvestigateDecoyRoutine()
    {
        while (HasActiveDecoy)
        {
            if (!_agent.isOnNavMesh)
            {
                yield return null;
                continue;
            }
            // Recherche la position actuelle de la grenade.
            if (NavMesh.SamplePosition(
                _activeDecoy.position,
                out NavMeshHit hit,
                5f,
                NavMesh.AllAreas))
            {
                float distance = Vector3.Distance(
                    transform.position,
                    hit.position
                );
                if (distance > _decoyStoppingDistance)
                {
                    // Suit la grenade pendant qu'elle roule.
                    _agent.isStopped = false;
                    _agent.updateRotation = true;
                    _agent.SetDestination(hit.position);
                }
                else
                {
                    // Arrivé à proximité : regarde la grenade.
                    _agent.isStopped = true;
                    RotateTowardsPosition(
                        _activeDecoy.position,
                        detectionRotationSpeed
                    );
                }
            }
            yield return null;
        }
        _decoyRoutine = null;
    }
    public void StopInvestigatingDecoy(Transform decoy)
    {
        if (!_isInvestigatingDecoy || _activeDecoy != decoy)
            return;
        _isInvestigatingDecoy = false;
        _activeDecoy = null;
        if (_decoyRoutine != null)
        {
            StopCoroutine(_decoyRoutine);
            _decoyRoutine = null;
        }
        if (_agent.isOnNavMesh)
        {
            _agent.isStopped = false;
            _agent.ResetPath();
        }
        _agent.stoppingDistance = _defaultStoppingDistance;
        ReturnToPatrol();
    }

    // =====================================================================
    // DÉTECTION / CHASE
    // =====================================================================
    public void OnAlerted(Vector3 lastKnownPlayerPosition)
    {
        if (HasActiveDecoy || DecoyClone.IsActive ||
            _state == EnemyState.Chasing || _state == EnemyState.BreakingLocker)
            return;

        Transform player = _detection.Player;
        if (CanTrackPlayer(player))
            BeginChase(player);
        else
            BeginInvestigation(lastKnownPlayerPosition);
    }

    public void OnSpottedBy(Transform observer)
    {
        if (observer != null)
            OnAlerted(observer.position);
    }

    private void BeginChase(Transform player)
    {
        PlayerStealth cover = _detection.PlayerCover;
        if ((cover != null && cover.IsHidden) || S_Enemy_Door_Blocker.Separates(transform.position, player.position))
            return;

        _chaseTarget = player;
        _lastKnownPlayerPosition = player.position;
        witnessedLocker = cover != null && cover.LockerCrouch ? cover.EnteringLocker : null;
        StopBehaviourRoutine();
        ResetAttackProgressBar();
        detectionProgress = 0f;
        _agent.stoppingDistance = _defaultStoppingDistance;
        SetState(EnemyState.Chasing);
        SetAgentMovement(true, true);
        if (_agent.isOnNavMesh)
            _agent.SetDestination(player.position);
    }

    private bool CanTrackPlayer(Transform player) => !DecoyClone.IsActive && GetPlayerExposure(player) > 0f;

    private void TickChasing()
    {
        if (_isDistractedByClone)
        {
            TickCloneDistraction();
            return;
        }

        PlayerStealth cover = _detection.PlayerCover;
        bool witnessedEntry = IsWitnessedLockerOccupied(cover);
        if (witnessedEntry && cover.IsHidden)
        {
            BeginInvestigation(witnessedLocker.EntryPosition, EnemyState.BreakingLocker);
            return;
        }

        Transform player = _chaseTarget;
        if (!CanTrackPlayer(player))
        {
            if (witnessedEntry)
                BeginInvestigation(witnessedLocker.EntryPosition, EnemyState.BreakingLocker);
            else
                BeginInvestigation(_lastKnownPlayerPosition);
            return;
        }

        _lastKnownPlayerPosition = player.position;
        witnessedLocker = cover != null && cover.LockerCrouch ? cover.EnteringLocker : null;

        if (isPreparingAttack)
        {
            TickAttackPreparation();
            return;
        }

        if (Vector3.Distance(transform.position, player.position) <= attackRange && attackCooldownTimer <= 0f)
        {
            BeginAttackPreparation(player);
            return;
        }

        SetAgentMovement(true, true);
        if (_agent.isOnNavMesh)
            _agent.SetDestination(player.position);
    }

    private void BeginInvestigation(Vector3 position, EnemyState state = EnemyState.Distracted)
    {
        StopBehaviourRoutine();
        ResetAttackProgressBar();
        detectionProgress = 0f;
        _chaseTarget = null;
        _lastKnownPlayerPosition = position;
        reachedInvestigationPoint = false;
        lockerCheckTime = 0f;
        if (state != EnemyState.BreakingLocker)
            witnessedLocker = null;

        _agent.stoppingDistance = Mathf.Max(_defaultStoppingDistance, 0.65f);
        investigationTimeLeft = loseTargetTime + Vector3.Distance(transform.position, position) /
            Mathf.Max(1f, _agent.speed) + 2f;
        SetState(state);
        SetAgentMovement(true, true);
        if (_agent.isOnNavMesh)
        {
            _agent.ResetPath();
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, 3f, _agent.areaMask))
                _agent.SetDestination(hit.position);
        }
    }

    private bool ReachedInvestigationPoint()
    {
        return stoppedAtDoor || !_agent.isOnNavMesh || (!_agent.pathPending &&
            (!_agent.hasPath || _agent.remainingDistance <= _agent.stoppingDistance + 0.15f));
    }

    private void TickInvestigation()
    {
        Transform player = _detection.Player;
        if (CanTrackPlayer(player))
        {
            BeginChase(player);
            return;
        }

        if (!reachedInvestigationPoint && ReachedInvestigationPoint())
        {
            reachedInvestigationPoint = true;
            investigationTimeLeft = Mathf.Min(investigationTimeLeft, loseTargetTime);
            SetAgentMovement(false, false);
        }

        if (reachedInvestigationPoint)
            transform.Rotate(0f, 75f * Time.deltaTime, 0f, Space.World);

        investigationTimeLeft -= Time.deltaTime;
        if (investigationTimeLeft <= 0f)
            ReturnToPatrol();
    }

    private void TickLockerInvestigation()
    {
        PlayerStealth cover = _detection.PlayerCover;
        if (!IsWitnessedLockerOccupied(cover) || DecoyClone.IsActive)
        {
            BeginInvestigation(_lastKnownPlayerPosition);
            return;
        }

        investigationTimeLeft -= Time.deltaTime;
        if (investigationTimeLeft <= 0f)
        {
            ReturnToPatrol();
            return;
        }

        Vector3 outside = witnessedLocker.EntryPosition;
        Vector3 offset = outside - transform.position;
        offset.y = 0f;
        if (offset.sqrMagnitude > 1.6f * 1.6f || !_detection.HasLineOfSight(outside + Vector3.up))
            return;

        SetAgentMovement(false, false);
        RotateTowardsPosition(witnessedLocker.Position, detectionRotationSpeed);
        if (!cover.IsHidden)
            return;

        lockerCheckTime += Time.deltaTime;
        if (lockerCheckTime >= 0.65f)
        {
            witnessedLocker.Break();
            BeginInvestigation(outside);
        }
    }

    private bool IsWitnessedLockerOccupied(PlayerStealth cover)
    {
        return witnessedLocker != null && cover != null &&
            (cover.EnteringLocker == witnessedLocker || (cover.IsHidden && cover.CurrentLocker == witnessedLocker));
    }

    // =====================================================================

    // ATTAQUE

    // =====================================================================

    private void BeginAttackPreparation(

        Transform player)

    {

        if (player == null)

       return;

        if (isPreparingAttack)

            return;

        if (attackCooldownTimer > 0f)

            return;

        isPreparingAttack = true;

        attackTarget = player;

        attackTimer = 0f;

        SetAgentMovement(false, false);

        if (attackProgressBar != null)

        {

          attackProgressBar.gameObject.SetActive(

                true

            );

        }

        RotateTowardsPlayer(player);

    }

    private void TickAttackPreparation()
    {
        if (attackTarget == null ||
            Vector3.Distance(transform.position, attackTarget.position) > attackRange + attackMoveTolerance ||
            !_detection.HasLineOfSight(_detection.GetPlayerSightPoint(attackTarget)))
        {
            ResetAttackProgressBar();
            SetAgentMovement(true, true);
            return;
        }

        SetAgentMovement(false, false);
        RotateTowardsPlayer(attackTarget);
        attackTimer += Time.deltaTime;
        UpdateAttackProgressBar();

        if (attackTimer >= attackAnimDuration)
        {
            DealDamageToPlayer();
            attackCooldownTimer = attackCooldown;
            ResetAttackProgressBar();
            SetAgentMovement(true, true);
        }
    }

    private void RotateTowardsPlayer(

        Transform target)

    {

        if (target == null)

            return;

        Vector3 direction =

            target.position -

            transform.position;

        direction.y = 0f;

        if (direction.sqrMagnitude <

            0.001f)

        {

            return;

        }

        Quaternion targetRotation =

            Quaternion.LookRotation(

                direction

            );

        transform.rotation =

            Quaternion.RotateTowards(

                transform.rotation,

                targetRotation,

                attackRotationSpeed *

                Time.deltaTime

            );

    }

    private void DealDamageToPlayer()

    {

        Transform target =
            attackTarget != null
                ? attackTarget
                : _chaseTarget;
        if (target == null)
            return;
        S_HealthBar playerHealth =
        target.GetComponentInParent<S_HealthBar>();
        if (playerHealth != null)
        {
            playerHealth.TakeDamage(
                attackDamage
            );
            Debug.Log(
                "Enemy attacks player : -" +
                attackDamage
            );
        }
        else
        {
            PlayerHealth modernPlayerHealth =
                target.GetComponentInParent<PlayerHealth>();
            if (modernPlayerHealth != null)
            {
                modernPlayerHealth.TakeDamage(attackDamage);
                Debug.Log(
                    "Enemy attacks player : -" +
                    attackDamage
                );
                return;
            }
            Debug.LogWarning(
                "Aucun composant de santé trouvé sur la cible de l'ennemi."
            );
        }
    }
    // =====================================================================
    // BARRE D'ATTAQUE
    // =====================================================================
    private void ConfigureAttackProgressBar()

    {

        if (attackProgressBar == null)

            return;

        attackProgressBar.minValue = 0f;

        attackProgressBar.maxValue = 1f;

        ResetAttackProgressBar();

    }

    private void UpdateAttackProgressBar()

    {

        if (attackProgressBar == null)

            return;

        if (attackAnimDuration <= 0f)

        {

            attackProgressBar.value = 1f;

            return;

        }

        attackProgressBar.value =

            Mathf.Clamp01(

                attackTimer /

                attackAnimDuration

            );

    }

    private void ResetAttackProgressBar()
    {
        attackTimer = 0f;
        isPreparingAttack = false;
        attackTarget = null;
        if (attackProgressBar != null)
        {
            attackProgressBar.value = 0f;
            attackProgressBar.gameObject.SetActive(
                false
            );
        }
    }

    // =====================================================================

    // COROUTINE

    // =====================================================================

    private void StopBehaviourRoutine()
    {
        if (_behaviourRoutine == null)
            return;
        StopCoroutine(
            _behaviourRoutine
        );
        _behaviourRoutine = null;
    }

    // =====================================================================
    // ÉTAT
    // =====================================================================

    private void SetState(
        EnemyState newState)
    {
        _state = newState;
        currentStateReadOnly = newState;
        UpdateDetectionLight(
            newState
        );
    }

    private void UpdateDetectionLight(EnemyState state)

    {

        if (detectionLight == null)

            return;

        // Lumière uniquement pendant la poursuite.

        bool isChasing = state == EnemyState.Chasing || state == EnemyState.BreakingLocker;
        detectionLight.enabled = isChasing;
        if (isChasing)
        {
            detectionLight.color = chasingLightColor;
            detectionLight.intensity = lightIntensity;
        }
    }

    // =====================================================================
    // GIZMOS
    // =====================================================================

    private void OnDrawGizmosSelected()

    {

        if (showDetectionGizmo)

        {

            Gizmos.color = Color.yellow;

            Gizmos.DrawWireSphere(

                transform.position,

                detectionRadius

            );

        }

        Gizmos.color = Color.red;

        Gizmos.DrawWireSphere(

            transform.position,

            attackRange

        );

    }

    // =====================================================================

    // CLONE

    // =====================================================================

    private void CheckForClone()

    {

        if (!DecoyClone.IsActive || _isDistractedByClone)

            return;

        Transform clone = DecoyClone.Target;

        if (clone == null)

            return;

        bool canSeeClone = _detection.CanSeeTarget(

            clone,

            out Vector3 clonePosition

        );

        bool isNearby = IsTargetInDetectionRadius(

            clone,

            out Vector3 nearbyPosition

        );

        if (!canSeeClone && !isNearby)

            return;

        OnCloneDetected(clone);

    }    

    private void OnCloneDetected(Transform clone)

    {

        if (HasActiveDecoy)

            return;

        if (clone == null)

            return;

        StopBehaviourRoutine();

        ResetAttackProgressBar();
        ResetDetectionProgress();

        if (_decoyRoutine != null)

        {

            StopCoroutine(_decoyRoutine);

            _decoyRoutine = null;

        }

        _isInvestigatingDecoy = false;

        _cloneTarget = clone;

        _isDistractedByClone = true;

        SetState(EnemyState.Chasing);

        SetAgentMovement(true, true);

        if (_agent.isOnNavMesh &&

            NavMesh.SamplePosition(

                clone.position,

                out NavMeshHit hit,

                3f,

                NavMesh.AllAreas))

        {

            _agent.ResetPath();

            _agent.SetDestination(hit.position);

        }

    }

   private void TickCloneDistraction()

    {

        if (_cloneTarget == null)

        {

            EndCloneDistraction();

            return;

        }

        if (!_agent.isOnNavMesh)

            return;

        Vector3 clonePosition = _cloneTarget.position;

        if (!NavMesh.SamplePosition(

            clonePosition,

            out NavMeshHit hit,

            3f,

            NavMesh.AllAreas))

            return;

        _agent.stoppingDistance = cloneStoppingDistance;

        if (!_agent.pathPending &&

            _agent.hasPath &&

            _agent.remainingDistance <=

            _agent.stoppingDistance + 0.15f)

        {

            SetAgentMovement(false, false);

            _agent.ResetPath();

            RotateTowardsPosition(

                clonePosition,

                detectionRotationSpeed

            );

            return;

        }

        SetAgentMovement(true, true);

        _agent.SetDestination(hit.position);

    }

    private void EndCloneDistraction()

    {

        if (HasActiveDecoy)

            return;

        _cloneTarget = null;

        _isDistractedByClone = false;

        ResetAttackProgressBar();

        ReturnToPatrol();

    }

    public void SetObservedBy(S_Field_Of_View beam, bool illuminated)
    {
        if (illuminated)
            illuminatingBeams.Add(beam);
        else
            illuminatingBeams.Remove(beam);
    }

    private bool TryGetFlashlightOrigin(out Vector3 position)
    {
        position = default;
        float closest = float.PositiveInfinity;
        foreach (S_Field_Of_View beam in illuminatingBeams)
        {
            if (beam == null || !beam.IsIlluminating(this, flashlightTargets))
                continue;

            Vector3 origin = beam.ViewOrigin;
            float distance = (origin - transform.position).sqrMagnitude;
            if (distance < closest)
            {
                position = origin;
                closest = distance;
            }
        }
        return !float.IsPositiveInfinity(closest);
    }

    private float GetPlayerExposure(Transform player)
    {
        PlayerStealth cover = _detection.PlayerCover;
        if (player == null || (cover != null && cover.IsHidden))
        {
            _detection.NotifyPlayerLost();
            return 0f;
        }

        bool crouched = cover != null && cover.IsCrouched;
        float radius = detectionRadius * (crouched ? crouchedDetectionRadius : 1f);
        float distance = Vector3.Distance(transform.position, player.position);
        Vector3 sightPoint = _detection.GetPlayerSightPoint(player);
        bool inCone = _detection.IsPointInCone(sightPoint);
        if ((distance > radius && (!detectBeyondProximity || !inCone)) ||
            S_Enemy_Door_Blocker.Separates(transform.position, player.position) ||
            !_detection.HasLineOfSight(sightPoint))
        {
            _detection.NotifyPlayerLost();
            return 0f;
        }

        _detection.NotifyPlayerDetected();
        float distanceWeight = Mathf.Lerp(1.35f, 0.75f, Mathf.InverseLerp(0f, radius, distance));
        float postureWeight = crouched ? 0.7f : 1f;
        float directionWeight = inCone ? 1f : 0.75f;
        return distanceWeight * postureWeight * directionWeight / Mathf.Max(0.01f, visionDetectionTime);
    }

    private void UpdateDetectionProgress()
    {
        if (DecoyClone.IsActive || debugForceRoaming)
        {
            if (_state == EnemyState.Surveillance)
                ReturnToPatrol();
            else
                ResetDetectionProgress();
            return;
        }

        Transform player = _detection.Player;
        float playerExposure = GetPlayerExposure(player);

        bool illuminated = TryGetFlashlightOrigin(out Vector3 beamOrigin);
        float beamExposure = illuminated ? 1f / Mathf.Max(0.01f, flashlightDetectionTime) : 0f;
        float rate = Mathf.Max(playerExposure, beamExposure);
        if (rate > 0f)
        {
            lastExposureTime = Time.time;
            suspicionPosition = playerExposure > 0f ? player.position : beamOrigin;
        }
        else if (Time.time >= lastExposureTime + suspicionHoldTime)
        {
            rate = -1f / Mathf.Max(0.01f, detectionDecayTime);
        }

        detectionProgress = Mathf.Clamp01(detectionProgress + rate * Time.deltaTime);
        if (detectionProgress >= 1f)
        {
            if (playerExposure > 0f)
                BeginChase(player);
            else
                BeginInvestigation(suspicionPosition);
            return;
        }

        if (_state == EnemyState.Roaming && detectionProgress >= suspicionThreshold)
        {
            StopBehaviourRoutine();
            SetAgentMovement(false, false);
            SetState(EnemyState.Surveillance);
        }
        if (_state == EnemyState.Surveillance)
        {
            if (detectionProgress <= 0f)
                ReturnToPatrol();
            else
                RotateTowardsPosition(suspicionPosition, detectionRotationSpeed);
        }
    }

    private void UpdateDetectionBar()
    {
        if (detectionProgressBar == null || detectionSliderCanvas == null)
            return;

        bool alerted = !_isDistractedByClone && (_state == EnemyState.Chasing ||
            _state == EnemyState.Distracted || _state == EnemyState.BreakingLocker);
        float value = alerted ? 1f : detectionProgress;
        bool visible = showDetectionSlider && detectionProgressBar.isActiveAndEnabled && value > 0f && !isPreparingAttack;
        detectionSliderCanvas.alpha = visible ? 1f : 0f;
        if (!visible)
            return;
        detectionProgressBar.SetValueWithoutNotify(value);
        if (detectionFill != null)
            detectionFill.color = alerted ? chasingLightColor :
                Color.Lerp(new Color(1f, 0.84f, 0.38f), new Color(1f, 0.45f, 0.16f), detectionProgress);
    }

    private void ResetDetectionProgress()
    {
        detectionProgress = 0f;
        _detection.NotifyPlayerLost();
        if (detectionProgressBar != null)
            detectionProgressBar.SetValueWithoutNotify(0f);
        if (detectionSliderCanvas != null)
            detectionSliderCanvas.alpha = 0f;
    }

}
