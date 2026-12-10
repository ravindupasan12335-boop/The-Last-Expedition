using UnityEngine;

/// <summary>
/// Rain that follows the camera: streak particles, optional collision splashes and a looping rain sound.
/// The WeatherController sets Intensity (0..1) from the active weather. Everything else is tweakable here
/// and updates live while playing.
/// </summary>
[DefaultExecutionOrder(60)]
public class RainController : MonoBehaviour
{
    [Header("Intensity")]
    [Tooltip("Set by the WeatherController. You can also drive it yourself when no weather is assigned.")]
    [Range(0f, 1f)] public float Intensity = 0f;
    [Tooltip("How fast the visible rain follows Intensity (per second).")]
    [Range(0.01f, 5f)] public float fadeSpeed = 0.25f;

    [Header("Area")]
    [Tooltip("What the rain follows. Empty = main camera.")]
    public Transform followTarget;
    [Range(5f, 150f)] public float areaSize = 45f;
    [Range(5f, 100f)] public float heightAboveTarget = 25f;

    [Header("Drops")]
    [Range(100, 50000)] public int maxParticles = 12000;
    [Tooltip("Drops spawned per second at full intensity.")]
    [Range(100f, 30000f)] public float dropsPerSecond = 7000f;
    [Range(1f, 60f)] public float dropSpeed = 20f;
    [Tooltip("Random speed variation (0.2 = +/-20%).")]
    [Range(0f, 0.9f)] public float dropSpeedRandomness = 0.15f;
    [Tooltip("Drop thickness in metres.")]
    [Range(0.002f, 0.2f)] public float dropWidth = 0.022f;
    [Tooltip("Streak length as a multiple of width (stretched billboard length scale).")]
    [Range(1f, 100f)] public float dropLength = 28f;
    public Color dropColor = new Color(0.78f, 0.82f, 0.9f, 1f);
    [Range(0f, 1f)] public float dropOpacity = 0.28f;
    [Range(0f, 4f)] public float dropBrightness = 1f;
    [Range(0.01f, 4f)] public float dropEdgeSoftness = 1.2f;

    [Header("Wind")]
    [Tooltip("Sideways speed of the rain in m/s at full strength.")]
    [Range(0f, 30f)] public float windStrength = 4f;
    [Tooltip("Use the low cloud layer's wind direction from the sky. Off = use Wind Direction below.")]
    public bool useCloudWindDirection = true;
    public DynamicSkyController sky;
    [Range(0f, 360f)] public float windDirection = 60f;
    [Tooltip("Random sideways wobble of drops.")]
    [Range(0f, 5f)] public float windTurbulence = 0.6f;

    [Header("Collision & Splashes")]
    [Tooltip("Drops die when they hit colliders (stops rain under roofs, enables splashes). Costs CPU.")]
    public bool collideWithWorld = true;
    public LayerMask collisionLayers = ~0;
    public ParticleSystemCollisionQuality collisionQuality = ParticleSystemCollisionQuality.Medium;
    public bool splashes = true;
    [Range(1, 10)] public int splashParticlesPerDrop = 2;
    [Range(0.01f, 0.5f)] public float splashSize = 0.06f;
    [Range(0.05f, 2f)] public float splashLifetime = 0.25f;
    [Range(0f, 5f)] public float splashSpeed = 1.4f;
    [Range(0f, 3f)] public float splashGravity = 1f;
    public Color splashColor = new Color(0.8f, 0.85f, 0.92f, 1f);
    [Range(0f, 1f)] public float splashOpacity = 0.35f;

    [Header("Audio")]
    public AudioClip rainLoop;
    /// <summary>True while WeatherAudio plays the rain (open air / under a roof): this one's own loop stays silent.</summary>
    public static bool ExternalAudio;
    [Range(0f, 1f)] public float maxVolume = 0.7f;
    [Tooltip("Volume follows intensity^curve (higher = quiet until heavy rain).")]
    [Range(0.2f, 4f)] public float volumeCurve = 1f;

    [Header("Materials (auto-created if empty)")]
    public Shader rainShader;
    public Material rainMaterial;
    public Material splashMaterial;

    [Header("Read Only")]
    [SerializeField] private float visibleIntensity;
    public float VisibleIntensity => visibleIntensity;

