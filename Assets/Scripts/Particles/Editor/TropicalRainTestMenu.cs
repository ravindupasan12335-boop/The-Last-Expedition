using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Tropical Rain (Play mode): shows the rain sheets, splashes and ground spray without
/// starting the weather (no falling streaks or sound: for those use Tools > Weather > Start Rain). Stop = back to the real rain.
/// </summary>
public static class TropicalRainTestMenu
{
    [MenuItem("Tools/Particles/Test Tropical Rain/Light (Play mode)", false, 94)]
    static void Light() => Set(0.4f);

    [MenuItem("Tools/Particles/Test Tropical Rain/Heavy (Play mode)", false, 95)]
    static void Heavy() => Set(1f);

    [MenuItem("Tools/Particles/Test Tropical Rain/Stop", false, 96)]
    static void Stop() => Set(-1f);

    static void Set(float v)
    {
        TropicalRainFX.Ensure();
        TropicalRainFX.TestIntensity = v;
        Debug.Log(v < 0f ? "Tropical rain test off (follows the real rain again)." : "Tropical rain test at " + Mathf.RoundToInt(v * 100f) + "%: sheets in the distance, splashes on the ground and roofs.");
    }

    [MenuItem("Tools/Particles/Test Tropical Rain/Splash Status (Play mode)", false, 97)]
    static void Status()
    {
        Debug.Log("Rain splashes: " + TropicalRainFX.SplashesLastSecond + " in the last second. Rays skipped: " + TropicalRainFX.SkipReport + ".");
    }

    [MenuItem("Tools/Particles/Test Tropical Rain/Splash Status (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Tropical Rain/Light (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Tropical Rain/Heavy (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
