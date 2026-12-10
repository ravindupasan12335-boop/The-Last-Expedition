using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Food > Setup Cooking (Meat + Fish)
///   1. Items (Assets/Resources/Items): Meat -> "Raw Meat" (makes you sick when eaten raw), Fried Meat -> "Cooked Meat",
///      new "Burnt Meat"; "Fresh Fish" (sickness when raw), "Fried Fish", new "Burnt Fish".
///      Herb and Medical Supplies cure sickness.
///   2. Models (Assets/PREFABS/Food): raw / cooked / burnt prefabs from the scene's food items (else all food.fbx),
///      set as each item's World Prefab (shown on the stick while cooking, and dropped from the bag).
///   3. Meat items already placed in the open scene(s) are renamed to the new names. Save the scene afterwards.
///   4. Cooking sticks you hold in your hand: "Raw Meat Stick" / "Raw Fish Stick" (LiftableObject + CookingSkewer)
///      and their recipes "Meat Stick" (Stick + Raw Meat) / "Fish Stick" (Stick + Fresh Fish).
///      Hold right mouse at a burning campfire to cook.
/// Run it with a scene open that has the meat / fish items in it (their look is copied). Safe to run again.
/// </summary>
public static class CookingSetup
{
    const string ItemDir = "Assets/Resources/Items";
    const string PrefabDir = "Assets/PREFABS/Food";
    // Thinnest a food collider may be (metres): thinner boxes slip through the ground.
    const float MinThickness = 0.04f;
    /// <summary>Pickup items are made this much bigger than their model (1 = the model's own size).</summary>
    public const float ItemScale = 1.5f;

    const string FoodFbx = "Assets/3d-mesh/survival+porps/foods/models/all food.fbx";

    [MenuItem("Tools/The Last Expedition/Food/Setup Cooking (Meat + Fish)")]
    public static void Setup()
    {
        if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/PREFABS", "Food");

        // 1. Items                                                                                                     hunger water health stamina  sick  sickSec
        InventoryItemData raw = Item("Raw Meat", "Meat");
        InventoryItemData cooked = Item("Cooked Meat", "Fried Meat");
        InventoryItemData burnt = Item("Burnt Meat", null);
        Set(raw, "Raw meat from an animal. Put it on a stick and cook it over a campfire - eaten raw it will probably make you sick.", 10, 0, 0, 0, 0.8f, 90f);
        Set(cooked, "Meat cooked over a campfire. Filling and safe.", 45, 0, 5, 10, 0f, 0f);
        Set(burnt, "Meat left over the fire too long. Charred and bitter - barely worth eating.", 8, -3, -2, 0, 0f, 0f);

        InventoryItemData fish = Item("Fresh Fish", null);
        InventoryItemData fried = Item("Fried Fish", null);
        InventoryItemData burntFish = Item("Burnt Fish", null);
        Set(fish, "A raw fish. Put it on a stick and cook it over a campfire - eaten raw it may make you sick.", 12, 2, 0, 0, 0.6f, 90f);
        Set(fried, "Fish cooked over a campfire. Filling and safe.", 35, 0, 3, 5, 0f, 0f);
        Set(burntFish, "Fish left over the fire too long. Charred and bitter - barely worth eating.", 6, -3, -2, 0, 0f, 0f);
        Cures("Herb");
        Cures("Medical Supplies");

        // 2 + 4. Models, sticks, recipes
        string report = "";
        report += Food(raw, cooked, burnt, "Raw Meat Stick", "Meat Stick",
                       SceneModel("Raw Meat", "Meat") ?? FbxModel("meat", MeatMaterial),
                       SceneModel("Cooked Meat", "Fried Meat") ?? FbxModel("fried_meat", MeatMaterial));
        report += Food(fish, fried, burntFish, "Raw Fish Stick", "Fish Stick",
                       SceneModel("Fresh Fish") ?? FbxModel("fresh fish", null),
                       SceneModel("Fried Fish") ?? FbxModel("fried_fish", null));

        foreach (var d in new[] { raw, cooked, burnt, fish, fried, burntFish }) EditorUtility.SetDirty(d);
        AssetDatabase.SaveAssets();
        InventoryItemData.ClearLookup();

        // 3. Scene items with the old names
        int renamed = RenameSceneItems("Meat", "Raw Meat") + RenameSceneItems("Fried Meat", "Cooked Meat");

        Debug.Log("Cooking setup done. Raw Meat (sickness 80%) / Fresh Fish (60%), cooked and burnt versions; Herb + Medical Supplies cure sickness." +
                  report +
                  (renamed > 0 ? $"\nRenamed {renamed} meat item(s) in the open scene(s) - save the scene to keep it." : ""));
    }

