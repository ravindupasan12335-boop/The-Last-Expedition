using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Sky > Enable Day-Night Cycle + Weather.
/// Turns on the open scene's DayNightManager (DayNightCycle) and puts a WeatherDirector in the scene, so the game runs a
/// full day/night cycle (Day + Night minutes below = 35 minutes) with the daily weather plan (storms, rain, fog).
/// The director must be in the scene (not only auto-added at runtime) so a built game keeps the lightning bolt shader.
/// Only changes those two components; safe to rerun.
/// </summary>
static class TLEDayNightSetup
{
    const float DayMinutes = 20f, NightMinutes = 15f;

    [MenuItem("Tools/The Last Expedition/Sky/Enable Day-Night Cycle + Weather")]
    static void Enable()
    {
        var cycle = Object.FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);
        if (cycle == null) { Debug.LogWarning("No DayNightCycle (DayNightManager) in the open scene."); return; }

        Undo.RecordObject(cycle.gameObject, "Enable day/night");
        cycle.gameObject.SetActive(true);
        cycle.enabled = true;
        var so = new SerializedObject(cycle);
        so.FindProperty("dayDurationMinutes").floatValue = DayMinutes;
        so.FindProperty("nightDurationMinutes").floatValue = NightMinutes;
        so.ApplyModifiedProperties();

        EditorApplication.ExecuteMenuItem("Tools/Weather/Add Weather Director To Scene");
        var director = Object.FindFirstObjectByType<WeatherDirector>(FindObjectsInactive.Include);
        if (director != null)
        {
            Undo.RecordObject(director, "Weather director lengths");
            director.enabled = true;
            director.dayNight = cycle;
            director.setDayNightLengths = true;   // the director sets the cycle's lengths at start: keep them the same
            director.dayMinutes = DayMinutes;
            director.nightMinutes = NightMinutes;
            EditorUtility.SetDirty(director);
        }
        else Debug.LogWarning("Could not add a Weather Director (no WeatherController in the scene?).");

        EditorSceneManager.MarkSceneDirty(cycle.gameObject.scene);
        EditorSceneManager.SaveScene(cycle.gameObject.scene);
        string msg = "Day/night cycle on: " + DayMinutes + " min day + " + NightMinutes + " min night; weather director "
                   + (director != null ? "in the scene on \"" + director.name + "\"" : "MISSING") + ". Scene saved.";
        Debug.Log(msg);
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/daynight.txt", msg);
    }
}
