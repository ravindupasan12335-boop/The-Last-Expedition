using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Now and then a leaf lets go of a tree near you and flutters down: it sways from side to side, tumbles, drifts
/// with the breeze, then lies flat on the ground for a while (or floats on the water) before it's gone.
///   Palms          long green leaflets and dry brown pieces of frond (heavier: they drop faster)
///   Other trees    broad and small leaves, green to yellow and a few brown
///   Petals         only from the flowering trees, in their own colours: jacaranda purple, cherry pink and white,
///                  apricot white (and pink / white / yellow from anything named blossom / flower / plumeria)
/// Which trees: the harvestable palms, TreeObject trees (fruit trees too), and trees painted on the terrain, within
/// 45 m of you. Dead trunks and dry branches drop nothing.
/// It follows the air: in a sand-wind gust many more come down and they fly sideways; in a thunderstorm the trees
/// shed a lot; a little more in the rain.
///
/// Nothing to set up: it starts by itself.
/// Test: Tools > Particles > Shake Nearest Tree (a burst of leaves), Toggle Leaf Fall Preview (10x as many).
/// Hook for later (chopping, a tree hit by a rock, something landing in a tree): LeafFall.Shake(position, amount).
/// </summary>
public class LeafFall : MonoBehaviour
{
    public static bool Enabled = true;

    /// <summary>10x as many leaves (Tools > Particles > Toggle Leaf Fall Preview).</summary>
    public static bool Preview;

    [Tooltip("Leaves only fall from trees this close to the camera (m).")]
    public float radius = 45f;
    [Tooltip("Leaves per second from one palm.")]
    public float palmRate = 0.025f;
    [Tooltip("Leaves per second from one other tree.")]
    public float treeRate = 0.04f;
    [Tooltip("Petals per second from one other tree.")]
    public float petalRate = 0.02f;

    struct Crown
    {
        public Vector3 centre;   // middle of the leaves
        public float radius;     // how wide
        public float depth;      // how tall the leafy part is
        public bool palm;
        public Color[] petals;   // null = no petals (not a flowering tree)
    }

    struct TerrainTree
    {
        public Vector3 position;
        public int prototype;
        public float width, height;
    }

    static LeafFall instance;
    static bool hooked;

    ParticleSystem palmLeaves, treeLeaves, petals;
    ParticleSystem.Particle[] buf = new ParticleSystem.Particle[64];

    readonly List<Crown> near = new List<Crown>();
    readonly Dictionary<Component, Renderer[]> renderers = new Dictionary<Component, Renderer[]>();
    TerrainTree[] terrainTrees;
    Bounds[] prototypeBounds;            // leaves part of each terrain tree prototype, at scale 1
    bool[] prototypePalm, prototypeBare;
    Color[][] prototypePetals;
    Terrain terrain;
    float nextScan, nextLight, light = 0.8f;

    float breezeHeading;
    Vector3 breeze;                      // m/s, flat
    float shed = 1f;                     // how much more than usual the trees are shedding
    int frame;

    static readonly Color[] PalmGreens = { new Color(0.36f, 0.55f, 0.2f), new Color(0.45f, 0.6f, 0.22f), new Color(0.3f, 0.47f, 0.18f) };
    static readonly Color[] PalmDry = { new Color(0.58f, 0.47f, 0.27f), new Color(0.66f, 0.56f, 0.33f), new Color(0.48f, 0.38f, 0.22f) };
    static readonly Color[] TreeColors = { new Color(0.34f, 0.52f, 0.18f), new Color(0.46f, 0.6f, 0.2f), new Color(0.62f, 0.66f, 0.24f),
                                           new Color(0.75f, 0.62f, 0.2f), new Color(0.6f, 0.4f, 0.2f) };
    static readonly Color[] PetalColors = { new Color(1f, 0.62f, 0.76f), new Color(1f, 0.97f, 0.93f), new Color(1f, 0.86f, 0.38f),
                                            new Color(1f, 0.52f, 0.34f), new Color(0.95f, 0.45f, 0.6f) };
    static readonly Color[] JacarandaPetals = { new Color(0.6f, 0.45f, 0.85f), new Color(0.52f, 0.38f, 0.8f), new Color(0.7f, 0.56f, 0.9f) };
    static readonly Color[] CherryPetals = { new Color(1f, 0.75f, 0.82f), new Color(1f, 0.88f, 0.92f), new Color(0.98f, 0.66f, 0.77f) };
    static readonly Color[] ApricotPetals = { new Color(1f, 0.97f, 0.93f), new Color(1f, 0.9f, 0.9f), new Color(0.98f, 0.93f, 0.85f) };

