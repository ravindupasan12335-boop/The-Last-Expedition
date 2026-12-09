using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Building effects. The bits that fly always match what the piece is MADE of, read from the item it needs
/// (a GhostSlot's "Required Item"), so a campfire (sticks + stones) gives wood and stone bits and never leaves,
/// and a shelter thatched with palm leaves gives palm leaves, with banana leaves broad banana leaves.
///
///   Placed     - a blueprint is put down: a clean ring of dust (the ground's own colour) puffs out around its footprint.
///   PieceFilled- one piece of the blueprint is filled (F): a small puff and a few bits of that material.
///   Completed  - the last piece goes in and the structure appears: a bigger dust ring around it.
///   Collapse   - a built structure breaks or is taken down: planks / sticks, stone bits and leaves fall out of it,
///                and a dust cloud hangs in the air for a few seconds.
///
/// The building scripts already call the first three. Collapse is for when breaking / taking down exists:
///   BuildFX.Collapse(structure);          // effect only
///   BuildFX.Collapse(structure, true);    // effect, and remove the structure
/// </summary>
public static class BuildFX
{
    public static bool Enabled = true;

    public enum Stuff { Wood, Stone, PalmLeaf, BananaLeaf, Fiber, Other }

    static readonly Color DefaultWood = new Color(0.47f, 0.35f, 0.23f);
    static readonly Color DefaultStone = new Color(0.55f, 0.53f, 0.5f);
    static readonly Color DefaultPalm = new Color(0.5f, 0.52f, 0.24f);
    static readonly Color DefaultBanana = new Color(0.3f, 0.52f, 0.16f);
    static readonly Color DefaultFiber = new Color(0.55f, 0.48f, 0.3f);
    static readonly Color DefaultDust = new Color(0.82f, 0.75f, 0.62f);

    static GameObject root;
    static ParticleSystem dust, grains, wood, stone, palm, banana;
    static Mesh quad;
    static readonly GroundSurface.Sample groundSample = new GroundSurface.Sample();
    static readonly GroundSurface.Rule[] groundRules = GroundSurface.DefaultRules;

    // ------------------------------------------------------------------ What things are made of

    /// <summary>What a building material item is: "Stick" / "Log" → Wood, "Stone" → Stone, "Banana Leaf" → BananaLeaf...</summary>
    public static Stuff StuffOf(string itemName)
    {
        string n = (itemName ?? "").ToLowerInvariant();
        if (n.Contains("banana")) return Stuff.BananaLeaf;
        if (n.Contains("leaf") || n.Contains("leaves") || n.Contains("palm") || n.Contains("frond") || n.Contains("thatch")) return Stuff.PalmLeaf;
        if (n.Contains("stone") || n.Contains("rock") || n.Contains("pebble") || n.Contains("flint") || n.Contains("boulder")) return Stuff.Stone;
        if (n.Contains("rope") || n.Contains("liana") || n.Contains("vine") || n.Contains("fiber") || n.Contains("fibre")) return Stuff.Fiber;
        if (n.Contains("stick") || n.Contains("log") || n.Contains("wood") || n.Contains("branch") || n.Contains("plank")
            || n.Contains("twig") || n.Contains("bamboo") || n.Contains("pole") || n.Contains("bark") || n.Contains("timber")) return Stuff.Wood;
        return Stuff.Other;
    }

    static Color DefaultColor(Stuff s)
    {
        switch (s)
        {
            case Stuff.Wood: return DefaultWood;
            case Stuff.Stone: return DefaultStone;
            case Stuff.PalmLeaf: return DefaultPalm;
            case Stuff.BananaLeaf: return DefaultBanana;
            case Stuff.Fiber: return DefaultFiber;
            default: return DefaultDust;
        }
    }

    /// <summary>The colour of a material (its texture's average x its tint), kept in a sensible range.</summary>
    internal static Color ColorOf(Material m, Stuff s)
    {
        if (m == null || m == BuildMaterials.Ghost || m == BuildMaterials.GhostHover) return DefaultColor(s);
        Color tint = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
        Color c = m.mainTexture != null ? ParticleFX.AverageColor(m.mainTexture) * tint : tint;
        float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
        if (max < 0.001f) return DefaultColor(s);
        c *= Mathf.Clamp(max, 0.2f, 0.75f) / max;
        c.a = 1f;
        return c;
    }

