using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Bamboo And Banana
///   Bamboo (Assets/Vegetation/Bamboo, from the AS01 Bambusa Vulgaris pack) and the banana plant (Assets/Vegetation/Banana):
///   URP materials, two detail levels, capsule colliders on the stems only (you bump into the stalks, not the leaves),
///   and HarvestPlantObject: chop with the axe and pickups fall off, picked up by hand with F:
///     Bamboo_Medium  5 m clump    5 hits, a bamboo pole per hit + 2-3 when it comes down
///     Bamboo_Young   2 m shoot    2 hits, 1 pole per hit + 1-2
///     Banana_Plant   3.5 m        3 hits, 1-2 banana leaves per hit + 2-4, and a bunch of 6 bananas when it comes down
///   It comes down, then grows back. Pickups: Bamboo_Pole, Banana_Leaf_Pickup, Banana_Bunch, Banana (one; eat it from the inventory).
///   Bamboo frames and banana-leaf roofs: see ShelterSetup (Tools > The Last Expedition > Building > Setup Shelters).
/// Tools > The Last Expedition > World Objects > Place Bamboo And Banana In Open Scene
///   A few of each in front of the player (save the scene yourself). Paint more with the Object Painter.
/// </summary>
static class BambooBananaSetup
{
    const string BambooDir = "Assets/Vegetation/Bamboo";
    const string BananaDir = "Assets/Vegetation/Banana";

    class Plant
    {
        public string id, display, description, item, dir;
        public string[] models;
        public float[] lods;
        public Dictionary<string, Material> remap;
        public float scale = 1f, stemTop, linkDistance;
        public int hits; public Vector2Int perHit, onCut;
        public GameObject drop, bonus; public Vector2Int bonusCount; public Vector2 dropHeight = new Vector2(1f, 2f);
    }

