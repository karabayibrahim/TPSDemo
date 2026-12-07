using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CityThirdPersonController))]
public class CityPlayerCombat : MonoBehaviour
{
    [Header("Equipped weapon animation")]
    public CityWeaponAnimationProfile weaponAnimation;
    public CityWeaponAnimationProfile EquippedWeaponAnimation => weaponAnimation;
    public bool UsesWeaponLocomotion => weaponAnimation != null && weaponAnimation.animationController != null &&
        motor != null && motor.animator != null && motor.animator.HasState(0, WeaponLocomotionId);
    private static readonly int WeaponLocomotionId = Animator.StringToHash("Base Layer.Weapon Aim Locomotion");
    private CityWeaponAnimationProfile appliedWeaponAnimation;
    private RuntimeAnimatorController originalController;
    private bool animationInitialized;
    [Header("AI control")]
    public bool externallyControlled;
    private bool externalAim;
    private Vector3 externalAimPoint;
    public void SetExternalAim(bool aim, Vector3 point)
    {
        externallyControlled = true; externalAim = aim; externalAimPoint = point;
        if (!aim) { IsAiming = false; firingPose = 0f; if (motor != null) motor.FaceView = false; }
    }
    public Camera aimCamera;
    public Transform muzzle;
    public float range = 150f;
    public float damage = 25f;
    public float shotsPerSecond = 5f;
    public LayerMask hitLayers = ~0;
    public bool IsAiming { get; private set; }
    public Vector3 AimPoint { get; private set; }
    public int ShotsFired { get; private set; }
    public Collider LastHit { get; private set; }
    private CityThirdPersonController motor;
    private float shotCooldown, firingPose, hitMarker;
    private readonly RaycastHit[] hits = new RaycastHit[64];
    private LineRenderer tracer;
    private Light muzzleFlash;
    private Material effectMaterial;
    private Texture2D dot;
    private float tracerTime;

