using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Old-temple dust. It finds the temple by itself (its floors, walls, roofs and stairs), so there's nothing to set up.
///   Inside           dust hangs in the air around you: dim in the shade, glittering where sunlight gets in (so
///                    shafts of light show up as bright dusty beams). Now and then a thin stream of sand trickles
///                    from a crack in the ceiling for a few seconds and puffs where it lands.
///   Stone moving     doors grinding open or shut (gates, ring doors, carved double doors) and hidden traps sliding
///                    out of the walls push dust out along their bottom edge and shake grit off their top.
///   Traps set off    stepping on a pressure plate makes the ceiling above shake: grit, small stones and slow
///                    dust clouds rain down around it.
/// Other scripts can shake the ceiling too: TempleDust.ShakeCeiling(point, radius, strength).
/// Test: Tools > Particles > Temple Dust Status / Shake Temple Ceiling Here / Trickle Sand Here.
/// </summary>
public class TempleDust : MonoBehaviour
{
    public static bool Enabled = true;

    const float CeilingSearch = 18f;
    const float MoteBox = 9f;
    const int Ground = ~(1 << 2 | 1 << 4);   // not Ignore Raycast, not Water

    static TempleDust instance;
    static bool hooked;
    static GroundSurface.Rule[] rules;

    ParticleSystem motes, grit, stones, puffs, streams;
    Bounds temple;
    bool hasTemple, inside;
    float nextFind, nextInside, moteBudget, nextTrickle;
    Color dust = new Color(0.68f, 0.62f, 0.52f);
    readonly GroundSurface.Sample sample = new GroundSurface.Sample();

    // Moving stone we watch
    class Mover
    {
        public Component owner;
        public Renderer[] renderers;
        public float last;          // last value of whatever says it's moving
        public bool wasActive;
        public float budget;
    }
    readonly List<Mover> movers = new List<Mover>();
    readonly List<TemplePressurePlate> plates = new List<TemplePressurePlate>();
    readonly List<bool> platePressed = new List<bool>();

    // Sand trickles running now
    struct Trickle { public Vector3 from; public float floorY; public float until; public float budget; }
    readonly List<Trickle> trickles = new List<Trickle>();

    // ------------------------------------------------------------------ API

    /// <summary>Shake the ceiling over a point: grit, small stones and dust fall around it (only where there's a ceiling). Strength 0.2 .. 1.5. Returns how many spots of ceiling it found.</summary>
    public static int ShakeCeiling(Vector3 at, float radius = 4f, float strength = 1f)
    {
        if (!Enabled || instance == null) return 0;
        return instance.Shake(at, radius, Mathf.Clamp(strength, 0.1f, 2f));
    }

    /// <summary>A thin stream of sand from the ceiling above this point for a few seconds. False if there's no ceiling above.</summary>
    public static bool TrickleAt(Vector3 at, float seconds = 3f)
    {
        if (!Enabled || instance == null) return false;
        return instance.StartTrickle(at, seconds);
    }

    /// <summary>For the status menu.</summary>
    public static string Status()
    {
        if (instance == null) return "not running";
        if (!instance.hasTemple) return "no temple found in this scene";
        Vector3 eye = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        return (instance.inside ? "you are INSIDE the temple" : "you are outside the temple") + " (you: " + eye.ToString("F0") + ", ceiling above: " + Physics.Raycast(eye, Vector3.up, 40f, Ground, QueryTriggerInteraction.Ignore) + "), temple area from " + instance.temple.min.ToString("F0") + " to " + instance.temple.max.ToString("F0")
             + ", watching " + instance.movers.Count + " moving stone parts and " + instance.plates.Count + " pressure plates"
             + ", dust in the air " + instance.motes.particleCount + ", falling bits " + (instance.grit.particleCount + instance.stones.particleCount)
             + ", trickles running " + instance.trickles.Count;
    }

