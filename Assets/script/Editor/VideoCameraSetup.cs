using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Video Camera
/// Makes (or remakes) the prefabs in Assets/PREFABS/Video Camera:
///   Video Camera  the camcorder from Blender (Liftable Object + Video Camera script, its flip-out screen shows the video)
///   Memory Chip   a small chip with a video on it (set the Video / Title / Note on each one you place)
///   9V Battery    an inventory item ("9V Battery") that powers the camera
/// </summary>
public static class VideoCameraSetup
{
    const string Dir = "Assets/3d-mesh/VideoCamera";
    const string Fbx = Dir + "/VideoCamera.fbx";
    const string PrefabDir = "Assets/PREFABS/Video Camera";

    // FBX object -> Blender material name (the FBX was exported without materials)
    static readonly Dictionary<string, string> PartMaterial = new Dictionary<string, string>
    {
        { "defaultMaterial", "GlassShot" }, { "defaultMaterial.001", "GlassIo" }, { "defaultMaterial.002", "ElectricBox" },
        { "defaultMaterial.003", "Buton2" }, { "defaultMaterial.004", "Buton" }, { "defaultMaterial.005", "material" },
        { "defaultMaterial.006", "Body" }, { "defaultMaterial.007", "Lens1" },
    };

    [MenuItem("Tools/The Last Expedition/World Objects/Setup Video Camera")]
    public static string Setup()
    {
        Folder(PrefabDir); Folder(Dir + "/Materials");
        var imp = (ModelImporter)AssetImporter.GetAtPath(Fbx);
        if (imp == null) { Debug.LogError("VideoCameraSetup: missing " + Fbx); return "no fbx"; }
        if (imp.materialImportMode != ModelImporterMaterialImportMode.None || imp.importAnimation || !imp.isReadable)
        {
            imp.materialImportMode = ModelImporterMaterialImportMode.None; imp.importAnimation = false; imp.isReadable = true;
            imp.SaveAndReimport();
        }
        string a = MakeCamera(), b = MakeChip(), c = MakeBattery();
        AssetDatabase.SaveAssets();
        string log = $"VideoCameraSetup: done\n{a}\n{b}\n{c}";
        Debug.Log(log);
        return log;
    }

    static string MakeCamera()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        string path = PrefabDir + "/Video Camera.prefab";
        var root = BeginPrefab(path, "Video Camera");
        var holder = new GameObject("Model"); holder.transform.SetParent(root.transform, false);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.transform.SetParent(holder.transform, false);

        Renderer lens = null, body = null, panel = null;
        foreach (MeshRenderer r in inst.GetComponentsInChildren<MeshRenderer>(true))
        {
            string key = PartMaterial.Keys.FirstOrDefault(k => r.name == k || r.name == k.Replace('.', '_'));
            string mat = key != null ? PartMaterial[key] : "Body";
            r.sharedMaterial = Mat(mat);
            if (mat == "Lens1") lens = r; else if (mat == "Body") body = r; else if (mat == "material") panel = r;
        }