    [MenuItem("Tools/The Last Expedition/World Objects/Setup Bamboo And Banana")]
    public static void Setup()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("BambooBananaSetup: stop Play mode first."); return; }
        foreach (string d in new[] { BambooDir, BananaDir })
        {
            Directory.CreateDirectory(d + "/Materials");
            Directory.CreateDirectory(d + "/Prefabs");
        }
        AssetDatabase.Refresh();

        string bt = BambooDir + "/Textures/", nt = BananaDir + "/Textures/";
        BushSetup.Color(bt + "Bamboo_Culm_BaseColor.png", false, 512);
        BushSetup.Normal(bt + "Bamboo_Culm_Normal.png", 512);
        BushSetup.Linear(bt + "Bamboo_Culm_MetallicGloss.png", 256);
        BushSetup.Color(bt + "Bamboo_Branch_BaseColor.png", false, 256);
        BushSetup.Normal(bt + "Bamboo_Branch_Normal.png", 256);
        BushSetup.Linear(bt + "Bamboo_Branch_MetallicGloss.png", 128);
        BushSetup.Color(bt + "Bamboo_Leaf_BaseColor.png", true, 1024);
        BushSetup.Normal(bt + "Bamboo_Leaf_Normal.png", 512);
        BushSetup.Linear(bt + "Bamboo_Leaf_MetallicGloss.png", 256);
        BushSetup.Color(nt + "Banana_Leaf_BaseColor.png", true, 1024);
        BushSetup.Normal(nt + "Banana_Leaf_Normal.png", 1024);
        BushSetup.Linear(nt + "Banana_Leaf_MetallicGloss.png", 512);

        Material culm = BushSetup.MakeMaterial(BambooDir + "/Materials/Bamboo_Culm.mat", bt + "Bamboo_Culm", false, 0.75f);
        Material branch = BushSetup.MakeMaterial(BambooDir + "/Materials/Bamboo_Branch.mat", bt + "Bamboo_Branch", false, 0.5f);
        Material bambooLeaf = BushSetup.MakeMaterial(BambooDir + "/Materials/Bamboo_Leaf.mat", bt + "Bamboo_Leaf", true, 0.5f);
        Material bananaLeaf = BushSetup.MakeMaterial(BananaDir + "/Materials/Banana_Leaf.mat", nt + "Banana_Leaf", true, 0.6f);

        var bambooRemap = new Dictionary<string, Material> { { "MI_Bark01", culm }, { "MI_Bark02", branch }, { "MI_Leaves01", bambooLeaf } };
        var bananaRemap = new Dictionary<string, Material> { { "Banana Leaf Mat", bananaLeaf } };

        // What falls off when chopped (picked up by hand with F)
        Pickups(culm, bananaLeaf, out GameObject pole, out GameObject leafPickup, out GameObject bunch);

        var plants = new[]
        {
            new Plant { id = "Bamboo_Medium", display = "Bamboo", item = "Bamboo", dir = BambooDir, remap = bambooRemap,
                        description = "A clump of bamboo. Chop it for bamboo poles - strong, light shelter frames. It grows back.",
                        models = new[] { BambooDir + "/Models/Bamboo_Medium.fbx", BambooDir + "/Models/LOD/Bamboo_Medium_LOD1.fbx" },
                        lods = new[] { 0.35f, 0.02f }, stemTop = 3f, linkDistance = 0.05f, hits = 5, perHit = new Vector2Int(1, 1), onCut = new Vector2Int(2, 3) },
            new Plant { id = "Bamboo_Young", display = "Young Bamboo", item = "Bamboo", dir = BambooDir, remap = bambooRemap,
                        description = "A young bamboo shoot. A couple of chops for a pole or two. It grows back.",
                        models = new[] { BambooDir + "/Models/Bamboo_Young.fbx", BambooDir + "/Models/LOD/Bamboo_Young_LOD1.fbx" },
                        lods = new[] { 0.2f, 0.015f }, stemTop = 2f, linkDistance = 0.05f, hits = 2, perHit = new Vector2Int(1, 1), onCut = new Vector2Int(1, 2) },
            new Plant { id = "Banana_Plant", display = "Banana Plant", item = "Banana Leaf", dir = BananaDir, remap = bananaRemap, scale = 1.3f,
                        description = "A banana plant. Chop it for its huge leaves - they roof a shelter as well as palm leaves. It grows back.",
                        models = new[] { BananaDir + "/Models/Banana_Plant.fbx", BananaDir + "/Models/LOD/Banana_Plant_LOD1.fbx" },
                        lods = new[] { 0.25f, 0.015f }, stemTop = 1.6f, linkDistance = 0.15f, hits = 3, perHit = new Vector2Int(1, 2), onCut = new Vector2Int(2, 4) },
        };

        var log = new List<string>();
        plants[0].drop = plants[1].drop = pole;
        plants[0].dropHeight = new Vector2(1.2f, 2.2f); plants[1].dropHeight = new Vector2(0.8f, 1.4f);
        plants[2].drop = leafPickup; plants[2].dropHeight = new Vector2(2.2f, 3.2f);
        plants[2].bonus = bunch; plants[2].bonusCount = new Vector2Int(1, 1);

        foreach (Plant p in plants)
        {
            foreach (string m in p.models) BushSetup.ImportModel(m, p.remap);
            log.Add(Build(p));
        }
        AssetDatabase.SaveAssets();
        Debug.Log("BambooBananaSetup: done\n" + string.Join("\n", log));
    }

    static string Build(Plant p)
    {
        string path = $"{p.dir}/Prefabs/{p.id}.prefab";
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(p.id);
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        foreach (Collider c in root.GetComponents<Collider>()) Object.DestroyImmediate(c);

        GameObject model = BushSetup.BuildLodModel(root, p.models, p.lods, false, r =>
        {
            Material[] ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
                if (ms[i] != null && p.remap.TryGetValue(ms[i].name, out Material m)) ms[i] = m;
            r.sharedMaterials = ms;
        });
        // the models' own LOD groups (from "_LOD0" names) would fight ours
        foreach (LODGroup g in model.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(g);
        foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        model.transform.localScale = Vector3.one * p.scale;
        model.transform.SetAsFirstSibling();   // child 0 = what shakes / falls
        if (root.TryGetComponent(out LODGroup group)) group.RecalculateBounds();

        // Stems: capsules where the stalks are, from the ground to about head height
        Transform lod0 = model.transform.Find("LOD0");
        var stems = FindStems(root.transform, lod0, p);
        var holder = new GameObject("Stem Colliders");
        holder.transform.SetParent(root.transform, false);
        int n = 0;
        foreach (var (bottom, top, radius) in stems)
        {
            var go = new GameObject($"Stem {++n}");
            go.transform.SetParent(holder.transform, false);
            Vector3 axis = top - bottom;
            go.transform.localPosition = (bottom + top) * 0.5f;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, axis.normalized);
            var cap = go.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            cap.radius = radius;
            cap.height = axis.magnitude + radius * 2f;
        }
        if (n == 0)   // nothing found: one capsule in the middle
        {
            var cap = holder.AddComponent<CapsuleCollider>();
            cap.radius = 0.15f; cap.height = p.stemTop; cap.center = new Vector3(0f, p.stemTop * 0.5f, 0f);
            n = 1;
        }

        if (!root.TryGetComponent(out HarvestPlantObject plant)) plant = root.AddComponent<HarvestPlantObject>();
        plant.displayName = p.display;
        plant.description = p.description;
        plant.harvestItem = p.item;
        plant.breakable = true;
        plant.hitsToBreak = p.hits;
        plant.perHit = p.perHit;
        plant.onCutDown = p.onCut;
        plant.harvestPrefab = p.drop;
        plant.bonusPrefab = p.bonus;
        plant.bonusOnCutDown = p.bonusCount;
        plant.dropHeight = p.dropHeight;
        plant.regrowSeconds = 600f;
        plant.hitShakeAngle = 3f;
        plant.hitShakeDuration = 0.35f;
        plant.paintSpacing = p.id == "Bamboo_Young" ? 1.5f : 3f;
        plant.paintAlignToSurface = false;
        plant.paintRandomTilt = 3f;
        plant.paintSinkDepth = 0.05f;

        Bounds size = BoundsOf(root);
        PrefabUtility.SaveAsPrefabAsset(root, path);
        if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);
        return $"{p.id}: {size.size.x:0.0} x {size.size.y:0.0} x {size.size.z:0.0} m, {n} stem colliders";
    }

    /// <summary>
    /// The stalks of the close-up model: the stem mesh is cut by a flat plane just above the ground, the cut points
    /// are grouped into rings (one per stalk), the same at stemTop, and each ground ring is joined to the nearest
    /// upper ring -> a capsule. Bamboo: only the culm material counts (not branches / leaves). Root space.
    /// </summary>
    static List<(Vector3 bottom, Vector3 top, float radius)> FindStems(Transform root, Transform lod0, Plant p)
    {
        var tris = new List<Vector3>();   // 3 per triangle
        if (lod0 != null)
            foreach (MeshFilter mf in lod0.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mesh == null || mr == null) continue;
                Matrix4x4 m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
                {
                    var md = data[0];
                    var verts = new Unity.Collections.NativeArray<Vector3>(md.vertexCount, Unity.Collections.Allocator.Temp);
                    md.GetVertices(verts);
                    for (int s = 0; s < md.subMeshCount; s++)
                    {
                        Material mat = s < mr.sharedMaterials.Length ? mr.sharedMaterials[s] : null;
                        string mn = mat != null ? mat.name.ToLowerInvariant() : "";
                        if (mn.Contains("branch") || (p.id.StartsWith("Bamboo") && mn.Contains("leaf"))) continue;
                        var idx = new Unity.Collections.NativeArray<int>(md.GetSubMesh(s).indexCount, Unity.Collections.Allocator.Temp);
                        md.GetIndices(idx, s);
                        for (int i = 0; i + 2 < idx.Length; i += 3)
                        {
                            tris.Add(m.MultiplyPoint3x4(verts[idx[i]]));
                            tris.Add(m.MultiplyPoint3x4(verts[idx[i + 1]]));
                            tris.Add(m.MultiplyPoint3x4(verts[idx[i + 2]]));
                        }
                        idx.Dispose();
                    }
                    verts.Dispose();
                }
            }
        var result = new List<(Vector3, Vector3, float)>();
        if (tris.Count == 0) return result;
        float ground = float.MaxValue, topY = float.MinValue;
        foreach (Vector3 v in tris) { ground = Mathf.Min(ground, v.y); topY = Mathf.Max(topY, v.y); }
        float lowH = ground + Mathf.Min(0.3f, (topY - ground) * 0.1f);
        float highH = Mathf.Min(ground + p.stemTop, topY - 0.05f);

        List<(Vector3 c, float r)> low = Rings(Slice(tris, lowH), p.linkDistance);
        List<(Vector3 c, float r)> high = Rings(Slice(tris, highH), p.linkDistance);
        foreach (var (c, r) in low)
        {
            Vector3 top = new Vector3(c.x, highH, c.z);
            float best = 0.8f;
            foreach (var (hc, hr) in high)
            {
                float d = new Vector2(hc.x - c.x, hc.z - c.z).magnitude;
                if (d < best) { best = d; top = hc; }
            }
            Vector3 bottom = new Vector3(c.x, ground, c.z);
            result.Add((bottom, top, Mathf.Clamp(r * 1.1f, 0.03f, 0.3f)));
        }
        Debug.Log($"BambooBananaSetup: {p.id} stems: {low.Count} at {lowH - ground:0.00} m, {high.Count} at {highH - ground:0.00} m");
        return result;
    }

    /// <summary>Where the triangles cross the flat plane at height h.</summary>
    static List<Vector3> Slice(List<Vector3> tris, float h)
    {
        var pts = new List<Vector3>();
        for (int i = 0; i + 2 < tris.Count; i += 3)
            for (int e = 0; e < 3; e++)
            {
                Vector3 a = tris[i + e], b = tris[i + (e + 1) % 3];
                if ((a.y - h) * (b.y - h) >= 0f) continue;
                pts.Add(Vector3.Lerp(a, b, (h - a.y) / (b.y - a.y)));
            }
        return pts;
    }

    /// <summary>Points grouped into rings (points closer than link join up): centre + radius each.</summary>
    static List<(Vector3 c, float r)> Rings(List<Vector3> band, float link)
    {
        int n = band.Count;
        var parent = new int[n];
        for (int i = 0; i < n; i++) parent[i] = i;
        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        float l2 = link * link;
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                float dx = band[i].x - band[j].x, dz = band[i].z - band[j].z;
                if (dx * dx + dz * dz < l2) parent[Find(i)] = Find(j);
            }
        var groups = new Dictionary<int, List<Vector3>>();
        for (int i = 0; i < n; i++)
        {
            int r = Find(i);
            if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<Vector3>();
            g.Add(band[i]);
        }
        var rings = new List<(Vector3, float)>();
        foreach (var g in groups.Values)
        {
            if (g.Count < 4) continue;   // stray bits
            Vector3 c = Vector3.zero;
            foreach (Vector3 v in g) c += v;
            c /= g.Count;
            float rad = 0f;
            foreach (Vector3 v in g) rad = Mathf.Max(rad, new Vector2(v.x - c.x, v.z - c.z).magnitude);
            rings.Add((c, rad));
        }
        return rings;
    }

    // ---------------------------------------------------------------- pickups

    const string PickupMeshes = BananaDir + "/Models/Pickup_Meshes.asset";

    /// <summary>
    /// Bamboo pole (Bamboo), banana leaf (Banana Leaf), banana bunch (6 Bananas) and one banana (what a Banana dropped
    /// from the inventory turns into). Light meshes made here; the leaf uses the best whole leaf of the banana texture.
    /// </summary>
    static void Pickups(Material culm, Material bananaLeaf, out GameObject pole, out GameObject leaf, out GameObject bunch)
    {
        Mesh poleMesh = PoleMesh(), leafMesh = LeafMesh(), bunchMesh = BunchMesh(out Mesh fingerMesh);
        AssetDatabase.DeleteAsset(PickupMeshes);
        AssetDatabase.CreateAsset(poleMesh, PickupMeshes);
        AssetDatabase.AddObjectToAsset(leafMesh, PickupMeshes);
        AssetDatabase.AddObjectToAsset(bunchMesh, PickupMeshes);
        AssetDatabase.AddObjectToAsset(fingerMesh, PickupMeshes);
        Material fruit = FruitMaterial();

        pole = Pickup($"{BambooDir}/Prefabs/Bamboo_Pole.prefab", "Bamboo", "Bamboo", 1, poleMesh, culm, 2f, 0.2f,
            go => { var c = go.AddComponent<CapsuleCollider>(); c.direction = 2; c.radius = 0.04f; c.height = 1.6f; });
        leaf = Pickup($"{BananaDir}/Prefabs/Banana_Leaf_Pickup.prefab", "Banana Leaf", "Banana Leaf", 1, leafMesh, bananaLeaf, 0.3f, 2.5f,
            go => { var c = go.AddComponent<BoxCollider>(); c.center = new Vector3(0f, 0.03f, 0f); c.size = new Vector3(0.5f, 0.1f, 1.25f); });
        GameObject single = Pickup($"{BananaDir}/Prefabs/Banana.prefab", "Banana", "Banana", 1, fingerMesh, fruit, 0.12f, 0.2f,
            go => { var c = go.AddComponent<CapsuleCollider>(); c.direction = 2; c.radius = 0.025f; c.height = 0.2f; c.center = fingerMesh.bounds.center; });
        bunch = Pickup($"{BananaDir}/Prefabs/Banana_Bunch.prefab", "Banana Bunch", "Banana", 6, bunchMesh, fruit, 1.5f, 0.3f,
            go => { var c = go.AddComponent<CapsuleCollider>(); c.direction = 1; c.radius = 0.16f; c.height = 0.5f; c.center = bunchMesh.bounds.center; });

        Item("Bamboo", null, pole, false, 0, 0, 0);
        Item("Banana Leaf", null, leaf, false, 0, 0, 0);
        Item("Banana", "A ripe banana. Sweet and filling.", single, true, 10f, 3f, 1f);
    }

    static GameObject Pickup(string path, string display, string item, int amount, Mesh mesh, Material mat, float mass, float drag,
                             System.Action<GameObject> collider)
    {
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(Path.GetFileNameWithoutExtension(path));
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        foreach (Collider c in root.GetComponents<Collider>()) Object.DestroyImmediate(c);

        var model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        model.AddComponent<MeshRenderer>().sharedMaterial = mat;
        collider(model);   // on the mesh object, so the pickup doesn't add a mesh collider of its own

        var rb = root.TryGetComponent(out Rigidbody body) ? body : root.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.linearDamping = drag;          // leaves drift down
        rb.angularDamping = 2f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        var io = root.TryGetComponent(out InventoryItemObject o) ? o : root.AddComponent<InventoryItemObject>();
        io.displayName = display;
        io.itemName = item;
        io.amount = amount;
        io.breakable = false;
        io.hitShakeAngle = 0f;
        io.paintScaleRange = Vector2.one;
        io.paintSpacing = 0.5f;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);
        return prefab;
    }

    /// <summary>Points the inventory item at its pickup (what it turns into when dropped from the inventory).</summary>
    static void Item(string name, string description, GameObject worldPrefab, bool eat, float hunger, float water, float health)
    {
        string path = $"Assets/Resources/Items/{name}.asset";
        var data = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<InventoryItemData>();
            AssetDatabase.CreateAsset(data, path);
            data.icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/Crafting/Art/Icon_Mat_Herb.png");
        }
        data.itemName = name;
        if (description != null) data.description = description;
        data.worldPrefab = worldPrefab;
        if (eat)
        {
            data.consumable = true; data.useVerb = "Eat";
            data.hungerRestore = hunger; data.waterRestore = water; data.healthRestore = health;
        }
        EditorUtility.SetDirty(data);
    }

    /// A 1.6 m bamboo pole along Z: 8 sides, a slight bulge at every node.
    static Mesh PoleMesh()
    {
        const int sides = 8, rings = 33; const float L = 1.6f, R = 0.034f;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int i = 0; i < rings; i++)
        {
            float k = i / (rings - 1f), z = (k - 0.5f) * L;
            float node = Mathf.Repeat(k * 4f, 1f);                         // 4 sections, nodes at the joins
            float r = R * (1f + 0.12f * Mathf.Exp(-Mathf.Pow(Mathf.Min(node, 1f - node) * 18f, 2f)));
            for (int s = 0; s <= sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z));
                uv.Add(new Vector2(s / (float)sides, k));
            }
        }
        for (int i = 0; i < rings - 1; i++)
            for (int s = 0; s < sides; s++)
            {
                int a = i * (sides + 1) + s, b = a + sides + 1;
                t.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });   // facing out
            }
        // end caps
        for (int e = 0; e < 2; e++)
        {
            int c = v.Count; float z = e == 0 ? -L / 2f : L / 2f;
            v.Add(new Vector3(0f, 0f, z)); uv.Add(new Vector2(0.5f, e));
            int ring = e == 0 ? 0 : (rings - 1) * (sides + 1);
            for (int s = 0; s < sides; s++)
            {
                if (e == 0) t.AddRange(new[] { c, ring + s + 1, ring + s });
                else t.AddRange(new[] { c, ring + s, ring + s + 1 });
            }
        }
        return Finish("Bamboo_Pole", v, uv, t);
    }

    /// A 1.2 m banana leaf along Z (stalk end at -Z), its sides dipping a little: a curved strip mapped onto the
    /// whole leaf in the bottom-left corner of the banana texture (the cut-out alpha gives the shape).
    static Mesh LeafMesh()
    {
        const int across = 4, along = 10; const float L = 1.2f, W = 0.48f;
        const float u0 = 0.02f, u1 = 0.23f, v0 = 0.005f, v1 = 0.52f;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int j = 0; j <= along; j++)
            for (int i = 0; i <= across; i++)
            {
                float x = i / (float)across - 0.5f, k = j / (float)along;
                float y = -Mathf.Abs(x) * 0.12f + Mathf.Sin(k * Mathf.PI) * 0.05f;   // shallow V across, gentle arch along
                v.Add(new Vector3(x * W, y, (k - 0.5f) * L));
                uv.Add(new Vector2(Mathf.Lerp(u0, u1, x + 0.5f), Mathf.Lerp(v0, v1, k)));
            }
        for (int j = 0; j < along; j++)
            for (int i = 0; i < across; i++)
            {
                int a = j * (across + 1) + i, b = a + across + 1;
                t.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
        return Finish("Banana_Leaf_Pickup", v, uv, t);
    }

    /// A hanging banana bunch: a stalk with 4 hands of 6-7 curved fingers pointing up and out.
    /// Also returns one finger on its own (the single Banana).
    static Mesh BunchMesh(out Mesh single)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        // stalk: u 0.55..1 of the texture
        Tube(v, uv, t, k => new Vector3(0f, -0.05f + k * 0.5f, 0f), k => k < 0.001f || k > 0.999f ? 0.001f : 0.026f, 6, 6, 0.55f, 1f);
        var rnd = new System.Random(11);
        for (int h = 0; h < 4; h++)
        {
            float y = 0.04f + h * 0.085f;
            int fingers = h == 0 ? 6 : 7;
            float startAngle = h * 47f;
            for (int f = 0; f < fingers; f++)
            {
                float ang = (startAngle + f * (220f / fingers) + (float)rnd.NextDouble() * 10f) * Mathf.Deg2Rad;
                Vector3 outDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 baseP = new Vector3(0f, y, 0f) + outDir * 0.022f;
                AddFinger(v, uv, t, baseP, outDir, 0.17f + (float)rnd.NextDouble() * 0.03f);
            }
        }
        var bunch = Finish("Banana_Bunch", v, uv, t);

        var sv = new List<Vector3>(); var suv = new List<Vector2>(); var st = new List<int>();
        AddFinger(sv, suv, st, Vector3.zero, Vector3.forward, 0.19f);
        for (int i = 0; i < sv.Count; i++) sv[i] = Quaternion.Euler(-60f, 0f, 0f) * sv[i];   // lie along Z
        single = Finish("Banana", sv, suv, st);
        return bunch;
    }

    static void AddFinger(List<Vector3> v, List<Vector2> uv, List<int> t, Vector3 baseP, Vector3 outDir, float len)
    {
        // out from the stalk, then curving up
        Vector3 P(float k) => baseP + outDir * (len * 0.55f * Mathf.Sin(k * 1.4f)) + Vector3.up * (len * (0.15f * k + 0.75f * k * k));
        float Rad(float k) => Mathf.Lerp(0.011f, 0.019f, Mathf.Sin(Mathf.Min(k * 1.6f, 1f) * Mathf.PI * 0.5f)) * (k > 0.85f ? Mathf.Lerp(1f, 0.03f, (k - 0.85f) / 0.15f) : 1f) * (k < 0.001f ? 0.03f : 1f);   // closed at both ends
        Tube(v, uv, t, P, Rad, 7, 6, 0f, 0.5f);
    }

    /// A tube along path(k), k 0..1, radius(k); u from u0 to u1 around, v = k.
    static void Tube(List<Vector3> v, List<Vector2> uv, List<int> t, System.Func<float, Vector3> path, System.Func<float, float> radius,
                     int segs, int sides, float u0, float u1)
    {
        int start = v.Count;
        for (int i = 0; i <= segs; i++)
        {
            float k = i / (float)segs;
            Vector3 p = path(k), d = (path(Mathf.Min(1f, k + 0.01f)) - path(Mathf.Max(0f, k - 0.01f))).normalized;
            Vector3 a = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized, b = Vector3.Cross(d, a);
            for (int s = 0; s <= sides; s++)
            {
                float ang = s / (float)sides * Mathf.PI * 2f;
                v.Add(p + (a * Mathf.Cos(ang) + b * Mathf.Sin(ang)) * radius(k));
                uv.Add(new Vector2(Mathf.Lerp(u0, u1, s / (float)sides), k));
            }
        }
        for (int i = 0; i < segs; i++)
            for (int s = 0; s < sides; s++)
            {
                int a = start + i * (sides + 1) + s, b = a + sides + 1;
                t.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
            }
    }

    static Mesh Finish(string name, List<Vector3> v, List<Vector2> uv, List<int> t)
    {
        var m = new Mesh { name = name };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        return m;
    }

    /// Banana skin: left half = fingers (green stem end, yellow body, brown tip), right half = the green-brown stalk.
    static Material FruitMaterial()
    {
        string texPath = BananaDir + "/Textures/Banana_Fruit_BaseColor.png", path = BananaDir + "/Materials/Banana_Fruit.mat";
        const int W = 64, H = 128;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        var rnd = new System.Random(3);
        Color stem = new Color(0.35f, 0.45f, 0.12f), body = new Color(0.86f, 0.76f, 0.22f), ripe = new Color(0.95f, 0.82f, 0.25f), tip = new Color(0.22f, 0.16f, 0.08f);
        Color stalkA = new Color(0.33f, 0.38f, 0.14f), stalkB = new Color(0.42f, 0.34f, 0.18f);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = x / (W - 1f), k = y / (H - 1f), n = ((float)rnd.NextDouble() - 0.5f) * 0.04f;
                Color c;
                if (u < 0.5f)
                {
                    c = Color.Lerp(stem, body, Mathf.SmoothStep(0f, 1f, k / 0.18f));
                    c = Color.Lerp(c, ripe, Mathf.Clamp01((k - 0.3f) * 1.5f) * 0.6f);
                    c *= 0.92f + 0.08f * Mathf.Cos(u * 2f * Mathf.PI * 5f);   // the ridges along a banana
                    if (k > 0.94f) c = Color.Lerp(c, tip, (k - 0.94f) / 0.06f);
                }
                else c = Color.Lerp(stalkA, stalkB, Mathf.PerlinNoise(u * 8f, k * 4f));
                tex.SetPixel(x, y, new Color(c.r + n, c.g + n, c.b + n * 0.5f));
            }
        File.WriteAllBytes(texPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(texPath);
        BushSetup.Color(texPath, false, 128);
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        m.SetTexture("_BaseMap", bc); m.SetTexture("_MainTex", bc);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", 0.45f); m.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Bounds BoundsOf(GameObject g)
    {
        Bounds b = new Bounds(g.transform.position, Vector3.zero);
        bool first = true;
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
        {
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    [MenuItem("Tools/The Last Expedition/World Objects/Place Bamboo And Banana In Open Scene")]
    static void PlaceInScene()
    {
        string[] ids = { "Bamboo/Prefabs/Bamboo_Medium", "Bamboo/Prefabs/Bamboo_Medium", "Bamboo/Prefabs/Bamboo_Young",
                         "Banana/Prefabs/Banana_Plant", "Banana/Prefabs/Banana_Plant" };
        if (AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Vegetation/" + ids[0] + ".prefab") == null) Setup();

        Transform player = Object.FindAnyObjectByType<Cube_Player_Movement>()?.transform;
        Vector3 origin = player != null ? player.position : Vector3.zero;
        Vector3 fwd = player != null ? Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        var parent = new GameObject("Bamboo And Banana");
        Undo.RegisterCreatedObjectUndo(parent, "Place Bamboo And Banana");
        for (int i = 0; i < ids.Length; i++)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Vegetation/" + ids[i] + ".prefab");
            if (prefab == null) continue;
            float side = (i - (ids.Length - 1) * 0.5f) * 4.5f;
            Vector3 pos = origin + fwd * (i % 2 == 0 ? 9f : 12f) + right * side;
            pos.y = GroundY(pos, origin.y - 1f);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.scene);
            go.transform.SetParent(parent.transform, true);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        }
        EditorSceneManager.MarkSceneDirty(parent.scene);
        Selection.activeGameObject = parent;
        Debug.Log("BambooBananaSetup: placed bamboo and banana plants 9-12 m in front of the player (save the scene).");
    }

    /// <summary>The lowest solid surface under this point (the ground, not a bush or tree on it).</summary>
    static float GroundY(Vector3 p, float fallback)
    {
        RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * 50f, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore);
        float y = float.MaxValue;
        foreach (RaycastHit h in hits) if (h.collider.GetComponentInParent<Cube_Player_Movement>() == null) y = Mathf.Min(y, h.point.y);
        return y < float.MaxValue ? y : fallback;
    }
}
