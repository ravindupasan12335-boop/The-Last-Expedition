using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Windblown beach sand. Every now and then (at random, no weather needed) a gust of wind picks up the dry sand
/// around you for a few seconds:
///   Streaks  low, fast, see-through ribbons of sand skimming along the ground, following the shape of the dunes
///   Haze     wide faint sheets of fine sand rolling along just above the surface
///   Grains   single grains bouncing along (the way real sand moves: little hops)
/// It only happens on DRY sand: the terrain's sand layers (found by name, same as the footsteps), not the wet sand
/// at the water's edge, not on grass/dirt/rock, and much less while it rains (wet sand doesn't blow).
/// The colour comes from the sand texture itself.
///
/// Nothing to set up: it starts by itself. Test: Tools > Particles > Sand Gust Now (stand on a beach).
/// Hook for later (a wind/weather system): SandWind.Gust(seconds, strength, direction).
/// </summary>
public class SandWind : MonoBehaviour
{
    public static bool Enabled = true;

    [Header("When")]
    [Tooltip("A gust starts this often (minutes, from one start to the next). Skipped while it rains or storms.")]
    [Min(0.5f)] public float everyMinutes = 15f;
    [Tooltip("How long a gust lasts (seconds).")]
    [Min(5f)] public float gustSeconds = 60f;
    [Tooltip("How strong a gust is (0..1, random in this range).")]
    public Vector2 gustStrength = new Vector2(0.8f, 1f);

    [Header("Where")]
    [Tooltip("Sand blows within this distance of the camera (m).")]
    public float radius = 28f;
    [Tooltip("Sand lower than this above the sea is wet and doesn't blow (m).")]
    public float wetSandHeight = 0.7f;

    [Header("How much (at full gust)")]
    public float streaksPerSecond = 520f;
    public float hazePerSecond = 45f;
    public float grainsPerSecond = 320f;

    static SandWind instance;
    static bool hooked;

    ParticleSystem streaks, haze, grains;
    ParticleSystem.Particle[] buf = new ParticleSystem.Particle[64];

    // Sand map from the terrain's painted layers: how much dry-blowable sand at each alphamap cell (0..1)
    Terrain terrain;
    float[] sandMap;
    int mapW, mapH;
    Color sandColor = new Color(0.82f, 0.72f, 0.55f);

    // The gust
    float calmTimer, gustTime, gustLength, gustPeak;
    float stopFade = 1f;               // drops to 0 when a storm cuts the gust short
    bool stopping;
    Vector3 gustDir = Vector3.forward;
    float windHeading;                 // the general wind direction (degrees), wanders slowly
    float amount;                      // 0..1 right now
    float streakBudget, hazeBudget, grainBudget;
    float light = 0.7f, nextLight;
    RainController rain;

