using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Toggle Underwater Motes Preview (Play mode): shows the underwater plankton and sediment in the
/// air around the camera, to look at them without diving. Run it again to turn the preview off.
/// </summary>
public static class UnderwaterMotesMenu
{
    [MenuItem("Tools/Particles/Toggle Underwater Motes Preview (Play mode)", false, 88)]
    static void Toggle()
    {
        UnderwaterMotes.Ensure();
        UnderwaterMotes.Preview = !UnderwaterMotes.Preview;
        Debug.Log(UnderwaterMotes.Preview ? "Underwater motes preview ON (showing in the air around you)." : "Underwater motes preview off (only under water now).");
    }

    [MenuItem("Tools/Particles/Toggle Underwater Motes Preview (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
