using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Toggle Insects Preview: butterflies and gnat swarms anywhere around you and in any weather
/// (butterflies still only by day: Tools > Weather > Set Time > Noon). Insects Status: how many are out and why.
/// </summary>
public static class InsectsMenu
{
    [MenuItem("Tools/Particles/Toggle Insects Preview (Play mode)", false, 130)]
    static void Toggle()
    {
        Insects.Ensure();
        Insects.Preview = !Insects.Preview;
        Debug.Log("Insects preview " + (Insects.Preview
            ? "ON: butterflies and gnat swarms all around you, any weather (butterflies need daylight; gnat swarms are thickest at sunrise and sunset). They drift in over a few seconds."
            : "OFF: only where they live again (flowers, plants, ponds), and they hide from rain, storms and wind."));
    }

    [MenuItem("Tools/Particles/Insects Status (Play mode)", false, 131)]
    static void Status() => Debug.Log("Insects: " + Insects.Status());

    [MenuItem("Tools/Particles/Toggle Insects Preview (Play mode)", true)]
    [MenuItem("Tools/Particles/Insects Status (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
