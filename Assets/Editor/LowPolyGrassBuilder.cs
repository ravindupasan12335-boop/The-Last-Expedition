using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds 4 very low-poly grass clumps (meshes coloured by vertex colours, no textures) with the "TLE/Grass Wind"
/// shader, and adds them to the terrain's Paint Details list as GPU-instanced mesh details.
/// Paint them with: select the terrain > Paint Terrain > Paint Details.
/// </summary>
public static class LowPolyGrassBuilder
{
    const string Root = "Assets/Environment/LowPolyGrass";
    const string ShaderName = "TLE/Grass Wind";

    struct Variant
    {
        public string name;
        public string rootHex, tipHex;
        public float minSize, maxSize;
        public Variant(string n, string root, string tip, float min, float max) { name = n; rootHex = root; tipHex = tip; minSize = min; maxSize = max; }
    }

    static readonly Variant[] Variants =
    {
        new Variant("Grass Tall",   "#2E5A1E", "#93BC42", 0.8f, 1.3f),
        new Variant("Grass Tuft",   "#3B6B22", "#9CCB4C", 0.8f, 1.4f),
        new Variant("Grass Dry",    "#5A5A24", "#C2B05E", 0.8f, 1.25f),
        new Variant("Grass Flower", "#355F20", "#8FC04A", 0.85f, 1.2f),
    };

    // ---------------------------------------------------------------- menus

    [MenuItem("Tools/The Last Expedition/Grass/Add Low-Poly Grass To Terrain")]
    public static void AddToTerrain()
    {
        var prefabs = BuildAll();
        var terrains = Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include);
        if (terrains.Length == 0) { EditorUtility.DisplayDialog("Low-Poly Grass", "No terrain in the open scene.", "OK"); return; }

        var done = new HashSet<TerrainData>();
        int added = 0;
        foreach (var t in terrains)
        {
            var data = t.terrainData;
            if (data == null || !done.Add(data)) continue;
            Undo.RecordObject(data, "Add Low-Poly Grass");
            var list = new List<DetailPrototype>(data.detailPrototypes);
            for (int i = 0; i < prefabs.Count; i++)
            {
                if (list.Exists(p => p.prototype == prefabs[i])) continue;
                var v = Variants[i];
                list.Add(new DetailPrototype
                {
                    prototype = prefabs[i],
                    usePrototypeMesh = true,
                    useInstancing = true,
                    renderMode = DetailRenderMode.VertexLit,
                    minWidth = v.minSize, maxWidth = v.maxSize,
                    minHeight = v.minSize, maxHeight = v.maxSize,
                    noiseSpread = 0.35f,
                    healthyColor = Color.white,
                    dryColor = Color.white,
                    density = 1f,
                    useDensityScaling = true,
                    alignToGround = 0.35f,
                    positionJitter = 1f,
                });
                added++;
            }
            data.detailPrototypes = list.ToArray();
            EditorUtility.SetDirty(data);
        }
        AssetDatabase.SaveAssets();

