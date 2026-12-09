using UnityEngine;

/// <summary>
/// A campfire made of particles:
///   - Flames: bright yellow-white core flames low in the middle, with bigger orange tongues around them
///     that curl and lick upwards, and a warm glow on the coals.
///   - Embers & sparks: glowing orange dots drifting up and swirling in the air and wind; now and then the fire pops
///     and throws a few quick sparks.
///   - Smoke: a soft grey-white column that rises, spreads out and drifts with the wind. Tall enough to spot the camp from afar.
///
/// Put it on a campfire. On a campfire you build (Campfire Object) it is added by itself and follows it:
/// lit = burning, put out = the flames die down and it smoulders for a while. It replaces the campfire's old mesh flames.
/// On anything else: tick "Lit", or call Ignite() / Extinguish() from the fire's code.
/// To see it: Tools > Particles > Place Test Campfire, then press Play.
/// </summary>
[DisallowMultipleComponent]
public class CampfireFX : MonoBehaviour
{
    [Header("Fire")]
    [Tooltip("Burning? (On a Campfire Object this follows the campfire by itself.)")]
    public bool lit = true;
    [Tooltip("Size of the whole fire (1 = a normal campfire about 0.7 m across).")]
    [Range(0.3f, 3f)] public float size = 1f;
    [Tooltip("How big the flames are right now (1 = full fire). Lower = a small fire, higher = roaring.")]
    [Range(0f, 2f)] public float strength = 1f;
    [Tooltip("Where the bottom of the fire is, from this object (on a Campfire Object its own fire spot is used).")]
    public Vector3 fireOffset = Vector3.zero;
    [Tooltip("Seconds for the fire to grow to full size after lighting.")]
    public float igniteTime = 2f;
    [Tooltip("Seconds it keeps smoking after it's put out.")]
    public float smoulderTime = 8f;

    [Header("Look")]
    public Color coreColor = new Color(1f, 0.93f, 0.68f);
    public Color flameColor = new Color(1f, 0.55f, 0.16f);
    [Tooltip("Above 1 glows (with bloom on the camera).")]
    [Range(0.5f, 4f)] public float flameBrightness = 1.8f;
    public Color emberColor = new Color(1f, 0.6f, 0.2f);
    public Color smokeColor = new Color(0.78f, 0.77f, 0.75f);
    [Range(0f, 1f)] public float smokeAmount = 0.5f;
    [Tooltip("Hide the campfire model's own animated mesh flames (the particles replace them).")]
    public bool hideMeshFlames = true;

    [Header("Wind")]
    [Tooltip("Wind pushing the smoke and embers (m/s, world). A Wind Zone in the scene is added to this.")]
    public Vector3 wind = new Vector3(0.5f, 0f, 0.2f);

    [Header("Light")]
    [Tooltip("Add a flickering light if the fire doesn't have one (a Campfire Object has its own).")]
    public bool addLight = true;
    [Min(0f)] public float lightIntensity = 3f;
    [Min(0f)] public float lightRange = 9f;

    CampfireObject campfire;
    Transform fxRoot;
    ParticleSystem core, tongues, glow, embers, sparks, smoke;
    float coreRate, tongueRate, glowRate, emberRate, smokeRate;
    Light ownLight;
    Material flameMat;
    float level;              // 0 out .. 1 burning (eases in and out)
    float smoulder;           // smoke left after it's put out (1 .. 0)
    bool wasLit, meshFlamesHidden;
    float builtSize = -1f;
    float lightTimer, seed;
    WindZone windZone;

    public bool IsBurning => lit && level > 0.01f;

    /// <summary>Light the fire (it grows over a couple of seconds).</summary>
    public void Ignite() { lit = true; }

    /// <summary>Put the fire out: the flames die down quickly, then it smokes for a while.</summary>
    public void Extinguish() { lit = false; }

