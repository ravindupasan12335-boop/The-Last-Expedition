using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Fire Torch And Story Notes
/// Makes (or remakes) two prefabs from the models in Assets/3d-mesh:
///   Assets/Prefabs/WorldObjects/FireTorch_Tool.prefab  (FireTorch.fbx)
///       Torch Object + Liftable Object (F into your hand / a hotbar slot, G drop / throw).
///       A fire particle effect + light at its head. It starts OUT: light it at a burning campfire
///       (hold it, F on the fire, or hold it into the flames). Rain puts it out.
///   Assets/Prefabs/WorldObjects/StoryNotes_Note.prefab (StoryNote_Single.fbx: one sheet)
///       Note Object + Story Item: F picks the note up and shows their story text; read again in STORY ITEMS.
/// Runs once by itself after scripts compile if a prefab is missing. Safe to run again (rebuilt in place).
/// </summary>
[InitializeOnLoad]
public static class FireTorchAndNotesSetup
{
    const string TorchDir = "Assets/3d-mesh/FireTorch";
    const string NotesDir = "Assets/3d-mesh/StoryNotes";
    // One sheet (sheet 6 of the 20-paper pile StoryNotes.fbx: a full page of handwriting), UVs already fixed.
    const string NotesModel = NotesDir + "/StoryNote_Single.fbx";
    const string PrefabDir = "Assets/Prefabs/WorldObjects";
    const string TorchPrefab = PrefabDir + "/FireTorch_Tool.prefab";
    const string NotesPrefab = PrefabDir + "/StoryNotes_Note.prefab";
    const string FlamesPrefab = "Assets/UnityTechnologies/ParticlePack/EffectExamples/Fire & Explosion Effects/Prefabs/TinyFlames.prefab";