        // Lens forward (+Z), keep up as it is.
        Vector3 dir = lens.bounds.center - body.bounds.center; dir.y = 0f;
        Vector3 ax = Mathf.Abs(dir.x) > Mathf.Abs(dir.z) ? new Vector3(Mathf.Sign(dir.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(dir.z));
        holder.transform.rotation = Quaternion.FromToRotation(ax, Vector3.forward);
        // Centre the model on the root.
        Bounds all = Bounds(root);
        holder.transform.position -= all.center;
        all = Bounds(root);

        // The video screen: a quad on the back face of the flip-out panel.
        Bounds pb = panel.bounds;
        var screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
        screen.name = "Screen";
        Object.DestroyImmediate(screen.GetComponent<Collider>());
        screen.transform.SetParent(root.transform, false);
        screen.transform.position = new Vector3(pb.center.x - pb.size.x * 0.03f, pb.center.y + pb.size.y * 0.005f, pb.min.z - 0.0006f);
        screen.transform.rotation = Quaternion.identity;   // a quad faces -Z: towards the player holding it
        screen.transform.localScale = new Vector3(pb.size.x * 0.79f, pb.size.y * 0.79f, 1f);
        var sr = screen.GetComponent<MeshRenderer>();
        sr.sharedMaterial = Mat("Screen");
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sr.enabled = false;

        var box = GetOrAdd<BoxCollider>(root);
        box.center = all.center; box.size = all.size;
        var rb = GetOrAdd<Rigidbody>(root); rb.mass = 1f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var lift = GetOrAdd<LiftableObject>(root);
        var cam = GetOrAdd<VideoCameraObject>(root);
        var story = GetOrAdd<StoryItem>(root);   // listed under STORY ITEMS, can't be dropped
        story.storyName = "Video Camera"; story.order = 1; story.canBeDropped = false;
        story.inspectEuler = new Vector3(12f, 215f, 0f);
        if (string.IsNullOrWhiteSpace(story.description))
            story.description = "A battered camcorder with a flip-out screen. It still works - if it has a battery.\n\n"
                + "Hold it and press R to upload memory chips and watch the old recordings.";
        cam.displayName = "Video Camera";
        cam.description = "An old camcorder. Hold it and press R to watch the videos on the memory chips you find. Needs a 9V Battery.";
        cam.breakable = false; cam.hitShakeAngle = 0f;
        cam.screenRenderer = sr;
        lift.objectName = "Video Camera";
        lift.weight = 1f;
        lift.holdInHand = true;
        lift.maxSizeInHand = 0f;
        lift.handPosition = new Vector3(0.2f, -0.17f, 0.42f);
        lift.handPositionWithAxe = new Vector3(-0.22f, -0.17f, 0.42f);
        lift.handEuler = new Vector3(4f, -12f, 0f);

        EndPrefab(root, path);
        return $"Video Camera: {all.size.x:0.000} x {all.size.y:0.000} x {all.size.z:0.000} m, lens axis {ax}, screen {pb.size.x:0.000} x {pb.size.y:0.000}";
    }

    static string MakeChip()
    {
        string path = PrefabDir + "/Memory Chip.prefab";
        var root = BeginPrefab(path, "Memory Chip");
        Box(root, "Card", new Vector3(0f, 0f, 0f), new Vector3(0.032f, 0.0025f, 0.024f), Flat("Chip_Card", new Color(0.08f, 0.16f, 0.42f), 0.55f, Color.black));
        Box(root, "Label", new Vector3(0.003f, 0.0013f, 0f), new Vector3(0.022f, 0.0005f, 0.019f), Flat("Chip_Label", new Color(0.85f, 0.85f, 0.8f), 0.2f, Color.black));
        Box(root, "Contacts", new Vector3(-0.0135f, 0.0013f, 0f), new Vector3(0.004f, 0.0005f, 0.018f), Flat("Chip_Contacts", new Color(0.9f, 0.72f, 0.3f), 0.85f, Color.black, 1f));
        Box(root, "Light", new Vector3(0.0145f, 0.0013f, 0.0085f), new Vector3(0.0025f, 0.0006f, 0.0025f), Flat("Chip_Light", new Color(0.2f, 0.9f, 0.4f), 0.5f, new Color(0.2f, 1.2f, 0.45f)));
        var col = GetOrAdd<BoxCollider>(root); col.size = new Vector3(0.032f, 0.006f, 0.024f);   // a bit thick: easier to find with F
        var rb = GetOrAdd<Rigidbody>(root); rb.mass = 0.05f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var chip = GetOrAdd<MemoryChipObject>(root);
        chip.displayName = "Memory Chip"; chip.breakable = false; chip.hitShakeAngle = 0f;
        chip.videoTitle = "Recording";
        chip.description = "A camera memory chip. Upload it with the video camera to watch it.";
        EndPrefab(root, path);
        return "Memory Chip: " + path;
    }

