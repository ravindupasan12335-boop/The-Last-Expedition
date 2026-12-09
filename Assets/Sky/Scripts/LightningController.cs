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

    [Header("Visible Bolts")]
    [Tooltip("Draw a bolt in the sky for most strikes (the rest are flashes inside the clouds).")]
    public bool showBolts = true;
    [Range(0f, 1f)] public float boltChance = 0.7f;
    [Tooltip("How far away bolts strike (metres). Keep under the camera's far clip plane.")]
    [Range(50f, 3000f)] public float boltMinDistance = 250f;
    [Range(50f, 3000f)] public float boltMaxDistance = 850f;
    [Tooltip("Height of the cloud base the bolts come out of, above the camera (metres).")]
    [Range(50f, 1000f)] public float boltCloudHeight = 330f;
    [Tooltip("Bolt thickness as a share of its distance (0.011 = 11 m wide glow at 1 km).")]
    [Range(0.001f, 0.05f)] public float boltWidth = 0.011f;
    [Range(0f, 50f)] public float boltIntensity = 10f;
    [Tooltip("Chance a bolt strikes in front of you (inside your view) instead of anywhere around.")]
    [Range(0f, 1f)] public float boltInViewChance = 0.55f;
    public Shader boltShader;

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
    private LightningBolt bolt;
    private bool boltOn;
    private float boltDistance;
    private readonly System.Random flickerRng = new System.Random();

    /// <summary>
    /// Set by WeatherAudio: called the moment a strike starts with the bolt's distance in metres (-1 = a flash inside
    /// the clouds). Return true = it plays the thunder itself (then the Thunder Clips here are not used).
    /// </summary>
    public static System.Func<float, bool> ThunderOverride;
    private bool thunderHandled;

    private void OnEnable()
    {
        timer = NextInterval();
    }

    private void OnDisable()
    {
        flash = 0f;
        striking = false;
        if (flashLight != null) flashLight.enabled = false;
        if (bolt != null) bolt.Hide();
        boltOn = false;
    }

    [ContextMenu("Strike Now")]
    public void StrikeNow()
    {
        if (Application.isPlaying && !striking) StartCoroutine(Strike());
    }

    /// <summary>A fixed gap between strikes in seconds (the WeatherDirector sets it for each storm). While set, it decides
    /// the timing; Strikes Per Minute then only switches the lightning on and off. -1 = not set.</summary>
    [System.NonSerialized] public float gapMin = -1f, gapMax = -1f;

    /// <summary>Strike every <paramref name="min"/>..<paramref name="max"/> seconds from now on (the first one too). -1 = back to Strikes Per Minute.</summary>
    public void SetGap(float min, float max)
    {
        gapMin = min;
        gapMax = Mathf.Max(min, max);
        if (gapMin > 0f) timer = Random.Range(gapMin, gapMax);
    }

    private float NextInterval()
    {
        if (gapMin > 0f) return Random.Range(gapMin, gapMax);
        if (strikesPerMinute <= 0.001f) return 5f;
        float mean = 60f / strikesPerMinute;
        return Mathf.Max(0.3f, mean * Random.Range(1f - intervalRandomness, 1f + intervalRandomness));
    }

    private void Update()
    {
        if (strikesPerMinute <= 0.001f)
        {
            if (gapMin <= 0f) timer = Mathf.Min(timer, 5f);   // with a fixed gap the countdown waits for the storm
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

        float lightYaw = Random.Range(0f, 360f);
        boltOn = showBolts && Random.value < boltChance && PlaceBolt(out lightYaw);

        if (flashLight != null)
        {
            flashLight.transform.rotation = Quaternion.Euler(Random.Range(flashLightMinElevation, 90f), lightYaw, 0f);
            flashLight.color = flashColor;
            flashLight.shadows = flashLightShadows ? LightShadows.Soft : LightShadows.None;
        }

        thunderHandled = ThunderOverride != null && ThunderOverride(boltOn ? boltDistance : -1f);   // timed from the flash

        int flickers = Random.Range(Mathf.Min(minFlickers, maxFlickers), Mathf.Max(minFlickers, maxFlickers) + 1);
        for (int i = 0; i < flickers; i++)
        {
            float peak = Random.Range(0.5f, 1f);
            if (boltOn && i > 0) bolt.Flicker(flickerRng);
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
        if (bolt != null) bolt.Hide();
        striking = false;

        // Sound travels about 343 m a second: a seen bolt's thunder comes as late as its distance says
        if (!thunderHandled) PlayThunder(boltOn ? boltDistance / 343f : -1f);
        boltOn = false;
    }

    // Where this strike's bolt comes down: often in front of you, at a distance, from the cloud base to the
    // ground or the sea. Also gives the flash light's direction (from the bolt towards you).
    private bool PlaceBolt(out float lightYaw)
    {
        lightYaw = 0f;
        Camera cam = Camera.main;
        if (cam == null) return false;
        if (bolt == null)
        {
            var go = new GameObject("Lightning Bolt (runtime)");
            go.transform.SetParent(transform, false);
            bolt = go.AddComponent<LightningBolt>();
        }
        bolt.Init(boltShader, flashColor, boltIntensity);              // every strike, so inspector tweaks show
        if (!bolt.Ready) return false;

        Vector3 eye = cam.transform.position;
        float far = cam.farClipPlane * 0.92f;
        float maxD = Mathf.Min(Mathf.Max(boltMinDistance, boltMaxDistance), Mathf.Sqrt(Mathf.Max(100f, far * far - boltCloudHeight * boltCloudHeight)));
        float dist = Random.Range(Mathf.Min(boltMinDistance, maxD), maxD);

        Vector3 fwd = cam.transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        fwd.Normalize();
        float yaw = Random.value < boltInViewChance
            ? Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg + Random.Range(-0.8f, 0.8f) * cam.fieldOfView
            : Random.Range(0f, 360f);
        Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        Vector3 ground = eye + dir * dist;
        float groundY = eye.y - 30f;
        if (Physics.Raycast(new Vector3(ground.x, eye.y + boltCloudHeight, ground.z), Vector3.down, out RaycastHit hit, boltCloudHeight + 400f, ~0, QueryTriggerInteraction.Ignore))
            groundY = hit.point.y;
        OceanSurface ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled) groundY = Mathf.Max(groundY, ocean.SeaLevel);
        ground.y = groundY;
        Vector3 top = new Vector3(ground.x, eye.y + boltCloudHeight, ground.z)
                    + new Vector3(Random.Range(-0.15f, 0.15f), 0f, Random.Range(-0.15f, 0.15f)) * boltCloudHeight;

        bolt.Strike(top, ground, Vector3.Cross(Vector3.up, dir), dist * boltWidth, Random.Range(0, int.MaxValue));
        boltDistance = (ground - eye).magnitude;
        lightYaw = yaw + 180f;
        return true;
    }

    private void SetFlash(float value)
    {
        flash = value;
        if (boltOn && bolt != null) bolt.SetBrightness(Mathf.Clamp01(value * 1.4f));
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

    private void PlayThunder(float delay)
    {
        if (thunderClips == null || thunderClips.Length == 0) return;
        AudioClip clip = thunderClips[Random.Range(0, thunderClips.Length)];
        if (clip == null) return;
        if (delay < 0f) delay = Random.Range(Mathf.Min(thunderDelayMin, thunderDelayMax), Mathf.Max(thunderDelayMin, thunderDelayMax));
        StartCoroutine(ThunderAfter(delay, clip));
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
