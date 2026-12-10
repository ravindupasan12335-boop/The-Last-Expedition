using UnityEngine;

public class DayNightCycle : MonoBehaviour
{
    [Header("Durations (In Minutes)")]
    [SerializeField] private float dayDurationMinutes = 20f;
    [SerializeField] private float nightDurationMinutes = 15f;

    [Header("Scene References")]
    [SerializeField] private Light directionalLight;

    [Header("Sky Circles (Sun & Moon)")]
    [Tooltip("Optional custom object/mesh for the Sun. Leave empty to auto-create a circle.")]
    [SerializeField] private Transform sunVisual;
    [Tooltip("Optional custom object/mesh for the Moon. Leave empty to auto-create a circle.")]
    [SerializeField] private Transform moonVisual;

    [Tooltip("Center point of the sky arc (leave empty to use this object's position).")]
    [SerializeField] private Transform arcCenter;
    [SerializeField] private float orbitRadius = 260f;
    [SerializeField] private float sunCircleScale = 24f;
    [SerializeField] private float moonCircleScale = 18f;

    [Tooltip("Compass direction (Y degrees) across which the sun and moon travel.")]
    [SerializeField] private float yawAngle = 90f;

    [Header("Daylight Lighting (Dawn -> Noon -> Late Dusk)")]
    [SerializeField] private Color dawnColor = new Color(1.0f, 0.65f, 0.38f);
    [SerializeField] private Color noonDayColor = new Color(1.0f, 0.98f, 0.93f);
    [SerializeField] private Color duskColor = new Color(1.0f, 0.54f, 0.25f);

    [SerializeField] private float minDayLightIntensity = 0.9f;
    [SerializeField] private float noonLightIntensity = 2.2f;

    [Range(0.55f, 0.90f)]
    [SerializeField] private float duskStartFraction = 0.78f;

    [SerializeField] private Color dayAmbientColor = new Color(0.58f, 0.66f, 0.78f);
    [SerializeField] private Color duskAmbientColor = new Color(0.46f, 0.41f, 0.42f);   // was a dim purple that turned shaded sand maroon at dusk

    [Header("Night & Moonlight")]
    [Tooltip("Short dim gap at the start of night before the moon rises (fraction of night, e.g. 0.06 = ~36s of 10m).")]
    [Range(0.01f, 0.25f)]
    [SerializeField] private float darkGapEnd = 0.06f;

    [Range(0.08f, 0.45f)]
    [SerializeField] private float moonFullBrightnessAt = 0.18f;

    [Range(0.75f, 0.99f)]
    [SerializeField] private float moonFadeStart = 0.90f;

    [SerializeField] private Color moonlightLightColor = new Color(0.45f, 0.60f, 0.92f);
    [SerializeField] private float moonlightIntensity = 0.65f;
    [SerializeField] private Color moonlightAmbientColor = new Color(0.14f, 0.19f, 0.30f);

    [Tooltip("Keep a tiny ambient floor so textures never look missing/corrupted during the dim gap.")]
    [SerializeField] private Color dimGapAmbientColor = new Color(0.05f, 0.06f, 0.09f);
    [SerializeField] private float dimGapLightIntensity = 0.02f;

    [Header("Optional Skybox Exposure")]
    [SerializeField] private bool adjustSkyboxExposure = true;
    [SerializeField] private float daySkyboxExposure = 1.0f;
    [SerializeField] private float dimGapSkyboxExposure = 0.06f;
    [SerializeField] private float moonlightSkyboxExposure = 0.26f;

    public float CycleProgress { get; private set; }
    public bool IsNight => CycleProgress >= DayFraction;
    public bool IsMoonlightActive { get; private set; }

    // Used by DynamicSkyController to place the sun/moon/stars in the procedural sky.
    public Vector3 SunDirection { get; private set; } = Vector3.up;
    public Vector3 MoonDirection { get; private set; } = Vector3.down;
    public Transform SunVisual => sunVisual;
    public Transform MoonVisual => moonVisual;

