using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Three weather states (Cloudy, Dark Cloudy, Rainy) with smooth transitions.
/// Weather does NOT change the time of day. It only layers on top of the DayNightCycle:
/// cloud cover, sky overcast, light dimming, fog, rain and lightning.
/// Change "Current Weather" in the inspector during Play mode to test transitions.
/// </summary>
[ExecuteAlways]
[DefaultExecutionOrder(50)]
public class WeatherController : MonoBehaviour
{
    [Header("Weather")]
    public WeatherType currentWeather = WeatherType.Cloudy;
    [Tooltip("Seconds to blend from one weather to another.")]
    [Range(0f, 300f)] public float transitionDuration = 25f;
    [Tooltip("Ease the transition (smooth start/end) instead of linear.")]
    public bool smoothTransition = true;

    [Header("Automatic Weather Changes")]
    public bool autoChangeWeather = false;
    [Tooltip("Minimum seconds a weather stays before changing.")]
    [Range(10f, 3600f)] public float minWeatherDuration = 180f;
    [Range(10f, 3600f)] public float maxWeatherDuration = 480f;
    [Tooltip("Relative chance of each weather being picked.")]
    [Range(0f, 10f)] public float cloudyChance = 5f;
    [Range(0f, 10f)] public float darkCloudyChance = 3f;
    [Range(0f, 10f)] public float rainyChance = 2f;
    [Tooltip("Rain can only start after dark clouds (Cloudy -> Dark -> Rainy -> Dark -> Cloudy).")]
    public bool realisticOrder = true;

    [Header("Profiles")]
    public WeatherProfile cloudy = WeatherProfile.DefaultCloudy();
    public WeatherProfile darkCloudy = WeatherProfile.DefaultDarkCloudy();
    public WeatherProfile rainy = WeatherProfile.DefaultRainy();
    [Tooltip("The daily storms the WeatherDirector picks from.")]
    public WeatherProfile rainOnly = WeatherProfile.DefaultRain();
    public WeatherProfile dryThunder = WeatherProfile.DefaultDryThunder();
    public WeatherProfile thunderstorm = WeatherProfile.DefaultThunderstorm();
    [Tooltip("The thunderstorm borrows the Dry Thunder sky, clouds, light and fog; only its rain and lightning come from the Thunderstorm profile.")]
    public bool thunderstormUsesDryThunderSky = true;
    private readonly WeatherProfile stormMix = new WeatherProfile();

    [Header("References")]
    public DynamicSkyController sky;
    public RainController rain;
    public LightningController lightning;
    [Tooltip("Sun/moon directional light (the one the DayNightCycle drives).")]
    public Light sunLight;

    [Header("What Weather Controls (Play mode only)")]
    public bool controlSunLight = true;
    public bool controlAmbient = true;
    public bool controlFog = true;
    public FogMode fogMode = FogMode.ExponentialSquared;
    [Tooltip("How much the fog colour takes the sunset sky colour at dawn/dusk.")]
    [Range(0f, 1f)] public float fogSunsetBlend = 0.6f;
    [Tooltip("Multiplies every profile's fog density (quick global fog tweak).")]
    [Range(0f, 5f)] public float fogDensityMultiplier = 1f;

    [Header("Read Only")]
    [SerializeField] private float transitionProgress = 1f;
    [SerializeField] private float secondsUntilNextChange;

    // Extra fog laid over the weather (the WeatherDirector's morning / night fog). Not saved, set every frame.
    [System.NonSerialized] public float extraFogDensity;
    [System.NonSerialized] public float extraFogBlend;
    [System.NonSerialized] public Color extraFogColor = Color.grey;

    /// <summary>The blended, currently active weather values.</summary>
    public WeatherProfile Current { get; private set; } = new WeatherProfile();
    public bool IsTransitioning => transitionProgress < 1f;

    private WeatherProfile from = new WeatherProfile();
    private WeatherType activeTarget;
    private bool initialized;

    // Base values captured from the DayNightCycle (so multipliers never stack up)
    private float baseIntensity, writtenIntensity = float.NaN;
    private Color baseLightColor, writtenLightColor = new Color(-1, -1, -1, -1);
    private Color baseAmbient, writtenAmbient = new Color(-1, -1, -1, -1);
    private float baseAmbientIntensity, writtenAmbientIntensity = float.NaN;
    private bool fogSaved;
    private bool savedFog;
    private float savedFogDensity;
    private Color savedFogColor;
    private FogMode savedFogMode;

