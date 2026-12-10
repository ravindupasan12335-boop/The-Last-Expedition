using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Add Checkpoint Aura To Selected   adds CheckpointAura to the selected shelters / beds (undoable).
/// Tools > Particles > Place Test Checkpoint             Play mode: a stand-in bed in front of you, made the active spot.
/// </summary>
public static class CheckpointAuraMenu
{
    [MenuItem("Tools/Particles/Add Checkpoint Aura To Selected", false, 60)]
    static void Add()
    {
        int added = 0;
        foreach (var go in Selection.gameObjects)
        {
            if (go.GetComponent<CheckpointAura>() != null) continue;
            Undo.AddComponent<CheckpointAura>(go);
            added++;
        }
        Debug.Log("Checkpoint aura added to " + added + " object(s). Only one can be active at a time (Start Active).");
    }

    [MenuItem("Tools/Particles/Add Checkpoint Aura To Selected", true)]
    static bool HasSelection() => Selection.gameObjects.Length > 0;

    [MenuItem("Tools/Particles/Place Test Checkpoint (Play mode)", false, 61)]
    static void PlaceTest()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        Vector3 at = cam.transform.position + flat * 3f;
        if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 20f, ~(1 << 2), QueryTriggerInteraction.Ignore)) at = hit.point;
        var bed = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bed.name = "Test Checkpoint (bed stand-in)";
        bed.transform.localScale = new Vector3(1f, 0.25f, 2f);
        bed.transform.position = at + Vector3.up * 0.125f;
        bed.transform.rotation = Quaternion.LookRotation(flat);
        CheckpointAura.MakeActive(bed);
        Debug.Log("Test checkpoint placed and made the active spot. Place another to see the first one turn off.");
    }

    [MenuItem("Tools/Particles/Place Test Checkpoint (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