    // ------------------------------------------------------------------ Setup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) { Ensure(); if (instance != null) instance.nextFind = 0f; } };
    }

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("Temple Dust");
        instance = go.AddComponent<TempleDust>();
        instance.Build();
    }

    void Build()
    {
        if (rules == null) rules = GroundSurface.DefaultRules;

        Material soft = ParticleFX.GetMaterial("FX Temple Mote", ParticleFX.GlowTexture(), 0f);
        motes = ParticleFX.NewSystem("Temple Dust Motes", transform, soft, 700);
        var mc = motes.colorOverLifetime;
        mc.enabled = true;
        mc.color = ParticleFX.AlphaFade(0.2f, 0.75f);
        var noise = motes.noise;
        noise.enabled = true;
        noise.strength = 0.08f;
        noise.frequency = 0.4f;
        noise.scrollSpeed = 0.1f;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Medium;
        motes.Play();

        Material chunk = ParticleFX.GetMaterial("FX Temple Grit", ParticleFX.ChunkAtlas(), 0f);
        grit = Falling("Temple Falling Grit", chunk, 900, 0.15f);
        stones = Falling("Temple Falling Stones", chunk, 200, 0.35f);

        Material puff = ParticleFX.GetMaterial("FX Temple Dust Cloud", ParticleFX.PuffAtlas(), 0.6f);
        puffs = ParticleFX.NewSystem("Temple Dust Clouds", transform, puff, 400);
        ParticleFX.UseAtlas(puffs, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        var pm = puffs.main;
        pm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var pc = puffs.colorOverLifetime;
        pc.enabled = true;
        pc.color = ParticleFX.AlphaFade(0.15f, 0.4f);
        var ps = puffs.sizeOverLifetime;
        ps.enabled = true;
        ps.size = ParticleFX.Curve(0f, 0.4f, 0.3f, 0.85f, 1f, 1.3f);
        var pr = puffs.rotationOverLifetime;
        pr.enabled = true;
        pr.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        var pv = puffs.limitVelocityOverLifetime;
        pv.enabled = true;
        pv.limit = 0.4f;
        pv.dampen = 0.08f;
        puffs.Play();

        Material drop = ParticleFX.GetMaterial("FX Temple Sand Stream", ParticleFX.DropTexture(), 0f);
        streams = ParticleFX.NewSystem("Temple Sand Trickles", transform, drop, 600);
        var sm = streams.main;
        sm.gravityModifier = 1f;
        var sr = streams.GetComponent<ParticleSystemRenderer>();
        sr.renderMode = ParticleSystemRenderMode.Stretch;
        sr.velocityScale = 0.04f;
        sr.lengthScale = 2f;
        streams.Play();
    }

    ParticleSystem Falling(string name, Material mat, int max, float bounce)
    {
        var ps = ParticleFX.NewSystem(name, transform, mat, max);
        ParticleFX.UseAtlas(ps, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        var main = ps.main;
        main.gravityModifier = 1f;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0f, 0.8f, 1f, 1f);
        var c = ps.collision;
        c.enabled = true;
        c.type = ParticleSystemCollisionType.World;
        c.mode = ParticleSystemCollisionMode.Collision3D;
        c.quality = ParticleSystemCollisionQuality.Medium;
        c.collidesWith = Ground;
        c.enableDynamicColliders = false;
        c.bounce = bounce;
        c.dampen = 0.5f;
        c.radiusScale = 0.5f;
        ps.Play();
        return ps;
    }

    // ------------------------------------------------------------------ Finding the temple

    void FindTemple()
    {
        hasTemple = false;
        movers.Clear();
        plates.Clear();
        platePressed.Clear();
        Bounds b = default;
        bool any = false;
        void Add(Component c)
        {
            foreach (var r in c.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
        }
        foreach (var c in FindObjectsByType<TempleSquareFloor>(FindObjectsSortMode.None)) Add(c);
        foreach (var c in FindObjectsByType<TempleRoundFloor>(FindObjectsSortMode.None)) Add(c);
        foreach (var c in FindObjectsByType<TempleSquareWall>(FindObjectsSortMode.None)) Add(c);
        foreach (var c in FindObjectsByType<TempleCircularWall>(FindObjectsSortMode.None)) Add(c);
        foreach (var c in FindObjectsByType<TempleSquareRoof>(FindObjectsSortMode.None)) Add(c);
        foreach (var c in FindObjectsByType<TempleRoundRoof>(FindObjectsSortMode.None)) Add(c);
        foreach (var c in FindObjectsByType<TempleStairsRoof>(FindObjectsSortMode.None)) Add(c);
        // The whole temple: every top-level object with "temple" in its name (Temple, temple parts, Temple_Square_Room...),
        // which takes in the tunnels too. Not the "(test)" trap copies.
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene sc = SceneManager.GetSceneAt(s);
            if (!sc.isLoaded) continue;
            foreach (var root in sc.GetRootGameObjects())
            {
                string n = root.name.ToLowerInvariant();
                if (n.Contains("temple") && !n.Contains("(test)") && root.activeInHierarchy) Add(root.transform);
            }
        }
        if (any)
        {
            b.Expand(new Vector3(2f, 2f, 2f));
            temple = b;
            hasTemple = true;
            ReadStoneColour();
        }

        // Stone that moves (anywhere: a gate outside still grinds)
        foreach (var c in FindObjectsByType<TempleRingDoor>(FindObjectsSortMode.None)) Watch(c);
        foreach (var c in FindObjectsByType<TempleDoubleDoor>(FindObjectsSortMode.None)) Watch(c);
        foreach (var c in FindObjectsByType<TempleRingDoubleDoor>(FindObjectsSortMode.None)) Watch(c);
        foreach (var c in FindObjectsByType<TempleGateOpener>(FindObjectsSortMode.None)) if (c.door == null && c.leftLeaf != null) Watch(c);
        foreach (var c in FindObjectsByType<TempleHiddenTrap>(FindObjectsSortMode.None)) Watch(c);
        foreach (var p in FindObjectsByType<TemplePressurePlate>(FindObjectsSortMode.None)) { plates.Add(p); platePressed.Add(p.IsPressed); }
    }

    void Watch(Component c)
    {
        var m = new Mover { owner = c, renderers = c.GetComponentsInChildren<Renderer>() };
        m.last = Value(m);
        movers.Add(m);
    }

    // The floor's own colour makes the dust colour (pale, like old powdered stone)
    void ReadStoneColour()
    {
        Vector3 c = temple.center;
        if (Physics.Raycast(new Vector3(c.x, temple.max.y, c.z), Vector3.down, out RaycastHit hit, temple.size.y + 5f, Ground, QueryTriggerInteraction.Ignore))
        {
            GroundSurface.Read(hit, rules, null, sample);
            if (sample.count > 0) dust = Color.Lerp(sample.MainColor, new Color(0.8f, 0.76f, 0.68f), 0.45f);
        }
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        if (!Enabled) return;
        if (Time.time >= nextFind)
        {
            nextFind = Time.time + (hasTemple ? 30f : 5f);
            FindTemple();
        }
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;
        float dt = Time.deltaTime;

        if (Time.time >= nextInside)
        {
            nextInside = Time.time + 0.5f;
            inside = hasTemple && temple.Contains(eye) && Physics.Raycast(eye, Vector3.up, 40f, Ground, QueryTriggerInteraction.Ignore);
        }
        if (inside)
        {
            Motes(eye, dt);
            if (Time.time >= nextTrickle)
            {
                nextTrickle = Time.time + Random.Range(5f, 13f);
                Vector2 r = Random.insideUnitCircle * 7f;
                StartTrickle(eye + new Vector3(r.x, 0f, r.y), Random.Range(2f, 5f));
            }
        }
        RunTrickles(dt);
        WatchMovers(eye, dt);
        WatchPlates(eye);
    }

    // How bright the inside is: a fraction of the daylight (deep shade), full where the sun reaches
    float Shade => Mathf.Max(ParticleFX.SceneBrightness() * 0.45f, 0.3f);   // never pitch black, or you could not see it

    bool Sunlit(Vector3 p)
    {
        Light s = RenderSettings.sun;
        if (s == null || !s.isActiveAndEnabled || -s.transform.forward.y < 0.05f) return false;
        return !Physics.Raycast(p, -s.transform.forward, 80f, Ground, QueryTriggerInteraction.Ignore);
    }

    void Motes(Vector3 eye, float dt)
    {
        moteBudget = Mathf.Min(moteBudget + 70f * dt, 10f);
        var ep = new ParticleSystem.EmitParams();
        while (moteBudget >= 1f)
        {
            moteBudget -= 1f;
            Vector3 p = eye + new Vector3(Random.Range(-MoteBox, MoteBox), Random.Range(-1.5f, 3f), Random.Range(-MoteBox, MoteBox));
            if (!temple.Contains(p)) continue;
            bool lit = Sunlit(p);
            float b = lit ? Mathf.Max(ParticleFX.SceneBrightness(), 0.6f) * 1.3f : Shade;
            Color c = ParticleFX.Lit(Color.Lerp(dust, Color.white, lit ? 0.5f : 0.2f), b);
            c.a = lit ? Random.Range(0.55f, 0.9f) : Random.Range(0.18f, 0.35f);
            ep.position = p;
            ep.velocity = new Vector3(Random.Range(-0.03f, 0.03f), Random.Range(-0.02f, 0.015f), Random.Range(-0.03f, 0.03f));
            ep.startSize = lit ? Random.Range(0.02f, 0.045f) : Random.Range(0.015f, 0.03f);
            ep.startLifetime = Random.Range(6f, 11f);
            ep.startColor = c;
            motes.Emit(ep, 1);
        }
    }

    // ------------------------------------------------------------------ Ceiling

    bool Ceiling(Vector3 at, out Vector3 point)
    {
        point = default;
        if (!Physics.Raycast(at + Vector3.up * 0.3f, Vector3.up, out RaycastHit hit, CeilingSearch, Ground, QueryTriggerInteraction.Ignore)) return false;
        point = hit.point - Vector3.up * 0.05f;
        return true;
    }

    float FloorBelow(Vector3 p) =>
        Physics.Raycast(p, Vector3.down, out RaycastHit hit, 40f, Ground, QueryTriggerInteraction.Ignore) ? hit.point.y : p.y - 40f;

    int Shake(Vector3 at, float radius, float strength)
    {
        float light = Shade;
        int spots = Mathf.RoundToInt(6 + 10 * strength), found = 0;
        var ep = new ParticleSystem.EmitParams();
        for (int s = 0; s < spots; s++)
        {
            Vector2 r = Random.insideUnitCircle * radius;
            if (!Ceiling(at + new Vector3(r.x, 0f, r.y), out Vector3 top)) continue;
            found++;
            float delay = Random.Range(0f, 0.5f);
            // Grit
            int n = Mathf.RoundToInt(Random.Range(10, 20) * strength);
            for (int i = 0; i < n; i++)
            {
                ep.position = top + new Vector3(Random.Range(-0.4f, 0.4f), 0f, Random.Range(-0.4f, 0.4f));
                ep.velocity = new Vector3(Random.Range(-0.3f, 0.3f), -Random.Range(0f, 0.5f) - delay, Random.Range(-0.3f, 0.3f));
                ep.startSize = Random.Range(0.02f, 0.05f);
                ep.startLifetime = Random.Range(2f, 3.5f);
                ep.startColor = ParticleFX.Lit(Color.Lerp(dust, Color.gray, Random.value * 0.4f), light);
                grit.Emit(ep, 1);
            }
            // A few small stones on a strong shake
            if (Random.value < 0.35f * strength)
            {
                ep.position = top;
                ep.velocity = new Vector3(Random.Range(-0.2f, 0.2f), 0f, Random.Range(-0.2f, 0.2f));
                ep.startSize = Random.Range(0.05f, 0.11f);
                ep.startLifetime = Random.Range(3f, 5f);
                ep.startColor = ParticleFX.Lit(Color.Lerp(dust, new Color(0.45f, 0.42f, 0.38f), 0.5f), light);
                stones.Emit(ep, 1);
            }
            // Dust that drifts down from the crack, and a puff where the grit lands
            EmitPuff(top - Vector3.up * 0.3f, new Vector3(0f, -Random.Range(0.15f, 0.35f), 0f), Random.Range(0.8f, 1.6f) * (0.6f + 0.4f * strength), Random.Range(3f, 5f), 0.5f, light);
            float floor = FloorBelow(top - Vector3.up * 0.2f);
            if (top.y - floor < CeilingSearch)
                EmitPuff(new Vector3(top.x, floor + 0.2f, top.z), Flat(0.25f), Random.Range(0.6f, 1.2f), Random.Range(2f, 3.5f), 0.45f * strength, light);
        }
        return found;
    }

    bool StartTrickle(Vector3 at, float seconds)
    {
        if (!Ceiling(at, out Vector3 top)) return false;
        trickles.Add(new Trickle { from = top, floorY = FloorBelow(top - Vector3.up * 0.2f), until = Time.time + seconds });
        return true;
    }

    void RunTrickles(float dt)
    {
        if (trickles.Count == 0) return;
        float light = Shade;
        var ep = new ParticleSystem.EmitParams();
        for (int t = trickles.Count - 1; t >= 0; t--)
        {
            Trickle k = trickles[t];
            if (Time.time >= k.until) { trickles.RemoveAt(t); continue; }
            k.budget += 45f * dt;
            float fall = Mathf.Max(0.5f, k.from.y - k.floorY);
            float life = Mathf.Sqrt(2f * fall / 9.81f);                    // gone as it reaches the floor
            while (k.budget >= 1f)
            {
                k.budget -= 1f;
                ep.position = k.from + new Vector3(Random.Range(-0.03f, 0.03f), 0f, Random.Range(-0.03f, 0.03f));
                ep.velocity = new Vector3(Random.Range(-0.05f, 0.05f), -Random.Range(0f, 0.3f), Random.Range(-0.05f, 0.05f));
                ep.startSize = Random.Range(0.008f, 0.018f);
                ep.startLifetime = life;
                Color c = ParticleFX.Lit(dust, light * 1.3f);
                c.a = Random.Range(0.5f, 0.9f);
                ep.startColor = c;
                streams.Emit(ep, 1);
            }
            if (Random.value < dt * 2.5f)
                EmitPuff(new Vector3(k.from.x, k.floorY + 0.08f, k.from.z), Flat(0.12f), Random.Range(0.25f, 0.5f), Random.Range(1.5f, 2.5f), 0.3f, light);
            trickles[t] = k;
        }
    }

    // ------------------------------------------------------------------ Moving stone and plates

    // A number that changes while the part moves
    static float Value(Mover m)
    {
        switch (m.owner)
        {
            case TempleRingDoor d: return d.IsMoving ? 1f : 0f;
            case TempleDoubleDoor d: return d.openAmount;
            case TempleRingDoubleDoor d: return d.openAmount;
            case TempleGateOpener g: return g.leftLeaf != null ? g.leftLeaf.localEulerAngles.y : 0f;
            case TempleHiddenTrap h: return h.CurrentStage == TempleHiddenTrap.Stage.Coming ? 1f : 0f;
        }
        return 0f;
    }

    void WatchMovers(Vector3 eye, float dt)
    {
        for (int i = 0; i < movers.Count; i++)
        {
            Mover m = movers[i];
            if (m.owner == null) continue;
            float v = Value(m);
            bool active = m.owner is TempleRingDoor || m.owner is TempleHiddenTrap ? v > 0.5f : Mathf.Abs(v - m.last) > 1e-4f;
            m.last = v;
            if (active && !GetBounds(m, out Bounds b)) active = false;
            if (active)
            {
                GetBounds(m, out Bounds bb);
                if ((bb.center - eye).sqrMagnitude < 60f * 60f)
                {
                    // A hidden trap starting to move: the wall it comes out of shakes
                    if (!m.wasActive && m.owner is TempleHiddenTrap) Shake(bb.center, 2.5f, 0.6f);
                    Grind(m, bb, dt);
                }
            }
            m.wasActive = active;
        }
    }

    static bool GetBounds(Mover m, out Bounds b)
    {
        b = default;
        bool any = false;
        foreach (var r in m.renderers)
        {
            if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any;
    }

    // Stone dragging on stone: dust pushed out along the bottom, grit shaken off the top
    void Grind(Mover m, Bounds b, float dt)
    {
        float light = Shade;
        m.budget = Mathf.Min(m.budget + 14f * dt, 6f);
        var ep = new ParticleSystem.EmitParams();
        while (m.budget >= 1f)
        {
            m.budget -= 1f;
            Vector3 bottom = new Vector3(Random.Range(b.min.x, b.max.x), b.min.y + 0.1f, Random.Range(b.min.z, b.max.z));
            EmitPuff(bottom, Flat(0.35f) + Vector3.up * 0.05f, Random.Range(0.4f, 0.9f), Random.Range(2f, 3.5f), 0.4f, light);
            ep.position = new Vector3(Random.Range(b.min.x, b.max.x), b.max.y - 0.05f, Random.Range(b.min.z, b.max.z));
            ep.velocity = Flat(0.2f);
            ep.startSize = Random.Range(0.012f, 0.03f);
            ep.startLifetime = Random.Range(1.5f, 3f);
            ep.startColor = ParticleFX.Lit(dust, light);
            grit.Emit(ep, Random.Range(1, 4));
        }
    }

    void WatchPlates(Vector3 eye)
    {
        for (int i = 0; i < plates.Count; i++)
        {
            var p = plates[i];
            if (p == null) continue;
            bool pressed = p.IsPressed;
            if (pressed && !platePressed[i] && (p.transform.position - eye).sqrMagnitude < 60f * 60f)
            {
                // The click of the mechanism shakes the ceiling, and dust puffs out round the plate
                Shake(p.transform.position, 4f, 0.8f);
                for (int k = 0; k < 6; k++)
                {
                    float a = k * Mathf.PI / 3f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    EmitPuff(p.transform.position + d * 0.45f + Vector3.up * 0.08f, d * 0.5f, Random.Range(0.3f, 0.5f), Random.Range(1.2f, 2f), 0.35f, Shade);
                }
            }
            platePressed[i] = pressed;
        }
    }

    // ------------------------------------------------------------------ Little helpers

    static Vector3 Flat(float speed)
    {
        Vector2 r = Random.insideUnitCircle * speed;
        return new Vector3(r.x, 0f, r.y);
    }

    void EmitPuff(Vector3 p, Vector3 velocity, float size, float life, float alpha, float light)
    {
        var ep = new ParticleSystem.EmitParams
        {
            position = p,
            velocity = velocity,
            startSize = size,
            startLifetime = life,
            startColor = ParticleFX.Lit(new Color(dust.r, dust.g, dust.b, alpha), light),
        };
        puffs.Emit(ep, 1);
    }
}