    private ParticleSystem rainPS;
    private ParticleSystemRenderer rainRenderer;
    private ParticleSystem splashPS;
    private ParticleSystemRenderer splashRenderer;
    private AudioSource audioSource;
    private Material runtimeRainMat, runtimeSplashMat;

    private void Start()
    {
        BuildSystems();
    }

    private void OnDestroy()
    {
        if (runtimeRainMat != null) Destroy(runtimeRainMat);
        if (runtimeSplashMat != null) Destroy(runtimeSplashMat);
    }

    private Shader GetShader()
    {
        if (rainShader == null) rainShader = Shader.Find("TheLastExpedition/RainDrop");
        return rainShader;
    }

    private void BuildSystems()
    {
        // ---- Rain ----
        var rainGo = new GameObject("Rain Particles (runtime)");
        rainGo.transform.SetParent(transform, false);
        rainPS = rainGo.AddComponent<ParticleSystem>();
        rainPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        rainRenderer = rainGo.GetComponent<ParticleSystemRenderer>();

        var main = rainPS.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startSpeed = 0f;
        main.gravityModifier = 0f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;

        var shape = rainPS.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;

        var vel = rainPS.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;

        rainRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        rainRenderer.velocityScale = 0f;
        rainRenderer.cameraVelocityScale = 0f;
        rainRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rainRenderer.receiveShadows = false;
        rainRenderer.sortMode = ParticleSystemSortMode.None;

        if (rainMaterial == null && GetShader() != null)
        {
            runtimeRainMat = new Material(GetShader()) { name = "Rain (runtime)" };
        }

        // ---- Splashes ----
        var splashGo = new GameObject("Rain Splashes (runtime)");
        splashGo.transform.SetParent(rainGo.transform, false);
        splashPS = splashGo.AddComponent<ParticleSystem>();
        splashPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        splashRenderer = splashGo.GetComponent<ParticleSystemRenderer>();

        var sMain = splashPS.main;
        sMain.loop = false;
        sMain.playOnAwake = false;
        sMain.simulationSpace = ParticleSystemSimulationSpace.World;
        sMain.maxParticles = 4000;

        var sEmission = splashPS.emission;
        sEmission.rateOverTime = 0f;

        var sShape = splashPS.shape;
        sShape.enabled = true;
        sShape.shapeType = ParticleSystemShapeType.Cone;
        sShape.angle = 35f;
        sShape.radius = 0.01f;
        sShape.rotation = new Vector3(-90f, 0f, 0f);

        splashRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        splashRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        splashRenderer.receiveShadows = false;

        if (splashMaterial == null && GetShader() != null)
        {
            runtimeSplashMat = new Material(GetShader()) { name = "Rain Splash (runtime)" };
        }

        var sub = rainPS.subEmitters;
        sub.enabled = true;
        sub.AddSubEmitter(splashPS, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing);

        // ---- Audio ----
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.loop = true;
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        audioSource.volume = 0f;

        ApplySettings(0f);
        rainPS.Play();
    }

    private void LateUpdate()
    {
        if (rainPS == null) return;

        visibleIntensity = Mathf.MoveTowards(visibleIntensity, Mathf.Clamp01(Intensity), fadeSpeed * Time.deltaTime);
        ApplySettings(visibleIntensity);

        // Follow the camera, shifted upwind so drops land around the player.
        Transform target = followTarget;
        if (target == null && Camera.main != null) target = Camera.main.transform;
        if (target != null)
        {
            Vector3 windVel = WindVelocity();
            float fallTime = heightAboveTarget / Mathf.Max(dropSpeed, 0.1f);
            rainPS.transform.position = target.position + Vector3.up * heightAboveTarget - windVel * fallTime;
            rainPS.transform.rotation = Quaternion.identity;
        }

        // Rings on the sea and ponds: as many as the drops actually falling per square metre
        RainRippleFX.SetRain(visibleIntensity, dropsPerSecond * visibleIntensity / Mathf.Max(1f, areaSize * areaSize));
        // Rain sheets in the distance and splashes on the ground and roofs
        TropicalRainFX.SetRain(visibleIntensity, dropsPerSecond * visibleIntensity / Mathf.Max(1f, areaSize * areaSize), WindVelocity());

        // Audio
        if (audioSource != null)
        {
            if (audioSource.clip != rainLoop) { audioSource.clip = rainLoop; audioSource.Stop(); }
            float vol = ExternalAudio ? 0f : Mathf.Pow(visibleIntensity, volumeCurve) * maxVolume;
            audioSource.volume = vol;
            if (rainLoop != null && vol > 0.001f && !audioSource.isPlaying) audioSource.Play();
            else if (vol <= 0.001f && audioSource.isPlaying) audioSource.Stop();
        }
    }

