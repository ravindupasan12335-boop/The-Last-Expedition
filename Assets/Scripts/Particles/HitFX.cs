using UnityEngine;

/// <summary>
/// Melee hit confirmation: a clear burst where an axe, machete, spear (or a club later) lands. What comes out
/// depends on what was hit:
///   Animals        a spray of blood out of the wound, a faint red mist, drops that land and a few small
///                  stains on the ground under it. Birds (ostrich, perched birds) also lose a few feathers.
///   Stone / metal  a white-hot flash, sparks that bounce, plus grit and a little stone dust (stone only).
///   Ground         a puff of dust and grains in the ground's own colour (sand dust on sand, dirt on dirt...).
///   Wood           left to WoodChopFX for axes; spears get a small burst of chips.
///   Plants / grass bushes, ferns, vines, berries, or grassy ground: torn leaves and grass (PlantCutFX).
///   Anything else  a small puff and grains in the colour of what was hit.
///
/// Nothing to set up. The weapon scripts call (one line each):
///   HitFX.MeleeHit(raycastHit, swingFrom, swingDirection);            // swings and stabs
///   HitFX.Hit(collider, point, normal, direction, strength);          // thrown spear impacts
/// To see it: Play mode, Tools > Particles > Test Melee Hits (hits whatever you look at; shows all kinds if nothing).
/// </summary>
public static class HitFX
{
    public static bool Enabled = true;

    static readonly Color Blood = new Color(0.46f, 0.03f, 0.03f);
    static readonly Color DarkBlood = new Color(0.28f, 0.01f, 0.015f);
    static readonly Color Stone = new Color(0.55f, 0.53f, 0.5f);
    static readonly Color Spark = new Color(1f, 0.72f, 0.35f);
    static readonly Color Feather = new Color(0.45f, 0.4f, 0.34f);
    static readonly Color DefaultBark = new Color(0.42f, 0.34f, 0.26f);

    static readonly string[] MetalWords = { "metal", "steel", "iron", "chrome", "copper", "aluminium", "aluminum" };

    static GameObject root;
    static ParticleSystem drops, mist, stains, feathers, sparks, flash, grit, dust, grains;
    static Mesh quad;
    static readonly GroundSurface.Sample groundSample = new GroundSurface.Sample();
    static readonly GroundSurface.Rule[] groundRules = GroundSurface.DefaultRules;

    enum Kind { Creature, Bird, Wood, Stone, Metal, Ground, Plant, Other }
    static PlantCutFX.Kind plantKind;

    // ------------------------------------------------------------------ Calls from the weapons

    /// <summary>
    /// A swing or stab landed (the hit from the weapon's sphere cast). <paramref name="swingFrom"/> is where it came
    /// from (the camera), <paramref name="swingDirection"/> where it went. <paramref name="chipWood"/>: also throw wood
    /// chips when it's wood (leave false for axes: WoodChopFX already does that).
    /// </summary>
    public static void MeleeHit(RaycastHit hit, Vector3 swingFrom, Vector3 swingDirection, float strength = 1f, bool chipWood = false)
    {
        if (!Enabled || hit.collider == null) return;
        Vector3 point = hit.point, normal = hit.normal;
        if (hit.distance <= 0f || point == Vector3.zero)
        {
            // The cast started already touching it: Unity gives no point, so take the nearest spot on its surface
            point = hit.collider.ClosestPoint(swingFrom);
            normal = swingFrom - point;
        }
        Hit(hit.collider, point, normal, swingDirection, strength, chipWood, hit);
    }

    /// <summary>Something hit <paramref name="target"/> at <paramref name="point"/> going <paramref name="direction"/> (a thrown spear...).</summary>
    public static void Hit(Collider target, Vector3 point, Vector3 normal, Vector3 direction, float strength = 1f, bool chipWood = true)
        => Hit(target, point, normal, direction, strength, chipWood, null);