    /// <summary>True while sand is blowing.</summary>
    public static bool IsBlowing => instance != null && instance.amount > 0.02f;
    /// <summary>0..1 how hard it blows right now.</summary>
    public static float Strength => instance != null ? instance.amount : 0f;
    /// <summary>Which way the sand is blowing (flat, unit).</summary>
    public static Vector3 Direction => instance != null ? instance.gustDir : Vector3.forward;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) { Ensure(); if (instance != null) instance.FindScene(); } };
    }

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("Sand Wind");
        instance = go.AddComponent<SandWind>();
        instance.Build();
        instance.FindScene();
    }

    /// <summary>Start a gust now. Strength 0..1; direction flat (zero = a random one near the usual wind).
    /// Refused (returns false) while it rains or storms: the weather always wins.</summary>
    public static bool Gust(float seconds, float strength, Vector3 direction = default)
    {
        Ensure();
        if (instance == null || instance.WeatherBusy()) return false;
        instance.StartGust(seconds, strength, direction);
        return true;
    }

    /// <summary>True while rain, dry thunder or a thunderstorm is on (no gusts then).</summary>
    public static bool BlockedByWeather => instance != null && instance.WeatherBusy();

    bool WeatherBusy()
    {
        var d = WeatherDirector.Instance;
        if (d != null && d.CurrentStorm != WeatherDirector.Storm.None) return true;
        return rain != null && rain.VisibleIntensity > 0.05f;        // rain started some other way
    }

    /// <summary>For the status menu: true if the terrain has sand layers to blow.</summary>
    public static bool HasSand => instance != null && instance.sandMap != null;
    /// <summary>How much dry sand is under this spot (0..1).</summary>
    public static float SandAt(Vector3 p) => instance != null ? instance.SandAmount(p) : 0f;
    /// <summary>Seconds until the next random gust (0 while one is blowing).</summary>
    public static float NextGustIn => instance != null ? Mathf.Max(0f, instance.calmTimer) : 0f;

    void FindScene()
    {
        rain = FindFirstObjectByType<RainController>();
        BuildSandMap();
        windHeading = Random.Range(0f, 360f);
        calmTimer = everyMinutes * 60f;
    }

    // ------------------------------------------------------------------ The gust

    void StartGust(float seconds, float strength, Vector3 direction)
    {
        gustLength = Mathf.Max(2f, seconds);
        gustTime = 0f;
        gustPeak = Mathf.Clamp01(strength);
        stopping = false;
        stopFade = 1f;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.001f) gustDir = direction.normalized;
        else
        {
            float h = windHeading + Random.Range(-35f, 35f);
            gustDir = Quaternion.Euler(0f, h, 0f) * Vector3.forward;
        }
        calmTimer = Mathf.Max(0f, everyMinutes * 60f - gustLength);   // next one starts every N minutes, start to start
    }

    void Update()
    {
        float dt = Time.deltaTime;
        windHeading += (Mathf.PerlinNoise(Time.time * 0.01f, 4.2f) - 0.5f) * 6f * dt;

        if (gustLength > 0f)
        {
            gustTime += dt;
            float rise = Mathf.Min(5f, gustLength * 0.3f), fall = Mathf.Min(8f, gustLength * 0.4f);
            // Rain or a storm arrives: it has priority, the gust dies down within a few seconds
            if (!stopping && WeatherBusy()) stopping = true;
            if (stopping) stopFade = Mathf.MoveTowards(stopFade, 0f, dt / 4f);
            float env = Mathf.Min(ParticleFX.Smooth(0f, rise, gustTime), 1f - ParticleFX.Smooth(gustLength - fall, gustLength, gustTime));
            // Real gusts come in surges: it never blows steadily
            float surge = Mathf.Lerp(0.55f, 1f, Mathf.PerlinNoise(Time.time * 0.9f, 2.7f));
            amount = gustPeak * env * surge * stopFade;
            // The direction swings a little during the gust
            gustDir = Quaternion.Euler(0f, (Mathf.PerlinNoise(Time.time * 0.15f, 8.1f) - 0.5f) * 20f * dt, 0f) * gustDir;
            if (gustTime >= gustLength || (stopping && stopFade <= 0f))
            {
                if (gustTime < gustLength) calmTimer += gustLength - gustTime;   // cut short: keep the 15-minute rhythm
                gustLength = 0f;
                amount = 0f;
                stopping = false;
            }
        }
        else
        {
            amount = 0f;
            calmTimer -= dt;
            if (calmTimer <= 0f)
            {
                if (Enabled && !WeatherBusy())
                    StartGust(gustSeconds, Random.Range(gustStrength.x, gustStrength.y), Vector3.zero);
                else
                    calmTimer = everyMinutes * 60f;      // weather is on: skip this one, try again next time
            }
        }

        if (Time.time >= nextLight)
        {
            nextLight = Time.time + 0.5f;
            light = Mathf.Max(ParticleFX.SceneBrightness(), 0.12f);
        }

        float wet = rain != null ? 1f - Mathf.Clamp01(rain.VisibleIntensity * 1.5f) : 1f;
        float a = Enabled ? amount * wet : 0f;
        Camera cam = Camera.main;
        if (a > 0.01f && cam != null && sandMap != null) Emit(cam.transform.position, a, dt);
    }

    // ------------------------------------------------------------------ Emitting

    void Emit(Vector3 eye, float a, float dt)
    {
        streakBudget = Mathf.Min(streakBudget + streaksPerSecond * a * dt, 120f);
        hazeBudget = Mathf.Min(hazeBudget + hazePerSecond * a * dt, 20f);
        grainBudget = Mathf.Min(grainBudget + grainsPerSecond * a * dt, 100f);
        float speed = Mathf.Lerp(3.5f, 8.5f, a);
        Color tint = ParticleFX.Lit(sandColor, light);
        var ep = new ParticleSystem.EmitParams();

        while (streakBudget >= 1f)
        {
            streakBudget -= 1f;
            if (!FindSand(eye, out Vector3 g, out float sand)) continue;
            float lift = Random.Range(0.02f, 0.45f) * Random.Range(0.4f, 1f);    // most of it right on the ground
            ep.position = g + Vector3.up * lift;
            ep.velocity = gustDir * speed * Random.Range(0.75f, 1.2f) + Spread(0.6f);
            ep.startSize = Random.Range(0.07f, 0.17f);
            ep.startLifetime = Random.Range(0.7f, 1.6f);
            ep.randomSeed = (uint)Random.Range(0, int.MaxValue);
            ep.startColor = WithAlpha(tint, Random.Range(0.35f, 0.7f) * Mathf.Lerp(0.6f, 1f, sand));
            streaks.Emit(ep, 1);
        }
        while (hazeBudget >= 1f)
        {
            hazeBudget -= 1f;
            if (!FindSand(eye, out Vector3 g, out float sand)) continue;
            ep.position = g + Vector3.up * Random.Range(0.15f, 0.7f);
            ep.velocity = gustDir * speed * Random.Range(0.45f, 0.7f) + Spread(0.3f);
            ep.startSize = Random.Range(1.6f, 3.6f);
            ep.startLifetime = Random.Range(1.8f, 3.2f);
            ep.rotation = Random.Range(0f, 360f);
            ep.randomSeed = (uint)Random.Range(0, int.MaxValue);
            ep.startColor = WithAlpha(tint, Random.Range(0.16f, 0.3f) * Mathf.Lerp(0.6f, 1f, sand) * Mathf.Lerp(0.5f, 1f, a));
            haze.Emit(ep, 1);
        }
        ep.rotation = 0f;
        while (grainBudget >= 1f)
        {
            grainBudget -= 1f;
            if (!FindSand(eye, out Vector3 g, out float sand, 0.5f)) continue;   // grains only near you (they're tiny)
            ep.position = g + Vector3.up * 0.01f;
            ep.velocity = gustDir * speed * Random.Range(0.5f, 0.9f) + Vector3.up * Random.Range(0.6f, 1.8f) + Spread(0.4f);
            ep.startSize = Random.Range(0.014f, 0.03f);
            ep.startLifetime = Random.Range(0.6f, 1.4f);
            ep.randomSeed = (uint)Random.Range(0, int.MaxValue);
            ep.startColor = WithAlpha(tint * 0.85f, Random.Range(0.75f, 1f));
            grains.Emit(ep, 1);
        }
    }

    static Color WithAlpha(Color c, float a) { c.a = a; return c; }

    Vector3 Spread(float s) => new Vector3(Random.Range(-s, s), 0f, Random.Range(-s, s));

    // A random spot of dry sand near the camera. Spots upwind are picked more, so the sand blows towards and past you.
    bool FindSand(Vector3 eye, out Vector3 ground, out float sand, float radiusScale = 1f)
    {
        ground = default;
        sand = 0f;
        Vector2 r = Random.insideUnitCircle * radius * radiusScale;
        Vector3 p = new Vector3(eye.x + r.x, 0f, eye.z + r.y) - gustDir * radius * radiusScale * 0.25f;
        sand = SandAmount(p);
        if (sand < 0.35f || Random.value > sand) return false;
        p.y = GroundY(p);
        if (Mathf.Abs(p.y - eye.y) > 25f) return false;                         // a beach far below a cliff
        var ocean = OceanSurface.Instance;
        if (ocean != null && ocean.ContainsXZ(p) && p.y < ocean.SeaLevel + wetSandHeight) return false;   // wet sand
        if (Physics.Raycast(p + Vector3.up * 0.3f, Vector3.up, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return false; // under a roof/rock
        ground = p;
        return true;
    }

    float GroundY(Vector3 p) => terrain != null ? terrain.SampleHeight(p) + terrain.GetPosition().y : p.y;

    float SandAmount(Vector3 p)
    {
        if (sandMap == null || terrain == null) return 0f;
        Vector3 local = p - terrain.GetPosition();
        Vector3 size = terrain.terrainData.size;
        float u = local.x / size.x, v = local.z / size.z;
        if (u < 0f || v < 0f || u > 1f || v > 1f) return 0f;
        int x = Mathf.Clamp(Mathf.FloorToInt(u * (mapW - 1)), 0, mapW - 1);
        int z = Mathf.Clamp(Mathf.FloorToInt(v * (mapH - 1)), 0, mapH - 1);
        return sandMap[z * mapW + x];
    }

    // Read the painted layers once: which cells are sand, and the sand's average colour
    void BuildSandMap()
    {
        sandMap = null;
        terrain = Terrain.activeTerrain;
        if (terrain == null || terrain.terrainData == null) return;
        TerrainData data = terrain.terrainData;
        TerrainLayer[] layers = data.terrainLayers;
        if (layers == null || layers.Length == 0 || data.alphamapLayers == 0) return;

        var isSand = new bool[layers.Length];
        bool any = false;
        Color col = Color.black;
        float colW = 0f;
        for (int i = 0; i < layers.Length; i++)
        {
            isSand[i] = GroundSurface.TypeOf(layers[i]) == SurfaceType.Sand;
            if (!isSand[i]) continue;
            any = true;
            col += GroundSurface.ColorOf(layers[i]);
            colW += 1f;
        }
        if (!any) return;
        if (colW > 0f) sandColor = Color.Lerp(col / colW, Color.white, 0.3f);    // blown sand is finer and paler: stands out from the beach
        sandColor.a = 1f;

        mapW = data.alphamapWidth;
        mapH = data.alphamapHeight;
        float[,,] alpha = data.GetAlphamaps(0, 0, mapW, mapH);
        int n = Mathf.Min(layers.Length, alpha.GetLength(2));
        sandMap = new float[mapW * mapH];
        for (int z = 0; z < mapH; z++)
        for (int x = 0; x < mapW; x++)
        {
            float s = 0f;
            for (int i = 0; i < n; i++) if (isSand[i]) s += alpha[z, x, i];
            sandMap[z * mapW + x] = Mathf.Clamp01(s);
        }
    }

    // ------------------------------------------------------------------ Every frame: hug the ground

    void LateUpdate()
    {
        if (terrain == null) return;
        Hug(streaks, 0.02f, 0.45f, false);
        Hug(haze, 0.15f, 0.7f, false);
        Hug(grains, 0f, 0f, true);
    }

    // Streaks and haze glide at their own height over the dunes; grains hop and bounce
    void Hug(ParticleSystem ps, float minLift, float maxLift, bool bounce)
    {
        int count = ps.particleCount;
        if (count == 0) return;
        if (buf.Length < ps.main.maxParticles) buf = new ParticleSystem.Particle[ps.main.maxParticles];
        int n = ps.GetParticles(buf);
        float dt = Time.deltaTime;
        for (int i = 0; i < n; i++)
        {
            Vector3 p = buf[i].position;
            float g = GroundY(p);
            if (bounce)
            {
                if (p.y < g)
                {
                    Vector3 v = buf[i].velocity;
                    p.y = g;
                    v.y = Mathf.Abs(v.y) * 0.45f + Random.Range(0f, 0.6f) * Strength;   // the wind kicks it up again
                    v.x *= 0.8f; v.z *= 0.8f;
                    buf[i].velocity = v;
                }
            }
            else
            {
                float k = (buf[i].randomSeed % 1000) / 1000f;
                float target = g + Mathf.Lerp(minLift, maxLift, k * k);
                p.y = Mathf.Lerp(p.y, target, 1f - Mathf.Exp(-12f * dt));
            }
            buf[i].position = p;
        }
        ps.SetParticles(buf, n);
    }

    // ------------------------------------------------------------------ Particle systems

    void Build()
    {
        var streakMat = ParticleFX.GetMaterial("FX Sand Streaks", ParticleFX.GlowTexture(), 0.15f);
        ParticleFX.SetCameraFade(streakMat, 0.2f, 0.8f);
        streaks = ParticleFX.NewSystem("Sand Streaks", transform, streakMat, 3000);
        Fade(streaks, 0.15f, 0.6f);
        var r = streaks.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;     // long thin ribbons along the wind
        r.velocityScale = 0.22f;
        r.lengthScale = 2.5f;
        streaks.Play();

        var hazeMat = ParticleFX.GetMaterial("FX Sand Haze", ParticleFX.PuffAtlas(), 0.4f);
        ParticleFX.SetCameraFade(hazeMat, 0.5f, 2f);
        haze = ParticleFX.NewSystem("Sand Haze", transform, hazeMat, 400);
        ParticleFX.UseAtlas(haze, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        Fade(haze, 0.25f, 0.55f);
        var size = haze.sizeOverLifetime;
        size.enabled = true;
        size.size = ParticleFX.Curve(0f, 0.7f, 1f, 1.4f);
        var hr = haze.GetComponent<ParticleSystemRenderer>();
        hr.renderMode = ParticleSystemRenderMode.Stretch;    // drawn out along the wind, low and flat-looking
        hr.velocityScale = 0.05f;
        hr.lengthScale = 1.6f;
        haze.Play();

        var grainMat = ParticleFX.GetMaterial("FX Sand Grains", ParticleFX.GlowTexture(), 0f);
        grains = ParticleFX.NewSystem("Sand Grains", transform, grainMat, 1500);
        var gm = grains.main;
        gm.gravityModifier = 1.2f;
        Fade(grains, 0.05f, 0.7f);
        var gr = grains.GetComponent<ParticleSystemRenderer>();
        gr.renderMode = ParticleSystemRenderMode.Stretch;
        gr.velocityScale = 0.02f;
        gr.lengthScale = 1f;
        grains.Play();
    }

    static void Fade(ParticleSystem ps, float fadeIn, float holdUntil)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(fadeIn, holdUntil);
    }
}
