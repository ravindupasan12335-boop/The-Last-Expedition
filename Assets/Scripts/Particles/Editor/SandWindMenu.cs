using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Sand Gust Now: blow the sand around you right away (60 s, strong, towards where you look,
/// so it streams away in front of you). Sand Wind Status: is there dry sand here, and when is the next random gust.
/// </summary>
public static class SandWindMenu
{
    [MenuItem("Tools/Particles/Sand Gust Now (Play mode)", false, 90)]
    static void GustNow()
    {
        SandWind.Ensure();
        Camera cam = Camera.main;
        Vector3 dir = cam != null ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up) : Vector3.forward;
        if (SandWind.Gust(60f, 1f, dir))
            Debug.Log("Sand gust for 60 s. Stand on dry sand (not the wet strip by the water) to see it.");
        else
            Debug.LogWarning("No sand gust: rain or a storm is on, and the weather has priority (Tools > Weather > Clear Weather first).");
        Status();
    }

    [MenuItem("Tools/Particles/Sand Wind Status (Play mode)", false, 91)]
    static void Status()
    {
        SandWind.Ensure();
        Camera cam = Camera.main;
        float here = cam != null ? SandWind.SandAt(cam.transform.position) : 0f;
        Debug.Log("Sand wind: " + (SandWind.HasSand ? "terrain sand found" : "NO sand layers found on the terrain (layer/texture names need \"sand\")")
            + ", sand under you " + Mathf.RoundToInt(here * 100f) + "%"
            + (SandWind.BlockedByWeather ? ", rain/storm on: no gusts" : "")
            + (SandWind.IsBlowing ? ", blowing now (" + Mathf.RoundToInt(SandWind.Strength * 100f) + "%)" : ", next random gust in " + Mathf.RoundToInt(SandWind.NextGustIn) + " s") + ".");
    }

    [MenuItem("Tools/Particles/Sand Gust Now (Play mode)", true)]
    [MenuItem("Tools/Particles/Sand Wind Status (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
