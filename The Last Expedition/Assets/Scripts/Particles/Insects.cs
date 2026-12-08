using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Day insects.
///
/// Butterflies (by day, calm and dry weather)
///   Live where there's something to feed on: flowers most of all (anything named flower, blossom, hibiscus, orchid,
///   bloom, lily, plumeria, frangipani, bougainvillea..., terrain detail flowers too), then bushes and plants, the
///   damp edges of ponds (they drink there), and a few over grass. Almost none on open sand, none over the sea.
///   Each one flutters in a jerky, bobbing line with quick wing beats and short glides, lands on a flower or a leaf,
///   rests with its wings slowly opening and closing, then flits to the next one. Now and then two chase each other
///   in a spiral. They take off if you walk right up to them. Colours: orange, electric blue, yellow, white, green.
///   Rain, storms and sand gusts send them into hiding; they come back after.
///
/// Gnat swarms (day, strongest around sunrise and sunset)
///   Small clouds of tiny midges dancing in a column over fresh water and its banks, and a few in the shade of plants.
///   Stand still near one and it comes to buzz round your head for a while. They glint when the sun is behind them.
///   Not at night, not in rain or wind.
///
/// Flowers and plants are found by themselves (PlantSpots): Ravindu's rose bushes, strelitzia and othonna count as
/// flowers; his Rhapis bushes, banana and bamboo as plants; plus anything named like a flower or plant. Nothing to set up.
/// Preview: Tools > Particles > Toggle Insects Preview (anywhere, any weather; butterflies still need daylight).
/// Status: Tools > Particles > Insects Status.
/// </summary>
public class Insects : MonoBehaviour
{
    public static bool Enabled = true;
    /// <summary>Anywhere and in any weather (ignores where they live). Still by day.</summary>
    public static bool Preview;

    const int FlyCount = 24;           // butterflies around you at most
    const float Range = 35f;
    const int SwarmCount = 6;
    const int GnatsPerSwarm = 40;
    const float SwarmRange = 40f;
    const int Ground = ~(1 << 2 | 1 << 4);

    static Insects instance;
    static bool hooked;

    static readonly string[] FlowerWords = { "flower", "blossom", "hibiscus", "orchid", "bloom", "lily", "plumeria", "frangipani",
                                             "bougainvillea", "daisy", "rose", "tulip", "lotus", "heliconia", "petal", "poppy", "lantana" };
    static readonly Color[] WingColours =
    {
        new Color(1f, 0.55f, 0.1f), new Color(1f, 0.55f, 0.1f),       // orange (common)
        new Color(0.15f, 0.45f, 1f),                                   // electric blue
        new Color(1f, 0.88f, 0.2f), new Color(1f, 0.88f, 0.2f),       // yellow
        new Color(0.95f, 0.95f, 0.9f),                                 // white
        new Color(0.55f, 0.95f, 0.45f),                                // green
    };

    // ------------------------------------------------------------------ Butterflies

    enum State { Flying, Resting, Chasing }

    struct Fly
    {
        public bool alive;
        public State state;
        public Vector3 home, pos, vel, target;
        public bool targetIsPerch;
        public float timer, flap, flapRate, jitterTimer;
        public Vector3 jitter;
        public float heading, size;
        public Color colour;
        public int chase;              // the butterfly it's chasing
        public float retry, hide;      // hide: 0..1, flying off to hide (bad weather / leaving)
    }

    readonly Fly[] flies = new Fly[FlyCount];
    ParticleSystem wings;
    ParticleSystem.Particle[] flyBuf = new ParticleSystem.Particle[FlyCount];
    int aliveFlies;

    // ------------------------------------------------------------------ Gnats

    struct Swarm
    {
        public bool alive;
        public Vector3 home, centre;
        public float height, radius, timer, retry, buzz;   // buzz: time spent round the player's head
        public Vector3[] offset;
        public float[] phase;
    }

    readonly Swarm[] swarms = new Swarm[SwarmCount];
    ParticleSystem gnats;
    readonly ParticleSystem.Particle[] gnatBuf = new ParticleSystem.Particle[SwarmCount * GnatsPerSwarm];
    int aliveSwarms;

