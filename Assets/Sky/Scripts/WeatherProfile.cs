using System;
using UnityEngine;

public enum WeatherType
{
    Cloudy,
    DarkCloudy,
    Rainy,
    // The daily storms (WeatherDirector picks at most one a day)
    Rain,           // rain, no thunder
    DryThunder,     // thunder and lightning, no rain
    Thunderstorm    // thunder and lightning with rain
}

/// <summary>
/// Every number one weather state controls. WeatherController blends between these.
/// Weather never changes the time of day; it only layers on top of the day/night cycle
/// (more/less clouds, dimmer sun, fog, rain, lightning).
/// </summary>
[Serializable]
public class WeatherProfile
{
    [Header("Clouds - Low Layer")]
    [Range(0f, 1f)] public float lowCloudCoverage = 0.45f;
    [Tooltip("How opaque the low clouds are. >1 makes them solid.")]
    [Range(0f, 4f)] public float lowCloudDensity = 1.4f;

    [Header("Clouds - High Layer")]
    [Range(0f, 1f)] public float highCloudCoverage = 0.4f;
    [Range(0f, 4f)] public float highCloudDensity = 0.8f;

    [Header("Clouds - Look")]
    [Tooltip("0 = normal white clouds, 1 = fully tinted with Cloud Dark Color (storm clouds).")]
    [Range(0f, 1f)] public float cloudDarkness = 0f;
    public Color cloudDarkColor = new Color(0.22f, 0.24f, 0.28f);
    [Tooltip("Multiplies every cloud layer's wind speed.")]
    [Range(0f, 5f)] public float windSpeedMultiplier = 1f;
    [Tooltip("Multiplies cloud edge softness (higher = fluffier, more blended).")]
    [Range(0.1f, 3f)] public float cloudSoftnessMultiplier = 1f;

    [Header("Sky")]
    [Tooltip("Blends the whole sky toward the overcast colour (grey sky behind the clouds).")]
    [Range(0f, 1f)] public float overcast = 0f;
    public Color overcastDayColor = new Color(0.55f, 0.58f, 0.62f);
    public Color overcastNightColor = new Color(0.03f, 0.035f, 0.045f);
    [Range(0f, 1f)] public float starVisibility = 1f;
    [Range(0f, 1f)] public float sunDiscVisibility = 1f;
    [Range(0f, 1f)] public float moonDiscVisibility = 1f;
    [Tooltip("Multiplies the silver lining / glow on cloud edges.")]
    [Range(0f, 2f)] public float silverLiningMultiplier = 1f;

    [Header("Lighting (on top of the day/night cycle)")]
    [Range(0f, 2f)] public float sunLightMultiplier = 1f;
    [Range(0f, 2f)] public float ambientMultiplier = 1f;
    [Tooltip("Pushes the sun/moon light colour toward grey.")]
    [Range(0f, 1f)] public float lightDesaturation = 0f;

    [Header("Fog")]
    [Tooltip("Exponential fog density (RenderSettings.fogDensity). 0 = fog off.")]
    [Range(0f, 0.1f)] public float fogDensity = 0.0015f;
    public Color fogDayColor = new Color(0.68f, 0.76f, 0.85f);
    public Color fogNightColor = new Color(0.04f, 0.05f, 0.07f);
    [Tooltip("How much the sky's horizon fades into the fog colour.")]
    [Range(0f, 1f)] public float skyHorizonFog = 0.25f;

    [Header("Rain")]
    [Range(0f, 1f)] public float rainIntensity = 0f;

    [Header("Lightning")]
    [Tooltip("Average strikes per minute. 0 = no lightning.")]
    [Range(0f, 30f)] public float lightningPerMinute = 0f;

    public WeatherProfile Clone()
    {
        return (WeatherProfile)MemberwiseClone();
    }