    static void Hit(Collider target, Vector3 point, Vector3 normal, Vector3 direction, float strength, bool chipWood, RaycastHit? hit)
    {
        if (!Enabled || target == null || !Ready()) return;
        if (direction.sqrMagnitude < 1e-6f) direction = Camera.main != null ? Camera.main.transform.forward : Vector3.forward;
        direction.Normalize();
        if (normal.sqrMagnitude < 1e-6f) normal = -direction;
        normal.Normalize();
        if (Vector3.Dot(normal, direction) > 0f) normal = -normal;   // always out of the surface, towards the hitter
        strength = Mathf.Clamp(strength, 0.2f, 2f);

        Color color;
        switch (KindOf(target, point, hit, out color))
        {
            case Kind.Creature: Bleed(point, normal, direction, strength); break;
            case Kind.Bird: Bleed(point, normal, direction, strength * 0.8f); Feathers(point, normal, direction, color, strength); break;
            case Kind.Wood: if (chipWood) WoodChopFX.Chips(point, normal, direction, color, 0.45f * strength); break;
            case Kind.Metal: Sparks(point, normal, direction, strength, true); break;
            case Kind.Stone: Sparks(point, normal, direction, strength, false); Grit(point, normal, direction, color, strength); break;
            case Kind.Plant: PlantCutFX.Cut(point, normal, direction, plantKind, color, null, strength); break;
            case Kind.Ground: Puff(point, normal, direction, color, strength, 1f); break;
            default: Puff(point, normal, direction, color, strength, 0.6f); break;
        }
    }

    // ------------------------------------------------------------------ What was hit

    /// <summary>What this is made of, for sounds: "Creature", "Bird", "Wood", "Stone", "Metal", "Ground", "Plant" or "Other".</summary>
    public static string Surface(Collider col, Vector3 point)
    {
        if (col == null) return "Other";
        return KindOf(col, point, null, out _).ToString();
    }

    static Kind KindOf(Collider col, Vector3 point, RaycastHit? hit, out Color color)
    {
        color = Stone;
        // Animals, alive or a ragdoll
        if (col.GetComponentInParent<OstrichAI>() != null || col.GetComponentInParent<PerchedBirdAI>() != null)
        {
            color = BodyColor(col, Feather);
            return Kind.Bird;
        }
        if (col.GetComponentInParent<LeopardAI>() != null || col.GetComponentInParent<AlligatorAI>() != null
            || col.GetComponentInParent<PreyAI>() != null || col.GetComponentInParent<SnakeAI>() != null
            || col.GetComponentInParent<CreatureRagdoll>() != null || col.GetComponentInParent<SnakeRagdoll>() != null)
            return Kind.Creature;

        // Ravindu's plants (bushes, rose bush, banana, bamboo): known by their scripts, with their own colour
        if (PlantCutFX.Classify(col, out PlantCutFX.Kind ravPlant, out Color ravColor))
        {
            plantKind = ravPlant;
            color = ravColor;
            return Kind.Plant;
        }

        // Plants: anything called bush / fern / plant / vine / berry... (on it, its parents or its material)
        PlantCutFX.Kind? plant = null;
        int depth = 0;
        for (Transform t = col.transform; t != null && depth < 4 && plant == null; t = t.parent, depth++) plant = PlantCutFX.KindOf(t.name);
        Material pm = MaterialOf(col);
        if (plant == null && pm != null) plant = PlantCutFX.KindOf(pm.name);
        if (plant != null)
        {
            plantKind = plant.Value;
            color = pm != null ? BuildFX.ColorOf(pm, BuildFX.Stuff.PalmLeaf) : PlantCutFX.LeafGreen;
            return Kind.Plant;
        }

        if (WoodChopFX.IsWood(col)) { color = BarkColor(col); return Kind.Wood; }

        // The terrain: what's painted there
        if (col is TerrainCollider)
        {
            if (hit.HasValue) GroundSurface.Read(hit.Value, groundRules, null, groundSample);
            else groundSample.count = 0;
            if (groundSample.count == 0) { color = BuildFX.GroundDust(point, null); return Kind.Ground; }
            if (groundSample.grass > 0.25f || groundSample.Main == SurfaceType.Grass)
            {
                // Grassy here: the blade cuts grass (plus a little of the ground under it)
                plantKind = PlantCutFX.Kind.Grass;
                color = PlantCutFX.GrassGreen;
                Puff(point, hit.Value.normal, Vector3.down, Color.Lerp(groundSample.MainColor, Color.white, 0.3f), 1f, 0.35f);
                return Kind.Plant;
            }
            color = groundSample.MainColor;
            if (groundSample.Main == SurfaceType.Stone) return Kind.Stone;
            color = Color.Lerp(color, Color.white, 0.3f);
            color.a = 1f;
            return Kind.Ground;
        }

        // A mesh: what its material is called
        Material m = MaterialOf(col);
        string names = (col.name + " " + (m != null ? m.name : "")).ToLowerInvariant();
        if (BuildFX.StuffOf(names) == BuildFX.Stuff.Stone || GroundSurface.Classify(groundRules, names) == SurfaceType.Stone)
        {
            color = m != null ? BuildFX.ColorOf(m, BuildFX.Stuff.Stone) : Stone;
            return Kind.Stone;
        }
        foreach (var w in MetalWords) if (names.Contains(w)) { color = m != null ? BuildFX.ColorOf(m, BuildFX.Stuff.Stone) : Stone; return Kind.Metal; }
        SurfaceType ground = GroundSurface.Classify(groundRules, names);
        color = m != null ? BuildFX.ColorOf(m, BuildFX.Stuff.Other) : BuildFX.GroundDust(point, null);
        if (ground == SurfaceType.Sand || ground == SurfaceType.Dirt || ground == SurfaceType.Mud || ground == SurfaceType.Grass)
        {
            color = Color.Lerp(color, Color.white, 0.3f);
            color.a = 1f;
            return Kind.Ground;
        }
        return Kind.Other;
    }

