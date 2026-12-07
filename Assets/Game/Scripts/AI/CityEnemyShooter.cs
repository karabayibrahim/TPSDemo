using UnityEngine;

[DefaultExecutionOrder(-40)]
[RequireComponent(typeof(CityThirdPersonController), typeof(CityPlayerCombat), typeof(CityAIFollower))]
public class CityEnemyShooter : MonoBehaviour
{
    public Transform target;
    [Min(2f)] public float engagementDistance = 9f;
    [Min(0f)] public float resumeMargin = 2f;
    [Range(0f, 1f)] public float accuracy = 0.38f;
    [Min(0.1f)] public float shotInterval = 0.8f;
    [Min(0f)] public float firstShotDelay = 0.65f;
    public LayerMask sightLayers = ~0;
    public bool IsEngaging { get; private set; }
    public int ShotsFired { get; private set; }
    public int IntendedHits { get; private set; }
    public Vector3 LastShotPoint { get; private set; }
    private CityThirdPersonController motor;
    private CityPlayerCombat combat;
    private CityAIFollower approach;
    private CityDamageable health;
    private CityEnemyHitReaction reaction;
    private Transform aimReference;
    private float shotTimer;
    private readonly RaycastHit[] hits = new RaycastHit[48];

    private void Awake()
    {
        motor = GetComponent<CityThirdPersonController>(); combat = GetComponent<CityPlayerCombat>();
        approach = GetComponent<CityAIFollower>(); health = GetComponent<CityDamageable>();
        reaction = GetComponentInChildren<CityEnemyHitReaction>();
        var reference = new GameObject("Enemy aim reference"); reference.transform.SetParent(transform, false);
        aimReference = reference.transform; motor.view = aimReference;
        motor.readPlayerInput = false; combat.externallyControlled = true;
        shotTimer = firstShotDelay;
    }

    private void Update() { Tick(Time.deltaTime); }

    public void Tick(float dt)
    {
        if (dt <= 0f || (health != null && health.IsDefeated)) return;
        if (target == null) { var player = GameObject.FindGameObjectWithTag("Player"); if (player != null) target = player.transform; }
        if (target == null) { StopAiming(); return; }
        approach.target = target; approach.stoppingDistance = engagementDistance * 0.8f;
        approach.runWhenFartherThan = engagementDistance + 5f; approach.followJumps = false;
        Vector3 targetPoint = target.position + Vector3.up * 1.15f;
        Vector3 flat = Vector3.ProjectOnPlane(targetPoint - transform.position, Vector3.up);
        aimReference.position = transform.position + Vector3.up * 1.4f;
        if (flat.sqrMagnitude > 0.01f) aimReference.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
        bool stunned = reaction != null && reaction.IsStunned;
        float distance = flat.magnitude;
        bool inRange = distance <= engagementDistance + (IsEngaging ? resumeMargin : 0f);
        bool visible = HasLineOfSight(targetPoint);
        if (stunned)
        {
            approach.enabled = false; motor.SetWorldInputOverride(Vector3.zero);
            // Keep the aim locomotion state running while the physical recoil disturbs the pose.
            combat.SetExternalAim(true, targetPoint); shotTimer = firstShotDelay; return;
        }
        if (!inRange || !visible)
        {
            IsEngaging = false; approach.enabled = true;
            combat.SetExternalAim(false, targetPoint); shotTimer = firstShotDelay; return;
        }
        if (!IsEngaging) shotTimer = firstShotDelay;
        IsEngaging = true; approach.enabled = false; motor.SetWorldInputOverride(Vector3.zero);
        combat.SetExternalAim(true, targetPoint);
        shotTimer -= dt;
        if (shotTimer > 0f) return;
        // A failed accuracy roll aims outside the silhouette; physics still decides what the bullet hits.
        bool hitRoll = Random.value < accuracy;
        Vector3 aimPoint = targetPoint;
        if (!hitRoll)
        {
            Vector3 side = Vector3.Cross(Vector3.up, (targetPoint - aimReference.position).normalized).normalized;
            float angle = Random.value * Mathf.PI * 2f;
            aimPoint += (side * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle)) * Random.Range(1.3f, 2.2f);
        }
        else aimPoint += Vector3.up * Random.Range(-0.15f, 0.15f);
        combat.SetExternalAim(true, aimPoint);
        if (combat.TryFire())
        {
            ShotsFired++; if (hitRoll) IntendedHits++; LastShotPoint = aimPoint;
            shotTimer = shotInterval * Random.Range(0.8f, 1.3f);
        }
    }

    public bool HasLineOfSight(Vector3 point)
    {
        Vector3 origin = transform.position + Vector3.up * 1.35f;
        Vector3 delta = point - origin;
        int count = Physics.RaycastNonAlloc(origin, delta.normalized, hits, delta.magnitude, sightLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var h = hits[i];
            if (h.collider == null || h.transform.IsChildOf(transform) || (target != null && h.transform.IsChildOf(target))) continue;
            return false;
        }
        return true;
    }

    private void StopAiming() { IsEngaging = false; if (combat != null) combat.SetExternalAim(false, transform.position + transform.forward * 10f); }
    private void OnDisable() { StopAiming(); if (approach != null) approach.enabled = false; if (motor != null) motor.SetWorldInputOverride(Vector3.zero); }
}
