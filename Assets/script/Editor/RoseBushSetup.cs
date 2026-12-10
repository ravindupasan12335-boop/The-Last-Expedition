using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Rose Bush
///   The rose bush from Blender (Assets/Vegetation/RoseBush): URP materials, and a prefab with two detail levels,
///   NO collider and nothing to interact with - you walk through it and it shakes (BushRustle).
/// Tools > The Last Expedition > World Objects > Place Rose Bush In Open Scene
///   One in front of the player (save the scene yourself). Paint more with the Object Painter.
/// </summary>
static class RoseBushSetup
{
    const string Dir = "Assets/Vegetation/RoseBush";
    const string Tex = Dir + "/Textures/";
    const string MatDir = Dir + "/Materials";
    const string PrefabPath = Dir + "/Prefabs/RoseBush.prefab";
    const string Model = Dir + "/Models/RoseBush.fbx";
    const string ModelLod1 = Dir + "/Models/LOD/RoseBush_LOD1.fbx";

    [MenuItem("Tools/The Last Expedition/World Objects/Setup Rose Bush")]
    public static void Setup()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(Dir + "/Prefabs");
        AssetDatabase.Refresh();

        BushSetup.Color(Tex + "RoseBush_Leaf_BaseColor.png", true, 1024);
        BushSetup.Normal(Tex + "RoseBush_Leaf_Normal.png", 1024);
        BushSetup.Linear(Tex + "RoseBush_Leaf_MetallicGloss.png", 512);
        BushSetup.Color(Tex + "RoseBush_Bark_BaseColor.png", false, 512);
        BushSetup.Normal(Tex + "RoseBush_Bark_Normal.png", 512);
        BushSetup.Linear(Tex + "RoseBush_Bark_MetallicGloss.png", 256);
        BushSetup.Color(Tex + "RoseBush_Flower_BaseColor.png", false, 512);

        Material leaf = BushSetup.MakeMaterial($"{MatDir}/RoseBush_Leaf.mat", Tex + "RoseBush_Leaf", true, 0.5f);
        Material bark = BushSetup.MakeMaterial($"{MatDir}/RoseBush_Bark.mat", Tex + "RoseBush_Bark", false, 0.3f);
        Material flower = BushSetup.MakeMaterial($"{MatDir}/RoseBush_Flower.mat", Tex + "RoseBush_Flower", false, 0.35f);
        // The bark repeats 3.5 times along the stems, like in Blender.
        bark.SetTextureScale("_BaseMap", Vector2.one * 3.5f);
        bark.SetTextureScale("_BumpMap", Vector2.one * 3.5f);
        bark.SetTextureScale("_MetallicGlossMap", Vector2.one * 3.5f);
        // Petals are thin single sheets: show both sides.
        flower.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
        flower.doubleSidedGI = true;
        EditorUtility.SetDirty(bark);
        EditorUtility.SetDirty(flower);

        var remap = new Dictionary<string, Material> { { "Leaf Rose", leaf }, { "Bark Rose", bark }, { "Flower Rose", flower } };
        BushSetup.ImportModel(Model, remap);
        BushSetup.ImportModel(ModelLod1, remap);

        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject("RoseBush");
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

        // Close: ~76k triangles. Further: ~56k, no shadows. Tiny on screen: hidden.
        GameObject model = BushSetup.BuildLodModel(root, new[] { Model, ModelLod1 }, new[] { 0.3f, 0.02f }, false, r =>
        {
            Material[] ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
            {
                if (ms[i] == leaf || ms[i] == bark || ms[i] == flower) continue;
                string n = ms[i] != null ? ms[i].name.ToLowerInvariant() : "";
                ms[i] = n.Contains("leaf") ? leaf : n.Contains("flower") ? flower : bark;
            }
            r.sharedMaterials = ms;
        });
        foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);   // walk-through

        // "Sway" pivots at the bottom centre of the bush, so it leans from the ground up.
        Bounds b = Bounds(model);
        var sway = new GameObject("Sway");
        sway.transform.SetParent(root.transform, false);
        sway.transform.SetAsFirstSibling();
        model.transform.SetParent(sway.transform, false);
        model.transform.localPosition = -new Vector3(b.center.x, b.min.y, b.center.z);
        if (root.TryGetComponent(out LODGroup group)) group.RecalculateBounds();

        if (!root.TryGetComponent(out BushRustle rustle)) rustle = root.AddComponent<BushRustle>();
        rustle.radius = 0f;   // from its size
        rustle.pushStrength = 80f;
        rustle.maxLean = 12f;

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"RoseBushSetup: made {PrefabPath} (size {b.size.ToString("F2")} m): walk through it and it shakes.");
    }

    [MenuItem("Tools/The Last Expedition/World Objects/Place Rose Bush In Open Scene")]
    static void PlaceInScene()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) { Setup(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); }
        if (prefab == null) return;

        Transform player = Object.FindAnyObjectByType<Cube_Player_Movement>()?.transform;
        Vector3 origin = player != null ? player.position : Vector3.zero;
        Vector3 fwd = player != null ? Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        Vector3 p = origin + fwd * 4f;
        if (Physics.Raycast(p + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
        else p.y = origin.y - 1f;

        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, SceneManagerActive());
        go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        Undo.RegisterCreatedObjectUndo(go, "Place Rose Bush");
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        Debug.Log("RoseBushSetup: placed a rose bush 4 m in front of the player (save the scene).");
    }

    static UnityEngine.SceneManagement.Scene SceneManagerActive() => UnityEngine.SceneManagement.SceneManager.GetActiveScene();

    static Bounds Bounds(GameObject g)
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
