using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Backpack
///   Makes (or remakes) Assets/Pickups/backpack/Backpack.prefab: the backpack model with its material, a collider,
///   a Rigidbody, the Backpack Object script (F picks it up and unlocks hand slots 5-8) and a Story Item.
/// Tools > The Last Expedition > World Objects > Fix Backpacks In Open Scenes
///   Any backpack model (camera.fbx) dragged straight into a scene gets the same scripts, so F works on it.
/// Both also run once by themselves after scripts compile, if something is missing.
/// </summary>
[InitializeOnLoad]
public static class BackpackSetup
{
    const string Dir = "Assets/Pickups/backpack";
    const string OldFbx = Dir + "/camera.fbx";                 // the first backpack model
    const string Fbx = Dir + "/NewModel/Backpack_New.obj";     // the backpack model in use
    const string MatPath = Dir + "/NewModel/Backpack_New.mat";
    const string BaseColorPath = Dir + "/NewModel/Backpack_New_BaseColor.png";
    const string NormalPath = Dir + "/NewModel/Backpack_New_Normal.png";
    const string MetallicPath = Dir + "/NewModel/Backpack_New_MetallicSmoothness.png";   // metallic in RGB, smoothness in A
    const float PrefabHeight = 0.6f;                          // the new model comes in ~1.9 m tall
    const string PrefabPath = Dir + "/Backpack.prefab";

