using UnityEngine;

/// <summary>
/// Breath vapour on cold nights, and sweat when overheated or out of stamina.
///
/// Breath: the character breathes in a slow rhythm; after running or when out of stamina it pants (short,
/// quick breaths with bigger puffs). When the air is cold, each breath out is a soft puff of vapour from the
/// mouth that drifts forward, rises a little, spreads and fades. Puffs close to the camera fade away, so in
/// first person it stays subtle and never covers the screen.
///
/// Sweat: when worn out (stamina low or empty) or hot and working hard, little drops run off the forehead
/// and chin and fall.
///
/// Temperature: follows the DayNightCycle (warm day, cold night, changing slowly at dusk and dawn), or set it
/// yourself (Manual Temperature) / from another script (SetTemperature) e.g. for mountains, caves, a campfire.
/// Exertion comes from SurvivalStats stamina if the player has it, otherwise from how long you sprint.
///
/// Put it on the player (the object with the Humanoid Animator).
/// </summary>
[DisallowMultipleComponent]
public class PlayerBreath : MonoBehaviour
{
    [Header("Temperature (°C)")]
    public float dayTemperature = 27f;
    public float nightTemperature = 6f;
    [Tooltip("Minutes for the air to cool down / warm up after night falls / day breaks.")]
    [Min(0.05f)] public float temperatureChangeMinutes = 1.5f;
    [Tooltip("Use Temperature below instead of the day/night cycle.")]
    public bool manualTemperature = false;
    [Tooltip("The air temperature right now (set it when Manual Temperature is on).")]
    public float temperature = 20f;

    [Header("Breath vapour")]
    public bool breath = true;
    [Tooltip("Breath starts to show below this temperature.")]
    public float breathShowsBelow = 12f;
    [Tooltip("Breath is at full strength at and below this temperature.")]
    public float breathFullAt = 0f;
    [Tooltip("Seconds per breath at rest / when completely out of breath.")]
    public Vector2 breathPeriod = new Vector2(3.8f, 1.1f);
    [Tooltip("How see-through a breath puff is at full strength (0..1).")]
    [Range(0f, 1f)] public float breathOpacity = 0.28f;
    public Color breathColor = new Color(0.92f, 0.95f, 1f, 1f);
    [Tooltip("At night the scene is dark; keep breath at least this bright so it can still be seen (0 = true to the light).")]
    [Range(0f, 1f)] public float nightVisibility = 0.35f;

    [Header("Sweat")]
    public bool sweat = true;
    [Tooltip("Above this temperature hard work makes you sweat even before stamina runs low.")]
    public float hotAbove = 30f;
    [Tooltip("Drops per second when completely worn out.")]
    [Range(0f, 20f)] public float sweatDropsPerSecond = 5f;
    public Color sweatColor = new Color(0.9f, 0.95f, 1f, 0.7f);

    [Header("Exertion")]
    [Tooltip("Faster than this (m/s) counts as sprinting (used when there is no SurvivalStats).")]
    public float sprintSpeed = 6f;
    [Tooltip("Seconds of sprinting to be fully out of breath (when there is no SurvivalStats).")]
    [Min(0.5f)] public float secondsToExhaust = 10f;
    [Tooltip("Seconds of rest to get your breath back.")]
    [Min(0.5f)] public float secondsToRecover = 8f;

    [Header("Look")]
    [Tooltip("Darken with the scene's light.")]
    public bool matchSceneLight = true;

    /// <summary>0 = rested, 1 = completely out of breath.</summary>
    public float Exertion { get; private set; }
    /// <summary>0 = no breath vapour, 1 = full (from the temperature).</summary>
    public float Cold { get; private set; }
    /// <summary>0 = dry, 1 = dripping sweat.</summary>
    public float Sweatiness { get; private set; }

    Transform head, chest;
    Rigidbody body;
    DayNightCycle cycle;
    ParticleSystem vapour, drops;
    Vector3 lastPosition, velocity;
    float breathPhase, sprintMeter, exhaleTimer, sweatBudget, nextCycleSearch;
    bool cycleSearched;

    /// <summary>Set the air temperature from another script (turns Manual Temperature on).</summary>
    public void SetTemperature(float celsius)
    {
        manualTemperature = true;
        temperature = celsius;
    }

    // ------------------------------------------------------------------ Unity

    void Start()
    {
        body = GetComponentInParent<Rigidbody>();
        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman)
        {
            head = anim.GetBoneTransform(HumanBodyBones.Head);
            chest = anim.GetBoneTransform(HumanBodyBones.UpperChest);
            if (chest == null) chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        }
        lastPosition = transform.position;
        if (!manualTemperature) temperature = dayTemperature;
        breathPhase = Random.value;
        BuildSystems();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        velocity = body != null ? body.linearVelocity : (transform.position - lastPosition) / dt;
        lastPosition = transform.position;

