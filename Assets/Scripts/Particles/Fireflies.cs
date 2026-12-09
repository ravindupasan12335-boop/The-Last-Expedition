using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Night bugs. When it gets dark, fireflies come out where they really live: over grass, around bushes and
/// ferns, and along ponds and still water. Each one:
///   - wanders slowly around its own spot, low over the plants (0.2 - 3 m up), drifting, never going far
///   - flashes in its own rhythm: dark for a few seconds, then a warm yellow-green glow that swells and fades.
///     Two kinds: single slow flashes, and quick double blinks (an amber kind does those)
///   - swoops upward while it lights up (the "J" stroke real fireflies make)
///   - has a soft halo around its glow; the brightest few near you light up the grass around them
/// Over freshwater there are also glow bugs: fainter, steady blue-green specks drifting low over the water.
/// Nothing over the sea or bare sand, none by day (they fade in at dusk), and they hide in the rain.
///
/// Nothing to set up: it starts by itself. Preview: Tools > Particles > Toggle Fireflies Preview (anywhere,
/// still only at night). Status: Tools > Particles > Fireflies Status.
/// </summary>
public class Fireflies : MonoBehaviour
{
    public static bool Enabled = true;
    /// <summary>Anywhere and in the rain too (ignores where they live). Still only at night.</summary>
    public static bool Preview;

    const int FlyCount = 120;          // fireflies around you at most (by the water; far fewer elsewhere)
    const int BugCount = 60;           // glow bugs (only near freshwater)
    const float Range = 40f;           // they live within this distance of the camera
    const int LightCount = 5;          // real lights on the brightest nearby fireflies

    static Fireflies instance;
    static bool hooked;

    // One firefly / glow bug
    struct Bug
    {
        public bool alive;
        public Vector3 home;           // the spot it hangs around
        public Vector3 pos, vel;
        public float minY, maxY;       // height band (world)
        public float clock, period, flash;
        public bool doubleBlink;
        public float bright;           // how strong its flashes are
        public float glow;             // glow right now 0..1
        public float seed;
        public float retry;            // seconds until it tries to find a home again
        public Color color;
        public int leader;             // the firefly it flashes in step with (-1 = its own rhythm)
    }

    readonly Bug[] flies = new Bug[FlyCount];
    readonly Bug[] bugs = new Bug[BugCount];

    ParticleSystem cores, halos, bugGlow;
    readonly ParticleSystem.Particle[] coreBuf = new ParticleSystem.Particle[FlyCount];
    readonly ParticleSystem.Particle[] haloBuf = new ParticleSystem.Particle[FlyCount];
    readonly ParticleSystem.Particle[] bugBuf = new ParticleSystem.Particle[BugCount];
    readonly Light[] lights = new Light[LightCount];
    bool seeded;

    // Where they live
    Terrain terrain;
    float[] grassMap;                  // terrain grass density, coarse grid 0..1
    int grassW, grassH;
    readonly List<Vector3> plantSpots = new List<Vector3>();   // bushes, ferns, plants (centre of their bounds)
    readonly List<Vector3> nearPlants = new List<Vector3>();
    readonly List<WaterBody> nearWater = new List<WaterBody>();
    float nextNear;

    DynamicSkyController sky;
    RainController rain;
    float night, rainHide, fade;
    float nextEnv;
    int alive, aliveBugs;

