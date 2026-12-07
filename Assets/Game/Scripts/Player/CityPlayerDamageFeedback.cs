using UnityEngine;

[RequireComponent(typeof(CityDamageable))]
public class CityPlayerDamageFeedback : MonoBehaviour
{
    public Camera view;
    [Range(0f, 0.5f)] public float bloodOpacity = 0.22f;
    [Min(0.1f)] public float fadeDuration = 1.5f;
    public int HitCount { get; private set; }
    public Vector3 LastAttackerPosition { get; private set; }
    public float Visibility => Mathf.Clamp01(remaining / fadeDuration);
    private struct Indicator { public Vector3 position; public float remaining; }
    private readonly Indicator[] indicators = new Indicator[4];
    private int nextIndicator;
    private float remaining;
    private CityDamageable health;
    private Texture2D blood, arrow;

    private void Awake()
    {
        health = GetComponent<CityDamageable>(); health.invulnerable = true;
        if (view == null) view = Camera.main;
        blood = new Texture2D(256, 256, TextureFormat.RGBA32, false); blood.wrapMode = TextureWrapMode.Clamp;
        var random = new System.Random(91); var spots = new Vector3[18];
        for (int i = 0; i < spots.Length; i++)
        {
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            float radius = 0.6f + (float)random.NextDouble() * 0.4f;
            spots[i] = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0.04f + (float)random.NextDouble() * 0.1f);
        }
        var pixels = new Color[256 * 256];
        for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++)
        {
            Vector2 p = new Vector2(x / 127.5f - 1f, y / 127.5f - 1f);
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1.25f, p.magnitude)) * 0.4f;
            foreach (var spot in spots) a = Mathf.Max(a, Mathf.Clamp01(1f - Vector2.Distance(p, spot) / spot.z) * 0.9f);
            pixels[y * 256 + x] = new Color(0.48f, 0.015f, 0.025f, a);
        }
        blood.SetPixels(pixels); blood.Apply();
        arrow = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        var arrowPixels = new Color[1024];
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
            arrowPixels[y * 32 + x] = y > 5 && y < 29 && Mathf.Abs(x - 15.5f) < (29 - y) * 0.55f ? Color.white : Color.clear;
        arrow.SetPixels(arrowPixels); arrow.Apply();
    }
    private void OnEnable() { if (health == null) health = GetComponent<CityDamageable>(); health.Hit += OnHit; }
    private void OnDisable() { if (health != null) health.Hit -= OnHit; }
    private void OnHit(CityHitInfo hit)
    {
        HitCount++; remaining = fadeDuration; LastAttackerPosition = hit.attackerPosition;
        indicators[nextIndicator] = new Indicator { position = hit.attackerPosition, remaining = fadeDuration };
        nextIndicator = (nextIndicator + 1) % indicators.Length;
    }
    private void Update()
    {
        remaining = Mathf.Max(0f, remaining - Time.deltaTime);
        for (int i = 0; i < indicators.Length; i++) indicators[i].remaining = Mathf.Max(0f, indicators[i].remaining - Time.deltaTime);
    }
    private void OnGUI()
    {
        if (blood == null || view == null || remaining <= 0f) return;
        Color previous = GUI.color; Matrix4x4 matrix = GUI.matrix;
        GUI.color = new Color(1f, 1f, 1f, Visibility * bloodOpacity);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), blood);
        Vector2 center = new Vector2(Screen.width, Screen.height) * 0.5f;
        float radius = Mathf.Min(Screen.width, Screen.height) * 0.3f;
        for (int i = 0; i < indicators.Length; i++)
        {
            if (indicators[i].remaining <= 0f) continue;
            Vector3 direction = Vector3.ProjectOnPlane(indicators[i].position - transform.position, Vector3.up);
            float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(view.transform.forward, Vector3.up), direction, Vector3.up);
            GUI.color = new Color(0.85f, 0.08f, 0.06f, Mathf.Clamp01(indicators[i].remaining / fadeDuration) * 0.8f);
            GUIUtility.RotateAroundPivot(angle, center);
            GUI.DrawTexture(new Rect(center.x - 14f, center.y - radius - 14f, 28f, 28f), arrow);
            GUI.matrix = matrix;
        }
        GUI.matrix = matrix; GUI.color = previous;
    }
    private void OnDestroy() { if (blood != null) Destroy(blood); if (arrow != null) Destroy(arrow); }
}
