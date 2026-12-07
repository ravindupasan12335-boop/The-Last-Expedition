using UnityEngine;

/// <summary>
/// Cutting plants: a quick burst of torn green bits where a blade goes through.
///   Grass    snipped blades of grass and a few fibres, flicked up and fluttering down.
///   Leafy    a bush / fern: torn leaf pieces and bits of stem, a few drifting slowly.
///   Vine     stringy bits of stem and some leaves.
///   Berry    leaves and stems, and a few berries knocked off that drop and bounce.
/// Always a fine spray of green sap specks too. Everything lands and lies a moment, then shrinks away.
///
/// Already working: a machete / axe swing into grassy ground or into anything called bush / fern / plant / shrub /
/// vine / berry (HitFX sends it here). For the harvesting code (fiber, vines, berries...), one line:
///   PlantCutFX.Cut(hitPoint, hitNormal, swingDirection, PlantCutFX.Kind.Berry);
/// To see it: Play mode, Tools > Particles > Test Plant Cut (each kind in turn, in front of you).
/// </summary>
public static class PlantCutFX
{
    public enum Kind { Grass, Leafy, Vine, Berry }

    public static bool Enabled = true;

    public static readonly Color GrassGreen = new Color(0.4f, 0.55f, 0.18f);
    public static readonly Color LeafGreen = new Color(0.25f, 0.45f, 0.14f);
    static readonly Color Stem = new Color(0.5f, 0.55f, 0.28f);
    static readonly Color Dry = new Color(0.62f, 0.55f, 0.3f);
    static readonly Color Sap = new Color(0.55f, 0.8f, 0.3f);
    static readonly Color BerryRed = new Color(0.6f, 0.06f, 0.12f);

    static GameObject root;
    static ParticleSystem leaves, blades, sap, berries;
    static Mesh quad;

    /// <summary>A blade went through a plant at <paramref name="point"/>. Colours default to the kind's usual greens.</summary>
    public static void Cut(Vector3 point, Vector3 normal, Vector3 swingDirection, Kind kind, Color? plantColor = null, Color? berryColor = null, float strength = 1f)
    {
        if (!Enabled || !Ready()) return;
        float light = ParticleFX.SceneBrightness();
        if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
        normal.Normalize();
        if (swingDirection.sqrMagnitude < 1e-6f) swingDirection = Vector3.forward;
        swingDirection.Normalize();
        Color green = plantColor ?? (kind == Kind.Grass ? GrassGreen : LeafGreen);
        Vector3 along = Vector3.ProjectOnPlane(swingDirection, normal).normalized;   // the way the blade went
        var p = new ParticleSystem.EmitParams();

        Vector3 Dir(float up) => (normal * 0.6f + along * Random.Range(0.2f, 1f) + Vector3.up * up + Random.insideUnitSphere * 0.6f).normalized;

        // ---- Grass blades (grass) and stems / fibres (everything)
        int n = Mathf.RoundToInt((kind == Kind.Grass ? Random.Range(16, 24) : kind == Kind.Vine ? Random.Range(10, 15) : Random.Range(5, 9)) * strength);
        for (int i = 0; i < n; i++)
        {
            bool blade = kind == Kind.Grass && Random.value < 0.8f;
            p.position = point + normal * 0.03f + Random.insideUnitSphere * 0.06f;
            p.velocity = Dir(Random.Range(0.4f, 1.2f)) * Random.Range(1.5f, 3.8f);
            p.startSize = blade ? Random.Range(0.06f, 0.12f) : Random.Range(0.05f, 0.1f);
            p.startLifetime = Random.Range(2.5f, 4f);
            p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
            Color c = blade ? Vary(Random.value < 0.15f ? Dry : green, 0.15f) : Vary(Color.Lerp(Stem, green, 0.3f), 0.12f);
            p.startColor = ParticleFX.Lit(c, light);
            blades.Emit(p, 1);
        }

        // ---- Torn leaf pieces
        n = Mathf.RoundToInt((kind == Kind.Grass ? Random.Range(0, 3) : kind == Kind.Vine ? Random.Range(5, 9) : Random.Range(10, 16)) * strength);
        for (int i = 0; i < n; i++)
        {
            p.position = point + normal * 0.04f + Random.insideUnitSphere * 0.1f;
            p.velocity = Dir(Random.Range(0.5f, 1.4f)) * Random.Range(1.2f, 3.2f);
            p.startSize = Random.Range(0.04f, 0.09f);
            p.startLifetime = Random.Range(3.5f, 6f);
            p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
            p.startColor = ParticleFX.Lit(Vary(Random.value < 0.12f ? Dry : green, 0.16f), light);
            leaves.Emit(p, 1);
        }

        // ---- A fine spray of sap
        n = Mathf.RoundToInt(Random.Range(10, 16) * strength);
        p.rotation3D = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            p.position = point + normal * 0.02f;
            p.velocity = Dir(Random.Range(0.2f, 0.8f)) * Random.Range(1f, 3f);
            p.startSize = Random.Range(0.006f, 0.014f);
            p.startLifetime = Random.Range(0.4f, 0.8f);
            Color c = Vary(Color.Lerp(Sap, green, 0.3f), 0.1f);
            c.a = 0.85f;
            p.startColor = ParticleFX.Lit(c, light);
            sap.Emit(p, 1);
        }

