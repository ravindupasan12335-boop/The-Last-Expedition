using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Crafting > Setup Medicine + Recipes
///   Poison and food sickness are cured only by:
///     Antibiotics  crafted from 1 Herb + 4 Fiber (Medical tab)
///     Painkillers  found in the world (a pill bottle next to each Medical Supplies in the open scene)
///   Bandage = 4 Banana Leaf + 2 Fiber, heals a little (+10), cures nothing.
///   Axe = 3 Stone + 5 Stick (or 1 Wood).  Spear = 3 Stone + 10 Stick (or 5 Wood).
/// Safe to run again: the painkillers it placed are replaced, nothing else in the scene is touched.
/// </summary>
public static class MedicineSetup
{
    const string PrefabDir = "Assets/PREFABS/Crafted";
    const string ItemDir = "Assets/Resources/Items";
    const string RecipeDir = "Assets/Resources/Building/Recipes";
    const string IconDir = "Assets/UI/Inventory/Sprites/Icons/Items";
    const string SketchDir = "Assets/UI/Inventory/Sprites/Icons/Sketches";
    const string LootRoot = "Painkillers (loot)";

    [MenuItem("Tools/The Last Expedition/Crafting/Setup Medicine + Recipes")]
    public static void Setup()
    {
        // ---- Antibiotics (crafted)
        GameObject antiPrefab = MakeJar();
        var anti = Item("Antibiotics", "Herbal antibiotic capsules. Cures poison and food sickness.", antiPrefab);
        anti.consumable = true; anti.useVerb = "Take"; anti.healthRestore = 5f; anti.curesSickness = true;
        anti.icon = Sprite($"{IconDir}/Antibiotic_capsule_jar.png");
        anti.sketch = Sprite($"{SketchDir}/Antibiotic_capsule_jar_Sketch.png");
        EditorUtility.SetDirty(anti);
        Recipe("Antibiotics", "Medical", "Crush a medical herb into fibre capsules. Take them to cure poison and sickness.", antiPrefab, 4f,
               Need("Herb", 1), Need("Fiber", 4));

        // ---- Painkillers (found)
        GameObject painPrefab = MakePainkillers();
        var pain = Item("Painkillers", "A bottle of painkillers. Cures poison and food sickness, and eases the pain (+15 health).", painPrefab);
        pain.consumable = true; pain.useVerb = "Take"; pain.healthRestore = 15f; pain.curesSickness = true;
        var med = InventoryItemData.Find("Medical Supplies");
        if (med != null) { pain.icon = med.icon; pain.sketch = med.sketch; }
        EditorUtility.SetDirty(pain);

        // ---- Only those two cure now
        foreach (string n in new[] { "Herb", "Medical Supplies", "Bandage" })
        {
            var d = InventoryItemData.Find(n);
            if (d == null) continue;
            d.curesSickness = false;
            if (n == "Bandage") { d.healthRestore = 10f; d.description = "A banana-leaf bandage. Heals a little (+10 health)."; }
            if (n == "Herb") d.description = "A medical herb. Chew it to heal a little, or craft it into Antibiotics with 4 Fiber.";
            EditorUtility.SetDirty(d);
        }

        // ---- Recipes the user asked for
        SetNeeds("Bandage", "Banana leaves bound with fibre. Use it to heal a little.", Need("Banana Leaf", 4), Need("Fiber", 2));
        SetNeeds("Axe", null, Need("Stone", 3), Need("Stick", 5, "Wood", 1));
        SetNeeds("Spear", null, Need("Stone", 3), Need("Stick", 10, "Wood", 5));

        AssetDatabase.SaveAssets();
        int placed = PlacePainkillers(painPrefab);
        string msg = $"Medicine ready: Antibiotics (1 Herb + 4 Fiber), Painkillers placed: {placed}. Recipes updated: Bandage, Axe, Spear.";
        Debug.Log("[Medicine] " + msg);
        if (!SessionState.GetBool("TLE.QuietDialogs", false)) EditorUtility.DisplayDialog("Medicine", msg, "OK");
    }

    static BuildRecipe.Requirement Need(string item, int amount, string or = "", int orAmount = 0) =>
        new BuildRecipe.Requirement { itemName = item, amount = amount, orItemName = or, orAmount = orAmount };

    static void SetNeeds(string recipe, string description, params BuildRecipe.Requirement[] needs)
    {
        var r = AssetDatabase.LoadAssetAtPath<BuildRecipe>($"{RecipeDir}/{recipe}.asset");
        if (r == null) { Debug.LogWarning("[Medicine] no recipe " + recipe); return; }
        r.requirements = needs;
        if (description != null) r.description = description;
        EditorUtility.SetDirty(r);
    }

