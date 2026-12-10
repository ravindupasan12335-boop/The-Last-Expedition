using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Plant Cut (Play mode): the plant-cutting burst in front of you. Each use shows the next kind:
/// grass, bush (leafy), vine, berry bush.
/// </summary>
public static class PlantCutTestMenu
{
    static int next;

    [MenuItem("Tools/Particles/Test Plant Cut (Play mode)", false, 80)]
    static void Test()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Transform c = cam.transform;
        var kind = (PlantCutFX.Kind)(next++ % 4);
        Vector3 at = c.position + c.forward * 1.3f - Vector3.up * 0.5f;
        PlantCutFX.Cut(at, -c.forward, c.right, kind);
        Debug.Log("Plant cut test: " + kind + " (use again for the next kind).");
    }

    [MenuItem("Tools/Particles/Test Plant Cut (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