    private void Awake()
    {
        motor = GetComponent<CityThirdPersonController>();
        if (aimCamera == null) aimCamera = Camera.main;
        ApplyWeaponAnimation();
        Transform existing = transform.Find("Shot tracer");
        var effect = existing != null ? existing.gameObject : new GameObject("Shot tracer");
        effect.transform.SetParent(transform, false);
        tracer = effect.GetComponent<LineRenderer>();
        if (tracer == null) tracer = effect.AddComponent<LineRenderer>();
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        effectMaterial = new Material(shader);
        effectMaterial.color = new Color(1f, 0.78f, 0.32f);
        tracer.sharedMaterial = effectMaterial; tracer.positionCount = 2;
        tracer.startWidth = 0.012f; tracer.endWidth = 0.002f; tracer.enabled = false;
        if (muzzle != null)
        {
            muzzleFlash = muzzle.GetComponent<Light>();
            if (muzzleFlash == null) muzzleFlash = muzzle.gameObject.AddComponent<Light>();
            muzzleFlash.color = new Color(1f, 0.7f, 0.3f); muzzleFlash.range = 3f; muzzleFlash.intensity = 0f;
        }
        dot = new Texture2D(16, 16, TextureFormat.RGBA32, false);
        var pixels = new Color[256];
        for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++)
            pixels[y * 16 + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(7f - Vector2.Distance(new Vector2(x, y), new Vector2(7.5f, 7.5f))));
        dot.SetPixels(pixels); dot.Apply();
    }

    private void Update()
    {
        if (externallyControlled) { Simulate(externalAim, false, Time.deltaTime); return; }
        bool controls = motor.readPlayerInput && Cursor.lockState == CursorLockMode.Locked;
        bool fire = controls && ((Mouse.current != null && Mouse.current.leftButton.isPressed) ||
            (Gamepad.current != null && Gamepad.current.rightTrigger.isPressed));
        bool aim = controls && ((Mouse.current != null && Mouse.current.rightButton.isPressed) ||
            (Gamepad.current != null && Gamepad.current.leftTrigger.isPressed));
        Simulate(aim, fire, Time.deltaTime);
    }

    public void Simulate(bool aim, bool fire, float dt)
    {
        if (dt <= 0f) return;
        ApplyWeaponAnimation();
        shotCooldown = Mathf.Max(0f, shotCooldown - dt); firingPose = Mathf.Max(0f, firingPose - dt);
        hitMarker = Mathf.Max(0f, hitMarker - dt); tracerTime = Mathf.Max(0f, tracerTime - dt);
        if (tracer != null) tracer.enabled = tracerTime > 0f;
        if (muzzleFlash != null) muzzleFlash.intensity = tracerTime > 0f ? 3f : 0f;
        IsAiming = aim || fire || firingPose > 0f || motor.IsDodging;
        motor.FaceView = IsAiming;
        UpdateAim();
        if (fire) TryFire();
    }

    // Weapon equip code can switch Pistol/Rifle/Shotgun profiles without changing the motor.
    public void EquipWeaponAnimation(CityWeaponAnimationProfile profile)
    {
        weaponAnimation = profile;
        ApplyWeaponAnimation();
    }

    private void ApplyWeaponAnimation()
    {
        if (motor == null) motor = GetComponent<CityThirdPersonController>();
        Animator rig = motor != null ? motor.animator : null;
        if (rig == null) return;
        if (!animationInitialized) { originalController = rig.runtimeAnimatorController; animationInitialized = true; }
        if (appliedWeaponAnimation == weaponAnimation) return;
        RuntimeAnimatorController next = weaponAnimation != null && weaponAnimation.animationController != null
            ? weaponAnimation.animationController : originalController;
        if (rig.runtimeAnimatorController != next) rig.runtimeAnimatorController = next;
        appliedWeaponAnimation = weaponAnimation;
    }

    public void UpdateAim()
    {
        if (externallyControlled) { AimPoint = externalAimPoint; return; }
        if (aimCamera == null) return;
        Ray ray = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        AimPoint = ray.origin + ray.direction * range;
        if (Trace(ray.origin, ray.direction, range, out RaycastHit hit)) AimPoint = hit.point;
    }

    public bool TryFire()
    {
        if (!enabled || (!externallyControlled && aimCamera == null) || shotCooldown > 0f) return false;
        UpdateAim();
        Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.35f;
        Vector3 direction = AimPoint - origin;
        float distance = Mathf.Min(direction.magnitude, range);
        Vector3 end = AimPoint; LastHit = null;
        Vector3 bodyOrigin = motor.animator != null && motor.animator.isHuman
            ? motor.animator.GetBoneTransform(HumanBodyBones.Chest).position
            : transform.position + Vector3.up * 1.35f;
        Vector3 toMuzzle = origin - bodyOrigin;
        // A muzzle pushed through a nearby wall must not shoot out of its far side.
        bool blockedMuzzle = Trace(bodyOrigin, toMuzzle.normalized, toMuzzle.magnitude, out RaycastHit hit);
        if (blockedMuzzle || Trace(origin, direction.normalized, distance + 0.02f, out hit))
        {
            end = hit.point; LastHit = hit.collider; hitMarker = 0.12f;
            var hitbox = hit.collider.GetComponent<CityHitbox>();
            if (hitbox != null) hitbox.Receive(damage, hit.point, direction.normalized, transform.position);
            else
            {
                var health = hit.collider.GetComponentInParent<CityDamageable>();
                if (health != null) health.ApplyHit(new CityHitInfo { damage = damage, point = hit.point,
                    direction = direction.normalized, attackerPosition = transform.position, bone = HumanBodyBones.Chest });
            }
            if (hit.rigidbody != null && !hit.rigidbody.isKinematic)
                hit.rigidbody.AddForceAtPosition(direction.normalized * 12f, hit.point, ForceMode.Impulse);
            var impact = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            impact.name = "Bullet impact";
            var impactCollider = impact.GetComponent<Collider>();
            impactCollider.enabled = false; Destroy(impactCollider);
            impact.transform.position = end + hit.normal * 0.015f; impact.transform.localScale = Vector3.one * 0.035f;
            impact.GetComponent<Renderer>().sharedMaterial = effectMaterial; Destroy(impact, 0.35f);
        }
        if (tracer != null) { tracer.SetPosition(0, origin); tracer.SetPosition(1, end); tracer.enabled = true; }
        tracerTime = 0.045f; shotCooldown = 1f / Mathf.Max(0.1f, shotsPerSecond); firingPose = 0.35f; ShotsFired++;
        IsAiming = true; motor.FaceView = true;
        return true;
    }

    private bool Trace(Vector3 origin, Vector3 direction, float distance, out RaycastHit closest)
    {
        int count = Physics.RaycastNonAlloc(origin, direction, hits, distance, hitLayers, QueryTriggerInteraction.Ignore);
        closest = default; float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (hit.collider == null || hit.transform.IsChildOf(transform) || hit.distance >= nearest) continue;
            // Anatomical hitboxes decide enemy hit regions; the motor capsule is only for navigation.
            if (hit.collider is CharacterController && hit.collider.GetComponent<CityRagdoll>() != null) continue;
            nearest = hit.distance; closest = hit;
        }
        return !float.IsPositiveInfinity(nearest);
    }

    private void OnGUI()
    {
        if (aimCamera == null || dot == null || !motor.readPlayerInput) return;
        Color previous = GUI.color;
        float x = Screen.width * 0.5f, y = Screen.height * 0.5f;
        GUI.color = Color.black; GUI.DrawTexture(new Rect(x - 4f, y - 4f, 8f, 8f), dot);
        GUI.color = hitMarker > 0f ? new Color(1f, 0.45f, 0.2f) : Color.white;
        GUI.DrawTexture(new Rect(x - 2.5f, y - 2.5f, 5f, 5f), dot);
        GUI.color = Color.white;
        GUI.Label(new Rect(18f, Screen.height - 34f, 900f, 26f), "WASD: Run   |   Alt: Walk   |   RMB: Aim   |   LMB: Fire   |   Shift + direction: Shoot dodge   |   Space: Jump   |   Esc: Cursor");
        GUI.color = previous;
    }

    private void OnDisable() { IsAiming = false; if (motor != null) motor.FaceView = false; if (tracer != null) tracer.enabled = false; if (muzzleFlash != null) muzzleFlash.intensity = 0f; }
    private void OnDestroy() { if (effectMaterial != null) Destroy(effectMaterial); if (dot != null) Destroy(dot); }
}
