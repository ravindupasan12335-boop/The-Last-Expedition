using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shared helpers for the visible body of water under the surface (the box / cylinder you see
/// from the side and when you're under water). Used by OceanSurface and WaterBody.
/// </summary>
public static class WaterVolumeUtil
{
    public const string ShaderName = "TheLastExpedition/WaterVolume";
    public const string MaterialPath = "Assets/Water/Materials/Water Volume.mat";

    public static readonly int ColorId = Shader.PropertyToID("_VolColor");
    public static readonly int DeepColorId = Shader.PropertyToID("_VolDeepColor");
    public static readonly int DeepAtId = Shader.PropertyToID("_VolDeepAt");
    public static readonly int VisibilityId = Shader.PropertyToID("_VolVisibility");
    public static readonly int SizeId = Shader.PropertyToID("_VolSize");
    public static readonly int UseOceanFlagId = Shader.PropertyToID("_VolUseOceanFlag");

    /// <summary>Closed box from y = -depth up to y = 0, faces pointing out.</summary>
    public static void AppendBox(List<Vector3> verts, List<int> tris, float halfX, float depth, float halfZ)
    {
        int b = verts.Count;
        verts.Add(new Vector3(-halfX, -depth, -halfZ)); // 0
        verts.Add(new Vector3(halfX, -depth, -halfZ));  // 1
        verts.Add(new Vector3(halfX, -depth, halfZ));   // 2
        verts.Add(new Vector3(-halfX, -depth, halfZ));  // 3
        verts.Add(new Vector3(-halfX, 0f, -halfZ));     // 4
        verts.Add(new Vector3(halfX, 0f, -halfZ));      // 5
        verts.Add(new Vector3(halfX, 0f, halfZ));       // 6
        verts.Add(new Vector3(-halfX, 0f, halfZ));      // 7
        int[] q =
        {
            0, 1, 2, 3, // bottom (faces down)
            4, 7, 6, 5, // top (faces up)
            0, 4, 5, 1, // -Z
            1, 5, 6, 2, // +X
            2, 6, 7, 3, // +Z
            3, 7, 4, 0, // -X
        };
        for (int i = 0; i < q.Length; i += 4)
        {
            tris.Add(b + q[i]); tris.Add(b + q[i + 1]); tris.Add(b + q[i + 2]);
            tris.Add(b + q[i]); tris.Add(b + q[i + 2]); tris.Add(b + q[i + 3]);
        }
    }

    /// <summary>Closed cylinder (ellipse when halfX != halfZ) from y = -depth up to y = 0, faces pointing out.</summary>
    public static void AppendCylinder(List<Vector3> verts, List<int> tris, float halfX, float depth, float halfZ, int segments = 48)
    {
        // Slightly bigger than the true circle so the flat sides never cut into it.
        float grow = 1f / Mathf.Cos(Mathf.PI / segments);
        int b = verts.Count;
        verts.Add(new Vector3(0f, -depth, 0f)); // b: bottom centre
        verts.Add(Vector3.zero);                // b+1: top centre
        for (int s = 0; s < segments; s++)
        {
            float a = s / (float)segments * Mathf.PI * 2f;
            float x = Mathf.Cos(a) * halfX * grow, z = Mathf.Sin(a) * halfZ * grow;
            verts.Add(new Vector3(x, -depth, z)); // b+2+2s
            verts.Add(new Vector3(x, 0f, z));     // b+3+2s
        }
        for (int s = 0; s < segments; s++)
        {
            int s1 = (s + 1) % segments;
            int lo0 = b + 2 + 2 * s, hi0 = lo0 + 1;
            int lo1 = b + 2 + 2 * s1, hi1 = lo1 + 1;
            // side
            tris.Add(lo0); tris.Add(hi0); tris.Add(hi1);
            tris.Add(lo0); tris.Add(hi1); tris.Add(lo1);
            // bottom (faces down)
            tris.Add(b); tris.Add(lo0); tris.Add(lo1);
            // top (faces up)
            tris.Add(b + 1); tris.Add(hi1); tris.Add(hi0);
        }
    }

#if UNITY_EDITOR
    /// <summary>Editor only: find or make the shared Water Volume material asset.</summary>
    public static Material EditorGetOrCreateMaterial()
    {
        var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat != null) return mat;
        Shader shader = Shader.Find(ShaderName);
        if (shader == null) return null;
        if (!UnityEditor.AssetDatabase.IsValidFolder("Assets/Water/Materials"))
            UnityEditor.AssetDatabase.CreateFolder("Assets/Water", "Materials");
        mat = new Material(shader);
        UnityEditor.AssetDatabase.CreateAsset(mat, MaterialPath);
        UnityEditor.AssetDatabase.SaveAssets();
        return mat;
    }

    /// <summary>Editor only: give a water object the volume material if it has none yet (done a moment later, outside import).</summary>
    public static void EditorAssignLater(MonoBehaviour owner, System.Func<Material> get, System.Action<Material> set)
    {
        if (Application.isPlaying || get() != null) return;
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (owner == null || get() != null) return;
            Material m = EditorGetOrCreateMaterial();
            if (m == null) return;
            UnityEditor.Undo.RecordObject(owner, "Assign Water Volume Material");
            set(m);
            UnityEditor.EditorUtility.SetDirty(owner);
        };
    }
#endif
}
