using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class CityThirdPersonController : MonoBehaviour
{
    [Header("Movement")]
    [Min(0.1f)] public float walkSpeed = 2f;
    [Min(0.1f)] public float runSpeed = 5.5f;
    [Min(0.1f)] public float acceleration = 12f;
    [Min(0.01f)] public float turnSmoothTime = 0.12f;
    [Header("Ground and jump")]
    public LayerMask groundLayers = ~0;
    [Min(0f)] public float jumpHeight = 1.15f;
    public float gravity = -22f;
    [Min(0f)] public float coyoteTime = 0.12f;
    [Min(0f)] public float jumpBufferTime = 0.12f;
    [Header("References")]
    public Transform view;
    public Animator animator;
    [Tooltip("Disable for AI characters so keyboard/gamepad controls only the player.")]
    public bool readPlayerInput = true;

    [Header("Shoot dodge")]
    public float diveSpeed = 7.5f;
    public float diveLift = 4.5f;
    public float proneDuration = 1.4f;
    public float recoveryDuration = 0.85f;
    public AnimationClip getUpLeft, getUpRight, getUpForward, getUpBackward;
    public enum RecoveryDirection { Left, Right, Forward, Backward }
    public RecoveryDirection SelectedRecoveryDirection { get; private set; }
    public AnimationClip SelectedRecoveryClip => SelectedRecoveryDirection == RecoveryDirection.Left ? getUpLeft :
        SelectedRecoveryDirection == RecoveryDirection.Right ? getUpRight :
        SelectedRecoveryDirection == RecoveryDirection.Backward ? getUpBackward : getUpForward;
    [Min(0.05f)] public float anticipationDuration = 0.16f;
    [Min(0.05f)] public float landingDuration = 0.3f;
    public enum DodgeState { Standing, Diving, Prone, Recovering, Anticipating, Landing }
    public DodgeState Stance { get; private set; }
    public bool IsDodging => Stance != DodgeState.Standing;
    public float PoseBlend { get; private set; }
    public Vector3 DiveDirection { get; private set; }
    public bool FaceView { get; set; }
    public float StanceTime { get; private set; }
    public float SimulationDeltaTime { get; private set; }
    public float DodgePhase { get; private set; }
    public float RecoveryProgress => Stance == DodgeState.Recovering ? Mathf.Clamp01(StanceTime / Mathf.Max(0.1f, recoveryDuration)) : 0f;
    public bool HasDodgeAnimations { get; private set; }
    public float DodgeYaw { get; private set; }
    public float DodgeRoll { get; private set; }

    public bool IsGrounded { get; private set; }
    public Vector3 GroundNormal { get; private set; } = Vector3.up;
    public Vector3 Velocity { get; private set; }
    public float VerticalSpeed => verticalSpeed;
    public CharacterController Capsule => capsule;

    private CityPlayerCombat combat;
    private bool hasWeaponAnimationState;
    private CharacterController capsule;
    private Vector3 horizontalVelocity;
    private float verticalSpeed, turnVelocity, coyoteRemaining, bufferedJump, fallingTime;
    private bool initialized;
    private float locomotionSign = 1f;
    private bool inputOverride;
    private Vector2 overrideMove;
    private bool overrideSprint, overrideJump;
    private bool worldSpaceOverride;
    private readonly RaycastHit[] groundHits = new RaycastHit[16];
    private readonly Collider[] clearanceHits = new Collider[24];
    private float standingHeight, standingStep;
    private Vector3 standingCenter;
    private static readonly int AnticipationId = Animator.StringToHash("Base Layer.Dodge Anticipation");
    private static readonly int FlightId = Animator.StringToHash("Base Layer.Dodge Flight");
    private static readonly int LandingId = Animator.StringToHash("Base Layer.Dodge Landing");
    private static readonly int ProneId = Animator.StringToHash("Base Layer.Dodge Prone");
    private static readonly int LocomotionId = Animator.StringToHash("Base Layer.Idle Walk Run Blend");
    private static readonly int SpeedId = Animator.StringToHash("Speed");
    private static readonly int MotionId = Animator.StringToHash("MotionSpeed");
    private static readonly int GroundedId = Animator.StringToHash("Grounded");
    private static readonly int JumpId = Animator.StringToHash("Jump");
    private static readonly int FallId = Animator.StringToHash("FreeFall");

    private void Awake() { Initialize(); }

    private void Initialize()
    {
        if (initialized) return;
        capsule = GetComponent<CharacterController>();
        combat = GetComponent<CityPlayerCombat>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (view == null && Camera.main != null) view = Camera.main.transform;
        standingHeight = capsule.height; standingCenter = capsule.center; standingStep = capsule.stepOffset;
        HasDodgeAnimations = animator != null && animator.runtimeAnimatorController != null && animator.HasState(0, AnticipationId);
        hasWeaponAnimationState = animator != null && animator.HasState(0, Animator.StringToHash("Base Layer.Weapon Aim Locomotion"));
        initialized = true;
    }

    private void Update()
    {
        Vector2 move = Vector2.zero; bool sprint = false, jump = false, dodge = false;
        if (inputOverride) { move = overrideMove; sprint = overrideSprint; jump = overrideJump; overrideJump = false; }
        else if (readPlayerInput)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                move = new Vector2((keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1f : 0f),
                    (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1f : 0f));
                sprint = !(keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed);
                dodge = keyboard.leftShiftKey.wasPressedThisFrame || keyboard.rightShiftKey.wasPressedThisFrame;
                jump = keyboard.spaceKey.wasPressedThisFrame;
            }
            Gamepad pad = Gamepad.current;
            if (pad != null)
            {
                Vector2 stick = pad.leftStick.ReadValue();
                if (stick.sqrMagnitude > move.sqrMagnitude) { move = stick; sprint = !pad.leftShoulder.isPressed; }
                dodge |= pad.rightShoulder.wasPressedThisFrame;
                jump |= pad.buttonSouth.wasPressedThisFrame;
            }
        }
        if (dodge && !inputOverride) TryStartDive(move);
        Simulate(move, sprint, jump, Time.deltaTime);
    }

    // Also supports scripted movement and repeatable controller verification.
    public void SetInputOverride(Vector2 move, bool sprint = false, bool jump = false)
    {
        inputOverride = true; worldSpaceOverride = false; overrideMove = move; overrideSprint = sprint; overrideJump |= jump;
    }
    public void SetWorldInputOverride(Vector3 direction, bool sprint = false, bool jump = false)
    {
        inputOverride = true; worldSpaceOverride = true;
        overrideMove = Vector2.ClampMagnitude(new Vector2(direction.x, direction.z), 1f);
        overrideSprint = sprint; overrideJump |= jump;
    }
    public void ClearInputOverride() { inputOverride = false; worldSpaceOverride = false; overrideJump = false; }

    public void Simulate(Vector2 input, bool sprint, bool jump, float deltaTime)
    {
        Initialize();
        if (!capsule.enabled || deltaTime <= 0f) return;
        deltaTime = Mathf.Min(deltaTime, 0.05f);
        SimulationDeltaTime = deltaTime;
        Vector2 move = Vector2.ClampMagnitude(input, 1f);
        ProbeGround();
        if (IsDodging) { SimulateDodge(deltaTime); UpdateAnimator(Vector2.zero, deltaTime); return; }
        coyoteRemaining = IsGrounded ? coyoteTime : Mathf.Max(0f, coyoteRemaining - deltaTime);
        bufferedJump = jump ? jumpBufferTime : Mathf.Max(0f, bufferedJump - deltaTime);
        bool jumped = (jump || bufferedJump > 0f) && (IsGrounded || coyoteRemaining > 0f);
        if (jumped)
        {
            verticalSpeed = Mathf.Sqrt(2f * Mathf.Abs(gravity) * jumpHeight);
            bufferedJump = coyoteRemaining = 0f; IsGrounded = false;
        }
        else if (IsGrounded && verticalSpeed < 0f) verticalSpeed = -2.5f;

        Vector3 forward = !worldSpaceOverride && view != null ? view.forward : Vector3.forward;
        forward.y = 0f; forward.Normalize();
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 desired = (forward * move.y + right * move.x) * (sprint ? runSpeed : walkSpeed);
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, desired, acceleration * deltaTime);
        if (move.sqrMagnitude > 0.01f || FaceView)
        {
            Vector3 facing = desired;
            locomotionSign = 1f;
            if (FaceView)
            {
                Vector3 aimForward = view != null ? Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized : forward;
                // Let the pelvis follow travel; walk backwards rather than twist the waist 180 degrees.
                if ((combat != null && combat.UsesWeaponLocomotion) || desired.sqrMagnitude < 0.05f) facing = aimForward;
                else if (Vector3.Dot(desired.normalized, aimForward) < -0.15f)
                { facing = -desired; locomotionSign = -1f; }
            }
            float angle = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, Mathf.SmoothDampAngle(transform.eulerAngles.y, angle, ref turnVelocity, turnSmoothTime, Mathf.Infinity, deltaTime), 0f);
        }
        Vector3 displacement = horizontalVelocity;
        if (IsGrounded) displacement = Vector3.ProjectOnPlane(horizontalVelocity, GroundNormal).normalized * horizontalVelocity.magnitude;
        verticalSpeed = Mathf.Max(verticalSpeed + gravity * deltaTime, -45f);
        displacement.y += verticalSpeed;
        Vector3 before = transform.position;
        CollisionFlags flags = capsule.Move(displacement * deltaTime);
        if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0f;
        Velocity = (transform.position - before) / deltaTime;
        if (!jumped) { SnapToGround(); ProbeGround(); }
        fallingTime = IsGrounded ? 0f : fallingTime + deltaTime;
        UpdateAnimator(move, deltaTime);
    }

    private void UpdateAnimator(Vector2 move, float deltaTime)
    {
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            if (HasDodgeAnimations && IsDodging) animator.SetFloat(PhaseParameter(Stance), DodgePhase);
            float actualSpeed = IsDodging ? 0f : new Vector2(Velocity.x, Velocity.z).magnitude;
            animator.SetFloat(SpeedId, actualSpeed, 0.12f, deltaTime);
            animator.SetFloat(MotionId, Mathf.Lerp(0.75f, 1f, move.magnitude) * locomotionSign);
            if (hasWeaponAnimationState)
            {
                bool weaponAim = combat != null && combat.UsesWeaponLocomotion && combat.IsAiming;
                animator.SetBool("WeaponAiming", weaponAim && !IsDodging);
                Vector3 local = transform.InverseTransformDirection(new Vector3(Velocity.x, 0f, Velocity.z));
                float speed = local.magnitude;
                float radius = speed <= walkSpeed ? speed / Mathf.Max(0.1f, walkSpeed) :
                    1f + Mathf.Clamp01((speed - walkSpeed) / Mathf.Max(0.1f, runSpeed - walkSpeed));
                Vector3 direction = speed > 0.01f ? local / speed * radius : Vector3.zero;
                animator.SetFloat("WeaponMoveX", direction.x, 0.08f, deltaTime);
                animator.SetFloat("WeaponMoveY", direction.z, 0.08f, deltaTime);
            }
            animator.SetBool(GroundedId, IsGrounded);
            animator.SetBool(JumpId, !IsDodging && !IsGrounded && verticalSpeed > 0f);
            animator.SetBool(FallId, !IsDodging && !IsGrounded && fallingTime > 0.15f && verticalSpeed <= 0f);
        }
    }

    public bool TryStartDive(Vector2 input)
    {
        Initialize(); ProbeGround();
        if (IsDodging || !IsGrounded || !capsule.enabled) return false;
        Vector3 forward = view != null ? Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized : transform.forward;
        if (forward.sqrMagnitude < 0.01f) forward = transform.forward;
        DiveDirection = (forward * input.y + Vector3.Cross(Vector3.up, forward) * input.x).normalized;
        if (DiveDirection.sqrMagnitude < 0.01f) DiveDirection = forward;
        // Lock the launch frame to the view so direction-dependent poses are consistent.
        transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
        turnVelocity = 0f;
        DodgeYaw = Vector3.SignedAngle(transform.right, DiveDirection, Vector3.up);
        float forwardAmount = Vector3.Dot(forward, DiveDirection);
        Vector3 facing = (forward - DiveDirection * forwardAmount - Vector3.up * forwardAmount).normalized;
        DodgeRoll = Vector3.SignedAngle(Vector3.down, facing, DiveDirection);
        Vector3 localDive = transform.InverseTransformDirection(DiveDirection);
        SelectedRecoveryDirection = Mathf.Abs(localDive.x) > Mathf.Abs(localDive.z)
            ? (localDive.x < 0f ? RecoveryDirection.Left : RecoveryDirection.Right)
            : (localDive.z < 0f ? RecoveryDirection.Backward : RecoveryDirection.Forward);
        if (SelectedRecoveryClip != null) recoveryDuration = SelectedRecoveryClip.length;
        PoseBlend = 0f;
        ChangeDodgeState(DodgeState.Anticipating);
        return true;
    }

    private void LaunchDive()
    {
        ChangeDodgeState(DodgeState.Diving);
        verticalSpeed = diveLift; horizontalVelocity = DiveDirection * diveSpeed; IsGrounded = false;
        capsule.stepOffset = 0.05f; capsule.height = capsule.radius * 2f + 0.04f;
        capsule.center = Vector3.up * (capsule.height * 0.5f);
    }

    private void ChangeDodgeState(DodgeState state)
    {
        // Keep the outgoing state's final sample throughout its crossfade.
        if (HasDodgeAnimations && IsDodging) animator.SetFloat(PhaseParameter(Stance), DodgePhase);
        Stance = state; StanceTime = 0f; DodgePhase = 0f;
        if (!HasDodgeAnimations) return;
        int id = state == DodgeState.Anticipating ? AnticipationId : state == DodgeState.Diving ? FlightId :
            state == DodgeState.Landing ? LandingId : state == DodgeState.Prone ? ProneId :
            state == DodgeState.Recovering ? Animator.StringToHash("Base Layer.Dodge Get Up " + SelectedRecoveryDirection) :
            combat != null && combat.UsesWeaponLocomotion && combat.IsAiming
                ? Animator.StringToHash("Base Layer.Weapon Aim Locomotion") : LocomotionId;
        if (state != DodgeState.Standing) animator.SetFloat(PhaseParameter(state), 0f);
        animator.CrossFadeInFixedTime(id, state == DodgeState.Standing ? 0.16f : 0.09f, 0, 0f);
    }

    private static int PhaseParameter(DodgeState state)
    {
        return Animator.StringToHash(state == DodgeState.Anticipating ? "AnticipationPhase" :
            state == DodgeState.Diving ? "FlightPhase" : state == DodgeState.Landing ? "LandingPhase" :
            state == DodgeState.Prone ? "PronePhase" : "RecoveryPhase");
    }

    private void SimulateDodge(float dt)
    {
        StanceTime += dt;
        if (Stance == DodgeState.Anticipating)
        {
            DodgePhase = Mathf.Clamp01(StanceTime / Mathf.Max(0.05f, anticipationDuration));
            PoseBlend = Mathf.SmoothStep(0f, 0.48f, DodgePhase);
            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, Vector3.zero, acceleration * 2f * dt);
            capsule.Move((horizontalVelocity + Vector3.down * 2.5f) * dt);
            SnapToGround(); ProbeGround();
            if (DodgePhase >= 1f || !IsGrounded) LaunchDive();
            return;
        }
        if (Stance == DodgeState.Diving)
        {
            float expectedFlight = Mathf.Max(0.2f, 2f * diveLift / Mathf.Abs(gravity));
            DodgePhase = Mathf.Clamp01(StanceTime / expectedFlight);
            PoseBlend = Mathf.MoveTowards(PoseBlend, 1f, dt * 7f);
            verticalSpeed = Mathf.Max(verticalSpeed + gravity * dt, -45f);
            Vector3 before = transform.position;
            var flags = capsule.Move((horizontalVelocity + Vector3.up * verticalSpeed) * dt);
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0f;
            if ((flags & CollisionFlags.Sides) != 0) horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, Vector3.zero, dt * 30f);
            Velocity = (transform.position - before) / dt;
            ProbeGround();
            if ((flags & CollisionFlags.Below) != 0 && verticalSpeed <= 0f && StanceTime > 0.12f)
            { ChangeDodgeState(DodgeState.Landing); verticalSpeed = -2.5f; }
        }
        else
        {
            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, Vector3.zero, dt * 22f);
            verticalSpeed = IsGrounded ? -2.5f : Mathf.Max(verticalSpeed + gravity * dt, -45f);
            Vector3 before = transform.position;
            capsule.Move((horizontalVelocity + Vector3.up * verticalSpeed) * dt);
            SnapToGround(); ProbeGround(); Velocity = (transform.position - before) / dt;
            if (Stance == DodgeState.Landing)
            {
                DodgePhase = Mathf.Clamp01(StanceTime / Mathf.Max(0.05f, landingDuration));
                PoseBlend = 1f;
                if (DodgePhase >= 1f) ChangeDodgeState(DodgeState.Prone);
            }
            else if (Stance == DodgeState.Prone)
            {
                PoseBlend = Mathf.MoveTowards(PoseBlend, 1f, dt * 7f);
                if (StanceTime >= proneDuration && CanStand())
                { ChangeDodgeState(DodgeState.Recovering); }
            }
            else
            {
                if (!CanStand())
                {
                    capsule.height = capsule.radius * 2f + 0.04f; capsule.center = Vector3.up * (capsule.height * 0.5f);
                    ChangeDodgeState(DodgeState.Prone); return;
                }
                DodgePhase = RecoveryProgress;
                PoseBlend = 1f - Mathf.SmoothStep(0f, 1f, StanceTime / Mathf.Max(0.1f, recoveryDuration));
                float stand = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.95f, RecoveryProgress));
                capsule.height = Mathf.Lerp(capsule.radius * 2f + 0.04f, standingHeight, stand);
                capsule.center = Vector3.Lerp(Vector3.up * ((capsule.radius * 2f + 0.04f) * 0.5f), standingCenter, stand);
                if (StanceTime >= recoveryDuration)
                {
                    capsule.height = standingHeight; capsule.center = standingCenter; capsule.stepOffset = standingStep;
                    ChangeDodgeState(DodgeState.Standing); PoseBlend = 0f;
                }
            }
        }
    }

    public bool CanStand()
    {
        Vector3 center = transform.TransformPoint(standingCenter);
        float radius = Mathf.Max(0.05f, capsule.radius - capsule.skinWidth);
        Vector3 half = Vector3.up * (standingHeight * 0.5f - capsule.radius);
        int count = Physics.OverlapCapsuleNonAlloc(center - half + Vector3.up * 0.04f, center + half, radius, clearanceHits, groundLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++) if (!clearanceHits[i].transform.IsChildOf(transform)) return false;
        return count < clearanceHits.Length;
    }

    // Match the capsule's bottom to nearby support instead of letting skin width sink the model.
    private void SnapToGround()
    {
        if (verticalSpeed > 0f) return;
        float bottom = transform.TransformPoint(capsule.center).y - capsule.height * 0.5f;
        Vector3 origin = new Vector3(transform.position.x, bottom + 0.18f, transform.position.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 0.35f, groundLayers, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            var h = groundHits[i];
            if (h.collider == null || h.transform.IsChildOf(transform) || h.normal.y < Mathf.Cos(capsule.slopeLimit * Mathf.Deg2Rad)) continue;
            best = Mathf.Max(best, h.point.y);
        }
        if (float.IsNegativeInfinity(best)) return;
        float correction = best + 0.012f - bottom;
        if (correction > 0f || IsGrounded) capsule.Move(Vector3.up * correction);
    }

    private void ProbeGround()
    {
        Vector3 center = transform.TransformPoint(capsule.center);
        float radius = capsule.radius * 0.9f;
        Vector3 origin = center - Vector3.up * (capsule.height * 0.5f - capsule.radius) + Vector3.up * 0.08f;
        int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, groundHits, 0.3f, groundLayers, QueryTriggerInteraction.Ignore);
        bool found = false; float nearest = float.PositiveInfinity; GroundNormal = Vector3.up;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.collider == null || hit.transform.IsChildOf(transform) || hit.distance >= nearest) continue;
            if (hit.normal.y < Mathf.Cos(capsule.slopeLimit * Mathf.Deg2Rad)) continue;
            nearest = hit.distance; GroundNormal = hit.normal; found = true;
        }
        IsGrounded = verticalSpeed <= 0.1f && (found || capsule.isGrounded);
    }

    private void OnDisable() { horizontalVelocity = Vector3.zero; Velocity = Vector3.zero; }
    // The reused humanoid clips contain these animation events.
    private void OnFootstep(AnimationEvent animationEvent) { }
    private void OnLand(AnimationEvent animationEvent) { }
}