    static Material MaterialOf(Collider col)
    {
        var r = col.GetComponent<Renderer>();
        if (r == null || r is ParticleSystemRenderer) r = col.GetComponentInParent<Renderer>();
        if (r == null) r = col.GetComponentInChildren<Renderer>();
        return r != null ? r.sharedMaterial : null;
    }

    static Color BodyColor(Collider col, Color fallback)
    {
        Transform body = col.attachedRigidbody != null ? col.attachedRigidbody.transform : col.transform;
        var r = body.GetComponentInChildren<SkinnedMeshRenderer>();
        if (r == null) r = body.root.GetComponentInChildren<SkinnedMeshRenderer>();
        return r != null && r.sharedMaterial != null ? BuildFX.ColorOf(r.sharedMaterial, BuildFX.Stuff.Other) : fallback;
    }

    static Color BarkColor(Collider col)
    {
        Material m = MaterialOf(col);
        return m != null ? BuildFX.ColorOf(m, BuildFX.Stuff.Wood) : DefaultBark;
    }

    // ------------------------------------------------------------------ The bursts

    /// <summary>Blood: a spray out of the wound, a faint red mist, drops that land, and a few stains on the ground.</summary>
    public static void Bleed(Vector3 point, Vector3 normal, Vector3 direction, float strength)
    {
        if (!Enabled || !Ready()) return;
        float light = ParticleFX.SceneBrightness();
        var p = new ParticleSystem.EmitParams();
        Vector3 side = Vector3.Cross(Vector3.up, direction);
        if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(normal, direction);
        side.Normalize();

        // The spray: most goes on through, with the blow; some splashes back out of the wound
        int n = Mathf.RoundToInt(Random.Range(20, 30) * strength);
        for (int i = 0; i < n; i++)
        {
            bool back = Random.value < 0.35f;
            Vector3 d = (back ? normal * 1.1f : direction * 0.9f + normal * 0.25f)
                      + side * Random.Range(-0.8f, 0.8f) + Vector3.up * Random.Range(0f, 0.8f) + Random.insideUnitSphere * 0.3f;
            p.position = point + Random.insideUnitSphere * 0.03f;
            p.velocity = d.normalized * Random.Range(1.5f, 4.5f) * Mathf.Lerp(0.8f, 1.15f, strength - 0.5f);
            p.startSize = Random.Range(0.012f, 0.035f);
            p.startLifetime = Random.Range(1.4f, 2.2f);
            p.startColor = ParticleFX.Lit(Vary(Color.Lerp(Blood, DarkBlood, Random.value * 0.6f), 0.12f), light);
            drops.Emit(p, 1);
        }

        // A faint mist of fine droplets hanging where it hit
        n = Mathf.RoundToInt(Random.Range(3, 5) * strength);
        for (int i = 0; i < n; i++)
        {
            p.position = point + normal * 0.05f + Random.insideUnitSphere * 0.05f;
            p.velocity = (direction * 0.5f + normal * 0.3f + Random.insideUnitSphere * 0.4f) * Random.Range(0.4f, 1f);
            p.startSize = Random.Range(0.12f, 0.22f) * Mathf.Sqrt(strength);
            p.startLifetime = Random.Range(0.5f, 0.9f);
            p.rotation = Random.value * 360f;
            Color c = Vary(Blood, 0.1f);
            c.a = Random.Range(0.3f, 0.45f);
            p.startColor = ParticleFX.Lit(c, light);
            mist.Emit(p, 1);
        }
        p.rotation = 0f;

        // In water: ripples instead of stains
        if (ParticleFX.InWater(point, out float surface) || ParticleFX.InWater(point + Vector3.down * 0.6f, out surface))
        {
            ParticleFX.Ripple(new Vector3(point.x, surface, point.z), 0.4f * strength);
            return;
        }

        // A few stains on the ground, mostly beyond the animal (where the spray went)
        n = Mathf.RoundToInt(Random.Range(2, 5) * strength);
        Vector3 flat = new Vector3(direction.x, 0f, direction.z).normalized;
        for (int i = 0; i < n; i++)
        {
            Vector3 at = point + flat * Random.Range(-0.2f, 0.9f) + side * Random.Range(-0.5f, 0.5f);
            if (!GroundBelow(at, out RaycastHit g)) continue;
            p.position = g.point + g.normal * 0.015f;
            p.velocity = Vector3.zero;
            p.startSize = Random.Range(0.06f, 0.2f);
            p.startLifetime = Random.Range(10f, 16f);
            p.rotation3D = (Quaternion.FromToRotation(Vector3.up, g.normal) * Quaternion.Euler(90f, Random.value * 360f, 0f)).eulerAngles;
            p.startColor = ParticleFX.Lit(Vary(DarkBlood, 0.15f), light);
            stains.Emit(p, 1);
        }
        p.rotation3D = Vector3.zero;
    }

