using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Rain Ripples (Play mode): fakes rain on the water so the ripples can be seen before the
/// game has rain. Light, Heavy, or Stop. (The real weather will just set RainRippleFX.Intensity.)
/// </summary>
public static class RainRippleTestMenu
{
    [MenuItem("Tools/Particles/Test Rain Ripples/Light (Play mode)", false, 83)]
    static void Light() => Set(0.35f);

    [MenuItem("Tools/Particles/Test Rain Ripples/Heavy (Play mode)", false, 84)]
    static void Heavy() => Set(1f);

    [MenuItem("Tools/Particles/Test Rain Ripples/Stop", false, 85)]
    static void Stop() => Set(0f);

    static void Set(float v)
    {
        RainRippleFX.TestIntensity = v > 0f ? v : -1f;
        if (v > 0f) RainRippleFX.Intensity = Mathf.Max(RainRippleFX.Intensity, 0.001f);   // wakes the ripple system up
        Debug.Log(v > 0f ? "Rain ripples on (intensity " + v + "). Look at the sea or a pond." : "Rain ripples test off (following the real rain again).");
    }

    [MenuItem("Tools/Particles/Test Rain Ripples/Light (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Rain Ripples/Heavy (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Rain Ripples/Stop", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