    static void Recipe(string name, string category, string description, GameObject result, float seconds, params BuildRecipe.Requirement[] needs)
    {
        string path = $"{RecipeDir}/{name}.asset";
        var r = AssetDatabase.LoadAssetAtPath<BuildRecipe>(path);
        if (r == null) { r = ScriptableObject.CreateInstance<BuildRecipe>(); AssetDatabase.CreateAsset(r, path); }
        r.kind = BuildRecipe.Kind.Item; r.recipeName = name; r.category = category; r.description = description;
        r.resultPrefab = result; r.resultAmount = 1; r.craftTime = seconds; r.requirements = needs;
        EditorUtility.SetDirty(r);
    }

    static InventoryItemData Item(string name, string description, GameObject prefab)
    {
        string path = $"{ItemDir}/{name}.asset";
        var d = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
        if (d == null) { d = ScriptableObject.CreateInstance<InventoryItemData>(); AssetDatabase.CreateAsset(d, path); }
        d.itemName = name; d.description = description; d.worldPrefab = prefab;
        EditorUtility.SetDirty(d);
        return d;
    }

    static Sprite Sprite(string path)
    {
        AssetDatabase.ImportAsset(path);
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti != null && (ti.textureType != TextureImporterType.Sprite || !ti.alphaIsTransparency))
        {
            ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single; ti.alphaIsTransparency = true;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static Material Mat(string name, Color c)
    {
        string path = $"{PrefabDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c); m.color = c; m.SetFloat("_Smoothness", 0.35f);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>A small jar with a green lid (the crafted Antibiotics).</summary>
    static GameObject MakeJar()
    {
        if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/PREFABS", "Crafted");
        var root = new GameObject("Antibiotics");
        void Part(string n, Vector3 pos, Vector3 size, Material m)
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            p.name = n; Object.DestroyImmediate(p.GetComponent<Collider>());
            p.transform.SetParent(root.transform, false);
            p.transform.localPosition = pos; p.transform.localScale = size;
            p.GetComponent<MeshRenderer>().sharedMaterial = m;
        }
        Part("Jar", new Vector3(0f, 0.035f, 0f), new Vector3(0.045f, 0.035f, 0.045f), Mat("Antibiotics_Jar", new Color(0.84f, 0.88f, 0.8f)));
        Part("Lid", new Vector3(0f, 0.076f, 0f), new Vector3(0.05f, 0.008f, 0.05f), Mat("Antibiotics_Lid", new Color(0.24f, 0.45f, 0.23f)));
        var col = root.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 0.042f, 0f); col.size = new Vector3(0.05f, 0.085f, 0.05f);
        var rb = root.AddComponent<Rigidbody>(); rb.mass = 0.1f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var item = root.AddComponent<InventoryItemObject>();
        item.displayName = "Antibiotics"; item.itemName = "Antibiotics"; item.amount = 1; item.breakable = false; item.hitShakeAngle = 0f;
        item.description = "Herbal antibiotic capsules. Cures poison and food sickness.";
        root.transform.localScale = Vector3.one * CraftedItemsSetup.ItemScale;
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/Antibiotics.prefab");
        Object.DestroyImmediate(root);
        return saved;
    }

    /// <summary>The Medical Supplies pill bottle, as "Painkillers" (a prefab variant).</summary>
    static GameObject MakePainkillers()
    {
        string path = $"{PrefabDir}/Painkillers.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;
        var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/PREFABS/Game Items/Medical Supplies.prefab");
        if (src == null) { Debug.LogError("[Medicine] Medical Supplies prefab missing"); return null; }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
        inst.name = "Painkillers";
        foreach (var io in inst.GetComponentsInChildren<InventoryItemObject>(true))
        {
            io.itemName = "Painkillers"; io.displayName = "Painkillers";
            io.description = "A bottle of painkillers. Cures poison and food sickness.";
        }
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(inst, path);
        Object.DestroyImmediate(inst);
        return saved;
    }

    /// <summary>One bottle beside every Medical Supplies in the open scenes, under one root (replaced on rerun).</summary>
    static int PlacePainkillers(GameObject prefab)
    {
        if (prefab == null) return 0;
        int n = 0;
        for (int s = 0; s < EditorSceneManager.sceneCount; s++)
        {
            var scene = EditorSceneManager.GetSceneAt(s);
            if (!scene.isLoaded) continue;
            foreach (GameObject r in scene.GetRootGameObjects()) if (r.name == LootRoot) Object.DestroyImmediate(r);
            GameObject root = null;
            foreach (GameObject r in scene.GetRootGameObjects())
                foreach (var io in r.GetComponentsInChildren<InventoryItemObject>(true))
                {
                    if (io.ItemName != "Medical Supplies") continue;
                    if (root == null) { root = new GameObject(LootRoot); EditorSceneManager.MoveGameObjectToScene(root, scene); }
                    var p = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                    Transform t = io.transform;
                    p.transform.SetPositionAndRotation(t.position + t.right * 0.25f, t.rotation * Quaternion.Euler(0f, 35f, 0f));
                    n++;
                }
            if (root != null) EditorSceneManager.MarkSceneDirty(scene);
        }
        return n;
    }
}
