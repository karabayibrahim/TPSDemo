using UnityEngine;

// Adds posture to the existing humanoid clips; locomotion and foot IK keep their own roles.
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(20)]
public class CityHumanoidPose : MonoBehaviour
{
    [Range(0f, 1f)] public float relaxedArmWeight = 0.22f;
    private Animator animator;
    private CityThirdPersonController motor;
    private CityPlayerCombat combat;
    private float aimWeight;
    [Min(0.2f)] public float flightLegSpacing = 0.4f;
    private Quaternion headAxisOffset;

    private readonly RaycastHit[] groundHits = new RaycastHit[16];

    private void Awake()
    {
        animator = GetComponent<Animator>();
        motor = GetComponentInParent<CityThirdPersonController>();
        combat = GetComponentInParent<CityPlayerCombat>();
        if (animator.isHuman)
        {
            // Imported reference poses may have the head pitched up. Calibrate from the humanoid's neutral pose.
            using (var handler = new HumanPoseHandler(animator.avatar, animator.transform))
            {
                var original = new HumanPose(); handler.GetHumanPose(ref original);
                var neutral = new HumanPose { bodyPosition = original.bodyPosition, bodyRotation = Quaternion.identity,
                    muscles = new float[HumanTrait.MuscleCount] };
                handler.SetHumanPose(ref neutral);
                headAxisOffset = Quaternion.Inverse(transform.rotation) * animator.GetBoneTransform(HumanBodyBones.Head).rotation;
                handler.SetHumanPose(ref original);
            }
        }
    }

