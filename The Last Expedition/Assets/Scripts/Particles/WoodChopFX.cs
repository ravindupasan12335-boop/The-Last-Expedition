using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Wood chopping effects. Nothing to set up: the axe scripts and the trees call this, and it makes its own
/// particle systems (an object called "Wood Chop FX") the first time it's needed.
///
///   AxeHit     - every axe strike on wood: splinters and chips fly out of the cut, a spray of fine sawdust
///                and a small puff of wood dust. A few leaves get shaken loose from the canopy.
///   TreeFalls  - a tree starts to fall: leaves shake off the canopy, keep coming off while it falls,
///                and a big shower bursts out when the canopy hits the ground.
///
/// Colours come from the tree itself (bark material for bark flakes, the canopy material for the leaves).
/// </summary>
public static class WoodChopFX
{
    /// <summary>Switch all wood chopping effects off or on.</summary>
    public static bool Enabled = true;

    // Fresh, cut wood inside a trunk (most chips are this) and the light dust it makes
    static readonly Color FreshWood = new Color(0.86f, 0.74f, 0.55f);
    static readonly Color WoodDust = new Color(0.9f, 0.83f, 0.7f);
    static readonly Color DefaultBark = new Color(0.42f, 0.34f, 0.26f);
    static readonly Color DefaultLeaf = new Color(0.3f, 0.45f, 0.15f);
    static readonly Color DryLeaf = new Color(0.62f, 0.52f, 0.26f);

    static readonly string[] LeafWords = { "leaf", "leaves", "canopy", "frond", "foliage", "palmleaf", "crown" };
    static readonly string[] WoodWords = { "tree", "palm", "trunk", "log", "wood", "stump", "branch", "bark", "plank", "timber" };

    static GameObject root;
    static ParticleSystem splinters, sawdust, dustPuffs, leaves;
    static Mesh quad;

    struct TreeLook { public Color bark, leaf; public bool hasCanopy; public Bounds canopy; }
    static readonly Dictionary<Transform, TreeLook> looks = new Dictionary<Transform, TreeLook>();
    static readonly List<Transform> goneTrees = new List<Transform>();
    static readonly List<Renderer> rendererBuffer = new List<Renderer>();

    // ------------------------------------------------------------------ Axe strikes

    /// <summary>
    /// The axe hit something. If it's wood (a tree, palm, log...) chips and sawdust fly out of the cut.
    /// <paramref name="swingFrom"/> is where the swing came from (the camera), <paramref name="swingDirection"/> where it went.
    /// </summary>
    public static void AxeHit(RaycastHit hit, Vector3 swingFrom, Vector3 swingDirection)
    {
        if (!Enabled || hit.collider == null || !IsWood(hit.collider)) return;

        Vector3 point = hit.point, normal = hit.normal;
        if (hit.distance <= 0f || point == Vector3.zero)
        {
            // The swing started already touching it: Unity gives no point, so find the nearest spot on the surface
            point = hit.collider.ClosestPoint(swingFrom);
            normal = swingFrom - point;
        }
        if (normal.sqrMagnitude < 1e-6f) normal = -swingDirection;
        normal.Normalize();

        Transform tree = TreeRoot(hit.collider);
        TreeLook look = LookOf(tree);
        Chips(point, normal, swingDirection, look.bark, 1f);
        if (look.hasCanopy) ShakeLeaves(look, Random.Range(2, 5));
    }

