using UnityEngine;

/// <summary>
/// The particle systems behind every rock splash. One set is shared by all RockSplash rocks
/// (made by itself the first time a rock splashes), so a coast full of rocks stays cheap.
///
/// One splash is six layers:
///   Column   thick white puffs blasted up the rock face, slowing and spreading as they rise
///   Jets     streaks of white water shooting up and out, the "sheet" of the splash
///   Droplets lots of small drops flying out in arcs and raining back down (tiny splashes where they land)
///   Mist     big faint clouds that hang in the air and drift away with the wind
///   Foam     froth spreading out over the water at the foot of the rock
///   Ripples  rings on the ocean surface (the ocean's own ripple effect)
/// </summary>
public class RockSplashFX : MonoBehaviour
{
    public struct Layers
    {
        public bool column, jets, droplets, mist, foam, ripples;
    }

    static RockSplashFX instance;

    public static RockSplashFX Get()
    {
        if (instance == null)
        {
            var go = new GameObject("Rock Splash FX");
            instance = go.AddComponent<RockSplashFX>();
        }
        return instance;
    }

    ParticleSystem column, jets, droplets, mist, foam, landing;
    ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[256];

    void Awake()
    {
        Material puff = ParticleFX.GetMaterial("FX Spray Puff", ParticleFX.PuffAtlas(), 0.5f);
        Material mistMat = ParticleFX.GetMaterial("FX Spray Mist", ParticleFX.PuffAtlas(), 1.2f);
        Material drop = ParticleFX.GetMaterial("FX Droplets", ParticleFX.DropTexture(), 0f);
        Material foamMat = ParticleFX.GetMaterial("FX Shore Foam", ParticleFX.FoamAtlas(), 0.35f);

        column = Puffs("Splash Column", puff, 2000, 0.9f, 0.9f, ParticleFX.AlphaFade(0.04f, 0.35f, 0.8f), ParticleFX.Curve(0f, 0.45f, 0.25f, 1f, 1f, 2.4f));
        mist = Puffs("Splash Mist", mistMat, 300, -0.03f, 0.6f, ParticleFX.AlphaFade(0.15f, 0.45f, 0.6f), ParticleFX.Curve(0f, 0.6f, 1f, 1.8f));
        landing = Puffs("Splash Landing", puff, 600, 0.3f, 2f, ParticleFX.AlphaFade(0.05f, 0.3f, 0.7f), ParticleFX.Curve(0f, 0.4f, 1f, 1.3f));
        jets = Streaks("Splash Jets", drop, 2000, 0.25f, 0.08f, 2f);
        droplets = Streaks("Splash Droplets", drop, 4000, 0f, 0.05f, 1.2f);

        foam = ParticleFX.NewSystem("Splash Foam", transform, foamMat, 800);
        ParticleFX.UseAtlas(foam, ParticleFX.FoamCols, ParticleFX.FoamRows, 0);
        Drag(foam, 1.2f);
        var fc = foam.colorOverLifetime;
        fc.enabled = true;
        fc.color = ParticleFX.AlphaFade(0.1f, 0.5f, 0.7f);
        var fs = foam.sizeOverLifetime;
        fs.enabled = true;
        fs.size = ParticleFX.Curve(0f, 0.6f, 0.3f, 1f, 1f, 1.6f);
        var fr = foam.GetComponent<ParticleSystemRenderer>();
        fr.renderMode = ParticleSystemRenderMode.HorizontalBillboard; // lies on the water
        fr.sortingFudge = 10f;                                       // behind the spray above it
        foam.Play();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    ParticleSystem Puffs(string name, Material mat, int max, float gravity, float drag, Gradient fade, ParticleSystem.MinMaxCurve size)
    {
        var ps = ParticleFX.NewSystem(name, transform, mat, max);
        var main = ps.main;
        main.gravityModifier = gravity;
        ParticleFX.UseAtlas(ps, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        Drag(ps, drag);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = fade;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = size;
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sortMode = ParticleSystemSortMode.Distance;
        ps.Play();
        return ps;
    }

    ParticleSystem Streaks(string name, Material mat, int max, float drag, float velocityScale, float lengthScale)
    {
        var ps = ParticleFX.NewSystem(name, transform, mat, max);
        var main = ps.main;
        main.gravityModifier = 1f;
        if (drag > 0f) Drag(ps, drag);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0f, 0.7f, 0.9f, 1f);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = velocityScale;
        r.lengthScale = lengthScale;
        ps.Play();
        return ps;
    }

    // Air resistance: puffs shoot up fast and then hang and billow
    static void Drag(ParticleSystem ps, float drag)
    {
        var lv = ps.limitVelocityOverLifetime;
        lv.enabled = true;
        lv.limit = 1000f;
        lv.drag = drag;
        lv.multiplyDragByParticleSize = false;
        lv.multiplyDragByParticleVelocity = false;
    }

    static float R(float a, float b) => Random.Range(a, b);

    static Color Vary(Color tint, float darkest, float alphaMin)
    {
        float k = R(darkest, 1f);
        return new Color(tint.r * k, tint.g * k, tint.b * k, tint.a * R(alphaMin, 1f));
    }

    /// <summary>
    /// One splash where a wave hits a rock.
    /// </summary>
    /// <param name="position">On the rock face, at the water surface.</param>
    /// <param name="outward">Flat direction away from the rock face, out to sea.</param>
    /// <param name="strength">About 0.2 (lapping) to 2.5 (huge wave). 1 = a normal good hit.</param>
    /// <param name="height">Multiplies how high the spray flies.</param>
    /// <param name="width">How wide a strip of rock face this splash covers (m).</param>
    /// <param name="tint">Colour (already darkened for the scene light).</param>
    /// <param name="wind">Flat drift for the mist (m/s).</param>
    public void Burst(Vector3 position, Vector3 outward, float strength, float height, float width, Color tint, Vector3 wind, Layers layers, OceanSurface ocean)
    {
        float k = Mathf.Clamp(strength, 0f, 2.5f);
        if (k <= 0.01f) return;
        float sizeK = 0.6f + 0.4f * k;
        float upK = Mathf.Sqrt(k) * height;
        float outK = Mathf.Sqrt(k);
        float amount = Mathf.Max(0.4f, width / 1.5f);
        float half = width * 0.6f;
        Vector3 up = Vector3.up;
        Vector3 along = Vector3.Cross(up, outward);
        var ep = new ParticleSystem.EmitParams();

        if (layers.column)
        {
            int n = Mathf.RoundToInt((4f + 10f * k) * amount);
            for (int i = 0; i < n; i++)
            {
                ep.position = position + outward * R(0.2f, 0.8f) + along * R(-half, half) + up * R(0f, 0.5f);
                ep.velocity = up * R(5f, 11f) * upK + outward * R(0.5f, 2.5f) * outK + along * R(-1f, 1f);
                ep.startSize = R(0.9f, 2f) * sizeK;
                ep.startLifetime = R(1.1f, 1.9f) * (0.7f + 0.15f * k + 0.25f * height);
                ep.startColor = Vary(tint, 0.85f, 0.75f);
                ep.rotation = R(-25f, 25f);
                ep.angularVelocity = R(-40f, 40f);
                column.Emit(ep, 1);
            }
        }

        if (layers.jets)
        {
            int n = Mathf.RoundToInt((6f + 16f * k) * amount);
            for (int i = 0; i < n; i++)
            {
                ep.position = position + outward * R(0.1f, 0.5f) + along * R(-half, half);
                ep.velocity = up * R(7f, 13f) * upK + outward * R(1f, 4f) * outK + along * R(-1.5f, 1.5f);
                ep.startSize = R(0.12f, 0.3f) * sizeK;
                ep.startLifetime = R(0.9f, 1.6f) * Mathf.Lerp(0.8f, 1.3f, height - 0.5f);
                ep.startColor = Vary(tint, 0.9f, 0.7f);
                ep.rotation = 0f;
                ep.angularVelocity = 0f;
                jets.Emit(ep, 1);
            }
        }

        if (layers.droplets)
        {
            int n = Mathf.RoundToInt((15f + 45f * k) * amount);
            for (int i = 0; i < n; i++)
            {
                Vector3 dir = (up * R(0.5f, 1f) + outward * R(0.2f, 1f) + along * R(-0.6f, 0.6f)).normalized;
                ep.position = position + outward * R(0.1f, 0.6f) + along * R(-half, half) + up * R(0f, 0.6f);
                ep.velocity = dir * R(3f, 10f) * upK;
                ep.startSize = R(0.03f, 0.08f);
                ep.startLifetime = R(1f, 2.2f);
                ep.startColor = Vary(tint, 0.9f, 0.6f);
                droplets.Emit(ep, 1);
            }
        }

        if (layers.mist)
        {
            int n = Mathf.RoundToInt((1f + 2f * k) * amount);
            for (int i = 0; i < n; i++)
            {
                ep.position = position + outward * R(0.5f, 1.5f) + along * R(-half, half) + up * R(0.5f, 2f) * height;
                ep.velocity = up * R(0.8f, 2f) * upK + outward * R(0.5f, 1.5f) + wind * R(0.5f, 1.2f);
                ep.startSize = R(2.5f, 5f) * sizeK;
                ep.startLifetime = R(2.5f, 4.5f);
                Color c = Vary(tint, 0.9f, 0.7f);
                c.a *= 0.35f;
                ep.startColor = c;
                ep.rotation = R(0f, 360f);
                ep.angularVelocity = R(-10f, 10f);
                mist.Emit(ep, 1);
            }
        }

        if (layers.foam)
        {
            int n = Mathf.RoundToInt((3f + 6f * k) * amount);
            for (int i = 0; i < n; i++)
            {
                ep.position = position + outward * R(0.3f, 2.5f) + along * R(-half * 1.5f, half * 1.5f);
                ep.velocity = outward * R(0.4f, 1.6f) + along * R(-0.4f, 0.4f);
                ep.startSize = R(1f, 2.4f) * sizeK;
                ep.startLifetime = R(3f, 5.5f);
                ep.startColor = Vary(tint, 0.95f, 0.8f);
                ep.rotation = R(0f, 360f);
                ep.angularVelocity = R(-8f, 8f);
                foam.Emit(ep, 1);
            }
        }

        if (layers.ripples && ocean != null)
            ocean.AddRipple(position + outward * 0.8f, Mathf.Clamp(k * 0.8f, 0.3f, 1.5f));

        if (ocean != null) seaLevel = ocean.SeaLevel;
        lastOcean = ocean;
    }

    float seaLevel;
    OceanSurface lastOcean;

    void LateUpdate()
    {
        if (lastOcean == null) return;
        // Every other frame each (they move slowly / a drop a frame below the sea is not visible): half the cost.
        if ((Time.frameCount & 1) == 0)
        {
            // Drops that fall back into the sea disappear with a tiny splash
            Splashdown(droplets, 0.2f);
            Splashdown(jets, 0.5f);
        }
        // Foam stays on top of the waves
        else FloatOnWater(foam);
    }

    void Splashdown(ParticleSystem ps, float splashChance)
    {
        int count = Read(ps);
        if (count == 0) return;
        var ep = new ParticleSystem.EmitParams();
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            Vector3 p = buffer[i].position;
            if (buffer[i].velocity.y >= 0f || p.y > seaLevel) continue;
            buffer[i].remainingLifetime = 0f;
            changed = true;
            if (Random.value < splashChance)
            {
                Color c = buffer[i].startColor;
                ep.position = new Vector3(p.x, seaLevel + 0.05f, p.z);
                ep.velocity = Vector3.up * R(0.5f, 1.5f);
                ep.startSize = R(0.25f, 0.6f);
                ep.startLifetime = R(0.3f, 0.6f);
                ep.startColor = c;
                ep.rotation = R(-30f, 30f);
                ep.angularVelocity = 0f;
                landing.Emit(ep, 1);
            }
        }
        if (changed) ps.SetParticles(buffer, count);
    }

    void FloatOnWater(ParticleSystem ps)
    {
        int count = Read(ps);
        if (count == 0) return;
        for (int i = 0; i < count; i++)
        {
            Vector3 p = buffer[i].position;
            p.y = lastOcean.GetWaterHeight(p, 2) + 0.05f;   // 2 wave-search steps are plenty for foam
            buffer[i].position = p;
        }
        ps.SetParticles(buffer, count);
    }

    int Read(ParticleSystem ps)
    {
        if (ps == null) return 0;
        int max = ps.main.maxParticles;
        if (buffer.Length < max) buffer = new ParticleSystem.Particle[max];
        return ps.GetParticles(buffer);
    }
}
