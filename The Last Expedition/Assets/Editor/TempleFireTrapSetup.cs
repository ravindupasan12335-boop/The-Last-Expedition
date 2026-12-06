using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The lion-head fire trap.
///   Tools > Temple > Traps > Create Lion Fire Trap
///       Makes Assets/Temple_Assets/Traps/Trap_LionFireWall.prefab (a variant of Ruins_Block_02 with a TempleFireTrap,
///       fire coming out of the lion's mouth) and puts one at the Scene view's centre.
///       The ordinary Ruins_Block_02 wall is not changed: walls already in the MAP stay plain walls.
///   Tools > Temple > Traps > Turn Selected Walls Into Fire Traps
///       Swaps only the selected Ruins_Block_02 walls for Trap_LionFireWall (same place, rotation and scale).
/// </summary>
public static class TempleFireTrapSetup
{
    const string WallPrefab = "Assets/Temple_Assets/Ruins_Block_02.prefab";
    const string TrapDir = "Assets/Temple_Assets/Traps";
    const string TrapPath = TrapDir + "/Trap_LionFireWall.prefab";
    const string MatDir = "Assets/Temple_Assets/Materials";
    const string FlameMatPath = MatDir + "/Temple_Fire.mat";
    const string SmokeMatPath = MatDir + "/Temple_Smoke.mat";
    const string PuffTexPath = MatDir + "/Temple_FirePuff.png";

    [MenuItem("Tools/Temple/Traps/Create Lion Fire Trap")]
    public static void Create()
    {
        GameObject prefab = BuildPrefab();
        if (prefab == null) return;
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(inst, "Create Lion Fire Trap");
        inst.transform.position = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        Selection.activeGameObject = inst;
        Debug.Log($"TempleFireTrapSetup: {TrapPath} ready, one placed in the scene. Ruins_Block_02 itself is unchanged.");
    }

    [MenuItem("Tools/Temple/Traps/Turn Selected Walls Into Fire Traps")]
    public static void ConvertSelected()
    {
        var trap = AssetDatabase.LoadAssetAtPath<GameObject>(TrapPath);
        if (trap == null) trap = BuildPrefab();
        if (trap == null) return;
        var wall = AssetDatabase.LoadAssetAtPath<GameObject>(WallPrefab);
        string wallFbx = wall != null ? AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(wall)) : null;

