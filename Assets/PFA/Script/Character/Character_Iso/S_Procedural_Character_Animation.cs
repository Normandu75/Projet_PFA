using UnityEngine;

[DefaultExecutionOrder(100)]
[RequireComponent(typeof(S_Character_Controller))]
public sealed class S_Procedural_Character_Animation : MonoBehaviour
{
    [SerializeField, Min(0f)] private float crouchDepth = 0.37f;
    [SerializeField, Min(0.01f)] private float poseResponse = 11f;

    public const float CloneWristContactTime = 0.36f;
    private const float CloneGestureDuration = 0.73f;
    private const float PickupDuration = 0.68f;
    private const float HitDuration = 0.42f;
    private const float MaxLookYaw = 52f;
    private const float BlockedPushPoseTime = 0.25f;
    private const float MinPushProgress = 0.08f;

    private static readonly HumanBodyBones[] PosedBones =
    {
        HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
        HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand
    };

    private readonly Transform[] bones = new Transform[(int)HumanBodyBones.LastBone];
    private readonly Quaternion[] baseRotations = new Quaternion[(int)HumanBodyBones.LastBone];

    private S_Character_Controller movement;
    private PlayerStealth stealth;
    private GrenadeThrow grenade;
    private Animator animator;
    private Transform hips;
    private Vector3 baseHipPosition;
    private Vector3 pickupPoint;
    private Vector3 hitDirection;
    private Vector3 leftPalmTarget;
    private Vector3 rightPalmTarget;
    private bool poseApplied;
    private float crouch;
    private float robot;
    private float aim;
    private float locomotionWeight;
    private float sprintWeight;
    private float pushWeight;
    private float blockedPushTime;
    private float headTurn;
    private float headTurnVelocity;
    private float torsoTurn;
    private float torsoTurnVelocity;
    private float pickupTime = PickupDuration;
    private float cloneTime = CloneGestureDuration;
    private float hitTime = HitDuration;

    public Vector3 RecoilVelocity =>
        hitDirection * (2.5f * (1f - Mathf.Clamp01(hitTime / 0.19f)));
    public bool IsPickingUp => pickupTime < PickupDuration;

    private void Awake()
    {
        movement = GetComponent<S_Character_Controller>();
        stealth = GetComponent<PlayerStealth>();
        grenade = GetComponent<GrenadeThrow>();
        animator = GetComponentInChildren<Animator>();

        if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.isHuman)
        {
            Debug.LogWarning("Character_Iso : un Animator humanoïde est requis pour les poses procédurales.", this);
            return;
        }

        foreach (HumanBodyBones bone in PosedBones)
            bones[(int)bone] = animator.GetBoneTransform(bone);

