using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Building > Setup Shelters
/// Builds the three Green Hell style shelters from the frame models in Assets/3d-mesh/Shelters (Shelter_Frame_7/8/9.fbx):
///
///   Rain Shelter     (frame 7)  6 poles + 4 leaves    keeps the rain off                       medium durability
///   Lean-to Shelter  (frame 8) 10 poles + 6 leaves    keeps the rain off, sleep, save           low durability
///   A-Frame Shelter  (frame 9) 16 poles + 12 leaves   keeps the rain off, sleep, save           high durability
///
/// Building one (crafting menu B > Shelter), two recipes:
///   1. "<Shelter> Frame": place the blueprint, fill every see-through pole with Wood or Bamboo (F).
///      Bamboo poles look like bamboo, and if most of them are bamboo the whole frame is bamboo.
///      The bare frame is left standing (no roof yet: it doesn't keep the rain off).
///   2. "Palm Leaf Roof" or "Banana Leaf Roof": aim at the built frame, left click, and fill every see-through
///      leaf with that leaf (F). Then the frame + roof become the finished shelter.
///   3. The finished shelter (ShelterObject): F opens Sleep / Save / Load / Repair (with the roof's leaf).
///      When it falls apart the bare frame is left: put a new roof on it.
///
/// Made: meshes in Assets/3d-mesh/Shelters/Generated, prefabs in Assets/PREFABS/Building/Shelters,
/// finished shelters in Resources/Building/Shelters (needed to load saves), recipes in Resources/Building/Recipes.
/// Change the amounts / durability in the table below (or on the recipes / prefabs) and run it again.
/// </summary>
public static class ShelterSetup
{
    class Tier
    {
        public int model; public string id, name, description;
        public int sticks, leaves; public bool sleep, save; public float days, rainWear;
    }

    static readonly Tier[] Tiers =
    {
        new Tier { model = 7, id = "Shelter_Rain", name = "Rain Shelter", sticks = 6, leaves = 4, sleep = false, save = false, days = 3f, rainWear = 2f,
                   description = "A simple roof on four poles: keeps the rain off. Step 1: build the frame from 6 wood or bamboo and 1 rope (used when you place it). Step 2: cover it with a Palm Leaf Roof or a Banana Leaf Roof (4 leaves)." },
        new Tier { model = 8, id = "Shelter_LeanTo", name = "Lean-to Shelter", sticks = 10, leaves = 6, sleep = true, save = true, days = 1.5f, rainWear = 2.5f,
                   description = "A quick lean-to: keeps the rain off, sleep and save here, wears out fast. Step 1: build the frame from 10 wood or bamboo and 2 ropes (used when you place it). Step 2: cover it with a Palm Leaf Roof or a Banana Leaf Roof (6 leaves)." },
        new Tier { model = 9, id = "Shelter_AFrame", name = "A-Frame Shelter", sticks = 16, leaves = 12, sleep = true, save = true, days = 10f, rainWear = 1.5f,
                   description = "A strong A-frame hut: keeps the rain off, sleep and save here, lasts a long time. Step 1: build the frame from 16 wood or bamboo and 3 ropes (used when you place it). Step 2: cover it with a Palm Leaf Roof or a Banana Leaf Roof (12 leaves)." },
    };

    const float Scale = 0.6f;            // the pack's viking tents are huge: this makes them survival-hut sized
    const float LeafLength = 1.1f;       // metres, one palm leaf on the roof
    const string ModelDir = "Assets/3d-mesh/Shelters";
    const string GenDir = ModelDir + "/Generated";
    const string PrefabDir = "Assets/PREFABS/Building/Shelters";
    const string FinalDir = "Assets/Resources/Building/Shelters";
    const string RecipeDir = "Assets/Resources/Building/Recipes";
    const string LeafPrefab = "Assets/PREFABS/Palm_Leaf.prefab";
    // What fills the frame and the roof (" / " = any of them). Bamboo and Banana Leaf get their own look.
    const string PoleItems = "Wood / Bamboo";
    const string BambooTex = "Assets/Vegetation/Bamboo/Textures/Bamboo_Culm";

