using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Crafting > Setup Bandage + Rope
///   Makes the "Bandage" (use it from the inventory: +25 health) and "Rope" items: prefabs in Assets/PREFABS/Crafted,
///   item data in Assets/Resources/Items, crafting recipes in Assets/Resources/Building/Recipes.
///   Change what they need / how many you get / craft time on the recipe assets themselves. Safe to run again:
///   recipes that already exist keep their Needs and amounts.
/// </summary>
public static class CraftedItemsSetup
{
    const string PrefabDir = "Assets/PREFABS/Crafted";
    const string RecipeDir = "Assets/Resources/Building/Recipes";
    const string ItemDir = "Assets/Resources/Items";
    /// <summary>Pickup items are made this much bigger than their model (1 = the model's own size).</summary>
    public const float ItemScale = 1.5f;


    [MenuItem("Tools/The Last Expedition/Crafting/Setup Bandage + Rope")]
    public static void Setup()
    {
        if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/PREFABS", "Crafted");

        GameObject bandage = MakePrefab("Bandage", new Color(0.93f, 0.92f, 0.88f), new Vector3(0.05f, 0.03f, 0.05f), 0f,
                                        "A clean fibre bandage. Use it from the inventory to stop bleeding and heal.");
        GameObject rope = MakePrefab("Rope", new Color(0.55f, 0.42f, 0.25f), new Vector3(0.14f, 0.015f, 0.14f), 0.05f,
                                     "A coil of rope twisted from plant fibre. Used to tie shelters, tools and traps.");

        var b = Item("Bandage", "A clean fibre bandage. Use it to heal (+25 health).", bandage);
        b.consumable = true; b.useVerb = "Use"; b.healthRestore = 25f; EditorUtility.SetDirty(b);
        Item("Rope", "A coil of rope twisted from plant fibre. Used to tie shelters, tools and traps.", rope);

        Recipe("Bandage", "Medical", bandage, 3f, ("Fiber", 2), ("Herb", 1));
        Recipe("Rope", "Materials", rope, 4f, ("Fiber", 3));
        AssetDatabase.SaveAssets();
        Debug.Log("CraftedItemsSetup: Bandage (2 Fiber + 1 Herb) and Rope (3 Fiber) ready.");
    }

    static GameObject MakePrefab(string name, Color color, Vector3 size, float hole, string description)
    {
        string path = $"{PrefabDir}/{name}.prefab";
        var root = new GameObject(name);
        var mat = AssetDatabase.LoadAssetAtPath<Material>($"{PrefabDir}/{name}.mat");
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, $"{PrefabDir}/{name}.mat");
        }
        mat.SetColor("_BaseColor", color); mat.color = color; mat.SetFloat("_Smoothness", 0.1f);
        EditorUtility.SetDirty(mat);

        // A roll (bandage) / a flat coil (rope): a cylinder, and for the rope a dark middle.
        GameObject roll = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        roll.name = "Model"; Object.DestroyImmediate(roll.GetComponent<Collider>());
        roll.transform.SetParent(root.transform, false);
        roll.transform.localScale = new Vector3(size.x, size.y * 0.5f, size.z);
        if (name == "Bandage") roll.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        roll.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (hole > 0f)
        {
            GameObject mid = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mid.name = "Middle"; Object.DestroyImmediate(mid.GetComponent<Collider>());
            mid.transform.SetParent(root.transform, false);
            mid.transform.localScale = new Vector3(hole, size.y * 0.52f, hole);
            var dark = AssetDatabase.LoadAssetAtPath<Material>("Assets/PREFABS/Fire Starters/Materials/Matchbox_Striker.mat");
            mid.GetComponent<MeshRenderer>().sharedMaterial = dark != null ? dark : mat;
        }

        var col = root.AddComponent<BoxCollider>();
        col.size = name == "Bandage" ? new Vector3(size.x, size.z, size.y) : size;
        var rb = root.AddComponent<Rigidbody>(); rb.mass = 0.1f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var item = root.AddComponent<InventoryItemObject>();
        item.displayName = name; item.itemName = name; item.amount = 1; item.breakable = false; item.hitShakeAngle = 0f;
        item.description = description;
        root.transform.localScale = Vector3.one * ItemScale;
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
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

    static void Recipe(string name, string category, GameObject result, float seconds, params (string item, int amount)[] needs)
    {
        string path = $"{RecipeDir}/{name}.asset";
        var r = AssetDatabase.LoadAssetAtPath<BuildRecipe>(path);
        bool isNew = r == null;
        if (isNew) { r = ScriptableObject.CreateInstance<BuildRecipe>(); AssetDatabase.CreateAsset(r, path); }
        r.kind = BuildRecipe.Kind.Item;
        r.recipeName = name; r.category = category; r.resultPrefab = result;
        if (string.IsNullOrEmpty(r.description))
            r.description = name == "Bandage" ? "Fibre wrapped with a healing herb. Use it from the inventory to heal." : "Plant fibre twisted into a strong rope.";
        if (isNew)
        {
            r.resultAmount = 1; r.craftTime = seconds;
            r.requirements = new BuildRecipe.Requirement[needs.Length];
            for (int i = 0; i < needs.Length; i++)
                r.requirements[i] = new BuildRecipe.Requirement { itemName = needs[i].item, amount = needs[i].amount };
        }
        EditorUtility.SetDirty(r);
    }
}
