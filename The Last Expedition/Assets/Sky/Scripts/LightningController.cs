using System.Collections;
using UnityEngine;

/// <summary>
/// Random lightning flashes (sky + clouds + ambient + optional flash light) with delayed thunder.
/// The WeatherController sets strikesPerMinute from the active weather profile.
/// </summary>
[DefaultExecutionOrder(40)]
public class LightningController : MonoBehaviour
{
    [Header("Frequency")]
    [Tooltip("Set automatically by the WeatherController. Average strikes per minute.")]
    [Range(0f, 30f)] public float strikesPerMinute = 0f;
    [Tooltip("Randomness of the gap between strikes (0 = perfectly regular).")]
    [Range(0f, 1f)] public float intervalRandomness = 0.7f;

    [Header("Flash")]
    [ColorUsage(false, true)] public Color flashColor = new Color(0.8f, 0.85f, 1f);
    [Tooltip("How much the flash brightens the sky behind the clouds and the clouds themselves.")]
    [Range(0f, 10f)] public float skyFlashMultiplier = 2.5f;
    [Tooltip("How much the flash brightens ambient light on the world.")]
    [Range(0f, 5f)] public float ambientFlashIntensity = 0.8f;
    [Tooltip("Number of quick flickers per strike.")]
    [Range(1, 8)] public int minFlickers = 1;
    [Range(1, 8)] public int maxFlickers = 4;
    [Range(0.01f, 0.5f)] public float flickerDuration = 0.08f;
    [Range(0f, 0.5f)] public float flickerGap = 0.06f;
    [Tooltip("Fade-out time after the last flicker.")]
    [Range(0.01f, 2f)] public float fadeOut = 0.35f;

    [Header("Flash Light (optional directional light that lights the world)")]
    public bool useFlashLight = true;
    [Range(0f, 10f)] public float flashLightIntensity = 2.5f;
    [Tooltip("Lowest angle (degrees above horizon) the flash comes from.")]
    [Range(5f, 90f)] public float flashLightMinElevation = 30f;
    public bool flashLightShadows = false;

    [Header("Thunder")]
    public AudioClip[] thunderClips;
    [Range(0f, 1f)] public float thunderVolume = 0.8f;
    [Tooltip("Seconds between flash and thunder (sound travel).")]
    [Range(0f, 10f)] public float thunderDelayMin = 0.5f;
    [Range(0f, 10f)] public float thunderDelayMax = 4f;
    [Range(0.5f, 1.5f)] public float thunderPitchMin = 0.85f;
    [Range(0.5f, 1.5f)] public float thunderPitchMax = 1.1f;

    [Header("Read Only")]
    [SerializeField] private float flash;
    public float Flash => flash;

    private float timer;
    private Light flashLight;
    private AudioSource thunderSource;
    private bool striking;

    private void OnEnable()
    {
        timer = NextInterval();
    }

    private void OnDisable()
    {
        flash = 0f;
        striking = false;
        if (flashLight != null) flashLight.enabled = false;
    }

    [ContextMenu("Strike Now")]
    public void StrikeNow()
    {
        if (Application.isPlaying && !striking) StartCoroutine(Strike());
    }

    private float NextInterval()
    {
        if (strikesPerMinute <= 0.001f) return 5f;
        float mean = 60f / strikesPerMinute;
        return Mathf.Max(0.3f, mean * Random.Range(1f - intervalRandomness, 1f + intervalRandomness));
    }

    private void Update()
    {
        if (strikesPerMinute <= 0.001f)
        {
            timer = Mathf.Min(timer, 5f);
            return;
        }

        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            timer = NextInterval();
            if (!striking) StartCoroutine(Strike());
        }
    }

    private IEnumerator Strike()
    {
        striking = true;
        EnsureFlashLight();

        if (flashLight != null)
        {
            flashLight.transform.rotation = Quaternion.Euler(Random.Range(flashLightMinElevation, 90f), Random.Range(0f, 360f), 0f);
            flashLight.color = flashColor;
            flashLight.shadows = flashLightShadows ? LightShadows.Soft : LightShadows.None;
        }

        int flickers = Random.Range(Mathf.Min(minFlickers, maxFlickers), Mathf.Max(minFlickers, maxFlickers) + 1);
        for (int i = 0; i < flickers; i++)
        {
            float peak = Random.Range(0.5f, 1f);
            SetFlash(peak);
            yield return new WaitForSeconds(flickerDuration * Random.Range(0.6f, 1.4f));
            SetFlash(peak * 0.15f);
            yield return new WaitForSeconds(flickerGap * Random.Range(0.5f, 1.5f));
        }

        float start = flash;
        float t = 0f;
        while (t < fadeOut)
        {
            t += Time.deltaTime;
            SetFlash(Mathf.Lerp(start, 0f, t / fadeOut));
            yield return null;
        }
        SetFlash(0f);
        striking = false;

        PlayThunder();
    }

    private void SetFlash(float value)
    {
        flash = value;
        if (flashLight != null)
        {
            flashLight.enabled = useFlashLight && value > 0.001f;
            flashLight.intensity = value * flashLightIntensity;
        }
    }

    private void EnsureFlashLight()
    {
        if (!useFlashLight || flashLight != null) return;
        var go = new GameObject("Lightning Flash Light (runtime)");
        go.transform.SetParent(transform, false);
        flashLight = go.AddComponent<Light>();
        flashLight.type = LightType.Directional;
        flashLight.enabled = false;
    }

    private void PlayThunder()
    {
        if (thunderClips == null || thunderClips.Length == 0) return;
        AudioClip clip = thunderClips[Random.Range(0, thunderClips.Length)];
        if (clip == null) return;
        StartCoroutine(ThunderAfter(Random.Range(Mathf.Min(thunderDelayMin, thunderDelayMax), Mathf.Max(thunderDelayMin, thunderDelayMax)), clip));
    }

    private IEnumerator ThunderAfter(float delay, AudioClip clip)
    {
        yield return new WaitForSeconds(delay);
        if (thunderSource == null)
        {
            thunderSource = gameObject.AddComponent<AudioSource>();
            thunderSource.playOnAwake = false;
            thunderSource.spatialBlend = 0f;
        }
        thunderSource.pitch = Random.Range(thunderPitchMin, thunderPitchMax);
        thunderSource.PlayOneShot(clip, thunderVolume);
    }
}