    // ------------------------------------------------------------------ Where they live

    Terrain terrain;
    float[] grassMap, flowerMap;
    int mapW, mapH;
    readonly List<Vector3> flowerSpots = new List<Vector3>(), plantSpots = new List<Vector3>();
    readonly List<Vector3> nearFlowers = new List<Vector3>(), nearPlants = new List<Vector3>();
    readonly List<WaterBody> nearWater = new List<WaterBody>();
    float nextNear, nextEnv;

    RainController rain;
    float day, dusk, weatherHide, flyFade, gnatFade;
    string blocked = "";

    // ------------------------------------------------------------------ Setup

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
        var go = new GameObject("Insects");
        instance = go.AddComponent<Insects>();
        instance.Build();
        instance.FindScene();
    }

    /// <summary>For the status menu.</summary>
    public static string Status()
    {
        if (instance == null) return "not running";
        var i = instance;
        return "daylight " + Mathf.RoundToInt(i.day * 100f) + "%, sunrise/sunset " + Mathf.RoundToInt(i.dusk * 100f) + "%"
             + (i.blocked.Length > 0 ? ", hiding from " + i.blocked : "") + (Preview ? " (PREVIEW: anywhere, any weather)" : "")
             + "\n  butterflies out " + i.aliveFlies + "/" + FlyCount + " (showing " + Mathf.RoundToInt(i.flyFade * 100f) + "%)"
             + ", gnat swarms " + i.aliveSwarms + "/" + SwarmCount + " (showing " + Mathf.RoundToInt(i.gnatFade * 100f) + "%)"
             + "\n  near you: " + i.nearFlowers.Count + " flowers, " + i.nearPlants.Count + " plants, " + i.nearWater.Count + " ponds"
             + "; in the whole scene: " + i.flowerSpots.Count + " flowers" + (i.flowerMap != null ? " + terrain flowers" : "") + ", " + i.plantSpots.Count + " plants";
    }

    void Build()
    {
        // Butterflies: a little two-winged mesh in 4 wing positions, picked per particle as it flaps
        var tex = WingTexture();
        Material m = ParticleFX.GetMaterial("FX Butterfly", tex, 0f);
        ParticleFX.MakeCutout(m, 0.5f);
        m.SetFloat("_Cull", 0f);                                         // both sides of the wings
        wings = ParticleFX.NewSystem("Butterflies", transform, m, FlyCount);
        var main = wings.main;
        main.startRotation3D = true;
        main.startSize3D = false;
        var r = wings.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.alignment = ParticleSystemRenderSpace.World;
        r.SetMeshes(new[] { WingMesh(8f), WingMesh(35f), WingMesh(62f), WingMesh(88f) }, 4);
        wings.Play();

        Material g = ParticleFX.GetMaterial("FX Gnat", ParticleFX.GlowTexture(), 0f);
        gnats = ParticleFX.NewSystem("Gnat Swarms", transform, g, SwarmCount * GnatsPerSwarm);
        gnats.Play();

        for (int s = 0; s < SwarmCount; s++)
        {
            swarms[s].offset = new Vector3[GnatsPerSwarm];
            swarms[s].phase = new float[GnatsPerSwarm];
        }
    }

    void FindScene()
    {
        rain = FindFirstObjectByType<RainController>();
        terrain = Terrain.activeTerrain;
        ReadDetails();
        flowerSpots.Clear();
        plantSpots.Clear();
        foreach (var rd in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (rd is ParticleSystemRenderer || !rd.gameObject.activeInHierarchy) continue;
            if (PlantSpots.Owns(rd.transform)) continue;   // Ravindu's plants: added once each, below
            string n = rd.name, pn = rd.transform.parent != null ? rd.transform.parent.name : "";
            Bounds b = rd.bounds;
            Vector3 top = new Vector3(b.center.x, b.max.y, b.center.z);
            if (IsFlower(n) || IsFlower(pn)) flowerSpots.Add(top);
            else if (PlantCutFX.KindOf(n) != null || PlantCutFX.KindOf(pn) != null) plantSpots.Add(top);
        }
        // Ravindu's bushes, rose bushes, strelitzia, othonna, banana and bamboo (found by their scripts)
        PlantSpots.Find(flowerSpots, plantSpots, true);
        nextNear = 0f;
    }

    static bool IsFlower(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        string n = name.ToLowerInvariant();
        foreach (var w in FlowerWords) if (n.Contains(w)) return true;
        return false;
    }

    // Terrain grass and terrain flowers (detail layers named like flowers), coarse maps 0..1
    void ReadDetails()
    {
        grassMap = flowerMap = null;
        if (terrain == null || terrain.terrainData == null) return;
        TerrainData data = terrain.terrainData;
        var protos = data.detailPrototypes;
        if (protos == null || protos.Length == 0 || data.detailWidth <= 0) return;
        int dw = data.detailWidth, dh = data.detailHeight;
        mapW = Mathf.Min(256, dw);
        mapH = Mathf.Min(256, dh);
        for (int l = 0; l < protos.Length; l++)
        {
            string name = protos[l].prototype != null ? protos[l].prototype.name : protos[l].prototypeTexture != null ? protos[l].prototypeTexture.name : "";
            bool flower = IsFlower(name);
            float[] map = flower ? (flowerMap ??= new float[mapW * mapH]) : (grassMap ??= new float[mapW * mapH]);
            int[,] d = data.GetDetailLayer(0, 0, dw, dh, l);
            for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
                if (d[y, x] > 0) map[(y * mapH / dh) * mapW + x * mapW / dw] += d[y, x];
        }
        float per = (float)(dw * dh) / (mapW * mapH);
        if (grassMap != null) for (int i = 0; i < grassMap.Length; i++) grassMap[i] = Mathf.Clamp01(grassMap[i] / (per * 3f));
        if (flowerMap != null) for (int i = 0; i < flowerMap.Length; i++) flowerMap[i] = Mathf.Clamp01(flowerMap[i] / per);
    }

    float MapAt(float[] map, Vector3 p)
    {
        if (map == null || terrain == null) return 0f;
        Vector3 local = p - terrain.GetPosition();
        Vector3 size = terrain.terrainData.size;
        float u = local.x / size.x, v = local.z / size.z;
        if (u < 0f || v < 0f || u >= 1f || v >= 1f) return 0f;
        return map[Mathf.FloorToInt(v * mapH) * mapW + Mathf.FloorToInt(u * mapW)];
    }

    void FindNear(Vector3 eye)
    {
        float r2 = (Range + 10f) * (Range + 10f);
        nearFlowers.Clear();
        foreach (var p in flowerSpots) if (Flat2(p, eye) < r2) nearFlowers.Add(p);
        nearPlants.Clear();
        foreach (var p in plantSpots) if (Flat2(p, eye) < r2) nearPlants.Add(p);
        nearWater.Clear();
        foreach (var w in WaterBody.All)
            if (w != null && w.isActiveAndEnabled && Flat2(w.transform.position, eye) < r2 * 1.5f) nearWater.Add(w);
    }

    static float Flat2(Vector3 a, Vector3 b) => (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);

    float GroundY(Vector3 p) => terrain != null ? terrain.SampleHeight(p) + terrain.GetPosition().y : p.y;

    // What's really under this spot (a rock, a plant, a roof), for landing
    float SurfaceY(Vector3 p)
    {
        float g = GroundY(p);
        if (Physics.Raycast(new Vector3(p.x, g + 6f, p.z), Vector3.down, out RaycastHit hit, 8f, Ground, QueryTriggerInteraction.Ignore))
            g = Mathf.Max(g, hit.point.y);
        return g;
    }

    static float PondRadius(WaterBody w)
    {
        Vector3 s = w.transform.lossyScale;
        return Mathf.Max(w.width * Mathf.Abs(s.x), w.length * Mathf.Abs(s.z)) * 0.5f;
    }

    bool OverSea(Vector3 p)
    {
        var ocean = OceanSurface.Instance;
        return ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p) && GroundY(p) < ocean.SeaLevel + 0.3f;
    }

    // How much butterflies like this spot (0..1): flowers 1, bushes/plants 0.4, pond edges 0.5 (they drink at damp
    // mud), grass up to 0.25, anything else 0.03; open sand almost never.
    float FlyHabitat(Vector3 p)
    {
        float s = 0.03f;
        foreach (var f in nearFlowers) if (Flat2(f, p) < 25f) { s = 1f; break; }
        s = Mathf.Max(s, MapAt(flowerMap, p));
        if (s < 0.4f) foreach (var pl in nearPlants) if (Flat2(pl, p) < 16f) { s = 0.4f; break; }
        foreach (var w in nearWater)
        {
            float d = Mathf.Sqrt(Flat2(w.transform.position, p)) - PondRadius(w);
            if (d > -0.5f && d < 4f) s = Mathf.Max(s, 0.5f);
        }
        s = Mathf.Max(s, MapAt(grassMap, p) * 0.25f);
        s *= 1f - 0.9f * SandWind.SandAt(p);
        if (Preview) s = Mathf.Max(s, 0.6f);
        return s;
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (Time.time >= nextEnv)
        {
            nextEnv = Time.time + 0.5f;
            Environment();
        }
        if (Time.time >= nextNear)
        {
            nextNear = Time.time + 2f;
            FindNear(eye);
        }

        float flyTarget = !Enabled ? 0f : day * (Preview ? 1f : 1f - weatherHide);
        flyFade = Mathf.MoveTowards(flyFade, flyTarget, dt / 4f);
        float gnatTarget = !Enabled ? 0f : (Preview ? Mathf.Max(day, dusk) : Mathf.Max(day * 0.45f, dusk) * (1f - weatherHide));
        gnatFade = Mathf.MoveTowards(gnatFade, gnatTarget, dt / 4f);

        Vector3 player = PlayerHead(cam);
        UpdateFlies(eye, player, dt);
        UpdateSwarms(eye, player, dt);
    }

    void Environment()
    {
        float dark = NightClock.Darkness();
        float bright = ParticleFX.SceneBrightness();
        Light sun = RenderSettings.sun;
        float sunUp = sun != null ? -sun.transform.forward.y : 0f;
        day = (1f - dark) * ParticleFX.Smooth(0.3f, 0.5f, bright);
        dusk = (1f - dark) * (1f - ParticleFX.Smooth(0.15f, 0.45f, sunUp));      // low sun: morning and evening
        blocked = "";
        float hide = 0f;
        if (rain != null && rain.VisibleIntensity > 0.05f) { hide = 1f; blocked = "rain"; }
        var d = WeatherDirector.Instance;
        if (d != null && d.CurrentStorm != WeatherDirector.Storm.None) { hide = 1f; blocked = "a storm"; }
        if (SandWind.IsBlowing) { hide = Mathf.Max(hide, SandWind.Strength); blocked = blocked.Length > 0 ? blocked : "the wind"; }
        weatherHide = hide;
    }

    static Vector3 PlayerHead(Camera cam) => cam.transform.position - Vector3.up * 0.1f;

    // ------------------------------------------------------------------ Butterflies

    void UpdateFlies(Vector3 eye, Vector3 player, float dt)
    {
        aliveFlies = 0;
        float light = ParticleFX.SceneBrightness();
        int n = 0;
        for (int i = 0; i < FlyCount; i++)
        {
            ref Fly f = ref flies[i];
            if (!f.alive)
            {
                if (flyFade < 0.05f) continue;
                f.retry -= dt;
                if (f.retry > 0f) continue;
                f.retry = Random.Range(1f, 3f);
                // Fewer out when it's only just day / the weather is clearing
                if (i >= Mathf.CeilToInt(FlyCount * flyFade)) continue;
                if (!Spawn(ref f, eye)) continue;
            }
            // Leave: walked away, or it's night / bad weather (fly up and away, then gone)
            bool leaving = Flat2(f.pos, eye) > (Range + 10f) * (Range + 10f) || flyFade < 0.5f && Random.value < dt * 0.5f;
            if (leaving && f.hide <= 0f) f.hide = 0.001f;
            if (f.hide > 0f)
            {
                f.hide += dt / 3f;
                f.state = State.Flying;
                f.target = f.pos + new Vector3(f.vel.x, 3f, f.vel.z);
                if (f.hide >= 1f) { f.alive = false; f.retry = Random.Range(2f, 5f); continue; }
            }
            aliveFlies++;
            Move(ref f, i, player, dt);

            // Wing beat: fast while flying (with glides), slow open/close at rest
            int mesh;
            if (f.state == State.Resting)
            {
                f.flap += dt * 0.7f;
                mesh = 1 + Mathf.RoundToInt((Mathf.Sin(f.flap * Mathf.PI * 2f) * 0.5f + 0.5f) * 2f);   // 1..3
            }
            else
            {
                f.flap += dt * f.flapRate;
                bool glide = Mathf.Sin(Time.time * 1.3f + i * 2.1f) > 0.75f;
                float c = Mathf.Abs(Mathf.Sin(f.flap * Mathf.PI));
                mesh = glide ? 1 : Mathf.Clamp(Mathf.RoundToInt(c * 3f), 0, 3);
            }

            Vector3 flatVel = new Vector3(f.vel.x, 0f, f.vel.z);
            if (f.state != State.Resting && flatVel.sqrMagnitude > 0.01f)
                f.heading = Mathf.LerpAngle(f.heading, Mathf.Atan2(flatVel.x, flatVel.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-dt * 6f));
            float pitch = f.state == State.Resting ? 0f : Mathf.Clamp(-f.vel.y * 20f, -30f, 30f);
            float alpha = 1f - f.hide;

            var p = new ParticleSystem.Particle
            {
                position = f.pos,
                rotation3D = new Vector3(pitch, f.heading, 0f),
                startSize = f.size * Mathf.Lerp(0.6f, 1f, alpha),
                startColor = ParticleFX.Lit(f.colour, light),
                remainingLifetime = 10f,
                startLifetime = 20f,
                randomSeed = (uint)(i + 1),
            };
            p.SetMeshIndex(mesh);
            flyBuf[n++] = p;
        }
        wings.SetParticles(flyBuf, n);
    }

    bool Spawn(ref Fly f, Vector3 eye)
    {
        for (int t = 0; t < 6; t++)
        {
            Vector3 p;
            float pick = Random.value;
            if (pick < 0.5f && nearFlowers.Count > 0) p = nearFlowers[Random.Range(0, nearFlowers.Count)] + Offset(3f);
            else if (pick < 0.7f && nearPlants.Count > 0) p = nearPlants[Random.Range(0, nearPlants.Count)] + Offset(3f);
            else if (pick < 0.8f && nearWater.Count > 0)
            {
                WaterBody w = nearWater[Random.Range(0, nearWater.Count)];
                Vector2 o = Random.insideUnitCircle.normalized * (PondRadius(w) + Random.Range(0f, 2f));
                p = w.transform.position + new Vector3(o.x, 0f, o.y);
            }
            else p = eye + Offset(Range);
            if (Flat2(p, eye) > Range * Range || Flat2(p, eye) < 16f) continue;   // not popping up right in your face
            if (OverSea(p)) continue;
            if (Random.value > FlyHabitat(p)) continue;
            p.y = SurfaceY(p) + Random.Range(0.6f, 2f);
            f = new Fly
            {
                alive = true, state = State.Flying, home = p, pos = p, target = p,
                flapRate = Random.Range(8f, 12f), heading = Random.Range(0f, 360f),
                size = Random.Range(0.045f, 0.08f),              // half the wingspan: 9 - 16 cm across
                colour = WingColours[Random.Range(0, WingColours.Length)], chase = -1,
            };
            NewTarget(ref f);
            return true;
        }
        return false;
    }

    static Vector3 Offset(float r)
    {
        Vector2 o = Random.insideUnitCircle * r;
        return new Vector3(o.x, 0f, o.y);
    }

    // Somewhere to go next: a flower / plant / spot of grass to land on, near home
    void NewTarget(ref Fly f)
    {
        f.targetIsPerch = false;
        for (int t = 0; t < 4; t++)
        {
            Vector3 p = f.home + Offset(6f);
            float best = -1f;
            // Prefer the flowers and plants nearby
            foreach (var fl in nearFlowers) if (Flat2(fl, f.pos) < 64f && Random.value < 0.3f) { p = fl + Offset(0.3f); best = 1f; break; }
            if (best < 0f) foreach (var pl in nearPlants) if (Flat2(pl, f.pos) < 64f && Random.value < 0.2f) { p = pl + Offset(0.4f); best = 0.4f; break; }
            if (OverSea(p)) continue;
            bool perch = Random.value < (best > 0f ? 0.8f : 0.35f) && FlyHabitat(p) > 0.1f;
            float surface = SurfaceY(p);
            p.y = perch ? surface + 0.03f : surface + Random.Range(0.5f, 2.2f);
            f.target = p;
            f.targetIsPerch = perch;
            return;
        }
        f.target = f.home + Vector3.up * 0.5f;
    }

    void Move(ref Fly f, int index, Vector3 player, float dt)
    {
        switch (f.state)
        {
            case State.Resting:
            {
                f.vel = Vector3.zero;
                f.timer -= dt;
                bool startled = (f.pos - player).sqrMagnitude < 1.6f * 1.6f;
                if (f.timer <= 0f || startled || flyFade < 0.5f)
                {
                    f.state = State.Flying;
                    f.vel = (startled ? (f.pos - player).normalized * 1.5f : Vector3.zero) + Vector3.up * 1.2f;
                    if (startled) f.home = f.pos + new Vector3(f.pos.x - player.x, 0f, f.pos.z - player.z).normalized * 4f;
                    NewTarget(ref f);
                }
                return;
            }
            case State.Chasing:
            {
                f.timer -= dt;
                ref Fly o = ref flies[f.chase];
                if (f.timer <= 0f || !o.alive) { f.state = State.Flying; f.chase = -1; NewTarget(ref f); break; }
                // Spiral round the other one, both climbing a little
                float a = Time.time * 5f + index;
                f.target = o.pos + new Vector3(Mathf.Cos(a) * 0.35f, 0.15f, Mathf.Sin(a) * 0.35f);
                break;
            }
        }

        // Flutter: steer to the target with a jerky zig-zag and a bob in time with the wing beats
        f.jitterTimer -= dt;
        if (f.jitterTimer <= 0f)
        {
            f.jitterTimer = Random.Range(0.15f, 0.45f);
            f.jitter = Random.insideUnitSphere * 1.4f;
        }
        Vector3 to = f.target - f.pos;
        float dist = to.magnitude;
        float speed = f.state == State.Chasing ? 2.4f : Mathf.Lerp(0.4f, 1.6f, Mathf.Clamp01(dist / 2f));
        Vector3 want = (dist > 0.001f ? to / dist : Vector3.zero) * speed + f.jitter * Mathf.Clamp01(dist / 0.8f)
                     + Vector3.up * Mathf.Sin(f.flap * Mathf.PI * 2f) * 0.5f;
        f.vel = Vector3.Lerp(f.vel, want, 1f - Mathf.Exp(-dt * 5f));
        Vector3 next = f.pos + f.vel * dt;
        // Never into the ground
        float floor = GroundY(next) + 0.05f;
        if (next.y < floor) { next.y = floor; f.vel.y = Mathf.Abs(f.vel.y); }
        f.pos = next;

        if (f.state == State.Flying && dist < 0.15f)
        {
            if (f.targetIsPerch && f.hide <= 0f)
            {
                f.state = State.Resting;
                f.pos = f.target;
                f.timer = Random.Range(2f, 7f);
            }
            else NewTarget(ref f);
        }
        // Now and then two meet and chase each other
        if (f.state == State.Flying && f.hide <= 0f && Random.value < dt * 0.08f)
        {
            int j = Random.Range(0, FlyCount);
            if (j != index && flies[j].alive && flies[j].state != State.Resting && (flies[j].pos - f.pos).sqrMagnitude < 9f)
            {
                f.state = State.Chasing;
                f.chase = j;
                f.timer = Random.Range(2.5f, 5f);
            }
        }
    }

    // ------------------------------------------------------------------ Gnats

    void UpdateSwarms(Vector3 eye, Vector3 player, float dt)
    {
        aliveSwarms = 0;
        Light sun = RenderSettings.sun;
        Vector3 toSun = sun != null ? -sun.transform.forward : Vector3.up;
        Vector3 look = Camera.main.transform.forward;
        float light = ParticleFX.SceneBrightness();
        int n = 0;
        for (int s = 0; s < SwarmCount; s++)
        {
            ref Swarm w = ref swarms[s];
            if (!w.alive)
            {
                if (gnatFade < 0.05f) continue;
                w.retry -= dt;
                if (w.retry > 0f) continue;
                w.retry = Random.Range(2f, 4f);
                if (s >= Mathf.CeilToInt(SwarmCount * gnatFade)) continue;
                if (!SpawnSwarm(ref w, eye)) continue;
            }
            if (Flat2(w.home, eye) > (SwarmRange + 10f) * (SwarmRange + 10f) || gnatFade < 0.05f) { w.alive = false; continue; }
            aliveSwarms++;

            // Stand still near it and it comes to bother you, then loses interest and goes back
            Vector3 want = w.home + Vector3.up * w.height;
            float toPlayer = (player - w.centre).magnitude;
            if (toPlayer < 5f && w.buzz < 12f) { w.buzz += dt; want = player + Vector3.up * 0.25f; }
            else if (toPlayer > 8f) w.buzz = Mathf.Max(0f, w.buzz - dt * 0.5f);
            w.centre = Vector3.MoveTowards(w.centre, want, dt * 0.9f);

            float strength = gnatFade;
            w.timer += dt;
            for (int g = 0; g < GnatsPerSwarm; g++)
            {
                if (g >= Mathf.CeilToInt(GnatsPerSwarm * strength)) break;
                // Each one darts about its own spot in the cloud, fast and jerky (the "dance")
                float ph = w.phase[g], t = w.timer * (2.5f + ph);
                Vector3 o = w.offset[g];
                Vector3 dance = new Vector3(Mathf.Sin(t * 3.1f + ph * 7f), Mathf.Sin(t * 4.3f + ph * 3f) * 1.6f, Mathf.Cos(t * 2.7f + ph * 5f)) * 0.25f;
                Vector3 pos = w.centre + Vector3.Scale(o, new Vector3(w.radius, w.radius * 1.4f, w.radius)) + dance;
                // Glint when you look towards the sun through them
                Vector3 view = (pos - eye).normalized;
                float back = ParticleFX.Smooth(0.6f, 0.95f, Vector3.Dot(view, toSun));
                Color c = Color.Lerp(new Color(0.08f, 0.08f, 0.07f, 0.9f), new Color(1f, 0.95f, 0.8f, 1f), back);
                if (back < 0.5f) c = ParticleFX.Lit(c, Mathf.Max(light, 0.6f));
                gnatBuf[n++] = new ParticleSystem.Particle
                {
                    position = pos,
                    startSize = 0.016f + back * 0.01f,
                    startColor = c,
                    remainingLifetime = 10f,
                    startLifetime = 20f,
                };
            }
        }
        gnats.SetParticles(gnatBuf, n);
    }

    bool SpawnSwarm(ref Swarm w, Vector3 eye)
    {
        for (int t = 0; t < 5; t++)
        {
            Vector3 p;
            float pick = Random.value;
            if (pick < 0.7f && nearWater.Count > 0)
            {
                // Over the water and its banks
                WaterBody b = nearWater[Random.Range(0, nearWater.Count)];
                Vector2 o = Random.insideUnitCircle * (PondRadius(b) + 3f);
                p = b.transform.position + new Vector3(o.x, 0f, o.y);
            }
            else if (pick < 0.85f && nearPlants.Count > 0) p = nearPlants[Random.Range(0, nearPlants.Count)] + Offset(2f);
            else if (Preview) p = eye + Offset(15f);
            else continue;
            if (Flat2(p, eye) > SwarmRange * SwarmRange || OverSea(p)) continue;
            bool clash = false;
            for (int s = 0; s < SwarmCount; s++) if (swarms[s].alive && Flat2(swarms[s].home, p) < 36f) clash = true;
            if (clash) continue;
            WaterBody pond = WaterBody.FindAt(new Vector3(p.x, GroundY(p) + 0.05f, p.z), 3f);
            float baseY = Mathf.Max(SurfaceY(p), pond != null ? pond.SurfaceHeight : float.MinValue);
            p.y = baseY;
            w.alive = true;
            w.home = p;
            w.height = Random.Range(1f, 2.2f);
            w.centre = p + Vector3.up * w.height;
            w.radius = Random.Range(0.35f, 0.7f);
            w.buzz = 0f;
            w.timer = Random.Range(0f, 10f);
            for (int g = 0; g < GnatsPerSwarm; g++)
            {
                w.offset[g] = Random.insideUnitSphere;
                w.phase[g] = Random.value;
            }
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ Mesh and texture

    // Two wings hinged on the body (along Z, 1 unit long), each 1 unit out, raised by this angle.
    static Mesh WingMesh(float raise)
    {
        float a = raise * Mathf.Deg2Rad;
        float c = Mathf.Cos(a), s = Mathf.Sin(a);
        var m = new Mesh { name = "Butterfly " + raise };
        m.vertices = new[]
        {
            new Vector3(0f, 0f, -0.5f), new Vector3(0f, 0f, 0.5f),        // body back, front
            new Vector3(-c, s, -0.5f), new Vector3(-c, s, 0.5f),          // left wing tip back, front
            new Vector3(c, s, -0.5f), new Vector3(c, s, 0.5f),            // right
        };
        m.uv = new[] { new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(1f, 1f) };
        m.triangles = new[] { 0, 2, 3, 0, 3, 1, 0, 1, 5, 0, 5, 4 };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // A butterfly seen from above: forewings and hindwings, white (the particle colour tints them) with a dark
    // border, pale spots in the border, dark veins and a dark body. u across the wings (0.5 = body), v tail..head.
    static Texture2D WingTexture()
    {
        const int W = 128, H = 128;
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
            float wx = Mathf.Abs(u - 0.5f) * 2f;     // 0 at the body, 1 at the wing tip
            // Forewing: a long lobe reaching forward and out; hindwing: a rounder one behind
            float fore = Ellipse(wx, v, 0.5f, 0.66f, 0.52f, 0.3f, 0.35f);
            float hind = Ellipse(wx, v, 0.36f, 0.3f, 0.36f, 0.27f, -0.3f);
            float inside = Mathf.Min(fore, hind);    // < 1 inside a wing
            byte r = 255, g = 255, b = 255, alpha = 0;
            if (inside < 1f)
            {
                alpha = 255;
                float edge = 1f - inside;                                     // 0 at the wing edge
                float shade = 1f;
                if (edge < 0.28f) shade = 0.08f;                              // dark border
                if (edge < 0.2f && edge > 0.07f && Mathf.Repeat(Mathf.Atan2(v - 0.5f, wx) * 9f, 1f) < 0.35f) shade = 0.9f; // pale spots
                float ang = Mathf.Atan2(v - 0.5f, wx);
                if (edge >= 0.28f && Mathf.Abs(Mathf.Repeat(ang * 7f, 1f) - 0.5f) < 0.05f) shade = 0.25f;               // veins
                if (wx < 0.12f) shade *= Mathf.Lerp(0.5f, 1f, wx / 0.12f);    // darker near the body
                r = g = b = (byte)(shade * 255f);
            }
            if (wx < 0.045f && v > 0.18f && v < 0.92f) { r = 40; g = 32; b = 25; alpha = 255; }   // the body
            px[y * W + x] = new Color32(r, g, b, alpha);
        }
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "FX Butterfly Wings", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        tex.SetPixels32(px);
        tex.Apply(true, true);
        return tex;
    }

    // Distance-like value for a rotated ellipse: < 1 inside
    static float Ellipse(float x, float y, float cx, float cy, float rx, float ry, float angle)
    {
        float dx = x - cx, dy = y - cy;
        float cs = Mathf.Cos(angle), sn = Mathf.Sin(angle);
        float ex = (dx * cs + dy * sn) / rx, ey = (-dx * sn + dy * cs) / ry;
        return Mathf.Sqrt(ex * ex + ey * ey);
    }
}
