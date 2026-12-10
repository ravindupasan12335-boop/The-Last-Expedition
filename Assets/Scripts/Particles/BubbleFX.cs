using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Air bubbles under the water (the sea and ponds / Water Bodies).
///
///   Breath        head under the water: a rush of bubbles the moment it goes under, then every few seconds a
///                 breath out: a short burst from the mouth rising past the face.
///   Body          wading or walking chest deep: small bubbles shaken loose from the body as it moves.
///   Diving in     a big entry splash (SwimFX) drags a cloud of air down with you that boils back up.
///   Dropped items anything with a Rigidbody that falls into the water (a rock, a coconut, a spear, a log):
///                 a gulp of bubbles as it goes under, then a trail streaming off it while it sinks, slowing to
///                 the odd bubble as it settles. Bigger things, more air.
/// Bubbles wobble, speed up as they rise (big ones rise faster), grow a little on the way up, and pop at the
/// surface with a tiny ring.
///
/// All of that works by itself. For a future swim system: BubbleFX.Breath(mouth) for a breath out,
/// BubbleFX.Burst(point, strength) for a cloud of bubbles, BubbleFX.Stream(point, count) for a few at a time.
/// To see it: Play mode, Tools > Particles > Test Bubbles, or Drop Test Rock In Water.
/// </summary>
public class BubbleFX : MonoBehaviour
{
    public static bool Enabled = true;
    /// <summary>Something with a Rigidbody just fell into the water: (centre, size in metres, speed m/s). For sounds.</summary>
    public static event System.Action<Vector3, float, float> ItemEnteredWater;
    /// <summary>The player breathed out under water (mouth position). For sounds.</summary>
    public static event System.Action<Vector3> Breathed;

    static BubbleFX instance;
    static bool hooked;
    static Mesh quad;
    static Texture2D bubbleTexture;

    ParticleSystem bubbles, pops;
    readonly ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[1200];
    float light = 0.6f, nextLight, nextPopRipple;

    // Breath
    bool headUnder;
    float nextBreath, breathUntil, breathDebt;

    // Body
    float bodyDebt;

    // Dropped items
    class Tracked { public Rigidbody rb; public bool inWater, seen; public float enterTime = -99f, leftTime = -99f, size = -1f, debt; }
    readonly List<Tracked> tracked = new List<Tracked>();
    readonly HashSet<Rigidbody> known = new HashSet<Rigidbody>();
    float nextScan, nextCheck;

    // ------------------------------------------------------------------ API

    /// <summary>A cloud of bubbles boiling up from <paramref name="at"/>. Strength 0.2 (a pebble) .. 1 (jumping in) .. 1.5.</summary>
    public static void Burst(Vector3 at, float strength = 1f, float radius = 0.35f)
    {
        if (!Ready() || !ParticleFX.InWater(at, out _)) return;
        float k = Mathf.Clamp(strength, 0.1f, 2f);
        int n = Mathf.RoundToInt(10f + 60f * k);
        for (int i = 0; i < n; i++)
        {
            Vector3 p = at + Vector3.Scale(Random.insideUnitSphere, new Vector3(radius, radius * 0.7f, radius));
            if (!ParticleFX.InWater(p, out _)) p = at;
            instance.One(p, RandomSize(0.008f, 0.05f), Random.insideUnitSphere * 0.6f * k);
        }
    }

    /// <summary>One breath out from the mouth (a short burst rising past the face).</summary>
    public static void Breath(Vector3 mouth, float strength = 1f)
    {
        if (!Ready()) return;
        instance.breathUntil = Time.time + Random.Range(0.35f, 0.6f) * Mathf.Clamp(strength, 0.3f, 2f);
        instance.nextBreath = Time.time + Random.Range(2.8f, 4.5f);
        Breathed?.Invoke(mouth);
    }

    /// <summary>Watch this body from now on (something just spawned or thrown that might hit the water within half a second).</summary>
    public static void Watch(Rigidbody rb)
    {
        if (!Ready() || rb == null || !instance.known.Add(rb)) return;
        instance.tracked.Add(new Tracked { rb = rb, seen = true });
    }

    /// <summary>A few bubbles right now (an air pocket, a crack in a sunken chest...).</summary>
    public static void Stream(Vector3 at, int count = 3, float size = 1f)
    {
        if (!Ready() || !ParticleFX.InWater(at, out _)) return;
        for (int i = 0; i < count; i++)
            instance.One(at + Random.insideUnitSphere * 0.04f, RandomSize(0.006f, 0.03f) * size, Vector3.zero);
    }

