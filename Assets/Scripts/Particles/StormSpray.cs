using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Storm spray on the open sea. When the wind gets up in bad weather, the sea in front of you turns white-capped and
/// the wind tears spray off it (this only adds particles: the waves themselves don't change).
///   Whitecaps     patches of white foam that break on the water here and there and fade, riding the waves
///   Foam streaks  long lines of foam lying along the wind, like a real gale sea
///   Spindrift     spray ripped off the crests and flung downwind in streaks, falling back as it goes
///   Spray mist    salty haze blowing low over the water
/// Strength: thunderstorm full, dry thunder strong (all wind), plain rain a little, a sand gust a little; it builds up
/// and dies down slowly with the weather. Blows the way the clouds go (the same wind the rain uses).
/// Only on proper sea (not the shallows the shore foam handles, not ponds), 10 - 100 m in front of you.
///
/// Nothing to set up. Test: Tools > Weather > Start Thunderstorm Now, or Tools > Particles > Toggle Storm Spray Preview
/// (full storm spray now, any weather). Status: Tools > Particles > Storm Spray Status.
/// </summary>
public class StormSpray : MonoBehaviour
{
    public static bool Enabled = true;
    /// <summary>Full storm spray now, whatever the weather.</summary>
    public static bool Preview;

    const float Near = 10f, Far = 100f;
    const float ViewCone = 70f;
    const float MinDepth = 1.5f;       // sea at least this deep (shallower: the shore foam's job)
    const float Lift = 0.06f;

    static StormSpray instance;
    static bool hooked;

    ParticleSystem caps, streaks, drift, mist;
    ParticleSystem.Particle[] buffer;
    DynamicSkyController sky;
    float strength, budget, nextEnv, target;
    Vector3 wind = new Vector3(1f, 0f, 0.3f).normalized;
    string why = "-";
    int spotsTried, spotsSea;

    /// <summary>0..1 how stormy the sea spray is now.</summary>
    public static float Strength => instance != null ? instance.strength : 0f;

    /// <summary>For the status menu.</summary>
    public static string Status()
    {
        if (instance == null) return "not running";
        var s = instance;
        return "storm spray " + Mathf.RoundToInt(s.strength * 100f) + "% (" + s.why + "), wind towards " + s.wind.ToString("F2")
             + ", whitecaps now " + s.caps.particleCount + ", foam streaks " + s.streaks.particleCount + ", spray " + s.drift.particleCount
             + ", open sea in " + (s.spotsTried > 0 ? Mathf.RoundToInt(100f * s.spotsSea / s.spotsTried) + "%" : "-") + " of the spots in front of you"
             + (OceanSurface.Instance == null ? " (no ocean in the scene!)" : "");
    }

