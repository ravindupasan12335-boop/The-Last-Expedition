using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Toggle Storm Spray Preview (full storm spray on the sea now, any weather) and Storm Spray Status.
/// The real thing comes with Tools > Weather > Start Thunderstorm Now / Start Dry Thunder Now (it builds up over ~10 s).
/// </summary>
public static class StormSprayMenu
{
    [MenuItem("Tools/Particles/Toggle Storm Spray Preview (Play mode)", false, 150)]
    static void Toggle()
    {
        StormSpray.Ensure();
        StormSpray.Preview = !StormSpray.Preview;
        Debug.Log("Storm spray preview " + (StormSpray.Preview ? "ON: the sea in front of you gets up over ~10 s (look out over open water)." : "OFF: only in storms again (dies down over ~10 s)."));
    }

    [MenuItem("Tools/Particles/Storm Spray Status (Play mode)", false, 151)]
    static void Status() => Debug.Log("Storm spray: " + StormSpray.Status());

    [MenuItem("Tools/Particles/Toggle Storm Spray Preview (Play mode)", true)]
    [MenuItem("Tools/Particles/Storm Spray Status (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
