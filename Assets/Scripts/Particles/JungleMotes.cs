using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Jungle air: tiny dust motes and slightly bigger, warm pollen grains hang around the camera and drift slowly on
/// the breeze. Each one checks now and then whether the sun reaches it. In the shade they are almost invisible;
/// in a shaft of sunlight coming through a gap in the leaves they light up and glitter. So under the trees and in
/// clearings you see sunbeams full of floating specks, the way real forest air looks.
///
/// How many there are follows the place and the time:
///   - Under and among trees (rays go up around you and count how many hit leaves): full amount.
///   - Open beach / bare ground: only a few.
///   - Night: the dust is gone (no sun to light it), a few faint pollen grains stay.
///   - Rain washes the air: fewer while it rains.
///   - Under water: none (the underwater motes take over).
/// They stay put in the world, so they stream past as you walk.
///
/// Nothing to set up: it starts by itself. To look at it anywhere (full amount, ignoring trees and time):
/// Tools > Particles > Toggle Jungle Motes Preview.
/// </summary>
public class JungleMotes : MonoBehaviour
{
    public static bool Enabled = true;

    /// <summary>Full amount everywhere, day or night (Tools > Particles > Toggle Jungle Motes Preview).</summary>
    public static bool Preview;

    const float Half = 8f;                        // the box of air around the camera they fill (16 m across)
    const int DustCount = 750, PollenCount = 200;
    const int SunChecksPerFrame = 90;             // sun raycasts per frame, shared round the motes
    const float CanopyRadius = 20f;               // how far around you to look for trees
    const int CanopySamples = 32;

    static JungleMotes instance;
    static bool hooked;

    ParticleSystem dust, pollen;
    readonly ParticleSystem.Particle[] dustBuf = new ParticleSystem.Particle[DustCount];
    readonly ParticleSystem.Particle[] pollenBuf = new ParticleSystem.Particle[PollenCount];
    readonly float[] dustSun = new float[DustCount], dustSunTarget = new float[DustCount];
    readonly float[] pollenSun = new float[PollenCount], pollenSunTarget = new float[PollenCount];
    int dustCheck, pollenCheck;
    bool seeded;

