using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Fruit Trees
///   The apricot and cherry trees (Assets/Vegetation/FruitTrees): URP materials from Textures/, the fruit pickups
///   (Apricot, Cherry: F to pick up, eat from the inventory), the fruit items in Resources/Items, and the tree
///   prefabs: chop with the axe (FruitTreeObject) - fruit and sticks fall out, Wood goes into the inventory, the tree falls.
/// Tools > The Last Expedition > World Objects > Place Fruit Trees In Open Scene
///   One of each next to the player, to try them (save the scene yourself).
/// </summary>
static class FruitTreeSetup
{
    const string Dir = "Assets/Vegetation/FruitTrees";
    const string Tex = Dir + "/Textures/";
    const string ModelDir = Dir + "/Models/";
    const string MatDir = Dir + "/Materials";
    const string PrefabDir = Dir + "/Prefabs";
    const string ItemDir = "Assets/Resources/Items";
    static readonly string[] Parts = { "Leaf", "Trunk", "Fruit", "Cap" };

    struct Kind
    {
        public string label, fruitName, description;
        public float hunger, water, health;
        public Vector2Int fruitsOnBreak;
        public float fruitSize;   // metres, a little bigger than life so it can be found in the grass
    }

    static readonly Kind[] Kinds =
    {
        new Kind { label = "Apricot", fruitName = "Apricot", description = "A ripe apricot. Sweet and filling.",
                   hunger = 8f, water = 4f, health = 1f, fruitsOnBreak = new Vector2Int(4, 8), fruitSize = 0.08f },
        new Kind { label = "Cherry", fruitName = "Cherry", description = "A handful of wild cherries. Small, juicy and sweet.",
                   hunger = 5f, water = 4f, health = 1f, fruitsOnBreak = new Vector2Int(6, 10), fruitSize = 0.06f },
    };

    [MenuItem("Tools/The Last Expedition/World Objects/Setup Fruit Trees")]
    public static void Setup()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(PrefabDir);
        AssetDatabase.Refresh();

        var sticks = new List<GameObject>();
        for (int i = 1; i <= 5; i++)
        {
            var s = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Pickups/Prefabs/Pickup_Stick_{i}.prefab");
            if (s != null) sticks.Add(s);
        }
        if (sticks.Count == 0) Debug.LogWarning("FruitTreeSetup: no Pickup_Stick prefabs found - the trees won't drop wood.");

