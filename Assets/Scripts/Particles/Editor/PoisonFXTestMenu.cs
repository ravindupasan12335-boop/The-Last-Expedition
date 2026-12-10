using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Poisoned Player            Play mode: 10 seconds of poison haze on the player.
/// Tools > Particles > Cure Poison                     Play mode: stops it.
/// Tools > Particles > Add Toxic Haze To Selected      adds PoisonHaze to the selected plants (undoable).
/// </summary>
public static class PoisonFXTestMenu
{
    [MenuItem("Tools/Particles/Test Poisoned Player (Play mode)", false, 40)]
    static void Poisoned() => PoisonFX.Poison(10f);

    [MenuItem("Tools/Particles/Cure Poison (Play mode)", false, 42)]
    static void Cure() => PoisonFX.Cure();

    /// <summary>Tools > Particles > Test Heal Flash (Play mode): the healing flash, as for a medium heal (no health is added).</summary>
    [MenuItem("Tools/Particles/Test Heal Flash (Play mode)", false, 44)]
    static void HealFlash() => HealFX.Flash(25f);

    [MenuItem("Tools/Particles/Test Heal Flash (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Poisoned Player (Play mode)", true)]
    [MenuItem("Tools/Particles/Cure Poison (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;

    [MenuItem("Tools/Particles/Add Toxic Haze To Selected", false, 43)]
    static void AddHaze()
    {
        int added = 0;
        foreach (var go in Selection.gameObjects)
        {
            if (go.GetComponent<PoisonHaze>() != null) continue;
            Undo.AddComponent<PoisonHaze>(go);
            added++;
        }
        Debug.Log("Toxic haze added to " + added + " object(s).");
    }

    [MenuItem("Tools/Particles/Add Toxic Haze To Selected", true)]
    static bool HasSelection() => Selection.gameObjects.Length > 0;
}
