using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Fish:
///  - Build Fish Prefab: makes PREFABS/creatures/Fish.prefab from the raw fish (Fresh Fish) model, with a baked
///    swim animation (the body bends head to tail in Swim Frames), colour variants, collider and FishAI.
///  - Create Fish Area: a Fish Area on the water in front of the Scene view camera, filled with fish.
/// </summary>
public static class FishSetup
{
    const string SourcePrefab = "Assets/PREFABS/Food/Fresh Fish.prefab";
    const string Folder = "Assets/PREFABS/creatures/Fish";
    const string FramesPath = Folder + "/Fish Swim Frames.asset";
    public const string PrefabPath = "Assets/PREFABS/creatures/Fish.prefab";
    const int FrameCount = 12;
    const float FishLength = 0.45f;     // metres, nose to tail
    const float TailSwing = 0.13f;      // tail side swing, part of the length

    [MenuItem("Tools/The Last Expedition/Fish/Build Fish Prefab")]
    public static void BuildPrefab()
    {
        GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefab);
        MeshFilter srcFilter = src != null ? src.GetComponentInChildren<MeshFilter>() : null;
        MeshRenderer srcRenderer = src != null ? src.GetComponentInChildren<MeshRenderer>() : null;
        if (srcFilter == null || srcFilter.sharedMesh == null)
        { EditorUtility.DisplayDialog("Fish", "Can't find the fish model in " + SourcePrefab, "OK"); return; }

        Mesh[] frames = BakeFrames(srcFilter.sharedMesh, out Bounds b);
        if (frames == null) return;

