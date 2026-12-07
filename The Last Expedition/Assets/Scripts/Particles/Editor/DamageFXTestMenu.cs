using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Damage Hit (Play mode)               blood drops for a normal hit (no health is taken).
/// Tools > Particles > Test Damage Hit, Under 50% (Play mode)    the same with the bigger count.
/// Tools > Particles > Toggle Low Health Border (Play mode)      the heartbeat border as if at 10% health (on / off).
/// </summary>
public static class DamageFXTestMenu
{
    [MenuItem("Tools/Particles/Test Damage Hit (Play mode)", false, 70)]
    static void Hit() => DamageFX.Hit(10f, 0.9f);

    [MenuItem("Tools/Particles/Test Damage Hit, Under 50% (Play mode)", false, 71)]
    static void HitHurt() => DamageFX.Hit(10f, 0.4f);

    [MenuItem("Tools/Particles/Toggle Low Health Border (Play mode)", false, 72)]
    static void Border()
    {
        DamageFX.Watch();
        DamageFX.TestHealth = DamageFX.TestHealth >= 0f ? -1f : 0.1f;
        Debug.Log(DamageFX.TestHealth >= 0f ? "Low health border ON (as if at 10% health)." : "Low health border back to the real health.");
    }

    [MenuItem("Tools/Particles/Test Damage Hit (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Damage Hit, Under 50% (Play mode)", true)]
    [MenuItem("Tools/Particles/Toggle Low Health Border (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