    /// <summary>Writes lerp(a, b, t) into this profile (no allocations).</summary>
    public void SetLerp(WeatherProfile a, WeatherProfile b, float t)
    {
        lowCloudCoverage = Mathf.Lerp(a.lowCloudCoverage, b.lowCloudCoverage, t);
        lowCloudDensity = Mathf.Lerp(a.lowCloudDensity, b.lowCloudDensity, t);
        highCloudCoverage = Mathf.Lerp(a.highCloudCoverage, b.highCloudCoverage, t);
        highCloudDensity = Mathf.Lerp(a.highCloudDensity, b.highCloudDensity, t);
        cloudDarkness = Mathf.Lerp(a.cloudDarkness, b.cloudDarkness, t);
        cloudDarkColor = Color.Lerp(a.cloudDarkColor, b.cloudDarkColor, t);
        windSpeedMultiplier = Mathf.Lerp(a.windSpeedMultiplier, b.windSpeedMultiplier, t);
        cloudSoftnessMultiplier = Mathf.Lerp(a.cloudSoftnessMultiplier, b.cloudSoftnessMultiplier, t);
        overcast = Mathf.Lerp(a.overcast, b.overcast, t);
        overcastDayColor = Color.Lerp(a.overcastDayColor, b.overcastDayColor, t);
        overcastNightColor = Color.Lerp(a.overcastNightColor, b.overcastNightColor, t);
        starVisibility = Mathf.Lerp(a.starVisibility, b.starVisibility, t);
        sunDiscVisibility = Mathf.Lerp(a.sunDiscVisibility, b.sunDiscVisibility, t);
        moonDiscVisibility = Mathf.Lerp(a.moonDiscVisibility, b.moonDiscVisibility, t);
        silverLiningMultiplier = Mathf.Lerp(a.silverLiningMultiplier, b.silverLiningMultiplier, t);
        sunLightMultiplier = Mathf.Lerp(a.sunLightMultiplier, b.sunLightMultiplier, t);
        ambientMultiplier = Mathf.Lerp(a.ambientMultiplier, b.ambientMultiplier, t);
        lightDesaturation = Mathf.Lerp(a.lightDesaturation, b.lightDesaturation, t);
        fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t);
        fogDayColor = Color.Lerp(a.fogDayColor, b.fogDayColor, t);
        fogNightColor = Color.Lerp(a.fogNightColor, b.fogNightColor, t);
        skyHorizonFog = Mathf.Lerp(a.skyHorizonFog, b.skyHorizonFog, t);
        rainIntensity = Mathf.Lerp(a.rainIntensity, b.rainIntensity, t);
        lightningPerMinute = Mathf.Lerp(a.lightningPerMinute, b.lightningPerMinute, t);
    }

    // ---------- Defaults for the three weather types ----------

    public static WeatherProfile DefaultCloudy()
    {
        return new WeatherProfile();
    }

    public static WeatherProfile DefaultDarkCloudy()
    {
        return new WeatherProfile
        {
            lowCloudCoverage = 0.78f,
            lowCloudDensity = 2.2f,
            highCloudCoverage = 0.65f,
            highCloudDensity = 1.1f,
            cloudDarkness = 0.55f,
            cloudDarkColor = new Color(0.30f, 0.32f, 0.36f),
            windSpeedMultiplier = 1.6f,
            cloudSoftnessMultiplier = 1.3f,
            overcast = 0.55f,
            starVisibility = 0.25f,
            sunDiscVisibility = 0.4f,
            moonDiscVisibility = 0.4f,
            silverLiningMultiplier = 0.5f,
            sunLightMultiplier = 0.55f,
            ambientMultiplier = 0.8f,
            lightDesaturation = 0.45f,
            fogDensity = 0.004f,
            fogDayColor = new Color(0.55f, 0.58f, 0.62f),
            fogNightColor = new Color(0.03f, 0.035f, 0.045f),
            skyHorizonFog = 0.45f,
            rainIntensity = 0f,
            lightningPerMinute = 0f
        };
    }

    /// <summary>Steady rain under a grey sky, no thunder.</summary>
    public static WeatherProfile DefaultRain()
    {
        var p = DefaultRainy();
        p.cloudDarkness = 0.7f;
        p.overcast = 0.8f;
        p.sunLightMultiplier = 0.38f;
        p.ambientMultiplier = 0.72f;
        p.fogDensity = 0.009f;
        p.rainIntensity = 0.8f;
        p.lightningPerMinute = 0f;
        return p;
    }

    /// <summary>Heavy black clouds, thunder and lightning, but no rain falls.</summary>
    public static WeatherProfile DefaultDryThunder()
    {
        var p = DefaultDarkCloudy();
        p.lowCloudCoverage = 0.9f;
        p.lowCloudDensity = 2.8f;
        p.cloudDarkness = 0.85f;
        p.cloudDarkColor = new Color(0.18f, 0.19f, 0.23f);
        p.windSpeedMultiplier = 2.6f;
        p.overcast = 0.8f;
        p.starVisibility = 0f;
        p.sunDiscVisibility = 0.05f;
        p.moonDiscVisibility = 0.1f;
        p.sunLightMultiplier = 0.35f;
        p.ambientMultiplier = 0.65f;
        p.lightDesaturation = 0.6f;
        p.fogDensity = 0.005f;
        p.rainIntensity = 0f;
        p.lightningPerMinute = 4f;
        return p;
    }

    /// <summary>The full storm: the darkest sky, heavy rain, frequent lightning.</summary>
    public static WeatherProfile DefaultThunderstorm()
    {
        var p = DefaultRainy();
        p.cloudDarkness = 0.95f;
        p.cloudDarkColor = new Color(0.15f, 0.16f, 0.19f);
        p.windSpeedMultiplier = 3.2f;
        p.overcast = 0.92f;
        p.sunLightMultiplier = 0.22f;
        p.ambientMultiplier = 0.55f;
        p.fogDensity = 0.015f;
        p.rainIntensity = 1f;
        p.lightningPerMinute = 6f;
        return p;
    }

    public static WeatherProfile DefaultRainy()
    {
        return new WeatherProfile
        {
            lowCloudCoverage = 0.95f,
            lowCloudDensity = 3f,
            highCloudCoverage = 0.85f,
            highCloudDensity = 1.5f,
            cloudDarkness = 0.85f,
            cloudDarkColor = new Color(0.20f, 0.22f, 0.25f),
            windSpeedMultiplier = 2.4f,
            cloudSoftnessMultiplier = 1.6f,
            overcast = 0.85f,
            overcastDayColor = new Color(0.36f, 0.38f, 0.41f),
            overcastNightColor = new Color(0.02f, 0.022f, 0.028f),
            starVisibility = 0f,
            sunDiscVisibility = 0f,
            moonDiscVisibility = 0.05f,
            silverLiningMultiplier = 0.15f,
            sunLightMultiplier = 0.3f,
            ambientMultiplier = 0.65f,
            lightDesaturation = 0.7f,
            fogDensity = 0.012f,
            fogDayColor = new Color(0.40f, 0.43f, 0.46f),
            fogNightColor = new Color(0.02f, 0.025f, 0.03f),
            skyHorizonFog = 0.75f,
            rainIntensity = 1f,
            lightningPerMinute = 3f
        };
    }
}