    static readonly Color FlyGreen = new Color(0.72f, 1f, 0.28f);
    static readonly Color FlyAmber = new Color(1f, 0.78f, 0.3f);
    static readonly Color BugBlue = new Color(0.35f, 1f, 0.85f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; Preview = false; }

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
        var go = new GameObject("Fireflies");
        instance = go.AddComponent<Fireflies>();
        instance.Build();
        instance.FindScene();
    }

    /// <summary>True when it is dark enough for fireflies.</summary>
    public static bool IsNight => instance != null && instance.night > 0.55f;

    /// <summary>For the status menu.</summary>
    public static string Status()
    {
        if (instance == null) return "not running";
        var f = instance;
        return "darkness " + Mathf.RoundToInt(f.night * 100f) + "%" + (f.rainHide > 0.05f ? ", hiding from rain " + Mathf.RoundToInt(f.rainHide * 100f) + "%" : "")
             + ", showing " + Mathf.RoundToInt(f.fade * 100f) + "%, fireflies out " + f.alive + "/" + FlyCount + ", glow bugs " + f.aliveBugs + "/" + BugCount
             + ", near you: " + f.nearPlants.Count + " plants, " + f.nearWater.Count + " ponds, grass map " + (f.grassMap != null ? "yes" : "none")
             + " (plants found in the scene: " + f.plantSpots.Count + ")";
    }

    void FindScene()
    {
        sky = FindFirstObjectByType<DynamicSkyController>();
        rain = FindFirstObjectByType<RainController>();
        terrain = Terrain.activeTerrain;
        ReadGrass();
        FindPlants();
        seeded = false;
        nextNear = 0f;
    }

    // ------------------------------------------------------------------ Where they live

    void ReadGrass()
    {
        grassMap = null;
        if (terrain == null || terrain.terrainData == null) return;
        TerrainData data = terrain.terrainData;
        int layers = data.detailPrototypes != null ? data.detailPrototypes.Length : 0;
        if (layers == 0 || data.detailWidth <= 0) return;
        int dw = data.detailWidth, dh = data.detailHeight;
        grassW = Mathf.Min(256, dw);
        grassH = Mathf.Min(256, dh);
        grassMap = new float[grassW * grassH];
        for (int l = 0; l < layers; l++)
        {
            int[,] d = data.GetDetailLayer(0, 0, dw, dh, l);
            for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
            {
                if (d[y, x] == 0) continue;
                int gx = x * grassW / dw, gy = y * grassH / dh;
                grassMap[gy * grassW + gx] += d[y, x];
            }
        }
        float per = (float)(dw * dh) / (grassW * grassH);           // detail cells per map cell
        for (int i = 0; i < grassMap.Length; i++) grassMap[i] = Mathf.Clamp01(grassMap[i] / (per * 3f));
    }

    float GrassAt(Vector3 p)
    {
        if (grassMap == null) return 0f;
        Vector3 local = p - terrain.GetPosition();
        Vector3 size = terrain.terrainData.size;
        float u = local.x / size.x, v = local.z / size.z;
        if (u < 0f || v < 0f || u >= 1f || v >= 1f) return 0f;
        return grassMap[Mathf.FloorToInt(v * grassH) * grassW + Mathf.FloorToInt(u * grassW)];
    }

    // Bushes, ferns, plants, berries, vines: by name, the same words the plant-cutting effects use
    void FindPlants()
    {
        plantSpots.Clear();
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r is ParticleSystemRenderer || !r.gameObject.activeInHierarchy) continue;
            if (PlantSpots.Owns(r.transform)) continue;   // Ravindu's plants: added once each, below
            string n = r.name;
            if (PlantCutFX.KindOf(n) == null && (r.transform.parent == null || PlantCutFX.KindOf(r.transform.parent.name) == null)) continue;
            plantSpots.Add(r.bounds.center);
        }
        // Ravindu's bushes, flowers, banana and bamboo (found by their scripts): all of them count as plants here
        PlantSpots.Find(plantSpots, plantSpots, false);
    }

    void FindNear(Vector3 eye)
    {
        nearPlants.Clear();
        float r2 = (Range + 5f) * (Range + 5f);
        foreach (var p in plantSpots)
            if ((p.x - eye.x) * (p.x - eye.x) + (p.z - eye.z) * (p.z - eye.z) < r2) nearPlants.Add(p);
        nearWater.Clear();
        foreach (var w in WaterBody.All)
        {
            if (w == null || !w.isActiveAndEnabled) continue;
            Vector3 c = w.transform.position;
            if ((c.x - eye.x) * (c.x - eye.x) + (c.z - eye.z) * (c.z - eye.z) < r2 * 1.5f) nearWater.Add(w);
        }
    }

    float Ground(Vector3 p) => terrain != null ? terrain.SampleHeight(p) + terrain.GetPosition().y : p.y;

    static float PondRadius(WaterBody w)
    {
        Vector3 s = w.transform.lossyScale;
        return Mathf.Max(w.width * Mathf.Abs(s.x), w.length * Mathf.Abs(s.z)) * 0.5f;
    }

    bool OverSea(Vector3 p, float ground)
    {
        var ocean = OceanSurface.Instance;
        return ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p) && ground < ocean.SeaLevel + 0.4f;
    }

    // Find a home for a firefly near the camera: a few random tries, kept with the chance the spot suits it
    // How much fireflies like this spot (0..1). Like real tropical fireflies: damp, sheltered places by water.
    //   by fresh water (ponds, streams)                         1.0  - the best
    //   the shoreline's plant edge: land just above the sea
    //   that isn't beach sand (the bushes and trees behind it)  0.75
    //   around bushes, ferns, plants                            0.45
    //   grassy ground                                           up to 0.3
    //   anything else (open ground, the forest floor)           0.02  - the odd lone one
    //   open beach sand                                         almost never
    float Habitat(Vector3 p, float ground)
    {
        float s = 0.02f;
        foreach (var w in nearWater)
        {
            Vector3 c = w.transform.position;
            float d = new Vector2(p.x - c.x, p.z - c.z).magnitude - PondRadius(w);
            if (d < 6f) s = Mathf.Max(s, 1f - Mathf.Max(d, 0f) / 6f * 0.4f);
        }
        float sand = SandWind.SandAt(p);
        var ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled && ocean.HasShoreMap && ocean.ContainsXZ(p))
        {
            float depth = ocean.GetSeabedDepth(p);                   // negative on land: how high above the sea
            if (depth < -0.3f && depth > -5f) s = Mathf.Max(s, 0.75f * (1f - sand));
        }
        foreach (var plant in nearPlants)
            if ((plant.x - p.x) * (plant.x - p.x) + (plant.z - p.z) * (plant.z - p.z) < 16f) { s = Mathf.Max(s, 0.45f); break; }
        s = Mathf.Max(s, GrassAt(p) * 0.3f);
        s *= 1f - 0.95f * sand;                                       // the open beach: they don't hang out on bare sand
        if (Preview) s = Mathf.Max(s, 0.5f);
        return s;
    }

    bool PickFlyHome(Vector3 eye, out Vector3 home, out float minY, out float maxY, out int leader, out float habitat)
    {
        home = default; minY = maxY = 0f;
        leader = -1;
        habitat = 0f;
        for (int t = 0; t < 5; t++)
        {
            Vector3 p;
            int near = -1;
            float pick = Random.value;
            // Fireflies gather: most new ones join a firefly that's already out (if its spot is good, the cluster grows)
            if (pick < 0.45f && alive > 0)
            {
                int j = Random.Range(0, FlyCount);
                if (!flies[j].alive) continue;
                Vector2 o = Random.insideUnitCircle * 3.5f;
                p = new Vector3(flies[j].home.x + o.x, 0f, flies[j].home.z + o.y);
                near = j;
            }
            else if (pick < 0.65f && nearWater.Count > 0)
            {
                WaterBody w = nearWater[Random.Range(0, nearWater.Count)];
                Vector2 o = Random.insideUnitCircle * (PondRadius(w) + 4f);
                p = w.transform.position + new Vector3(o.x, 0f, o.y);
            }
            else if (pick < 0.75f && nearPlants.Count > 0)
            {
                Vector3 plant = nearPlants[Random.Range(0, nearPlants.Count)];
                Vector2 o = Random.insideUnitCircle * 3f;
                p = new Vector3(plant.x + o.x, 0f, plant.z + o.y);
            }
            else
            {
                Vector2 o = Random.insideUnitCircle * Range;
                p = new Vector3(eye.x + o.x, 0f, eye.z + o.y);
            }
            if ((p.x - eye.x) * (p.x - eye.x) + (p.z - eye.z) * (p.z - eye.z) > Range * Range) continue;
            float g = Ground(p);
            float score = Habitat(p, g);
            if (Random.value > score) continue;
            // Each patch holds only as many as it can feed: lots by the water, a few in the grass, one or two elsewhere
            int crowd = 0, cap = 1 + Mathf.RoundToInt(score * 14f);
            for (int j = 0; j < FlyCount && crowd < cap; j++)
                if (flies[j].alive && (flies[j].home.x - p.x) * (flies[j].home.x - p.x) + (flies[j].home.z - p.z) * (flies[j].home.z - p.z) < 36f) crowd++;
            if (crowd >= cap) continue;
            WaterBody pond = WaterBody.FindAt(new Vector3(p.x, g + 0.05f, p.z), 2f);
            if (pond != null) g = Mathf.Max(g, pond.SurfaceHeight);
            if (OverSea(p, g)) continue;
            leader = near;
            habitat = score;
            minY = g + 0.2f;
            maxY = g + Random.Range(1.2f, 3f);
            p.y = Random.Range(minY + 0.2f, Mathf.Lerp(minY, maxY, 0.6f));
            home = p;
            return true;
        }
        return false;
    }

    bool PickBugHome(Vector3 eye, out Vector3 home, out float minY, out float maxY)
    {
        home = default; minY = maxY = 0f;
        if (nearWater.Count == 0) return false;
        WaterBody w = nearWater[Random.Range(0, nearWater.Count)];
        Vector2 o = Random.insideUnitCircle * (PondRadius(w) + 1f);
        Vector3 p = w.transform.position + new Vector3(o.x, 0f, o.y);
        if ((p.x - eye.x) * (p.x - eye.x) + (p.z - eye.z) * (p.z - eye.z) > Range * Range) return false;
        float s = Mathf.Max(Ground(p), w.SurfaceHeight);
        minY = s + 0.08f;
        maxY = s + 0.9f;
        p.y = Random.Range(minY, maxY);
        home = p;
        return true;
    }

    // ------------------------------------------------------------------ Every frame

    void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;
        float dt = Time.deltaTime;

        if (Time.time >= nextEnv)
        {
            nextEnv = Time.time + 0.5f;
            night = NightClock.Darkness();
            float wet = rain != null ? rain.VisibleIntensity : 0f;
            rainHide = Mathf.Clamp01(wet * 2.5f);
        }
        // Night only, always (the preview too): they only show in the dark
        float dark = ParticleFX.Smooth(0.55f, 0.9f, night);
        float target = !Enabled ? 0f : Preview ? dark : dark * (1f - rainHide);
        fade = Mathf.MoveTowards(fade, target, dt / 6f);            // they come out slowly at dusk
        if (fade <= 0.001f)
        {
            if (seeded) { cores.Clear(); halos.Clear(); bugGlow.Clear(); seeded = false; LightsOff(); }
            return;
        }
        if (Time.time >= nextNear)
        {
            nextNear = Time.time + 3f;
            FindNear(eye);
        }
        if (!seeded)
        {
            for (int i = 0; i < FlyCount; i++) { flies[i].alive = false; flies[i].retry = Random.Range(0f, 1.5f); }
            for (int i = 0; i < BugCount; i++) { bugs[i].alive = false; bugs[i].retry = Random.Range(0f, 1.5f); }
            Fill(cores, coreBuf);
            Fill(halos, haloBuf);
            Fill(bugGlow, bugBuf);
            seeded = true;
        }

        float t = Time.time;
        alive = 0;
        for (int i = 0; i < FlyCount; i++)
        {
            ref Bug b = ref flies[i];
            if (!Keep(ref b, eye, dt, true)) { coreBuf[i].startColor = haloBuf[i].startColor = Color.clear; continue; }
            alive++;
            Pulse(ref b, dt);
            Move(ref b, t, dt, 0.45f, true);
            float g = b.glow * fade;
            Color c = b.color;
            coreBuf[i].position = haloBuf[i].position = b.pos;
            coreBuf[i].startColor = new Color(c.r, c.g, c.b, Mathf.Clamp01(0.08f + g));     // a faint ember even when dark
            haloBuf[i].startColor = new Color(c.r, c.g, c.b, g * 0.35f);
        }
        aliveBugs = 0;
        for (int i = 0; i < BugCount; i++)
        {
            ref Bug b = ref bugs[i];
            if (!Keep(ref b, eye, dt, false)) { bugBuf[i].startColor = Color.clear; continue; }
            aliveBugs++;
            // Glow bugs: steady, slowly breathing
            b.glow = 0.55f + 0.45f * Mathf.Sin(t * (0.6f + b.seed * 0.8f) + b.seed * 30f);
            Move(ref b, t, dt, 0.25f, false);
            bugBuf[i].position = b.pos;
            Color c = b.color;
            bugBuf[i].startColor = new Color(c.r, c.g, c.b, b.glow * b.bright * fade);
        }
        cores.SetParticles(coreBuf, FlyCount);
        halos.SetParticles(haloBuf, FlyCount);
        bugGlow.SetParticles(bugBuf, BugCount);
        UpdateLights(eye);
    }

    float SunNight()
    {
        Light s = RenderSettings.sun;
        if (s == null || !s.isActiveAndEnabled) return 1f;
        return ParticleFX.Smooth(0.05f, -0.1f, -s.transform.forward.y);
    }

    // Find it a home if it has none, and move it somewhere new once you've walked away from it (while it's dark)
    bool Keep(ref Bug b, Vector3 eye, float dt, bool firefly)
    {
        if (b.alive)
        {
            float dx = b.home.x - eye.x, dz = b.home.z - eye.z;
            if (dx * dx + dz * dz < (Range + 8f) * (Range + 8f) || b.glow > 0.05f) return true;
            b.alive = false;
            b.retry = Random.Range(0.2f, 1f);
            return false;
        }
        b.retry -= dt;
        if (b.retry > 0f) return false;
        b.retry = Random.Range(1.5f, 3f);
        int leader = -1;
        float habitat = 0f;
        bool ok = firefly ? PickFlyHome(eye, out Vector3 home, out float minY, out float maxY, out leader, out habitat)
                          : PickBugHome(eye, out home, out minY, out maxY);
        if (!ok) return false;
        b.alive = true;
        b.home = home;
        b.pos = home;
        b.vel = Vector3.zero;
        b.minY = minY;
        b.maxY = maxY;
        b.seed = Random.value;
        b.doubleBlink = firefly && Random.value < 0.25f;
        b.period = b.doubleBlink ? Random.Range(2.5f, 4f) : Random.Range(3f, 6.5f);
        b.flash = b.doubleBlink ? Random.Range(0.18f, 0.28f) : Random.Range(0.6f, 1.2f);
        b.clock = Random.Range(0f, b.period);
        b.bright = firefly ? Random.Range(0.6f, 1f) : Random.Range(0.3f, 0.6f);
        b.color = firefly ? (b.doubleBlink ? FlyAmber : FlyGreen) : BugBlue;
        b.glow = 0f;
        b.leader = -1;
        // By the water (fresh water, the shore) a cluster flashes together, like fireflies in mangroves do
        if (firefly && leader >= 0 && flies[leader].alive && habitat >= 0.6f)
        {
            ref Bug l = ref flies[leader];
            b.leader = l.leader >= 0 ? l.leader : leader;
            b.doubleBlink = l.doubleBlink;
            b.period = l.period;
            b.flash = l.flash;
            b.color = l.color;
            b.clock = Mathf.Repeat(l.clock + Random.Range(0f, 0.6f), b.period);   // starts a little out of step, then falls in
        }
        return true;
    }

    // The flash: swells and fades (or two quick blinks), then dark for the rest of its rhythm
    void Pulse(ref Bug b, float dt)
    {
        b.clock += dt;
        if (b.clock >= b.period)
        {
            b.clock -= b.period;
            if (b.leader < 0)
            {
                b.period *= Random.Range(0.92f, 1.08f);                 // never perfectly regular
                b.period = Mathf.Clamp(b.period, 2f, 8f);
            }
        }
        if (b.leader >= 0)
        {
            ref Bug l = ref flies[b.leader];
            if (!l.alive || (l.home - b.home).sqrMagnitude > 100f) b.leader = -1;   // its leader moved on: its own rhythm again
            else
            {
                // Each flash it sees nudges it into step (how real fireflies sync up)
                b.period = l.period;
                float diff = Mathf.Repeat(l.clock - b.clock + b.period * 0.5f, b.period) - b.period * 0.5f;
                b.clock += diff * Mathf.Min(1f, 0.6f * dt);
            }
        }
        float g = 0f;
        if (b.doubleBlink)
        {
            float gap = b.flash * 1.6f;
            g = Blink(b.clock, b.flash) + Blink(b.clock - gap, b.flash);
        }
        else g = Blink(b.clock, b.flash);
        b.glow = Mathf.Clamp01(g) * b.bright;
    }

    static float Blink(float t, float length)
    {
        if (t < 0f || t > length) return 0f;
        float x = t / length;
        return Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(x, 0.7f)), 1.6f);  // quick to light, slower to fade
    }

    // Slow wandering around home, staying in its height band; fireflies swoop up while flashing
    void Move(ref Bug b, float t, float dt, float speed, bool firefly)
    {
        float s = b.seed * 100f;
        Vector3 wander = new Vector3(Mathf.PerlinNoise(t * 0.35f, s) - 0.5f, (Mathf.PerlinNoise(s, t * 0.3f) - 0.5f) * 0.6f, Mathf.PerlinNoise(s + 7f, t * 0.35f) - 0.5f) * 2f * speed;
        Vector3 toHome = b.home - b.pos;
        toHome.y = 0f;
        float far = toHome.magnitude;
        if (far > 2.5f) wander += toHome / far * (far - 2.5f) * 0.4f;   // never strays far
        if (firefly && b.glow > 0.05f) wander.y += 0.55f * b.glow;      // the J-stroke
        if (b.pos.y < b.minY) wander.y += (b.minY - b.pos.y) * 2f;
        if (b.pos.y > b.maxY) wander.y -= (b.pos.y - b.maxY) * 1.5f;
        b.vel = Vector3.Lerp(b.vel, wander, 1f - Mathf.Exp(-1.5f * dt));
        b.pos += b.vel * dt;
    }

    // The brightest fireflies close to you light up the plants around them
    readonly int[] best = new int[LightCount];
    readonly float[] bestScore = new float[LightCount];

    void UpdateLights(Vector3 eye)
    {
        for (int k = 0; k < LightCount; k++) { best[k] = -1; bestScore[k] = 0f; }
        for (int i = 0; i < FlyCount; i++)
        {
            if (!flies[i].alive || flies[i].glow < 0.2f) continue;
            float d = (flies[i].pos - eye).magnitude;
            if (d > 15f) continue;
            float score = flies[i].glow / (1f + d * 0.3f);
            for (int k = 0; k < LightCount; k++)
            {
                if (score <= bestScore[k]) continue;
                for (int m = LightCount - 1; m > k; m--) { best[m] = best[m - 1]; bestScore[m] = bestScore[m - 1]; }
                best[k] = i; bestScore[k] = score;
                break;
            }
        }
        for (int k = 0; k < LightCount; k++)
        {
            Light l = lights[k];
            if (best[k] < 0) { l.enabled = false; continue; }
            ref Bug b = ref flies[best[k]];
            l.enabled = true;
            l.transform.position = b.pos;
            l.color = b.color;
            l.intensity = b.glow * fade * 0.9f;
            l.range = 2.6f;
        }
    }

    void LightsOff() { foreach (var l in lights) if (l != null) l.enabled = false; }

    void Fill(ParticleSystem ps, ParticleSystem.Particle[] buf)
    {
        for (int i = 0; i < buf.Length; i++)
        {
            buf[i].position = Vector3.zero;
            buf[i].velocity = Vector3.zero;
            buf[i].startLifetime = buf[i].remainingLifetime = 100000f;
            buf[i].startColor = Color.clear;
            buf[i].randomSeed = (uint)Random.Range(0, int.MaxValue);
            buf[i].rotation = Random.value * 360f;
        }
        for (int i = 0; i < buf.Length; i++)
            buf[i].startSize = ps == cores ? Random.Range(0.05f, 0.08f) : ps == halos ? Random.Range(0.45f, 0.75f) : Random.Range(0.03f, 0.05f);
        ps.SetParticles(buf, buf.Length);
        if (!ps.isPlaying) ps.Play();
    }

    // ------------------------------------------------------------------ Particle systems

    void Build()
    {
        var coreMat = ParticleFX.GetMaterial("FX Firefly Core", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(coreMat, 2.2f);                             // a hot little point of light
        ParticleFX.SetCameraFade(coreMat, 0.1f, 0.35f);
        cores = ParticleFX.NewSystem("Firefly Glow", transform, coreMat, FlyCount);

        var haloMat = ParticleFX.GetMaterial("FX Firefly Halo", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(haloMat, 1f);
        ParticleFX.SetCameraFade(haloMat, 0.3f, 0.8f);
        halos = ParticleFX.NewSystem("Firefly Halo", transform, haloMat, FlyCount);

        var bugMat = ParticleFX.GetMaterial("FX Glow Bugs", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(bugMat, 1.6f);
        ParticleFX.SetCameraFade(bugMat, 0.1f, 0.35f);
        bugGlow = ParticleFX.NewSystem("Glow Bugs", transform, bugMat, BugCount);

        for (int k = 0; k < LightCount; k++)
        {
            var go = new GameObject("Firefly Light " + k);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            l.enabled = false;
            lights[k] = l;
        }
    }
}