    /// <summary>A 9V battery (block with two snap terminals). Also run by the fire starters setup.</summary>
    public static string MakeBattery()
    {
        Folder(PrefabDir); Folder(Dir + "/Materials");
        string path = PrefabDir + "/Battery.prefab";
        var root = BeginPrefab(path, "9V Battery");
        // Lying on its side: 48 x 17 x 26 mm, terminals at the +X end.
        Box(root, "Body", Vector3.zero, new Vector3(0.046f, 0.0175f, 0.0265f), Flat("Battery_Body", new Color(0.09f, 0.09f, 0.1f), 0.45f, Color.black));
        Box(root, "Band", new Vector3(-0.004f, 0f, 0f), new Vector3(0.026f, 0.0178f, 0.0268f), Flat("Battery_Band", new Color(0.95f, 0.55f, 0.1f), 0.3f, Color.black));
        Material metal = Flat("Battery_Terminal", new Color(0.78f, 0.78f, 0.8f), 0.8f, Color.black, 1f);
        Box(root, "Cap", new Vector3(0.0235f, 0f, 0f), new Vector3(0.002f, 0.0168f, 0.0258f), metal);
        Box(root, "Terminal +", new Vector3(0.0265f, 0f, -0.0065f), new Vector3(0.004f, 0.006f, 0.006f), metal);
        Box(root, "Terminal -", new Vector3(0.0265f, 0f, 0.0065f), new Vector3(0.004f, 0.008f, 0.008f), metal);
        var col = GetOrAdd<BoxCollider>(root); col.center = new Vector3(0.002f, 0f, 0f); col.size = new Vector3(0.052f, 0.022f, 0.03f);
        var rb = GetOrAdd<Rigidbody>(root); rb.mass = 0.05f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var item = GetOrAdd<InventoryItemObject>(root);
        item.displayName = "9V Battery"; item.itemName = "9V Battery"; item.amount = 1; item.breakable = false; item.hitShakeAngle = 0f;
        item.description = "A 9 volt battery. Powers the video camera.";
        root.transform.localScale = Vector3.one * FireStarterSetup.ItemScale;   // pickup items are 1.5x their model
        EndPrefab(root, path);
        return "9V Battery: " + path;
    }

    // ------------------------------------------------------------------ helpers

    /// An existing prefab is emptied and rebuilt in place (same root), so copies already placed in scenes stay linked.
    static GameObject BeginPrefab(string path, string name)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return new GameObject(name);
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        // The scripts on the root are kept (reused), so values set on copies in scenes (a chip's video, title...) survive.
        root.transform.localScale = Vector3.one;
        return root;
    }

    static T GetOrAdd<T>(GameObject g) where T : Component => g.TryGetComponent(out T c) ? c : g.AddComponent<T>();

    static void EndPrefab(GameObject root, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(root, path);
        if (UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(root.scene)) PrefabUtility.UnloadPrefabContents(root);
        else Object.DestroyImmediate(root);
    }

    static void Box(GameObject root, string name, Vector3 pos, Vector3 size, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(root.transform, false);
        g.transform.localPosition = pos; g.transform.localScale = size;
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
    }

    static Bounds Bounds(GameObject root)
    {
        var rs = root.GetComponentsInChildren<Renderer>(true).Where(r => r.name != "Screen").ToArray();
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Material Flat(string name, Color c, float smooth, Color emission, float metal = 0f)
    {
        string path = $"{Dir}/Materials/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
        if (emission.maxColorComponent > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Mat(string name)
    {
        string path = $"{Dir}/Materials/Cam_{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find(name == "Screen" ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        if (name == "Screen") { m.SetColor("_BaseColor", Color.white); EditorUtility.SetDirty(m); return m; }
        string t = $"{Dir}/Textures/Cam_{name}";
        Tex(t + "_BaseColor.png", TextureImporterType.Default, true, name == "GlassIo");
        Tex(t + "_Normal.png", TextureImporterType.NormalMap, false, false);
        Tex(t + "_MetallicAOSmoothness.png", TextureImporterType.Default, false, false);
        var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(t + "_BaseColor.png");
        var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(t + "_MetallicAOSmoothness.png");
        var nm = AssetDatabase.LoadAssetAtPath<Texture2D>(t + "_Normal.png");
        m.SetTexture("_BaseMap", bc); m.SetTexture("_MainTex", bc); m.SetColor("_BaseColor", Color.white);
        if (nm) { m.SetTexture("_BumpMap", nm); m.EnableKeyword("_NORMALMAP"); }
        if (mask)
        {
            m.SetTexture("_MetallicGlossMap", mask); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 1f);
            m.SetTexture("_OcclusionMap", mask); m.EnableKeyword("_OCCLUSIONMAP");
        }
        if (name == "GlassIo" || name == "GlassShot")
        {
            // lens glass: see-through
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
            m.SetOverrideTag("RenderType", "Transparent");
            if (name == "GlassShot") m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.55f));
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Tex(string path, TextureImporterType type, bool srgb, bool alpha)
    {
        var i = AssetImporter.GetAtPath(path) as TextureImporter;
        if (i == null || (i.textureType == type && i.sRGBTexture == srgb && i.alphaIsTransparency == alpha && i.maxTextureSize == 1024)) return;
        i.textureType = type; i.sRGBTexture = srgb; i.alphaIsTransparency = alpha; i.maxTextureSize = 1024; i.SaveAndReimport();
    }

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        Folder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