    /// <summary>One food: raw / cooked / burnt models, its cooking stick and the stick's recipe.</summary>
    static string Food(InventoryItemData raw, InventoryItemData cooked, InventoryItemData burnt, string stickName, string recipeName, Model rawSrc, Model cookedSrc)
    {
        string report = "";
        if (rawSrc == null || cookedSrc == null)
            return $"\n{raw.itemName}: couldn't find its meshes (open a scene with {raw.itemName} / {cooked.itemName} items in it) - no models or stick made.";

        Material burntMat = BurntMaterial(cookedSrc.materials.Length > 0 ? cookedSrc.materials[0] : null, burnt.itemName);
        raw.worldPrefab = MakePrefab(raw.itemName, rawSrc, null);
        cooked.worldPrefab = MakePrefab(cooked.itemName, cookedSrc, null);
        burnt.worldPrefab = MakePrefab(burnt.itemName, cookedSrc, burntMat);
        report += $"\nModels ({rawSrc.from}): {PrefabDir}/{raw.itemName}, {cooked.itemName}, {burnt.itemName}.";

        var food = new SkewerFood { stickItem = stickName, rawItem = raw.itemName, cookedItem = cooked.itemName, burntItem = burnt.itemName };
        InventoryItemData stick = Item(stickName, null);
        stick.description = $"{raw.itemName} on a stick. Hold it over a burning campfire (right mouse) and let go once it's cooked - " +
                            "before it burns. Or hang it over the fire with F.";
        stick.consumable = false;
        stick.useVerb = "Use";
        stick.hungerRestore = stick.waterRestore = stick.healthRestore = stick.staminaRestore = 0f;
        stick.sicknessChance = 0f;
        stick.worldPrefab = MakeStickPrefab(rawSrc, food);
        EditorUtility.SetDirty(stick);
        StickRecipe(recipeName, raw.itemName, stick.worldPrefab);
        report += $"\nStick: {PrefabDir}/{stickName} (held in hand); recipe {RecipeDir}/{recipeName} (1 Stick + 1 {raw.itemName}), crafting book > TOOLS.";
        return report;
    }

    // ---------------------------------------------------------------- items

    static InventoryItemData Item(string name, string oldName)
    {
        string path = $"{ItemDir}/{name}.asset";
        var d = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
        if (d == null && oldName != null)
        {
            string oldPath = $"{ItemDir}/{oldName}.asset";
            if (AssetDatabase.LoadAssetAtPath<InventoryItemData>(oldPath) != null)
            {
                string err = AssetDatabase.RenameAsset(oldPath, name);
                if (string.IsNullOrEmpty(err)) d = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
                else Debug.LogWarning($"CookingSetup: couldn't rename {oldPath}: {err}");
            }
        }
        if (d == null)
        {
            d = ScriptableObject.CreateInstance<InventoryItemData>();
            AssetDatabase.CreateAsset(d, path);
        }
        d.itemName = name;
        return d;
    }

    static void Set(InventoryItemData d, string desc, float hunger, float water, float health, float stamina, float sickChance, float sickSeconds)
    {
        d.description = desc;
        d.consumable = true;
        d.useVerb = "Eat";
        d.hungerRestore = hunger;
        d.waterRestore = water;
        d.healthRestore = health;
        d.staminaRestore = stamina;
        d.sicknessChance = sickChance;
        if (sickSeconds > 0f) d.sicknessSeconds = sickSeconds;
    }

