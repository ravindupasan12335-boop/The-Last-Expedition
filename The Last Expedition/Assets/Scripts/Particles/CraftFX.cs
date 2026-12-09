using UnityEngine;

/// <summary>
/// The moment an item finishes crafting: a subtle burst in front of the player of whatever it was made from
/// (curly wood shavings from sticks, a little grit from stones, leaf bits, fibre), a soft puff,
/// and a quick glint of light with a few twinkles, as if the new item catches the light.
///
/// Already called by the crafting menu when an item is done. From other code:
///   CraftFX.Crafted(recipe);                         // materials read from the recipe's Needs
///   CraftFX.Crafted(position, "Stick", "Stone");     // say where and what
/// To see it: Play mode, Tools > Particles > Test Crafting Puff.
/// </summary>
public static class CraftFX
{
    public static bool Enabled = true;

    static readonly Color Shaving = new Color(0.86f, 0.74f, 0.54f);
    static readonly Color GlintColor = new Color(1f, 0.95f, 0.82f);

    static GameObject root;
    static ParticleSystem shavings, grit, leaves, puff, glint, twinkles;
    static Mesh quad;

    /// <summary>A crafted item is ready: the burst in front of the player, from the recipe's materials.</summary>
    public static void Crafted(BuildRecipe recipe)
    {
        UIAudio.CraftDone(); // the crafting sound stops, the "done" sound plays
        if (recipe != null) StoryVoice.Crafted(recipe.name); // "An axe... that might come in handy."
        var names = new System.Collections.Generic.List<string>();
        if (recipe != null && recipe.requirements != null)
            foreach (var q in recipe.requirements) if (q != null) names.Add(q.itemName);
        Crafted(InFrontOfPlayer(), names.ToArray());
    }

    /// <summary>The burst at <paramref name="position"/>, made of these materials (item names: "Stick", "Stone", "Palm Leaf"...).</summary>
    public static void Crafted(Vector3 position, params string[] materials)
    {
        if (!Enabled || !Ready()) return;
        float light = ParticleFX.SceneBrightness();
        Camera cam = Camera.main;
        Vector3 toPlayer = cam != null ? (cam.transform.position - position).normalized : Vector3.back;
        bool wood = false, stone = false, leaf = false, fiber = false;
        foreach (var m in materials)
            switch (BuildFX.StuffOf(m))
            {
                case BuildFX.Stuff.Wood: wood = true; break;
                case BuildFX.Stuff.Stone: stone = true; break;
                case BuildFX.Stuff.PalmLeaf: case BuildFX.Stuff.BananaLeaf: leaf = true; break;
                case BuildFX.Stuff.Fiber: fiber = true; break;
            }
        if (!wood && !stone && !leaf && !fiber) wood = true;

        var p = new ParticleSystem.EmitParams();
        Vector3 Out() => (Random.onUnitSphere - toPlayer * 0.6f + Vector3.up * 0.5f).normalized; // up and away, not into the face

        // Curly shavings (sticks, fibre)
        if (wood || fiber)
        {
            int n = Random.Range(7, 11);
            for (int i = 0; i < n; i++)
            {
                p.position = position + Random.insideUnitSphere * 0.05f;
                p.velocity = Out() * Random.Range(0.6f, 1.6f);
                p.startSize = Random.Range(0.02f, 0.045f);
                p.startLifetime = Random.Range(1.6f, 2.6f);
                p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
                Color c = fiber && (!wood || Random.value < 0.5f) ? new Color(0.62f, 0.55f, 0.35f) : Shaving;
                p.startColor = ParticleFX.Lit(Vary(c, 0.1f), light);
                shavings.Emit(p, 1);
            }
        }
        // A pinch of grit (stones knocked into shape)
        if (stone)
        {
            p.rotation3D = Vector3.zero;
            int n = Random.Range(10, 16);
            for (int i = 0; i < n; i++)
            {
                p.position = position + Random.insideUnitSphere * 0.04f;
                p.velocity = Out() * Random.Range(0.6f, 1.8f);
                p.startSize = Random.Range(0.006f, 0.015f);
                p.startLifetime = Random.Range(0.8f, 1.5f);
                p.rotation = Random.value * 360f;
                p.startColor = ParticleFX.Lit(Vary(new Color(0.56f, 0.54f, 0.5f), 0.12f), light);
                grit.Emit(p, 1);
            }
        }
        // Leaf trimmings
        if (leaf)
        {
            int n = Random.Range(3, 6);
            for (int i = 0; i < n; i++)
            {
                p.position = position + Random.insideUnitSphere * 0.05f;
                p.velocity = Out() * Random.Range(0.4f, 1f);
                p.startSize = Random.Range(0.05f, 0.1f);
                p.startLifetime = Random.Range(2.5f, 3.5f);
                p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
                p.startColor = ParticleFX.Lit(Vary(new Color(0.42f, 0.52f, 0.2f), 0.12f), light);
                leaves.Emit(p, 1);
            }
        }

        // Soft puff
        p.rotation3D = Vector3.zero;
        for (int i = 0; i < 4; i++)
        {
            p.position = position + Random.insideUnitSphere * 0.04f;
            p.velocity = Out() * Random.Range(0.15f, 0.4f);
            p.startSize = Random.Range(0.08f, 0.14f);
            p.startLifetime = Random.Range(0.7f, 1.1f);
            p.rotation = Random.value * 360f;
            Color d = stone && !wood ? new Color(0.8f, 0.78f, 0.74f) : new Color(0.92f, 0.86f, 0.74f);
            d.a = Random.Range(0.18f, 0.3f);
            p.startColor = ParticleFX.Lit(d, light);
            puff.Emit(p, 1);
        }

        // The glint: one quick star of light, then a few small twinkles drifting off
        p.position = position + toPlayer * 0.05f;
        p.velocity = Vector3.zero;
        p.startSize = 0.22f;
        p.startLifetime = 0.45f;
        p.rotation = Random.Range(-15f, 15f);
        p.startColor = GlintColor;
        glint.Emit(p, 1);
        int t = Random.Range(5, 8);
        for (int i = 0; i < t; i++)
        {
            p.position = position + Random.insideUnitSphere * 0.08f;
            p.velocity = Out() * Random.Range(0.1f, 0.35f);
            p.startSize = Random.Range(0.035f, 0.07f);
            p.startLifetime = Random.Range(0.4f, 0.8f);
            p.rotation = Random.value * 90f;
            p.startColor = GlintColor;
            twinkles.Emit(p, 1);
        }
    }

