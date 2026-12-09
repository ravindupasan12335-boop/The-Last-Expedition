using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Toggle Jungle Motes Preview (Play mode): shows the jungle pollen and dust at full amount
/// wherever you are, day or night, ignoring how many trees are around. Run it again to go back to normal.
/// </summary>
public static class JungleMotesMenu
{
    [MenuItem("Tools/Particles/Toggle Jungle Motes Preview (Play mode)", false, 89)]
    static void Toggle()
    {
        JungleMotes.Ensure();
        JungleMotes.Preview = !JungleMotes.Preview;
        Debug.Log(JungleMotes.Preview
            ? "Jungle motes preview ON: full amount here. They glitter where sunlight reaches them (best in shade with sun gaps)."
            : "Jungle motes preview off: amount follows the trees, time of day and rain again.");
    }

    [MenuItem("Tools/Particles/Toggle Jungle Motes Preview (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
