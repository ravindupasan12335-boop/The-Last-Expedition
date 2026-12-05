using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Strelitzia Herb
///   The strelitzia (bird of paradise, Assets/Vegetation/Strelitzia): a herbal plant, picked by HAND only.
///   Look at it and press F: 1-2 Herb go into the inventory (chew it from the inventory to heal a little).
///   Twice, then it's picked clean (smaller) and grows back after 5 minutes. An axe / machete hit only shakes it.
///   You walk through it (trigger collider) and it sways as you pass (BushRustle).
/// Tools > The Last Expedition > World Objects > Place Strelitzia Herbs In Open Scene
///   Three in front of the player (save the scene yourself). Paint more with the Object Painter.
/// </summary>
static class StrelitziaSetup
{
    const string Dir = "Assets/Vegetation/Strelitzia";
    const string Tex = Dir + "/Textures/";
    const string PrefabPath = Dir + "/Prefabs/Strelitzia.prefab";
    static readonly string[] Models = { Dir + "/Models/Strelitzia.fbx", Dir + "/Models/LOD/Strelitzia_LOD1.fbx" };

    [MenuItem("Tools/The Last Expedition/World Objects/Setup Strelitzia Herb")]
    public static void Setup()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("StrelitziaSetup: stop Play mode first."); return; }
        Directory.CreateDirectory(Dir + "/Materials");
        Directory.CreateDirectory(Dir + "/Prefabs");
        AssetDatabase.Refresh();

        BushSetup.Color(Tex + "Strelitzia_Leaf_BaseColor.png", true, 1024);
        BushSetup.Normal(Tex + "Strelitzia_Leaf_Normal.png", 1024);
        BushSetup.Color(Tex + "Strelitzia_Petal_BaseColor.png", true, 256);
        foreach (string part in new[] { "Stem", "Stem2", "Flower1", "Flower2" })
        {
            BushSetup.Color(Tex + $"Strelitzia_{part}_BaseColor.png", false, 512);
            BushSetup.Normal(Tex + $"Strelitzia_{part}_Normal.png", 512);
        }

        string M(string n) => $"{Dir}/Materials/Strelitzia_{n}.mat";
        Material leaf = BushSetup.MakeMaterial(M("Leaf"), Tex + "Strelitzia_Leaf", true, 0.45f);
        Material petal = BushSetup.MakeMaterial(M("Petal"), Tex + "Strelitzia_Petal", true, 0.35f);
        Material stem = BushSetup.MakeMaterial(M("Stem"), Tex + "Strelitzia_Stem", false, 0.3f);
        Material stem2 = BushSetup.MakeMaterial(M("Stem2"), Tex + "Strelitzia_Stem2", false, 0.3f);
        Material flower1 = BushSetup.MakeMaterial(M("Flower1"), Tex + "Strelitzia_Flower1", false, 0.4f);
        Material flower2 = BushSetup.MakeMaterial(M("Flower2"), Tex + "Strelitzia_Flower2", false, 0.4f);
        foreach (Material m in new[] { flower1, flower2 })   // thin flower parts: both sides
        {
            m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            m.doubleSidedGI = true;
            EditorUtility.SetDirty(m);
        }

        var remap = new Dictionary<string, Material>
        {
            { "Strel Leaf", leaf }, { "Strel Petal", petal }, { "Strel Stem", stem },
            { "Strel Stem2", stem2 }, { "Strel Flower1", flower1 }, { "Strel Flower2", flower2 },
        };
        foreach (string m in Models) BushSetup.ImportModel(m, remap);

        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject("Strelitzia");
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        foreach (Collider c in root.GetComponents<Collider>()) Object.DestroyImmediate(c);

        // Close: ~29k triangles. Further: ~10k, no shadows. Tiny on screen: hidden.
        GameObject model = BushSetup.BuildLodModel(root, Models, new[] { 0.25f, 0.02f }, false, r =>
        {
            Material[] ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
                if (ms[i] != null && remap.TryGetValue(ms[i].name, out Material m)) ms[i] = m;
            r.sharedMaterials = ms;
        });
        foreach (LODGroup g in model.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(g);
        foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

        // "Sway" (child 0): what shakes when hit / sways as you walk through / shrinks when picked clean.
        var sway = new GameObject("Sway");
        sway.transform.SetParent(root.transform, false);
        sway.transform.SetAsFirstSibling();
        model.transform.SetParent(sway.transform, false);
        if (root.TryGetComponent(out LODGroup group)) group.RecalculateBounds();

        Bounds b = BoundsOf(root);
        var box = root.AddComponent<BoxCollider>();   // a trigger: walk through it, F still finds it
        box.isTrigger = true;
        box.center = new Vector3(0f, b.size.y * 0.4f, 0f);
        box.size = new Vector3(b.size.x * 0.6f, b.size.y * 0.8f, b.size.z * 0.6f);

        if (!root.TryGetComponent(out BushObject herb)) herb = root.AddComponent<BushObject>();
        herb.displayName = "Strelitzia";
        herb.description = "A bird-of-paradise plant. Its leaves and flowers are a medicinal herb - pick them by hand.";
        herb.fiberItem = "Herb";
        herb.fibersPerGather = new Vector2Int(1, 2);
        herb.gathers = 2;
        herb.regrowSeconds = 300f;
        herb.pickedCleanScale = 0.75f;
        herb.handOnly = true;
        herb.breakable = false;
        herb.hitShakeAngle = 6f;
        herb.hitShakeDuration = 0.3f;
        herb.paintSpacing = 1.5f;
        herb.paintAlignToSurface = false;
        herb.paintRandomTilt = 4f;
        herb.paintSinkDepth = 0.03f;

        if (!root.TryGetComponent(out BushRustle rustle)) rustle = root.AddComponent<BushRustle>();
        rustle.radius = 0f;
        rustle.pushStrength = 70f;
        rustle.maxLean = 10f;

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"StrelitziaSetup: made {PrefabPath} (size {b.size.ToString("F2")} m): F picks Herb, tools only shake it.");
    }

    [MenuItem("Tools/The Last Expedition/World Objects/Place Strelitzia Herbs In Open Scene")]
    static void PlaceInScene()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) { Setup(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); }
        if (prefab == null) return;

        Transform player = Object.FindAnyObjectByType<Cube_Player_Movement>()?.transform;
        Vector3 origin = player != null ? player.position : Vector3.zero;
        Vector3 fwd = player != null ? Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        var parent = new GameObject("Strelitzia Herbs");
        Undo.RegisterCreatedObjectUndo(parent, "Place Strelitzia Herbs");
        Vector3[] spots = { fwd * 5f - right * 2.5f, fwd * 6f + right * 0.5f, fwd * 5.5f + right * 3f };
        foreach (Vector3 off in spots)
        {
            Vector3 p = origin + off;
            p.y = GroundY(p, origin.y - 1f);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.scene);
            go.transform.SetParent(parent.transform, true);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        }
        EditorSceneManager.MarkSceneDirty(parent.scene);
        Selection.activeGameObject = parent;
        Debug.Log("StrelitziaSetup: placed 3 strelitzia herbs 5-6 m in front of the player (save the scene).");
    }

    static float GroundY(Vector3 p, float fallback)
    {
        RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * 50f, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore);
        float y = float.MaxValue;
        foreach (RaycastHit h in hits) if (h.collider.GetComponentInParent<Cube_Player_Movement>() == null) y = Mathf.Min(y, h.point.y);
        return y < float.MaxValue ? y : fallback;
    }

    static Bounds BoundsOf(GameObject g)
    {
        Bounds b = new Bounds(g.transform.position, Vector3.zero);
        bool first = true;
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
        {
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        return b;
    }
}
