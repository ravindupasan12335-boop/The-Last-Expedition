using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Weather:
///   Add Weather Director To Scene (edit mode): puts the WeatherDirector on the WeatherController's object so its
///     sound slots can be filled. Save the scene afterwards.
///   Start Rain / Dry Thunder / Thunderstorm / Fog Now, Clear Weather, Print Today's Forecast (Play mode).
/// </summary>
public static class WeatherDirectorMenu
{
    [MenuItem("Tools/Weather/Add Weather Director To Scene", false, 1)]
    static void AddToScene()
    {
        var existing = Object.FindFirstObjectByType<WeatherDirector>();
        if (existing != null) AssignBoltShader(Object.FindFirstObjectByType<WeatherController>());   // also fills the bolt shader slot if it's still empty
        if (existing != null) { Selection.activeObject = existing; Debug.Log("This scene already has a Weather Director (selected)."); return; }
        var w = Object.FindFirstObjectByType<WeatherController>();
        if (w == null) { Debug.LogWarning("No WeatherController in the open scene."); return; }
        var d = Undo.AddComponent<WeatherDirector>(w.gameObject);
        AssignBoltShader(w);
        Selection.activeObject = d;
        EditorSceneManager.MarkSceneDirty(w.gameObject.scene);
        Debug.Log("Weather Director added to \"" + w.name + "\". Fill its Sounds slots, then save the scene.");
    }

    // The bolt shader is found by name while testing in the editor; a built game needs it referenced, so fill the slot
    static void AssignBoltShader(WeatherController w)
    {
        if (w == null || w.lightning == null || w.lightning.boltShader != null) return;
        var shader = Shader.Find("TheLastExpedition/LightningBolt");
        if (shader == null) return;
        Undo.RecordObject(w.lightning, "Assign lightning bolt shader");
        w.lightning.boltShader = shader;
        EditorUtility.SetDirty(w.lightning);
        EditorSceneManager.MarkSceneDirty(w.gameObject.scene);
    }

    [MenuItem("Tools/Weather/Add Weather Director To Scene", true)]
    static bool EditModeOnly() => !Application.isPlaying;

    [MenuItem("Tools/Weather/Start Rain Now (Play mode)", false, 20)]
    static void Rain() => Storm(WeatherDirector.Storm.Rain);

    [MenuItem("Tools/Weather/Start Dry Thunder Now (Play mode)", false, 21)]
    static void Thunder() => Storm(WeatherDirector.Storm.DryThunder);

    [MenuItem("Tools/Weather/Start Thunderstorm Now (Play mode)", false, 22)]
    static void Thunderstorm() => Storm(WeatherDirector.Storm.Thunderstorm);

    [MenuItem("Tools/Weather/Start Fog Now (Play mode)", false, 23)]
    static void Fog() { if (Get(out var d)) { d.StartFog(); Debug.Log("Weather: fog rolling in (" + d.fogMinutes + " min)."); } }

    [MenuItem("Tools/Weather/Strike Lightning Now (Play mode)", false, 24)]
    static void Strike()
    {
        var l = Object.FindFirstObjectByType<LightningController>();
        if (l == null) { Debug.LogWarning("No LightningController in the scene."); return; }
        l.StrikeNow();
    }

    [MenuItem("Tools/Weather/Clear Weather (Play mode)", false, 40)]
    static void Clear() { if (Get(out var d)) { d.ClearWeather(); Debug.Log("Weather: cleared (today's plan dropped)."); } }

    [MenuItem("Tools/Weather/Print Today's Forecast (Play mode)", false, 41)]
    static void Forecast() { if (Get(out var d)) Debug.Log("Weather today: " + d.TodaysForecast); }

    static void Storm(WeatherDirector.Storm s)
    {
        if (!Get(out var d)) return;
        d.StartStorm(s);
        Debug.Log("Weather: starting " + s + " now (" + d.stormMinutes + " min).");
    }

    static bool Get(out WeatherDirector d)
    {
        d = WeatherDirector.Instance;
        if (d == null) Debug.LogWarning("No Weather Director running (is there a WeatherController and DayNightCycle in the scene?).");
        return d != null;
    }

    [MenuItem("Tools/Weather/Start Rain Now (Play mode)", true)]
    [MenuItem("Tools/Weather/Start Dry Thunder Now (Play mode)", true)]
    [MenuItem("Tools/Weather/Start Thunderstorm Now (Play mode)", true)]
    [MenuItem("Tools/Weather/Start Fog Now (Play mode)", true)]
    [MenuItem("Tools/Weather/Strike Lightning Now (Play mode)", true)]
    [MenuItem("Tools/Weather/Toggle Storm Sea Preview (Play mode)", true)]
    [MenuItem("Tools/Weather/Clear Weather (Play mode)", true)]
    [MenuItem("Tools/Weather/Print Today's Forecast (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