    private Vector3 WindVelocity()
    {
        Vector3 dir;
        if (useCloudWindDirection && sky != null) dir = sky.LowCloudWindWorld;
        else
        {
            float r = windDirection * Mathf.Deg2Rad;
            dir = new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
        }
        return dir * windStrength;
    }

    private void ApplySettings(float intensity)
    {
        float lifetime = (heightAboveTarget + 8f) / Mathf.Max(dropSpeed, 0.1f);

        var main = rainPS.main;
        main.maxParticles = maxParticles;
        main.startLifetime = lifetime;
        main.startSize = dropWidth;
        main.startColor = new Color(1f, 1f, 1f, 1f);

        var emission = rainPS.emission;
        emission.rateOverTime = dropsPerSecond * intensity;

        var shape = rainPS.shape;
        shape.scale = new Vector3(areaSize, 0.1f, areaSize);

        Vector3 wind = WindVelocity();
        float slow = dropSpeed * (1f - dropSpeedRandomness);
        float fast = dropSpeed * (1f + dropSpeedRandomness);
        var vel = rainPS.velocityOverLifetime;
        vel.x = new ParticleSystem.MinMaxCurve(wind.x - windTurbulence, wind.x + windTurbulence);
        vel.y = new ParticleSystem.MinMaxCurve(-fast, -slow);
        vel.z = new ParticleSystem.MinMaxCurve(wind.z - windTurbulence, wind.z + windTurbulence);

        rainRenderer.lengthScale = dropLength;
        Material rm = rainMaterial != null ? rainMaterial : runtimeRainMat;
        if (rm != null)
        {
            if (rainRenderer.sharedMaterial != rm) rainRenderer.sharedMaterial = rm;
            if (rm == runtimeRainMat)
            {
                rm.SetColor("_Color", new Color(dropColor.r, dropColor.g, dropColor.b, dropOpacity));
                rm.SetFloat("_Round", 0f);
                rm.SetFloat("_EdgeSoftness", dropEdgeSoftness);
                rm.SetFloat("_Brightness", dropBrightness);
            }
        }

        // Collision
        var col = rainPS.collision;
        col.enabled = collideWithWorld;
        if (collideWithWorld)
        {
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.collidesWith = collisionLayers;
            col.quality = collisionQuality;
            col.lifetimeLoss = 1f;
            col.bounce = 0f;
            col.radiusScale = 0.5f;
        }

        // Splashes
        var sub = rainPS.subEmitters;
        sub.enabled = collideWithWorld && splashes && !TropicalRainFX.ReplacesBasicSplashes;   // TropicalRainFX draws better ones

        var sMain = splashPS.main;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(splashLifetime * 0.6f, splashLifetime);
        sMain.startSize = new ParticleSystem.MinMaxCurve(splashSize * 0.5f, splashSize);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(splashSpeed * 0.5f, splashSpeed);
        sMain.gravityModifier = splashGravity;

        var sEmission = splashPS.emission;
        if (sEmission.burstCount != 1) sEmission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)splashParticlesPerDrop) });
        else sEmission.SetBurst(0, new ParticleSystem.Burst(0f, (short)splashParticlesPerDrop));

        Material sm = splashMaterial != null ? splashMaterial : runtimeSplashMat;
        if (sm != null)
        {
            if (splashRenderer.sharedMaterial != sm) splashRenderer.sharedMaterial = sm;
            if (sm == runtimeSplashMat)
            {
                sm.SetColor("_Color", new Color(splashColor.r, splashColor.g, splashColor.b, splashOpacity));
                sm.SetFloat("_Round", 1f);
                sm.SetFloat("_EdgeSoftness", 1.5f);
                sm.SetFloat("_Brightness", dropBrightness);
            }
        }
    }
}
