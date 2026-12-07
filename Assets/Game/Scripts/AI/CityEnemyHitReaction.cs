using UnityEngine;

// A supported active-ragdoll overlay: physics supplies angular recoil while animation owns the feet and root.
[DefaultExecutionOrder(70)]
[RequireComponent(typeof(Animator))]
public class CityEnemyHitReaction : MonoBehaviour
{
    [Min(0.1f)] public float stunDuration = 0.85f;
    [Min(0.1f)] public float reactionDuration = 0.65f;
    public bool IsStunned => stunRemaining > 0f;
    public HumanBodyBones LastHitBone { get; private set; }
    public int ReactionCount { get; private set; }
    public bool IsPhysicalReactionActive => IsStunned && !health.IsDefeated;
    public float PhysicalDeflection { get; private set; }
    private Animator animator;
    private CityDamageable health;
    private float stunRemaining;
    private GameObject physicsRoot;
    private Transform[] bones;
    private Rigidbody[] springs;
    private Quaternion[] offsets;
    private static readonly HumanBodyBones[] drivenBones = {
        HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck,
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm,
        HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm
    };

    private void Awake()
    {
        animator = GetComponent<Animator>();
        health = GetComponentInParent<CityDamageable>();
    }
    private void OnEnable()
    {
        if (health == null) health = GetComponentInParent<CityDamageable>();
        if (health != null) health.Hit += OnHit;
    }
    private void OnDisable()
    {
        if (health != null) health.Hit -= OnHit;
        if (springs != null) foreach (var body in springs) if (body != null) body.isKinematic = true;
    }
    private void OnDestroy() { if (physicsRoot != null) Destroy(physicsRoot); }

    private void InitializePhysics()
    {
        if (springs != null || !animator.isHuman) return;
        physicsRoot = new GameObject(name + " Supported ragdoll springs");
        physicsRoot.hideFlags = HideFlags.HideInHierarchy;
        bones = new Transform[drivenBones.Length];
        springs = new Rigidbody[drivenBones.Length];
        offsets = new Quaternion[drivenBones.Length];
        for (int i = 0; i < drivenBones.Length; i++)
        {
            bones[i] = animator.GetBoneTransform(drivenBones[i]);
            var node = new GameObject(drivenBones[i].ToString());
            node.transform.SetParent(physicsRoot.transform);
            // These bodies represent rotation offsets, not world-space hitboxes. They cannot move the motor.
            var body = node.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezePosition;
            body.mass = 1f;
            body.inertiaTensor = Vector3.one;
            body.inertiaTensorRotation = Quaternion.identity;
            body.angularDamping = 7f;
            body.maxAngularVelocity = 8f;
            body.isKinematic = true;
            springs[i] = body;
            offsets[i] = Quaternion.identity;
        }
    }

    private void OnHit(CityHitInfo hit)
    {
        LastHitBone = hit.bone;
        ReactionCount++;
        if (health == null || health.IsDefeated) return;
        InitializePhysics();
        stunRemaining = Mathf.Max(stunRemaining, stunDuration);
        if (springs == null) return;
        Vector3 axis = Vector3.Cross(Vector3.up, hit.direction.normalized);
        if (axis.sqrMagnitude < 0.01f) axis = transform.right;
        bool left = hit.bone.ToString().StartsWith("Left");
        bool arm = hit.bone.ToString().Contains("Arm") || hit.bone.ToString().Contains("Hand");
        for (int i = 0; i < springs.Length; i++)
        {
            var body = springs[i];
            body.isKinematic = false;
            float strength = i < 2 ? 1.6f : i == 2 ? 2.2f : (i < 5) == left && arm ? 4f : 0.8f;
            body.AddTorque(axis.normalized * strength, ForceMode.VelocityChange);
            body.WakeUp();
        }
    }

    private void Update() { Tick(Time.deltaTime); }
    public void Tick(float dt) { stunRemaining = Mathf.Max(0f, stunRemaining - dt); }

    private void FixedUpdate()
    {
        if (springs == null) return;
        PhysicalDeflection = 0f;
        for (int i = 0; i < springs.Length; i++)
        {
            var body = springs[i];
            if (body.isKinematic) continue;
            Quaternion rotation = body.rotation;
            if (rotation.w < 0f) rotation = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w);
            rotation.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 0.01f && axis.sqrMagnitude > 0.01f)
                body.AddTorque(-axis * (angle * Mathf.Deg2Rad * 85f), ForceMode.Acceleration);
            // Bound deflection so repeated shots disturb balance without overturning the supported character.
            offsets[i] = Quaternion.RotateTowards(Quaternion.identity, rotation, i < 3 ? 22f : 38f);
            PhysicalDeflection = Mathf.Max(PhysicalDeflection, Quaternion.Angle(Quaternion.identity, offsets[i]));
            if (!IsStunned && body.angularVelocity.sqrMagnitude < 0.0025f && angle < 0.5f)
            {
                body.isKinematic = true; body.rotation = Quaternion.identity; offsets[i] = Quaternion.identity;
            }
        }
    }

    private void LateUpdate()
    {
        if (springs == null || animator == null || !animator.enabled || health == null || health.IsDefeated) return;
        for (int i = 0; i < bones.Length; i++)
            if (bones[i] != null) bones[i].rotation = offsets[i] * bones[i].rotation;
    }
}