    private void OnAnimatorIK(int layer)
    {
        if (layer != 0 || animator == null || !animator.isHuman || motor == null) return;
        float blend = motor.PoseBlend;
        if (!motor.IsDodging && combat != null && aimWeight > 0f)
        {
            Vector3 aim = Vector3.ProjectOnPlane(combat.AimPoint - animator.bodyPosition, Vector3.up);
            float yaw = Mathf.Clamp(Vector3.SignedAngle(transform.forward, aim, Vector3.up), -90f, 90f) * aimWeight;
            Twist(HumanBodyBones.Spine, yaw * 0.35f);
            Twist(HumanBodyBones.Chest, yaw * (animator.GetBoneTransform(HumanBodyBones.UpperChest) != null ? 0.45f : 0.65f));
            Twist(HumanBodyBones.UpperChest, yaw * 0.2f);
        }
        Quaternion bodyAdjustment = Quaternion.identity;
        Vector3 bodyPivot = animator.bodyPosition, bodyLift = Vector3.zero;
        if (motor.HasDodgeAnimations && motor.IsDodging && motor.Stance != CityThirdPersonController.DodgeState.Recovering)
        {
            float yawBlend = motor.Stance == CityThirdPersonController.DodgeState.Anticipating ? Mathf.SmoothStep(0f, 1f, motor.DodgePhase) :
                motor.Stance == CityThirdPersonController.DodgeState.Recovering ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.18f, motor.RecoveryProgress)) : 1f;
            float rollBlend = motor.Stance == CityThirdPersonController.DodgeState.Anticipating ? Mathf.SmoothStep(0f, 1f, motor.DodgePhase) :
                motor.Stance == CityThirdPersonController.DodgeState.Recovering ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.28f, motor.RecoveryProgress)) : 1f;
            Quaternion adjustment = Quaternion.AngleAxis(motor.DodgeRoll * rollBlend, motor.DiveDirection) * Quaternion.Euler(0f, motor.DodgeYaw * yawBlend, 0f);
            bodyAdjustment = adjustment;
            Vector3 body = animator.bodyPosition;
            animator.bodyRotation = adjustment * animator.bodyRotation;
            if (motor.IsGrounded)
            {
                float clearance = 0f;
                clearance = Mathf.Max(clearance, Clearance(HumanBodyBones.Hips, 0.16f, adjustment, body));
                clearance = Mathf.Max(clearance, Clearance(HumanBodyBones.Chest, 0.19f, adjustment, body));
                clearance = Mathf.Max(clearance, Clearance(HumanBodyBones.Head, 0.13f, adjustment, body));
                bool lying = motor.Stance != CityThirdPersonController.DodgeState.Anticipating &&
                    (motor.Stance != CityThirdPersonController.DodgeState.Recovering || motor.RecoveryProgress < 0.55f);
                if (!lying)
                {
                    clearance = Mathf.Max(clearance, Clearance(HumanBodyBones.LeftFoot, animator.leftFeetBottomHeight, adjustment, body));
                    clearance = Mathf.Max(clearance, Clearance(HumanBodyBones.RightFoot, animator.rightFeetBottomHeight, adjustment, body));
                }
                Vector3 lift = Vector3.up * Mathf.Clamp(clearance, 0f, 0.4f);
                bodyLift = lift;
                animator.bodyPosition = body + lift;
                if (lying)
                {
                    GroundLyingFoot(AvatarIKGoal.LeftFoot, AvatarIKHint.LeftKnee, HumanBodyBones.LeftFoot, HumanBodyBones.LeftLowerLeg, adjustment, body, lift);
                    GroundLyingFoot(AvatarIKGoal.RightFoot, AvatarIKHint.RightKnee, HumanBodyBones.RightFoot, HumanBodyBones.RightLowerLeg, adjustment, body, lift);
                }
            }
        }
        else if (!motor.HasDodgeAnimations && blend > 0f)
        {
            Vector3 axis = Vector3.Cross(Vector3.up, motor.DiveDirection).normalized;
            animator.bodyRotation = Quaternion.AngleAxis(82f * blend, axis) * animator.bodyRotation;
            Vector3 body = animator.bodyPosition;
            body.y = Mathf.Lerp(body.y, transform.position.y + 0.43f, blend);
            animator.bodyPosition = body;
            Bend(HumanBodyBones.LeftLowerLeg, 30f * blend);
            Bend(HumanBodyBones.RightLowerLeg, 38f * blend);
        }
        float postureAim = 1f;
        if (motor.Stance == CityThirdPersonController.DodgeState.Anticipating) postureAim = 0.35f;
        if (motor.Stance == CityThirdPersonController.DodgeState.Landing) postureAim = 0.65f;
        if (motor.Stance == CityThirdPersonController.DodgeState.Recovering) postureAim = Mathf.Lerp(0.15f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, motor.RecoveryProgress)));
        float dt = motor.SimulationDeltaTime > 0f ? motor.SimulationDeltaTime : Time.deltaTime;
        aimWeight = Mathf.MoveTowards(aimWeight, combat != null && combat.IsAiming ? postureAim : 0f, dt * 8f);
        if (aimWeight > 0.001f && combat != null)
        {
            Vector3 chest = bodyPivot + bodyAdjustment * (animator.GetBoneTransform(HumanBodyBones.Chest).position - bodyPivot) + bodyLift;
            Vector3 direction = (combat.AimPoint - chest).normalized;
            Vector3 shoulder = bodyPivot + bodyAdjustment * (animator.GetBoneTransform(HumanBodyBones.RightUpperArm).position - bodyPivot) + bodyLift;
            Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
            bool flying = motor.Stance == CityThirdPersonController.DodgeState.Diving;
            var profile = combat.EquippedWeaponAnimation;
            float handWeight = aimWeight * (flying || motor.IsDodging || profile == null ? 1f : profile.groundedHandIKWeight);
            float reach = flying ? 0.57f : profile != null ? profile.aimReach : 0.49f;
            Vector3 rightGrip = profile != null ? profile.rightHandRotation : new Vector3(0f, -90f, -8f);
            Vector3 leftGrip = profile != null ? profile.leftHandRotation : new Vector3(0f, 90f, 8f);
            Vector3 supportOffset = profile != null ? profile.supportHandOffset : new Vector3(-0.085f, -0.025f, -0.06f);
            Vector3 hand = shoulder + direction * reach - side * 0.05f - Vector3.up * (flying ? 0.015f : 0.06f);
            Quaternion grip = Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Euler(rightGrip);
            SetHand(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, hand, grip,
                shoulder + side * 0.18f - Vector3.up * 0.22f, handWeight);
            SetHand(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, hand + side * supportOffset.x + Vector3.up * supportOffset.y + direction * supportOffset.z,
                Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Euler(leftGrip),
                shoulder - side * 0.35f - Vector3.up * 0.22f, handWeight * (motor.IsDodging && !flying ? 0.12f : 1f));
            if (motor.HasDodgeAnimations && motor.Stance == CityThirdPersonController.DodgeState.Prone)
            {
                Vector3 support = transform.position + motor.DiveDirection * 0.28f - Vector3.Cross(Vector3.up, motor.DiveDirection) * 0.27f;
                if (TryGround(support + Vector3.up * 0.6f, out var hit))
                    SetHand(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, hit.point + hit.normal * 0.065f,
                        Quaternion.LookRotation(motor.DiveDirection, hit.normal) * Quaternion.Euler(0f, 90f, 0f),
                        support + Vector3.up * 0.25f, 0.85f);
            }
            animator.SetLookAtWeight(aimWeight * 0.65f, 0.15f, 0.65f, 0.25f, 0.5f);
            animator.SetLookAtPosition(combat.AimPoint);
        }
        else
        {
            Relax(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, HumanBodyBones.LeftHand, -1f);
            Relax(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, HumanBodyBones.RightHand, 1f);
            animator.SetLookAtWeight(0f);
        }
    }

    private void Twist(HumanBodyBones bone, float yaw)
    {
        Transform joint = animator.GetBoneTransform(bone);
        if (joint == null) return;
        Quaternion rotation = Quaternion.AngleAxis(yaw, Vector3.up) * joint.rotation;
        Quaternion local = Quaternion.Inverse(joint.parent.rotation) * rotation;
        joint.localRotation = local;
        animator.SetBoneLocalRotation(bone, local);
    }

    private void LateUpdate() { ApplyFlightPose(); GroundRecovery(); }

    public void GroundRecovery()
    {
        if (animator == null || motor == null || !animator.isHuman || !motor.IsGrounded ||
            motor.Stance != CityThirdPersonController.DodgeState.Recovering) return;
        // Keep the lowest support on the surface throughout the get-up, including its early hand support.
        float correction = float.PositiveInfinity;
        foreach (var bone in recoverySupports)
        {
            Transform joint = animator.GetBoneTransform(bone);
            if (joint == null || !TryGround(joint.position + Vector3.up * 0.8f, out var hit)) continue;
            float sole = bone == HumanBodyBones.LeftFoot ? animator.leftFeetBottomHeight :
                bone == HumanBodyBones.RightFoot ? animator.rightFeetBottomHeight : 0.055f;
            correction = Mathf.Min(correction, joint.position.y - hit.point.y - sole);
        }
        if (!float.IsPositiveInfinity(correction))
            animator.GetBoneTransform(HumanBodyBones.Hips).position -= Vector3.up * Mathf.Clamp(correction, -0.25f, 0.65f);
    }

    private static readonly HumanBodyBones[] recoverySupports = { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
        HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.Hips };

    // Solve against the final animated body, after humanoid IK has applied its body rotation.
    public void ApplyFlightPose()
    {
        if (animator == null || !animator.isHuman || motor == null || motor.Stance != CityThirdPersonController.DodgeState.Diving) return;
        Vector3 forward = motor.view != null ? Vector3.ProjectOnPlane(motor.view.forward, Vector3.up).normalized : transform.forward;
        Vector3 aim = combat != null ? combat.AimPoint - animator.GetBoneTransform(HumanBodyBones.Chest).position : forward;
        if (aim.sqrMagnitude < 0.001f) aim = forward;
        aim.Normalize();
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        Vector3 bodyUp = (chest.position - hips.position).normalized;
        Vector3 bodyRight = (animator.GetBoneTransform(HumanBodyBones.RightUpperLeg).position -
            animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position).normalized;
        Vector3 bodyForward = Vector3.Cross(bodyRight, bodyUp).normalized;
        float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(motor.StanceTime / 0.1f));
        // Use one extension for both legs; separate hip lanes and knee poles prevent crossing.
        for (int leg = 0; leg < 2; leg++)
        {
            bool left = leg == 0;
            float side = left ? -1f : 1f;
            var upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            var lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            var foot = animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            float length = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, foot.position);
            Vector3 target = upper.position - bodyUp * (length * 0.985f) +
                bodyRight * (side * flightLegSpacing * 0.35f);
            SolveLimb(upper, lower, foot, Vector3.Lerp(foot.position, target, weight),
                upper.position - bodyUp * 0.35f + bodyForward * 0.5f + bodyRight * side * 0.3f, foot.rotation);
        }
        if (combat != null)
        {
            // Backward flight must not carry the chest, gaze or weapon toward the sky.
            Quaternion facing = Quaternion.LookRotation(aim, Vector3.up);
            // Preserve the horizontal dive torso; turning it upright folds the shoulders into the legs.
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            Quaternion headTarget = facing * headAxisOffset;
            if (neck != null)
            {
                Quaternion correction = headTarget * Quaternion.Inverse(head.rotation);
                neck.rotation = Quaternion.Slerp(Quaternion.identity, correction, weight * 0.5f) * neck.rotation;
            }
            head.rotation = Quaternion.Slerp(head.rotation, headTarget, weight);
            Vector3 side = Vector3.Cross(Vector3.up, aim).normalized;
            AimFlightArm(true, aim, side, weight);
            AimFlightArm(false, aim, side, weight);
        }
        float along = Vector3.Dot(motor.DiveDirection, forward);
        Vector3 desired = (forward * (1f - Mathf.Abs(along)) - Vector3.up * along).normalized;
        for (int i = 0; i < 2; i++)
        {
            bool left = i == 0;
            Transform foot = animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            Transform toe = animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
            Vector3 current = toe != null ? toe.position - foot.position : foot.forward;
            foot.rotation = Quaternion.FromToRotation(current, desired) * foot.rotation;
        }
    }

    private void AimFlightArm(bool left, Vector3 direction, Vector3 side, float weight)
    {
        Transform upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
        Transform lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
        Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        float length = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
        Vector3 target = upper.position + direction * (length * 0.92f) + side * (left ? -0.10f : 0.10f);
        var profile = combat.EquippedWeaponAnimation;
        Vector3 gripAngles = profile != null ? (left ? profile.leftHandRotation : profile.rightHandRotation) :
            new Vector3(0f, left ? 90f : -90f, left ? 8f : -8f);
        Quaternion grip = Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Euler(gripAngles);
        SolveLimb(upper, lower, hand, Vector3.Lerp(hand.position, target, weight),
            upper.position + side * (left ? -0.3f : 0.3f) - Vector3.up * 0.35f,
            Quaternion.Slerp(hand.rotation, grip, weight));
    }

    private static void SolveLimb(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole, Quaternion rotation)
    {
        float a = Vector3.Distance(upper.position, lower.position), b = Vector3.Distance(lower.position, end.position);
        Vector3 direction = (target - upper.position).normalized;
        float distance = Mathf.Clamp(Vector3.Distance(target, upper.position), Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        target = upper.position + direction * distance;
        Vector3 bend = Vector3.ProjectOnPlane(pole - upper.position, direction).normalized;
        if (bend.sqrMagnitude < 0.01f) bend = Vector3.ProjectOnPlane(Vector3.up, direction).normalized;
        float cosine = Mathf.Clamp((a * a + distance * distance - b * b) / (2f * a * distance), -1f, 1f);
        Vector3 elbow = upper.position + direction * (cosine * a) + bend * (Mathf.Sqrt(1f - cosine * cosine) * a);
        upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, elbow - upper.position) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(end.position - lower.position, target - lower.position) * lower.rotation;
        end.rotation = rotation;
    }

    private float Clearance(HumanBodyBones bone, float radius, Quaternion adjustment, Vector3 body)
    {
        Vector3 point = body + adjustment * (animator.GetBoneTransform(bone).position - body);
        return TryGround(point + Vector3.up * 0.6f, out var hit) ? hit.point.y + radius + 0.012f - point.y : 0f;
    }

    private void GroundLyingFoot(AvatarIKGoal goal, AvatarIKHint hint, HumanBodyBones bone, HumanBodyBones knee,
        Quaternion adjustment, Vector3 body, Vector3 lift)
    {
        Transform foot = animator.GetBoneTransform(bone);
        Vector3 point = body + adjustment * (foot.position - body) + lift;
        if (!TryGround(point + Vector3.up * 0.6f, out var hit) || point.y >= hit.point.y + 0.075f) return;
        point.y = hit.point.y + 0.075f;
        animator.SetIKPositionWeight(goal, 1f); animator.SetIKPosition(goal, point);
        animator.SetIKRotationWeight(goal, 0.6f); animator.SetIKRotation(goal, adjustment * foot.rotation);
        Vector3 pole = body + adjustment * (animator.GetBoneTransform(knee).position - body) + lift;
        pole.y = Mathf.Max(pole.y, hit.point.y + 0.25f);
        animator.SetIKHintPositionWeight(hint, 0.7f); animator.SetIKHintPosition(hint, pole);
    }

    private bool TryGround(Vector3 origin, out RaycastHit surface)
    {
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 1.8f, motor.groundLayers, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity; surface = default;
        for (int i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            if (hit.collider == null || hit.transform.IsChildOf(motor.transform) || hit.normal.y < 0.55f || hit.distance >= nearest) continue;
            nearest = hit.distance; surface = hit;
        }
        return !float.IsPositiveInfinity(nearest);
    }

    private void Relax(AvatarIKGoal goal, AvatarIKHint hint, HumanBodyBones bone, float side)
    {
        Transform hand = animator.GetBoneTransform(bone);
        Vector3 hip = animator.GetBoneTransform(HumanBodyBones.Hips).position;
        Vector3 target = hip + transform.right * (side * 0.3f) - transform.up * 0.18f + transform.forward * 0.07f;
        SetHand(goal, hint, Vector3.Lerp(hand.position, target, 0.65f), hand.rotation,
            hip + transform.right * (side * 0.4f) + transform.up * 0.17f, relaxedArmWeight * (1f - motor.PoseBlend));
    }

    private void SetHand(AvatarIKGoal goal, AvatarIKHint hint, Vector3 position, Quaternion rotation, Vector3 elbow, float weight)
    {
        animator.SetIKPositionWeight(goal, weight);
        animator.SetIKRotationWeight(goal, weight * aimWeight);
        animator.SetIKPosition(goal, position); animator.SetIKRotation(goal, rotation);
        animator.SetIKHintPositionWeight(hint, weight * 0.65f); animator.SetIKHintPosition(hint, elbow);
    }

    private void Bend(HumanBodyBones bone, float angle)
    {
        Transform joint = animator.GetBoneTransform(bone);
        if (joint != null) animator.SetBoneLocalRotation(bone, joint.localRotation * Quaternion.Euler(angle, 0f, 0f));
    }
}