    /// <summary>A few feathers knocked loose: they drift down slowly, rocking.</summary>
    public static void Feathers(Vector3 point, Vector3 normal, Vector3 direction, Color color, float strength)
    {
        if (!Enabled || !Ready()) return;
        float light = ParticleFX.SceneBrightness();
        var p = new ParticleSystem.EmitParams();
        int n = Mathf.RoundToInt(Random.Range(4, 8) * strength);
        for (int i = 0; i < n; i++)
        {
            p.position = point + Random.insideUnitSphere * 0.1f;
            p.velocity = (direction * 0.6f + normal * 0.5f + Vector3.up * Random.Range(0.3f, 1f) + Random.insideUnitSphere * 0.6f) * Random.Range(0.8f, 2.2f);
            p.startSize = Random.Range(0.05f, 0.1f);
            p.startLifetime = Random.Range(4f, 6.5f);
            p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
            Color c = Random.value < 0.3f ? Color.Lerp(color, Color.white, 0.45f) : color;  // pale down among the darker feathers
            p.startColor = ParticleFX.Lit(Vary(c, 0.12f), light);
            feathers.Emit(p, 1);
        }
    }

    /// <summary>Stone or metal: a white-hot flash and sparks that skip off it. Metal sparks more and brighter.</summary>
    public static void Sparks(Vector3 point, Vector3 normal, Vector3 direction, float strength, bool metal)
    {
        if (!Enabled || !Ready()) return;
        var p = new ParticleSystem.EmitParams();
        Vector3 skip = Vector3.Reflect(direction, normal);                        // they glance off the surface
        int n = Mathf.RoundToInt((metal ? Random.Range(14, 22) : Random.Range(6, 11)) * strength);
        for (int i = 0; i < n; i++)
        {
            Vector3 d = skip * 0.8f + normal * 0.4f + Random.insideUnitSphere * 0.75f + Vector3.up * Random.Range(0f, 0.4f);
            p.position = point + normal * 0.01f;
            p.velocity = d.normalized * Random.Range(2.5f, metal ? 8f : 6f);
            p.startSize = Random.Range(0.008f, 0.016f);
            p.startLifetime = Random.Range(0.25f, metal ? 0.8f : 0.5f);
            p.startColor = Color.Lerp(Spark, Color.white, Random.value * 0.5f);
            sparks.Emit(p, 1);
        }

        // The flash: one bright blink right at the point of impact
        p.position = point + normal * 0.03f;
        p.velocity = Vector3.zero;
        p.startSize = Random.Range(0.18f, 0.28f) * Mathf.Sqrt(strength) * (metal ? 1.2f : 0.9f);
        p.startLifetime = Random.Range(0.06f, 0.09f);
        p.rotation = Random.value * 360f;
        p.startColor = new Color(1f, 0.9f, 0.7f, 1f);
        flash.Emit(p, 1);
    }

