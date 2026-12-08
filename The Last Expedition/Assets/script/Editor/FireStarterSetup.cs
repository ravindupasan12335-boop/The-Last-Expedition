using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Matches, Lighter + 9V Battery
///   1. Prefabs (Assets/PREFABS/Fire Starters): "Matches" (a matchbox, picking it up gives Matches Per Box matches)
///      and "Lighter" (kept, never used up). They light campfires (F on a cold fire) and torches (R while holding one).
///   2. The video camera's battery prefab is rebuilt as a "9V Battery" (Assets/PREFABS/Video Camera/Battery.prefab).
///   3. Item data in Assets/Resources/Items (Matches, Lighter, 9V Battery) with descriptions and World Prefabs.
///   4. If the open scene has the player and no matches / lighter / 9V battery lying around yet, one of each is put
///      on the ground in front of the player. Save the scene afterwards. Safe to run again.
/// </summary>
public static class FireStarterSetup
{
    const string PrefabDir = "Assets/PREFABS/Fire Starters";
    const string MatDir = PrefabDir + "/Materials";
    const string ItemDir = "Assets/Resources/Items";
    const int MatchesPerBox = 5;
    /// <summary>Pickup items are made this much bigger than their model (1 = the model's own size).</summary>
    public const float ItemScale = 1.5f;

    const string BitsModel = "Assets/3d-mesh/survival+porps/bits/bits.blend";
    const string BitsMaterial = "Assets/3d-mesh/survival+porps/bits/textures/pbr/New Material.mat";

    [MenuItem("Tools/The Last Expedition/World Objects/Setup Matches, Lighter + 9V Battery")]
    public static void Setup()
    {
        Folder(PrefabDir); Folder(MatDir);
        GameObject matches = MakeMatches();
        GameObject lighter = MakeLighter();
        Debug.Log("FireStarterSetup: " + VideoCameraSetup.MakeBattery());
        AssetDatabase.SaveAssets();
        GameObject battery = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/PREFABS/Video Camera/Battery.prefab");

        Item(FireStarter.MatchesItem, "Waterproof matches. Light a campfire (F on it) or a torch (R while holding it). One match is used up each time.",
             AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/Inventory/Sprites/Icon_Matches.png"), matches);
        Item(FireStarter.LighterItem, "A refillable lighter. Lights campfires (F on a cold fire) and torches (R while holding one). It is never used up.", null, lighter);
        Item("9V Battery", "A 9 volt battery. Powers the video camera (put in by itself when the camera has no charge).", null, battery);
        AssetDatabase.SaveAssets();

        int placed = PlaceInScene(matches, FireStarter.MatchesItem, 0) + PlaceInScene(lighter, FireStarter.LighterItem, 1) + PlaceInScene(battery, "9V Battery", 2);
        Debug.Log($"FireStarterSetup: done ({placed} placed in the scene{(placed > 0 ? " - save the scene" : "")})");
    }

    // ---------------------------------------------------------------- prefabs

    static GameObject MakeMatches()
    {
        string path = PrefabDir + "/Matches.prefab";
        GameObject root = Begin(path, "Matches");
        Material card = Mat("Matchbox_Card", new Color(0.75f, 0.12f, 0.08f), 0.15f);
        Material striker = Mat("Matchbox_Striker", new Color(0.18f, 0.1f, 0.07f), 0.05f);
        Material label = Mat("Matchbox_Label", new Color(0.95f, 0.85f, 0.45f), 0.2f);
        Box(root, "Box", Vector3.zero, new Vector3(0.052f, 0.016f, 0.036f), card);
        Box(root, "Striker L", new Vector3(0f, 0f, -0.0182f), new Vector3(0.046f, 0.012f, 0.0006f), striker);
        Box(root, "Striker R", new Vector3(0f, 0f, 0.0182f), new Vector3(0.046f, 0.012f, 0.0006f), striker);
        Box(root, "Label", new Vector3(0f, 0.0082f, 0f), new Vector3(0.03f, 0.0004f, 0.02f), label);
        Finish(root, new Vector3(0.052f, 0.018f, 0.038f), 0.03f, FireStarter.MatchesItem, "Matches", MatchesPerBox,
               $"A box of waterproof matches ({MatchesPerBox}).");
        return Save(root, path);
    }

    static GameObject MakeLighter()
    {
        string path = PrefabDir + "/Lighter.prefab";
        GameObject root = Begin(path, "Lighter");
        // The survival props' lighter model (bits.blend, the same one placed in the prototype scene), if it is there.
        Mesh model = null;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(BitsModel))
            if (o is Mesh m && m.name.ToLowerInvariant() == "lighter") { model = m; break; }
        Material modelMat = AssetDatabase.LoadAssetAtPath<Material>(BitsMaterial);
        if (model != null && modelMat != null)
        {
            var g = new GameObject("Model");
            g.transform.SetParent(root.transform, false);
            g.transform.localScale = Vector3.one * 0.92f;
            g.AddComponent<MeshFilter>().sharedMesh = model;
            g.AddComponent<MeshRenderer>().sharedMaterial = modelMat;
            Bounds b = model.bounds;
            var c = GetOrAdd<BoxCollider>(root); c.center = b.center * 0.92f; c.size = Vector3.Max(b.size * 0.92f, Vector3.one * 0.01f);
            Finish(root, c.size, 0.03f, FireStarter.LighterItem, "Lighter", 1, "A lighter. Lights campfires and torches.");
            root.GetComponent<BoxCollider>().center = b.center * 0.92f;
            return Save(root, path);
        }
        Material body = Mat("Lighter_Body", new Color(0.1f, 0.35f, 0.75f), 0.75f);
        Material metal = Mat("Lighter_Metal", new Color(0.8f, 0.8f, 0.82f), 0.85f, 1f);
        Material dark = Mat("Lighter_Wheel", new Color(0.15f, 0.15f, 0.16f), 0.4f, 1f);
        // Lying down: 70 mm long (X), 12 mm thick (Y), 25 mm wide (Z); the metal head at +X.
        Box(root, "Body", new Vector3(-0.006f, 0f, 0f), new Vector3(0.058f, 0.012f, 0.025f), body);
        Box(root, "Head", new Vector3(0.029f, 0f, 0f), new Vector3(0.012f, 0.0115f, 0.024f), metal);
        Box(root, "Wheel", new Vector3(0.034f, 0f, 0.006f), new Vector3(0.006f, 0.008f, 0.006f), dark);
        Box(root, "Button", new Vector3(0.0255f, 0f, -0.006f), new Vector3(0.008f, 0.009f, 0.008f), dark);
        Finish(root, new Vector3(0.072f, 0.014f, 0.026f), 0.03f, FireStarter.LighterItem, "Lighter", 1,
               "A lighter. Lights campfires and torches.");
        return Save(root, path);
    }

