using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The burst of steam when water puts out a fire: a sudden, dense white cloud that shoots up and billows out,
/// a ring of steam rolling low over the ground, spits of water and a last few sparks, then thin wisps still
/// rising off the wet coals for a few seconds.
///
/// Nothing to set up. Call it from whatever puts the fire out with water (rain, a bucket, a wave...):
///   FireSteamFX.Hiss(firePosition, fireRadius);          // e.g. FireSteamFX.Hiss(transform.position, 0.4f)
/// Campfires and torches already do it for you: campfireFX.Douse() / torchFX.Douse(), and a torch hisses by itself
/// when it's dipped in the sea.
/// </summary>
public static class FireSteamFX
{
    public static bool Enabled = true;

    static GameObject root;
    static ParticleSystem billow, ground, spits, sparks;
    static Runner runner;

    /// <summary>
    /// Steam burst at the base of a fire. <paramref name="radius"/>: how big the fire was (a campfire ~0.35 m, a torch ~0.06 m).
    /// <paramref name="strength"/>: 1 = a fire drowned all at once; less for a gentler hiss.
    /// </summary>
    public static void Hiss(Vector3 position, float radius, float strength = 1f)
    {
        if (!Enabled || !Ready()) return;
        radius = Mathf.Max(0.03f, radius);
        float k = Mathf.Clamp(radius / 0.35f, 0.15f, 3f) * strength;  // 1 for a campfire
        float light = Mathf.Max(0.4f, ParticleFX.SceneBrightness());
        var p = new ParticleSystem.EmitParams();

        // The burst: dense white clouds shooting up out of the fire, slowing and billowing out
        int n = Mathf.Max(4, Mathf.RoundToInt(24 * k));
        for (int i = 0; i < n; i++)
        {
            Vector2 c = Random.insideUnitCircle * radius;
            p.position = position + new Vector3(c.x, Random.Range(0.02f, 0.2f) * Mathf.Sqrt(k), c.y);
            Vector3 outward = new Vector3(c.x, 0f, c.y) / Mathf.Max(radius, 0.01f);
            p.velocity = (Vector3.up * Random.Range(1.6f, 3.8f) + outward * Random.Range(0.3f, 1.1f) + Random.insideUnitSphere * 0.4f) * Mathf.Sqrt(k);
            p.startSize = Random.Range(0.35f, 0.6f) * Mathf.Max(radius, 0.08f) * 2.2f;
            p.startLifetime = Random.Range(2f, 3.6f);
            p.rotation = Random.value * 360f;
            p.startColor = ParticleFX.Lit(new Color(0.97f, 0.97f, 0.96f, Random.Range(0.55f, 0.8f)), light);
            billow.Emit(p, 1);
        }

        // Low ring rolling out over the ground
        n = Mathf.RoundToInt(10 * k);
        for (int i = 0; i < n; i++)
        {
            float a = (i + Random.value * 0.6f) / Mathf.Max(1, n) * Mathf.PI * 2f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            p.position = position + dir * radius * 0.8f + Vector3.up * 0.05f;
            p.velocity = (dir * Random.Range(0.9f, 1.8f) + Vector3.up * Random.Range(0.1f, 0.35f)) * Mathf.Sqrt(k);
            p.startSize = Random.Range(0.3f, 0.5f) * Mathf.Max(radius, 0.08f) * 2f;
            p.startLifetime = Random.Range(1.4f, 2.4f);
            p.rotation = Random.value * 360f;
            p.startColor = ParticleFX.Lit(new Color(0.95f, 0.95f, 0.94f, Random.Range(0.4f, 0.6f)), light);
            ground.Emit(p, 1);
        }

        // Spits of boiling water jumping off the hot coals
        n = Mathf.RoundToInt(18 * k);
        p.rotation = 0f;
        for (int i = 0; i < n; i++)
        {
            Vector2 c = Random.insideUnitCircle * radius;
            p.position = position + new Vector3(c.x, 0.05f, c.y);
            p.velocity = (Vector3.up * Random.Range(1.2f, 3f) + Random.insideUnitSphere * 1.2f) * Mathf.Sqrt(k);
            p.startSize = Random.Range(0.012f, 0.03f);
            p.startLifetime = Random.Range(0.4f, 0.8f);
            p.startColor = ParticleFX.Lit(new Color(0.85f, 0.9f, 0.95f, 0.85f), light);
            spits.Emit(p, 1);
        }

        // The fire's last gasp: a few sparks thrown up with the steam
        n = Mathf.RoundToInt(12 * k);
        for (int i = 0; i < n; i++)
        {
            Vector2 c = Random.insideUnitCircle * radius * 0.7f;
            p.position = position + new Vector3(c.x, 0.1f, c.y);
            p.velocity = (Vector3.up * Random.Range(1.5f, 3.5f) + Random.insideUnitSphere * 1f) * Mathf.Sqrt(k);
            p.startSize = Random.Range(0.012f, 0.025f);
            p.startLifetime = Random.Range(0.5f, 1.2f);
            p.startColor = new Color(1f, Random.Range(0.5f, 0.75f), 0.2f);
            sparks.Emit(p, 1);
        }

        // Then thin wisps keep rising off the wet coals for a while
        runner.Linger(position, radius, k, light);
    }

