using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Particles > Shake Nearest Tree: a burst of falling leaves (and petals) from the tree nearest to where
/// you look. Toggle Leaf Fall Preview: 10x as many leaves from every tree around you, to judge the look quickly.
/// </summary>
public static class LeafFallMenu
{
    [MenuItem("Tools/Particles/Shake Nearest Tree (Play mode)", false, 92)]
    static void ShakeNearest()
    {
        LeafFall.Ensure();
        Camera cam = Camera.main;
        if (cam == null) { Debug.LogWarning("No camera tagged MainCamera."); return; }
        Vector3 at = cam.transform.position + Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized * 6f;
        bool tree = LeafFall.Shake(at, 1.5f);
        Debug.Log((tree ? "Shook the nearest tree." : "No tree within 10 m of the spot 6 m ahead: leaves dropped from there instead.")
            + " Trees dropping leaves near you: " + LeafFall.TreesNearby + " (" + LeafFall.PalmsNearby + " palms); trees painted on the terrain: " + LeafFall.TerrainTreeCount + ".");
    }

    [MenuItem("Tools/Particles/Toggle Leaf Fall Preview (Play mode)", false, 93)]
    static void TogglePreview()
    {
        LeafFall.Ensure();
        LeafFall.Preview = !LeafFall.Preview;
        Debug.Log(LeafFall.Preview ? "Leaf fall preview ON: 10x as many leaves." : "Leaf fall preview off: back to the occasional leaf.");
    }

    [MenuItem("Tools/Particles/Shake Nearest Tree (Play mode)", true)]
    [MenuItem("Tools/Particles/Toggle Leaf Fall Preview (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}
