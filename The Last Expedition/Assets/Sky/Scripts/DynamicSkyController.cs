using System;
using UnityEngine;
using UnityEngine.Rendering;

[Serializable]
public class CloudLayerSettings
{
    public bool enabled = true;

    [Header("Wind / Movement")]
    [Tooltip("Compass direction the clouds travel toward. 0 = +Z (north), 90 = +X (east).")]
    [Range(0f, 360f)] public float windDirection = 60f;
    [Tooltip("Constant speed the clouds drift at (sky units per second). Lower clouds should be faster than higher clouds.")]
    [Range(0f, 0.2f)] public float windSpeed = 0.02f;
    [Tooltip("How fast cloud shapes slowly change/morph while moving. 0 = rigid shapes.")]
    [Range(0f, 0.2f)] public float evolutionSpeed = 0.015f;

    [Header("Shape")]
    [Tooltip("Size of the cloud pattern. Higher = smaller, more numerous clouds.")]
    [Range(0.05f, 10f)] public float scale = 1.6f;
    [Tooltip("How much of the sky this layer covers. Only used when NO WeatherController is driving the sky.")]
    [Range(0f, 1f)] public float coverage = 0.45f;
    [Tooltip("Opacity of the clouds. Only used when NO WeatherController is driving the sky.")]
    [Range(0f, 4f)] public float density = 1.4f;
    [Tooltip("Edge softness. Low = hard cartoony edges, high = soft hazy edges.")]
    [Range(0.01f, 1f)] public float softness = 0.22f;
    [Tooltip("Number of noise octaves. More = more detail (costs more GPU).")]
    [Range(1, 8)] public int octaves = 5;
    [Tooltip("Scale of the small eroding detail noise on edges.")]
    [Range(0.5f, 12f)] public float detailScale = 4f;
    [Tooltip("How much the detail noise eats into the clouds (wispy edges).")]
    [Range(0f, 1f)] public float detailStrength = 0.25f;
    [Tooltip("Domain warp: swirls / billows the shapes.")]
    [Range(0f, 4f)] public float warpStrength = 1.2f;
    [Tooltip("Stretch factor. 1 = round puffy clouds, 3+ = long streaky cirrus.")]
    [Range(1f, 8f)] public float stretch = 1f;
    [Tooltip("Point the stretch along the wind direction.")]
    public bool alignStretchToWind = true;
    [Tooltip("Stretch direction (degrees) when not aligned to wind.")]
    [Range(0f, 360f)] public float stretchAngle = 0f;
    [Tooltip("Dome curvature. Low = clouds squash hard toward the horizon, high = flatter projection.")]
    [Range(0.01f, 1f)] public float curvature = 0.18f;
    [Tooltip("How high above the horizon the clouds fade in.")]
    [Range(0.001f, 0.5f)] public float horizonFade = 0.08f;
    [Tooltip("Final opacity multiplier for this layer.")]
    [Range(0f, 1f)] public float opacity = 1f;

    [Header("Lighting")]
    [Tooltip("Strength of self-shadowing (the side away from the sun gets darker).")]
    [Range(0f, 3f)] public float shadowStrength = 1.1f;
    [Tooltip("How far toward the sun the shadow sample is taken.")]
    [Range(0f, 2f)] public float lightStep = 0.35f;
    [Tooltip("Darkens the thick centres of clouds.")]
    [Range(0f, 1f)] public float thicknessDarkening = 0.35f;
    [Tooltip("Bright rim glow on cloud edges near the sun/moon.")]
    [Range(0f, 10f)] public float silverLiningIntensity = 2f;
    [Tooltip("Forward scattering (0 = wide glow, 0.95 = tight glow right around the sun).")]
    [Range(0f, 0.99f)] public float silverLiningSpread = 0.6f;
    [Tooltip("How much sky colour tints the clouds.")]
    [Range(0f, 1f)] public float ambientMix = 0.25f;
    [Range(0f, 3f)] public float brightness = 1f;
    public Color tint = Color.white;

    public static CloudLayerSettings DefaultLow()
    {
        return new CloudLayerSettings();
    }

    public static CloudLayerSettings DefaultHigh()
    {
        return new CloudLayerSettings
        {
            windDirection = 75f,
            windSpeed = 0.006f,
            evolutionSpeed = 0.006f,
            scale = 0.9f,
            coverage = 0.4f,
            density = 0.8f,
            softness = 0.35f,
            octaves = 5,
            detailScale = 6f,
            detailStrength = 0.4f,
            warpStrength = 1.8f,
            stretch = 3.5f,
            curvature = 0.3f,
            horizonFade = 0.12f,
            opacity = 0.75f,
            shadowStrength = 0.4f,
            lightStep = 0.2f,
            thicknessDarkening = 0.1f,
            silverLiningIntensity = 1.2f,
            silverLiningSpread = 0.5f,
            ambientMix = 0.35f,
            brightness = 1.05f
        };
    }
}