    /// <summary>A burst of splinters, bark flakes, sawdust and dust out of a cut at <paramref name="point"/>.</summary>
    public static void Chips(Vector3 point, Vector3 normal, Vector3 swingDirection, Color barkColor, float strength)
    {
        if (!Enabled || !Ready()) return;
        float light = ParticleFX.SceneBrightness();

        // Out of the cut, and sideways along the trunk's surface (a chop throws chips both ways)
        Vector3 side = Vector3.Cross(Vector3.up, normal);
        if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(swingDirection, normal);
        side.Normalize();
        Vector3 along = Vector3.ProjectOnPlane(swingDirection, normal).normalized; // the way the blade was travelling

        var p = new ParticleSystem.EmitParams();

        // ---- Splinters and chips: solid bits that tumble, land and lie there for a moment
        int count = Mathf.RoundToInt(Random.Range(9, 15) * strength);
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = normal * 1f + side * Random.Range(-0.95f, 0.95f) + along * Random.Range(0f, 0.7f)
                        + Vector3.up * Random.Range(0.05f, 0.85f) + Random.insideUnitSphere * 0.25f;
            p.position = point + normal * 0.04f + Random.insideUnitSphere * 0.03f;
            p.velocity = dir.normalized * Random.Range(2.2f, 6f);
            bool bark = Random.value < 0.3f;
            Color c = bark ? Vary(barkColor, 0.12f) : Vary(FreshWood, 0.08f);
            p.startColor = ParticleFX.Lit(c, light);
            p.startSize = Random.Range(0.035f, 0.1f) * (bark ? 1.15f : 1f);
            p.startLifetime = Random.Range(2.5f, 4f);
            p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
            splinters.Emit(p, 1);
        }

