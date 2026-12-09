using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Ceiling Dust (Play mode): a trickle of dust (and maybe pebbles) from the nearest temple
/// ceiling, a few metres from you. The drips run by themselves: just walk into the temple.
/// </summary>
public static class CeilingDripsTestMenu
{
    [MenuItem("Tools/Particles/Test Ceiling Dust (Play mode)", false, 51)]
    static void Test()
    {
        if (!CeilingDrips.TestNearest()) Debug.Log("No temple ceiling found (CeilingDrips puts itself on temple roofs in Play mode).");
    }

    [MenuItem("Tools/Particles/Test Ceiling Dust (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