    // ------------------------------------------------------------------ Calls from the building code

    /// <summary>A blueprint (ghost) was put down: a clean ring of dust around its footprint.</summary>
    public static void Placed(GameObject blueprint)
    {
        if (!Enabled || blueprint == null || !Ready()) return;
        Bounds b = BoundsOf(blueprint);
        DustRing(b, blueprint.transform, 1f);
    }

    /// <summary>One piece of a blueprint was filled: a small puff and a few bits of what it's made of.</summary>
    public static void PieceFilled(GhostSlot slot)
    {
        if (!Enabled || slot == null || !Ready()) return;
        Stuff s = StuffOf(slot.requiredItemID);
        Color c = ColorOf(slot.solidMaterial, s);
        Bounds b = BoundsOf(slot.gameObject);
        float light = ParticleFX.SceneBrightness();

        // Small puff of dust where it was set down
        Color dustColor = GroundDust(b.center, slot.transform.root);
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < 5; i++)
        {
            p.position = new Vector3(b.center.x, b.min.y, b.center.z) + Random.insideUnitSphere * Mathf.Max(0.05f, b.extents.magnitude * 0.4f);
            p.velocity = new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(0.1f, 0.5f), Random.Range(-0.5f, 0.5f));
            p.startSize = Random.Range(0.12f, 0.24f);
            p.startLifetime = Random.Range(0.8f, 1.4f);
            p.rotation = Random.value * 360f;
            Color d = dustColor;
            d.a = Random.Range(0.25f, 0.4f);
            p.startColor = ParticleFX.Lit(d, light);
            dust.Emit(p, 1);
        }
        Bits(s, c, b, 0.25f, light, false);
    }

    /// <summary>The structure is finished: a bigger ring of dust around it. Also remembers what it was built from.</summary>
    public static void Completed(GhostBuilding blueprint, GameObject built)
    {
        if (blueprint == null) return;
        if (built != null)
        {
            var from = built.GetComponent<BuiltFrom>();
            if (from == null) from = built.AddComponent<BuiltFrom>();
            from.Clear();
            foreach (var slot in blueprint.GetComponentsInChildren<GhostSlot>(true))
            {
                Stuff s = StuffOf(slot.requiredItemID);
                from.Add(s, ColorOf(slot.solidMaterial, s));
            }
        }
        if (!Enabled || !Ready()) return;
        GameObject source = built != null ? built : blueprint.gameObject;
        DustRing(BoundsOf(source), source.transform, 1.5f);
    }

    /// <summary>
    /// A built structure breaks or is taken down: its pieces (wood, stone, leaves: whatever it was built from) fall out,
    /// and a dust cloud hangs over the spot for a few seconds. <paramref name="removeIt"/>: also remove the structure.
    /// </summary>
    public static void Collapse(GameObject structure, bool removeIt = false)
    {
        if (structure == null) return;
        if (Enabled && Ready())
        {
            Bounds b = BoundsOf(structure);
            float light = ParticleFX.SceneBrightness();
            var parts = WhatItsMadeOf(structure);
            float total = 0f;
            foreach (var part in parts) total += part.count;
            float sizeK = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) / 1.2f, 0.5f, 4f);
            foreach (var part in parts)
            {
                float share = total > 0f ? part.count / total : 1f;
                Bits(part.stuff, part.color, b, Mathf.Lerp(0.5f, 2.5f, share) * sizeK, light, true);
            }
            DustCloud(b, structure.transform, sizeK, light);
        }
        if (removeIt) Object.Destroy(structure);
    }

    // ------------------------------------------------------------------ Pieces

    struct Part { public Stuff stuff; public Color color; public int count; }

    static List<Part> WhatItsMadeOf(GameObject structure)
    {
        var list = new List<Part>();
        var from = structure.GetComponentInParent<BuiltFrom>();
        if (from != null && from.Count > 0)
        {
            for (int i = 0; i < from.Count; i++) list.Add(new Part { stuff = from.StuffAt(i), color = from.ColorAt(i), count = from.AmountAt(i) });
            return list;
        }
        // Not built from a blueprint: guess from its materials' names
        var counts = new Dictionary<Stuff, Part>();
        foreach (var r in structure.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                Stuff s = StuffOf(m.name);
                if (s == Stuff.Other) continue;
                counts.TryGetValue(s, out Part p);
                p.stuff = s;
                if (p.count == 0) p.color = ColorOf(m, s);
                p.count++;
                counts[s] = p;
            }
        }
        list.AddRange(counts.Values);
        if (list.Count == 0) list.Add(new Part { stuff = Stuff.Wood, color = DefaultWood, count = 1 });
        return list;
    }

    // Bits of one material. amount 1 ≈ a normal piece's worth. falling = from a collapse (spread through the whole shape).
    static void Bits(Stuff s, Color c, Bounds b, float amount, float light, bool falling)
    {
        var p = new ParticleSystem.EmitParams();
        Vector3 centre = b.center;
        int n;
        switch (s)
        {
            case Stuff.Wood:
            case Stuff.Fiber:
                n = Mathf.Max(2, Mathf.RoundToInt(12 * amount));
                for (int i = 0; i < n; i++)
                {
                    p.position = InBounds(b, falling);
                    p.velocity = Outward(p.position, centre, falling) * Random.Range(0.8f, 2.6f);
                    bool big = falling && Random.value < 0.4f;                          // a few plank / stick sized pieces
                    p.startSize = (s == Stuff.Fiber ? 0.6f : 1f) * (big ? Random.Range(0.18f, 0.4f) : Random.Range(0.04f, 0.12f));
                    p.startLifetime = Random.Range(3f, 5f);
                    p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
                    p.startColor = ParticleFX.Lit(Vary(c, 0.15f), light);
                    wood.Emit(p, 1);
                }
                break;

            case Stuff.Stone:
                n = Mathf.Max(3, Mathf.RoundToInt(10 * amount));
                for (int i = 0; i < n; i++)
                {
                    p.position = InBounds(b, falling);
                    p.velocity = Outward(p.position, centre, falling) * Random.Range(0.8f, 2.4f);
                    p.startSize = Random.Range(0.03f, falling ? 0.12f : 0.07f);
                    p.startLifetime = Random.Range(3f, 5f);
                    p.rotation = Random.value * 360f;
                    p.startColor = ParticleFX.Lit(Vary(c, 0.15f), light);
                    stone.Emit(p, 1);
                }
                n = Mathf.RoundToInt(16 * amount);                                    // and grit
                for (int i = 0; i < n; i++)
                {
                    p.position = InBounds(b, falling);
                    p.velocity = Outward(p.position, centre, falling) * Random.Range(0.6f, 2.2f);
                    p.startSize = Random.Range(0.008f, 0.02f);
                    p.startLifetime = Random.Range(0.8f, 1.6f);
                    p.startColor = ParticleFX.Lit(Vary(c, 0.1f), light);
                    grains.Emit(p, 1);
                }
                break;

            case Stuff.PalmLeaf:
            case Stuff.BananaLeaf:
                bool isBanana = s == Stuff.BananaLeaf;
                n = Mathf.Max(2, Mathf.RoundToInt((falling ? 22 : 5) * amount));
                for (int i = 0; i < n; i++)
                {
                    p.position = InBounds(b, falling);
                    p.velocity = Outward(p.position, centre, falling) * Random.Range(0.4f, 1.5f);
                    p.startSize = isBanana ? Random.Range(0.25f, 0.55f) : Random.Range(0.15f, 0.32f);
                    p.startLifetime = Random.Range(4f, 7f);
                    p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
                    Color leaf = Random.value < 0.25f ? Color.Lerp(c, new Color(0.62f, 0.52f, 0.26f), 0.6f) : c; // a few dried ones
                    p.startColor = ParticleFX.Lit(Vary(leaf, 0.12f), light);
                    (isBanana ? banana : palm).Emit(p, 1);
                }
                break;
        }
    }

    static Vector3 InBounds(Bounds b, bool whole)
    {
        if (!whole) return b.center + Vector3.Scale(Random.insideUnitSphere, b.extents) * 0.6f;
        return new Vector3(Random.Range(b.min.x, b.max.x), Random.Range(b.min.y + b.size.y * 0.15f, b.max.y), Random.Range(b.min.z, b.max.z));
    }

    static Vector3 Outward(Vector3 pos, Vector3 centre, bool falling)
    {
        Vector3 d = pos - centre;
        d.y = 0f;
        d = d.sqrMagnitude > 0.0001f ? d.normalized : Random.insideUnitSphere;
        return (d * (falling ? 0.7f : 1f) + Vector3.up * Random.Range(falling ? 0.1f : 0.6f, falling ? 0.8f : 1.3f) + Random.insideUnitSphere * 0.4f).normalized;
    }

    // ------------------------------------------------------------------ Dust

    // A clean ring of dust rolling out from the edge of a footprint, low over the ground, plus a few hopping grains
    static void DustRing(Bounds b, Transform ignore, float strength)
    {
        float light = ParticleFX.SceneBrightness();
        Vector3 c = b.center;
        float y = GroundHeight(c, ignore, b.min.y);
        Color dustColor = GroundDust(c, ignore);
        float hx = Mathf.Max(0.2f, b.extents.x), hz = Mathf.Max(0.2f, b.extents.z);
        float perimeter = 4f * (hx + hz);
        int n = Mathf.Clamp(Mathf.RoundToInt(perimeter * 5f * strength), 10, 90);
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < n; i++)
        {
            float a = (i + Random.value) / n * Mathf.PI * 2f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            // Point on the footprint's edge in that direction (an ellipse around the box)
            Vector3 edge = new Vector3(c.x + dir.x * hx * 1.05f, y + 0.05f, c.z + dir.z * hz * 1.05f);
            p.position = edge;
            p.velocity = dir * Random.Range(0.8f, 1.8f) * Mathf.Sqrt(strength) + Vector3.up * Random.Range(0.05f, 0.35f);
            p.startSize = Random.Range(0.25f, 0.45f) * Mathf.Sqrt(strength);
            p.startLifetime = Random.Range(1.2f, 2.2f);
            p.rotation = Random.value * 360f;
            Color d = dustColor;
            d.a = Random.Range(0.3f, 0.5f);
            p.startColor = ParticleFX.Lit(d, light);
            dust.Emit(p, 1);
        }
        n = Mathf.RoundToInt(n * 0.8f);
        for (int i = 0; i < n; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            p.position = new Vector3(c.x + dir.x * hx, y + 0.03f, c.z + dir.z * hz);
            p.velocity = dir * Random.Range(0.4f, 1.4f) + Vector3.up * Random.Range(0.8f, 1.8f);
            p.startSize = Random.Range(0.008f, 0.02f);
            p.startLifetime = Random.Range(0.6f, 1.2f);
            p.startColor = ParticleFX.Lit(Vary(dustColor * 0.85f, 0.1f), light);
            grains.Emit(p, 1);
        }
    }

    // The lingering cloud of a collapse: big soft puffs over the whole footprint that rise a little and hang
    static void DustCloud(Bounds b, Transform ignore, float sizeK, float light)
    {
        float y = GroundHeight(b.center, ignore, b.min.y);
        Color dustColor = GroundDust(b.center, ignore);
        int n = Mathf.Clamp(Mathf.RoundToInt(18 * sizeK), 10, 60);
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < n; i++)
        {
            p.position = new Vector3(Random.Range(b.min.x, b.max.x), y + Random.Range(0.1f, Mathf.Max(0.3f, b.size.y * 0.6f)), Random.Range(b.min.z, b.max.z));
            Vector3 out_ = p.position - b.center;
            out_.y = 0f;
            p.velocity = out_.normalized * Random.Range(0.3f, 1f) + Vector3.up * Random.Range(0.1f, 0.5f);
            p.startSize = Random.Range(0.5f, 0.9f) * Mathf.Sqrt(sizeK);
            p.startLifetime = Random.Range(4f, 7f);
            p.rotation = Random.value * 360f;
            Color d = dustColor;
            d.a = Random.Range(0.35f, 0.55f);
            p.startColor = ParticleFX.Lit(d, light);
            dust.Emit(p, 1);
        }
    }

    // The ground's colour under a spot, paled into dust (sand gives sandy dust, dirt brown dust...)
    internal static Color GroundDust(Vector3 at, Transform ignore)
    {
        if (!GroundHit(at, ignore, out RaycastHit hit)) return DefaultDust;
        GroundSurface.Read(hit, groundRules, null, groundSample);
        if (groundSample.count == 0) return DefaultDust;
        Color sum = Color.clear;
        float w = 0f;
        for (int i = 0; i < groundSample.count; i++) { sum += groundSample.layers[i].color * groundSample.layers[i].weight; w += groundSample.layers[i].weight; }
        Color c = w > 0f ? sum / w : DefaultDust;
        c = Color.Lerp(c, Color.white, 0.35f);
        c.a = 1f;
        return c;
    }

    static float GroundHeight(Vector3 at, Transform ignore, float fallback) => GroundHit(at, ignore, out RaycastHit hit) ? hit.point.y : fallback;

    static bool GroundHit(Vector3 at, Transform ignore, out RaycastHit best)
    {
        best = default;
        float bestDist = float.MaxValue;
        foreach (var h in Physics.RaycastAll(at + Vector3.up * 2f, Vector3.down, 10f, ~(1 << 2), QueryTriggerInteraction.Ignore))
        {
            if (ignore != null && h.transform.IsChildOf(ignore)) continue;
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue;
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            if (h.distance < bestDist) { bestDist = h.distance; best = h; }
        }
        return bestDist < float.MaxValue;
    }

    static Bounds BoundsOf(GameObject go)
    {
        bool any = false;
        var b = new Bounds(go.transform.position, Vector3.one * 0.5f);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || !r.enabled) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (!any)
            foreach (var col in go.GetComponentsInChildren<Collider>())
            {
                if (!any) { b = col.bounds; any = true; } else b.Encapsulate(col.bounds);
            }
        return b;
    }

    static Color Vary(Color c, float amount)
    {
        float k = 1f + Random.Range(-amount, amount);
        return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f);
    }

    // ------------------------------------------------------------------ Particle systems

    static bool Ready()
    {
        if (root != null) return true;
        root = new GameObject("Build FX");
        quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        var dustMat = ParticleFX.GetMaterial("FX Build Dust", ParticleFX.PuffAtlas(), 0.4f);
        ParticleFX.SetCameraFade(dustMat, 0.3f, 1.2f);
        dust = ParticleFX.NewSystem("Dust", root.transform, dustMat, 400);
        ParticleFX.UseAtlas(dust, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(dust, 1.8f);
        var main = dust.main;
        main.gravityModifier = -0.01f;
        var sz = dust.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 0.25f, 1.3f, 1f, 2.6f);
        var col = dust.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.08f, 0.35f);
        var rot = dust.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
        var noise = dust.noise;
        noise.enabled = true;
        noise.strength = 0.2f;
        noise.frequency = 0.4f;
        noise.scrollSpeed = 0.2f;
        noise.quality = ParticleSystemNoiseQuality.Medium;

        var grainMat = ParticleFX.GetMaterial("FX Build Grains", ParticleFX.ChunkAtlas(), 0f);
        grains = ParticleFX.NewSystem("Grains", root.transform, grainMat, 500);
        ParticleFX.UseAtlas(grains, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        main = grains.main;
        main.gravityModifier = 1f;
        CampfireFX.Drag(grains, 0.8f);
        Collide(grains, 0.2f, 0.7f, 0.5f, ParticleSystemCollisionQuality.Medium);
        col = grains.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.001f, 0.75f, 1f, 1f);

        var woodMat = ParticleFX.GetMaterial("FX Build Wood", ParticleFX.SplinterAtlas(), 0f);
        ParticleFX.MakeCutout(woodMat, 0.5f);
        wood = Solid("Wood Pieces", woodMat, 300, ParticleFX.SplinterCols, ParticleFX.SplinterRows, -1);
        main = wood.main;
        main.gravityModifier = 1f;
        CampfireFX.Drag(wood, 0.4f);
        Spin(wood, 5f, 14f);
        Collide(wood, 0.2f, 0.6f, 0.3f, ParticleSystemCollisionQuality.High);
        Shrink(wood);

        var stoneMat = ParticleFX.GetMaterial("FX Build Stone", ParticleFX.ChunkAtlas(), 0f);
        ParticleFX.MakeCutout(stoneMat, 0.5f);
        stone = ParticleFX.NewSystem("Stone Bits", root.transform, stoneMat, 300);
        ParticleFX.UseAtlas(stone, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        main = stone.main;
        main.gravityModifier = 1f;
        CampfireFX.Drag(stone, 0.2f);
        Collide(stone, 0.3f, 0.5f, 0.5f, ParticleSystemCollisionQuality.High);
        Shrink(stone);

        var leafMat = ParticleFX.GetMaterial("FX Build Leaves", ParticleFX.LeafAtlas(), 0f);
        ParticleFX.MakeCutout(leafMat, 0.45f);
        palm = Leaves("Palm Leaves", leafMat, 2);     // atlas frame 2: the long narrow palm leaflet
        banana = Leaves("Banana Leaves", leafMat, 3); // atlas frame 3: the broad leaf
        return true;
    }

    static ParticleSystem Solid(string name, Material mat, int max, int cols, int rows, int frame)
    {
        var ps = ParticleFX.NewSystem(name, root.transform, mat, max);
        var main = ps.main;
        main.startRotation3D = true;
        var sheet = ps.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = cols;
        sheet.numTilesY = rows;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.cycleCount = 1;
        int frames = cols * rows;
        sheet.frameOverTime = frame < 0
            ? new ParticleSystem.MinMaxCurve(0f, 0.999f)                    // a random piece shape each
            : new ParticleSystem.MinMaxCurve((frame + 0.5f) / frames);      // always this one
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        return ps;
    }

    static ParticleSystem Leaves(string name, Material mat, int frame)
    {
        var ps = Solid(name, mat, 400, ParticleFX.LeafCols, ParticleFX.LeafRows, frame);
        var main = ps.main;
        main.gravityModifier = 0.3f;
        CampfireFX.Drag(ps, 2.2f);
        Spin(ps, 1.4f, 5f);
        Collide(ps, 0f, 1f, 0.2f, ParticleSystemCollisionQuality.High);
        Shrink(ps);
        var noise = ps.noise;           // flutter on the way down, settling at the end
        noise.enabled = true;
        noise.separateAxes = true;
        var strength = ParticleFX.Curve(0f, 1f, 0.6f, 1f, 0.85f, 0f);
        noise.strengthX = new ParticleSystem.MinMaxCurve(0.9f, strength.curve);
        noise.strengthY = new ParticleSystem.MinMaxCurve(0.4f, strength.curve);
        noise.strengthZ = new ParticleSystem.MinMaxCurve(0.9f, strength.curve);
        noise.frequency = 0.5f;
        noise.scrollSpeed = 0.35f;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Medium;
        return ps;
    }

    // Turn while moving, stop when lying still
    internal static void Spin(ParticleSystem ps, float fullSpeed, float radiansPerSecond)
    {
        var s = ps.rotationBySpeed;
        s.enabled = true;
        s.separateAxes = true;
        s.range = new Vector2(0.05f, fullSpeed);
        var up = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.15f, 0.7f), new Keyframe(1f, 1f));
        var down = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.15f, -0.7f), new Keyframe(1f, -1f));
        s.x = new ParticleSystem.MinMaxCurve(radiansPerSecond, down, up);
        s.y = new ParticleSystem.MinMaxCurve(radiansPerSecond * 0.6f, down, up);
        s.z = new ParticleSystem.MinMaxCurve(radiansPerSecond, down, up);
    }

    internal static void Collide(ParticleSystem ps, float bounce, float dampen, float radiusScale, ParticleSystemCollisionQuality quality)
    {
        var c = ps.collision;
        c.enabled = true;
        c.type = ParticleSystemCollisionType.World;
        c.mode = ParticleSystemCollisionMode.Collision3D;
        c.quality = quality;
        c.enableDynamicColliders = false;
        c.bounce = bounce;
        c.dampen = dampen;
        c.lifetimeLoss = 0f;
        c.radiusScale = radiusScale;
        c.collidesWith = ~(1 << 2);
    }

    internal static void Shrink(ParticleSystem ps)
    {
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 1f, 0.88f, 1f, 1f, 0f);
    }
}
