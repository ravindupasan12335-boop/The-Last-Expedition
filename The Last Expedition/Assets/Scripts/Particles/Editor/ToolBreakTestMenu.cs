using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Tool Break (Play mode): the tool-snapping burst in front of the player.
/// Uses the tool in your hand (the axe, or anything you're holding) so the fragments match what it's made of;
/// with empty hands a wooden stand-in. The tool itself is NOT broken or removed (there is no durability yet).
/// </summary>
public static class ToolBreakTestMenu
{
    [MenuItem("Tools/Particles/Test Tool Break (Play mode)", false, 30)]
    static void TestToolBreak()
    {
        GameObject tool = null;
        foreach (var vm in Object.FindObjectsByType<FirstPersonViewModel>(FindObjectsSortMode.None))
            if (vm.IsEquipped) { tool = vm.gameObject; break; }
        if (tool == null)
            foreach (var l in Object.FindObjectsByType<LiftableObject>(FindObjectsSortMode.None))
                if (l.IsHeld) { tool = l.gameObject; break; }
        ToolBreakFX.Snap(tool);
        Debug.Log(tool != null ? "Tool break test with \"" + tool.name + "\" (it isn't really broken)." : "Tool break test (empty hands: wooden stand-in).");
    }

    /// <summary>Tools > Particles > Test Crafting Puff (Play mode): the finished-crafting burst, as for an axe (sticks + stones).</summary>
    [MenuItem("Tools/Particles/Test Crafting Puff (Play mode)", false, 31)]
    static void TestCraftingPuff()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        CraftFX.Crafted(cam.transform.position + cam.transform.forward * 0.6f - cam.transform.up * 0.12f, "Stick", "Stone");
    }

    [MenuItem("Tools/Particles/Test Eating (Play mode)", false, 32)]
    static void TestEating() => ConsumeFX.Eat("Fried Fish");

    [MenuItem("Tools/Particles/Test Drinking (Play mode)", false, 33)]
    static void TestDrinking() => ConsumeFX.Drink("Coconut");

    /// <summary>
    /// Tools > Particles > Test Melee Hits (Play mode): hits whatever you are looking at (within 4 m) as an axe would,
    /// so you see the real effect for that surface. Looking at nothing: blood, metal sparks, stone and dust side by side.
    /// Nothing is damaged.
    /// </summary>
    [MenuItem("Tools/Particles/Test Melee Hits (Play mode)", false, 34)]
    static void TestMeleeHits()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Transform c = cam.transform;
        foreach (var h in Physics.RaycastAll(c.position, c.forward, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore))
        {
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            HitFX.MeleeHit(h, c.position, c.forward, 1f, true);
            Debug.Log("Melee hit test on \"" + h.collider.name + "\".");
            return;
        }
        Vector3 at = c.position + c.forward * 1.6f, right = c.right * 0.5f, back = -c.forward;
        HitFX.Bleed(at - right * 1.5f, back, c.forward, 1f);
        HitFX.Sparks(at - right * 0.5f, back, c.forward, 1f, true);
        HitFX.Sparks(at + right * 0.5f, back, c.forward, 1f, false);
        HitFX.Grit(at + right * 0.5f, back, c.forward, new Color(0.55f, 0.53f, 0.5f), 1f);
        HitFX.Puff(at + right * 1.5f, back, c.forward, new Color(0.8f, 0.72f, 0.58f), 1f, 1f);
        Debug.Log("Melee hit test (nothing in front): blood, metal sparks, stone, dust from left to right.");
    }

    /// <summary>
    /// Tools > Particles > Test Projectile Trail (Play mode): throws a stand-in spear (a thin pole) from the camera so
    /// you can see its air trail. It lands, and is removed after 8 seconds. Throwing a real spear shows it too.
    /// </summary>
    [MenuItem("Tools/Particles/Test Projectile Trail (Play mode)", false, 35)]
    static void TestProjectileTrail()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Transform c = cam.transform;
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Test Spear (trail)";
        pole.transform.localScale = new Vector3(0.04f, 0.8f, 0.04f);
        pole.transform.SetPositionAndRotation(c.position + c.forward * 1.2f - c.up * 0.1f, Quaternion.LookRotation(c.forward) * Quaternion.Euler(90f, 0f, 0f));
        var rb = pole.AddComponent<Rigidbody>();
        rb.mass = 1.5f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = c.forward * 24f + Vector3.up * 2.5f;
        ProjectileTrailFX.Attach(pole.transform);
        Object.Destroy(pole, 8f);
    }

    [MenuItem("Tools/Particles/Test Projectile Trail (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Melee Hits (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Eating (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Drinking (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Crafting Puff (Play mode)", true)]
    [MenuItem("Tools/Particles/Test Tool Break (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
