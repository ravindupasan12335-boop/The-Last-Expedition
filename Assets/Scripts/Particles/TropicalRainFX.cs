using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Heavy tropical rain, on top of the RainController's falling streaks:
///   Rain sheets   tall grey veils of rain out in the distance (25-90 m) that sweep past with the wind, thicker
///                 and thinner in waves, the streaks inside them falling. They are what makes a downpour look
///                 like a downpour from far away.
///   Splashes      where drops hit something, the first thing they hit: terrain, roofs, rocks, tables. Each splash
///                 is a tiny crown of droplets bouncing up off the surface plus a quick flat splat. As many as the
///                 drops landing (thinned a little so it stays cheap). Not on water: the rain ripples do that.
///   Spray         in heavy rain, a low pale haze of bounced spray just above the ground.
/// Driven by the RainController (it calls SetRain every frame with its visible rain). The RainController's own
/// little round splash dots are turned off while this is on.
///
/// Test: Tools > Particles > Test Tropical Rain > Heavy / Light / Stop (or Tools > Weather > Start Rain).
/// </summary>
public class TropicalRainFX : MonoBehaviour
{
    public static bool Enabled = true;

    /// <summary>The RainController leaves its own splash dots off while this is on.</summary>
    public static bool ReplacesBasicSplashes => Enabled;

    /// <summary>Test override from the menu (-1 = off, use the real rain).</summary>
    public static float TestIntensity = -1f;

    const float SplashRadius = 13f;           // splashes within this distance of the camera
    const int MaxSplashesPerSecond = 420;
    const float SheetNear = 25f, SheetFar = 95f;

    static TropicalRainFX instance;
    static bool hooked;
    static float rainIntensity, rainDensity = 3f;
    static Vector3 rainWind;