    // ------------------------------------------------------------------ Setup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; Preview = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) { Ensure(); if (instance != null) instance.sky = FindFirstObjectByType<DynamicSkyController>(); } };
    }

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("Storm Spray");
        instance = go.AddComponent<StormSpray>();
        instance.Build();
        instance.sky = FindFirstObjectByType<DynamicSkyController>();
    }

    void Build()
    {
        Material foam = ParticleFX.GetMaterial("FX Storm Whitecap", ParticleFX.FoamAtlas(), 0.2f);
        caps = Flat("Storm Whitecaps", foam, 600, 0);
        streaks = Flat("Storm Foam Streaks", foam, 500, 1);

        Material drop = ParticleFX.GetMaterial("FX Storm Spindrift", ParticleFX.DropTexture(), 0f);
        drift = ParticleFX.NewSystem("Storm Spindrift", transform, drop, 1800);
        var dm = drift.main;
        dm.gravityModifier = 0.45f;
        var dc = drift.colorOverLifetime;
        dc.enabled = true;
        dc.color = ParticleFX.AlphaFade(0.05f, 0.5f);
        var dr = drift.GetComponent<ParticleSystemRenderer>();
        dr.renderMode = ParticleSystemRenderMode.Stretch;
        dr.velocityScale = 0.05f;
        dr.lengthScale = 2.5f;
        drift.Play();

        Material puff = ParticleFX.GetMaterial("FX Storm Spray Mist", ParticleFX.PuffAtlas(), 0.8f);
        mist = ParticleFX.NewSystem("Storm Spray Mist", transform, puff, 400);
        ParticleFX.UseAtlas(mist, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        var mm = mist.main;
        mm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var mc = mist.colorOverLifetime;
        mc.enabled = true;
        mc.color = ParticleFX.AlphaFade(0.15f, 0.45f);
        var ms = mist.sizeOverLifetime;
        ms.enabled = true;
        ms.size = ParticleFX.Curve(0f, 0.5f, 1f, 1.4f);
        var mr = mist.rotationOverLifetime;
        mr.enabled = true;
        mr.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        mist.Play();
    }

    // Foam lying flat on the water (row 0: patches, row 1: long streaks)
    ParticleSystem Flat(string name, Material mat, int max, int row)
    {
        var ps = ParticleFX.NewSystem(name, transform, mat, max);
        var main = ps.main;
        main.startRotation3D = true;
        ParticleFX.UseAtlas(ps, ParticleFX.FoamCols, ParticleFX.FoamRows, row);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = row == 0 ? ParticleFX.AlphaFade(0.08f, 0.35f, 0.8f) : ParticleFX.AlphaFade(0.25f, 0.6f, 0.75f);
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = row == 0 ? ParticleFX.Curve(0f, 0.5f, 0.25f, 1f, 1f, 1.3f) : ParticleFX.Curve(0f, 0.8f, 1f, 1.15f);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.alignment = ParticleSystemRenderSpace.World;
        r.sortMode = ParticleSystemSortMode.None;
        ps.Play();
        return ps;
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (Time.time >= nextEnv)
        {
            nextEnv = Time.time + 0.5f;
            Environment();
        }
        strength = Mathf.MoveTowards(strength, Enabled ? target : 0f, dt / 10f);   // the sea gets up and calms down slowly
        if (strength < 0.02f) return;
        Camera cam = Camera.main;
        OceanSurface ocean = OceanSurface.Instance;
        if (cam == null || ocean == null || !ocean.isActiveAndEnabled) return;

        budget = Mathf.Min(budget + 70f * strength * dt, 20f);
        while (budget >= 1f)
        {
            budget -= 1f;
            TrySpot(cam.transform, ocean);
        }
    }

    void LateUpdate()
    {
        OceanSurface ocean = OceanSurface.Instance;
        if (ocean == null || !ocean.isActiveAndEnabled) return;
        Ride(caps, ocean);
        Ride(streaks, ocean);
    }

    void Environment()
    {
        float t = 0f;
        why = "calm";
        var d = WeatherDirector.Instance;
        if (d != null)
        {
            switch (d.CurrentStorm)
            {
                case WeatherDirector.Storm.Thunderstorm: t = 1f; why = "thunderstorm"; break;
                case WeatherDirector.Storm.DryThunder: t = 0.75f; why = "dry thunder (windy)"; break;
                case WeatherDirector.Storm.Rain: t = 0.3f; why = "rain"; break;
            }
            if (d.StormClearing) { t *= 0.4f; why += ", clearing"; }
        }
        if (SandWind.IsBlowing && SandWind.Strength * 0.35f > t) { t = SandWind.Strength * 0.35f; why = "sand gust"; }
        if (Preview) { t = 1f; why = "PREVIEW"; }
        target = t;

        if (sky == null) sky = FindFirstObjectByType<DynamicSkyController>();
        Vector3 w = sky != null ? sky.LowCloudWindWorld : Vector3.zero;
        w.y = 0f;
        if (w.sqrMagnitude < 1e-6f && SandWind.IsBlowing) w = SandWind.Direction;
        if (w.sqrMagnitude > 1e-6f) wind = Vector3.Slerp(wind, w.normalized, 0.3f);
    }

    // Open sea, deep enough, and its surface height
    bool OpenSea(OceanSurface ocean, Vector3 p, out float surface)
    {
        surface = 0f;
        if (!ocean.ContainsXZ(p)) return false;
        if (ocean.HasShoreMap)
        {
            float depth = ocean.GetSeabedDepth(p);
            if (depth < MinDepth) return false;                       // land, or the shallows by the beach
        }
        surface = Mathf.Max(ocean.GetWaterHeight(p), ocean.GetDrawnWaterHeight(p));
        return true;
    }

    void TrySpot(Transform cam, OceanSurface ocean)
    {
        Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.01f) fwd = cam.up;
        fwd.Normalize();
        float dist = Mathf.Lerp(Near, Far, Mathf.Pow(Random.value, 1.4f));      // more of them nearer (where you can see them)
        Vector3 p = cam.position + Quaternion.Euler(0f, Random.Range(-ViewCone, ViewCone), 0f) * fwd * dist;
        spotsTried++;
        if (!OpenSea(ocean, p, out float y)) return;
        spotsSea++;
        p.y = y;

        float light = Mathf.Max(ParticleFX.SceneBrightness(), 0.2f);
        Vector3 across = Vector3.Cross(Vector3.up, wind);
        Vector3 flatRot = FlatRotation(wind, Random.Range(-15f, 15f));
        float s = strength;

        // A whitecap breaking here
        if (Random.value < 0.6f)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = p + Vector3.up * Lift,
                velocity = wind * Random.Range(0.3f, 0.9f),
                rotation3D = FlatRotation(wind, Random.Range(-40f, 40f)),
                startSize = Random.Range(1.5f, 4f) * Mathf.Lerp(0.7f, 1.2f, s),
                startLifetime = Random.Range(1.8f, 3.5f),
                startColor = ParticleFX.Lit(new Color(0.95f, 0.97f, 1f, Mathf.Lerp(0.6f, 1f, s)), light),
                randomSeed = (uint)Random.Range(0, int.MaxValue),
            };
            caps.Emit(ep, 1);
        }
        // Long foam streaks along the wind (only once it really blows)
        if (Random.value < 0.4f * ParticleFX.Smooth(0.4f, 0.9f, s))
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = p + Vector3.up * Lift + across * Random.Range(-1f, 1f),
                velocity = wind * Random.Range(0.2f, 0.6f),
                rotation3D = flatRot,
                startSize = Random.Range(3f, 7f),
                startLifetime = Random.Range(4f, 7f),
                startColor = ParticleFX.Lit(new Color(0.92f, 0.95f, 1f, 0.7f), light),
                randomSeed = (uint)Random.Range(0, int.MaxValue),
            };
            streaks.Emit(ep, 1);
        }
        // Spindrift torn off the crest and flung downwind
        if (Random.value < 0.35f + 0.5f * s)
        {
            float windSpeed = Mathf.Lerp(5f, 13f, s);
            int n = Mathf.RoundToInt(Random.Range(5, 14) * s) + 2;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < n; i++)
            {
                ep.position = p + Vector3.up * Random.Range(0.05f, 0.4f) + across * Random.Range(-1f, 1f) + wind * Random.Range(-0.5f, 0.5f);
                ep.velocity = wind * windSpeed * Random.Range(0.55f, 1.1f) + across * Random.Range(-0.8f, 0.8f) + Vector3.up * Random.Range(0.8f, 2.8f);
                ep.startSize = Random.Range(0.03f, 0.09f);
                ep.startLifetime = Random.Range(0.8f, 1.8f);
                ep.startColor = ParticleFX.Lit(new Color(0.9f, 0.95f, 1f, Random.Range(0.5f, 0.9f)), light);
                drift.Emit(ep, 1);
            }
        }
        // Salt haze blowing low over the water
        if (Random.value < 0.18f * s)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = p + Vector3.up * Random.Range(0.4f, 1.2f),
                velocity = wind * Mathf.Lerp(3f, 8f, s) * Random.Range(0.6f, 1f) + Vector3.up * Random.Range(0.1f, 0.5f),
                startSize = Random.Range(2f, 5f),
                startLifetime = Random.Range(2.5f, 4.5f),
                startColor = ParticleFX.Lit(new Color(0.88f, 0.92f, 0.96f, Random.Range(0.2f, 0.38f) * s), light),
            };
            mist.Emit(ep, 1);
        }
    }

    // Lays a flat particle on the water with its long side (texture X) along the wind, twisted a little
    static Vector3 FlatRotation(Vector3 along, float twist)
    {
        Vector3 a = Quaternion.AngleAxis(twist, Vector3.up) * along;
        Vector3 forward = Vector3.down;
        return Quaternion.LookRotation(forward, Vector3.Cross(forward, a)).eulerAngles;
    }

    // Keep the foam on the surface as the waves lift and drop it; gone if it drifts onto the shallows
    void Ride(ParticleSystem ps, OceanSurface ocean)
    {
        int count = ps.particleCount;
        if (count == 0) return;
        int max = ps.main.maxParticles;
        if (buffer == null || buffer.Length < max) buffer = new ParticleSystem.Particle[Mathf.Max(max, 600)];
        count = ps.GetParticles(buffer);
        for (int i = 0; i < count; i++)
        {
            Vector3 p = buffer[i].position;
            if (!ocean.ContainsXZ(p)) { buffer[i].remainingLifetime = 0f; continue; }
            p.y = Mathf.Max(ocean.GetWaterHeight(p), ocean.GetDrawnWaterHeight(p)) + Lift;
            buffer[i].position = p;
        }
        ps.SetParticles(buffer, count);
    }
}
