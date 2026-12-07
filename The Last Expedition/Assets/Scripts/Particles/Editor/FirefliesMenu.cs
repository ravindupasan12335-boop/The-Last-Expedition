using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Toggle Fireflies Preview: fireflies and glow bugs anywhere around you (not only where
/// they live). Still only at night. Fireflies Status: how dark it is, how many are out, what's around you.
/// </summary>
public static class FirefliesMenu
{
    [MenuItem("Tools/Particles/Toggle Fireflies Preview (Play mode)", false, 98)]
    static void Toggle()
    {
        Fireflies.Ensure();
        Fireflies.Preview = !Fireflies.Preview;
        Debug.Log(Fireflies.Preview ? "Fireflies preview ON: anywhere around you, but only at night (it is " + (Fireflies.IsNight ? "night now" : "day now: they will come out after dark") + ")." : "Fireflies preview off: only at night, where they live.");
    }

    [MenuItem("Tools/Particles/Fireflies Status (Play mode)", false, 99)]
    static void Status()
    {
        Fireflies.Ensure();
        Debug.Log("Fireflies: " + Fireflies.Status() + ".");
    }

    [MenuItem("Tools/Particles/Toggle Fireflies Preview (Play mode)", true)]
    [MenuItem("Tools/Particles/Fireflies Status (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
