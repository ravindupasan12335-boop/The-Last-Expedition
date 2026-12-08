using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The player in the water (the sea or a pond).
///
///   Entry splash   jumping or falling in: a crown of drops thrown up and out in a ring, a few tall jets in the
///                  middle on bigger drops, spray mist hanging over it, froth spreading on the surface, two or
///                  three rings racing out and a real ripple on the water. All of it scales with how fast you hit
///                  the water. Striding in from the beach gives a small kick of spray instead.
///   Wading         rings spreading out from the body every few steps, a V-shaped wake of crest lines beaded with bubbles peeling
///                  off both sides, churned froth behind, a little bow wave in front, and spray kicked up by the
///                  legs when running through knee-to-waist deep water. Deeper water = stronger wake.
///   Standing still gentle rings every couple of seconds.
/// Foam and rings ride up and down with the waves. Drops falling back make little rings where they land.
///
/// Works by itself: it finds the player and watches the feet against the water, so there's nothing to set up.
/// There is no swimming yet; when there is, swim code can call SwimFX.Stroke(handPosition, forward) for each
/// arm stroke and SwimFX.Splash(point, strength) for a dive. Everything else (rings, wake) already follows the body.
/// To see it: walk or jump into the sea or a pond in Play mode. Tools > Particles > Test Dive Splash puts a big
/// splash on the water you're looking at.
/// </summary>
public class SwimFX : MonoBehaviour
{
    public static bool Enabled = true;

    /// <summary>The player right now, for other water effects: how deep the feet are (0 = not in water), moving how fast, the body's box, the water surface height.</summary>
    public static float BodyDepth { get; private set; }
    public static Vector3 BodyVelocity { get; private set; }
    public static Bounds BodyBounds { get; private set; }
    public static float WaterLevel { get; private set; } = float.NegativeInfinity;

    /// <summary>The player's feet went into the water at this point: (point on the surface, falling speed m/s, sideways speed m/s). For sounds.</summary>
    public static event System.Action<Vector3, float, float> Entered;
    /// <summary>The player came out of the water here: (point, the deepest the water got while in, metres).</summary>
    public static event System.Action<Vector3, float> Left;
    /// <summary>Splash() was called (a dive from swim code): (point, strength).</summary>
    public static event System.Action<Vector3, float> Splashed;

    static SwimFX instance;
    static bool hooked, loggedOnce;
    static Mesh quad;
    static Texture2D ringTexture;

    ParticleSystem drops, mist, foam, streaks, rings;
    readonly ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[700];

    Transform player;
    Collider body;
    float nextFind;

    bool inWater, hasLast;
    float deepest;                  // deepest the water got since going in (for the walking-out sound)
    float outTime = 10f;            // seconds since the feet were last in the water
    Vector3 lastPos, velocity;
    float recentDown;               // fastest downward speed just now (holds a moment, for the splash)
    float travelled, ringTravel, nextRipple, nextIdleRing, sprayDebt, snapTimer;
    float light = 0.6f;

    // ------------------------------------------------------------------ API

    /// <summary>A splash on the water at <paramref name="at"/>. Strength 0.2 (stepping in) .. 1 (jumping in) .. 1.5 (big fall / dive).</summary>
    public static void Splash(Vector3 at, float strength = 1f, float bodyRadius = 0.35f)
    {
        if (!Enabled || !Application.isPlaying) return;
        Ensure();
        if (Surface(at, out float y)) at.y = y;
        instance.light = Mathf.Max(ParticleFX.SceneBrightness(), 0.3f);
        instance.DoSplash(at, Mathf.Clamp(strength, 0.1f, 2f), bodyRadius);
        Splashed?.Invoke(at, strength);
    }