    static void Cures(string name)
    {
        var d = AssetDatabase.LoadAssetAtPath<InventoryItemData>($"{ItemDir}/{name}.asset");
        if (d == null) return;
        d.curesSickness = true;
        EditorUtility.SetDirty(d);
    }

    // ---------------------------------------------------------------- models

    const string MeatMaterial = "Assets/3d-mesh/survival+porps/foods/TEXTURES/New Folder/meat items.mat";

    class Model
    {
        public Mesh mesh;
        public Material[] materials;
        public Quaternion rotation;
        public Vector3 scale;
        public string from;
    }

    /// <summary>The mesh of a food item placed in the open scene (set up by hand, so it looks right).</summary>
    static Model SceneModel(params string[] names)
    {
        foreach (InventoryItemObject item in Object.FindObjectsByType<InventoryItemObject>(FindObjectsInactive.Include))
        {
            if (EditorUtility.IsPersistent(item)) continue;
            bool match = false;
            foreach (string n in names) match |= string.Equals(item.ItemName, n, System.StringComparison.OrdinalIgnoreCase);
            if (!match) continue;
            MeshFilter mf = item.GetComponentInChildren<MeshFilter>(true);
            Renderer r = mf != null ? mf.GetComponent<Renderer>() : null;
            if (mf == null || mf.sharedMesh == null || r == null) continue;
            return new Model
            {
                mesh = mf.sharedMesh,
                materials = r.sharedMaterials,
                rotation = Quaternion.Inverse(item.transform.rotation) * mf.transform.rotation,
                scale = Div(mf.transform.lossyScale, item.transform.lossyScale),
                from = "copied from the scene's items",
            };
        }
        return null;
    }