    /// <summary>Stone: chips and grit knocked off, and a little puff of stone dust.</summary>
    public static void Grit(Vector3 point, Vector3 normal, Vector3 direction, Color stoneColor, float strength)
    {
        if (!Enabled || !Ready()) return;
        float light = ParticleFX.SceneBrightness();
        var p = new ParticleSystem.EmitParams();
        int n = Mathf.RoundToInt(Random.Range(6, 11) * strength);
        for (int i = 0; i < n; i++)
        {
            p.position = point + normal * 0.02f + Random.insideUnitSphere * 0.02f;
            p.velocity = (normal + Random.insideUnitSphere * 0.7f + Vector3.up * Random.Range(0f, 0.6f)).normalized * Random.Range(1.5f, 4f);
            p.startSize = Random.Range(0.012f, 0.03f);
            p.startLifetime = Random.Range(1.8f, 3f);
            p.rotation = Random.value * 360f;
            p.startColor = ParticleFX.Lit(Vary(Color.Lerp(stoneColor, Color.white, Random.value * 0.25f), 0.12f), light);
            grit.Emit(p, 1);
        }
        Color d = Color.Lerp(stoneColor, Color.white, 0.45f);
        DustPuff(point, normal, direction, d, 0.6f * strength, light);
    }

    /// <summary>Ground or anything else: grains thrown up and a puff of dust, in <paramref name="color"/>.</summary>
    public static void Puff(Vector3 point, Vector3 normal, Vector3 direction, Color color, float strength, float amount)
    {
        if (!Enabled || !Ready()) return;
        float light = ParticleFX.SceneBrightness();
        var p = new ParticleSystem.EmitParams();
        int n = Mathf.RoundToInt(Random.Range(10, 16) * strength * amount);
        for (int i = 0; i < n; i++)
        {
            p.position = point + normal * 0.02f + Random.insideUnitSphere * 0.03f;
            p.velocity = (normal + Random.insideUnitSphere * 0.8f + Vector3.up * Random.Range(0.1f, 0.7f) - direction * 0.2f).normalized * Random.Range(1f, 3.2f);
            p.startSize = Random.Range(0.01f, 0.025f);
            p.startLifetime = Random.Range(1.2f, 2f);
            p.rotation = Random.value * 360f;
            p.startColor = ParticleFX.Lit(Vary(Color.Lerp(color, Color.black, Random.value * 0.3f), 0.1f), light);
            grains.Emit(p, 1);
        }
        DustPuff(point, normal, direction, color, strength * amount, light);
    }

