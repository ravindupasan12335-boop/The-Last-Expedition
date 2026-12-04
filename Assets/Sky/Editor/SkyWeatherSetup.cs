using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Sky & Weather > Create Sky & Weather System
/// Creates the sky material, assigns it as the skybox, and builds one "Sky & Weather" object
/// with every component wired up (sky, weather, rain, lightning).
/// </summary>
public static class SkyWeatherSetup
{
    private const string MaterialFolder = "Assets/Sky/Materials";
    private const string MaterialPath = MaterialFolder + "/DynamicSky.mat";

    [MenuItem("Tools/Sky & Weather/Create Sky & Weather System", false, 1)]
    public static void Create()
    {
        Shader skyShader = Shader.Find("TheLastExpedition/DynamicSky");
        Shader rainShader = Shader.Find("TheLastExpedition/RainDrop");
        if (skyShader == null)
        {
            EditorUtility.DisplayDialog("Sky & Weather", "Could not find shader 'TheLastExpedition/DynamicSky'. Check the Console for shader compile errors.", "OK");
            return;
        }

        // ---- Material ----
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets/Sky", "Materials");
            mat = new Material(skyShader) { name = "DynamicSky" };
            AssetDatabase.CreateAsset(mat, MaterialPath);
            AssetDatabase.SaveAssets();
        }
        else if (mat.shader != skyShader)
        {
            mat.shader = skyShader;
            EditorUtility.SetDirty(mat);
        }

        // ---- Scene object ----
        DynamicSkyController sky = Object.FindFirstObjectByType<DynamicSkyController>(FindObjectsInactive.Include);
        GameObject go;
        if (sky != null)
        {
            go = sky.gameObject;
            Undo.RecordObject(go, "Update Sky & Weather");
        }
        else
        {
            go = new GameObject("Sky & Weather");
            Undo.RegisterCreatedObjectUndo(go, "Create Sky & Weather");
            sky = Undo.AddComponent<DynamicSkyController>(go);
        }

        WeatherController weather = GetOrAdd<WeatherController>(go);
        RainController rain = GetOrAdd<RainController>(go);
        LightningController lightning = GetOrAdd<LightningController>(go);

        DayNightCycle cycle = Object.FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);
        Light sun = RenderSettings.sun != null ? RenderSettings.sun : FindDirectionalLight();

        Undo.RecordObjects(new Object[] { sky, weather, rain, lightning }, "Wire Sky & Weather");

        sky.skyMaterial = mat;
        sky.applyAsSkybox = true;
        sky.dayNightCycle = cycle;
        sky.sunLight = sun;
        sky.weather = weather;

        weather.sky = sky;
        weather.rain = rain;
        weather.lightning = lightning;
        weather.sunLight = sun;

        rain.sky = sky;
        rain.rainShader = rainShader;

        EditorUtility.SetDirty(sky);
        EditorUtility.SetDirty(weather);
        EditorUtility.SetDirty(rain);
        EditorUtility.SetDirty(lightning);

        RenderSettings.skybox = mat;
        if (sun != null) RenderSettings.sun = sun;

        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;

        Debug.Log("[Sky & Weather] Set up on '" + go.name + "'. DayNightCycle: " + (cycle != null ? cycle.name : "none") +
                  ", Sun light: " + (sun != null ? sun.name : "none") + ". Save the scene to keep it.", go);
    }

    [MenuItem("Tools/Sky & Weather/Randomize Cloud Seed", false, 20)]
    public static void RandomizeSeed()
    {
        DynamicSkyController sky = Object.FindFirstObjectByType<DynamicSkyController>(FindObjectsInactive.Include);
        if (sky == null) return;
        Undo.RecordObject(sky, "Randomize Cloud Seed");
        sky.RandomizeCloudSeed();
        EditorUtility.SetDirty(sky);
    }

    private static T GetOrAdd<T>(GameObject go) where T : Component
    {
        // TryGetComponent avoids Unity's editor "fake null" which breaks the ?? operator.
        if (go.TryGetComponent(out T existing)) return existing;
        return Undo.AddComponent<T>(go);
    }

    private static Light FindDirectionalLight()
    {
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (l.type == LightType.Directional) return l;
        }
        return null;
    }
}