        int done = 0, skipped = 0;
        var made = new System.Collections.Generic.List<Object>();
        foreach (GameObject go in Selection.gameObjects.Where(g => g.scene.IsValid()))
        {
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(go) ?? go;
            if (root.GetComponent<TempleFireTrap>() != null) { made.Add(root); continue; }
            if (!IsWall(root, wall, wallFbx)) { skipped++; continue; }

            var t = root.transform;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(trap, t.parent);
            Undo.RegisterCreatedObjectUndo(inst, "Turn Walls Into Fire Traps");
            inst.transform.SetSiblingIndex(t.GetSiblingIndex());
            inst.transform.localPosition = t.localPosition;
            inst.transform.localRotation = t.localRotation;
            inst.transform.localScale = t.localScale;
            inst.layer = root.layer;
            inst.isStatic = false;
            Undo.DestroyObjectImmediate(root);
            made.Add(inst);
            done++;
        }
        if (made.Count > 0) Selection.objects = made.ToArray();
        string msg = $"{done} wall(s) turned into fire traps.";
        if (skipped > 0) msg += $" {skipped} selected object(s) are not Ruins_Block_02 and were left alone.";
        Debug.Log("TempleFireTrapSetup: " + msg);
        if (done == 0) EditorUtility.DisplayDialog("Fire trap", "Select one or more Ruins_Block_02 walls in the scene first.\n\n" + msg, "OK");
    }

    [MenuItem("Tools/Temple/Traps/Turn Selected Walls Into Fire Traps", true)]
    static bool ConvertSelectedValid() => Selection.gameObjects.Length > 0;

    static bool IsWall(GameObject root, GameObject wallPrefab, string wallFbx)
    {
        GameObject src = PrefabUtility.GetCorrespondingObjectFromSource(root);
        while (src != null)
        {
            if (src == wallPrefab) return true;
            if (!string.IsNullOrEmpty(wallFbx) && AssetDatabase.GetAssetPath(src) == wallFbx) return true;
            src = PrefabUtility.GetCorrespondingObjectFromSource(src);
        }
        return root.name.StartsWith("Ruins_Block_02");
    }

    // ---------------------------------------------------------------- prefab

    static GameObject BuildPrefab()
    {
        var wall = AssetDatabase.LoadAssetAtPath<GameObject>(WallPrefab);
        if (wall == null) { Debug.LogError("TempleFireTrapSetup: can't load " + WallPrefab); return null; }
        if (!AssetDatabase.IsValidFolder(TrapDir)) AssetDatabase.CreateFolder("Assets/Temple_Assets", "Traps");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Temple_Assets", "Materials");
        Texture2D puff = PuffTexture();
        Material flame = ParticleMaterial(FlameMatPath, "Temple_Fire", puff, true);
        Material smokeMat = ParticleMaterial(SmokeMatPath, "Temple_Smoke", puff, false);

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(wall);
        try
        {
            inst.name = "Trap_LionFireWall";
            inst.transform.position = Vector3.zero;
            inst.transform.rotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, GameObjectUtility.GetStaticEditorFlags(t.gameObject) & ~StaticEditorFlags.BatchingStatic);

            FindMouth(inst, out Vector3 pos, out Vector3 dir);
            var mouth = new GameObject("Fire Mouth").transform;
            mouth.SetParent(inst.transform, false);
            mouth.localPosition = pos;
            mouth.localRotation = Quaternion.LookRotation(dir, Vector3.up);

            var fire = inst.AddComponent<TempleFireTrap>();
            fire.mouth = mouth;
            fire.flameMaterial = flame;
            fire.smokeMaterial = smokeMat;

            // saving a prefab instance as a new prefab makes a variant: it follows Ruins_Block_02 but is its own asset
            var saved = PrefabUtility.SaveAsPrefabAsset(inst, TrapPath);
            AssetDatabase.SaveAssets();
            return saved;
        }
        finally
        {
            Object.DestroyImmediate(inst);
        }
    }

    // The lion's snout is the part of the wall that sticks out furthest, around the middle. The mouth is just under it,
    // a little in front of the wall's collider so the fire doesn't start inside it.
    static void FindMouth(GameObject wall, out Vector3 pos, out Vector3 dir)
    {
        pos = new Vector3(0f, 1.3f, 0.65f);
        dir = Vector3.forward;
        var mf = wall.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.sharedMesh != null);
        if (mf == null) return;
        Vector3[] v = mf.sharedMesh.vertices;
        if (v.Length == 0) return;
        var local = v.Select(p => wall.transform.InverseTransformPoint(mf.transform.TransformPoint(p))).ToArray();
        Bounds b = new Bounds(local[0], Vector3.zero);
        foreach (var p in local) b.Encapsulate(p);

        float bestZ = 0f; Vector3 nose = Vector3.zero; bool found = false;
        foreach (var p in local)
        {
            if (Mathf.Abs(p.x - b.center.x) > b.size.x * 0.12f) continue;                               // middle of the wall
            float h = (p.y - b.min.y) / Mathf.Max(0.01f, b.size.y);
            if (h < 0.3f || h > 0.8f) continue;                                                       // head height
            float z = p.z - b.center.z;
            if (Mathf.Abs(z) > Mathf.Abs(bestZ)) { bestZ = z; nose = p; found = true; }
        }
        if (!found) return;
        float side = Mathf.Sign(bestZ);
        float front = b.center.z + side * b.extents.z;
        var box = wall.GetComponent<BoxCollider>();
        if (box != null) front = side > 0 ? Mathf.Max(front, box.center.z + box.size.z * 0.5f) : Mathf.Min(front, box.center.z - box.size.z * 0.5f);
        pos = new Vector3(nose.x, nose.y - 0.07f * b.size.y, front + side * 0.04f);
        dir = new Vector3(0f, 0f, side);
    }

    // ---------------------------------------------------------------- materials

    static Texture2D PuffTexture()
    {
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(PuffTexPath);
        if (existing != null) return existing;
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, w = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(u * u + w * w);
                float soft = Mathf.Clamp01(1f - r);
                soft = soft * soft * (3f - 2f * soft);
                float noise = Mathf.PerlinNoise(x * 0.06f, y * 0.06f) * 0.6f + Mathf.PerlinNoise(x * 0.15f + 30f, y * 0.15f) * 0.4f;
                float a = Mathf.Clamp01(soft * (0.55f + 0.7f * noise));
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        File.WriteAllBytes(PuffTexPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(PuffTexPath);
        if (AssetImporter.GetAtPath(PuffTexPath) is TextureImporter ti)
        {
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.sRGBTexture = true;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(PuffTexPath);
    }

    static Material ParticleMaterial(string path, string name, Texture2D tex, bool additive)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Particles/Standard Unlit");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(sh) { name = name }; AssetDatabase.CreateAsset(mat, path); }
        mat.shader = sh;
        mat.SetTexture("_BaseMap", tex);
        mat.SetTexture("_MainTex", tex);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", additive ? 2f : 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", (float)CullMode.Off);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (additive) mat.EnableKeyword("_BLENDMODE_ADD"); else mat.DisableKeyword("_BLENDMODE_ADD");
        mat.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }
}