    static void DustPuff(Vector3 point, Vector3 normal, Vector3 direction, Color color, float strength, float light)
    {
        var p = new ParticleSystem.EmitParams();
        int n = Mathf.Max(2, Mathf.RoundToInt(Random.Range(3, 6) * strength));
        for (int i = 0; i < n; i++)
        {
            p.position = point + normal * Random.Range(0.04f, 0.12f) + Random.insideUnitSphere * 0.05f;
            p.velocity = (normal * Random.Range(0.3f, 0.9f) + Random.insideUnitSphere * 0.3f + Vector3.up * 0.15f);
            p.startSize = Random.Range(0.14f, 0.26f) * Mathf.Sqrt(Mathf.Max(0.3f, strength));
            p.startLifetime = Random.Range(0.9f, 1.6f);
            p.rotation = Random.value * 360f;
            Color c = color;
            c.a = Random.Range(0.3f, 0.45f);
            p.startColor = ParticleFX.Lit(c, light);
            dust.Emit(p, 1);
        }
    }

    static bool GroundBelow(Vector3 at, out RaycastHit best)
    {
        best = default;
        float bestDist = float.MaxValue;
        foreach (var h in Physics.RaycastAll(at + Vector3.up * 1.5f, Vector3.down, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore))
        {
            if (h.rigidbody != null) continue;                                    // not on the animal itself, nor on loose things
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            if (h.distance < bestDist) { bestDist = h.distance; best = h; }
        }
        return bestDist < float.MaxValue;
    }

