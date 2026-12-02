using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Building > Setup Campfire Building
///   1. Fixes the campfire textures: its materials were Built-in "Standard" (pink / wrong in URP). They become
///      URP Lit (base colour, normal, metallic + smoothness made from the roughness map, ambient occlusion);
///      the flames become URP Unlit see-through.
///   2. Makes the building materials in Resources/Building (preview green / red, ghost, ghost highlight) and a wood material.
///   3. Makes the 3 campfire prefabs in Assets/Prefabs/Building:
///        Campfire_Preview = the campfire model only (no colliders), tinted green / red while placing
///        Campfire_Ghost   = 8 stone + 4 stick see-through pieces (GhostSlot) in the campfire's shape
///        Campfire_Final   = the animated campfire (Campfire_anim) with a light; F lights it / puts it out
///   4. Makes the pickups Stick_Item and Stone_Item (F adds "Stick" / "Stone" to the inventory) and the
///      Campfire recipe in Resources/Building/Recipes (shows in the crafting menu, B).
/// Runs by itself once (when the recipe doesn't exist yet). Safe to run again: everything is remade.
/// </summary>
[InitializeOnLoad]
public static class BuildingSetup
{
    const string CampDir = "Assets/Campfire";
    const string PrefabDir = "Assets/Prefabs/Building";
    const string ItemDir = "Assets/Prefabs/WorldObjects";
    const string ResDir = "Assets/Resources/Building";
    const string RecipeDir = ResDir + "/Recipes";
    const string MatDir = "Assets/Building/Materials";
    const string RecipePath = RecipeDir + "/Campfire.asset";
    const string StoneModel = "Assets/Prefabs/WorldObjects/Stone_10_Rock.prefab";
    // Bump when the generated prefabs change, so they are remade by themselves.
    const int SetupVersion = 4;