        // ---- Sawdust: lots of fine specks, quickly slowed down by the air
        count = Mathf.RoundToInt(Random.Range(26, 40) * strength);
        p.rotation3D = Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = normal + side * Random.Range(-1.2f, 1.2f) + along * Random.Range(-0.2f, 0.6f)
                        + Vector3.up * Random.Range(-0.2f, 0.7f) + Random.insideUnitSphere * 0.4f;
            p.position = point + normal * 0.03f + Random.insideUnitSphere * 0.04f;
            p.velocity = dir.normalized * Random.Range(0.8f, 4.2f);
            p.startColor = ParticleFX.Lit(Vary(Color.Lerp(FreshWood, WoodDust, Random.value), 0.06f), light);
            p.startSize = Random.Range(0.008f, 0.022f);
            p.startLifetime = Random.Range(0.9f, 2f);
            p.rotation = Random.value * 360f;
            sawdust.Emit(p, 1);
        }

        // ---- A small soft puff of wood dust hanging at the cut
        count = Mathf.RoundToInt(Random.Range(3, 6) * strength);
        for (int i = 0; i < count; i++)
        {
            p.position = point + normal * Random.Range(0.05f, 0.15f) + Random.insideUnitSphere * 0.06f;
            p.velocity = normal * Random.Range(0.25f, 0.8f) + side * Random.Range(-0.35f, 0.35f) + Vector3.up * Random.Range(0.05f, 0.25f);
            Color c = WoodDust;
            c.a = Random.Range(0.25f, 0.4f);
            p.startColor = ParticleFX.Lit(c, light);
            p.startSize = Random.Range(0.12f, 0.24f);
            p.startLifetime = Random.Range(1.2f, 2.1f);
            p.rotation = Random.value * 360f;
            dustPuffs.Emit(p, 1);
        }
    }

    // ------------------------------------------------------------------ Falling trees

    /// <summary>A tree has been cut through and starts to fall: leaves shower off its canopy until it lands.</summary>
    public static void TreeFalls(GameObject tree)
    {
        NatureAudio.TreeFalls(tree); // the falling-tree sound
        if (!Enabled || tree == null) return;
        TreeLook look = LookOf(tree.transform);
        if (!look.hasCanopy) return;
        var shower = tree.GetComponent<FallingTreeLeaves>();
        if (shower == null) shower = tree.AddComponent<FallingTreeLeaves>();
        float radius = Mathf.Max(0.6f, Mathf.Max(look.canopy.extents.x, look.canopy.extents.z) * 0.8f);
        shower.Begin(look.canopy.center, radius, look.leaf);
    }

    /// <summary>
    /// Leaves from a canopy at <paramref name="centre"/>. <paramref name="carry"/> is the canopy's own movement
    /// (they start with part of it), <paramref name="burst"/> throws them outwards, as when the canopy hits the ground.
    /// </summary>
    public static void Leaves(Vector3 centre, float radius, Color leafColor, int count, Vector3 carry, float burst)
    {
        if (!Enabled || count <= 0 || !Ready()) return;
        float light = ParticleFX.SceneBrightness();
        float size = Mathf.Clamp(radius / 2.5f, 0.6f, 1.6f);
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            Vector3 offset = Random.insideUnitSphere;
            offset.y *= 0.45f;                                          // a canopy is wider than it is tall
            p.position = centre + offset * radius;
            Vector3 outward = new Vector3(offset.x, 0f, offset.z).normalized;
            p.velocity = carry * Random.Range(0.3f, 0.7f) + Random.insideUnitSphere * 0.4f
                       + (outward * Random.Range(1.5f, 4.5f) + Vector3.up * Random.Range(0.8f, 3f)) * burst;
            Color c = Random.value < 0.18f ? Vary(DryLeaf, 0.1f) : Vary(leafColor, 0.14f);
            p.startColor = ParticleFX.Lit(c, light);
            p.startSize = Random.Range(0.12f, 0.28f) * size;
            p.startLifetime = Random.Range(6.5f, 10f);
            p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
            leaves.Emit(p, 1);
        }
    }

    static void ShakeLeaves(TreeLook look, int count)
    {
        float radius = Mathf.Max(0.6f, Mathf.Max(look.canopy.extents.x, look.canopy.extents.z) * 0.8f);
        Leaves(look.canopy.center, radius, look.leaf, count, Vector3.zero, 0f);
    }

    // ------------------------------------------------------------------ What is wood, what does the tree look like

    internal static bool IsWood(Collider col)
    {
        if (col.GetComponentInParent<HarvestablePalmTree>() != null || col.GetComponentInParent<TreeObject>() != null) return true;
        if (col.attachedRigidbody != null && col.attachedRigidbody.GetComponent<Animator>() != null) return false; // animals
        int depth = 0;
        for (Transform t = col.transform; t != null && depth < 4; t = t.parent, depth++)
            if (HasWord(t.name, WoodWords)) return true;
        var r = col.GetComponent<Renderer>();
        if (r != null)
            foreach (var m in r.sharedMaterials)
                if (m != null && HasWord(m.name, WoodWords)) return true;
        return false;
    }

    internal static Transform TreeRoot(Collider col)
    {
        var palm = col.GetComponentInParent<HarvestablePalmTree>();
        if (palm != null) return palm.transform;
        var tree = col.GetComponentInParent<TreeObject>();
        if (tree != null) return tree.transform;
        return col.attachedRigidbody != null ? col.attachedRigidbody.transform : col.transform;
    }

    /// <summary>Bark colour, leaf colour and where the canopy is, read from the tree's materials. Cached per tree.</summary>
    static TreeLook LookOf(Transform tree)
    {
        if (looks.TryGetValue(tree, out TreeLook cached))
        {
            if (cached.hasCanopy) cached.canopy = CanopyBounds(tree, out _); // the tree may have moved (falling)
            return cached;
        }

        var look = new TreeLook { bark = DefaultBark, leaf = DefaultLeaf };
        Color barkSum = Color.clear, leafSum = Color.clear;
        int barkN = 0, leafN = 0;
        tree.GetComponentsInChildren(false, rendererBuffer);
        foreach (var r in rendererBuffer)
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                Color c = MaterialColor(m);
                if (HasWord(m.name, LeafWords)) { leafSum += c; leafN++; }
                else if (!m.name.ToLowerInvariant().Contains("coconut")) { barkSum += c; barkN++; }
            }
        }
        if (barkN > 0) look.bark = Usable(barkSum / barkN, 0.18f, 0.6f);
        if (leafN > 0) look.leaf = Usable(leafSum / leafN, 0.22f, 0.65f);
        look.canopy = CanopyBounds(tree, out look.hasCanopy);
        if (looks.Count > 256) ForgetGoneTrees();
        looks[tree] = look;
        return look;
    }

    static void ForgetGoneTrees()
    {
        goneTrees.Clear();
        foreach (var t in looks.Keys) if (t == null) goneTrees.Add(t);
        foreach (var t in goneTrees) looks.Remove(t);
    }

    /// <summary>
    /// The leafy part of the tree: the parts of its meshes that use leaf / canopy / frond materials.
    /// No leaf materials found: the top third of a tall object, if it looks like a standing tree.
    /// </summary>
    static Bounds CanopyBounds(Transform tree, out bool found)
    {
        found = false;
        var b = new Bounds();
        Bounds all = new Bounds();
        bool anyAll = false;
        tree.GetComponentsInChildren(false, rendererBuffer);
        foreach (var r in rendererBuffer)
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            if (r.name.ToLowerInvariant().Contains("coconut")) continue;
            if (!anyAll) { all = r.bounds; anyAll = true; } else all.Encapsulate(r.bounds);

            var mats = r.sharedMaterials;
            Mesh mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || !HasWord(mats[i].name, LeafWords)) continue;
                Bounds part = r.bounds;
                if (mesh != null && i < mesh.subMeshCount && mats.Length > 1 && r is MeshRenderer)
                    part = ToWorld(mesh.GetSubMesh(i).bounds, r.transform);
                if (!found) { b = part; found = true; } else b.Encapsulate(part);
            }
        }
        if (found || !anyAll) return b;

        // No leaf materials: use the top of a standing tree (taller than wide), not of a log lying down
        if (all.size.y > 2.5f && all.size.y > 0.9f * Mathf.Max(all.size.x, all.size.z))
        {
            found = tree.GetComponentInParent<TreeObject>() != null || tree.GetComponentInParent<HarvestablePalmTree>() != null;
            float h = all.size.y * 0.3f;
            b = new Bounds(new Vector3(all.center.x, all.max.y - h * 0.5f, all.center.z), new Vector3(all.size.x, h, all.size.z));
        }
        return b;
    }

    static Bounds ToWorld(Bounds local, Transform t)
    {
        Vector3 c = local.center, e = local.extents;
        var w = new Bounds(t.TransformPoint(c), Vector3.zero);
        for (int i = 0; i < 8; i++)
            w.Encapsulate(t.TransformPoint(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z)));
        return w;
    }

    static Color MaterialColor(Material m)
    {
        Color tint = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
        Texture tex = m.mainTexture;
        Color c = tex != null ? ParticleFX.AverageColor(tex) * tint : tint;
        c.a = 1f;
        return c;
    }

    // Keep a colour from a texture in a sensible range: never nearly black or blown out
    static Color Usable(Color c, float minBright, float maxBright)
    {
        float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
        if (m < 0.001f) return c;
        float target = Mathf.Clamp(m, minBright, maxBright);
        c *= target / m;
        c.a = 1f;
        return c;
    }

    static Color Vary(Color c, float amount)
    {
        float k = 1f + Random.Range(-amount, amount);
        return new Color(Mathf.Clamp01(c.r * k * (1f + Random.Range(-0.04f, 0.04f))),
                         Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k * (1f + Random.Range(-0.04f, 0.04f))), c.a);
    }

    static bool HasWord(string name, string[] words)
    {
        string n = name.ToLowerInvariant();
        foreach (var w in words) if (n.Contains(w)) return true;
        return false;
    }

    // ------------------------------------------------------------------ Particle systems

    static bool Ready()
    {
        if (root != null) return true;
        root = new GameObject("Wood Chop FX");
        quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // Splinters and chips: little solid quads that tumble while they fly and stop turning when they land
        var splinterMat = ParticleFX.GetMaterial("FX Wood Splinter", ParticleFX.SplinterAtlas(), 0f);
        ParticleFX.MakeCutout(splinterMat, 0.5f);
        ParticleFX.SetCameraFade(splinterMat, 0.08f, 0.3f);
        splinters = SolidBits("Splinters", splinterMat, 400, ParticleFX.SplinterCols, ParticleFX.SplinterRows);
        var main = splinters.main;
        main.gravityModifier = 1f;
        Drag(splinters, 0.6f);
        Spin(splinters, 6f, 22f);
        Collide(splinters, 0.25f, 0.55f, 0.35f);
        ShrinkAtEnd(splinters, 0.88f);

        // Sawdust specks
        var dustMat = ParticleFX.GetMaterial("FX Sawdust", ParticleFX.ChunkAtlas(), 0f);
        ParticleFX.SetCameraFade(dustMat, 0.08f, 0.25f);
        sawdust = ParticleFX.NewSystem("Sawdust", root.transform, dustMat, 800);
        main = sawdust.main;
        main.gravityModifier = 0.55f;
        ParticleFX.UseAtlas(sawdust, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        Drag(sawdust, 3.2f);
        Collide(sawdust, 0.1f, 0.8f, 0.5f, ParticleSystemCollisionQuality.Medium);
        var col = sawdust.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.001f, 0.7f, 1f, 1f);

        // Wood dust puff
        var puffMat = ParticleFX.GetMaterial("FX Sawdust Puff", ParticleFX.PuffAtlas(), 0.25f);
        ParticleFX.SetCameraFade(puffMat, 0.35f, 1.1f);
        dustPuffs = ParticleFX.NewSystem("Wood Dust", root.transform, puffMat, 150);
        main = dustPuffs.main;
        main.gravityModifier = -0.01f;
        ParticleFX.UseAtlas(dustPuffs, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        Drag(dustPuffs, 2.5f);
        var sz = dustPuffs.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 0.3f, 1.4f, 1f, 2.4f);
        col = dustPuffs.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.12f, 0.35f);
        var rot = dustPuffs.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);

        // Leaves: flat quads that flutter and flip on their way down, then rest on the ground
        var leafMat = ParticleFX.GetMaterial("FX Leaf", ParticleFX.LeafAtlas(), 0f);
        ParticleFX.MakeCutout(leafMat, 0.45f);
        ParticleFX.SetCameraFade(leafMat, 0.15f, 0.5f);
        leaves = SolidBits("Falling Leaves", leafMat, 700, ParticleFX.LeafCols, ParticleFX.LeafRows);
        main = leaves.main;
        main.gravityModifier = 0.32f;
        Drag(leaves, 2.4f);              // drifts down at about 1.3 m/s
        Spin(leaves, 1.4f, 5f);
        Collide(leaves, 0f, 1f, 0.2f);
        ShrinkAtEnd(leaves, 0.9f);
        var noise = leaves.noise;        // the swaying, side-to-side flutter
        noise.enabled = true;
        noise.separateAxes = true;
        noise.frequency = 0.45f;
        noise.scrollSpeed = 0.35f;
        noise.octaveCount = 2;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Medium;
        // Settled leaves stop swaying (the flutter fades out over the last part of their life)
        var strength = ParticleFX.Curve(0f, 1f, 0.6f, 1f, 0.85f, 0f);
        noise.strengthX = new ParticleSystem.MinMaxCurve(1.1f, strength.curve);
        noise.strengthY = new ParticleSystem.MinMaxCurve(0.5f, strength.curve);
        noise.strengthZ = new ParticleSystem.MinMaxCurve(1.1f, strength.curve);
        return true;
    }

    static ParticleSystem SolidBits(string name, Material mat, int max, int cols, int rows)
    {
        var ps = ParticleFX.NewSystem(name, root.transform, mat, max);
        var main = ps.main;
        main.startRotation3D = true;
        ParticleFX.UseAtlas(ps, cols, rows, -1);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        return ps;
    }

    static void Drag(ParticleSystem ps, float drag)
    {
        var lv = ps.limitVelocityOverLifetime;
        lv.enabled = true;
        lv.limit = 1000f;
        lv.drag = drag;
        lv.multiplyDragByParticleSize = false;
        lv.multiplyDragByParticleVelocity = false;
    }

    // Turn while moving, stop turning when still (lying on the ground). Rad/s at full speed, random either way.
    static void Spin(ParticleSystem ps, float fullSpeed, float radiansPerSecond)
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

    static void Collide(ParticleSystem ps, float bounce, float dampen, float radiusScale,
                        ParticleSystemCollisionQuality quality = ParticleSystemCollisionQuality.High)
    {
        var c = ps.collision;
        c.enabled = true;
        c.type = ParticleSystemCollisionType.World;
        c.mode = ParticleSystemCollisionMode.Collision3D;
        c.quality = quality;
        c.enableDynamicColliders = false; // not the player, not the falling tree
        c.bounce = bounce;
        c.dampen = dampen;
        c.lifetimeLoss = 0f;
        c.radiusScale = radiusScale;
        c.collidesWith = ~(1 << 2);       // everything but Ignore Raycast
    }

    static void ShrinkAtEnd(ParticleSystem ps, float from)
    {
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 1f, from, 1f, 1f, 0f);
    }
}