    private float DaySeconds => Mathf.Max(1f, dayDurationMinutes * 60f);
    private float NightSeconds => Mathf.Max(1f, nightDurationMinutes * 60f);
    private float TotalSeconds => DaySeconds + NightSeconds;
    private float DayFraction => DaySeconds / TotalSeconds;

    private float cycleTimer;

    // ---- For the weather (and anything else that plans around the day) ----
    /// <summary>Seconds of daytime, of night, and of the whole day.</summary>
    public float DayLength => DaySeconds;
    public float NightLength => NightSeconds;
    public float CycleLength => TotalSeconds;
    /// <summary>Seconds since this day began (0 = dawn).</summary>
    public float CycleTime => cycleTimer;
    /// <summary>Which day it is (0 = the first day). Goes up by one at every dawn.</summary>
    public int DayNumber { get; private set; }

    /// <summary>Change the day and night lengths (minutes), keeping the same time of day.</summary>
    public void SetDurations(float dayMinutes, float nightMinutes)
    {
        float progress = CycleProgress;
        dayDurationMinutes = Mathf.Max(0.05f, dayMinutes);
        nightDurationMinutes = Mathf.Max(0.05f, nightMinutes);
        cycleTimer = progress * TotalSeconds;
    }

    /// <summary>Where the day is (0 = sunrise, day until the day fraction, then night). Used by sleeping and saving.
    /// Past 1 = into the next day (sleeping through the night): the day count goes up, so the weather rolls a new day.</summary>
    public void SetCycleProgress(float progress)
    {
        if (progress >= 1f) DayNumber += Mathf.FloorToInt(progress);
        cycleTimer = Mathf.Repeat(progress, 1f) * TotalSeconds;
        CycleProgress = cycleTimer / TotalSeconds;
    }

    /// <summary>Real seconds in one full day + night.</summary>
    public float FullDaySeconds => TotalSeconds;

    private void Awake()
    {
        if (directionalLight == null)
        {
            directionalLight = RenderSettings.sun;
        }

        if (arcCenter == null)
        {
            arcCenter = transform;
        }

        if (sunVisual == null)
        {
            sunVisual = CreateSkyCircle("Sun_Circle", sunCircleScale, new Color(1.0f, 0.92f, 0.62f));
        }

        if (moonVisual == null)
        {
            moonVisual = CreateSkyCircle("Moon_Circle", moonCircleScale, new Color(0.78f, 0.88f, 1.0f));
        }
    }

    private Transform CreateSkyCircle(string objName, float size, Color color)
    {
        // Cylinder scaled flat on Y makes a clean circular disc
        GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = objName;
        disc.transform.SetParent(transform);
        disc.transform.localScale = new Vector3(size, 0.05f, size);

        Collider col = disc.GetComponent<Collider>();
        if (col != null)
        {
            Destroy(col);
        }

        Renderer rend = disc.GetComponent<Renderer>();
        if (rend != null)
        {
            Shader unlitShader = Shader.Find("Unlit/Color");
            if (unlitShader != null)
            {
                Material mat = new Material(unlitShader);
                mat.color = color;
                rend.material = mat;
            }
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
        }

        return disc.transform;
    }

    private void Update()
    {
        cycleTimer += Time.deltaTime;
        if (cycleTimer >= TotalSeconds) { cycleTimer %= TotalSeconds; DayNumber++; }
        CycleProgress = cycleTimer / TotalSeconds;

        if (CycleProgress < DayFraction)
        {
            float dayT = CycleProgress / DayFraction; // 0 = dawn, 0.5 = noon, 1.0 = dusk
            IsMoonlightActive = false;
            SunDirection = ArcDirection(Mathf.Lerp(0f, 180f, dayT));
            MoonDirection = ArcDirection(Mathf.Lerp(180f, 360f, dayT));
            UpdateDay(dayT);
        }
        else
        {
            float nightT = (CycleProgress - DayFraction) / (1f - DayFraction); // 0 = night start, 1 = night end
            SunDirection = ArcDirection(Mathf.Lerp(180f, 360f, nightT));
            MoonDirection = ArcDirection(Mathf.Lerp(0f, 180f, nightT));
            UpdateNight(nightT);
        }
    }

