using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A tool snapping in your hands: a sharp burst of fragments right in front of you. Wooden parts throw splinters,
/// stone parts throw chips and grit, metal parts throw grey shards; with a quick spray of fast specks and a little dust.
/// The fragments fly out away from you, then fall and land on the ground.
///
/// Nothing to set up. When the tool's durability runs out, call (before removing the tool):
///   ToolBreakFX.Snap(toolGameObject);
/// It reads what the tool is made of from its materials (wood / stone / metal in their names; unknown = wood).
/// Or say it yourself: ToolBreakFX.Snap(position, wood: true, stone: true).
/// To see it: Play mode, Tools > Particles > Test Tool Break (breaks a copy of what's in your hand, or a stand-in).
/// </summary>
public static class ToolBreakFX
{
    public static bool Enabled = true;

    static readonly Color Wood = new Color(0.55f, 0.42f, 0.28f);
    static readonly Color FreshWood = new Color(0.84f, 0.72f, 0.52f);
    static readonly Color Stone = new Color(0.52f, 0.5f, 0.47f);
    static readonly Color Metal = new Color(0.62f, 0.64f, 0.66f);

    static GameObject root;
    static ParticleSystem splinters, shards, specks, dust;
    static Mesh quad;

    /// <summary>The tool snapped: fragments of whatever it's made of burst out where it is (in the player's hand).</summary>
    public static void Snap(GameObject tool)
    {
        if (tool == null) { Snap(InFrontOfCamera(), true, false, false); return; }
        bool wood = false, stone = false, metal = false;
        Color woodColor = Wood, stoneColor = Stone;
        bool any = false;
        var b = new Bounds(tool.transform.position, Vector3.zero);
        foreach (var r in tool.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                string n = m.name.ToLowerInvariant();
                if (n.Contains("metal") || n.Contains("steel") || n.Contains("iron") || n.Contains("blade") || n.Contains("chrome")) metal = true;
                else if (BuildFX.StuffOf(n) == BuildFX.Stuff.Stone) { stone = true; stoneColor = BuildFX.ColorOf(m, BuildFX.Stuff.Stone); }
                else if (BuildFX.StuffOf(n) == BuildFX.Stuff.Wood) { wood = true; woodColor = BuildFX.ColorOf(m, BuildFX.Stuff.Wood); }
            }
        }
        if (!wood && !stone && !metal) wood = true;     // can't tell: most tools have a wooden handle
        Snap(any ? b.center : InFrontOfCamera(), wood, stone, metal, woodColor, stoneColor);
    }

    /// <summary>Fragments at <paramref name="position"/>, of the materials you name.</summary>
    public static void Snap(Vector3 position, bool wood, bool stone = false, bool metal = false)
        => Snap(position, wood, stone, metal, Wood, Stone);

    static void Snap(Vector3 position, bool wood, bool stone, bool metal, Color woodColor, Color stoneColor)
    {
        if (!Enabled || !Ready()) return;
        Camera cam = Camera.main;
        Vector3 away = cam != null ? cam.transform.forward : Vector3.forward;   // out, away from the player's face
        Vector3 right = cam != null ? cam.transform.right : Vector3.right;
        float light = ParticleFX.SceneBrightness();
        int kinds = (wood ? 1 : 0) + (stone ? 1 : 0) + (metal ? 1 : 0);
        float share = 1f / Mathf.Max(1, kinds);
        var p = new ParticleSystem.EmitParams();

        Vector3 Dir(float forward) =>
            (away * forward + right * Random.Range(-1f, 1f) + Vector3.up * Random.Range(-0.1f, 0.9f) + Random.insideUnitSphere * 0.35f).normalized;

        if (wood)
        {
            int n = Mathf.RoundToInt(20 * share + 6);
            for (int i = 0; i < n; i++)
            {
                p.position = position + Random.insideUnitSphere * 0.04f;
                p.velocity = Dir(0.9f) * Random.Range(2f, 5.5f);
                p.startSize = Random.Range(0.025f, 0.08f);
                p.startLifetime = Random.Range(2.5f, 4f);
                p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
                Color c = Random.value < 0.55f ? FreshWood : woodColor;       // the broken inside is pale, the outside darker
                p.startColor = ParticleFX.Lit(Vary(c, 0.12f), light);
                splinters.Emit(p, 1);
            }
        }
        if (stone || metal)
        {
            int n = Mathf.RoundToInt(16 * share * (stone && metal ? 2f : 1f) + 4);
            for (int i = 0; i < n; i++)
            {
                bool isMetal = metal && (!stone || Random.value < 0.5f);
                p.position = position + Random.insideUnitSphere * 0.03f;
                p.velocity = Dir(1f) * Random.Range(2.2f, 6f);
                p.startSize = Random.Range(0.015f, 0.05f);
                p.startLifetime = Random.Range(2.5f, 4f);
                p.rotation = Random.value * 360f;
                p.rotation3D = Vector3.zero;
                p.startColor = ParticleFX.Lit(Vary(isMetal ? Metal : stoneColor, 0.15f), light);
                shards.Emit(p, 1);
            }
        }

        // The "snap": a quick spray of fast little specks that streak outwards
        Color speck = wood ? FreshWood : stone ? stoneColor : Metal;
        p.rotation = 0f;
        for (int i = 0; i < 18; i++)
        {
            p.position = position;
            p.velocity = Dir(1.2f) * Random.Range(4f, 8f);
            p.startSize = Random.Range(0.006f, 0.014f);
            p.startLifetime = Random.Range(0.15f, 0.35f);
            p.startColor = ParticleFX.Lit(Vary(Color.Lerp(speck, Color.white, 0.3f), 0.1f), light);
            specks.Emit(p, 1);
        }

        // A small puff of dust from the break
        for (int i = 0; i < 5; i++)
        {
            p.position = position + away * 0.05f + Random.insideUnitSphere * 0.04f;
            p.velocity = Dir(0.8f) * Random.Range(0.3f, 0.9f);
            p.startSize = Random.Range(0.08f, 0.15f);
            p.startLifetime = Random.Range(0.8f, 1.3f);
            p.rotation = Random.value * 360f;
            Color d = Color.Lerp(speck, Color.white, 0.5f);
            d.a = Random.Range(0.25f, 0.4f);
            p.startColor = ParticleFX.Lit(d, light);
            dust.Emit(p, 1);
        }
    }

    static Vector3 InFrontOfCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) return Vector3.zero;
        return cam.transform.position + cam.transform.forward * 0.55f - cam.transform.up * 0.15f + cam.transform.right * 0.12f;
    }

    static Color Vary(Color c, float amount)
    {
        float k = 1f + Random.Range(-amount, amount);
        return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f);
    }

    // ------------------------------------------------------------------ Systems

    static bool Ready()
    {
        if (root != null) return true;
        root = new GameObject("Tool Break FX");
        quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // Right in front of the face: these only fade when they are really close to the camera
        var woodMat = ParticleFX.GetMaterial("FX Tool Splinter", ParticleFX.SplinterAtlas(), 0f);
        ParticleFX.MakeCutout(woodMat, 0.5f);
        ParticleFX.SetCameraFade(woodMat, 0.04f, 0.12f);
        splinters = ParticleFX.NewSystem("Splinters", root.transform, woodMat, 200);
        var main = splinters.main;
        main.startRotation3D = true;
        main.gravityModifier = 1f;
        ParticleFX.UseAtlas(splinters, ParticleFX.SplinterCols, ParticleFX.SplinterRows, -1);
        var r = splinters.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        CampfireFX.Drag(splinters, 0.7f);
        BuildFX.Spin(splinters, 5f, 25f);
        BuildFX.Collide(splinters, 0.25f, 0.55f, 0.35f, ParticleSystemCollisionQuality.High);
        BuildFX.Shrink(splinters);

        var shardMat = ParticleFX.GetMaterial("FX Tool Shard", ParticleFX.ChunkAtlas(), 0f);
        ParticleFX.MakeCutout(shardMat, 0.5f);
        ParticleFX.SetCameraFade(shardMat, 0.04f, 0.12f);
        shards = ParticleFX.NewSystem("Shards", root.transform, shardMat, 200);
        main = shards.main;
        main.gravityModifier = 1f;
        ParticleFX.UseAtlas(shards, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        var rot = shards.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-12f, 12f);
        CampfireFX.Drag(shards, 0.5f);
        BuildFX.Collide(shards, 0.35f, 0.5f, 0.5f, ParticleSystemCollisionQuality.High);
        BuildFX.Shrink(shards);

        var speckMat = ParticleFX.GetMaterial("FX Tool Specks", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(speckMat, 0.04f, 0.1f);
        specks = ParticleFX.NewSystem("Snap Specks", root.transform, speckMat, 200);
        main = specks.main;
        main.gravityModifier = 0.6f;
        var col = specks.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.001f, 0.4f, 1f, 1f);
        r = specks.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.03f;
        r.lengthScale = 1.5f;

        var dustMat = ParticleFX.GetMaterial("FX Tool Dust", ParticleFX.PuffAtlas(), 0f);
        ParticleFX.SetCameraFade(dustMat, 0.1f, 0.4f);
        dust = ParticleFX.NewSystem("Dust", root.transform, dustMat, 60);
        ParticleFX.UseAtlas(dust, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(dust, 2.5f);
        var sz = dust.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 1f, 2.5f);
        col = dust.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.08f, 0.3f);
        return true;
    }
}