/// <summary>
/// Drives the "TheLastExpedition/DynamicSky" skybox: sky colours, sun, moon, stars, galaxy and
/// two layers of procedural clouds. Reads the DayNightCycle (or the sun light when the cycle is off)
/// and the WeatherController. Every meaningful value is exposed in the inspector.
/// </summary>
[ExecuteAlways]
[DefaultExecutionOrder(100)]
public class DynamicSkyController : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Material using the TheLastExpedition/DynamicSky shader.")]
    public Material skyMaterial;
    [Tooltip("Assign the material to Lighting > Environment > Skybox automatically.")]
    public bool applyAsSkybox = true;
    [Tooltip("Optional. When active, the sun/moon/stars follow the cycle. When off, the sky follows the Sun Light rotation.")]
    public DayNightCycle dayNightCycle;
    [Tooltip("Directional light. Used for the sun direction when the DayNightCycle is off/missing.")]
    public Light sunLight;
    [Tooltip("Optional. Weather sets cloud coverage, darkness, overcast etc.")]
    public WeatherController weather;
    [Tooltip("Hide the DayNightCycle's flat cylinder sun/moon (the sky draws its own sun and moon).")]
    public bool hideDayNightCircles = true;

    [Header("Preview / Testing (sky only, does NOT change your lighting)")]
    [Tooltip("Override the sun position in the sky only, so you can preview sunset/night while keeping normal lighting.")]
    public bool overrideSunPosition = false;
    [Range(-90f, 90f)] public float previewSunElevation = 35f;
    [Range(0f, 360f)] public float previewSunAzimuth = 90f;
    [Tooltip("Animate clouds and stars in the Scene view while not in Play mode.")]
    public bool animateInEditMode = false;

    [Header("Time Of Day Thresholds (sun height: 1 = overhead, 0 = horizon, -1 = below)")]
    [Range(-1f, 1f)] public float dayFullAtSunHeight = 0.15f;
    [Range(-1f, 1f)] public float nightFullAtSunHeight = -0.18f;
    [Tooltip("Sun height where the sunset colours peak.")]
    [Range(-0.5f, 0.5f)] public float sunsetPeakAtSunHeight = 0.0f;
    [Tooltip("How wide (in sun height) the sunset period lasts.")]
    [Range(0.01f, 1f)] public float sunsetWidth = 0.22f;
    [Range(0f, 1f)] public float sunsetStrength = 1f;

    [Header("Sky Colours")]
    [ColorUsage(false, true)] public Color dayZenithColor = new Color(0.20f, 0.42f, 0.82f);
    [ColorUsage(false, true)] public Color dayHorizonColor = new Color(0.62f, 0.78f, 0.95f);
    [ColorUsage(false, true)] public Color sunsetZenithColor = new Color(0.25f, 0.28f, 0.52f);
    [ColorUsage(false, true)] public Color sunsetHorizonColor = new Color(1.0f, 0.48f, 0.20f);
    [ColorUsage(false, true)] public Color nightZenithColor = new Color(0.004f, 0.007f, 0.02f);
    [ColorUsage(false, true)] public Color nightHorizonColor = new Color(0.02f, 0.035f, 0.07f);
    [ColorUsage(false, true)] public Color groundColor = new Color(0.25f, 0.27f, 0.3f);
    [Tooltip("How quickly the horizon colour gives way to the zenith colour.")]
    [Range(0.1f, 12f)] public float horizonSharpness = 3.5f;
    [Tooltip("Moves the horizon colour band up/down.")]
    [Range(-0.5f, 0.5f)] public float horizonOffset = 0f;
    [Tooltip("How tightly the sunset glow hugs the sun's side of the sky.")]
    [Range(0.1f, 16f)] public float sunsetSpread = 3f;
    [Tooltip("How much sunset colour reaches the side of the sky opposite the sun.")]
    [Range(0f, 1f)] public float sunsetSkyWide = 0.25f;
    [Tooltip("How fast the horizon fades into the ground colour below the horizon.")]
    [Range(0.5f, 50f)] public float groundBlend = 8f;
    [Range(0f, 4f)] public float skyExposure = 1f;
    [Range(0f, 2f)] public float skySaturation = 1f;

    [Header("Horizon Fog Blend")]
    [Range(0f, 1f)] public float horizonFogStrength = 1f;
    [Tooltip("How high up the sky the fog blend reaches (0..1 of the sky height).")]
    [Range(0.01f, 1f)] public float horizonFogHeight = 0.15f;
    [Tooltip("Use RenderSettings fog colour (set by weather). If off, uses the current sky horizon colour.")]
    public bool useSceneFogColor = true;

    [Header("Sun")]
    public bool showSun = true;
    [ColorUsage(false, true)] public Color sunColor = new Color(1f, 0.96f, 0.88f);
    [ColorUsage(false, true)] public Color sunsetSunColor = new Color(1f, 0.55f, 0.25f);
    [Tooltip("Angular radius in degrees.")]
    [Range(0.05f, 10f)] public float sunSize = 1.4f;
    [Range(0f, 1f)] public float sunSoftness = 0.35f;
    [Range(0f, 50f)] public float sunIntensity = 12f;
    [ColorUsage(false, true)] public Color sunGlowColor = new Color(1f, 0.85f, 0.6f);
    [ColorUsage(false, true)] public Color sunsetGlowColor = new Color(1f, 0.45f, 0.18f);
    [Tooltip("Higher = tighter glow.")]
    [Range(1f, 2000f)] public float sunGlowFalloff = 60f;
    [Range(0f, 5f)] public float sunGlowIntensity = 0.6f;

    [Header("Moon")]
    public bool showMoon = true;
    [Tooltip("When the DayNightCycle is off, place the moon exactly opposite the sun.")]
    public bool moonOppositeSunWhenNoCycle = true;
    [ColorUsage(false, true)] public Color moonColor = new Color(0.85f, 0.9f, 1f);
    [Range(0.05f, 10f)] public float moonSize = 1.8f;
    [Range(0f, 1f)] public float moonSoftness = 0.08f;
    [Range(0f, 20f)] public float moonIntensity = 2.5f;
    [ColorUsage(false, true)] public Color moonGlowColor = new Color(0.45f, 0.58f, 0.85f);
    [Range(1f, 2000f)] public float moonGlowFalloff = 120f;
    [Range(0f, 3f)] public float moonGlowIntensity = 0.35f;
    [Range(0.5f, 20f)] public float moonCraterScale = 4.5f;
    [Range(0f, 1f)] public float moonCraterStrength = 0.35f;
    [Tooltip("0 = full moon, 0.5 = half, 1 = new moon (shaded side direction flips with sign).")]
    [Range(-1f, 1f)] public float moonPhase = 0.15f;
    [Tooltip("How visible the moon stays during the day.")]
    [Range(0f, 1f)] public float moonDaytimeVisibility = 0.2f;

    [Header("Stars")]
    [Range(0f, 3f)] public float starVisibility = 1f;
    [Tooltip("How visible stars are during daytime (normally 0).")]
    [Range(0f, 1f)] public float starDaytimeVisibility = 0f;
    [Tooltip("Small faint star layer: grid density (more = more, smaller stars).")]
    [Range(10f, 1000f)] public float starDensity = 260f;
    [Tooltip("Fraction of grid cells containing a star.")]
    [Range(0f, 1f)] public float starAmount = 0.35f;
    [Range(0.01f, 0.5f)] public float starSize = 0.22f;
    [Range(0f, 20f)] public float starBrightness = 2.5f;
    [Tooltip("Big bright star layer.")]
    [Range(10f, 1000f)] public float brightStarDensity = 90f;
    [Range(0f, 1f)] public float brightStarAmount = 0.12f;
    [Range(0.01f, 0.5f)] public float brightStarSize = 0.12f;
    [Range(0f, 30f)] public float brightStarBrightness = 6f;
    [Range(0f, 20f)] public float twinkleSpeed = 3f;
    [Range(0f, 1f)] public float twinkleAmount = 0.45f;
    [ColorUsage(false, true)] public Color starColorCool = new Color(0.7f, 0.8f, 1f);
    [ColorUsage(false, true)] public Color starColorWarm = new Color(1f, 0.82f, 0.6f);
    [Range(0f, 1f)] public float starColorVariation = 0.6f;
    [Tooltip("How high above the horizon stars fade in.")]
    [Range(0.001f, 0.5f)] public float starHorizonFade = 0.12f;

    [Header("Sky Rotation (stars + galaxy turn over time)")]
    [Tooltip("Tilt of the celestial pole from straight up.")]
    [Range(0f, 90f)] public float poleTilt = 35f;
    [Range(0f, 360f)] public float poleDirection = 0f;
    [Tooltip("With the DayNightCycle running: full turns of the star sky per day/night cycle.")]
    [Range(0f, 4f)] public float rotationsPerCycle = 1f;
    [Tooltip("Without the cycle: degrees per second.")]
    [Range(0f, 10f)] public float rotationSpeedNoCycle = 0.2f;
    [Range(0f, 360f)] public float rotationOffset = 0f;

    [Header("Galaxy / Milky Way")]
    public bool showGalaxy = true;
    [Range(0f, 5f)] public float galaxyIntensity = 0.35f;
    [Tooltip("Thickness of the galaxy band.")]
    [Range(0.02f, 1f)] public float galaxyWidth = 0.16f;
    [Tooltip("Tilt of the galaxy band across the sky.")]
    [Range(0f, 180f)] public float galaxyTilt = 60f;
    [Range(0f, 360f)] public float galaxyRotation = 30f;
    [Tooltip("Where along the band the bright core sits.")]
    [Range(0f, 360f)] public float galaxyCorePosition = 200f;
    [Tooltip("Higher = smaller, tighter core.")]
    [Range(0.5f, 64f)] public float galaxyCoreSize = 6f;
    [Range(0f, 10f)] public float galaxyCoreIntensity = 2.5f;
    [Range(0.5f, 30f)] public float galaxyNoiseScale = 7f;
    [Range(0f, 1f)] public float galaxyNoiseStrength = 0.8f;
    [Range(0.5f, 40f)] public float galaxyDustScale = 12f;
    [Range(0f, 1f)] public float galaxyDustStrength = 0.75f;
    [ColorUsage(false, true)] public Color galaxyColorEdge = new Color(0.35f, 0.45f, 0.8f);
    [ColorUsage(false, true)] public Color galaxyColorCore = new Color(1f, 0.82f, 0.62f);
    [Tooltip("Extra stars packed inside the galaxy band.")]
    [Range(0f, 1f)] public float galaxyStarBoost = 0.35f;

    [Header("Clouds")]
    [Tooltip("Random seed for cloud shapes. Different seed = completely different clouds.")]
    public int cloudSeed = 12345;
    [Tooltip("Pick a random seed every time you press Play.")]
    public bool randomizeSeedOnPlay = true;
    [Tooltip("Low layer: puffy clouds, move faster.")]
    public CloudLayerSettings lowClouds = CloudLayerSettings.DefaultLow();
    [Tooltip("High layer: thin wispy clouds, move slower.")]
    public CloudLayerSettings highClouds = CloudLayerSettings.DefaultHigh();

    [Header("Cloud Colours (by time of day)")]
    [ColorUsage(false, true)] public Color dayCloudLit = new Color(1f, 1f, 1f);
    [ColorUsage(false, true)] public Color dayCloudShadow = new Color(0.58f, 0.64f, 0.74f);
    [ColorUsage(false, true)] public Color sunsetCloudLit = new Color(1f, 0.62f, 0.38f);
    [ColorUsage(false, true)] public Color sunsetCloudShadow = new Color(0.38f, 0.30f, 0.40f);
    [ColorUsage(false, true)] public Color nightCloudLit = new Color(0.10f, 0.12f, 0.17f);
    [ColorUsage(false, true)] public Color nightCloudShadow = new Color(0.025f, 0.03f, 0.045f);
    [Tooltip("Brightness of the storm/dark cloud colour at night relative to day.")]
    [Range(0f, 1f)] public float darkCloudNightBrightness = 0.12f;
    [ColorUsage(false, true)] public Color sunSilverLiningColor = new Color(1f, 0.9f, 0.75f);
    [ColorUsage(false, true)] public Color moonSilverLiningColor = new Color(0.35f, 0.45f, 0.7f);

    [Header("Environment Reflections (water etc.)")]
    [Tooltip("Keep a realtime reflection probe of the sky so water/shiny surfaces reflect the current sky.")]
    public bool updateSkyReflections = true;
    [Range(0.1f, 30f)] public float reflectionUpdateInterval = 2f;
    public int reflectionResolution = 128;

    // ---- Public read-outs (used by weather/rain) ----
    public float DayFactor { get; private set; }
    public float NightFactor { get; private set; }
    public float SunsetFactor { get; private set; }
    public Vector3 SunDirection { get; private set; }
    public Vector3 MoonDirection { get; private set; }
    public Vector3 LowCloudWindWorld { get; private set; }
    public float LowCloudWindSpeed { get; private set; }
    public Color CurrentHorizonColor { get; private set; }

    // ---- Runtime state ----
    private Vector2 lowOffset, highOffset;
    private float lowEvolve, highEvolve;
    private Vector3 lowSeed, highSeed;
    private int seedUsed = int.MinValue;
    private float starAngle;
    private double lastEditTime;
    private ReflectionProbe probe;
    private float probeTimer;

    private readonly Vector4[] cA = new Vector4[2], cB = new Vector4[2], cC = new Vector4[2],
        cD = new Vector4[2], cE = new Vector4[2], cF = new Vector4[2], cLit = new Vector4[2], cShadow = new Vector4[2];

    private static class ID
    {
        public static readonly int SunDir = Shader.PropertyToID("_SkySunDir");
        public static readonly int MoonDir = Shader.PropertyToID("_SkyMoonDir");
        public static readonly int DayFactor = Shader.PropertyToID("_SkyDayFactor");
        public static readonly int SunsetFactor = Shader.PropertyToID("_SkySunsetFactor");
        public static readonly int NightFactor = Shader.PropertyToID("_SkyNightFactor");
        public static readonly int DayZenith = Shader.PropertyToID("_SkyDayZenith");
        public static readonly int DayHorizon = Shader.PropertyToID("_SkyDayHorizon");
        public static readonly int SunsetZenith = Shader.PropertyToID("_SkySunsetZenith");
        public static readonly int SunsetHorizon = Shader.PropertyToID("_SkySunsetHorizon");
        public static readonly int NightZenith = Shader.PropertyToID("_SkyNightZenith");
        public static readonly int NightHorizon = Shader.PropertyToID("_SkyNightHorizon");
        public static readonly int GroundColor = Shader.PropertyToID("_SkyGroundColor");
        public static readonly int HorizonSharpness = Shader.PropertyToID("_SkyHorizonSharpness");
        public static readonly int HorizonOffset = Shader.PropertyToID("_SkyHorizonOffset");
        public static readonly int SunsetSpread = Shader.PropertyToID("_SkySunsetSpread");
        public static readonly int SunsetSkyWide = Shader.PropertyToID("_SkySunsetSkyWide");
        public static readonly int GroundBlend = Shader.PropertyToID("_SkyGroundBlend");
        public static readonly int Exposure = Shader.PropertyToID("_SkyExposure");
        public static readonly int Saturation = Shader.PropertyToID("_SkySaturation");
        public static readonly int Overcast = Shader.PropertyToID("_SkyOvercast");
        public static readonly int OvercastColor = Shader.PropertyToID("_SkyOvercastColor");
        public static readonly int FogColor = Shader.PropertyToID("_SkyFogColor");
        public static readonly int FogBlend = Shader.PropertyToID("_SkyFogBlend");
        public static readonly int FogHeight = Shader.PropertyToID("_SkyFogHeight");

        public static readonly int SunColor = Shader.PropertyToID("_SkySunColor");
        public static readonly int SunSize = Shader.PropertyToID("_SkySunSize");
        public static readonly int SunSoftness = Shader.PropertyToID("_SkySunSoftness");
        public static readonly int SunIntensity = Shader.PropertyToID("_SkySunIntensity");
        public static readonly int SunGlowColor = Shader.PropertyToID("_SkySunGlowColor");
        public static readonly int SunGlowFalloff = Shader.PropertyToID("_SkySunGlowFalloff");
        public static readonly int SunGlowIntensity = Shader.PropertyToID("_SkySunGlowIntensity");
        public static readonly int SunVisibility = Shader.PropertyToID("_SkySunVisibility");

        public static readonly int MoonColor = Shader.PropertyToID("_SkyMoonColor");
        public static readonly int MoonSize = Shader.PropertyToID("_SkyMoonSize");
        public static readonly int MoonSoftness = Shader.PropertyToID("_SkyMoonSoftness");
        public static readonly int MoonIntensity = Shader.PropertyToID("_SkyMoonIntensity");
        public static readonly int MoonGlowColor = Shader.PropertyToID("_SkyMoonGlowColor");
        public static readonly int MoonGlowFalloff = Shader.PropertyToID("_SkyMoonGlowFalloff");
        public static readonly int MoonGlowIntensity = Shader.PropertyToID("_SkyMoonGlowIntensity");
        public static readonly int MoonCraterScale = Shader.PropertyToID("_SkyMoonCraterScale");
        public static readonly int MoonCraterStrength = Shader.PropertyToID("_SkyMoonCraterStrength");
        public static readonly int MoonPhase = Shader.PropertyToID("_SkyMoonPhase");
        public static readonly int MoonVisibility = Shader.PropertyToID("_SkyMoonVisibility");

        public static readonly int StarRotation = Shader.PropertyToID("_SkyStarRotation");
        public static readonly int StarVisibility = Shader.PropertyToID("_SkyStarVisibility");
        public static readonly int StarDensity = Shader.PropertyToID("_SkyStarDensity");
        public static readonly int StarAmount = Shader.PropertyToID("_SkyStarAmount");
        public static readonly int StarSize = Shader.PropertyToID("_SkyStarSize");
        public static readonly int StarBrightness = Shader.PropertyToID("_SkyStarBrightness");
        public static readonly int StarDensity2 = Shader.PropertyToID("_SkyStarDensity2");
        public static readonly int StarAmount2 = Shader.PropertyToID("_SkyStarAmount2");
        public static readonly int StarSize2 = Shader.PropertyToID("_SkyStarSize2");
        public static readonly int StarBrightness2 = Shader.PropertyToID("_SkyStarBrightness2");
        public static readonly int TwinkleSpeed = Shader.PropertyToID("_SkyStarTwinkleSpeed");
        public static readonly int TwinkleAmount = Shader.PropertyToID("_SkyStarTwinkleAmount");
        public static readonly int StarColorCool = Shader.PropertyToID("_SkyStarColorCool");
        public static readonly int StarColorWarm = Shader.PropertyToID("_SkyStarColorWarm");
        public static readonly int StarColorVariation = Shader.PropertyToID("_SkyStarColorVariation");
        public static readonly int StarHorizonFade = Shader.PropertyToID("_SkyStarHorizonFade");

        public static readonly int GalaxyEnabled = Shader.PropertyToID("_SkyGalaxyEnabled");
        public static readonly int GalaxyNormal = Shader.PropertyToID("_SkyGalaxyNormal");
        public static readonly int GalaxyCoreDir = Shader.PropertyToID("_SkyGalaxyCoreDir");
        public static readonly int GalaxyIntensity = Shader.PropertyToID("_SkyGalaxyIntensity");
        public static readonly int GalaxyWidth = Shader.PropertyToID("_SkyGalaxyWidth");
        public static readonly int GalaxyNoiseScale = Shader.PropertyToID("_SkyGalaxyNoiseScale");
        public static readonly int GalaxyNoiseStrength = Shader.PropertyToID("_SkyGalaxyNoiseStrength");
        public static readonly int GalaxyDustScale = Shader.PropertyToID("_SkyGalaxyDustScale");
        public static readonly int GalaxyDustStrength = Shader.PropertyToID("_SkyGalaxyDustStrength");
        public static readonly int GalaxyCoreSize = Shader.PropertyToID("_SkyGalaxyCoreSize");
        public static readonly int GalaxyCoreIntensity = Shader.PropertyToID("_SkyGalaxyCoreIntensity");
        public static readonly int GalaxyColorA = Shader.PropertyToID("_SkyGalaxyColorA");
        public static readonly int GalaxyColorB = Shader.PropertyToID("_SkyGalaxyColorB");
        public static readonly int GalaxyStarBoost = Shader.PropertyToID("_SkyGalaxyStarBoost");

        public static readonly int CloudA = Shader.PropertyToID("_SkyCloudA");
        public static readonly int CloudB = Shader.PropertyToID("_SkyCloudB");
        public static readonly int CloudC = Shader.PropertyToID("_SkyCloudC");
        public static readonly int CloudD = Shader.PropertyToID("_SkyCloudD");
        public static readonly int CloudE = Shader.PropertyToID("_SkyCloudE");
        public static readonly int CloudF = Shader.PropertyToID("_SkyCloudF");
        public static readonly int CloudLit = Shader.PropertyToID("_SkyCloudLit");
        public static readonly int CloudShadow = Shader.PropertyToID("_SkyCloudShadow");
        public static readonly int CloudLightDir = Shader.PropertyToID("_SkyCloudLightDir");
        public static readonly int CloudLightColor = Shader.PropertyToID("_SkyCloudLightColor");
        public static readonly int CloudAmbient = Shader.PropertyToID("_SkyCloudAmbient");

        public static readonly int LightningFlash = Shader.PropertyToID("_SkyLightningFlash");
        public static readonly int LightningColor = Shader.PropertyToID("_SkyLightningColor");
    }

    private void OnEnable()
    {
        if (Application.isPlaying && randomizeSeedOnPlay)
        {
            cloudSeed = UnityEngine.Random.Range(int.MinValue / 2, int.MaxValue / 2);
        }
        ApplySkyboxMaterial();
        UpdateSky(0f);
    }

    private void OnDisable()
    {
        if (probe != null)
        {
            if (Application.isPlaying) Destroy(probe.gameObject);
            else DestroyImmediate(probe.gameObject);
            probe = null;
        }
        SetCircleRenderers(true);
    }

    private void OnValidate()
    {
        if (isActiveAndEnabled)
        {
            ApplySkyboxMaterial();
            UpdateSky(0f);
        }
    }

    [ContextMenu("Randomize Cloud Seed")]
    public void RandomizeCloudSeed()
    {
        cloudSeed = UnityEngine.Random.Range(int.MinValue / 2, int.MaxValue / 2);
        UpdateSky(0f);
    }

    private void ApplySkyboxMaterial()
    {
        if (applyAsSkybox && skyMaterial != null && RenderSettings.skybox != skyMaterial)
        {
            RenderSettings.skybox = skyMaterial;
        }
    }

    private void LateUpdate()
    {
        float dt;
        if (Application.isPlaying)
        {
            dt = Time.deltaTime;
        }
        else
        {
            double now = Time.realtimeSinceStartupAsDouble;
            dt = animateInEditMode ? Mathf.Clamp((float)(now - lastEditTime), 0f, 0.1f) : 0f;
            lastEditTime = now;
#if UNITY_EDITOR
            if (animateInEditMode) UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
        }

        UpdateSky(dt);

        if (Application.isPlaying)
        {
            UpdateReflectionProbe(dt);
            if (hideDayNightCircles) SetCircleRenderers(false);
        }
    }

    // ------------------------------------------------------------------------------------------

    private bool CycleRunning => dayNightCycle != null && dayNightCycle.isActiveAndEnabled && Application.isPlaying;

    private void UpdateSky(float dt)
    {
        WeatherProfile w = (weather != null && weather.isActiveAndEnabled) ? weather.Current : null;

        // ---------- Sun / moon directions ----------
        Vector3 sunDir, moonDir;
        if (overrideSunPosition)
        {
            sunDir = Quaternion.Euler(-previewSunElevation, previewSunAzimuth, 0f) * Vector3.forward;
            moonDir = -sunDir;
        }
        else if (CycleRunning)
        {
            sunDir = dayNightCycle.SunDirection;
            moonDir = dayNightCycle.MoonDirection;
        }
        else
        {
            Light l = sunLight != null ? sunLight : RenderSettings.sun;
            sunDir = l != null ? -l.transform.forward : new Vector3(0.3f, 0.6f, 0.4f).normalized;
            moonDir = moonOppositeSunWhenNoCycle ? -sunDir : new Vector3(-0.4f, 0.5f, -0.3f).normalized;
        }
        sunDir.Normalize();
        moonDir.Normalize();
        SunDirection = sunDir;
        MoonDirection = moonDir;

        // ---------- Time-of-day factors ----------
        float sy = sunDir.y;
        float day = Smooth01(Mathf.InverseLerp(nightFullAtSunHeight, dayFullAtSunHeight, sy));
        float night = 1f - day;
        float sunset = Mathf.Clamp01(1f - Mathf.Abs(sy - sunsetPeakAtSunHeight) / Mathf.Max(sunsetWidth, 0.001f));
        sunset = Smooth01(sunset) * sunsetStrength;
        DayFactor = day;
        NightFactor = night;
        SunsetFactor = sunset;

        Color horizon = Color.Lerp(Color.Lerp(nightHorizonColor, dayHorizonColor, day), sunsetHorizonColor, sunset * 0.5f);
        Color zenith = Color.Lerp(Color.Lerp(nightZenithColor, dayZenithColor, day), sunsetZenithColor, sunset * 0.5f);

        // ---------- Weather values (fallback when no weather) ----------
        float overcast = w != null ? w.overcast : 0f;
        Color overcastCol = w != null ? Color.Lerp(w.overcastNightColor, w.overcastDayColor, day) : Color.gray;
        float weatherStars = w != null ? w.starVisibility : 1f;
        float weatherSun = w != null ? w.sunDiscVisibility : 1f;
        float weatherMoon = w != null ? w.moonDiscVisibility : 1f;
        float darkness = w != null ? w.cloudDarkness : 0f;
        Color darkCol = w != null ? w.cloudDarkColor : Color.gray;
        float windMul = w != null ? w.windSpeedMultiplier : 1f;
        float softMul = w != null ? w.cloudSoftnessMultiplier : 1f;
        float silverMul = w != null ? w.silverLiningMultiplier : 1f;
        float fogBlend = horizonFogStrength * (w != null ? w.skyHorizonFog : 0.25f);

        CurrentHorizonColor = Color.Lerp(horizon, overcastCol, overcast);

        Color fogCol = (useSceneFogColor && RenderSettings.fog) ? RenderSettings.fogColor : CurrentHorizonColor;
        if (!RenderSettings.fog && useSceneFogColor) fogBlend *= 0.5f;

        // ---------- Sky ----------
        Shader.SetGlobalVector(ID.SunDir, sunDir);
        Shader.SetGlobalVector(ID.MoonDir, moonDir);
        Shader.SetGlobalFloat(ID.DayFactor, day);
        Shader.SetGlobalFloat(ID.SunsetFactor, sunset);
        Shader.SetGlobalFloat(ID.NightFactor, night);
        Shader.SetGlobalColor(ID.DayZenith, dayZenithColor);
        Shader.SetGlobalColor(ID.DayHorizon, dayHorizonColor);
        Shader.SetGlobalColor(ID.SunsetZenith, sunsetZenithColor);
        Shader.SetGlobalColor(ID.SunsetHorizon, sunsetHorizonColor);
        Shader.SetGlobalColor(ID.NightZenith, nightZenithColor);
        Shader.SetGlobalColor(ID.NightHorizon, nightHorizonColor);
        Shader.SetGlobalColor(ID.GroundColor, groundColor);
        Shader.SetGlobalFloat(ID.HorizonSharpness, horizonSharpness);
        Shader.SetGlobalFloat(ID.HorizonOffset, horizonOffset);
        Shader.SetGlobalFloat(ID.SunsetSpread, sunsetSpread);
        Shader.SetGlobalFloat(ID.SunsetSkyWide, sunsetSkyWide);
        Shader.SetGlobalFloat(ID.GroundBlend, groundBlend);
        Shader.SetGlobalFloat(ID.Exposure, skyExposure);
        Shader.SetGlobalFloat(ID.Saturation, skySaturation);
        Shader.SetGlobalFloat(ID.Overcast, overcast);
        Shader.SetGlobalColor(ID.OvercastColor, overcastCol);
        Shader.SetGlobalColor(ID.FogColor, fogCol);
        Shader.SetGlobalFloat(ID.FogBlend, fogBlend);
        Shader.SetGlobalFloat(ID.FogHeight, horizonFogHeight);

        // ---------- Sun ----------
        Shader.SetGlobalColor(ID.SunColor, Color.Lerp(sunColor, sunsetSunColor, sunset));
        Shader.SetGlobalFloat(ID.SunSize, sunSize);
        Shader.SetGlobalFloat(ID.SunSoftness, sunSoftness);
        Shader.SetGlobalFloat(ID.SunIntensity, sunIntensity);
        Shader.SetGlobalColor(ID.SunGlowColor, Color.Lerp(sunGlowColor, sunsetGlowColor, sunset));
        Shader.SetGlobalFloat(ID.SunGlowFalloff, sunGlowFalloff);
        Shader.SetGlobalFloat(ID.SunGlowIntensity, sunGlowIntensity);
        Shader.SetGlobalFloat(ID.SunVisibility, showSun ? weatherSun : 0f);

        // ---------- Moon ----------
        Shader.SetGlobalColor(ID.MoonColor, moonColor);
        Shader.SetGlobalFloat(ID.MoonSize, moonSize);
        Shader.SetGlobalFloat(ID.MoonSoftness, moonSoftness);
        Shader.SetGlobalFloat(ID.MoonIntensity, moonIntensity);
        Shader.SetGlobalColor(ID.MoonGlowColor, moonGlowColor);
        Shader.SetGlobalFloat(ID.MoonGlowFalloff, moonGlowFalloff);
        Shader.SetGlobalFloat(ID.MoonGlowIntensity, moonGlowIntensity);
        Shader.SetGlobalFloat(ID.MoonCraterScale, moonCraterScale);
        Shader.SetGlobalFloat(ID.MoonCraterStrength, moonCraterStrength);
        Shader.SetGlobalFloat(ID.MoonPhase, moonPhase);
        Shader.SetGlobalFloat(ID.MoonVisibility, showMoon ? weatherMoon * Mathf.Lerp(1f, moonDaytimeVisibility, day) : 0f);

        // ---------- Stars + rotation ----------
        if (CycleRunning)
        {
            starAngle = dayNightCycle.CycleProgress * 360f * rotationsPerCycle;
        }
        else
        {
            starAngle = (starAngle + rotationSpeedNoCycle * dt) % 360f;
        }
        Vector3 pole = Quaternion.Euler(0f, poleDirection, 0f) * (Quaternion.Euler(poleTilt, 0f, 0f) * Vector3.up);
        Quaternion skyRot = Quaternion.AngleAxis(starAngle + rotationOffset, pole);
        Shader.SetGlobalMatrix(ID.StarRotation, Matrix4x4.Rotate(skyRot));

        float starsVis = starVisibility * weatherStars * Mathf.Lerp(1f, starDaytimeVisibility, day);
        Shader.SetGlobalFloat(ID.StarVisibility, starsVis);
        Shader.SetGlobalFloat(ID.StarDensity, starDensity);
        Shader.SetGlobalFloat(ID.StarAmount, starAmount);
        Shader.SetGlobalFloat(ID.StarSize, starSize);
        Shader.SetGlobalFloat(ID.StarBrightness, starBrightness);
        Shader.SetGlobalFloat(ID.StarDensity2, brightStarDensity);
        Shader.SetGlobalFloat(ID.StarAmount2, brightStarAmount);
        Shader.SetGlobalFloat(ID.StarSize2, brightStarSize);
        Shader.SetGlobalFloat(ID.StarBrightness2, brightStarBrightness);
        Shader.SetGlobalFloat(ID.TwinkleSpeed, twinkleSpeed);
        Shader.SetGlobalFloat(ID.TwinkleAmount, twinkleAmount);
        Shader.SetGlobalColor(ID.StarColorCool, starColorCool);
        Shader.SetGlobalColor(ID.StarColorWarm, starColorWarm);
        Shader.SetGlobalFloat(ID.StarColorVariation, starColorVariation);
        Shader.SetGlobalFloat(ID.StarHorizonFade, starHorizonFade);

        // ---------- Galaxy ----------
        Quaternion gRot = Quaternion.Euler(0f, galaxyRotation, 0f) * Quaternion.Euler(galaxyTilt, 0f, 0f);
        Vector3 gNormal = gRot * Vector3.up;
        Vector3 gCore = gRot * (Quaternion.AngleAxis(galaxyCorePosition, Vector3.up) * Vector3.forward);
        Shader.SetGlobalFloat(ID.GalaxyEnabled, showGalaxy ? 1f : 0f);
        Shader.SetGlobalVector(ID.GalaxyNormal, gNormal.normalized);
        Shader.SetGlobalVector(ID.GalaxyCoreDir, gCore.normalized);
        Shader.SetGlobalFloat(ID.GalaxyIntensity, galaxyIntensity);
        Shader.SetGlobalFloat(ID.GalaxyWidth, galaxyWidth);
        Shader.SetGlobalFloat(ID.GalaxyNoiseScale, galaxyNoiseScale);
        Shader.SetGlobalFloat(ID.GalaxyNoiseStrength, galaxyNoiseStrength);
        Shader.SetGlobalFloat(ID.GalaxyDustScale, galaxyDustScale);
        Shader.SetGlobalFloat(ID.GalaxyDustStrength, galaxyDustStrength);
        Shader.SetGlobalFloat(ID.GalaxyCoreSize, galaxyCoreSize);
        Shader.SetGlobalFloat(ID.GalaxyCoreIntensity, galaxyCoreIntensity);
        Shader.SetGlobalColor(ID.GalaxyColorA, galaxyColorEdge);
        Shader.SetGlobalColor(ID.GalaxyColorB, galaxyColorCore);
        Shader.SetGlobalFloat(ID.GalaxyStarBoost, galaxyStarBoost);

        // ---------- Clouds ----------
        if (seedUsed != cloudSeed)
        {
            var rng = new System.Random(cloudSeed);
            lowSeed = new Vector3(Rand(rng, -300f, 300f), Rand(rng, -300f, 300f), Rand(rng, 0f, 100f));
            highSeed = new Vector3(Rand(rng, -300f, 300f), Rand(rng, -300f, 300f), Rand(rng, 0f, 100f));
            seedUsed = cloudSeed;
        }

        // Light that hits the clouds: sun by day, moon by night.
        bool sunLights = sy > -0.05f || day > 0.5f;
        Vector3 cloudLightDir = sunLights ? sunDir : moonDir;
        Color cloudLightCol = sunLights
            ? Color.Lerp(sunSilverLiningColor, sunsetGlowColor, sunset) * Mathf.Clamp01(day + sunset)
            : moonSilverLiningColor * night * weatherMoon;
        cloudLightCol *= silverMul;

        Color litBase = Color.Lerp(Color.Lerp(nightCloudLit, dayCloudLit, day), sunsetCloudLit, sunset);
        Color shadowBase = Color.Lerp(Color.Lerp(nightCloudShadow, dayCloudShadow, day), sunsetCloudShadow, sunset);
        Color dark = darkCol * Mathf.Lerp(darkCloudNightBrightness, 1f, day);

        float lowCov = w != null ? w.lowCloudCoverage : lowClouds.coverage;
        float lowDen = w != null ? w.lowCloudDensity : lowClouds.density;
        float highCov = w != null ? w.highCloudCoverage : highClouds.coverage;
        float highDen = w != null ? w.highCloudDensity : highClouds.density;

        FillLayer(0, lowClouds, lowCov, lowDen, softMul, windMul, dt, ref lowOffset, ref lowEvolve, lowSeed, litBase, shadowBase, dark, darkness);
        FillLayer(1, highClouds, highCov, highDen, softMul, windMul, dt, ref highOffset, ref highEvolve, highSeed, litBase, shadowBase, dark, darkness);

        Vector3 lw = WindVector(lowClouds.windDirection);
        LowCloudWindWorld = lw;
        LowCloudWindSpeed = lowClouds.windSpeed * windMul;

        Shader.SetGlobalVectorArray(ID.CloudA, cA);
        Shader.SetGlobalVectorArray(ID.CloudB, cB);
        Shader.SetGlobalVectorArray(ID.CloudC, cC);
        Shader.SetGlobalVectorArray(ID.CloudD, cD);
        Shader.SetGlobalVectorArray(ID.CloudE, cE);
        Shader.SetGlobalVectorArray(ID.CloudF, cF);
        Shader.SetGlobalVectorArray(ID.CloudLit, cLit);
        Shader.SetGlobalVectorArray(ID.CloudShadow, cShadow);
        Shader.SetGlobalVector(ID.CloudLightDir, cloudLightDir);
        Shader.SetGlobalColor(ID.CloudLightColor, cloudLightCol);
        Shader.SetGlobalColor(ID.CloudAmbient, Color.Lerp(zenith, overcastCol, overcast));

        // ---------- Lightning ----------
        LightningController lightning = weather != null ? weather.lightning : null;
        float flash = (lightning != null && Application.isPlaying) ? lightning.Flash : 0f;
        Color flashCol = lightning != null ? lightning.flashColor : Color.white;
        Shader.SetGlobalFloat(ID.LightningFlash, flash * (lightning != null ? lightning.skyFlashMultiplier : 1f));
        Shader.SetGlobalColor(ID.LightningColor, flashCol);
    }

    private void FillLayer(int i, CloudLayerSettings s, float coverage, float density, float softMul, float windMul, float dt,
        ref Vector2 offset, ref float evolve, Vector3 seed, Color litBase, Color shadowBase, Color dark, float darkness)
    {
        Vector3 wind = WindVector(s.windDirection);
        float angleDeg = s.alignStretchToWind ? -Mathf.Atan2(wind.z, wind.x) * Mathf.Rad2Deg : s.stretchAngle;
        float c = Mathf.Cos(angleDeg * Mathf.Deg2Rad);
        float sn = Mathf.Sin(angleDeg * Mathf.Deg2Rad);

        // Wind velocity converted into the (rotated, stretched, scaled) noise space.
        Vector2 v = new Vector2(wind.x * c - wind.z * sn, wind.x * sn + wind.z * c);
        v.x /= Mathf.Max(s.stretch, 0.01f);
        offset -= v * (s.scale * s.windSpeed * windMul * dt);
        evolve += s.evolutionSpeed * dt;
        if (offset.sqrMagnitude > 1e8f) offset = Vector2.zero;
        if (evolve > 10000f) evolve = 0f;

        cA[i] = new Vector4(s.scale, coverage, density, s.softness * softMul);
        cB[i] = new Vector4(offset.x + seed.x, offset.y + seed.y, evolve + seed.z, s.curvature);
        cC[i] = new Vector4(s.detailScale, s.detailStrength, s.warpStrength, s.octaves);
        cD[i] = new Vector4(s.shadowStrength, s.lightStep, s.silverLiningIntensity, s.silverLiningSpread);
        cE[i] = new Vector4(s.horizonFade, s.opacity, s.stretch, s.enabled ? 1f : 0f);
        cF[i] = new Vector4(c, sn, s.thicknessDarkening, s.ambientMix);

        Color lit = Color.Lerp(litBase, dark, darkness) * s.tint * s.brightness;
        Color shadow = Color.Lerp(shadowBase, dark * 0.55f, darkness) * s.tint * s.brightness;
        cLit[i] = ToShaderSpace(lit);
        cShadow[i] = ToShaderSpace(shadow);
    }

    private static Vector3 WindVector(float compassDeg)
    {
        float r = compassDeg * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
    }

    private static float Rand(System.Random r, float min, float max)
    {
        return min + (float)r.NextDouble() * (max - min);
    }

    // Vector arrays are not colour-converted by Unity, so convert manually in Linear projects.
    private static Vector4 ToShaderSpace(Color c)
    {
        return QualitySettings.activeColorSpace == ColorSpace.Linear ? (Vector4)c.linear : (Vector4)c;
    }

    private static float Smooth01(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private void SetCircleRenderers(bool visible)
    {
        if (dayNightCycle == null) return;
        SetRenderer(dayNightCycle.SunVisual, visible);
        SetRenderer(dayNightCycle.MoonVisual, visible);
    }

    private static void SetRenderer(Transform t, bool visible)
    {
        if (t == null) return;
        Renderer r = t.GetComponent<Renderer>();
        if (r != null && r.enabled != visible) r.enabled = visible;
    }

    private void UpdateReflectionProbe(float dt)
    {
        if (!updateSkyReflections)
        {
            if (probe != null) probe.gameObject.SetActive(false);
            return;
        }

        if (probe == null)
        {
            var go = new GameObject("Sky Reflection Probe (runtime)");
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(transform, false);
            probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.cullingMask = 0; // sky only - cheap
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.size = new Vector3(100000f, 100000f, 100000f);
            probe.importance = 0;
            probe.boxProjection = false;
            probeTimer = reflectionUpdateInterval;
        }

        probe.gameObject.SetActive(true);
        probe.resolution = Mathf.ClosestPowerOfTwo(Mathf.Clamp(reflectionResolution, 16, 1024));

        probeTimer += dt;
        if (probeTimer >= reflectionUpdateInterval)
        {
            probeTimer = 0f;
            probe.RenderProbe();
        }
    }
}
