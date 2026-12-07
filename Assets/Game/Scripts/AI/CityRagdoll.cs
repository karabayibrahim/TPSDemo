using UnityEngine;

[RequireComponent(typeof(CityDamageable))]
public class CityRagdoll : MonoBehaviour
{
    public Rigidbody[] bodies;
    public Collider[] hitColliders;
    [Min(0.1f)] public float lifetime = 12f;
    [Min(0f)] public float hitImpulse = 4f;
    public bool IsActive { get; private set; }
    private CityDamageable health;
    private void Awake()
    {
        health = GetComponent<CityDamageable>();
        foreach (var body in bodies) if (body != null) { body.isKinematic = true; body.useGravity = false; }
        // Prevent an animated hitbox from pushing its own motor, and avoid explosive self collisions on death.
        for (int i = 0; i < hitColliders.Length; i++)
        {
            var capsule = GetComponent<CharacterController>();
            if (capsule != null) Physics.IgnoreCollision(capsule, hitColliders[i]);
            for (int j = i + 1; j < hitColliders.Length; j++) Physics.IgnoreCollision(hitColliders[i], hitColliders[j]);
        }
    }
    private void OnEnable() { if (health == null) health = GetComponent<CityDamageable>(); health.Defeated += Activate; }
    private void OnDisable() { if (health != null) health.Defeated -= Activate; }
    public void Activate(CityHitInfo hit)
    {
        if (IsActive) return;
        IsActive = true;
        var enemy = GetComponent<CityEnemyShooter>(); if (enemy != null) enemy.enabled = false;
        var follower = GetComponent<CityAIFollower>(); if (follower != null) follower.enabled = false;
        var combat = GetComponent<CityPlayerCombat>(); if (combat != null) combat.enabled = false;
        var motor = GetComponent<CityThirdPersonController>(); if (motor != null) motor.enabled = false;
        var capsule = GetComponent<CharacterController>(); if (capsule != null) capsule.enabled = false;
        foreach (var pose in GetComponentsInChildren<CityHumanoidPose>()) pose.enabled = false;
        foreach (var ik in GetComponentsInChildren<HumanoidSlopeFootIK>()) ik.enabled = false;
        foreach (var reaction in GetComponentsInChildren<CityEnemyHitReaction>()) reaction.enabled = false;
        foreach (var animator in GetComponentsInChildren<Animator>()) animator.enabled = false;
        foreach (var body in bodies)
            if (body != null) { body.isKinematic = false; body.useGravity = true; body.WakeUp(); }
        Rigidbody struck = hit.body != null ? hit.body : bodies.Length > 0 ? bodies[0] : null;
        if (struck != null) struck.AddForceAtPosition(hit.direction.normalized * hitImpulse, hit.point, ForceMode.Impulse);
        Destroy(gameObject, lifetime);
    }
}
