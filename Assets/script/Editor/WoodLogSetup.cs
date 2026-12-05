using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Wood Log
///   The log a felled tree leaves behind (Assets/Vegetation/Wood/Wood_Log.prefab): an 80 cm log with bark on the
///   sides (the apricot trunk bark) and end grain on the cut ends. Pick it up with F = 1 Wood.
///   It becomes the Wood item's World Prefab, so every tree (TreeObject) drops these, and Wood dropped from the
///   inventory turns back into a log.
/// </summary>
static class WoodLogSetup
{
    const string Dir = "Assets/Vegetation/Wood";
    const string Bark = "Assets/Vegetation/FruitTrees/Materials/Apricot_Trunk.mat";

    [MenuItem("Tools/The Last Expedition/World Objects/Setup Wood Log")]
    public static void Setup()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("WoodLogSetup: stop Play mode first."); return; }
        Directory.CreateDirectory(Dir + "/Textures");
        Directory.CreateDirectory(Dir + "/Materials");
        AssetDatabase.Refresh();

        Mesh mesh = LogMesh();
        string meshPath = Dir + "/Wood_Log_Mesh.asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);

        var bark = AssetDatabase.LoadAssetAtPath<Material>(Bark);
        if (bark == null) Debug.LogWarning("WoodLogSetup: " + Bark + " is missing (run Setup Fruit Trees): the log has no bark.");
        Material end = EndGrainMaterial();

        string path = Dir + "/Wood_Log.prefab";
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject("Wood_Log");
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        foreach (Collider c in root.GetComponents<Collider>()) Object.DestroyImmediate(c);

        var model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        model.AddComponent<MeshRenderer>().sharedMaterials = new[] { bark, end };
        var cap = model.AddComponent<CapsuleCollider>();
        cap.direction = 2; cap.radius = 0.11f; cap.height = 0.8f;

        var rb = root.TryGetComponent(out Rigidbody body) ? body : root.AddComponent<Rigidbody>();
        rb.mass = 8f;
        rb.angularDamping = 1f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        var io = root.TryGetComponent(out InventoryItemObject o) ? o : root.AddComponent<InventoryItemObject>();
        io.displayName = "Wood";
        io.itemName = "Wood";
        io.amount = 1;
        io.description = "A log from a felled tree.";
        io.breakable = false;
        io.hitShakeAngle = 0f;
        io.paintScaleRange = Vector2.one;
        io.paintSpacing = 0.6f;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);

        var wood = AssetDatabase.LoadAssetAtPath<InventoryItemData>("Assets/Resources/Items/Wood.asset");
        if (wood != null) { wood.worldPrefab = prefab; EditorUtility.SetDirty(wood); }
        AssetDatabase.SaveAssets();
        Debug.Log($"WoodLogSetup: made {path}; felled trees now leave logs (Wood item World Prefab).");
    }

    /// An 80 cm log along Z, slightly lumpy, 12 sides. Submesh 0 = bark around it, 1 = the two cut ends.
    static Mesh LogMesh()
    {
        const int sides = 12, rings = 5; const float L = 0.8f, R = 0.105f;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var side = new List<int>(); var ends = new List<int>();
        var rnd = new System.Random(5);
        var bump = new float[sides];
        for (int s = 0; s < sides; s++) bump[s] = 1f + ((float)rnd.NextDouble() - 0.5f) * 0.1f;
        float Rad(int s, float k) => R * bump[s % sides] * (1f + 0.04f * Mathf.Sin(k * 7f + s));
        for (int i = 0; i < rings; i++)
        {
            float k = i / (rings - 1f), z = (k - 0.5f) * L;
            for (int s = 0; s <= sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f, r = Rad(s, k);
                v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z));
                uv.Add(new Vector2(s / (float)sides, k * 1.2f));
            }
        }
        for (int i = 0; i < rings - 1; i++)
            for (int s = 0; s < sides; s++)
            {
                int a = i * (sides + 1) + s, b = a + sides + 1;
                side.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });   // facing out
            }
        // cut ends, their own vertices (flat normals, end-grain UVs)
        for (int e = 0; e < 2; e++)
        {
            float k = e, z = (k - 0.5f) * L;
            int c = v.Count;
            v.Add(new Vector3(0f, 0f, z)); uv.Add(new Vector2(0.5f, 0.5f));
            for (int s = 0; s <= sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f, r = Rad(s, k);
                v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z));
                uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.48f, 0.5f + Mathf.Sin(a) * 0.48f));
            }
            for (int s = 0; s < sides; s++)
            {
                if (e == 0) ends.AddRange(new[] { c, c + 2 + s, c + 1 + s });
                else ends.AddRange(new[] { c, c + 1 + s, c + 2 + s });
            }
        }
        var m = new Mesh { name = "Wood_Log", subMeshCount = 2 };
        m.SetVertices(v); m.SetUVs(0, uv);
        m.SetTriangles(side, 0); m.SetTriangles(ends, 1);
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        return m;
    }

    /// Cut-log end: pale wood with growth rings, darker towards the bark.
    static Material EndGrainMaterial()
    {
        string texPath = Dir + "/Textures/Wood_EndGrain_BaseColor.png", path = Dir + "/Materials/Wood_EndGrain.mat";
        const int N = 128;
        var tex = new Texture2D(N, N, TextureFormat.RGB24, false);
        var rnd = new System.Random(9);
        Color light = new Color(0.78f, 0.62f, 0.42f), ring = new Color(0.60f, 0.43f, 0.26f), bark = new Color(0.30f, 0.21f, 0.13f);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = x / (N - 1f) - 0.5f, dy = y / (N - 1f) - 0.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f + Mathf.PerlinNoise(x * 0.08f, y * 0.08f) * 0.06f;
                float rings = 0.5f + 0.5f * Mathf.Sin(r * 60f);
                Color c = Color.Lerp(light, ring, rings * 0.6f);
                if (r > 0.88f) c = Color.Lerp(c, bark, Mathf.Clamp01((r - 0.88f) / 0.08f));
                float n = ((float)rnd.NextDouble() - 0.5f) * 0.04f;
                tex.SetPixel(x, y, new Color(c.r + n, c.g + n, c.b + n));
            }
        File.WriteAllBytes(texPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(texPath);
        BushSetup.Color(texPath, false, 128);
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        m.SetTexture("_BaseMap", bc); m.SetTexture("_MainTex", bc);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", 0.2f); m.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(m);
        return m;
    }
}
