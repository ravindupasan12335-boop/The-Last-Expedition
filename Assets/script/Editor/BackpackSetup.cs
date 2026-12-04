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
    const string Fbx = Dir + "/camera.fbx";
    const string MatPath = Dir + "/Backpack.mat";
    const string PrefabPath = Dir + "/Backpack.prefab";

    static BackpackSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Fbx) == null) return;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) Setup();
            FixScenes(false);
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
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);

        // An existing prefab is rebuilt in place, so backpacks already placed in scenes stay linked.
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject("Backpack");
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        root.transform.localScale = Vector3.one;

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.name = "Model";
        inst.transform.SetParent(root.transform, false);
        if (mat != null) foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = mat;

        // Model centred on the root.
        Bounds b = WorldBounds(inst);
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
            if (AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(go)) != Fbx) continue;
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
