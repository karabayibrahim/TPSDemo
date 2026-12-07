using System;
using UnityEngine;

public struct CityHitInfo
{
    public float damage;
    public Vector3 point, direction, attackerPosition;
    public HumanBodyBones bone;
    public Rigidbody body;
}

public class CityDamageable : MonoBehaviour
{
    [Min(1f)] public float health = 100f;
    public bool invulnerable;
    public bool destroyWhenDefeated;
    public bool IsDefeated => health <= 0f;
    public event Action<CityHitInfo> Hit;
    public event Action<CityHitInfo> Defeated;

    public void ApplyDamage(float amount)
    {
        ApplyHit(new CityHitInfo { damage = amount, point = transform.position + Vector3.up,
            direction = transform.forward, attackerPosition = transform.position - transform.forward,
            bone = HumanBodyBones.Chest });
    }

    public void ApplyHit(CityHitInfo info)
    {
        if (IsDefeated || info.damage <= 0f) return;
        if (!invulnerable) health = Mathf.Max(0f, health - info.damage);
        Hit?.Invoke(info);
        if (!IsDefeated) return;
        Defeated?.Invoke(info);
        if (destroyWhenDefeated) Destroy(gameObject);
    }
}