        GameObject root = new GameObject("Fish");
        GameObject model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);
        model.AddComponent<MeshFilter>().sharedMesh = frames[0];
        MeshRenderer mr = model.AddComponent<MeshRenderer>();
        mr.sharedMaterials = srcRenderer.sharedMaterials;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        CapsuleCollider col = root.AddComponent<CapsuleCollider>();
        col.direction = 2;
        col.center = b.center;
        col.height = b.size.z;
        col.radius = Mathf.Max(b.size.x, b.size.y) * 0.5f;

        Rigidbody rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.None;

        FishAI ai = root.AddComponent<FishAI>();
        ai.swimFrames = frames;
        ai.body = model.GetComponent<MeshFilter>();

        // Keep the values of an existing prefab's FishAI (tuned by hand), only refresh the model.
        FishAI old = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath)?.GetComponent<FishAI>();
        if (old != null)
        {
            EditorUtility.CopySerialized(old, ai);
            ai.swimFrames = frames;
            ai.body = model.GetComponent<MeshFilter>();
        }

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        Selection.activeObject = saved;
        EditorGUIUtility.PingObject(saved);
        Debug.Log($"Fish: built {PrefabPath} ({frames.Length} swim frames, {b.size.z:0.00} m long).");
    }

    /// <summary>The model turned so the head points +Z, back up +Y, centred, then bent into swim frames.</summary>
    static Mesh[] BakeFrames(Mesh src, out Bounds bounds)
    {
        bounds = default;
        Vector3[] v = src.vertices;
        if (v == null || v.Length == 0)
        { EditorUtility.DisplayDialog("Fish", "The fish mesh can't be read (turn on Read/Write in its model).", "OK"); return null; }
        Vector3[] n = src.normals;
        Vector4[] tg = src.tangents;

        // Axes: longest = length, shortest = side (width), the middle one = height.
        Bounds sb = src.bounds;
        Vector3 ext = sb.size;
        int[] order = { 0, 1, 2 };
        System.Array.Sort(order, (a, c) => ext[c].CompareTo(ext[a]));
        int lenAxis = order[0], upAxis = order[1], sideAxis = order[2];

        // Head end = the end that is wider from side to side (the tail fin is thin).
        float lenMin = sb.min[lenAxis], len = ext[lenAxis];
        float wA = 0f, wB = 0f;
        float minA = float.MaxValue, maxA = float.MinValue, minB = float.MaxValue, maxB = float.MinValue;
        Vector3 mean = Vector3.zero;
        foreach (Vector3 p in v)
        {
            mean += p;
            float t = (p[lenAxis] - lenMin) / len;
            if (t < 0.3f) { minA = Mathf.Min(minA, p[sideAxis]); maxA = Mathf.Max(maxA, p[sideAxis]); }
            if (t > 0.7f) { minB = Mathf.Min(minB, p[sideAxis]); maxB = Mathf.Max(maxB, p[sideAxis]); }
        }
        mean /= v.Length;
        wA = maxA - minA; wB = maxB - minB;
        float headSign = wA > wB ? -1f : 1f;     // head at the min end -> forward is -axis
        if (EditorPrefs.GetBool("TLE.Fish.FlipHead", false)) headSign = -headSign;
        // Back (dorsal fin) = the side that reaches farther from the average point.
        float upSign = (sb.max[upAxis] - mean[upAxis]) >= (mean[upAxis] - sb.min[upAxis]) ? 1f : -1f;
        if (EditorPrefs.GetBool("TLE.Fish.FlipUp", false)) upSign = -upSign;

        Vector3 fwd = Vector3.zero; fwd[lenAxis] = headSign;
        Vector3 up = Vector3.zero; up[upAxis] = upSign;
        Quaternion toLocal = Quaternion.Inverse(Quaternion.LookRotation(fwd, up));
        float scale = FishLength / len;

        Vector3[] baseV = new Vector3[v.Length];
        Vector3[] baseN = new Vector3[v.Length];
        Vector4[] baseT = tg != null && tg.Length == v.Length ? new Vector4[v.Length] : null;
        for (int i = 0; i < v.Length; i++)
        {
            baseV[i] = toLocal * (v[i] - sb.center) * scale;
            if (n != null && n.Length == v.Length) baseN[i] = toLocal * n[i];
            if (baseT != null) { Vector3 t3 = toLocal * (Vector3)tg[i]; baseT[i] = new Vector4(t3.x, t3.y, t3.z, tg[i].w); }
        }

        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/PREFABS/creatures", "Fish");
        if (File.Exists(FramesPath)) AssetDatabase.DeleteAsset(FramesPath);

        float half = FishLength * 0.5f;
        var frames = new Mesh[FrameCount];
        for (int f = 0; f < FrameCount; f++)
        {
            float cycle = f / (float)FrameCount * Mathf.PI * 2f;
            var fv = new Vector3[v.Length];
            var fn = new Vector3[v.Length];
            var ft = baseT != null ? new Vector4[v.Length] : null;
            for (int i = 0; i < v.Length; i++)
            {
                // t: 0 at the nose, 1 at the tail tip.
                float t = Mathf.Clamp01((half - baseV[i].z) / FishLength);
                float w = Wave(t, cycle);
                float slope = (Wave(Mathf.Clamp01(t + 0.01f), cycle) - Wave(Mathf.Clamp01(t - 0.01f), cycle)) / (0.02f * FishLength);
                Quaternion turn = Quaternion.Euler(0f, Mathf.Atan(slope) * Mathf.Rad2Deg, 0f);
                fv[i] = baseV[i] + new Vector3(w, 0f, 0f);
                fn[i] = turn * baseN[i];
                if (ft != null) { Vector3 t3 = turn * (Vector3)baseT[i]; ft[i] = new Vector4(t3.x, t3.y, t3.z, baseT[i].w); }
            }
            Mesh m = new Mesh { name = $"Fish Swim {f:00}" };
            m.indexFormat = src.indexFormat;
            m.vertices = fv;
            m.normals = fn;
            if (ft != null) m.tangents = ft;
            m.uv = src.uv;
            if (src.colors != null && src.colors.Length == v.Length) m.colors = src.colors;
            m.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++) m.SetTriangles(src.GetTriangles(s), s);
            m.RecalculateBounds();
            Bounds rb = m.bounds; rb.Expand(new Vector3(TailSwing * FishLength * 2f, 0f, 0f)); m.bounds = rb;
            m.UploadMeshData(false);
            frames[f] = m;
            if (f == 0) AssetDatabase.CreateAsset(m, FramesPath);
            else AssetDatabase.AddObjectToAsset(m, FramesPath);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(FramesPath);

        // Reload so the prefab points at the saved meshes.
        var loaded = new List<Mesh>();
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(FramesPath)) if (o is Mesh mm) loaded.Add(mm);
        loaded.Sort((a, c) => string.CompareOrdinal(a.name, c.name));
        bounds = new Bounds(Vector3.zero, Vector3.zero);
        foreach (Vector3 p in baseV) bounds.Encapsulate(p);
        return loaded.ToArray();
    }

    /// <summary>Side offset of the body at t (0 nose .. 1 tail): a wave running to the tail, growing towards it.</summary>
    static float Wave(float t, float cycle)
    {
        float grow = Mathf.Pow(Mathf.Clamp01((t - 0.15f) / 0.85f), 1.5f) + 0.06f;
        return Mathf.Sin(cycle - t * Mathf.PI * 1.3f) * grow * TailSwing * FishLength;
    }

    [MenuItem("Tools/The Last Expedition/Fish/Flip Head And Tail (then rebuild)")]
    static void FlipHead()
    {
        EditorPrefs.SetBool("TLE.Fish.FlipHead", !EditorPrefs.GetBool("TLE.Fish.FlipHead", false));
        BuildPrefab();
    }

    [MenuItem("Tools/The Last Expedition/Fish/Flip Upside Down (then rebuild)")]
    static void FlipUp()
    {
        EditorPrefs.SetBool("TLE.Fish.FlipUp", !EditorPrefs.GetBool("TLE.Fish.FlipUp", false));
        BuildPrefab();
    }

    [MenuItem("Tools/The Last Expedition/Fish/Create Fish Area")]
    public static void CreateArea()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) { BuildPrefab(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); }

        Vector3 pos = Vector3.zero;
        SceneView sv = SceneView.lastActiveSceneView;
        if (sv != null)
        {
            Ray ray = new Ray(sv.camera.transform.position, sv.camera.transform.forward);
            pos = sv.pivot;
            // Snap onto the water the camera looks at (sea or a pond), else the ground.
            if (WaterSource.Look(ray, 500f, null, out Vector3 wp, out _) != WaterSource.Kind.None) pos = wp;
            else if (Physics.Raycast(ray, out RaycastHit hit, 1000f, ~0, QueryTriggerInteraction.Ignore)) pos = hit.point;
        }

        GameObject go = new GameObject("Fish Area");
        Undo.RegisterCreatedObjectUndo(go, "Create Fish Area");
        go.transform.position = pos;
        FishArea area = go.AddComponent<FishArea>();
        area.fishPrefab = prefab;
        WaterBody w = WaterBody.FindAt(pos + Vector3.down * 0.05f, 0.5f);
        if (w != null) FitTo(area, w);
        PlaceFish(area);
        Selection.activeGameObject = go;
    }

    public static void FitTo(FishArea area, WaterBody w)
    {
        Undo.RecordObject(area.transform, "Fit Fish Area");
        Undo.RecordObject(area, "Fit Fish Area");
        area.transform.SetPositionAndRotation(w.transform.position, Quaternion.Euler(0f, w.transform.eulerAngles.y, 0f));
        Vector3 s = w.transform.lossyScale;
        area.size = new Vector2(w.width * Mathf.Abs(s.x), w.length * Mathf.Abs(s.z)) * 0.9f;
    }

    public static void PlaceFish(FishArea area)
    {
        ClearFish(area);
        int made = 0;
        for (int i = 0; i < area.count; i++)
        {
            FishAI f = area.Spawn(true);
            if (f == null) continue;
            Undo.RegisterCreatedObjectUndo(f.gameObject, "Place Fish");
            made++;
        }
        if (made == 0) Debug.LogWarning("Fish Area: no water inside the area - move it onto a pond, river or the sea.", area);
        else Debug.Log($"Fish Area: placed {made} fish.", area);
    }

    public static void ClearFish(FishArea area)
    {
        foreach (FishAI f in area.GetComponentsInChildren<FishAI>(true)) Undo.DestroyObjectImmediate(f.gameObject);
    }
}

