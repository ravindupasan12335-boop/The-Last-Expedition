using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Rain landing on water: every drop makes a small ring on the surface (the sea, ponds, puddles: Water Body),
/// quick and crisp at first, then wider and fainter, with one or two thinner rings trailing inside it.
/// Close to you, some drops also throw a tiny crown of droplets and a little jet that pops up in the middle.
///
/// Only where rain can actually reach the water: nothing under a roof, a tree or a rock overhang, and never on
/// land. It covers the water around the camera (more rings close by, where you can see them), so it costs the
/// same whether you stand by a puddle or look out over the sea.
///
/// There's no rain yet. The rain/weather code only has to set RainRippleFX.Intensity (0 = dry, 1 = heavy rain),
/// and fade it in and out with the rain. Nothing else to set up.
/// To see it now: Play mode, Tools > Particles > Test Rain Ripples (Light / Heavy / Stop).
/// </summary>
public class RainRippleFX : MonoBehaviour
{
    /// <summary>How hard it's raining on the water: 0 dry .. 1 heavy rain. Set by the weather.</summary>
    public static float Intensity
    {
        get => intensity;
        set { intensity = Mathf.Clamp01(value); if (intensity > 0f && Application.isPlaying) Ensure(); }
    }

    public static bool Enabled = true;

    /// <summary>Rain drops per second landing on the water around the camera at full intensity.</summary>
    public static float DropsPerSecond = 900f;

    /// <summary>How far from the camera the rings are made (metres).</summary>
    public static float Radius = 16f;

    /// <summary>Rain drops landing per square metre per second (set by the RainController, so the rings match the falling
    /// drops exactly). Below 0 = not set: use Drops Per Second instead.</summary>
    public static float DropsPerSquareMetre = -1f;

    /// <summary>The rain's strength (0..1) and how many drops land per square metre per second.</summary>
    public static void SetRain(float strength, float dropsPerSquareMetre)
    {
        DropsPerSquareMetre = dropsPerSquareMetre;
        Intensity = strength;
    }

    static float intensity;
    static float current;              // what's used this frame (the test override or the rain)

    /// <summary>Test Rain Ripples menu: 0..1 overrides the rain (-1 = off, follow the real rain).</summary>
    public static float TestIntensity = -1f;
    static RainRippleFX instance;
    static bool hooked;
    static Mesh quad;
    static Texture2D ringTexture;

