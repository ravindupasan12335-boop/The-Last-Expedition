using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Building > Setup Beds
/// Builds the two leaf beds (crafting menu B > Shelter), like the shelters (run Setup Shelters once first: it makes
/// the wood / rope / leaf / bamboo materials used here):
///
///   Palm Leaf Bed    low stick frame on the ground, woven palm fronds     6 sticks + 6 palm leaves
///   Banana Leaf Bed  raised frame on four legs, layered banana leaves     9 sticks + 6 banana leaves
///
/// Place the blueprint, fill each see-through stick (Stick or Bamboo: bamboo sticks make a bamboo frame) and each
/// leaf with F. The finished bed (ShelterObject, no roof): F opens Sleep / Save / Load / Repair (with its leaf).
/// When it wears out the leaves are gone and the frame is left: fill the leaves again.
///
/// The meshes are made here (no model files): Assets/3d-mesh/Beds/Generated. Prefabs: Assets/PREFABS/Building/Beds,
/// finished beds in Resources/Building/Shelters (needed to load saves), recipes in Resources/Building/Recipes.
/// The recipe icons are pencil sketches of the paintings in Assets/UI/Inventory/Sprites/Icons/Art (Bed_Palm / Bed_Banana).
/// Change the amounts in the table below (or on the recipes) and run it again.
/// </summary>
[InitializeOnLoad]
public static class BedSetup
{
    // First time Unity loads this script (no bed recipes yet): build them once by itself, so they show in the crafting book.
    static BedSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            foreach (Kind k in Kinds)
                if (!File.Exists($"{RecipeDir}/{k.id}.asset")) { Debug.Log("BedSetup: bed recipes missing, building them now."); Setup(); return; }
        };
    }

    class Kind
    {
        public string id, name, leafItem, art, description; public bool raised; public float days;
    }

    static readonly Kind[] Kinds =
    {
        new Kind { id = "Bed_Palm", name = "Palm Leaf Bed", leafItem = "Palm Leaf", art = "Bed_Palm", raised = false, days = 5f,
                   description = "A low stick frame filled with woven palm fronds. Sleep and save here. Needs 6 sticks or bamboo, 6 palm leaves and 1 rope (used when you place it). Repaired with palm leaves." },
        new Kind { id = "Bed_Banana", name = "Banana Leaf Bed", leafItem = "Banana Leaf", art = "Bed_Banana", raised = true, days = 8f,
                   description = "A raised bed on four legs, padded with wide banana leaves. Keeps you off the wet ground: sleep and save here. Needs 9 sticks or bamboo, 6 banana leaves and 2 ropes (used when you place it). Repaired with banana leaves." },
    };

    const string PoleItems = "Stick / Bamboo";
    const string ShelterMats = "Assets/3d-mesh/Shelters/Materials";
    const string GenDir = "Assets/3d-mesh/Beds/Generated";
    const string PrefabDir = "Assets/PREFABS/Building/Beds";
    const string FinalDir = "Assets/Resources/Building/Shelters";
    const string RecipeDir = "Assets/Resources/Building/Recipes";
    const string ArtDir = "Assets/UI/Inventory/Sprites/Icons/Art";
    const string SketchDir = "Assets/UI/Inventory/Sprites/Icons/Sketches/Buildings";

    [MenuItem("Tools/The Last Expedition/Building/Setup Beds")]
    public static void Setup()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("BedSetup: stop Play mode first."); return; }
        Material wood = Mat("Shelter_Wood"), rope = Mat("Shelter_Rope"), bamboo = Mat("Shelter_Bamboo");
        Material palm = Mat("Shelter_Leaf"), banana = Mat("Shelter_BananaLeaf");
        if (wood == null || rope == null || palm == null || banana == null)
        {
            Debug.LogError("BedSetup: run Tools > The Last Expedition > Building > Setup Shelters first (it makes the wood / rope / leaf materials).");
            return;
        }
        foreach (string d in new[] { GenDir, PrefabDir, FinalDir, RecipeDir, SketchDir }) ShelterSetup.Folder(d);
        var log = new List<string>();
        foreach (Kind k in Kinds) log.Add(Build(k, wood, rope, bamboo, k.raised ? banana : palm));
        AssetDatabase.SaveAssets();
        foreach (Kind k in Kinds) AssetDatabase.ImportAsset($"{GenDir}/{k.id}_Meshes.asset", ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(PrefabDir, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ImportRecursive);
        AssetDatabase.SaveAssets();
        Debug.Log("BedSetup: done\n" + string.Join("\n", log));
    }

    static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{ShelterMats}/{name}.mat");

    // ------------------------------------------------------------------ one bed

    /// One fillable stick of the frame: the wood, and the rope lashings tied around it.
    class Stick { public string name; public List<CombineInstance> wood = new List<CombineInstance>(), rope = new List<CombineInstance>(); }

    static string Build(Kind k, Material wood, Material rope, Material bamboo, Material leafMat)
    {
        var rnd = new System.Random(k.raised ? 31 : 17);
        List<Stick> sticks = k.raised ? RaisedFrame(rnd) : LowFrame(rnd);
        List<List<CombineInstance>> leafGroups = k.raised ? BananaLeaves() : PalmLeaves();

        var meshes = new List<Mesh>();
        Mesh frame = Combine($"{k.id}_Frame", sticks.SelectMany(s => s.wood).ToList(), sticks.SelectMany(s => s.rope).ToList());
        meshes.Add(frame);
        var stickMeshes = new List<Mesh>();
        foreach (Stick s in sticks) { Mesh m = Combine($"{k.id}_{s.name}", s.wood, s.rope); stickMeshes.Add(m); meshes.Add(m); }
        var leafMeshes = new List<Mesh>();
        for (int i = 0; i < leafGroups.Count; i++) { Mesh m = Combine($"{k.id}_Leaves_{i + 1}", leafGroups[i], null); leafMeshes.Add(m); meshes.Add(m); }
        Mesh leaves = Combine($"{k.id}_Leaves", leafGroups.SelectMany(g => g).ToList(), null);
        meshes.Add(leaves);
        ShelterSetup.SaveMeshes($"{GenDir}/{k.id}_Meshes.asset", meshes);

        Material[] frameMats = { wood, rope };
        Material[] bambooMats = { bamboo != null ? bamboo : wood, rope };
        Material outline = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Building/M_GhostOutline.mat") ?? BuildMaterials.Ghost;

        // Finished bed. Its "broken" prefab (the frame with empty leaf pieces) is made right after and set on it.
        string finalPath = $"{FinalDir}/{k.id}.prefab";
        var fin = new GameObject(k.id);
        ShelterSetup.Part(fin, "Frame", frame, frameMats, true);
        ShelterSetup.Part(fin, "Leaves", leaves, new[] { leafMat }, true);
        var so = fin.AddComponent<ShelterObject>();
        so.shelterName = k.name; so.saveId = k.id;
        so.keepsRainOff = false; so.canSleep = true; so.canSave = true;
        so.durabilityDays = k.days; so.rainWearMultiplier = 2f;
        so.repairItem = k.leafItem;
        so.coverCenter = new Vector3(0f, 0.4f, 0f); so.coverHalfSize = new Vector3(0.5f, 0.4f, 1.1f);
        GameObject finished = ShelterSetup.Save(fin, finalPath);

        // Worn out: the frame stays, the leaves are blueprint pieces again
        var worn = new GameObject(k.id + "_Worn");
        var wb = worn.AddComponent<GhostBuilding>(); wb.finalPrefab = finished;
        ShelterSetup.Part(worn, "Frame", frame, frameMats, true);
        int n = 0;
        foreach (Mesh lm in leafMeshes) ShelterSetup.Slot(worn, $"Leaf {++n}", lm, k.leafItem, new[] { leafMat });
        GameObject wornPrefab = ShelterSetup.Save(worn, $"{PrefabDir}/{k.id}_Worn.prefab");

        var finEdit = PrefabUtility.LoadPrefabContents(finalPath);
        try { finEdit.GetComponent<ShelterObject>().brokenPrefab = wornPrefab; PrefabUtility.SaveAsPrefabAsset(finEdit, finalPath); }
        finally { PrefabUtility.UnloadPrefabContents(finEdit); }

        // Blueprint: faint outline, then every stick (frame first, bottom up) and every leaf to fill with F
        var ghost = new GameObject(k.id + "_Ghost");
        var gb = ghost.AddComponent<GhostBuilding>(); gb.finalPrefab = finished;
        ShelterSetup.Part(ghost, "Outline Frame", frame, new[] { outline, outline }, false);
        for (int i = 0; i < sticks.Count; i++)
            ShelterSetup.Slot(ghost, sticks[i].name, stickMeshes[i], PoleItems, frameMats, "Frame", "Bamboo", bambooMats);
        n = 0;
        foreach (Mesh lm in leafMeshes) ShelterSetup.Slot(ghost, $"Leaf {++n}", lm, k.leafItem, new[] { leafMat });
        GameObject ghostPrefab = ShelterSetup.Save(ghost, $"{PrefabDir}/{k.id}_Ghost.prefab");

        // Preview while placing
        var prev = new GameObject(k.id + "_Preview");
        ShelterSetup.Part(prev, "Frame", frame, frameMats, false);
        ShelterSetup.Part(prev, "Leaves", leaves, new[] { leafMat }, false);
        GameObject previewPrefab = ShelterSetup.Save(prev, $"{PrefabDir}/{k.id}_Preview.prefab");

        // Recipe
        string rp = $"{RecipeDir}/{k.id}.asset";
        var r = AssetDatabase.LoadAssetAtPath<BuildRecipe>(rp);
        if (r == null) { r = ScriptableObject.CreateInstance<BuildRecipe>(); AssetDatabase.CreateAsset(r, rp); }
        r.kind = BuildRecipe.Kind.Structure; r.category = "Shelter";
        r.recipeName = k.name; r.description = k.description;
        r.previewPrefab = previewPrefab; r.ghostPrefab = ghostPrefab; r.finalPrefab = finished;
        r.snapType = SnapType.None; r.maxSlope = 20f; r.maxPlaceDistance = 6f;
        Bounds b = frame.bounds;
        r.clearanceHalfSize = new Vector3(b.extents.x * 0.85f, 0.3f, b.extents.z * 0.85f);
        r.requirements = new[]
        {
            new BuildRecipe.Requirement { itemName = PoleItems, amount = sticks.Count },
            new BuildRecipe.Requirement { itemName = k.leafItem, amount = leafMeshes.Count },
            BuildRecipe.RopeNeed(k.id),
        };
        Texture2D icon = ArtSketch(k);
        if (icon != null) r.icon = icon;
        EditorUtility.SetDirty(r);
        return $"{k.name}: {b.size.x:0.00} x {b.size.y:0.00} x {b.size.z:0.00} m, {sticks.Count} sticks, {leafMeshes.Count} leaves, icon {(icon != null ? icon.name : "missing (" + ArtDir + "/" + k.art + ".jpg)")}";
    }

    // ------------------------------------------------------------------ frames (metres; length along Z, width along X)

    /// Palm bed: two side poles on the ground, doubled cross bars on top at each end, lashed at every crossing.
    static List<Stick> LowFrame(System.Random rnd)
    {
        const float hx = 0.45f, hz = 1.1f, rs = 0.035f, rb = 0.03f;
        float barY = rs * 2f + rb;
        var list = new List<Stick>();
        foreach (int sx in new[] { -1, 1 })
        {
            var s = new Stick { name = sx < 0 ? "Side Pole L" : "Side Pole R" };
            s.wood.Add(Pole(new Vector3(sx * hx, rs, -hz), new Vector3(sx * hx, rs, hz), rs, rnd));
            list.Add(s);
        }
        foreach (float z in new[] { -0.98f, -1.05f, 0.98f, 1.05f })
        {
            var s = new Stick { name = $"Cross Bar {list.Count - 1}" };
            s.wood.Add(Pole(new Vector3(-0.6f, barY, z), new Vector3(0.6f, barY, z), rb, rnd));
            if (Mathf.Abs(z) < 1f)   // the inner bar of each pair carries the corner lashings (wrapped round both bars)
                foreach (int sx in new[] { -1, 1 })
                    Lashing(s.rope, new Vector3(sx * hx, (rs + barY) * 0.5f + 0.01f, z * 1.035f), Vector3.forward, 0.085f, rnd);
            list.Add(s);
        }
        return list;
    }

    /// Banana bed: four posts, two side rails, two end bars resting on the rails, three slats under the leaves.
    static List<Stick> RaisedFrame(System.Random rnd)
    {
        const float hx = 0.45f, legX = 0.51f, legZ = 0.95f, railY = 0.30f, rl = 0.035f, rr = 0.03f;
        float barY = railY + rr * 2f, barZ = legZ + 0.065f;
        var list = new List<Stick>();
        foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
            {
                var s = new Stick { name = $"Leg {list.Count + 1}" };
                s.wood.Add(Pole(new Vector3(sx * legX, 0f, sz * legZ), new Vector3(sx * legX, 0.46f, sz * legZ), rl, rnd, 0.3f));
                Lashing(s.rope, new Vector3(sx * (legX - 0.03f), railY, sz * legZ), Vector3.up, 0.07f, rnd);   // post to rail
                list.Add(s);
            }
        foreach (int sx in new[] { -1, 1 })
        {
            var s = new Stick { name = sx < 0 ? "Side Rail L" : "Side Rail R" };
            s.wood.Add(Pole(new Vector3(sx * hx, railY, -1.1f), new Vector3(sx * hx, railY, 1.1f), rr, rnd));
            list.Add(s);
        }
        foreach (int sz in new[] { -1, 1 })
        {
            var s = new Stick { name = sz < 0 ? "End Bar Back" : "End Bar Front" };
            s.wood.Add(Pole(new Vector3(-0.64f, barY, sz * barZ), new Vector3(0.64f, barY, sz * barZ), rr, rnd));
            foreach (int sx in new[] { -1, 1 })
                Lashing(s.rope, new Vector3(sx * hx, railY + rr, sz * barZ), Vector3.right, 0.07f, rnd);   // bar to rail
            list.Add(s);
        }
        var slats = new Stick { name = "Slats" };
        foreach (float z in new[] { -0.5f, 0f, 0.5f })
            slats.wood.Add(Pole(new Vector3(-0.52f, railY + rr + 0.02f, z), new Vector3(0.52f, railY + rr + 0.02f, z), 0.02f, rnd));
        list.Add(slats);
        return list;
    }

    // ------------------------------------------------------------------ leaves (each inner list = one leaf piece to fill)

    static List<List<CombineInstance>> PalmLeaves()
    {
        Mesh frond = ShelterSetup.PalmFrondMesh();
        const float y = 0.075f, flat = 0.35f;
        CombineInstance F(float x, float layer, float z, float yaw, float s = 1f) => new CombineInstance
        {
            mesh = frond,
            transform = Matrix4x4.TRS(new Vector3(x, y + layer * 0.025f + 0.04f, z), Quaternion.Euler(0f, yaw, 0f), new Vector3(s, flat, s)),
        };
        return new List<List<CombineInstance>>
        {
            new List<CombineInstance> { F(-0.22f, 0, -0.5f, 180f), F(-0.22f, 0, 0.5f, 0f) },          // lengthwise, left
            new List<CombineInstance> { F(0.22f, 0, -0.5f, 180f), F(0.22f, 0, 0.5f, 0f) },            // lengthwise, right
            new List<CombineInstance> { F(0f, 1, -0.75f, 90f, 0.85f), F(0f, 1, -0.25f, -90f, 0.85f) }, // woven across, back half
            new List<CombineInstance> { F(0f, 1, 0.25f, 90f, 0.85f), F(0f, 1, 0.75f, -90f, 0.85f) },   // woven across, front half
            new List<CombineInstance> { F(-0.08f, 2, -0.45f, 195f), F(0.08f, 2, 0.45f, 15f) },         // top layer
            new List<CombineInstance> { F(0.1f, 3, -0.1f, 145f, 0.9f), F(-0.1f, 3, 0.1f, -35f, 0.9f) },
        };
    }

    static List<List<CombineInstance>> BananaLeaves()
    {
        Mesh leaf = ShelterSetup.BananaLeafMesh();
        const float y = 0.37f, flat = 0.4f;
        CombineInstance B(float x, float layer, float z, float yaw) => new CombineInstance
        {
            mesh = leaf,
            transform = Matrix4x4.TRS(new Vector3(x, y + layer * 0.02f + 0.03f, z), Quaternion.Euler(0f, yaw, 0f), new Vector3(1f, flat, 1f)),
        };
        // tips point outwards, so they hang over the ends like the picture
        return new List<List<CombineInstance>>
        {
            new List<CombineInstance> { B(-0.22f, 0, -0.45f, 180f) },
            new List<CombineInstance> { B(0.22f, 0, -0.45f, 182f) },
            new List<CombineInstance> { B(-0.22f, 1, 0.45f, -2f) },
            new List<CombineInstance> { B(0.22f, 1, 0.45f, 0f) },
            new List<CombineInstance> { B(-0.12f, 2, 0.05f, 6f) },
            new List<CombineInstance> { B(0.14f, 3, -0.05f, 184f) },
        };
    }

    // ------------------------------------------------------------------ mesh pieces

    /// A slightly crooked, tapered branch from a to b with cut ends.
    static CombineInstance Pole(Vector3 a, Vector3 b, float radius, System.Random rnd, float taper = 0.15f)
    {
        const int sides = 8, segs = 6;
        Vector3 dir = (b - a).normalized;
        Vector3 up = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 right = Vector3.Cross(dir, up);
        float len = (b - a).magnitude;
        float bendU = ((float)rnd.NextDouble() - 0.5f) * 0.03f * len, bendR = ((float)rnd.NextDouble() - 0.5f) * 0.03f * len;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        Vector3 Centre(float t) => Vector3.Lerp(a, b, t) + (up * bendU + right * bendR) * Mathf.Sin(Mathf.PI * t);
        float R(float t) => radius * (1f - taper * t) * (1f + 0.06f * Mathf.Sin(t * 23f));
        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            for (int j = 0; j <= sides; j++)
            {
                float ang = j / (float)sides * Mathf.PI * 2f;
                v.Add(Centre(t) + (up * Mathf.Cos(ang) + right * Mathf.Sin(ang)) * R(t));
                uv.Add(new Vector2(j / (float)sides, t * len * 2f));
            }
        }
        int row = sides + 1;
        for (int i = 0; i < segs; i++)
            for (int j = 0; j < sides; j++)
            {
                int p = i * row + j;
                tri.AddRange(new[] { p, p + row, p + 1, p + 1, p + row, p + row + 1 });
            }
        // cut ends
        foreach (float t in new[] { 0f, 1f })
        {
            int c = v.Count; v.Add(Centre(t)); uv.Add(new Vector2(0.5f, 0.5f));
            for (int j = 0; j <= sides; j++)
            {
                float ang = j / (float)sides * Mathf.PI * 2f;
                v.Add(Centre(t) + (up * Mathf.Cos(ang) + right * Mathf.Sin(ang)) * R(t));
                uv.Add(new Vector2(0.5f + Mathf.Cos(ang) * 0.1f, 0.5f + Mathf.Sin(ang) * 0.1f));
            }
            for (int j = 0; j < sides; j++)
                if (t == 0f) tri.AddRange(new[] { c, c + 1 + j, c + 2 + j }); else tri.AddRange(new[] { c, c + 2 + j, c + 1 + j });
        }
        return new CombineInstance { mesh = Build("pole", v, uv, tri), transform = Matrix4x4.identity };
    }

    /// A few turns of rope wrapped around a joint: rings round 'axis', side by side along it.
    static void Lashing(List<CombineInstance> into, Vector3 centre, Vector3 axis, float ringRadius, System.Random rnd)
    {
        for (int i = 0; i < 4; i++)
        {
            float off = (i - 1.5f) * 0.017f;
            Quaternion tilt = Quaternion.AngleAxis(((float)rnd.NextDouble() - 0.5f) * 14f, Vector3.Cross(axis, Vector3.up).sqrMagnitude > 0.01f ? Vector3.Cross(axis, Vector3.up) : Vector3.right);
            into.Add(new CombineInstance
            {
                mesh = Ring(ringRadius * (0.92f + 0.12f * (float)rnd.NextDouble()), 0.008f),
                transform = Matrix4x4.TRS(centre + axis.normalized * off, tilt * Quaternion.FromToRotation(Vector3.up, axis), Vector3.one),
            });
        }
    }

    /// A torus round the Y axis.
    static Mesh Ring(float R, float r)
    {
        const int around = 14, tube = 5;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        for (int i = 0; i <= around; i++)
        {
            float a = i / (float)around * Mathf.PI * 2f;
            Vector3 c = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            for (int j = 0; j <= tube; j++)
            {
                float b = j / (float)tube * Mathf.PI * 2f;
                v.Add(c * (R + r * Mathf.Cos(b)) + Vector3.up * r * Mathf.Sin(b));
                uv.Add(new Vector2(i / (float)around * 4f, j / (float)tube));
            }
        }
        int row = tube + 1;
        for (int i = 0; i < around; i++)
            for (int j = 0; j < tube; j++)
            {
                int p = i * row + j;
                tri.AddRange(new[] { p, p + 1, p + row, p + 1, p + row + 1, p + row });
            }
        return Build("ring", v, uv, tri);
    }

    static Mesh Build(string name, List<Vector3> v, List<Vector2> uv, List<int> tri)
    {
        var m = new Mesh { name = name };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        return m;
    }

    /// Submesh 0 = wood (or leaves), submesh 1 = rope (only when there is rope... except frames, which always get both
    /// so every frame piece uses the same two materials).
    static Mesh Combine(string name, List<CombineInstance> main, List<CombineInstance> rope)
    {
        Mesh Merge(List<CombineInstance> ci)
        {
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.CombineMeshes(ci.ToArray(), true, true);
            return m;
        }
        var outM = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        if (rope == null) { outM.CombineMeshes(main.ToArray(), true, true); outM.RecalculateBounds(); return outM; }
        Mesh w = Merge(main), r = rope.Count > 0 ? Merge(rope) : null;
        var parts = new List<CombineInstance> { new CombineInstance { mesh = w, transform = Matrix4x4.identity } };
        if (r != null) parts.Add(new CombineInstance { mesh = r, transform = Matrix4x4.identity });
        outM.CombineMeshes(parts.ToArray(), false, true);
        if (outM.subMeshCount < 2) outM.subMeshCount = 2;   // a stick with no lashing still has an (empty) rope slot
        outM.RecalculateBounds();
        Object.DestroyImmediate(w); if (r != null) Object.DestroyImmediate(r);
        return outM;
    }

    // ------------------------------------------------------------------ icon

    /// Pencil sketch of the painting (same look as the item sketches in the crafting book).
    static Texture2D ArtSketch(Kind k)
    {
        string src = $"{ArtDir}/{k.art}.jpg";
        if (!File.Exists(src)) src = $"{ArtDir}/{k.art}.png";
        if (!File.Exists(src)) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        t.LoadImage(File.ReadAllBytes(src));
        Color[] px = ItemIconsSetup.Shrink(t, 256);
        Object.DestroyImmediate(t);
        // "_Art_Sketch": Make Building Sketches leaves these alone (it would replace them with a render of the model)
        string path = $"{SketchDir}/{k.id}_Art_Sketch.png";
        ItemIconsSetup.WritePng(path, ItemIconsSetup.Sketch(px));
        AssetDatabase.ImportAsset(path);
        ItemIconsSetup.MakeSprite(path);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
