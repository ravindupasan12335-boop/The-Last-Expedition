using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Right-click in the Hierarchy (or GameObject menu) > Water > Puddle / Water Bowl / Swamp Water.
/// Tools > Water > Build Still Water Test In Open Scene  (test scene only, not MAP).
/// </summary>
public static class WaterBodyMenus
{
    const string MaterialPath = "Assets/Water/Materials/Still Water.mat";

    [MenuItem("GameObject/Water/Puddle (clean)", false, 10)]
    static void AddPuddle(MenuCommand cmd)
    {
        var w = Create("Puddle", cmd, WaterBody.WaterShape.Round, 4f, 3f, 0.3f, WaterBody.WaterQuality.Clean);
        Selection.activeGameObject = w.gameObject;
    }

    [MenuItem("GameObject/Water/Water Bowl (clean)", false, 11)]
    static void AddBowl(MenuCommand cmd)
    {
        var w = Create("Bowl Water", cmd, WaterBody.WaterShape.Round, 0.3f, 0.3f, 0.08f, WaterBody.WaterQuality.Clean);
        w.fakeDepthLook = false; // a bowl has a real bottom under the water
        Selection.activeGameObject = w.gameObject;
    }

    [MenuItem("GameObject/Water/Swamp Water (dirty)", false, 12)]
    static void AddSwamp(MenuCommand cmd)
    {
        var w = Create("Swamp Water", cmd, WaterBody.WaterShape.Rectangle, 12f, 10f, 1f, WaterBody.WaterQuality.Dirty);
        Selection.activeGameObject = w.gameObject;
    }

    // ------------------------------------------------------------------ Plain creation (safe for MAP)
    // These only add the water itself: no camera changes, no fly controls, no test objects.

    [MenuItem("GameObject/Water/Water Box (clean)", false, 9)]
    static void AddWaterBox(MenuCommand cmd)
    {
        var w = Create("Water", cmd, WaterBody.WaterShape.Rectangle, 2f, 2f, 1f, WaterBody.WaterQuality.Clean);
        w.fakeDepthLook = false;
        Selection.activeGameObject = w.gameObject;
    }

    [MenuItem("Tools/Water/Create Water (box)", false, 1)]
    static void CreateWaterBox() => AddWaterBox(new MenuCommand(null));

    [MenuItem("GameObject/Water/Ocean (with flat seabed)", false, 8)]
    [MenuItem("Tools/Water/Create Ocean (with flat seabed)", false, 0)]
    static void CreateOcean()
    {
        if (Object.FindAnyObjectByType<OceanSurface>() != null)
        {
            EditorUtility.DisplayDialog("Water", "This scene already has an ocean. Only one ocean per scene is supported.", "OK");
            return;
        }

        Shader oceanShader = Shader.Find("TheLastExpedition/Ocean");
        if (oceanShader == null)
        {
            EditorUtility.DisplayDialog("Water", "Could not find the shader \"TheLastExpedition/Ocean\". Check the Console for shader errors.", "OK");
            return;
        }
        Material oceanMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Water/Materials/Ocean.mat");
        if (oceanMat == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Water/Materials")) AssetDatabase.CreateFolder("Assets/Water", "Materials");
            oceanMat = new Material(oceanShader);
            AssetDatabase.CreateAsset(oceanMat, "Assets/Water/Materials/Ocean.mat");
        }
        Material seabedMat = TestMaterial("Seabed", Shader.Find("Universal Render Pipeline/Lit"), new Color(0.76f, 0.68f, 0.5f));

        const float oceanDepth = 20f;

        var ocean = new GameObject("Ocean");
        Vector3 pos = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        ocean.transform.position = pos;
        ocean.AddComponent<MeshFilter>();
        var mr = ocean.AddComponent<MeshRenderer>();
        mr.sharedMaterial = oceanMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        var surface = ocean.AddComponent<OceanSurface>();
        surface.depth = oceanDepth;
        surface.volumeMaterial = WaterVolumeUtil.EditorGetOrCreateMaterial();
        surface.Refresh();

        // Flat seabed at the bottom of the water. A child, so it moves with the ocean.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Seabed";
        floor.transform.SetParent(ocean.transform, false);
        floor.layer = 0; // normal layer (the Ocean itself is on Ignore Raycast)
        floor.transform.localPosition = new Vector3(0f, -oceanDepth - 0.5f, 0f);
        floor.transform.localScale = new Vector3(surface.size, 1f, surface.size);
        floor.GetComponent<Renderer>().sharedMaterial = seabedMat;

        Undo.RegisterCreatedObjectUndo(ocean, "Create Ocean");
        Selection.activeGameObject = ocean;
        EditorSceneManager.MarkSceneDirty(ocean.scene);
    }

