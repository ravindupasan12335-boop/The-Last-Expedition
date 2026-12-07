using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Midday heat shimmer: around noon on a clear day, the air just above hot beach sand and bare rock wobbles.
/// Low, wide, see-through veils (no colour: they bend the picture behind them, shader
/// Resources/Shaders/HeatShimmer.shader) sit on the sunlit hot ground 8-70 m in front of you, where shimmer shows,
/// rising slowly and fading in and out. Not in shade, not on grass, dirt or water, not in rain/storms, and only
/// from 2 minutes before noon to 2 minutes after (4 real minutes a day; with the day/night cycle off it goes by the sun height).
///
/// Nothing to set up: it starts by itself.
/// Preview: Tools > Particles > Toggle Heat Shimmer Preview (full strength now, whatever the time and weather).
/// </summary>
public class HeatShimmer : MonoBehaviour
{
    public static bool Enabled = true;
    /// <summary>Full strength now, whatever the time of day and the weather (still only over hot ground).</summary>
    public static bool Preview;

    const float Near = 8f, Far = 70f;
    /// <summary>How hard the air bends the picture (share of the screen). Was 0.004; 0.011 = clearly visible wobble.</summary>
    public const float Intensity = 0.011f;
    const float ViewCone = 55f;            // degrees either side of where you look (no point behind you)

    static HeatShimmer instance;
    static bool hooked;
    static GroundSurface.Rule[] rules;

