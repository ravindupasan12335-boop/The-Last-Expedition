using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Shore Foam: check that the shore foam particles are running, and make them easy to spot.
/// </summary>
static class ShorelineFoamMenu
{
    static Color savedColor;
    static bool highlighted;

    [MenuItem("Tools/Particles/Shore Foam Status (Play mode)")]
    static void Status()
    {
        if (!Application.isPlaying) { Debug.LogWarning("Shore foam only runs in Play mode."); return; }
        var f = Object.FindFirstObjectByType<ShorelineFoam>();
        if (f == null) { Debug.LogWarning("No ShorelineFoam in the scene (it lives on the \"Particle FX\" object)."); return; }
        var o = f.ocean != null ? f.ocean : OceanSurface.Instance;
        Debug.Log("Shore foam on \"" + f.gameObject.name + "\": "
            + (f.isActiveAndEnabled ? "on" : "TURNED OFF") + ", ocean " + (o == null ? "MISSING" : o.HasShoreMap ? "ok" : "has NO shore map")
            + ", shoreline points traced " + f.ShorePointCount + (f.ScanHitLimit ? " (HIT THE LIMIT)" : "") + ", near you " + f.NearbyPointCount + " (within " + f.activeRadius + " m of " + f.Centre + ")"
            + ", water edge found " + Mathf.RoundToInt(f.EdgeFoundRate * 100f) + "% of tries"
            + ", foam pieces alive " + f.LiveFoam + ", spray " + f.LiveSpray + ".\n"
            + (f.NearbyPointCount == 0 ? "No shoreline near you: walk to a beach." : f.LiveFoam == 0 ? "Shoreline is near but no foam is alive: check the Console for warnings." : "It is running."), f);
    }

    [MenuItem("Tools/Particles/Shore Foam Highlight (Play mode)")]
    static void Highlight()
    {
        if (!Application.isPlaying) { Debug.LogWarning("Shore foam only runs in Play mode."); return; }
        var f = Object.FindFirstObjectByType<ShorelineFoam>();
        if (f == null) { Debug.LogWarning("No ShorelineFoam in the scene."); return; }
        if (!highlighted) { savedColor = f.foamColor; f.foamColor = new Color(1f, 0.45f, 0.1f, 1f); }
        else f.foamColor = savedColor;
        highlighted = !highlighted;
        Debug.Log(highlighted ? "Shore foam is orange now, so you can tell it apart from the ocean's own foam. Run this again to go back."
                              : "Shore foam colour restored.");
    }

    [MenuItem("Tools/Particles/Shore Foam Test Spawn In Front (Play mode)")]
    static void TestSpawn()
    {
        if (!Application.isPlaying) { Debug.LogWarning("Shore foam only runs in Play mode."); return; }
        var f = Object.FindFirstObjectByType<ShorelineFoam>();
        if (f == null) { Debug.LogWarning("No ShorelineFoam in the scene."); return; }
        Camera cam = Camera.main;
        if (cam == null) { Debug.LogWarning("No camera tagged MainCamera."); return; }
        Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        Vector3 centre = cam.transform.position + fwd * 6f;
        // Drop onto whatever is below (sand) so the test pieces are near where you are looking
        if (Physics.Raycast(centre + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore))
            centre.y = hit.point.y;
        Debug.Log("Shore foam test: " + f.DebugSpawnAt(centre) + ". Look 6 m ahead: you should see big foam pieces for 8 seconds.", f);
        Status();
    }
}
