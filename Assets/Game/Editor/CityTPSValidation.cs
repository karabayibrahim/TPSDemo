using UnityEditor;
using UnityEngine;

public static class CityTPSValidation
{
    public static string LastResult { get; private set; }
    private static int failures, checks;
    private const float Dt = 1f / 60f;

    [MenuItem("Tools/Player/Validate TPS In Play Mode")]
    public static void Run()
    {
        if (!Application.isPlaying) throw new System.InvalidOperationException("Enter Play Mode before validation.");
        failures = checks = 0;
        var fixture = new GameObject("Temporary TPS validation");
        try
        {
            GameObject source = GameObject.FindGameObjectWithTag("Player");
            Surface(fixture.transform, new Vector3(5000f, 99.8f, 5000f), new Vector3(160f, 0.4f, 160f));
            var motor = Clone(source, fixture.transform, new Vector3(5000f, 100.04f, 4995f));
            Tick(motor, Vector2.zero, false, 30);
            Vector3 start = motor.transform.position;
            Tick(motor, Vector2.up, false, 120);
            float walk = motor.transform.position.z - start.z;
            Check(walk > 3f && walk < 4f && motor.IsGrounded, $"Walk {walk:F2}m / 2s, grounded={motor.IsGrounded}");
            start = motor.transform.position; Tick(motor, Vector2.up, true, 120);
            float run = motor.transform.position.z - start.z;
            Check(run > 8.5f && run > walk * 2f, $"Run {run:F2}m / 2s");
            Object.DestroyImmediate(motor.gameObject);

            Surface(fixture.transform, new Vector3(5010f, 100.09f, 5002f), new Vector3(4f, 0.18f, 6f));
            motor = Clone(source, fixture.transform, new Vector3(5010f, 100.04f, 4997f));
            Tick(motor, Vector2.up, false, 150);
            Check(motor.transform.position.z > 5000f && motor.transform.position.y >= 100.17f && motor.IsGrounded,
                $"Curb ascent root={motor.transform.position}");
            CheckFeet(motor, "Curb");
            Tick(motor, Vector2.up, false, 170);
            Check(motor.transform.position.y >= 99.99f && motor.transform.position.y < 100.1f && motor.IsGrounded, "Curb descent returns to ground");
            Object.DestroyImmediate(motor.gameObject);

            var ramp = Surface(fixture.transform, new Vector3(5020f, 102f, 5000f), new Vector3(6f, 0.3f, 14f));
            ramp.transform.rotation = Quaternion.Euler(-20f, 0f, 0f); Physics.SyncTransforms();
            Physics.Raycast(new Vector3(5020f, 110f, 4997f), Vector3.down, out var ground, 20f);
            motor = Clone(source, fixture.transform, ground.point + Vector3.up * 0.03f);
            Tick(motor, Vector2.zero, false, 30); float initialY = motor.transform.position.y;
            Tick(motor, Vector2.up, false, 120);
            Check(motor.transform.position.y - initialY > 0.8f && motor.IsGrounded, "20 degree slope ascent");
            CheckFeet(motor, "Slope"); Object.DestroyImmediate(motor.gameObject);

            foreach (Vector2 direction in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right,
                new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(1f, -1f), new Vector2(-1f, -1f) })
            {
                motor = Clone(source, fixture.transform, new Vector3(4970f, 100.04f, 5000f));
                Tick(motor, Vector2.zero, false, 30); start = motor.transform.position;
                Quaternion standingHeadRotation = motor.animator.GetBoneTransform(HumanBodyBones.Head).rotation;
                Check(motor.TryStartDive(direction), $"Dive starts {direction}");
                Check(motor.HasDodgeAnimations && motor.Stance == CityThirdPersonController.DodgeState.Anticipating,
                    $"Authored preparation before launch {direction}");
                float peak = start.y; bool sawProne = false, sawRecovery = false;
                bool sawLanding = false, sampledProne = false, sampledFlight = false;
                float maximumHipOffset = 0f;
                bool checkedRecovery = false, finishedRecovery = false;
                float endRecoveryHeight = 0f, lowestStandingHeight = float.PositiveInfinity;
                for (int i = 0; i < Mathf.CeilToInt((motor.recoveryDuration + motor.proneDuration + 2f) / Dt); i++)
                {
                    Tick(motor, Vector2.zero, false, 1); peak = Mathf.Max(peak, motor.transform.position.y);
                    if (!sampledFlight && motor.Stance == CityThirdPersonController.DodgeState.Diving && motor.StanceTime > 0.18f)
                    {
                        sampledFlight = true;
                        Vector3 forward = Vector3.ProjectOnPlane(motor.view.forward, Vector3.up).normalized;
                        float along = Vector3.Dot(motor.DiveDirection, forward);
                        Vector3 desiredToes = (forward * (1f - Mathf.Abs(along)) - Vector3.up * along).normalized;
                        Vector3 footGap = motor.animator.GetBoneTransform(HumanBodyBones.RightFoot).position - motor.animator.GetBoneTransform(HumanBodyBones.LeftFoot).position;
                        Check(footGap.magnitude > 0.3f, $"Flight legs separated {direction}: {footGap.magnitude:F2}m");
                        var flightCombat = motor.GetComponent<CityPlayerCombat>();
                        Quaternion headDelta = motor.animator.GetBoneTransform(HumanBodyBones.Head).rotation * Quaternion.Inverse(standingHeadRotation);
                        Check(Vector3.Dot(headDelta * Vector3.forward, forward) > 0.9f && Vector3.Dot(headDelta * Vector3.up, Vector3.up) > 0.9f,
                            $"Flight head faces forward with upright gaze {direction}");
                        Check(Vector3.Dot(flightCombat.muzzle.forward, (flightCombat.AimPoint - flightCombat.muzzle.position).normalized) > 0.95f,
                            $"Flight weapon points at target {direction}");
                        foreach (bool left in new[] { true, false })
                        {
                            var foot = motor.animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                            var toe = motor.animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                            if (toe != null) Check(Vector3.Dot((toe.position - foot.position).normalized, desiredToes) > 0.85f,
                                $"Flight toes follow direction {direction}, left={left}");
                            var hand = motor.animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                            var shoulder = motor.animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                            Check(Vector3.Distance(hand.position, shoulder.position) > 0.4f, $"Flight arm extended {direction}, left={left}");
                            Vector3 aimDirection = (flightCombat.AimPoint - shoulder.position).normalized;
                            Check(Vector3.Dot((hand.position - shoulder.position).normalized, aimDirection) > 0.95f,
                                $"Flight arm aims forward {direction}, left={left}");
                        }
                    }
                    if (motor.Stance == CityThirdPersonController.DodgeState.Recovering)
                    {
                        if (!checkedRecovery && motor.StanceTime > 0.2f)
                        {
                            checkedRecovery = true;
                            Check(motor.animator.GetCurrentAnimatorStateInfo(0).IsName("Dodge Get Up " + motor.SelectedRecoveryDirection),
                                $"Directional get-up selected {direction}: {motor.SelectedRecoveryDirection}");
                        }
                        if (motor.RecoveryProgress > 0.95f)
                            endRecoveryHeight = motor.animator.GetBoneTransform(HumanBodyBones.Hips).position.y;
                    }
                    if (sawRecovery && !motor.IsDodging)
                    {
                        finishedRecovery = true;
                        lowestStandingHeight = Mathf.Min(lowestStandingHeight, motor.animator.GetBoneTransform(HumanBodyBones.Hips).position.y);
                    }
                    sawProne |= motor.Stance == CityThirdPersonController.DodgeState.Prone;
                    sawRecovery |= motor.Stance == CityThirdPersonController.DodgeState.Recovering;
                    sawLanding |= motor.Stance == CityThirdPersonController.DodgeState.Landing;
                    Vector3 hipDelta = motor.animator.GetBoneTransform(HumanBodyBones.Hips).position - motor.transform.position;
                    maximumHipOffset = Mathf.Max(maximumHipOffset, new Vector2(hipDelta.x, hipDelta.z).magnitude);
                    if (!sampledProne && motor.Stance == CityThirdPersonController.DodgeState.Prone && motor.StanceTime > 0.2f)
                    {
                        sampledProne = true;
                        Check(hipDelta.y < 0.7f && hipDelta.y > 0.08f, $"Grounded prone body height {direction}: {hipDelta.y:F2}m");
                        var aimedCombat = motor.GetComponent<CityPlayerCombat>();
                        float alignment = Vector3.Dot(aimedCombat.muzzle.forward, (aimedCombat.AimPoint - aimedCombat.muzzle.position).normalized);
                        Check(alignment > 0.85f, $"Prone weapon follows aim {direction}: alignment={alignment:F2}");
                    }
                }
                Check(checkedRecovery && finishedRecovery && lowestStandingHeight > endRecoveryHeight - 0.15f,
                    $"Recovery does not rewind to prone {direction}: end={endRecoveryHeight:F2}, standing={lowestStandingHeight:F2}");
                Vector3 travel = motor.transform.position - start;
                Check(Vector3.Dot(travel, new Vector3(direction.x, 0f, direction.y)) > 1.5f && peak - start.y > 0.25f,
                    $"Dive travel {direction}: {travel}, lift={peak-start.y:F2}");
                Check(sawProne && sawRecovery && !motor.IsDodging && motor.IsGrounded && motor.Capsule.height > 1.5f,
                    $"Dive lands, waits and recovers {direction}");
                Check(sawLanding && maximumHipOffset < 0.6f, $"Impact animation and no duplicate root travel {direction}: hip offset={maximumHipOffset:F2}m");
                Object.DestroyImmediate(motor.gameObject);
            }

            ValidateWeaponLocomotion(source, fixture.transform);

            motor = Clone(source, fixture.transform, new Vector3(4950f, 100.04f, 5000f));
            Tick(motor, Vector2.zero, false, 30); motor.TryStartDive(Vector2.up);
            for (int i = 0; i < 100 && motor.Stance != CityThirdPersonController.DodgeState.Prone; i++) Tick(motor, Vector2.zero, false, 1);
            var ceiling = Surface(fixture.transform, motor.transform.position + Vector3.up * 1.15f, new Vector3(5f, 0.2f, 5f));
            Physics.SyncTransforms(); Tick(motor, Vector2.zero, false, 180);
            Check(motor.Stance == CityThirdPersonController.DodgeState.Prone && !motor.CanStand(), "Blocked headroom keeps character prone");
            ceiling.SetActive(false); Physics.SyncTransforms(); Tick(motor, Vector2.zero, false, Mathf.CeilToInt((motor.recoveryDuration + 0.25f) / Dt));
            Check(!motor.IsDodging, "Recovers when headroom clears");

            var combat = motor.GetComponent<CityPlayerCombat>();
            combat.enabled = true;
            var view = new GameObject("Validation aim camera"); view.transform.SetParent(fixture.transform);
            var camera = view.AddComponent<Camera>(); camera.enabled = false;
            camera.transform.SetPositionAndRotation(motor.transform.position + Vector3.up * 1.4f, Quaternion.identity);
            combat.aimCamera = camera;
            var muzzle = new GameObject("Validation muzzle"); muzzle.transform.SetParent(fixture.transform);
            muzzle.transform.position = camera.transform.position + Vector3.forward * 0.3f; combat.muzzle = muzzle.transform;
            var target = Surface(fixture.transform, camera.transform.position + Vector3.forward * 8f, new Vector3(1f, 1f, 0.3f));
            var health = target.AddComponent<CityDamageable>(); Physics.SyncTransforms();
            Check(combat.TryFire() && health.health == 75f && combat.LastHit == target.GetComponent<Collider>(), "Reticle shot hits and damages target");
            Check(!combat.TryFire() && health.health == 75f, "Fire rate prevents duplicate shot");
            var wall = Surface(fixture.transform, muzzle.transform.position + Vector3.forward * 2f, new Vector3(2f, 2f, 0.2f));
            combat.Simulate(true, false, 0.25f);
            Check(combat.TryFire() && combat.LastHit == wall.GetComponent<Collider>() && health.health == 75f, "Wall blocks damage to target behind it");
            wall.transform.position = (camera.transform.position + muzzle.transform.position) * 0.5f;
            wall.transform.localScale = new Vector3(2f, 2f, 0.06f); Physics.SyncTransforms();
            combat.Simulate(true, false, 0.25f);
            Check(combat.TryFire() && health.health == 75f && combat.LastHit == wall.GetComponent<Collider>(), "Wall between body and muzzle blocks shot");
            wall.SetActive(false); Physics.SyncTransforms();
            motor.TryStartDive(Vector2.right); Tick(motor, Vector2.zero, false, 18);
            combat.Simulate(true, false, 0.25f);
            Check(motor.Stance == CityThirdPersonController.DodgeState.Diving && combat.TryFire() && health.health == 50f, "Can fire and damage target while diving");
            for (int i = 0; i < 100 && motor.Stance != CityThirdPersonController.DodgeState.Prone; i++) Tick(motor, Vector2.zero, false, 1);
            combat.Simulate(true, false, 0.25f);
            Check(motor.Stance == CityThirdPersonController.DodgeState.Prone && combat.TryFire() && health.health == 25f, "Can fire and damage target while prone");
            Object.DestroyImmediate(motor.gameObject);
            SessionState.SetInt("CityTPSValidation.Failures", failures);
            Debug.Log($"[TPS validation] {checks - failures}/{checks} passed; failures={failures}");
        }
        catch (System.Exception e) { SessionState.SetInt("CityTPSValidation.Failures", -1); Debug.LogException(e); }
        finally { Object.DestroyImmediate(fixture); }
    }

    private static void ValidateWeaponLocomotion(GameObject source, Transform parent)
    {
        var motor = Clone(source, parent, new Vector3(4930f, 100.04f, 5000f));
        CityWeaponAnimationProfile alternate = null;
        AnimatorOverrideController alternateController = null;
        AnimationClip alternateIdle = null;
        try
        {
            var combat = motor.GetComponent<CityPlayerCombat>();
            var pistol = combat.EquippedWeaponAnimation;
            Check(pistol != null && pistol.weaponType == CityWeaponType.Pistol && combat.UsesWeaponLocomotion, "Equipped pistol profile provides weapon locomotion");
            foreach (var direction in new[] { Vector2.zero, Vector2.up, Vector2.down, Vector2.left, Vector2.right, new Vector2(1f, -1f).normalized })
            foreach (bool run in new[] { false, true })
            {
                Tick(motor, direction, run, 60, true);
                Check(motor.animator.GetCurrentAnimatorStateInfo(0).IsName("Weapon Aim Locomotion"), $"Pistol aimed locomotion active: {direction}, run={run}");
                Vector2 parameters = new Vector2(motor.animator.GetFloat("WeaponMoveX"), motor.animator.GetFloat("WeaponMoveY"));
                Check(direction == Vector2.zero ? parameters.magnitude < 0.05f : Vector2.Dot(parameters.normalized, direction) > 0.9f,
                    $"Directional pistol blend follows travel: {direction}, run={run}");
                Check(Vector3.Dot(motor.transform.forward, Vector3.forward) > 0.98f, "Pistol strafe keeps facing aim");
                foreach (var clip in motor.animator.GetCurrentAnimatorClipInfo(0))
                    if (clip.weight > 0.05f) Check(clip.clip.name.StartsWith("Weapon "), "Grounded aim plays pack locomotion clips");
            }
            Tick(motor, Vector2.zero, false, 60, false);
            Check(motor.animator.GetCurrentAnimatorStateInfo(0).IsName("Idle Walk Run Blend"), "Releasing aim returns to ordinary locomotion");
            // Exercise a different weapon profile and clip replacement without authoring fake Rifle assets.
            alternate = Object.Instantiate(pistol); alternate.weaponType = CityWeaponType.Rifle;
            alternateController = new AnimatorOverrideController(pistol.animationController.runtimeAnimatorController);
            AnimationClip idle = null;
            foreach (var clip in alternateController.animationClips) if (clip.name == "Weapon Aim Idle") idle = clip;
            alternateIdle = Object.Instantiate(idle); alternateIdle.name = "Temporary alternate weapon idle";
            alternateController[idle] = alternateIdle; alternate.animationController = alternateController;
            combat.EquipWeaponAnimation(alternate);
            Tick(motor, Vector2.zero, false, 60, true);
            bool replaced = false;
            foreach (var info in motor.animator.GetCurrentAnimatorClipInfo(0)) replaced |= info.clip == alternateIdle && info.weight > 0.9f;
            Check(replaced && combat.EquippedWeaponAnimation.weaponType == CityWeaponType.Rifle, "Runtime weapon switch selects alternate profile and overridden clip");
            combat.EquipWeaponAnimation(null);
            Tick(motor, Vector2.zero, false, 60, true);
            Check(!combat.UsesWeaponLocomotion && motor.animator.GetCurrentAnimatorStateInfo(0).IsName("Idle Walk Run Blend"), "Unequipped profile falls back to normal locomotion");
            combat.EquipWeaponAnimation(pistol);
            Tick(motor, Vector2.zero, false, 60, true);
            Check(combat.UsesWeaponLocomotion && motor.animator.GetCurrentAnimatorStateInfo(0).IsName("Weapon Aim Locomotion"), "Re-equipping pistol restores pack animations");
        }
        finally
        {
            Object.DestroyImmediate(motor.gameObject);
            if (alternate != null) Object.DestroyImmediate(alternate);
            if (alternateController != null) Object.DestroyImmediate(alternateController);
            if (alternateIdle != null) Object.DestroyImmediate(alternateIdle);
        }
    }

    private static void CheckFeet(CityThirdPersonController motor, string context)
    {
        Tick(motor, Vector2.zero, false, 40);
        var ik = motor.GetComponentInChildren<HumanoidSlopeFootIK>();
        Check(ik.EvaluationCount > 10 && ik.LeftFootSupported && ik.RightFootSupported, $"{context}: foot IK active and supported");
        var animator = motor.animator;
        float minimum = float.PositiveInfinity;
        foreach (var bone in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
        {
            Vector3 foot = animator.GetBoneTransform(bone).position;
            if (Physics.Raycast(foot + Vector3.up * 0.5f, Vector3.down, out var hit, 1.5f))
                minimum = Mathf.Min(minimum, foot.y - (bone == HumanBodyBones.LeftFoot ? animator.leftFeetBottomHeight : animator.rightFeetBottomHeight) - hit.point.y);
        }
        Check(minimum >= -0.025f, $"{context}: minimum sole clearance={minimum:F3}m");
    }

    private static CityThirdPersonController Clone(GameObject source, Transform parent, Vector3 position)
    {
        var clone = Object.Instantiate(source, position, Quaternion.identity, parent);
        clone.tag = "Untagged"; clone.name = "TPS verification humanoid";
        var motor = clone.GetComponent<CityThirdPersonController>(); motor.enabled = false;
        var orientation = new GameObject("Movement orientation"); orientation.transform.SetParent(clone.transform, false);
        orientation.transform.localPosition = Vector3.up * 1.4f;
        motor.view = orientation.transform;
        var combat = clone.GetComponent<CityPlayerCombat>();
        if (combat != null)
        {
            combat.enabled = false;
            var aim = orientation.AddComponent<Camera>(); aim.enabled = false; combat.aimCamera = aim;
        }
        motor.animator.Rebind(); motor.animator.Update(0f); Physics.SyncTransforms(); return motor;
    }
    private static void Tick(CityThirdPersonController motor, Vector2 direction, bool run, int frames, bool aim = false)
    {
        var combat = motor.GetComponent<CityPlayerCombat>();
        for (int i = 0; i < frames; i++)
        {
            motor.Simulate(direction, run, false, Dt);
            if (combat != null) combat.Simulate(aim, false, Dt);
            Physics.SyncTransforms(); motor.animator.Update(Dt);
            motor.GetComponentInChildren<CityHumanoidPose>()?.ApplyFlightPose();
            motor.GetComponentInChildren<CityHumanoidPose>()?.GroundRecovery();
        }
    }
    private static GameObject Surface(Transform parent, Vector3 position, Vector3 scale)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.transform.SetParent(parent);
        go.transform.position = position; go.transform.localScale = scale; Physics.SyncTransforms(); return go;
    }
    private static void Check(bool condition, string message)
    {
        checks++; if (!condition) failures++;
        LastResult = checks + " checks, " + failures + " failures";
        Debug.Log($"[TPS validation] {(condition ? "PASS" : "FAIL")} {message}");
    }
}