    static WaterBody Create(string name, MenuCommand cmd, WaterBody.WaterShape shape, float width, float length, float depth, WaterBody.WaterQuality quality)
    {
        var go = new GameObject(name);
        if (cmd.context is GameObject parent) go.transform.SetParent(parent.transform, false);
        else if (SceneView.lastActiveSceneView != null) go.transform.position = SceneView.lastActiveSceneView.pivot;

        go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = GetMaterial();
        mr.shadowCastingMode = ShadowCastingMode.Off;

        var w = go.AddComponent<WaterBody>();
        w.shape = shape;
        w.width = width;
        w.length = length;
        w.depth = depth;
        w.quality = quality;
        w.volumeMaterial = WaterVolumeUtil.EditorGetOrCreateMaterial();
        w.Refresh();

        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        return w;
    }

    public static Material GetMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat != null) return mat;
        Shader shader = Shader.Find("TheLastExpedition/StillWater");
        if (shader == null)
        {
            Debug.LogError("[Water] Shader TheLastExpedition/StillWater not found. Check the Console for shader errors.");
            return null;
        }
        if (!AssetDatabase.IsValidFolder("Assets/Water/Materials")) AssetDatabase.CreateFolder("Assets/Water", "Materials");
        mat = new Material(shader);
        AssetDatabase.CreateAsset(mat, MaterialPath);
        AssetDatabase.SaveAssets();
        return mat;
    }

    // ------------------------------------------------------------------ Test setup

    const string TestRootName = "Still Water Test";

    [MenuItem("Tools/Water/Test Only (Water scene)/Build Still Water Test", false, 101)]
    static void BuildTest()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.name == "MAP")
        {
            EditorUtility.DisplayDialog("Water", "This is the MAP scene. Still water is tested in \"Water scene\" first, so nothing was changed.", "OK");
            return;
        }
        var old = GameObject.Find(TestRootName);
        if (old != null)
        {
            if (!EditorUtility.DisplayDialog("Water", "The still water test is already here. Rebuild it?", "Rebuild", "Cancel")) return;
            Undo.DestroyObjectImmediate(old);
        }

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        Material stone = TestMaterial("Test Rock", lit, new Color(0.4f, 0.4f, 0.42f));
        Material clay = TestMaterial("Test Clay", lit, new Color(0.55f, 0.36f, 0.22f));
        Material mud = TestMaterial("Test Mud", lit, new Color(0.25f, 0.2f, 0.12f));
        Material sand = TestMaterial("Test Sand", lit, new Color(0.86f, 0.78f, 0.58f));
        Material water = GetMaterial();

        var root = new GameObject(TestRootName);
        Undo.RegisterCreatedObjectUndo(root, "Build Still Water Test");

        // Flat stone platform on the island (top at y = 4.5)
        const float top = 4.5f;
        Box("Platform", root.transform, stone, new Vector3(0f, top - 1f, -10f), new Vector3(16f, 2f, 8f));

        // Clean basin (rectangle) and dirty swamp basin, each 4 x 3 m, 0.45 m deep
        Basin("Clean Pool", root.transform, sand, water, new Vector3(-4.5f, top, -9f), WaterBody.WaterQuality.Clean);
        Basin("Swamp Pool", root.transform, mud, water, new Vector3(4.5f, top, -9f), WaterBody.WaterQuality.Dirty);

        // Bowl: clay floor + ring of rim pieces + round water
        var bowl = new GameObject("Clay Bowl");
        bowl.transform.SetParent(root.transform, false);
        bowl.transform.position = new Vector3(0f, top, -12.5f);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        floor.name = "Bowl Bottom";
        floor.transform.SetParent(bowl.transform, false);
        floor.transform.localPosition = new Vector3(0f, 0.01f, 0f);
        floor.transform.localScale = new Vector3(0.72f, 0.01f, 0.72f);
        floor.GetComponent<Renderer>().sharedMaterial = clay;
        const int pieces = 18;
        const float radius = 0.36f;
        for (int i = 0; i < pieces; i++)
        {
            float a = i / (float)pieces * 360f;
            var rim = Box("Rim", bowl.transform, clay, Vector3.zero, new Vector3(0.14f, 0.2f, 0.04f));
            rim.transform.localRotation = Quaternion.Euler(0f, a, 0f);
            rim.transform.localPosition = rim.transform.localRotation * new Vector3(0f, 0.1f, radius);
        }
        var bowlWater = Water("Bowl Water", bowl.transform, water, new Vector3(0f, 0.14f, 0f), WaterBody.WaterShape.Round, 0.7f, 0.7f, 0.12f, WaterBody.WaterQuality.Clean);
        bowlWater.fakeDepthLook = false;

        // A flat puddle lying on the platform (no hole under it: uses the fake depth look)
        var puddle = Water("Flat Puddle", root.transform, water, new Vector3(0f, top + 0.01f, -7.5f), WaterBody.WaterShape.Round, 2.5f, 1.6f, 0.15f, WaterBody.WaterQuality.Clean);
        puddle.fakeDepthLook = true;

        Selection.activeGameObject = root;
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[Water] Still water test built on the island (fly to it). Throw things in with left click / F / R.");
    }

    static void Basin(string name, Transform parent, Material wall, Material waterMat, Vector3 floorCenter, WaterBody.WaterQuality quality)
    {
        const float w = 4f, l = 3f, d = 0.45f, t = 0.25f, wallH = 0.6f;
        var basin = new GameObject(name);
        basin.transform.SetParent(parent, false);
        basin.transform.position = floorCenter;
        Box("Floor", basin.transform, wall, new Vector3(0f, 0.01f, 0f), new Vector3(w, 0.02f, l), true);
        Box("Wall N", basin.transform, wall, new Vector3(0f, wallH / 2f, l / 2f + t / 2f), new Vector3(w + 2f * t, wallH, t), true);
        Box("Wall S", basin.transform, wall, new Vector3(0f, wallH / 2f, -l / 2f - t / 2f), new Vector3(w + 2f * t, wallH, t), true);
        Box("Wall E", basin.transform, wall, new Vector3(w / 2f + t / 2f, wallH / 2f, 0f), new Vector3(t, wallH, l), true);
        Box("Wall W", basin.transform, wall, new Vector3(-w / 2f - t / 2f, wallH / 2f, 0f), new Vector3(t, wallH, l), true);
        var water = Water(quality == WaterBody.WaterQuality.Clean ? "Clean Water" : "Swamp Water", basin.transform, waterMat,
            new Vector3(0f, d, 0f), WaterBody.WaterShape.Rectangle, w, l, d, quality);
        water.fakeDepthLook = false;
    }

    static GameObject Box(string name, Transform parent, Material mat, Vector3 pos, Vector3 scale, bool local = false)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        if (local) go.transform.localPosition = pos; else go.transform.position = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static WaterBody Water(string name, Transform parent, Material mat, Vector3 localPos, WaterBody.WaterShape shape, float width, float length, float depth, WaterBody.WaterQuality quality)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        var w = go.AddComponent<WaterBody>();
        w.shape = shape;
        w.width = width;
        w.length = length;
        w.depth = depth;
        w.quality = quality;
        w.volumeMaterial = WaterVolumeUtil.EditorGetOrCreateMaterial();
        w.Refresh();
        return w;
    }

    static Material TestMaterial(string name, Shader shader, Color color)
    {
        string path = "Assets/Water/Materials/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        if (!AssetDatabase.IsValidFolder("Assets/Water/Materials")) AssetDatabase.CreateFolder("Assets/Water", "Materials");
        mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }
}
