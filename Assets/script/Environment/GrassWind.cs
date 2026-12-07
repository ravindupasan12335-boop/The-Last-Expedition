using UnityEngine;

/// <summary>
/// One per scene (optional). Drives the wind of every "TLE/Grass Wind" material at once.
/// By default it follows the sky's low-cloud wind direction and the weather's wind multiplier,
/// so grass bends harder when it rains. Without this object each grass material uses its own wind values.
/// Made by Tools > The Last Expedition > Grass > Add Low-Poly Grass To Terrain.
/// </summary>
[ExecuteAlways]
public class GrassWind : MonoBehaviour
{
    [Tooltip("How far the blade tips lean (metres at the tip of a 1 m blade).")]
    [Range(0f, 1.5f)] public float strength = 0.25f;
    [Range(0f, 6f)] public float speed = 1.6f;
    [Tooltip("Extra push of the rolling gust waves.")]
    [Range(0f, 1.5f)] public float gustStrength = 0.35f;
    [Tooltip("Size of a gust wave on the ground (metres).")]
    [Range(2f, 60f)] public float gustSize = 14f;
    [Range(0f, 0.3f)] public float flutter = 0.06f;

    [Header("Direction")]
    [Tooltip("Follow the cloud wind of the Dynamic Sky Controller (if there is one).")]
    public bool followSky = true;
    [Tooltip("Used when not following the sky (degrees, 0 = +Z / north).")]
    [Range(0f, 360f)] public float direction = 70f;

    [Header("Weather")]
    [Tooltip("Multiply strength and speed by the weather's Wind Speed Multiplier (rain = stronger).")]
    public bool followWeather = true;
    [Range(0f, 1f)] public float weatherInfluence = 0.6f;

    static readonly int OnId = Shader.PropertyToID("_TLE_GrassWindOn");
    static readonly int DirId = Shader.PropertyToID("_TLE_GrassWindDir");
    static readonly int ParamsId = Shader.PropertyToID("_TLE_GrassWindParams");
    static readonly int TimeId = Shader.PropertyToID("_TLE_GrassTime");

    DynamicSkyController sky;
    float time, mul = 1f;
    Vector2 dirNow;

    void OnEnable()
    {
        sky = FindAnyObjectByType<DynamicSkyController>();
        dirNow = FixedDir();
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.EditorApplication.update += Update;
#endif
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= Update;
#endif
        Shader.SetGlobalFloat(OnId, 0f);
    }

    double lastEditorTime;

    Vector2 FixedDir()
    {
        float r = direction * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(r), Mathf.Cos(r));
    }

    void Update()
    {
        float dt;
        if (Application.isPlaying) dt = Time.deltaTime;
        else
        {
            // Edit mode: real time, so the grass waves in the Scene view too.
            double now = Time.realtimeSinceStartupAsDouble;
            dt = Mathf.Clamp((float)(now - lastEditorTime), 0f, 0.1f);
            lastEditorTime = now;
        }

        Vector2 target = FixedDir();
        float targetMul = 1f;
        if (sky != null && sky.isActiveAndEnabled)
        {
            if (followSky)
            {
                Vector3 w = sky.LowCloudWindWorld;
                if (new Vector2(w.x, w.z).sqrMagnitude > 1e-6f) target = new Vector2(w.x, w.z).normalized;
            }
            if (followWeather && sky.weather != null && sky.weather.isActiveAndEnabled && sky.weather.Current != null)
                targetMul = Mathf.Lerp(1f, sky.weather.Current.windSpeedMultiplier, weatherInfluence);
        }

        // Ease changes so the grass never snaps.
        dirNow = Vector2.Lerp(dirNow, target, 1f - Mathf.Exp(-dt * 0.5f)).normalized;
        mul = Mathf.Lerp(mul, targetMul, 1f - Mathf.Exp(-dt * 0.5f));
        // Integrate time with speed so changing the speed doesn't make the grass jump.
        time += dt * mul;
        if (time > 10000f) time -= 10000f;

        Shader.SetGlobalFloat(OnId, 1f);
        Shader.SetGlobalVector(DirId, new Vector4(dirNow.x, 0f, dirNow.y, strength * Mathf.Sqrt(mul)));
        Shader.SetGlobalVector(ParamsId, new Vector4(speed, gustStrength * mul, gustSize, flutter));
        Shader.SetGlobalFloat(TimeId, time);
    }

    void OnDrawGizmosSelected()
    {
        Vector3 d = new Vector3(dirNow.x, 0f, dirNow.y);
        Gizmos.color = new Color(0.6f, 1f, 0.6f);
        Vector3 p = transform.position;
        Gizmos.DrawLine(p, p + d * 4f);
        Gizmos.DrawLine(p + d * 4f, p + d * 3f + Vector3.Cross(Vector3.up, d) * 0.6f);
        Gizmos.DrawLine(p + d * 4f, p + d * 3f - Vector3.Cross(Vector3.up, d) * 0.6f);
    }
}