    static BackpackSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Fbx) == null) return;
            EnsureMaterial();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null || !PrefabUsesNewModel()) Setup();
            FixScenes(false);
            ReplaceOldModels(false);
            UpdateOldTexts();
        };
    }

    /// <summary>Backpacks made when the backpack gave hand slots 5-8 still say so: give them the new texts.</summary>
    static void UpdateOldTexts()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        bool prefabOld = prefab != null && prefab.TryGetComponent(out BackpackObject pp) && IsOld(pp);
        if (prefabOld) Setup();
        foreach (BackpackObject b in Object.FindObjectsByType<BackpackObject>(FindObjectsInactive.Include))
        {
            if (EditorUtility.IsPersistent(b) || !IsOld(b)) continue;
            Undo.RecordObject(b, "Backpack texts");
            if (b.TryGetComponent(out StoryItem st)) Undo.RecordObject(st, "Backpack texts");
            Configure(b.gameObject);
            EditorSceneManager.MarkSceneDirty(b.gameObject.scene);
            Debug.Log($"BackpackSetup: updated the texts on '{b.name}' (save the scene).", b);
        }
    }

    static bool IsOld(BackpackObject b) =>
        (b.foundMessage != null && b.foundMessage.Contains("5-8")) ||
        (b.TryGetComponent(out StoryItem s) && s.description != null && s.description.Contains("5-8"));
    [MenuItem("Tools/The Last Expedition/World Objects/Setup Backpack")]
    public static void Setup()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        if (model == null) { Debug.LogError("BackpackSetup: missing " + Fbx); return; }
        var mat = EnsureMaterial();

        // An existing prefab is rebuilt in place, so backpacks already placed in scenes stay linked.
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject("Backpack");
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        root.transform.localScale = Vector3.one;

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.name = "Model";
        inst.transform.SetParent(root.transform, false);
        if (mat != null) foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = mat;

        // The new model is far too big: scaled to a backpack's size, then centred on the root.
        Bounds b = WorldBounds(inst);
        if (b.size.y > 0.001f) inst.transform.localScale = Vector3.one * (PrefabHeight / b.size.y);
        b = WorldBounds(inst);
        inst.transform.localPosition = -(b.center - root.transform.position);

        var col = Get<BoxCollider>(root);
        col.center = Vector3.zero;
        col.size = b.size;
        Configure(root);

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        if (EditorSceneManager.IsPreviewScene(root.scene)) PrefabUtility.UnloadPrefabContents(root);
        else Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"BackpackSetup: made {PrefabPath} (size {b.size.ToString("F2")} m). Drag it into the scene; F picks it up.");
    }

    [MenuItem("Tools/The Last Expedition/World Objects/Fix Backpacks In Open Scenes")]
    static void FixScenesMenu() => FixScenes(true);

    /// <summary>Backpack models placed straight from the FBX get a collider and the Backpack Object script.</summary>
    static void FixScenes(bool report)
    {
        int fixedCount = 0;
        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include))
        {
            if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go)) continue;
            string src = AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(go));
            if (src != Fbx && src != OldFbx) continue;
            if (go.GetComponentInParent<BackpackObject>(true) != null) continue;   // already inside a backpack

            Undo.RegisterFullObjectHierarchyUndo(go, "Fix Backpack");
            if (go.GetComponentInChildren<Collider>(true) == null)
            {
                Bounds b = WorldBounds(go);
                var box = Undo.AddComponent<BoxCollider>(go);
                Vector3 s = go.transform.lossyScale;
                box.center = go.transform.InverseTransformPoint(b.center);
                box.size = new Vector3(b.size.x / Mathf.Max(0.0001f, Mathf.Abs(s.x)),
                                       b.size.y / Mathf.Max(0.0001f, Mathf.Abs(s.y)),
                                       b.size.z / Mathf.Max(0.0001f, Mathf.Abs(s.z)));
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat != null)
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                    if (r.sharedMaterial != mat) { Undo.RecordObject(r, "Fix Backpack"); r.sharedMaterial = mat; }
            Configure(go);
            EditorSceneManager.MarkSceneDirty(go.scene);
            fixedCount++;
            Debug.Log($"BackpackSetup: '{go.name}' in scene '{go.scene.name}' is now a Backpack pickup (save the scene).", go);
        }
        if (report && fixedCount == 0) Debug.Log("BackpackSetup: no backpack models without the Backpack Object script in the open scenes.");
    }

    static bool PrefabUsesNewModel()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        return prefab != null && !UsesOldModel(prefab);
    }

    /// <summary>True if any mesh under it comes from the first backpack model (camera.fbx).</summary>
    static bool UsesOldModel(GameObject g)
    {
        foreach (MeshFilter f in g.GetComponentsInChildren<MeshFilter>(true))
            if (f.sharedMesh != null && AssetDatabase.GetAssetPath(f.sharedMesh) == OldFbx) return true;
        foreach (SkinnedMeshRenderer r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.sharedMesh != null && AssetDatabase.GetAssetPath(r.sharedMesh) == OldFbx) return true;
        return false;
    }

    /// <summary>URP Lit material for the new model: colour, normal map, metallic (RGB) + smoothness (A).</summary>
    static Material EnsureMaterial()
    {
        SetImporter(NormalPath, t => { t.textureType = TextureImporterType.NormalMap; });
        SetImporter(MetallicPath, t => { t.sRGBTexture = false; t.alphaSource = TextureImporterAlphaSource.FromInput; });
        SetImporter(BaseColorPath, t => { t.sRGBTexture = true; });

        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat != null) return mat;
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) { Debug.LogError("BackpackSetup: URP Lit shader not found"); return null; }
        mat = new Material(lit) { name = "Backpack_New" };
        var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BaseColorPath);
        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath);
        var metal = AssetDatabase.LoadAssetAtPath<Texture2D>(MetallicPath);
        mat.SetTexture("_BaseMap", baseTex);
        mat.SetTexture("_MainTex", baseTex);
        mat.SetColor("_BaseColor", Color.white);
        if (normal != null) { mat.SetTexture("_BumpMap", normal); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP"); }
        if (metal != null)
        {
            mat.SetTexture("_MetallicGlossMap", metal);
            mat.SetFloat("_Metallic", 1f);
            mat.SetFloat("_Smoothness", 1f);                 // scales the map's smoothness
            mat.SetFloat("_SmoothnessTextureChannel", 0f);   // smoothness from the metallic map's alpha
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        AssetDatabase.CreateAsset(mat, MatPath);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static void SetImporter(string path, System.Action<TextureImporter> set)
    {
        if (!(AssetImporter.GetAtPath(path) is TextureImporter t)) return;
        var before = EditorJsonUtility.ToJson(t);
        set(t);
        if (EditorJsonUtility.ToJson(t) != before) t.SaveAndReimport();
    }

    [MenuItem("Tools/The Last Expedition/World Objects/Replace Old Backpack Models In Open Scenes")]
    static void ReplaceOldModelsMenu() => ReplaceOldModels(true);

    /// <summary>
    /// Backpacks in the open scenes that still show the first model (camera.fbx) are swapped for the Backpack
    /// prefab (new model) at the same place, rotation and size. Their texts and pickup sound are kept.
    /// </summary>
    static void ReplaceOldModels(bool report)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null || UsesOldModel(prefab)) return;
        int count = 0;
        foreach (BackpackObject old in Object.FindObjectsByType<BackpackObject>(FindObjectsInactive.Include))
        {
            if (EditorUtility.IsPersistent(old) || !UsesOldModel(old.gameObject)) continue;
            GameObject o = old.gameObject;
            Bounds ob = WorldBounds(o);

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, o.scene);
            Undo.RegisterCreatedObjectUndo(go, "Replace Backpack");
            go.name = o.name;
            go.transform.SetParent(o.transform.parent, false);
            go.transform.SetSiblingIndex(o.transform.GetSiblingIndex());
            // The old FBX root carries its import rotation (-90 on X); the new model stands up by itself.
            Quaternion rot = o.transform.rotation;
            var oldAsset = PrefabUtility.GetCorrespondingObjectFromSource(o) as GameObject;
            if (oldAsset != null && AssetDatabase.GetAssetPath(oldAsset) == OldFbx) rot *= Quaternion.Inverse(oldAsset.transform.localRotation);
            go.transform.SetPositionAndRotation(o.transform.position, rot);
            go.transform.localScale = Vector3.one;
            Bounds nb = WorldBounds(go);
            float oldSize = Mathf.Max(ob.size.x, ob.size.y, ob.size.z), newSize = Mathf.Max(nb.size.x, nb.size.y, nb.size.z);
            if (oldSize > 0.001f && newSize > 0.001f) go.transform.localScale = Vector3.one * (oldSize / newSize);
            // Sits where the old one sat: same bottom, same centre.
            nb = WorldBounds(go);
            go.transform.position += new Vector3(ob.center.x - nb.center.x, ob.min.y - nb.min.y, ob.center.z - nb.center.z);
            go.SetActive(o.activeSelf);

            var pack = go.GetComponent<BackpackObject>();
            Undo.RecordObject(pack, "Replace Backpack");
            pack.foundMessage = old.foundMessage;
            pack.pickupSound = old.pickupSound;
            if (o.TryGetComponent(out StoryItem os) && go.TryGetComponent(out StoryItem ns))
            {
                Undo.RecordObject(ns, "Replace Backpack");
                ns.description = os.description;
                ns.order = os.order;
            }

            Undo.DestroyObjectImmediate(o);
            EditorSceneManager.MarkSceneDirty(go.scene);
            count++;
            Debug.Log($"BackpackSetup: '{go.name}' in scene '{go.scene.name}' now uses the new backpack model (save the scene).", go);
        }
        if (report && count == 0) Debug.Log("BackpackSetup: no backpacks with the old model in the open scenes.");
    }

    static void Configure(GameObject g)
    {
        var rb = Get<Rigidbody>(g);
        rb.mass = 1.5f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var pack = Get<BackpackObject>(g);
        pack.displayName = "Backpack";
        pack.breakable = false;
        pack.hitShakeAngle = 0f;
        pack.description = "A worn tactical backpack. Room for far more than your hands can carry.";
        if (string.IsNullOrWhiteSpace(pack.foundMessage) || pack.foundMessage.Contains("5-8")) pack.foundMessage = BackpackObject.DefaultFoundMessage;
        var story = Get<StoryItem>(g);   // listed under STORY ITEMS, can't be dropped
        story.storyName = "Backpack";
        story.order = 1;
        story.canBeDropped = false;
        if (string.IsNullOrWhiteSpace(story.description) || story.description.Contains("5-8"))
            story.description = "A worn tactical backpack with straps and pouches everywhere.\n\nWith it you have a bag: carry far more than your 4 hand slots.";
        EditorUtility.SetDirty(g);
    }

    static Bounds WorldBounds(GameObject g)
    {
        Bounds b = new Bounds(g.transform.position, Vector3.one * 0.3f);
        bool first = true;
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
        {
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    static T Get<T>(GameObject g) where T : Component => g.TryGetComponent(out T c) ? c : Undo.AddComponent<T>(g);
}
