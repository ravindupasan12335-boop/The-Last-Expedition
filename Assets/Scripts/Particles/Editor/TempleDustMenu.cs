using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Temple Dust Status / Shake Temple Ceiling Here / Trickle Sand Here, and Spin Trap Debris Status.
/// </summary>
public static class TempleDustMenu
{
    [MenuItem("Tools/Particles/Temple Dust Status (Play mode)", false, 120)]
    static void Status() => Debug.Log("Temple dust: " + TempleDust.Status());

    [MenuItem("Tools/Particles/Shake Temple Ceiling Here (Play mode)", false, 121)]
    static void Shake()
    {
        Camera cam = Camera.main;
        if (cam == null) { Debug.LogWarning("No main camera."); return; }
        Vector3 p = cam.transform.position + Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized * 3f;
        int found = TempleDust.ShakeCeiling(p, 4f, 1.2f);
        Debug.Log(found > 0 ? "Shook the ceiling 3 m in front of you: stuff falls from " + found + " spots." : "No ceiling found above the spot 3 m in front of you (the ceiling has no collider?), so nothing fell.");
    }

    [MenuItem("Tools/Particles/Trickle Sand Here (Play mode)", false, 122)]
    static void Trickle()
    {
        Camera cam = Camera.main;
        if (cam == null) { Debug.LogWarning("No main camera."); return; }
        Vector3 p = cam.transform.position + Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized * 2f;
        Debug.Log(TempleDust.TrickleAt(p, 6f) ? "Sand trickling from the ceiling 2 m in front of you for 6 s." : "No ceiling above that spot.");
    }

    [MenuItem("Tools/Particles/Spin Trap Debris Status (Play mode)", false, 123)]
    static void Debris() => Debug.Log("Spin trap debris: " + SpinTrapDebris.Status());

    [MenuItem("Tools/Particles/Temple Dust Status (Play mode)", true)]
    [MenuItem("Tools/Particles/Shake Temple Ceiling Here (Play mode)", true)]
    [MenuItem("Tools/Particles/Trickle Sand Here (Play mode)", true)]
    [MenuItem("Tools/Particles/Spin Trap Debris Status (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