    static Vector3 InFrontOfPlayer()
    {
        Camera cam = Camera.main;
        if (cam == null) return Vector3.zero;
        return cam.transform.position + cam.transform.forward * 0.6f - cam.transform.up * 0.12f;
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
        root = new GameObject("Craft FX");
        quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        var woodMat = ParticleFX.GetMaterial("FX Craft Shavings", ParticleFX.SplinterAtlas(), 0f);
        ParticleFX.MakeCutout(woodMat, 0.5f);
        ParticleFX.SetCameraFade(woodMat, 0.04f, 0.12f);
        shavings = Solid("Shavings", woodMat, ParticleFX.SplinterCols, ParticleFX.SplinterRows);
        var main = shavings.main;
        main.gravityModifier = 0.8f;
        CampfireFX.Drag(shavings, 1.5f);      // light curls: they float down
        BuildFX.Spin(shavings, 2f, 14f);
        BuildFX.Collide(shavings, 0.1f, 0.8f, 0.3f, ParticleSystemCollisionQuality.High);
        BuildFX.Shrink(shavings);

        var gritMat = ParticleFX.GetMaterial("FX Craft Grit", ParticleFX.ChunkAtlas(), 0f);
        ParticleFX.SetCameraFade(gritMat, 0.04f, 0.12f);
        grit = ParticleFX.NewSystem("Grit", root.transform, gritMat, 100);
        ParticleFX.UseAtlas(grit, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        main = grit.main;
        main.gravityModifier = 1f;
        CampfireFX.Drag(grit, 0.8f);
        BuildFX.Collide(grit, 0.2f, 0.7f, 0.5f, ParticleSystemCollisionQuality.Medium);
        var col = grit.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.001f, 0.7f, 1f, 1f);

        var leafMat = ParticleFX.GetMaterial("FX Craft Leaves", ParticleFX.LeafAtlas(), 0f);
        ParticleFX.MakeCutout(leafMat, 0.45f);
        ParticleFX.SetCameraFade(leafMat, 0.04f, 0.12f);
        leaves = Solid("Leaf Bits", leafMat, ParticleFX.LeafCols, ParticleFX.LeafRows);
        main = leaves.main;
        main.gravityModifier = 0.3f;
        CampfireFX.Drag(leaves, 2.2f);
        BuildFX.Spin(leaves, 1.4f, 5f);
        BuildFX.Collide(leaves, 0f, 1f, 0.2f, ParticleSystemCollisionQuality.High);
        BuildFX.Shrink(leaves);

        var puffMat = ParticleFX.GetMaterial("FX Craft Puff", ParticleFX.PuffAtlas(), 0f);
        ParticleFX.SetCameraFade(puffMat, 0.1f, 0.35f);
        puff = ParticleFX.NewSystem("Puff", root.transform, puffMat, 40);
        ParticleFX.UseAtlas(puff, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(puff, 2.5f);
        var sz = puff.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 1f, 2.2f);
        col = puff.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.1f, 0.3f);

        var glintMat = ParticleFX.GetMaterial("FX Craft Glint", ParticleFX.GlintTexture(), 0f);
        ParticleFX.MakeAdditive(glintMat, 1.6f);
        ParticleFX.SetCameraFade(glintMat, 0.03f, 0.08f);
        glint = ParticleFX.NewSystem("Glint", root.transform, glintMat, 10);
        sz = glint.sizeOverLifetime;       // flashes open, then shrinks away
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.2f, 0.25f, 1f, 1f, 0f);
        col = glint.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.1f, 0.4f);
        var rot = glint.rotationOverLifetime;
        rot.enabled = true;
        rot.z = 1.2f;

        twinkles = ParticleFX.NewSystem("Twinkles", root.transform, glintMat, 40);
        CampfireFX.Drag(twinkles, 2f);
        sz = twinkles.sizeOverLifetime;    // each one pops on and off
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0f, 0.3f, 1f, 0.5f, 0.4f, 0.7f, 0.9f, 1f, 0f);
        col = twinkles.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.15f, 0.6f);
        return true;
    }

    static ParticleSystem Solid(string name, Material mat, int cols, int rows)
    {
        var ps = ParticleFX.NewSystem(name, root.transform, mat, 80);
        var main = ps.main;
        main.startRotation3D = true;
        ParticleFX.UseAtlas(ps, cols, rows, -1);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        return ps;
    }
}