    static FireTorchAndNotesSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool torchMissing = AssetDatabase.LoadAssetAtPath<GameObject>(TorchPrefab) == null && AssetDatabase.LoadAssetAtPath<GameObject>(TorchDir + "/FireTorch.fbx") != null;
            bool notesMissing = AssetDatabase.LoadAssetAtPath<GameObject>(NotesPrefab) == null && AssetDatabase.LoadAssetAtPath<GameObject>(NotesModel) != null;
            if (torchMissing || notesMissing) Setup();
        };
    }

    [MenuItem("Tools/The Last Expedition/World Objects/Setup Fire Torch And Story Notes")]
    public static void Setup()
    {
        System.IO.Directory.CreateDirectory(PrefabDir);
        string a = MakeTorch();
        string b = MakeNotes();
        AssetDatabase.SaveAssets();
        Debug.Log($"FireTorchAndNotesSetup: {a}  |  {b}");
    }

    // ------------------------------------------------------------------ torch

    static string MakeTorch()
    {
        Material mat = MakeMaterial(TorchDir, "FireTorch");
        GameObject model = PrepareModel(TorchDir + "/FireTorch.fbx");
        if (model == null) return "no FireTorch.fbx";

        GameObject root = Begin(TorchPrefab, "Torch", model, mat, out Bounds b);
        var torch = Get<TorchObject>(root);   // also adds Rigidbody + Liftable Object
        CallReset(torch);
        torch.displayName = "Torch";
        torch.description = "A wooden torch wrapped in oily cloth. Light it at a campfire - rain puts it out.";
        torch.litOnStart = false;            // always has to be lit by hand at a fire
        torch.lightOnlyFromFire = true;
        torch.goesOutInRain = true;
        torch.lightAtTop = false;
        torch.intensity = 2.5f;
        torch.range = 9f;
        torch.burnTime = 0f;

        // Flame + light at the head.
        Vector3 head = new Vector3(0f, b.size.y - 0.02f, 0f);
        torch.lightOffset = head + Vector3.up * 0.08f;
        Transform old = root.transform.Find("Flame");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        torch.flameEffect = MakeFlame(root.transform, head);
        // Starting values for the "Flame Particles" section (tune them on the prefab afterwards).
        torch.controlFlameParticles = true;
        torch.flamePosition = head;
        torch.flameAlwaysUp = true;
        torch.flameFollowsTorch = true;
        torch.flameScale = 1f;
        torch.flameSize = new Vector2(0.09f, 0.16f);
        torch.flameLifetime = new Vector2(0.4f, 0.65f);
        torch.flameSpeed = new Vector2(0.08f, 0.2f);
        torch.flameRate = 22f;
        torch.flameRadius = 0.025f;
        torch.flameSpread = 6f;
        torch.flameColor = new Color(1f, 0.45f, 0.2f);
        torch.flameGlow = 3f;
        torch.flameTurbulence = 0.05f;
        torch.flameMaxParticles = 60;
        torch.ApplyFlameSettings();

        var liftable = root.GetComponent<LiftableObject>();
        liftable.objectName = "Torch";
        liftable.holdInHand = true;
        liftable.weight = 1f;

        var rb = root.GetComponent<Rigidbody>();
        rb.mass = 0.8f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;   // thin: don't fall through the ground

        return Save(root, TorchPrefab, b);
    }

    /// <summary>The Particle Pack's TinyFlames at the torch head; the torch sizes and shapes it.</summary>
    static GameObject MakeFlame(Transform parent, Vector3 localPos)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(FlamesPrefab);
        GameObject flame;
        if (src != null)
        {
            flame = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(flame, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }
        else
        {
            flame = new GameObject("Flame", typeof(ParticleSystem));   // fallback: a plain particle fire
            var r = flame.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
        }
        flame.name = "Flame";
        flame.transform.SetParent(parent, false);
        flame.transform.localPosition = localPos;
        // Size, shape, speed etc. come from the torch's "Flame Particles" settings (TorchObject.ApplyFlameSettings).
        foreach (ParticleSystem ps in flame.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = ps.main;
            main.prewarm = true;
        }
        foreach (Light l in flame.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l);   // the torch has its own light
        flame.SetActive(false);   // shown only while lit
        return flame;
    }

    // ------------------------------------------------------------------ notes

    static string MakeNotes()
    {
        Material mat = MakeMaterial(NotesDir, "StoryNotes");
        // Paper is not metal: the exported MetallicSmoothness map has metallic = 1 everywhere, which turns
        // the notes into dark shiny metal in Unity. Use plain matte paper values instead.
        mat.SetTexture("_MetallicGlossMap", null); mat.DisableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Smoothness", 0.15f);
        EditorUtility.SetDirty(mat);
        GameObject model = PrepareModel(NotesModel);
        FixCollapsedUVs(NotesModel);
        model = AssetDatabase.LoadAssetAtPath<GameObject>(NotesModel);
        if (model == null) return "no " + NotesModel;

        GameObject root = Begin(NotesPrefab, "Story Notes", model, mat, out Bounds b);
        // Thin paper: one flat box is easy to hit with F and lies still.
        foreach (MeshCollider mc in root.GetComponentsInChildren<MeshCollider>(true)) Object.DestroyImmediate(mc);
        var box = Get<BoxCollider>(root);
        box.center = new Vector3(0f, 0.02f, 0f);
        box.size = new Vector3(b.size.x, 0.04f, b.size.z);
        var story = Get<StoryItem>(root);
        story.inspectEuler = NoteObject.NoteInspectEuler;   // the Inspect view shows the written face of the page
        var note = Get<NoteObject>(root);
        bool fresh = string.IsNullOrWhiteSpace(note.noteId);
        if (fresh) CallReset(note);
        note.displayName = "Note";
        var rb = root.GetComponent<Rigidbody>();
        rb.isKinematic = true;   // lies flat where you put it

        return Save(root, NotesPrefab, b);
    }

    // ------------------------------------------------------------------ shared

    static GameObject PrepareModel(string fbx)
    {
        if (AssetImporter.GetAtPath(fbx) is ModelImporter mi &&
            (mi.materialImportMode != ModelImporterMaterialImportMode.None || mi.importAnimation || mi.importCameras || mi.importLights))
        {
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importAnimation = false; mi.importCameras = false; mi.importLights = false;
            mi.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
    }

    /// <summary>
    /// Blender exported the notes with two UV maps: the first ("UVMap") is squashed to a single point and the
    /// real unwrap is in the second ("UVMap.001"). Unity textures with the first, so the whole note showed one
    /// smeared colour. If UV0 is collapsed and UV1 isn't, swap them on import.
    /// </summary>
    static void FixCollapsedUVs(string fbx)
    {
        if (!(AssetImporter.GetAtPath(fbx) is ModelImporter mi)) return;
        var mf = AssetDatabase.LoadAssetAtPath<GameObject>(fbx)?.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;
        var uv0 = new System.Collections.Generic.List<Vector2>(); var uv1 = new System.Collections.Generic.List<Vector2>();
        mf.sharedMesh.GetUVs(0, uv0); mf.sharedMesh.GetUVs(1, uv1);
        if (Spread(uv0) < 0.001f && Spread(uv1) > 0.1f)
        {
            mi.swapUVChannels = !mi.swapUVChannels;
            mi.SaveAndReimport();
            Debug.Log("FireTorchAndNotesSetup: " + fbx + " had a collapsed first UV map - swapped UV channels.");
        }
    }

    static float Spread(System.Collections.Generic.List<Vector2> uv)
    {
        if (uv.Count == 0) return 0f;
        Vector2 min = uv[0], max = uv[0];
        foreach (Vector2 p in uv) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        return Mathf.Max(max.x - min.x, max.y - min.y);
    }

    /// <summary>Opens the prefab (or a new root), puts the model in it sitting on the root's origin.</summary>
    static GameObject Begin(string prefabPath, string name, GameObject model, Material mat, out Bounds b)
    {
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(prefabPath) : new GameObject(name);
        Transform oldModel = root.transform.Find("Model");
        if (oldModel != null) Object.DestroyImmediate(oldModel.gameObject);
        root.transform.localScale = Vector3.one;

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.name = "Model";
        inst.transform.SetParent(root.transform, false);
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = mat;
        b = Bounds(inst);
        inst.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z) - root.transform.position;
        b = Bounds(inst);
        b.center -= root.transform.position;

        foreach (MeshFilter mf in inst.GetComponentsInChildren<MeshFilter>(true))
        {
            var mc = mf.GetComponent<MeshCollider>();
            if (mc == null) mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = true;
        }
        return root;
    }

    static string Save(GameObject root, string path, Bounds b)
    {
        PrefabUtility.SaveAsPrefabAsset(root, path);
        if (UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(root.scene)) PrefabUtility.UnloadPrefabContents(root);
        else Object.DestroyImmediate(root);
        return $"{path} ({b.size.x:0.00} x {b.size.y:0.00} x {b.size.z:0.00} m)";
    }

    static Material MakeMaterial(string dir, string name)
    {
        string t = $"{dir}/{name}_";
        Tex(t + "BaseColor.png", TextureImporterType.Default, true);
        Tex(t + "Normal.png", TextureImporterType.NormalMap, false);
        Tex(t + "MetallicSmoothness.png", TextureImporterType.Default, false);

        string path = $"{dir}/M_{name}.mat";
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
        m.shader = lit;
        var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(t + "BaseColor.png");
        m.SetTexture("_BaseMap", bc); m.SetTexture("_MainTex", bc); m.SetColor("_BaseColor", Color.white);
        m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(t + "Normal.png"));
        m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(t + "MetallicSmoothness.png"));
        m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f); m.EnableKeyword("_METALLICSPECGLOSSMAP");
        m.SetFloat("_Cull", 0f);   // thin papers: visible from both sides
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Tex(string path, TextureImporterType type, bool srgb)
    {
        if (!(AssetImporter.GetAtPath(path) is TextureImporter i)) { Debug.LogWarning("FireTorchAndNotesSetup: missing " + path); return; }
        if (i.textureType == type && i.sRGBTexture == srgb && i.maxTextureSize == 2048) return;
        i.textureType = type; i.sRGBTexture = srgb; i.maxTextureSize = 2048;
        i.SaveAndReimport();
    }

    static void CallReset(Object o) =>
        o.GetType().GetMethod("Reset", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(o, null);

    static T Get<T>(GameObject g) where T : Component => g.TryGetComponent(out T c) ? c : g.AddComponent<T>();

    static Bounds Bounds(GameObject g)
    {
        Bounds b = new Bounds(g.transform.position, Vector3.zero);
        bool first = true;
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
        {
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        return b;
    }
}