    static void Finish(GameObject root, Vector3 size, float mass, string itemName, string display, int amount, string description)
    {
        var col = GetOrAdd<BoxCollider>(root); col.center = Vector3.zero; col.size = size;
        var rb = GetOrAdd<Rigidbody>(root); rb.mass = mass; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var item = GetOrAdd<InventoryItemObject>(root);
        item.displayName = display; item.itemName = itemName; item.amount = amount;
        item.breakable = false; item.hitShakeAngle = 0f; item.description = description;
    }

    // ---------------------------------------------------------------- items + scene

    static void Item(string name, string description, Sprite icon, GameObject worldPrefab)
    {
        string path = $"{ItemDir}/{name}.asset";
        var d = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
        if (d == null) { d = ScriptableObject.CreateInstance<InventoryItemData>(); AssetDatabase.CreateAsset(d, path); }
        d.itemName = name;
        d.description = description;
        d.consumable = false;
        d.useVerb = "Use";
        if (icon != null) d.icon = icon;
        d.worldPrefab = worldPrefab;
        EditorUtility.SetDirty(d);
    }

    /// <summary>Puts one copy on the ground in front of the player, unless the scene already has this item.</summary>
    static int PlaceInScene(GameObject prefab, string itemName, int index)
    {
        if (prefab == null) return 0;
        foreach (InventoryItemObject o in Object.FindObjectsByType<InventoryItemObject>(FindObjectsInactive.Include))
            if (o.ItemName == itemName || (itemName == "9V Battery" && o.ItemName == "Battery")) return 0;
        var player = Object.FindAnyObjectByType<Cube_Player_Movement>(FindObjectsInactive.Include);
        if (player == null) return 0;
        Transform t = player.transform;
        Vector3 fwd = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        Vector3 p = t.position + fwd * 2f + right * (index - 1) * 0.35f + Vector3.up * 3f;
        if (Physics.Raycast(p, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore) && hit.transform.root != t.root) p = hit.point + Vector3.up * 0.03f;
        else p = t.position + fwd * 2f + right * (index - 1) * 0.35f + Vector3.up * 0.1f;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, t.gameObject.scene);
        go.transform.position = p;
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        Undo.RegisterCreatedObjectUndo(go, "Place " + itemName);
        EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
        return 1;
    }

    // ---------------------------------------------------------------- helpers

    /// An existing prefab is emptied and rebuilt in place, so copies already placed in scenes stay linked.
    static GameObject Begin(string path, string name)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return new GameObject(name);
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        return root;
    }

    static GameObject Save(GameObject root, string path)
    {
        root.transform.localScale = Vector3.one * ItemScale;
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        if (EditorSceneManager.IsPreviewScene(root.scene)) PrefabUtility.UnloadPrefabContents(root);
        else Object.DestroyImmediate(root);
        return saved;
    }

    static void Box(GameObject root, string name, Vector3 pos, Vector3 size, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(root.transform, false);
        g.transform.localPosition = pos;
        g.transform.localScale = size;
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
    }

    static Material Mat(string name, Color c, float smooth, float metal = 0f)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(s);
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c); m.color = c;
        m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
        EditorUtility.SetDirty(m);
        return m;
    }

    static T GetOrAdd<T>(GameObject g) where T : Component => g.TryGetComponent(out T c) ? c : g.AddComponent<T>();

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        Folder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