    public WeatherProfile GetProfile(WeatherType type)
    {
        switch (type)
        {
            case WeatherType.DarkCloudy: return darkCloudy;
            case WeatherType.Rainy: return rainy;
            case WeatherType.Rain: return rainOnly;
            case WeatherType.DryThunder: return dryThunder;
            case WeatherType.Thunderstorm: return thunderstormUsesDryThunderSky ? StormMix() : thunderstorm;
            default: return cloudy;
        }
    }

    // Dry Thunder's sky and atmosphere with the Thunderstorm's rain and lightning
    private WeatherProfile StormMix()
    {
        stormMix.SetLerp(dryThunder, dryThunder, 1f);
        stormMix.rainIntensity = thunderstorm.rainIntensity;
        stormMix.lightningPerMinute = thunderstorm.lightningPerMinute;
        return stormMix;
    }

    /// <summary>Change weather from code.</summary>
    public void SetWeather(WeatherType type, bool instant = false)
    {
        currentWeather = type;
        BeginTransition(type, instant);
    }

    [ContextMenu("Weather/Cloudy")] private void MenuCloudy() => SetWeather(WeatherType.Cloudy);
    [ContextMenu("Weather/Dark Cloudy")] private void MenuDark() => SetWeather(WeatherType.DarkCloudy);
    [ContextMenu("Weather/Rainy")] private void MenuRainy() => SetWeather(WeatherType.Rainy);

    private void OnEnable()
    {
        initialized = false;
        if (sunLight == null) sunLight = RenderSettings.sun;
    }

    private void OnDisable()
    {
        if (!Application.isPlaying) return;
        RestoreLighting();
        if (rain != null) rain.Intensity = 0f;
        if (lightning != null) lightning.strikesPerMinute = 0f;
    }

    private void BeginTransition(WeatherType type, bool instant)
    {
        from.SetLerp(Current, Current, 0f);
        activeTarget = type;
        transitionProgress = (instant || transitionDuration <= 0f || !Application.isPlaying) ? 1f : 0f;
        if (transitionProgress >= 1f) Current.SetLerp(GetProfile(type), GetProfile(type), 1f);
    }

    private void Update()
    {
        if (!initialized)
        {
            initialized = true;
            activeTarget = currentWeather;
            Current.SetLerp(GetProfile(currentWeather), GetProfile(currentWeather), 1f);
            transitionProgress = 1f;
            secondsUntilNextChange = Random.Range(minWeatherDuration, Mathf.Max(minWeatherDuration, maxWeatherDuration));
        }

        // Edit mode: just show the selected weather so you can preview/tune it in the Scene view.
        if (!Application.isPlaying)
        {
            activeTarget = currentWeather;
            Current.SetLerp(GetProfile(currentWeather), GetProfile(currentWeather), 1f);
            transitionProgress = 1f;
            return;
        }

        // Inspector change during Play mode -> start a transition.
        if (currentWeather != activeTarget)
        {
            BeginTransition(currentWeather, false);
        }

        // Auto weather
        if (autoChangeWeather)
        {
            secondsUntilNextChange -= Time.deltaTime;
            if (secondsUntilNextChange <= 0f && !IsTransitioning)
            {
                currentWeather = PickNextWeather(currentWeather);
                BeginTransition(currentWeather, false);
                secondsUntilNextChange = Random.Range(minWeatherDuration, Mathf.Max(minWeatherDuration, maxWeatherDuration));
            }
        }

        // Blend
        WeatherProfile target = GetProfile(activeTarget);
        if (transitionProgress < 1f)
        {
            transitionProgress = Mathf.Clamp01(transitionProgress + Time.deltaTime / Mathf.Max(0.01f, transitionDuration));
            float t = smoothTransition ? Mathf.SmoothStep(0f, 1f, transitionProgress) : transitionProgress;
            Current.SetLerp(from, target, t);
        }
        else
        {
            // Keep live-updating so inspector tweaks to the active profile show immediately.
            Current.SetLerp(target, target, 1f);
        }

        if (rain != null) rain.Intensity = Current.rainIntensity;
        if (lightning != null) lightning.strikesPerMinute = Current.lightningPerMinute;
    }

    private WeatherType PickNextWeather(WeatherType now)
    {
        if (realisticOrder)
        {
            switch (now)
            {
                case WeatherType.Cloudy:
                    return Random.value * (cloudyChance + darkCloudyChance) < darkCloudyChance ? WeatherType.DarkCloudy : WeatherType.Cloudy;
                case WeatherType.Rainy:
                    return Random.value * (rainyChance + darkCloudyChance) < darkCloudyChance ? WeatherType.DarkCloudy : WeatherType.Rainy;
                default:
                    float total = cloudyChance + rainyChance + darkCloudyChance;
                    float r = Random.value * Mathf.Max(total, 0.0001f);
                    if (r < cloudyChance) return WeatherType.Cloudy;
                    if (r < cloudyChance + rainyChance) return WeatherType.Rainy;
                    return WeatherType.DarkCloudy;
            }
        }

        float sum = cloudyChance + darkCloudyChance + rainyChance;
        float pick = Random.value * Mathf.Max(sum, 0.0001f);
        if (pick < cloudyChance) return WeatherType.Cloudy;
        if (pick < cloudyChance + darkCloudyChance) return WeatherType.DarkCloudy;
        return WeatherType.Rainy;
    }

