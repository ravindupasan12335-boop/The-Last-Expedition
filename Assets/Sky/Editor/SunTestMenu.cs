using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Weather > Set Time (Play mode, day/night cycle off): moves the frozen sun so time-of-day effects can be
/// tested without waiting: Noon (heat shimmer), Morning, Sunset, Night (fireflies). Only while the DayNightManager
/// is turned off (when it's on, it moves the sun itself). Play mode only, so it's all undone when you stop.
/// </summary>
public static class SunTestMenu
{
    [MenuItem("Tools/Weather/Set Time/Noon (Play mode)", false, 60)]
    static void Noon() => Set(78f, "noon (sun high: heat shimmer)");

    [MenuItem("Tools/Weather/Set Time/Morning (Play mode)", false, 61)]
    static void Morning() => Set(25f, "morning");

    [MenuItem("Tools/Weather/Set Time/Sunset (Play mode)", false, 62)]
    static void Sunset() => Set(4f, "sunset");

    [MenuItem("Tools/Weather/Set Time/Night (Play mode)", false, 63)]
    static void Night() => Set(-30f, "night (fireflies come out over a few seconds)");

    static void Set(float elevation, string label)
    {
        Light sun = RenderSettings.sun;
        if (sun == null) { Debug.LogWarning("No sun: set a Directional Light as the Sun Source in Lighting settings."); return; }
        var cycle = Object.FindFirstObjectByType<DayNightCycle>();
        if (cycle != null && cycle.isActiveAndEnabled)
        {
            Debug.LogWarning("The DayNightManager is on, so it keeps moving the sun itself. Turn it off to set the time by hand.");
            return;
        }
        float yaw = sun.transform.eulerAngles.y;
        sun.transform.rotation = Quaternion.Euler(elevation, yaw, 0f);
        Debug.Log("Sun set to " + label + ".");
    }

    [MenuItem("Tools/Weather/Set Time/Noon (Play mode)", true)]
    [MenuItem("Tools/Weather/Set Time/Morning (Play mode)", true)]
    [MenuItem("Tools/Weather/Set Time/Sunset (Play mode)", true)]
    [MenuItem("Tools/Weather/Set Time/Night (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}

/// <summary>Tools > Weather > Skip To Before Noon Heat (Play mode, day/night cycle ON): jumps the running clock to
/// 10 seconds before the noon heat shimmer starts (2 min before noon), so you don't have to wait for it.</summary>
public static class NoonSkipMenu
{
    [MenuItem("Tools/Weather/Set Time/Skip To Just Before Noon Heat (cycle on)", false, 70)]
    static void Skip()
    {
        var cycle = Object.FindFirstObjectByType<DayNightCycle>();
        if (cycle == null || !cycle.isActiveAndEnabled) { Debug.LogWarning("The DayNightManager is off: use Set Time > Noon instead."); return; }
        var field = typeof(DayNightCycle).GetField("cycleTimer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (field == null) { Debug.LogWarning("Couldn't find the day/night clock (cycleTimer was renamed?)."); return; }
        field.SetValue(cycle, Mathf.Max(0f, cycle.DayLength * 0.5f - HeatShimmer.NoonWindowSeconds - 10f));
        Debug.Log("Clock moved to 10 s before the noon heat shimmer starts (it lasts 4 minutes, until 2 min after noon).");
    }

    [MenuItem("Tools/Weather/Set Time/Skip To Just Before Noon Heat (cycle on)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