    ParticleSystem sheets, droplets, splats, spray;
    float sheetBudget, splashBudget, sprayBudget;
    float light = 0.6f, nextLight;
    float current;
    Terrain terrain;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; rainIntensity = 0f; TestIntensity = -1f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) { Ensure(); if (instance != null) instance.terrain = Terrain.activeTerrain; } };
    }

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("Tropical Rain FX");
        instance = go.AddComponent<TropicalRainFX>();
        instance.Build();
        instance.terrain = Terrain.activeTerrain;
    }

    /// <summary>
    /// Called by the RainController every frame: how hard it rains (0..1), how many drops land per square metre
    /// per second, and the wind pushing the rain (m/s).
    /// </summary>
    public static void SetRain(float strength, float dropsPerSquareMetre, Vector3 wind)
    {
        rainIntensity = Mathf.Clamp01(strength);
        rainDensity = Mathf.Max(0f, dropsPerSquareMetre);
        rainWind = wind;
        if (rainIntensity > 0f) Ensure();
    }

    void Update()
    {
        current = TestIntensity >= 0f ? TestIntensity : rainIntensity;
        if (!Enabled) current = 0f;
        if (current <= 0.005f) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;
        float dt = Time.deltaTime;

        if (Time.time >= nextLight)
        {
            nextLight = Time.time + 0.25f;
            light = Mathf.Max(ParticleFX.SceneBrightness(), 0.1f);
        }
        float density = TestIntensity >= 0f ? 3.5f * current : rainDensity;
        Vector3 wind = TestIntensity >= 0f ? new Vector3(2.5f, 0f, 1.5f) : rainWind;
        wind.y = 0f;

        EmitSheets(eye, wind, dt);
        EmitSplashes(eye, density, wind, dt);
        EmitSpray(eye, wind, dt);
    }

    // ------------------------------------------------------------------ Rain sheets

    void EmitSheets(Vector3 eye, Vector3 wind, float dt)
    {
        // Comes in waves: sometimes a wall of rain, sometimes it thins
        float wave = Mathf.Lerp(0.45f, 1f, Mathf.PerlinNoise(Time.time * 0.05f, 1.7f));
        float rate = 4.5f * Mathf.Pow(current, 1.3f) * wave;
        sheetBudget = Mathf.Min(sheetBudget + rate * dt, 4f);
        var ep = new ParticleSystem.EmitParams();
        Vector3 drift = wind.sqrMagnitude > 0.01f ? wind : new Vector3(1.5f, 0f, 0.8f);
        while (sheetBudget >= 1f)
        {
            sheetBudget -= 1f;
            float ang = Random.Range(0f, 360f);
            float dist = Random.Range(SheetNear, SheetFar);
            Vector3 p = eye + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * dist;
            float ground = Ground(p, eye.y - 20f);
            float height = Random.Range(28f, 45f);
            float width = Random.Range(10f, 26f) * Mathf.Lerp(0.8f, 1.2f, current);
            p.y = ground + height * 0.5f - 2f;                         // the foot of the sheet a bit below the ground line
            ep.position = p;
            ep.velocity = drift * Random.Range(0.8f, 1.4f) + Vector3.up * 0.0f;
            ep.startSize3D = new Vector3(width, height, 1f);
            ep.startLifetime = Random.Range(9f, 16f);
            ep.randomSeed = (uint)Random.Range(0, int.MaxValue);
            float a = Random.Range(0.09f, 0.2f) * Mathf.Lerp(0.5f, 1f, current);
            ep.startColor = WithAlpha(ParticleFX.Lit(new Color(0.78f, 0.81f, 0.86f), light), a);
            sheets.Emit(ep, 1);
        }
    }

    float Ground(Vector3 p, float fallback)
    {
        if (terrain == null) terrain = Terrain.activeTerrain;
        if (terrain == null) return fallback;
        float g = terrain.SampleHeight(p) + terrain.GetPosition().y;
        var ocean = OceanSurface.Instance;
        if (ocean != null && ocean.ContainsXZ(p)) g = Mathf.Max(g, ocean.SeaLevel);   // over the sea: from the water
        return g;
    }

    // ------------------------------------------------------------------ Splashes

    void EmitSplashes(Vector3 eye, float density, Vector3 wind, float dt)
    {
        // Real count of drops landing around us, thinned to stay cheap (most are too small to see anyway)
        float perSecond = Mathf.Min(density * Mathf.PI * SplashRadius * SplashRadius * 0.22f, MaxSplashesPerSecond) * Mathf.Clamp01(current * 1.5f);
        splashBudget = Mathf.Min(splashBudget + perSecond * dt, 40f);
        var ep = new ParticleSystem.EmitParams();
        var dp = new ParticleSystem.EmitParams();
        if (Time.time - countStart >= 1f) { shownLastSecond = shown; shown = 0; countStart = Time.time; }
        // Splashes catch the light like water does: never as dark as the scene gets
        Color drop = ParticleFX.Lit(new Color(0.9f, 0.93f, 0.98f), Mathf.Max(light, 0.6f));
        Vector3 fall = (Vector3.down * 9f + wind * 0.5f).normalized;    // where the drops come from

        while (splashBudget >= 1f)
        {
            splashBudget -= 1f;
            Vector2 r = Random.insideUnitCircle;
            r *= SplashRadius * Mathf.Sqrt(r.magnitude);                  // more of them close by (where you can see them)
            Vector3 from = new Vector3(eye.x + r.x, eye.y + 30f, eye.z + r.y);
            if (!Physics.Raycast(from, fall, out RaycastHit hit, 70f, ~(1 << 2 | 1 << 4), QueryTriggerInteraction.Ignore)) { skipNoHit++; continue; }
            if (hit.normal.y < 0.25f) { skipWall++; continue; }                        // walls: drops slide down, no splash
            if (UnderWater(hit.point)) { skipWater++; continue; }          // water: rain ripples do that
            if (hit.collider.CompareTag("Player")) { skipPlayer++; continue; }               // not on the player's own head

            shown++;
            Vector3 n = hit.normal;
            Vector3 p = hit.point + n * 0.01f;
            float k = Random.value;

            // The splat: a quick flat burst lying on the surface
            ep.position = p;
            ep.velocity = Vector3.zero;
            ep.rotation3D = Quaternion.LookRotation(-n, Mathf.Abs(n.y) > 0.99f ? Vector3.forward : Vector3.up).eulerAngles
                          + new Vector3(0f, 0f, Random.Range(0f, 360f));
            float s = Random.Range(0.12f, 0.24f);
            ep.startSize3D = new Vector3(s, s, s);
            ep.startLifetime = Random.Range(0.14f, 0.24f);
            ep.startColor = WithAlpha(drop, Random.Range(0.6f, 0.9f));
            splats.Emit(ep, 1);

            // The crown: a few droplets jumping up and out
            int count = k < 0.4f ? 3 : k < 0.8f ? 4 : 6;
            for (int i = 0; i < count; i++)
            {
                Vector3 side = Vector3.ProjectOnPlane(Random.onUnitSphere, n).normalized;
                dp.position = p;
                dp.velocity = n * Random.Range(1.2f, 2.4f) + side * Random.Range(0.4f, 1.1f) + wind * 0.08f;
                dp.startSize = Random.Range(0.016f, 0.03f);
                dp.startLifetime = Random.Range(0.22f, 0.38f);
                dp.startColor = WithAlpha(drop, Random.Range(0.7f, 1f));
                droplets.Emit(dp, 1);
            }
        }
    }

    // Heavy rain bounces off the ground as a low, pale haze
    void EmitSpray(Vector3 eye, Vector3 wind, float dt)
    {
        float heavy = ParticleFX.Smooth(0.5f, 1f, current);
        if (heavy <= 0f) return;
        sprayBudget = Mathf.Min(sprayBudget + 14f * heavy * dt, 6f);
        var ep = new ParticleSystem.EmitParams();
        while (sprayBudget >= 1f)
        {
            sprayBudget -= 1f;
            Vector2 r = Random.insideUnitCircle * 22f;
            Vector3 from = new Vector3(eye.x + r.x, eye.y + 30f, eye.z + r.y);
            if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 70f, ~(1 << 2 | 1 << 4), QueryTriggerInteraction.Ignore)) continue;
            if (UnderWater(hit.point)) continue;
            ep.position = hit.point + Vector3.up * Random.Range(0.15f, 0.4f);
            ep.velocity = wind * 0.4f + Vector3.up * 0.05f;
            ep.startSize = Random.Range(1.5f, 3.2f);
            ep.startLifetime = Random.Range(2f, 3.5f);
            ep.rotation = Random.Range(0f, 360f);
            ep.startColor = WithAlpha(ParticleFX.Lit(new Color(0.85f, 0.88f, 0.92f), light), Random.Range(0.05f, 0.1f) * heavy);
            spray.Emit(ep, 1);
        }
    }

    // Really under water? The sea: only where the shore map says the ground is clearly below sea level (beach sand
    // right at sea level counts as dry: the waves' height check said "water" there and hid every splash on the beach).
    // Ponds: inside a Water Body.
    static bool UnderWater(Vector3 p)
    {
        var ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p) && ocean.HasShoreMap)
        {
            float depth = ocean.GetSeabedDepth(p);
            if (depth > 0.3f && depth < 9000f) return true;
        }
        else if (ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p) && p.y < ocean.SeaLevel - 0.3f) return true;
        return WaterBody.FindAt(p + Vector3.up * 0.02f) != null;
    }

    // For the test menu: splashes made in the last second, and why rays were skipped
    public static int SplashesLastSecond => instance != null ? instance.shownLastSecond : 0;
    public static string SkipReport => instance == null ? "" : "no hit " + instance.skipNoHit + ", wall " + instance.skipWall + ", water " + instance.skipWater + ", player " + instance.skipPlayer;
    int shown, shownLastSecond, skipNoHit, skipWall, skipWater, skipPlayer;
    float countStart;

    static Color WithAlpha(Color c, float a) { c.a = a; return c; }

    // ------------------------------------------------------------------ Particle systems

    void Build()
    {
        Mesh quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // Sheets: tall veils facing the camera (upright), streaks falling inside them (4-frame loop)
        var sheetMat = ParticleFX.GetMaterial("FX Rain Sheets", SheetTexture(), 0f);
        ParticleFX.SetCameraFade(sheetMat, 8f, 20f);
        sheets = ParticleFX.NewSystem("Rain Sheets", transform, sheetMat, 80);
        var sm = sheets.main;
        sm.startSize3D = true;
        var sheet = sheets.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = SheetFrames;
        sheet.numTilesY = 1;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        sheet.cycleCount = 30;                                        // ~10 frames a second: the streaks flicker like falling rain
        var col = sheets.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.25f, 0.7f);
        var sr = sheets.GetComponent<ParticleSystemRenderer>();
        sr.renderMode = ParticleSystemRenderMode.VerticalBillboard;
        sr.sortMode = ParticleSystemSortMode.Distance;
        sheets.Play();

        // Droplets: tiny stretched drops flying up from each splash, falling back
        var dropMat = ParticleFX.GetMaterial("FX Rain Splash Drops", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(dropMat, 0.1f, 0.3f);
        droplets = ParticleFX.NewSystem("Rain Splash Drops", transform, dropMat, 2500);
        var dm = droplets.main;
        dm.gravityModifier = 1.6f;
        var dcol = droplets.colorOverLifetime;
        dcol.enabled = true;
        dcol.color = ParticleFX.AlphaFade(0f, 0.6f, 1f, 1f);
        var dr = droplets.GetComponent<ParticleSystemRenderer>();
        dr.renderMode = ParticleSystemRenderMode.Stretch;
        dr.velocityScale = 0.05f;
        dr.lengthScale = 1.2f;
        droplets.Play();

        // Splats: flat little bursts on the surface, spreading and fading fast
        var splatMat = ParticleFX.GetMaterial("FX Rain Splats", SplatTexture(), 0f);
        splatMat.SetFloat("_Cull", 0f);
        ParticleFX.SetCameraFade(splatMat, 0.1f, 0.3f);
        splats = ParticleFX.NewSystem("Rain Splats", transform, splatMat, 1500);
        var spm = splats.main;
        spm.startRotation3D = true;
        spm.startSize3D = true;
        var spsize = splats.sizeOverLifetime;
        spsize.enabled = true;
        spsize.size = ParticleFX.Curve(0f, 0.35f, 0.3f, 0.85f, 1f, 1.1f);
        var spcol = splats.colorOverLifetime;
        spcol.enabled = true;
        spcol.color = ParticleFX.AlphaFade(0f, 0.25f, 1f, 1f);
        var spr = splats.GetComponent<ParticleSystemRenderer>();
        spr.renderMode = ParticleSystemRenderMode.Mesh;
        spr.mesh = quad;
        spr.alignment = ParticleSystemRenderSpace.World;
        splats.Play();

        // Spray haze: soft puffs low over the ground
        var sprayMat = ParticleFX.GetMaterial("FX Rain Ground Spray", ParticleFX.PuffAtlas(), 0.3f);
        ParticleFX.SetCameraFade(sprayMat, 0.5f, 2f);
        spray = ParticleFX.NewSystem("Rain Ground Spray", transform, sprayMat, 150);
        ParticleFX.UseAtlas(spray, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        var scol = spray.colorOverLifetime;
        scol.enabled = true;
        scol.color = ParticleFX.AlphaFade(0.3f, 0.6f);
        var ssize = spray.sizeOverLifetime;
        ssize.enabled = true;
        ssize.size = ParticleFX.Curve(0f, 0.7f, 1f, 1.3f);
        spray.Play();
    }

    // ------------------------------------------------------------------ Textures (white; colour comes from the particles)

    const int SheetFrames = 4;

    // A veil of rain: thin vertical streaks, denser in bands, soft at the top (in the cloud), the sides and the
    // foot. Four different sets of streaks, flicked through fast.
    static Texture2D sheetTex, splatTex;

    static Texture2D SheetTexture()
    {
        if (sheetTex != null) return sheetTex;
        const int W = 96, H = 256;
        int w = W * SheetFrames;
        var px = new Color32[w * H];
        var rng = new System.Random(4242);

        for (int f = 0; f < SheetFrames; f++)
        {
            // A fresh set of streaks each frame: flicked through quickly, they read as rain pouring down
            var field = new float[W * H];
            for (int s = 0; s < 220; s++)
            {
                int x = rng.Next(W);
                int y0 = rng.Next(H);
                int len = 18 + rng.Next(60);
                float a = 0.35f + (float)rng.NextDouble() * 0.65f;
                for (int j = 0; j < len; j++)
                {
                    int y = (y0 + j) % H;
                    float t = (float)j / len;
                    float v = a * Mathf.Sin(t * Mathf.PI);                // fades at both ends
                    field[y * W + x] = Mathf.Max(field[y * W + x], v);
                    if (x + 1 < W) field[y * W + x + 1] = Mathf.Max(field[y * W + x + 1], v * 0.35f);
                }
            }
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
            float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
            float streak = field[y * W + x];
            // A soft body to the veil so it reads as a curtain of water, not only lines
            float body = 0.35f;
            // Denser in vertical bands that drift across
            float band = 0.55f + 0.45f * Mathf.PerlinNoise(u * 3.1f + 7f, 0.5f);
            float sides = ParticleFX.Smooth(0f, 0.3f, u) * ParticleFX.Smooth(0f, 0.3f, 1f - u);
            float vert = ParticleFX.Smooth(0f, 0.12f, v) * ParticleFX.Smooth(0f, 0.35f, 1f - v);   // soft foot, softer top
            float a = Mathf.Clamp01((body + streak * 0.9f) * band * sides * vert);
            px[y * w + f * W + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        sheetTex = MakeTexture(px, w, H, "FX Rain Sheet");
        return sheetTex;
    }

    // A tiny splat: a thin ring with short spikes, like a drop bursting on a hard surface
    static Texture2D SplatTexture()
    {
        if (splatTex != null) return splatTex;
        const int S = 64;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
            float r = Mathf.Sqrt(u * u + v * v);
            float ang = Mathf.Atan2(v, u);
            float spikes = Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * 5f + 0.7f)), 12f) * (1f - ParticleFX.Smooth(0.55f, 0.95f, r)) * ParticleFX.Smooth(0.3f, 0.5f, r);
            float ring = Mathf.Exp(-Mathf.Pow((r - 0.45f) / 0.07f, 2f));
            float centre = 0.25f * (1f - ParticleFX.Smooth(0f, 0.3f, r));
            float a = Mathf.Clamp01(ring * 0.9f + spikes * 0.8f + centre) * (1f - ParticleFX.Smooth(0.9f, 1f, r));
            px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        splatTex = MakeTexture(px, S, S, "FX Rain Splat");
        return splatTex;
    }

    static Texture2D MakeTexture(Color32[] px, int w, int h, string name)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
        {
            name = name,
            hideFlags = HideFlags.DontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4,
        };
        tex.SetPixels32(px);
        tex.Apply(true, true);
        return tex;
    }
}
