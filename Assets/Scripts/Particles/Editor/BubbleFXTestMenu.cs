using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Bubbles (Play mode): a cloud of bubbles under the water you're looking at.
/// Tools > Particles > Drop Test Rock In Water (Play mode): drops a stand-in rock (a grey ball with a Rigidbody)
/// into the water you're looking at, to see the bubbles a dropped item makes. It removes itself after 20 s.
/// Breath bubbles: walk out until your head is under the water.
/// </summary>
public static class BubbleFXTestMenu
{
    [MenuItem("Tools/Particles/Test Bubbles (Play mode)", false, 86)]
    static void Test()
    {
        if (!WaterAhead(out Vector3 at, out float surface)) return;
        BubbleFX.Burst(new Vector3(at.x, surface - 0.8f, at.z), 1f, 0.4f);
        Debug.Log("Bubbles under the water ahead.");
    }

    [MenuItem("Tools/Particles/Drop Test Rock In Water (Play mode)", false, 87)]
    static void DropRock()
    {
        if (!WaterAhead(out Vector3 at, out float surface)) return;
        var rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        rock.name = "Test Rock (bubbles)";
        rock.transform.position = new Vector3(at.x, surface + 2f, at.z);
        rock.transform.localScale = Vector3.one * 0.35f;
        rock.GetComponent<Renderer>().material.color = new Color(0.4f, 0.4f, 0.38f);
        var rb = rock.AddComponent<Rigidbody>();
        rb.mass = 3f;
        rb.linearDamping = 0.5f;
        BubbleFX.Watch(rb);
        Object.Destroy(rock, 20f);
        Debug.Log("Dropping a test rock into the water.");
    }

    static bool WaterAhead(out Vector3 at, out float surface)
    {
        at = Vector3.zero;
        surface = 0f;
        Camera cam = Camera.main;
        if (cam == null) return false;
        Transform c = cam.transform;
        float stop = 60f;
        if (Physics.Raycast(c.position, c.forward, out RaycastHit hit, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore)) stop = hit.distance;
        for (float d = 1f; d <= stop + 0.5f; d += 0.25f)
        {
            Vector3 p = c.position + c.forward * d;
            if (ParticleFX.InWater(p, out surface)) { at = p; return true; }
        }
        Debug.Log("Look down at the sea or a pond first.");
        return false;
    }

    [MenuItem("Tools/Particles/Test Bubbles (Play mode)", true)]
    [MenuItem("Tools/Particles/Drop Test Rock In Water (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