    private void LateUpdate()
    {
        if (!Application.isPlaying) return;

        float flash = lightning != null ? lightning.Flash : 0f;
        Color flashCol = lightning != null ? lightning.flashColor : Color.white;

        // ---- Sun / moon light ----
        if (controlSunLight && sunLight != null)
        {
            if (float.IsNaN(writtenIntensity) || !Mathf.Approximately(sunLight.intensity, writtenIntensity))
                baseIntensity = sunLight.intensity;
            if (sunLight.color != writtenLightColor)
                baseLightColor = sunLight.color;

            float gray = baseLightColor.grayscale;
            Color c = Color.Lerp(baseLightColor, new Color(gray, gray, gray, baseLightColor.a), Current.lightDesaturation);

            writtenIntensity = baseIntensity * Current.sunLightMultiplier;
            writtenLightColor = c;
            sunLight.intensity = writtenIntensity;
            sunLight.color = writtenLightColor;
        }

        // ---- Ambient ----
        if (controlAmbient)
        {
            float ambientFlash = lightning != null ? flash * lightning.ambientFlashIntensity : 0f;
            if (RenderSettings.ambientMode == AmbientMode.Flat || RenderSettings.ambientMode == AmbientMode.Trilight)
            {
                if (RenderSettings.ambientLight != writtenAmbient) baseAmbient = RenderSettings.ambientLight;
                writtenAmbient = baseAmbient * Current.ambientMultiplier + flashCol * ambientFlash;
                writtenAmbient.a = 1f;
                RenderSettings.ambientLight = writtenAmbient;
            }
            else
            {
                if (float.IsNaN(writtenAmbientIntensity) || !Mathf.Approximately(RenderSettings.ambientIntensity, writtenAmbientIntensity))
                    baseAmbientIntensity = RenderSettings.ambientIntensity;
                writtenAmbientIntensity = baseAmbientIntensity * Current.ambientMultiplier + ambientFlash;
                RenderSettings.ambientIntensity = writtenAmbientIntensity;
            }
        }

        // ---- Fog ----
        if (controlFog)
        {
            if (!fogSaved)
            {
                fogSaved = true;
                savedFog = RenderSettings.fog;
                savedFogDensity = RenderSettings.fogDensity;
                savedFogColor = RenderSettings.fogColor;
                savedFogMode = RenderSettings.fogMode;
            }

            float dayF = sky != null ? sky.DayFactor : 1f;
            float sunsetF = sky != null ? sky.SunsetFactor : 0f;
            Color fogCol = Color.Lerp(Current.fogNightColor, Current.fogDayColor, dayF);
            if (sky != null) fogCol = Color.Lerp(fogCol, sky.CurrentHorizonColor, sunsetF * fogSunsetBlend);
            fogCol = Color.Lerp(fogCol, extraFogColor, Mathf.Clamp01(extraFogBlend));
            fogCol += flashCol * flash * 0.1f;

            float density = Current.fogDensity * fogDensityMultiplier;
            density += extraFogDensity;
            if (Application.isPlaying) density *= GameSettings.FogAmount;   // Settings > Fog slider
            RenderSettings.fog = density > 0.00001f;
            RenderSettings.fogMode = fogMode;
            RenderSettings.fogDensity = density;
            RenderSettings.fogColor = fogCol;
        }
    }

    private void RestoreLighting()
    {
        if (sunLight != null && !float.IsNaN(writtenIntensity))
        {
            sunLight.intensity = baseIntensity;
            sunLight.color = baseLightColor;
        }
        writtenIntensity = float.NaN;

        if (writtenAmbient.r >= 0f) RenderSettings.ambientLight = baseAmbient;
        if (!float.IsNaN(writtenAmbientIntensity)) RenderSettings.ambientIntensity = baseAmbientIntensity;
        writtenAmbient = new Color(-1, -1, -1, -1);
        writtenAmbientIntensity = float.NaN;

        if (fogSaved)
        {
            RenderSettings.fog = savedFog;
            RenderSettings.fogDensity = savedFogDensity;
            RenderSettings.fogColor = savedFogColor;
            RenderSettings.fogMode = savedFogMode;
            fogSaved = false;
        }
    }
}
