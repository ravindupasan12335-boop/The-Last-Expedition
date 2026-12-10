using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Underwater, the water is never empty: tiny pale specks of plankton and soft grey-brown flakes of sediment
/// hang all around the camera, drifting slowly with a gentle current (the flakes slowly sinking, everything
/// wobbling a little). They stay put in the world, so when you move they stream past: that's what gives the sense
/// of speed and of being inside the water. Faded in the distance, never above the surface, gone the moment the
/// camera comes out (and back the moment it goes under). Works in the sea and in Water Body ponds.
///
/// Nothing to set up. To see it: put the camera under water, or Tools > Particles > Toggle Underwater Motes Preview
/// to see them in the air around you (for a look without diving).
/// </summary>
public class UnderwaterMotes : MonoBehaviour
{
    public static bool Enabled = true;

    /// <summary>Show them even with the camera out of the water (Tools > Particles > Toggle Underwater Motes Preview).</summary>
    public static bool Preview;

    const float Half = 7f;                    // the box of water around the camera they fill (14 m across)
    const int SpeckCount = 520, FlakeCount = 150;

    static UnderwaterMotes instance;
    static bool hooked;

    ParticleSystem specks, flakes;
    readonly ParticleSystem.Particle[] speckBuf = new ParticleSystem.Particle[SpeckCount];
    readonly ParticleSystem.Particle[] flakeBuf = new ParticleSystem.Particle[FlakeCount];
    bool seeded;
    float fade, light = 0.6f, nextLight;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; Preview = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Ensure(); };
    }

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("Underwater Motes");
        instance = go.AddComponent<UnderwaterMotes>();
        instance.Build();
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        float surface = float.PositiveInfinity;
        bool under = false;
        if (Enabled && cam != null)
        {
            under = ParticleFX.InWater(cam.transform.position + Vector3.up * 0.02f, out surface);
            if (!under && Preview) { under = true; surface = float.PositiveInfinity; }
        }
        fade = Mathf.MoveTowards(fade, under ? 1f : 0f, Time.deltaTime / (under ? 0.5f : 0.15f));
        if (fade <= 0f || cam == null)
        {
            if (seeded) { specks.Clear(); flakes.Clear(); seeded = false; }
            return;
        }
        Vector3 eye = cam.transform.position;
        if (!seeded) { Seed(eye); seeded = true; }

        if (Time.time >= nextLight)
        {
            nextLight = Time.time + 0.5f;
            light = Mathf.Max(ParticleFX.SceneBrightness(), 0.15f) * 0.8f;   // a little dimmer down there
        }

        // A slow current that wanders around, shared by everything (it's the water moving)
        float t = Time.time * 0.04f;
        Vector3 current = new Vector3(Mathf.PerlinNoise(t, 3.1f) - 0.5f, (Mathf.PerlinNoise(7.7f, t) - 0.5f) * 0.3f, Mathf.PerlinNoise(t, 11.3f) - 0.5f) * 0.14f;
        Vector3 step = current * Time.deltaTime;

        Keep(specks, speckBuf, eye, surface, step, new Color(0.78f, 0.88f, 0.82f), 0.3f, 0.55f);
        Keep(flakes, flakeBuf, eye, surface, step, new Color(0.58f, 0.56f, 0.48f), 0.2f, 0.4f);
    }

    void Seed(Vector3 eye)
    {
        Fill(specks, speckBuf, eye, 0.007f, 0.02f, 0f);
        Fill(flakes, flakeBuf, eye, 0.025f, 0.07f, -0.025f);
    }

    void Fill(ParticleSystem ps, ParticleSystem.Particle[] buf, Vector3 eye, float minSize, float maxSize, float sink)
    {
        for (int i = 0; i < buf.Length; i++)
        {
            buf[i].position = eye + new Vector3(Random.Range(-Half, Half), Random.Range(-Half, Half), Random.Range(-Half, Half));
            buf[i].velocity = Random.insideUnitSphere * 0.025f + Vector3.up * sink * Random.Range(0.5f, 1.5f);
            buf[i].startSize = Mathf.Lerp(minSize, maxSize, Mathf.Pow(Random.value, 2f));
            buf[i].startLifetime = buf[i].remainingLifetime = 100000f;
            buf[i].rotation = Random.value * 360f;
            buf[i].angularVelocity = Random.Range(-20f, 20f);
            buf[i].randomSeed = (uint)Random.Range(0, int.MaxValue);
            buf[i].startColor = new Color32(255, 255, 255, 0);
        }
        ps.SetParticles(buf, buf.Length);
        if (!ps.isPlaying) ps.Play();                       // so the wobble and drift run on these hand-placed particles
    }

    // Drift with the current; anything that leaves the box comes back in on the far side (where it's faded out,
    // so you never see it jump); fade with distance and above the surface
    void Keep(ParticleSystem ps, ParticleSystem.Particle[] buf, Vector3 eye, float surface, Vector3 step, Color tint, float minAlpha, float maxAlpha)
    {
        int n = ps.GetParticles(buf);
        for (int i = 0; i < n; i++)
        {
            Vector3 p = buf[i].position + step;
            Vector3 d = p - eye;
            if (d.x > Half) p.x -= 2f * Half; else if (d.x < -Half) p.x += 2f * Half;
            if (d.y > Half) p.y -= 2f * Half; else if (d.y < -Half) p.y += 2f * Half;
            if (d.z > Half) p.z -= 2f * Half; else if (d.z < -Half) p.z += 2f * Half;
            buf[i].position = p;

            float dist = (p - eye).magnitude;
            float a = 1f - ParticleFX.Smooth(Half * 0.45f, Half * 0.95f, dist);
            if (p.y > surface - 0.05f) a = 0f;
            a *= Mathf.Lerp(minAlpha, maxAlpha, (buf[i].randomSeed % 1000) / 1000f) * fade;
            Color c = ParticleFX.Lit(tint, light);
            c.a = a;
            buf[i].startColor = c;
            buf[i].remainingLifetime = 100000f;
        }
        ps.SetParticles(buf, n);
    }

    void Build()
    {
        var speckMat = ParticleFX.GetMaterial("FX Underwater Specks", ParticleFX.GlowTexture(), 0f);
        ParticleFX.SetCameraFade(speckMat, 0.1f, 0.35f);
        specks = ParticleFX.NewSystem("Plankton", transform, speckMat, SpeckCount);
        Wobble(specks, 0.12f);

        var flakeMat = ParticleFX.GetMaterial("FX Underwater Sediment", ParticleFX.PuffAtlas(), 0f);
        ParticleFX.SetCameraFade(flakeMat, 0.15f, 0.5f);
        flakes = ParticleFX.NewSystem("Sediment", transform, flakeMat, FlakeCount);
        ParticleFX.UseAtlas(flakes, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        Wobble(flakes, 0.08f);
    }

    static void Wobble(ParticleSystem ps, float strength)
    {
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = strength;
        noise.frequency = 0.6f;
        noise.scrollSpeed = 0.15f;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Medium;
    }
}