    /// <summary>
    /// Water puts the fire out (rain, a bucket...): the flames are gone at once in a burst of hissing steam,
    /// then a little smoke. On a Campfire Object it also puts the campfire out.
    /// </summary>
    [ContextMenu("Douse With Water (test, in Play mode)")]
    public void Douse()
    {
        if (!Application.isPlaying || fxRoot == null) return;
        if (level > 0.05f) FireSteamFX.Hiss(FireBase(), 0.35f * size, Mathf.Clamp(level * strength, 0.4f, 1.5f));
        lit = false;
        if (campfire != null && campfire.IsLit) campfire.SetLit(false, false);
        level = 0f;
        wasLit = false;
        smoulder = 0.35f;     // wet coals: only a little smoke left
        foreach (var ps in new[] { core, tongues, glow, sparks }) if (ps != null) ps.Clear();
    }

    void Awake()
    {
        campfire = GetComponent<CampfireObject>();
        seed = Random.value * 100f;
    }

    void Start()
    {
        if (campfire != null) lit = campfire.IsLit;
        level = lit ? 1f : 0f;
        wasLit = lit;
        windZone = FindAnyObjectByType<WindZone>();
        Build();
        if (campfire == null && addLight && GetComponentInChildren<Light>() == null)
        {
            var go = new GameObject("Fire Light");
            go.transform.SetParent(fxRoot, false);
            go.transform.localPosition = new Vector3(0f, 0.45f * size, 0f);
            ownLight = go.AddComponent<Light>();
            ownLight.type = LightType.Point;
            ownLight.color = new Color(1f, 0.55f, 0.2f);
            ownLight.shadows = LightShadows.Soft;
        }
    }

    void OnDisable()
    {
        ShowMeshFlames(true);
    }

    void OnDestroy()
    {
        if (fxRoot != null) Destroy(fxRoot.gameObject);
    }

    void Update()
    {
        if (fxRoot == null) return;
        if (campfire != null) lit = campfire.IsLit;
        if (!Mathf.Approximately(builtSize, size)) Build();
        if (hideMeshFlames != meshFlamesHidden) ShowMeshFlames(!hideMeshFlames);

        // Grow / die down
        if (lit) level = Mathf.MoveTowards(level, 1f, Time.deltaTime / Mathf.Max(0.05f, igniteTime));
        else level = Mathf.MoveTowards(level, 0f, Time.deltaTime / 0.7f);
        if (wasLit && !lit) smoulder = 1f;
        wasLit = lit;
        if (!lit) smoulder = Mathf.MoveTowards(smoulder, 0f, Time.deltaTime / Mathf.Max(0.1f, smoulderTime));
        else smoulder = 0f;

        fxRoot.position = FireBase();
        fxRoot.rotation = Quaternion.identity; // flames and smoke always go straight up

        // A living fire breathes: the flames swell and shrink a little all the time
        float breathe = 0.85f + 0.3f * Mathf.PerlinNoise(seed, Time.time * 1.3f);
        float f = level * strength;
        SetRate(core, coreRate * f * breathe);
        SetRate(tongues, tongueRate * f * breathe);
        SetRate(glow, glowRate * Mathf.Min(1f, level * 1.5f));
        SetRate(embers, emberRate * f);
        var b = sparks.emission.GetBurst(0);
        b.probability = 0.22f * Mathf.Clamp01(f);
        sparks.emission.SetBurst(0, b);
        // Smoke: thin from a clear fire, thick and grey while it smoulders (or while it's just catching)
        float catching = lit ? (1f - level) * 0.8f : 0f;
        SetRate(smoke, smokeRate * smokeAmount * 2f * Mathf.Max(f * 0.6f + catching, smoulder * 1.3f));

        // Wind (and the scene's Wind Zone)
        Vector3 w = wind;
        if (windZone != null && windZone.mode == WindZoneMode.Directional)
            w += windZone.transform.forward * windZone.windMain * 0.6f;
        SetWind(smoke, w * 0.5f);
        SetWind(embers, w * 0.6f);
        SetWind(tongues, w * 0.15f);

        // Smoke takes the scene's light (dark at night, lit by the day); a warm tint from the fire underneath
        lightTimer -= Time.deltaTime;
        if (lightTimer <= 0f)
        {
            lightTimer = 0.5f;
            float light = ParticleFX.SceneBrightness();
            var main = smoke.main;
            Color c = ParticleFX.Lit(smokeColor, light);
            Color warm = Color.Lerp(c, new Color(0.55f, 0.35f, 0.22f), (1f - light) * 0.45f * level);
            main.startColor = new ParticleSystem.MinMaxGradient(c, warm);
        }

        if (ownLight != null)
        {
            float n = Mathf.PerlinNoise(seed + 3f, Time.time * 7f);
            ownLight.enabled = level > 0.01f;
            ownLight.intensity = lightIntensity * level * strength * (0.75f + 0.5f * n);
            ownLight.range = lightRange * size;
        }

        if (flameMat != null && !Mathf.Approximately(flameMat.GetColor("_BaseColor").r, flameBrightness))
            ParticleFX.MakeAdditive(flameMat, flameBrightness);
    }

