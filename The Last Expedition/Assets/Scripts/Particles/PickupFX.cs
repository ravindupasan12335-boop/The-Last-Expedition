using UnityEngine;

/// <summary>
/// Picking something up: a small, quick "pop" so it feels collected.
///   A tiny glint where the item was (a little star that turns and blinks out), with a few specks of light
///   rising off it.
///   If it was lying on the ground: a soft puff of dust in the ground's own colour (sand dust on the beach,
///   dirt in the forest) spreading low along the ground, and a few grains that clung to it falling back.
///   In shallow water: a little ripple instead of the dust.
/// Sized to the item (a twig gets a smaller puff than a log or a coconut).
///
/// Already hooked in: F-picking into the inventory (InventoryItemObject) and grabbing into the hand
/// (LiftableObject.PickUp). Other code: PickupFX.Pop(itemGameObject) just before it's hidden or moved.
/// To see it: Play mode, Tools > Particles > Test Pickup Pop (on whatever you look at, or in front of you).
/// </summary>
public static class PickupFX
{
    public static bool Enabled = true;
    /// <summary>The white glint + light specks over the item. Off by request (2026-12-09): only the dust puff / ripple stays.</summary>
    public static bool Glint = false;

    static GameObject root;
    static ParticleSystem glint, specks, dust, grains;
    static float lastTime;
    static Vector3 lastPos;

    /// <summary>The item is being picked up (call before it's hidden or moved).</summary>
    public static void Pop(GameObject item)
    {
        if (!Enabled || item == null) return;
        bool any = false;
        var b = new Bounds(item.transform.position, Vector3.one * 0.2f);
        foreach (var r in item.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || !r.enabled) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        Pop(b, item.transform);
    }

    /// <summary>A pickup pop for something occupying <paramref name="bounds"/> (<paramref name="ignore"/>: the item itself, for the ground check).</summary>
    public static void Pop(Bounds bounds, Transform ignore = null)
    {
        if (!Enabled || !Ready()) return;
        // The same pickup reported twice in one moment (inventory + hand): pop once
        if (Time.time - lastTime < 0.1f && (bounds.center - lastPos).sqrMagnitude < 0.25f) return;
        lastTime = Time.time;
        lastPos = bounds.center;

        float size = Mathf.Clamp(bounds.extents.magnitude, 0.08f, 0.8f);
        float k = Mathf.Lerp(0.6f, 1.4f, Mathf.InverseLerp(0.08f, 0.8f, size));
        float light = ParticleFX.SceneBrightness();
        var p = new ParticleSystem.EmitParams();

        // ---- The glint: a little star that turns and blinks out, and a few specks rising (off unless Glint)
        int n = Glint ? Random.Range(3, 6) : 0;
        if (Glint)
        {
            Vector3 top = bounds.center + Vector3.up * bounds.extents.y * 0.6f;
            p.position = top;
            p.velocity = Vector3.up * 0.15f;
            p.startSize = Random.Range(0.12f, 0.18f) * k;
            p.startLifetime = 0.35f;
            p.rotation = Random.value * 360f;
            p.startColor = new Color(1f, 0.97f, 0.88f, 1f);
            glint.Emit(p, 1);
        }
        for (int i = 0; i < n; i++)
        {
            p.position = bounds.center + Vector3.Scale(Random.insideUnitSphere, bounds.extents) * 0.8f;
            p.velocity = Vector3.up * Random.Range(0.3f, 0.7f) + Random.insideUnitSphere * 0.15f;
            p.startSize = Random.Range(0.012f, 0.025f);
            p.startLifetime = Random.Range(0.4f, 0.8f);
            p.rotation = 0f;
            p.startColor = new Color(1f, 0.95f, 0.8f, 1f);
            specks.Emit(p, 1);
        }

        // ---- Where it lay: water, ground, or nothing (picked off a shelf / out of the air)
        Vector3 bottom = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        if (ParticleFX.InWater(bottom + Vector3.up * 0.05f, out float wy) && bottom.y < wy + 0.2f)
        {
            ParticleFX.Ripple(new Vector3(bottom.x, wy, bottom.z), 0.25f * k);
            return;
        }
        if (!OnGround(bottom, ignore, out RaycastHit ground)) return;

        Color d = BuildFX.GroundDust(bottom, ignore);
        float radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
        n = Mathf.RoundToInt(Random.Range(4, 6) * k);
        for (int i = 0; i < n; i++)
        {
            Vector2 c = Random.insideUnitCircle.normalized;
            Vector3 outward = new Vector3(c.x, 0f, c.y);
            p.position = ground.point + outward * radius * Random.Range(0.3f, 0.9f) + Vector3.up * 0.04f;
            p.velocity = outward * Random.Range(0.25f, 0.6f) + Vector3.up * Random.Range(0.08f, 0.25f);   // low and spreading
            p.startSize = Random.Range(0.1f, 0.2f) * k;
            p.startLifetime = Random.Range(0.9f, 1.5f);
            p.rotation = Random.value * 360f;
            Color c2 = d;
            c2.a = Random.Range(0.25f, 0.4f);
            p.startColor = ParticleFX.Lit(c2, light);
            dust.Emit(p, 1);
        }
        // Grains that clung to it fall back off
        n = Mathf.RoundToInt(Random.Range(5, 9) * k);
        for (int i = 0; i < n; i++)
        {
            p.position = bottom + new Vector3(Random.Range(-1f, 1f) * bounds.extents.x, Random.Range(0.02f, 0.12f), Random.Range(-1f, 1f) * bounds.extents.z);
            p.velocity = Random.insideUnitSphere * 0.3f + Vector3.up * Random.Range(0.2f, 0.6f);
            p.startSize = Random.Range(0.008f, 0.018f);
            p.startLifetime = Random.Range(1f, 1.6f);
            p.rotation = Random.value * 360f;
            p.startColor = ParticleFX.Lit(Color.Lerp(d, Color.black, Random.Range(0.1f, 0.35f)), light);
            grains.Emit(p, 1);
        }
    }

