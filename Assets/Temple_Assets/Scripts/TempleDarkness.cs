using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Makes the temple dark: while the camera is inside this box (Size, centred on this object) the sky ambient light,
/// reflections and the sun are turned down and the picture gets a lower exposure. It fades over Blend Distance at
/// the edges, and everything goes back to normal outside. Tune the values live in Play mode.
/// Added by Tools > Temple > Add Temple Darkness (open scene).
/// </summary>
public class TempleDarkness : MonoBehaviour
{
    [Tooltip("Box (metres) around the temple, centred on this object, in its own rotation.")]
    public Vector3 size = new Vector3(220f, 30f, 210f);
    [Tooltip("The darkness fades in over this many metres inside the box edge.")]
    [Min(0.1f)] public float blendDistance = 6f;

    [Header("Inside the temple (1 = unchanged, 0 = none)")]
    [Range(0f, 1f)] public float ambient = 0.2f;
    [Range(0f, 1f)] public float reflections = 0.25f;
    [Range(0f, 1f)] public float sun = 0.35f;
    [Tooltip("Picture exposure inside (stops; negative = darker).")]
    [Range(-4f, 0f)] public float exposure = -0.9f;

    [Tooltip("The sun (empty = the first directional light / RenderSettings.sun).")]
    public Light sunLight;

    float baseAmbient = 1f, baseReflection = 1f, baseSun = 1f, weight;
    Volume volume;
    ColorAdjustments color;

    /// <summary>0 outside .. 1 deep inside.</summary>
    public float Weight => weight;

    void OnEnable()
    {
        if (sunLight == null) sunLight = RenderSettings.sun;
        if (sunLight == null)
            foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sunLight = l; break; }
        var go = new GameObject("Temple Darkness Volume") { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(transform, false);
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true; volume.priority = 50; volume.weight = 0f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.hideFlags = HideFlags.DontSave;
        color = profile.Add<ColorAdjustments>();
        color.postExposure.overrideState = true;
        volume.sharedProfile = profile;
        Remember();
    }

    void OnDisable()
    {
        Apply(0f);
        if (volume != null) { Destroy(volume.sharedProfile); Destroy(volume.gameObject); }
    }

    void Remember()
    {
        baseAmbient = RenderSettings.ambientIntensity;
        baseReflection = RenderSettings.reflectionIntensity;
        if (sunLight != null) baseSun = sunLight.intensity;
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        float w = cam != null ? Inside(cam.transform.position) : 0f;
        if (weight <= 0f && w <= 0f) { Remember(); return; }   // outside: follow other scripts (day / night) that change these
        if (weight <= 0f) Remember();                            // just walked in: remember the outside values
        Apply(w);
    }

    void Apply(float w)
    {
        weight = w;
        RenderSettings.ambientIntensity = baseAmbient * Mathf.Lerp(1f, ambient, w);
        RenderSettings.reflectionIntensity = baseReflection * Mathf.Lerp(1f, reflections, w);
        if (sunLight != null) sunLight.intensity = baseSun * Mathf.Lerp(1f, sun, w);
        if (volume != null) { volume.weight = w; color.postExposure.value = exposure; }
    }

    /// <summary>0 outside the box, 1 at least Blend Distance inside it.</summary>
    public float Inside(Vector3 world)
    {
        Vector3 p = transform.InverseTransformPoint(world);
        Vector3 h = size * 0.5f;
        float d = Mathf.Min(h.x - Mathf.Abs(p.x), Mathf.Min(h.y - Mathf.Abs(p.y), h.z - Mathf.Abs(p.z)));   // metres to the nearest side
        return Mathf.Clamp01(d / blendDistance);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.3f, 0.2f, 0.6f, 0.8f);
        Gizmos.DrawWireCube(Vector3.zero, size);
    }
}
