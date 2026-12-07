using UnityEngine;

public class CityHitbox : MonoBehaviour
{
    public CityDamageable owner;
    public HumanBodyBones bone;
    [Min(0f)] public float damageMultiplier = 1f;
    public void Receive(float damage, Vector3 point, Vector3 direction, Vector3 attacker)
    {
        if (owner == null) return;
        owner.ApplyHit(new CityHitInfo { damage = damage * damageMultiplier, point = point,
            direction = direction, attackerPosition = attacker, bone = bone, body = GetComponent<Rigidbody>() });
    }
}