    static Model FbxModel(string meshName, string materialPath)
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FoodFbx);
        Transform t = fbx != null ? FindChild(fbx.transform, meshName) : null;
        if (t == null) return null;
        var mat = materialPath != null ? AssetDatabase.LoadAssetAtPath<Material>(materialPath) : null;
        Material[] mats = t.GetComponent<Renderer>().sharedMaterials;
        if (mat != null) for (int i = 0; i < mats.Length; i++) mats[i] = mat;
        return new Model
        {
            mesh = t.GetComponent<MeshFilter>().sharedMesh,
            materials = mats,
            rotation = Quaternion.Inverse(fbx.transform.rotation) * t.rotation,
            scale = t.lossyScale,
            from = "from all food.fbx",
        };
    }

    static Vector3 Div(Vector3 a, Vector3 b)
        => new Vector3(a.x / Mathf.Max(1e-5f, b.x), a.y / Mathf.Max(1e-5f, b.y), a.z / Mathf.Max(1e-5f, b.z));

    static Transform FindChild(Transform root, string meshName)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.Trim().ToLowerInvariant();
            int dot = n.LastIndexOf('.');
            if (dot > 0 && int.TryParse(n.Substring(dot + 1), out _)) n = n.Substring(0, dot);
            if (n == meshName && t.GetComponent<MeshFilter>() != null) return t;
        }
        return null;
    }

    static Material BurntMaterial(Material src, string burntName)
    {
        string path = $"{PrefabDir}/{burntName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = mat == null;
        if (isNew) mat = new Material(src != null ? src.shader : Shader.Find("Universal Render Pipeline/Lit"));
        // Kept in place (same file) so prefabs pointing at it stay valid; re-copied from the cooked material.
        if (src != null) { mat.shader = src.shader; mat.CopyPropertiesFromMaterial(src); }
        var burnt = new Color(0.2f, 0.15f, 0.12f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", burnt);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", burnt);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.08f);
        if (isNew) AssetDatabase.CreateAsset(mat, path);
        else EditorUtility.SetDirty(mat);
        return mat;
    }

    static GameObject MakePrefab(string name, Model src, Material overrideMat)
    {
        var root = new GameObject(name);
        var model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);

        Mesh mesh = src.mesh;
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = model.AddComponent<MeshRenderer>();
        Material[] mats = (Material[])src.materials.Clone();
        if (overrideMat != null) for (int i = 0; i < mats.Length; i++) mats[i] = overrideMat;
        mr.sharedMaterials = mats;

        // Same rotation / size as the source, bottom-centre at the prefab's origin.
        Quaternion rot = src.rotation;
        Vector3 scale = src.scale;
        model.transform.localRotation = rot;
        model.transform.localScale = scale;
        Bounds mb = mesh.bounds;
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            Vector3 p = rot * Vector3.Scale(corner, scale);
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        Vector3 c = (min + max) * 0.5f;
        model.transform.localPosition = -new Vector3(c.x, min.y, c.z);

        // One box around the model (a convex mesh collider of a thin fish / meat jitters and falls through the ground).
        Vector3 boxSize = Vector3.Max(max - min, Vector3.one * MinThickness);
        var col = root.AddComponent<BoxCollider>();
        col.size = boxSize;
        col.center = new Vector3(0f, boxSize.y * 0.5f, 0f);

        var item = root.AddComponent<InventoryItemObject>(); // adds the Rigidbody
        item.displayName = name;
        item.itemName = name;
        if (root.TryGetComponent(out Rigidbody body))
        {
            body.mass = 0.3f;
            Vector3 size = max - min;
            if (Mathf.Min(size.x, Mathf.Min(size.y, size.z)) < 0.06f) body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        string path = $"{PrefabDir}/{name}.prefab";
        root.transform.localScale = Vector3.one * ItemScale;
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    // ---------------------------------------------------------------- meat stick

    const string RecipeDir = "Assets/Resources/Building/Recipes";
    const string StickPrefab = "Assets/PREFABS/Wood_Stick.prefab";
    const float SkewerLength = 0.7f; // metres

    static void StickRecipe(string recipeName, string rawItem, GameObject result)
    {
        string path = $"{RecipeDir}/{recipeName}.asset";
        var r = AssetDatabase.LoadAssetAtPath<BuildRecipe>(path);
        if (r == null)
        {
            r = ScriptableObject.CreateInstance<BuildRecipe>();
            AssetDatabase.CreateAsset(r, path);
        }
        r.kind = BuildRecipe.Kind.Item;
        r.recipeName = recipeName;
        r.description = $"Push {rawItem.ToLowerInvariant()} onto a stick. Hold it over a burning campfire (right mouse) to cook it - let go once it's cooked, before it burns.";
        r.category = "Food";
        r.resultPrefab = result;
        r.resultAmount = 1;
        r.craftTime = 2f;
        r.requirements = new[]
        {
            new BuildRecipe.Requirement { itemName = "Stick", amount = 1 },
            new BuildRecipe.Requirement { itemName = rawItem, amount = 1 },
        };
        EditorUtility.SetDirty(r);
    }

    /// <summary>A stick (Wood_Stick's mesh) with the raw food on one end, held in the hand like the torch.</summary>
    static GameObject MakeStickPrefab(Model foodSrc, SkewerFood food)
    {
        string name = food.stickItem;
        var root = new GameObject(name);

        // Stick
        var stick = new GameObject("Stick");
        stick.transform.SetParent(root.transform, false);
        GameObject stickSrc = AssetDatabase.LoadAssetAtPath<GameObject>(StickPrefab);
        MeshFilter smf = stickSrc != null ? stickSrc.GetComponentInChildren<MeshFilter>() : null;
        Renderer sr = smf != null ? smf.GetComponent<Renderer>() : null;
        if (smf != null && sr != null)
        {
            stick.AddComponent<MeshFilter>().sharedMesh = smf.sharedMesh;
            stick.AddComponent<MeshRenderer>().sharedMaterials = sr.sharedMaterials;
            stick.transform.localRotation = smf.transform.rotation;
            stick.transform.localScale = smf.transform.lossyScale;
        }
        else
        {
            Object.DestroyImmediate(stick);
            stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stick.name = "Stick";
            Object.DestroyImmediate(stick.GetComponent<Collider>());
            stick.transform.SetParent(root.transform, false);
            stick.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            stick.transform.localScale = new Vector3(0.025f, 0.3f, 0.025f);
        }
        Bounds sb = stick.GetComponent<Renderer>().bounds;
        float length = Mathf.Max(sb.size.x, Mathf.Max(sb.size.y, sb.size.z));
        if (length > SkewerLength) // the world stick is a big branch: shrink it to a skewer
        {
            stick.transform.localScale *= SkewerLength / length;
            sb = stick.GetComponent<Renderer>().bounds;
        }

        // Food on one end of the stick's long side
        var model = new GameObject("Food");
        model.transform.SetParent(root.transform, false);
        model.AddComponent<MeshFilter>().sharedMesh = foodSrc.mesh;
        model.AddComponent<MeshRenderer>().sharedMaterials = foodSrc.materials;
        model.transform.localRotation = foodSrc.rotation;
        model.transform.localScale = foodSrc.scale;
        Vector3 e = sb.extents;
        Vector3 axis = e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
        float half = Vector3.Dot(e, axis);
        Bounds mb = model.GetComponent<Renderer>().bounds;
        model.transform.position += sb.center + axis * half * 0.55f - mb.center;

        // Bottom-centre of the whole thing at the prefab's origin
        Bounds all = sb;
        all.Encapsulate(model.GetComponent<Renderer>().bounds);
        Vector3 shift = -new Vector3(all.center.x, all.min.y, all.center.z);
        stick.transform.position += shift;
        model.transform.position += shift;

        // One box around stick + food (two convex mesh colliders of thin parts were jittery).
        foreach (Collider old in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(old);
        Vector3 boxSize = Vector3.Max(all.size, Vector3.one * MinThickness);
        var col = root.AddComponent<BoxCollider>();
        col.center = root.transform.InverseTransformPoint(all.center + shift);
        col.size = boxSize;

        var body = root.AddComponent<Rigidbody>();
        body.mass = 0.4f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // thin

        // Held in the hand: pointing forward and a little up, the food at the far end.
        var lift = root.AddComponent<LiftableObject>();
        lift.objectName = name;
        lift.weight = 0.5f;
        lift.holdInHand = true;
        lift.maxSizeInHand = 0f; // keep its real size
        lift.handPosition = new Vector3(0.2f, -0.3f, 0.42f);
        lift.handPositionWithAxe = new Vector3(-0.22f, -0.3f, 0.42f);
        lift.handEuler = Quaternion.FromToRotation(axis, new Vector3(0f, 0.3f, 1f).normalized).eulerAngles;

        var skewer = root.AddComponent<CookingSkewer>();
        skewer.food = food;
        skewer.foodModel = model.transform;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{name}.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    // ---------------------------------------------------------------- scene

    static int RenameSceneItems(string oldName, string newName)
    {
        int n = 0;
        foreach (InventoryItemObject item in Object.FindObjectsByType<InventoryItemObject>(FindObjectsInactive.Include))
        {
            if (EditorUtility.IsPersistent(item)) continue;
            if (!string.Equals(item.ItemName, oldName, System.StringComparison.OrdinalIgnoreCase)) continue;
            Undo.RecordObject(item, "Rename Meat Items");
            Undo.RecordObject(item.gameObject, "Rename Meat Items");
            item.itemName = newName;
            if (string.Equals(item.displayName, oldName, System.StringComparison.OrdinalIgnoreCase)) item.displayName = newName;
            if (string.Equals(item.gameObject.name, oldName, System.StringComparison.OrdinalIgnoreCase)) item.gameObject.name = newName;
            EditorSceneManager.MarkSceneDirty(item.gameObject.scene);
            n++;
        }
        return n;
    }
}