    /// <summary>One swimming arm stroke breaking the surface at <paramref name="hand"/>, pulling towards <paramref name="forward"/>.</summary>
    public static void Stroke(Vector3 hand, Vector3 forward, float strength = 1f)
    {
        if (!Enabled || !Application.isPlaying) return;
        Ensure();
        if (Surface(hand, out float y)) hand.y = y;
        instance.light = Mathf.Max(ParticleFX.SceneBrightness(), 0.3f);
        instance.DoStroke(hand, Vector3.ProjectOnPlane(forward, Vector3.up).normalized, Mathf.Clamp(strength, 0.2f, 2f));
    }

    // ------------------------------------------------------------------ Setup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; loggedOnce = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Ensure(); };
    }

    static void Ensure()
    {
        if (instance != null) return;
        var go = new GameObject("Swim FX");
        instance = go.AddComponent<SwimFX>();
        instance.Build();
    }

    bool FindPlayer()
    {
        if (player != null && player.gameObject.activeInHierarchy) return true;
        if (Time.time < nextFind) return false;
        nextFind = Time.time + 1f;
        player = null;
        body = null;
        hasLast = false;
        var move = FindFirstObjectByType<Cube_Player_Movement>();
        if (move != null) player = move.transform;
        else if (SurvivalStats.Instance != null) player = SurvivalStats.Instance.transform;
        if (player == null) return false;

        // The body: the biggest solid collider on the player
        float best = 0f;
        foreach (var c in player.GetComponentsInChildren<Collider>())
        {
            if (c.isTrigger || !c.enabled) continue;
            float v = c.bounds.size.sqrMagnitude;
            if (v > best) { best = v; body = c; }
        }
        return true;
    }

    // ------------------------------------------------------------------ Watching the player

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        KeepOnWater(dt);
        if (!Enabled || !FindPlayer()) return;

        Bounds b = body != null && body.enabled
            ? body.bounds
            : new Bounds(player.position + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.6f));
        float feet = b.min.y;
        float radius = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z), 0.2f, 0.5f);
        Vector3 pos = new Vector3(b.center.x, feet, b.center.z);

        if (hasLast)
        {
            Vector3 v = (pos - lastPos) / dt;
            if (v.sqrMagnitude > 900f) v = Vector3.zero;               // teleported (respawn, load): not a fall
            velocity = Vector3.Lerp(velocity, v, 1f - Mathf.Exp(-dt * 12f));
            recentDown = Mathf.Max(recentDown * Mathf.Exp(-dt * 5f), -v.y);
        }
        lastPos = pos;
        hasLast = true;

        bool wet = ParticleFX.InWater(pos + Vector3.up * 0.02f, out float surface);
        float depth = wet ? surface - feet : 0f;
        BodyDepth = depth;
        BodyVelocity = velocity;
        BodyBounds = b;
        WaterLevel = wet ? surface : float.NegativeInfinity;
        if (!inWater)
        {
            if (wet && depth > 0.08f)
            {
                inWater = true;
                light = Mathf.Max(ParticleFX.SceneBrightness(), 0.3f);
                Enter(new Vector3(pos.x, surface, pos.z), radius);
            }
            else outTime += dt;
        }
        else if (!wet || depth < 0.02f)
        {
            inWater = false;
            outTime = 0f;
            Left?.Invoke(pos, deepest);
            deepest = 0f;
        }
        if (!inWater) return;
        deepest = Mathf.Max(deepest, depth);

        light = Mathf.Max(ParticleFX.SceneBrightness(), 0.3f);
        Wade(new Vector3(pos.x, surface, pos.z), depth, radius, dt);
    }

    void Enter(Vector3 at, float radius)
    {
        float down = recentDown;
        float side = new Vector2(velocity.x, velocity.z).magnitude;
        recentDown = 0f;
        Entered?.Invoke(at, down, side);
        if (down > 2.2f)
        {
            float k = Mathf.InverseLerp(2.2f, 11f, down);                  // a hop .. a fall off a cliff
            DoSplash(at, Mathf.Lerp(0.4f, 1.5f, k), radius);
            if (!loggedOnce) { loggedOnce = true; Debug.Log("Swim FX: entry splash (hit the water at " + down.ToString("0.0") + " m/s)."); }
        }
        else if (outTime > 0.6f && side > 1.2f)
            DoSplash(at, Mathf.Clamp(0.12f + 0.05f * side, 0.15f, 0.4f), radius);   // striding in from the beach
        else
            Ring(at, radius * 3f, 1f, 0.35f);                                  // a wave washing up over the feet
    }

    void Wade(Vector3 at, float depth, float radius, float dt)
    {
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        float deep = ParticleFX.Smooth(0.1f, 0.55f, depth);              // ankles .. waist: how much body pushes water
        if (speed > 0.35f && depth > 0.1f)
        {
            Vector3 fwd = new Vector3(velocity.x, 0f, velocity.z) / speed;
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            float wake = deep * Mathf.Clamp01(speed / 4.5f);

            float step = speed * dt;
            travelled += step;
            ringTravel += step;
            int guard = 0;
            while (travelled >= 0.14f && guard++ < 8)
            {
                travelled -= 0.14f;
                Wake(at, fwd, right, radius, speed, wake);
            }
            if (ringTravel >= 0.75f)
            {
                ringTravel = 0f;
                Ring(at + fwd * radius * 0.3f, radius * 2f + 1.2f + 1.5f * wake, 1.3f, 0.3f + 0.35f * wake);
            }
            if (Time.time >= nextRipple)
            {
                nextRipple = Time.time + 0.35f;
                ParticleFX.Ripple(at + fwd * radius, 0.12f + 0.4f * wake);
            }
            // Running through knee-to-waist deep water: the legs kick spray forwards and up
            if (speed > 2f && depth > 0.25f && depth < 1.25f)
            {
                sprayDebt += 30f * wake * dt;
                while (sprayDebt >= 1f)
                {
                    sprayDebt -= 1f;
                    BowSpray(at, fwd, right, radius, speed);
                }
            }
            nextIdleRing = Time.time + Random.Range(0.8f, 1.6f);
        }
        else if (depth > 0.15f && Time.time >= nextIdleRing)
        {
            nextIdleRing = Time.time + Random.Range(1.3f, 2.6f);           // breathing, shifting feet
            Ring(at, radius * 2f + Random.Range(0.6f, 1.1f), Random.Range(1.4f, 1.9f), 0.22f + 0.12f * deep);
            ParticleFX.Ripple(at, 0.1f);
        }
    }

    // ------------------------------------------------------------------ Pieces

    void DoSplash(Vector3 at, float k, float radius)
    {
        var p = new ParticleSystem.EmitParams();
        Color water = ParticleFX.Lit(new Color(0.9f, 0.95f, 1f, 0.9f), light);

        // Crown: drops thrown up and out in a ring around the body
        int n = Mathf.RoundToInt(10f + 85f * k);
        for (int i = 0; i < n; i++)
        {
            Vector3 dir = Flat(Random.value * Mathf.PI * 2f);
            p.position = at + dir * radius * Random.Range(1.05f, 1.4f) + Vector3.up * 0.05f;
            p.velocity = dir * Random.Range(0.8f, 2.6f) * (0.6f + 0.5f * k) + Vector3.up * Random.Range(1.8f, 4.5f) * (0.5f + 0.55f * k);
            p.startSize = Random.Range(0.018f, 0.045f) * (0.8f + 0.3f * k);
            p.startLifetime = 3f;                                      // ends when it falls back into the water
            p.startColor = water;
            drops.Emit(p, 1);
        }
        // Jets: a few tall streaks shooting up the middle on bigger hits
        if (k > 0.4f)
        {
            n = 3 + Mathf.RoundToInt(8f * k);
            for (int i = 0; i < n; i++)
            {
                Vector2 d = Random.insideUnitCircle;
                Vector3 dir = new Vector3(d.x, 0f, d.y);
                p.position = at + dir * radius * 1.1f + Vector3.up * 0.1f;
                p.velocity = Vector3.up * Random.Range(4f, 7.5f) * (0.55f + 0.4f * k) + dir * Random.Range(0.3f, 1f);
                p.startSize = Random.Range(0.05f, 0.09f);
                p.startLifetime = 3f;
                p.startColor = water;
                drops.Emit(p, 1);
            }
        }
        // Spray mist hanging over it
        n = Mathf.RoundToInt(3f + 12f * k);
        for (int i = 0; i < n; i++)
        {
            Vector3 dir = Flat(Random.value * Mathf.PI * 2f);
            p.position = at + dir * radius * Random.Range(0.8f, 1.6f) + Vector3.up * Random.Range(0.05f, 0.5f) * k;
            p.velocity = dir * Random.Range(0.4f, 1.4f) * (0.5f + 0.5f * k) + Vector3.up * Random.Range(0.6f, 2.2f) * (0.4f + 0.6f * k);
            p.startSize = Random.Range(0.45f, 0.9f) * (0.6f + 0.6f * k);
            p.startLifetime = Random.Range(1.2f, 2.2f);
            p.rotation = Random.value * 360f;
            p.startColor = ParticleFX.Lit(new Color(0.93f, 0.96f, 1f, 0.32f), light);
            mist.Emit(p, 1);
        }
        p.rotation = 0f;
        // Froth spreading out on the surface
        n = Mathf.RoundToInt(4f + 12f * k);
        for (int i = 0; i < n; i++)
        {
            Vector3 dir = Flat(Random.value * Mathf.PI * 2f);
            float s = Random.Range(0.4f, 0.8f) * (0.7f + 0.5f * k);
            p.position = at + dir * radius * Random.Range(0.3f, 1.1f) + Vector3.up * 0.03f;
            p.velocity = dir * Random.Range(0.4f, 1.4f) * (0.6f + 0.5f * k);
            p.startSize3D = new Vector3(s, s * Random.Range(0.6f, 1f), 1f);
            p.rotation3D = new Vector3(90f, Random.value * 360f, 0f);
            p.startLifetime = Random.Range(2.5f, 4.5f);
            p.startColor = ParticleFX.Lit(new Color(0.94f, 0.97f, 1f, 0.6f), light);
            foam.Emit(p, 1);
        }
        // Rings racing out, and the water's own ripple
        Ring(at, 2.2f + 2.5f * k, 1.4f + 0.6f * k, 0.6f);
        Ring(at, 1.3f + 1.4f * k, 1f + 0.3f * k, 0.45f);
        if (k > 0.7f) Ring(at, 3.5f + 3f * k, 2f + 0.4f * k, 0.35f);
        ParticleFX.Ripple(at, 0.3f + 0.8f * k);
        if (k > 0.35f) BubbleFX.Burst(at - Vector3.up * (0.3f + 0.4f * k), k);   // the air dragged under with you
    }

    void DoStroke(Vector3 hand, Vector3 fwd, float k)
    {
        var p = new ParticleSystem.EmitParams();
        Color water = ParticleFX.Lit(new Color(0.9f, 0.95f, 1f, 0.85f), light);
        int n = Mathf.RoundToInt(Random.Range(8, 14) * k);
        for (int i = 0; i < n; i++)
        {
            p.position = hand + Random.insideUnitSphere * 0.08f + Vector3.up * 0.03f;
            p.velocity = (fwd * Random.Range(-0.3f, 1.2f) + Random.insideUnitSphere * 0.6f) * k + Vector3.up * Random.Range(1f, 2.4f) * k;
            p.startSize = Random.Range(0.015f, 0.035f);
            p.startLifetime = 3f;
            p.startColor = water;
            drops.Emit(p, 1);
        }
        n = Random.Range(2, 4);
        for (int i = 0; i < n; i++)
        {
            float s = Random.Range(0.25f, 0.45f) * k;
            p.position = hand + Random.insideUnitSphere * 0.12f;
            p.velocity = -fwd * Random.Range(0.2f, 0.6f) + Random.insideUnitSphere * 0.15f;
            p.velocity = new Vector3(p.velocity.x, 0f, p.velocity.z);
            p.startSize3D = new Vector3(s, s * Random.Range(0.6f, 1f), 1f);
            p.rotation3D = new Vector3(90f, Random.value * 360f, 0f);
            p.startLifetime = Random.Range(1.5f, 2.5f);
            p.startColor = ParticleFX.Lit(new Color(1f, 1f, 1f, 0.6f), light);
            foam.Emit(p, 1);
        }
        Ring(hand, Random.Range(0.9f, 1.4f) * k, 1f, 0.4f);
        ParticleFX.Ripple(hand, 0.3f * k);
    }

    void Wake(Vector3 at, Vector3 fwd, Vector3 right, float radius, float speed, float wake)
    {
        var p = new ParticleSystem.EmitParams();
        Color white = ParticleFX.Lit(Color.white, light);

        // The V: streaks peeling off both sides, drifting outwards, lying along the wake's arms
        for (int sgn = -1; sgn <= 1; sgn += 2)
        {
            if (Random.value > 0.6f) continue;                    // gaps, so it reads as broken crests, not drawn lines
            Vector3 r = right * sgn;
            Vector3 arm = (-fwd * 0.85f + r * 0.53f).normalized;
            float len = Random.Range(0.45f, 0.75f) * (0.6f + 0.6f * wake) + 0.1f * speed;
            p.position = at + r * radius * Random.Range(0.8f, 1.05f) + fwd * radius * Random.Range(-0.1f, 0.3f) + Vector3.up * 0.03f;
            p.velocity = (r * 0.85f - fwd * 0.15f) * speed * Random.Range(0.22f, 0.32f);
            p.startSize3D = new Vector3(len, len * 0.25f, 1f);           // the texture is 4:1
            p.rotation3D = new Vector3(90f, Yaw(arm), 0f);
            p.startLifetime = Random.Range(1.6f, 2.6f) * (0.7f + 0.5f * wake);
            white.a = 0.4f * (0.3f + 0.7f * wake);
            p.startColor = white;
            streaks.Emit(p, 1);
        }
        // Churned froth left behind
        float s = Random.Range(0.35f, 0.6f) * (0.7f + 0.5f * wake);
        p.position = at - fwd * radius * Random.Range(0.8f, 1.1f) + right * Random.Range(-0.4f, 0.4f) * radius + Vector3.up * 0.03f;
        p.velocity = fwd * speed * 0.05f;
        p.startSize3D = new Vector3(s, s * Random.Range(0.6f, 1f), 1f);
        p.rotation3D = new Vector3(90f, Random.value * 360f, 0f);
        p.startLifetime = Random.Range(1.5f, 2.5f);
        white.a = 0.15f + 0.4f * wake;
        p.startColor = white;
        foam.Emit(p, 1);
        // The bow wave: froth pushed ahead of the body
        if (Random.value < 0.6f)
        {
            s = Random.Range(0.25f, 0.4f) * (0.8f + 0.4f * wake);
            p.position = at + fwd * radius * Random.Range(0.8f, 1f) + right * Random.Range(-0.6f, 0.6f) * radius + Vector3.up * 0.03f;
            p.velocity = fwd * speed * 0.25f + right * Random.Range(-0.25f, 0.25f);
            p.startSize3D = new Vector3(s, s * Random.Range(0.6f, 1f), 1f);
            p.rotation3D = new Vector3(90f, Yaw(right), 0f);
            p.startLifetime = Random.Range(0.8f, 1.3f);
            white.a = 0.5f * wake + 0.1f;
            p.startColor = white;
            foam.Emit(p, 1);
        }
    }

    void BowSpray(Vector3 at, Vector3 fwd, Vector3 right, float radius, float speed)
    {
        var p = new ParticleSystem.EmitParams();
        p.position = at + fwd * radius * 1.1f + right * Random.Range(-0.8f, 0.8f) * radius + Vector3.up * 0.04f;
        p.velocity = fwd * speed * Random.Range(0.5f, 0.9f) + right * Random.Range(-0.6f, 0.6f) + Vector3.up * Random.Range(1f, 2.6f);
        p.startSize = Random.Range(0.015f, 0.035f);
        p.startLifetime = 3f;
        p.startColor = ParticleFX.Lit(new Color(0.9f, 0.95f, 1f, 0.85f), light);
        drops.Emit(p, 1);
    }

    void Ring(Vector3 at, float size, float life, float alpha)
    {
        var p = new ParticleSystem.EmitParams();
        p.position = at + Vector3.up * 0.03f;
        p.velocity = Vector3.zero;
        p.startSize = size;
        p.startLifetime = life;
        p.rotation3D = new Vector3(90f, Random.value * 360f, 0f);
        p.startColor = ParticleFX.Lit(new Color(0.92f, 0.96f, 1f, alpha), light);
        rings.Emit(p, 1);
    }

    static Vector3 Flat(float angle) => new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

    // Turn a flat quad (rotated 90 on X) so its long side (local X) points along d
    static float Yaw(Vector3 d) => Mathf.Atan2(-d.z, d.x) * Mathf.Rad2Deg;

    // ------------------------------------------------------------------ Riding the waves

    /// <summary>The water surface at this x/z: a pond or puddle (Water Body) here, else the sea with its waves.</summary>
    static bool Surface(Vector3 p, out float y)
    {
        WaterBody pond = WaterBody.FindAt(p, 1f);
        if (pond != null) { y = pond.SurfaceHeight; return true; }
        OceanSurface ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p)) { y = ocean.GetWaterHeight(p); return true; }
        y = 0f;
        return false;
    }

    void KeepOnWater(float dt)
    {
        // Drops that fall back into the water end there, the bigger ones with a little ring
        int n = drops.particleCount;
        if (n > 0)
        {
            n = drops.GetParticles(buffer);
            int landed = 0;
            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                if (buffer[i].velocity.y >= 0f) continue;
                Vector3 pos = buffer[i].position;
                if (!Surface(pos, out float y) || pos.y > y) continue;
                buffer[i].remainingLifetime = 0f;
                changed = true;
                if (buffer[i].startSize > 0.03f && landed++ < 6)
                    Ring(new Vector3(pos.x, y, pos.z), Random.Range(0.18f, 0.35f), Random.Range(0.45f, 0.7f), 0.35f);
            }
            if (changed) drops.SetParticles(buffer, n);
        }

        // Foam, wake and rings follow the waves up and down (30 times a second is plenty)
        snapTimer -= dt;
        if (snapTimer > 0f) return;
        snapTimer = 1f / 30f;
        Snap(foam);
        Snap(streaks);
        Snap(rings);
    }

    void Snap(ParticleSystem ps)
    {
        if (ps.particleCount == 0) return;
        int n = ps.GetParticles(buffer);
        for (int i = 0; i < n; i++)
        {
            Vector3 pos = buffer[i].position;
            if (Surface(pos, out float y) && Mathf.Abs(y - pos.y) < 1.5f)
            {
                pos.y = y + 0.03f;
                buffer[i].position = pos;
            }
        }
        ps.SetParticles(buffer, n);
    }

    // ------------------------------------------------------------------ Systems

    void Build()
    {
        if (quad == null) quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        Transform root = transform;

        // Drops and jets: stretched as they fly, falling back into the water (or onto the beach)
        var dropMat = ParticleFX.GetMaterial("FX Swim Drops", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(dropMat, 0.08f, 0.3f);
        drops = ParticleFX.NewSystem("Drops", root, dropMat, 700);
        var main = drops.main;
        main.gravityModifier = 1f;
        var r = drops.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.03f;
        r.lengthScale = 1.3f;
        var col = drops.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D;
        col.quality = ParticleSystemCollisionQuality.Medium;
        col.enableDynamicColliders = false;
        col.lifetimeLoss = 1f;
        col.radiusScale = 0.5f;
        col.collidesWith = ~(1 << 2);

        // Mist: soft spray clouds that hang and drift
        var mistMat = ParticleFX.GetMaterial("FX Swim Mist", ParticleFX.PuffAtlas(), 0.4f);
        ParticleFX.SetCameraFade(mistMat, 0.3f, 1f);
        mist = ParticleFX.NewSystem("Mist", root, mistMat, 200);
        ParticleFX.UseAtlas(mist, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(mist, 2f);
        main = mist.main;
        main.gravityModifier = 0.05f;
        var sz = mist.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 1f, 1.8f);
        var c = mist.colorOverLifetime;
        c.enabled = true;
        c.color = ParticleFX.AlphaFade(0.05f, 0.25f);

        // Froth patches and wake streaks lying flat on the water
        foam = FlatSystem("Foam", "FX Swim Froth", SwimFXTextures.Froth(), SwimFXTextures.FrothCols, SwimFXTextures.FrothRows, 500, 1.2f);
        streaks = FlatSystem("Wake", "FX Swim Wake", SwimFXTextures.Wake(), 1, 1, 400, 1.5f);

        // Rings spreading out, quick at first and slowing down
        var ringMat = ParticleFX.GetMaterial("FX Swim Ring", RingTexture(), 0f);
        ringMat.SetFloat("_Cull", 0f);
        rings = ParticleFX.NewSystem("Rings", root, ringMat, 120);
        main = rings.main;
        main.startRotation3D = true;
        r = rings.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        sz = rings.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.1f, 0.3f, 0.6f, 1f, 1f);
        c = rings.colorOverLifetime;
        c.enabled = true;
        c.color = ParticleFX.AlphaFade(0.04f, 0.2f);
    }

    ParticleSystem FlatSystem(string name, string matName, Texture2D atlas, int cols, int rows, int max, float drag)
    {
        var mat = ParticleFX.GetMaterial(matName, atlas, 0f);
        mat.SetFloat("_Cull", 0f);
        var ps = ParticleFX.NewSystem(name, transform, mat, max);
        if (cols * rows > 1) ParticleFX.UseAtlas(ps, cols, rows, -1);   // a random patch each
        CampfireFX.Drag(ps, drag);
        var main = ps.main;
        main.startRotation3D = true;
        main.startSize3D = true;
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        r.sortMode = ParticleSystemSortMode.YoungestInFront;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = cols * rows > 1 ? ParticleFX.Curve(0f, 0.6f, 0.3f, 1f, 1f, 1.35f) : ParticleFX.Curve(0f, 0.7f, 0.3f, 1f, 1f, 1.4f);
        var c = ps.colorOverLifetime;
        c.enabled = true;
        c.color = ParticleFX.AlphaFade(0.08f, 0.45f);
        return ps;
    }

    // A soft bright ring with a fainter one just inside it
    static Texture2D RingTexture()
    {
        if (ringTexture != null) return ringTexture;
        const int S = 128;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
            float rr = Mathf.Sqrt(u * u + v * v);
            float a = Mathf.Exp(-Mathf.Pow((rr - 0.86f) / 0.05f, 2f))
                    + 0.4f * Mathf.Exp(-Mathf.Pow((rr - 0.7f) / 0.04f, 2f))
                    + 0.15f * Mathf.Exp(-Mathf.Pow((rr - 0.55f) / 0.05f, 2f));
            px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
        }
        ringTexture = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "FX Swim Ring", wrapMode = TextureWrapMode.Clamp };
        ringTexture.SetPixels32(px);
        ringTexture.Apply(true, true);
        return ringTexture;
    }
}
