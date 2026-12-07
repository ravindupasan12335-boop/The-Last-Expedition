using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Test Signal Flare (Play mode): fires a red flare where you look (aim up for the best
/// burst), like the flare gun does, without needing the gun or ammo.
/// </summary>
public static class FlareFXTestMenu
{
    [MenuItem("Tools/Particles/Test Signal Flare (Play mode)", false, 50)]
    static void Fire()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Transform c = cam.transform;
        Color red = new Color(1f, 0.15f, 0.1f);

        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Test Flare";
        go.transform.position = c.position + c.forward * 1f;
        go.transform.localScale = Vector3.one * 0.06f;
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit != null)
        {
            var mat = new Material(lit);
            mat.SetColor("_BaseColor", red);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", red * 8f);
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }
        var light = new GameObject("Flare Light").AddComponent<Light>();
        light.transform.SetParent(go.transform, false);
        light.type = LightType.Point;
        light.color = red;
        light.intensity = 8f;
        light.range = 25f;

        foreach (var own in c.root.GetComponentsInChildren<Collider>())
            Physics.IgnoreCollision(go.GetComponent<Collider>(), own);
        var rb = go.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = (Quaternion.AngleAxis(-3f, c.right) * c.forward) * 35f;
        var p = go.AddComponent<FlareProjectile>();
        p.gravityScale = 0.35f;
        p.burnTime = 12f;
        p.fadeTime = 2f;
        p.intensity = 8f;
        FlareFX.Attach(go, red);
    }

    [MenuItem("Tools/Particles/Test Signal Flare (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