        foreach (Kind k in Kinds)
        {
            // Materials: leaves cut-out and two-sided, the rest opaque.
            var mats = new Dictionary<string, Material>();
            foreach (string part in Parts)
            {
                string tb = Tex + k.label + "_" + part;
                // Leaves and bark 1024, fruit 512, branch-end caps 256: the trees are big but each map covers little of the screen.
                int size = part == "Leaf" || part == "Trunk" ? 1024 : part == "Fruit" ? 512 : 256;
                BushSetup.Normal(tb + "_Normal.png", size);
                BushSetup.Linear(tb + "_MetallicGloss.png", Mathf.Max(256, size / 2));
                BushSetup.Color(tb + "_BaseColor.png", part == "Leaf", size);
                mats[part] = BushSetup.MakeMaterial($"{MatDir}/{k.label}_{part}.mat", tb, part == "Leaf", part == "Fruit" ? 0.7f : part == "Leaf" ? 0.55f : 0.35f);
            }

            GameObject fruit = MakeFruit(k, mats["Fruit"]);
            MakeItem(k, fruit);
            MakeTree(k, mats, fruit, sticks);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"FruitTreeSetup: Apricot and Cherry trees in {PrefabDir}. Chop them with the axe: fruit + sticks.");
    }

    static void Remap(string modelPath, string label, Dictionary<string, Material> mats)
    {
        var named = new Dictionary<string, Material>();
        foreach (var kv in mats) named[$"{label}_{kv.Key}"] = kv.Value;
        BushSetup.ImportModel(modelPath, named);
    }

    // ---------------------------------------------------------------- the fruit pickup

    static GameObject MakeFruit(Kind k, Material fruitMat)
    {
        string modelPath = ModelDir + k.label + "_Fruit.fbx";
        Remap(modelPath, k.label, new Dictionary<string, Material> { { "Fruit", fruitMat } });
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (model == null) return null;

        string path = $"{PrefabDir}/{k.fruitName}.prefab";
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(k.fruitName);
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.name = "Model";
        inst.transform.SetParent(root.transform, false);
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = fruitMat;
        // Sized by what it measures, not by the file's units.
        inst.transform.localScale = Vector3.one;
        Bounds fb = Bounds(inst);
        float big = Mathf.Max(fb.size.x, fb.size.y, fb.size.z);
        if (big > 0.0001f) inst.transform.localScale = Vector3.one * (k.fruitSize / big);

        // The collider sits on the mesh object, so the pickup doesn't add a convex mesh collider of its own.
        MeshFilter mf = inst.GetComponentInChildren<MeshFilter>();
        GameObject colHolder = mf != null ? mf.gameObject : inst;
        Bounds mb = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one * 0.05f);
        var sphere = colHolder.AddComponent<SphereCollider>();
        sphere.center = mb.center;
        sphere.radius = Mathf.Max(mb.extents.x, mb.extents.y, mb.extents.z);

        var rb = root.TryGetComponent(out Rigidbody body) ? body : root.AddComponent<Rigidbody>();
        rb.mass = 0.08f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.angularDamping = 2f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        var item = root.TryGetComponent(out InventoryItemObject io) ? io : root.AddComponent<InventoryItemObject>();
        item.displayName = k.fruitName;
        item.itemName = k.fruitName;
        item.amount = 1;
        item.description = k.description;
        item.breakable = false;
        item.hitShakeAngle = 0f;
        item.paintScaleRange = Vector2.one;
        item.paintRandomTilt = 30f;
        item.paintSpacing = 0.3f;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);
        return prefab;
    }

    static void MakeItem(Kind k, GameObject fruitPrefab)
    {
        string path = $"{ItemDir}/{k.fruitName}.asset";
        var data = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<InventoryItemData>();
            AssetDatabase.CreateAsset(data, path);
        }
        data.itemName = k.fruitName;
        data.description = k.description;
        data.consumable = true;
        data.useVerb = "Eat";
        data.hungerRestore = k.hunger;
        data.waterRestore = k.water;
        data.healthRestore = k.health;
        data.worldPrefab = fruitPrefab;   // dropped from the inventory = this pickup
        EditorUtility.SetDirty(data);
    }

    // ---------------------------------------------------------------- the tree

    static void MakeTree(Kind k, Dictionary<string, Material> mats, GameObject fruit, List<GameObject> sticks)
    {
        string modelPath = ModelDir + k.label + "Tree.fbx";
        string lod1 = ModelDir + "LOD/" + k.label + "Tree_LOD1.fbx", lod2 = ModelDir + "LOD/" + k.label + "Tree_LOD2.fbx";
        Remap(modelPath, k.label, mats);
        Remap(lod1, k.label, mats);
        Remap(lod2, k.label, mats);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (model == null) return;

        string path = $"{PrefabDir}/{k.label}Tree.prefab";
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(k.label + " Tree");
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        foreach (Collider c in root.GetComponents<Collider>()) Object.DestroyImmediate(c);

        // Close: full tree (~170k triangles). Mid: ~60k. Far: ~25k, no fruit. Tiny on screen: hidden.
        GameObject inst = BushSetup.BuildLodModel(root, new[] { modelPath, lod1, lod2 }, new[] { 0.45f, 0.15f, 0.01f }, true, r =>
        {
            Material[] ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
            {
                if (ms[i] != null && mats.ContainsValue(ms[i])) continue;
                string n = ms[i] != null ? ms[i].name : "";
                foreach (string part in Parts) if (n.Contains(part)) ms[i] = mats[part];
                if (ms[i] == null || !mats.ContainsValue(ms[i])) ms[i] = mats["Trunk"];
            }
            r.sharedMaterials = ms;
        });

        // The trunk stands on the model's origin: a thin capsule there is what the axe hits (the crown has no collider).
        Bounds b = Bounds(inst);
        var cap = root.AddComponent<CapsuleCollider>();
        cap.radius = 0.18f;
        cap.height = b.size.y;
        cap.center = new Vector3(0f, b.size.y * 0.5f, 0f);

        var tree = root.TryGetComponent(out FruitTreeObject ft) ? ft : root.AddComponent<FruitTreeObject>();
        tree.displayName = k.label + " Tree";
        tree.description = $"A {k.label.ToLowerInvariant()} tree heavy with fruit. Chop it for wood; the fruit falls when it shakes.";
        tree.breakable = true;
        tree.hitsToBreak = 6;
        tree.hitShakeAngle = 2f;
        tree.spawnOnBreak = sticks.ToArray();
        tree.spawnCount = new Vector2Int(2, 4);           // sticks left where it lands (more fall while chopping)
        tree.stickChancePerHit = 0.4f;
        tree.woodItem = "Wood";                            // straight into the inventory when it comes down
        tree.woodAmount = new Vector2Int(3, 5);
        tree.spawnScatter = 1.2f;
        tree.fallWhenChopped = true;
        tree.fallMass = 150f;
        tree.timeOnGround = 1f;
        tree.fruitPrefab = fruit;
        tree.fruitsOnBreak = k.fruitsOnBreak;
        tree.fruitChancePerHit = 0.5f;
        tree.paintSpacing = Mathf.Max(3f, Mathf.Max(b.size.x, b.size.z) * 0.7f);
        tree.paintRandomTilt = 3f;
        tree.paintAlignToSurface = false;
        tree.paintSinkDepth = 0.1f;

        PrefabUtility.SaveAsPrefabAsset(root, path);
        if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);
    }

    [MenuItem("Tools/The Last Expedition/World Objects/Place Fruit Trees In Open Scene")]
    static void PlaceInScene()
    {
        var trees = new List<GameObject>();
        foreach (Kind k in Kinds)
        {
            var t = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{k.label}Tree.prefab");
            if (t != null) trees.Add(t);
        }
        if (trees.Count == 0) { Debug.LogWarning("FruitTreeSetup: run Setup Fruit Trees first."); return; }

        Transform player = Object.FindAnyObjectByType<Cube_Player_Movement>()?.transform;
        Vector3 origin = player != null ? player.position : Vector3.zero;
        Vector3 fwd = player != null ? Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        var parent = new GameObject("Fruit Trees");
        Undo.RegisterCreatedObjectUndo(parent, "Place Fruit Trees");
        for (int i = 0; i < trees.Count; i++)
        {
            Vector3 p = origin + fwd * 12f + right * ((i - (trees.Count - 1) * 0.5f) * 7f);
            if (Physics.Raycast(p + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
            else p.y = origin.y - 1f;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(trees[i], parent.scene);
            go.transform.SetParent(parent.transform, true);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        }
        EditorSceneManager.MarkSceneDirty(parent.scene);
        Selection.activeGameObject = parent;
        Debug.Log("FruitTreeSetup: placed the fruit trees in front of the player (save the scene).");
    }

    static Bounds Bounds(GameObject g)
    {
        Bounds b = new Bounds(g.transform.position, Vector3.one * 0.5f);
        bool first = true;
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
        {
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        return b;
    }
}