        UpdateTemperature(dt);
        UpdateExertion(dt);

        Cold = Mathf.Clamp01(Mathf.InverseLerp(breathShowsBelow, breathFullAt, temperature));
        float heat = Mathf.Clamp01((temperature - hotAbove) / 8f);
        float tired = Mathf.Clamp01((Exertion - 0.55f) / 0.45f);               // worn out: sweat no matter the weather
        Sweatiness = Mathf.Max(tired, heat * Exertion * 1.5f);
        Sweatiness = Mathf.Clamp01(Sweatiness * (1f - Cold));                   // no sweat in the freezing cold

        float light = matchSceneLight ? ParticleFX.SceneBrightness() : 1f;
        if (breath && vapour != null) Breathe(dt, light);
        if (sweat && drops != null) Sweat(dt, light);
    }

    // ------------------------------------------------------------------ Temperature & exertion

    void UpdateTemperature(float dt)
    {
        if (manualTemperature) return;
        if (cycle == null && (!cycleSearched || Time.time > nextCycleSearch))
        {
            cycle = FindAnyObjectByType<DayNightCycle>();
            cycleSearched = true;
            nextCycleSearch = Time.time + 5f;
        }

        bool night;
        if (cycle != null) night = cycle.IsNight;
        else
        {
            Light sun = RenderSettings.sun;
            night = sun != null && sun.isActiveAndEnabled && sun.transform.forward.y > -0.05f; // sun at or below the horizon
        }

        float target = night ? nightTemperature : dayTemperature;
        float rate = 1f - Mathf.Exp(-dt / (temperatureChangeMinutes * 60f / 3f)); // ~95% of the way in the given time
        temperature = Mathf.Lerp(temperature, target, rate);
    }

    void UpdateExertion(float dt)
    {
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        if (speed > sprintSpeed) sprintMeter += dt / secondsToExhaust;
        else sprintMeter -= dt / secondsToRecover * (speed < 1f ? 1.3f : 0.7f); // standing still recovers fastest
        sprintMeter = Mathf.Clamp01(sprintMeter);

        float target = sprintMeter;
        SurvivalStats stats = SurvivalStats.Instance;
        if (stats != null && stats.maxStamina > 0f)
        {
            float used = 1f - stats.stamina / stats.maxStamina;
            if (!stats.CanSprint) used = 1f; // ran out: still out of breath until it refills
            target = Mathf.Max(used, sprintMeter * 0.6f);
        }
        // Get out of breath quickly, get it back slowly
        float k = target > Exertion ? 1f - Mathf.Exp(-dt * 3f) : dt / secondsToRecover;
        Exertion = target > Exertion ? Mathf.Lerp(Exertion, target, k) : Mathf.Max(target, Exertion - k);
    }

    // ------------------------------------------------------------------ Breath

    void Breathe(float dt, float light)
    {
        float period = Mathf.Lerp(breathPeriod.x, breathPeriod.y, Exertion);
        breathPhase += dt / Mathf.Max(0.2f, period);
        if (breathPhase >= 1f)
        {
            breathPhase -= 1f;
            exhaleTimer = period * Mathf.Lerp(0.38f, 0.45f, Exertion); // breathing out takes a bit under half the breath
        }
        if (exhaleTimer <= 0f || Cold <= 0.01f) return;
        exhaleTimer -= dt;

        if (!Mouth(out Vector3 mouth, out Vector3 facing)) return;

        // A few puffs over the breath out; panting gives fewer, stronger puffs
        float puffsPerSecond = Mathf.Lerp(14f, 20f, Exertion);
        int n = Mathf.FloorToInt(puffsPerSecond * dt + Random.value);
        if (n <= 0) return;

        float b = Mathf.Max(light, nightVisibility); // dark nights: still faintly visible
        float strength = Cold * Mathf.Lerp(0.8f, 1.3f, Exertion);
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < n; i++)
        {
            Vector3 out1 = facing * Random.Range(0.35f, 0.75f) * Mathf.Lerp(1f, 1.6f, Exertion) + Vector3.down * Random.Range(0f, 0.12f)
                         + Random.insideUnitSphere * 0.08f;
            ep.position = mouth + Random.insideUnitSphere * 0.015f;
            ep.velocity = out1 + velocity * 0.9f; // carried along with the player
            ep.startSize = Random.Range(0.06f, 0.11f) * Mathf.Lerp(1f, 1.4f, Exertion);
            ep.startLifetime = Random.Range(1.2f, 2f);
            float shade = Random.Range(0.9f, 1f) * b;
            ep.startColor = new Color(breathColor.r * shade, breathColor.g * shade, breathColor.b * shade,
                                      breathOpacity * strength * Random.Range(0.7f, 1f));
            ep.rotation = Random.Range(0f, 360f);
            ep.angularVelocity = Random.Range(-30f, 30f);
            vapour.Emit(ep, 1);
        }
    }

    // In front of the mouth, and which way the face points
    bool Mouth(out Vector3 mouth, out Vector3 facing)
    {
        facing = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (head != null)
        {
            Vector3 up = chest != null ? (head.position - chest.position).normalized : Vector3.up;
            mouth = head.position + facing * 0.13f + up * 0.02f;
            return true;
        }
        mouth = transform.position + Vector3.up * 1.6f + facing * 0.15f;
        return true;
    }

    // ------------------------------------------------------------------ Sweat

    void Sweat(float dt, float light)
    {
        if (Sweatiness <= 0.02f) return;
        sweatBudget = Mathf.Min(sweatBudget + sweatDropsPerSecond * Sweatiness * Sweatiness * dt, 6f);
        if (sweatBudget < 1f) return;

        Vector3 facing = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, facing);
        Vector3 headPos = head != null ? head.position : transform.position + Vector3.up * 1.6f;
        var ep = new ParticleSystem.EmitParams();
        while (sweatBudget >= 1f)
        {
            sweatBudget -= 1f;
            // Temples / forehead, or the chin
            Vector3 p = Random.value < 0.7f
                ? headPos + Vector3.up * Random.Range(0.03f, 0.09f) + facing * Random.Range(0.05f, 0.09f) + side * Random.Range(-0.08f, 0.08f)
                : headPos + Vector3.down * Random.Range(0.08f, 0.11f) + facing * Random.Range(0.07f, 0.1f);
            ep.position = p;
            ep.velocity = velocity * 0.8f + Vector3.down * Random.Range(0.1f, 0.4f) + facing * Random.Range(0f, 0.1f);
            ep.startSize = Random.Range(0.006f, 0.013f);
            ep.startLifetime = Random.Range(0.4f, 0.8f);
            ep.startColor = ParticleFX.Lit(new Color(sweatColor.r, sweatColor.g, sweatColor.b, sweatColor.a * Random.Range(0.7f, 1f)), light);
            drops.Emit(ep, 1);
        }
    }

    // ------------------------------------------------------------------ Particle systems

    void BuildSystems()
    {
        // Vapour: its own material so it can fade near the camera
        Material vapourMat = ParticleFX.GetMaterial("FX Breath", ParticleFX.PuffAtlas(), 0.1f);
        ParticleFX.SetCameraFade(vapourMat, 0.12f, 0.55f);
        vapour = ParticleFX.NewSystem("Breath Vapour", transform, vapourMat, 200);
        ParticleFX.UseAtlas(vapour, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        var vm = vapour.main;
        vm.gravityModifier = -0.015f; // warm breath rises a little
        var lv = vapour.limitVelocityOverLifetime;
        lv.enabled = true;
        lv.limit = 1000f;
        lv.drag = 2.2f;               // slows quickly, then hangs and drifts
        lv.multiplyDragByParticleSize = false;
        lv.multiplyDragByParticleVelocity = false;
        var vc = vapour.colorOverLifetime;
        vc.enabled = true;
        vc.color = ParticleFX.AlphaFade(0.08f, 0.25f, 0.55f);
        var vs = vapour.sizeOverLifetime;
        vs.enabled = true;
        vs.size = ParticleFX.Curve(0f, 0.5f, 0.3f, 1.4f, 1f, 3.2f); // spreads out as it fades
        var vr = vapour.GetComponent<ParticleSystemRenderer>();
        vr.sortMode = ParticleSystemSortMode.YoungestInFront;
        vapour.Play();

        // Sweat drops
        Material dropMat = ParticleFX.GetMaterial("FX Sweat", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(dropMat, 0.05f, 0.2f);
        drops = ParticleFX.NewSystem("Sweat Drops", transform, dropMat, 100);
        var dm = drops.main;
        dm.gravityModifier = 1f;
        var dc = drops.colorOverLifetime;
        dc.enabled = true;
        dc.color = ParticleFX.AlphaFade(0.05f, 0.7f, 1f);
        var dr = drops.GetComponent<ParticleSystemRenderer>();
        dr.renderMode = ParticleSystemRenderMode.Stretch;
        dr.velocityScale = 0.03f;
        dr.lengthScale = 1.3f;
        drops.Play();
    }
}