        hips = Bone(HumanBodyBones.Hips);
    }

    public void PlayPickup(Vector3 worldPoint)
    {
        if (!isActiveAndEnabled)
            return;

        pickupPoint = transform.InverseTransformPoint(worldPoint);
        pickupTime = 0f;
    }

    public void PlayCloneGesture()
    {
        cloneTime = 0f;
    }

    public void PlayHit()
    {
        if (!isActiveAndEnabled)
            return;

        hitDirection = -transform.forward;
        hitTime = 0f;
    }

    private void Update()
    {
        // Retire nos offsets avant la prochaine évaluation de l'Animator.
        RestoreBasePose();
        float dt = Time.deltaTime;
        pickupTime = Mathf.Min(pickupTime + dt, PickupDuration);
        cloneTime = Mathf.Min(cloneTime + dt, CloneGestureDuration);
        hitTime = Mathf.Min(hitTime + dt, HitDuration);
    }

    private void LateUpdate()
    {
        if (hips == null || !animator.isActiveAndEnabled)
            return;

        float dt = Time.deltaTime;
        float blend = 1f - Mathf.Exp(-poseResponse * dt);
        bool robotMode = S_Camera_Controller.instance != null && S_Camera_Controller.instance.robotMode;
        bool inLocker = stealth != null && stealth.ControlsLocked;
        bool lockerCrouch = inLocker && stealth.LockerCrouch;
        crouch = Mathf.Lerp(crouch, movement.IsCrouching || robotMode || lockerCrouch ? 1f : 0f, blend);
        robot = Mathf.Lerp(robot, robotMode && !inLocker ? 1f : 0f, blend);
        aim = Mathf.Lerp(aim, grenade != null && grenade.IsAiming && !robotMode && !inLocker ? 1f : 0f, blend);

        float time = movement.TurnTime;
        Vector3 direction = movement.SteeringDirection;
        bool lookingAhead = !robotMode && RecoilVelocity.sqrMagnitude <= 0.001f && direction.sqrMagnitude > 0.001f;
        float remainingYaw = lookingAhead ? Vector3.SignedAngle(transform.forward, direction, transform.up) : 0f;
        float settle = 1f - Mathf.SmoothStep(0f, 1f, (time - 0.30f) /
            (S_Character_Controller.TurnDuration - 0.30f));
        float torsoLead = Mathf.SmoothStep(0f, 1f, (time - 0.045f) / 0.12f);
        // Le regard suit le stick même avant le prochain pas physique et se recentre à mesure que le corps s'aligne.
        if (dt > 0f)
        {
            float lookTarget = Mathf.Clamp(remainingYaw, -MaxLookYaw, MaxLookYaw);
            float torsoTarget = Mathf.Clamp(remainingYaw, -17f, 17f) * torsoLead * settle;
            headTurn = Mathf.SmoothDamp(headTurn, lookTarget, ref headTurnVelocity, 0.045f, Mathf.Infinity, dt);
            torsoTurn = Mathf.SmoothDamp(torsoTurn, torsoTarget, ref torsoTurnVelocity, 0.055f, Mathf.Infinity, dt);
        }

        float pickup = inLocker ? 0f : Gesture(pickupTime, PickupDuration, 0.29f, 0.39f) * (1f - robot);
        float clone = inLocker ? 0f : Gesture(cloneTime, CloneGestureDuration, 0.24f, 0.44f) * (1f - robot);
        float hit = Gesture(hitTime, HitDuration, 0.065f, 0.095f);
        S_Pushable_Crate crate = movement.PushedCrate;
        bool tryingToPush = crate != null && movement.AllowsMovement && lookingAhead;
        blockedPushTime = tryingToPush && movement.PlanarSpeed < MinPushProgress
            ? Mathf.Min(blockedPushTime + dt, BlockedPushPoseTime)
            : 0f;
        bool pushing = tryingToPush && blockedPushTime < BlockedPushPoseTime;
        pushWeight = Mathf.Lerp(pushWeight, pushing ? 1f : 0f, blend);
        float push = pushWeight * (1f - Mathf.Max(Mathf.Max(pickup, clone), Mathf.Max(aim, hit))) * (1f - robot);
        float sprint = Mathf.InverseLerp(movement.walkSpeed, movement.runSpeed, movement.PlanarSpeed);
        locomotionWeight = Mathf.Lerp(locomotionWeight,
            Mathf.InverseLerp(0.12f, movement.walkSpeed, movement.PlanarSpeed), blend);
        sprintWeight = Mathf.Lerp(sprintWeight, sprint, blend);
        float clipSpeed = movement.PlanarSpeed < 0.12f ? 1f :
            Mathf.Clamp(movement.PlanarSpeed / Mathf.Lerp(1.95f, 3f, sprint), 0.45f, 1.45f);
        animator.speed = Mathf.Lerp(animator.speed, clipSpeed, blend);

        SaveBasePose();
        float stride = ApplyLowerBody(pickup, hit, push);
        ApplyTorso(locomotionWeight, sprintWeight, pickup, clone, hit, push);
        ApplyArms(stride, locomotionWeight, pickup, clone, hit, push, pushing ? crate : null);
    }

    private float ApplyLowerBody(float pickup, float hit, float push)
    {
        Transform leftFoot = Bone(HumanBodyBones.LeftFoot);
        Transform rightFoot = Bone(HumanBodyBones.RightFoot);
        Vector3 leftTarget = leftFoot != null ? leftFoot.position : transform.position;
        Vector3 rightTarget = rightFoot != null ? rightFoot.position : transform.position;
        float stride = Mathf.Clamp(Vector3.Dot(leftTarget - rightTarget, transform.forward) / 0.6f, -1f, 1f);
        float depth = Mathf.Max(crouch * crouchDepth, pickup * 0.28f);
        Vector3 hipsOffset = -transform.up * (depth + hit * 0.055f + push * 0.07f)
            + transform.forward * (push * 0.065f - depth * 0.31f - hit * 0.12f);
        hips.position += hipsOffset;

        Vector3 forward = transform.forward;
        // En marche et en course, les clips pilotent les appuis.
        float weight = Mathf.Clamp01(crouch + pickup + hit + push);
        SolveLimb(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            leftTarget, forward, weight);
        SolveLimb(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
            rightTarget, forward, weight);
        return stride;
    }

    private void ApplyTorso(float move, float sprint, float pickup, float clone, float hit, float push)
    {
        float effort = 18f + Mathf.Sin(Time.time * 7f) * 2f;
        float doorLean = stealth != null ? 10f * stealth.DoorReach : 0f;
        float bend = 17f * crouch + 26f * pickup + 4f * move + 7f * sprint - 18f * hit + effort * push + doorLean;
        float twist = torsoTurn + 8f * aim - 8f * pickup + 9f * clone;
        RotateBone(HumanBodyBones.Spine, bend, twist * 0.4f, 0f);
        RotateBone(HumanBodyBones.Chest, bend * 0.55f + 6f * robot, twist * 0.6f, 0f);
        float lookYaw = headTurn - torsoTurn;
        float neckYaw = Bone(HumanBodyBones.Neck) != null ? lookYaw * 0.42f : 0f;
        RotateBone(HumanBodyBones.Neck, 0f, neckYaw, 0f);
        RotateBone(HumanBodyBones.Head, 15f * robot + 17f * clone + 12f * pickup - 5f * hit,
            lookYaw - neckYaw - 8f * aim, 0f);
    }

    private void ApplyArms(float stride, float move, float pickup, float clone, float hit, float push, S_Pushable_Crate crate)
    {
        Transform left = Bone(HumanBodyBones.LeftUpperArm);
        Transform right = Bone(HumanBodyBones.RightUpperArm);
        Transform leftHand = Bone(HumanBodyBones.LeftHand);
        if (left == null || right == null || leftHand == null)
            return;

        Vector3 up = transform.up;
        Vector3 forward = transform.forward;
        Vector3 side = transform.right;
        Vector3 shoulderCenter = (left.position + right.position) * 0.5f;

        float screen = robot * (1f - hit);
        float aiming = grenade != null ? aim * (1f - Mathf.Max(pickup, clone)) * (1f - hit) : 0f;
        float watch = clone * (1f - hit);
        float reach = pickup * (1f - hit) * (1f - watch);
        float swing = stride * move * (1f - push) * (1f - Mathf.Max(aiming, Mathf.Max(watch, Mathf.Max(screen, hit))));
        RotateBone(HumanBodyBones.LeftUpperArm, 7f * swing, 0f, 0f);
        RotateBone(HumanBodyBones.RightUpperArm, -7f * swing * (1f - reach), 0f, 0f);
        Vector3 leftTarget = shoulderCenter + forward * 0.36f - up * 0.25f - side * 0.12f;
        Vector3 rightTarget = shoulderCenter + forward * 0.31f - up * 0.24f + side * 0.11f;
        float leftWeight = screen;
        float rightWeight = screen;

        if (aiming > 0f)
        {
            Vector3 direction = grenade.AimDirection;
            Vector3 supportHand = left.position + direction * 0.56f - up * 0.13f + side * 0.11f;
            Vector3 throwingHand = right.position + direction * 0.19f + up * 0.13f + side * 0.09f;
            BlendHandTarget(ref leftTarget, ref leftWeight, supportHand, aiming);
            BlendHandTarget(ref rightTarget, ref rightWeight, throwingHand, aiming);
        }

        if (watch > 0f)
        {
            Vector3 wrist = shoulderCenter + forward * 0.38f - up * 0.21f + side * 0.09f;
            BlendHandTarget(ref leftTarget, ref leftWeight, wrist, watch);
        }

        if (crate != null)
        {
            leftPalmTarget = crate.GetPalmTarget(left.position, movement.PushSurfaceNormal);
            rightPalmTarget = crate.GetPalmTarget(right.position, movement.PushSurfaceNormal);
        }

        if (push > 0f)
            BlendHandTarget(ref leftTarget, ref leftWeight, leftPalmTarget, push);

        SolveLimb(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            leftTarget, -side - up, leftWeight, false);
        RotateBone(HumanBodyBones.LeftHand, 5f * swing - 16f * watch - 23f * push, 20f * watch, 32f * watch);

        if (watch > 0f)
        {
            float lift = Mathf.Lerp(0.20f, 0.035f,
                Gesture(cloneTime, CloneGestureDuration, CloneWristContactTime, 0.41f));
            Vector3 tap = leftHand.position + up * lift + side * 0.035f;
            BlendHandTarget(ref rightTarget, ref rightWeight, tap, watch);
        }

        if (reach > 0f)
        {
            Vector3 grab = transform.TransformPoint(pickupPoint) + up * 0.13f;
            BlendHandTarget(ref rightTarget, ref rightWeight, grab, reach);
        }

        if (push > 0f)
            BlendHandTarget(ref rightTarget, ref rightWeight, rightPalmTarget, push);

        if (stealth != null && stealth.DoorReach > 0f)
            BlendHandTarget(ref rightTarget, ref rightWeight, stealth.DoorHandlePosition, stealth.DoorReach);

        SolveLimb(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            rightTarget, side - up, rightWeight, false);
        RotateBone(HumanBodyBones.RightHand,
            -5f * swing * (1f - reach) - 15f * aiming + 13f * watch - 23f * push, -10f * reach, 12f * hit);
    }

    private static void BlendHandTarget(ref Vector3 target, ref float weight, Vector3 next, float influence)
    {
        weight = weight * (1f - influence) + influence;
        target = Vector3.Lerp(target, next, influence / weight);
    }

    private void SolveLimb(HumanBodyBones rootBone, HumanBodyBones midBone, HumanBodyBones endBone,
        Vector3 target, Vector3 bendHint, float weight, bool keepEndRotation = true)
    {
        Transform root = Bone(rootBone);
        Transform mid = Bone(midBone);
        Transform end = Bone(endBone);
        if (root == null || mid == null || end == null || weight < 0.001f)
            return;

        // Triangle formé par les deux segments du membre. Le hint indique le côté du pli.
        target = Vector3.Lerp(end.position, target, weight);
        Quaternion endRotation = end.rotation;
        Vector3 offset = target - root.position;
        float firstLength = Vector3.Distance(root.position, mid.position);
        float secondLength = Vector3.Distance(mid.position, end.position);
        if (offset.sqrMagnitude < 0.000001f || Mathf.Min(firstLength, secondLength) < 0.001f)
            return;

        float distance = Mathf.Clamp(offset.magnitude,
            Mathf.Abs(firstLength - secondLength) + 0.001f, firstLength + secondLength - 0.001f);
        Vector3 direction = offset.normalized;
        Vector3 currentBend = Vector3.ProjectOnPlane(mid.position - root.position, direction);
        Vector3 bend = Vector3.ProjectOnPlane(
            Vector3.Lerp(currentBend.normalized, bendHint.normalized, weight), direction).normalized;
        if (bend.sqrMagnitude < 0.001f)
            bend = Vector3.ProjectOnPlane(transform.right, direction).normalized;
        if (bend.sqrMagnitude < 0.001f)
            bend = Vector3.ProjectOnPlane(transform.up, direction).normalized;

        float along = (firstLength * firstLength + distance * distance - secondLength * secondLength) /
            (2f * distance);
        float height = Mathf.Sqrt(Mathf.Max(0f, firstLength * firstLength - along * along));
        Vector3 jointOffset = direction * along + bend * height;
        root.rotation = Quaternion.FromToRotation(mid.position - root.position, jointOffset) * root.rotation;
        Vector3 endOffset = root.position + direction * distance - mid.position;
        mid.rotation = Quaternion.FromToRotation(end.position - mid.position, endOffset) * mid.rotation;
        if (keepEndRotation)
            end.rotation = endRotation;
    }

    private void RotateBone(HumanBodyBones bone, float pitch, float yaw, float roll)
    {
        Transform joint = Bone(bone);
        if (joint == null)
            return;

        Quaternion rotation = Quaternion.AngleAxis(yaw, transform.up)
            * Quaternion.AngleAxis(pitch, transform.right)
            * Quaternion.AngleAxis(roll, transform.forward);
        joint.rotation = rotation * joint.rotation;
    }

    private static float Gesture(float time, float duration, float attack, float release)
    {
        float rise = Mathf.SmoothStep(0f, 1f, time / attack);
        float fall = Mathf.SmoothStep(1f, 0f, (time - release) / (duration - release));
        return rise * fall;
    }

    private Transform Bone(HumanBodyBones bone) => bones[(int)bone];

    private void SaveBasePose()
    {
        baseHipPosition = hips.localPosition;
        foreach (HumanBodyBones bone in PosedBones)
        {
            Transform joint = Bone(bone);
            if (joint != null)
                baseRotations[(int)bone] = joint.localRotation;
        }
        poseApplied = true;
    }

    private void RestoreBasePose()
    {
        if (!poseApplied)
            return;

        hips.localPosition = baseHipPosition;
        foreach (HumanBodyBones bone in PosedBones)
        {
            Transform joint = Bone(bone);
            if (joint != null)
                joint.localRotation = baseRotations[(int)bone];
        }
        poseApplied = false;
    }

    private void OnDisable()
    {
        RestoreBasePose();
        if (animator != null)
            animator.speed = 1f;
    }
}