/// <summary>Scene view handles for the fire trap: the arrows move where the flame starts, the orange ball aims it.</summary>
[CustomEditor(typeof(TempleFireTrap))]
[CanEditMultipleObjects]
public class TempleFireTrapEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var trap = (TempleFireTrap)target;
        if (trap.mouth == null) return;
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Scene view (trap selected): drag the arrows at the flame's start to move it, drag the orange ball " +
                                "to aim it. Tick Preview In Editor to see the fire while you adjust.", MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Reset Flame Position"))
            {
                Undo.RecordObjects(targets, "Reset Flame Position");
                foreach (TempleFireTrap t in targets) { t.flameOffset = Vector3.zero; EditorUtility.SetDirty(t); }
            }
            if (GUILayout.Button("Reset Aim"))
            {
                Undo.RecordObjects(targets, "Reset Flame Aim");
                foreach (TempleFireTrap t in targets) { t.aimUpDown = 0f; t.aimLeftRight = 0f; EditorUtility.SetDirty(t); }
            }
        }
    }

    void OnSceneGUI()
    {
        var trap = (TempleFireTrap)target;
        if (trap.mouth == null) return;
        Vector3 origin = trap.FlameOrigin;
        Quaternion aim = trap.FlameRotation;

        // move the start of the flame (arrows follow the head's own axes)
        EditorGUI.BeginChangeCheck();
        Vector3 moved = Handles.PositionHandle(origin, trap.mouth.rotation);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(trap, "Move Flame");
            trap.SetFlameOrigin(moved);
            Changed(trap);
            origin = trap.FlameOrigin;
        }

        // aim it: drag the ball at the end of the line
        float len = Mathf.Clamp(trap.flameLength * 0.4f, 0.6f, 2f);
        Vector3 tip = origin + aim * Vector3.forward * len;
        Handles.color = new Color(1f, 0.5f, 0.1f);
        Handles.DrawLine(origin, tip, 2f);
        Handles.Label(tip + Vector3.up * 0.15f, "Aim");
        float size = HandleUtility.GetHandleSize(tip) * 0.12f;
        EditorGUI.BeginChangeCheck();
        Vector3 newTip = Handles.FreeMoveHandle(tip, size, Vector3.zero, Handles.SphereHandleCap);
        if (EditorGUI.EndChangeCheck())
        {
            Vector3 local = Quaternion.Inverse(trap.mouth.rotation) * (newTip - origin);
            if (local.sqrMagnitude > 1e-4f)
            {
                local.Normalize();
                Undo.RecordObject(trap, "Aim Flame");
                trap.aimLeftRight = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -90f, 90f);
                trap.aimUpDown = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -90f, 90f);
                Changed(trap);
            }
        }
    }

    static void Changed(TempleFireTrap trap)
    {
        EditorUtility.SetDirty(trap);
        EditorApplication.QueuePlayerLoopUpdate();
    }
}