    // ------------------------------------------------------------------ Systems

    static bool Ready()
    {
        if (root != null) return true;
        root = new GameObject("Fire Steam FX");
        runner = root.AddComponent<Runner>();

        var steamMat = ParticleFX.GetMaterial("FX Fire Steam", ParticleFX.PuffAtlas(), 0.3f);
        ParticleFX.SetCameraFade(steamMat, 0.3f, 1.2f);

        billow = Steam("Steam Burst", steamMat, 300, 2.2f, ParticleFX.Curve(0f, 0.45f, 0.15f, 1.2f, 0.5f, 2.6f, 1f, 4.2f),
                       Fade(0.03f, 0.25f, 0.85f), 0.45f);
        var main = billow.main;
        main.gravityModifier = -0.04f;   // hot steam keeps rising a little after the burst slows down

        ground = Steam("Steam Ground Ring", steamMat, 120, 2.5f, ParticleFX.Curve(0f, 0.5f, 0.3f, 1.6f, 1f, 3.2f),
                       Fade(0.05f, 0.2f, 0.7f), 0.3f);

        var dropMat = ParticleFX.GetMaterial("FX Water Drop", ParticleFX.DropTexture(), 0f);
        spits = ParticleFX.NewSystem("Water Spits", root.transform, dropMat, 200);
        main = spits.main;
        main.gravityModifier = 1f;
        var col = spits.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.001f, 0.6f, 1f, 1f);
        var r = spits.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f;
        r.lengthScale = 1.2f;

        var emberMat = ParticleFX.GetMaterial("FX Ember", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(emberMat, 2.2f);
        ParticleFX.SetCameraFade(emberMat, 0.05f, 0.2f);
        sparks = ParticleFX.NewSystem("Last Sparks", root.transform, emberMat, 100);
        main = sparks.main;
        main.gravityModifier = 0.3f;
        col = sparks.colorOverLifetime;
        col.enabled = true;
        col.color = CampfireFX.EmberFade();
        CampfireFX.Drag(sparks, 1.2f);
        r = sparks.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.05f;
        r.lengthScale = 1.4f;
        return true;
    }

    static ParticleSystem Steam(string name, Material mat, int max, float drag, ParticleSystem.MinMaxCurve size, Gradient alpha, float noise)
    {
        var ps = ParticleFX.NewSystem(name, root.transform, mat, max);
        ParticleFX.UseAtlas(ps, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(ps, drag);
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = size;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = alpha;
        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.9f, 0.9f);
        var n = ps.noise;
        n.enabled = true;
        n.strength = noise;
        n.frequency = 0.5f;
        n.scrollSpeed = 0.4f;
        n.damping = false;
        n.quality = ParticleSystemNoiseQuality.Medium;
        return ps;
    }

    // Pops in almost at once, stays dense, then thins out
    static Gradient Fade(float fadeIn, float holdUntil, float holdAlpha)
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(holdAlpha, holdUntil), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    /// <summary>Keeps thin steam wisps rising off doused fires for a few seconds after the burst.</summary>
    class Runner : MonoBehaviour
    {
        const float LingerTime = 5f;
        struct Spot { public Vector3 pos; public float radius, k, light, left, carry; }
        readonly List<Spot> spots = new List<Spot>();

        public void Linger(Vector3 pos, float radius, float k, float light)
        {
            spots.Add(new Spot { pos = pos, radius = radius, k = k, light = light, left = LingerTime });
        }

        void Update()
        {
            var p = new ParticleSystem.EmitParams();
            for (int i = spots.Count - 1; i >= 0; i--)
            {
                Spot s = spots[i];
                s.left -= Time.deltaTime;
                if (s.left <= 0f) { spots.RemoveAt(i); continue; }
                float t = s.left / LingerTime;                // 1 just doused .. 0 cold
                s.carry += 10f * s.k * t * t * Time.deltaTime;
                while (s.carry >= 1f)
                {
                    s.carry -= 1f;
                    Vector2 c = Random.insideUnitCircle * s.radius;
                    p.position = s.pos + new Vector3(c.x, 0.05f, c.y);
                    p.velocity = Vector3.up * Random.Range(0.4f, 0.9f) + Random.insideUnitSphere * 0.1f;
                    p.startSize = Random.Range(0.3f, 0.5f) * Mathf.Max(s.radius, 0.06f) * 1.6f;
                    p.startLifetime = Random.Range(2f, 3f);
                    p.rotation = Random.value * 360f;
                    p.startColor = ParticleFX.Lit(new Color(0.96f, 0.96f, 0.95f, Random.Range(0.2f, 0.35f) * (0.4f + 0.6f * t)), s.light);
                    ground.Emit(p, 1);
                }
                spots[i] = s;
            }
        }
    }
}