    Vector3 FireBase()
    {
        if (campfire != null) return campfire.transform.TransformPoint(campfire.flameAnchor + campfire.flameOffset) + fireOffset;
        return transform.position + fireOffset;
    }

    void ShowMeshFlames(bool show)
    {
        meshFlamesHidden = !show;
        if (campfire == null) return;
        Transform flames = campfire.flamesRoot != null ? campfire.flamesRoot : transform.Find("Flames");
        if (flames != null)
            foreach (var r in flames.GetComponentsInChildren<Renderer>(true)) r.enabled = show;
        if (campfire.flames != null)
            foreach (var go in campfire.flames)
                if (go != null) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = show;
    }

    static void SetRate(ParticleSystem ps, float rate)
    {
        var e = ps.emission;
        e.rateOverTimeMultiplier = Mathf.Max(0f, rate);
    }

    static void SetWind(ParticleSystem ps, Vector3 w)
    {
        var force = ps.forceOverLifetime;
        force.x = w.x;
        force.y = w.y;
        force.z = w.z;
    }

    // ------------------------------------------------------------------ Building the particle systems

    void Build()
    {
        builtSize = size;
        if (fxRoot != null) Destroy(fxRoot.gameObject);
        fxRoot = new GameObject("Campfire FX").transform;
        fxRoot.SetParent(transform, false);
        fxRoot.position = FireBase();
        float s = size;

        // ---------- Flames ----------
        flameMat = ParticleFX.GetMaterial("FX Campfire Flame", ParticleFX.FlameAtlas(), 0.05f);
        ParticleFX.MakeAdditive(flameMat, flameBrightness);
        ParticleFX.SetCameraFade(flameMat, 0.1f, 0.35f);
        flameMat.renderQueue = 3010; // over the smoke

        // Outer tongues: bigger, orange, curling, pulled in towards a point above the fire
        tongues = Looping("Flame Tongues", flameMat, 120);
        var main = tongues.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.05f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f * s, 1.1f * s);
        main.startSize = new ParticleSystem.MinMaxCurve(0.38f * s, 0.62f * s);
        main.startRotation = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
        main.startColor = new ParticleSystem.MinMaxGradient(flameColor, Color.Lerp(flameColor, coreColor, 0.35f));
        Shape(tongues, ParticleSystemShapeType.Cone, 0.24f * s, 0.06f * s, 4f);
        Flipbook(tongues);
        var col = tongues.colorOverLifetime;
        col.enabled = true;
        col.color = Fade(new Color(1f, 0.85f, 0.55f), Color.white, new Color(0.85f, 0.35f, 0.12f), 0.08f, 0.55f);
        var sz = tongues.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.55f, 0.25f, 1f, 1f, 0.7f);
        var vel = tongues.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.radial = new ParticleSystem.MinMaxCurve(-0.35f * s);
        var noise = tongues.noise;     // the curl
        noise.enabled = true;
        noise.strength = 0.35f * s;
        noise.frequency = 1.4f / s;
        noise.scrollSpeed = 0.9f;
        noise.damping = true;
        noise.octaveCount = 2;
        noise.quality = ParticleSystemNoiseQuality.Medium;
        var force = tongues.forceOverLifetime;
        force.enabled = true;
        force.space = ParticleSystemSimulationSpace.World;
        tongueRate = 16f;

        // Core: small, bright yellow-white, low in the middle
        core = Looping("Flame Core", flameMat, 100);
        main = core.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f * s, 0.8f * s);
        main.startSize = new ParticleSystem.MinMaxCurve(0.28f * s, 0.42f * s);
        main.startRotation = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
        main.startColor = new ParticleSystem.MinMaxGradient(coreColor, Color.Lerp(coreColor, Color.white, 0.5f));
        Shape(core, ParticleSystemShapeType.Cone, 0.11f * s, 0.04f * s, 3f);
        Flipbook(core);
        col = core.colorOverLifetime;
        col.enabled = true;
        col.color = Fade(Color.white, new Color(1f, 0.9f, 0.6f), new Color(1f, 0.55f, 0.18f), 0.06f, 0.5f);
        sz = core.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.6f, 0.2f, 1f, 1f, 0.55f);
        noise = core.noise;
        noise.enabled = true;
        noise.strength = 0.15f * s;
        noise.frequency = 2f / s;
        noise.scrollSpeed = 1.2f;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Low;
        coreRate = 20f;

        // Glow of the hot coals
        var glowMat = ParticleFX.GetMaterial("FX Campfire Glow", ParticleFX.GlowTexture(), 0.15f);
        ParticleFX.MakeAdditive(glowMat, 1.2f);
        ParticleFX.SetCameraFade(glowMat, 0.2f, 0.6f);
        glowMat.renderQueue = 3005;
        glow = Looping("Coal Glow", glowMat, 12);
        main = glow.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.6f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.85f * s, 1.15f * s);
        main.startColor = new Color(1f, 0.42f, 0.12f, 0.4f);
        Shape(glow, ParticleSystemShapeType.Cone, 0.05f * s, 0.12f * s);
        col = glow.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.35f, 0.65f);
        glowRate = 2.6f;

        // ---------- Embers & sparks ----------
        var emberMat = ParticleFX.GetMaterial("FX Ember", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(emberMat, 2.2f);
        ParticleFX.SetCameraFade(emberMat, 0.05f, 0.2f);

        embers = Looping("Embers", emberMat, 160);
        main = embers.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 3.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f * s, 1.7f * s);
        main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.04f);
        main.startColor = new ParticleSystem.MinMaxGradient(emberColor, Color.Lerp(emberColor, new Color(1f, 0.9f, 0.55f), 0.6f));
        main.gravityModifier = -0.04f;  // the hot air keeps lifting them
        var shape = Shape(embers, ParticleSystemShapeType.Cone, 0.2f * s, 0.2f * s);
        shape.angle = 14f;
        col = embers.colorOverLifetime;
        col.enabled = true;
        col.color = EmberFade();
        sz = embers.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 1f, 0.7f, 0.8f, 1f, 0.2f);
        noise = embers.noise;          // swirling in the hot air
        noise.enabled = true;
        noise.strength = 0.9f;
        noise.frequency = 0.8f;
        noise.scrollSpeed = 0.6f;
        noise.damping = false;
        noise.octaveCount = 2;
        noise.quality = ParticleSystemNoiseQuality.Medium;
        Drag(embers, 0.6f);
        force = embers.forceOverLifetime;
        force.enabled = true;
        force.space = ParticleSystemSimulationSpace.World;
        emberRate = 9f;

        // Pops: now and then a few fast sparks shoot out in streaks and arc down
        sparks = Looping("Sparks", emberMat, 80);
        main = sparks.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f * s, 4.5f * s);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.025f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.5f), emberColor);
        main.gravityModifier = 0.35f;
        shape = Shape(sparks, ParticleSystemShapeType.Cone, 0.15f * s, 0.15f * s);
        shape.angle = 35f;
        var em = sparks.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)3, (short)9, 0, 0.45f) });
        col = sparks.colorOverLifetime;
        col.enabled = true;
        col.color = EmberFade();
        Drag(sparks, 1.2f);
        var r = sparks.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.05f;
        r.lengthScale = 1.5f;

        // ---------- Smoke ----------
        var smokeMat = ParticleFX.GetMaterial("FX Campfire Smoke", ParticleFX.PuffAtlas(), 0.6f);
        ParticleFX.SetCameraFade(smokeMat, 0.5f, 2f);
        smokeMat.renderQueue = 3000;
        smoke = Looping("Smoke", smokeMat, 160);
        main = smoke.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.55f * s, 0.95f * s);
        main.startSize = new ParticleSystem.MinMaxCurve(0.4f * s, 0.7f * s);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = smokeColor;
        shape = Shape(smoke, ParticleSystemShapeType.Cone, 0.14f * s, 0.75f * s);
        shape.angle = 6f;
        ParticleFX.UseAtlas(smoke, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        col = smoke.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.9f, 0.8f), 0f), new GradientColorKey(Color.white, 0.25f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.42f, 0.08f), new GradientAlphaKey(0.3f, 0.35f), new GradientAlphaKey(0.12f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        sz = smoke.sizeOverLifetime;   // spreads out as it rises
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 0.2f, 1.5f, 1f, 5.5f);
        var rot = smoke.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
        noise = smoke.noise;           // slow billows
        noise.enabled = true;
        noise.strength = 0.35f;
        noise.frequency = 0.22f;
        noise.scrollSpeed = 0.15f;
        noise.damping = false;
        noise.quality = ParticleSystemNoiseQuality.Medium;
        Drag(smoke, 0.35f);
        force = smoke.forceOverLifetime;
        force.enabled = true;
        force.space = ParticleSystemSimulationSpace.World;
        smokeRate = 5f;

        foreach (var ps in new[] { tongues, core, glow, embers, sparks, smoke }) ps.Play();
    }

    ParticleSystem Looping(string name, Material mat, int max)
    {
        var ps = ParticleFX.NewSystem(name, fxRoot, mat, max);
        var e = ps.emission;
        e.enabled = true;
        var main = ps.main;
        main.loop = true;
        main.prewarm = false;
        return ps;
    }

    internal static ParticleSystem.ShapeModule Shape(ParticleSystem ps, ParticleSystemShapeType type, float radius, float height, float angle = 0f)
    {
        ps.transform.localPosition = new Vector3(0f, height, 0f);
        ps.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // emit upwards
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = type;
        shape.radius = radius;
        shape.radiusThickness = 1f;
        shape.angle = angle;
        return shape;
    }

    // Play the flame flipbook once over each flame's life, starting on a random early frame so no two look the same
    internal static void Flipbook(ParticleSystem ps)
    {
        var sheet = ps.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = ParticleFX.FlameCols;
        sheet.numTilesY = ParticleFX.FlameRows;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 3f);
        sheet.cycleCount = 1;
    }

    internal static void Drag(ParticleSystem ps, float drag)
    {
        var lv = ps.limitVelocityOverLifetime;
        lv.enabled = true;
        lv.limit = 1000f;
        lv.drag = drag;
        lv.multiplyDragByParticleSize = false;
        lv.multiplyDragByParticleVelocity = false;
    }

    // Fire colours over a flame's life (multiplied with its start colour): fade in, burn, cool and fade out
    internal static Gradient Fade(Color start, Color middle, Color end, float fadeIn, float fadeOutFrom)
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(start, 0f), new GradientColorKey(middle, 0.3f), new GradientColorKey(end, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(0.9f, fadeOutFrom), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    // Embers: bright, then cooling to dull red, with a flicker as they burn out
    internal static Gradient EmberFade()
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.95f, 0.8f), 0f), new GradientColorKey(Color.white, 0.2f), new GradientColorKey(new Color(1f, 0.4f, 0.15f), 0.7f), new GradientColorKey(new Color(0.7f, 0.12f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(0.85f, 0.6f), new GradientAlphaKey(0.3f, 0.8f), new GradientAlphaKey(0.7f, 0.86f), new GradientAlphaKey(0f, 1f) });
        return g;
    }
}
