using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Toggle Heat Shimmer Preview: full-strength shimmer now, whatever the time of day and weather
/// (still only over sunlit sand and rock, 8-70 m in front of you). Heat Shimmer Status: how hot it is and what it finds.
/// </summary>
public static class HeatShimmerMenu
{
    [MenuItem("Tools/Particles/Toggle Heat Shimmer Preview (Play mode)", false, 100)]
    static void Toggle()
    {
        HeatShimmer.Ensure();
        HeatShimmer.Preview = !HeatShimmer.Preview;
        Debug.Log(HeatShimmer.Preview
            ? "Heat shimmer preview ON: look along a sunny beach or bare rock, low over the ground 8-70 m ahead (it builds up over a few seconds)."
            : "Heat shimmer preview off: only around noon on clear days.");
    }

    [MenuItem("Tools/Particles/Heat Shimmer Status (Play mode)", false, 101)]
    static void Status()
    {
        HeatShimmer.Ensure();
        Debug.Log("Heat shimmer: " + HeatShimmer.Status() + ".");
    }

    [MenuItem("Tools/Particles/Toggle Heat Shimmer Preview (Play mode)", true)]
    [MenuItem("Tools/Particles/Heat Shimmer Status (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
