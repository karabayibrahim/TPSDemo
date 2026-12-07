using UnityEngine;

public enum CityWeaponType { Pistol, Rifle, Shotgun, Other }

[CreateAssetMenu(menuName = "City/Weapon Animation Profile", fileName = "Weapon Animation Profile")]
public class CityWeaponAnimationProfile : ScriptableObject
{
    public CityWeaponType weaponType;
    [Tooltip("Override the weapon locomotion clips while retaining the CityPlayer states and parameters.")]
    public AnimatorOverrideController animationController;
    [Header("Aim pose")]
    [Range(0f, 1f)] public float groundedHandIKWeight = 0.8f;
    [Min(0.1f)] public float aimReach = 0.49f;
    public Vector3 supportHandOffset = new Vector3(-0.085f, -0.025f, -0.06f);
    public Vector3 rightHandRotation = new Vector3(0f, -90f, -8f);
    public Vector3 leftHandRotation = new Vector3(0f, 90f, 8f);
}