    private void UpdateDay(float dayT)
    {
        float clampedT = Mathf.Clamp01(dayT);

        // Full horizon-to-horizon arc: 0 deg (low horizon) -> 90 deg (high overhead) -> 180 deg (opposite horizon)
        float arcAngleDeg = Mathf.Lerp(0f, 180f, clampedT);
        PositionSkyBody(sunVisual, arcAngleDeg, true);
        SetBodyActive(sunVisual, true);
        SetBodyActive(moonVisual, false);

        // Aim directional light from the sun circle toward the center
        Vector3 toCenter = (arcCenter.position - sunVisual.position).normalized;
        if (toCenter.sqrMagnitude > 0.0001f)
        {
            directionalLight.transform.rotation = Quaternion.LookRotation(toCenter);
        }

        Color lightColor;
        float lightIntensity;
        Color ambientColor;
        float skyExposure;

        float morningBlendEnd = 0.22f;

        if (clampedT < morningBlendEnd)
        {
            float t = Mathf.SmoothStep(0f, 1f, clampedT / morningBlendEnd);
            lightColor = Color.Lerp(dawnColor, noonDayColor, t);
            lightIntensity = Mathf.Lerp(minDayLightIntensity, noonLightIntensity, t);
            ambientColor = Color.Lerp(duskAmbientColor, dayAmbientColor, t);
            skyExposure = Mathf.Lerp(0.14f, daySkyboxExposure, t);
        }
        else if (clampedT < duskStartFraction)
        {
            lightColor = noonDayColor;
            lightIntensity = noonLightIntensity;
            ambientColor = dayAmbientColor;
            skyExposure = daySkyboxExposure;
        }
        else
        {
            float t = Mathf.SmoothStep(0f, 1f, (clampedT - duskStartFraction) / Mathf.Max(0.001f, 1f - duskStartFraction));
            lightColor = Color.Lerp(noonDayColor, duskColor, t);
            lightIntensity = Mathf.Lerp(noonLightIntensity, minDayLightIntensity * 0.85f, t);
            ambientColor = Color.Lerp(dayAmbientColor, duskAmbientColor, t);
            skyExposure = Mathf.Lerp(daySkyboxExposure, 0.14f, t);
        }

        ApplyLighting(lightColor, lightIntensity, ambientColor, skyExposure);
    }