    // What kind of tree this is, from its name: bare (dead trunk, dry branches: no leaves at all), palm, and which
    // petals it drops (null = none: only the flowering trees have petals)
    static void Species(string name, out bool bare, out bool palm, out Color[] petals)
    {
        string n = (name ?? "").ToLowerInvariant();
        bare = n.Contains("dead") || n.Contains("trunk") || n.Contains("stump") || n.Contains("dry") || n.Contains("branches") || n.Contains("log");
        palm = n.Contains("palm");
        petals = null;
        if (bare || palm) return;
        if (n.Contains("jacaranda")) petals = JacarandaPetals;
        else if (n.Contains("cherry") || n.Contains("sakura")) petals = CherryPetals;
        else if (n.Contains("apricot") || n.Contains("almond") || n.Contains("apple")) petals = ApricotPetals;
        else if (n.Contains("blossom") || n.Contains("flower") || n.Contains("plumeria") || n.Contains("frangipani")) petals = PetalColors;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; Preview = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) { Ensure(); if (instance != null) instance.FindScene(); } };
    }

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("Leaf Fall");
        instance = go.AddComponent<LeafFall>();
        instance.Build();
        instance.FindScene();
    }

    /// <summary>
    /// Shake a tree: a burst of leaves (and petals from leafy trees) from the tree nearest to this point,
    /// or from the point itself if there is no tree within 10 m. Amount 0.2 a tap .. 1 a hard shake .. 3 a felled tree.
    /// Returns false if there was no tree to shake (leaves fall from the point anyway).
    /// </summary>
    public static bool Shake(Vector3 position, float amount = 1f)
    {
        Ensure();
        if (instance == null) return false;
        instance.Scan(position, Mathf.Max(instance.radius, 15f));
        bool found = instance.Nearest(position, 10f, out Crown c);
        if (!found) c = new Crown { centre = position, radius = 1.5f, depth = 1f, palm = false };
        int n = Mathf.RoundToInt(Mathf.Lerp(4f, 14f, Mathf.Clamp01(amount)) * Mathf.Max(1f, amount));
        for (int i = 0; i < n; i++) instance.Drop(c, false);
        if (!c.palm && c.petals != null) for (int i = 0; i < n / 3; i++) instance.Drop(c, true);
        return found;
    }

    /// <summary>How many trees are dropping leaves near you (for the test menu).</summary>
    public static int TreesNearby => instance != null ? instance.near.Count : 0;
    public static int PalmsNearby { get { int n = 0; if (instance != null) foreach (var c in instance.near) if (c.palm) n++; return n; } }
    /// <summary>The tree crowns near the camera (x, z = middle of the leaves, y = underside of the leaves, w = radius), refreshed every 3 s. Returns how many.</summary>
    public static int GetCrowns(List<Vector4> into)
    {
        into.Clear();
        if (instance == null) return 0;
        foreach (var c in instance.near) into.Add(new Vector4(c.centre.x, c.centre.y - c.depth, c.centre.z, c.radius));
        return into.Count;
    }
    public static int TerrainTreeCount => instance != null && instance.terrainTrees != null ? instance.terrainTrees.Length : 0;

    void FindScene()
    {
        renderers.Clear();
        ReadTerrainTrees();
        nextScan = 0f;
        breezeHeading = Random.Range(0f, 360f);
    }

    // ------------------------------------------------------------------ Finding the trees

    void ReadTerrainTrees()
    {
        terrainTrees = null;
        terrain = Terrain.activeTerrain;
        if (terrain == null || terrain.terrainData == null) return;
        TerrainData data = terrain.terrainData;
        TreePrototype[] protos = data.treePrototypes;
        if (protos == null || protos.Length == 0) return;

        prototypeBounds = new Bounds[protos.Length];
        prototypePalm = new bool[protos.Length];
        prototypeBare = new bool[protos.Length];
        prototypePetals = new Color[protos.Length][];
        for (int i = 0; i < protos.Length; i++)
        {
            GameObject prefab = protos[i].prefab;
            prototypeBounds[i] = PrefabBounds(prefab);
            Species(prefab != null ? prefab.name : "", out prototypeBare[i], out prototypePalm[i], out prototypePetals[i]);
        }

        TreeInstance[] all = data.treeInstances;   // a copy: read once
        Vector3 size = data.size, origin = terrain.GetPosition();
        terrainTrees = new TerrainTree[all.Length];
        for (int i = 0; i < all.Length; i++)
            terrainTrees[i] = new TerrainTree
            {
                position = origin + Vector3.Scale(all[i].position, size),
                prototype = all[i].prototypeIndex,
                width = all[i].widthScale,
                height = all[i].heightScale,
            };
    }

    // The size of a prefab from its meshes (a prefab asset has no live renderer bounds)
    static Bounds PrefabBounds(GameObject prefab)
    {
        var b = new Bounds(Vector3.up * 4f, new Vector3(4f, 8f, 4f));    // a guess if it has no meshes
        if (prefab == null) return b;
        bool any = false;
        Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;
        foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
            Bounds mb = mf.sharedMesh.bounds;
            Vector3 c = mb.center, e = mb.extents;
            for (int k = 0; k < 8; k++)
            {
                Vector3 corner = m.MultiplyPoint3x4(c + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z));
                if (!any) { b = new Bounds(corner, Vector3.zero); any = true; } else b.Encapsulate(corner);
            }
        }
        return b;
    }

    void Scan(Vector3 eye, float r)
    {
        near.Clear();
        float r2 = r * r;
        foreach (var t in FindObjectsByType<HarvestablePalmTree>(FindObjectsSortMode.None)) AddObjectTree(t, eye, r2, true, null);
        foreach (var t in FindObjectsByType<TreeObject>(FindObjectsSortMode.None))   // FruitTreeObject trees too
        {
            Species(t.name, out bool bare, out bool palm, out Color[] treePetals);
            if (!bare) AddObjectTree(t, eye, r2, palm, treePetals);
        }

        if (terrainTrees != null)
            for (int i = 0; i < terrainTrees.Length; i++)
            {
                Vector3 p = terrainTrees[i].position;
                float dx = p.x - eye.x, dz = p.z - eye.z;
                if (dx * dx + dz * dz > r2) continue;
                int k = Mathf.Clamp(terrainTrees[i].prototype, 0, prototypeBounds.Length - 1);
                if (prototypeBare[k]) continue;
                Bounds b = prototypeBounds[k];
                float w = terrainTrees[i].width, h = terrainTrees[i].height;
                Vector3 centre = p + new Vector3(b.center.x * w, b.max.y * h * 0.82f, b.center.z * w);
                near.Add(new Crown
                {
                    centre = centre,
                    radius = Mathf.Max(b.extents.x, b.extents.z) * w * 0.65f,
                    depth = b.size.y * h * 0.25f,
                    palm = prototypePalm[k],
                    petals = prototypePetals[k],
                });
            }
    }

    void AddObjectTree(Component tree, Vector3 eye, float r2, bool palm, Color[] treePetals)
    {
        if (tree == null || !tree.gameObject.activeInHierarchy) return;
        Vector3 p = tree.transform.position;
        float dx = p.x - eye.x, dz = p.z - eye.z;
        if (dx * dx + dz * dz > r2) return;
        if (!renderers.TryGetValue(tree, out Renderer[] rs) || rs == null || rs.Length == 0)
            renderers[tree] = rs = tree.GetComponentsInChildren<Renderer>();
        Bounds b = default;
        bool any = false;
        foreach (var r in rs)
        {
            if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (!any || b.size.y < 2f || b.size.y < Mathf.Max(b.size.x, b.size.z) * 0.5f) return;   // felled / lying down
        near.Add(new Crown
        {
            centre = new Vector3(b.center.x, b.max.y - b.size.y * 0.15f, b.center.z),
            radius = Mathf.Max(b.extents.x, b.extents.z) * 0.65f,
            depth = b.size.y * 0.18f,
            palm = palm,
            petals = treePetals,
        });
    }

    bool Nearest(Vector3 p, float within, out Crown best)
    {
        best = default;
        float bestD = within * within;
        bool found = false;
        foreach (var c in near)
        {
            float dx = c.centre.x - p.x, dz = c.centre.z - p.z;
            float d = dx * dx + dz * dz;
            if (d < bestD) { bestD = d; best = c; found = true; }
        }
        return found;
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;
        float dt = Time.deltaTime;
        frame++;

        if (Time.time >= nextScan)
        {
            nextScan = Time.time + 3f;
            Scan(eye, radius);
        }
        if (Time.time >= nextLight)
        {
            nextLight = Time.time + 0.5f;
            light = Mathf.Max(ParticleFX.SceneBrightness(), 0.15f);
            UpdateAir();
        }

        if (!Enabled || near.Count == 0) return;
        float mult = shed * (Preview ? 10f : 1f);
        foreach (var c in near)
        {
            float rate = c.palm ? palmRate : treeRate;
            if (Random.value < rate * mult * dt) Drop(c, false);
            if (!c.palm && c.petals != null && Random.value < petalRate * mult * dt) Drop(c, true);
        }
    }

    // The breeze (and how much the trees shed) from the sand wind and the weather
    void UpdateAir()
    {
        breezeHeading += (Mathf.PerlinNoise(Time.time * 0.02f, 3.3f) - 0.5f) * 20f;
        Vector3 dir = Quaternion.Euler(0f, breezeHeading, 0f) * Vector3.forward;
        float strength = 0.35f;
        shed = 1f;
        if (SandWind.IsBlowing)
        {
            dir = Vector3.Slerp(dir, SandWind.Direction, SandWind.Strength).normalized;
            strength += 2.6f * SandWind.Strength;
            shed += 4f * SandWind.Strength;
        }
        var d = WeatherDirector.Instance;
        if (d != null)
            switch (d.CurrentStorm)
            {
                case WeatherDirector.Storm.Thunderstorm: strength = Mathf.Max(strength, 2.2f); shed = Mathf.Max(shed, 4f); break;
                case WeatherDirector.Storm.DryThunder: strength = Mathf.Max(strength, 1.4f); shed = Mathf.Max(shed, 2.5f); break;
                case WeatherDirector.Storm.Rain: strength = Mathf.Max(strength, 0.7f); shed = Mathf.Max(shed, 1.5f); break;
            }
        breeze = dir * strength;
    }

    // One leaf (or petal) lets go somewhere in this tree's leaves
    void Drop(Crown c, bool petal)
    {
        Vector2 r = Random.insideUnitCircle * c.radius;
        Vector3 p = c.centre + new Vector3(r.x, Random.Range(-c.depth, c.depth * 0.3f), r.y);
        var ep = new ParticleSystem.EmitParams
        {
            position = p,
            velocity = breeze * 0.5f + Vector3.down * 0.3f,
            rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f)),
            angularVelocity3D = new Vector3(Random.Range(-160f, 160f), Random.Range(-90f, 90f), Random.Range(-160f, 160f)),
            randomSeed = (uint)Random.Range(0, int.MaxValue),
            startLifetime = Random.Range(32f, 45f),
        };
        if (petal)
        {
            float s = Random.Range(0.035f, 0.065f);
            ep.startSize3D = new Vector3(s, s * 1.15f, s);
            Color[] palette = c.petals ?? PetalColors;
            ep.startColor = ParticleFX.Lit(Vary(palette[Random.Range(0, palette.Length)], 0.08f), light);
            petals.Emit(ep, 1);
        }
        else if (c.palm)
        {
            bool dry = Random.value < 0.4f;
            float s = Random.Range(0.2f, 0.42f);
            ep.startSize3D = new Vector3(s * 0.55f, s, s);                 // long and narrow
            ep.startColor = ParticleFX.Lit(Vary((dry ? PalmDry : PalmGreens)[Random.Range(0, 3)], 0.1f), light);
            palmLeaves.Emit(ep, 1);
        }
        else
        {
            float s = Random.Range(0.08f, 0.16f);
            ep.startSize3D = new Vector3(s, s, s);
            ep.startColor = ParticleFX.Lit(Vary(TreeColors[Random.Range(0, TreeColors.Length)], 0.1f), light);
            treeLeaves.Emit(ep, 1);
        }
    }

    static Color Vary(Color c, float amount)
    {
        float k = 1f + Random.Range(-amount, amount);
        return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f);
    }

    void LateUpdate()
    {
        float t = Time.time;
        Fly(palmLeaves, 1.05f, 1.6f, 0.55f, t);
        Fly(treeLeaves, 0.6f, 1f, 0.7f, t);
        Fly(petals, 0.32f, 0.55f, 0.8f, t);
    }

    // How a leaf falls: it sinks at its own speed, swings from side to side (a falling leaf glides one way, then
    // the other), tumbles and drifts with the breeze. On the ground it lies flat and still; on water it floats.
    void Fly(ParticleSystem ps, float minFall, float maxFall, float sway, float t)
    {
        int count = ps.particleCount;
        if (count == 0) return;
        if (buf.Length < ps.main.maxParticles) buf = new ParticleSystem.Particle[ps.main.maxParticles];
        int n = ps.GetParticles(buf);
        float dt = Time.deltaTime;
        Vector3 terrainPos = terrain != null ? terrain.GetPosition() : Vector3.zero;
        float blend = 1f - Mathf.Exp(-4f * dt);

        for (int i = 0; i < n; i++)
        {
            Vector3 p = buf[i].position;
            uint seed = buf[i].randomSeed;
            float k1 = (seed % 1000) / 1000f, k2 = ((seed / 1000) % 1000) / 1000f, k3 = ((seed / 1000000) % 1000) / 1000f;
            float ground = terrain != null ? terrain.SampleHeight(p) + terrainPos.y : float.NegativeInfinity;

            // Floating on water (checked a quarter of the leaves each frame; it's the slow part)
            Vector3 av = buf[i].angularVelocity3D;
            bool floating = av.x == 0f && av.z == 0f && av.y != 0f;
            if (((i + frame) & 3) == 0 && p.y < ground + 30f)
            {
                if (!ParticleFX.InWater(p + Vector3.down * 0.06f, out float surface))
                {
                    if (floating) buf[i].angularVelocity3D = av = new Vector3(40f, 0f, 40f);   // washed ashore: settle again
                    floating = false;
                }
                else
                {
                    p.y = surface + 0.01f;
                    buf[i].velocity = breeze * 0.12f;
                    buf[i].rotation3D = new Vector3(90f, buf[i].rotation3D.y, 0f);
                    buf[i].angularVelocity3D = new Vector3(0f, (k1 < 0.5f ? -1f : 1f) * (4f + k1 * 12f), 0f);
                    buf[i].position = p;
                    continue;
                }
            }

            if (floating)
            {
                // Already floating (between water checks): drift, don't sink
                Vector3 v = buf[i].velocity;
                v.y = 0f;
                buf[i].velocity = v;
                buf[i].position = p;
                continue;
            }

            if (p.y <= ground + 0.02f)
            {
                // Landed: lie flat, stay put
                p.y = ground + 0.02f;
                buf[i].velocity = Vector3.zero;
                if (buf[i].angularVelocity3D != Vector3.zero)
                {
                    buf[i].rotation3D = new Vector3(90f, buf[i].rotation3D.y, 0f);
                    buf[i].angularVelocity3D = Vector3.zero;
                }
                buf[i].position = p;
                continue;
            }
            if (buf[i].angularVelocity3D == Vector3.zero && buf[i].velocity.sqrMagnitude < 0.0001f)
            {
                buf[i].position = p;              // resting on something: keep it there
                continue;
            }

            // Falling
            float fall = Mathf.Lerp(minFall, maxFall, k1);
            float freq = Mathf.Lerp(0.5f, 1.1f, k2);
            float phase = k3 * 6.283f;
            Vector3 swayDir = Quaternion.Euler(0f, k2 * 360f, 0f) * Vector3.forward;
            float swing = Mathf.Sin(t * freq * 6.283f + phase);
            Vector3 target = breeze + swayDir * swing * sway
                           + Vector3.down * fall * (0.7f + 0.3f * Mathf.Abs(Mathf.Cos(t * freq * 6.283f + phase)));  // slows at each turn
            buf[i].velocity = Vector3.Lerp(buf[i].velocity, target, blend);
            buf[i].position = p;
        }
        ps.SetParticles(buf, n);
    }

    // ------------------------------------------------------------------ Particle systems

    void Build()
    {
        var mat = ParticleFX.GetMaterial("FX Falling Leaves", ParticleFX.LeafAtlas(), 0f);
        ParticleFX.MakeCutout(mat, 0.5f);
        mat.SetFloat("_Cull", 0f);
        ParticleFX.SetCameraFade(mat, 0.05f, 0.2f);
        Mesh quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // Leaf atlas frames (Unity counts from the top-left): 0 small oval, 1 dry curled, 2 palm leaflet, 3 broad
        palmLeaves = Leaves("Palm Leaves", mat, quad, 250, 0.25f, 0.749f);   // dry curled + palm leaflet
        treeLeaves = Leaves("Tree Leaves", mat, quad, 350, 0f, 0.999f);      // all four shapes
        petals = Leaves("Petals", mat, quad, 250, 0f, 0.249f);               // small oval
    }

    ParticleSystem Leaves(string name, Material mat, Mesh quad, int max, float frameFrom, float frameTo)
    {
        var ps = ParticleFX.NewSystem(name, transform, mat, max);
        var main = ps.main;
        main.startRotation3D = true;
        main.startSize3D = true;
        main.gravityModifier = 0f;
        var sheet = ps.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = ParticleFX.LeafCols;
        sheet.numTilesY = ParticleFX.LeafRows;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(frameFrom, frameTo);
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = ParticleFX.Curve(0f, 1f, 0.9f, 1f, 1f, 0f);            // shrinks away at the very end
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        ps.Play();
        return ps;
    }
}