    // Surroundings
    readonly bool[] canopyHits = new bool[CanopySamples];
    int canopyNext;
    float canopy;                                 // 0 open .. 1 deep forest (smoothed)
    float density, fade;
    float shadeLight = 0.5f, nextEnv;
    Color sunColor = Color.white;
    Vector3 toSun = Vector3.up;
    float sunUp;                                  // 0 = sun down .. 1 = sun well up
    RainController rain;
    Terrain terrain;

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
        var go = new GameObject("Jungle Motes");
        instance = go.AddComponent<JungleMotes>();
        instance.Build();
        instance.FindScene();
    }

    void FindScene()
    {
        rain = FindFirstObjectByType<RainController>();
        terrain = Terrain.activeTerrain;
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;

        if (Time.time >= nextEnv)
        {
            nextEnv = Time.time + 0.25f;
            UpdateSurroundings(eye);
        }
        SampleCanopy(eye, 2);

        bool under = ParticleFX.InWater(eye + Vector3.up * 0.02f, out _);
        float target = Enabled && !under ? (Preview ? 1f : density) : 0f;
        fade = Mathf.MoveTowards(fade, target, Time.deltaTime / 2.5f);   // changes slowly as you walk in and out of the trees
        if (fade <= 0.001f)
        {
            if (seeded) { dust.Clear(); pollen.Clear(); seeded = false; }
            return;
        }
        if (!seeded) { Seed(eye); seeded = true; }

        // A light breeze that wanders about, plus slow rising and sinking air
        float t = Time.time * 0.05f;
        Vector3 breeze = new Vector3(Mathf.PerlinNoise(t, 1.3f) - 0.5f, (Mathf.PerlinNoise(5.1f, t) - 0.5f) * 0.25f, Mathf.PerlinNoise(t, 9.7f) - 0.5f) * 0.35f;
        Vector3 step = breeze * Time.deltaTime;

        float sunOn = Preview ? Mathf.Max(sunUp, 0.6f) : sunUp;
        CheckSun(dustBuf, dust, dustSunTarget, ref dustCheck, SunChecksPerFrame * 3 / 4);
        CheckSun(pollenBuf, pollen, pollenSunTarget, ref pollenCheck, SunChecksPerFrame / 4);

        // Dust: only really there in the sun (glitter); a faint haze of it in the shade
        Keep(dust, dustBuf, dustSun, dustSunTarget, eye, step, new Color(1f, 0.96f, 0.86f), 0.06f, 0.95f, sunOn, 1f);
        // Pollen: warmer, a bit bigger, still seen in the shade, glows in the sun
        Keep(pollen, pollenBuf, pollenSun, pollenSunTarget, eye, step * 0.7f, new Color(1f, 0.9f, 0.55f), 0.35f, 0.9f, sunOn, Preview ? 1f : Mathf.Lerp(0.3f, 1f, sunUp));
    }

    // Light, sun direction, rain, how much forest is around
    void UpdateSurroundings(Vector3 eye)
    {
        shadeLight = Mathf.Max(ParticleFX.SceneBrightness(), 0.12f);
        Light s = RenderSettings.sun;
        if (s != null && s.isActiveAndEnabled)
        {
            toSun = -s.transform.forward;
            sunUp = Mathf.Clamp01((toSun.y - 0.03f) * 5f) * Mathf.Clamp01(s.intensity);
            sunColor = s.color * Mathf.Clamp(s.intensity, 0.6f, 1.3f);
        }
        else sunUp = 0f;

        int hits = 0;
        for (int i = 0; i < CanopySamples; i++) if (canopyHits[i]) hits++;
        float cover = (float)hits / CanopySamples;
        canopy = Mathf.MoveTowards(canopy, cover, 0.25f * 0.5f);

        float forest = Mathf.Lerp(0.12f, 1f, ParticleFX.Smooth(0.05f, 0.45f, canopy));   // a few even in the open
        float day = Mathf.Lerp(0.35f, 1f, sunUp);
        float wet = rain != null ? 1f - 0.75f * Mathf.Clamp01(rain.VisibleIntensity) : 1f;
        density = forest * day * wet;
    }

    // Rays straight up from random spots around you: hitting leaves/branches above = forest
    void SampleCanopy(Vector3 eye, int count)
    {
        for (int k = 0; k < count; k++)
        {
            Vector2 r = Random.insideUnitCircle * CanopyRadius;
            Vector3 from = new Vector3(eye.x + r.x, eye.y + 1.5f, eye.z + r.y);
            canopyHits[canopyNext] = Physics.Raycast(from, Vector3.up, 45f, ~(1 << 2), QueryTriggerInteraction.Ignore);
            canopyNext = (canopyNext + 1) % CanopySamples;
        }
    }

    // A few motes per frame ask "can I see the sun from here?" (the rest keep their last answer)
    void CheckSun(ParticleSystem.Particle[] buf, ParticleSystem ps, float[] sunTarget, ref int next, int count)
    {
        int n = Mathf.Min(ps.particleCount, buf.Length);
        if (n == 0 || sunUp <= 0f && !Preview) return;
        for (int k = 0; k < count; k++)
        {
            next = (next + 1) % n;
            Vector3 p = buf[next].position;
            sunTarget[next] = Physics.Raycast(p, toSun, 120f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? 0f : 1f;
        }
    }

    void Seed(Vector3 eye)
    {
        Fill(dust, dustBuf, dustSun, dustSunTarget, eye, 0.006f, 0.016f);
        Fill(pollen, pollenBuf, pollenSun, pollenSunTarget, eye, 0.018f, 0.042f);
        dustCheck = pollenCheck = 0;
    }

    void Fill(ParticleSystem ps, ParticleSystem.Particle[] buf, float[] sun, float[] sunTarget, Vector3 eye, float minSize, float maxSize)
    {
        for (int i = 0; i < buf.Length; i++)
        {
            buf[i].position = eye + new Vector3(Random.Range(-Half, Half), Random.Range(-Half, Half), Random.Range(-Half, Half));
            buf[i].velocity = Random.insideUnitSphere * 0.03f;
            buf[i].startSize = Mathf.Lerp(minSize, maxSize, Mathf.Pow(Random.value, 2f));
            buf[i].startLifetime = buf[i].remainingLifetime = 100000f;
            buf[i].rotation = Random.value * 360f;
            buf[i].randomSeed = (uint)Random.Range(0, int.MaxValue);
            buf[i].startColor = new Color32(255, 255, 255, 0);
            sun[i] = 0f;
            sunTarget[i] = 0f;
        }
        ps.SetParticles(buf, buf.Length);
        if (!ps.isPlaying) ps.Play();                       // so the noise drift runs on these hand-placed particles
    }

    // Drift; anything that leaves the box comes back on the far side (faded out there, so you never see it jump);
    // fade with distance, hide inside the ground and under water; brighten in the sun.
    void Keep(ParticleSystem ps, ParticleSystem.Particle[] buf, float[] sun, float[] sunTarget, Vector3 eye, Vector3 step,
              Color tint, float shadeAlpha, float sunAlpha, float sunOn, float amount)
    {
        int n = ps.GetParticles(buf);
        float blend = 1f - Mathf.Exp(-Time.deltaTime * 2.5f);      // motes drift in and out of a beam softly
        float thin = fade * amount;
        var ocean = OceanSurface.Instance;
        Vector3 terrainPos = terrain != null ? terrain.GetPosition() : Vector3.zero;

        for (int i = 0; i < n; i++)
        {
            Vector3 p = buf[i].position + step;
            Vector3 d = p - eye;
            bool wrapped = false;
            if (d.x > Half) { p.x -= 2f * Half; wrapped = true; } else if (d.x < -Half) { p.x += 2f * Half; wrapped = true; }
            if (d.y > Half) { p.y -= 2f * Half; wrapped = true; } else if (d.y < -Half) { p.y += 2f * Half; wrapped = true; }
            if (d.z > Half) { p.z -= 2f * Half; wrapped = true; } else if (d.z < -Half) { p.z += 2f * Half; wrapped = true; }
            buf[i].position = p;
            if (wrapped) sun[i] = sunTarget[i] = 0f;                  // re-checked soon; starts dark so it never pops

            sun[i] += (sunTarget[i] * sunOn - sun[i]) * blend;

            float dist = (p - eye).magnitude;
            float a = 1f - ParticleFX.Smooth(Half * 0.5f, Half * 0.95f, dist);
            a *= ParticleFX.Smooth(0.15f, 0.6f, dist);                 // not right in your eye
            if (terrain != null && p.y < terrain.SampleHeight(p) + terrainPos.y + 0.05f) a = 0f;
            if (ocean != null && p.y < ocean.SeaLevel + 0.1f && ocean.ContainsXZ(p)) a = 0f;

            // Thin out by hiding some motes completely (rather than dimming them all): fewer specks, each still crisp
            float r = (buf[i].randomSeed % 1000) / 1000f;
            a *= Mathf.Clamp01((thin - r) * 8f);

            float s = sun[i];
            float twinkle = 0.75f + 0.25f * Mathf.Sin(Time.time * (1.5f + r * 3f) + r * 40f);   // glints as it turns
            a *= Mathf.Lerp(shadeAlpha, sunAlpha * twinkle, s);
            Color lit = Color.Lerp(ParticleFX.Lit(tint, shadeLight), tint * sunColor * 1.15f, s);
            lit.a = Mathf.Clamp01(a);
            buf[i].startColor = lit;
            buf[i].remainingLifetime = 100000f;
        }
        ps.SetParticles(buf, n);
    }

    void Build()
    {
        var dustMat = ParticleFX.GetMaterial("FX Jungle Dust", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(dustMat, 1.4f);                         // sunlit dust glitters (adds light)
        ParticleFX.SetCameraFade(dustMat, 0.15f, 0.5f);
        dust = ParticleFX.NewSystem("Dust Motes", transform, dustMat, DustCount);
        Drift(dust, 0.1f);

        var pollenMat = ParticleFX.GetMaterial("FX Jungle Pollen", ParticleFX.GlowTexture(), 0f);
        ParticleFX.SetCameraFade(pollenMat, 0.2f, 0.6f);
        pollen = ParticleFX.NewSystem("Pollen", transform, pollenMat, PollenCount);
        Drift(pollen, 0.07f);
    }

    // Each mote also wanders on its own little air currents
    static void Drift(ParticleSystem ps, float strength)
    {
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = strength;
        noise.frequency = 0.5f;
        noise.scrollSpeed = 0.12f;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Medium;
    }
}
