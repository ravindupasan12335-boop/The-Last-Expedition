using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Crafting Book
/// Makes (or remakes) Assets/PREFABS/Crafting Book/Crafting Book.prefab: the old leather notebook from Blender
/// (Assets/3d-mesh/CraftingBook) with its textures and the Crafting Book script. Pick it up (F) to unlock crafting.
/// </summary>
public static class CraftingBookSetup
{
    const string Dir = "Assets/3d-mesh/CraftingBook";
    const string Fbx = Dir + "/CraftingBook.fbx";
    const string PrefabDir = "Assets/PREFABS/Crafting Book";
    const string PrefabPath = PrefabDir + "/Crafting Book.prefab";

    [MenuItem("Tools/The Last Expedition/World Objects/Setup Crafting Book")]
    public static string Setup()
    {
        Folder(PrefabDir); Folder(Dir + "/Materials");
        var imp = (ModelImporter)AssetImporter.GetAtPath(Fbx);
        if (imp == null) { Debug.LogError("CraftingBookSetup: missing " + Fbx); return "no fbx"; }
        if (imp.materialImportMode != ModelImporterMaterialImportMode.None || imp.importAnimation)
        {
            imp.materialImportMode = ModelImporterMaterialImportMode.None; imp.importAnimation = false;
            imp.SaveAndReimport();
        }
        Material mat = MakeMaterial();

        // An existing prefab is rebuilt in place, so books already placed in scenes stay linked.
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject("Crafting Book");
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        root.transform.localScale = Vector3.one;

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Fbx));
        inst.name = "Model";
        inst.transform.SetParent(root.transform, false);
        foreach (MeshRenderer r in inst.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterial = mat;

        // model centred on the root, resting on its bottom
        Bounds b = default; bool first = true;
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true)) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
        inst.transform.localPosition = -(b.center - root.transform.position);

        var col = Get<BoxCollider>(root);
        col.center = Vector3.zero;
        col.size = new Vector3(b.size.x, Mathf.Max(b.size.y, 0.03f), b.size.z);   // a bit thick: easier to find with F
        var rb = Get<Rigidbody>(root); rb.mass = 0.4f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var book = Get<CraftingBookObject>(root);
        book.displayName = "Crafting Book"; book.breakable = false; book.hitShakeAngle = 0f;
        book.description = "An old leather notebook full of drawings: how to make tools, shelters and fires.";
        var story = Get<StoryItem>(root);   // listed under STORY ITEMS, can't be dropped
        story.storyName = "Crafting Book"; story.order = 0; story.canBeDropped = false;
        story.inspectEuler = new Vector3(-62f, 0f, 0f);
        if (string.IsNullOrWhiteSpace(story.description))
            story.description = "An old leather notebook, worn soft by salt and rain. Its pages are full of careful drawings: "
                + "how to lash a shelter frame, shape a spear, split wood and keep a fire going.\n\nWith it you can craft (B).";

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        if (UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(root.scene)) PrefabUtility.UnloadPrefabContents(root);
        else Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        string log = $"CraftingBookSetup: done {PrefabPath} size {b.size.ToString("F3")}";
        Debug.Log(log);
        return log;
    }

    static Material MakeMaterial()
    {
        string path = Dir + "/Materials/Crafting_Book.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        string t = Dir + "/Textures/Book_";
        Tex(t + "BaseColor.png", TextureImporterType.Default, true);
        Tex(t + "Normal.png", TextureImporterType.NormalMap, false);
        Tex(t + "MetallicAOSmoothness.png", TextureImporterType.Default, false);
        var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(t + "BaseColor.png");
        var nm = AssetDatabase.LoadAssetAtPath<Texture2D>(t + "Normal.png");
        var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(t + "MetallicAOSmoothness.png");
        m.SetTexture("_BaseMap", bc); m.SetTexture("_MainTex", bc); m.SetColor("_BaseColor", Color.white);
        if (nm) { m.SetTexture("_BumpMap", nm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        if (mask)
        {
            m.SetTexture("_MetallicGlossMap", mask); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 1f);
            m.SetTexture("_OcclusionMap", mask); m.EnableKeyword("_OCCLUSIONMAP");
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static T Get<T>(GameObject g) where T : Component => g.TryGetComponent(out T c) ? c : g.AddComponent<T>();

    static void Tex(string path, TextureImporterType type, bool srgb)
    {
        var i = AssetImporter.GetAtPath(path) as TextureImporter;
        if (i == null || (i.textureType == type && i.sRGBTexture == srgb && i.maxTextureSize == 1024)) return;
        i.textureType = type; i.sRGBTexture = srgb; i.maxTextureSize = 1024; i.SaveAndReimport();
    }

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        Folder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