    static bool OnGround(Vector3 bottom, Transform ignore, out RaycastHit best)
    {
        best = default;
        float bestDist = float.MaxValue;
        foreach (var h in Physics.RaycastAll(bottom + Vector3.up * 0.25f, Vector3.down, 0.6f, ~(1 << 2), QueryTriggerInteraction.Ignore))
        {
            if (ignore != null && h.transform.IsChildOf(ignore)) continue;
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue;
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            if (h.distance < bestDist) { bestDist = h.distance; best = h; }
        }
        return bestDist < float.MaxValue;
    }

    // ------------------------------------------------------------------ Systems

    static bool Ready()
    {
        if (root != null) return true;
        root = new GameObject("Pickup FX");

        var glintMat = ParticleFX.GetMaterial("FX Pickup Glint", ParticleFX.GlintTexture(), 0f);
        ParticleFX.MakeAdditive(glintMat, 2.5f);
        ParticleFX.SetCameraFade(glintMat, 0.1f, 0.35f);
        glint = ParticleFX.NewSystem("Glint", root.transform, glintMat, 20);
        var sz = glint.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.2f, 0.25f, 1f, 1f, 0f);                   // flicks open, then shrinks away
        var rot = glint.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(2.5f);
        var col = glint.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0f, 0.4f, 1f, 1f);

        var speckMat = ParticleFX.GetMaterial("FX Pickup Specks", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(speckMat, 2f);
        ParticleFX.SetCameraFade(speckMat, 0.1f, 0.3f);
        specks = ParticleFX.NewSystem("Specks", root.transform, speckMat, 60);
        CampfireFX.Drag(specks, 1.5f);
        col = specks.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.1f, 0.4f);

        var dustMat = ParticleFX.GetMaterial("FX Pickup Dust", ParticleFX.PuffAtlas(), 0.3f);
        ParticleFX.SetCameraFade(dustMat, 0.1f, 0.4f);
        dust = ParticleFX.NewSystem("Dust", root.transform, dustMat, 80);
        ParticleFX.UseAtlas(dust, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(dust, 2.5f);
        sz = dust.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 1f, 2f);
        col = dust.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.08f, 0.3f);

        var grainMat = ParticleFX.GetMaterial("FX Pickup Grains", ParticleFX.ChunkAtlas(), 0f);
        ParticleFX.MakeCutout(grainMat, 0.5f);
        grains = ParticleFX.NewSystem("Grains", root.transform, grainMat, 150);
        var main = grains.main;
        main.gravityModifier = 1f;
        ParticleFX.UseAtlas(grains, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        BuildFX.Collide(grains, 0.15f, 0.7f, 0.5f, ParticleSystemCollisionQuality.Medium);
        BuildFX.Shrink(grains);
        return true;
    }
}