    static Color Vary(Color c, float amount)
    {
        float k = 1f + Random.Range(-amount, amount);
        return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), c.a);
    }

    // ------------------------------------------------------------------ Systems

    static bool Ready()
    {
        if (root != null) return true;
        root = new GameObject("Hit FX");
        quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // Blood drops: stretched along their flight, they land and stop (no bounce), then soak away
        var dropMat = ParticleFX.GetMaterial("FX Blood Drops", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(dropMat, 0.05f, 0.15f);
        drops = ParticleFX.NewSystem("Blood Drops", root.transform, dropMat, 400);
        var main = drops.main;
        main.gravityModifier = 1f;
        var r = drops.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.025f;
        r.lengthScale = 1.3f;
        CampfireFX.Drag(drops, 0.4f);
        BuildFX.Collide(drops, 0f, 1f, 0.5f, ParticleSystemCollisionQuality.Medium);
        BuildFX.Shrink(drops);

        var mistMat = ParticleFX.GetMaterial("FX Blood Mist", ParticleFX.PuffAtlas(), 0.3f);
        ParticleFX.SetCameraFade(mistMat, 0.1f, 0.4f);
        mist = ParticleFX.NewSystem("Blood Mist", root.transform, mistMat, 80);
        ParticleFX.UseAtlas(mist, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(mist, 3f);
        var sz = mist.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 1f, 1.8f);
        var col = mist.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.05f, 0.2f);

        // Stains: flat splats lying on the ground, shrinking away at the end
        var stainMat = ParticleFX.GetMaterial("FX Blood Stains", ParticleFX.ChunkAtlas(), 0f);
        ParticleFX.MakeCutout(stainMat, 0.45f);
        stainMat.SetFloat("_Cull", 0f);
        stains = ParticleFX.NewSystem("Blood Stains", root.transform, stainMat, 120);
        main = stains.main;
        main.startRotation3D = true;
        ParticleFX.UseAtlas(stains, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        r = stains.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        sz = stains.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.6f, 0.04f, 1f, 0.8f, 1f, 1f, 0f);   // spreads a little as it lands

        // Feathers: oval leaf shapes, falling slowly, rocking side to side
        var featherMat = ParticleFX.GetMaterial("FX Feathers", ParticleFX.LeafAtlas(), 0f);
        ParticleFX.MakeCutout(featherMat, 0.5f);
        featherMat.SetFloat("_Cull", 0f);
        ParticleFX.SetCameraFade(featherMat, 0.05f, 0.15f);
        feathers = ParticleFX.NewSystem("Feathers", root.transform, featherMat, 60);
        main = feathers.main;
        main.startRotation3D = true;
        main.gravityModifier = 0.12f;
        ParticleFX.UseAtlas(feathers, ParticleFX.LeafCols, ParticleFX.LeafRows, -1);
        var sheet = feathers.textureSheetAnimation;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);                     // frame 0: the small oval
        r = feathers.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        CampfireFX.Drag(feathers, 2.5f);
        BuildFX.Spin(feathers, 1.5f, 4f);
        BuildFX.Collide(feathers, 0f, 1f, 0.3f, ParticleSystemCollisionQuality.Medium);
        BuildFX.Shrink(feathers);
        var noise = feathers.noise;
        noise.enabled = true;
        noise.strength = 0.6f;
        noise.frequency = 0.8f;
        noise.scrollSpeed = 0.4f;
        noise.damping = true;

        // Sparks: glowing streaks that cool from white to orange to red, and skip off the ground
        var sparkMat = ParticleFX.GetMaterial("FX Hit Sparks", ParticleFX.DropTexture(), 0f);
        ParticleFX.MakeAdditive(sparkMat, 4f);
        ParticleFX.SetCameraFade(sparkMat, 0.05f, 0.12f);
        sparks = ParticleFX.NewSystem("Sparks", root.transform, sparkMat, 200);
        main = sparks.main;
        main.gravityModifier = 1f;
        r = sparks.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.035f;
        r.lengthScale = 1.5f;
        col = sparks.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.6f, 0.2f), 0.4f), new GradientColorKey(new Color(0.9f, 0.2f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        CampfireFX.Drag(sparks, 0.6f);
        BuildFX.Collide(sparks, 0.45f, 0.35f, 0.5f, ParticleSystemCollisionQuality.Medium);

        var flashMat = ParticleFX.GetMaterial("FX Hit Flash", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(flashMat, 3f);
        ParticleFX.SetCameraFade(flashMat, 0.05f, 0.15f);
        flash = ParticleFX.NewSystem("Flash", root.transform, flashMat, 20);
        sz = flash.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.6f, 0.3f, 1f, 1f, 1.2f);
        col = flash.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0f, 0.3f, 1f, 1f);

        // Stone grit: tiny chips that fall and lie a moment
        var gritMat = ParticleFX.GetMaterial("FX Hit Grit", ParticleFX.ChunkAtlas(), 0f);
        ParticleFX.MakeCutout(gritMat, 0.5f);
        ParticleFX.SetCameraFade(gritMat, 0.05f, 0.15f);
        grit = ParticleFX.NewSystem("Grit", root.transform, gritMat, 200);
        main = grit.main;
        main.gravityModifier = 1f;
        ParticleFX.UseAtlas(grit, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        var rot = grit.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-10f, 10f);
        CampfireFX.Drag(grit, 0.5f);
        BuildFX.Collide(grit, 0.3f, 0.5f, 0.5f, ParticleSystemCollisionQuality.Medium);
        BuildFX.Shrink(grit);

        // Ground grains: sand / soil specks thrown up
        var grainMat = ParticleFX.GetMaterial("FX Hit Grains", ParticleFX.ChunkAtlas(), 0f);
        ParticleFX.MakeCutout(grainMat, 0.5f);
        ParticleFX.SetCameraFade(grainMat, 0.05f, 0.15f);
        grains = ParticleFX.NewSystem("Grains", root.transform, grainMat, 300);
        main = grains.main;
        main.gravityModifier = 1f;
        ParticleFX.UseAtlas(grains, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        CampfireFX.Drag(grains, 0.8f);
        BuildFX.Collide(grains, 0.15f, 0.7f, 0.5f, ParticleSystemCollisionQuality.Medium);
        BuildFX.Shrink(grains);

        var dustMat = ParticleFX.GetMaterial("FX Hit Dust", ParticleFX.PuffAtlas(), 0.3f);
        ParticleFX.SetCameraFade(dustMat, 0.1f, 0.4f);
        dust = ParticleFX.NewSystem("Dust", root.transform, dustMat, 100);
        ParticleFX.UseAtlas(dust, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(dust, 2.5f);
        sz = dust.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 1f, 2.2f);
        col = dust.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.06f, 0.25f);
        return true;
    }
}