    ParticleSystem veils;
    readonly GroundSurface.Sample sample = new GroundSurface.Sample();
    float heat, fade, budget, nextEnv;
    RainController rain;
    Material material;
    int spotsTried, spotsHot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; Preview = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) { Ensure(); if (instance != null) instance.rain = FindFirstObjectByType<RainController>(); } };
    }

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("Heat Shimmer");
        instance = go.AddComponent<HeatShimmer>();
        instance.Build();
        instance.rain = FindFirstObjectByType<RainController>();
    }

    /// <summary>For the status menu.</summary>
    public static string Status()
    {
        if (instance == null) return "not running";
        if (instance.material == null) return "the HeatShimmer shader is missing or didn't compile (see the Console)";
        float? n = instance.SecondsFromNoon();
        string clock = n.HasValue ? (Mathf.Abs(n.Value) <= NoonWindowSeconds ? "noon window, " + Mathf.RoundToInt(NoonWindowSeconds - n.Value) + " s left" : (n.Value < 0 ? "starts in " + Mathf.RoundToInt(-n.Value - NoonWindowSeconds) + " s" : "over for today")) : "no day/night clock: going by sun height";
        return clock + ", heat " + Mathf.RoundToInt(instance.heat * 100f) + "% (time + weather), showing " + Mathf.RoundToInt(instance.fade * 100f)
             + "%, veils now " + instance.veils.particleCount + ", hot ground in "
             + (instance.spotsTried > 0 ? Mathf.RoundToInt(100f * instance.spotsHot / instance.spotsTried) + "%" : "-") + " of the spots tried";
    }

    void Update()
    {
        if (material == null) return;
        float dt = Time.deltaTime;
        if (Time.time >= nextEnv)
        {
            nextEnv = Time.time + 1f;
            heat = Heat();
        }
        fade = Mathf.MoveTowards(fade, Enabled ? (Preview ? 1f : heat) : 0f, dt / 8f);
        if (fade <= 0.01f) return;
        Camera cam = Camera.main;
        if (cam == null) return;

        budget = Mathf.Min(budget + 55f * fade * dt, 10f);
        while (budget >= 1f)
        {
            budget -= 1f;
            TryVeil(cam.transform);
        }
    }

    /// <summary>Real seconds either side of noon that the shimmer lasts (2 min before + 2 min after = 4 min).</summary>
    public const float NoonWindowSeconds = 120f;
    DayNightCycle cycle;

    /// <summary>Real seconds from noon (negative = before noon), or null when no day/night cycle is running.</summary>
    float? SecondsFromNoon()
    {
        if (cycle == null) cycle = FindFirstObjectByType<DayNightCycle>();
        if (cycle == null || !cycle.isActiveAndEnabled || cycle.IsNight) return null;
        return cycle.CycleTime - cycle.DayLength * 0.5f;                 // the day starts at dawn, noon is halfway
    }

    // 0..1: how hot the ground is now. Only from 2 minutes before noon to 2 minutes after, clear and dry.
    // (With the day/night cycle off, there's no clock: it goes by how high the frozen sun is instead.)
    float Heat()
    {
        Light s = RenderSettings.sun;
        if (s == null || !s.isActiveAndEnabled) return 0f;
        float h;
        float? fromNoon = SecondsFromNoon();
        if (fromNoon.HasValue) h = Mathf.Abs(fromNoon.Value) <= NoonWindowSeconds ? 1f : 0f;
        else if (cycle != null && cycle.isActiveAndEnabled) h = 0f;       // cycle running and it's night
        else h = ParticleFX.Smooth(0.5f, 0.85f, -s.transform.forward.y);
        h *= Mathf.Clamp01(s.intensity);
        if (rain != null) h *= 1f - Mathf.Clamp01(rain.VisibleIntensity * 4f);
        var d = WeatherDirector.Instance;
        if (d != null)
        {
            if (d.CurrentStorm != WeatherDirector.Storm.None) h = 0f;
            h *= 1f - d.FogAmount;
        }
        return h;
    }

    void TryVeil(Transform cam)
    {
        Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.01f) fwd = cam.up;
        fwd.Normalize();
        float dist = Mathf.Lerp(Near, Far, Mathf.Pow(Random.value, 0.8f));
        Vector3 dir = Quaternion.Euler(0f, Random.Range(-ViewCone, ViewCone), 0f) * fwd;
        Vector3 p = cam.position + dir * dist;

        spotsTried++;
        if (!Physics.Raycast(p + Vector3.up * 60f, Vector3.down, out RaycastHit hit, 160f, ~(1 << 2 | 1 << 4), QueryTriggerInteraction.Ignore)) return;
        if (hit.normal.y < 0.6f) return;                                   // cliffs and walls: no
        if (!IsHot(hit)) return;
        if (ParticleFX.InWater(hit.point + Vector3.up * 0.05f, out _)) return;
        // In the shade it isn't hot
        // (The preview skips this when the sun is low: a frozen evening sun would put everything "in shade")
        Light sun = RenderSettings.sun;
        bool sunHigh = sun != null && -sun.transform.forward.y > 0.25f;
        if (sun != null && (sunHigh || !Preview) && Physics.Raycast(hit.point + hit.normal * 0.1f, -sun.transform.forward, 200f, ~(1 << 2 | 1 << 4), QueryTriggerInteraction.Ignore)) return;
        spotsHot++;

        float width = Random.Range(4f, 9f) * Mathf.Lerp(0.8f, 1.3f, dist / Far);   // further away, wider patches
        float height = Random.Range(1.2f, 2.6f);
        var ep = new ParticleSystem.EmitParams
        {
            position = hit.point + Vector3.up * (height * 0.42f),
            velocity = Vector3.up * Random.Range(0.08f, 0.2f),
            startSize3D = new Vector3(width, height, 1f),
            startLifetime = Random.Range(3f, 6f),
            startColor = new Color(1f, 1f, 1f, Random.Range(0.75f, 1f) * fade),
            randomSeed = (uint)Random.Range(0, int.MaxValue),
        };
        veils.Emit(ep, 1);
    }

    // Hot ground: sand and stone (terrain layers by name, or the material of a rock / floor that was hit)
    bool IsHot(RaycastHit hit)
    {
        if (rules == null) rules = GroundSurface.DefaultRules;
        GroundSurface.Read(hit, rules, null, sample);
        float hot = 0f;
        for (int i = 0; i < sample.count; i++)
            if (sample.layers[i].type == SurfaceType.Sand || sample.layers[i].type == SurfaceType.Stone) hot += sample.layers[i].weight;
        if (sample.grass > 0.3f) return false;                              // grass covers it
        return hot >= 0.55f;
    }

    void Build()
    {
        Shader shader = Shader.Find("TheLastExpedition/HeatShimmer");
        if (shader == null || !shader.isSupported)
        {
            Debug.LogWarning("Heat shimmer: the shader TheLastExpedition/HeatShimmer (Assets/Resources/Shaders) is missing or didn't compile. No shimmer.");
            return;
        }
        material = new Material(shader) { name = "FX Heat Shimmer", hideFlags = HideFlags.DontSave };
        material.SetTexture("_MainTex", MaskTexture());
        material.SetFloat("_Strength", Intensity);
        material.SetFloat("_NoiseScale", 3f);
        material.SetFloat("_Speed", 1.5f);
        material.renderQueue = 2890;                                        // before the ocean (see the shader)

        veils = ParticleFX.NewSystem("Heat Shimmer Veils", transform, material, 500);
        var main = veils.main;
        main.startSize3D = true;
        var col = veils.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.3f, 0.65f);
        var r = veils.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.VerticalBillboard;          // upright, facing you
        r.sortMode = ParticleSystemSortMode.None;
        veils.Play();
    }

    // Where a veil bends the light: strongest low down, fading up and to the sides, a soft ragged top
    static Texture2D maskTex;

    static Texture2D MaskTexture()
    {
        if (maskTex != null) return maskTex;
        const int W = 64, H = 64;
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
            float sides = ParticleFX.Smooth(0f, 0.35f, u) * ParticleFX.Smooth(0f, 0.35f, 1f - u);
            float top = 0.7f + 0.3f * Mathf.PerlinNoise(u * 5f, 3.3f);
            float up = 1f - ParticleFX.Smooth(0.15f, top, v);
            float foot = ParticleFX.Smooth(0f, 0.08f, v);
            float a = Mathf.Clamp01(sides * up * foot);
            px[y * W + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        maskTex = new Texture2D(W, H, TextureFormat.RGBA32, true)
        {
            name = "FX Heat Shimmer Mask",
            hideFlags = HideFlags.DontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        maskTex.SetPixels32(px);
        maskTex.Apply(true, true);
        return maskTex;
    }
}
