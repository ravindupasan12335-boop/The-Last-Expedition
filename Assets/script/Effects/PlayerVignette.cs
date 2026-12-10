using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The shared screen-edge (vignette) flash in the player's view. Any script can call:
///     PlayerVignette.Play("Electric");      // a style from Resources/PlayerVignetteSettings
///     PlayerVignette.Play(myStyle);          // or a style object of its own
/// It makes its own high-priority global URP Volume with a Vignette override at runtime and fades its weight,
/// so the scene's Global Volume (its normal soft vignette) is untouched and comes back when the flash ends.
/// A new Play replaces the one showing. Styles (colour, strength, timing, flicker) are edited in the settings asset.
/// </summary>
public class PlayerVignette : MonoBehaviour
{
    const string SettingsPath = "PlayerVignetteSettings";
    static PlayerVignette instance;
    static PlayerVignetteSettings settings;

    Volume volume;
    Vignette vignette;
    PlayerVignetteSettings.Style style;
    float startTime = -100f;

    public static PlayerVignetteSettings Settings
    {
        get
        {
            if (settings == null) settings = Resources.Load<PlayerVignetteSettings>(SettingsPath);
            if (settings == null) settings = ScriptableObject.CreateInstance<PlayerVignetteSettings>();   // built-in defaults
            return settings;
        }
    }

    /// <summary>Plays the named style from the settings asset (the first style if the name isn't found).</summary>
    public static void Play(string styleName) => Play(Settings.Find(styleName));

    public static void Play(PlayerVignetteSettings.Style s)
    {
        if (s == null) return;
        if (instance == null) instance = new GameObject("Player Vignette").AddComponent<PlayerVignette>();
        instance.style = s;
        instance.startTime = Time.unscaledTime;
        instance.enabled = true;
    }

    /// <summary>True while a flash is showing.</summary>
    public static bool IsPlaying => instance != null && instance.enabled && instance.volume != null && instance.volume.weight > 0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; settings = null; }

    void Awake()
    {
        volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 100f;
        volume.weight = 0f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "Player Vignette (runtime)";
        vignette = profile.Add<Vignette>(true);
        volume.profile = profile;
    }

    void OnDestroy()
    {
        if (volume != null && volume.profile != null) Destroy(volume.profile);
        if (instance == this) instance = null;
    }

    void Update()
    {
        if (style == null) { volume.weight = 0f; enabled = false; return; }
        float t = Time.unscaledTime - startTime;
        float total = style.fadeIn + style.hold + style.fadeOut;
        if (t >= total) { volume.weight = 0f; enabled = false; return; }

        float env = t < style.fadeIn ? (style.fadeIn > 0f ? t / style.fadeIn : 1f)
                  : t < style.fadeIn + style.hold ? 1f
                  : 1f - (t - style.fadeIn - style.hold) / Mathf.Max(0.0001f, style.fadeOut);
        float jitter = style.flicker > 0f ? 1f + style.flicker * (Mathf.PerlinNoise(t * style.flickerSpeed, 0.37f) * 2f - 1f) : 1f;

        volume.weight = Mathf.Clamp01(env);
        vignette.color.value = style.color;
        vignette.intensity.value = Mathf.Clamp01(style.intensity * jitter);
        vignette.smoothness.value = style.smoothness;
    }
}
