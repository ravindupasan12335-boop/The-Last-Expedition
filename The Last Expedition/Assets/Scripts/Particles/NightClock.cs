using UnityEngine;

/// <summary>
/// How dark it is (0 = day, 1 = full night), for night-only effects (glowing plankton, fireflies).
/// Goes by the day/night clock when the DayNightManager is running (its own sun, whatever the lights do);
/// with it off, by the sun light's height (what Tools > Weather > Set Time moves). No sun at all = day.
/// </summary>
public static class NightClock
{
    static DayNightCycle cycle;
    static float nextFind;

    /// <summary>0 = sun up (from a little above the horizon), 1 = sun well below it.</summary>
    public static float Darkness() => Darkness(out _);

    public static float Darkness(out string source)
    {
        if ((cycle == null || !cycle.isActiveAndEnabled) && Time.unscaledTime >= nextFind)
        {
            nextFind = Time.unscaledTime + 2f;
            cycle = Object.FindFirstObjectByType<DayNightCycle>();
        }
        float sunHeight;
        if (cycle != null && cycle.isActiveAndEnabled)
        {
            sunHeight = cycle.SunDirection.y;
            source = "day/night clock";
        }
        else
        {
            Light s = RenderSettings.sun;
            if (s == null) { source = "no sun light: treated as day"; return 0f; }
            sunHeight = -s.transform.forward.y;
            source = "sun light (cycle off)";
        }
        return ParticleFX.Smooth(0.03f, -0.15f, sunHeight);
    }
}