    ParticleSystem rings, crowns, jets;
    float debt, light = 0.6f, nextLight;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { intensity = 0f; instance = null; DropsPerSquareMetre = -1f; TestIntensity = -1f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying && intensity > 0f) Ensure(); };
    }

    static void Ensure()
    {
        if (instance != null) return;
        var go = new GameObject("Rain Ripple FX");
        instance = go.AddComponent<RainRippleFX>();
        instance.Build();
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        current = TestIntensity >= 0f ? TestIntensity : intensity;
        if (!Enabled || current <= 0.001f) { debt = 0f; return; }
        Camera cam = Camera.main;
        if (cam == null) return;
        if (Time.time >= nextLight)
        {
            nextLight = Time.time + 0.5f;
            light = Mathf.Max(ParticleFX.SceneBrightness(), 0.25f);
        }

        // One ring for every drop landing on the water around the camera (when the rain tells us its drop count);
        // otherwise light rain is sparse rings and heavy rain far denser
        bool matched = TestIntensity < 0f && DropsPerSquareMetre >= 0f;
        float rate = matched ? DropsPerSquareMetre * Mathf.PI * Radius * Radius : DropsPerSecond * current * (0.35f + 0.65f * current);
        debt += rate * Time.deltaTime;
        int n = Mathf.Min((int)debt, 250);
        debt -= (int)debt;

        Vector3 c = cam.transform.position;
        for (int i = 0; i < n; i++)
        {
            // Matched: spread evenly over the water like the real drops. Else uniform in distance (more close by)
            float r = Radius * (matched ? Mathf.Sqrt(Random.value) : Random.value);
            float a = Random.value * Mathf.PI * 2f;
            Vector3 p = new Vector3(c.x + Mathf.Cos(a) * r, c.y, c.z + Mathf.Sin(a) * r);
            if (!WaterSurface(p, out float y)) continue;
            p.y = y;
            if (Covered(p)) continue;
            Drop(p, r);
        }
    }

    void Drop(Vector3 at, float distance)
    {
        var p = new ParticleSystem.EmitParams();
        float big = Random.value;                       // most drops are small, a few are fat
        float size = Mathf.Lerp(0.18f, 0.55f, big * big) * Mathf.Lerp(0.8f, 1.2f, current);
        Color ring = ParticleFX.Lit(new Color(0.88f, 0.93f, 1f, Random.Range(0.35f, 0.55f)), light);

        p.position = at + Vector3.up * 0.02f;
        p.velocity = Vector3.zero;
        p.startSize = size;
        p.startLifetime = Random.Range(0.55f, 0.85f) * Mathf.Lerp(0.9f, 1.3f, big);
        p.rotation3D = new Vector3(90f, Random.value * 360f, 0f);
        p.startColor = ring;
        rings.Emit(p, 1);
        // A second, smaller ring right behind it on bigger drops
        if (big > 0.55f)
        {
            p.startSize = size * Random.Range(0.5f, 0.65f);
            p.startLifetime *= 0.8f;
            ring.a *= 0.7f;
            p.startColor = ring;
            rings.Emit(p, 1);
        }

        // Close by: the splash of the drop itself
        if (distance > 9f || Random.value > 0.45f) return;
        Color water = ParticleFX.Lit(new Color(0.9f, 0.95f, 1f, 0.8f), light);
        int k = Random.Range(2, 5);
        for (int i = 0; i < k; i++)
        {
            float ang = Random.value * Mathf.PI * 2f;
            p.position = at + Vector3.up * 0.01f;
            p.velocity = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * Random.Range(0.25f, 0.6f) + Vector3.up * Random.Range(0.6f, 1.1f);
            p.startSize = Random.Range(0.006f, 0.012f);
            p.startLifetime = Random.Range(0.18f, 0.28f);
            p.startColor = water;
            crowns.Emit(p, 1);
        }
        // The little jet that pops back up in the middle
        if (Random.value < 0.5f)
        {
            p.position = at + Vector3.up * 0.01f;
            p.velocity = Vector3.up * Random.Range(0.7f, 1.2f);
            p.startSize = Random.Range(0.01f, 0.018f);
            p.startLifetime = Random.Range(0.16f, 0.22f);
            p.startColor = water;
            jets.Emit(p, 1);
        }
    }

    // ------------------------------------------------------------------ Where the water is

    /// <summary>Open water at this x/z: a pond or puddle (Water Body), else the sea (not land).</summary>
    static bool WaterSurface(Vector3 p, out float y)
    {
        var bodies = WaterBody.All;
        bool found = false;
        y = float.MinValue;
        for (int i = 0; i < bodies.Count; i++)
        {
            WaterBody w = bodies[i];
            if (w != null && w.isActiveAndEnabled && w.ContainsXZ(p) && w.SurfaceHeight > y) { y = w.SurfaceHeight; found = true; }
        }
        if (found) return true;

        OceanSurface ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p))
        {
            if (ocean.HasShoreMap && ocean.GetSeabedDepth(p) <= 0f) return false;      // the island
            y = ocean.GetWaterHeight(p);
            return true;
        }
        return false;
    }

    /// <summary>Is something between the sky and this spot (a roof, a tree, a rock, or the ground itself)?</summary>
    static bool Covered(Vector3 p)
    {
        const float Sky = 40f;
        return Physics.Raycast(p + Vector3.up * Sky, Vector3.down, Sky - 0.05f, ~(1 << 2), QueryTriggerInteraction.Ignore);
    }

    // ------------------------------------------------------------------ Systems

    void Build()
    {
        if (quad == null) quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // Rings: flat on the water, racing out and slowing, fading as they spread
        var ringMat = ParticleFX.GetMaterial("FX Rain Ring", RingTexture(), 0f);
        ringMat.SetFloat("_Cull", 0f);
        ParticleFX.SetCameraFade(ringMat, 0.2f, 0.6f);
        rings = ParticleFX.NewSystem("Rain Rings", transform, ringMat, 5000);
        var main = rings.main;
        main.startRotation3D = true;
        var r = rings.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        var sz = rings.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.12f, 0.35f, 0.65f, 1f, 1f);
        var col = rings.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.02f, 0.12f);

        // Crowns and jets: tiny droplets, stretched as they fly
        var dropMat = ParticleFX.GetMaterial("FX Rain Splash", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(dropMat, 0.05f, 0.2f);
        crowns = Droplets("Rain Crowns", dropMat, 600);
        jets = Droplets("Rain Jets", dropMat, 200);
    }

    ParticleSystem Droplets(string name, Material mat, int max)
    {
        var ps = ParticleFX.NewSystem(name, transform, mat, max);
        var main = ps.main;
        main.gravityModifier = 1f;
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f;
        r.lengthScale = 1.2f;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 1f, 1f, 0.5f);
        return ps;
    }

    // A crisp leading ring with two thinner, fainter ones trailing inside it (the ripple train of a drop)
    internal static Texture2D RingTexture()
    {
        if (ringTexture != null) return ringTexture;
        var px = RingPixels();
        ringTexture = new Texture2D(RingSize, RingSize, TextureFormat.RGBA32, true) { name = "FX Rain Ring", wrapMode = TextureWrapMode.Clamp };
        ringTexture.SetPixels32(px);
        ringTexture.Apply(true, true);
        return ringTexture;
    }

    internal const int RingSize = 128;

    internal static Color32[] RingPixels()
    {
        var px = new Color32[RingSize * RingSize];
        for (int y = 0; y < RingSize; y++)
        for (int x = 0; x < RingSize; x++)
        {
            float u = (x + 0.5f) / RingSize * 2f - 1f, v = (y + 0.5f) / RingSize * 2f - 1f;
            float rr = Mathf.Sqrt(u * u + v * v);
            // Each ring: a bright crest with a slightly darker-looking (fainter) trough just inside
            float a = Mathf.Exp(-Mathf.Pow((rr - 0.9f) / 0.035f, 2f))
                    + 0.45f * Mathf.Exp(-Mathf.Pow((rr - 0.76f) / 0.028f, 2f))
                    + 0.2f * Mathf.Exp(-Mathf.Pow((rr - 0.64f) / 0.024f, 2f))
                    + 0.06f * Mathf.Exp(-Mathf.Pow((rr - 0.82f) / 0.12f, 2f));   // a faint sheen between them
            a *= 1f - ParticleFX.Smooth(0.95f, 1f, rr);
            px[y * RingSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
        }
        return px;
    }
}