    private void UpdateNight(float nightT)
    {
        float clampedT = Mathf.Clamp01(nightT);
        bool showMoon = clampedT >= darkGapEnd;

        // Moon travels the same full horizon-to-horizon arc (0 deg -> 180 deg) from the same side
        float arcAngleDeg = Mathf.Lerp(0f, 180f, clampedT);
        PositionSkyBody(moonVisual, arcAngleDeg, true);
        SetBodyActive(sunVisual, false);
        SetBodyActive(moonVisual, showMoon);

        if (showMoon)
        {
            Vector3 toCenter = (arcCenter.position - moonVisual.position).normalized;
            if (toCenter.sqrMagnitude > 0.0001f)
            {
                directionalLight.transform.rotation = Quaternion.LookRotation(toCenter);
            }
        }
        else
        {
            directionalLight.transform.rotation = Quaternion.Euler(45f, yawAngle, 0f);
        }

        Color lightColor = moonlightLightColor;
        float lightIntensity = dimGapLightIntensity;
        Color ambientColor = dimGapAmbientColor;
        float skyExposure = dimGapSkyboxExposure;

        if (clampedT < darkGapEnd)
        {
            // Brief dim gap where neither sun nor moon lights the island (textures stay intact)
            IsMoonlightActive = false;
            lightColor = moonlightLightColor;
            lightIntensity = dimGapLightIntensity;
            ambientColor = dimGapAmbientColor;
            skyExposure = dimGapSkyboxExposure;
        }
        else if (clampedT < moonFullBrightnessAt)
        {
            float t = Mathf.SmoothStep(0f, 1f, (clampedT - darkGapEnd) / Mathf.Max(0.001f, moonFullBrightnessAt - darkGapEnd));
            IsMoonlightActive = t > 0.2f;
            lightColor = moonlightLightColor;
            lightIntensity = Mathf.Lerp(dimGapLightIntensity, moonlightIntensity, t);
            ambientColor = Color.Lerp(dimGapAmbientColor, moonlightAmbientColor, t);
            skyExposure = Mathf.Lerp(dimGapSkyboxExposure, moonlightSkyboxExposure, t);
        }
        else if (clampedT < moonFadeStart)
        {
            IsMoonlightActive = true;
            lightColor = moonlightLightColor;
            lightIntensity = moonlightIntensity;
            ambientColor = moonlightAmbientColor;
            skyExposure = moonlightSkyboxExposure;
        }
        else
        {
            float t = Mathf.SmoothStep(0f, 1f, (clampedT - moonFadeStart) / Mathf.Max(0.001f, 1f - moonFadeStart));
            IsMoonlightActive = t < 0.8f;
            lightColor = moonlightLightColor;
            lightIntensity = Mathf.Lerp(moonlightIntensity, dimGapLightIntensity, t);
            ambientColor = Color.Lerp(moonlightAmbientColor, dimGapAmbientColor, t);
            skyExposure = Mathf.Lerp(moonlightSkyboxExposure, dimGapSkyboxExposure, t);
        }

        ApplyLighting(lightColor, lightIntensity, ambientColor, skyExposure);
    }

    // Direction from the arc center toward a point on the sun/moon arc (same path as PositionSkyBody).
    private Vector3 ArcDirection(float arcAngleDeg)
    {
        float rad = arcAngleDeg * Mathf.Deg2Rad;
        return (Quaternion.Euler(0f, yawAngle, 0f) * new Vector3(-Mathf.Cos(rad), Mathf.Sin(rad), 0f)).normalized;
    }

    private void PositionSkyBody(Transform body, float arcAngleDeg, bool faceCenter)
    {
        if (body == null) return;

        float rad = arcAngleDeg * Mathf.Deg2Rad;
        // Local plane: X goes from -1 (near horizon) -> 0 (overhead) -> +1 (far horizon), Y goes 0 -> +1 -> 0
        float localX = -Mathf.Cos(rad) * orbitRadius;
        float localY = Mathf.Sin(rad) * orbitRadius;

        Quaternion yawRot = Quaternion.Euler(0f, yawAngle, 0f);
        Vector3 worldPos = arcCenter.position + yawRot * new Vector3(localX, localY, 0f);
        body.position = worldPos;

        if (faceCenter)
        {
            // Since cylinder disc faces along its local +Y axis, align local up toward the arc center
            Vector3 dirToCenter = (arcCenter.position - worldPos).normalized;
            if (dirToCenter.sqrMagnitude > 0.0001f)
            {
                body.up = dirToCenter;
            }
        }
    }

    private void SetBodyActive(Transform body, bool active)
    {
        if (body != null && body.gameObject.activeSelf != active)
        {
            body.gameObject.SetActive(active);
        }
    }

    private void ApplyLighting(Color lightColor, float lightIntensity, Color ambientColor, float skyExposure)
    {
        directionalLight.color = lightColor;
        directionalLight.intensity = lightIntensity;

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = ambientColor;

        if (adjustSkyboxExposure && RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_Exposure"))
        {
            RenderSettings.skybox.SetFloat("_Exposure", skyExposure);
        }
    }
}