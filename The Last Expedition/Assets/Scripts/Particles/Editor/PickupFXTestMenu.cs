using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Pickup Pop (Play mode): the pickup pop on whatever you're looking at (within 5 m; it
/// isn't picked up), or on a spot on the ground in front of you.
/// </summary>
public static class PickupFXTestMenu
{
    [MenuItem("Tools/Particles/Test Pickup Pop (Play mode)", false, 81)]
    static void Test()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Transform c = cam.transform;
        foreach (var h in Physics.RaycastAll(c.position, c.forward, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore))
        {
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            if (h.collider is TerrainCollider) { PickupFX.Pop(new Bounds(h.point + Vector3.up * 0.06f, Vector3.one * 0.12f)); return; }
            PickupFX.Pop(h.rigidbody != null ? h.rigidbody.gameObject : h.collider.gameObject);
            Debug.Log("Pickup pop on \"" + h.collider.name + "\" (not picked up).");
            return;
        }
        Vector3 at = c.position + Vector3.ProjectOnPlane(c.forward, Vector3.up).normalized * 1.5f;
        if (Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out RaycastHit g, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore)) at = g.point;
        PickupFX.Pop(new Bounds(at + Vector3.up * 0.06f, Vector3.one * 0.12f));
    }

    [MenuItem("Tools/Particles/Test Pickup Pop (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