    // ------------------------------------------------------------------ Setup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ready();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Ready(); };
    }

    static bool Ready()
    {
        if (!Enabled || !Application.isPlaying) return false;
        if (instance != null) return true;
        var go = new GameObject("Bubble FX");
        instance = go.AddComponent<BubbleFX>();
        instance.Build();
        return true;
    }

    static float RandomSize(float min, float max) => Mathf.Lerp(min, max, Mathf.Pow(Random.value, 2.2f));   // mostly small

    static float RiseSpeed(float size) => Mathf.Clamp(0.22f + size * 9f, 0.22f, 0.8f);

    void One(Vector3 pos, float size, Vector3 push)
    {
        var p = new ParticleSystem.EmitParams();
        p.position = pos;
        p.velocity = push + Vector3.up * RiseSpeed(size) * 0.5f;
        p.startSize = size;
        p.startLifetime = 12f;                       // ends at the surface
        p.rotation = Random.value * 360f;
        p.startColor = ParticleFX.Lit(new Color(0.85f, 0.95f, 1f, Random.Range(0.55f, 0.8f)), light);
        bubbles.Emit(p, 1);
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        if (!Enabled) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (Time.time >= nextLight)
        {
            nextLight = Time.time + 0.5f;
            light = Mathf.Max(ParticleFX.SceneBrightness(), 0.25f);
        }

        BreathBubbles(dt);
        BodyBubbles(dt);
        ItemBubbles(dt);
        MoveBubbles(dt);
    }

    void BreathBubbles(float dt)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Transform c = cam.transform;
        bool under = ParticleFX.InWater(c.position + Vector3.up * 0.05f, out _);
        if (under && !headUnder)
        {
            // Going under: a rush of air all around the face, then the first breath a moment later
            Vector3 face = c.position + c.forward * 0.35f - Vector3.up * 0.25f;
            int n = Random.Range(30, 45);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = face + Vector3.Scale(Random.insideUnitSphere, new Vector3(0.5f, 0.35f, 0.5f));
                if (ParticleFX.InWater(p, out _)) One(p, RandomSize(0.006f, 0.04f), Random.insideUnitSphere * 0.4f);
            }
            nextBreath = Time.time + Random.Range(1.5f, 2.5f);
        }
        headUnder = under;
        if (!under) { breathUntil = 0f; return; }

        if (Time.time >= nextBreath) Breath(c.position);
        if (Time.time < breathUntil)
        {
            breathDebt += 38f * dt;
            Vector3 mouth = c.position + c.forward * 0.16f - c.up * 0.09f;
            while (breathDebt >= 1f)
            {
                breathDebt -= 1f;
                One(mouth + Random.insideUnitSphere * 0.025f, RandomSize(0.005f, 0.028f), c.forward * Random.Range(0.1f, 0.3f) + Random.insideUnitSphere * 0.08f);
            }
        }
    }

    void BodyBubbles(float dt)
    {
        float depth = SwimFX.BodyDepth;
        if (depth < 0.9f) return;
        Vector3 v = SwimFX.BodyVelocity;
        float speed = new Vector2(v.x, v.z).magnitude;
        if (speed < 0.4f) return;
        Bounds b = SwimFX.BodyBounds;
        float top = Mathf.Min(b.max.y, SwimFX.WaterLevel - 0.15f);
        if (top <= b.min.y + 0.1f) return;
        bodyDebt += (2.5f + 2.5f * speed) * dt;
        while (bodyDebt >= 1f)
        {
            bodyDebt -= 1f;
            Vector3 p = new Vector3(b.center.x + Random.Range(-1f, 1f) * b.extents.x, Random.Range(b.min.y + 0.1f, top), b.center.z + Random.Range(-1f, 1f) * b.extents.z);
            One(p, RandomSize(0.005f, 0.022f), -v * 0.15f);
        }
    }

    void ItemBubbles(float dt)
    {
        float now = Time.time;
        if (now >= nextScan)
        {
            nextScan = now + 2f;
            tracked.RemoveAll(t => t.rb == null);
            known.RemoveWhere(r => r == null);
            foreach (var rb in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
            {
                if (known.Contains(rb)) continue;
                if (rb.GetComponentInParent<Cube_Player_Movement>() != null) { known.Add(rb); continue; }   // the player: Body bubbles
                known.Add(rb);
                tracked.Add(new Tracked { rb = rb });
            }
        }

        Camera cam = Camera.main;
        Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
        bool check = now >= nextCheck;
        if (check) nextCheck = now + 0.1f;

        for (int i = 0; i < tracked.Count; i++)
        {
            Tracked t = tracked[i];
            if (!check && !t.inWater) continue;   // (~1000 rigidbodies: only the ones in the water need work every frame)
            if (t.rb == null || !t.rb.gameObject.activeInHierarchy) continue;
            // Out of the water and asleep or kinematic (resting stones, animals, held items): it can't have just
            // entered the water, so skip the water test (most of the ~1800 bodies in MAP_Udula).
            if (!t.inWater && t.seen && (t.rb.isKinematic || t.rb.IsSleeping())) continue;
            Vector3 c = t.rb.worldCenterOfMass;
            if (check)
            {
                if ((c - eye).sqrMagnitude > 60f * 60f) { t.inWater = false; continue; }
                bool w = !t.rb.isKinematic && ParticleFX.InWater(c, out _);
                if (!t.seen) { t.seen = true; t.inWater = w; continue; }   // already lying in the water when first noticed: no gulp
                if (w && !t.inWater && now - t.leftTime > 0.4f)
                {
                    if (t.size < 0f) t.size = SizeOf(t.rb);
                    t.enterTime = now;
                    float hit = Mathf.Clamp01(t.rb.linearVelocity.magnitude / 8f);
                    Burst(c, Mathf.Clamp(t.size * 2.5f, 0.15f, 1.2f) * (0.5f + 0.7f * hit), t.size);
                    ItemEnteredWater?.Invoke(c, t.size, t.rb.linearVelocity.magnitude);
                }
                if (!w && t.inWater) t.leftTime = now;
                t.inWater = w;
            }
            if (!t.inWater) continue;

            // The trail while it sinks, dying away to the odd bubble once it settles
            float age = now - t.enterTime;
            if (age > 8f) continue;
            float sinking = Mathf.Clamp01(-t.rb.linearVelocity.y / 1.5f);
            float rate = (4f + 30f * t.size) * (Mathf.Exp(-age / 1.6f) + 0.6f * sinking) + (age < 6f ? 0.4f : 0f);
            t.debt += rate * dt;
            while (t.debt >= 1f)
            {
                t.debt -= 1f;
                Vector3 p = c + Vector3.Scale(Random.insideUnitSphere, Vector3.one * t.size * 0.6f) + Vector3.up * t.size * 0.4f;
                if (ParticleFX.InWater(p, out _)) One(p, RandomSize(0.005f, 0.012f + 0.04f * Mathf.Clamp01(t.size * 2f)), Vector3.zero);
            }
        }
    }

    static float SizeOf(Rigidbody rb)
    {
        bool any = false;
        Bounds b = default;
        foreach (var col in rb.GetComponentsInChildren<Collider>())
        {
            if (col.isTrigger) continue;
            if (!any) { b = col.bounds; any = true; } else b.Encapsulate(col.bounds);
        }
        return any ? Mathf.Clamp(b.extents.magnitude, 0.05f, 1f) : 0.15f;
    }

    // Bubbles: wobble up (the noise module), speeding to their own rise speed, and pop at the surface
    void MoveBubbles(float dt)
    {
        int n = bubbles.particleCount;
        if (n == 0) return;
        n = bubbles.GetParticles(buffer);
        OceanSurface ocean = OceanSurface.Instance;
        bool oceanOn = ocean != null && ocean.isActiveAndEnabled;
        float pull = 1f - Mathf.Exp(-dt * 2.5f);
        int popped = 0;
        for (int i = 0; i < n; i++)
        {
            Vector3 pos = buffer[i].position;
            float size = buffer[i].startSize;
            Vector3 v = buffer[i].velocity;
            buffer[i].velocity = Vector3.Lerp(v, Vector3.up * RiseSpeed(size), pull);

            // Where's the surface above it?
            float y;
            WaterBody pond = WaterBody.FindAt(pos, 0.05f);
            if (pond != null) y = pond.SurfaceHeight;
            else if (oceanOn && ocean.ContainsXZ(pos))
            {
                if (pos.y < ocean.SeaLevel - 2f) continue;           // well under even the deepest wave trough
                y = ocean.GetWaterHeight(pos);
            }
            else { buffer[i].remainingLifetime = 0f; continue; }     // drifted out of the water

            if (pos.y < y - size * 0.5f) continue;
            buffer[i].remainingLifetime = 0f;
            if (popped++ < 12)
            {
                var p = new ParticleSystem.EmitParams();
                p.position = new Vector3(pos.x, y + 0.015f, pos.z);
                p.velocity = Vector3.zero;
                p.startSize = Mathf.Clamp(size * 7f, 0.06f, 0.35f);
                p.startLifetime = Random.Range(0.35f, 0.6f);
                p.rotation3D = new Vector3(90f, Random.value * 360f, 0f);
                p.startColor = ParticleFX.Lit(new Color(0.9f, 0.95f, 1f, 0.45f), light);
                pops.Emit(p, 1);
                if (size > 0.03f && Time.time >= nextPopRipple)
                {
                    nextPopRipple = Time.time + 0.12f;
                    ParticleFX.Ripple(p.position, 0.08f);
                }
            }
        }
        bubbles.SetParticles(buffer, n);
    }

    // ------------------------------------------------------------------ Systems

    void Build()
    {
        if (quad == null) quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        var mat = ParticleFX.GetMaterial("FX Bubble", BubbleTexture(), 0f);
        ParticleFX.SetCameraFade(mat, 0.03f, 0.09f);
        bubbles = ParticleFX.NewSystem("Bubbles", transform, mat, buffer.Length);
        var noise = bubbles.noise;
        noise.enabled = true;
        noise.strength = 0.35f;                       // the side-to-side wobble
        noise.frequency = 1.6f;
        noise.scrollSpeed = 0.6f;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Medium;
        var sz = bubbles.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.6f, 0.05f, 1f, 0.4f, 1.3f, 1f, 1.6f);   // pops in, grows as the water above gets less
        var col = bubbles.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.02f, 0.95f);

        // Pops: tiny rings where they break the surface
        var popMat = ParticleFX.GetMaterial("FX Bubble Pop", RainRippleFX.RingTexture(), 0f);
        popMat.SetFloat("_Cull", 0f);
        pops = ParticleFX.NewSystem("Bubble Pops", transform, popMat, 200);
        var main = pops.main;
        main.startRotation3D = true;
        var r = pops.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        sz = pops.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.15f, 0.4f, 0.7f, 1f, 1f);
        col = pops.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.02f, 0.1f);
    }

    static Texture2D BubbleTexture()
    {
        if (bubbleTexture != null) return bubbleTexture;
        bubbleTexture = new Texture2D(BubbleSize, BubbleSize, TextureFormat.RGBA32, true) { name = "FX Bubble", wrapMode = TextureWrapMode.Clamp };
        bubbleTexture.SetPixels32(BubblePixels());
        bubbleTexture.Apply(true, true);
        return bubbleTexture;
    }

    internal const int BubbleSize = 64;

    // A see-through bubble: a bright rim (light bending at the edge), a clear middle, a sharp highlight
    // top-left and a softer one bottom-right
    internal static Color32[] BubblePixels()
    {
        var px = new Color32[BubbleSize * BubbleSize];
        for (int y = 0; y < BubbleSize; y++)
        for (int x = 0; x < BubbleSize; x++)
        {
            float u = (x + 0.5f) / BubbleSize * 2f - 1f, v = (y + 0.5f) / BubbleSize * 2f - 1f;
            float rr = Mathf.Sqrt(u * u + v * v);
            float rim = Mathf.Exp(-Mathf.Pow((rr - 0.84f) / 0.08f, 2f));
            float inner = 0.12f * ParticleFX.Smooth(0.3f, 0.8f, rr);
            float hx = u + 0.34f, hy = v - 0.36f;
            float glint = Mathf.Exp(-(hx * hx + hy * hy) / 0.012f);
            float gx = u - 0.3f, gy = v + 0.34f;
            float back = 0.35f * Mathf.Exp(-(gx * gx * 0.6f + gy * gy) / 0.02f);
            float a = (rim * 0.85f + inner + glint + back) * (1f - ParticleFX.Smooth(0.93f, 1f, rr));
            px[y * BubbleSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
        }
        return px;
    }
}