[CustomEditor(typeof(FishArea))]
public class FishAreaEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var area = (FishArea)target;
        EditorGUILayout.Space();
        int placed = area.GetComponentsInChildren<FishAI>(true).Length;
        EditorGUILayout.HelpBox($"{placed} fish placed. Missing ones are spawned when the game starts.", MessageType.None);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Place Fish Now")) FishSetup.PlaceFish(area);
            if (GUILayout.Button("Clear Fish")) FishSetup.ClearFish(area);
        }
        WaterBody w = WaterBody.FindAt(area.transform.position + Vector3.down * 0.05f, 0.5f);
        using (new EditorGUI.DisabledScope(w == null))
            if (GUILayout.Button(w != null ? $"Fit To Water '{w.name}'" : "Fit To Water (not on a pond)")) FishSetup.FitTo(area, w);
        if (GUILayout.Button("Recolour Fish"))
            foreach (FishAI f in area.GetComponentsInChildren<FishAI>(true))
            {
                Undo.RecordObject(f, "Recolour Fish");
                f.colourIndex = -1;
                f.ApplyColour();
                EditorUtility.SetDirty(f);
            }
    }

    void OnSceneGUI()
    {
        var area = (FishArea)target;
        Handles.color = new Color(0.1f, 0.75f, 1f);
        Vector3 p = area.transform.position;
        Vector3 r = area.transform.right, f = area.transform.forward;
        EditorGUI.BeginChangeCheck();
        float hs = HandleUtility.GetHandleSize(p) * 0.08f;
        Vector3 xh = Handles.Slider(p + r * area.size.x * 0.5f, r, hs, Handles.CubeHandleCap, 0f);
        Vector3 zh = Handles.Slider(p + f * area.size.y * 0.5f, f, hs, Handles.CubeHandleCap, 0f);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(area, "Resize Fish Area");
            area.size = new Vector2(Mathf.Max(0.5f, Vector3.Dot(xh - p, r) * 2f), Mathf.Max(0.5f, Vector3.Dot(zh - p, f) * 2f));
        }
    }
}
