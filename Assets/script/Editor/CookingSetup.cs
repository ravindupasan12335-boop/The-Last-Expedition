using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Food > Setup Cooking (Meat)
///   1. Items (Assets/Resources/Items):  Meat -> "Raw Meat" (makes you sick when eaten raw),
///      Fried Meat -> "Cooked Meat", new "Burnt Meat". Herb and Medical Supplies cure sickness.
///   2. Models (Assets/PREFABS/Food): Raw / Cooked / Burnt Meat prefabs from the meat meshes in all food.fbx,
///      set as each item's World Prefab (shown over the campfire while cooking, and dropped from the bag).
///   3. Meat items already placed in the open scene(s) are renamed to the new names. Save the scene afterwards.
///   4. "Raw Meat Stick" item + model, and the "Meat Stick" crafting recipe (1 Stick + 1 Raw Meat):
///      only meat sticks can be hung over a campfire to cook.
/// Safe to run again.
/// </summary>
public static class CookingSetup
{
    const string ItemDir = "Assets/Resources/Items";
    const string PrefabDir = "Assets/PREFABS/Food";
    const string FoodFbx = "Assets/3d-mesh/survival+porps/foods/models/all food.fbx";

    [MenuItem("Tools/The Last Expedition/Food/Setup Cooking (Meat)")]
    public static void Setup()
    {
        // 1. Items
        InventoryItemData raw = Item("Raw Meat", "Meat");
        InventoryItemData cooked = Item("Cooked Meat", "Fried Meat");
        InventoryItemData burnt = Item("Burnt Meat", null);
        //                                                                                                      hunger water health stamina  sick  sickSec
        Set(raw, "Raw meat from an animal. Cook it on a lit campfire first - eaten raw it will probably make you sick.", 10, 0, 0, 0, 0.8f, 90f);
        Set(cooked, "Meat cooked over a campfire. Filling and safe.", 45, 0, 5, 10, 0f, 0f);
        Set(burnt, "Meat left on the fire too long. Charred and bitter - barely worth eating.", 8, -3, -2, 0, 0f, 0f);
        Cures("Herb");
        Cures("Medical Supplies");

        // 2. Models: copied from the meat items already set up in the open scene (right mesh + material),
        //    else from all food.fbx with the meat material.
        string modelReport = "";
        Model rawSrc = SceneModel("Raw Meat", "Meat") ?? FbxModel("meat");
        Model cookedSrc = SceneModel("Cooked Meat", "Fried Meat") ?? FbxModel("fried_meat");
        if (rawSrc == null || cookedSrc == null)
            modelReport = $"\nCouldn't find the meat meshes (scene or {FoodFbx}): cooking uses plain boxes instead.";
        else
        {
            if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/PREFABS", "Food");
            Material burntMat = BurntMaterial(cookedSrc.materials.Length > 0 ? cookedSrc.materials[0] : null);
            raw.worldPrefab = MakePrefab("Raw Meat", rawSrc, null);
            cooked.worldPrefab = MakePrefab("Cooked Meat", cookedSrc, null);
            burnt.worldPrefab = MakePrefab("Burnt Meat", cookedSrc, burntMat);
            modelReport = $"\nModels ({rawSrc.from}): {PrefabDir}/Raw Meat, Cooked Meat, Burnt Meat (set as the items' World Prefab).";
        }
        // Meat stick: crafted from a Stick + Raw Meat, the only thing that goes on the campfire.
        InventoryItemData meatStick = Item("Raw Meat Stick", null);
        meatStick.description = "Raw meat pushed onto a stick. Hang it over a lit campfire (F) to cook it - take it off before it burns.";
        meatStick.consumable = false;
        meatStick.useVerb = "Use";
        meatStick.hungerRestore = meatStick.waterRestore = meatStick.healthRestore = meatStick.staminaRestore = 0f;
        meatStick.sicknessChance = 0f;
        if (rawSrc != null) meatStick.worldPrefab = MakeMeatStickPrefab(rawSrc);
        EditorUtility.SetDirty(meatStick);
        MeatStickRecipe(meatStick.worldPrefab);
        modelReport += $"\nRecipe: {RecipeDir}/Meat Stick (1 Stick + 1 Raw Meat -> Raw Meat Stick), in the crafting book under TOOLS (category Food).";

        EditorUtility.SetDirty(raw);
        EditorUtility.SetDirty(cooked);
        EditorUtility.SetDirty(burnt);
        AssetDatabase.SaveAssets();
        InventoryItemData.ClearLookup();

        // 3. Scene items with the old names
        int renamed = RenameSceneItems("Meat", "Raw Meat") + RenameSceneItems("Fried Meat", "Cooked Meat");

        Debug.Log("Cooking setup done. Items: Raw Meat (sickness 80%), Cooked Meat, Burnt Meat; Herb + Medical Supplies cure sickness." +
                  modelReport +
                  (renamed > 0 ? $"\nRenamed {renamed} meat item(s) in the open scene(s) - save the scene to keep it." : ""));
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

    /// <summary>The mesh of a meat item placed in the open scene (set up by hand, so it looks right).</summary>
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
                from = "copied from the scene's meat items",
            };
        }
        return null;
    }

    static Model FbxModel(string meshName)
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FoodFbx);
        Transform t = fbx != null ? FindChild(fbx.transform, meshName) : null;
        if (t == null) return null;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MeatMaterial);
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

    static Material BurntMaterial(Material src)
    {
        string path = $"{PrefabDir}/Burnt Meat.mat";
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

        var col = model.AddComponent<MeshCollider>();
        col.sharedMesh = mesh;
        col.convex = true;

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
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    // ---------------------------------------------------------------- meat stick

    const string RecipeDir = "Assets/Resources/Building/Recipes";
    const string StickPrefab = "Assets/PREFABS/Wood_Stick.prefab";
    const float SkewerLength = 0.7f; // metres

    static void MeatStickRecipe(GameObject result)
    {
        string path = $"{RecipeDir}/Meat Stick.asset";
        var r = AssetDatabase.LoadAssetAtPath<BuildRecipe>(path);
        if (r == null)
        {
            r = ScriptableObject.CreateInstance<BuildRecipe>();
            AssetDatabase.CreateAsset(r, path);
        }
        r.kind = BuildRecipe.Kind.Item;
        r.recipeName = "Meat Stick";
        r.description = "Push raw meat onto a stick. Hang it over a lit campfire (F) to cook it - take it off before it burns.";
        r.category = "Food";
        r.resultPrefab = result;
        r.resultAmount = 1;
        r.craftTime = 2f;
        r.requirements = new[]
        {
            new BuildRecipe.Requirement { itemName = "Stick", amount = 1 },
            new BuildRecipe.Requirement { itemName = "Raw Meat", amount = 1 },
        };
        EditorUtility.SetDirty(r);
    }

    /// <summary>A stick (Wood_Stick's mesh) with the raw meat on one end, as an inventory item.</summary>
    static GameObject MakeMeatStickPrefab(Model meatSrc)
    {
        const string name = "Raw Meat Stick";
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

        // Meat on one end of the stick's long side
        var meat = new GameObject("Meat");
        meat.transform.SetParent(root.transform, false);
        meat.AddComponent<MeshFilter>().sharedMesh = meatSrc.mesh;
        meat.AddComponent<MeshRenderer>().sharedMaterials = meatSrc.materials;
        meat.transform.localRotation = meatSrc.rotation;
        meat.transform.localScale = meatSrc.scale;
        Vector3 e = sb.extents;
        Vector3 axis = e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
        float half = Vector3.Dot(e, axis);
        Bounds mb = meat.GetComponent<Renderer>().bounds;
        meat.transform.position += sb.center + axis * half * 0.55f - mb.center;

        // Bottom-centre of the whole thing at the prefab's origin
        Bounds all = sb;
        all.Encapsulate(meat.GetComponent<Renderer>().bounds);
        Vector3 shift = -new Vector3(all.center.x, all.min.y, all.center.z);
        stick.transform.position += shift;
        meat.transform.position += shift;

        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>())
        {
            var col = mf.gameObject.AddComponent<MeshCollider>();
            col.sharedMesh = mf.sharedMesh;
            col.convex = true;
        }
        var item = root.AddComponent<InventoryItemObject>();
        item.displayName = name;
        item.itemName = name;
        if (root.TryGetComponent(out Rigidbody body))
        {
            body.mass = 0.4f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // thin
        }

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