        if (Object.FindAnyObjectByType<GrassWind>() == null)
        {
            var go = new GameObject("Grass Wind");
            Undo.RegisterCreatedObjectUndo(go, "Grass Wind");
            go.AddComponent<GrassWind>();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);
        }

        Debug.Log($"Low-Poly Grass: {added} grass type(s) added to {done.Count} terrain data. " +
                  "Select the terrain > Paint Terrain > Paint Details to paint them.");
        if (terrains.Length > 0) Selection.activeGameObject = terrains[0].gameObject;
    }

    [MenuItem("Tools/The Last Expedition/Grass/Rebuild Grass Meshes", priority = 20)]
    public static void RebuildMenu()
    {
        BuildAll();
        Debug.Log("Low-Poly Grass: meshes, material and prefabs rebuilt in " + Root);
    }

    // ---------------------------------------------------------------- assets

    static List<GameObject> BuildAll()
    {
        Ensure("Assets/Environment");
        Ensure(Root);
        Ensure(Root + "/Meshes");
        Ensure(Root + "/Prefabs");

        var result = new List<GameObject>();
        for (int i = 0; i < Variants.Length; i++)
        {
            var mat = GetMaterial(i);
            Mesh built = BuildMesh(i);
            string meshPath = $"{Root}/Meshes/{Variants[i].name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null) { mesh = built; AssetDatabase.CreateAsset(mesh, meshPath); }
            else
            {
                // Write straight into the existing asset (keeps references) and re-upload it to the GPU.
                mesh.Clear();
                mesh.SetVertices(built.vertices);
                mesh.SetColors(built.colors);
                mesh.SetUVs(0, built.uv);
                mesh.SetTriangles(built.triangles, 0);
                mesh.SetNormals(built.normals);
                mesh.bounds = built.bounds;
                mesh.UploadMeshData(false);
                Object.DestroyImmediate(built);
            }
            EditorUtility.SetDirty(mesh);

            string prefabPath = $"{Root}/Prefabs/{Variants[i].name}.prefab";
            var go = new GameObject(Variants[i].name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            result.Add(prefab);
        }
        // The first version used one shared material; each type has its own now.
        if (AssetDatabase.LoadAssetAtPath<Material>(Root + "/Grass Wind.mat") != null) AssetDatabase.DeleteAsset(Root + "/Grass Wind.mat");
        AssetDatabase.SaveAssets();
        foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include))
            if (t.terrainData != null) t.terrainData.RefreshPrototypes();
        return result;
    }

    public static string MaterialPath(int variant) => $"{Root}/Materials/{Variants[variant].name}.mat";
    public static string VariantName(int variant) => Variants[variant].name;
    public static int VariantCount => Variants.Length;

    /// <summary>Each grass type has its own material, so its colours can be changed alone. Existing settings are kept.</summary>
    public static Material GetMaterial(int variant)
    {
        Ensure("Assets/Environment");
        Ensure(Root);
        Ensure(Root + "/Materials");
        string path = MaterialPath(variant);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find(ShaderName);
        if (shader == null) throw new System.Exception("Shader '" + ShaderName + "' not found (Assets/Shaders/Grass).");
        if (mat == null)
        {
            mat = new Material(shader) { name = Variants[variant].name };
            mat.SetColor("_BaseColor", Hex(Variants[variant].rootHex));
            mat.SetColor("_TipColor", Hex(Variants[variant].tipHex));
            if (variant == 2) mat.SetFloat("_PatchAmount", 0.1f);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = shader;
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void Ensure(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        int s = folder.LastIndexOf('/');
        AssetDatabase.CreateFolder(folder.Substring(0, s), folder.Substring(s + 1));
    }

    // ---------------------------------------------------------------- meshes

    class Builder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Color> c = new List<Color>();
        public readonly List<int> t = new List<int>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public float windHeight = 0.8f;   // height where the wind weight reaches 1

        // Alpha = height on the blade (wind + colour gradient), capped at 0.98.
        // Alpha exactly 1 marks flower petals, which keep their own colour (terrain details drop UVs, so it lives here).
        Color Vc(Color col, Vector3 p, bool keep)
        {
            Color lin = col.linear;
            lin.a = keep ? 1f : Mathf.Min(p.y / windHeight, 0.98f);
            return lin;
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 d, Color ca, Color cb, Color cd, bool keepColor = false)
        {
            int i = v.Count;
            var k = new Vector2(keepColor ? 1f : 0f, 0f);
            uv.Add(k); uv.Add(k); uv.Add(k);
            v.Add(a); v.Add(b); v.Add(d);
            c.Add(Vc(ca, a, keepColor)); c.Add(Vc(cb, b, keepColor)); c.Add(Vc(cd, d, keepColor));
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        public Mesh Make(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetColors(c);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();   // vertices are not shared -> flat low-poly faces
            m.RecalculateBounds();
            var b = m.bounds;
            b.Expand(new Vector3(0.6f, 0.1f, 0.6f)); // room for the wind sway (no culling pop)
            m.bounds = b;
            m.UploadMeshData(false);
            return m;
        }
    }

    static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var col); return col; }

    /// <summary>A bent blade. segments 1 = single triangle, 2 = 3 triangles.</summary>
    static void Blade(Builder b, System.Random r, Vector3 root, float yaw, float height, float width, float lean,
                      int segments, Color baseCol, Color tipCol)
    {
        Vector3 face = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));      // blade width direction
        Vector3 outDir = new Vector3(-face.z, 0, face.x);                    // leaning direction
        if (Vector3.Dot(outDir, root) < 0) outDir = -outDir;                 // lean away from the clump centre
        Vector3 P(float f) => root + Vector3.up * (height * f) + outDir * (lean * height * f * f);

        Vector3 L0 = root - face * width * 0.5f, R0 = root + face * width * 0.5f;
        Vector3 tip = P(1f);
        if (segments <= 1)
        {
            b.Tri(L0, R0, tip, baseCol, baseCol, tipCol);
            return;
        }
        float mf = 0.5f + (float)r.NextDouble() * 0.12f;
        Vector3 m = P(mf);
        Vector3 L1 = m - face * width * 0.32f, R1 = m + face * width * 0.32f;
        Color midCol = Color.Lerp(baseCol, tipCol, mf);
        b.Tri(L0, R0, R1, baseCol, baseCol, midCol);
        b.Tri(L0, R1, L1, baseCol, midCol, midCol);
        b.Tri(L1, R1, tip, midCol, midCol, tipCol);
    }

    static Vector3 RootPos(System.Random r, float radius)
    {
        float a = (float)r.NextDouble() * Mathf.PI * 2f;
        float d = Mathf.Sqrt((float)r.NextDouble()) * radius + 0.01f;
        return new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
    }

    static float Rand(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

    static Mesh BuildMesh(int variant)
    {
        var r = new System.Random(1234 + variant * 77);
        var b = new Builder();
        switch (variant)
        {
            case 0: // Tall grass: 9 bent blades, dark green -> fresh yellow-green tips (27 tris)
            {
                b.windHeight = 0.75f;
                Color baseC = Hex("#2E5A1E"), tip1 = Hex("#8DBA3E"), tip2 = Hex("#A6C24A");
                for (int i = 0; i < 9; i++)
                    Blade(b, r, RootPos(r, 0.12f), Rand(r, 0, Mathf.PI), Rand(r, 0.5f, 0.85f), Rand(r, 0.05f, 0.075f),
                          Rand(r, 0.15f, 0.45f), 2, baseC, i % 3 == 0 ? tip2 : tip1);
                break;
            }
            case 1: // Short tuft: 8 single-triangle blades, bright green (8 tris)
            {
                b.windHeight = 0.6f;
                Color baseC = Hex("#3B6B22"), tip = Hex("#9CCB4C");
                for (int i = 0; i < 8; i++)
                    Blade(b, r, RootPos(r, 0.1f), Rand(r, 0, Mathf.PI), Rand(r, 0.18f, 0.34f), Rand(r, 0.05f, 0.08f),
                          Rand(r, 0.25f, 0.6f), 1, baseC, tip);
                break;
            }
            case 2: // Dry grass: thin, tall-ish, straw / olive tips (24 tris)
            {
                b.windHeight = 0.7f;
                Color baseC = Hex("#5A5A24"), tipA = Hex("#C9B464"), tipB = Hex("#A8A04C");
                for (int i = 0; i < 8; i++)
                    Blade(b, r, RootPos(r, 0.14f), Rand(r, 0, Mathf.PI), Rand(r, 0.35f, 0.65f), Rand(r, 0.035f, 0.055f),
                          Rand(r, 0.25f, 0.6f), 2, baseC, i % 2 == 0 ? tipA : tipB);
                break;
            }
            default: // Flower grass: 6 short blades + 3 stems with 5-petal heads (6 + 3*1 + 3*5 = 24 tris)
            {
                b.windHeight = 0.55f;
                Color baseC = Hex("#355F20"), tip = Hex("#8FC04A");
                for (int i = 0; i < 6; i++)
                    Blade(b, r, RootPos(r, 0.1f), Rand(r, 0, Mathf.PI), Rand(r, 0.18f, 0.32f), Rand(r, 0.05f, 0.07f),
                          Rand(r, 0.3f, 0.6f), 1, baseC, tip);
                Color[] petals = { Hex("#F2F0E6"), Hex("#F2D24B"), Hex("#F2F0E6") };
                Color centre = Hex("#E3A82A");
                for (int s = 0; s < 3; s++)
                {
                    Vector3 root = RootPos(r, 0.09f);
                    float h = Rand(r, 0.32f, 0.5f);
                    Vector3 top = root + Vector3.up * h + new Vector3(root.x, 0, root.z).normalized * Rand(r, 0.02f, 0.07f);
                    float yaw = Rand(r, 0, Mathf.PI);
                    Vector3 side = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)) * 0.012f;
                    b.Tri(root - side, root + side, top, baseC, baseC, tip);  // thin stem

                    float rad = Rand(r, 0.035f, 0.05f);
                    float rot = Rand(r, 0, Mathf.PI * 2f);
                    Vector3 tilt = new Vector3(Rand(r, -0.3f, 0.3f), 1f, Rand(r, -0.3f, 0.3f)).normalized;
                    Quaternion q = Quaternion.FromToRotation(Vector3.up, tilt);
                    for (int k = 0; k < 5; k++)
                    {
                        float a0 = rot + k * Mathf.PI * 2f / 5f, a1 = a0 + Mathf.PI * 2f / 5f;
                        Vector3 p0 = top + q * new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * rad;
                        Vector3 p1 = top + q * new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * rad;
                        b.Tri(top + Vector3.up * 0.005f, p0, p1, centre, petals[s], petals[s], true);
                    }
                }
                break;
            }
        }
        return b.Make(Variants[variant].name);
    }
}
