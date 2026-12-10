using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Dive Splash (Play mode): a big entry splash on the water you're looking at
/// (the sea or a pond, up to 60 m away). The wading rings and wake show by walking into the water.
/// </summary>
public static class SwimFXTestMenu
{
    [MenuItem("Tools/Particles/Test Dive Splash (Play mode)", false, 82)]
    static void Test()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Transform c = cam.transform;
        float stop = 60f;
        if (Physics.Raycast(c.position, c.forward, out RaycastHit hit, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore)) stop = hit.distance;
        for (float d = 1f; d <= stop + 0.5f; d += 0.25f)
        {
            Vector3 p = c.position + c.forward * d;
            if (ParticleFX.InWater(p, out float y))
            {
                SwimFX.Splash(new Vector3(p.x, y, p.z), 1.2f);
                Debug.Log("Dive splash on the water " + d.ToString("0") + " m away.");
                return;
            }
        }
        Debug.Log("Test Dive Splash: look down at the sea or a pond first.");
    }

    [MenuItem("Tools/Particles/Test Dive Splash (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