    [MenuItem("Tools/The Last Expedition/Building/Setup Shelters")]
    public static void Setup()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("ShelterSetup: stop Play mode first."); return; }
        foreach (string d in new[] { GenDir, ModelDir + "/Materials", PrefabDir, FinalDir, RecipeDir }) Folder(d);
        Material wood = MakeMaterial("Shelter_Wood"), rope = MakeMaterial("Shelter_Rope");
        bamboo = MakeBambooMaterial();
        GetLeaf(out Mesh leafMesh, out Material leafMat, out Matrix4x4 leafBase);
        bananaLeaf = MakeLeafMaterial(true);
        MakeRoofKinds(leafMat, bananaLeaf);
        roofKinds[0].leaf = leafMesh;
        roofKinds[1].leaf = BananaLeafMesh(); roofKinds[1].wide = 1.5f;
        var log = new List<string>();
        foreach (Tier t in Tiers) log.Add(Build(t, wood, rope, leafMesh, leafMat, leafBase));
        FinishRoofRecipes();
        // Re-read the regenerated mesh files: otherwise Unity can keep a stale copy that is missing the main
        // (frame) mesh, and the frame / preview prefabs then show nothing.
        AssetDatabase.SaveAssets();
        foreach (Tier t in Tiers) AssetDatabase.ImportAsset($"{GenDir}/{t.id}_Meshes.asset", ImportAssetOptions.ForceUpdate);
        foreach (string d in new[] { PrefabDir, FinalDir }) AssetDatabase.ImportAsset(d, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ImportRecursive);
        AssetDatabase.SaveAssets();
        Debug.Log("ShelterSetup: done\n" + string.Join("\n", log));
    }

    static Material bamboo, bananaLeaf;

    // ------------------------------------------------------------------ one shelter

    static string Build(Tier t, Material wood, Material rope, Mesh leafMesh, Material leafMat, Matrix4x4 leafBase)
    {
        string fbx = $"{ModelDir}/Shelter_Frame_{t.model}.fbx";
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        if (model == null) return $"{t.name}: missing {fbx}";

        // Every piece of the frame, in shelter space (scaled, centred, standing on y = 0).
        var parts = new List<(Mesh mesh, int sub, bool isRope, Matrix4x4 m)>();
        foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mf.sharedMesh == null || mr == null) continue;
            Matrix4x4 m = Matrix4x4.Scale(Vector3.one * Scale) * model.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
            {
                Material src = s < mr.sharedMaterials.Length ? mr.sharedMaterials[s] : null;
                parts.Add((mf.sharedMesh, s, src != null && src.name.ToLower().Contains("rope"), m));
            }
        }
        Bounds all = new Bounds(); bool first = true;
        foreach (var p in parts) foreach (Vector3 c in Corners(p.mesh.bounds)) { Vector3 w = p.m.MultiplyPoint3x4(c); if (first) { all = new Bounds(w, Vector3.zero); first = false; } else all.Encapsulate(w); }
        Matrix4x4 centre = Matrix4x4.Translate(new Vector3(-all.center.x, -all.min.y, -all.center.z));
        for (int i = 0; i < parts.Count; i++) parts[i] = (parts[i].mesh, parts[i].sub, parts[i].isRope, centre * parts[i].m);
        Vector3 size = all.size;

        // Pieces (one mesh object of the model = one piece), grouped into "sticks" blueprint slots by place.
        var pieces = parts.GroupBy(p => p.mesh).Select(g => g.ToList()).ToList();
        Vector3 PieceCentre(List<(Mesh mesh, int sub, bool isRope, Matrix4x4 m)> pc) => pc[0].m.MultiplyPoint3x4(pc[0].mesh.bounds.center);
        int[] group = KMeans(pieces.Select(PieceCentre).ToList(), Mathf.Min(t.sticks, pieces.Count));

        var meshes = new List<Mesh>();
        Mesh fullFrame = Combine($"{t.id}_Frame", parts); meshes.Add(fullFrame);
        var stickMeshes = new List<Mesh>();
        for (int g = 0; g < t.sticks; g++)
        {
            var gp = new List<(Mesh mesh, int sub, bool isRope, Matrix4x4 m)>();
            for (int i = 0; i < pieces.Count; i++) if (group[i] == g) gp.AddRange(pieces[i]);
            if (gp.Count == 0) continue;
            Mesh sm = Combine($"{t.id}_Stick_{g + 1}", gp);
            stickMeshes.Add(sm); meshes.Add(sm);
        }
        // Build bottom up: legs first, roof sticks last.
        stickMeshes = stickMeshes.OrderBy(m => m.bounds.center.y).ToList();

        // Roof: where rays from above hit the frame, holes between the sticks filled in.
        Roof roof = ScanRoof(fullFrame, size);
        int[] patch = KMeans(roof.cells.Select(c => c.p).ToList(), Mathf.Min(t.leaves, roof.cells.Count));
        // Each roof kind lays its own leaf shape (palm fronds / wide banana leaves) over the same patches.
        var kindLeaves = new Dictionary<RoofKind, List<Mesh>>();
        var kindRoof = new Dictionary<RoofKind, Mesh>();
        foreach (RoofKind k in roofKinds)
        {
            var list = new List<Mesh>();
            for (int g = 0; g < t.leaves; g++)
            {
                var cells = roof.cells.Where((c, i) => patch[i] == g).ToList();
                if (cells.Count == 0) continue;
                Mesh lm = Leaves($"{t.id}{k.suffix}_Leaves_{g + 1}", cells, roof.step, k.leaf != null ? k.leaf : leafMesh, leafBase, g * 7919 + t.model, k.wide);
                list.Add(lm); meshes.Add(lm);
            }
            kindLeaves[k] = list;
            kindRoof[k] = Merge($"{t.id}{k.suffix}_Roof", list); meshes.Add(kindRoof[k]);
        }
        var leafMeshes = kindLeaves[roofKinds[0]];
        SaveMeshes($"{GenDir}/{t.id}_Meshes.asset", meshes);

        Material[] frameMats = fullFrame.subMeshCount > 1 ? new[] { wood, rope } : new[] { wood };
        Material outlineMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Building/M_GhostOutline.mat") ?? BuildMaterials.Ghost;

        // The bare frame (what the frame blueprint becomes, and what's left when the roof falls apart).
        // Aim a roof recipe at it: its snap point offers the palm / banana roof blueprint made for this shape.
        string framePath = $"{PrefabDir}/{t.id}_Frame.prefab";
        GameObject framePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(framePath);
        if (framePrefab == null) framePrefab = Save(new GameObject(t.id + "_Frame"), framePath);   // placeholder: the shelters point at it

        // Finished shelters, one per roof
        GameObject Finished(RoofKind k)
        {
            var fin = new GameObject(t.id + k.suffix);
            Part(fin, "Frame", fullFrame, frameMats, true);
            Part(fin, "Roof", kindRoof[k], new[] { k.mat }, true);
            var so = fin.AddComponent<ShelterObject>();
            so.shelterName = t.name; so.saveId = t.id + k.suffix; so.keepsRainOff = true; so.canSleep = t.sleep; so.canSave = t.save;
            so.durabilityDays = t.days; so.rainWearMultiplier = t.rainWear; so.repairItem = k.item;
            so.coverCenter = roof.coverCenter; so.coverHalfSize = roof.coverHalf;
            so.brokenPrefab = framePrefab;
            return Save(fin, $"{FinalDir}/{t.id}{k.suffix}.prefab");
        }

        var snapOptions = new List<SnapPoint.Option>();
        foreach (RoofKind k in roofKinds)
        {
            GameObject finished = Finished(k);
            // roof blueprint: just the leaf pieces, each needs this one leaf
            var rg = new GameObject($"{t.id}_{k.id}_Ghost");
            var rgb = rg.AddComponent<GhostBuilding>(); rgb.finalPrefab = finished; rgb.replacesSnapped = true;
            int ln = 0;
            foreach (Mesh lm in kindLeaves[k]) Slot(rg, $"Leaf {++ln}", lm, k.item, new[] { k.mat });
            GameObject roofGhost = Save(rg, $"{PrefabDir}/{t.id}_{k.id}_Ghost.prefab");
            var rpv = new GameObject($"{t.id}_{k.id}_Preview");
            Part(rpv, "Roof", kindRoof[k], new[] { k.mat }, false);
            GameObject roofPreview = Save(rpv, $"{PrefabDir}/{t.id}_{k.id}_Preview.prefab");
            snapOptions.Add(new SnapPoint.Option { recipe = k.recipe, previewPrefab = roofPreview, ghostPrefab = roofGhost });
            if (k.recipe.ghostPrefab == null || t == Tiers[0]) { k.recipe.ghostPrefab = roofGhost; k.recipe.previewPrefab = roofPreview; k.recipe.finalPrefab = finished; }
            k.counts.Add($"{t.name} {kindLeaves[k].Count}");
            k.min = Mathf.Min(k.min, kindLeaves[k].Count);
        }

        var stage = new GameObject(t.id + "_Frame");
        Part(stage, "Frame", fullFrame, frameMats, true);
        var snapGo = new GameObject("Roof Snap") { layer = 2 };   // Ignore Raycast: other aiming looks through it
        snapGo.transform.SetParent(stage.transform, false);
        snapGo.AddComponent<SphereCollider>();
        var snap = snapGo.AddComponent<SnapPoint>();
        // aim target = the whole frame (looking between the poles, or standing inside it, still finds it)
        float aim = Mathf.Max(size.x, size.z) * 0.5f;
        snap.accepts = SnapType.Roof; snap.radius = aim;
        var sc = snapGo.GetComponent<SphereCollider>();
        sc.isTrigger = true; sc.radius = aim; sc.center = Vector3.up * size.y * 0.5f;
        snap.options = snapOptions.ToArray();
        framePrefab = Save(stage, framePath);

        // Blueprint: pole pieces + faint outline of the frame (the roof is its own recipe, afterwards)
        var ghost = new GameObject(t.id + "_Ghost");
        var gb = ghost.AddComponent<GhostBuilding>(); gb.finalPrefab = framePrefab;
        Part(ghost, "Outline Frame", fullFrame, frameMats.Select(_ => outlineMat).ToArray(), false);
        int n = 0;
        foreach (Mesh sm in stickMeshes)
        {
            bool roped = sm.subMeshCount > 1;
            Slot(ghost, $"Pole {++n}", sm, PoleItems, roped ? new[] { wood, rope } : new[] { wood },
                 "Frame", "Bamboo", roped ? new[] { bamboo, rope } : new[] { bamboo });
        }
        GameObject ghostPrefab = Save(ghost, $"{PrefabDir}/{t.id}_Ghost.prefab");

        // Preview while placing: the frame only
        var prev = new GameObject(t.id + "_Preview");
        Part(prev, "Frame", fullFrame, frameMats, false);
        GameObject previewPrefab = Save(prev, $"{PrefabDir}/{t.id}_Preview.prefab");

        // Recipe (keeps your changes to the icon; amounts and text follow the table above)
        string rp = $"{RecipeDir}/{t.id}.asset";
        var r = AssetDatabase.LoadAssetAtPath<BuildRecipe>(rp);
        if (r == null) { r = ScriptableObject.CreateInstance<BuildRecipe>(); AssetDatabase.CreateAsset(r, rp); }
        r.recipeName = t.name + " Frame";
        r.description = t.description;
        r.kind = BuildRecipe.Kind.Structure; r.category = "Shelter";
        r.previewPrefab = previewPrefab; r.ghostPrefab = ghostPrefab; r.finalPrefab = framePrefab;
        r.snapType = SnapType.None; r.maxSlope = 20f; r.maxPlaceDistance = 10f;
        r.clearanceHalfSize = new Vector3(size.x * 0.4f, 0.4f, size.z * 0.4f);
        r.requirements = new[] { new BuildRecipe.Requirement { itemName = PoleItems, amount = stickMeshes.Count }, BuildRecipe.RopeNeed(t.id) };
        EditorUtility.SetDirty(r);
        return $"{t.name}: {size.x:0.0} x {size.y:0.0} x {size.z:0.0} m, {pieces.Count} parts -> {stickMeshes.Count} pole pieces, roof {roof.cells.Count} cells -> {leafMeshes.Count} leaf pieces, cover {roof.coverHalf * 2f}";
    }

    // ------------------------------------------------------------------ roofs (their own recipes, placed on a built frame)

    class RoofKind
    {
        public string id, name, item, suffix; public Material mat; public BuildRecipe recipe;
        public Mesh leaf; public float wide = 1f;   // the leaf shape laid on this roof, and how far apart across the slope
        public List<string> counts = new List<string>(); public int min = int.MaxValue;
    }
    static List<RoofKind> roofKinds;

    static void MakeRoofKinds(Material palm, Material banana)
    {
        roofKinds = new List<RoofKind>
        {
            new RoofKind { id = "PalmRoof", name = "Palm Leaf Roof", item = "Palm Leaf", suffix = "", mat = palm },
            new RoofKind { id = "BananaRoof", name = "Banana Leaf Roof", item = "Banana Leaf", suffix = "_Banana", mat = banana },
        };
        foreach (RoofKind k in roofKinds)
        {
            string rp = $"{RecipeDir}/Shelter_{k.id}.asset";
            k.recipe = AssetDatabase.LoadAssetAtPath<BuildRecipe>(rp);
            if (k.recipe == null) { k.recipe = ScriptableObject.CreateInstance<BuildRecipe>(); AssetDatabase.CreateAsset(k.recipe, rp); }
            k.recipe.ghostPrefab = null;
        }
    }

    static void FinishRoofRecipes()
    {
        foreach (RoofKind k in roofKinds)
        {
            BuildRecipe r = k.recipe;
            r.recipeName = k.name;
            r.kind = BuildRecipe.Kind.Structure; r.category = "Shelter";
            r.description = $"Covers a finished shelter frame with {k.item.ToLower()}s: aim at the frame, left click, then add the leaves (F). " +
                            $"Keeps the rain off. Repaired with {k.item.ToLower()}s. Leaves: {string.Join(", ", k.counts)}. " +
                            $"Needs {BuildRecipe.RopesFor("Shelter_" + k.id)} rope to tie the leaves on (used when you place it).";
            r.snapType = SnapType.Roof; r.maxPlaceDistance = 10f; r.maxSlope = 90f;
            r.requirements = new[] { new BuildRecipe.Requirement { itemName = k.item, amount = k.min == int.MaxValue ? 1 : k.min }, BuildRecipe.RopeNeed("Shelter_" + k.id) };
            EditorUtility.SetDirty(r);
        }
    }

    // ------------------------------------------------------------------ roof scan

    class Roof { public List<(Vector3 p, Vector3 n)> cells = new List<(Vector3, Vector3)>(); public float step; public Vector3 coverCenter, coverHalf; }

    static Roof ScanRoof(Mesh frame, Vector3 size)
    {
        var roof = new Roof { step = 0.12f };
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var go = new GameObject("scan");
            SceneManager_Move(go, scene);
            go.AddComponent<MeshCollider>().sharedMesh = frame;
            PhysicsScene ps = scene.GetPhysicsScene();
            Physics.SyncTransforms();
            Bounds b = frame.bounds;
            int nx = Mathf.CeilToInt(b.size.x / roof.step) + 1, nz = Mathf.CeilToInt(b.size.z / roof.step) + 1;
            var h = new float[nx, nz]; var has = new bool[nx, nz];
            float minRoof = b.size.y * 0.3f;
            for (int i = 0; i < nx; i++)
                for (int k = 0; k < nz; k++)
                {
                    Vector3 o = new Vector3(b.min.x + i * roof.step, b.max.y + 1f, b.min.z + k * roof.step);
                    if (ps.Raycast(o, Vector3.down, out RaycastHit hit, b.size.y + 2f) && hit.point.y > minRoof) { h[i, k] = hit.point.y; has[i, k] = true; }
                }
            // fill the gaps between sticks (up to ~1 m) with the neighbours' height
            for (int it = 0; it < 5; it++)
            {
                var add = new List<(int, int, float)>();
                for (int i = 0; i < nx; i++)
                    for (int k = 0; k < nz; k++)
                    {
                        if (has[i, k]) continue;
                        float sum = 0f; int c = 0;
                        for (int di = -1; di <= 1; di++) for (int dk = -1; dk <= 1; dk++)
                            {
                                int a = i + di, e = k + dk;
                                if (a < 0 || e < 0 || a >= nx || e >= nz || !has[a, e]) continue;
                                sum += h[a, e]; c++;
                            }
                        if (c >= 3) add.Add((i, k, sum / c));
                    }
                foreach (var (i, k, v) in add) { h[i, k] = v; has[i, k] = true; }
            }
            // drop lonely cells (tops of legs): need most neighbours filled
            var keep = new bool[nx, nz];
            for (int i = 0; i < nx; i++)
                for (int k = 0; k < nz; k++)
                {
                    if (!has[i, k]) continue;
                    int c = 0;
                    for (int di = -2; di <= 2; di++) for (int dk = -2; dk <= 2; dk++)
                        {
                            int a = i + di, e = k + dk;
                            if (a >= 0 && e >= 0 && a < nx && e < nz && has[a, e]) c++;
                        }
                    keep[i, k] = c >= 15;
                }
            Bounds cover = new Bounds(); bool any = false;
            for (int i = 0; i < nx; i++)
                for (int k = 0; k < nz; k++)
                {
                    if (!keep[i, k]) continue;
                    float hx = (H(h, has, i + 1, k) - H(h, has, i - 1, k)) / (2f * roof.step);
                    float hz = (H(h, has, i, k + 1) - H(h, has, i, k - 1)) / (2f * roof.step);
                    if (float.IsNaN(hx)) hx = 0f; if (float.IsNaN(hz)) hz = 0f;
                    Vector3 p = new Vector3(b.min.x + i * roof.step, h[i, k], b.min.z + k * roof.step);
                    Vector3 n = new Vector3(-hx, 1f, -hz).normalized;
                    if (n.y < 0.2f) continue;
                    roof.cells.Add((p, n));
                    if (p.y > 1.3f)
                    {
                        Vector3 floor = new Vector3(p.x, 0f, p.z);
                        if (!any) { cover = new Bounds(floor, Vector3.zero); any = true; } else cover.Encapsulate(floor);
                        cover.Encapsulate(new Vector3(p.x, Mathf.Min(p.y, 2.2f), p.z));
                    }
                }
            if (any)
            {
                Vector3 e = cover.extents; e.x *= 0.9f; e.z *= 0.9f;
                roof.coverCenter = cover.center; roof.coverHalf = e;
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
        return roof;
    }

    static float H(float[,] h, bool[,] has, int i, int k)
    {
        i = Mathf.Clamp(i, 0, h.GetLength(0) - 1); k = Mathf.Clamp(k, 0, h.GetLength(1) - 1);
        return has[i, k] ? h[i, k] : float.NaN;
    }

    static void SceneManager_Move(GameObject go, UnityEngine.SceneManagement.Scene s) => UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, s);

    // ------------------------------------------------------------------ leaves

    /// Palm leaves laid in rows over the roof cells of one patch, pointing down the slope, overlapping like thatch.
    static Mesh Leaves(string name, List<(Vector3 p, Vector3 n)> cells, float step, Mesh leaf, Matrix4x4 leafBase, int seed, float wide = 1f)
    {
        var rnd = new System.Random(seed);
        float spacingAlong = LeafLength * 0.34f, spacingAcross = LeafLength * 0.2f * wide;
        bool smooth = wide > 1f;   // banana roof: leaves laid neatly in line, no messy jitter
        var used = new List<Vector3>();
        var ci = new List<CombineInstance>();
        foreach (var c in cells.OrderBy(_ => rnd.Next()))
        {
            Vector3 n = c.n;
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, n);
            Vector3 fwd = down.sqrMagnitude > 0.02f ? down.normalized : Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f) * Vector3.forward;
            Vector3 right = Vector3.Cross(n, fwd);
            bool tooClose = false;
            foreach (Vector3 u in used)
            {
                Vector3 d = c.p - u;
                if (Mathf.Abs(Vector3.Dot(d, fwd)) < spacingAlong && Mathf.Abs(Vector3.Dot(d, right)) < spacingAcross) { tooClose = true; break; }
            }
            if (tooClose) continue;
            used.Add(c.p);
            float yaw = ((float)rnd.NextDouble() - 0.5f) * (smooth ? 6f : 24f);
            Quaternion rot = Quaternion.AngleAxis(yaw, n) * Quaternion.LookRotation(fwd, n);
            float s = smooth ? 1f + (float)rnd.NextDouble() * 0.06f : 0.9f + (float)rnd.NextDouble() * 0.25f;
            // leaf base sits up-slope, the tip hangs down: shift so the leaf centre is on the cell
            Vector3 pos = c.p + n * (0.04f + (float)rnd.NextDouble() * (smooth ? 0.015f : 0.04f));
            ci.Add(new CombineInstance { mesh = leaf, subMeshIndex = 0, transform = Matrix4x4.TRS(pos, rot, Vector3.one * s) * leafBase });
        }
        var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.CombineMeshes(ci.ToArray(), true, true);
        m.RecalculateBounds();
        return m;
    }

    /// A light, low-poly palm frond made here (about 120 triangles): a drooping midrib with leaflets on both sides.
    /// Length runs along +Z, flat side up, centred, LeafLength long. (The Palm_Leaf pickup model is ~90k triangles:
    /// far too heavy to repeat a hundred times on a roof.)
    static void GetLeaf(out Mesh mesh, out Material mat, out Matrix4x4 baseM)
    {
        mesh = PalmFrondMesh();
        baseM = Matrix4x4.identity;
        mat = MakeLeafMaterial(false);
    }

    /// The palm frond mesh alone (BedSetup lays these on the palm bed too).
    internal static Mesh PalmFrondMesh()
    {
        float L = LeafLength;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        Vector3 Spine(float t) => new Vector3(0f, 0.05f * L * t - 0.17f * L * t * t, (t - 0.5f) * L);
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            // both sides, each with its own vertices so the normals light up correctly from above and below
            for (int side = 0; side < 2; side++)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d); uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
                if (side == 0) tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                else tri.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
        }
        // midrib: a thin strip
        const int ribSeg = 8;
        for (int k = 0; k < ribSeg; k++)
        {
            float t0 = k / (float)ribSeg, t1 = (k + 1) / (float)ribSeg, w0 = 0.018f * L * (1f - t0 * 0.7f), w1 = 0.018f * L * (1f - t1 * 0.7f);
            Vector3 p0 = Spine(t0), p1 = Spine(t1);
            Quad(p0 + Vector3.left * w0, p1 + Vector3.left * w1, p1 + Vector3.right * w1, p0 + Vector3.right * w0,
                 new Vector2(0f, t0), new Vector2(0f, t1), new Vector2(0.02f, t1), new Vector2(0.02f, t0));
        }
        // leaflets: longest in the middle, swept towards the tip, hanging down a little (a shallow V)
        const int pairs = 11;
        for (int i = 0; i < pairs; i++)
        {
            float t = 0.06f + 0.9f * i / (pairs - 1);
            float len = L * 0.42f * Mathf.Sin(Mathf.PI * (0.18f + 0.78f * t)), w = len * 0.27f;
            Vector3 b = Spine(t);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                Vector3 dir = new Vector3(sd * 0.82f, -0.28f, 0.5f).normalized;
                Vector3 tip = b + dir * len;
                Vector3 mid = b + dir * len * 0.45f + Vector3.forward * w * 0.5f;
                Vector3 b0 = b + Vector3.back * w * 0.15f, b1 = b + Vector3.forward * w * 0.55f;
                if (sd > 0) Quad(b0, tip, mid, b1, new Vector2(0.05f, t), new Vector2(1f, t), new Vector2(0.5f, t + 0.03f), new Vector2(0.05f, t + 0.03f));
                else Quad(b0, b1, mid, tip, new Vector2(0.05f, t), new Vector2(0.05f, t + 0.03f), new Vector2(0.5f, t + 0.03f), new Vector2(1f, t));
            }
        }
        var mesh = new Mesh { name = "Shelter_PalmFrond" };
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        return mesh;
    }

    /// A banana leaf: one long, wide, flat paddle (not a frond of thin leaflets) with a raised midrib, edges
    /// curling down, and a few tears running from the edge towards the rib. Same size rules as GetLeaf.
    internal static Mesh BananaLeafMesh()
    {
        float L = LeafLength * 1.15f;
        const int segs = 18, across = 8;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        var rnd = new System.Random(11);
        // a few tears: at these lengthwise steps the blade is split from the edge in (one side)
        var tears = new HashSet<(int, int)>();   // smooth, unbroken blades (add (step, side) pairs here for torn leaves)
        for (int side = -1; side <= 1; side += 2)
            for (int face = 0; face < 2; face++)
            {
                int start = v.Count;
                for (int i = 0; i <= segs; i++)
                {
                    float t = i / (float)segs;
                    float half = L * 0.2f * Mathf.Sin(Mathf.PI * Mathf.Lerp(0.08f, 1f, t)) * (t < 0.08f ? t / 0.08f : 1f);   // round tip, narrow stalk end
                    float y0 = 0.05f * L * t - 0.14f * L * t * t;   // gentle droop to the tip
                    for (int j = 0; j <= across; j++)
                    {
                        float u = j / (float)across;
                        float x = side * half * u;
                        float y = y0 + 0.006f * L * (1f - u) - 0.03f * half * u * u;   // slightly raised rib, edges curl down a little
                        v.Add(new Vector3(x, y, (t - 0.5f) * L));
                        uv.Add(new Vector2(u, t));
                    }
                }
                int row = across + 1;
                for (int i = 0; i < segs; i++)
                    for (int j = 0; j < across; j++)
                    {
                        if (j >= across / 2 && tears.Contains((i, side))) continue;   // the tear: leave the outer half open
                        int a = start + i * row + j, b = a + 1, c = a + row, d = c + 1;
                        bool flip = (side > 0) ^ (face == 1);
                        if (flip) tri.AddRange(new[] { a, c, b, b, c, d }); else tri.AddRange(new[] { a, b, c, b, d, c });
                    }
            }
        var mesh = new Mesh { name = "Shelter_BananaLeaf" };
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        return mesh;
    }

    /// Green palm-leaf material: darker by the midrib, lighter and a bit yellow at the leaflet tips. Both faces drawn.
    /// banana = the banana-leaf roof: brighter, yellower green with pale ribs and torn brown edges.
    static Material MakeLeafMaterial(bool banana)
    {
        string id = banana ? "Shelter_BananaLeaf" : "Shelter_Leaf";
        string texPath = $"{ModelDir}/Textures/{id}_BaseColor.png", path = $"{ModelDir}/Materials/{id}.mat";
        const int W = 64, H = 128;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        var rnd = new System.Random(7);
        Color rib = new Color(0.36f, 0.42f, 0.16f), dark = new Color(0.12f, 0.30f, 0.08f), light = new Color(0.30f, 0.50f, 0.13f), dry = new Color(0.55f, 0.52f, 0.22f);
        if (banana) { rib = new Color(0.62f, 0.66f, 0.36f); dark = new Color(0.20f, 0.42f, 0.10f); light = new Color(0.42f, 0.62f, 0.16f); dry = new Color(0.50f, 0.40f, 0.18f); }
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = x / (W - 1f), t = y / (H - 1f);
                Color c = u < 0.04f ? rib : Color.Lerp(dark, light, Mathf.SmoothStep(0f, 1f, u));
                c = Color.Lerp(c, dry, Mathf.Clamp01((u - 0.85f) * 3f) * 0.5f + t * 0.12f);
                float n = ((float)rnd.NextDouble() - 0.5f) * 0.05f + (banana ? Mathf.Sin(t * 160f) * 0.02f : Mathf.Sin(u * 90f) * 0.015f);   // fine veins (banana: across the leaf)
                tex.SetPixel(x, y, new Color(c.r + n, c.g + n, c.b + n * 0.5f));
            }
        System.IO.File.WriteAllBytes(texPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(texPath);
        SetTex(texPath, TextureImporterType.Default, true);
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        m.SetTexture("_BaseMap", bc); m.SetTexture("_MainTex", bc);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", 0.25f); m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Cull", 0f);   // Render Face: Both
        m.doubleSidedGI = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    /// Frame material for bamboo poles: the bamboo culm textures (Tools > ... > Setup Bamboo And Banana makes them).
    static Material MakeBambooMaterial()
    {
        string path = $"{ModelDir}/Materials/Shelter_Bamboo.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(BambooTex + "_BaseColor.png");
        if (bc == null) Debug.LogWarning($"ShelterSetup: {BambooTex}_BaseColor.png is missing: bamboo frames will be plain.");
        m.SetTexture("_BaseMap", bc); m.SetTexture("_MainTex", bc);
        m.SetColor("_BaseColor", bc != null ? Color.white : new Color(0.75f, 0.68f, 0.38f));
        var n = AssetDatabase.LoadAssetAtPath<Texture2D>(BambooTex + "_Normal.png");
        m.SetTexture("_BumpMap", n); if (n != null) m.EnableKeyword("_NORMALMAP");
        var g = AssetDatabase.LoadAssetAtPath<Texture2D>(BambooTex + "_MetallicGloss.png");
        m.SetTexture("_MetallicGlossMap", g); if (g != null) m.EnableKeyword("_METALLICSPECGLOSSMAP");
        m.SetFloat("_Smoothness", g != null ? 0.8f : 0.35f); m.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ helpers

    static Mesh Combine(string name, List<(Mesh mesh, int sub, bool isRope, Matrix4x4 m)> parts)
    {
        Mesh Group(bool rope)
        {
            var ci = parts.Where(p => p.isRope == rope).Select(p => new CombineInstance { mesh = p.mesh, subMeshIndex = p.sub, transform = p.m }).ToArray();
            if (ci.Length == 0) return null;
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.CombineMeshes(ci, true, true);
            return m;
        }
        Mesh w = Group(false), r = Group(true);
        var list = new List<CombineInstance>();
        if (w != null) list.Add(new CombineInstance { mesh = w, transform = Matrix4x4.identity });
        if (r != null) list.Add(new CombineInstance { mesh = r, transform = Matrix4x4.identity });
        var outM = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        outM.CombineMeshes(list.ToArray(), false, true);
        outM.RecalculateBounds();
        if (w != null) Object.DestroyImmediate(w);
        if (r != null) Object.DestroyImmediate(r);
        return outM;
    }

    static Mesh Merge(string name, List<Mesh> meshes)
    {
        var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.CombineMeshes(meshes.Select(x => new CombineInstance { mesh = x, transform = Matrix4x4.identity }).ToArray(), true, true);
        m.RecalculateBounds();
        return m;
    }

    static int[] KMeans(List<Vector3> pts, int k)
    {
        int n = pts.Count; var g = new int[n];
        if (n == 0 || k <= 1) return g;
        var c = new List<Vector3> { pts.OrderBy(p => p.y).First() };       // start from the lowest point, then farthest-first
        while (c.Count < k) c.Add(pts.OrderByDescending(p => c.Min(q => (p - q).sqrMagnitude)).First());
        for (int it = 0; it < 30; it++)
        {
            for (int i = 0; i < n; i++) { float best = float.MaxValue; for (int j = 0; j < k; j++) { float d = (pts[i] - c[j]).sqrMagnitude; if (d < best) { best = d; g[i] = j; } } }
            for (int j = 0; j < k; j++) { var m = pts.Where((p, i) => g[i] == j).ToList(); if (m.Count > 0) c[j] = m.Aggregate(Vector3.zero, (a, b) => a + b) / m.Count; }
        }
        // every group gets at least one member
        for (int j = 0; j < k; j++)
            if (!g.Contains(j))
            {
                var big = g.GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key;
                int idx = System.Array.FindIndex(g, x => x == big); g[idx] = j;
            }
        return g;
    }

    static IEnumerable<Vector3> Corners(Bounds b)
    {
        for (int i = 0; i < 8; i++) yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
    }

    internal static GameObject Part(GameObject root, string name, Mesh mesh, Material[] mats, bool collider)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    internal static void Slot(GameObject root, string name, Mesh mesh, string item, Material[] solid,
                     string finishedPart = "", string lookItem = null, Material[] lookMats = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = Enumerable.Repeat(BuildMaterials.Ghost, mesh.subMeshCount).ToArray();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // Aim target = the piece's own shape (a box around a slanted pole covered its neighbours and stole the aim).
        // Thin poles are still easy to hit: GhostSlot.FindAimed also takes a piece just beside the crosshair.
        var mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh; mc.convex = true; mc.isTrigger = true;
        var slot = go.AddComponent<GhostSlot>();
        slot.requiredItemID = item;
        slot.solidMaterial = solid[0];
        slot.solidMaterials = solid.Length > 1 ? solid : new Material[0];
        slot.finishedPart = finishedPart;
        slot.looks = lookItem != null && lookMats != null && lookMats[0] != null
            ? new[] { new GhostSlot.Look { item = lookItem, materials = lookMats } } : new GhostSlot.Look[0];
    }

    static Material MakeMaterial(string name)
    {
        string path = $"{ModelDir}/Materials/{name}.mat", tex = $"{ModelDir}/Textures/{name}";
        SetTex(tex + "_BaseColor.png", TextureImporterType.Default, true);
        SetTex(tex + "_Normal.png", TextureImporterType.NormalMap, false);
        SetTex(tex + "_MetallicAOSmoothness.png", TextureImporterType.Default, false);
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_BaseColor.png");
        var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_MetallicAOSmoothness.png");
        m.SetTexture("_BaseMap", bc); m.SetTexture("_MainTex", bc);
        m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_Normal.png")); m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_MetallicGlossMap", mask); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 1f);
        m.SetTexture("_OcclusionMap", mask); m.EnableKeyword("_OCCLUSIONMAP");
        EditorUtility.SetDirty(m);
        return m;
    }

    static void SetTex(string path, TextureImporterType type, bool srgb)
    {
        var i = AssetImporter.GetAtPath(path) as TextureImporter;
        if (i == null || (i.textureType == type && i.sRGBTexture == srgb && i.maxTextureSize == 1024)) return;
        i.textureType = type; i.sRGBTexture = srgb; i.maxTextureSize = 1024; i.SaveAndReimport();
    }

    internal static void SaveMeshes(string path, List<Mesh> meshes)
    {
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(meshes[0], path);
        for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], path);
    }

    internal static GameObject Save(GameObject root, string path)
    {
        GameObject p = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return p;
    }

    internal static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        Folder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