    static BuildingSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            // One shared settings asset for every grab-able rock.
            if (AssetDatabase.LoadAssetAtPath<RockSettings>("Assets/Resources/RockSettings.asset") == null)
            {
                Folder("Assets/Resources");
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<RockSettings>(), "Assets/Resources/RockSettings.asset");
                AssetDatabase.SaveAssets();
                Debug.Log("Made Assets/Resources/RockSettings (shared hand values + size rules for every rock).");
            }
            var oldFinal = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Campfire_Final.prefab");
            bool finalOutdated = oldFinal != null && oldFinal.transform.Find("Flames") == null;
            bool versionOld = EditorPrefs.GetInt("TLE.BuildingSetupVersion", 0) < SetupVersion;
            if (AssetDatabase.LoadAssetAtPath<BuildRecipe>(RecipePath) == null || !CampfireMaterialsOk() || finalOutdated || versionOld)
            {
                Debug.Log("BuildingSetup: setting up the campfire building (first time)...");
                Setup();
            }
            // The grab-rock prefab must be the holdable size (Rock Settings > Reference Size), or F says "too big".
            FitRockPrefab();

            // Once per scene: sticks and rocks to pick up around the player.
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            string key = "TLE.SticksAndRocksPlaced." + scene.path;
            if (scene.IsValid() && !string.IsNullOrEmpty(scene.path) && !EditorPrefs.GetBool(key, false)
                && Object.FindAnyObjectByType<Cube_Player_Movement>() != null)
            {
                if (PlaceAroundPlayer()) EditorPrefs.SetBool(key, true);
            }
        };
    }

    static bool CampfireMaterialsOk()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(CampDir + "/Campfire_MAT.mat");
        return m == null || (m.shader != null && m.shader.name == "Universal Render Pipeline/Lit");
    }

    [MenuItem("Tools/The Last Expedition/Building/Setup Campfire Building")]
    public static void Setup()
    {
        Folder(PrefabDir); Folder(ResDir); Folder(RecipeDir); Folder(MatDir); Folder(ItemDir);

        // 1. Campfire textures / materials.
        FixCampfireMaterials();

        // 2. Building materials.
        SaveTransparent(ResDir + "/M_PreviewValid.mat", new Color(0.2f, 1f, 0.3f, 0.35f));
        SaveTransparent(ResDir + "/M_PreviewInvalid.mat", new Color(1f, 0.15f, 0.1f, 0.35f));
        SaveTransparent(ResDir + "/M_Ghost.mat", new Color(0.75f, 0.9f, 1f, 0.28f));
        SaveTransparent(ResDir + "/M_GhostHover.mat", new Color(1f, 0.95f, 0.5f, 0.5f));
        SaveTransparent(ResDir + "/M_GhostOutline.mat", new Color(0.8f, 0.92f, 1f, 0.1f));
        Material wood = LitColor(MatDir + "/M_Wood.mat", new Color(0.42f, 0.29f, 0.17f), 0.15f);

        // Stone look: the rock already used in the game.
        Mesh stoneMesh = null; Material stoneMat = null;
        var stonePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StoneModel);
        if (stonePrefab != null)
        {
            var mf = stonePrefab.GetComponentInChildren<MeshFilter>();
            var mr = stonePrefab.GetComponentInChildren<MeshRenderer>();
            if (mf != null) stoneMesh = mf.sharedMesh;
            if (mr != null) stoneMat = mr.sharedMaterial;
        }
        if (stoneMesh == null) stoneMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        if (stoneMat == null) stoneMat = LitColor(MatDir + "/M_Stone.mat", new Color(0.45f, 0.45f, 0.43f), 0.2f);
        Mesh cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");

        // 3. Campfire prefabs.
        var staticModel = AssetDatabase.LoadAssetAtPath<GameObject>(CampDir + "/Campfire.fbx");
        var animModel = AssetDatabase.LoadAssetAtPath<GameObject>(CampDir + "/Campfire_anim.fbx");
        if (staticModel == null || animModel == null) { Debug.LogError("BuildingSetup: Campfire.fbx / Campfire_anim.fbx not found in " + CampDir); return; }

        GameObject final = MakeFinal(animModel);
        GameObject preview = MakePreview(staticModel, out Bounds fireBounds);
        float R = Mathf.Max(0.2f, Mathf.Max(fireBounds.extents.x, fireBounds.extents.z));
        var recipe = AssetDatabase.LoadAssetAtPath<BuildRecipe>(RecipePath);
        GameObject ghost = MakeGhost(final, R, fireBounds.size.y, stoneMesh, stoneMat, cylinder, wood,
                                     Amount(recipe, "Stick", 6), Amount(recipe, "Stone", 10));

        // 4. Pickups + recipe.
        MakePickup("Stick", cylinder, wood, new Vector3(0.045f, 0.35f, 0.045f), Quaternion.Euler(0f, 0f, 90f));
        MakePickup("Stone", stoneMesh, stoneMat, Vector3.zero, Quaternion.identity, 0.16f);

        if (recipe == null) { recipe = ScriptableObject.CreateInstance<BuildRecipe>(); AssetDatabase.CreateAsset(recipe, RecipePath); }
        recipe.kind = BuildRecipe.Kind.Structure;
        recipe.recipeName = "Campfire";
        recipe.category = "Fire";
        recipe.description = "A ring of stones around a stick teepee. Warmth and light; press F on it to light it or put it out.";
        recipe.previewPrefab = preview;
        recipe.ghostPrefab = ghost;
        recipe.finalPrefab = final;
        recipe.snapType = SnapType.None;
        recipe.clearanceHalfSize = new Vector3(R * 0.9f, Mathf.Min(0.5f, fireBounds.size.y * 0.5f), R * 0.9f);
        // Keep the amounts you set (they decide how many pieces the blueprint has).
        recipe.requirements = new[]
        {
            new BuildRecipe.Requirement { itemName = "Stick", amount = Amount(recipe, "Stick", 6) },
            new BuildRecipe.Requirement { itemName = "Stone", amount = Amount(recipe, "Stone", 10) },
        };
        EditorUtility.SetDirty(recipe);
        MakeItemRecipes();
        AssetDatabase.SaveAssets();
        EditorPrefs.SetInt("TLE.BuildingSetupVersion", SetupVersion);
        Debug.Log("BuildingSetup: campfire materials fixed (URP), prefabs in " + PrefabDir + ", recipe in " + RecipePath +
                  ". Press Play, B = crafting menu. Get Sticks / Stones: Stick_Item / Stone_Item prefabs in " + ItemDir +
                  " (or Tools > The Last Expedition > Building > Give 10 Sticks And Stones in Play mode).");
    }

    // ------------------------------------------------------------------ campfire textures

    static void FixCampfireMaterials()
    {
        // Linear data maps must not be sRGB.
        SetTex(CampDir + "/Campfire_MAT_MetallicSmoothness.png", TextureImporterType.Default, false);
        SetTex(CampDir + "/Campfire_MAT_AO.jpg", TextureImporterType.Default, false);
        SetTex(CampDir + "/Campfire_MAT_Normal_JL.jpg", TextureImporterType.NormalMap, false);
        SetTex(CampDir + "/Campfire_fire_MAT_BaseColor_Alpha.png", TextureImporterType.Default, true, true);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        Texture2D normal = Tex("Campfire_MAT_Normal_JL.jpg");
        Texture2D ms = Tex("Campfire_MAT_MetallicSmoothness.png");
        Texture2D ao = Tex("Campfire_MAT_AO.jpg");

        void Wood(string mat, string baseColor)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"{CampDir}/{mat}.mat");
            if (m == null) return;
            m.shader = lit;
            m.SetTexture("_BaseMap", Tex(baseColor));
            m.SetTexture("_MainTex", Tex(baseColor));
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", ms);
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.DisableKeyword("_SPECGLOSSMAP");
            m.SetTexture("_OcclusionMap", ao);
            m.SetFloat("_OcclusionStrength", 1f);
            m.EnableKeyword("_OCCLUSIONMAP");
            m.SetFloat("_Surface", 0f);
            m.renderQueue = -1;
            EditorUtility.SetDirty(m);
        }
        Wood("Campfire_MAT", "Campfire_MAT_BaseColor_01.jpg");        // burnt / glowing wood (lit)
        Wood("Campfire_MAT_nofire", "Campfire_MAT_BaseColor_00.jpg"); // cold

        var fire = AssetDatabase.LoadAssetAtPath<Material>(CampDir + "/Campfire_fire_MAT.mat");
        if (fire != null && unlit != null)
        {
            fire.shader = unlit;
            fire.SetTexture("_BaseMap", Tex("Campfire_fire_MAT_BaseColor_Alpha.png"));
            fire.SetTexture("_MainTex", Tex("Campfire_fire_MAT_BaseColor_Alpha.png"));
            BuildMaterials.SetTransparent(fire, Color.white);
            EditorUtility.SetDirty(fire);
        }
    }

    static Texture2D Tex(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{CampDir}/{file}");

    static void SetTex(string path, TextureImporterType type, bool sRGB, bool alphaTransparency = false)
    {
        if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
        if (ti.textureType == type && ti.sRGBTexture == sRGB && ti.alphaIsTransparency == alphaTransparency) return;
        ti.textureType = type;
        ti.sRGBTexture = sRGB;
        ti.alphaIsTransparency = alphaTransparency;
        ti.SaveAndReimport();
    }

    // ------------------------------------------------------------------ prefabs

    /// <summary>Model instance under a new root, moved so its bottom centre sits on the root's origin.</summary>
    static GameObject ModelUnderRoot(string rootName, GameObject model, out Bounds localBounds)
    {
        var root = new GameObject(rootName);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        inst.transform.SetParent(root.transform, false);
        Bounds b = WorldBounds(inst);
        inst.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
        localBounds = WorldBounds(inst);
        return root;
    }

    static GameObject MakePreview(GameObject model, out Bounds bounds)
    {
        GameObject root = ModelUnderRoot("Campfire_Preview", model, out bounds);
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        BuildMaterials.Paint(root, AssetDatabase.LoadAssetAtPath<Material>(ResDir + "/M_PreviewValid.mat"));
        return Save(root, PrefabDir + "/Campfire_Preview.prefab");
    }

    /// <summary>
    /// The built campfire: the wood/stone model sits on the ground, and the animated flames (Campfire_anim, whose
    /// flame pieces start ~0.4 m below its wood) are a separate "Flames" object lifted up into the wood.
    /// Move "Flames" in the prefab to adjust where the fire burns.
    /// </summary>
    static GameObject MakeFinal(GameObject animModel)
    {
        var staticModel = AssetDatabase.LoadAssetAtPath<GameObject>(CampDir + "/Campfire.fbx");
        GameObject root = ModelUnderRoot("Campfire_Final", staticModel, out Bounds b);
        root.transform.GetChild(0).name = "Wood";

        // Flames: the animated model without its own copy of the wood.
        var flames = (GameObject)PrefabUtility.InstantiatePrefab(animModel);
        PrefabUtility.UnpackPrefabInstance(flames, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        flames.name = "Flames";
        foreach (Transform t in flames.GetComponentsInChildren<Transform>(true))
        {
            if (t == flames.transform || t.name.StartsWith("fire_part")) continue;
            if (t.TryGetComponent(out MeshRenderer mr)) Object.DestroyImmediate(mr);
            if (t.TryGetComponent(out MeshFilter mf)) Object.DestroyImmediate(mf);
        }
        flames.transform.SetParent(root.transform, false);
        flames.transform.localPosition = Vector3.zero;
        flames.transform.localScale = Vector3.one;

        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(CampDir + "/Campfire_controller.controller");
        // How low the flame animation goes (it is a tall column in the asset): sample the whole clip.
        float animBottom = 0.78f;
        if (controller != null && controller.animationClips.Length > 0)
        {
            AnimationClip clip = controller.animationClips[0];
            float lowest = float.MaxValue;
            for (float t = 0f; t <= clip.length; t += clip.length / 60f)
            {
                clip.SampleAnimation(flames, t);
                foreach (Renderer r in flames.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.transform.lossyScale.sqrMagnitude < 1e-8f) continue; // hidden (scaled to 0)
                    lowest = Mathf.Min(lowest, r.bounds.min.y);
                }
            }
            if (lowest < float.MaxValue) animBottom = Mathf.Max(0f, flames.transform.position.y - lowest);
            clip.SampleAnimation(flames, 0f);
        }
        Animator anim = flames.GetComponent<Animator>();
        if (anim == null) anim = flames.AddComponent<Animator>();
        anim.runtimeAnimatorController = controller;
        anim.applyRootMotion = false;

        // Solid stone ring (low, so it blocks you but doesn't look like an invisible wall).
        var box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, Mathf.Min(b.size.y, 0.35f) * 0.5f, 0f);
        box.size = new Vector3(b.size.x * 0.9f, Mathf.Min(b.size.y, 0.35f), b.size.z * 0.9f);

        var fire = root.AddComponent<CampfireObject>();
        fire.flamesRoot = flames.transform;
        fire.flameAnimBottom = animBottom;
        fire.flameAnchor = new Vector3(0f, b.min.y + b.size.y * 0.08f, 0f); // just above the floor of the fire pit
        fire.ApplyFlames();
        fire.litMaterial = AssetDatabase.LoadAssetAtPath<Material>(CampDir + "/Campfire_MAT.mat");
        fire.coldMaterial = AssetDatabase.LoadAssetAtPath<Material>(CampDir + "/Campfire_MAT_nofire.mat");
        return Save(root, PrefabDir + "/Campfire_Final.prefab");
    }

    /// <summary>
    /// The blueprint: a very faint copy of the finished campfire (so you can see what it becomes) and the pieces to
    /// fill: a closed ring of 10 stones around the pit and 6 sticks leaning together in a teepee, sized from the model.
    /// </summary>
    static GameObject MakeGhost(GameObject final, float R, float height, Mesh stoneMesh, Material stoneMat, Mesh cylinder, Material wood,
                                int sticks, int stones)
    {
        var root = new GameObject("Campfire_Ghost");
        var gb = root.AddComponent<GhostBuilding>();
        gb.finalPrefab = final;
        Material ghostMat = AssetDatabase.LoadAssetAtPath<Material>(ResDir + "/M_Ghost.mat");

        // Faint outline of the finished campfire (no collider, not a piece).
        var staticModel = AssetDatabase.LoadAssetAtPath<GameObject>(CampDir + "/Campfire.fbx");
        GameObject outlineRoot = ModelUnderRoot("tmp", staticModel, out _);
        Transform outline = outlineRoot.transform.GetChild(0);
        outline.name = "Outline";
        outline.SetParent(root.transform, true);
        Object.DestroyImmediate(outlineRoot);
        foreach (Collider c in outline.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        BuildMaterials.Paint(outline.gameObject, AssetDatabase.LoadAssetAtPath<Material>(ResDir + "/M_GhostOutline.mat"));

        // 10 stones in a closed ring around the pit, a bit flattened like the model's stones.
        stones = Mathf.Max(1, stones);
        float ring = R * 0.86f;
        float stoneSize = 2f * Mathf.PI * ring / stones * 0.95f;   // neighbours just touch
        Vector3 ms = stoneMesh.bounds.size;
        float meshSize = Mathf.Max(ms.x, ms.z);
        float sScale = stoneSize / Mathf.Max(0.0001f, meshSize);
        for (int i = 0; i < stones; i++)
        {
            float a = i * Mathf.PI * 2f / stones;
            var go = Slot(root, $"Stone {i + 1}", stoneMesh, ghostMat, "Stone", stoneMat);
            Vector3 scale = new Vector3(sScale, sScale * 0.6f, sScale);
            go.transform.localScale = scale;
            go.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg + 90f, 0f); // long side along the ring
            go.transform.localPosition = new Vector3(Mathf.Cos(a) * ring, -stoneMesh.bounds.min.y * scale.y, Mathf.Sin(a) * ring);
        }

        // 6 sticks leaning together over the pit (teepee).
        sticks = Mathf.Max(1, sticks);
        float topY = height * 0.92f;
        float baseR = R * 0.55f;
        float thick = Mathf.Max(0.025f, R * 0.07f);
        for (int i = 0; i < sticks; i++)
        {
            float a = (i + 0.5f) * Mathf.PI * 2f / sticks;
            Vector3 outDir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 bottom = outDir * baseR + Vector3.up * thick * 0.5f;
            Vector3 top = new Vector3(0f, topY, 0f) - outDir * R * 0.08f; // cross a little at the top
            var go = Slot(root, $"Stick {i + 1}", cylinder, ghostMat, "Stick", wood);
            Vector3 dir = top - bottom;
            go.transform.localPosition = (bottom + top) * 0.5f;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
            go.transform.localScale = new Vector3(thick, dir.magnitude * 0.5f, thick); // built-in cylinder is 2 high
        }
        return Save(root, PrefabDir + "/Campfire_Ghost.prefab");
    }

    static GameObject Slot(GameObject root, string name, Mesh mesh, Material ghostMat, string item, Material solid)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = ghostMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var box = go.AddComponent<BoxCollider>();
        box.center = mesh.bounds.center;
        box.size = mesh.bounds.size * 1.2f; // a bit bigger: easier to aim at
        box.isTrigger = true;                 // walk through the blueprint
        var slot = go.AddComponent<GhostSlot>();
        slot.requiredItemID = item;
        slot.solidMaterial = solid;
        return go;
    }

    /// <summary>An inventory pickup (F adds it to the count): Stick_Item / Stone_Item.</summary>
    static void MakePickup(string item, Mesh mesh, Material mat, Vector3 scale, Quaternion rot, float maxSize = 0f)
    {
        var root = new GameObject(item);
        var model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        model.AddComponent<MeshRenderer>().sharedMaterial = mat;
        if (maxSize > 0f)
        {
            float s = Mathf.Max(mesh.bounds.size.x, Mathf.Max(mesh.bounds.size.y, mesh.bounds.size.z));
            scale = Vector3.one * (maxSize / Mathf.Max(0.0001f, s));
        }
        model.transform.localScale = scale;
        model.transform.localRotation = rot;
        Bounds b = WorldBounds(model);
        model.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
        var mc = model.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;
        mc.convex = true;

        var obj = root.AddComponent<InventoryItemObject>();
        obj.displayName = item;
        obj.itemName = item;
        obj.breakable = false;
        obj.hitShakeAngle = 0f;
        obj.paintSpacing = 0.3f;
        obj.paintRandomTilt = 20f;
        obj.paintScaleRange = new Vector2(0.85f, 1.15f);
        if (root.TryGetComponent(out Rigidbody rb)) rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        Save(root, $"{ItemDir}/{item}_Item.prefab");
    }

    static GameObject Save(GameObject root, string path)
    {
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    /// <summary>Scales the Stone_10_Rock prefab's model so its biggest side is the Rock Settings Reference Size.</summary>
    [MenuItem("Tools/The Last Expedition/Building/Fit Grab Rock Prefab To Reference Size")]
    static void FitRockPrefab()
    {
        var settings = AssetDatabase.LoadAssetAtPath<RockSettings>("Assets/Resources/RockSettings.asset");
        if (settings == null || AssetDatabase.LoadAssetAtPath<GameObject>(StoneModel) == null) return;
        GameObject root = PrefabUtility.LoadPrefabContents(StoneModel);
        try
        {
            Transform model = root.transform.Find("Model");
            Bounds b = WorldBounds(root);
            float size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (model == null || size <= 0f || Mathf.Abs(size - settings.referenceSize) < settings.referenceSize * 0.05f) return;
            float k = settings.referenceSize / size;
            // Scale around the root (its origin is the rock's bottom centre), so it still sits on the ground.
            model.localScale *= k;
            model.localPosition *= k;
            PrefabUtility.SaveAsPrefabAsset(root, StoneModel);
            Debug.Log($"BuildingSetup: Stone_10_Rock was {size:0.00} m, now {settings.referenceSize:0.00} m (the size you can hold). " +
                      "Rocks placed from it in the scene follow; rocks you scaled yourself keep their size.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static int Amount(BuildRecipe r, string item, int fallback)
    {
        if (r == null || r.requirements == null) return fallback;
        foreach (BuildRecipe.Requirement q in r.requirements)
            if (q != null && string.Equals(q.itemName, item, System.StringComparison.OrdinalIgnoreCase)) return Mathf.Max(1, q.amount);
        return fallback;
    }

    /// <summary>Remakes the campfire blueprint so its stone / stick pieces match the recipe's amounts.</summary>
    public static void RebuildCampfireGhost(BuildRecipe recipe)
    {
        var staticModel = AssetDatabase.LoadAssetAtPath<GameObject>(CampDir + "/Campfire.fbx");
        var stonePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StoneModel);
        if (recipe == null || staticModel == null || recipe.finalPrefab == null) return;
        Mesh stoneMesh = stonePrefab != null && stonePrefab.GetComponentInChildren<MeshFilter>() != null
            ? stonePrefab.GetComponentInChildren<MeshFilter>().sharedMesh : Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        Material stoneMat = stonePrefab != null && stonePrefab.GetComponentInChildren<MeshRenderer>() != null
            ? stonePrefab.GetComponentInChildren<MeshRenderer>().sharedMaterial : LitColor(MatDir + "/M_Stone.mat", new Color(0.45f, 0.45f, 0.43f), 0.2f);
        Material wood = LitColor(MatDir + "/M_Wood.mat", new Color(0.42f, 0.29f, 0.17f), 0.15f);
        GameObject tmp = ModelUnderRoot("tmp", staticModel, out Bounds b);
        Object.DestroyImmediate(tmp);
        float R = Mathf.Max(0.2f, Mathf.Max(b.extents.x, b.extents.z));
        recipe.ghostPrefab = MakeGhost(recipe.finalPrefab, R, b.size.y, stoneMesh, stoneMat, Resources.GetBuiltinResource<Mesh>("Cylinder.fbx"), wood,
                                       Amount(recipe, "Stick", 6), Amount(recipe, "Stone", 10));
        EditorUtility.SetDirty(recipe);
        AssetDatabase.SaveAssets();
        Debug.Log($"Campfire blueprint rebuilt: {Amount(recipe, "Stick", 6)} sticks, {Amount(recipe, "Stone", 10)} stones.");
    }

    // ------------------------------------------------------------------ item recipes (crafted in hand)

    const string SpearPrefab = ItemDir + "/Spear.prefab";
    const string AxePrefab = "Assets/3d-mesh/Weapons/Axe/Axe.prefab";

    /// <summary>Axe and Spear recipes (made once; your changes to them are kept).</summary>
    static void MakeItemRecipes()
    {
        // The spear only exists in the scene: save a copy of it as a prefab for crafting.
        if (AssetDatabase.LoadAssetAtPath<GameObject>(SpearPrefab) == null)
        {
            SpearObject spear = Object.FindAnyObjectByType<SpearObject>(FindObjectsInactive.Include);
            if (spear != null)
            {
                GameObject copy = Object.Instantiate(spear.gameObject);
                copy.name = "Spear";
                copy.transform.SetParent(null, true);
                PrefabUtility.SaveAsPrefabAsset(copy, SpearPrefab);
                Object.DestroyImmediate(copy);
                Debug.Log("BuildingSetup: saved the scene's spear as " + SpearPrefab + " (for crafting).");
            }
        }
        MakeItemRecipe("Axe", "Tools", "A stone axe for chopping trees.", AxePrefab, 5f,
            new BuildRecipe.Requirement { itemName = "Stick", amount = 2 }, new BuildRecipe.Requirement { itemName = "Stone", amount = 2 });
        MakeItemRecipe("Spear", "Weapons", "A sharpened spear for hunting and fishing. Hold G to throw.", SpearPrefab, 5f,
            new BuildRecipe.Requirement { itemName = "Stick", amount = 2 }, new BuildRecipe.Requirement { itemName = "Stone", amount = 1 });
        AssetDatabase.SaveAssets();
    }

    static void MakeItemRecipe(string name, string category, string description, string prefabPath, float time, params BuildRecipe.Requirement[] needs)
    {
        string path = $"{RecipeDir}/{name}.asset";
        if (AssetDatabase.LoadAssetAtPath<BuildRecipe>(path) != null) return; // keep your edits
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) { Debug.LogWarning($"BuildingSetup: no {name} prefab at {prefabPath} - recipe not made yet."); return; }
        var r = ScriptableObject.CreateInstance<BuildRecipe>();
        r.kind = BuildRecipe.Kind.Item;
        r.recipeName = name;
        r.category = category;
        r.description = description;
        r.resultPrefab = prefab;
        r.craftTime = time;
        r.requirements = needs;
        AssetDatabase.CreateAsset(r, path);
    }

    /// <summary>Select any tool / weapon / item prefab and make a crafting recipe for it (opens it to set the needs).</summary>
    [MenuItem("Tools/The Last Expedition/Building/Make Crafting Recipe From Selected Prefab")]
    static void MakeRecipeFromSelection()
    {
        var prefab = Selection.activeObject as GameObject;
        if (prefab != null && !AssetDatabase.Contains(prefab)) prefab = PrefabUtility.GetCorrespondingObjectFromSource(prefab);
        if (prefab == null) { Debug.LogWarning("Select a prefab (in the Project window or a prefab instance in the scene) first."); return; }
        Folder(RecipeDir);
        bool structure = prefab.GetComponentInChildren<IInteractable>(true) == null; // can't be picked up = a structure
        var r = ScriptableObject.CreateInstance<BuildRecipe>();
        r.kind = structure ? BuildRecipe.Kind.Structure : BuildRecipe.Kind.Item;
        r.recipeName = ObjectNames.NicifyVariableName(prefab.name.Replace("_", " "));
        r.category = structure ? "Structures" : "Tools";
        r.resultPrefab = structure ? null : prefab;
        r.finalPrefab = structure ? prefab : null;
        r.previewPrefab = structure ? prefab : null;
        r.craftTime = 5f;
        r.requirements = new[] { new BuildRecipe.Requirement { itemName = "Stick", amount = 1 } };
        string path = AssetDatabase.GenerateUniqueAssetPath($"{RecipeDir}/{prefab.name}.asset");
        AssetDatabase.CreateAsset(r, path);
        AssetDatabase.SaveAssets();
        Selection.activeObject = r;
        EditorGUIUtility.PingObject(r);
        Debug.Log($"Made crafting recipe {path} ({r.kind}). Set what it needs and the craft time in the Inspector." +
                  (structure ? " Structures also need a Ghost prefab with GhostSlot pieces." : ""));
    }

    [MenuItem("Tools/The Last Expedition/Building/Make Crafting Recipe From Selected Prefab", true)]
    static bool CanMakeRecipe() => Selection.activeObject is GameObject;

    // ------------------------------------------------------------------ test helpers

    [MenuItem("Tools/The Last Expedition/Building/Give 10 Sticks And Stones")]
    static void Give()
    {
        var counter = Object.FindAnyObjectByType<InventoryItemCounter>();
        if (counter == null) { Debug.LogWarning("No InventoryItemCounter on the player."); return; }
        counter.AddItem("Stick", 10);
        counter.AddItem("Stone", 10);
        Debug.Log("Gave 10 Sticks and 10 Stones.");
    }

    [MenuItem("Tools/The Last Expedition/Building/Give 10 Sticks And Stones", true)]
    static bool CanGive() => EditorApplication.isPlaying;

    [MenuItem("Tools/The Last Expedition/Building/Place Sticks And Stones In Front Of Scene View")]
    static void PlaceResources()
    {
        var stick = AssetDatabase.LoadAssetAtPath<GameObject>(ItemDir + "/Stick_Item.prefab");
        var stone = AssetDatabase.LoadAssetAtPath<GameObject>(ItemDir + "/Stone_Item.prefab");
        SceneView sv = SceneView.lastActiveSceneView;
        if (stick == null || stone == null || sv == null) { Debug.LogWarning("Run Setup Campfire Building first, and have a Scene view open."); return; }
        Transform cam = sv.camera.transform;
        Vector3 origin = cam.position + cam.forward * 4f;
        if (Physics.Raycast(origin + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f)) origin = hit.point;
        var parent = new GameObject("Sticks And Stones");
        Undo.RegisterCreatedObjectUndo(parent, "Place Sticks And Stones");
        parent.transform.position = origin;
        for (int i = 0; i < 12; i++)
        {
            GameObject prefab = i % 2 == 0 ? stick : stone;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
            Vector2 r = Random.insideUnitCircle * 1.5f;
            go.transform.position = origin + new Vector3(r.x, 0.05f, r.y);
            go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        }
        Selection.activeGameObject = parent;
        Debug.Log("Placed 6 sticks and 6 stones. Save the scene to keep them.");
    }

    /// <summary>Scatters sticks, small stones and grab-able rocks on the ground around the player.</summary>
    [MenuItem("Tools/The Last Expedition/Building/Place Sticks And Rocks Around Player")]
    static void PlaceAroundPlayerMenu() => PlaceAroundPlayer();

    static bool PlaceAroundPlayer()
    {
        var stick = AssetDatabase.LoadAssetAtPath<GameObject>(ItemDir + "/Stick_Item.prefab");
        var stone = AssetDatabase.LoadAssetAtPath<GameObject>(ItemDir + "/Stone_Item.prefab");
        var rock = AssetDatabase.LoadAssetAtPath<GameObject>(StoneModel);
        var player = Object.FindAnyObjectByType<Cube_Player_Movement>();
        if (stick == null || stone == null || player == null)
        {
            Debug.LogWarning("Place Sticks And Rocks: needs the Stick_Item / Stone_Item prefabs (Setup Campfire Building) and a player in the scene.");
            return false;
        }

        var parent = new GameObject("Sticks And Rocks");
        Undo.RegisterCreatedObjectUndo(parent, "Place Sticks And Rocks");
        Vector3 origin = player.transform.position;
        parent.transform.position = origin;
        var rng = new System.Random(1234);
        int made = 0;

        void Put(GameObject prefab, int count, float minR, float maxR)
        {
            if (prefab == null) return;
            for (int i = 0; i < count; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = Mathf.Lerp(minR, maxR, (float)rng.NextDouble());
                Vector3 p = origin + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                // Ground under that spot (not the player, not other loose items).
                float groundY = origin.y;
                RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * 30f, Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance)); // topmost first
                foreach (RaycastHit h in hits)
                {
                    if (h.collider.transform.IsChildOf(player.transform)) continue;
                    if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue;
                    groundY = h.point.y;
                    break;
                }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
                go.transform.position = new Vector3(p.x, groundY + 0.02f, p.z);
                go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                made++;
            }
        }
        Put(stick, 12, 3f, 10f);
        Put(stone, 10, 3f, 10f);
        Put(rock, 4, 4f, 9f);   // the bigger rocks you grab into your hand (they also fill campfire stones)

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(parent.scene);
        Selection.activeGameObject = parent;
        Debug.Log($"Placed {made} sticks / stones / rocks around the player (under 'Sticks And Rocks'). Save the scene to keep them.", parent);
        return true;
    }

    // ------------------------------------------------------------------ helpers

    static void SaveTransparent(string path, Color color)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = BuildMaterials.MakeTransparent(color);
            AssetDatabase.CreateAsset(m, path);
        }
        else BuildMaterials.SetTransparent(m, color);
        EditorUtility.SetDirty(m);
    }

    static Material LitColor(string path, Color color, float smoothness)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        Directory.CreateDirectory(path);
        AssetDatabase.Refresh();
    }

    static Bounds WorldBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }
}