        // ---- Berries knocked off
        if (kind == Kind.Berry)
        {
            Color bc = berryColor ?? BerryRed;
            n = Random.Range(2, 5);
            for (int i = 0; i < n; i++)
            {
                p.position = point + normal * 0.05f + Random.insideUnitSphere * 0.08f;
                p.velocity = Dir(Random.Range(0.3f, 0.9f)) * Random.Range(0.8f, 2f);
                p.startSize = Random.Range(0.025f, 0.04f);
                p.startLifetime = Random.Range(3f, 5f);
                p.startColor = ParticleFX.Lit(Vary(bc, 0.12f), light);
                berries.Emit(p, 1);
            }
        }
    }

    static Color Vary(Color c, float amount)
    {
        float k = 1f + Random.Range(-amount, amount);
        return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), c.a);
    }

    /// <summary>What kind of plant a name says it is (bush, fern, vine, berry, grass...), or null if it isn't one.</summary>
    public static Kind? KindOf(string name)
    {
        string n = (name ?? "").ToLowerInvariant();
        if (n.Contains("berry") || n.Contains("berries")) return Kind.Berry;
        if (n.Contains("vine") || n.Contains("liana") || n.Contains("ivy") || n.Contains("creeper")) return Kind.Vine;
        if (n.Contains("grass") || n.Contains("reed") || n.Contains("fiber") || n.Contains("fibre")) return Kind.Grass;
        if (n.Contains("bush") || n.Contains("fern") || n.Contains("shrub") || n.Contains("plant") || n.Contains("foliage") || n.Contains("hedge")) return Kind.Leafy;
        return null;
    }

    // ------------------------------------------------------------------ Systems

    static bool Ready()
    {
        if (root != null) return true;
        root = new GameObject("Plant Cut FX");
        quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // Leaf pieces: flat bits that flutter down slowly and lie on the ground a moment
        var leafMat = ParticleFX.GetMaterial("FX Cut Leaves", ParticleFX.LeafAtlas(), 0f);
        ParticleFX.MakeCutout(leafMat, 0.5f);
        leafMat.SetFloat("_Cull", 0f);
        ParticleFX.SetCameraFade(leafMat, 0.05f, 0.15f);
        leaves = MeshBits("Leaves", leafMat, 300, 0.25f, 2.2f);
        ParticleFX.UseAtlas(leaves, ParticleFX.LeafCols, ParticleFX.LeafRows, -1);
        var noise = leaves.noise;
        noise.enabled = true;
        noise.strength = 0.5f;
        noise.frequency = 0.9f;
        noise.scrollSpeed = 0.4f;
        noise.damping = true;

        // Grass blades and stems: thin cut pieces, tumbling
        var bladeMat = ParticleFX.GetMaterial("FX Cut Blades", ParticleFX.BladeTexture(), 0f);
        ParticleFX.MakeCutout(bladeMat, 0.4f);
        bladeMat.SetFloat("_Cull", 0f);
        ParticleFX.SetCameraFade(bladeMat, 0.05f, 0.15f);
        blades = MeshBits("Blades", bladeMat, 300, 0.45f, 1.4f);

        // Sap: tiny stretched specks
        var sapMat = ParticleFX.GetMaterial("FX Cut Sap", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(sapMat, 0.05f, 0.12f);
        sap = ParticleFX.NewSystem("Sap", root.transform, sapMat, 200);
        var main = sap.main;
        main.gravityModifier = 0.8f;
        var r = sap.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.03f;
        r.lengthScale = 1.3f;
        var col = sap.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0f, 0.5f, 1f, 1f);

        // Berries: little round fruit that drop and bounce
        var berryMat = ParticleFX.GetMaterial("FX Cut Berries", ParticleFX.DropTexture(), 0f);
        ParticleFX.MakeCutout(berryMat, 0.35f);
        berries = ParticleFX.NewSystem("Berries", root.transform, berryMat, 60);
        main = berries.main;
        main.gravityModifier = 1f;
        BuildFX.Collide(berries, 0.4f, 0.4f, 0.5f, ParticleSystemCollisionQuality.High);
        BuildFX.Shrink(berries);
        return true;
    }

    static ParticleSystem MeshBits(string name, Material m, int max, float gravity, float drag)
    {
        var ps = ParticleFX.NewSystem(name, root.transform, m, max);
        var main = ps.main;
        main.startRotation3D = true;
        main.gravityModifier = gravity;
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        CampfireFX.Drag(ps, drag);
        BuildFX.Spin(ps, 2f, 9f);
        BuildFX.Collide(ps, 0.05f, 0.9f, 0.3f, ParticleSystemCollisionQuality.Medium);
        BuildFX.Shrink(ps);
        return ps;
    }
}
