using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Menu: Tools > Water > Build Ocean Test In Open Scene
/// Puts the ocean, a small island, floating test objects and a fly camera into the open scene.
/// Refuses to run in the MAP scene (water is tested in "Water scene" first).
/// </summary>
public static class WaterTestSceneBuilder
{
    const string Root = "Assets/Water";
    const string MaterialFolder = Root + "/Materials";
    const string TestRootName = "Water Test Objects";

    [MenuItem("Tools/Water/Test Only (Water scene)/Build Ocean Test + Fly Camera", false, 100)]
    public static void Build()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.name == "MAP")
        {
            EditorUtility.DisplayDialog("Water", "This is the MAP scene. The ocean is still being tested in \"Water scene\", so nothing was changed.", "OK");
            return;
        }

        if (Object.FindAnyObjectByType<OceanSurface>() != null || GameObject.Find(TestRootName) != null)
        {
            if (!EditorUtility.DisplayDialog("Water", "This scene already has the ocean test. Delete it and build it again?", "Rebuild", "Cancel"))
                return;
            var oldOcean = Object.FindAnyObjectByType<OceanSurface>();
            if (oldOcean != null) Undo.DestroyObjectImmediate(oldOcean.gameObject);
            var oldRoot = GameObject.Find(TestRootName);
            if (oldRoot != null) Undo.DestroyObjectImmediate(oldRoot);
        }

        // ---------- Materials ----------
        EnsureFolder(MaterialFolder);
        Shader oceanShader = Shader.Find("TheLastExpedition/Ocean");
        if (oceanShader == null)
        {
            EditorUtility.DisplayDialog("Water", "Could not find the shader \"TheLastExpedition/Ocean\". Check the Console for shader errors.", "OK");
            return;
        }
        Material oceanMat = GetOrCreateMaterial(MaterialFolder + "/Ocean.mat", oceanShader, null);
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        Material sand = GetOrCreateMaterial(MaterialFolder + "/Test Sand.mat", lit, new Color(0.86f, 0.78f, 0.58f));
        Material seabed = GetOrCreateMaterial(MaterialFolder + "/Test Seabed.mat", lit, new Color(0.55f, 0.5f, 0.38f));
        Material wood = GetOrCreateMaterial(MaterialFolder + "/Test Floater.mat", lit, new Color(0.62f, 0.38f, 0.18f));
        Material rock = GetOrCreateMaterial(MaterialFolder + "/Test Rock.mat", lit, new Color(0.4f, 0.4f, 0.42f));

        // ---------- Ocean ----------
        var ocean = new GameObject("Ocean");
        Undo.RegisterCreatedObjectUndo(ocean, "Build Ocean Test");
        ocean.transform.position = Vector3.zero;
        ocean.AddComponent<MeshFilter>();
        var mr = ocean.AddComponent<MeshRenderer>();
        mr.sharedMaterial = oceanMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        var oceanSurface = ocean.AddComponent<OceanSurface>();
        oceanSurface.volumeMaterial = WaterVolumeUtil.EditorGetOrCreateMaterial();
        oceanSurface.Refresh();

        // ---------- Test objects ----------
        var root = new GameObject(TestRootName);
        Undo.RegisterCreatedObjectUndo(root, "Build Ocean Test");

        // Seabed (deep water around the island)
        var floor = MakePrimitive(PrimitiveType.Cube, "Seabed", root.transform, seabed);
        floor.transform.position = new Vector3(0f, -16f, 0f);
        floor.transform.localScale = new Vector3(400f, 1f, 400f);

        // Island: a squashed sphere, so the beach slopes gently into the water (shore foam shows here)
        var island = MakePrimitive(PrimitiveType.Sphere, "Test Island", root.transform, sand);
        island.transform.position = new Vector3(0f, -6f, 0f);
        island.transform.localScale = new Vector3(60f, 20f, 60f);
        Object.DestroyImmediate(island.GetComponent<SphereCollider>());
        island.AddComponent<MeshCollider>();

        // A few rocks in the shallows
        for (int i = 0; i < 5; i++)
        {
            float a = i * 0.6f - 1.2f;
            var r = MakePrimitive(PrimitiveType.Cube, "Shore Rock " + (i + 1), root.transform, rock);
            r.transform.position = new Vector3(Mathf.Sin(a) * 27f, -0.6f, -Mathf.Cos(a) * 27f);
            r.transform.rotation = Quaternion.Euler(15f * i, 37f * i, 10f);
            r.transform.localScale = new Vector3(2.5f, 2f, 2f) * (0.7f + 0.15f * i);
        }

        // Floating things (they fall in when you press Play)
        MakeFloater(PrimitiveType.Cube, "Floating Crate", root.transform, wood, new Vector3(-6f, 3f, -38f), new Vector3(1.2f, 1.2f, 1.2f), 30f, 2f);
        MakeFloater(PrimitiveType.Cube, "Floating Plank", root.transform, wood, new Vector3(0f, 4f, -42f), new Vector3(3f, 0.25f, 0.8f), 15f, 3f);
        MakeFloater(PrimitiveType.Sphere, "Floating Ball", root.transform, wood, new Vector3(6f, 5f, -38f), Vector3.one, 5f, 2.5f);
        var log = MakeFloater(PrimitiveType.Capsule, "Floating Log", root.transform, wood, new Vector3(3f, 3f, -46f), new Vector3(0.7f, 2f, 0.7f), 40f, 2f);
        log.transform.rotation = Quaternion.Euler(0f, 30f, 90f);

        // Rock that sinks (no Buoyancy, the water just slows it down)
        var sinker = MakePrimitive(PrimitiveType.Cube, "Sinking Rock", root.transform, rock);
        sinker.transform.position = new Vector3(-2f, 6f, -34f);
        sinker.transform.localScale = Vector3.one * 0.8f;
        sinker.AddComponent<Rigidbody>().mass = 50f;

        // ---------- Camera ----------
        Camera cam = Camera.main;
        if (cam != null)
        {
            Undo.RecordObject(cam.transform, "Build Ocean Test");
            cam.transform.position = new Vector3(0f, 6f, -62f);
            cam.transform.rotation = Quaternion.Euler(10f, 0f, 0f);
            Undo.RecordObject(cam, "Build Ocean Test");
            cam.farClipPlane = 1000f;

            var data = cam.GetUniversalAdditionalCameraData();
            Undo.RecordObject(data, "Build Ocean Test");
            data.requiresDepthOption = CameraOverrideOption.On;  // water needs depth (shore foam, colour)
            data.requiresColorOption = CameraOverrideOption.On;  // and the opaque texture (see-through)

            var test = cam.GetComponent<WaterTestCamera>();
            if (test == null) test = Undo.AddComponent<WaterTestCamera>(cam.gameObject);
            test.floatMaterial = wood;
            test.rockMaterial = rock;
        }

        // ---------- Fog for a soft horizon ----------
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0035f;
        RenderSettings.fogColor = new Color(0.62f, 0.76f, 0.86f);

        Selection.activeGameObject = ocean;
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[Water] Ocean test built. Press Play: hold right mouse to look, WASD to fly, left click / F / R to throw things.");
    }

    static GameObject MakePrimitive(PrimitiveType type, string name, Transform parent, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static GameObject MakeFloater(PrimitiveType type, string name, Transform parent, Material mat, Vector3 pos, Vector3 scale, float mass, float buoyancy)
    {
        var go = MakePrimitive(type, name, parent, mat);
        go.transform.position = pos;
        go.transform.localScale = scale;
        go.AddComponent<Rigidbody>().mass = mass;
        go.AddComponent<Buoyancy>().buoyancy = buoyancy;
        return go;
    }

    static Material GetOrCreateMaterial(string path, Shader shader, Color? color)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        mat = new Material(shader);
        if (color.HasValue)
        {
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color.Value);
            else mat.color = color.Value;
        }
        AssetDatabase.CreateAsset(mat, path);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
